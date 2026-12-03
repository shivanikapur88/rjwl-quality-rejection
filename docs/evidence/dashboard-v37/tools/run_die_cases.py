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
import csv, hashlib, json, os, shutil, subprocess, sys, tempfile
tools, work = sys.argv[1:3]
imp, gen = os.path.join(tools, 'parse_die.py'), os.path.join(tools, 'make_die_workbook.py')
CASES = [('good', True, 11), ('plantaa', False, 'pass --casting-from-columns'), ('crambad', False, 'CRAM Total = its defect columns'),
  ('overall', False, 'Overall Rejection = casting Total + CRAM Total'), ('totalrow', False, 'Total row'), ('dupdie', False, 'appears twice'),
  ('half', False, 'not a whole number'), ('partial', False, 'partly blank'), ('nowarmup', False, 'expected Warm-Up'), ('duphead', False, 'headings repeated'),
  ('nototal', False, 'headings do not show'), ('secondsheet', False, 'populated sheets'), ('nomonth', False, 'no month'),
  ('belowtotal', False, 'below the Total row'), ('rightcol', False, 'right of Overall Rejection %'),
  ('lostcol', False, 'headings differ from layout'), ('renamedcol', False, 'headings differ from layout'), ('pctbad', False, 'S2: Overall Rejection % = Overall Rejection'), ('pcttotal', False, 'Total row, Overall Rejection % = Overall Rejection'),
  ('emptyctrl', False, 'non-zero totals but no defect cells'),
  ('pcttext', False, "is '99%', not a number"), ('pctref', False, "is '#REF!', not a number"), ('pctblanktotal', False, "Total row's Overall Rejection % is None"),
  ('older', False, 'earlier than the current import'),
  ('future', False, 'after the current month'), ('dupcase', False, 'appears twice'),
  ('modelcase', False, 'is spelled 2 ways'),
  # v30 (Astra, review of v29)
  ('noverall', False, 'reports a stage but its Overall Rejection is blank'), ('zeroref', False, "has no production but its Overall Rejection % is '#REF!'"),
  ('zerodiv', True, 11),
  # v31 (Astra, review of v30)
  ('zeroverall', False, 'ALPHA FR S3 reports a stage but its Overall Rejection is blank'),
  # v32 (Astra, review of v31): model names outside ASCII and outside the BMP are valid; the digests are recomputed in the byte form
  ('unicode', True, 11)]
def gen_case(mode):
    d = os.path.join(work, 'wb', mode); shutil.rmtree(d, ignore_errors=True)
    subprocess.run(['python3', '-I', gen, d] + ([] if mode == 'good' else ['--tamper', mode]), check=True, capture_output=True); return os.path.join(d, 'DIE_synthetic.xlsx')
LAYOUT, PINNED = os.path.join(work, 'layout.json'), os.path.join(work, 'approved_layouts.json')
run = lambda wbk, outd, extra=(), env=None: subprocess.run(['python3', '-I', imp, wbk, outd, '--layout', LAYOUT, *extra], capture_output=True, text=True, env={**os.environ, **(env or {})})
cur = lambda outd: open(os.path.join(outd, 'CURRENT')).read().strip() if os.path.exists(os.path.join(outd, 'CURRENT')) else None
def pair_ok(outd):
    r = os.path.join(outd, 'runs', cur(outd)); rep = json.load(open(os.path.join(r, 'die_checks.json')))
    return all(rep[k + '_sha256'] == hashlib.sha256(open(os.path.join(r, k + '.csv'), 'rb').read()).hexdigest() for k in ('die_rejects', 'die_defects')) and rep['run'] == cur(outd)
good = gen_case('good'); res = {}
CAND = os.path.join(work, 'layout.candidate.json')
for f in (CAND, LAYOUT): os.path.exists(f) and os.remove(f)
subprocess.run(['python3', '-I', imp, good, os.path.join(work, 'layout_out'), '--write-layout', CAND], capture_output=True)
subprocess.run(['python3', '-I', os.path.join(tools, 'approve_layout.py'), CAND, LAYOUT, '--version', '1', '--by', 'synthetic reviewer'], check=True, capture_output=True)
json.dump({'approved': [{'sha256': hashlib.sha256(open(LAYOUT, 'rb').read()).hexdigest(), 'version': 1, 'note': 'synthetic test layout'}]}, open(PINNED, 'w'))   # v29: the reviewed list
# v29 (second Fable check): parse_die.py has no option to name another list; the suite points at its own list through this variable,
# which the import records in die_checks.json (the "list" cases below check that, and that the option is refused)
os.environ['PARSE_DIE_TEST_APPROVED_LIST'] = PINNED
os.environ['PARSE_DIE_TEST_OUTPUT_ROOT'] = work   # v30 (Astra): the test list is honoured only for output inside the suite's own folder
def one_id(outd):
    r = os.path.join(outd, 'runs', cur(outd)); ids = {x['import_id'] for k in ('die_rejects', 'die_defects') for x in csv.DictReader(open(os.path.join(r, k + '.csv')))}
    return ids == {cur(outd)}
REJ_COLS = ['month', 'import_id', 'customer', 'model', 'die', 'production', 'warm_up', 'casting_defects', 'cram', 'casting_reported', 'cram_reported', 'plant_casting_total', 'plant_overall', 'defect_rows', 'table_rows', 'table_production', 'table_rejects', 'defect_qty']
DEF_COLS = ['month', 'import_id', 'model', 'die', 'stage', 'defect', 'qty']
for mode, accept, expect in CASES:
    wbk = good if mode == 'good' else gen_case(mode); outd = os.path.join(work, 'out', mode); shutil.rmtree(outd, ignore_errors=True)
    run(good, outd); before = cur(outd); r = run(wbk, outd); after = cur(outd); msg = r.stdout + r.stderr
    if accept:
        rows = list(csv.DictReader(open(os.path.join(outd, 'runs', after, 'die_rejects.csv'))))
        ok = r.returncode == 0 and len(rows) == expect and after != before and pair_ok(outd) and one_id(outd)
        nd = sum(1 for _ in csv.DictReader(open(os.path.join(outd, 'runs', after, 'die_defects.csv'))))
        ok = ok and all(x['defect_rows'] == str(nd) for x in rows)   # v29: the defect table's row count travels with the totals
        hf = next(x for x in rows if x['die'] == 'S24'); ab = next(x for x in rows if x['model'] == 'ABVA RR')
        ok = ok and hf['production'] == '' and hf['customer'] == 'Hero' and ab['cram_reported'] == '0' and ab['cram'] == '' and not any(x['die'] == 'S9' for x in rows)
        # v30 (Astra): the totals table's own controls on every row: its row count, wheels cast, rejects and the defect quantity
        dq = sum(int(x['qty']) for x in csv.DictReader(open(os.path.join(outd, 'runs', after, 'die_defects.csv'))))
        want = {'table_rows': str(len(rows)), 'table_production': str(sum(int(x['production'] or 0) for x in rows)),
                'table_rejects': str(sum(int(x['warm_up'] or 0) + int(x['casting_defects'] or 0) + int(x['cram'] or 0) for x in rows)), 'defect_qty': str(dq)}
        ok = ok and all(all(x[k] == v for k, v in want.items()) for x in rows)
        # v31 (Astra): the content digests, recomputed here from the tables as written, equal on every row; the page computes the same
        lp = lambda b: str(len(b)).encode() + b':' + b   # v32: the byte form (fields and rows length-prefixed, rows sorted by bytes)
        dg = lambda rs, cols: hashlib.sha256(b''.join(lp(x) for x in sorted(b''.join(lp(r[c].encode('utf-8')) for c in cols) for r in rs))).hexdigest()
        defs_ = list(csv.DictReader(open(os.path.join(outd, 'runs', after, 'die_defects.csv'))))
        ok = ok and all(x['table_digest'] == dg(rows, REJ_COLS) and x['defect_digest'] == dg(defs_, DEF_COLS) for x in rows)
        note = f'accepted, {len(rows)} dies (S24 no production, ABVA RR CRAM not reported, BETA 17 S9 listed without entries)'
    else:
        ok = r.returncode == 1 and expect in msg and after == before and pair_ok(outd)
        note = 'refused: ' + next((l.strip() for l in msg.splitlines() if expect in l), msg.strip().splitlines()[-1] if msg.strip() else '')[:170]
        if mode == 'older':
            r2 = run(wbk, outd, ['--allow-older']); ok = ok and r2.returncode == 0 and cur(outd) != before
            note += ' | with --allow-older: ' + ('accepted' if r2.returncode == 0 else 'refused')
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
# v30 (owner, the corrected November sheet): --blank-as-zero "MODEL|DIE" reads the blank cells of that named row's partly blank block as 0
outd = os.path.join(work, 'out', 'blankzero'); shutil.rmtree(outd, ignore_errors=True); run(good, outd); before = cur(outd)
g25 = next(x for x in csv.DictReader(open(os.path.join(outd, 'runs', before, 'die_rejects.csv'))) if x['die'] == 'S25')
ws_, wbad = gen_case('sparse'), gen_case('sparsebad')
r1 = run(ws_, outd)                                                    # no option: refused as partly blank
r2 = run(ws_, outd, ['--blank-as-zero', 'HF FRONT|S24'])               # another row named: S25 still refused, and the stale name refused
r3 = run(wbad, outd, ['--blank-as-zero', 'HF FRONT|S25'])              # a real figure missing: the Total no longer equals the 0-filled cells
r5 = run(ws_, outd, ['--blank-as-zero', 'S25'])                        # not "MODEL|DIE"
r6 = run(ws_, outd, ['--blank-as-zero'])                               # no value
refused_ok = (r1.returncode == 1 and 'S25 are partly blank' in r1.stdout and r2.returncode == 1 and 'S25 are partly blank' in r2.stdout and "names 'HF FRONT|S24'" in r2.stdout
  and r3.returncode == 1 and 'S25: CRAM Total = its defect columns' in r3.stdout and r5.returncode == 1 and 'MODEL|DIE' in r5.stdout and r6.returncode == 1 and 'MODEL|DIE' in r6.stdout and cur(outd) == before)
r4 = run(ws_, outd, ['--blank-as-zero', 'hf front|s25 '])              # the row named (case and spaces as the importer compares names)
acc_ok = r4.returncode == 0 and cur(outd) != before and pair_ok(outd) and one_id(outd)
if acc_ok:
    rep_ = json.load(open(os.path.join(outd, 'runs', cur(outd), 'die_checks.json'))); used = rep_['blank_as_zero']
    s25 = next(x for x in csv.DictReader(open(os.path.join(outd, 'runs', cur(outd), 'die_rejects.csv'))) if x['die'] == 'S25')
    acc_ok = (len(used) == 1 and used[0]['die'] == 'S25' and used[0]['stage'] == 'CRAM' and used[0]['blank_cells_read_as_0'] > 0 and s25['cram'] == g25['cram']
              and json.load(open(os.path.join(outd, 'LAST_ATTEMPT.json')))['blank_as_zero'] == ['hf front|s25 '])
res['blankzero'] = refused_ok and acc_ok
print(f'{"PASS" if res["blankzero"] else "FAIL"}  blankzero    S25 with zeros typed as blanks: refused without the option, with another row named, with a real figure missing, or with a malformed value; accepted when S25 is named, its CRAM equal to the full sheet\'s, the use recorded')
# v31 (Astra): a figure blanked in a named row's casting block is refused even with --casting-from-columns as well (that option waives the
# casting Total check only for blocks typed in full); before v31 the two options together made the file current with the figure lost
outd = os.path.join(work, 'out', 'castmiss'); shutil.rmtree(outd, ignore_errors=True); run(good, outd); before = cur(outd)
cm = gen_case('castmiss'); c1 = run(cm, outd, ['--blank-as-zero', 'ALPHA FR|S1']); c2 = run(cm, outd, ['--blank-as-zero', 'ALPHA FR|S1', '--casting-from-columns'])
res['castmiss'] = (c1.returncode == 1 and c2.returncode == 1 and 'casting cells of ALPHA FR S1 read as 0 under --blank-as-zero add up to' in c2.stdout and 'a figure is missing' in c2.stdout
  and cur(outd) == before and pair_ok(outd))
print(f'{"PASS" if res["castmiss"] else "FAIL"}  castmiss     a real casting figure blanked on a named row: refused with --blank-as-zero, and with --casting-from-columns as well; CURRENT kept')
outd = os.path.join(work, 'out', 'failsecond'); shutil.rmtree(outd, ignore_errors=True); run(good, outd); before = cur(outd)
r = run(gen_case('plantaa'), outd, ['--casting-from-columns'], {'DIE_FAIL_AFTER_CSV': '1'}); runs = os.listdir(os.path.join(outd, 'runs'))
ok = r.returncode != 0 and cur(outd) == before and pair_ok(outd) and [x for x in runs if not x.startswith('.')] == [before] and json.load(open(os.path.join(outd, 'LAST_ATTEMPT.json')))['status'] == 'started'
res['failsecond'] = ok; print(f'{"PASS" if ok else "FAIL"}  failsecond   a failure after the tables leaves the earlier import current, with no visible run folder lacking its report')
# lock (v29, Astra): A holds the OS lock (paused right after taking it, with a staging folder of its own); B is refused and removes nothing;
# A then finishes; a lock FILE left behind with any content but no process holding the lock does not block the next import.
import time
outd = os.path.join(work, 'out', 'lock'); shutil.rmtree(outd, ignore_errors=True); run(good, outd); before = cur(outd)
flag = os.path.join(work, 'pause.flag')
# v31: a ready-marker left by an earlier run in the same work folder would let B start before A holds the lock (the case then failed
# on re-runs only); it is removed before A starts
for f in (flag, flag + '.ready'):
    if os.path.exists(f): os.remove(f)
open(flag, 'w').close()
A = subprocess.Popen(['python3', '-I', imp, good, outd, '--layout', LAYOUT], env={**os.environ, 'IMPORT_PAUSE_AFTER_LOCK': flag}, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True)
t0 = time.time()
while not os.path.exists(flag + '.ready') and time.time() - t0 < 30: time.sleep(0.05)
os.makedirs(os.path.join(outd, 'runs', '.partial-A-staging'))
rb = run(good, outd); b_refused = rb.returncode == 1 and 'another import' in rb.stdout and os.path.isdir(os.path.join(outd, 'runs', '.partial-A-staging')) and cur(outd) == before
os.remove(flag); a_out = A.communicate(timeout=60); a_ok = A.returncode == 0 and cur(outd) != before and pair_ok(outd)
open(os.path.join(outd, '.import.lock'), 'w').write('99999')
rc = run(good, outd); c_ok = rc.returncode == 0 and pair_ok(outd)
res['lock'] = b_refused and a_ok and c_ok
print(f'{"PASS" if res["lock"] else "FAIL"}  lock         while A holds the lock B is refused and A\'s staging folder stays; A then completes; a lock file nobody holds blocks nothing')
# layout (v29, Astra): a candidate is never written over an existing file; a candidate is not accepted for import; an approved layout
# edited after approval is refused
lay_before = open(LAYOUT).read()
r1 = subprocess.run(['python3', '-I', imp, good, os.path.join(work, 'layout_out2'), '--write-layout', LAYOUT], capture_output=True, text=True)
outd = os.path.join(work, 'out', 'layoutcand'); shutil.rmtree(outd, ignore_errors=True)
r2 = subprocess.run(['python3', '-I', imp, good, outd, '--layout', CAND], capture_output=True, text=True)
tam = json.load(open(LAYOUT)); tam['casting'] = tam['casting'][:-1]; TAM = os.path.join(work, 'layout.tampered.json'); json.dump(tam, open(TAM, 'w'))
r3 = subprocess.run(['python3', '-I', imp, good, outd, '--layout', TAM], capture_output=True, text=True)
# v29 (Fable): a layout edited AND re-hashed (a forged approval) is refused because its file is not in the reviewed list; one without lists too
forged = {k: v for k, v in tam.items() if k != 'sha256'}; forged['sha256'] = hashlib.sha256(json.dumps(forged, ensure_ascii=False, sort_keys=True).encode()).hexdigest()
FOR = os.path.join(work, 'layout.forged.json'); json.dump(forged, open(FOR, 'w'), indent=1)
r5 = subprocess.run(['python3', '-I', imp, os.path.join(work, 'wb', 'lostcol', 'DIE_synthetic.xlsx'), outd, '--layout', FOR, '--casting-from-columns'], capture_output=True, text=True)
NOL = os.path.join(work, 'layout.nolists.json'); json.dump({'status': 'approved'}, open(NOL, 'w'))
r6 = subprocess.run(['python3', '-I', imp, good, outd, '--layout', NOL], capture_output=True, text=True)
r4 = subprocess.run(['python3', '-I', os.path.join(tools, 'approve_layout.py'), CAND, LAYOUT, '--version', '2', '--by', 'x'], capture_output=True, text=True)
res['layout'] = (r1.returncode == 1 and 'never' not in r1.stdout and 'exists' in r1.stdout and open(LAYOUT).read() == lay_before and r2.returncode == 1 and 'not an approved layout' in r2.stdout
  and r3.returncode == 1 and 'changed after approval' in r3.stdout and r4.returncode == 1 and open(LAYOUT).read() == lay_before
  and r5.returncode == 1 and 'is not listed in' in r5.stdout and r6.returncode == 1 and 'no casting and CRAM heading lists' in r6.stdout and 'Traceback' not in r6.stderr)
# v29 (second Fable check): the option that named another list is refused; without the test variable only the repository list counts
# (the synthetic layout is not in it, so the import is refused); an accepted import records the list that approved its layout
outd = os.path.join(work, 'out', 'listcase'); shutil.rmtree(outd, ignore_errors=True)
r7 = subprocess.run(['python3', '-I', imp, good, outd, '--layout', LAYOUT, '--approved-list', PINNED], capture_output=True, text=True)
r8 = subprocess.run(['python3', '-I', imp, good, outd, '--layout', LAYOUT], capture_output=True, text=True, env={k: v for k, v in os.environ.items() if k != 'PARSE_DIE_TEST_APPROVED_LIST'})
r9 = subprocess.run(['python3', '-I', imp, good, outd, '--layout', LAYOUT], capture_output=True, text=True)
rec = json.load(open(os.path.join(outd, 'runs', cur(outd), 'die_checks.json')))['layout'].get('approved_list', {}) if r9.returncode == 0 else {}
res['list'] = (r7.returncode == 1 and 'unknown option --approved-list' in r7.stdout and r8.returncode == 1 and 'is not listed in approved_layouts.json' in r8.stdout
  and r9.returncode == 0 and 'TEST LIST IN USE' in r9.stdout and rec.get('path') == PINNED and rec.get('repository_list') is False and rec.get('sha256') == hashlib.sha256(open(PINNED, 'rb').read()).hexdigest())
print(f'{"PASS" if res["list"] else "FAIL"}  list         --approved-list is refused; without the test variable only the repository list counts; the list used is recorded')
print(f'{"PASS" if res["layout"] else "FAIL"}  layout       a candidate never overwrites the approved file; a candidate is not accepted; an approved file edited later, or edited and re-hashed, is refused; a layout without lists is refused; approval never overwrites')
# v30 (Astra): the older-period guard fails closed: CURRENT names a run whose table cannot be read -> refused, CURRENT kept; and
# with --allow-older the replacement is accepted knowingly
outd = os.path.join(work, 'out', 'unreadable'); shutil.rmtree(outd, ignore_errors=True); run(good, outd); keep = cur(outd)
os.remove(os.path.join(outd, 'runs', keep, 'die_rejects.csv')); old = gen_case('older'); u1 = run(old, outd); u1c = cur(outd); u2 = run(old, outd, ['--allow-older'])
res['unreadable'] = u1.returncode == 1 and 'cannot be read' in u1.stdout and u1c == keep and u2.returncode == 0 and cur(outd) != keep
print(f'{"PASS" if res["unreadable"] else "FAIL"}  unreadable   CURRENT names a run whose table is gone: an older sheet is refused and CURRENT kept; with --allow-older it replaces it')
# v30 (Astra): the test list inherited by a routine run (output outside the suite's folder) is refused before anything is written
routine = tempfile.mkdtemp(prefix='routine-'); t1 = run(good, os.path.join(routine, 'out'))
res['testlist'] = t1.returncode == 1 and 'not a test folder' in t1.stdout and not os.path.exists(os.path.join(routine, 'out', 'CURRENT')); shutil.rmtree(routine, ignore_errors=True)
print(f'{"PASS" if res["testlist"] else "FAIL"}  testlist     the test layout list, inherited by an import into a routine folder, is refused and nothing becomes current')
# v31 (Astra): the option order does not change which folder is checked: --layout placed between the workbook and the output folder.
# A routine output folder is still refused (before v31 the layout path was checked in its place and the import went ahead); a test
# output folder in the same order is accepted (the order itself is valid)
routine = tempfile.mkdtemp(prefix='routine-'); a1 = subprocess.run(['python3', '-I', imp, good, '--layout', LAYOUT, os.path.join(routine, 'out')], capture_output=True, text=True)
inside = os.path.join(work, 'out', 'argorder'); shutil.rmtree(inside, ignore_errors=True); a2 = subprocess.run(['python3', '-I', imp, good, '--layout', LAYOUT, inside], capture_output=True, text=True)
res['argorder'] = (a1.returncode == 1 and 'not a test folder' in a1.stdout and not os.path.exists(os.path.join(routine, 'out', 'CURRENT')) and a2.returncode == 0 and cur(inside) is not None)
shutil.rmtree(routine, ignore_errors=True)
print(f'{"PASS" if res["argorder"] else "FAIL"}  argorder     --layout between the workbook and the output folder: a routine folder is still refused, a test folder accepted')
print(json.dumps({'cases': res, 'all': all(res.values())}))
