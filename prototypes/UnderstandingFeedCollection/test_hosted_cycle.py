import json
import subprocess
import unittest
from pathlib import Path
from tempfile import TemporaryDirectory

from hosted_cycle import cycle


class HostedCycleTests(unittest.TestCase):
    def setUp(self):
        temporary = TemporaryDirectory()
        self.addCleanup(temporary.cleanup)
        self.snapshot = Path(temporary.name) / 'edition.json'
        self.work = self.snapshot.parent / 'worker'
        self.work.mkdir()
        for name in ('live.sqlite', 'seed-reviews.json', 'owner-seed.csv'):
            (self.work / name).touch()

    def test_no_inference_without_configuration_and_export_after_poll_failure(self):
        calls = []

        def run(name, args):
            calls.append((name, args))
            if name == 'collector.py':
                raise subprocess.TimeoutExpired(name, 900)
            return 0

        self.assertEqual(cycle(self.work, self.snapshot, run), 1)
        self.assertEqual([name for name, _ in calls], ['collector.py', 'digest.py', 'export_demo.py'])

    def test_explicit_inference_stays_between_collection_and_reviewed_export(self):
        (self.work / 'luna-settings.json').write_text(json.dumps(dict(
            enabled=True, endpoint='https://example.openai.azure.com', deployment='gpt-6-luna',
            inputRate='1', outputRate='3', inputTokenCeiling=4096, pricingReference='verified',
            sourceIds=['allowed'])), encoding='utf-8')
        calls = {}

        def run(name, args):
            calls[name] = args
            return 0

        self.assertEqual(cycle(self.work, self.snapshot, run), 0)
        self.assertEqual(list(calls), ['collector.py', 'luna.py', 'digest.py', 'export_demo.py'])
        self.assertIn('--refresh-private', calls['digest.py'])
        self.assertIn(self.work / 'luna-permissions.json', calls['luna.py'])
        self.assertIn(self.work / 'seed-reviews.json', calls['export_demo.py'])
        self.assertIn('--progress', calls['export_demo.py'])


if __name__ == '__main__':
    unittest.main()
