"""Dashboard v22 mutation check: each mutant undoes one fix in a copy of the page; the matching suite must then FAIL.
Usage: mutation_check.py <page index.html> <synthetic dir> <harness dir> <work dir> <base.xlsx> <drop2.xlsx> <blank.xlsx>"""
import json, os, shutil, subprocess, sys
page, syn, harness, work, wb_base, wb_drop, wb_blank = sys.argv[1:8]
src = open(page).read()
M = [
  # v21 fixes
  ('M1 footnote and grid not redrawn with the model', "'leakMfg', 'leakAwait', 'leakLag', 'leakMachine', 'leakModelName',", "'leakMfg', 'leakLag', 'leakMachine', 'leakNoName',", 'leak'),
  ('M2 unknown test days ignored (gap shows as a rate)', "if (unknownDay(x)) return 'gap';", "", 'leak'),
  ('M3 "not known" read as not run', "if (!st || /not known|unknown|unconfirmed|^\\?$/.test(st)) unconf.add(r.test_date); else if (/not run|did not|^no$|^n$/.test(st)) notRun.add(r.test_date);", "if (/not|^no$/.test(st)) notRun.add(r.test_date);", 'leak'),
  ('M4 verification ignores the revision', "&& now[id].pub === want[id].pub ", "", 'replace'),
  ('M5 verification ignores the accepted-difference text', "&& now[id].description === want[id].description", "", 'replace'),
  ('M6 title not read back', "titleOk = !!d1 && d1.title === 'Rejection Analysis';", "titleOk = true;", 'replace'),
  ('M7 created table not removed on rollback', "if (!b) { try { await db.doc('datasets/' + id).delete(); } catch { /* verified below */ } continue; }", "if (!b) continue;", 'replace'),
  ('M8 labels may cross the data line', "&& !polys.some((p) => RJ.boxHitsLine(b, p))", "", 'labels'),
  ('M9 right margin not measured', "const m = { t: opts.annotate ? 26 : 12, r: Math.min(mr, Math.round(W * 0.3)), b: 22, l: 44 };", "const m = { t: opts.annotate ? 26 : 12, r: opts.annotate ? 58 : 14, b: 22, l: 44 };", 'labels'),
  ('M10 one aria summary for all series', "series.map(sayOne).join('. ')", "sayOne(series[0])", 'labels'),
  # v22 fixes (Astra's v21 review)
  ('M11 retry does not check for another publication', "if (hadSnap) {", "if (false) {", 'replace'),
  ('M12 audit read-back compares only id and verdict', "recorded = !!d1 && Object.keys(rec).every((k) => JSON.stringify(d1[k]) === JSON.stringify(rec[k]));", "recorded = !!d1 && d1.pub === job.rev && d1.complete === complete;", 'replace'),
  ('M13 readers ignore declared tables that are unavailable', "else if (now.unavailable.length) say(false, 'gone', now.unavailable);", "", 'replace'),
  ('M14 readers trust "complete" without its counts', "RJ.recOk = (rec) => !!rec && rec.complete === true && Array.isArray(rec.tables) && rec.tables.length === rec.tables_count && rec.files_read_back === rec.tables_count && rec.title_read_back === true;", "RJ.recOk = (rec) => !!rec && rec.complete === true;", 'replace'),
  ('M15 stage activity without a register day not scanned', "if (any) { (stageOnly[date] = stageOnly[date] || new Set()).add(name); break; }", "", 'reader'),
  ('M16 blank register cell read as 0', "v[k] = k === 'dispatch' ? num(r[j]) : blank(r[j]) ? null : count(r[j], RT, i, j);", "v[k] = k === 'dispatch' ? num(r[j]) : count(r[j], RT, i, j);", 'reader'),
  ('M17 calendar: blank denominator treated as no casting', "if (den == null) return active ? { state: 'missing', rej, den, why: `${denName} blank` } : { state: 'rest', rej, den };", "", 'reader'),
  ('M18 leak cohort taken from the last test month', "const leakMonth = () => { const c = RJ.leakCov(); return c ? c.cohort : leakCohort(); };", "const leakMonth = () => { const c = RJ.leakCov(); return c ? c.last.slice(0, 7) : null; };", 'leak'),
  ('M19 days before the first record not checked', "const unknownDay = (d) => d <= last && !evid.has(d) && !notRun.has(d);", "const unknownDay = (d) => d >= first && d <= last && !evid.has(d) && !notRun.has(d);", 'leak'),
  ('M20 confirmed clean runs ignored without failure rows', "  RJ.leakCov = () => { const t = leakSel('leak_tests') || [];", "  RJ.leakCov = () => { const t = leakSel('leak_tests') || []; if (!t.length) return null;", 'leak'),
  ('M21 fixed 14 px label spacing', "return { asc, desc, lh: Math.ceil(asc + desc) + 1 }; };", "return { asc: 10, desc: 3, lh: 14 }; };", 'labels'),
]
def js(name, *a, timeout=900):
    r = subprocess.run(['node', os.path.join(harness, name), *a], capture_output=True, text=True, timeout=timeout)
    try: return json.loads(r.stdout)
    except Exception: return None
def run(kind, html):
    tables = os.path.join(work, 'tables')   # the page under test (mutant or not): suites that build reader pages copy it from here
    if kind == 'leak': d = js('v22leak.js', 'file://' + html); return bool(d and d['ok'] and not d['pageErrors'])
    if kind == 'labels': d = js('v22labels.js', 'file://' + html, '', "'DejaVu Sans'"); return bool(d and d['ok'])
    if kind == 'reader': d = js('v22reader.js', 'file://' + html, wb_base, wb_drop, wb_blank, tables, os.path.join(work, 'blank')); return bool(d and d['ok'] and not d['pageErrors'])
    d = js('v22replace.js', 'file://' + html, wb_base, tables)
    if not d: return False
    r8 = d['R8_retryAfterOtherPublication']
    return bool(all(d['R0_reader']['tablesEqual'].values()) and d['R1_publish']['verified']
      and all(not d[k].get('verified') and not d[k]['switchedAfter'] and not d[k]['defectDailyLeft'] for k in ['R2_dropRevision', 'R3_cutDifferenceText', 'R3b_dropBoth'])
      and d['R4_titleLost'].get('verified') is False and d['R5_filesUnreadable'].get('verified') is False and d['R6_noLease']['phase'] == 'failed'
      and r8['aRetry']['phase'] == 'superseded' and r8['bTablesKept'] and r8['bRecordKept'] and d['R9_auditMangled'].get('verified') is False
      and d['R7a_recordIncomplete']['banner'] and not d['R7c_recordComplete']['banner'] and 'not available' in d['R10a_declaredTableUnavailable']['banner']
      and d['R10b_completeButInconsistent']['banner'] and not d['R10c_legacyFiveTablesNoRecord']['banner'] and not d['pageErrors'])
os.makedirs(work, exist_ok=True); res = []
def build(text):
    d = os.path.join(work, 'tables'); shutil.rmtree(d, ignore_errors=True); shutil.copytree(syn, d); open(os.path.join(d, 'index.html'), 'w').write(text)
    out = os.path.join(harness, 'v22_mut.html'); subprocess.run(['python3', '-I', os.path.join(harness, 'build.py'), d, out], check=True); return out
base = build(src); res.append({'mutant': 'none (v22 as published)', 'suites_pass': {k: run(k, base) for k in ['leak', 'labels', 'replace', 'reader']}})
for name, a, b, kind in M:
    assert src.count(a) == 1, name
    ok = run(kind, build(src.replace(a, b))); res.append({'mutant': name, 'suite': kind, 'suite_passes': ok, 'detected': not ok})
print(json.dumps(res, indent=1))
