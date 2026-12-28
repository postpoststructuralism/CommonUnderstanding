"""Bounded RSS/Atom metadata only. Never load linked content."""

import hashlib
import re
import unicodedata
import xml.etree.ElementTree as ET
from datetime import UTC, datetime
from email.utils import parsedate_to_datetime
from html.parser import HTMLParser
from urllib.parse import unquote_plus, urljoin, urlsplit, urlunsplit

MAX_BYTES = 2 * 1024 * 1024


class FeedTree(ET.TreeBuilder):
    depth = nodes = 0

    def doctype(self, *args):
        raise ValueError('DTD not permitted')

    def start(self, tag, attrs):
        self.depth += 1
        self.nodes += 1
        if self.depth > 48 or self.nodes > 25000 or len(attrs) > 64:
            raise ValueError('XML complexity limit')
        return super().start(tag, attrs)

    def end(self, tag):
        self.depth -= 1
        return super().end(tag)


class PlainText(HTMLParser):
    def __init__(self):
        super().__init__()
        self.parts = []

    def handle_data(self, data):
        if not self.cdata_elem:
            self.parts.append(data)


def local(node):
    return node.tag.rsplit('}', 1)[-1].lower()


def field(node, *names):
    for name in names:
        for child in node:
            if local(child) == name:
                return child
    return None


def text(node):
    return ''.join(node.itertext()).strip() if node is not None else ''


def visible(node):
    if node.text:
        yield node.text
    for child in node:
        if local(child) not in ('script', 'style'):
            yield from visible(child)
        if child.tail:
            yield child.tail


def clean(node):
    if node is None:
        return ''
    parser = PlainText()
    parser.feed(' '.join(visible(node))[:8192])
    parser.close()
    return ' '.join(' '.join(parser.parts).split())[:512]


def timestamp(value):
    value = re.sub(r' GMT([+-]\d{4})$', r' \1', value)
    for parse in (datetime.fromisoformat, parsedate_to_datetime):
        try:
            instant = parse(value)
            if instant.tzinfo:
                return instant.astimezone(UTC).isoformat()
        except (ValueError, TypeError, OverflowError, IndexError):
            pass
    return None


def canonical(value, base):
    if not value or len(value) > 4096 or re.search(r'[\s\\<>\x00-\x1f]', value):
        return ''
    try:
        link = urlsplit(urljoin(base, value))
        if link.scheme not in ('https', 'http') or not link.hostname or link.username is not None:
            return ''
        host = link.netloc.lower()
        if link.port == (443 if link.scheme == 'https' else 80):
            host = host.rsplit(':', 1)[0]
        query = '&'.join(part for part in link.query.split('&')
                         if not unquote_plus(part.partition('=')[0]).lower().startswith('utm_'))
        return urlunsplit((link.scheme, host, link.path or '/', query, ''))
    except ValueError:
        return ''


def normalized(title):
    return ' '.join(re.findall(r'\w+', unicodedata.normalize('NFKC', title).casefold()))


def parse_feed(data, base='', *, summaries=None):
    if len(data) > MAX_BYTES:
        raise ValueError('oversized feed')
    root = ET.fromstring(data, parser=ET.XMLParser(target=FeedTree()))
    if local(root) == 'rss':
        root = field(root, 'channel')
        if root is None:
            raise ValueError('missing channel')
    elif local(root) not in ('feed', 'rdf'):
        raise ValueError('not RSS or Atom')
    kind = 'entry' if local(root) == 'feed' else 'item'
    entries = [node for node in root if local(node) == kind]
    if len(entries) > 500:
        raise ValueError('too many entries')
    items = {}
    for entry in entries:
        guid = text(field(entry, 'guid', 'id'))
        url = ''
        for link in entry:
            if local(link) == 'link' and link.get('rel', 'alternate') in ('alternate', 'canonical'):
                url = canonical(link.get('href') or text(link), base)
                if url:
                    break
        url = url or canonical(guid, '')
        if not url or len(guid) > 4096:
            continue
        key = 'id:' + guid if guid else 'url:' + url
        title = clean(field(entry, 'title'))
        origin = field(entry, 'source', 'creator', 'author')
        label = field(origin, 'name', 'title') if origin is not None else None
        credit = clean(label if label is not None else origin)
        published = timestamp(text(field(entry, 'published', 'pubdate', 'date', 'updated')))
        words = normalized(title)
        fingerprint = hashlib.sha256(words.encode()).hexdigest() if words else None
        if summaries is not None and key not in items:
            summaries[key] = clean(field(entry, 'description', 'summary'))
        items.setdefault(key, (title, url, credit, published, fingerprint))
    if entries and not items:
        raise ValueError('no usable links')
    return items
