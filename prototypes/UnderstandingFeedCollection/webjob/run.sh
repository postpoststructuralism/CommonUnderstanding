#!/bin/sh
set -eu
umask 077
python3 -c 'import sqlite3, sys; assert sys.version_info >= (3, 11); sqlite3.connect(":memory:").execute("SELECT value FROM json_each(\x27[1]\x27)").fetchone()' || {
    echo 'World Events WebJob requires Python 3.11 and SQLite JSON support.' >&2
    exit 1
}
if [ ! -f /home/data/world-events-worker/enabled ]; then
    echo 'World Events runtime verified; collection is not enabled.'
    exit 0
fi
exec python3 -B "$(dirname "$0")/hosted_cycle.py" \
    --work /home/data/world-events-worker --snapshot /home/data/world-events-seed.json
