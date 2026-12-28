"""Local operator export for a collector SQLite database; no networking or publication.

Process and export: python -B analysis.py --db PATH --fixture --output PATH
Inspect a draft:     python -B analysis.py --db PATH --fixture --review 1:1
Approve and export: python -B analysis.py --db PATH --fixture --approve 1:1 --output PATH
Skip processing:    python -B analysis.py --db PATH --fixture --export-only --output PATH

Revision IDs are item ID:collector revision. Cards and currentRevisions represent
only the latest revisions; status.counts includes historical work. The separate
--review command can inspect historical drafts. No Azure mode is
enabled: collection approval does not establish model-processing rights, and the
prototype has no verified deployment pricing or provider token bounds.
"""

import argparse
import json
import re
import sqlite3
import sys
from contextlib import closing
from pathlib import Path
from tempfile import NamedTemporaryFile

from parse import canonical

SCHEMA = '''
CREATE TABLE IF NOT EXISTS pilot_report_analysis(
    item_id INTEGER NOT NULL,
    revision INTEGER NOT NULL,
    draft TEXT,
    approved INTEGER NOT NULL DEFAULT 0 CHECK(approved IN (0,1)),
    CHECK(approved = 0 OR draft IS NOT NULL),
    PRIMARY KEY(item_id, revision),
    FOREIGN KEY(item_id, revision) REFERENCES pilot_revisions(item_id, revision) ON DELETE CASCADE
);
'''

REPORTS = '''
    FROM pilot_revisions r
    JOIN pilot_items i ON i.id = r.item_id
    JOIN pilot_sources s ON s.id = i.source_id AND s.decision = 'fixture'
'''
ANALYSIS_JOIN = 'pilot_report_analysis a ON a.item_id = r.item_id AND a.revision = r.revision'

KNOWN_QUESTIONS = {
    'Luma Junction council proposes weekday bus lane trial': (
        'Luma Junction', 'What would show whether the proposed weekday bus lane helps riders?',
        ('Reliability during the planned trial', 'Access outside the proposed hours'),
        'Compare the proposed operating hours with when riders need to travel.',
    ),
    'Bay Point council proposes weekday bus lane trial': (
        'Bay Point', 'How could Bay Point evaluate the proposed weekday bus lane?',
        ('Which trips the trial would cover', 'How journey times could be measured'),
        'Check which routes and hours the proposal covers before comparing travel times.',
    ),
    'Luma Junction council proposes weekday market hours': (
        'Luma Junction', 'Who would be affected by the proposed weekday market hours?',
        ('Access for shoppers', 'Operating hours for vendors'),
        'Check the proposed hours against the times shoppers and vendors can reach the market.',
    ),
}


def fixture_draft(title):
    place, question, branches, bridge = KNOWN_QUESTIONS.get(title, (
        'Not established', 'What would help clarify what this report describes?',
        ('What the headline says', 'Which details need another source'),
        'Check the underlying report before drawing conclusions beyond the headline.',
    ))
    return {
        'place': place, 'question': question, 'branches': list(branches), 'bridge': bridge,
        'summary': 'Fictional fixture analysis based only on one source headline; no outcomes verified.',
        'report': 'Fixture headline (headline-only): ' + title if title else 'No headline supplied.',
    }


def sync_queue(db):
    # Commit the queue before processing so an interrupted pass can resume.
    with db:
        db.execute('BEGIN IMMEDIATE')
        if db.execute("SELECT 1 FROM pilot_sources WHERE decision IS NOT 'fixture' LIMIT 1").fetchone():
            raise ValueError('use a fixture-only collector database')
        db.execute(SCHEMA)
        db.execute('''INSERT OR IGNORE INTO pilot_report_analysis(item_id, revision)
                      SELECT r.item_id, r.revision ''' + REPORTS)


def process(db, limit):
    pending = db.execute(f'''SELECT r.item_id, r.revision, r.title {REPORTS}
        JOIN {ANALYSIS_JOIN}
        WHERE a.draft IS NULL
        ORDER BY r.observed_at, r.item_id, r.revision LIMIT ?''', (limit,)).fetchall()
    for row in pending:
        draft = json.dumps(fixture_draft(row['title']), ensure_ascii=False)
        with db:
            db.execute('''UPDATE pilot_report_analysis SET draft = ?
                          WHERE item_id = ? AND revision = ? AND draft IS NULL''',
                       (draft, row['item_id'], row['revision']))


def revision_action(db, key, approve):
    with db:
        if approve:
            db.execute('BEGIN IMMEDIATE')
        row = db.execute(f'''SELECT a.draft, a.approved, i.revision = r.revision AS current,
                                   r.revision_hash, r.title, r.url, s.outlet {REPORTS}
            JOIN {ANALYSIS_JOIN}
            WHERE r.item_id = ? AND r.revision = ?''', key).fetchone()
        if row is None or row['draft'] is None:
            raise ValueError('revision has no draft; process the fixture queue first')
        if approve:
            if not row['current']:
                raise ValueError('cannot approve a superseded revision')
            db.execute('UPDATE pilot_report_analysis SET approved = 1 WHERE item_id = ? AND revision = ?', key)
            return None
        return {
            'revisionId': f'{key[0]}:{key[1]}', 'revisionHash': row['revision_hash'],
            'current': bool(row['current']), 'approved': bool(row['approved']),
            'source': {'outlet': row['outlet'], 'headline': row['title'], 'url': canonical(row['url'], '')},
            'draft': json.loads(row['draft']),
        }


def export_feed(db):
    # One read snapshot keeps the status panel in sync with the exported cards.
    with db:
        db.execute('BEGIN')
        rows = db.execute(f'''SELECT r.item_id, r.revision, r.title, r.url, s.outlet,
                                     a.draft, a.approved, i.revision = r.revision AS current,
                                     r.observed_at {REPORTS}
            LEFT JOIN {ANALYSIS_JOIN}
            ORDER BY coalesce(r.published, i.first_seen) DESC, r.item_id, r.revision DESC''').fetchall()

    events, revisions = [], []
    counts = dict(pending=0, awaitingReview=0, approved=0)
    oldest = None
    for row in rows:
        state = 'approved' if row['approved'] else 'awaitingReview' if row['draft'] is not None else 'pending'
        counts[state] += 1
        if state == 'pending' and (oldest is None or row['observed_at'] < oldest):
            oldest = row['observed_at']
        if not row['current']:
            continue
        event_id = f'fixture-report-{row["item_id"]}'
        revisions.append({'eventId': event_id, 'revisionId': f'{row["item_id"]}:{row["revision"]}', 'state': state})
        headline = row['title'] or 'No headline supplied'
        draft = json.loads(row['draft']) if row['approved'] else {}
        revised = row['revision'] > 1
        events.append({
            'id': event_id,
            'title': '[Fictional] ' + headline,
            'place': draft.get('place', 'Not established'),
            'question': draft.get('question', 'What can be checked in the original source?'),
            'summary': draft.get('summary', 'Fictional source metadata only; analysis is not approved for this revision.'),
            'sources': [{'outlet': row['outlet'], 'report': draft.get('report', 'Source headline: ' + headline),
                         'url': canonical(row['url'], '')}],
            'branches': draft.get('branches', []),
            'bridge': draft.get('bridge', ''),
            'updateTitle': 'New report revision' if revised else '',
            'update': 'The collector recorded a new revision of this report.' if revised else '',
            'updateScope': 'Source metadata only; not evidence of a change in the event.' if revised else '',
        })
    return {
        'events': events,
        'status': {
            'mode': 'fixture', 'publicationEnabled': False, 'automaticMerges': False,
            'totalRevisions': len(rows), 'counts': counts, 'oldestPendingObservedAt': oldest,
            'currentRevisions': revisions,
        },
    }


def revision_id(value):
    if re.fullmatch(r'[1-9][0-9]{0,18}:[1-9][0-9]{0,18}', value):
        key = tuple(map(int, value.split(':')))
        if max(key) < 2**63:
            return key
    raise argparse.ArgumentTypeError('expected a revision ID such as 1:1')


def validate_output(path, db_path):
    for suffix in ('', '-journal', '-wal', '-shm'):
        protected = db_path.with_name(db_path.name + suffix)
        if path.resolve() == protected or (path.exists() and protected.exists() and path.samefile(protected)):
            raise ValueError('output must not overwrite the collector database or its sidecars')


def write_result(result, path):
    data = json.dumps(result, ensure_ascii=True, indent=2) + '\n'
    if path is None:
        sys.stdout.write(data)
        return
    # Replace atomically so the operator panel never reads a partial JSON document.
    stream = NamedTemporaryFile(dir=path.parent, suffix='.json', delete=False, mode='w', encoding='utf-8')
    staged = Path(stream.name)
    try:
        with stream:
            stream.write(data)
        staged.replace(path)
    finally:
        staged.unlink(missing_ok=True)


def main(argv=None):
    cli = argparse.ArgumentParser(description=__doc__.splitlines()[0], allow_abbrev=False)
    cli.add_argument('--db', type=Path, required=True, help='existing collector SQLite database')
    cli.add_argument('--fixture', action='store_true', required=True, help='explicit offline fixture mode')
    cli.add_argument('--output', type=Path, help='atomic feed JSON export (default: stdout)')
    cli.add_argument('--limit', type=int, default=100, help='maximum drafts to process per pass (default: 100)')
    action = cli.add_mutually_exclusive_group()
    action.add_argument('--export-only', action='store_true', help='export without processing drafts')
    action.add_argument('--approve', type=revision_id, help='approve an existing current draft and export')
    action.add_argument('--review', type=revision_id, help='inspect one draft on stdout, not a feed export')
    args = cli.parse_args(argv)
    if not 1 <= args.limit <= 1000:
        cli.error('--limit must be between 1 and 1000')
    if args.review and args.output:
        cli.error('--review writes private draft JSON to stdout only')
    try:
        db_path = args.db.resolve(strict=True)
        if args.output is not None:
            validate_output(args.output, db_path)
        with closing(sqlite3.connect(db_path.as_uri() + '?mode=rw', uri=True)) as db:
            db.row_factory = sqlite3.Row
            db.execute('PRAGMA foreign_keys = ON')
            sync_queue(db)
            if args.review:
                result = revision_action(db, args.review, approve=False)
            else:
                if args.approve:
                    revision_action(db, args.approve, approve=True)
                elif not args.export_only:
                    process(db, args.limit)
                result = export_feed(db)
        write_result(result, args.output)
    except (OSError, ValueError, sqlite3.Error) as error:
        print(f'Analysis stopped: {error}', file=sys.stderr)
        return 1
    return 0


if __name__ == '__main__':
    sys.exit(main())
