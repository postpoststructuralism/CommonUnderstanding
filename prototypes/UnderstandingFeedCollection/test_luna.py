import io
import json
import sqlite3
import unittest
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing, redirect_stderr, redirect_stdout
from datetime import UTC, datetime
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import MagicMock, patch

import collector
import luna


def response(**changes):
    return {
        'model': 'gpt-6-luna',
        'usage': {'prompt_tokens': 12, 'completion_tokens': 20, 'total_tokens': 32,
                  'completion_tokens_details': {'reasoning_tokens': 15}},
        'choices': [{'finish_reason': 'stop', 'message': {'content': 'Private draft'}}],
        **changes,
    }


class LunaTests(unittest.TestCase):
    def test_cleared_excerpt_creates_private_structured_digest_on_the_same_budget_ledger(self):
        from datetime import timedelta
        import digest

        key = '2:1:' + 'a' * 64
        expiry = (datetime.now(UTC) + timedelta(days=1)).isoformat()
        payload = dict(topic='infrastructure', event='Park proposal', framing='Local access',
                       observations=[dict(kind='claim', text='The council proposed a park', attribution='Council')])
        with closing(self.db()) as db, db:
            db.execute("UPDATE pilot_items SET source_id='allowed', revision_hash=? WHERE id=2", ('a' * 64,))
            db.execute('UPDATE pilot_revisions SET revision_hash=? WHERE item_id=2', ('a' * 64,))
        with closing(self.db()) as db, patch.object(luna, 'request', return_value=response(choices=[
                dict(finish_reason='stop', message=dict(content=json.dumps(payload)))])) as request:
            config = luna.Config('demo.openai.azure.com', 'gpt-6-luna', 100000, 500000, 4096, 'test')
            completed, outcome = luna.process(db, config, ['allowed'], 'key', 2, json.dumps([key]),
                                              digests=True, excerpts={key: ('Cleared source excerpt', expiry, 'digest-hash')})
            self.assertEqual((completed, outcome), (1, 'idle'))
            self.assertEqual(request.call_args.kwargs['excerpt'], 'Cleared source excerpt')
            entry = db.execute('SELECT scope, payload FROM pilot_digests').fetchone()
            self.assertEqual(entry['scope'], 'excerpt')
            self.assertEqual(digest.structured(entry['payload']), payload)
        row, = self.ledger()
        self.assertEqual(row['charged'], 12 * 100000 + 20 * 500000)
        self.assertNotIn('Cleared source excerpt', row['draft'])

    def test_revision_permission_excludes_changed_report(self):
        permissions = self.path.with_suffix('.json')
        permissions.write_text(json.dumps(['1:1:' + 'a' * 64]), encoding='utf-8')
        with patch.object(luna, 'request') as request:
            self.assertIn('status=idle', self.cli(self.args + ['--permitted-revisions', str(permissions)])[1])
            request.assert_not_called()

    def setUp(self):
        folder = TemporaryDirectory(dir=Path.cwd())
        self.addCleanup(folder.cleanup)
        self.path = Path(folder.name) / 'collector.sqlite'
        with closing(self.db()) as db, db:
            db.executescript(collector.SCHEMA)
            db.executemany('''INSERT INTO pilot_sources(id, decision, reviewer, reviewed_on, feed_url, terms_url)
                              VALUES (?, ?, 'reviewer', '2025-01-01', 'https://example.org/feed',
                                      'https://example.org/terms')''',
                           [('allowed', 'approved'), ('other', 'approved'), ('local', 'fixture')])
            self.add_item(db, 1, 'allowed', 'Council proposes a new park')
            self.add_item(db, 2, 'other', 'Source not opted in')
            self.add_item(db, 3, 'local', 'Fixture must not be sent')
            db.execute("UPDATE pilot_revisions SET title = 'Superseded headline' WHERE item_id = 1")
            db.execute("INSERT INTO pilot_revisions VALUES (1, 2, '2025-01-02', 'Council proposes a new park',"
                       " 'https://example.org/private-path', 'private-credit', NULL, 'revision-two')")
            db.execute("UPDATE pilot_items SET revision = 2 WHERE id = 1")
        self.args = ['--db', str(self.path), '--allow-source', 'allowed', '--endpoint',
                     'https://demo.openai.azure.com/', '--deployment', 'verified-luna-deployment',
                     '--input-rate', '1.125', '--output-rate', '3.75', '--input-token-ceiling', '4096',
                     '--pricing-reference', 'operator quote 123', '--confirm-verified-config']

    def db(self):
        db = sqlite3.connect(self.path)
        db.row_factory = sqlite3.Row
        return db

    def add_item(self, db, item, source, title='Another headline'):
        db.execute('INSERT INTO pilot_items(id, source_id, revision) VALUES (?, ?, 1)', (item, source))
        db.execute("INSERT INTO pilot_revisions VALUES (?, 1, '2025-01-02', ?, 'https://example.org/report',"
                   " 'publisher credit', NULL, 'revision-one')", (item, title))

    def ledger(self):
        with closing(self.db()) as db:
            return db.execute('SELECT * FROM pilot_luna_attempts ORDER BY item_id, revision').fetchall()

    def cli(self, args=None):
        output = io.StringIO()
        with patch.dict(luna.os.environ, {'AZURE_OPENAI_API_KEY': 'private-key'}), redirect_stdout(output), \
                redirect_stderr(output):
            code = luna.main(self.args if args is None else args)
        return code, output.getvalue()

    def test_headline_only_request_and_private_reconciled_draft(self):
        connection = MagicMock()
        reply = connection.getresponse.return_value.__enter__.return_value
        reply.status = 200
        reply.read.return_value = json.dumps(response()).encode()

        def check_reservation(*args, **kwargs):
            entry, = self.ledger()  # Read from another connection before dispatch returns.
            self.assertEqual(entry['state'], 'reserved')
            self.assertEqual(entry['charged'], 4096 * 1_125_000 + 512 * 3_750_000)

        connection.request.side_effect = check_reservation
        with patch.object(luna.http.client, 'HTTPSConnection', return_value=connection) as transport:
            self.assertEqual(self.cli(), (0, 'Luna: 1 internal draft(s); status=idle.\n'))
            self.assertIn('status=idle', self.cli()[1])
        transport.assert_called_once_with('demo.openai.azure.com', timeout=30)
        method, path, body, headers = connection.request.call_args.args
        self.assertEqual((method, path), ('POST', '/openai/v1/chat/completions'))
        self.assertEqual(headers['api-key'], 'private-key')
        payload = json.loads(body)
        self.assertEqual(payload['model'], 'verified-luna-deployment')
        self.assertEqual(payload['max_completion_tokens'], 512)
        developer, user = payload['messages']
        self.assertEqual(developer['role'], 'developer')
        self.assertEqual(json.loads(user['content']), {'headline': 'Council proposes a new park'})
        entry, = self.ledger()
        self.assertEqual((entry['item_id'], entry['revision'], entry['revision_hash']), (1, 2, 'revision-two'))
        self.assertEqual((entry['state'], entry['scope'], entry['draft']), ('draft', 'headline-only', 'Private draft'))
        self.assertEqual(entry['charged'], 12 * 1_125_000 + 20 * 3_750_000)
        with closing(self.db()) as db:
            self.assertFalse(db.execute("SELECT 1 FROM sqlite_master WHERE name='pilot_report_analysis'").fetchone())

    def test_fail_closed_config_and_source_permissions(self):
        with patch.object(luna, 'request') as request:
            invalid_endpoints = ('http://demo.openai.azure.com', 'https://demo.openai.azure.com.attacker.com',
                                 'https://demo.openai.azure.com@other.example',
                                 'https://demo.openai.azure.com/path', 'https://demo.openai.azure.com:444',
                                 'https://openai.azure.com', 'https://demo.openai.azure.com?')
            for endpoint in invalid_endpoints:
                args = self.args.copy()
                args[args.index('--endpoint') + 1] = endpoint
                with self.subTest(endpoint=endpoint), self.assertRaises(SystemExit):
                    self.cli(args)
            for option in ('--deployment', '--input-rate', '--output-rate', '--input-token-ceiling', '--allow-source',
                           '--confirm-verified-config'):
                index = self.args.index(option)
                with self.subTest(option=option), self.assertRaises(SystemExit):
                    self.cli(self.args[:index] + self.args[index + (1 if index == len(self.args) - 1 else 2):])
            for source in ('local', 'unknown'):
                with self.subTest(source=source):
                    self.assertEqual(self.cli([*self.args, '--allow-source', source])[0], 1)
            request.assert_not_called()
        self.assertEqual(self.ledger(), [])

    def test_failures_are_not_retried_and_cap_defers_until_next_month(self):
        with closing(self.db()) as db, db:
            self.add_item(db, 4, 'allowed')
        args = [*self.args, '--input-rate', '6103.515156', '--output-rate', '0.000002']
        with patch.object(luna, 'utc_now', return_value=datetime(2026, 12, 1, tzinfo=UTC)) as clock, \
                patch.object(luna, 'request', side_effect=[TimeoutError('private'), response()]) as request:
            self.assertEqual(self.cli(args), (1, 'Luna: 0 internal draft(s); status=failed.\n'))
            self.assertIn('status=deferred', self.cli(args)[1])
            entry, = self.ledger()
            self.assertEqual(entry['charged'], entry['maximum'])
            self.assertLessEqual(entry['charged'], luna.CAP)
            clock.return_value = datetime(2027, 1, 1, tzinfo=UTC)
            self.assertIn('1 internal draft', self.cli(args)[1])
            self.assertEqual(request.call_count, 2)
        first, next_month = self.ledger()
        self.assertEqual((first['item_id'], first['month'], next_month['item_id'], next_month['month']),
                         (1, '2026-12', 4, '2027-01'))

    def test_concurrent_workers_share_cap_exactly_and_do_not_resend_interrupted_work(self):
        with closing(self.db()) as db, db:
            self.add_item(db, 4, 'allowed')
        config = luna.Config('demo.openai.azure.com', 'luna', luna.CAP - 512, 1, 1, 'quote')

        def run():
            with closing(self.db()) as db:
                try:
                    return luna.process(db, config, ['allowed'], 'private-key', 1)
                except KeyboardInterrupt:
                    return 'interrupted'

        with patch.object(luna, 'request', side_effect=KeyboardInterrupt) as request:
            with ThreadPoolExecutor(2) as pool:
                outcomes = list(pool.map(lambda _: run(), range(2)))
            self.assertCountEqual(outcomes, ['interrupted', (0, 'deferred')])
            self.assertEqual(run(), (0, 'deferred'))
            request.assert_called_once()
        entry, = self.ledger()
        self.assertEqual((entry['charged'], entry['state']), (luna.CAP, 'reserved'))

    def test_provider_bound_violation_halts_later_work(self):
        with closing(self.db()) as db, db:
            self.add_item(db, 4, 'allowed')
        bad_usage = {'prompt_tokens': 4097, 'completion_tokens': 20, 'total_tokens': 4117}
        with patch.object(luna, 'request', return_value=response(usage=bad_usage)) as request:
            self.assertEqual(self.cli(), (1, 'Luna: 0 internal draft(s); status=bound_violation.\n'))
            self.assertIn('ledger halted', self.cli()[1])
            request.assert_called_once()
        entry, = self.ledger()
        self.assertIsNone(entry['draft'])
        self.assertEqual(entry['charged'], entry['maximum'])

    def test_redirect_never_followed(self):
        connection = MagicMock()
        reply = connection.getresponse.return_value.__enter__.return_value
        reply.status = 307
        with patch.object(luna.http.client, 'HTTPSConnection', return_value=connection) as transport:
            self.assertEqual(self.cli()[0], 1)
        transport.assert_called_once()
        connection.request.assert_called_once()
        reply.read.assert_not_called()


if __name__ == '__main__':
    unittest.main()
