"""Dashboard v23 mutation check: each mutant undoes one fix in a copy of the page; the matching suite must then FAIL.
Usage: mutation_check.py <page index.html> <synthetic dir> <harness dir> <work dir> <workbook dir>"""
import json, os, shutil, subprocess, sys
page, syn, harness, work, wbdir = sys.argv[1:6]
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
  # v22 fixes
  ('M11 retry does not check for another publication', "if (hadSnap) {", "if (false) {", 'replace'),
  ('M12 audit read-back compares only id and verdict', "recorded = !!d1 && Object.keys(rec).every((k) => JSON.stringify(d1[k]) === JSON.stringify(rec[k]));", "recorded = !!d1 && d1.pub === job.rev && d1.complete === complete;", 'replace'),
  ('M13 readers ignore declared tables that are unavailable', "else if (now.unavailable.length) say(false, 'gone', now.unavailable);", "", 'replace'),
  ('M14 readers trust "complete" without its counts', "RJ.recOk = (rec) => !!rec && RJ.recProblems(rec).length === 0;", "RJ.recOk = (rec) => !!rec && rec.complete === true;", 'replace'),
  ('M15 days missing from the register not scanned', "const hit = scan.filter((j) => filled(r[j])); if (!hit.length) continue;", "const hit = []; if (!hit.length) continue;", 'reader'),
  ('M16 blank register cell read as 0', "v[k] = k === 'dispatch' ? num(r[j]) : blank(r[j]) ? null : count(r[j], RT, i, j);", "v[k] = k === 'dispatch' ? num(r[j]) : count(r[j], RT, i, j);", 'reader'),
  ('M17 calendar: blank denominator treated as no casting', "if (den == null) return active ? { state: 'missing', rej, den, why: `${denName} blank` } : { state: 'rest', rej, den };", "", 'reader'),
  ('M18 leak cohort taken from the last test month', "const leakMonth = () => { const c = RJ.leakCov(); return c ? c.cohort : leakCohort(); };", "const leakMonth = () => { const c = RJ.leakCov(); return c ? c.last.slice(0, 7) : null; };", 'leak'),
  ('M19 days before the first record not checked', "const unknownDay = (d) => d <= last && ((!evid.has(d) && !notRun.has(d)) || disputedSet.has(d));", "const unknownDay = (d) => d >= first && d <= last && ((!evid.has(d) && !notRun.has(d)) || disputedSet.has(d));", 'leak'),
  ('M20 confirmed clean runs ignored without failure rows', "  RJ.leakCov = () => { const t = leakSel('leak_tests') || [];", "  RJ.leakCov = () => { const t = leakSel('leak_tests') || []; if (!t.length) return null;", 'leak'),
  ('M21 fixed 14 px label spacing', "return { asc, desc, lh: Math.ceil(asc + desc) + 1 }; };", "return { asc: 10, desc: 3, lh: 14 }; };", 'labels'),
  # v23 fixes (Astra's review of v22)
  ('M22 undo from one snapshot taken before it (v22 loop)', "        let stop = null;\n", "        let stop = null; const snap0 = await current();\n", 'replace+'),
  ('M23 no table re-check after the file read-back', "if (gone.length) { const err = new Error(`another publication was made while this page was reading its files back", "if (false) { const err = new Error(`another publication was made while this page was reading its files back", 'replace'),
  ('M24 record written without checking tables and record first', "if (goneA.length) overtaken = goneA; else if (JSON.stringify(d0) !== job.auditBefore && !(d0 && d0.pub === job.rev)) overtaken = ['the publication record'];\n        else {", "{", 'replace'),
  ('M25 month rate not withheld when inputs are blank', "pct: bad.length ? null : partial,", "pct: partial,", 'reader'),
  ('M26 "exact" CR adjustment on an assumed 0 warm-up', "if (window.RJNB(r.warm_up) == null || window.RJNB(r.machine_setting) == null) {", "if (false) {", 'reader'),
  ('M27 rows without a model not scanned on missing days', "if (noModel && o.cells.length < 3) o.cells.push(`${name}!${colName(hit[0])}${i + 1}`); } }", "} }", 'reader'),
  ('M28 fixed column range in the scan (no Rej. Qty, notes counted)', "      if (rqH >= 0) scan.push(rqH);\n", "      scan.length = 0; for (let j = countFrom; j < countTo; j++) scan.push(j);\n", 'reader'),
  ('M29 row total not checked against its defects', "if (c(30) !== rej + wu && problems.length < 50)", "if (false)", 'reader'),
  ('M30 leak cohort chosen by casting volume', "if (pm && (mf.some((r) => r.mfg_date.slice(0, 7) === pm && +r.cast > 0) || t.some((r) => r.mfg_date.slice(0, 7) === pm))) return pm;", "if (mf.some((r) => +r.cast > 0)) return d3.greatest(d3.rollups(mf.filter((r) => +r.cast > 0), (v) => d3.sum(v, (r) => +r.cast), (r) => r.mfg_date.slice(0, 7)), (x) => x[1])[0];", 'leak'),
  ('M31 disputed run counted as clean and settled', "const unknownDay = (d) => d <= last && ((!evid.has(d) && !notRun.has(d)) || disputedSet.has(d));", "const unknownDay = (d) => d <= last && !evid.has(d) && !notRun.has(d);", 'leak'),
  ('M32 readers accept a damaged table list', "if (t.length !== new Set(t).size) out.push('a table listed twice'); const miss = want.filter((id) => !t.includes(id)); if (miss.length) out.push(`${miss.join(', ')} not listed`);", "", 'replace'),
]
def js(name, *a, timeout=1200):
    r = subprocess.run(['node', os.path.join(harness, name), *a], capture_output=True, text=True, timeout=timeout)
    try: return json.loads(r.stdout)
    except Exception: return None
def run(kind, html):
    tables = os.path.join(work, 'tables')
    if kind == 'leak': d = js('v23leak.js', 'file://' + html); return bool(d and d['ok'] and not d['pageErrors'])
    if kind == 'labels': d = js('v22labels.js', 'file://' + html, '', "'DejaVu Sans'"); return bool(d and d['ok'])
    if kind == 'reader': d = js('v23reader.js', 'file://' + html, wbdir, tables, os.path.join(work, 'rd')); return bool(d and d['ok'] and not d['pageErrors'])
    d = js('v23replace.js', 'file://' + html, os.path.join(wbdir, 'base.xlsx'), tables)
    if not d: return False
    r8, r11, r11b, r12, r12b = d['R8_retryAfterOtherPublication'], d['R11_delayedRollbackWrite'], d['R11b_pausedBeforeRollbackWrite'], d['R12_delayedVerifier'], d['R12b_pausedBeforeAuditWrite']
    return bool(all(d['R0_reader']['tablesEqual'].values()) and d['R1_publish']['verified']
      and all(not d[k].get('verified') and not d[k]['switchedAfter'] and not d[k]['defectDailyLeft'] for k in ['R2_dropRevision', 'R3_cutDifferenceText', 'R3b_dropBoth'])
      and d['R4_titleLost'].get('verified') is False and d['R5_filesUnreadable'].get('verified') is False and d['R6_noLease']['phase'] == 'failed'
      and r8['aRetry']['phase'] == 'superseded' and 'after this Replace began' in (r8['aRetry']['error'] or '') and r8['bTablesKept'] and r8['bRecordKept'] and d['R9_auditMangled'].get('verified') is False
      and r11['paused'] and r11['a']['phase'] == 'superseded' and r11['tablesChanged'] == ['daily: previous'] and r11['bAuditKept'] and 'mixes two publications' in r11['a']['message']
      and r11b['paused'] and r11b['tablesChanged'] == [] and r11b['bAuditKept'] and r11b['a']['phase'] == 'superseded'
      and r12['paused'] and r12['tablesChanged'] == [] and r12['bAuditKept'] and r12['a']['phase'] == 'superseded' and not r12['a'].get('verified') and 'reading its files back' in r12['a']['message']
      and r12b['paused'] and r12b['tablesChanged'] == [] and r12b['bAuditKept'] and r12b['a']['phase'] == 'superseded'
      and d['R7a_recordIncomplete']['banner'] and not d['R7c_recordComplete']['banner'] and 'not available' in d['R10a_declaredTableUnavailable']['banner']
      and d['R10b_completeButInconsistent']['banner'] and not d['R10c_legacyFiveTablesNoRecord']['banner'] and d['R10d_damagedTableList']['banner'] and d['R10e_tableListOnlyDamaged']['banner'] and 'listed twice' in d['R10e_tableListOnlyDamaged']['dataTab'] and not d['pageErrors'])
os.makedirs(work, exist_ok=True); res = []
def build(text):
    d = os.path.join(work, 'tables'); shutil.rmtree(d, ignore_errors=True); shutil.copytree(syn, d); open(os.path.join(d, 'index.html'), 'w').write(text)
    out = os.path.join(harness, 'v23_mut.html'); subprocess.run(['python3', '-I', os.path.join(harness, 'build.py'), d, out], check=True); return out
# M22 needs two edits (snapshot before the loop, and the loop reading it instead of the store)
M = [(n, a, b, k) if k != 'replace+' else (n, None, None, 'replace') for (n, a, b, k) in M]
TWO = {'M22 undo from one snapshot taken before it (v22 loop)': [("        let stop = null;\n", "        let stop = null; const snap0 = await current();\n"),
  ("let n; try { n = await read1(id); } catch { stop = 'read'; break; }", "let n = snap0[id];"), ("if (!pointsHere({ [id]: n }, id)) { if (asBefore(n, before[id])) continue; stop = 'other'; break; }", "if (!pointsHere({ [id]: n }, id)) continue;")]}
base = build(src); res.append({'mutant': 'none (v23 as published)', 'suites_pass': {k: run(k, base) for k in ['leak', 'labels', 'replace', 'reader']}})
for name, a, b, kind in M:
    text = src
    for x, y in (TWO[name] if name in TWO else [(a, b)]): assert text.count(x) == 1, name; text = text.replace(x, y)
    ok = run(kind, build(text)); res.append({'mutant': name, 'suite': kind, 'suite_passes': ok, 'detected': not ok})
print(json.dumps(res, indent=1))
