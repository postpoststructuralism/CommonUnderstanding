import json
import os
import shutil
import sqlite3
import subprocess
import sys
import tempfile
import unittest
from contextlib import closing
from pathlib import Path
from unittest.mock import patch

import analysis

ROOT = Path(__file__).resolve().parent


class AnalysisTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(dir=Path.cwd())
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name)
        shutil.copytree(ROOT / 'fixtures', self.folder / 'fixtures')
        self.db = self.folder / 'fixture with space.sqlite'
        self.output = self.folder / 'feed.json'
        self.collect()

    def cli(self, script, *args, expected=0):
        # Remove inherited credentials even for subprocess tests; no mode uses them.
        env = {k: v for k, v in os.environ.items() if k.upper() in ('PATH', 'SYSTEMROOT')}
        result = subprocess.run([sys.executable, '-B', ROOT / script, '--db', self.db, *args],
                                capture_output=True, text=True, timeout=15, env=env, cwd=self.folder)
        self.assertEqual(result.returncode, expected, result.stdout + result.stderr)
        return result

    def collect(self):
        self.cli('collector.py', '--once', '--catalog', self.folder / 'fixtures' / 'catalog.csv')

    def feed(self, *args):
        self.cli('analysis.py', '--fixture', '--output', self.output, *args)
        return json.loads(self.output.read_text(encoding='utf-8'))

    def test_bounded_processing_resumes_and_never_merges_identical_headlines(self):
        pending = self.feed('--export-only')
        self.assertEqual(pending['status']['counts'], dict(pending=4, awaitingReview=0, approved=0))
        self.assertIsNotNone(pending['status']['oldestPendingObservedAt'])
        self.assertEqual(self.feed('--limit', '1')['status']['counts']['pending'], 3)
        self.collect()
        finished = self.feed()
        self.assertEqual(finished['status']['counts'], dict(pending=0, awaitingReview=4, approved=0))
        self.assertIsNone(finished['status']['oldestPendingObservedAt'])
        same_title = [e for e in finished['events'] if 'Luma Junction' in e['title'] and 'bus' in e['title']]
        self.assertEqual(len(same_title), 2)
        self.assertNotEqual(same_title[0]['id'], same_title[1]['id'])
        self.assertNotEqual(same_title[0]['sources'][0]['url'], same_title[1]['sources'][0]['url'])
        for event in finished['events']:
            self.assertEqual(set(event), {'id', 'title', 'place', 'question', 'summary', 'sources', 'branches',
                                          'bridge', 'updateTitle', 'update', 'updateScope'})
            self.assertEqual(event['branches'], [])
            self.assertEqual(len(event['sources']), 1)
            self.assertTrue(event['sources'][0]['report'].startswith('Source headline: '))
        self.assertFalse(finished['status']['publicationEnabled'])
        self.assertEqual(self.feed(), finished)

    def test_approval_is_exact_and_correction_hides_superseded_analysis(self):
        original = self.feed()
        event_id = next(e['id'] for e in original['events'] if e['sources'][0]['url'] == 'https://local.example.org/bus')
        key = next(r['revisionId'] for r in original['status']['currentRevisions'] if r['eventId'] == event_id)
        review = json.loads(self.cli('analysis.py', '--fixture', '--review', key).stdout)
        self.assertFalse(review['approved'])
        self.assertNotIn(review['draft']['bridge'], json.dumps(original))

        approved = self.feed('--approve', key)
        event = next(e for e in approved['events'] if e['id'] == event_id)
        self.assertEqual(event['bridge'], review['draft']['bridge'])
        self.assertEqual(event['sources'][0]['report'], review['draft']['report'])
        self.assertEqual(approved['status']['counts']['approved'], 1)

        xml = self.folder / 'fixtures' / 'local.xml'
        xml.write_text(xml.read_text(encoding='utf-8').replace('weekday bus lane', 'Sunday bus lane'), encoding='utf-8')
        self.collect()
        corrected = self.feed()
        event = next(e for e in corrected['events'] if e['id'] == event_id)
        self.assertIn('Sunday bus lane', event['sources'][0]['report'])
        self.assertIn('Source metadata only', event['updateScope'])
        self.assertEqual(event['bridge'], '')
        self.assertEqual(corrected['status']['totalRevisions'], 5)
        state = next(r for r in corrected['status']['currentRevisions'] if r['eventId'] == event_id)
        self.assertEqual(state['revisionId'], key.replace(':1', ':2'))
        self.assertEqual(state['state'], 'awaitingReview')
        self.assertIn('superseded', self.cli('analysis.py', '--fixture', '--approve', key, expected=1).stderr)
        historical = json.loads(self.cli('analysis.py', '--fixture', '--review', key).stdout)
        self.assertFalse(historical['current'])
        self.assertTrue(historical['approved'])

    def test_interruption_preserves_queue_and_completed_work(self):
        analyzer = analysis.fixture_draft
        with patch.object(analysis, 'fixture_draft', side_effect=[analyzer(''), KeyboardInterrupt]), \
                self.assertRaises(KeyboardInterrupt):
            analysis.main(['--db', str(self.db), '--fixture', '--output', str(self.output)])
        self.assertFalse(self.output.exists())
        self.assertEqual(self.feed('--export-only')['status']['counts'], dict(pending=3, awaitingReview=1, approved=0))
        self.assertEqual(self.feed()['status']['counts'], dict(pending=0, awaitingReview=4, approved=0))

    def test_refuses_non_fixture_databases_and_does_not_clobber_inputs(self):
        result = self.cli('analysis.py', '--fixture', '--output', self.db, expected=1)
        self.assertIn('must not overwrite', result.stderr)
        with closing(sqlite3.connect(self.db)) as db, db:
            db.execute("UPDATE pilot_sources SET decision = 'approved' WHERE id = 'local'")
        result = self.cli('analysis.py', '--fixture', '--output', self.output, expected=1)
        self.assertIn('fixture-only', result.stderr)
        self.assertFalse(self.output.exists())
        with closing(sqlite3.connect(self.db)) as db:
            self.assertIsNone(db.execute("SELECT name FROM sqlite_master WHERE name='pilot_report_analysis'").fetchone())


if __name__ == '__main__':
    unittest.main()
