"""Die-wise importer cases for dashboard v27 on SYNTHETIC workbooks (make_die_workbook.py). One line per case and a JSON summary.
Usage: run_die_cases.py <tools dir> <work dir>
Each case is imported into an output folder that already holds an accepted import of the good workbook; a refused case must exit 1 with
its message and leave CURRENT on the earlier import; an accepted case must make a new import current whose report records both tables'
SHA-256. "plantaa" is refused without --casting-from-columns and accepted with it (the sheet Totals kept in plant_casting_total).
"failsecond": a failure after the tables are written leaves the earlier import current and no visible run folder without a report.
v28: the layout is written once from the good workbook (--write-layout) and every import passes --layout. "lostcol" and "renamedcol" are
refused even with --casting-from-columns. "lock": with a live import's lock (and its .partial folder) in place, a second import refuses
and removes nothing; a lock left by a process that no longer runs is cleared and the import proceeds. Accepted imports: both tables
carry one and the same import_id."""
import csv, hashlib, json, os, shutil, subprocess, sys
tools, work = sys.argv[1:3]
imp, gen = os.path.join(tools, 'parse_die.py'), os.path.join(tools, 'make_die_workbook.py')
CASES = [('good', True, 11), ('plantaa', False, 'pass --casting-from-columns'), ('crambad', False, 'CRAM Total = its defect columns'),
  ('overall', False, 'Overall Rejection = casting Total + CRAM Total'), ('totalrow', False, 'Total row'), ('dupdie', False, 'appears twice'),
  ('half', False, 'not a whole number'), ('partial', False, 'partly blank'), ('nowarmup', False, 'expected Warm-Up'), ('duphead', False, 'headings repeated'),
  ('nototal', False, 'headings do not show'), ('secondsheet', False, 'populated sheets'), ('nomonth', False, 'no month'),
  ('belowtotal', False, 'below the Total row'), ('rightcol', False, 'right of Overall Rejection %'),
  ('lostcol', False, 'headings differ from layout'), ('renamedcol', False, 'headings differ from layout'), ('pctbad', False, 'S2: Overall Rejection % = Overall Rejection'), ('pcttotal', False, 'Total row, Overall Rejection % = Overall Rejection'),
  ('emptyctrl', False, 'non-zero totals but no defect cells')]
def gen_case(mode):
    d = os.path.join(work, 'wb', mode); shutil.rmtree(d, ignore_errors=True)
    subprocess.run(['python3', '-I', gen, d] + ([] if mode == 'good' else ['--tamper', mode]), check=True, capture_output=True); return os.path.join(d, 'DIE_synthetic.xlsx')
LAYOUT = os.path.join(work, 'layout.json')
run = lambda wbk, outd, extra=(), env=None: subprocess.run(['python3', '-I', imp, wbk, outd, '--layout', LAYOUT, *extra], capture_output=True, text=True, env={**os.environ, **(env or {})})
cur = lambda outd: open(os.path.join(outd, 'CURRENT')).read().strip() if os.path.exists(os.path.join(outd, 'CURRENT')) else None
def pair_ok(outd):
    r = os.path.join(outd, 'runs', cur(outd)); rep = json.load(open(os.path.join(r, 'die_checks.json')))
    return all(rep[k + '_sha256'] == hashlib.sha256(open(os.path.join(r, k + '.csv'), 'rb').read()).hexdigest() for k in ('die_rejects', 'die_defects')) and rep['run'] == cur(outd)
good = gen_case('good'); res = {}
subprocess.run(['python3', '-I', imp, good, os.path.join(work, 'layout_out'), '--write-layout', LAYOUT], capture_output=True)
def one_id(outd):
    r = os.path.join(outd, 'runs', cur(outd)); ids = {x['import_id'] for k in ('die_rejects', 'die_defects') for x in csv.DictReader(open(os.path.join(r, k + '.csv')))}
    return ids == {cur(outd)}
for mode, accept, expect in CASES:
    wbk = good if mode == 'good' else gen_case(mode); outd = os.path.join(work, 'out', mode); shutil.rmtree(outd, ignore_errors=True)
    run(good, outd); before = cur(outd); r = run(wbk, outd); after = cur(outd); msg = r.stdout + r.stderr
    if accept:
        rows = list(csv.DictReader(open(os.path.join(outd, 'runs', after, 'die_rejects.csv'))))
        ok = r.returncode == 0 and len(rows) == expect and after != before and pair_ok(outd) and one_id(outd)
        hf = next(x for x in rows if x['die'] == 'S24'); ab = next(x for x in rows if x['model'] == 'ABVA RR')
        ok = ok and hf['production'] == '' and hf['customer'] == 'Hero' and ab['cram_reported'] == '0' and ab['cram'] == '' and not any(x['die'] == 'S9' for x in rows)
        note = f'accepted, {len(rows)} dies (S24 no production, ABVA RR CRAM not reported, BETA 17 S9 listed without entries)'
    else:
        ok = r.returncode == 1 and expect in msg and after == before and pair_ok(outd)
        note = 'refused: ' + next((l.strip() for l in msg.splitlines() if expect in l), msg.strip().splitlines()[-1] if msg.strip() else '')[:170]
        if mode in ('lostcol', 'renamedcol'):
            r2 = run(wbk, outd, ['--casting-from-columns']); ok = ok and r2.returncode == 1 and expect in (r2.stdout + r2.stderr) and cur(outd) == before
            note += ' | with --casting-from-columns: ' + ('refused' if r2.returncode == 1 else 'ACCEPTED')
        if mode == 'plantaa':
            r2 = run(wbk, outd, ['--casting-from-columns']); rep = json.load(open(os.path.join(outd, 'runs', cur(outd), 'die_checks.json')))
            rows = list(csv.DictReader(open(os.path.join(outd, 'runs', cur(outd), 'die_rejects.csv'))))
            diff = [x for x in rows if x['plant_casting_total'] != '' and int(x['plant_casting_total']) != int(x['warm_up']) + int(x['casting_defects'])]
            ok = ok and r2.returncode == 0 and rep['casting_from_columns'] and len(rep['casting_total_differs']) == 2 and len(diff) == 2 and pair_ok(outd)
            note += f' | with --casting-from-columns: {"accepted" if r2.returncode == 0 else "refused"}, {len(diff)} dies keep a differing sheet Total'
    res[mode] = ok; print(f'{"PASS" if ok else "FAIL"}  {mode:<12} {note}', flush=True)
outd = os.path.join(work, 'out', 'failsecond'); shutil.rmtree(outd, ignore_errors=True); run(good, outd); before = cur(outd)
r = run(gen_case('plantaa'), outd, ['--casting-from-columns'], {'DIE_FAIL_AFTER_CSV': '1'}); runs = os.listdir(os.path.join(outd, 'runs'))
ok = r.returncode != 0 and cur(outd) == before and pair_ok(outd) and [x for x in runs if not x.startswith('.')] == [before] and json.load(open(os.path.join(outd, 'LAST_ATTEMPT.json')))['status'] == 'started'
res['failsecond'] = ok; print(f'{"PASS" if ok else "FAIL"}  failsecond   a failure after the tables leaves the earlier import current, with no visible run folder lacking its report')
# lock: a live import's lock and working folder; then a stale lock
outd = os.path.join(work, 'out', 'lock'); shutil.rmtree(outd, ignore_errors=True); run(good, outd); before = cur(outd)
os.makedirs(os.path.join(outd, 'runs', '.partial-live')); open(os.path.join(outd, '.import.lock'), 'w').write(str(os.getpid()))
r = run(good, outd); live_ok = r.returncode == 1 and 'another import' in r.stdout and os.path.isdir(os.path.join(outd, 'runs', '.partial-live')) and cur(outd) == before
dead = subprocess.Popen(['true']); dead.wait(); open(os.path.join(outd, '.import.lock'), 'w').write(str(dead.pid))
r = run(good, outd); stale_ok = r.returncode == 0 and cur(outd) != before and not os.path.exists(os.path.join(outd, '.import.lock')) and pair_ok(outd)
res['lock'] = live_ok and stale_ok; print(f'{"PASS" if res["lock"] else "FAIL"}  lock         a running import\'s lock: refused, its working folder kept; a stale lock: cleared and imported')
print(json.dumps({'cases': res, 'all': all(res.values())}))
