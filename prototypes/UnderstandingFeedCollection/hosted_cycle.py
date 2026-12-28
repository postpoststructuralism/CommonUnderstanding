"""Run one hosted collection, optional analysis, and reviewed publication cycle."""

import argparse
import json
import os
import subprocess
import sys
from pathlib import Path
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parent


def run_script(name, args):
    env = os.environ.copy()
    if name == 'luna.py' and not env.get('AZURE_OPENAI_API_KEY'):
        endpoint = urlsplit(args[args.index('--endpoint') + 1]).hostname
        foundry = urlsplit(env.get('AzureFoundry__Endpoint', ''))
        if endpoint and foundry.scheme == 'https' and foundry.hostname == endpoint.replace(
                '.openai.azure.com', '.services.ai.azure.com') and endpoint.endswith('.openai.azure.com'):
            env['AZURE_OPENAI_API_KEY'] = env.get('AzureFoundry__ApiKey', '')
    return subprocess.run([sys.executable, '-B', str(ROOT / name), *map(str, args)],
                          check=False, timeout=900, env=env).returncode


def cycle(work, snapshot, run=run_script):
    db = work / 'live.sqlite'
    catalog = work / 'owner-seed.csv'
    reviews = work / 'seed-reviews.json'
    if not all(path.is_file() for path in (db, catalog, reviews)):
        raise ValueError('Install the migrated ledger, approved catalog and review file before running')
    common = ['--db', db, '--catalog', catalog]
    failures = []

    def stage(name, args):
        try:
            if run(name, args):
                failures.append(name)
        except subprocess.TimeoutExpired:
            failures.append(name)
            print(f'{name} exceeded its time limit', file=sys.stderr)

    stage('collector.py', [*common, '--live', '--once'])
    if (work / 'gdelt-enabled').is_file():
        stage('discovery.py', ['--db', db])
    config = work / 'luna-settings.json'
    if config.exists():
        try:
            settings = json.loads(config.read_text(encoding='utf-8-sig'))
            if not isinstance(settings, dict) or type(settings.get('enabled')) is not bool:
                raise ValueError('enabled must be a boolean')
            if settings['enabled']:
                sources = settings['sourceIds']
                if not isinstance(sources, list) or not sources or not all(isinstance(s, str) and s for s in sources):
                    raise ValueError('sourceIds must be a nonempty string array')
                args = [*common, '--confirm-verified-config', '--permitted-revisions', work / 'luna-permissions.json']
                for flag, field in (('endpoint', 'endpoint'), ('deployment', 'deployment'),
                                    ('input-rate', 'inputRate'), ('output-rate', 'outputRate'),
                                    ('input-token-ceiling', 'inputTokenCeiling'), ('pricing-reference', 'pricingReference')):
                    value = settings[field]
                    if type(value) not in (str, int) or not str(value).strip():
                        raise ValueError(f'invalid {field}')
                    args.extend((f'--{flag}', value))
                for source in sources:
                    args.extend(('--allow-source', source))
                args.append('--digest')
                excerpts = work / 'luna-excerpts.json'
                if excerpts.exists():
                    args.extend(('--excerpts', excerpts))
                releases = work / 'luna-govuk-releases.json'
                if releases.exists():
                    args.extend(('--govuk-releases', releases))
                stage('luna.py', args)
        except (ValueError, OSError, KeyError) as error:
            failures.append('luna configuration')
            print(f'Luna configuration error ({type(error).__name__})', file=sys.stderr)

    stage('digest.py', [*common, '--refresh-private'])
    # Also refresh after a failed poll so permission withdrawals still take effect.
    stage('export_demo.py', [*common, '--reviews', reviews, '--output', snapshot, '--progress'])
    if failures:
        print(f'Cycle ended with errors: {", ".join(failures)}', file=sys.stderr)
    return int(bool(failures))


def main():
    import fcntl

    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--work', type=Path, required=True)
    parser.add_argument('--snapshot', type=Path, required=True)
    args = parser.parse_args()
    try:
        work = args.work.resolve(strict=True)
        snapshot = args.snapshot.resolve()
        if not snapshot.is_relative_to(work.parent) or snapshot.is_relative_to(work):
            raise ValueError('Snapshot must be beside the private worker folder, not inside it')
        with (work / 'cycle.lock').open('a') as lock:
            try:
                fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except BlockingIOError:
                print('Another collection cycle is running; skipped.')
                return 0
            return cycle(work, snapshot)
    except (OSError, ValueError) as error:
        parser.exit(1, f'Hosted cycle stopped: {error}\n')


if __name__ == '__main__':
    sys.exit(main())
