"""Private, provisional observations and coverage signals; never publish story content.

Optional luna-events.json beside the ledger maps operator-reviewed event keys to
lists of exact item:revision:hash keys. Only events with at least two current,
permitted reports are synthesized. Membership does not imply corroboration.
GOV.UK release digests additionally require an exact revision key in the
optional luna-govuk-releases.json list beside the ledger.
"""

import argparse
import hashlib
import json
import re
import sqlite3
import unicodedata
from contextlib import closing
from datetime import UTC, datetime, timedelta
from pathlib import Path

import briefs
from collector import catalog
from govuk_content import release_permissions
from analysis import validate_output, write_result

TOPICS = ('governance', 'economy', 'science', 'health', 'environment', 'conflict',
          'infrastructure', 'education', 'society', 'technology', 'other')
KINDS = ('observation', 'claim', 'evidence', 'interpretation', 'question')
REVISION_KEY = re.compile(r'[1-9][0-9]*:[1-9][0-9]*:[a-f0-9]{64}')
EVENT_KEY = re.compile(r'[A-Za-z0-9][A-Za-z0-9._-]{0,127}')
SCHEMA = '''CREATE TABLE IF NOT EXISTS pilot_digests (
    item_id INTEGER NOT NULL, revision INTEGER NOT NULL, revision_hash TEXT NOT NULL,
    source_id TEXT NOT NULL, scope TEXT NOT NULL, expires_at TEXT, excerpt_hash TEXT, payload TEXT NOT NULL,
    PRIMARY KEY(item_id, revision)
)'''


def read_permissions(path):
    if path.stat().st_size > 2_000_000:
        raise ValueError('Permission manifest too large')
    keys = json.loads(path.read_text(encoding='utf-8-sig'))
    if not isinstance(keys, list) or not all(isinstance(key, str) and REVISION_KEY.fullmatch(key) for key in keys):
        raise ValueError('Invalid hosted-inference revision permission list')
    return set(keys)


def read_excerpts(path, now):
    if path.stat().st_size > 2_000_000:
        raise ValueError('Excerpt manifest too large')
    entries = json.loads(path.read_text(encoding='utf-8-sig'))
    if not isinstance(entries, dict):
        raise ValueError('Expected an object keyed by exact revision')
    active = {}
    for key, entry in entries.items():
        if not re.fullmatch(r'[1-9]\d*:[1-9]\d*:[a-f0-9]{64}', key) or not isinstance(entry, dict) or set(entry) != {
                'text', 'permission', 'expiresAt'} or not all(isinstance(v, str) for v in entry.values()):
            raise ValueError('Invalid excerpt clearance')
        text, permission = entry['text'].strip(), entry['permission'].strip()
        expiry = datetime.fromisoformat(entry['expiresAt'])
        if (not 1 <= len(text) <= 6000 or not permission or len(permission) > 1000
                or '\x00' in text or expiry.utcoffset() is None):
            raise ValueError('Invalid excerpt text, rights reference, or expiry')
        if expiry > now:
            active[key] = (text, expiry.astimezone(UTC).isoformat(), hashlib.sha256(text.encode()).hexdigest())
    return active


def read_event_membership(path):
    def unique_event_keys(pairs):
        entries = {}
        for key, value in pairs:
            if key in entries:
                raise ValueError('Duplicate event key')
            entries[key] = value
        return entries

    if path.stat().st_size > 2_000_000:
        raise ValueError('Event membership manifest too large')
    entries = json.loads(path.read_text(encoding='utf-8-sig'), object_pairs_hook=unique_event_keys)
    if not isinstance(entries, dict):
        raise ValueError('Expected an object keyed by event')
    assigned = set()
    for event, keys in entries.items():
        if not EVENT_KEY.fullmatch(event) or not isinstance(keys, list) or not keys:
            raise ValueError('Invalid event membership')
        for key in keys:
            if not isinstance(key, str) or not REVISION_KEY.fullmatch(key) or key in assigned:
                raise ValueError('Invalid or repeated event revision key')
            assigned.add(key)
    return entries


def structured(text):
    data = json.loads(text)
    if (not isinstance(data, dict) or set(data) != {'topic', 'event', 'framing', 'observations'}
            or data['topic'] not in TOPICS or any(not isinstance(data[k], str) or not 1 <= len(data[k].strip()) <= 240
                                                 for k in ('event', 'framing'))):
        raise ValueError('Invalid digest fields')
    rows = data['observations']
    if not isinstance(rows, list) or not 1 <= len(rows) <= 6:
        raise ValueError('Invalid observation count')
    for row in rows:
        if (not isinstance(row, dict) or set(row) != {'kind', 'text', 'attribution'} or row['kind'] not in KINDS
                or any(not isinstance(row[k], str) or not 1 <= len(row[k].strip()) <= 400 for k in ('text', 'attribution'))):
            raise ValueError('Invalid observation')
    return data


def projection(db, sources, permitted, excerpts, now, include_observations=False, govuk_releases=None):
    previous, recent = {}, {}
    details = []
    counts = {'headlineOnly': 0, 'excerpt': 0, 'undated': 0}
    if db.execute("SELECT 1 FROM sqlite_master WHERE name='pilot_digests'").fetchone():
        for row in db.execute('''SELECT d.*, i.url, i.published, s.outlet, s.feed_url, s.terms_url
            FROM pilot_digests d JOIN pilot_items i ON i.id=d.item_id AND i.revision=d.revision
                AND i.revision_hash=d.revision_hash AND i.source_id=d.source_id
            JOIN pilot_sources s ON s.id=i.source_id WHERE s.decision='approved' '''):
            source = sources.get(row['source_id'])
            key = f"{row['item_id']}:{row['revision']}:{row['revision_hash']}"
            scope = row['scope']
            if (not source or source.get('reviewer') == 'private-metadata-only'
                    or any(source[f] != row[f] for f in ('feed_url', 'terms_url')) or key not in permitted
                    or (scope == 'govuk-release' and (govuk_releases or {}).get(key) != row['excerpt_hash'])
                    or (scope == 'excerpt' and (key not in excerpts or (row['expires_at'], row['excerpt_hash']) != excerpts[key][1:]
                        or datetime.fromisoformat(row['expires_at']) <= now))):
                continue
            data = structured(row['payload'])
            counts['excerpt' if scope in ('excerpt', 'govuk-release') else 'headlineOnly'] += 1
            if include_observations:
                details.append(dict(revisionKey=key, sourceId=row['source_id'], outlet=row['outlet'], url=row['url'],
                                    published=row['published'], scope=scope, **data))
            if row['published'] is None:
                counts['undated'] += 1
                continue
            age = now - datetime.fromisoformat(row['published'])
            bucket = recent if timedelta(0) <= age < timedelta(days=7) else previous if timedelta(days=7) <= age < timedelta(days=14) else None
            if bucket is not None:
                bucket.setdefault(data['topic'], set()).add(row['source_id'])
    return {**counts, 'topics': [dict(topic=k, recentOutlets=len(recent.get(k, ())),
                                    priorOutlets=len(previous.get(k, ()))) for k in sorted(recent.keys() | previous.keys())],
            **({'observations': details} if include_observations else {})}


def synthesize(observations, membership):
    def normalize(text):
        # Keep case and punctuation: removing either can change an account's meaning.
        return ' '.join(unicodedata.normalize('NFC', text).split())

    reports = {report['revisionKey']: report for report in observations}
    events = []
    for event, keys in sorted(membership.items()):
        current = sorted(reports.keys() & set(keys))
        if len(current) < 2:
            continue
        accounts = {}
        for key in current:
            report = reports[key]
            provenance = {field: report[field] for field in ('revisionKey', 'sourceId', 'outlet', 'url', 'published', 'scope')}
            for row in report['observations']:
                identity = row['kind'], normalize(row['text']), normalize(row['attribution'])
                accounts.setdefault(identity, {})[key] = provenance
        events.append(dict(eventKey=event, observations=[
            dict(kind=kind, text=text, attribution=attribution, provenance=list(provenance.values()))
            for (kind, text, attribution), provenance in sorted(accounts.items())]))
    return events


def review_checks(observations, membership, excerpts):
    """Flag checkable claims for editors; a passage match is not a truth verdict."""
    reports = {item['revisionKey']: item for item in observations if item['scope'] in ('excerpt', 'govuk-release')}
    peers = {key: set(group) & reports.keys() for group in membership.values() for key in group}
    checks = []
    for key, report in sorted(reports.items(), key=lambda pair: pair[1]['published'] or '', reverse=True):
        for index, item in enumerate(report['observations'], 1):
            if item['kind'] != 'claim':
                continue
            claim = ' '.join(item['text'].split())
            anchors = []
            for candidate in sorted(peers.get(key, set()) | {key}):
                other = reports[candidate]
                if other['scope'] != 'excerpt' or candidate not in excerpts:
                    continue
                passage = ' '.join(excerpts[candidate][0].split())
                if len(claim) >= 20 and claim in passage:
                    anchors.append(dict(revisionKey=candidate, sourceId=other['sourceId'],
                                        published=other['published'], sameSource=other['sourceId'] == report['sourceId']))
            checks.append(dict(revisionKey=key, observation=index, passageMatches=anchors,
                               nextCheck='check-context-and-origin' if anchors else 'locate-source-passage',
                               challenge='What primary evidence or contrary account would change this claim?'))
            if len(checks) == 100:
                return checks
    return checks


def suggest_pairs(observations, membership, now):
    """Surface bounded candidates for review, never event memberships."""
    assigned = {key for keys in membership.values() for key in keys}
    candidates = []
    for report in observations:
        if report['revisionKey'] in assigned or not report['published'] or report['scope'] == 'headline-only':
            continue
        published = datetime.fromisoformat(report['published'])
        if not timedelta(0) <= now - published < timedelta(days=14):
            continue
        terms = set(re.findall(r'[^\W_]+', unicodedata.normalize('NFKC', report['event']).casefold()))
        terms -= {'a', 'an', 'the', 'of', 'and', 'to', 'for', 'in', 'on', 'at', 'by', 'with', 'from', 'as', 'over'}
        candidates.append((published, report, terms))
    candidates.sort(key=lambda item: (item[0], item[1]['revisionKey']), reverse=True)
    candidates = candidates[:250]
    pairs = []
    for index, (left_date, left, left_terms) in enumerate(candidates):
        for right_date, right, right_terms in candidates[index + 1:]:
            if left_date - right_date > timedelta(days=3):
                break
            if left['sourceId'] == right['sourceId'] or left['url'] == right['url'] or left['topic'] != right['topic']:
                continue
            shared = left_terms & right_terms
            if len(shared) < 3 or len(shared) / len(left_terms | right_terms) < 0.6:
                continue
            pairs.append(dict(left=left['revisionKey'], right=right['revisionKey'],
                              score=round(len(shared) / len(left_terms | right_terms), 3)))
    return sorted(pairs, key=lambda pair: (-pair['score'], pair['left'], pair['right']))[:50]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--db', type=Path, required=True)
    parser.add_argument('--catalog', type=Path, required=True)
    parser.add_argument('--suggest-pairs', action='store_true', help='include private review candidates')
    parser.add_argument('--refresh-private', action='store_true',
                        help='atomically refresh internal-digest.json beside the hosted ledger')
    args = parser.parse_args()
    try:
        db_path = args.db.resolve(strict=True)
        now = datetime.now(UTC)
        permissions_path = db_path.with_name('luna-permissions.json')
        permitted = read_permissions(permissions_path) if permissions_path.exists() else set()
        path = db_path.with_name('luna-excerpts.json')
        releases_path = db_path.with_name('luna-govuk-releases.json')
        with closing(sqlite3.connect(db_path.as_uri() + '?mode=ro', uri=True)) as db:
            db.row_factory = sqlite3.Row
            db.execute('BEGIN')
            sources = catalog(args.catalog, True)
            automatic = briefs.inputs(db, sources, now)
            permitted.update(automatic)
            excerpts = read_excerpts(path, now) if path.exists() else {}
            result = projection(db, sources, permitted, {**automatic, **excerpts}, now, True,
                                govuk_releases=release_permissions(releases_path) if releases_path.exists() else None)
            events_path = db_path.with_name('luna-events.json')
            membership = read_event_membership(events_path) if events_path.exists() else {}
            if events_path.exists():
                result['events'] = synthesize(result['observations'], membership)
            if args.suggest_pairs or args.refresh_private:
                result['suggestedPairs'] = suggest_pairs(result['observations'], membership, now)
            if args.refresh_private:
                result['claimChecks'] = review_checks(result['observations'], membership, {**automatic, **excerpts})
                output = db_path.with_name('internal-digest.json')
                validate_output(output, db_path)
                if output.is_symlink() or output.resolve() == args.catalog.resolve() or output.exists() and output.samefile(args.catalog):
                    raise ValueError('Private digest must not overwrite the catalog or follow a symlink')
                write_result({'generatedAt': now.isoformat(), **result}, output)
                print('Private digest refreshed.')
            else:
                print(json.dumps(result))
    except (OSError, ValueError, sqlite3.Error) as error:
        parser.exit(1, f'Digest unavailable: {error}\n')


if __name__ == '__main__':
    main()
