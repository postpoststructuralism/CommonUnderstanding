import sqlite3
import unittest
from contextlib import closing
from datetime import UTC, datetime, timedelta
from pathlib import Path
from unittest.mock import patch

import briefs
import collector
from parse import timestamp


class EconomicReleaseTests(unittest.TestCase):
    def test_only_first_party_dated_abstracts_are_admitted(self):
        now = datetime.now(UTC)
        source = collector.catalog(Path(__file__).with_name('owner-seed.csv'), True)['ons']
        abstract = 'Aggregate UK business investment by sector following the annual revision of the national accounts.'
        paths = ['businessinvestmentintheuk2025', 'other2025', 'businessinvestmentintheuk2026']
        def entry(i, path):
            return (f'<item><title>UK investment {i}</title><link>https://www.ons.gov.uk/releases/{path}</link>'
                    f'<pubDate>Mon, 21 Dec 2020 10:45:25 GMT+0000</pubDate><description>{abstract}</description>'
                    + ('<author>External</author>' if i == 2 else '') + '</item>')
        data = ('<rss><channel>' + ''.join(entry(i, path) for i, path in enumerate(paths)) + '</channel></rss>').encode()
        with closing(sqlite3.connect(':memory:')) as db, patch.object(collector, 'fetch', return_value=(data, '200', None, None)):
            db.row_factory = sqlite3.Row
            db.executescript(collector.SCHEMA)
            self.assertTrue(collector.poll(db, source, None, True, set()))
            sources = {'ons': source}
            permitted = briefs.inputs(db, sources, now)
            self.assertEqual(len(permitted), 1)
            self.assertEqual(next(iter(permitted.values()))[0], abstract)
            self.assertFalse(briefs.inputs(db, {'ons': {**source, 'reviewer': 'private-metadata-only'}}, now))
            self.assertFalse(briefs.inputs(db, sources, now + timedelta(days=31)))
            updated = data.replace(b'Aggregate UK', b'Corrected UK')
            with patch.object(collector, 'fetch', return_value=(updated, '200', None, None)):
                for _ in range(2):
                    db.execute('UPDATE pilot_sources SET next_check=NULL')
                    db.commit()
                    self.assertTrue(collector.poll(db, source, None, True, set()))
            revised = briefs.inputs(db, sources, now)
            self.assertTrue(next(iter(revised)).startswith('1:2:'))
            self.assertFalse(set(permitted) & set(revised))

    def test_scidev_feed_date(self):
        self.assertEqual(timestamp('Mon, 21 Dec 2026 10:45:25 GMT+0000'), '2026-12-21T10:45:25+00:00')
