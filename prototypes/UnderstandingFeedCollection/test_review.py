import csv
import json
import sqlite3
import subprocess
import sys
import unittest
from contextlib import closing, redirect_stderr
from io import StringIO
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch

import collector
import luna
import review
from export_demo import export


class ReviewTests(unittest.TestCase):
    def setUp(self):
        directory = TemporaryDirectory(dir=Path.cwd())
        self.addCleanup(directory.cleanup)
        self.folder = Path(directory.name)
        self.db = self.folder / 'private feed.sqlite'
        self.catalog = self.folder / 'current.csv'
        self.reviews = self.folder / 'reviews.json'
        self.key = '1:2:' + 'a' * 64
        self.old_key = '1:1:' + 'b' * 64
        self.current = {'credit': 'Explicit credit', 'licenseUrl': 'https://example.org/license'}
        self.original = {self.old_key: {'credit': 'Earlier review', 'licenseUrl': 'https://example.org/terms'}}
        self.reviews.write_text(json.dumps(self.original), encoding='utf-8')
        self.write_catalog()
        with self.connect() as db, db:
            db.executescript(collector.SCHEMA)
            db.execute("INSERT INTO pilot_sources(id, outlet, decision, feed_url) VALUES"
                       " ('a', 'Outlet', 'approved', 'https://example.org/feed')")
            db.execute('''INSERT INTO pilot_items(id, source_id, revision, revision_hash, title, url, first_seen)
                VALUES (1, 'a', 2, ?, 'Current headline', 'https://example.org/1', '2026-01-01')''',
                       (self.key.split(':')[-1],))

    def connect(self):
        return closing(sqlite3.connect(self.db))

    def write_catalog(self, decision='approved', feed_url='https://example.org/feed'):
        with self.catalog.open('w', newline='', encoding='utf-8') as stream:
            writer = csv.DictWriter(stream, collector.COLUMNS)
            writer.writeheader()
            writer.writerow(dict(id='a', outlet='Outlet', feed_url=feed_url, decision=decision,
                                 reviewer='operator', reviewed_on='2026-01-01',
                                 terms_url='https://example.org/terms'))

    def arguments(self, *args, reviews=None):
        return ['--db', str(self.db), '--catalog', str(self.catalog),
                '--reviews', str(reviews or self.reviews), *args]

    def cli(self, *args, expected=0, reviews=None):
        result = subprocess.run([sys.executable, '-B', str(Path(review.__file__).resolve()),
                                 *self.arguments(*args, reviews=reviews)],
                                capture_output=True, text=True, timeout=10, cwd=self.folder)
        self.assertEqual(result.returncode, expected, result.stderr)
        return result

    def clearance(self, *args, key=None, credit=None, license_url=None):
        return ('approve', key or self.key, '--credit', self.current['credit'] if credit is None else credit,
                '--license-url', self.current['licenseUrl'] if license_url is None else license_url, *args)

    def stored(self):
        return json.loads(self.reviews.read_text(encoding='utf-8'))

    def test_listing_exact_draft_status_without_exposing_or_reusing_model_text(self):
        def report():
            result = self.cli('list')
            self.assertNotIn('private model text', result.stdout)
            listing = json.loads(result.stdout)
            self.assertEqual(len(listing['reports']), 1)
            return listing['reports'][0]

        self.assertFalse(report()['draftAvailable'])
        with self.connect() as db, db:
            db.executescript(luna.SCHEMA)
            db.execute('''INSERT INTO pilot_luna_attempts(item_id, revision, revision_hash, source_id,
                reserved_at, month, endpoint, deployment, pricing_reference, input_rate, output_rate,
                input_ceiling, output_ceiling, maximum, charged, state, draft)
                VALUES (1, 2, ?, 'a', '', '', '', '', '', 1, 1, 1, 1, 1, 1, 'draft', 'private model text')''',
                       ('c' * 64,))
        self.assertFalse(report()['draftAvailable'])
        with self.connect() as db, db:
            db.execute('UPDATE pilot_luna_attempts SET revision_hash = ?', (self.key.split(':')[-1],))
        entry = report()
        self.assertEqual(entry['key'], self.key)
        self.assertTrue(entry['draftAvailable'])
        self.assertEqual(entry['reviewStatus'], 'unreviewed')
        self.assertEqual(json.loads(self.cli('draft', self.key).stdout)['draft'], 'private model text')
        self.assertNotIn('private model text', self.cli('draft', self.old_key, expected=1).stdout)
        self.assertEqual(self.stored(), self.original)
        self.cli(*self.clearance())
        self.assertEqual(self.stored(), {**self.original, self.key: self.current})
        self.assertEqual(report()['reviewStatus'], 'approved')

    def test_approval_matches_export_schema_and_revocation_works_for_stale_keys(self):
        self.cli(*self.clearance('--reviewed-summary', 'Checked summary', '--reviewed-question', 'What is known?'))
        with self.connect() as db, db:
            db.row_factory = sqlite3.Row
            cards = export(db, collector.catalog(self.catalog, True), self.stored())['events']
            self.assertEqual([card['reviewedSummary'] for card in cards], ['Checked summary'])
            self.assertEqual(cards[0]['reviewedQuestion'], 'What is known?')
            self.assertEqual(cards[0]['sources'][0]['credit'], 'Explicit credit')
            db.execute('UPDATE pilot_items SET revision = 3')
        self.catalog.unlink()
        self.cli('revoke', self.key)
        self.assertEqual(self.stored(), {**self.original, self.key: None})
        self.cli('revoke', self.old_key)
        self.assertEqual(self.stored(), {self.key: None, self.old_key: None})

    def test_rejects_stale_keys_ineligible_sources_and_missing_rights_without_changes(self):
        for args in (self.clearance(key=self.old_key), self.clearance(key='1:2:' + '0' * 64),
                     self.clearance(credit='  '), self.clearance(license_url='https://user@example.org/terms'),
                     self.clearance(license_url='http://example.org/terms'),
                     self.clearance('--reviewed-summary', 'x' * 2001)):
            with self.subTest(args=args):
                self.cli(*args, expected=1)
        self.cli('approve', self.key, '--license-url', self.current['licenseUrl'], expected=2)
        self.write_catalog(feed_url='https://example.org/moved')
        self.cli(*self.clearance(), expected=1)
        self.write_catalog(decision='pending')
        self.cli(*self.clearance(), expected=1)
        self.write_catalog()
        with self.connect() as db, db:
            db.execute("UPDATE pilot_sources SET decision = 'fixture'")
        self.cli(*self.clearance(), expected=1)
        self.assertEqual(self.stored(), self.original)

    def test_grouping_requires_an_explicit_pair_and_a_slug(self):
        for flags in (('--event-key', 'my-event'), ('--event-title', 'My event'),
                      ('--event-key', 'Not A Slug', '--event-title', 'My event'),
                      ('--event-key', 'my-event', '--event-title', '  ')):
            with self.subTest(flags=flags):
                self.cli(*self.clearance(*flags), expected=1)
        self.assertEqual(self.stored(), self.original)
        self.cli(*self.clearance('--event-key', 'my-event-2', '--event-title', 'My event'))
        self.assertEqual(self.stored(), {**self.original, self.key: {
            **self.current, 'eventKey': 'my-event-2', 'eventTitle': 'My event'}})
        self.assertEqual(json.loads(self.cli('list').stdout)['reports'][0]['reviewStatus'], 'approved')

    def test_refuses_unsafe_files_and_preserves_original_on_replace_failure(self):
        for path in (self.db, self.catalog, self.folder / 'missing.json'):
            self.cli(*self.clearance(), reviews=path, expected=1)
        original = self.reviews.read_bytes()
        lock = self.reviews.with_suffix('.json.lock')
        lock.touch()
        self.cli(*self.clearance(), expected=1)
        lock.unlink()
        files = set(self.folder.iterdir())
        with patch.object(Path, 'replace', side_effect=OSError('replacement failed')), redirect_stderr(StringIO()):
            self.assertEqual(review.main(self.arguments(*self.clearance())), 1)
        self.assertEqual(self.reviews.read_bytes(), original)
        self.assertEqual(set(self.folder.iterdir()), files)
        bad = '{"duplicate": {}, "duplicate": {}}'
        self.reviews.write_text(bad, encoding='utf-8')
        self.cli(*self.clearance(), expected=1)
        self.assertEqual(self.reviews.read_text(encoding='utf-8'), bad)


if __name__ == '__main__':
    unittest.main()
