"""Export current, explicitly cleared headline revisions for the restricted MVC demo."""
import argparse
import json
import re
import sqlite3
from contextlib import closing
from datetime import UTC, datetime
from pathlib import Path
from urllib.parse import urlsplit

from analysis import validate_output, write_result
from collector import catalog
from digest import projection, read_excerpts, read_permissions, read_event_membership, review_checks, suggest_pairs, synthesize
from edition import MAX_BYTES, MAX_CARDS, enrich, json_bytes
import briefs
import discovery
import editorial_review
from luna import monthly_charge
from govuk_content import release_permissions


def https_link(value):
    url = urlsplit(value)
    return url.scheme == 'https' and url.hostname and url.username is None


SUMMARY_FIELDS = ('reviewedQuestion', 'reviewedSummary', 'reviewedAiSummary')


def valid_propositions(values):
    if not isinstance(values, list) or len(values) > 30:
        return False
    for index, value in enumerate(values):
        if not isinstance(value, dict) or set(value) - {'text', 'kind', 'dependsOn', 'graphNodeId', 'mappingReason'}:
            return False
        text, kind = value.get('text'), value.get('kind')
        deps, node, reason = value.get('dependsOn', []), value.get('graphNodeId'), value.get('mappingReason')
        if (not isinstance(text, str) or not text.strip() or len(text) > 2000
                or kind not in ('Claim', 'Evidence', 'Assumption', 'Conclusion')
                or not isinstance(deps, list) or any(type(n) is not int or not 1 <= n <= index for n in deps)
                or (node is not None and (type(node) is not int or not 1 <= node <= 2147483647
                                         or not isinstance(reason, str) or not reason.strip() or len(reason) > 1000))
                or (node is None and reason is not None)):
            return False
    return True


def export(db, approved, reviews, ai_permissions=None):
    events = []
    groups = {}
    included = 0
    for row in db.execute('''SELECT i.id, i.revision, i.revision_hash, i.title, i.url,
                             s.id AS source_id, s.feed_url FROM pilot_items i
                             JOIN pilot_sources s ON i.source_id=s.id WHERE s.decision='approved'
                             ORDER BY coalesce(i.published,i.first_seen) DESC,i.id DESC'''):
        source = approved.get(row['source_id'])
        key = f"{row['id']}:{row['revision']}:{row['revision_hash']}"
        review = reviews.get(key)
        if not source or source['feed_url'] != row['feed_url'] or review is None or source.get('reviewer') == 'private-metadata-only':
            continue
        if not https_link(row['url']) or not row['title'].strip():
            raise ValueError(f'Cleared report {row["id"]} has invalid link or title')
        fields = SUMMARY_FIELDS
        if not isinstance(review, dict) or set(review) - {*fields, 'credit', 'licenseUrl', 'eventKey', 'eventTitle', 'propositions'} or any(
                not isinstance(value, str) or len(value) > 2000 for field, value in review.items() if field != 'propositions') or not (
                review.get('credit', '').strip() and https_link(review.get('licenseUrl', ''))):
            raise ValueError(f'Invalid review for report {row["id"]}')
        propositions = review.get('propositions', [])
        if not valid_propositions(propositions):
            raise ValueError(f'Invalid propositions for report {row["id"]}')
        key, title = review.get('eventKey'), review.get('eventTitle')
        if (key is not None or title is not None) and not (
                key and re.fullmatch(r'[a-z0-9]+(?:-[a-z0-9]+)*', key) and len(key) <= 80 and title and title.strip()):
            raise ValueError(f'Invalid event grouping for report {row["id"]}')
        attribution = {'outlet': source['outlet'], 'headline': row['title'], 'url': row['url'],
                       'credit': review['credit'], 'licenseUrl': review['licenseUrl']}
        editorial = {field: review[field] for field in fields if field in review}
        card = groups.get(key) if key else None
        if card is None:
            if len(events) >= MAX_CARDS:
                continue
            story_id = f'event-{key}' if key else f'report-{row["id"]}'
            card = {'id': story_id, 'title': title or row['title'], 'sources': [], **editorial}
            events.append(card)
            if key:
                groups[key] = card
        elif card['title'] != title or any(field in card and card[field] != value for field, value in editorial.items()):
            raise ValueError(f'Conflicting review fields for event {key}')
        else:
            card.update(editorial)
        if len(card['sources']) == 30:
            raise ValueError(f'Event {key} exceeds the display limit of 30 sources')
        card['sources'].append(attribution)
        included += 1
        if propositions:
            combined = card.setdefault('propositions', [])
            offset = len(combined)
            if offset + len(propositions) > 30:
                raise ValueError(f'Event {key} exceeds the display limit of 30 propositions')
            combined.extend({**p, 'sourceIndex': len(card['sources']),
                             'dependsOn': [offset + n for n in p.get('dependsOn', [])]} for p in propositions)
    result = {'generatedAt': datetime.now(UTC).isoformat(), 'events': events}
    if ai_permissions is not None:
        result['progress'] = progress(db, approved, included, ai_permissions)
    return result


def progress(db, approved, included, permissions):
    attempts = {}
    if db.execute("SELECT 1 FROM sqlite_master WHERE name='pilot_luna_attempts'").fetchone():
        attempts = {(r['item_id'], r['revision'], r['revision_hash'], r['source_id']): r['state']
                    for r in db.execute('SELECT item_id, revision, revision_hash, source_id, state FROM pilot_luna_attempts')}
    sources = []
    result = dict(sourceTarget=60, approvedSources=len(approved), collectingSources=0, reports=0,
                  notClearedForAi=0, waitingForAi=0, drafts=0, otherAiAttempts=0, sources=sources)
    for source_id, spec in approved.items():
        state = db.execute('''SELECT last_success, failures, next_check FROM pilot_sources
                              WHERE id=? AND decision='approved' AND feed_url=?''', (source_id, spec['feed_url'])).fetchone()
        reports = 0
        if state is not None:
            for row in db.execute('SELECT id, revision, revision_hash FROM pilot_items WHERE source_id=?', (source_id,)):
                reports += 1
                attempt = attempts.get((*row, source_id))
                key = ':'.join(map(str, row))
                if attempt == 'draft':
                    result['drafts'] += 1
                elif attempt is not None:
                    result['otherAiAttempts'] += 1
                elif key in permissions and spec.get('reviewer') != 'private-metadata-only':
                    result['waitingForAi'] += 1
                else:
                    result['notClearedForAi'] += 1
            result['collectingSources'] += int(bool(state['last_success']))
        result['reports'] += reports
        sources.append(dict(outlet=spec['outlet'], reports=reports, failures=state['failures'] if state else 0,
                            lastSuccess=state['last_success'] if state else None, nextCheck=state['next_check'] if state else None))
    result['notInEdition'] = result['reports'] - included
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for option in ('--db', '--catalog', '--reviews', '--output'):
        parser.add_argument(option, type=Path, required=True)
    parser.add_argument('--progress', action='store_true')
    args = parser.parse_args()
    try:
        db_path = args.db.resolve(strict=True)
        validate_output(args.output, db_path)
        for source in (args.catalog, args.reviews):
            if args.output.resolve() == source.resolve() or (args.output.exists() and args.output.samefile(source)):
                raise ValueError('Output must not overwrite the source catalog or reviews')
        reviews = json.loads(args.reviews.read_text(encoding='utf-8-sig'))
        if not isinstance(reviews, dict):
            raise ValueError('Reviews must be an object keyed by current report revision and hash')
        with closing(sqlite3.connect(db_path.as_uri() + '?mode=ro', uri=True)) as db:
            db.row_factory = sqlite3.Row
            permissions = None
            if args.progress:
                path = db_path.with_name('luna-permissions.json')
                permissions = read_permissions(path) if path.exists() else set()
            db.execute('BEGIN')
            sources = catalog(args.catalog, True)
            automatic = briefs.inputs(db, sources, datetime.now(UTC)) if args.progress else {}
            if permissions is not None:
                permissions.update(automatic)
            edition = export(db, sources, reviews, permissions)
            if permissions is not None:
                now = datetime.now(UTC)
                path = db_path.with_name('luna-excerpts.json')
                excerpts = read_excerpts(path, now) if path.exists() else {}
                releases = db_path.with_name('luna-govuk-releases.json')
                digest = projection(db, sources, permissions, {**automatic, **excerpts}, now, True,
                    govuk_releases=release_permissions(releases) if releases.exists() else None)
                observations = digest.pop('observations')
                membership = db_path.with_name('luna-events.json')
                groups = read_event_membership(membership) if membership.exists() else {}
                stats = edition['progress']
                if db_path.with_name('gdelt-enabled').is_file():
                    stats['discovery'] = discovery.metrics(db, now)
                    stats['attention'] = discovery.topic_signals(db, now)
                    stats['briefingTrends'], audit = discovery.briefing_trends(db, now)
                    stats['briefingCoverage'] = dict(
                        audit, activeSubstantiveDigests=digest['excerpt'], currentDrafts=stats['drafts'],
                        exportedReviewedSummaryCards=sum(
                            bool(card.get('reviewedSummary') or card.get('reviewedAiSummary'))
                            for card in edition['events']))
                stats.update(digest=digest, syntheses=len(synthesize(observations, groups)),
                             suggestedPairs=len(suggest_pairs(observations, groups, now)))
                stats['daysObserved'] = db.execute('''SELECT count(DISTINCT date(checked_at)) FROM pilot_checks
                    WHERE date(checked_at) BETWEEN date(?, '-13 days') AND date(?) AND success=1''',
                    (now.isoformat(), now.isoformat())).fetchone()[0]
                edition['progress']['claimChecksAwaitingReview'] = len(
                    review_checks(observations, groups, {**automatic, **excerpts}))
            added = enrich(db, sources, reviews, edition, datetime.fromisoformat(edition['generatedAt']),
                           include_index=(db_path.with_name('gdelt-enabled').is_file() and
                                          db_path.with_name('indexed-links-enabled').is_file()))
            if permissions is not None:
                edition['progress']['notInEdition'] -= added
        settings = db_path.with_name('luna-settings.json')
        if args.progress:
            try:
                if settings.is_file():
                    with closing(sqlite3.connect(db_path.as_uri() + '?mode=rw', uri=True)) as ledger:
                        result = editorial_review.review(ledger, settings, edition['events'],
                                                         datetime.fromisoformat(edition['generatedAt']))
                        if result is not None:
                            edition['editorialReview'] = result
            except (OSError, ValueError, sqlite3.Error) as error:
                print(f'Editorial selection unavailable ({type(error).__name__}): {error}', file=sys.stderr)
            with closing(sqlite3.connect(db_path.as_uri() + '?mode=ro', uri=True)) as ledger:
                edition['progress']['reservedUsd'] = monthly_charge(ledger, now.strftime('%Y-%m')) / 10**12
            def too_large():
                return json_bytes(json.dumps(edition, ensure_ascii=True, indent=2) + '\n') > MAX_BYTES

            if too_large() and edition.pop('editorialReview', None) is not None:
                print('Editorial selection omitted: snapshot byte limit.', file=sys.stderr)
            if too_large():
                del edition['progress']['reservedUsd']
                print('Token accounting omitted from snapshot: byte limit.', file=sys.stderr)
        write_result(edition, args.output)
    except (OSError, ValueError, sqlite3.Error) as error:
        parser.exit(1, f'Demo export stopped: {error}\n')


if __name__ == '__main__':
    main()
