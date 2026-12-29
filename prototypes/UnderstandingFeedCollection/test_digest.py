import json
import sqlite3
import unittest
from contextlib import closing, redirect_stdout
from datetime import UTC, datetime, timedelta
from io import StringIO
from pathlib import Path
from unittest.mock import Mock, patch

import collector
import digest


def manifest(text):
    path = Mock()
    path.stat.return_value.st_size = len(text.encode())
    path.read_text.return_value = text
    return path


class DigestTests(unittest.TestCase):
    def test_private_checks_only_use_current_substantive_event_members_and_never_copy_passages(self):
        claim = 'The council published the final schedule.'
        reports = [dict(revisionKey=key, sourceId=key, published='2026-12-28', scope=scope,
                        observations=[dict(kind='claim' if key == 'a' else 'observation', text=claim)])
                   for key, scope in [('a', 'excerpt'), ('b', 'excerpt'), ('c', 'headline'), ('d', 'excerpt')]]
        excerpts = {key: (claim + ' Private context.', '', '') for key in 'bcd'}
        checks = digest.review_checks(reports, {'event': ['a', 'b', 'c']}, excerpts)
        self.assertEqual([match['revisionKey'] for match in checks[0]['passageMatches']], ['b'])
        self.assertNotIn('Private context', json.dumps(checks))
        self.assertEqual(digest.review_checks(reports, {}, excerpts)[0]['nextCheck'], 'locate-source-passage')

    def test_event_suggestions_require_specific_overlap_and_keep_review_separate(self):
        now = datetime(2026, 12, 26, tzinfo=UTC)
        first = dict(revisionKey='first', sourceId='a', published=now.isoformat(), scope='excerpt',
                     url='https://example.org/1', topic='environment', event='Luma Junction river restoration funding')
        second = dict(first, revisionKey='second', sourceId='b', url='https://example.net/2')
        others = [dict(second, revisionKey='copy', url=first['url']),
                  dict(second, revisionKey='other-event', event='Bay Point bus lane funding'),
                  dict(second, revisionKey='headline-only', scope='headline-only'),
                  dict(second, revisionKey='stale', published=(now - timedelta(days=15)).isoformat())]
        # These variants are checked against the first report individually.
        for report in others:
            self.assertEqual(digest.suggest_pairs([first, report], {}, now), [])
        self.assertEqual(digest.suggest_pairs([first, second], {}, now),
                         [dict(left='second', right='first', score=1.0)])
        self.assertEqual(digest.suggest_pairs([first, second], {'reviewed': ['first']}, now), [])

    def test_current_permitted_digests_count_each_outlet_once_and_hide_observations(self):
        now = datetime(2026, 12, 26, tzinfo=UTC)
        key = '1:1:' + 'a' * 64
        with closing(sqlite3.connect(':memory:')) as db:
            path = manifest(json.dumps({key: dict(text='Cleared excerpt', permission='Rights record',
                                                  expiresAt=(now + timedelta(days=1)).isoformat())}))
            excerpts = digest.read_excerpts(path, now)
            self.assertEqual(digest.read_excerpts(path, now + timedelta(days=2)), {})
            db.row_factory = sqlite3.Row
            db.executescript(collector.SCHEMA)
            db.execute(digest.SCHEMA)
            db.execute("INSERT INTO pilot_sources(id, outlet, decision, feed_url, terms_url) VALUES ('a','Outlet','approved','f','t')")
            payload = json.dumps(dict(topic='science', event='An event', framing='Scope', observations=[
                dict(kind='claim', text='Private observation', attribution='Publisher')]))
            for i, scope in enumerate(('excerpt', 'headline-only', 'headline-only', 'govuk-release'), 1):
                db.execute('INSERT INTO pilot_items(id, source_id, revision, revision_hash, published) VALUES (?, ?, ?, ?, ?)',
                           (i, 'a', 2 if i == 3 else 1, 'a' * 64, now.isoformat()))
                db.execute('INSERT INTO pilot_digests VALUES (?,?,?,?,?,?,?,?)',
                           (i, 1, 'a' * 64, 'a', scope,
                            excerpts[key][1] if i == 1 else None, excerpts[key][2] if i == 1 else 'b' * 64 if i == 4 else None, payload))
            sources = {'a': dict(feed_url='f', terms_url='t')}
            permissions = {f'{i}:1:' + 'a' * 64 for i in (1, 2, 3, 4)}
            release = '4:1:' + 'a' * 64
            summary = digest.projection(db, sources, permissions, excerpts, now)
            self.assertEqual(summary['topics'], [dict(topic='science', recentOutlets=1, priorOutlets=0)])
            self.assertEqual((summary['headlineOnly'], summary['excerpt']), (1, 1))
            self.assertNotIn('Private observation', json.dumps(summary))
            self.assertEqual(digest.projection(db, sources, set(), excerpts, now)['topics'], [])
            self.assertEqual(digest.projection(db, sources, permissions, {}, now)['excerpt'], 0)
            metadata_only = {'a': {**sources['a'], 'reviewer': 'private-metadata-only'}}
            self.assertEqual(digest.projection(db, metadata_only, permissions, excerpts, now)['topics'], [])
            cleared = digest.projection(db, sources, permissions, excerpts, now, True, {release: 'b' * 64})
            self.assertEqual((cleared['headlineOnly'], cleared['excerpt']), (1, 2))
            self.assertEqual([row['revisionKey'] for row in cleared['observations'] if row['scope'] == 'govuk-release'],
                             [release])
            self.assertEqual(digest.projection(db, sources, permissions - {release}, excerpts, now, False,
                                               {release: 'b' * 64})['excerpt'], 1)
            self.assertEqual(digest.projection(db, sources, permissions, excerpts, now, False,
                                               {release: 'c' * 64})['excerpt'], 1)

    def test_private_cli_reads_optional_manifests_beside_ledger(self):
        key = '1:1:' + 'a' * 64
        db_path = Path('ledger.sqlite').absolute()
        cases = [({}, {}, None), ({'luna-events.json': '{}', 'luna-govuk-releases.json': json.dumps({key: 'b' * 64})},
                                  {'events': []}, {key: 'b' * 64})]
        for optional, expected, release_keys in cases:
            files = {'luna-permissions.json': json.dumps([key]), **optional}
            output = StringIO()
            with (self.subTest(optional=optional), redirect_stdout(output),
                  patch('sys.argv', ['digest.py', '--db', str(db_path), '--catalog', 'catalog.csv']),
                  patch.object(Path, 'resolve', return_value=db_path),
                  patch.object(Path, 'exists', lambda path: path.parent == db_path.parent and path.name in files),
                  patch.object(Path, 'stat', lambda path: manifest(files[path.name]).stat()),
                  patch.object(Path, 'read_text', lambda path, **kwargs: files[path.name]),
                  patch.object(digest.sqlite3, 'connect', return_value=Mock()) as connect,
                  patch.object(digest, 'catalog', return_value={}),
                  patch.object(digest, 'projection', return_value={'observations': []}) as project):
                digest.main()
                connect.assert_called_once_with(db_path.as_uri() + '?mode=ro', uri=True)
                self.assertEqual(project.call_args.kwargs['govuk_releases'], release_keys)
                self.assertEqual(json.loads(output.getvalue()), {'observations': [], **expected})

    def test_synthesis_requires_reviewed_current_members_and_preserves_attributed_accounts(self):
        now = datetime(2026, 12, 26, tzinfo=UTC)
        keys = {i: f'{i}:1:' + 'a' * 64 for i in range(1, 10)}
        expired = digest.read_excerpts(manifest(json.dumps({keys[4]: dict(
            text='Old excerpt', permission='Rights record', expiresAt=now.isoformat())})), now - timedelta(days=1))
        accounts = {
            1: [('claim', 'Café was open.', 'Local office'), ('claim', 'Café was open.', 'Local office')],
            2: [('claim', '  Cafe\u0301 was\nopen. ', 'Local   office'), ('claim', 'Café was closed.', 'Local office'),
                ('claim', 'Café was open.', 'Witness'), ('question', 'Café was open.', 'Local office')],
        }
        membership = digest.read_event_membership(manifest(json.dumps({
            'z-single-current': [keys[7], keys[8][:-1] + 'b'],
            'b-separate-event': [keys[8], keys[9]],
            'a-reviewed-event': [keys[i] for i in (6, 5, 4, 3, 2, 1)],
        })))
        with closing(sqlite3.connect(':memory:')) as db:
            db.row_factory = sqlite3.Row
            db.executescript(collector.SCHEMA)
            db.execute(digest.SCHEMA)
            db.executemany('INSERT INTO pilot_sources(id, outlet, decision, feed_url, terms_url) VALUES (?,?,?,?,?)',
                           [('a', 'Outlet A', 'approved', 'f1', 't'), ('b', 'Outlet B', 'approved', 'f2', 't')])
            for i in keys:
                source_id = 'b' if i == 2 else 'a'
                db.execute('INSERT INTO pilot_items(id, source_id, revision, revision_hash, url) VALUES (?, ?, ?, ?, ?)',
                           (i, source_id, 2 if i == 3 else 1, 'a' * 64, f'https://example.test/{i}'))
                payload = json.dumps(dict(topic='science', event='Same generated label', framing='Scope', observations=[
                    dict(kind=kind, text=text, attribution=attribution) for kind, text, attribution in
                    accounts.get(i, [('claim', f'Account {i}', 'Office')])]))
                expiry, excerpt_hash = expired[keys[4]][1:] if i == 4 else (None, None)
                db.execute('INSERT INTO pilot_digests VALUES (?,?,?,?,?,?,?,?)',
                           (i, 1, 'a' * 64, source_id, 'excerpt' if i == 4 else 'headline-only', expiry, excerpt_hash, payload))
            sources = {'a': dict(feed_url='f1', terms_url='t'), 'b': dict(feed_url='f2', terms_url='t')}
            current = digest.projection(db, sources, set(keys.values()) - {keys[5]}, expired, now, True)['observations']

        events = digest.synthesize(current, membership)
        self.assertEqual(events, digest.synthesize(reversed(current), {
            event: list(reversed(membership[event])) for event in reversed(membership)
        }))
        self.assertEqual(digest.synthesize(current, {}), [])
        self.assertEqual([event['eventKey'] for event in events], ['a-reviewed-event', 'b-separate-event'])
        self.assertEqual([row['text'] for row in events[1]['observations']], ['Account 8', 'Account 9'])
        rows = events[0]['observations']
        self.assertEqual([(row['kind'], row['text'], row['attribution']) for row in rows], [
            ('claim', 'Account 6', 'Office'), ('claim', 'Café was closed.', 'Local office'),
            ('claim', 'Café was open.', 'Local office'), ('claim', 'Café was open.', 'Witness'),
            ('question', 'Café was open.', 'Local office'),
        ])
        self.assertEqual([(p['revisionKey'], p['sourceId'], p['outlet'], p['url']) for p in rows[2]['provenance']], [
            (keys[1], 'a', 'Outlet A', 'https://example.test/1'), (keys[2], 'b', 'Outlet B', 'https://example.test/2'),
        ])

    def test_event_manifest_rejects_ambiguous_or_inexact_membership(self):
        key = '1:1:' + 'a' * 64
        for text in ('[]', '{"event": ["1:1"]}', '{"not an event key": []}',
                     json.dumps({'a': [key], 'b': [key]}), json.dumps({'a': [key, key]}),
                     f'{{"event": ["{key}"], "event": ["{key}"]}}'):
            with self.subTest(text=text), self.assertRaises(ValueError):
                digest.read_event_membership(manifest(text))


if __name__ == '__main__':
    unittest.main()
