"""Dashboard v28 mutation check: each mutant undoes one rule (Astra's review of v27, the contrast audit, or an earlier rule); the matching suite must FAIL.
Usage: mutation_check_v27.py <built page> <tables dir> <harness dir> <work dir> <blob dir> <tools dir>
  card mutants      -> harness/v28die.js (G1-G10) on the mutated built page
  contrast mutants  -> harness/v28contrast.js (every tab, light and dark, 390 and 1366 px) on the mutated built page
  importer mutants  -> tools/run_die_cases.py (22 cases) with the mutated parse_die.py; W1 -> tools/run_importer_cases.py with parse_wip.py
  builder mutants   -> tools/test_build_page.js (B1-B10) with the mutated build_page.js
The unmutated suites must pass first; otherwise the check stops (exit 2) and reports no mutant. Run with NODE_PATH holding both the
Playwright install and the acorn install."""
import json, os, shutil, subprocess, sys
page_path, tables, harness, work, blobs, tools = sys.argv[1:7]
page = open(page_path).read(); parser = open(os.path.join(tools, 'parse_die.py')).read(); builder = open(os.path.join(tools, 'build_page.js')).read()
wip = open(os.path.join(tools, 'parse_wip.py')).read()
CARD = [
  ('G-a the ◆ mark for a differing sheet Total removed', [("const dieDiff = (r) => r.casting_reported === '1' &&", "const dieDiff = (r) => false &&")]),
  ('G-b (H1) "All dies" counts leave out dies without production', [("RJ.int(sum('casting_defects', dieRep.cr))", "RJ.int(sum('casting_defects', (r) => dieRep.cr(r) && +r.production > 0))")]),
  ('G-c (H2) the chart takes any die with production', [("const ok = mine.filter((r) => dieElig(r, 'total'));", "const ok = mine.filter((r) => +r.production > 0);")]),
  ('G-d (H2) the empty chart keeps the previous accessible label', [("el.setAttribute('aria-label', `${base}: ${msg}`); };", "};")]),
  ('G-e (H4) the defect table\'s import id not checked', [("const bad = s.data.find((x) => x.import_id !== d.id || x.month !== d.month);", "const bad = null;")]),
  ('G-f (H4) a totals table holding two imports shown', [("mixed: ids.size !== 1 || months.size !== 1 || !s.data[0].import_id };", "mixed: false };")]),
  ('G-g a rate shown without production', [("const dieElig = (r, k) => +r.production > 0 && dieRep[k](r);", "const dieElig = (r, k) => dieRep[k](r);")]),
  ('G-h a stage not reported shown as 0', [("const cnt = (r, k, v) => (dieRep[k](r) ? RJ.int(v) : { t: 'Not reported', c: 'rj-nocount' });", "const cnt = (r, k, v) => RJ.int(v || 0);")]),
  ('G-i warm-up left out of CR', [("const dieCR = (r) => (+r.warm_up || 0) + (+r.casting_defects || 0);", "const dieCR = (r) => (+r.casting_defects || 0);")]),
  ('G-j top defects not sorted by quantity', [(".sort((a, b) => b.qty - a.qty).slice(0, 3).map((x) => `${x.defect} ${RJ.int(+x.qty)}`)", ".slice(0, 3).map((x) => `${x.defect} ${RJ.int(+x.qty)}`)")]),
  ('G-k the picker shown without a table', [("const box = sel.closest('.rj-controls'); if (box) box.style.display = rows ? '' : 'none';\n    if (!rows) { sel.replaceChildren(new Option('—', '')); return; } const ms = dieModels(rows);", "\n    if (!rows) { sel.replaceChildren(new Option('—', '')); return; } const ms = dieModels(rows);")]),
  ('G-l a load error read as "none published"', [("s.status === 'error' ? 'The die-wise summary could not be loaded.' : 'No die-wise summary published.'", "'No die-wise summary published.'")]),
  ('G-m models listed by name', [(".sort((a, b) => b.prod - a.prod || a.model.localeCompare(b.model));", ".sort((a, b) => a.model.localeCompare(b.model));")]),
  ('G-n (Astra) counts no longer shown beside each %', [("const dieTxt = (x) => `${RJ.pct(x.v, 2)} · ${RJ.int(x.n)}/${RJ.int(x.P)}`;", "const dieTxt = (x) => `${RJ.pct(x.v, 2)}`;")]),
  ('G-o (H1) the rejects left out of the rates not named', [("(leftD ? `; left out of the rates:", "(false ? `; left out of the rates:")]),
]
CON = [
  ('K-a (H5) the hero badge rule removed', [(".rj-hero .rj-kpis .rj-pill.rj-bad, .rj-hero .rj-bad { color: var(--hero-bad); }", "")]),
  ('K-b (H5) the hero warning pink back to #fecdd3', [("--hero-bad: #ffe4e6;", "--hero-bad: #fecdd3;")]),
]
IMP = [
  ('J1 the casting Total accepted when it differs (no flag needed)', [("    if casting_diffs and not from_columns:", "    if False:")]),
  ('J2 CRAM Total not checked', [("        if rep['CRAM']: check(f'{model} {die}: CRAM Total = its defect columns', vals[T2], cramsum)", "        pass")]),
  ('J3 Overall Rejection not checked', [("        if vals[ov] is not None: check(", "        if False: check(")]),
  ('J4 the Total row not checked', [("            check(f'Total row, {L(c)} ({h3[c] or ws.cell(2, c).value})', shown, colsum.get(c, 0))", "            pass")]),
  ('J5 a die listed twice accepted', [("        if (model, die) in seen: problems.append(", "        if False: problems.append(")]),
  ('J6 half wheels accepted', [("    if isnum(v) and v >= 0 and float(v).is_integer(): return int(v)", "    if isnum(v) and v >= 0: return int(v)")]),
  ('J7 a partly blank block accepted', [("            if any(v is None for v in cells): problems.append(", "            if False: problems.append(")]),
  ('J8 Warm-Up first not checked', [("    if norm(h3[4]) != 'WARM-UP': problems.append(", "    if False: problems.append(")]),
  ('J9 repeated defect headings accepted', [("        if dup: problems.append(", "        if False: problems.append(")]),
  ('J10 the heading structure not checked', [("if len(totals) != 2 or ov is None or ov != totals[1] + 1 or norm(ws.cell(2, ov + 1).value) != 'OVERALL REJECTION %':", "if ov is None and False:")]),
  ('J11 a second populated sheet accepted', [("if len(sheets) != 1: problems.append(", "if False: problems.append(")]),
  ('J12 a missing month accepted', [("if not month: problems.append(", "if False: problems.append(")]),
  ('J13 figures below the Total row ignored', [("                if isnum(ws.cell(r, c).value): problems.append(", "                if False: problems.append(")]),
  ('J14 cells right of Overall Rejection % ignored', [("            if filled(ws.cell(r, c).value): problems.append(f'{ws.title}!{L(c)}{r}: a filled cell right of", "            if False: problems.append(f'{ws.title}!{L(c)}{r}: a filled cell right of")]),
  ('J15 CURRENT switched before the report is written', [("open(os.path.join(part, 'die_rejects.csv'), 'wb').write(R);", "open(os.path.join(part, 'die_rejects.csv'), 'wb').write(R); open(os.path.join(out, 'CURRENT'), 'w').write('.partial-' + run + '\\n');")]),
  ('J16 every model treated as Bajaj', [("cust = 'Hero' if re.match(r'(HF|ABVA)\\b', model, re.I) else 'Bajaj'", "cust = 'Bajaj'")]),
  ('J17 CRAM not reported stored as 0', [("'cram': cramsum if rep['CRAM'] else '',", "'cram': cramsum,")]),
  ('J18 (H3) heading lists not checked against the layout', [("            if want != got:", "            if False:")]),
  ('J19 (M6) a die\'s Overall Rejection % not checked', [("            if prod: check(f'{model} {die}: Overall Rejection % = Overall Rejection ÷ Production',", "            if False: check(f'{model} {die}: Overall Rejection % = Overall Rejection ÷ Production',")]),
  ('J20 (M6) the Total row\'s % not checked', [("        if isnum(tp): check('Total row, Overall Rejection % = Overall Rejection ÷ Production',", "        if False: check('Total row, Overall Rejection % = Overall Rejection ÷ Production',")]),
  ('J21 (M6) totals without defect detail accepted as "no entries"', [("        if not rep['casting'] and not rep['CRAM'] and any(vals[x] for x in (T1, T2, ov)):", "        if False:")]),
  ('J22 (M7) imports not serialized', [("if not take_lock(): print(", "if False: print(")]),
  ('J23 (H4) the two tables given different import ids', [("for row in rows_r + rows_d: row['import_id'] = run", "for row in rows_r: row['import_id'] = run\nfor row in rows_d: row['import_id'] = run + '-d'")]),
]
WIPM = [
  ('W1 (M7) WIP imports not serialized', [("if not take_lock(): print(", "if False: print(")]),
]
BLD = [
  ('P1 the output written before the size check', [("if (LIMIT - size < margin) fail(`less than ${margin.toLocaleString('en')} bytes of headroom`);\nconst tmp", "fs.writeFileSync(out, outText); if (LIMIT - size < margin) fail(`less than ${margin.toLocaleString('en')} bytes of headroom`);\nconst tmp")]),
  ('P2 the syntax-tree comparison removed', [("  if (strip(parse(code, kind, `script ${n} (source)`)) !== strip(parse(built, kind, `script ${n} (built)`))) fail(", "  if (false) fail(")]),
  ('P3 every line starting with // dropped (the v25 rule)', [("built = built.slice(0, a) + built.slice(b);", "built = built.slice(0, a) + built.slice(b); built = built.split('\\n').filter((l) => !l.trim().startsWith('//')).join('\\n');")]),
  ('P4 end-of-line comments found by text, not by the parser', [("let built = code; for (const [a, b] of cuts.sort((x, y) => y[0] - x[0])) built = built.slice(0, a) + built.slice(b);", "let built = code; for (const [a, b] of cuts.sort((x, y) => y[0] - x[0])) built = built.slice(0, a) + built.slice(b); built = built.replace(/[ \\t]+\\/\\/.*$/gm, '');")]),
  ('P5 --margin not validated', [("if (v === undefined || !/^\\d+$/.test(v)) fail(", "if (false) fail(")]),
  ('P6 the source decoded leniently', [("new TextDecoder('utf-8', { fatal: true })", "new TextDecoder('utf-8')")]),
  ('P7 scripts of every type parsed as JavaScript', [("if (!kind) { skipped += 1; continue; }", "")]),
  ('P8 end-of-line comments kept', [("    else if (!block && code.slice(e, le).trim() === '') {", "    else if (false) {")]),
  ('P9 (L8) text shown in a <textarea> treated as a script', [("if (node.nodeName === 'script') scripts.push(node);", "if (node.nodeName === 'script' || node.nodeName === 'textarea') scripts.push(node);")]),
]
def mutate(text, pairs, name):
    for a, b in pairs: assert text.count(a) == 1, (name, text.count(a), a[:80]); text = text.replace(a, b)
    return text
log = lambda name, text: open(os.path.join(work, 'log_' + ''.join(ch if ch.isalnum() else '_' for ch in name)[:40] + '.txt'), 'w').write(text)
def card_ok(text, name='none'):
    d = os.path.join(work, 'tables'); shutil.rmtree(d, ignore_errors=True); shutil.copytree(tables, d); open(os.path.join(d, 'index.html'), 'w').write(text)
    r = subprocess.run(['node', os.path.join(harness, 'v28die.js'), d, os.path.join(work, 'w'), harness, blobs], capture_output=True, text=True); log('card_' + name, r.stdout[-6000:] + r.stderr)
    try: return json.loads(r.stdout)['all']
    except Exception: return False
def con_ok(text, name='none'):
    d = os.path.join(work, 'ctables'); shutil.rmtree(d, ignore_errors=True); shutil.copytree(tables, d); open(os.path.join(d, 'index.html'), 'w').write(text)
    html = os.path.join(harness, 'v28contrast_mut.html'); subprocess.run(['python3', '-I', os.path.join(harness, 'build.py'), d, html, blobs], check=True)
    r = subprocess.run(['node', os.path.join(harness, 'v28contrast.js'), html], capture_output=True, text=True); log('con_' + name, r.stdout[-4000:] + r.stderr)
    try: return json.loads(r.stdout)['all']
    except Exception: return False
def wip_ok(text, name='none'):
    d = tooldir('wip', {'parse_wip.py': text}); w = os.path.join(work, 'wipimp'); shutil.rmtree(w, ignore_errors=True); os.makedirs(w)
    r = subprocess.run(['python3', '-I', os.path.join(d, 'run_importer_cases.py'), d, w], capture_output=True, text=True); log('wip_' + name, r.stdout[-3000:] + r.stderr[-2000:])
    try: return json.loads(r.stdout.strip().splitlines()[-1])['all']
    except Exception: return False
def tooldir(name, files):
    d = os.path.join(work, 'tools_' + name); shutil.rmtree(d, ignore_errors=True); shutil.copytree(tools, d)
    for f, t in files.items(): open(os.path.join(d, f), 'w').write(t)
    return d
def imp_ok(text, name='none'):
    d = tooldir('imp', {'parse_die.py': text}); w = os.path.join(work, 'imp'); shutil.rmtree(w, ignore_errors=True); os.makedirs(w)
    r = subprocess.run(['python3', '-I', os.path.join(d, 'run_die_cases.py'), d, w], capture_output=True, text=True); log('imp_' + name, r.stdout[-4000:] + r.stderr[-2000:])
    try: return json.loads(r.stdout.strip().splitlines()[-1])['all']
    except Exception: return False
def bld_ok(text, name='none'):
    d = tooldir('bld', {'build_page.js': text}); w = os.path.join(work, 'bld'); shutil.rmtree(w, ignore_errors=True)
    r = subprocess.run(['node', os.path.join(d, 'test_build_page.js'), d, w], capture_output=True, text=True); log('bld_' + name, r.stdout[-4000:] + r.stderr[-2000:])
    try: return json.loads(r.stdout)['all']
    except Exception: return False
base = {'mutant': 'none', 'card_suite_passes': card_ok(page), 'contrast_audit_passes': con_ok(page), 'importer_cases_pass': imp_ok(parser), 'wip_cases_pass': wip_ok(wip), 'build_tests_pass': bld_ok(builder)}
res = [base]; print(json.dumps(base), flush=True)
if not all(v for k, v in base.items() if k != 'mutant'): print('BASELINE FAILED: no mutant results are reported'); sys.exit(2)
for n, pairs in CARD: ok = card_ok(mutate(page, pairs, n), n); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok}); print(json.dumps(res[-1]), flush=True)
for n, pairs in CON: ok = con_ok(mutate(page, pairs, n), n); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok}); print(json.dumps(res[-1]), flush=True)
for n, pairs in IMP: ok = imp_ok(mutate(parser, pairs, n), n); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok}); print(json.dumps(res[-1]), flush=True)
for n, pairs in WIPM: ok = wip_ok(mutate(wip, pairs, n), n); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok}); print(json.dumps(res[-1]), flush=True)
for n, pairs in BLD: ok = bld_ok(mutate(builder, pairs, n), n); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok}); print(json.dumps(res[-1]), flush=True)
print(json.dumps({'results': res, 'summary': {'baseline_passes': True, 'mutants': len(res) - 1, 'detected': sum(1 for r in res[1:] if r['detected'])}}, indent=1))
