"""Measure a bounded feed sample; persist only approved prototype metadata."""
import argparse
import csv
import gzip
import http.client
import io
import json
import re
import sqlite3
import threading
from concurrent.futures import ThreadPoolExecutor
from contextlib import closing
from datetime import UTC, datetime, timedelta
from html import escape
from pathlib import Path
from urllib.parse import parse_qsl, urlencode, urljoin, urlsplit, urlunsplit
from xml.etree import ElementTree as ET

from analysis import validate_output, write_result
from collector import PublicHTTPS, bounded, endpoint, interrupt
from parse import FeedTree, clean, field, local, text, timestamp

ROOT = Path(__file__).resolve().parent
SAMPLE = 25
FRESHNESS = timedelta(hours=24)
REDIRECTS = {301, 302, 303, 307, 308}
CREDIT = re.compile(r'^(?:by\s+)?(?:AFP|Agence France-Presse)$', re.I)
CANADA = re.compile(r'/en/[a-z0-9-]+/news/\d{4}/\d{2}/[a-z0-9-]+\.html')


def fetch(url):
    for hop in range(5):
        target = endpoint(url)
        with closing(PublicHTTPS(target.hostname, timeout=8)) as conn:
            conn.connect()
            timer = threading.Timer(12, interrupt, (conn.sock,))
            timer.start()
            try:
                conn.request('GET', urlunsplit(('', '', target.path or '/', target.query, '')), headers={
                    'User-Agent': 'UnderstandingFeedPilot/1.0', 'Accept-Encoding': 'identity'})
                with conn.getresponse() as response:
                    status = response.status
                    location = response.getheader('Location')
                    if status in REDIRECTS and location and hop < 4:
                        url = urljoin(url, location)
                        continue
                    if status != 200:
                        return url, status, None
                    encoding = response.getheader('Content-Encoding', 'identity').lower()
                    if encoding not in {'identity', 'gzip'}:
                        return url, status, None
                    data = bounded(response)
                    if encoding == 'gzip':
                        with gzip.GzipFile(fileobj=io.BytesIO(data)) as stream:
                            data = bounded(stream)
                    return url, status, data
            finally:
                timer.cancel()
    raise ValueError('redirect limit')


def records(data, provider, official_canada=False):
    if provider == 'GDELT':
        payload = json.loads(data)
        if not isinstance(payload, dict) or not isinstance(payload.get('articles'), list):
            raise ValueError('not a DOC ArtList response')
        for item in payload['articles'][:SAMPLE]:
            if not isinstance(item, dict):
                raise ValueError('invalid ArtList entry')
            yield (item.get('url', ''), '', '', '', '', '')
        return
    root = ET.fromstring(data, parser=ET.XMLParser(target=FeedTree()))
    kind = local(root)
    if kind == 'rss':
        root = field(root, 'channel')
        if root is None:
            raise ValueError('missing RSS channel')
    elif kind not in {'rdf', 'feed'}:
        raise ValueError('not RSS, Atom or RDF')
    for item in [node for node in root if local(node) == ('entry' if kind == 'feed' else 'item')][:SAMPLE]:
        link = next((node for node in item if local(node) == 'link' and node.get('rel', 'alternate') == 'alternate'), None)
        author = field(item, 'creator', 'author')
        author_name = field(author, 'name') if author is not None else None
        byline = clean(author_name if author_name is not None else author)
        source = field(item, 'source')
        publisher = clean(source) if provider == 'Google News' else ''
        date = text(field(item, 'published', 'pubdate', 'date'))
        basis = 'published'
        if not date and official_canada and kind == 'feed':
            date = text(field(item, 'updated'))
            basis = 'official_release_timestamp'
        yield ('' if link is None else link.get('href') or text(link), publisher, byline, date,
               clean(field(item, 'title')) if official_canada else '', basis)


def identity(url):
    if not isinstance(url, str) or len(url) > 4096 or re.search(r'[\s\\<>\x00-\x1f]', url):
        return None
    try:
        parts = urlsplit(url)
        if parts.scheme not in {'http', 'https'} or not parts.hostname or parts.username is not None or parts.port not in {None, 80, 443}:
            return None
        host = parts.hostname.removeprefix('www.')
        query = urlencode([(k, v) for k, v in parse_qsl(parts.query, keep_blank_values=True)
                           if not k.lower().startswith('utm_') and k.lower() not in {'fbclid', 'gclid', 'cmpid'}])
        return host, parts.path.rstrip('/') or '/', query
    except ValueError:
        return None


def inspect(row, now, transport=fetch):
    report = {**row, 'finalUrl': None, 'httpStatus': None, 'parsedSuccessfully': False, 'parsed': 0, 'fresh': 0,
              'newest': None, 'inserted': 0, 'visible': 0, 'officialReleaseTimestamps': 0,
              'explicitAfpCredits': 0, 'rejected': {}}
    rejects = report['rejected']

    def reject(reason):
        rejects[reason] = rejects.get(reason, 0) + 1

    if row['policy'] in {'optional', 'restricted'}:
        reject('optional_not_configured' if row['policy'] == 'optional' else 'automated_extraction_not_cleared')
        return report, []
    try:
        report['finalUrl'], report['httpStatus'], data = transport(row['url'])
    except (OSError, EOFError, ValueError, http.client.HTTPException) as error:
        reject('network_address_rejected' if str(error) in {'non-public address', 'unsupported address'} else
               f'fetch_{type(error).__name__}')
        return report, []
    if data is None:
        reject(f'http_{report["httpStatus"]}' if report['httpStatus'] != 200 else 'unsupported_body')
        return report, []
    try:
        official_canada = (row['policy'] == 'prototype' and urlsplit(report['finalUrl']).hostname == 'api.io.canada.ca')
        parsed = list(records(data, row['provider'], official_canada))
    except (ValueError, ET.ParseError, LookupError):
        reject('not_valid_feed')
        return report, []
    report['parsedSuccessfully'] = True
    report['parsed'] = len(parsed)
    hits = []
    for item in parsed:
        url, publisher, byline, published, title, basis = item
        date = timestamp(published) if published else None
        if date:
            report['officialReleaseTimestamps'] += int(basis == 'official_release_timestamp')
            report['newest'] = max(report['newest'] or date, date)
        report['explicitAfpCredits'] += int(bool(CREDIT.fullmatch(byline)))
        if not date:
            reject('invalid_publication_date' if published else 'missing_publication_date')
        elif datetime.fromisoformat(date) > now:
            reject('future_publication_date')
            date = None
        elif now - datetime.fromisoformat(date) > FRESHNESS:
            reject('outside_24h')
            date = None
        else:
            report['fresh'] += 1
        url = urljoin(report['finalUrl'], url) if isinstance(url, str) and url else ''
        key = identity(url)
        if not key or key[1] == '/':
            reject('invalid_article_link')
            continue
        host = key[0]
        if host == 'news.google.com':
            reject('opaque_google_link')
            continue
        domain = row['domain']
        if domain and host != domain and not host.endswith('.' + domain) and not (domain == 'bbc.co.uk' and host == 'bbc.com'):
            reject('outside_publisher_domain')
            continue
        allowed = (official_canada and date and host == 'canada.ca' and url.startswith('https://www.canada.ca/')
                   and CANADA.fullmatch(key[1]) and not key[2] and title
                   and not re.search(r'\b(?:joint|guest|syndicated|third.party|partner)\b', title, re.I))
        if not allowed:
            reject('not_cleared_for_persistence' if date else 'not_eligible_for_display')
        hits.append((key, row['publisher'] or publisher or host, date, url, title if allowed else '',
                     byline if allowed else '', bool(allowed)))
    return report, hits


def run(rows, now, db, transport=fetch):
    db.executescript('''CREATE TABLE IF NOT EXISTS intake_articles(
        article_key TEXT PRIMARY KEY, publisher TEXT NOT NULL, kind TEXT NOT NULL, url TEXT NOT NULL,
        title TEXT NOT NULL, author TEXT, reporting_credit TEXT, published TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS intake_origins(article_key TEXT REFERENCES intake_articles,
        feed_id TEXT, provider TEXT, PRIMARY KEY(article_key,feed_id));''')
    db.execute('PRAGMA foreign_keys=ON')
    unique, fresh, publishers = set(), set(), set()
    reports = []
    with ThreadPoolExecutor(max_workers=5) as pool, db:
        for report, hits in pool.map(lambda row: inspect(row, now, transport), rows):
            reports.append(report)
            for key, publisher, date, url, title, author, allowed in hits:
                if key in unique:
                    reasons = report['rejected']
                    reasons['duplicate_article_url'] = reasons.get('duplicate_article_url', 0) + 1
                unique.add(key)
                publishers.add(publisher)
                if date:
                    fresh.add(key)
                if not allowed:
                    continue
                key_json = json.dumps(key, ensure_ascii=True)
                report['inserted'] += db.execute('INSERT OR IGNORE INTO intake_articles VALUES (?,?,?,?,?,?,?,?)', (
                    key_json, publisher, report['kind'], url, title, author, 'AFP' if CREDIT.fullmatch(author) else None, date)).rowcount
                db.execute('INSERT OR IGNORE INTO intake_origins VALUES (?,?,?)', (key_json, report['id'], report['provider']))
    articles = db.execute('SELECT url,title,publisher,author,published FROM intake_articles WHERE published BETWEEN ? AND ? ORDER BY published DESC, article_key',
                          ((now - FRESHNESS).isoformat(), now.isoformat())).fetchall()
    for report in reports:
        report['visible'] = db.execute('''SELECT count(*) FROM intake_origins o JOIN intake_articles a USING(article_key)
            WHERE o.feed_id=? AND a.published BETWEEN ? AND ?''', (report['id'], (now - FRESHNESS).isoformat(), now.isoformat())).fetchone()[0]
    return {'checkedAt': now.isoformat(), 'cutoff': (now - FRESHNESS).isoformat(), 'feeds': reports,
            'uniqueArticleLinks': len(unique), 'distinctPublishers': len(publishers), 'uniqueFreshArticleLinks': len(fresh),
            'inserted': sum(r['inserted'] for r in reports), 'visiblePrototype': len(articles)}, articles


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    for name in ('db', 'report', 'page'):
        cli.add_argument(f'--{name}', required=True, type=Path)
    args = cli.parse_args()
    if len({args.db.resolve(), args.report.resolve(), args.page.resolve()}) != 3:
        cli.error('select distinct database, report and page paths')
    for path in (args.report, args.page):
        validate_output(path, args.db.resolve())
    with (ROOT / 'intake-sources.csv').open(encoding='utf-8', newline='') as stream:
        rows = list(csv.DictReader(stream))
    with closing(sqlite3.connect(args.db)) as db:
        report, articles = run(rows, datetime.now(UTC), db)
    write_result(report, args.report)
    links = ''.join(f'<li><a href="{escape(url, quote=True)}">{escape(title)}</a> — '
                    f'{escape(author or publisher)} · Primary source · <time>{escape(date)}</time></li>'
                    for url, title, publisher, author, date in articles)
    args.page.write_text('<!doctype html><html lang="en"><meta charset="utf-8"><title>News intake trial</title>'
                         f'<h1>News intake trial · {len(articles)} articles</h1><p>Noncommercial prototype. '
                         'Headlines from the original Government of Canada publications.</p>'
                         f'<ul>{links}</ul></html>', encoding='utf-8')
    print(json.dumps({key: value for key, value in report.items() if key != 'feeds'}, indent=2))


if __name__ == '__main__':
    main()
