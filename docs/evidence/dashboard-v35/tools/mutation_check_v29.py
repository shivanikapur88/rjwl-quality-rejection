"""Dashboard v29 mutation check: each mutant undoes one rule; the matching suite must then FAIL.
Usage: mutation_check_v29.py <built folder> <tables dir> <harness dir> <work dir> <blob dir> <tools dir>
  page mutants      (applied to whichever built file holds the anchor) -> harness/v29die.js (G1-G47) or harness/v29load.js (L1-L17)
  overview mutants  (v30, the owner's redesign; v31)                      -> harness/v30overview.js (O1-O9)
  upload mutants    (v31, Astra H4)                                       -> harness/v31upload.js (U1-U3; MUT_WORKBOOK names the synthetic workbook)
  audit mutants     (applied to harness/v29contrast.js)                 -> harness/v29contrast_selftest.js (X0-X3)
  builder mutants   -> tools/test_build_page.js (B1-B18)
  verifier mutants  -> tools/test_publish_plan.py (v30: check_publish_plan.py)
  importer mutants  -> tools/run_die_cases.py (29 cases) or tools/run_importer_cases.py (WIP, with the lock race)
The unmutated suites must pass first; otherwise the check stops (exit 2) and reports no mutant. Run with NODE_PATH holding the Playwright
install and the acorn / parse5 / css-tree install."""
import json, os, shutil, subprocess, sys
built, tables, harness, work, blobs, tools = sys.argv[1:7]
FILES = {f: open(os.path.join(built, f)).read() for f in os.listdir(built) if f.endswith(('.html', '.js', '.css'))}
read = lambda p: open(p).read()
parser, wip, builder, approve, verifier = (read(os.path.join(tools, f)) for f in ('parse_die.py', 'parse_wip.py', 'build_page.js', 'approve_layout.py', 'check_publish_plan.py'))
audit = read(os.path.join(harness, 'v29contrast.js'))
CARD = [
  ('G-a the ◆ mark for a differing sheet Total removed', [("const dieDiff = (r) => r.casting_reported === '1' &&", "const dieDiff = (r) => false &&")]),
  ('G-b "All dies" counts leave out dies without production', [("const rs = mine.filter(has), blank", "const rs = mine.filter((r) => has(r) && +r.production > 0), blank")]),
  ('G-c the chart takes any die with production', [("const ok = mine.filter((r) => dieElig(r, 'total'));", "const ok = mine.filter((r) => +r.production > 0);")]),
  ('G-d the empty chart keeps the previous accessible label', [("el.setAttribute('aria-label', `${base}: ${msg}`); };", "};")]),
  ('G-e the defect table\'s import id not checked', [("const bad = s.data.find((x) => x.import_id !== d.id || x.month !== d.month);", "const bad = null;")]),
  ('G-f a totals table holding two imports shown', [("const mixed = ids.size !== 1 || months.size !== 1 || !s.data[0].import_id;", "const mixed = false;")]),
  ('G-g a rate shown without production', [("const dieElig = (r, k) => +r.production > 0 && dieRep[k](r);", "const dieElig = (r, k) => dieRep[k](r);")]),
  ('G-h a stage not reported shown as 0', [("const cnt = (r, k, v) => (dieRep[k](r) ? RJ.int(v) : { t: 'Not reported', c: 'rj-nocount' });", "const cnt = (r, k, v) => RJ.int(v || 0);")]),
  ('G-i warm-up left out of CR', [("const dieCR = (r) => (+r.warm_up || 0) + (+r.casting_defects || 0);", "const dieCR = (r) => (+r.casting_defects || 0);")]),
  ('G-n counts no longer shown beside each %', [("const dieTxt = (x) => `${RJ.pct(x.v, 2)} · ${RJ.int(x.n)}/${RJ.int(x.P)}`;", "const dieTxt = (x) => `${RJ.pct(x.v, 2)}`;")]),
  ('G-p (v29 H1) the defect table\'s row count not checked', [("if (+want !== s.data.length) return", "if (false) return")]),
  ('G-p2 (v29 Fable) a publication with no defect table read as "no defects"', [("if (s.status !== 'ok') return { ok: false, why: 'Withheld', msg: 'The defect list is missing", "if (s.status !== 'ok') return { ok: true, rows: [], off: new Set() }; if (false) return { ok: false, why: 'Withheld', msg: 'The defect list is missing")]),
  ('G-p3 (v29 Fable) a defect table that failed to load read as "no defects"', [("if (s.status === 'error') return { ok: false, why: 'Not loaded'", "if (s.status === 'error') return { ok: true, rows: [], off: new Set() }; if (false) return { ok: false, why: 'Not loaded'")]),
  ('G-p4 (v29 Fable) totals that disagree on the defect row count accepted', [("if (ids.size !== 1) return { ok: false, why: 'Withheld', msg: 'The totals disagree", "if (false) return { ok: false, why: 'Withheld', msg: 'The totals disagree")]),
  ('G-p5 (v29 Fable) a quantity that is not a whole number accepted', [("if (s.data.some((x) => !/^\\d+$/.test(String(x.qty)))) return", "if (false) return")]),
  ('G-q (v29 H1) dies whose detail does not add up not withheld', [("const off = new Set(d.rows.filter(", "const off = new Set([].filter(")]),
  ('G-r (v29 M3) a column with no recorded value shown as 0', [("if (!rs.length) return { t: 'Not reported', c: 'rj-nocount' };", "")]),
  ('G-s (v29 M3) a partly blank column not qualified', [("if (!blank) return v;", "return v;")]),
  ('G-s2 (v29 Fable) the "dies blank" note back on the same line (the table no longer fits)', [(".rj-cellnote { display: block;", ".rj-cellnote { display: inline; white-space: nowrap;")]),
  ('G-s3 (v29 Fable) a sheet Total with no value shown as "Not reported" in the narrow column', [("pt.t === 'Not reported' ? '—' : pt", "pt")]),
  ('G-t (v29 M3) the rejects left out of the rates not named', [("if (bits.length) out.push(", "if (false) out.push(")]),
  ('G-t2 (v29 Fable) Total leaves out only dies reporting both stages', [("(k === 'total' ? dieRep.cr(r) || dieRep.cram(r) : dieRep[k](r)) && !(+r.production > 0)", "dieRep[k](r) && !(+r.production > 0)")]),
  ('G-t3 (v29 Fable) Total\'s left-out rejects counted from unreported stages too', [("d3.sum(noP, k === 'total' ? known : dieN[k])", "d3.sum(noP, dieN[k])")]),
  ('G-u (v29 M6) the reference line back to the light colour', [(".attr('y2', H).style('stroke', 'var(--color-fg-muted)').style('stroke-width', 1.5)", ".attr('y2', H).style('stroke', 'var(--cds-chart-reference)').style('stroke-width', 1)")]),
  ('G-v (v29 M6) the reference line\'s label removed', [("if (opts.ref != null && opts.refLabel) svg.append('text')", "if (false) svg.append('text')")]),
  # second Fable check: wrong figures that passed every suite before G21-G30
  ('G-w (Fable 2) the model average unweighted', [("const avg = dieRate(ok, 'total').v;", "const avg = d3.mean(ok, (r) => dieN.total(r) / +r.production);")]),
  ('G-x (Fable 2) the average label 1.5 times the average', [("refLabel: `Model average ${RJ.pct(avg, 1)}`", "refLabel: `Model average ${RJ.pct(avg * 1.5, 1)}`")]),
  ('G-z (Fable 2) the note\'s die count off by one', [("${rows.length} dies with entries", "${rows.length + 1} dies with entries")]),
  ('G-aa (Fable 2) Hero and Bajaj counts swapped', [("(${hero} Hero, ${bajaj} Bajaj", "(${bajaj} Hero, ${hero} Bajaj")]),
  ('G-ab (Fable 2) the heading one year late', [("el.textContent = rows ? `${RJ.monthName(rows[0].month)} ${rows[0].month.slice(0, 4)}` : '—';", "el.textContent = rows ? `${RJ.monthName(rows[0].month)} ${+rows[0].month.slice(0, 4) + 1}` : '—';")]),
  ('G-ac (Fable 2) the defect table\'s month not checked', [("x.import_id !== d.id || x.month !== d.month", "x.import_id !== d.id")]),
  ('G-ad (Fable 2) totals holding two months shown', [("const mixed = ids.size !== 1 || months.size !== 1 || !s.data[0].import_id;", "const mixed = ids.size !== 1 || !s.data[0].import_id;")]),
  ('G-ae (Fable 2) no flag sentence for a defect table that failed to load', [("msg: 'The defect list did not load, so \"Top defects\" is not shown.'", "msg: ''")]),
  ('G-af (Fable 2) the ◆ tooltip figures swapped', [("`sheet Total ${RJ.int(+r.plant_casting_total)}; warm-up + defect columns ${RJ.int(dieCR(r))}`", "`sheet Total ${RJ.int(dieCR(r))}; warm-up + defect columns ${RJ.int(+r.plant_casting_total)}`")]),
  ('G-ag (Fable 2) the foot line clamped on phones again', [(".rj-card .rj-sub:not(.rj-noclamp), .rj-foot:not(.rj-noclamp), .rj-section-head p { display: -webkit-box;", ".rj-card .rj-sub:not(.rj-noclamp), .rj-foot, .rj-section-head p { display: -webkit-box;")]),
  ('G-ah (Fable 2) defect rows under a stage not reported shown', [(": q(r, 'Casting') > 0)", ": false)"), (": q(r, 'CRAM') > 0)", ": false)")]),
  ('G-ai (Fable 2) the die table\'s narrower cells removed (overflow at 1366)', [("@media (min-width: 521px) { #die-table th, #die-table td { padding-left: 8px; padding-right: 8px; } }", "")]),
  ('G-aj (Fable 2) the scrolling table box not focusable or labelled', [('class="rj-tablewrap rj-scrollx" tabindex="0" role="region"', 'class="rj-tablewrap rj-scrollx"')]),
  # v30 (Astra, review of v29): the totals table against the import's controls, the defect table's keys, provenance labels
  ('G-ak (v30) a lost totals row not noticed', [("else if (+s.data[0].table_rows !== s.data.length) broken =", "else if (false) broken =")]),
  ('G-al (v30) a duplicated totals row not noticed', [("else if (dup) broken =", "else if (false) broken =")]),
  ('G-am (v30) altered totals figures not checked against the controls', [("else if (d3.sum(s.data, (r) => n0(r.production)) !== +s.data[0].table_production ||", "else if (false ||")]),
  ('G-an (v30) a totals table without controls accepted', [("if (K.some((k) => ctl[k].size !== 1 ||", "if (false && K.some((k) => ctl[k].size !== 1 ||")]),
  ('G-ao (v30) a broken totals table still drawn', [("return d && !d.mixed && !d.broken ? d.rows : null;", "return d && !d.mixed ? d.rows : null;")]),
  ('G-ap (v30) a defect listed twice for one die and stage accepted', [("if (dd) return { ok: false", "if (false) return { ok: false")]),
  ('G-aq (v30) a defect row for a die not in the totals accepted', [("if (orphan) return { ok: false", "if (false) return { ok: false")]),
  ('G-ar (v30) defect quantities not checked against the import\'s total', [("if (d3.sum(s.data, (x) => +x.qty) !== +d.rows[0].defect_qty) return", "if (false) return")]),
  ('G-as (v30) "Casting total under review" shown even when no Total differs', [("rows && rows.some(dieDiff) ? 'Casting total under review' : ''", "rows ? 'Casting total under review' : ''")]),
  ('G-at (v30) the die card\'s "Plant workbook" label removed', [('<span class="rj-prov real">Plant workbook</span>', '')]),
  ('G-au (v30) a sample study without its "Sample breakdown" label', [('Failure rate by die / tool <span class="rj-prov sample">Sample breakdown</span>', 'Failure rate by die / tool')]),
  ('G-aw (v30) the die note clamped on phones again', [('class="rj-sub rj-noclamp" data-draw="dieNote"', 'class="rj-sub" data-draw="dieNote"')]),
  # v30 (owner): the morning-meeting die card
  ('G-ax (owner) the die chart opens on the rate view', [("RJ.state.dieMode = RJ.state.dieMode === 'rate' ? 'rate' : 'count';", "RJ.state.dieMode = 'rate';")]),
  ('G-ay (owner) rejected wheels counted from stages not reported', [("const dieRec = (r) => (dieRep.cr(r) ? dieCR(r) : 0) + (dieRep.cram(r) ? +r.cram || 0 : 0);", "const dieRec = (r) => dieCR(r) + (+r.cram || 0);")]),
  ('G-az (owner) the low-volume threshold changed', [("const DIE_LOWVOL = 2000;", "const DIE_LOWVOL = 1000;")]),
  ('G-ba (owner) the ▲ above-average mark removed', [("${x.v > avg ? ' ▲' : ''}", "")]),
  ('G-bb (owner) red back on dies above the average (no approved target)', [("color: RJ.P.neutral, title: `${r.die}: ${RJ.int(x.n)} rejected of", "color: x.v > avg ? RJ.P.rej3 : RJ.P.neutral, title: `${r.die}: ${RJ.int(x.n)} rejected of")]),
  ('G-bc (owner) the Pareto opens on the die with the fewest rejects', [("return ds.find((r) => `${r.model}|${r.die}` === k) || ds[0];", "return ds.find((r) => `${r.model}|${r.die}` === k) || ds[ds.length - 1];")]),
  ('G-bd (owner) a die whose detail does not add up drawn in the Pareto', [("if (df.off.has(`${r.model}|${r.die}`)) return defMsg(el, `Withheld:", "if (false) return defMsg(el, `Withheld:")]),
  ('G-be (owner) the visible line on the rate basis removed', [('<p class="rj-dieline">Rates use wheels cast on each die. Casting rejection includes warm-up.</p>', '')]),
  # v31 (Astra, review of v30)
  ('G-bh (v31 H2) the totals table\'s content digest not checked', [("else if (RJ.tableDigest(s.data, DIE_REJ_COLS) !== s.data[0].table_digest)", "else if (false)")]),
  ('G-bi (v31 H2) the defect list\'s content digest not checked', [("if (RJ.tableDigest(s.data, DIE_DEF_COLS) !== d.rows[0].defect_digest) return", "if (false) return")]),
  ('G-bk (v31 M3) a fully withheld model reads "No defects recorded"', [("if (c.n && !c.ok) return defMsg(el, `Model mix withheld", "if (false) return defMsg(el, `Model mix withheld")]),
  ('G-bl (v31 M3) the mix heading does not say how many dies it covers', [("(c.ok < c.n ? `; ${c.ok} of ${c.n} dies reconciled` : '')", "''")]),
  ('G-bm (v31 L1) the chosen die carried from one model to another', [("((RJ.state.dieDefBy || {})[RJ.state.dieModel] || '')", "(Object.values(RJ.state.dieDefBy || {}).pop() || '')")]),
  ('G-bn (v32) rows sorted by JavaScript string order, not by their bytes', [(".sort(dieCmp).map(dieLp)", ".sort((a, b) => { const x = new TextDecoder().decode(a), y = new TextDecoder().decode(b); return x < y ? -1 : x > y ? 1 : 0; }).map(dieLp)")]),
  ('G-bo (v32) the digest trusted from the array it was computed on', [("if (c && c.bytes.length === bytes.length && dieCmp(c.bytes, bytes) === 0) return c.digest;", "if (c) return c.digest;")]),
  ('G-bp (v34 design) the die bar not split into casting and CRAM', [("parts: [{ value: c, color: 'var(--rj-dept-cr)' }, { value: k, color: 'var(--rj-dept-cram)' }],", "parts: [{ value: c + k, color: 'var(--rj-dept-cr)' }],")]),
  ('G-bf (owner) the yellow dot back on the tab', [('aria-selected="false" title="The plant\'s die-wise workbook, and sample machine and shift studies; each card says which">Dies', 'aria-selected="false" title="The plant\'s die-wise workbook, and sample machine and shift studies; each card says which"><i class="rj-dot sample" aria-hidden="true"></i>Dies')]),
]
LOAD = [
  ('L-a (v29) the load warning never shown', [("el.style.display = 'block'; return false; };", "el.style.display = 'none'; return false; };")]),
  ('L-b (v29) a missing stylesheet not noticed', [("getComputedStyle(box).getPropertyValue('--rj-' + id).trim().replace(/[\"']/g, '') !== h", "false")]),
  ('L-c (v29) a script part that does not register itself', [("(m.rjParts = m.rjParts || []).push('rj-3:", "void (['rj-3:")]),
  ('L-d (v29 Fable) a part registered with another build\'s hash accepted', [("!got.includes(p) || !codeOk(id);", "!got.some((g) => g.split(':')[0] === id) || !codeOk(id);")]),
  ('L-n (v30, live test) the parts of earlier mounts counted (registrations kept across mounts)', [("const ran = () => (box.rjParts || []).map(", "const ran = () => [...(window.__rjSeen = [...(window.__rjSeen || []), ...(box.rjParts || [])])].map(")]),
  ('L-o (v30, live test) a page-level listener added again on every mount', [("if (window[k]) target.removeEventListener(type, window[k]);", "")]),
  ('L-k (v30) a part\'s code not hashed (changed code under a kept registration accepted)', [("!got.includes(p) || !codeOk(id);", "!got.includes(p);")]),
  ('L-e (v29 Fable) the warning kept after every part has arrived', [("if (!m.length && !swapped) { el.textContent = ''; el.style.display = 'none'; return true; }", "if (!m.length && !swapped) { return true; }")]),
  ('L-f (v29 Fable) no re-check after the first', [("if (!box.isConnected || !target || say(target)) return; timer = setTimeout(tick, Date.now() - t0 < 12000 ? 1500 : 10000);", "if (!box.isConnected || !target || say(target)) return;")]),
  ('L-g (Fable 2) no slow re-check after 12 s', [("Date.now() - t0 < 12000 ? 1500 : 10000", "Date.now() - t0 < 12000 ? 1500 : 1e9")]),
  ('L-h (Fable 2) parts run out of order not noticed', [("swapped = !m.length && r.some((id, i) => id !== order[i])", "swapped = false")]),
  ('L-i (Fable 2) no fallback when the drawing never runs', [("setTimeout(() => { if (!target && box.isConnected) {", "setTimeout(() => { if (false) {")]),
  ('L-j (Fable 2) the missing part not named as the cause', [("js.length ? `part ${js[0]}` + (js.length > 1 ? `, and the parts after it that need it (${js.slice(1).join(', ')})` : '') : ''", "js.length ? `parts ${js.join(', ')}` : ''")]),
]
AUD = [
  ('A-a (v29) chart marks not counted toward the result', [("out.all = out.ok.text && out.ok.marks && !out.errors.length;", "out.all = out.ok.text && !out.errors.length;")]),
  ('A-b (v29) gradients measured at their stops only', [("const stops = (img) => { const s = stops0(img), o = [];", "const stops = (img) => { const s = stops0(img), o = []; return s;")]),
  ('A-d (v29 Fable) text hidden from screen readers (aria-hidden) not measured', [("return !el.closest('.rj-vh,[hidden]'); };", "return !el.closest('.rj-vh,[hidden],[aria-hidden=\"true\"]:not(svg)'); };")]),
  ('A-c (v29) vertical lines skipped (no width)', [("const visLine = (el) => { const r = el.getBoundingClientRect(); if (!r.width && !r.height) return false;", "const visLine = (el) => { const r = el.getBoundingClientRect(); if (!r.width || !r.height) return false;")]),
]
BLD = [
  ('P1 the output written before the size check', [("const tight = all.filter((p) => LIMIT - p.bytes < margin); if (tight.length) fail(", "fs.mkdirSync(outDir, { recursive: true }); fs.writeFileSync(path.join(outDir, 'index.html'), page); const tight = all.filter((p) => LIMIT - p.bytes < margin); if (tight.length) fail(")]),
  ('P2 the syntax-tree comparison removed', [("  if (strip(ast0) !== strip(parse(out, kind, where + ' (built)'))) fail(", "  if (false) fail(")]),
  ('P3 every line starting with // dropped (the v25 rule)', [("built = built.slice(0, a) + built.slice(b);", "built = built.slice(0, a) + built.slice(b); built = built.split('\\n').filter((l) => !l.trim().startsWith('//')).join('\\n');")]),
  ('P5 --margin not validated', [("if (v === undefined || !/^\\d+$/.test(v)) fail(", "if (false) fail(")]),
  ('P6 the source decoded leniently', [("new TextDecoder('utf-8', { fatal: true })", "new TextDecoder('utf-8')")]),
  ('P9 text shown in a <textarea> treated as a script', [("  if (n.nodeName === 'script' && loc && loc.startTag) {", "  if ((n.nodeName === 'script' || n.nodeName === 'textarea') && loc && loc.startTag) {")]),
  ('P10 (v29) CSS strings not skipped and the stylesheet check removed', [("    if (c === '\"' || c === \"'\") {", "    if (false) {"), ("  if (gen(css) !== gen(out)) fail(", "  if (false) fail(")]),
  ('P11 (v29) a comment inside <pre> removed', [("    for (let a = n.parentNode; a; a = a.parentNode) if (a.tagName === 'pre' || a.tagName === 'listing') return;", "")]),
  ('P12 (v29, Astra) a script the browser moves is built anyway', [("for (let k = 1; k < sc.length; k++) if (sc[k].s < sc[k - 1].s) fail(", "for (let k = 1; k < sc.length; k++) if (false) fail(")]),
  ('P13 (v29) indentation stripped inside template literals', [("if (inTpl(i)) out += line; else {", "if (false) out += line; else {")]),
  ('P14 (v29) file names not content-hashed', [("const name = `${id}.${sha8(body)}.js`;", "const name = `${id}.js`;")]),
  ('P16 (v29 Fable) @charset accepted', [("if (/@charset/i.test(css)) fail(", "if (false) fail(")]),
  ('P17 (v29 Fable) a script inside <template> split out', [("if (a.nodeName === 'template' || a.nodeName === '#document-fragment') fail(", "if (false) fail(")]),
  ('P18 (v29 Fable) a data-keep-inline script anywhere', [("if (!['body', 'div', 'section', 'main', 'article'].includes(n.parentNode.nodeName)) fail(", "if (false) fail(")]),
  ('P19 (v29 Fable) defer / async kept on a split script', [("if (bad.length) fail(`script ${nScript} has", "if (false) fail(`script ${nScript} has")]),
  ('P20 (v29 Fable) the registration before the code runs (a part that fails still registers)', [("m.rjFn['${id}'].call(window);\\n${reg}\\n}\\n`;", "${reg}\\nm.rjFn['${id}'].call(window);\\n}\\n`;")]),
  ('P21 (v29 Fable) the registration without the code\'s hash', [("push('${id}:${h}');`", "push('${id}');`")]),
  ('P32 (v30) any inline load check accepted (an emptied or edited one)', [("if (text.slice(s0, e0).trim() !== '' && text.slice(s0, e0).trim() !== LOADCHECK_SRC.trim()) fail(", "if (false) fail(")]),
  ('P33 (v30) the source\'s own checker kept instead of tools/load_check.js', [("loadCheck = buildScript(LOADCHECK_SRC, 'script', 'tools/load_check.js');", "loadCheck = code;")]),
  ('P34 (v30) two inline load checks accepted', [("if (keepInline !== null) fail('more than one", "if (false) fail('more than one")]),
  ('P35 (v30) the parts\' code hashes left out of #rj-parts', [("data-code=\"${parts.filter((p) => p.code).map((p) => p.code).join(' ')}\"", "data-code=\"\"")]),
  ('P36 (v30) the code hash taken over the code, not the function text that runs', [("full = sha256(fnText)", "full = sha256(code)")]),
  ('P37 (v30) a part\'s code run with this = RJ_PART_FN, not window', [("['${id}'].call(window);", "['${id}']();")]),
  ('P22 (v29 Fable) the stylesheet marker\'s place not checked', [("if (!lastRule || lastRule.type !== 'Rule' || csstree.generate(lastRule.prelude) !== '#rj-parts') fail(", "if (false) fail(")]),
  ('P23 (v29 Fable) a foreign non-empty folder written into', [("!fs.existsSync(path.join(outDir, 'MANIFEST.json'))) fail(", "false) fail(")]),
  ('P24 (Fable 2) a script inside <svg> split out', [("for (let a = n.parentNode; a; a = a.parentNode) if (a.nodeName === 'svg') fail(", "for (let a = n.parentNode; a; a = a.parentNode) if (false) fail(")]),
  ('P25 (Fable 2) a <style> inside <template> split out', [("if (a.nodeName === 'template' || a.nodeName === '#document-fragment' || a.nodeName === 'svg') fail('a <style>", "if (false) fail('a <style>")]),
  ('P26 (Fable 2) a <style media="print"> split out', [("if (media && !/^\\s*(all|screen)?\\s*$/i.test(media.value)) fail(", "if (false) fail(")]),
  ('P27 (Fable 2) a split page without its load check built', [("if (keepInline === null && parts.length && !noLoadCheck) fail(", "if (false) fail(")]),
  ('P28 (Fable 2) the line around a removed HTML comment removed again', [("  page = page.slice(0, s) + ed.rep + page.slice(e);", "  if (ed.comment) { const ls = page.lastIndexOf('\\n', s - 1) + 1, nl = page.indexOf('\\n', e); if (page.slice(ls, s).trim() === '' && page.slice(e, nl < 0 ? page.length : nl).trim() === '') { s = ls; e = nl < 0 ? page.length : nl + 1; } }\n  page = page.slice(0, s) + ed.rep + page.slice(e);")]),
  ('P29 (Fable 2) every other file in the output folder removed', [("for (const n of oldNames) if (!all.some((p) => p.name === n) && /^[\\w.-]+$/.test(n)) fs.rmSync(path.join(outDir, n), { force: true });", "for (const n of fs.readdirSync(outDir)) if (!all.some((p) => p.name === n)) fs.rmSync(path.join(outDir, n), { force: true, recursive: true });")]),
  ('P30 (Fable 2) a file no earlier build made overwritten', [("if (foreign.length) {", "if (false) {")]),
  ('P31 (Fable 2) adjacent text collapsed before it is joined (the tree check)', [("raw[k] += n.value; o[k] = d + 'T:' + raw[k].replace(/\\s+/g, ' ');", "raw[k] += n.value; o[k] += n.value.replace(/\\s+/g, ' ');")]),
  ('P38 (v30, live test) parts registered on window, not on the mount\'s #rj-parts', [("const m = document.getElementById('rj-parts') || window;\\n", "const m = window;\\n")]),
  ('P15 (v29) a script\'s other attributes dropped when split', [("<script src=\"${name}\"${attrs(n, ['src'])}></script>", "<script src=\"${name}\"></script>")]),
]
IMP = [
  # v30 (owner, the corrected November sheet): --blank-as-zero
  ('J-bz1 (owner) blank cells read as 0 on any partly blank row, named or not', [("                if key in blank_zero and vals[tot] is not None:", "                if vals[tot] is not None:")]),
  ('J-bz2 (owner) a --blank-as-zero name that matches no partly blank row accepted', [("        if not any((norm(u['model']), norm(u['die'])) == k for u in blank_zero_used):", "        if False:")]),
  ('J-bz3 (owner) the use of --blank-as-zero not recorded in die_checks.json', [("'blank_as_zero': blank_zero_used, 'checks': checks}", "'blank_as_zero': [], 'checks': checks}")]),
  ('J-bz4 (owner) a malformed --blank-as-zero value accepted', [("    if x is None or x.startswith('--') or x.count('|') != 1 or not all(p.strip() for p in x.split('|')):", "    if x is None:")]),
  ('J1 the casting Total accepted when it differs (no flag needed)', [("    if casting_diffs and not from_columns:", "    if False:")]),
  ('J18 heading lists not checked against the layout', [("            if want != got:", "            if False:")]),
  ('J19 a die\'s Overall Rejection % not checked', [("            if isnum(pctv): check(f'{model} {die}: Overall Rejection % = Overall Rejection ÷ Production',", "            if False: check(f'{model} {die}: Overall Rejection % = Overall Rejection ÷ Production',")]),
  ('J21 totals without defect detail accepted as "no entries"', [("        if not rep['casting'] and not rep['CRAM'] and any(vals[x] for x in (T1, T2, ov)):", "        if False:")]),
  ('J23 the two tables given different import ids', [("for row in rows_r + rows_d: row['import_id'] = run", "for row in rows_r: row['import_id'] = run\nfor row in rows_d: row['import_id'] = run + '-d'")]),
  ('J24 (v29, Astra) no OS lock', [("try: fcntl.flock(lock_fd, fcntl.LOCK_EX | fcntl.LOCK_NB)", "try: pass")]),
  ('J25 (v29, Astra) a candidate written over an existing layout', [("        try: fh = open(write_layout, 'x')", "        try: fh = open(write_layout, 'w')")]),
  ('J26 (v29, Astra) a candidate layout accepted for import', [("        elif lay.get('status') != 'approved': problems.append(", "        elif False: problems.append(")]),
  ('J27 (v29, Astra) an approved layout edited later accepted', [("        elif lay.get('sha256') != doc_sha: problems.append(", "        elif False: problems.append(")]),
  ('J27b (v29 Fable) the approval hash over the heading lists only (a forged, re-hashed file passes)', [("body = {k: v for k, v in lay.items() if k != 'sha256'}; doc_sha =", "body = {k: v for k, v in lay.items() if k in ('casting', 'cram')}; doc_sha =")]),
  ('J27c (v29 Fable) a layout not listed in approved_layouts.json accepted', [("        elif layout_sha not in pinned: problems.append(", "        elif False: problems.append(")]),
  ('J32 (v29 Fable) a sheet for a future month accepted', [("if month and month > datetime.date.today().strftime('%Y-%m'): problems.append(", "if False: problems.append(")]),
  ('J33 (v29 Fable) "S1" and "s1 " treated as two dies', [("key = (norm(model), norm(die))", "key = (model, die)")]),
  ('J34 (Fable 2) the option naming another layout list accepted', [("    if a.startswith('--') and a not in KNOWN: print(f'REFUSED: unknown option {a}'); sys.exit(1)", "    pass")]),
  ('J35 (Fable 2) the list that approved the layout not recorded', [("'repository_list': approved_list == repo_list}", "'repository_list': True}")]),
  ('J36 (Fable 2) one model spelled two ways accepted', [("        if len(sp) > 1: problems.append(", "        if False: problems.append(")]),
  ('J37 (v30) a blank Overall Rejection read as 0 on a die with rejects', [("        if (rep['casting'] or rep['CRAM']) and vals[ov] is None:", "        if False and vals[ov] is None:")]),
  ('J-zo (v31 Astra L2) a blank Overall accepted when the reported stages are all 0', [("        if (rep['casting'] or rep['CRAM']) and vals[ov] is None:", "        if (rep['casting'] or rep['CRAM']) and vals[ov] is None and (sum(vals[c] or 0 for c in CAST) + sum(vals[c] or 0 for c in CRAM)) > 0:")]),
  ('J-bz5 (v31 Astra H3) a 0-filled block not held to its own Total under --casting-from-columns', [("            if block in filled_blocks and total != s_:", "            if False:")]),
  ('J-ao (v31 Astra M1) the test-list check on the second non-option argument again', [("outp = args[1:2]", "outp = [a for a in argv if not a.startswith('--')][1:2]")]),
  ('J-dg (v31 Astra H2) the importer digest leaves out a column (production)', [("REJ_COLS = ['month', 'import_id', 'customer', 'model', 'die', 'production', 'warm_up',", "REJ_COLS = ['month', 'import_id', 'customer', 'model', 'die', 'warm_up',")]),
  ('J-lp (v32) the importer digest without its byte form (rows joined by a newline)', [("return hashlib.sha256(b''.join(lp(x) for x in rows)).hexdigest()", "return hashlib.sha256(b'\\n'.join(rows)).hexdigest()")]),
  ('J-dd (v31 Astra H2) no defect digest written', [("'defect_digest': table_digest(D, DEF_COLS)}", "'defect_digest': ''}")]),
  ('J38 (v30) #REF! accepted in the Total row\'s % without production', [("        elif not colsum.get(3) and filled(tp) and tp != '#DIV/0!':", "        elif False:")]),
  ('J39 (v30) an unreadable current import replaced silently (older-period guard fails open)', [("        problems.append(f'the current import named in CURRENT cannot be read", "        pass; (f'the current import named in CURRENT cannot be read")]),
  ('J40 (v30) the test layout list honoured for a routine output folder', [("    if not root or not outp or not os.path.realpath(outp[0]).startswith(os.path.realpath(root) + os.sep):", "    if False:")]),
  ('J41 (v30) the totals table written without its controls', [("for row in rows_r: row.update(tbl)", "pass")]),
  ('J28 (v29, Astra) a non-numeric % accepted with production', [("            else: problems.append(f'{ws.title}!{L(ov + 1)}{r}: {model} {die} has production but", "            else: (f'{ws.title}!{L(ov + 1)}{r}: {model} {die} has production but")]),
  ('J29 (v29, Astra) a blank Total-row % accepted', [("        if colsum.get(3) and not isnum(tp): problems.append(", "        if False: problems.append(")]),
  ('J30 (v29, Astra) an older month accepted', [("        if month < prev: problems.append(", "        if False: problems.append(")]),
  ('J31 (v29, Astra) the defect table\'s row count not published', [("for row in rows_r: row['defect_rows'] = len(rows_d)", "for row in rows_r: row['defect_rows'] = 0")]),
]
APP = [('V1 (v29, Astra) approval written over an existing layout', [("try: fh = open(out_path, 'x')", "try: fh = open(out_path, 'w')")]),
       ('V2 (v29 Fable) the approval hash over the heading lists only', [("doc['sha256'] = hashlib.sha256(json.dumps(doc, ensure_ascii=False", "doc['sha256'] = hashlib.sha256(json.dumps(lists, ensure_ascii=False")])]
WIPM = [('W1 (v29, Astra) WIP imports without the OS lock', [("try: fcntl.flock(lock_fd, fcntl.LOCK_EX | fcntl.LOCK_NB)", "try: pass")]),
        ('W2 (Fable 2) a WIP count dated after today accepted', [("    if latest_new > today: problems.append(", "    if False: problems.append(")]),
        ('W3 (v30) an unreadable current WIP import replaced silently', [("        problems.append(f'the current import named in CURRENT cannot be read", "        pass; (f'the current import named in CURRENT cannot be read")])]
OVW = [('O-a (owner; v32 per date) the CR kept whole hidden', [("if (open > 0 || detail.length) rows.push({ category: 'CR not reconciled by date'", "if (false) rows.push({ category: 'CR not reconciled by date'")]),
       ('O-b (owner) machine setting counted twice', [("rows.push({ category: 'MR', dept: 'MR', wheels: mr }", "rows.push({ category: 'MR', dept: 'MR', wheels: mr + parts[2][1] }")]),
       ('O-c (v34 design; was: every day red) dots red again on days above the target', [("style('fill', q === hi ? 'var(--color-fg)' : 'var(--color-fg-muted)')", "style('fill', q === hi ? 'var(--color-fg)' : q.v > target ? 'var(--color-bad)' : 'var(--color-fg-muted)')")]),
       ('O-d (owner) no marker for a no-casting day', [("for (const q of pts) if (q.r && q.r.no_gdc) svg.append('path').attr('class', 'rj-nocastmark')", "for (const q of pts) if (false) svg.append('path').attr('class', 'rj-nocastmark')")]),
       ('O-e (v34 design; was: production bar on non-casting days) CRAM left out of the daily rejected-wheels bars', [("['mr', 'MR', 'var(--rj-dept-mr)'], ['cram', 'CRAM', 'var(--rj-dept-cram)']];", "['mr', 'MR', 'var(--rj-dept-mr)']];")]),
       ('O-f (owner) a no-casting day shown as 0% in its tooltip', [("No casting · ${RJ.int(rej(r))} rejects included in the month", "0%")]),
       ('O-g (owner) the hero line\'s wheels cast showing the rejected count', [('data-field="produced" data-where="dept=Overall">—</b> cast', 'data-field="rejected" data-where="dept=Overall">—</b> cast')]),
       ('O-h (owner) the two Overview charts not side by side', [('<div class="rj-grid-2" id="ov-loss">', '<div id="ov-loss">')]),
       ('O-j (v31 H1) the breakdown on each day it can count, not on the Overall dates', [("const full = (r) => ['gdc_production', 'cr', 'mr', 'cram'].every((k) => nb(r[k]) != null), E = ruled.filter(full)", "const full = (r) => true, E = ruled.filter(full)")]),
       ('O-k (v32; was v31 H1) the dates whose CR stays whole not named', [("(open.length ? ` CR is split into", "(false ? ` CR is split into")]),
       ('O-l (v31 H1) a no-casting day with a blank input said to be in the month', [("if (r.no_gdc) return (r.in_month ? ", "if (r.no_gdc) return (true ? ")]),
       ('O-m (v31 H1) the rejects left out of the total not named', [("const left = r0.incomplete ? ` Not in this total:", "const left = false ? ` Not in this total:")]),
       ('O-n (v31 M2) the line joined across a date without a register row', [("svg.append('path').datum(pts).attr('fill', 'none').style('stroke', 'var(--color-fg-muted)').attr('stroke-width', 2)", "svg.append('path').datum(pts.filter((q) => q.r)).attr('fill', 'none').style('stroke', 'var(--color-fg-muted)').attr('stroke-width', 2)")]),
       ('O-o (v31 M2) a date without a register row not named', [("(miss.length ? ` No register row:", "(false ? ` No register row:")]),
       ('O-p (v32 M1) CR split by the month, not reconciled date by date', [("if (Math.round(c + w + st) !== Math.round(cr)) {", "if (false) {")]),
       ('O-q (v32 H2) a blank warm-up or setting read as 0 in the split', [("if (miss.length) { open += cr;", "if (false) { open += cr;")]),
       ('O-r (v32 M2) no complete date counted as a month with dates', [("omitted_dates: ov.incomplete_days, eligible: E.length };", "omitted_dates: ov.incomplete_days, eligible: E.length || 1 };")]),
       ('O-s (v32 M2) the hero line reads 0 with no complete date', [("r && r.days > 0 && r[el.dataset.field] != null", "r && r[el.dataset.field] != null")]),
       ('O-t (v33 H2) the daily headline claims every casting day with incomplete days', [("if (!part.length) { el.textContent = over.length === real.length", "if (true) { el.textContent = over.length === real.length")]),
       ('O-u (v33 H2) the breakdown headline calls the complete dates the month', [("el.textContent = r0.incomplete ? `${RJ.int(r0.total)} rejects on complete dates", "el.textContent = false ? `${RJ.int(r0.total)} rejects on complete dates")]),
       ('O-v (v33 M1) the worst-day and target labels left overlapping', [("if (meet(tl, hl)) { tl.setAttribute('x', W - m.r - 4);", "if (false) { tl.setAttribute('x', W - m.r - 4);"), ("if (meet(tl, hl)) hl.setAttribute(", "if (false) hl.setAttribute(")]),
       ('O-w (v33 M2) no mark for rejects booked with no production', [("for (const q of pts) if (q.r && q.r.idle_rejects) svg.append('rect')", "for (const q of pts) if (false) svg.append('rect')")]),
       ('O-x (v33 M2) a day with rejects and no production called "no production"', [("if (r.idle_rejects) return `${day}: ${RJ.int(rej(r))} rejects booked", "if (false) return `${day}: ${RJ.int(rej(r))} rejects booked")]),
       ('O-y (v33) a mismatched date without its operands', [("vs GDC stage defects ${Math.round(c)} + register warm-up ${Math.round(w)} + register setting ${Math.round(st)} = ${Math.round(c + w + st)}", "vs its parts ${Math.round(c + w + st)}")]),
       ("O-z1 (v34 design) the departments not in the headline's order (largest first)", [(".filter((x) => x.v > 0).sort((a, b) => b.v - a.v), max", ".filter((x) => x.v > 0), max")]),
       ("O-z2 (v34 design) CR's parts drawn as equal segments", [("seg.style.flexGrow = r.wheels;", "seg.style.flexGrow = 1;")]),
       ("O-z3 (v34 design) the month's Overall missing from the daily chart's key", [("if (month != null) { const s = document.createElement('span')", "if (false) { const s = document.createElement('span')")]),
       ('O-z4 (v34 header) a header bar drawn at the target, not the rate', [("f.style.width = `${(r.pct / mx) * 100}%`;", "f.style.width = `${(t / mx) * 100}%`;")]),
       ('O-z5 (v34 header) the large Overall figure removed from the header', [('<div class="rj-bignum"><b data-draw="kpi" data-dept="Overall"', '<div class="rj-bignum"><b data-draw="kpiX" data-dept="Overall"')]),
       ('O-z6 (v34, live check) a drawn heading that starts with text', [('data-draw="modelStagesHead" data-source="models">—</h4>', 'data-draw="modelStagesHead" data-source="models">Where its CRAM was found</h4>')]),
       ("O-aa (v35 H3) a day with rejects and blank casting production left out of the headline", [("const unk = s.data.filter((r) => r.gdc_production == null &&", "const unk = s.data.filter((r) => false &&")]),
       ("O-ab (v35 M1) a blank machining count read as a stopped day", [("const idle = g === 0 && m === 0 &&", "const idle = g === 0 && (m || 0) === 0 &&")]),
       ("O-ac (v35 M1) the note calls every stopped day included in the month", [("(s.data.some((r) => r.idle_rejects && r.in_month) ? ` □ Rejects booked with no production (${RJ.range(s.data.filter((r) => r.idle_rejects && r.in_month).map", "(s.data.some((r) => r.idle_rejects) ? ` □ Rejects booked with no production (${RJ.range(s.data.filter((r) => r.idle_rejects).map")]),
       ("O-ad (v35 M2) the lower bound overstated", [("at least ${RJ.int(known(already[0]))} of", "at least ${RJ.int(known(already[0]) + 1)} of")]),
       ('O-i (owner) shares not of all rejects', [("share: total > 0 ? r.wheels / total : null", "share: r.wheels / (total + 1)")])]
UPL = [('U-a (v31 H4) the upload state carried into the next mount', [("window.RJUP = { phase: 'idle' };", "window.RJUP = window.RJUP || { phase: 'idle' };")]),
       ("U-k (v35 H1) an earlier visit's identity answer restores a later visit", [("if (UP.result !== x || UP.phase !== 'verifying' || UP.visit !== visit) return;", "if (UP.result !== x || UP.phase !== 'verifying') return;")]),
       ("U-m (v35 H2) a failed permission check taken for a refusal", [("if (may === null) throw Object.assign(", "if (false) throw Object.assign(")]),
       ("U-n (v35 H2) the workbook shown while Replace is authorized", [("UP.applying = true; UP.set({ phase: 'authorizing', step: 0, error: null });", "UP.applying = true; UP.set({ phase: 'uploading', step: 0, error: null });")]),
       ('U-b (v31 H4) an earlier mount\'s late permission answer shows this mount\'s button', [("if (window.claude?.use && (await show()) && window.RJUP === state) mine.forEach((b) => { if (b.isConnected) b.hidden = false; });", "if (window.claude?.use && (await show())) document.querySelectorAll('#upload-sheets').forEach((b) => { b.hidden = false; });")]),
       ('U-c (v31 H4) Replace not refused after the editor changed', [("{ const now = await UP.whoami(); if (!now || now !== job.x.readBy) throw", "{ const now = await UP.whoami(); if (false) throw")]),
       ('U-d (v32 H1) the refused Replace leaves the earlier workbook on screen', [("if (e && e.discard && !some) { UP.discard(e.message); return; }", "")]),
       ('U-e (v32 H1) an editor change during the read not checked', [("if (now !== who) { UP.discard(", "if (false) { UP.discard(")]),
       ('U-f (v32 H1) a workbook read without an editor id', [("if (!who) { UP.discard(", "if (false) { UP.discard(")]),
       ('U-h (v33 H1) the workbook shown while the returning editor is being confirmed', [("UP.verifyBack = back; UP.set({ phase: 'verifying' });", "UP.verifyBack = back; UP.set({});")]),
       ('U-i (v33 H1) edit permission not checked when the dialog is reopened', [("if (!now || now !== x.readBy || !ok) UP.discard(", "if (!now || now !== x.readBy) UP.discard(")]),
       ('U-j (v33 H1) lost edit permission at Replace takes the failure path that keeps the preview', [("throw Object.assign(new Error('Only editors of this dashboard can upload sheets, so the workbook was discarded and nothing was published.'), { discard: true });", "throw new Error('Only editors of this dashboard can upload sheets.');")]),
       ('U-g (v32 H1; v33) reopening the dialog does not re-check the editor', [("if (UP.result && !UP.applying) { const x = UP.result", "if (false) { const x = UP.result")])]
VER = [('X1 (v30) a file left out of the MANIFEST (or an extra one) certified', [("if refs != listed: prob.append(", "if False: prob.append(")]),
       ('X2 (v30) an emptied or edited inline checker certified', [("if not ki or not man.get('load_check_sha256') or hashlib.sha256(ki.group(1).encode()).hexdigest() != man['load_check_sha256']:", "if False:")]),
       ('X3 (v30) a build without a load check published', [("if man.get('load_check') is not True:", "if False:")]),
       ('X4 (v30) a stored part with another file\'s content overwritten', [("    elif held[n] != h: bad.append(", "    elif False: bad.append(")]),
       ('X5 (v30) a part missing from the store verified', [("        if held.get(n) != h: bad.append(", "        if False: bad.append(")])]
def mutate(text, pairs, name):
    for a, b in pairs: assert text.count(a) == 1, (name, text.count(a), a[:80]); text = text.replace(a, b)
    return text
def mutate_files(pairs, name):
    files = dict(FILES)
    for a, b in pairs:
        hits = [f for f, t in files.items() if a in t]; assert len(hits) == 1 and files[hits[0]].count(a) == 1, (name, hits, a[:80])
        files[hits[0]] = files[hits[0]].replace(a, b)
    return files
log = lambda name, text: open(os.path.join(work, 'log_' + ''.join(ch if ch.isalnum() else '_' for ch in name)[:40] + '.txt'), 'w').write(text)
def tables_with(files):
    d = os.path.join(work, 'tables'); shutil.rmtree(d, ignore_errors=True); os.makedirs(d)
    for f in os.listdir(tables):
        if f.endswith('.csv'): shutil.copy(os.path.join(tables, f), d)
    for f, t in files.items(): open(os.path.join(d, f), 'w').write(t)
    if os.path.exists(os.path.join(built, 'MANIFEST.json')): shutil.copy(os.path.join(built, 'MANIFEST.json'), d)
    return d
def node_ok(script, args, name):
    r = subprocess.run(['node', os.path.join(harness, script), *args], capture_output=True, text=True); log(name, r.stdout[-5000:] + r.stderr[-2000:])
    try: return json.loads(r.stdout if script != 'v29contrast_selftest.js' else r.stdout.strip().splitlines()[-1])['all']
    except Exception: return False
card_ok = lambda files, name='card_none': node_ok('v29die.js', [tables_with(files), os.path.join(work, 'w'), harness, blobs], name)
load_ok = lambda files, name='load_none': node_ok('v29load.js', [tables_with(files), os.path.join(work, 'wl'), harness, blobs], name)
def ov_ok(files, name='ov_none'):
    # the page is written beside the harness: it loads d3 by a relative path
    d = tables_with(files); html = os.path.join(harness, 'ov_mut.html'); subprocess.run(['python3', '-I', os.path.join(harness, 'build.py'), d, html, blobs], check=True)
    return node_ok('v30overview.js', [html, d], name)
def up_ok(files, name='up_none'):
    # v31: the upload tests need a synthetic workbook of the month (env MUT_WORKBOOK; made by dashboard-v23/tools/make_synthetic_workbook.py)
    d = tables_with(files); html = os.path.join(harness, 'up_mut.html'); subprocess.run(['python3', '-I', os.path.join(harness, 'build.py'), d, html, blobs], check=True)
    return node_ok('v31upload.js', [html, os.environ['MUT_WORKBOOK']], name)
def audit_ok(text, name='audit_none'):
    h = os.path.join(work, 'aud'); shutil.rmtree(h, ignore_errors=True); os.makedirs(h); open(os.path.join(h, 'v29contrast.js'), 'w').write(text)
    shutil.copy(os.path.join(harness, 'v29contrast_selftest.js'), h); os.symlink(os.path.join(harness, 'node_modules'), os.path.join(h, 'node_modules'))
    r = subprocess.run(['node', os.path.join(h, 'v29contrast_selftest.js'), h, os.path.join(work, 'st')], capture_output=True, text=True); log(name, r.stdout + r.stderr[-2000:])
    try: return json.loads(r.stdout.strip().splitlines()[-1])['all']
    except Exception: return False
def tooldir(files):
    d = os.path.join(work, 'tools'); shutil.rmtree(d, ignore_errors=True); shutil.copytree(tools, d)
    for f, t in files.items(): open(os.path.join(d, f), 'w').write(t)
    return d
def py_ok(runner, files, name):
    d = tooldir(files); w = os.path.join(work, 'run'); shutil.rmtree(w, ignore_errors=True); os.makedirs(w)
    r = subprocess.run(['python3', '-I', os.path.join(d, runner), d, w], capture_output=True, text=True); log(name, r.stdout[-4000:] + r.stderr[-2000:])
    try: return json.loads(r.stdout.strip().splitlines()[-1])['all']
    except Exception: return False
def bld_ok(text, name='bld_none'):
    d = tooldir({'build_page.js': text}); w = os.path.join(work, 'bld'); shutil.rmtree(w, ignore_errors=True)
    r = subprocess.run(['node', os.path.join(d, 'test_build_page.js'), d, w], capture_output=True, text=True); log(name, r.stdout[-4000:] + r.stderr[-2000:])
    try: return json.loads(r.stdout)['all']
    except Exception: return False
base = {'mutant': 'none', 'card': card_ok(FILES), 'load': load_ok(FILES), 'audit_selftest': audit_ok(audit), 'builder': bld_ok(builder),
        'die_importer': py_ok('run_die_cases.py', {}, 'die_none'), 'wip_importer': py_ok('run_importer_cases.py', {}, 'wip_none'),
        'verifier': py_ok('test_publish_plan.py', {}, 'ver_none'), 'overview': ov_ok(FILES), 'upload': up_ok(FILES)}
res = [base]; print(json.dumps(base), flush=True)
if not all(v for k, v in base.items() if k != 'mutant'): print('BASELINE FAILED: no mutant results are reported'); sys.exit(2)
def add(n, ok): res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok}); print(json.dumps(res[-1]), flush=True)
# MUT_SHARD="i/k" runs every k-th mutant from the i-th (0-based), so k copies with separate harness and work folders can run at once;
# each copy runs the unmutated baseline first. Without it, every mutant runs.
JOBS = ([(n, lambda n=n, p=p: card_ok(mutate_files(p, n), n)) for n, p in CARD] + [(n, lambda n=n, p=p: load_ok(mutate_files(p, n), n)) for n, p in LOAD]
        + [(n, lambda n=n, p=p: ov_ok(mutate_files(p, n), n)) for n, p in OVW] + [(n, lambda n=n, p=p: up_ok(mutate_files(p, n), n)) for n, p in UPL]
        + [(n, lambda n=n, p=p: audit_ok(mutate(audit, p, n), n)) for n, p in AUD] + [(n, lambda n=n, p=p: bld_ok(mutate(builder, p, n), n)) for n, p in BLD]
        + [(n, lambda n=n, p=p: py_ok('run_die_cases.py', {'parse_die.py': mutate(parser, p, n)}, n)) for n, p in IMP]
        + [(n, lambda n=n, p=p: py_ok('run_die_cases.py', {'approve_layout.py': mutate(approve, p, n)}, n)) for n, p in APP]
        + [(n, lambda n=n, p=p: py_ok('run_importer_cases.py', {'parse_wip.py': mutate(wip, p, n)}, n)) for n, p in WIPM]
        + [(n, lambda n=n, p=p: py_ok('test_publish_plan.py', {'check_publish_plan.py': mutate(verifier, p, n)}, n)) for n, p in VER])
# MUT_ONLY="G-p4,G-p5" runs only the mutants whose names start with one of those prefixes (to re-run survivors after a suite grows)
i, k = (int(x) for x in os.environ.get('MUT_SHARD', '0/1').split('/')); only = [x for x in os.environ.get('MUT_ONLY', '').split(',') if x]
for j, (n, run) in enumerate(JOBS):
    if j % k == i and (not only or any(n.startswith(x + ' ') for x in only)): add(n, run())
print(json.dumps({'results': res, 'summary': {'baseline_passes': True, 'mutants': len(res) - 1, 'detected': sum(1 for r in res[1:] if r['detected'])}}, indent=1))
