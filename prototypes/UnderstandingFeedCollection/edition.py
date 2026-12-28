"""Add source-only cards to the reviewed edition without reading private analysis."""

import json
import os
import re
from collections import defaultdict, deque
from datetime import UTC, date, datetime, timedelta
from itertools import chain
from urllib.parse import urlsplit

from parse import normalized


MAX_CARDS = 100
MAX_BYTES = 1024 * 1024
WEEK = timedelta(days=7)
OGL = 'https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/'

# Display clearance is independent of collection/AI clearance. Pin the feed and terms.
POLICIES = {
    'federal-reserve': (
        'https://www.federalreserve.gov/feeds/press_all.xml',
        'https://www.federalreserve.gov/disclaimer.htm',
        'www.federalreserve.gov', r'/newsevents/pressreleases/[a-z0-9-]+\.html?',
        'Source: Federal Reserve Board', 'https://www.federalreserve.gov/disclaimer.htm'),
    'scidev': (
        'https://www.scidev.net/global/rss.xml/?type=header',
        'https://www.scidev.net/webfeeds.html',
        'www.scidev.net', r'(?:/[a-z0-9]+(?:-[a-z0-9]+)*)+/?',
        'Supplied by SciDev.Net', 'https://www.scidev.net/webfeeds.html'),
    'govuk': (
        'https://www.gov.uk/search/news-and-communications.atom',
        'https://www.gov.uk/help/reuse-govuk-content',
        'www.gov.uk', r'/government/news/[a-z0-9]+(?:-[a-z0-9]+)*',
        'Contains public sector information licensed under the Open Government Licence v3.0.', OGL),
    'ons': (
        'https://www.ons.gov.uk/releasecalendar?rss',
        'https://www.ons.gov.uk/help/termsandconditions',
        'www.ons.gov.uk', r'/releases/[a-z0-9]+(?:-[a-z0-9]+)*',
        'Source: Office for National Statistics (ONS), licensed under the Open Government Licence v3.0.', OGL),
}
THIRD_PARTY = re.compile(r'\b(?:republished|syndicated|third party|guest post|sponsored|paid content|advertorial)\b')
GOVUK_UNCERTAIN = re.compile(
    r'\b(?:personal|obituary|tribute|condolences|guest|partner(?:s|ship)?|joint|in collaboration with|'
    r'private sector|newsletter|honours list|birthday|wedding|funeral|in memory|on behalf of)\b')
REVIEW_KEY = re.compile(r'([1-9][0-9]*):[1-9][0-9]*:[A-Za-z0-9_-]{1,128}')


def display_attribution(row, source):
    policy = POLICIES.get(row['source_id'])
    if (not policy or not source or source.get('decision') != 'approved'
            or not (source.get('reviewer') == 'owner-headlines-only' or
                    row['source_id'] == 'ons' and source.get('reviewer') == 'ons-ogl-economic-abstracts')
            or row['reviewer'] == 'private-metadata-only' or not source.get('outlet', '').strip()
            or (row['feed_url'], source.get('feed_url'), source.get('terms_url')) != (policy[0], policy[0], policy[1])):
        return None
    title, url = row['title'], row['url']
    if (not title or not normalized(title) or not url or len(url) > 4096
            or not url.isascii() or re.search(r'[\s\\?#\x00-\x1f\x7f]', url)):
        return None
    try:
        link = urlsplit(url)
    except ValueError:
        return None
    if (link.scheme, link.netloc) != ('https', policy[2]) or not re.fullmatch(policy[3], link.path):
        return None
    signals = normalized(f"{title} {link.path} {row['credit'] or ''}")
    if THIRD_PARTY.search(signals):
        return None
    if row['source_id'] == 'govuk' and (GOVUK_UNCERTAIN.search(signals) or normalized(row['credit'] or '') not in
            {'', 'gov uk', 'hm government', 'uk government'}):
        return None
    if row['source_id'] == 'ons' and normalized(row['credit'] or '') not in {'', 'ons', 'office for national statistics'}:
        return None
    return {'outlet': source['outlet'], 'headline': title, 'url': url, 'credit': policy[4], 'licenseUrl': policy[5]}


def instant(value, now):
    try:
        parsed = datetime.fromisoformat(value)
        if parsed.tzinfo is None:
            if date.fromisoformat(value).isoformat() != value:
                return None
            parsed = parsed.replace(tzinfo=UTC)
        parsed = parsed.astimezone(UTC)
        return parsed if parsed <= now else None
    except (TypeError, ValueError, OverflowError):
        return None


def link_key(url):
    try:
        link = urlsplit(url)
        if link.hostname and link.port in (None, 80, 443):
            return link.hostname, link.path.rstrip('/')
    except ValueError:
        pass
    return url


def json_bytes(value):
    return len(value) + (value.count('\n') if os.linesep == '\r\n' else 0)


def enrich(db, approved, reviews, edition, now):
    """Mutate an export_demo edition; return the number of source-only cards added.

    A review key blocks automatic fallback for that report ID across revisions,
    even if its value is null (revoked) or its revision is no longer current.
    Call after attaching progress so the byte check includes the entire edition.
    """
    now = now.astimezone(UTC)
    blocked = set()
    for key in reviews:
        match = REVIEW_KEY.fullmatch(key)
        if match:
            blocked.add(match[1])

    rows = db.execute('''SELECT i.id, i.revision, i.revision_hash, i.source_id, i.title, i.url,
                                i.credit, i.published, i.first_seen,
                                s.decision, s.feed_url, s.reviewer
                         FROM pilot_items i JOIN pilot_sources s ON i.source_id=s.id''').fetchall()
    published = {row['id']: instant(row['published'], now) for row in rows}
    by_url = {}
    for row in rows:
        key = row['url'], row['title']
        source = approved.get(row['source_id'])
        reviewed = reviews.get(f"{row['id']}:{row['revision']}:{row['revision_hash']}")
        known = published[row['id']]
        if (known is not None and isinstance(reviewed, dict) and row['decision'] == 'approved'
                and source and source.get('feed_url') == row['feed_url'] and source.get('reviewer') != 'private-metadata-only'):
            by_url[key] = max(known, by_url.get(key, known))

    events = edition['events']
    staged = []
    seen_ids, seen_urls, seen_titles = set(), set(), set()
    for card in events:
        item = {**card, 'mode': card.get('mode', 'reviewed')}
        story_id = card['id']
        seen_ids.add(story_id)
        if story_id.startswith('report-'):
            report_id = story_id.removeprefix('report-')
            date_known = published.get(int(report_id)) if report_id.isascii() and report_id.isdigit() else None
        else:
            date_known = max((by_url[(s['url'], s['headline'])] for s in card['sources']
                              if (s['url'], s['headline']) in by_url), default=None)
        if date_known is not None:
            item['publishedAt'] = date_known.isoformat()
        staged.append(item)
        seen_titles.add(normalized(card['title']))
        for source in card['sources']:
            seen_urls.add(link_key(source['url']))
            seen_titles.add(normalized(source['headline']))

    # Stale/revoked reports must not reappear under a duplicate collector identity.
    if blocked:
        history = db.execute('SELECT item_id AS id, title, url FROM pilot_revisions')
        for row in chain(rows, history):
            if str(row['id']) in blocked:
                if row['url']:
                    seen_urls.add(link_key(row['url']))
                if row['title']:
                    seen_titles.add(normalized(row['title']))

    size = json_bytes(json.dumps({**edition, 'events': staged}, ensure_ascii=True, indent=2) + '\n')
    if len(staged) > MAX_CARDS or size > MAX_BYTES:
        raise ValueError('Reviewed edition exceeds the snapshot limits')

    candidates = defaultdict(lambda: defaultdict(list))
    for row in rows:
        story_id = f"report-{row['id']}"
        known = published[row['id']]
        if (row['decision'] != 'approved' or str(row['id']) in blocked or story_id in seen_ids
                or (row['source_id'] == 'ons' and known is None)):
            continue
        source = display_attribution(row, approved.get(row['source_id']))
        if source is None:
            continue
        freshness = known or instant(row['first_seen'], now) or datetime.min.replace(tzinfo=UTC)
        card = {'id': story_id, 'title': source['headline'], 'mode': 'source', 'sources': [source]}
        if known is not None:
            card['publishedAt'] = known.isoformat()
        candidates[(now - freshness) // WEEK][row['source_id']].append((freshness, row['id'], card))

    # Stay within an age band while rotating through publishers. Newest wins each round.
    for band in sorted(candidates):
        queues = [deque(sorted(items, reverse=True)) for items in candidates[band].values()]
        while queues and len(staged) < MAX_CARDS:
            active = []
            for queue in sorted(queues, key=lambda items: items[0][:2], reverse=True):
                while queue and len(staged) < MAX_CARDS:
                    _, _, card = queue.popleft()
                    url, title = link_key(card['sources'][0]['url']), normalized(card['title'])
                    if url in seen_urls or title in seen_titles:
                        continue
                    # Match write_result's indentation, escapes, trailing newline and Windows CRLF.
                    lines = json.dumps(card, ensure_ascii=True, indent=2).split('\n')
                    delta = json_bytes('\n'.join('    ' + line for line in lines) + (',\n' if staged else '\n\n  '))
                    if size + delta > MAX_BYTES:
                        continue
                    size += delta
                    staged.append(card)
                    seen_urls.add(url)
                    seen_titles.add(title)
                    break
                if queue:
                    active.append(queue)
            queues = active
        if len(staged) == MAX_CARDS:
            break

    added = len(staged) - len(events)
    events[:] = staged
    return added
