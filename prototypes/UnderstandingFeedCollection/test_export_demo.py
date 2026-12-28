import sqlite3
import unittest
from contextlib import closing

from export_demo import export
from collector import SCHEMA


class DemoExportTests(unittest.TestCase):
    def test_monitor_counts_clearance_and_ignores_revoked_sources(self):
        with closing(sqlite3.connect(':memory:')) as db:
            db.row_factory = sqlite3.Row
            db.executescript(SCHEMA)
            db.executescript('''
                INSERT INTO pilot_sources(id, feed_url, decision, last_success)
                VALUES ('a','https://example.org/feed','approved','2026-12-26T12:00:00Z'),
                       ('b','https://example.org/old','approved',NULL);
                INSERT INTO pilot_items(id, source_id, revision, revision_hash)
                VALUES (1, 'a', 1, 'one'), (2, 'a', 2, 'two'), (3, 'b', 1, 'three');
            ''')
            approved = {'a': {'outlet': 'A', 'feed_url': 'https://example.org/feed'}}
            data = export(db, approved, {}, {'1:1:one', '2:1:old', '3:1:three'})['progress']
            self.assertEqual((data['collectingSources'], data['reports'], data['notInEdition']), (1, 2, 2))
            self.assertEqual((data['waitingForAi'], data['notClearedForAi']), (1, 1))

    def test_only_current_cleared_reports_from_still_approved_endpoints_are_exported(self):
        with closing(sqlite3.connect(':memory:')) as db:
            db.row_factory = sqlite3.Row
            db.executescript('''
                CREATE TABLE pilot_sources(id, feed_url, decision);
                CREATE TABLE pilot_items(id, source_id, revision, revision_hash, title, url, published, first_seen);
                INSERT INTO pilot_sources VALUES ('a','https://example.org/feed','approved'),
                    ('b','https://example.org/old','approved'), ('c','https://example.org/fixture','fixture');
                INSERT INTO pilot_items VALUES
                    (1,'a',2,'current','Current','https://example.org/1',NULL,'2026-12-25'),
                    (2,'a',2,'changed','Changed','https://example.org/2',NULL,'2026-12-25'),
                    (3,'b',1,'old','Moved','https://example.org/3',NULL,'2026-12-25'),
                    (4,'c',1,'fixture','Fixture','https://example.org/4',NULL,'2026-12-25');
            ''')
            approved = {key: {'outlet': key, 'feed_url': f'https://example.org/{path}'}
                        for key, path in [('a', 'feed'), ('b', 'new'), ('c', 'fixture')]}
            reviews = {'1:2:current': {'reviewedQuestion': 'What is known?', 'credit': 'Source: A',
                                       'licenseUrl': 'https://example.org/terms'}, '2:1:previous': {},
                       '3:1:old': {}, '4:1:fixture': {}}
            cards = export(db, approved, reviews)['events']
            self.assertEqual([card['title'] for card in cards], ['Current'])
            self.assertEqual(cards[0]['reviewedQuestion'], 'What is known?')
            self.assertEqual(cards[0]['id'], 'report-1')
            self.assertEqual(cards[0]['sources'][0]['credit'], 'Source: A')
            self.assertEqual(export(db, {}, reviews)['events'], [])
            private_only = {'a': {**approved['a'], 'reviewer': 'private-metadata-only'}}
            self.assertEqual(export(db, private_only, reviews)['events'], [])
            with self.assertRaises(ValueError):
                export(db, approved, {'1:2:current': {}})

            common = {'eventKey': 'one-event', 'eventTitle': 'A reviewed event', 'credit': 'Source: A',
                      'licenseUrl': 'https://example.org/terms'}
            grouped = {'1:2:current': {**common, 'reviewedQuestion': 'What is known?'}, '2:2:changed': common}
            card, = export(db, approved, grouped)['events']
            self.assertEqual(card['title'], 'A reviewed event')
            self.assertEqual({item['headline'] for item in card['sources']}, {'Current', 'Changed'})
            self.assertEqual(card['reviewedQuestion'], 'What is known?')
            grouped['2:2:changed'] = {**common, 'eventTitle': 'A conflicting label'}
            with self.assertRaises(ValueError):
                export(db, approved, grouped)

            grouped['2:2:changed'] = {**common, 'propositions': [{'text': 'An attributed fact', 'kind': 'Evidence'}]}
            grouped['1:2:current'].update(reviewedAiSummary='Reviewed headline-only summary', propositions=[
                {'text': 'A premise', 'kind': 'Claim', 'graphNodeId': 690, 'mappingReason': 'Related, not equivalent'},
                {'text': 'A conclusion', 'kind': 'Conclusion', 'dependsOn': [1]},
            ])
            card, = export(db, approved, grouped)['events']
            self.assertEqual(card['reviewedAiSummary'], 'Reviewed headline-only summary')
            self.assertEqual([p['sourceIndex'] for p in card['propositions']], [1, 2, 2])
            self.assertEqual(card['propositions'][-1]['dependsOn'], [2])
            self.assertEqual(card['propositions'][1]['graphNodeId'], 690)
            grouped['1:2:current']['propositions'][1]['dependsOn'] = [2]
            with self.assertRaises(ValueError):
                export(db, approved, grouped)


if __name__ == '__main__':
    unittest.main()
