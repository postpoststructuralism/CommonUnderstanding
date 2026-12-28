"""Single-pass collection pilot. Fixtures replay on every run; live retries on later runs."""

import argparse
import csv
import hashlib
import http.client
import ipaddress
import json
import queue
import random
import threading
import re
import socket
import sqlite3
import sys
from contextlib import ExitStack, closing
from datetime import UTC, date, datetime, timedelta
from itertools import combinations
from pathlib import Path
from urllib.parse import urlsplit
from xml.etree.ElementTree import ParseError

import briefs
from parse import MAX_BYTES, normalized, parse_feed, timestamp

COLUMNS = ('id,outlet,region,country,language,kind,owner,feed_url,terms_url,decision,'
           'reviewer,reviewed_on,interval_minutes').split(',')
PAIR_COLUMNS = ['left_id', 'right_id', 'score', 'decision', 'left_title', 'right_title']
ARTICLE_URLS = {
    'brazil-environment': r'https://www\.gov\.br/mma/pt-br/noticias/[^/?#]+/?',
    'public-domain-review': r'https://publicdomainreview\.org/collection/[^/?#]+/?',
}
SCHEMA = '''
PRAGMA foreign_keys=ON;
CREATE TABLE IF NOT EXISTS pilot_sources(
    id TEXT PRIMARY KEY, outlet TEXT, region TEXT, country TEXT, language TEXT,
    kind TEXT, owner TEXT, feed_url TEXT, terms_url TEXT, decision TEXT, reviewer TEXT,
    reviewed_on TEXT, interval_minutes INTEGER, last_success TEXT, last_new TEXT,
    failures INTEGER NOT NULL DEFAULT 0, next_check TEXT, etag TEXT, modified TEXT
);
CREATE TABLE IF NOT EXISTS pilot_checks(
    source_id TEXT REFERENCES pilot_sources, checked_at TEXT, success INTEGER CHECK(success IN (0,1)),
    status TEXT, new_items INTEGER, revisions INTEGER
);
CREATE TABLE IF NOT EXISTS pilot_items(
    id INTEGER PRIMARY KEY, source_id TEXT REFERENCES pilot_sources, item_key TEXT,
    title TEXT, url TEXT, credit TEXT, published TEXT, fingerprint TEXT,
    first_seen TEXT, revision INTEGER, revision_hash TEXT, UNIQUE(source_id,item_key)
);
CREATE TABLE IF NOT EXISTS pilot_revisions(
    item_id INTEGER REFERENCES pilot_items, revision INTEGER, observed_at TEXT,
    title TEXT, url TEXT, credit TEXT, published TEXT, revision_hash TEXT,
    PRIMARY KEY(item_id,revision)
);
CREATE INDEX IF NOT EXISTS by_url ON pilot_items(url);
CREATE INDEX IF NOT EXISTS by_credit ON pilot_items(credit);
CREATE INDEX IF NOT EXISTS by_fingerprint ON pilot_items(fingerprint);
CREATE VIEW IF NOT EXISTS pilot_syndication AS
    SELECT id,source_id,url,credit,fingerprint,
        EXISTS(SELECT 1 FROM pilot_items b WHERE b.url=a.url AND b.source_id<>a.source_id) AS shared_url,
        a.credit<>'' AND EXISTS(SELECT 1 FROM pilot_items b WHERE b.credit=a.credit
                                AND b.source_id<>a.source_id) AS shared_credit,
        EXISTS(SELECT 1 FROM pilot_items b WHERE b.fingerprint=a.fingerprint
               AND b.source_id<>a.source_id) AS shared_headline
    FROM pilot_items a;
'''


def endpoint(value):
    if len(value) > 4096 or not value.isascii() or re.search(r'[\s\\#\x00-\x1f]', value):
        raise ValueError('invalid URL')
    url = urlsplit(value)
    if (url.scheme != 'https' or url.username is not None or not url.hostname
            or url.port not in (None, 443) or '%' in url.hostname):
        raise ValueError('public HTTPS required')
    return url


def approved(row):
    if row['decision'] != 'approved' or not row['reviewer']:
        return False
    try:
        endpoint(row['terms_url'])
        endpoint(row['feed_url'])
        reviewed = date.fromisoformat(row['reviewed_on'])
        return reviewed.isoformat() == row['reviewed_on'] and reviewed <= datetime.now(UTC).date()
    except ValueError:
        return False


def catalog(path, live):
    rows = {}
    seen = set()
    if path.stat().st_size > MAX_BYTES:
        raise ValueError('oversized catalog')
    with path.open(encoding='utf-8-sig', newline='') as stream:
        reader = csv.DictReader(stream, strict=True)
        if sorted(reader.fieldnames or []) != sorted(COLUMNS):
            raise ValueError('unexpected catalog columns')
        for row in reader:
            if None in row or None in row.values():
                raise ValueError('malformed catalog row')
            row = {k: v.strip() for k, v in row.items()}
            key = row['id']
            if not key or key in seen:
                raise ValueError('missing or duplicate source ID')
            seen.add(key)
            if not (approved(row) if live else row['decision'] == 'fixture'):
                continue
            interval = int(row['interval_minutes'] or '30')
            if len(rows) >= 100 or not 0 <= interval <= 525600:
                raise ValueError('invalid source count or interval')
            row['interval_minutes'] = max(15, interval)
            rows[key] = row
    return rows


def bounded(stream):
    data = stream.read(MAX_BYTES + 1)
    if len(data) > MAX_BYTES:
        raise ValueError('response too large')
    return data


def fixture(folder, name):
    if not name or ':' in name or name.startswith(('\\', '/')) or '..' in Path(name).parts:
        raise ValueError('relative fixture required')
    path = folder
    for part in Path(name).parts:
        path = path / part
        if part.endswith((' ', '.')) or path.is_reserved() or path.is_symlink() or path.is_junction():
            raise ValueError('unsafe fixture path')
    path = path.resolve(strict=True)
    if not path.is_relative_to(folder) or not path.is_file():
        raise ValueError('not a local fixture')
    with path.open('rb') as stream:
        return bounded(stream)


def resolve(host, timeout):
    # getaddrinfo does not honor the socket timeout. A late result cannot start a request.
    results = queue.Queue()

    def lookup():
        try:
            results.put(socket.getaddrinfo(host, 443, type=socket.SOCK_STREAM))
        except (OSError, UnicodeError) as error:
            results.put(error)

    threading.Thread(target=lookup, daemon=True).start()
    try:
        addresses = results.get(timeout=timeout)
    except queue.Empty:
        raise TimeoutError('resolution deadline') from None
    if isinstance(addresses, Exception):
        raise addresses
    if not addresses:
        raise ValueError('host not found')
    return addresses


def interrupt(sock):
    try:
        sock.shutdown(socket.SHUT_RDWR)
    except OSError:
        pass  # The peer may already have closed the connection.


class PublicHTTPS(http.client.HTTPSConnection):
    def connect(self):
        # Connect to the exact address checked, but verify TLS against the catalog hostname.
        addresses = resolve(self.host, self.timeout)
        for _, _, _, _, address in addresses:
            ip = ipaddress.ip_address(address[0])
            if not ip.is_global or ip.is_multicast or ip.is_reserved or ip.is_link_local:
                raise ValueError('non-public address')
            if ip.version == 6 and (ip.is_site_local or ip.ipv4_mapped or ip.sixtofour or ip.teredo):
                raise ValueError('unsupported address')
        family, kind, proto, _, addr = addresses[0]
        with socket.socket(family, kind, proto) as raw:
            raw.settimeout(self.timeout)
            raw.connect(addr)
            self.sock = self._context.wrap_socket(raw, server_hostname=self.host)


def fetch(source):
    url = endpoint(source['feed_url'])
    headers = {'User-Agent': 'UnderstandingFeedPilot/1.0', 'Accept-Encoding': 'identity'}
    for key, name in [('etag', 'If-None-Match'), ('modified', 'If-Modified-Since')]:
        if source[key]:
            headers[name] = source[key]
    with closing(PublicHTTPS(url.hostname, timeout=10)) as conn, ExitStack() as stack:
        conn.connect()
        # Also stop trickle responses that never hit a per-read timeout.
        deadline = threading.Timer(20, interrupt, (conn.sock,))
        deadline.start()
        stack.callback(deadline.cancel)
        target = (url.path or '/') + ('?' + url.query if url.query else '')
        conn.request('GET', target, headers=headers)
        with conn.getresponse() as response:
            if response.status == 304 and (source['etag'] or source['modified']):
                return None, '304', source['etag'], source['modified']
            if response.status != 200:  # No redirect following, even to another public host.
                raise PollError(response.status, response.getheader('Retry-After', ''))
            if response.getheader('Content-Encoding', 'identity').lower() != 'identity':
                raise ValueError('encoded response')
            data = bounded(response)
            if response.length:
                raise ValueError('truncated response')
            validators = [response.getheader(name) for name in ('ETag', 'Last-Modified')]
            if any(v and (len(v) > 1024 or not v.isprintable()) for v in validators):
                raise ValueError('invalid validator')
            return data, '200', *validators


class PollError(Exception):
    def __init__(self, status, retry):
        self.status = str(status)
        self.retry = retry.strip()


def retry_time(now, minutes, failures, retry):
    seconds = max(minutes * 60, min(86400, 900 * 2 ** min(failures, 7)))
    due = now + timedelta(seconds=seconds + random.randrange(60))
    if not retry:
        return due.isoformat()
    if re.fullmatch('[0-9]+', retry):
        try:
            return max(due, now + timedelta(seconds=int(retry))).isoformat()
        except (OverflowError, ValueError):
            return datetime.max.replace(tzinfo=UTC).isoformat()
    return max(due.isoformat(), timestamp(retry) or '')


def store(db, source_id, items, checked, summaries=None):
    added = revised = 0
    for key, fields in items.items():
        digest = hashlib.sha256(json.dumps(fields).encode()).hexdigest()
        if summaries is not None:
            previous = db.execute('''SELECT b.fingerprint, i.revision_hash FROM pilot_items i
                JOIN pilot_briefs b ON i.id=b.item_id AND i.revision=b.revision
                WHERE i.source_id=? AND i.item_key=?''', (source_id, key)).fetchone()
            if previous:
                # Preserve existing approvals on the first backfill, not after the abstract changes.
                summary = summaries.get(key, '')
                if previous[0] != hashlib.sha256(summary.encode()).hexdigest() or previous[1] != digest:
                    digest = hashlib.sha256(json.dumps((fields, summary)).encode()).hexdigest()
        old = db.execute('SELECT id,revision,revision_hash FROM pilot_items WHERE source_id=? AND item_key=?',
                         (source_id, key)).fetchone()
        if old and old['revision_hash'] == digest:
            continue
        if old:
            revised += 1
            item_id, version = old['id'], old['revision'] + 1
            db.execute('''UPDATE pilot_items SET title=?,url=?,credit=?,published=?,fingerprint=?,
                          revision=?,revision_hash=? WHERE id=?''', (*fields, version, digest, item_id))
        else:
            added += 1
            version = 1
            item_id = db.execute('''INSERT INTO pilot_items(source_id,item_key,title,url,credit,published,
                                    fingerprint,first_seen,revision,revision_hash) VALUES(?,?,?,?,?,?,?,?,?,?)''',
                                 (source_id, key, *fields, checked, version, digest)).lastrowid
        db.execute('INSERT INTO pilot_revisions VALUES(?,?,?,?,?,?,?,?)',
                   (item_id, version, checked, *fields[:4], digest))
    return added, revised


def poll(db, row, folder, live, hosts):
    if live and not approved(row):
        return
    key = row['id']
    with db:
        db.execute('BEGIN IMMEDIATE')
        old = db.execute('SELECT * FROM pilot_sources WHERE id=?', (key,)).fetchone()
        if db.execute('SELECT 1 FROM pilot_sources WHERE decision<>? LIMIT 1', (row['decision'],)).fetchone():
            raise ValueError('use separate databases for fixtures and live feeds')
        columns = ','.join(COLUMNS)
        updates = ','.join(f'{c}=excluded.{c}' for c in COLUMNS[1:])
        db.execute(f'INSERT INTO pilot_sources({columns}) VALUES({",".join("?" for _ in COLUMNS)}) '
                   f'ON CONFLICT(id) DO UPDATE SET {updates}', tuple(row[c] for c in COLUMNS))
        if live and old and old['feed_url'] != row['feed_url']:
            db.execute('''UPDATE pilot_sources SET etag=NULL,modified=NULL,next_check=NULL,
                          last_success=NULL,last_new=NULL,failures=0 WHERE id=?''', (key,))
        if live and briefs.allowed(row) and old and old['reviewer'] != row['reviewer']:
            db.execute('UPDATE pilot_sources SET etag=NULL,modified=NULL WHERE id=?', (key,))
        source = db.execute('SELECT * FROM pilot_sources WHERE id=?', (key,)).fetchone()
        now = datetime.now(UTC)
        checked = now.isoformat()
        if live:
            host = endpoint(source['feed_url']).hostname
            if host in hosts or (source['next_check'] or '') > checked:
                return
            hosts.add(host)
        added = revised = 0
        retry = ''
        try:
            if live:
                data, status, etag, modified = fetch(source)
            else:
                data = fixture(folder, row['feed_url'])
                status, etag, modified = 'fixture', None, None
            summaries = {} if live and briefs.allowed(row) else None
            items = parse_feed(data, row['feed_url'] if live else '', summaries=summaries) if data is not None else {}
            if live and key in ARTICLE_URLS:
                items = {item_key: fields for item_key, fields in items.items() if re.fullmatch(
                    ARTICLE_URLS[key], fields[1])}
        except (ValueError, OSError, ParseError, LookupError, AssertionError, http.client.HTTPException, PollError) as err:
            status = err.status if isinstance(err, PollError) else type(err).__name__
            retry = err.retry if isinstance(err, PollError) else ''
            failures = source['failures'] + 1
        else:
            if summaries is not None:
                db.execute(briefs.SCHEMA)
            added, revised = store(db, key, items, checked, summaries)
            if summaries is not None:
                briefs.record(db, items, summaries, now)
            failures = 0
            db.execute('''UPDATE pilot_sources SET last_success=?,last_new=coalesce(?,last_new),
                          etag=?,modified=? WHERE id=?''', (checked, checked if added else None, etag, modified, key))
        due = retry_time(datetime.now(UTC), source['interval_minutes'], failures, retry) if live else None
        db.execute('UPDATE pilot_sources SET failures=?,next_check=? WHERE id=?', (failures, due, key))
        db.execute('INSERT INTO pilot_checks VALUES(?,?,?,?,?,?)', (key, checked, not failures, status, added, revised))
        print(f'{key!r}: {status}, new={added}, revised={revised}')
        return not failures


def safe_title(title):
    return "'" + title if title.startswith(('=', '+', '-', '@')) else title


def export_pairs(db, ids, path):
    reviews = {}
    if path.exists() and path.stat().st_size:
        with path.open(encoding='utf-8-sig', newline='') as stream:
            reader = csv.DictReader(stream, strict=True)
            if reader.fieldnames != PAIR_COLUMNS:
                raise ValueError('unexpected pairs columns')
            for row in reader:
                if None in row or None in row.values() or row['decision'] not in ('same', 'different', ''):
                    raise ValueError('invalid pair decision')
                if not row['decision']:
                    continue
                a, b = int(row['left_id']), int(row['right_id'])
                if not 0 < a < b <= 2**63 - 1 or not 0 <= float(row['score']) <= 1:
                    raise ValueError('invalid reviewed pair')
                # Check against the entire active catalog, not just the recent candidate window.
                current = db.execute('''SELECT source_id,title FROM pilot_items
                                        WHERE id IN (?,?) ORDER BY id''', (a, b)).fetchall()
                if (len(current) == 2 and all(item['source_id'] in ids for item in current)
                        and safe_title(current[0]['title']) == row['left_title']
                        and safe_title(current[1]['title']) == row['right_title']):
                    reviews[a, b] = row
    rows = db.execute(f'''SELECT i.id,source_id,title,language,coalesce(published,first_seen) AS instant
                          FROM pilot_items i JOIN pilot_sources s ON i.source_id=s.id
                          WHERE source_id IN ({','.join('?' for _ in ids)}) AND title<>'' AND language<>''
                          ORDER BY i.id DESC LIMIT 500''', tuple(ids)).fetchall()
    tokens = {r['id']: set(normalized(r['title']).split()) for r in rows}
    dates = {r['id']: datetime.fromisoformat(r['instant']) for r in rows}
    candidates = []
    for right, left in combinations(rows, 2):
        a, b = left['id'], right['id']
        if left['source_id'] == right['source_id'] or left['language'].lower() != right['language'].lower():
            continue
        if abs(dates[a] - dates[b]) > timedelta(days=3):
            continue
        overlap = tokens[a] & tokens[b]
        if not overlap:
            continue
        score = len(overlap) / len(tokens[a] | tokens[b])
        titles = (safe_title(left['title']), safe_title(right['title']))
        if (a, b) in reviews:
            continue
        candidates.append((score, a, b, *titles))
    with path.open('w', encoding='utf-8', newline='') as stream:
        writer = csv.writer(stream)
        writer.writerow(PAIR_COLUMNS)
        for row in reviews.values():
            writer.writerow([row[c] for c in PAIR_COLUMNS])
        for score, a, b, left, right in sorted(candidates, reverse=True)[:1000]:
            writer.writerow([a, b, f'{score:.5f}', '', left, right])


def main():
    cli = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    cli.add_argument('--catalog', required=True, type=Path)
    cli.add_argument('--db', required=True, type=Path)
    cli.add_argument('--once', action='store_true', required=True)
    cli.add_argument('--live', action='store_true', help='approved public HTTPS feeds only; no fixtures')
    cli.add_argument('--pairs', type=Path, help='review-only CSV; retain same/different labels')
    args = cli.parse_args()
    rows = catalog(args.catalog, args.live)
    with closing(sqlite3.connect(args.db)) as db:
        db.row_factory = sqlite3.Row
        db.executescript(SCHEMA)
        with db:
            db.execute(briefs.SCHEMA)
            if args.live and ('ons' not in rows or not briefs.allowed(rows['ons'])):
                db.execute('DELETE FROM pilot_briefs')
            else:
                db.execute('DELETE FROM pilot_briefs WHERE expires_at<=?', (datetime.now(UTC).isoformat(),))
        hosts = set()
        results = [poll(db, row, args.catalog.resolve().parent, args.live, hosts) for row in rows.values()]
        mode = 'approved' if args.live else 'fixture'
        if args.pairs and not db.execute('SELECT 1 FROM pilot_sources WHERE decision<>? LIMIT 1', (mode,)).fetchone():
            export_pairs(db, rows, args.pairs)
        print(f'eligible={len(rows)}, attempted={results.count(True)+results.count(False)}, failed={results.count(False)}')
        return int(False in results)


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, ValueError, csv.Error, sqlite3.Error) as error:
        sys.exit(f'Collection stopped: {error}')
