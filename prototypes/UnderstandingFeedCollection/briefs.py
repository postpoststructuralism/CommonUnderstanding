"""Process first-party ONS economic release abstracts separately from publication rights."""
import hashlib
import re
from datetime import UTC, datetime, timedelta


SCHEMA = '''CREATE TABLE IF NOT EXISTS pilot_briefs (
    item_id INTEGER PRIMARY KEY, revision INTEGER NOT NULL, revision_hash TEXT NOT NULL,
    body TEXT NOT NULL, expires_at TEXT NOT NULL, fingerprint TEXT NOT NULL
)'''


def allowed(source):
    return (source['id'] == 'ons' and source['decision'] == 'approved'
            and source['reviewer'] == 'ons-ogl-economic-abstracts'
            and source['feed_url'] == 'https://www.ons.gov.uk/releasecalendar?rss'
            and source['terms_url'] == 'https://www.ons.gov.uk/help/termsandconditions')


def eligible(fields, summary, now):
    title, url, credit, published, _ = fields
    return (not credit and published and datetime.fromisoformat(published) <= now
            and re.fullmatch(r'https://www\.ons\.gov\.uk/releases/(?:businessinvestmentintheuk|consumertrendsuk|'
                             r'balanceofpaymentsuk|publicsectorfinancesuk|ukeconomicaccounts|ukquarterlysectoraccounts|'
                             r'gdpquarterlynationalaccountsuk|quarterlyeconomiccommentary)[a-z0-9]+', url)
            and 60 <= len(summary) < 512 and title != summary
            and not re.search(r'@|https?:|copyright|third.party|reproduced|joint release|\b(?:Mr|Ms|Mrs|Dr|Sir)\b',
                              title + ' ' + summary, re.I))


def record(db, items, summaries, now):
    for item_key, fields in items.items():
        text = summaries.get(item_key, '')
        item_id, revision, revision_hash = db.execute(
            "SELECT id, revision, revision_hash FROM pilot_items WHERE source_id='ons' AND item_key=?", (item_key,)).fetchone()
        if not eligible(fields, text, now):
            db.execute('DELETE FROM pilot_briefs WHERE item_id=?', (item_id,))
            continue
        fingerprint = hashlib.sha256(text.encode()).hexdigest()
        db.execute('''INSERT INTO pilot_briefs VALUES (?,?,?,?,?,?) ON CONFLICT(item_id) DO UPDATE SET
                   revision=excluded.revision, revision_hash=excluded.revision_hash, body=excluded.body,
                   expires_at=excluded.expires_at, fingerprint=excluded.fingerprint
                   WHERE pilot_briefs.revision<>excluded.revision OR pilot_briefs.fingerprint<>excluded.fingerprint''',
                   (item_id, revision, revision_hash, text, (now + timedelta(days=30)).isoformat(), fingerprint))


def inputs(db, sources, now):
    if not sources or 'ons' not in sources or not allowed(sources['ons']):
        return {}
    if not db.execute("SELECT 1 FROM sqlite_master WHERE name='pilot_briefs'").fetchone():
        return {}
    return {f'{item}:{revision}:{digest}': (text, expiry, fingerprint)
            for item, revision, digest, text, expiry, fingerprint in db.execute('''
                SELECT b.* FROM pilot_briefs b JOIN pilot_items i ON i.id=b.item_id
                AND i.revision=b.revision AND i.revision_hash=b.revision_hash
                JOIN pilot_sources s ON s.id=i.source_id WHERE s.id='ons' AND s.decision='approved'
                AND s.reviewer=? AND s.feed_url=? AND s.terms_url=? AND b.expires_at>?''',
                (sources['ons']['reviewer'], sources['ons']['feed_url'], sources['ons']['terms_url'],
                 now.astimezone(UTC).isoformat()))}
