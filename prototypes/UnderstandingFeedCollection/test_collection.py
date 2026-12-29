import csv
import json
import shutil
import sqlite3
import subprocess
import sys
import tempfile
import unittest
from contextlib import closing
from pathlib import Path

import collector
from report import review_summary

ROOT = Path(__file__).resolve().parent


class CollectionTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        shutil.copytree(ROOT / 'fixtures', self.folder / 'fixtures')
        self.files = ['--db', 'local.sqlite', '--pairs', 'pairs.csv']

    def run_cli(self, command, *options, expected=0):
        result = subprocess.run([sys.executable, '-B', ROOT / command, *self.files, *options],
                                cwd=self.folder, capture_output=True, text=True, timeout=15)
        self.assertEqual(result.returncode, expected, result.stdout + result.stderr)
        return result.stdout

    def poll(self, expected=0):
        return self.run_cli('collector.py', '--catalog', 'fixtures/catalog.csv', '--once', expected=expected)

    def test_pending_publishers_never_enter_live_queue(self):
        self.assertFalse(collector.catalog(ROOT / 'candidates.csv', True))
        self.assertFalse(collector.catalog(ROOT / 'fixtures' / 'catalog.csv', True))
        self.assertFalse(collector.catalog(ROOT / 'candidates.csv', False))

    def test_external_news_sources_are_registered_but_not_queued(self):
        roster = ROOT / 'owner-seed.csv'
        with roster.open(encoding='utf-8', newline='') as stream:
            registered = {row['id']: row for row in csv.DictReader(stream)}
        ids = {'al-jazeera-english', 'bbc-world', 'guardian-world', 'cbc', 'dw', 'france24',
               'google-news-reuters', 'google-news-ap'}
        self.assertTrue(ids <= registered.keys())
        self.assertFalse(ids & collector.catalog(roster, live=True).keys())
        self.assertFalse(ids & collector.catalog(roster, live=False).keys())

    def test_brazil_feed_ingests_articles_without_attachment_entries(self):
        from unittest.mock import patch

        row = collector.catalog(ROOT / 'owner-seed.csv', True)['brazil-environment']
        base = 'https://www.gov.br/mma/pt-br/noticias'
        feed = f'''<rss><channel>
            <item><title>Press release</title><link>{base}/article</link></item>
            <item><title>Attachment</title><link>{base}/article/photo/view</link></item>
            <item><title>Other</title><link>https://example.com/article</link></item>
            </channel></rss>'''.encode()
        with closing(sqlite3.connect(':memory:')) as db, patch.object(collector, 'fetch', return_value=(feed, '200', None, None)):
            db.row_factory = sqlite3.Row
            db.executescript(collector.SCHEMA)
            self.assertTrue(collector.poll(db, row, self.folder, True, set()))
            self.assertEqual([item['url'] for item in db.execute('SELECT url FROM pilot_items')], [f'{base}/article'])

    def test_public_domain_review_limits_collection_to_licensed_section(self):
        from unittest.mock import patch

        row = collector.catalog(ROOT / 'owner-seed.csv', True)['public-domain-review']
        base = 'https://publicdomainreview.org'
        feed = f'''<rss><channel>
            <item><title>Collection</title><link>{base}/collection/work/</link></item>
            <item><title>Essay</title><link>{base}/essay/exception/</link></item>
            </channel></rss>'''.encode()
        with closing(sqlite3.connect(':memory:')) as db, patch.object(collector, 'fetch', return_value=(feed, '200', None, None)):
            db.row_factory = sqlite3.Row
            db.executescript(collector.SCHEMA)
            self.assertTrue(collector.poll(db, row, self.folder, True, set()))
            self.assertEqual([item['url'] for item in db.execute('SELECT url FROM pilot_items')], [f'{base}/collection/work/'])

    def test_feed_replay_and_correction(self):
        self.poll()
        data = json.loads(self.run_cli('report.py'))
        self.assertIsNone(data['sample']['precision'])
        self.assertGreater(data['sample']['unreviewed'], 0)
        self.assertEqual(data['health']['sources_checked_in_all_seven_windows'], 0)
        for source in data['health']['sources'].values():
            self.assertEqual(source['items'], 2)
            self.assertEqual(source['successful_checks'], 1)
        pairs = self.folder / 'pairs.csv'
        with pairs.open(encoding='utf-8', newline='') as stream:
            rows = list(csv.DictReader(stream))
        match = next(row for row in rows if float(row['score']) == 1)
        match['decision'] = 'same'
        with pairs.open('w', encoding='utf-8', newline='') as stream:
            writer = csv.DictWriter(stream, fieldnames=match.keys())
            writer.writeheader()
            writer.writerows(rows)
        self.poll()
        self.assertEqual(json.loads(self.run_cli('report.py'))['sample']['reviewed'], 1)
        xml = self.folder / 'fixtures' / 'local.xml'
        xml.write_text(xml.read_text().replace('weekday bus lane', 'Sunday bus lane'))
        with closing(sqlite3.connect(self.folder / 'local.sqlite')) as db:
            db.execute('UPDATE pilot_sources SET next_check=NULL')
            db.commit()
            self.poll()
            self.assertEqual(db.execute('SELECT count(*) FROM pilot_items').fetchone()[0], 4)
            self.assertEqual(db.execute('SELECT count(*) FROM pilot_revisions').fetchone()[0], 5)
        self.assertEqual(json.loads(self.run_cli('report.py'))['sample']['reviewed'], 0)

    def test_simulated_live_poll_respects_due_time_and_preserves_last_new(self):
        from unittest.mock import patch
        catalog = self.folder / 'fixtures' / 'catalog.csv'
        row = collector.catalog(catalog, False)['local']
        row.update(decision='approved', feed_url='https://local.example.org/feed',
                   terms_url='https://local.example.org/terms', reviewer='fixture', reviewed_on='2026-01-01')
        data = (catalog.parent / 'local.xml').read_bytes()
        responses = [(data, '200', 'v1', None), (None, '304', 'v1', None),
                     collector.PollError(429, '7200')]
        with closing(sqlite3.connect(':memory:')) as db, patch.object(collector, 'fetch', side_effect=responses) as fetch:
            db.row_factory = sqlite3.Row
            db.executescript(collector.SCHEMA)

            def attempt():
                return collector.poll(db, row, catalog.parent, True, set())

            self.assertTrue(attempt())
            self.assertIsNone(attempt())
            self.assertEqual(fetch.call_count, 1)
            first = db.execute('SELECT last_new FROM pilot_sources').fetchone()[0]
            for outcome in (True, False):
                db.execute('UPDATE pilot_sources SET next_check=NULL')
                db.commit()
                self.assertEqual(attempt(), outcome)
            state = db.execute('SELECT * FROM pilot_sources').fetchone()
            self.assertEqual(state['last_new'], first)
            self.assertEqual(state['failures'], 1)
            self.assertEqual(state['etag'], 'v1')
            delay = db.execute('SELECT (julianday(next_check)-julianday(max(checked_at)))*86400 FROM pilot_sources, pilot_checks').fetchone()[0]
            self.assertGreaterEqual(delay, 7199)

    def test_bad_feed_does_not_hide_good_feed(self):
        (self.folder / 'fixtures' / 'local.xml').write_text('<broken>')
        self.poll(expected=1)
        sources = json.loads(self.run_cli('report.py'))['health']['sources']
        self.assertEqual(sources['local']['failures'], 1)
        self.assertEqual(sources['radio']['items'], 2)

    def test_precision_excludes_near_misses_and_blank_decisions(self):
        rows = [dict(left_id='1', right_id=str(i), score=score, decision=label)
                for i, (score, label) in enumerate([(1, 'same'), (.8, 'different'),
                                                   (.79, 'same'), (1, '')], 2)]
        sample = review_summary(rows, .8)
        self.assertEqual(sample['precision'], .5)
        self.assertEqual(sample['missed_matches_in_sample'], 1)
        with self.assertRaises(ValueError):
            review_summary(rows + [rows[0]], .8)


if __name__ == '__main__':
    unittest.main()
