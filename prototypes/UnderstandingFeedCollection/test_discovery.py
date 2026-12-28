import io
import sqlite3
import unittest
import zipfile
from contextlib import closing
from datetime import UTC, datetime, timedelta

import discovery


class DiscoveryTests(unittest.TestCase):
    def test_domains_are_scoped_and_duplicates_and_old_references_do_not_inflate_counts(self):
        now = datetime(2026, 12, 27, 7, tzinfo=UTC)
        calls = []

        def get(name, limit):
            calls.append(name)
            if name.endswith('.txt'):
                marker = 'translation.' if 'translation' in name else ''
                return f'5000 abc http://data.gdeltproject.org/gdeltv2/20261227063000.{marker}gkg.csv.zip\n'.encode()
            data = io.BytesIO()
            with zipfile.ZipFile(data, 'w') as z:
                urls = ['https://www.dw.com/a?session=private', 'https://www.dw.com/a', 'https://dw.com.other.example/fake']
                z.writestr(name[:-4], ''.join(f'1\t20261227063000\t1\tdw.com\t{url}\t\t\tENV_CLIMATE;\tprivate data\n' for url in urls))
            return data.getvalue()

        with closing(sqlite3.connect(':memory:')) as db:
            self.assertEqual(discovery.collect(db, now, get), 0)
            self.assertEqual(discovery.collect(db, now + timedelta(minutes=15), get), 0)
            self.assertEqual(len(calls), 4)
            self.assertEqual(db.execute('SELECT url FROM indexed_reports').fetchall(), [('https://www.dw.com/a',)])
            self.assertEqual(discovery.metrics(db, now)[0]['references'], 1)
            self.assertEqual(discovery.metrics(db, now + timedelta(days=8)), [])

    def test_topic_signals_count_domains_not_articles_across_distinct_windows(self):
        now = datetime(2026, 12, 27, 12, tzinfo=UTC)
        with closing(sqlite3.connect(':memory:')) as db:
            db.execute('CREATE TABLE indexed_reports(domain, seen, themes)')
            for domain, hours in [('dw.com', 1), ('dw.com', 2), ('myjoyonline.com', 23), ('dw.com', 24), ('sbs.com.au', 48)]:
                db.execute('INSERT INTO indexed_reports VALUES (?,?,?)',
                           (domain, (now - timedelta(hours=hours)).isoformat(), 'EDUCATION;EDUCATION'))
            self.assertEqual(discovery.topic_signals(db, now)[1], dict(topic='Education', recent=2, prior=1))

    def test_untrusted_manifest_does_not_trigger_archive_request(self):
        with closing(sqlite3.connect(':memory:')) as db:
            def get(name, limit):
                self.assertTrue(name.endswith('.txt'))
                return b'https://example.org/gdeltv2/20261227063000.gkg.csv.zip'
            self.assertEqual(discovery.collect(db, datetime.now(UTC), get), 1)
            self.assertFalse(db.execute('SELECT 1 FROM indexed_reports').fetchone())
