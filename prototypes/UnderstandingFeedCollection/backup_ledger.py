"""Create and integrity-check a private SQLite cutover backup. Pause its writer first."""
import argparse
import sqlite3
from contextlib import closing
from pathlib import Path


def backup(source, target):
    with closing(sqlite3.connect(source.resolve(strict=True).as_uri() + '?mode=ro', uri=True)) as live:
        with target.open('xb'):
            pass
        try:
            with closing(sqlite3.connect(target)) as copy:
                live.backup(copy)
                if copy.execute('PRAGMA integrity_check').fetchall() != [('ok',)]:
                    raise ValueError('Backup integrity check failed')
                copy.execute('SELECT count(*) FROM pilot_items').fetchone()
        except (ValueError, OSError, sqlite3.Error):
            target.unlink()
            raise


def main():
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument('--source', type=Path, required=True)
    cli.add_argument('--target', type=Path, required=True)
    args = cli.parse_args()
    try:
        backup(args.source, args.target)
    except (ValueError, OSError, sqlite3.Error) as error:
        cli.exit(1, f'Backup failed: {error}\n')
    print('Cutover backup verified.')


if __name__ == '__main__':
    main()
