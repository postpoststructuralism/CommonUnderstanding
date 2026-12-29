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
            self.assertEqual(discovery.collect(db, now + timedelta(minutes=5), get), 0)
            self.assertEqual(len(calls), 4)
            self.assertEqual(discovery.collect(db, now + timedelta(minutes=15), get), 0)
            self.assertEqual(len(calls), 6)  # Recheck both listings, but skip unchanged archives.
            self.assertEqual(db.execute('SELECT url FROM indexed_reports').fetchall(), [('https://www.dw.com/a',)])
            self.assertEqual(db.execute('SELECT count(*) FROM discovery_archives').fetchone()[0], 2)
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

    def test_briefing_uses_comparable_windows_and_counts_distinct_domains(self):
        now = datetime(2026, 12, 28, 12, 7, tzinfo=UTC)
        end = now.replace(minute=0) - timedelta(minutes=15)
        panel = ['dw.com', 'myjoyonline.com', 'sbs.com.au', 'cbc.ca', 'dawn.com']
        with closing(sqlite3.connect(':memory:')) as db:
            db.execute('CREATE TABLE indexed_reports(domain, seen, themes)')
            db.execute('CREATE TABLE discovery_archives(channel, slot)')
            for day, count, active in [(0, 4, panel), (1, 2, panel[:4]), (2, 2, panel),
                                       (3, 0, panel[:2] + ['apnews.com', 'bbc.com', 'reuters.com']),
                                       (4, 0, panel)]:
                start = end - timedelta(days=day + 1)
                for i, domain in enumerate(active):
                    tags = ['GENERAL_GOVERNMENT']
                    if i < count:
                        tags.append('EDUCATION')
                    if i < (1 if day == 0 else 4):
                        tags.append('MEDICAL')
                    if i < (1 if day == 1 else 4):
                        tags.append('ENV_POLLUTION')
                    if day == 0:
                        tags.append('WB_135_TRANSPORT')
                    db.executemany('INSERT INTO indexed_reports VALUES (?,?,?)',
                                   [(domain, start.isoformat(), ';'.join(tags))] * 2)
                for channel in discovery.CHANNELS:
                    db.executemany('INSERT INTO discovery_archives VALUES (?,?)', [
                        (channel, (start + j * discovery.INTERVAL).isoformat())
                        for j in range(95 if day == 4 and 'translation' in channel else 96)])
            db.execute('INSERT INTO indexed_reports VALUES (?,?,?)', ('dawn.com', end.isoformat(), 'EDUCATION'))
            trends, health = discovery.briefing_trends(db, now)
            by_topic = {row['topic']: row for row in trends}
            self.assertEqual(by_topic['Education'], dict(topic='Education', recent=4, baseline=2.25,
                                                         windows=2, direction='rising'))
            self.assertEqual(by_topic['Health']['direction'], 'falling')
            self.assertEqual(by_topic['Public policy']['direction'], 'stable')
            self.assertEqual(by_topic['Transport']['direction'], 'insufficient')
            self.assertEqual(by_topic['Environment']['direction'], 'insufficient')
            self.assertTrue(health['partialBaseline'])
            self.assertEqual(health['windows'][0]['indexedReferences'], 10)
            self.assertTrue(health['windows'][3]['complete'])
            self.assertFalse(health['windows'][3]['comparableToRecent'])
            self.assertEqual(health['windows'][4]['missingArchiveSlots']['lastupdate-translation.txt'], 1)

            db.execute('DELETE FROM discovery_archives WHERE channel=? AND slot=?',
                       ('lastupdate.txt', (end - timedelta(days=1)).isoformat()))
            trends, health = discovery.briefing_trends(db, now)
            self.assertFalse(health['windows'][0]['complete'])
            self.assertTrue(all(row['direction'] == 'insufficient' and row['windows'] == 0 for row in trends))

    def test_legacy_index_does_not_imply_archive_coverage(self):
        now = datetime(2026, 12, 28, 12, tzinfo=UTC)
        with closing(sqlite3.connect(':memory:')) as db:
            self.assertEqual(discovery.briefing_trends(db, now)[0], [])
            db.execute('CREATE TABLE indexed_reports(domain, seen, themes)')
            db.execute('INSERT INTO indexed_reports VALUES (?,?,?)', ('dw.com', (now - timedelta(hours=1)).isoformat(), 'EDUCATION'))
            trends, health = discovery.briefing_trends(db, now)
            self.assertEqual(trends, [dict(topic='Education', recent=1, baseline=0.0, windows=0,
                                           direction='insufficient')])
            self.assertEqual(health['windows'][0]['missingArchiveSlots'], dict.fromkeys(discovery.CHANNELS, 96))

    def test_untrusted_manifest_does_not_trigger_archive_request(self):
        with closing(sqlite3.connect(':memory:')) as db:
            def get(name, limit):
                self.assertTrue(name.endswith('.txt'))
                return b'https://example.org/gdeltv2/20261227063000.gkg.csv.zip'
            self.assertEqual(discovery.collect(db, datetime.now(UTC), get), 1)
            self.assertFalse(db.execute('SELECT 1 FROM indexed_reports').fetchone())
            self.assertFalse(db.execute('SELECT 1 FROM discovery_archives').fetchone())
