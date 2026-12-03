"""Die-wise importer cases for dashboard v27 on SYNTHETIC workbooks (make_die_workbook.py). One line per case and a JSON summary.
Usage: run_die_cases.py <tools dir> <work dir>
Each case is imported into an output folder that already holds an accepted import of the good workbook; a refused case must exit 1 with
its message and leave CURRENT on the earlier import; an accepted case must make a new import current whose report records both tables'
SHA-256. "plantaa" is refused without --casting-from-columns and accepted with it (the sheet Totals kept in plant_casting_total).
"failsecond": a failure after the tables are written leaves the earlier import current and no visible run folder without a report."""
import csv, hashlib, json, os, shutil, subprocess, sys
tools, work = sys.argv[1:3]
imp, gen = os.path.join(tools, 'parse_die.py'), os.path.join(tools, 'make_die_workbook.py')
CASES = [('good', True, 11), ('plantaa', False, 'pass --casting-from-columns'), ('crambad', False, 'CRAM Total = its defect columns'),
  ('overall', False, 'Overall Rejection = casting Total + CRAM Total'), ('totalrow', False, 'Total row'), ('dupdie', False, 'appears twice'),
  ('half', False, 'not a whole number'), ('partial', False, 'partly blank'), ('nowarmup', False, 'expected Warm-Up'), ('duphead', False, 'headings repeated'),
  ('nototal', False, 'headings do not show'), ('secondsheet', False, 'populated sheets'), ('nomonth', False, 'no month'),
  ('belowtotal', False, 'below the Total row'), ('rightcol', False, 'right of Overall Rejection %')]
def gen_case(mode):
    d = os.path.join(work, 'wb', mode); shutil.rmtree(d, ignore_errors=True)
    subprocess.run(['python3', '-I', gen, d] + ([] if mode == 'good' else ['--tamper', mode]), check=True, capture_output=True); return os.path.join(d, 'DIE_synthetic.xlsx')
run = lambda wbk, outd, extra=(), env=None: subprocess.run(['python3', '-I', imp, wbk, outd, *extra], capture_output=True, text=True, env={**os.environ, **(env or {})})
cur = lambda outd: open(os.path.join(outd, 'CURRENT')).read().strip() if os.path.exists(os.path.join(outd, 'CURRENT')) else None
def pair_ok(outd):
    r = os.path.join(outd, 'runs', cur(outd)); rep = json.load(open(os.path.join(r, 'die_checks.json')))
    return all(rep[k + '_sha256'] == hashlib.sha256(open(os.path.join(r, k + '.csv'), 'rb').read()).hexdigest() for k in ('die_rejects', 'die_defects')) and rep['run'] == cur(outd)
good = gen_case('good'); res = {}
for mode, accept, expect in CASES:
    wbk = good if mode == 'good' else gen_case(mode); outd = os.path.join(work, 'out', mode); shutil.rmtree(outd, ignore_errors=True)
    run(good, outd); before = cur(outd); r = run(wbk, outd); after = cur(outd); msg = r.stdout + r.stderr
    if accept:
        rows = list(csv.DictReader(open(os.path.join(outd, 'runs', after, 'die_rejects.csv'))))
        ok = r.returncode == 0 and len(rows) == expect and after != before and pair_ok(outd)
        hf = next(x for x in rows if x['die'] == 'S24'); ab = next(x for x in rows if x['model'] == 'ABVA RR')
        ok = ok and hf['production'] == '' and hf['customer'] == 'Hero' and ab['cram_reported'] == '0' and ab['cram'] == '' and not any(x['die'] == 'S9' for x in rows)
        note = f'accepted, {len(rows)} dies (S24 no production, ABVA RR CRAM not reported, BETA 17 S9 listed without entries)'
    else:
        ok = r.returncode == 1 and expect in msg and after == before and pair_ok(outd)
        note = 'refused: ' + next((l.strip() for l in msg.splitlines() if expect in l), msg.strip().splitlines()[-1] if msg.strip() else '')[:170]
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
print(json.dumps({'cases': res, 'all': all(res.values())}))
