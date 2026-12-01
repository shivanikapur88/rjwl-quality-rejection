"""Dashboard v26 mutation check: each mutant undoes one fix (or one earlier check); the matching suite must then FAIL.
Usage: mutation_check_v26.py <built page> <tables dir> <harness dir> <work dir> <wip csv dir> <blob dir> <tools dir>
  card mutants      -> harness/v26wip.js (K1-K13) on the mutated built page
  design mutants    -> harness/v26design.js (D1-D4) on the mutated built page
  importer mutants  -> tools/run_importer_cases.py (35 cases) with the mutated parse_wip.py
  builder mutants   -> tools/test_build_page.js (B1-B8) with the mutated build_page.js
The unmutated run of each suite must pass first; otherwise the check stops (exit 2) and reports no mutant.
Run with NODE_PATH holding both the Playwright install and the acorn install (build_page.js needs acorn)."""
import json, os, shutil, subprocess, sys
page_path, tables, harness, work, wipdir, blobs, tools = sys.argv[1:8]; only = sys.argv[8] if len(sys.argv) > 8 else None   # 'card', 'importer' or 'builder'
log = lambda name, text: open(os.path.join(work, 'log_' + ''.join(ch if ch.isalnum() else '_' for ch in name)[:40] + '.txt'), 'w').write(text)
page = open(page_path).read(); parser = open(os.path.join(tools, 'parse_wip.py')).read(); builder = open(os.path.join(tools, 'build_page.js')).read()
CARD = [
  ('C1 partial total shown without its blank models', [("if (!blank) return { t: RJ.int(sum) };", "return { t: RJ.int(sum) };")]),
  ('C2 two counts on one date added together', [("if (times.length > 1) return { t: `${times.length} counts`,", "if (false) return { t: `${times.length} counts`,")]),
  ('C3 blank and zero models dropped from the detail', [("const models = [...new Map(mine.map((x) => [x.customer_group + '|' + x.model, x])).values()];", "const models = [...new Map(mine.filter((x) => +x.qty > 0).map((x) => [x.customer_group + '|' + x.model, x])).values()];")]),
  ('C4 "side not counted" left as an empty cell', [("const WIP_NOSIDE = { t: 'Side not counted',", "const WIP_NOSIDE = { t: '',")]),
  ('C5 the separate-counts line not shown', [("el.textContent = wipData() ? 'Separate stock counts", "el.textContent = false ? 'Separate stock counts")]),
  ('C6 a load error read as "none published"', [("s.status === 'error' ? 'Stock counts could not be loaded.' : ", "")]),
  ('C7 (v26) a model missing from a count shown as "Side not counted"', [("x.customer_group === m.customer_group), WIP_NOMODEL))", "x.customer_group === m.customer_group)))")]),
  ('C8 (v26) the stage picker not constrained on phones', [(".rj-control .dash-select { min-width: 0; max-width: 100%; flex: 1 1 auto; text-overflow: ellipsis; }", "")]),
  ('C9 (Fable) the table scroller not positioned (tablet overflow)', [("border-radius: var(--cds-radius); position: relative; }", "border-radius: var(--cds-radius); }")]),
  ('C10 (Fable) two counts at the same time added', [("if (new Set(keys).size < keys.length) return { t: 'Counted twice',", "if (false) return { t: 'Counted twice',")]),
  ('C11 (Fable) count columns sorted as text', [(": wipMin(a.t) - wipMin(b.t)));", ": (a.t < b.t ? -1 : 1)));")]),
  ('C12 (Fable) the stage picker shown without a table', [("if (box) box.style.display = rows ? '' : 'none';", "")]),
]
DES = [
  ('D-a (Fable) touch-size rule for selects, chips, calendar and links removed', [(".rj .dash-select, .rj .rj-chip, .rj .rj-calnav button, .rj .rj-cal thead th button, .rj .rj-cal td button { min-height: 44px; }", "")]),
  ('D-b (Fable) calendar text back to 11 px', [("table-layout: fixed; font-size: 12px; }", "table-layout: fixed; font-size: 11px; }")]),
  ('D-c (Fable) KPI tile footers clamped again', [(".rj-card .rj-sub, .rj-foot, .rj-section-head p { display: -webkit-box;", ".rj-card .rj-sub, .rj-kpi-foot, .rj-foot, .rj-section-head p { display: -webkit-box;")]),
  ('D-d (Fable) leak grid cells back to 24 px on touch', [(".rj .rj-dheat td, .rj .rj-dheat th { min-width: 44px; height: 44px; } }", "}")]),
]
IMP = [
  ('I1 HT stage headings not checked', [("    if bad_head: problems.append('unfamiliar or missing stage heading: ' + ', '.join(bad_head)); continue\n", "")]),
  ('I2 machining headings not checked', [("    if cats != MC_CATS:", "    if False:")]),
  ('I3 a second count of a side and date accepted', [("    if (side, date) in seen: problems.append(", "    if False: problems.append(")]),
  ('I4 customer TOTAL rows not checked', [("            for k in range(3): check(f'{date} {ws.title} row {i} TOTAL, {LABS[k]}', vals[k], block[k])\n", "")]),
  ('I5 SUB TOTAL rows not checked', [("            for k in range(3): check(f'{date} {ws.title} row {i} SUB TOTAL, {LABS[k]}', vals[k], since_sub[k])\n", "")]),
  ('I6 a missing grand total accepted', [("    if grand is None: problems.append(f'{ws.title}: no grand total (G.total) row')\n", "")]),
  ('I7 half wheels accepted', [("    if isnum(v) and v >= 0 and float(v).is_integer(): return int(v)", "    if isnum(v) and v >= 0: return int(v)")]),
  ('I8 (v26) CURRENT switched before the check report is written', [("open(os.path.join(part, 'wip_snapshots.csv'), 'wb').write(data)\n", "open(os.path.join(part, 'wip_snapshots.csv'), 'wb').write(data); open(os.path.join(out, 'CURRENT'), 'w').write('.partial-' + run + '\\n')\n")]),
  ('I9 (v26) an impossible date (31.09) accepted', [("    except ValueError: return 'invalid'", "    except ValueError: return datetime.date(int(m.group(3)), int(m.group(2)), 1)")]),
  ('I10 (v26) Excel date cells not read', [("    if isinstance(v, datetime.datetime): v = v.date()\n    if isinstance(v, datetime.date): return v if 2020 <= v.year <= YMAX else 'invalid'\n", "")]),
  ('I11 (v26) a second machining sheet ignored', [("    if is_empty(extra): empty.append(f'machining {extra.title}')\n    else: problems.append(", "    if is_empty(extra): empty.append(f'machining {extra.title}')\n    else: (")]),
  ('I12 (v26) HT headings matched by prefix', [("if norm(ws[col + str(hr)].value) not in ok]", "if not any(norm(ws[col + str(hr)].value).startswith(x) for x in ok)]")]),
  ('I13 (v26) a missing SUB TOTAL accepted', [("    if not nsub: problems.append(", "    if False: problems.append("), ("if len(set(subs.values())) > 1:", "if False:")]),
  ('I14 (v26) a blank total cell read as 0', [("    v = count(cell, where)\n    if v is None and not filled(cell.value):", "    v = count(cell, where) or 0\n    if False:")]),
  ('I15 (v26) a row total below its known parts accepted', [("            elif vals[2] != parts:", "            elif vals[2] > parts:")]),
  ('I16 (v26) populated columns outside a dated block ignored', [("    if c in covered: continue", "    continue")]),
  ('I17 (v26) the check report does not record the table it checked', [("json.dump({'run': run, 'csv_sha256': digest,", "json.dump({'run': run, 'csv_sha256': hashlib.sha256(b'').hexdigest(),")]),
  ('I18 (Fable) wheels in no stage accepted (a blank part, a larger total)', [("            elif vals[2] != parts:", "            elif vals[2] < parts:")]),
  ('I19 (Fable) total rows not checked as before + OK', [("            if None not in vals: check(f'{date} {ws.title} row {i} {kind}: total = before + OK', vals[2], vals[0] + vals[1])", "            pass")]),
  ('I20 (Fable) a model listed twice accepted', [("        if key in names: problems.append(", "        if False: problems.append("), ("    if name and name in mc_names: problems.append(", "    if False: problems.append(")]),
  ('I21 (Fable) quantities in an unnamed HT row ignored', [("            if isnum(b) or any(isnum(cells[k].value) for k in (2, 3, 4)): problems.append(", "            if False: problems.append(")]),
  ('I22 (Fable) filled cells right of TOTAL ignored', [("            if filled(c.value): problems.append(f'{ws.title}!{c.coordinate}: a filled cell right of", "            if False: problems.append(f'{ws.title}!{c.coordinate}: a filled cell right of")]),
  ('I23 (Fable) figures below G.total ignored', [("                    else: problems.append(f'{ws.title}!{c.coordinate}: a figure more than one row below G.total", "                    else: (f'{ws.title}!{c.coordinate}: a figure more than one row below G.total")]),
  ('I24 (Fable) figures below the machining totals ignored', [("            if isnum(val(r, c)) and not (r == total_row + 1 and c in starts): problems.append(", "            if False: problems.append(")]),
  ('I25 (Fable) date digits not bounded ("111.09.2026")', [("(?<!\\d)(\\d{1,2})\\.(\\d{1,2})\\.(\\d{4})(?!\\d)", "(\\d{1,2})\\.(\\d{1,2})\\.(\\d{4})")]),
  ('I26 (Fable) any year accepted', [("YMAX = datetime.date.today().year + 1", "YMAX = 9999")]),
  ('I27 (Fable) an older import replaces the current one', [("        if latest_new < latest_prev: problems.append(", "        if False: problems.append(")]),
  ('I28 (Fable) empty sheets refused', [("    if is_empty(ws): empty.append(f'HT {ws.title}'); continue", "    pass")]),
  ('I29 (Fable) sheets compared by their whole layout (a new customer block refused)', [("    subs[ws.title] = nsub", "    subs[ws.title] = (nsub, len(names))")]),
  ('I30 (Fable) the run folder visible before its report is written', [("part = os.path.join(out, 'runs', '.partial-' + run)", "part = os.path.join(out, 'runs', run)"), ("os.rename(part, os.path.join(out, 'runs', run))", "pass")]),
]
BLD = [
  ('P1 (v26) the output written before the size check', [("if (LIMIT - size < margin) fail(`less than ${margin.toLocaleString('en')} bytes of headroom`);\nconst tmp", "fs.writeFileSync(out, outText); if (LIMIT - size < margin) fail(`less than ${margin.toLocaleString('en')} bytes of headroom`);\nconst tmp")]),
  ('P2 (v26) the syntax-tree comparison removed', [("  if (strip(parse(code, kind, `script ${n} (source)`)) !== strip(parse(built, kind, `script ${n} (built)`))) fail(", "  if (false) fail(")]),
  ('P3 (v26) every line starting with // dropped (the v25 rule)', [("if (code.slice(ls, s).trim() === '' && code.slice(e, le).trim() === '') drop.add(li); }", "if (code.slice(ls, s).trim() === '' && code.slice(e, le).trim() === '') drop.add(li); } lines.forEach((l, i) => { if (l.trim().startsWith('//')) drop.add(i); });")]),
  ('P4 (Fable) line-based HTML and CSS comment removal outside scripts restored', [("outText += text.slice(pos, m.index); pos = re.lastIndex;", "outText += text.slice(pos, m.index).split('\\n').filter((l) => { const t = l.trim(); return !((t.startsWith('<!--') && t.endsWith('-->')) || (t.startsWith('/*') && t.endsWith('*/'))); }).join('\\n'); pos = re.lastIndex;")]),
  ('P5 (Fable) --margin not validated', [("if (v === undefined || !/^\\d+$/.test(v)) fail(", "if (false) fail(")]),
  ('P6 (Fable) the source decoded leniently', [("new TextDecoder('utf-8', { fatal: true })", "new TextDecoder('utf-8')")]),
  ('P7 (Fable) scripts of every type parsed as JavaScript', [("if (!kind) { skipped += 1; outText += m[0]; continue; }", "")]),
  ('P8 (Fable) <SCRIPT> and data-src scripts not recognised', [("/(<!--[\\s\\S]*?-->)|(<script\\b(?![^>]*\\ssrc\\s*=)([^>]*)>)([\\s\\S]*?)(<\\/script\\s*>)/gi", "/(<!--[\\s\\S]*?-->)|(<script\\b(?![^>]*src=)([^>]*)>)([\\s\\S]*?)(<\\/script\\s*>)/g")]),
]
def mutate(text, pairs, name):
    for a, b in pairs: assert text.count(a) == 1, (name, a); text = text.replace(a, b)
    return text
def card_ok(text, name='none'):
    d = os.path.join(work, 'tables'); shutil.rmtree(d, ignore_errors=True); shutil.copytree(tables, d); open(os.path.join(d, 'index.html'), 'w').write(text)
    r = subprocess.run(['node', os.path.join(harness, 'v26wip.js'), d, os.path.join(wipdir, 'good/out/wip_snapshots.csv'), os.path.join(wipdir, 'partial/out/wip_snapshots.csv'), os.path.join(work, 'w'), harness, blobs], capture_output=True, text=True)
    log('card_' + name, r.stdout + r.stderr)
    try: return json.loads(r.stdout)['all']
    except Exception: return False
def design_ok(text):
    d = os.path.join(work, 'dtables'); shutil.rmtree(d, ignore_errors=True); shutil.copytree(tables, d); open(os.path.join(d, 'index.html'), 'w').write(text)
    html = os.path.join(harness, 'v26design_mut.html'); subprocess.run(['python3', '-I', os.path.join(harness, 'build.py'), d, html, blobs], check=True)
    r = subprocess.run(['node', os.path.join(harness, 'v26design.js'), html], capture_output=True, text=True); log('design', r.stdout[-3000:] + r.stderr)
    try: return json.loads(r.stdout)['all']
    except Exception: return False
def tooldir(name, files):
    d = os.path.join(work, 'tools_' + name); shutil.rmtree(d, ignore_errors=True); shutil.copytree(tools, d)
    for f, t in files.items(): open(os.path.join(d, f), 'w').write(t)
    return d
def imp_ok(text, name):
    d = tooldir('imp', {'parse_wip.py': text}); w = os.path.join(work, 'imp'); shutil.rmtree(w, ignore_errors=True); os.makedirs(w)
    r = subprocess.run(['python3', '-I', os.path.join(d, 'run_importer_cases.py'), d, w], capture_output=True, text=True)
    try: return json.loads(r.stdout.strip().splitlines()[-1])['all']
    except Exception: return False
def bld_ok(text, name):
    d = tooldir('bld', {'build_page.js': text}); w = os.path.join(work, 'bld'); shutil.rmtree(w, ignore_errors=True)
    r = subprocess.run(['node', os.path.join(d, 'test_build_page.js'), d, w], capture_output=True, text=True)
    try: return json.loads(r.stdout)['all']
    except Exception: return False
base = {'mutant': 'none'}
if only in (None, 'card'): base['card_suite_passes'] = card_ok(page)
if only in (None, 'importer'): base['importer_cases_pass'] = imp_ok(parser, 'none')
if only in (None, 'builder'): base['build_tests_pass'] = bld_ok(builder, 'none')
if only in (None, 'design'): base['design_suite_passes'] = design_ok(page)
if only not in (None, 'design'): DES = []
if only == 'design': CARD, IMP, BLD = [], [], []
res = [base]
if only == 'card': IMP, BLD = [], []
if only == 'importer': CARD, BLD = [], []
if only == 'builder': CARD, IMP = [], []
print(json.dumps(res[0]), flush=True)
if not all(v for k, v in res[0].items() if k != 'mutant'):   # a suite that fails unmutated (or cannot run) would "detect" every mutant
    print('BASELINE FAILED: no mutant results are reported; see the log_*none*.txt and log_design.txt files'); sys.exit(2)
for n, pairs in CARD: ok = card_ok(mutate(page, pairs, n), n); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok}); print(json.dumps(res[-1]), flush=True)
for n, pairs in IMP: ok = imp_ok(mutate(parser, pairs, n), n); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok}); print(json.dumps(res[-1]), flush=True)
for n, pairs in DES: ok = design_ok(mutate(page, pairs, n)); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok}); print(json.dumps(res[-1]), flush=True)
for n, pairs in BLD: ok = bld_ok(mutate(builder, pairs, n), n); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok}); print(json.dumps(res[-1]), flush=True)
summary = {'baseline_passes': all(v for k, v in res[0].items() if k != 'mutant'), 'mutants': len(res) - 1, 'detected': sum(1 for r in res[1:] if r['detected'])}
print(json.dumps({'results': res, 'summary': summary}, indent=1))
