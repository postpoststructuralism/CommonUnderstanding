"""Manage private editorial clearances; never run inference, export, or publish."""

import argparse
import json
import os
import re
import sqlite3
import sys
from contextlib import closing, contextmanager
from pathlib import Path
from urllib.parse import urlsplit

from analysis import revision_id, validate_output, write_result
from collector import catalog
from export_demo import SUMMARY_FIELDS, https_link, valid_propositions


REPORT_FIELDS = 'i.id, i.revision, i.revision_hash, i.title, i.url, i.source_id, s.outlet, s.feed_url, s.decision'
REPORTS = 'FROM pilot_items i JOIN pilot_sources s ON s.id = i.source_id'
REVIEW_FIELDS = {'credit', 'licenseUrl', *SUMMARY_FIELDS, 'eventKey', 'eventTitle', 'propositions'}


def review_key(value):
    identity, _, digest = value.rpartition(':')
    if not re.fullmatch(r'[A-Za-z0-9_-]{1,128}', digest):
        raise argparse.ArgumentTypeError('expected itemId:revision:revisionHash')
    revision_id(identity)
    return value


def key_for(row):
    return f"{row['id']}:{row['revision']}:{row['revision_hash']}"


def source_approved(row, sources):
    source = sources.get(row['source_id'])
    return row['decision'] == 'approved' and source is not None and source['feed_url'] == row['feed_url']


def valid_group(record):
    if 'eventKey' not in record and 'eventTitle' not in record:
        return True
    return bool(re.fullmatch(r'[a-z0-9]+(?:-[a-z0-9]+)*', record.get('eventKey', ''))
                and record.get('eventTitle', '').strip())


def valid_review(record):
    if not isinstance(record, dict) or record.keys() - REVIEW_FIELDS or any(
            not isinstance(value, str) or len(value) > 2000 for field, value in record.items() if field != 'propositions'):
        return False
    return bool(record.get('credit', '').strip() and safe_https(record.get('licenseUrl', '')) and valid_group(record)
                and valid_propositions(record.get('propositions', [])))


def safe_https(value):
    if not value or re.search(r'[\s\\\x00-\x1f\x7f]', value):
        return False
    try:
        urlsplit(value).port  # Reject invalid ports as well as invalid HTTPS links.
        return bool(https_link(value))
    except ValueError:
        return False


def report_list(db, sources, reviews):
    tables = {row[0] for row in db.execute("SELECT name FROM sqlite_schema WHERE type = 'table'")}
    draft_checks = ['0']
    if 'pilot_luna_attempts' in tables:
        draft_checks.append('''EXISTS (SELECT 1 FROM pilot_luna_attempts a
            WHERE a.item_id = i.id AND a.revision = i.revision AND a.revision_hash = i.revision_hash
            AND a.source_id = i.source_id AND a.state = 'draft' AND a.draft IS NOT NULL)''')
    if 'pilot_report_analysis' in tables:
        draft_checks.append('''EXISTS (SELECT 1 FROM pilot_report_analysis a
            JOIN pilot_revisions r USING (item_id, revision)
            WHERE a.item_id = i.id AND a.revision = i.revision AND r.revision_hash = i.revision_hash
            AND a.draft IS NOT NULL)''')
    reports = []
    for row in db.execute(f'''SELECT {REPORT_FIELDS}, ({' OR '.join(draft_checks)}) AS has_draft
        {REPORTS} ORDER BY coalesce(i.published, i.first_seen) DESC, i.id DESC'''):
        key = key_for(row)
        eligible = source_approved(row, sources)
        status = 'unreviewed'
        if key in reviews:
            status = ('withdrawn' if reviews[key] is None else 'invalid' if not valid_review(reviews[key]) else
                      'approved' if eligible else 'sourceNotApproved')
        reports.append({'key': key, 'sourceId': row['source_id'], 'outlet': row['outlet'],
                        'title': row['title'], 'url': row['url'], 'sourceApproved': eligible,
                        'draftAvailable': bool(row['has_draft']),
                        'reviewStatus': status})
    return {'mode': 'private review only', 'reports': reports}


def unique_object(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError('Reviews JSON contains duplicate keys')
        result[key] = value
    return result


def invalid_constant(_):
    raise ValueError('Reviews file must contain standard JSON')


def read_reviews(path):
    reviews = json.loads(path.read_text(encoding='utf-8-sig'), object_pairs_hook=unique_object,
                         parse_constant=invalid_constant)
    if not isinstance(reviews, dict):
        raise ValueError('Reviews must be an object keyed by report revision and hash')
    return reviews


@contextmanager
def review_lock(path):
    # Serialize CLI read-modify-write operations, not just the final replacement.
    lock = path.with_name(path.name + '.lock')
    try:
        fd = os.open(lock, os.O_CREAT | os.O_EXCL | os.O_WRONLY, 0o600)
    except FileExistsError:
        raise ValueError('Reviews file is locked; only remove its .lock if no writer is active') from None
    try:
        os.close(fd)
        yield
    finally:
        lock.unlink()


def approve(db, sources, key, record):
    row = db.execute(f'SELECT {REPORT_FIELDS} {REPORTS} WHERE i.id = ?', (int(key.split(':', 1)[0]),)).fetchone()
    if row is None or key_for(row) != key:
        raise ValueError('Key does not identify an exact current report revision')
    if not source_approved(row, sources):
        raise ValueError('Report source is not approved at the collected feed URL in the current catalog')
    if sources[row['source_id']]['reviewer'] == 'private-metadata-only':
        raise ValueError('This source is cleared only for private metadata collection')
    if not safe_https(row['url']) or not (row['title'] or '').strip():
        raise ValueError('Report must have a headline and a valid HTTPS URL')
    if not valid_group(record):
        raise ValueError('Supply both a lowercase hyphenated --event-key slug and a nonblank --event-title, or neither')
    if not valid_review(record):
        raise ValueError('Supply nonblank credit and a valid HTTPS license URL; fields are limited to 2000 characters')


def main(argv=None):
    cli = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    cli.add_argument('--db', type=Path, required=True, help='existing collector SQLite database')
    cli.add_argument('--catalog', type=Path, required=True, help='current source catalog CSV')
    cli.add_argument('--reviews', type=Path, required=True, help='existing private reviews JSON object')
    commands = cli.add_subparsers(dest='action', required=True)
    commands.add_parser('list', help='show current reports and status on private stdout', allow_abbrev=False)
    draft = commands.add_parser('draft', help='read a current Luna draft on private stdout', allow_abbrev=False)
    draft.add_argument('key', type=review_key)
    approval = commands.add_parser('approve', help='record or replace one exact clearance', allow_abbrev=False)
    approval.add_argument('key', type=review_key)
    approval.add_argument('--credit', required=True)
    approval.add_argument('--license-url', required=True)
    approval.add_argument('--reviewed-summary')
    approval.add_argument('--reviewed-question')
    approval.add_argument('--reviewed-ai-summary')
    approval.add_argument('--propositions-file', type=Path, help='reviewed proposition array in JSON')
    approval.add_argument('--event-key', help='human-reviewed group ID slug, paired with --event-title')
    approval.add_argument('--event-title', help='human-reviewed group title, paired with --event-key')
    revoke = commands.add_parser('revoke', help='remove an exact clearance, even if stale', allow_abbrev=False)
    revoke.add_argument('key', type=review_key)
    args = cli.parse_args(argv)

    try:
        db_path = args.db.resolve(strict=args.action != 'revoke')
        path = args.reviews.resolve(strict=True)
        validate_output(path, db_path)
        if path == args.catalog.resolve() or (args.catalog.exists() and path.samefile(args.catalog)):
            raise ValueError('Reviews file must not overwrite the catalog')
        if not path.is_file():
            raise ValueError('Reviews path must be an existing regular file')
        if args.action == 'revoke':
            with review_lock(path):
                reviews = read_reviews(path)
                # Retain a tombstone so a withdrawn report cannot return as an automatic link.
                reviews[args.key] = None
                write_result(reviews, path)
        else:
            sources = catalog(args.catalog, live=True)
            with closing(sqlite3.connect(db_path.as_uri() + '?mode=ro', uri=True)) as db, db:
                db.row_factory = sqlite3.Row
                db.execute('BEGIN')
                if args.action == 'list':
                    write_result(report_list(db, sources, read_reviews(path)), None)
                elif args.action == 'draft':
                    item = db.execute(f'SELECT {REPORT_FIELDS} {REPORTS} WHERE i.id = ?',
                                      (int(args.key.split(':', 1)[0]),)).fetchone()
                    if (item is None or key_for(item) != args.key or not source_approved(item, sources)
                            or sources[item['source_id']].get('reviewer') == 'private-metadata-only'):
                        raise ValueError('Draft must belong to an exact current approved report revision')
                    ledger = db.execute("SELECT 1 FROM sqlite_master WHERE name='pilot_luna_attempts'").fetchone()
                    row = db.execute('''SELECT draft, scope FROM pilot_luna_attempts
                        WHERE item_id = ? AND revision = ? AND revision_hash = ? AND source_id = ? AND state = 'draft' ''',
                                     (*args.key.split(':'), item['source_id'])).fetchone() if ledger else None
                    if row is None:
                        raise ValueError('No completed Luna draft for this report revision')
                    write_result({'key': args.key, 'scope': row['scope'], 'draft': row['draft']}, None)
                else:
                    record = dict(credit=args.credit, licenseUrl=args.license_url)
                    for field, value in (('reviewedSummary', args.reviewed_summary),
                                         ('reviewedQuestion', args.reviewed_question),
                                         ('reviewedAiSummary', args.reviewed_ai_summary),
                                         ('eventKey', args.event_key), ('eventTitle', args.event_title)):
                        if value is not None:
                            record[field] = value
                    if args.propositions_file is not None:
                        record['propositions'] = json.loads(args.propositions_file.read_text(encoding='utf-8-sig'))
                    with review_lock(path):
                        reviews = read_reviews(path)
                        approve(db, sources, args.key, record)
                        reviews[args.key] = record
                        write_result(reviews, path)
    except (OSError, RuntimeError, ValueError, sqlite3.Error) as error:
        print(f'Review stopped: {error}', file=sys.stderr)
        return 1
    return 0


if __name__ == '__main__':
    sys.exit(main())
