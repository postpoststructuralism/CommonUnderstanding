"""Private, read-only audit of a World Events reference set against exported snapshots.

Usage (from this directory):
    python -B briefing_audit.py --topics daily-reference.csv --snapshot edition-1.json \
        --snapshot edition-2.json

The CSV columns are day,topic,region,available_at,match_terms,miss_reason. Each row is
one operator-defined event; match_terms are pipe-separated literal phrases. Supply
consecutive successful-cycle exports spanning each available_at. A substantive
summary is an explicitly reviewed ``reviewedSummary`` or ``reviewedAiSummary`` of at
least 80 characters and 12 words; unreviewed drafts and link labels do not qualify.
This tool reads local files only and writes its JSON report to stdout.
"""

import argparse
import csv
import json
import re
import sys
import unicodedata
from collections import Counter
from datetime import UTC, date, datetime, timedelta
from pathlib import Path
from urllib.parse import urlsplit


MISS_REASONS = frozenset({
    'discovery', 'grouping', 'input_permissions', 'evidence', 'review', 'export', 'ui', 'unknown',
})
REQUIRED_TOPIC_COLUMNS = {'day', 'topic', 'region', 'available_at', 'match_terms', 'miss_reason'}
MIN_SUMMARY_CHARS = 80
MIN_SUMMARY_WORDS = 12
WINDOW_DAYS = 7
MAX_COVERAGE_CYCLES = 2


def parse_instant(value, label):
    if not isinstance(value, str) or not value.strip():
        raise ValueError(f'{label} must be an ISO-8601 timestamp with a UTC offset')
    try:
        parsed = datetime.fromisoformat(value.strip().replace('Z', '+00:00'))
    except ValueError as error:
        raise ValueError(f'{label} must be an ISO-8601 timestamp with a UTC offset') from error
    if parsed.tzinfo is None or parsed.utcoffset() is None:
        raise ValueError(f'{label} must include a UTC offset')
    return parsed.astimezone(UTC)


def normalize(value):
    value = unicodedata.normalize('NFKC', value).casefold()
    return ' '.join(re.findall(r'[^\W_]+', value, flags=re.UNICODE))


def phrase_matches(text, terms):
    haystack = f' {normalize(text)} '
    return any(f' {normalize(term)} ' in haystack for term in terms)


def read_snapshot(path):
    try:
        snapshot = json.loads(path.read_text(encoding='utf-8-sig'))
    except (OSError, json.JSONDecodeError) as error:
        raise ValueError(f'Cannot read snapshot {path}: {error}') from error
    if not isinstance(snapshot, dict) or not isinstance(snapshot.get('events'), list):
        raise ValueError(f'Snapshot {path} must contain an events array')
    generated_at = parse_instant(snapshot.get('generatedAt'), f'{path}: generatedAt')
    if any(not isinstance(card, dict) for card in snapshot['events']):
        raise ValueError(f'Snapshot {path} contains a non-object event')
    return {'path': str(path), 'generatedAt': generated_at, 'events': snapshot['events']}


def read_topics(path):
    topics = []
    seen = set()
    try:
        with path.open(encoding='utf-8-sig', newline='') as stream:
            reader = csv.DictReader(stream)
            if not reader.fieldnames or not REQUIRED_TOPIC_COLUMNS.issubset(reader.fieldnames):
                missing = sorted(REQUIRED_TOPIC_COLUMNS - set(reader.fieldnames or ()))
                raise ValueError(f'Topics CSV is missing columns: {", ".join(missing)}')
            for line, row in enumerate(reader, 2):
                topic = (row.get('topic') or '').strip()
                region = (row.get('region') or '').strip()
                try:
                    day = date.fromisoformat((row.get('day') or '').strip())
                except ValueError as error:
                    raise ValueError(f'Topics CSV line {line}: day must be YYYY-MM-DD') from error
                available_at = parse_instant(row.get('available_at'), f'Topics CSV line {line}: available_at')
                terms = tuple(term.strip() for term in (row.get('match_terms') or '').split('|') if term.strip())
                reason = (row.get('miss_reason') or '').strip().lower()
                if not topic or len(topic) > 200 or not region or len(region) > 100 or not terms:
                    raise ValueError(f'Topics CSV line {line}: topic, region and match_terms are required')
                if any(len(term) > 100 for term in terms):
                    raise ValueError(f'Topics CSV line {line}: match terms are limited to 100 characters')
                if any(not normalize(term) for term in terms):
                    raise ValueError(f'Topics CSV line {line}: match_terms must contain letters or numbers')
                if reason and reason not in MISS_REASONS:
                    raise ValueError(f'Topics CSV line {line}: miss_reason must be one of {", ".join(sorted(MISS_REASONS))}')
                identity = day, topic.casefold()
                if identity in seen:
                    raise ValueError(f'Topics CSV line {line}: duplicate topic {topic!r} for {day}')
                seen.add(identity)
                topics.append({'day': day, 'topic': topic, 'region': region, 'availableAt': available_at,
                               'matchTerms': terms, 'operatorMissReason': reason or None})
    except OSError as error:
        raise ValueError(f'Cannot read topics CSV {path}: {error}') from error
    if not topics:
        raise ValueError('Topics CSV contains no reference events')
    return topics


def card_text(card):
    parts = [card.get('title'), card.get('reviewedSummary'), card.get('reviewedAiSummary'), card.get('reviewedQuestion')]
    sources = card.get('sources')
    if isinstance(sources, list):
        for source in sources:
            if isinstance(source, dict):
                parts.append(source.get('headline'))
    return ' '.join(part for part in parts if isinstance(part, str))


def has_link(card):
    sources = card.get('sources')
    if not isinstance(sources, list):
        return False
    for source in sources:
        if not isinstance(source, dict) or not isinstance(source.get('url'), str):
            continue
        try:
            url = urlsplit(source['url'])
        except ValueError:
            continue
        if url.scheme == 'https' and url.hostname and url.username is None and url.password is None:
            return True
    return False


def reviewed_summaries(card):
    if card.get('mode', 'reviewed') != 'reviewed':
        return ()
    return tuple(card[field] for field in ('reviewedSummary', 'reviewedAiSummary')
                 if isinstance(card.get(field), str))


def substantive_summary(card, terms=None):
    return any(len(summary.strip()) >= MIN_SUMMARY_CHARS
               and len(re.findall(r"\b[\w'-]+\b", summary, flags=re.UNICODE)) >= MIN_SUMMARY_WORDS
               and (terms is None or phrase_matches(summary, terms))
               for summary in reviewed_summaries(card))


def matching_cards(snapshot, reference):
    return [card for card in snapshot['events']
            if has_link(card) and phrase_matches(card_text(card), reference['matchTerms'])]


def lag_hours(instant, available_at):
    return round((instant - available_at).total_seconds() / 3600, 2)


def audit(snapshots, topics, as_of):
    """Return a deterministic coverage and rolling-gate report; no files are written."""
    as_of = parse_instant(as_of, 'as_of') if isinstance(as_of, str) else as_of.astimezone(UTC)
    snapshots = sorted((snapshot for snapshot in snapshots if snapshot['generatedAt'] <= as_of),
                       key=lambda snapshot: snapshot['generatedAt'])
    if not snapshots:
        raise ValueError('At least one successful-cycle snapshot at or before as_of is required')
    if len({snapshot['generatedAt'] for snapshot in snapshots}) != len(snapshots):
        raise ValueError('Snapshots must have distinct generatedAt timestamps')

    audited = []
    for reference in topics:
        if reference['day'] > as_of.date() or reference['availableAt'] > as_of:
            continue
        cycles = [snapshot for snapshot in snapshots if snapshot['generatedAt'] >= reference['availableAt']]
        baseline_present = any(snapshot['generatedAt'] <= reference['availableAt'] for snapshot in snapshots)
        first_link = first_review = None
        for cycle_number, snapshot in enumerate(cycles, 1):
            cards = matching_cards(snapshot, reference)
            if cards and first_link is None:
                first_link = (cycle_number, snapshot['generatedAt'])
            if any(substantive_summary(card, reference['matchTerms']) for card in cards) \
                    and first_review is None:
                first_review = (cycle_number, snapshot['generatedAt'])

        link_lag = first_link[0] if first_link else None
        review_lag = first_review[0] if first_review else None
        timely_link = baseline_present and link_lag is not None and link_lag <= MAX_COVERAGE_CYCLES
        timely_review = baseline_present and review_lag is not None and review_lag <= MAX_COVERAGE_CYCLES
        if first_review:
            status = 'substantive_reviewed'
        elif first_link:
            status = 'link_only'
        else:
            status = 'no_relevant_link'

        reason = reference['operatorMissReason'] or 'unknown'
        if not timely_link:
            coverage_detail = ('No term-matched relevant link appeared in the first two supplied cycles; '
                               'the snapshot cannot identify the pipeline stage.' if baseline_present else
                               'The supplied snapshots do not establish a baseline at availability.')
        else:
            coverage_detail = None
        if not timely_review:
            review_detail = ('A relevant link is present, but no substantive reviewed summary appeared in the first '
                             'two supplied cycles.' if first_link else
                             'No substantive reviewed summary appeared in the first two supplied cycles.')
        else:
            review_detail = None
        audited.append({
            'day': reference['day'].isoformat(), 'topic': reference['topic'], 'region': reference['region'],
            'status': status, 'historyComplete': baseline_present, 'cyclesObserved': len(cycles),
            'firstRelevantLinkLagCycles': link_lag,
            'firstRelevantLinkLagHours': lag_hours(first_link[1], reference['availableAt']) if first_link else None,
            'firstSubstantiveReviewLagCycles': review_lag,
            'firstSubstantiveReviewLagHours': lag_hours(first_review[1], reference['availableAt']) if first_review else None,
            'coverageWithinTwoCycles': timely_link, 'substantiveReviewedWithinTwoCycles': timely_review,
            'coverageMissReason': None if timely_link else reason,
            'coverageMissDetail': coverage_detail,
            'reviewMissReason': None if timely_review else reason,
            'reviewMissDetail': review_detail,
        })

    as_of_day = as_of.date()
    window_start = as_of_day - timedelta(days=WINDOW_DAYS - 1)
    daily = []
    for offset in range(WINDOW_DAYS):
        day = window_start + timedelta(days=offset)
        rows = [item for item in audited if item['day'] == day.isoformat()]
        reference_set_complete = len(rows) == 10 and len({row['region'] for row in rows}) >= 2
        link_count = sum(row['coverageWithinTwoCycles'] for row in rows)
        reviewed_count = sum(row['substantiveReviewedWithinTwoCycles'] for row in rows)
        coverage_pass = reference_set_complete and link_count >= 8
        daily.append({
            'day': day.isoformat(), 'referenceSetSize': len(rows),
            'distinctRegions': len({row['region'] for row in rows}),
            'referenceSetComplete': reference_set_complete,
            'relevantLinksWithinTwoCycles': link_count,
            'substantiveReviewedWithinTwoCycles': reviewed_count,
            'coverageGate': 'pass' if coverage_pass else 'fail' if reference_set_complete else 'incomplete',
            'promotionDay': reference_set_complete and reviewed_count >= 3,
        })

    coverage_reasons = Counter(item['coverageMissReason'] for item in audited if item['coverageMissReason'])
    review_reasons = Counter(item['reviewMissReason'] for item in audited if item['reviewMissReason'])
    promotion_days = sum(item['promotionDay'] for item in daily)
    return {
        'asOf': as_of.isoformat(),
        'snapshots': [{'path': item['path'], 'generatedAt': item['generatedAt'].isoformat()} for item in snapshots],
        'referenceEvents': audited,
        'daily': daily,
        'missReasons': {
            'coverage': dict(sorted(coverage_reasons.items())),
            'substantiveReview': dict(sorted(review_reasons.items())),
        },
        'gates': {
            'dailyCoverage': {'rule': 'at least 8 of 10 reference events have a relevant link within 2 successful cycles',
                              'latestDayPass': daily[-1]['coverageGate'] == 'pass',
                              'passingDaysInWindow': sum(item['coverageGate'] == 'pass' for item in daily)},
            'rollingPromotion': {'rule': 'at least 3 timely substantive reviewed developments on 5 of the last 7 days',
                                 'qualifyingDays': promotion_days, 'requiredDays': 5,
                                 'passed': promotion_days >= 5},
        },
        'method': {
            'cycleDefinition': 'Each supplied valid exported snapshot is one successful cycle; provide consecutive exports spanning availability.',
            'topicMatching': 'Literal operator match_terms against event title, reviewed summary/question and source headlines; reviewed summaries count only when the terms also appear in the summary. URLs are not searched.',
            'substantiveSummary': f'Explicitly reviewed reviewedSummary or reviewedAiSummary with at least {MIN_SUMMARY_CHARS} characters and {MIN_SUMMARY_WORDS} words on a reviewed event, with the literal topic term in the summary.',
            'missReasons': 'Operator-supplied stage is reported as given; otherwise unknown. Snapshot absence alone does not diagnose a pipeline stage.',
        },
    }


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--topics', type=Path, required=True, help='operator-defined daily reference-set CSV')
    parser.add_argument('--snapshot', type=Path, action='append', required=True,
                        help='successful exported snapshot; repeat in cycle history order')
    parser.add_argument('--as-of', help='ISO-8601 timestamp with UTC offset (default: current UTC time)')
    args = parser.parse_args(argv)
    try:
        snapshots = [read_snapshot(path) for path in args.snapshot]
        topics = read_topics(args.topics)
        as_of = parse_instant(args.as_of, '--as-of') if args.as_of else datetime.now(UTC)
        report = audit(snapshots, topics, as_of)
        json.dump(report, sys.stdout, ensure_ascii=False, indent=2)
        sys.stdout.write('\n')
    except (OSError, ValueError) as error:
        parser.exit(1, f'Briefing audit stopped: {error}\n')


if __name__ == '__main__':
    main()
