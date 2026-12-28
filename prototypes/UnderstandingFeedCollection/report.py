"""Read-only operations and pair-review summary. Never enables automatic merging."""
import argparse
import csv
import json
import sqlite3
from collections import Counter
from contextlib import closing
from datetime import datetime, timedelta, timezone
from pathlib import Path


def review_summary(rows, threshold):
    counts = Counter()
    seen = set()
    for row in rows:
        key = tuple(sorted((row['left_id'].strip(), row['right_id'].strip())))
        if not key[0] or key[0] == key[1] or key in seen:
            raise ValueError(f'Invalid or repeated pair: {key}')
        seen.add(key)
        score = float(row['score'])
        if not 0 <= score <= 1:
            raise ValueError('Scores must be between zero and one')
        decision = row['decision'].strip().lower()
        if decision not in ('same', 'different', ''):
            raise ValueError('Use same, different, or a blank decision')
        if decision:
            counts[score >= threshold, decision] += 1
    positive = counts[True, 'same'] + counts[True, 'different']
    return {
        'threshold': threshold, 'reviewed': sum(counts.values()),
        'unreviewed': len(seen) - sum(counts.values()),
        'reviewed_at_or_above_threshold': positive,
        'precision': counts[True, 'same'] / positive if positive else None,
        'false_merges_in_sample': counts[True, 'different'],
        'reviewed_below_threshold': counts[False, 'same'] + counts[False, 'different'],
        'missed_matches_in_sample': counts[False, 'same'],
    }


def health(db, now):
    start = now - timedelta(days=7)
    sources = {str(key): {'last_success': success, 'last_new': new, 'failures': failures,
                          'items': 0, 'checks': 0, 'successful_checks': 0, 'days': set()}
               for key, success, new, failures in db.execute(
                   'SELECT id, last_success, last_new, failures FROM pilot_sources')}
    for key, count in db.execute('SELECT source_id, count(*) FROM pilot_items GROUP BY source_id'):
        sources[str(key)]['items'] = count
    for key, checked, success in db.execute('SELECT source_id, checked_at, success FROM pilot_checks'):
        when = datetime.fromisoformat(checked.replace('Z', '+00:00'))
        if start <= when < now:
            item = sources[str(key)]
            item['checks'] += 1
            item['successful_checks'] += int(success)
            item['days'].add((when - start).days)
    for item in sources.values():
        item['days_observed'] = len(item.pop('days'))
    return {'from_utc': start.isoformat(), 'to_utc': now.isoformat(),
            'sources_checked_in_all_seven_windows': sum(s['days_observed'] == 7 for s in sources.values()),
            'sources': sources}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--db', type=Path, required=True)
    parser.add_argument('--pairs', type=Path)
    parser.add_argument('--threshold', type=float, default=0.8)
    args = parser.parse_args()
    if not 0 <= args.threshold <= 1:
        parser.error('Threshold must be between zero and one')
    result = {'mode': 'review only; not approval for collection or merging'}
    with closing(sqlite3.connect(args.db.resolve().as_uri() + '?mode=ro', uri=True)) as db:
        result['health'] = health(db, datetime.now(timezone.utc))
    if args.pairs:
        with args.pairs.open(encoding='utf-8-sig', newline='') as stream:
            result['sample'] = review_summary(csv.DictReader(stream), args.threshold)
    print(json.dumps(result, indent=2, ensure_ascii=False))


if __name__ == '__main__':
    main()
