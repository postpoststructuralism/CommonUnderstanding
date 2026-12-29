import json
import os
import sqlite3
import tempfile
import unittest
from contextlib import closing
from datetime import UTC, datetime, timedelta
from pathlib import Path
from unittest.mock import patch

import editorial_review as editor
import luna


class EditorialReviewTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.ledger = Path(temp.name) / 'live.sqlite'
        self.settings = Path(temp.name) / 'luna-settings.json'
        self.now = datetime(2026, 12, 29, 19, tzinfo=UTC)
        self.config = dict(editorialUrlMetadataEnabled=True, endpoint='https://example.openai.azure.com',
                           deployment='luna', inputTokenCeiling='4096', pricingReference='fixture',
                           inputRate=1, outputRate=2)

    def card(self, name, slug, age=0, domain=None):
        return dict(id=name, indexedAt=(self.now - timedelta(hours=age)).isoformat(),
                    sources=[dict(url=f'https://{domain or name}.example/{slug}?tracking=secret',
                                  headline='Do not send publisher headline')])

    def test_editor_groups_multilingual_coverage_and_reuses_only_current_sources(self):
        self.settings.write_text(json.dumps(self.config))
        links = [self.card('a', 'un-debates-response-to-strikes-in-cuba'),
                 self.card('b', 'reacciones-tras-ataque-estadounidense-contra-cuba'),
                 self.card('c', 'storm-forces-mass-evacuations-in-luzon'),
                 self.card('d', 'this-is-an-old-story', age=25)]
        response = {'model': 'gpt-6-luna', 'usage': {'prompt_tokens': 100, 'completion_tokens': 700, 'total_tokens': 800},
                    'choices': [{'finish_reason': 'stop', 'message': {'content': json.dumps([
                        ['Reaction to reports of strikes in Cuba', [1, 2]], ['Luzon storm evacuations', [3]]])}}]}
        with closing(sqlite3.connect(self.ledger)) as db, patch.dict(os.environ, {'AZURE_OPENAI_API_KEY': 'fixture'}), \
                patch.object(luna, 'chat', return_value=response) as chat:
            result = editor.review(db, self.settings, links, self.now)
            self.assertEqual([['a', 'b'], ['c']], [[link['storyId'] for link in highlight['links']]
                                                 for highlight in result['highlights']])
            payload = json.dumps(chat.call_args.args[3])
            self.assertNotIn('secret', payload)
            self.assertNotIn('Do not send publisher headline', payload)
            self.assertNotIn('old story', payload)
            self.assertEqual(luna.monthly_charge(db, '2026-12'), 1_500_000_000)
            self.assertGreaterEqual(chat.call_args.kwargs['max_output_tokens'], 700)
            again = editor.review(db, self.settings, links[1:], self.now + timedelta(minutes=15))
            self.assertEqual(['Luzon storm evacuations'], [row['label'] for row in again['highlights']])
            chat.assert_called_once()

    def test_shared_budget_and_untrusted_model_references(self):
        self.settings.write_text(json.dumps(self.config))
        links = [self.card('a', 'storm-forces-mass-evacuations-in-luzon')]
        selected = editor.sample(editor.candidates(links, self.now))
        for draft in ('[["First event", [1]], ["Second event", [1]]]', '[["Unknown link", [2]]]'):
            with self.assertRaises(ValueError):
                editor.parsed_selection(draft, selected)
        with closing(sqlite3.connect(self.ledger)) as db, patch.dict(os.environ, {'AZURE_OPENAI_API_KEY': 'fixture'}), \
                patch.object(luna, 'chat') as chat:
            db.executescript('CREATE TABLE pilot_luna_attempts (month TEXT, charged INTEGER, state TEXT)')
            db.execute('INSERT INTO pilot_luna_attempts VALUES (?, ?, ?)', ('2026-12', luna.CAP, 'draft'))
            db.commit()
            self.assertIsNone(editor.review(db, self.settings, links, self.now))
            self.config['editorialUrlMetadataEnabled'] = False
            self.settings.write_text(json.dumps(self.config))
            self.assertIsNone(editor.review(db, self.settings, links, self.now))
            chat.assert_not_called()

    def test_candidate_sample_prevents_publisher_volume_from_crowding_out_others(self):
        majority = [self.card(f'a{i}', f'news-update-number-{i}-from-publisher', domain='majority') for i in range(100)]
        other = self.card('minority', 'storm-forces-mass-evacuations-in-luzon', age=2)
        selected = editor.sample(editor.candidates([*majority, other], self.now))
        self.assertEqual('minority', selected[1][0][0])
        self.assertEqual(4, len(selected))

    def test_one_recovery_attempt_only_after_a_known_failure(self):
        self.settings.write_text(json.dumps(self.config))
        links = [self.card('a', 'storm-forces-mass-evacuations-in-luzon')]
        with closing(sqlite3.connect(self.ledger)) as db, patch.dict(os.environ, {'AZURE_OPENAI_API_KEY': 'fixture'}), \
                patch.object(luna, 'chat', side_effect=[ValueError('completion reached its output token limit'), TimeoutError()]) as chat:
            for minutes in (0, 3, 5, 15):
                self.assertIsNone(editor.review(db, self.settings, links, self.now + timedelta(minutes=minutes)))
            self.assertEqual(2, chat.call_count)
            self.assertEqual([('failed',), ('reserved',)], db.execute(
                'SELECT state FROM pilot_editorial_reviews ORDER BY reserved_at').fetchall())
