import json
import unittest
from unittest.mock import Mock

from govuk_content import retrieve


class GovUkContentTests(unittest.TestCase):
    url = 'https://www.gov.uk/government/news/example'

    def test_retrieves_only_official_release_and_strips_quoted_material(self):
        response = dict(base_path='/government/news/example', title='An update', document_type='news_story',
                        details=dict(body='<div><p>First paragraph.</p><blockquote><p>Third party</p></blockquote>'
                                          '<script>Hidden</script><p>Second paragraph.</p></div>'))
        transport = Mock(return_value=(json.dumps(response).encode(), '200', None, None))
        self.assertEqual(retrieve(self.url, 'An update', transport=transport), 'First paragraph.\nSecond paragraph.')
        self.assertEqual(transport.call_args.args[0]['feed_url'], 'https://www.gov.uk/api/content/government/news/example')
        with self.assertRaises(ValueError):
            retrieve(self.url, 'A different revision', transport=transport)

    def test_noncanonical_urls_never_reach_network(self):
        transport = Mock()
        for url in (self.url + '?unknown=1', 'https://www.gov.uk.evil.org/government/news/example',
                    'https://www.gov.uk/government/publications/example'):
            with self.assertRaises(ValueError):
                retrieve(url, 'An update', transport=transport)
        transport.assert_not_called()
