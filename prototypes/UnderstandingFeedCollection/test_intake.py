import sqlite3
import unittest
from datetime import UTC, datetime

from intake import inspect, run


NOW = datetime(2026, 12, 28, 18, tzinfo=UTC)
CANADA = dict(id='first', publisher='Government of Canada', kind='primary', provider='', domain='canada.ca',
              url='https://api.io.canada.ca/feed', policy='prototype')
ATOM = b'''<feed xmlns="http://www.w3.org/2005/Atom"><entry><title>Release</title>
<link href="https://www.canada.ca/en/agency/news/2026/12/release.html"/>
<updated>2026-12-28T12:00:00Z</updated><author><name>Agency</name></author>
<summary>Do not retain this text.</summary></entry></feed>'''


class IntakeTests(unittest.TestCase):
    def test_fetch_success_is_not_feed_success_and_other_feeds_still_run(self):
        def transport(url):
            if url.endswith('/bad'):
                return url, 200, b'<html/>'
            return url, 200, ATOM

        with sqlite3.connect(':memory:') as db:
            results, cards = run([{**CANADA, 'id': 'bad', 'url': CANADA['url'] + '/bad'}, CANADA,
                                  {**CANADA, 'id': 'overlap'}], NOW, db, transport)
            self.assertEqual(results['feeds'][0]['rejected'], {'not_valid_feed': 1})
            self.assertEqual(results['feeds'][2]['rejected'], {'duplicate_article_url': 1})
            self.assertEqual((results['inserted'], results['visiblePrototype'], len(cards)), (1, 1, 1))
            self.assertEqual(db.execute('SELECT count(*) FROM intake_origins').fetchone()[0], 2)
            self.assertNotIn('Do not retain', '\n'.join(db.iterdump()))

    def test_only_pinned_canada_feed_can_use_updated_and_retain_a_headline(self):
        measured, hits = inspect({**CANADA, 'policy': 'measure'}, NOW, lambda url: (url, 200, ATOM))
        self.assertEqual(measured['rejected']['missing_publication_date'], 1)
        self.assertEqual(hits[0][-3:], ('', '', False))
        rejected, _ = inspect({**CANADA, 'policy': 'restricted'}, NOW, lambda _: self.fail('restricted fetch'))
        self.assertEqual(rejected['rejected'], {'automated_extraction_not_cleared': 1})

    def test_sample_is_bounded_before_freshness_and_credit_is_not_publisher(self):
        rss = b'''<rss><channel>''' + b'''<item><title>News</title><link>https://pub.example/story</link>
          <author>AFP</author><pubDate>Mon, 28 Dec 2026 12:00:00 GMT</pubDate></item>''' * 27 + b'</channel></rss>'
        row = dict(id='rss', publisher='Publisher', provider='', domain='pub.example', kind='direct',
                   policy='measure', url='https://pub.example/feed')
        result, hits = inspect(row, NOW, lambda url: (url, 200, rss))
        self.assertEqual((result['parsed'], result['fresh'], result['explicitAfpCredits']), (25, 25, 25))
        self.assertEqual(hits[0][1], 'Publisher')


if __name__ == '__main__':
    unittest.main()
