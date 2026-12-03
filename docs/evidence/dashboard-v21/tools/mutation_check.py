"""Dashboard v21 mutation check: each mutant undoes one v21 fix in a copy of the page; the matching test must then FAIL.
Usage: mutation_check.py <page index.html> <synthetic dir> <harness dir> <synthetic workbook> <work dir>"""
import json, os, shutil, subprocess, sys
page, syn, harness, wbk, work = sys.argv[1:6]
src = open(page).read()
MUTANTS = [
  ('M1 footnote not redrawn with the model', "'leakMachine', 'leakModelName'", "'leakMachine', 'leakModelName'".replace("'leakMachine', ", "'leakMachine', ") , 'leak'),
  ('M2 unknown test days ignored (gap shows as a rate)', "if (unknownDay(x)) return 'gap';", "", 'leak'),
  ('M3 "not known" read as not run (the draft rule)', "if (!st || /not known|unknown|unconfirmed|^\\?$/.test(st)) unconf.add(r.test_date); else if (/not run|did not|^no$|^n$/.test(st)) notRun.add(r.test_date);",
   "if (/not|^no$/.test(st)) notRun.add(r.test_date);", 'leak'),
  ('M4 verification ignores the revision', "&& now[id].pub === want[id].pub ", "", 'replace'),
  ('M5 verification ignores the accepted-difference text', "&& now[id].description === want[id].description", "", 'replace'),
  ('M6 title not read back', "titleOk = !!d1 && d1.title === 'Rejection Analysis';", "titleOk = true;", 'replace'),
  ('M7 created table not removed on rollback', "if (!b) { try { await db.doc('datasets/' + id).delete(); } catch { /* verified below */ } continue; }", "if (!b) continue;", 'replace'),
  ('M8 labels may cross the data line', "&& !polys.some((p) => RJ.boxHitsLine(b, p))", "", 'labels'),
  ('M9 right margin not measured', "const m = { t: opts.annotate ? 26 : 12, r: Math.min(mr, Math.round(W * 0.3)), b: 22, l: 44 };", "const m = { t: opts.annotate ? 26 : 12, r: opts.annotate ? 58 : 14, b: 22, l: 44 };", 'labels'),
  ('M10 one aria summary for all series', "series.map(sayOne).join('. ')", "sayOne(series[0])", 'labels'),
]
# M1 removes leakAwait from the model switch's redraw list
MUTANTS[0] = ('M1 footnote and grid not redrawn with the model', "seg('leakSeg', 'leak', ['leakNote', 'leakDieHead', 'leakDie', 'leakMfg', 'leakAwait', 'leakLag', 'leakMachine', 'leakModelName',",
              "seg('leakSeg', 'leak', ['leakNote', 'leakDieHead', 'leakDie', 'leakMfg', 'leakLag', 'leakMachine', 'leakNoName',", 'leak')
def run(kind, html):
    if kind == 'leak': r = subprocess.run(['node', os.path.join(harness, 'v21leak.js'), 'file://' + html], capture_output=True, text=True); d = json.loads(r.stdout); return d['ok'] and not d['pageErrors']
    if kind == 'labels': r = subprocess.run(['node', os.path.join(harness, 'v21labels.js'), 'file://' + html], capture_output=True, text=True); d = json.loads(r.stdout); return not d['fails'] and not d['pageErrors']
    r = subprocess.run(['node', os.path.join(harness, 'v21replace.js'), 'file://' + html, wbk, syn], capture_output=True, text=True, timeout=900); d = json.loads(r.stdout)
    return (d['R1_publish']['verified'] and all(not d[k].get('verified') and not d[k]['switchedAfter'] and not d[k]['defectDailyLeft'] for k in ['R2_dropRevision', 'R3_cutDifferenceText', 'R3b_dropBoth'])
            and d['R4_titleLost'].get('verified') is False and d['R5_filesUnreadable'].get('verified') is False and not d['pageErrors'])
os.makedirs(work, exist_ok=True); res = []
def build(text):
    d = os.path.join(work, 'tables'); shutil.rmtree(d, ignore_errors=True); shutil.copytree(syn, d); open(os.path.join(d, 'index.html'), 'w').write(text)
    out = os.path.join(harness, 'v21_mut.html'); subprocess.run(['python3', '-I', os.path.join(harness, 'build.py'), d, out], check=True); return out
base = build(src); res.append({'mutant': 'none (v21 as published)', 'tests_pass': {k: run(k, base) for k in ['leak', 'labels', 'replace']}})
for name, a, b, kind in MUTANTS:
    assert src.count(a) == 1, name
    html = build(src.replace(a, b)); ok = run(kind, html); res.append({'mutant': name, 'test': kind, 'tests_pass': ok, 'detected': not ok})
print(json.dumps(res, indent=1))
