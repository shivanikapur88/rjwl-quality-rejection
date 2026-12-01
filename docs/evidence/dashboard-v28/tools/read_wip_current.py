"""Read the current WIP import (dashboard v26). Usage: read_wip_current.py <out dir> [<copy to>]
Follows out/CURRENT to out/runs/<run>/, checks that the check report names that run and that its csv_sha256 equals the table's SHA-256,
then prints the table's path (or copies it to <copy to>). Exit 1, with the reason, when CURRENT is missing or the pair does not agree.
Warns (stderr, exit 0) when out/LAST_ATTEMPT.json shows a later attempt that did not become current (refused, or failed part-way)."""
import hashlib, json, os, shutil, sys
out = sys.argv[1]
def fail(msg): print('NOT READ: ' + msg); sys.exit(1)
try: run = open(os.path.join(out, 'CURRENT')).read().strip()
except OSError: fail('no CURRENT in ' + out)
rdir = os.path.join(out, 'runs', run)
try: data = open(os.path.join(rdir, 'wip_snapshots.csv'), 'rb').read(); rep = json.load(open(os.path.join(rdir, 'wip_checks.json')))
except (OSError, ValueError) as e: fail(f'run {run} is incomplete ({e})')
if rep.get('run') != run: fail(f'the check report in {run} names run {rep.get("run")}')
if rep.get('csv_sha256') != hashlib.sha256(data).hexdigest(): fail(f'the table in {run} is not the one its check report checked')
if not all(c.get('ok') for c in rep.get('checks', [])): fail(f'the check report of {run} records a disagreement')
try:
    last = json.load(open(os.path.join(out, 'LAST_ATTEMPT.json')))
    if last.get('run') != run: print(f'WARNING: a later import attempt ({last.get("started")}) ended "{last.get("status")}"; the current import is still {run}', file=sys.stderr)
except (OSError, ValueError): pass
if len(sys.argv) > 2: shutil.copyfile(os.path.join(rdir, 'wip_snapshots.csv'), sys.argv[2]); print(sys.argv[2])
else: print(os.path.join(rdir, 'wip_snapshots.csv'))
