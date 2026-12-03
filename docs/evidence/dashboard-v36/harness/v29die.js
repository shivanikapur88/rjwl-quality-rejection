// Dashboard v29/v30: the die-wise card after Astra's reviews of v27, v28 and v29 (G11-G39 added; G1 and G3 follow the v29 "All dies" row).
// G11 (Astra H1) an EMPTY defect table, and one cut to a single row, are never read as "no defects": "Top defects" reads "Withheld" and the
//     flag names the rows loaded and the rows the import wrote (defect_rows).
// G12 (Astra H1) a die whose defect rows do not add up to its casting defects or CRAM: that die's top defects withheld, the others shown.
// G13 (Astra M3) "All dies": a column with no recorded value reads "Not reported", one with some blanks "N counted · M dies blank".
// G14 (Astra M3) the foot line gives, for each rate, the recorded rejects it leaves out (without production; with a stage not reported).
// G15 (Astra M6) the reference line is drawn in the muted text colour and labelled "Model average x.x%".
// G16 (Fable M-5) at 1366 px the die table fits its card for every model, a partly blank "All dies" row included.
// G17 (Fable M-3) a publication with NO defect table: "Top defects" reads "Withheld" and the flag says the list is missing.
// G18 (Fable M-4) dies without production that report only one stage: Total's left-out rejects count every recorded stage (and never
//     a value left in a stage marked not reported: S1 carries CRAM 7 with cram_reported 0, which no rate or count may use).
// G19 (Fable) the totals disagree on defect_rows (one row says one more): "Top defects" withheld and the flag says the totals disagree.
// G20 (Fable) a defect quantity that is not a whole number (2.5, and -1 in a second table): withheld, the flag says so.
// Second Fable check: figures asserted against this file's own computation (12 wrong-figure changes had passed every suite).
// G21 every model: the label reads "Model average x.x%" with the WEIGHTED Total rate of the dies drawn, and exactly the dies above it are
//     drawn in the "above" colour (RJ.P.rej3), the rest in the neutral one.
// G22 the note's counts: dies with entries, models, Hero and Bajaj models (and "other" for any other customer).
// G23 the heading's month and year come from the tables.
// G24 a defect table for another month (same import id): withheld, the flag names both months.
// G25 a totals table holding two months: not shown, the note says so.
// G26 a defect table that failed to load: every die "Not loaded", and the flag says the list did not load.
// G27 the ◆ cell's tooltip gives the sheet Total and warm-up + defect columns of that die.
// G28 at 360 px the foot line is not clamped: its whole text is visible.
// G29 defect rows under a stage marked not reported: that die's top defects withheld, the flag counts it.
// v30 (Astra, review of v29): the totals table checked against the import's own controls, the defect table's keys, and provenance labels
// G31 a totals row lost (defects left in place): the card is not shown and the note says how many rows the import wrote.
// G32 a totals row duplicated: not shown, the note names the die listed twice.
// G33 a totals figure altered (production of one die): not shown, the note says the figures do not add up to the import's controls.
// G34 an older totals table without the controls: not shown, the note says the controls are missing.
// G35 a defect renamed to another defect of the same die and stage: "Top defects" withheld, the flag names the defect listed twice.
// G36 a defect row for a die not in the totals (counts kept consistent): withheld, the flag names that die.
// G37 a defect quantity changed (row count kept): withheld, the flag says the quantities do not add up.
// G38 provenance: the die card's title carries "Plant workbook", and "Casting total under review" while some die's sheet Total differs
//     (not when none does); each sample study card carries "Sample breakdown"; the tab says it holds plant and sample data.
// G39 at 360 px the die card's explanatory note is not clamped: its whole text is visible.
// v30 (owner, the morning meeting):
// G38 (as changed) the tab reads "Dies, machines & shifts" with no dot; under the title, "Plant workbook" and (while a Total differs)
//     "Casting total under review", then the visible line on the rate basis; each sample study labelled "Sample breakdown".
// G40 the die chart opens on "Rejected wheels" (pressed): one bar per die with a stage reported, its recorded rejects (each reported stage),
//     largest first, "N rejected · P cast" (or "no production recorded"), every bar the neutral colour, no average line.
//     Also on G18's table, where a stage not reported still carries a value (it is never counted).
// G41 "Low volume" on exactly the dies under 2,000 wheels cast (or without production), in both views.
// G42 the die defect Pareto: the default die is the one with the most rejected wheels; its bars are its defects (both stages) by quantity
//     with their share of the die's defect rejects; beside it the model's mix (shares, dies whose detail adds up); choosing another die
//     redraws both; a die whose detail does not add up shows "Withheld" instead.
// G43 the switch from the keyboard: Tab to "Rejection rate", Enter: the rate view, aria-pressed follows.
// v31 (Astra, review of v30):
// G44 production swapped between two dies (all sum controls still agree): not shown, the note says the table does not match the import.
// G45 one defect renamed to an unused name (sums and keys intact): "Top defects" withheld by the content digest; the name never shown.
// G46 a reject moved between the two dies of one model: the model mix reads "Model mix withheld · 0 of 2 dies reconciled"; moved between
//     two dies of a six-die model, its heading says "4 of 6 dies reconciled".
// G47 a die name shared by two models: the Pareto's chosen die is kept per model; a model opened first starts on its largest loss.
// v32 (Astra, review of v31):
// G48 the importer's tables for model names outside ASCII and the BMP (DIE_UNICODE_TABLES): the page verifies both digests, shows the card.
// G49 one defect quantity changed in place in the loaded table (same array, same total): after a redraw "Top defects" is withheld.
// G30 the die table: at 1366 it fits in the harshest blank state (one die each with CRAM not reported, production blank, casting not
//     reported, production 0, and a long model name); at 768 and 1024, where it scrolls, its box is focusable, labelled and shows the cue.
// Earlier header: Dashboard v28: the die-wise card after Astra's review of v27, on SYNTHETIC tables (tools/make_die_workbook.py → tools/parse_die.py).
// Usage: node v28die.js <tables dir (die_rejects.csv, die_defects.csv, index.html, ...)> <work dir> <harness dir> <blob dir>
// G1 every die row of every model equals an independent computation: production, warm-up, casting defects, sheet casting Total (◆ where it
//    differs from warm-up + defect columns), CRAM, and each rate as "x.xx% · rejects/cast" — only when production > 0 and the stage is
//    reported; otherwise "Not reported", "No production" or "Production 0".
// G2 the flag counts the differing sheet Totals and names the column; ◆ only where they differ.
// G3 (Astra H1) "All dies": every count column sums EVERY recorded reject (dies without production included); each rate is the weighted
//    rate over the dies eligible for it, with its rejects and wheels; the foot line names the rejects left out. A model whose dies all
//    lack production shows its rejects and no rate.
// G4 (Astra H2) one eligibility rule: a die with production, CRAM reported and casting NOT reported has no Total %, no bar, and does not
//    enter the chart's average; switching to a model with no eligible die empties the chart AND its accessible label.
// G5 the model picker: by production, with customer.  G6 the chart: one bar per eligible die, value = Total %, high to low, average = the
//    weighted rate of the same dies.  G7 top defects = the three largest quantities of that die.
// G8 no tables / load error named, picker hidden.  G9 phones and tablets (360, 390, 768): no sideways scroll; states visible.
// G10 (Astra H4) a defect table from another import (different import_id) → "Top defects" withheld ("Withheld") with a flag line naming
//    both ids; the totals still shown. A totals table holding two imports → not shown, named. A failed defect table → "Not loaded".
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const { execFileSync } = require('child_process');
const [,, tables, work, harness, blobs] = process.argv;
const parseCsv = (txt) => { const [h, ...ls] = txt.trim().split('\n'); const k = h.split(','); return ls.map((l) => { const v = l.split(','); return Object.fromEntries(k.map((x, i) => [x, v[i] ?? ''])); }); };
const HEAD = {};   // each table's columns, so an empty table still has its header row
const toCsv = (rows, name) => { const k = rows.length ? Object.keys(rows[0]) : HEAD[name]; return [k.join(','), ...rows.map((r) => k.map((x) => r[x]).join(','))].join('\n') + '\n'; };
const rej0 = parseCsv(fs.readFileSync(path.join(tables, 'die_rejects.csv'), 'utf8')), defs0 = parseCsv(fs.readFileSync(path.join(tables, 'die_defects.csv'), 'utf8'));
HEAD['die_rejects.csv'] = Object.keys(rej0[0]); HEAD['die_defects.csv'] = Object.keys(defs0[0]);
// v29: the copy below includes the page's split files (index.html names them).
// v30 (Astra): the totals table carries the import's controls (table_rows, table_production, table_rejects, defect_qty). Fixtures that
// change the tables on purpose get controls recomputed like the importer's, unless raw is set (G31-G37 test a damaged table).
const n0 = (v) => +v || 0;
const REJ_COLS = ['month', 'import_id', 'customer', 'model', 'die', 'production', 'warm_up', 'casting_defects', 'cram', 'casting_reported', 'cram_reported', 'plant_casting_total', 'plant_overall', 'defect_rows', 'table_rows', 'table_production', 'table_rejects', 'defect_qty'];
const DEF_COLS = ['month', 'import_id', 'model', 'die', 'stage', 'defect', 'qty'];
// v32: the byte form shared with tools/parse_die.py and the page (fields and rows length-prefixed, rows sorted by their bytes)
const digest = (rows, cols) => { const lp = (b) => Buffer.concat([Buffer.from(b.length + ':'), b]);
  const rs = rows.map((r) => Buffer.concat(cols.map((k) => lp(Buffer.from(r[k] == null ? '' : String(r[k]), 'utf8'))))).sort(Buffer.compare);
  return require('crypto').createHash('sha256').update(Buffer.concat(rs.map(lp))).digest('hex'); };
const withControls = (rej, defs) => { if (!rej || !rej.length || !('table_rows' in rej[0])) return rej;
  const c = { table_rows: String(rej.length), table_production: String(rej.reduce((s, r) => s + n0(r.production), 0)), table_rejects: String(rej.reduce((s, r) => s + n0(r.warm_up) + n0(r.casting_defects) + n0(r.cram), 0)),
    defect_qty: defs ? String(defs.reduce((s, x) => s + (+x.qty || 0), 0)) : rej[0].defect_qty };
  const out = rej.map((r) => ({ ...r, ...c }));
  // v31 (Astra): and the content digests, computed like tools/parse_die.py (v32: the byte form)
  if ('table_digest' in rej[0]) { const td = digest(out, REJ_COLS), dd = defs ? digest(defs, DEF_COLS) : rej[0].defect_digest; for (const r of out) { r.table_digest = td; r.defect_digest = dd; } }
  return out; };
const build = (tag, rej0_, defs, raw = false) => { const rej = raw ? rej0_ : withControls(rej0_, defs); const dir = path.join(work, tag); fs.mkdirSync(dir, { recursive: true });
  for (const f of fs.readdirSync(tables)) if ((f.endsWith('.csv') && !f.startsWith('die_')) || f === 'index.html' || /\.(js|css)$/.test(f)) fs.copyFileSync(path.join(tables, f), path.join(dir, f));
  for (const [f, rows] of [['die_rejects.csv', rej], ['die_defects.csv', defs]]) { const p = path.join(dir, f); if (rows) fs.writeFileSync(p, toCsv(rows, f)); else fs.rmSync(p, { force: true }); }
  const html = path.join(harness, `v29die_${tag}.html`); execFileSync('python3', ['-I', path.join(harness, 'build.py'), dir, html, blobs]); return 'file://' + html; };
const int = (v) => Math.round(v).toLocaleString('en-US'), pct = (v, d = 2) => (v * 100).toFixed(d) + '%';
const CR = (r) => (+r.warm_up || 0) + (+r.casting_defects || 0), N = { cr: CR, cram: (r) => +r.cram || 0, total: (r) => CR(r) + (+r.cram || 0) };
const REP = { cr: (r) => r.casting_reported === '1', cram: (r) => r.cram_reported === '1', total: (r) => r.casting_reported === '1' && r.cram_reported === '1' };
const elig = (r, k) => +r.production > 0 && REP[k](r);
const rateTxt = (r, k) => (elig(r, k) ? `${pct(N[k](r) / +r.production)} · ${int(N[k](r))}/${int(+r.production)}` : !REP[k](r) ? 'Not reported' : r.production === '' ? 'No production' : 'Production 0');
const diff = (r) => r.casting_reported === '1' && r.plant_casting_total !== '' && +r.plant_casting_total !== CR(r);
const wrate = (rows, k) => { const e = rows.filter((r) => elig(r, k)); if (!e.length) return '—'; const n = e.reduce((s, r) => s + N[k](r), 0), P = e.reduce((s, r) => s + +r.production, 0); return `${pct(n / P)} · ${int(n)}/${int(P)}`; };
(async () => {
  const b = await chromium.launch(); const errs = []; const out = {};
  const open = async (url, w = 1366) => { const p = await b.newPage({ viewport: { width: w, height: 900 } }); p.on('pageerror', (e) => errs.push(e.message)); await p.goto(url); await p.waitForTimeout(400);
    await p.click('.rj-tab[data-tab="machines"]'); await p.waitForTimeout(300);
    // v30: the die chart opens on "Rejected wheels"; the tests written for the rate view switch to it (G40-G43 test the default and the switch)
    if (rateView) { const bt = await p.$('#dieMode button[data-mode="rate"]'); if (bt && await bt.isVisible()) { await bt.click(); await p.waitForTimeout(120); } } return p; };
  let rateView = true;
  const read = (p) => p.evaluate(() => ({ rows: [...document.querySelectorAll('#die-table tbody tr')].map((r) => [...r.cells].map((c) => c.textContent)),
    bars: [...document.querySelectorAll('[data-draw="dieRate"] svg g g')].map((g) => [...g.querySelectorAll('text')].map((t) => t.textContent)),
    ref: [...document.querySelectorAll('[data-draw="dieRate"] svg line')].map((l) => +l.getAttribute('x1')), chartText: document.querySelector('[data-draw="dieRate"]').textContent,
    label: document.querySelector('[data-draw="dieRate"]').getAttribute('aria-label'), opts: [...document.querySelectorAll('#rj-diemodel option')].map((o) => [o.value, o.textContent]),
    flag: document.querySelector('[data-draw="dieFlag"]').textContent, note: document.querySelector('[data-draw="dieNote"]').textContent, foot: document.querySelector('[data-draw="dieFoot"]').textContent }));
  const pick = async (p, m) => { await p.selectOption('#rj-diemodel', m); await p.waitForTimeout(150); return read(p); };
  const checkModel = (v, mine) => { const res = [];
    mine.forEach((r, i) => { const c = v.rows[i]; const want = [r.die, r.production === '' ? 'Not recorded' : int(+r.production), REP.cr(r) ? int(+r.warm_up) : 'Not reported', REP.cr(r) ? int(+r.casting_defects) : 'Not reported',
      r.plant_casting_total === '' ? '—' : int(+r.plant_casting_total) + (diff(r) ? ' ◆' : ''), REP.cram(r) ? int(+r.cram) : 'Not reported', rateTxt(r, 'cr'), rateTxt(r, 'cram'), rateTxt(r, 'total')];
      res.push(JSON.stringify(c.slice(0, 9)) === JSON.stringify(want) || { die: r.die, got: c.slice(0, 9), want }); });
    if (mine.length > 1) { const t = v.rows[mine.length];
      // v29: a partly blank column reads "N counted" with "M dies blank" on a second line (textContent joins them); a sheet Total with no value reads "—"
      const agg = (k, has) => { const rs = mine.filter(has), blank = mine.length - rs.length; if (!rs.length) return 'Not reported'; const v2 = int(rs.reduce((a, r) => a + (+r[k] || 0), 0)); return blank ? `${v2} counted${blank} die${blank > 1 ? 's' : ''} blank` : v2; };
      const pt = agg('plant_casting_total', (r) => r.plant_casting_total !== '');
      const want = ['All dies', agg('production', (r) => r.production !== ''), agg('warm_up', REP.cr), agg('casting_defects', REP.cr), pt === 'Not reported' ? '—' : pt, agg('cram', REP.cram), wrate(mine, 'cr'), wrate(mine, 'cram'), wrate(mine, 'total')];
      res.push(JSON.stringify(t.slice(0, 9)) === JSON.stringify(want) || { die: 'All dies', got: t.slice(0, 9), want }); }
    return res; };
  const sortDies = (rows) => rows.slice().sort((a, b) => +a.die.replace(/\D/g, '') - +b.die.replace(/\D/g, ''));
  // ---- G1, G2, G5, G6, G7 on the generated tables ----
  let p = await open(build('good', rej0, defs0)); const first = await read(p); const models = [...new Set(rej0.map((r) => r.model))];
  const prodOf = (m) => rej0.filter((r) => r.model === m).reduce((s, r) => s + (+r.production || 0), 0);
  out.G5 = first.opts; const g5 = JSON.stringify(first.opts.map((o) => o[0])) === JSON.stringify(models.slice().sort((a, b) => prodOf(b) - prodOf(a) || a.localeCompare(b))) && first.opts.every(([m, t]) => t === `${m} · ${rej0.find((r) => r.model === m).customer}`);
  const g1 = [], g6 = [], g7 = [];
  for (const m of models) { const v = await pick(p, m), mine = sortDies(rej0.filter((r) => r.model === m)); g1.push(...checkModel(v, mine));
    // v30: the rate view's text also carries ▲ (above the model's weighted average) and "Low volume" (under 2,000 wheels cast)
    const el6 = mine.filter((r) => elig(r, 'total')), avg6 = el6.reduce((s, r) => s + N.total(r), 0) / el6.reduce((s, r) => s + +r.production, 0);
    const ok = el6.map((r) => [r.die, `${pct(N.total(r) / +r.production, 1)} · ${int(N.total(r))}/${int(+r.production)}${N.total(r) / +r.production > avg6 ? ' ▲' : ''}${!(+r.production >= 2000) ? ' · Low volume' : ''}`, N.total(r) / +r.production]).sort((a, b) => b[2] - a[2]);
    g6.push(ok.length ? JSON.stringify(v.bars.map((x) => [x[0], x[1]])) === JSON.stringify(ok.map((x) => [x[0], x[1]])) : /No die of this model has production and both stages reported/.test(v.chartText));
    mine.forEach((r, i) => { const top = defs0.filter((x) => x.model === m && x.die === r.die).sort((a, b) => b.qty - a.qty).slice(0, 3).map((x) => `${x.defect} ${int(+x.qty)}`).join(' · ') || '—'; g7.push(v.rows[i][9] === top); }); }
  const nDiff = rej0.filter(diff).length;
  out.G1 = g1.filter((x) => x !== true); out.G2 = first.flag;
  const g2 = nDiff > 0 && first.flag.includes(`on ${nDiff} of ${rej0.filter((r) => r.casting_reported === '1').length} dies`) && /Sheet casting Total/.test(first.flag);
  await p.close();
  // ---- G3 (H1), G4 (H2): crafted models ----
  const id = rej0[0].import_id, month = rej0[0].month, base = { month, import_id: id, defect_rows: rej0[0].defect_rows, customer: 'Bajaj', warm_up: '0', casting_defects: '0', cram: '0', casting_reported: '1', cram_reported: '1', plant_casting_total: '', plant_overall: '' };
  const crafted = [...rej0,
    { ...base, model: 'ZETA NOPROD', die: 'S1', production: '', warm_up: '4', casting_defects: '6', cram: '5' }, { ...base, model: 'ZETA NOPROD', die: 'S2', production: '0', warm_up: '1', casting_defects: '2', cram: '3' },
    { ...base, model: 'ETA BLANKCAST', die: 'S1', production: '100', casting_reported: '0', warm_up: '', casting_defects: '', cram: '3' }, { ...base, model: 'ETA BLANKCAST', die: 'S2', production: '200', warm_up: '2', casting_defects: '4', cram: '6' },
    { ...base, model: 'THETA EMPTY', die: 'S1', production: '50', casting_reported: '0', warm_up: '', casting_defects: '', cram: '1' }];
  p = await open(build('crafted', crafted, defs0));
  const zeta = await pick(p, 'ZETA NOPROD'), eta = await pick(p, 'ETA BLANKCAST'); const before = await pick(p, 'ALPHA FR'); const theta = await pick(p, 'THETA EMPTY'); await p.close();
  out.G3 = { rows: zeta.rows, foot: zeta.foot }; out.G4 = { rows: eta.rows, bars: eta.bars, theta: { chart: theta.chartText, label: theta.label }, alphaLabel: before.label };
  const g3 = checkModel(zeta, sortDies(crafted.filter((r) => r.model === 'ZETA NOPROD'))).every((x) => x === true) && zeta.rows[2][2] === '5' && zeta.rows[2][5] === '8' && zeta.rows[2][8] === '—'
    && /Total leaves out 21 on 2 dies without production/.test(zeta.foot) && /CR leaves out 13 on 2 dies without production/.test(zeta.foot) && zeta.rows[1][8] === 'Production 0' && zeta.rows[0][8] === 'No production';
  const g14 = /Total leaves out 3 on 1 die with a stage not reported/.test(eta.foot);
  const g4parts = { rows: checkModel(eta, sortDies(crafted.filter((r) => r.model === 'ETA BLANKCAST'))), s1: eta.rows[0][8] === 'Not reported', bars: eta.bars.length === 1 && eta.bars[0][0] === 'S2',
    chart: /No die of this model has production and both stages reported/.test(theta.chartText), label: !/%/.test(theta.label) && /No die of this model/.test(theta.label) };
  out.G4.parts = g4parts; const g4 = g4parts.rows.every((x) => x === true) && g4parts.s1 && g4parts.bars && g4parts.chart && g4parts.label;
  // ---- G8, G10 ----
  p = await open(build('none', null, null)); out.G8 = { none: await p.evaluate(() => [document.querySelector('[data-draw="dieNote"]').textContent, document.querySelector('#rj-diemodel').closest('.rj-controls').offsetHeight]) }; await p.close();
  p = await open(build('good', rej0, defs0)); out.G8.error = await p.evaluate(() => { const o = dash.data; dash.data = (i) => (i === 'die_rejects' ? { status: 'error', data: [] } : o(i)); dash.draw('dieNote'); dash.draw('diePick'); return [document.querySelector('[data-draw="dieNote"]').textContent, document.querySelector('#rj-diemodel').closest('.rj-controls').offsetHeight]; }); await p.close();
  p = await open(build('good', rej0, defs0)); const notLoaded = await p.evaluate(() => { const o = dash.data; dash.data = (i) => (i === 'die_defects' ? { status: 'error', data: [] } : o(i)); dash.draw('dieRows'); return [...document.querySelectorAll('#die-table tbody tr')].map((r) => r.cells[9].textContent); }); await p.close();
  const other = defs0.map((x) => ({ ...x, import_id: 'OTHER-IMPORT' }));
  p = await open(build('otherdefs', rej0, other)); const od = await read(p); await p.close();
  const mixed = rej0.map((r, i) => (i === 0 ? { ...r, import_id: 'SECOND-IMPORT' } : r));
  p = await open(build('mixed', mixed, defs0)); const mx = await read(p); await p.close();
  out.G10 = { notLoaded, otherTop: od.rows.map((r) => r[9]), otherFlag: od.flag, mixedNote: mx.note, mixedRows: mx.rows.length };
  const g8 = out.G8.none[0] === 'No die-wise summary published.' && out.G8.none[1] === 0 && out.G8.error[0] === 'The die-wise summary could not be loaded.' && out.G8.error[1] === 0;
  const g10 = notLoaded.slice(0, -1).every((x) => x === 'Not loaded') && od.rows.slice(0, -1).every((r) => r[9] === 'Withheld') && od.flag.includes('OTHER-IMPORT') && od.flag.includes(id)
    && /more than one import or month/.test(mx.note) && mx.rows.length === 0;
  // ---- G11, G12 (H1): empty, cut-short and non-adding defect tables ----
  p = await open(build('nodefs', rej0, [])); const nd = await read(p); await p.close();
  p = await open(build('onedef', rej0, defs0.slice(0, 1))); const od1 = await read(p); await p.close();
  const victim = rej0.find((r) => r.cram_reported === '1' && defs0.some((x) => x.model === r.model && x.die === r.die && x.stage === 'CRAM'));
  const dropOne = defs0.filter((x, i) => i !== defs0.findIndex((y) => y.model === victim.model && y.die === victim.die && y.stage === 'CRAM'));
  const rejFix = rej0.map((r) => ({ ...r, defect_rows: String(dropOne.length) }));
  p = await open(build('offdie', rejFix, dropOne)); await pick(p, victim.model); const off = await read(p); await p.close();
  const vi = sortDies(rejFix.filter((r) => r.model === victim.model)).findIndex((r) => r.die === victim.die);
  out.G11 = { empty: [nd.rows.map((r) => r[9]), nd.flag], one: [od1.rows.map((r) => r[9]), od1.flag] }; out.G12 = { rows: off.rows.map((r) => r[9]), flag: off.flag, victim: victim.die };
  const g11 = nd.rows.slice(0, -1).every((r) => r[9] === 'Withheld') && /has 0 rows but the import wrote \d+/.test(nd.flag) && od1.rows.slice(0, -1).every((r) => r[9] === 'Withheld') && /has 1 row but the import wrote/.test(od1.flag);
  const g12 = off.rows[vi][9] === 'Withheld' && off.rows.filter((r, i) => i !== vi && r[0] !== 'All dies').some((r) => r[9] !== 'Withheld') && /On 1 die the defect detail does not add up/.test(off.flag);
  // ---- G13 (M3): all-blank and partly blank aggregate columns ----
  const blanks = [...rej0, { ...base, model: 'IOTA BLANK', die: 'S1', production: '', cram_reported: '0', cram: '', warm_up: '1', casting_defects: '1' }, { ...base, model: 'IOTA BLANK', die: 'S2', production: '', cram_reported: '0', cram: '', warm_up: '2', casting_defects: '2' },
    { ...base, model: 'KAPPA PART', die: 'S1', production: '500', warm_up: '1', casting_defects: '1', cram: '2' }, { ...base, model: 'KAPPA PART', die: 'S2', production: '', warm_up: '1', casting_defects: '1', cram: '2' }];
  p = await open(build('blanks', blanks, defs0)); const io = await pick(p, 'IOTA BLANK'), ka = await pick(p, 'KAPPA PART'); await p.close();
  out.G13 = { iota: io.rows[2], kappa: ka.rows[2] };
  const g13 = io.rows[2][1] === 'Not reported' && io.rows[2][5] === 'Not reported' && io.rows[2][2] === '3' && ka.rows[2][1] === '500 counted1 die blank' && ka.rows[2][5] === '4';
  // ---- G16: the table fits at 1366 for every model (with the partly blank KAPPA PART) ----
  p = await open(build('blanks', blanks, defs0)); const fit = [];
  for (const m of [...new Set(blanks.map((r) => r.model))]) { await pick(p, m); fit.push(await p.evaluate((m) => { const w = document.querySelector('#diewise .rj-tablewrap'), t = w.querySelector('table'); return { m, table: t.scrollWidth, wrap: w.clientWidth }; }, m)); }
  await p.close(); out.G16 = fit.filter((x) => x.table > x.wrap); const g16 = fit.length > 3 && !out.G16.length;
  // ---- G17: no defect table at all ----
  p = await open(build('nodefsfile', rej0, null)); const nf = await read(p); await p.close();
  out.G17 = { cells: nf.rows.map((r) => r[9]), flag: nf.flag }; const g17 = nf.rows.slice(0, -1).every((r) => r[9] === 'Withheld') && /missing from this publication/.test(nf.flag);
  // ---- G18: one-stage dies without production in Total's left-out count ----
  const edge = [...rej0, { ...base, model: 'EDGE ONE', die: 'S1', production: '', warm_up: '2', casting_defects: '4', cram: '7', cram_reported: '0' }, { ...base, model: 'EDGE ONE', die: 'S2', production: '', warm_up: '', casting_defects: '', casting_reported: '0', cram: '5' },
    { ...base, model: 'EDGE ONE', die: 'S3', production: '', warm_up: '1', casting_defects: '2', cram: '3' }, { ...base, model: 'EDGE ONE', die: 'S4', production: '400', warm_up: '1', casting_defects: '1', cram: '1' }];
  p = await open(build('edge', edge, defs0)); const ed = await pick(p, 'EDGE ONE'); await p.close(); out.G18 = ed.foot;
  const g18 = /Total leaves out 17 on 3 dies without production/.test(ed.foot) && /CR leaves out 9 on 2 dies without production/.test(ed.foot) && /CRAM leaves out 8 on 2 dies without production/.test(ed.foot);
  // ---- G19: totals that disagree on defect_rows; G20: a quantity that is not a whole number ----
  p = await open(build('rowsdisagree', rej0.map((r, i) => (i === 1 ? { ...r, defect_rows: String(+r.defect_rows + 1) } : r)), defs0)); const rd = await read(p); await p.close();
  const g19 = rd.rows.slice(0, -1).every((r) => r[9] === 'Withheld') && /The totals disagree on how many defect rows/.test(rd.flag);
  const qf = []; for (const [tag, q] of [['halfqty', '2.5'], ['negqty', '-1']]) { p = await open(build(tag, rej0, defs0.map((x, i) => (i === 0 ? { ...x, qty: q } : x)))); qf.push(await read(p)); await p.close(); }
  const g20 = qf.every((x) => x.rows.slice(0, -1).every((r) => r[9] === 'Withheld') && /not a whole number of wheels/.test(x.flag));
  out.G19 = rd.flag; out.G20 = qf.map((x) => x.flag);
  // ---- G21: weighted model average, its label, and the bar colours ----
  const g21 = []; out.G21 = [];
  { p = await open(build('good21', rej0, defs0));
    for (const m of [...new Set(rej0.map((r) => r.model))]) { await pick(p, m); const e = rej0.filter((r) => r.model === m && elig(r, 'total'));
      if (!e.length) continue; const n = e.reduce((s, r) => s + N.total(r), 0), P = e.reduce((s, r) => s + +r.production, 0), avg = n / P;
      const got = await p.evaluate(() => { const el = document.querySelector('[data-draw="dieRate"]'), probe = document.createElement('span'); probe.style.color = RJ.P.rej3; el.append(probe);
        const above = getComputedStyle(probe).color; probe.style.color = RJ.P.neutral; const neutral = getComputedStyle(probe).color; probe.remove();
        const bars = [...el.querySelectorAll('svg g g')].map((g) => { const r = g.querySelector('rect'); return r && [g.querySelector('.rj-label').textContent, getComputedStyle(r).fill]; }).filter(Boolean);
        return { label: (el.querySelector('.rj-ref') || {}).textContent, bars, above, neutral }; });
      const wantAbove = new Set(e.filter((r) => N.total(r) / +r.production > avg).map((r) => r.die));
      // v30 (owner): red is kept for a missed approved target: every bar is the neutral colour and "▲" in its text marks a die above the average
      const tx = await p.evaluate(() => [...document.querySelectorAll('[data-draw="dieRate"] svg g g')].map((g) => [(g.querySelector('.rj-label') || {}).textContent, [...g.querySelectorAll('text')].map((x) => x.textContent).join(' ')]));
      const ok = got.label === `Model average ${pct(avg, 1)}` && got.bars.length === e.length && got.bars.every(([d, f]) => f === got.neutral)
        && tx.filter(([d]) => d).every(([d, s]) => /▲/.test(s) === wantAbove.has(d));
      g21.push(ok); if (!ok) out.G21.push({ m, want: pct(avg, 1), got }); }
    await p.close(); }
  // ---- G22, G23: the note's counts and the month heading ----
  // uneven customers (the synthetic tables have 2 Hero and 2 Bajaj models, so swapped counts would read the same): the first Bajaj model
  // is given a third customer, giving 2 Hero, 1 Bajaj and 1 other
  const mB = rej0.find((r) => r.customer === 'Bajaj').model, rej22 = rej0.map((r) => (r.model === mB ? { ...r, customer: 'TVS' } : r));
  p = await open(build('good22', rej22, defs0)); const nt = await p.evaluate(() => ({ note: document.querySelector('[data-draw="dieNote"]').textContent, month: document.querySelector('[data-draw="dieMonth"]').textContent })); await p.close();
  const cust = {}; for (const r of rej22) cust[r.model] = r.customer; const cs = Object.values(cust), hero = cs.filter((c) => c === 'Hero').length, baj = cs.filter((c) => c === 'Bajaj').length, oth = cs.length - hero - baj;
  const MN = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
  out.G22 = nt; const g22 = hero !== baj && oth > 0 && nt.note.startsWith(`Plant summary: ${rej0.length} dies with entries, ${cs.length} models (${hero} Hero, ${baj} Bajaj${oth ? `, ${oth} other` : ''}).`);
  const g23 = nt.month === `${MN[+rej0[0].month.slice(5, 7) - 1]} ${rej0[0].month.slice(0, 4)}`;
  // ---- G24: a defect table for another month; G25: totals holding two months ----
  const om = rej0[0].month.slice(0, 5) + String(((+rej0[0].month.slice(5, 7)) % 12) + 1).padStart(2, '0');
  p = await open(build('defmonth', rej0, defs0.map((x) => ({ ...x, month: om })))); const dm = await read(p); await p.close();
  const g24 = dm.rows.slice(0, -1).every((r) => r[9] === 'Withheld') && dm.flag.includes(`holds rows for ${MN[+om.slice(5, 7) - 1]}`) && dm.flag.includes(`are for ${MN[+rej0[0].month.slice(5, 7) - 1]}`);
  p = await open(build('twomonths', rej0.map((r, i) => (i === 0 ? { ...r, month: om } : r)), defs0)); const tm = await read(p); await p.close();
  const g25 = /holds more than one import or month, so it is not shown/.test(tm.note) && tm.rows.length === 0; out.G24 = dm.flag; out.G25 = tm.note;
  // ---- G26: a defect table that failed to load ----
  { const u = build('deferror', rej0, defs0); const dir = path.join(work, 'deferror'); fs.writeFileSync(path.join(dir, 'die_defects.error'), ''); execFileSync('python3', ['-I', path.join(harness, 'build.py'), dir, path.join(harness, 'v29die_deferror.html'), blobs]);
    p = await open(u); const de = await read(p); await p.close(); fs.rmSync(path.join(dir, 'die_defects.error'));
    out.G26 = de.flag; var g26 = de.rows.slice(0, -1).every((r) => r[9] === 'Not loaded') && /The defect list did not load/.test(de.flag); }
  // ---- G27: the ◆ tooltip; G28: the foot line at 360 ----
  { const dm2 = rej0.find(diff); p = await open(build('good27', rej0, defs0)); await pick(p, dm2.model);
    const tt = await p.evaluate((die) => { const tr = [...document.querySelectorAll('#die-table tbody tr')].find((x) => x.cells[0].textContent === die); return tr ? tr.cells[4].title || tr.cells[4].getAttribute('title') : null; }, dm2.die); await p.close();
    out.G27 = tt; var g27 = tt === `sheet Total ${int(+dm2.plant_casting_total)}; warm-up + defect columns ${int(CR(dm2))}`; }
  { p = await open(build('good28', rej0, defs0), 360); const ft = await p.evaluate(() => { const f = document.querySelector('[data-draw="dieFoot"]'); const cs = getComputedStyle(f);
      return { clamp: cs.webkitLineClamp || cs.getPropertyValue('-webkit-line-clamp'), display: cs.display, fits: f.scrollHeight <= f.clientHeight + 1, len: f.textContent.length }; }); await p.close();
    out.G28 = ft; var g28 = ft.len > 40 && (ft.clamp === 'none' || ft.clamp === '') && ft.display !== '-webkit-box' && ft.fits; }
  // ---- G29: defect rows under a stage marked not reported ----
  { const v = rej0.find((r) => r.cram_reported === '1' && r.casting_reported === '1' && defs0.some((x) => x.model === r.model && x.die === r.die && x.stage === 'CRAM'));
    const rj = rej0.map((r) => (r === v ? { ...r, cram: '', cram_reported: '0' } : r));
    p = await open(build('ghost', rj, defs0)); await pick(p, v.model); const gh = await read(p); await p.close();
    const vi2 = sortDies(rj.filter((r) => r.model === v.model)).findIndex((r) => r.die === v.die);
    out.G29 = { cell: gh.rows[vi2][9], flag: gh.flag }; var g29 = gh.rows[vi2][9] === 'Withheld' && /On 1 die the defect detail does not add up/.test(gh.flag); }
  // ---- G30: the die table at 1366 in the harshest blank state, and its scroll box at 768 and 1024 ----
  { const m0 = rej0[0].model, LONG = 'ALPHA FRONT WHEEL SPECIAL 18'; let k = 0;
    const harsh = rej0.map((r) => { if (r.model !== m0) return r; const x = { ...r, model: LONG }; const j = k++;
      if (j === 0) Object.assign(x, { cram: '', cram_reported: '0' }); if (j === 1) x.production = ''; if (j === 2) Object.assign(x, { warm_up: '', casting_defects: '', casting_reported: '0', plant_casting_total: '' }); if (j === 3) x.production = '0'; return x; });
    const hd = defs0.map((x) => (x.model === m0 ? { ...x, model: LONG } : x)).filter((x) => { const r = harsh.find((y) => y.model === x.model && y.die === x.die); return !r || (x.stage === 'CRAM' ? r.cram_reported === '1' : r.casting_reported === '1'); });
    const hrj = harsh.map((r) => ({ ...r, defect_rows: String(hd.length) })); const fitAt = async (w) => { const q = await open(build('harsh', hrj, hd), w); await q.selectOption('#rj-diemodel', LONG); await q.waitForTimeout(200);
      const r = await q.evaluate(() => { const w = document.querySelector('#diewise .rj-tablewrap'), t = w.querySelector('table'), cs = getComputedStyle(w);
        return { table: t.scrollWidth, wrap: w.clientWidth, tab: w.getAttribute('tabindex'), role: w.getAttribute('role'), label: w.getAttribute('aria-label') || '', cue: /gradient/.test(cs.backgroundImage), overflow: cs.overflowX }; }); await q.close(); return r; };
    const r1366 = await fitAt(1366), r1024 = await fitAt(1024), r768 = await fitAt(768); out.G30 = { r1366, r1024, r768 };
    var g30 = r1366.table <= r1366.wrap && [r1024, r768].every((r) => r.table <= r.wrap || (r.tab === '0' && r.role === 'region' && /scroll/.test(r.label) && r.cue && r.overflow === 'auto')); }
  // ---- G31-G34: the totals table against the import's controls ----
  { const lostRow = rej0.slice(1), dupRow = [...rej0, rej0[0]], altered = rej0.map((r, i) => (i === 0 ? { ...r, production: String(+r.production + 100) } : r));
    const noCtl = rej0.map((r) => { const x = { ...r }; for (const k of ['table_rows', 'table_production', 'table_rejects', 'defect_qty']) delete x[k]; return x; });
    const st = {}; for (const [k, rows] of [['lost', lostRow], ['dup', dupRow], ['altered', altered], ['noctl', noCtl]]) {
      p = await open(build('integrity_' + k, rows, defs0, true)); st[k] = await read(p); await p.close(); }
    out.G31 = st.lost.note; out.G32 = st.dup.note; out.G33 = st.altered.note; out.G34 = st.noctl.note;
    const hidden = (x) => x.rows.length === 0 && x.opts.length === 0 || x.rows.length === 0;
    var g31 = hidden(st.lost) && st.lost.note.includes(`has ${rej0.length - 1} rows but the import wrote ${rej0.length}`);
    var g32 = hidden(st.dup) && st.dup.note.includes(`lists ${rej0[0].model} ${rej0[0].die} 2 times`);
    var g33 = hidden(st.altered) && /wheels cast or rejects do not add up to the import's controls/.test(st.altered.note);
    var g34 = hidden(st.noctl) && /does not carry the import's controls/.test(st.noctl.note); }
  // ---- G35-G37: the defect table's keys and total ----
  { const i0 = defs0.findIndex((x, i) => defs0.some((y, j) => j !== i && y.model === x.model && y.die === x.die && y.stage === x.stage)), x0 = defs0[i0];
    const other = defs0.find((y) => y !== x0 && y.model === x0.model && y.die === x0.die && y.stage === x0.stage);
    const renamed = defs0.map((x, i) => (i === i0 ? { ...x, defect: other.defect } : x));
    const orphan = [...defs0.slice(1), { ...defs0[0], model: 'NOT A MODEL', die: 'S99' }];
    const qtyChanged = defs0.map((x, i) => (i === 0 ? { ...x, qty: String(+x.qty + 1) } : x));
    const rd = {}; for (const [k, ds] of [['renamed', renamed], ['orphan', orphan], ['qty', qtyChanged]]) { p = await open(build('defkeys_' + k, rej0, ds, true)); rd[k] = await read(p); await p.close(); }
    out.G35 = rd.renamed.flag; out.G36 = rd.orphan.flag; out.G37 = rd.qty.flag;
    const allW = (x) => x.rows.slice(0, -1).every((r) => r[9] === 'Withheld');
    var g35 = allW(rd.renamed) && rd.renamed.flag.includes(`holds ${x0.model} ${x0.die} ${x0.stage} ${other.defect} 2 times`);
    var g36 = allW(rd.orphan) && rd.orphan.flag.includes('NOT A MODEL S99, which is not in these totals');
    var g37 = allW(rd.qty) && /quantities do not add up to the import's total/.test(rd.qty.flag); }
  // ---- G38: provenance labels; G39: the die note at 360 ----
  { const rdP = async (rej) => { const q = await open(build('prov' + rej.length, rej, defs0)); const v = await q.evaluate(() => ({
      title: document.querySelector('#diewise .rj-provline').textContent, dieline: (document.querySelector('#diewise .rj-dieline') || {}).textContent || '', tabText: document.getElementById('tab-machines').textContent, studies: ['by-die', 'by-shift', 'cells'].map((id) => (document.querySelector(`#${id} h3 .rj-prov.sample`) || {}).textContent || ''),
      tabTitle: document.getElementById('tab-machines').getAttribute('title'), tabVh: document.querySelector('#tab-machines .rj-vh').textContent, dot: !!document.querySelector('#tab-machines .rj-dot') })); await q.close(); return v; };
    const withDiff = await rdP(rej0), noDiff = await rdP(rej0.map((r) => ({ ...r, plant_casting_total: r.casting_reported === '1' ? String(CR(r)) : r.plant_casting_total })));
    out.G38 = { withDiff, noDiff };
    var g38 = rej0.some(diff) && /^Plant workbook Casting total under review$/.test(withDiff.title.trim()) && /^Plant workbook$/.test(noDiff.title.trim())
      && withDiff.dieline === 'Rates use wheels cast on each die. Casting rejection includes warm-up.' && withDiff.studies.every((s) => s === 'Sample breakdown')
      && /^Dies, machines & shifts/.test(withDiff.tabText) && !withDiff.dot && /die-wise workbook, and sample machine and shift studies/.test(withDiff.tabTitle) && /die-wise workbook and sample studies/.test(withDiff.tabVh); }
  { p = await open(build('note39', rej0, defs0), 360); const nt39 = await p.evaluate(() => { const f = document.querySelector('[data-draw="dieNote"]'), cs = getComputedStyle(f);
      return { clamp: cs.webkitLineClamp || cs.getPropertyValue('-webkit-line-clamp'), display: cs.display, fits: f.scrollHeight <= f.clientHeight + 1, len: f.textContent.length }; }); await p.close();
    out.G39 = nt39; var g39 = nt39.len > 80 && (nt39.clamp === 'none' || nt39.clamp === '') && nt39.display !== '-webkit-box' && nt39.fits; }
  // ---- G40, G41: the "Rejected wheels" default and the low-volume label ----
  const rec = (r) => (REP.cr(r) ? CR(r) : 0) + (REP.cram(r) ? +r.cram || 0 : 0), lowv = (r) => !(+r.production >= 2000);
  const barsOf = (q) => q.evaluate(() => { const el = document.querySelector('[data-draw="dieRate"]'), probe = document.createElement('span'); probe.style.color = RJ.P.neutral; el.append(probe); const neutral = getComputedStyle(probe).color; probe.style.color = 'var(--rj-dept-cr)'; const cr = getComputedStyle(probe).color; probe.style.color = 'var(--rj-dept-cram)'; const cram = getComputedStyle(probe).color; probe.remove();
    return { neutral, cr, cram, ref: !!el.querySelector('.rj-refline'), key: (el.querySelector('.rj-diekey') || {}).textContent || '',
      parts: [...el.querySelectorAll('svg g g')].filter((g) => g.querySelector('.rj-hbpart')).map((g) => [g.querySelector('.rj-label').textContent, [...g.querySelectorAll('.rj-hbpart')].map((x) => [+(+x.getAttribute('width')).toFixed(1), getComputedStyle(x).fill])]), pressed: [...document.querySelectorAll('#dieMode button')].map((b) => [b.dataset.mode, b.getAttribute('aria-pressed')]),
      bars: [...el.querySelectorAll('svg g g')].map((g) => { const r = g.querySelector('rect'); return r && [g.querySelector('.rj-label').textContent, [...g.querySelectorAll('text')].slice(1).map((x) => x.textContent).join(' '), getComputedStyle(r).fill]; }).filter(Boolean) }; });
  const wantBars = (rows, m) => rows.filter((r) => r.model === m && (REP.cr(r) || REP.cram(r))).sort((a, b) => rec(b) - rec(a) || +a.die.replace(/\D/g, '') - +b.die.replace(/\D/g, ''))
    // v34 (design, owner): the count with its share of the die's wheels cast in brackets
    .map((r) => [r.die, `${int(rec(r))}${+r.production > 0 ? ` (${(rec(r) / +r.production * 100).toFixed(1)}%)` : ''} · ${+r.production > 0 ? int(+r.production) + ' cast' : r.production === '' ? 'no production recorded' : '0 cast'}${lowv(r) ? ' · Low volume' : ''}`]);
  { rateView = false; const g40 = [], g41 = []; out.G40 = []; p = await open(build('count40', rej0, defs0));
    for (const m of [...new Set(rej0.map((r) => r.model))]) { await pick(p, m); const v = await barsOf(p);
      const want = wantBars(rej0, m);
      // v34: each bar split into casting (CR's colour) then CRAM (CRAM's colour), the parts' lengths in the ratio of the die's casting and CRAM
      // rejects (a part not reported is 0); the key names both
      const partsOk = v.parts.length === v.bars.length && v.parts.every(([d, ps]) => { const r = rej0.find((x) => x.model === m && x.die === d), c = REP.cr(r) ? CR(r) : 0, k = REP.cram(r) ? +r.cram || 0 : 0;
        const want2 = [c, k].map((q, i) => [q, [v.cr, v.cram][i]]).filter(([q]) => q > 0); if (ps.length !== want2.length || ps.some((x, i) => x[1] !== want2[i][1])) return false;
        return want2.length < 2 || Math.abs((ps[0][0] + 1) / (ps[0][0] + ps[1][0] + 1) - c / (c + k)) < 0.03; });
      const ok = JSON.stringify(v.bars.map((x) => [x[0], x[1]])) === JSON.stringify(want) && partsOk && v.key === 'Casting (warm-up included)CRAM' && !v.ref && JSON.stringify(v.pressed) === '[["count","true"],["rate","false"]]';
      g40.push(ok); if (!ok) out.G40.push({ m, got: v, want });
      await p.click('#dieMode button[data-mode="rate"]'); await p.waitForTimeout(120); const vr = await barsOf(p);
      g41.push(vr.bars.every(([d, s]) => /Low volume/.test(s) === lowv(rej0.find((r) => r.model === m && r.die === d))) && v.bars.length > 0);
      await p.click('#dieMode button[data-mode="count"]'); await p.waitForTimeout(120); }
    await p.close();
    // v30 (mutation G-ay): G18's table, where a stage NOT reported still carries a value (EDGE ONE S1: CRAM 7 with cram_reported 0) and
    // S2 reports no casting: the count uses reported stages only, so S1 reads "6" (warm-up 2 + defects 4), never 13, and its bar has no CRAM part
    { const pe = await open(build('count40e', edge, defs0)); await pick(pe, 'EDGE ONE'); const ve = await barsOf(pe); await pe.close();
      const want = wantBars(edge, 'EDGE ONE'); const ok = JSON.stringify(ve.bars.map((x) => [x[0], x[1]])) === JSON.stringify(want) && want.some(([d, s]) => d === 'S1' && /^6 · /.test(s))
        && ve.parts.some(([d, ps]) => d === 'S1' && ps.length === 1 && ps[0][1] === ve.cr);   // v34: S1's bar is casting only (its CRAM is not reported)
      g40.push(ok); if (!ok) out.G40.push({ m: 'EDGE ONE', got: ve, want }); }
    rateView = true;
    var g40ok = g40.length > 2 && g40.every(Boolean), g41ok = g41.every(Boolean) && rej0.some(lowv) && rej0.some((r) => !lowv(r)); }
  // ---- G42: the die defect Pareto and the model's mix ----
  { rateView = false; p = await open(build('pareto42', rej0, defs0)); const m = rej0[0].model, dies = rej0.filter((r) => r.model === m && (REP.cr(r) || REP.cram(r)));
    const top = dies.slice().sort((a, b) => rec(b) - rec(a) || +a.die.replace(/\D/g, '') - +b.die.replace(/\D/g, ''))[0];
    const par = (die) => { const by = {}; for (const x of defs0.filter((x) => x.model === m && x.die === die)) { const k = x.defect + (x.stage === 'CRAM' ? ' (CRAM)' : ''); by[k] = (by[k] || 0) + +x.qty; }
      const tot = Object.values(by).reduce((s, v) => s + v, 0); return Object.entries(by).sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0])).slice(0, 10).map(([k, q]) => [k, `${int(q)} · ${Math.round(q / tot * 100)}%`]); };
    const mix = () => { const by = {}; for (const x of defs0.filter((x) => x.model === m)) { const k = x.defect + (x.stage === 'CRAM' ? ' (CRAM)' : ''); by[k] = (by[k] || 0) + +x.qty; }
      const tot = Object.values(by).reduce((s, v) => s + v, 0); return Object.entries(by).sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0])).slice(0, 10).map(([k, q]) => [k, `${Math.round(q / tot * 100)}%`]); };
    const rd42 = () => p.evaluate(() => { const rows = (sel) => [...document.querySelectorAll(`[data-draw="${sel}"] svg g g`)].map((g) => g.querySelector('rect') && [g.querySelector('.rj-label').textContent, [...g.querySelectorAll('text')].slice(1).map((x) => x.textContent).join(' ')]).filter(Boolean);
      return { sel: document.getElementById('rj-diedef').value, head: document.querySelector('[data-draw="dieParetoHead"]').textContent, die: rows('diePareto'), mix: rows('dieMix'), msg: (document.querySelector('[data-draw="diePareto"] p') || {}).textContent || '' }; });
    const a = await rd42(); const other = dies.find((r) => r.die !== top.die); await p.selectOption('#rj-diedef', other.die); await p.waitForTimeout(150); const b2 = await rd42(); await p.close();
    // a die whose detail does not add up: its Pareto is withheld
    const victim = defs0.find((x) => x.model === m && x.die === top.die); const offDefs = defs0.map((x) => (x === victim ? { ...x, qty: String(+x.qty + 1) } : x));
    p = await open(build('pareto42off', rej0.map((r) => ({ ...r })), offDefs)); const c = await rd42(); await p.close(); rateView = true;
    out.G42 = { a, b: b2, c, wantTop: top.die };
    var g42 = a.sel === top.die && JSON.stringify(a.die) === JSON.stringify(par(top.die)) && JSON.stringify(a.mix) === JSON.stringify(mix()) && a.head.startsWith(`${top.die} · its defects`)
      && (+top.warm_up ? a.head.includes(`its ${int(+top.warm_up)} warm-up rejects are not a defect`) : true)
      && b2.sel === other.die && JSON.stringify(b2.die) === JSON.stringify(par(other.die)) && (c.msg.includes('Withheld') || /withheld/.test(c.msg)); }
  // ---- G43: the switch from the keyboard ----
  { rateView = false; p = await open(build('kbd43', rej0, defs0)); await p.focus('#dieMode button[data-mode="rate"]'); await p.keyboard.press('Enter'); await p.waitForTimeout(150);
    const k = await barsOf(p); await p.close(); rateView = true; out.G43 = k.pressed;
    var g43 = JSON.stringify(k.pressed) === '[["count","false"],["rate","true"]]' && k.ref && k.bars.every(([, s]) => /%/.test(s)); }
  // ---- v31 (Astra, review of v30) ----
  const dieParts = (q) => q.evaluate(() => ({ sel: document.querySelector('#rj-diedef').value, head: document.querySelector('[data-draw="dieParetoHead"]').textContent,
    pareto: document.querySelector('[data-draw="diePareto"]').textContent, mixHead: document.querySelector('[data-draw="dieMixHead"]').textContent, mix: document.querySelector('[data-draw="dieMix"]').textContent }));
  // G44 (H2) production swapped between two dies (ALPHA FR S1 and HF FRONT S25): every sum control still agrees, the content digest does not
  { const sw = rej0.map((r) => ({ ...r })), a = sw.find((r) => r.model === 'ALPHA FR' && r.die === 'S1'), c = sw.find((r) => r.model === 'HF FRONT' && r.die === 'S25');
    [a.production, c.production] = [c.production, a.production];
    p = await open(build('swap44', sw, defs0, true)); const v = await read(p); await p.close(); out.G44 = v.note;
    const sumsAgree = sw.reduce((s, r) => s + n0(r.production), 0) === +sw[0].table_production && sw.length === +sw[0].table_rows;
    var g44 = sumsAgree && /does not match what the import wrote/.test(v.note) && v.rows.length === 0 && !v.bars.some((x) => x.length); }
  // G45 (H2) one Crack detail renamed to a name no row used: no repeated key, no orphan, the quantities still add up; the digest withholds
  { const dr = defs0.map((x) => ({ ...x })), k = dr.find((x) => x.defect === 'Crack'); k.defect = 'Crack (renamed)';
    p = await open(build('ren45', rej0, dr, true)); await pick(p, k.model); const v = await read(p); const pa = await dieParts(p); await p.close(); out.G45 = { flag: v.flag, pareto: pa.pareto };
    var g45 = /defect list does not match what the import wrote/.test(v.flag) && /withheld/i.test(pa.pareto) && !/Crack \(renamed\)/.test(pa.pareto + JSON.stringify(v.rows)); }
  // G46 (M3) one detail reject moved between the two HF FRONT dies (file total unchanged): both dies fail their own checks, so the model mix
  // reads "withheld · 0 of 2", never "no defects"; moved between two ALPHA FR dies, the mix says it covers 4 of 6 dies
  { const mv = (m, d1, d2) => { const dr = defs0.map((x) => ({ ...x })), f = dr.find((x) => x.model === m && x.die === d1 && x.stage === 'Casting'), g = dr.find((x) => x.model === m && x.die === d2 && x.stage === 'Casting');
      f.qty = String(+f.qty - 1); g.qty = String(+g.qty + 1); return dr; };
    p = await open(build('mix46', rej0, mv('HF FRONT', 'S24', 'S25'))); await pick(p, 'HF FRONT'); const hf = await dieParts(p); await p.close();
    p = await open(build('mix46b', rej0, mv('ALPHA FR', 'S1', 'S2'))); await pick(p, 'ALPHA FR'); await p.selectOption('#rj-diedef', 'S3'); await p.waitForTimeout(120); const al = await dieParts(p); await p.close();
    out.G46 = { hf, al };
    var g46 = hf.mix.trim() === 'Model mix withheld · 0 of 2 dies reconciled.' && /0 of 2 dies reconciled/.test(hf.mixHead) && !/No defects recorded/.test(hf.mix)
      && /4 of 6 dies reconciled/.test(al.mixHead) && al.mix.length > 0 && !/withheld/i.test(al.mix); }
  // G47 (L1) a die name shared by two models: S2 chosen in ALPHA FR; a model opened for the first time (GAMMA L1: S8 300 rejected, S2 100)
  // starts on its largest loss, S8; back in ALPHA FR, S2 is still chosen
  { const base47 = rej0.find((r) => r.model === 'ALPHA FR' && r.die === 'S1');
    const g = (die, wu) => ({ ...base47, model: 'GAMMA L1', customer: 'Bajaj', die, production: '3000', warm_up: String(wu), casting_defects: '0', cram: '', casting_reported: '1', cram_reported: '0', plant_casting_total: String(wu), plant_overall: String(wu) });
    p = await open(build('pick47', [...rej0, g('S2', 100), g('S8', 300)], defs0)); await pick(p, 'ALPHA FR'); await p.selectOption('#rj-diedef', 'S2'); await p.waitForTimeout(120);
    const a1 = await dieParts(p); await pick(p, 'GAMMA L1'); const gm = await dieParts(p); await pick(p, 'ALPHA FR'); const a2 = await dieParts(p); await p.close(); out.G47 = { a1: a1.sel, gamma: [gm.sel, gm.head], back: a2.sel };
    var g47 = a1.sel === 'S2' && gm.sel === 'S8' && /^S8 · /.test(gm.head) && a2.sel === 'S2'; }
  // ---- v32 (Astra, review of v31) ----
  // G48 the importer's own tables for model names outside ASCII and outside the BMP (DIE_UNICODE_TABLES: tools/make_die_workbook.py
  // --tamper unicode, imported by tools/parse_die.py): written unchanged, the page verifies both digests and shows the card and defects
  { const ud = process.env.DIE_UNICODE_TABLES; let g = { missing: !ud };
    if (ud) { const ur = parseCsv(fs.readFileSync(path.join(ud, 'die_rejects.csv'), 'utf8')), uf = parseCsv(fs.readFileSync(path.join(ud, 'die_defects.csv'), 'utf8'));
      const node = digest(ur, REJ_COLS) === ur[0].table_digest && digest(uf, DEF_COLS) === ur[0].defect_digest, wide = ur.find((r) => /^\uFF21/.test(r.model)).model, astral = ur.find((r) => /^\uD842\uDFB7/.test(r.model)).model; const sameLen = Buffer.byteLength(wide) === Buffer.byteLength(astral);
      p = await open(build('uni48', ur, uf, true)); const a = await pick(p, wide); const pa = await dieParts(p); const bb = await pick(p, astral); await p.close();
      g = { node, sameLen, note: a.note.slice(0, 80), flag: a.flag, rows: a.rows.length, pareto: pa.pareto.slice(0, 40), rowsB: bb.rows.length }; }
    out.G48 = g; var g48 = !!g.node && !!g.sameLen && g.rows > 0 && g.rowsB > 0 && !/does not match/.test(g.note + g.flag) && !/withheld/i.test(g.pareto) && g.pareto.length > 0; }
  // G49 the digest is recomputed from the rows' bytes on every check, never trusted from the array it was computed on: one defect quantity
  // changed IN PLACE in the loaded table (same array), then a redraw: "Top defects" is withheld
  { p = await open(build('cache49', rej0, defs0)); const r = await p.evaluate(() => { const before = document.querySelector('[data-draw="dieFlag"]').textContent;
      // the local preview parses a fresh array on every call; a runtime that hands out the SAME array is simulated by pinning one
      const keep = dash.data('die_defects'), o = dash.data.bind(dash); dash.data = (i) => (i === 'die_defects' ? keep : o(i)); dash.draw('dieFlag');
      const pinned = document.querySelector('[data-draw="dieFlag"]').textContent, a = keep.data;
      a[0].qty = String(+a[0].qty + 1); a[1].qty = String(+a[1].qty - 1);   // same total, same array, changed in place
      dash.draw('dieFlag');
      return { before, pinned, after: document.querySelector('[data-draw="dieFlag"]').textContent }; }); await p.close();
    out.G49 = r; var g49 = !/does not match/.test(r.before + r.pinned) && /defect list does not match what the import wrote/.test(r.after); }
  // ---- G15 (M6): the labelled, darker reference line ----
  p = await open(build('good', rej0, defs0)); const g15o = await p.evaluate(() => { const svg = document.querySelector('#diewise [data-draw="dieRate"] svg'); const l = svg && svg.querySelector('line.rj-refline'), tx = svg && svg.querySelector('text.rj-ref');
    return { stroke: l && getComputedStyle(l).stroke, muted: getComputedStyle(document.querySelector('.rj')).getPropertyValue('--color-fg-muted').trim(), label: tx && tx.textContent }; }); await p.close();
  out.G15 = g15o; const g15 = !!g15o.stroke && /^Model average \d+\.\d%$/.test(g15o.label || '') && g15o.stroke.replace(/\s/g, '') === 'rgb(91,97,112)';
  // ---- G9 ----
  out.G9 = {}; const np = rej0.find((r) => r.production === '');
  for (const w of [360, 390, 768]) { p = await open(build('good', rej0, defs0), w); await p.selectOption('#rj-diemodel', np.model); await p.waitForTimeout(150);
    out.G9[w] = await p.evaluate(() => ({ sw: document.documentElement.scrollWidth, vis: [...document.querySelectorAll('#die-table td')].filter((td) => /^(Not reported|No production|Not recorded)$/.test(td.textContent)).map((td) => td.offsetHeight > 0) })); await p.close(); }
  const g9 = Object.entries(out.G9).every(([w, g]) => g.sw <= +w && g.vis.length > 0 && g.vis.every(Boolean));
  out.ok = { G1: !out.G1.length, G2: g2, G3: g3, G4: g4, G5: g5, G6: g6.every(Boolean), G7: g7.every(Boolean), G8: g8, G9: g9, G10: g10, G11: g11, G12: g12, G13: g13, G14: g14, G15: g15, G16: g16, G17: g17, G18: g18, G19: g19, G20: g20,
    G21: g21.length > 2 && g21.every(Boolean), G22: g22, G23: g23, G24: g24, G25: g25, G26: g26, G27: g27, G28: g28, G29: g29, G30: g30,
    G31: g31, G32: g32, G33: g33, G34: g34, G35: g35, G36: g36, G37: g37, G38: g38, G39: g39, G40: g40ok, G41: g41ok, G42: g42, G43: g43, G44: g44, G45: g45, G46: g46, G47: g47, G48: g48, G49: g49 };
  for (const k of Object.keys(out.ok)) out.ok[k] = !!out.ok[k];
  out.all = Object.values(out.ok).every(Boolean) && !errs.length; out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
