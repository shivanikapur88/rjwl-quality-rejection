"""Importer cases for dashboard v26 on SYNTHETIC workbooks (make_wip_workbooks.py). Prints one line per case and a JSON summary.
Usage: run_importer_cases.py <tools dir> <work dir> [<previous importer, for comparison>]
Each case: generate the workbooks, import them into an output folder that already holds an accepted import of the good workbooks, then
check the exit code, the expected message, and that CURRENT still names the earlier import (refused cases) or a new one (valid cases);
read_wip_current.py must then return a table whose check report agrees with it.
"failsecond" imports with WIP_FAIL_AFTER_CSV=1: the table is written into runs/.partial-<id>/, the report is not, CURRENT still names the
earlier import, no run folder without a report is visible, LAST_ATTEMPT.json says "started", and the reader warns but reads the earlier
import. "older" is a valid workbook dated August imported over a September import: refused, then accepted with --allow-older."""
import csv, hashlib, json, os, shutil, subprocess, sys
tools, work = sys.argv[1:3]; prev = sys.argv[3] if len(sys.argv) > 3 else None
imp = os.path.join(tools, 'parse_wip.py'); gen = os.path.join(tools, 'make_wip_workbooks.py'); reader = os.path.join(tools, 'read_wip_current.py')
CASES = [  # (mode, accepted?, text the refusal must contain / rows expected when accepted)
  ('good', True, 144), ('partial', True, 144), ('xldate', True, 144), ('newgroup', True, 146), ('emptysheet', True, 144),
  ('ht', False, 'DISAGREES'), ('mc', False, 'DISAGREES'), ('dupe', False, 'a second count'), ('swap', False, 'stage heading'),
  ('rename', False, 'stage headings for'), ('subtotal', False, 'DISAGREES'), ('subsum', False, 'DISAGREES'), ('nogrand', False, 'no grand total'),
  ('half', False, 'whole, non-negative'),
  # v26, Astra's review of v25
  ('baddate', False, 'not a real calendar date'), ('secondsheet', False, 'second populated sheet'), ('onhold', False, 'stage heading'),
  ('nosub', False, 'no SUB TOTAL row'), ('blanktotal', False, 'total cell is blank'), ('rowtotal', False, 'differs from its known parts'),
  ('losthead', False, 'outside any dated'),
  # v26, the Fable check
  ('footer', False, 'below the machining totals'), ('onlytotal', False, 'differs from its known parts'), ('bigtotal', False, 'differs from its known parts'),
  ('htdupmodel', False, 'appears twice'), ('mcdupmodel', False, 'appears twice'), ('blankname', False, 'no model name'), ('extracol', False, 'right of the TOTAL column'),
  ('afterG', False, 'more than one row below G.total'), ('secondtable', False, 'below the machining totals'), ('longdate', False, 'not a real calendar date'),
  ('year2062', False, 'not a real calendar date'), ('totalrow', False, 'total = before + OK'), ('older', False, 'earlier than the current import'),
  # v29, the second Fable check
  ('future', False, 'cannot be dated in the future'),
]
def gen_case(mode):
    d = os.path.join(work, 'wb', mode); shutil.rmtree(d, ignore_errors=True)
    subprocess.run(['python3', '-I', gen, d] + ([] if mode == 'good' else ['--tamper', mode]), check=True, capture_output=True); return d
def run(importer, d, outd, env=None, extra=()):
    return subprocess.run(['python3', '-I', importer, os.path.join(d, 'HT_WIP_synthetic.xlsx'), os.path.join(d, 'MC_WIP_synthetic.xlsx'), outd, *extra], capture_output=True, text=True, env={**os.environ, **(env or {})})
def current(outd):
    p = os.path.join(outd, 'CURRENT')
    return open(p).read().strip() if os.path.exists(p) else None
def pair_ok(outd):
    """read_wip_current.py reads the import CURRENT names, and its report checked exactly that table."""
    r = subprocess.run(['python3', '-I', reader, outd], capture_output=True, text=True)
    if r.returncode: return False
    data = open(r.stdout.strip(), 'rb').read(); rep = json.load(open(os.path.join(os.path.dirname(r.stdout.strip()), 'wip_checks.json')))
    return rep['csv_sha256'] == hashlib.sha256(data).hexdigest() and rep['run'] == current(outd)
def last(outd): return json.load(open(os.path.join(outd, 'LAST_ATTEMPT.json')))
good = gen_case('good'); res = {}
for mode, accept, expect in CASES:
    d = good if mode == 'good' else gen_case(mode); outd = os.path.join(work, 'out', mode); shutil.rmtree(outd, ignore_errors=True)
    run(imp, good, outd); before = current(outd)
    r = run(imp, d, outd); after = current(outd); msg = (r.stdout + r.stderr)
    if accept:
        rows = sum(1 for _ in csv.reader(open(os.path.join(outd, 'runs', after, 'wip_snapshots.csv')))) - 1
        ok = r.returncode == 0 and rows == expect and after != before and pair_ok(outd) and last(outd)['status'] == 'accepted'
        note = f'accepted, {rows} rows'
    else:
        ok = r.returncode == 1 and expect in msg and after == before and pair_ok(outd) and last(outd)['status'] == 'refused'
        note = 'refused: ' + next((l.strip() for l in msg.splitlines() if expect in l), msg.strip().splitlines()[-1] if msg.strip() else '')
        if mode == 'older':
            r2 = run(imp, d, outd, extra=['--allow-older']); ok = ok and r2.returncode == 0 and current(outd) != before and pair_ok(outd)
            note += ' | with --allow-older: ' + ('accepted' if r2.returncode == 0 else 'refused')
    if prev:
        po = os.path.join(work, 'prev', mode); shutil.rmtree(po, ignore_errors=True); os.makedirs(po); pr = run(prev, d, po)
        prows = None
        for root, _, files in os.walk(po):
            if 'wip_snapshots.csv' in files and pr.returncode == 0: prows = sum(1 for _ in open(os.path.join(root, 'wip_snapshots.csv'))) - 1
        note += f'   | previous importer: ' + (f'accepted, {prows} rows' if pr.returncode == 0 else 'refused')
    res[mode] = ok; print(f'{"PASS" if ok else "FAIL"}  {mode:<12} {note}', flush=True)
# failsecond: the table is written, then the import fails before its report; CURRENT keeps the earlier, consistent pair
outd = os.path.join(work, 'out', 'failsecond'); shutil.rmtree(outd, ignore_errors=True); run(imp, os.path.join(work, 'wb', 'partial'), outd); before = current(outd)
r = run(imp, good, outd, {'WIP_FAIL_AFTER_CSV': '1'}); runs = os.listdir(os.path.join(outd, 'runs'))
visible = [x for x in runs if not x.startswith('.')]; partial = [x for x in runs if x.startswith('.partial-')]
rd = subprocess.run(['python3', '-I', reader, outd], capture_output=True, text=True)
ok = (r.returncode != 0 and current(outd) == before and pair_ok(outd) and visible == [before] and len(partial) == 1
      and not os.path.exists(os.path.join(outd, 'runs', partial[0], 'wip_checks.json')) and last(outd)['status'] == 'started'
      and rd.returncode == 0 and 'WARNING' in rd.stderr and oct(os.stat(os.path.join(outd, 'CURRENT')).st_mode & 0o777) == '0o644')
r3 = run(imp, good, outd); ok = ok and r3.returncode == 0 and not any(x.startswith('.partial-') for x in os.listdir(os.path.join(outd, 'runs'))) and pair_ok(outd)
res['failsecond'] = ok; print(f'{"PASS" if ok else "FAIL"}  failsecond   the import failed after writing its table: CURRENT still names the earlier import, whose table and report agree; the reader warns; the next import clears the partial folder')
# lock (v29, Astra): A holds the OS lock (paused right after taking it); B is refused and removes nothing; A then finishes; a lock file
# that no process holds blocks nothing.
import time
outd = os.path.join(work, 'out', 'lock'); shutil.rmtree(outd, ignore_errors=True); run(imp, good, outd); before = current(outd)
flag = os.path.join(work, 'pause.flag'); open(flag, 'w').close(); [os.remove(f) for f in (flag + '.ready',) if os.path.exists(f)]
A = subprocess.Popen(['python3', '-I', imp, os.path.join(work, 'wb', 'partial', 'HT_WIP_synthetic.xlsx'), os.path.join(work, 'wb', 'partial', 'MC_WIP_synthetic.xlsx'), outd],
  env={**os.environ, 'IMPORT_PAUSE_AFTER_LOCK': flag}, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
t0 = time.time()
while not os.path.exists(flag + '.ready') and time.time() - t0 < 30: time.sleep(0.05)
os.makedirs(os.path.join(outd, 'runs', '.partial-A-staging'))
rb = run(imp, good, outd); b_refused = rb.returncode == 1 and 'another import' in rb.stdout and os.path.isdir(os.path.join(outd, 'runs', '.partial-A-staging')) and current(outd) == before
os.remove(flag); A.communicate(timeout=60); a_ok = A.returncode == 0 and current(outd) != before and pair_ok(outd)
open(os.path.join(outd, '.import.lock'), 'w').write('99999'); rc = run(imp, good, outd); c_ok = rc.returncode == 0 and pair_ok(outd)
res['lock'] = b_refused and a_ok and c_ok
print(f'{"PASS" if res["lock"] else "FAIL"}  lock         while A holds the lock B is refused and A\'s staging folder stays; A then completes; a lock file nobody holds blocks nothing')
# v30 (Astra): the older-period guard fails closed: CURRENT names a run whose table cannot be read -> an older import is refused and
# CURRENT kept; with --allow-older it replaces it knowingly
outd = os.path.join(work, 'out', 'unreadable'); shutil.rmtree(outd, ignore_errors=True); run(imp, good, outd); keep = current(outd)
os.remove(os.path.join(outd, 'runs', keep, 'wip_snapshots.csv')); od = gen_case('older'); u1 = run(imp, od, outd); u1c = current(outd); u2 = run(imp, od, outd, extra=['--allow-older'])
res['unreadable'] = u1.returncode == 1 and 'cannot be read' in u1.stdout and u1c == keep and u2.returncode == 0 and current(outd) != keep
print(f'{"PASS" if res["unreadable"] else "FAIL"}  unreadable   CURRENT names a run whose table is gone: an older import is refused and CURRENT kept; with --allow-older it replaces it')
print(json.dumps({'cases': res, 'all': all(res.values())}))
