"""Retrieve approved GOV.UK releases through the official Content API."""
import json
import re
from html.parser import HTMLParser
from urllib.parse import urlsplit

from collector import fetch


def release_permissions(path):
    if path.stat().st_size > 2_000_000:
        raise ValueError('Release clearance manifest too large')
    entries = json.loads(path.read_text(encoding='utf-8-sig'))
    if not isinstance(entries, dict) or any(not re.fullmatch(r'[1-9]\d*:[1-9]\d*:[a-f0-9]{64}', key)
            or not isinstance(value, str) or not re.fullmatch(r'[a-f0-9]{64}', value)
            for key, value in entries.items()):
        raise ValueError('Invalid release clearance manifest')
    return entries


class ReleaseText(HTMLParser):
    excluded = {'blockquote', 'figure', 'aside', 'script', 'style', 'iframe', 'audio', 'video'}

    def __init__(self):
        super().__init__()
        self.skipped = []
        self.parts = []

    def handle_starttag(self, tag, attrs):
        if tag in self.excluded:
            self.skipped.append(tag)

    def handle_endtag(self, tag):
        if self.skipped and tag == self.skipped[-1]:
            self.skipped.pop()
        elif not self.skipped and tag in {'p', 'li', 'h2', 'h3'}:
            self.parts.append('\n')

    def handle_data(self, data):
        if not self.skipped:
            self.parts.append(data)


def retrieve(url, title, *, transport=fetch):
    link = urlsplit(url)
    if (link.scheme, link.netloc, link.query, link.fragment) != ('https', 'www.gov.uk', '', '') or not re.fullmatch(
            r'/government/news/[a-z0-9-]+', link.path):
        raise ValueError('Expected a canonical GOV.UK news URL')
    response, *_ = transport(dict(feed_url=f'https://www.gov.uk/api/content{link.path}', etag=None, modified=None))
    data = json.loads(response)
    if (data.get('base_path') != link.path or data.get('withdrawn_notice') or data.get('title') != title
            or data.get('document_type') not in {'news_story', 'press_release'}):
        raise ValueError('Official release no longer matches the cleared feed entry')
    markup = data.get('details', {}).get('body')
    if not isinstance(markup, str):
        raise ValueError('Release has no body')
    parser = ReleaseText()
    parser.feed(markup)
    parser.close()
    paragraphs = [' '.join(part.split()) for part in ''.join(parser.parts).splitlines() if part.strip()]
    if not paragraphs:
        raise ValueError('Release has no usable text')
    return '\n'.join(paragraphs)[:6000]
