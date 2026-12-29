import json
import os
import sqlite3
import unittest
from datetime import UTC, datetime
from pathlib import Path

from collector import SCHEMA, catalog
from edition import MAX_BYTES, MAX_CARDS, enrich
from export_demo import export


NOW = datetime(2026, 12, 27, tzinfo=UTC)
FED = 'https://www.federalreserve.gov/newsevents/pressreleases/'
GOV = 'https://www.gov.uk/government/news/'
SCI = 'https://www.scidev.net/global/news/'
ONS = 'https://www.ons.gov.uk/releases/'
EVENT_REVIEW = dict(eventKey='river-monitoring', eventTitle='River monitoring under review',
                    credit='Editorial attribution', licenseUrl='https://example.org/terms')


class ContinuousEditionTests(unittest.TestCase):
    def setUp(self):
        self.db = sqlite3.connect(':memory:')
        self.addCleanup(self.db.close)
        self.db.row_factory = sqlite3.Row
        self.db.executescript(SCHEMA)
        roster = catalog(Path(__file__).with_name('owner-seed.csv'), live=True)
        self.approved = {key: roster[key].copy() for key in ('federal-reserve', 'scidev', 'govuk', 'ons', 'nasa', 'bea', 'ema', 'global-news-world')}
        self.db.executemany('''INSERT INTO pilot_sources(id,outlet,feed_url,terms_url,decision,reviewer)
                               VALUES (:id,:outlet,:feed_url,:terms_url,:decision,:reviewer)''', self.approved.values())

    def report(self, number, source, title, url, *, published='2026-12-26', first_seen='2026-12-26',
               credit='', revision=1):
        self.db.execute('''INSERT INTO pilot_items(id,source_id,item_key,title,url,credit,published,
                                                  first_seen,revision,revision_hash)
                           VALUES (?,?,?,?,?,?,?,?,?,?)''',
                        (number, source, str(number), title, url, credit, published, first_seen, revision, 'current'))
        return f'{number}:{revision}:current'

    def test_only_display_policy_outputs_headlines_and_fixed_attribution(self):
        self.report(1, 'federal-reserve', 'Reserve notice', FED + 'bcreg20261226a.htm')
        self.report(2, 'scidev', 'Science discovery', SCI + 'discovery/', credit='Unpublished byline')
        self.report(3, 'govuk', 'New river walk scheme', GOV + 'river-walks', published=None)
        self.report(4, 'nasa', 'Collected only', 'https://www.nasa.gov/news-release/collection/')
        self.report(5, 'federal-reserve', 'Fed speech', 'https://www.federalreserve.gov/newsevents/speech/speech.htm')
        self.report(6, 'scidev', 'Wrong host', 'https://www.scidev.net.example.org/global/news/discovery/')
        self.report(7, 'govuk', 'Joint statement with partner', GOV + 'joint-statement')
        self.report(8, 'govuk', 'Sounds official', GOV + 'personal-news', credit='External partner')
        self.report(9, 'scidev', 'Insecure origin', SCI.replace('https:', 'http:') + 'insecure/')
        self.report(10, 'govuk', 'Private byline', GOV + 'news', credit='An external contributor')
        self.report(11, 'scidev', 'Another publisher', SCI + 'other/', credit='Third-party content')
        self.report(12, 'govuk', 'Off-path link', GOV + '%2e%2e/other')
        self.report(13, 'scidev', 'URL with credentials', 'https://www.scidev.net@www.scidev.net/global/news/unsafe/')
        edition = export(self.db, self.approved, {})
        self.assertEqual(enrich(self.db, self.approved, {}, edition, NOW), 3)
        cards = {card['id']: card for card in edition['events']}
        self.assertEqual(set(cards), {'report-1', 'report-2', 'report-3'})
        self.assertEqual(cards['report-1']['publishedAt'], '2026-12-26T00:00:00+00:00')
        self.assertEqual(set(cards['report-3']), {'id', 'title', 'mode', 'sources'})
        self.assertTrue(all(card['mode'] == 'source' for card in cards.values()))
        self.assertEqual(cards['report-1']['sources'][0]['credit'], 'Source: Federal Reserve Board')
        self.assertEqual(cards['report-2']['sources'][0]['credit'], 'Supplied by SciDev.Net')
        self.assertTrue(cards['report-3']['sources'][0]['licenseUrl'].endswith('/version/3/'))
        self.assertNotIn('Unpublished byline', json.dumps(edition))
        self.assertEqual(enrich(self.db, self.approved, {}, edition, NOW), 0)

    def test_database_and_catalog_must_still_match_exact_approved_policy(self):
        self.report(1, 'federal-reserve', 'Reserve notice', FED + 'notice.htm')
        self.report(2, 'scidev', 'Science discovery', SCI + 'discovery/')
        self.report(3, 'govuk', 'New scheme', GOV + 'scheme')
        self.db.execute("UPDATE pilot_sources SET decision='pending' WHERE id='federal-reserve'")
        self.approved['scidev']['reviewer'] = 'private-metadata-only'
        self.approved['govuk']['feed_url'] += '?changed=true'
        self.db.execute("UPDATE pilot_sources SET feed_url=? WHERE id='govuk'", (self.approved['govuk']['feed_url'],))
        edition = export(self.db, self.approved, {})
        self.assertEqual(enrich(self.db, self.approved, {}, edition, NOW), 0)
        self.assertEqual(edition['events'], [])

    def test_ons_requires_a_dated_release_not_a_future_or_undated_listing(self):
        self.report(1, 'ons', 'Published statistics', ONS + 'published', published='2026-12-26T09:30:00+00:00')
        self.report(2, 'ons', 'Scheduled release today', ONS + 'future', published='2026-12-27T09:30:00+00:00')
        self.report(3, 'ons', 'Release without a date', ONS + 'unknown', published=None)
        self.report(4, 'ons', 'Invalid release date', ONS + 'invalid', published='not-a-date')
        self.report(5, 'ons', 'About the office', 'https://www.ons.gov.uk/aboutus')
        edition = export(self.db, self.approved, {})
        self.assertEqual(enrich(self.db, self.approved, {}, edition, NOW), 1)
        card, = edition['events']
        self.assertEqual((card['id'], card['publishedAt']), ('report-1', '2026-12-26T09:30:00+00:00'))
        self.assertIn('Office for National Statistics (ONS)', card['sources'][0]['credit'])

    def test_reviewed_groups_and_withdrawals_win_over_source_duplicates(self):
        reviewed = self.report(1, 'govuk', 'River walk plan', GOV + 'walks')
        self.report(2, 'govuk', 'Same URL but new headline', GOV + 'walks')
        self.report(3, 'scidev', 'RIVER WALK PLAN!', SCI + 'walks/')
        self.report(4, 'govuk', 'Corrected report', GOV + 'correction', revision=2)
        revoked = self.report(5, 'federal-reserve', 'Withdrawn report', FED + 'withdrawn.htm')
        self.report(6, 'scidev', 'Different withdrawal', SCI + 'another/', revision=2)
        self.report(7, 'scidev', 'Independent story', SCI + 'independent/')
        self.report(8, 'govuk', 'Previous report', GOV + 'original')
        self.db.execute('''INSERT INTO pilot_revisions (item_id, revision, title, url, revision_hash)
                           VALUES (4, 1, 'Previous report', ?, 'superseded')''', (GOV + 'original',))
        reviews = {reviewed: {**EVENT_REVIEW, 'reviewedSummary': 'Edited note'},
                   '4:1:superseded': EVENT_REVIEW, revoked: None, '6:1:revoked': None}
        edition = export(self.db, self.approved, reviews)
        self.assertEqual(enrich(self.db, self.approved, reviews, edition, NOW), 1)
        manual, automatic = edition['events']
        self.assertEqual((manual['id'], manual['mode'], manual['reviewedSummary'], manual['publishedAt']),
                         ('event-river-monitoring', 'reviewed', 'Edited note', '2026-12-26T00:00:00+00:00'))
        self.assertEqual(automatic['id'], 'report-7')

    def test_bea_publishes_only_dated_first_party_news_from_the_pinned_feed(self):
        base = 'https://www.bea.gov/news/2026/'
        self.report(1, 'bea', 'Economic estimate', base + 'economic-estimate')
        self.report(2, 'bea', 'Vendor estimate', base + 'vendor-estimate', credit='External vendor')
        self.report(3, 'bea', 'Future estimate', base + 'future-estimate', published='2026-12-28')
        self.report(4, 'bea', 'Archived estimate', 'https://www.bea.gov/archive/economic-estimate')
        edition = export(self.db, self.approved, {})
        self.assertEqual(enrich(self.db, self.approved, {}, edition, NOW), 1)
        self.assertEqual(edition['events'][0]['sources'][0]['credit'], 'Source: U.S. Bureau of Economic Analysis')

    def test_ema_publishes_dated_agency_notices_not_external_or_unscoped_items(self):
        base = 'https://www.ema.europa.eu/en/news/'
        credit = 'News and press releases'
        self.report(1, 'ema', 'Agency notice', base + 'ema-board-update', credit=credit)
        self.report(2, 'ema', 'Contributed notice', base + 'ema-vendor-update', credit='External vendor')
        self.report(3, 'ema', 'External study', base + 'new-study', credit=credit)
        self.report(4, 'ema', 'Undated agency notice', base + 'ema-calendar-item', credit=credit, published=None)
        edition = export(self.db, self.approved, {})
        self.assertEqual(enrich(self.db, self.approved, {}, edition, NOW), 1)
        self.assertEqual(edition['events'][0]['sources'][0]['credit'], 'Source: European Medicines Agency')

    def test_global_news_rss_displays_canonical_headline_and_ap_reporting_credit(self):
        base = 'https://globalnews.ca/news/12208211/'
        self.report(1, 'global-news-world', 'Cubans in Havana worry what comes next',
                    base + 'cuba-us-strikes-reactions/', credit='The Associated Press',
                    published='2026-12-26T15:50:00+00:00')
        self.report(2, 'global-news-world', 'Homepage', 'https://globalnews.ca/',
                    published='2026-12-26T15:55:00+00:00')
        edition = export(self.db, self.approved, {})
        enrich(self.db, self.approved, {}, edition, NOW)
        article, = edition['events']
        self.assertEqual(article['sources'][0]['outlet'], 'Global News - World')
        self.assertEqual(article['sources'][0]['headline'], 'Cubans in Havana worry what comes next')
        self.assertEqual(article['sources'][0]['credit'], 'Source: Global News; reporting credit: Associated Press')
        self.assertEqual(article['sources'][0]['url'], base + 'cuba-us-strikes-reactions/')

    def test_global_news_keeps_the_named_publisher_byline(self):
        self.report(1, 'global-news-world', 'Cuba travel advisory',
                    'https://globalnews.ca/news/12208917/us-strikes-cuba-airspace-flights/',
                    credit='Saba Aziz')
        edition = export(self.db, self.approved, {})
        enrich(self.db, self.approved, {}, edition, NOW)
        article, = edition['events']
        self.assertEqual(article['sources'][0]['outlet'], 'Global News - World')
        self.assertEqual(article['sources'][0]['credit'], 'Source: Global News; byline: Saba Aziz')

    def test_recent_band_rotates_publishers_and_reserves_reviewed_cards_under_cap(self):
        reviews = {}
        for number in range(1, MAX_CARDS - 2):
            key = self.report(number, 'nasa', f'Manual title {number}', f'https://www.nasa.gov/{number}')
            reviews[key] = dict(credit='NASA', licenseUrl='https://www.nasa.gov/terms')
        self.report(MAX_CARDS - 2, 'federal-reserve', 'Newest reserve item', FED + 'newest.htm', published='2026-12-26')
        self.report(MAX_CARDS - 1, 'federal-reserve', 'Second reserve item', FED + 'second.htm', published='2026-12-25')
        self.report(MAX_CARDS, 'federal-reserve', 'Third reserve item', FED + 'third.htm', published='2026-12-24')
        self.report(MAX_CARDS + 1, 'govuk', 'Recent notice', GOV + 'recent', published='2026-12-23')
        self.report(MAX_CARDS + 2, 'scidev', 'Older science item', SCI + 'older/', published='2026-12-11')
        edition = export(self.db, self.approved, reviews)
        self.assertEqual(enrich(self.db, self.approved, reviews, edition, NOW), 3)
        self.assertEqual(len(edition['events']), 2000)
        self.assertEqual([card['id'] for card in edition['events'][-3:]],
                         [f'report-{number}' for number in (MAX_CARDS - 2, MAX_CARDS + 1, MAX_CARDS - 1)])

    def test_opt_in_index_links_are_fresh_scoped_deduplicated_and_separate_from_direct_counts(self):
        self.db.execute('CREATE TABLE indexed_reports(domain, url, seen)')
        path = '/world/new-public-transport-plan-announced'
        self.report(1, 'nasa', 'Private', 'https://www.dw.com/world/private-news-story-here')
        self.db.executemany('INSERT INTO indexed_reports VALUES (?,?,?)', [
            ('dw.com', 'https://www.dw.com' + path, '2026-12-26T23:00:00+00:00'),
            ('dw.com', 'https://dw.com' + path, '2026-12-26T22:00:00+00:00'),
            ('dw.com', 'https://www.dw.com/world/private-news-story-here', '2026-12-26T23:00:00+00:00'),
            ('dw.com', 'https://dw.com.other.test' + path, '2026-12-26T23:00:00+00:00'),
            ('dw.com', 'https://dw.com/tags/more-news-from-the-region', '2026-12-26T23:00:00+00:00'),
            ('dw.com', 'https://dw.com/world/earlier-metro-project-opens', '2026-12-25T23:00:00+00:00'),
            ('dw.com', 'https://dw.com/world/later-metro-project-opens', '2026-12-27T23:00:00+00:00')])
        edition = export(self.db, self.approved, {})
        enrich(self.db, self.approved, {}, edition, NOW)
        self.assertFalse(edition['events'])
        self.assertEqual(enrich(self.db, self.approved, {}, edition, NOW, include_index=True), 0)
        card, = edition['events']
        self.assertEqual((card['mode'], card['title']), ('indexed', 'new public transport plan announced'))
        self.assertNotIn('publishedAt', card)
        self.assertEqual(card['indexedAt'], '2026-12-26T23:00:00+00:00')

    def test_byte_budget_counts_escaped_text_and_preserves_progress(self):
        self.report(1, 'scidev', 'Headline ' + '🛰' * 140, SCI + 'big/')
        self.report(2, 'govuk', 'Small notice', GOV + 'small')
        edition = export(self.db, self.approved, {}, set())
        edition['progress']['padding'] = 'a' * (MAX_BYTES - 3200)
        self.assertEqual(enrich(self.db, self.approved, {}, edition, NOW), 1)
        self.assertEqual(edition['events'][0]['id'], 'report-2')
        self.assertEqual(len(edition['progress']['padding']), MAX_BYTES - 3200)
        payload = json.dumps(edition, ensure_ascii=True, indent=2) + '\n'
        self.assertLessEqual(len(payload.replace('\n', os.linesep).encode()), MAX_BYTES)

    def test_new_input_changes_next_edition_without_changing_existing_report_ids(self):
        self.report(1, 'scidev', 'Initial headline', SCI + 'original/')
        first = export(self.db, self.approved, {})
        enrich(self.db, self.approved, {}, first, NOW)
        self.report(2, 'federal-reserve', 'Later headline', FED + 'later.htm', published='2026-12-26T15:00:00Z')
        second = export(self.db, self.approved, {})
        self.assertEqual(enrich(self.db, self.approved, {}, second, NOW), 2)
        self.assertEqual([card['id'] for card in second['events']], ['report-2', 'report-1'])
        self.assertEqual(first['events'][0], second['events'][1])


if __name__ == '__main__':
    unittest.main()
