import json
import unittest
from datetime import UTC, date, datetime, timedelta
from pathlib import Path
from unittest.mock import mock_open, patch

from briefing_audit import audit, read_snapshot, read_topics


BASE = datetime(2026, 12, 20, 9, tzinfo=UTC)
LONG_REVIEW = ('Cuba reporting establishes the relevant change, explains its consequence, and identifies '
               'what remains uncertain for readers across the affected region.')


def snapshot(at, cards):
    return {'path': 'fixture.json', 'generatedAt': at, 'events': cards}


def card(title, mode='reviewed', **fields):
    return {'id': title, 'title': title, 'mode': mode,
            'sources': [{'headline': title, 'url': 'https://example.org/report'}], **fields}


class BriefingAuditTests(unittest.TestCase):
    def reference(self, topic='Cuba', *, available_at=None, day=None, terms=None, reason=None):
        return {'day': day or BASE.date(), 'topic': topic, 'region': 'Americas',
                'availableAt': available_at or BASE + timedelta(hours=1),
                'matchTerms': tuple(terms or [topic]), 'operatorMissReason': reason}

    def test_separates_link_only_from_reviewed_and_never_matches_url_text(self):
        baseline = snapshot(BASE, [])
        link_only = snapshot(BASE + timedelta(hours=2), [
            card('Cuba diplomatic talks', mode='indexed', sources=[{
                'headline': 'Cuba diplomatic talks', 'url': 'https://example.org/cuba'}]),
            card('Unrelated report', mode='indexed', sources=[{
                'headline': 'Unrelated report', 'url': 'https://example.org/cuba-policy'}]),
        ])
        report = audit([baseline, link_only], [self.reference()], BASE + timedelta(hours=3))
        item, = report['referenceEvents']
        self.assertEqual(item['status'], 'link_only')
        self.assertTrue(item['coverageWithinTwoCycles'])
        self.assertFalse(item['substantiveReviewedWithinTwoCycles'])
        self.assertEqual(item['firstRelevantLinkLagCycles'], 1)
        self.assertEqual(item['reviewMissReason'], 'unknown')
        self.assertEqual(item['coverageMissReason'], None)

    def test_records_hour_and_cycle_lag_and_operator_miss_reason(self):
        available = BASE + timedelta(hours=1)
        reference = self.reference(available_at=available, reason='evidence')
        report = audit([
            snapshot(BASE, []),
            snapshot(BASE + timedelta(hours=3), [card('Cuba regional update', 'source')]),
            snapshot(BASE + timedelta(hours=6), [card('Cuba regional update', 'reviewed', reviewedAiSummary=LONG_REVIEW)]),
        ], [reference], BASE + timedelta(hours=7))
        item, = report['referenceEvents']
        self.assertEqual(item['status'], 'substantive_reviewed')
        self.assertEqual(item['firstRelevantLinkLagCycles'], 1)
        self.assertEqual(item['firstRelevantLinkLagHours'], 2.0)
        self.assertEqual(item['firstSubstantiveReviewLagCycles'], 2)
        self.assertTrue(item['substantiveReviewedWithinTwoCycles'])
        self.assertEqual(report['missReasons']['coverage'], {})

    def test_late_summary_and_incomplete_history_do_not_pass_timeliness_gate(self):
        available = BASE + timedelta(hours=1)
        late = audit([
            snapshot(BASE, []), snapshot(available + timedelta(hours=1), [card('Cuba event', 'source')]),
            snapshot(available + timedelta(hours=2), []),
            snapshot(available + timedelta(hours=3), [card('Cuba event', reviewedSummary=LONG_REVIEW)]),
        ], [self.reference(available_at=available, reason='review')], available + timedelta(hours=4))
        item, = late['referenceEvents']
        self.assertEqual(item['status'], 'substantive_reviewed')
        self.assertFalse(item['substantiveReviewedWithinTwoCycles'])
        self.assertEqual(item['reviewMissReason'], 'review')

        no_baseline = audit([
            snapshot(available + timedelta(hours=1), [card('Cuba event', reviewedSummary=LONG_REVIEW)]),
        ], [self.reference(available_at=available)], available + timedelta(hours=2))['referenceEvents'][0]
        self.assertFalse(no_baseline['historyComplete'])
        self.assertFalse(no_baseline['coverageWithinTwoCycles'])

    def test_seven_day_promotion_gate_requires_three_reviews_on_five_complete_days(self):
        topics = []
        snapshots = [snapshot(BASE, [])]
        for day_index in range(7):
            day = BASE.date() + timedelta(days=day_index)
            available = datetime.combine(day, datetime.min.time(), UTC) + timedelta(hours=10)
            cards = []
            for item_index in range(10):
                title = f'Event {day_index}-{item_index}'
                reviewed = day_index < 5 and item_index < 3
                summary = f'{title} is the primary change. {LONG_REVIEW}' if reviewed else None
                cards.append(card(title, reviewedSummary=summary))
                topics.append({'day': day, 'topic': title, 'region': 'Region A' if item_index < 5 else 'Region B',
                               'availableAt': available, 'matchTerms': (title,), 'operatorMissReason': None})
            snapshots.append(snapshot(available + timedelta(hours=1), cards))
        report = audit(snapshots, topics, BASE + timedelta(days=6, hours=14))
        self.assertEqual(report['gates']['rollingPromotion']['qualifyingDays'], 5)
        self.assertTrue(report['gates']['rollingPromotion']['passed'])
        self.assertEqual([day['coverageGate'] for day in report['daily'][-2:]], ['pass', 'pass'])

    def test_topic_csv_and_snapshot_loaders_validate_operator_inputs(self):
        topic_data = ('day,topic,region,available_at,match_terms,miss_reason\n'
                      '2026-12-20,Cuba,Americas,2026-12-20T10:00:00Z,Cuba|Havana,evidence\n')
        topic_path = Path('topics.csv')
        with patch.object(Path, 'open', mock_open(read_data=topic_data)):
            topic, = read_topics(topic_path)
        self.assertEqual(topic['matchTerms'], ('Cuba', 'Havana'))

        snapshot_path = Path('snapshot.json')
        snapshot_data = json.dumps({'generatedAt': '2026-12-20T11:00:00Z', 'events': []})
        with patch.object(Path, 'read_text', return_value=snapshot_data):
            self.assertEqual(read_snapshot(snapshot_path)['generatedAt'], datetime(2026, 12, 20, 11, tzinfo=UTC))


if __name__ == '__main__':
    unittest.main()
