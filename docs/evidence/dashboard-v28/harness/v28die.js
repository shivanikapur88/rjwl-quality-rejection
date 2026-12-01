// Dashboard v28: the die-wise card after Astra's review of v27, on SYNTHETIC tables (tools/make_die_workbook.py → tools/parse_die.py).
// Usage: node v28die.js <tables dir (die_rejects.csv, die_defects.csv, index.html, ...)> <work dir> <harness dir> <blob dir>
// G1 every die row of every model equals an independent computation: production, warm-up, casting defects, sheet casting Total (◆ where it
//    differs from warm-up + defect columns), CRAM, and each rate as "x.xx% · rejects/cast" — only when production > 0 and the stage is
//    reported; otherwise "Not reported", "No production recorded" or "Production 0".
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
const toCsv = (rows) => { const k = Object.keys(rows[0]); return [k.join(','), ...rows.map((r) => k.map((x) => r[x]).join(','))].join('\n') + '\n'; };
const rej0 = parseCsv(fs.readFileSync(path.join(tables, 'die_rejects.csv'), 'utf8')), defs0 = parseCsv(fs.readFileSync(path.join(tables, 'die_defects.csv'), 'utf8'));
const build = (tag, rej, defs) => { const dir = path.join(work, tag); fs.mkdirSync(dir, { recursive: true });
  for (const f of fs.readdirSync(tables)) if ((f.endsWith('.csv') && !f.startsWith('die_')) || f === 'index.html') fs.copyFileSync(path.join(tables, f), path.join(dir, f));
  for (const [f, rows] of [['die_rejects.csv', rej], ['die_defects.csv', defs]]) { const p = path.join(dir, f); if (rows) fs.writeFileSync(p, toCsv(rows)); else fs.rmSync(p, { force: true }); }
  const html = path.join(harness, `v28die_${tag}.html`); execFileSync('python3', ['-I', path.join(harness, 'build.py'), dir, html, blobs]); return 'file://' + html; };
const int = (v) => Math.round(v).toLocaleString('en-US'), pct = (v, d = 2) => (v * 100).toFixed(d) + '%';
const CR = (r) => (+r.warm_up || 0) + (+r.casting_defects || 0), N = { cr: CR, cram: (r) => +r.cram || 0, total: (r) => CR(r) + (+r.cram || 0) };
const REP = { cr: (r) => r.casting_reported === '1', cram: (r) => r.cram_reported === '1', total: (r) => r.casting_reported === '1' && r.cram_reported === '1' };
const elig = (r, k) => +r.production > 0 && REP[k](r);
const rateTxt = (r, k) => (elig(r, k) ? `${pct(N[k](r) / +r.production)} · ${int(N[k](r))}/${int(+r.production)}` : !REP[k](r) ? 'Not reported' : r.production === '' ? 'No production recorded' : 'Production 0');
const diff = (r) => r.casting_reported === '1' && r.plant_casting_total !== '' && +r.plant_casting_total !== CR(r);
const wrate = (rows, k) => { const e = rows.filter((r) => elig(r, k)); if (!e.length) return '—'; const n = e.reduce((s, r) => s + N[k](r), 0), P = e.reduce((s, r) => s + +r.production, 0); return `${pct(n / P)} · ${int(n)}/${int(P)}`; };
(async () => {
  const b = await chromium.launch(); const errs = []; const out = {};
  const open = async (url, w = 1366) => { const p = await b.newPage({ viewport: { width: w, height: 900 } }); p.on('pageerror', (e) => errs.push(e.message)); await p.goto(url); await p.waitForTimeout(400);
    await p.click('.rj-tab[data-tab="machines"]'); await p.waitForTimeout(300); return p; };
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
    if (mine.length > 1) { const t = v.rows[mine.length], s = (k, f) => mine.filter(f).reduce((a, r) => a + (+r[k] || 0), 0);
      const want = ['All dies', int(s('production', () => true)), int(s('warm_up', REP.cr)), int(s('casting_defects', REP.cr)), int(s('plant_casting_total', (r) => r.plant_casting_total !== '')), int(s('cram', REP.cram)), wrate(mine, 'cr'), wrate(mine, 'cram'), wrate(mine, 'total')];
      res.push(JSON.stringify(t.slice(0, 9)) === JSON.stringify(want) || { die: 'All dies', got: t.slice(0, 9), want }); }
    return res; };
  const sortDies = (rows) => rows.slice().sort((a, b) => +a.die.replace(/\D/g, '') - +b.die.replace(/\D/g, ''));
  // ---- G1, G2, G5, G6, G7 on the generated tables ----
  let p = await open(build('good', rej0, defs0)); const first = await read(p); const models = [...new Set(rej0.map((r) => r.model))];
  const prodOf = (m) => rej0.filter((r) => r.model === m).reduce((s, r) => s + (+r.production || 0), 0);
  out.G5 = first.opts; const g5 = JSON.stringify(first.opts.map((o) => o[0])) === JSON.stringify(models.slice().sort((a, b) => prodOf(b) - prodOf(a) || a.localeCompare(b))) && first.opts.every(([m, t]) => t === `${m} · ${rej0.find((r) => r.model === m).customer}`);
  const g1 = [], g6 = [], g7 = [];
  for (const m of models) { const v = await pick(p, m), mine = sortDies(rej0.filter((r) => r.model === m)); g1.push(...checkModel(v, mine));
    const ok = mine.filter((r) => elig(r, 'total')).map((r) => [r.die, `${pct(N.total(r) / +r.production, 1)} · ${int(N.total(r))}/${int(+r.production)}`, N.total(r) / +r.production]).sort((a, b) => b[2] - a[2]);
    g6.push(ok.length ? JSON.stringify(v.bars.map((x) => [x[0], x[1]])) === JSON.stringify(ok.map((x) => [x[0], x[1]])) : /No die of this model has production and both stages reported/.test(v.chartText));
    mine.forEach((r, i) => { const top = defs0.filter((x) => x.model === m && x.die === r.die).sort((a, b) => b.qty - a.qty).slice(0, 3).map((x) => `${x.defect} ${int(+x.qty)}`).join(' · ') || '—'; g7.push(v.rows[i][9] === top); }); }
  const nDiff = rej0.filter(diff).length;
  out.G1 = g1.filter((x) => x !== true); out.G2 = first.flag;
  const g2 = nDiff > 0 && first.flag.includes(`on ${nDiff} of ${rej0.filter((r) => r.casting_reported === '1').length} dies`) && /Sheet casting Total/.test(first.flag);
  await p.close();
  // ---- G3 (H1), G4 (H2): crafted models ----
  const id = rej0[0].import_id, month = rej0[0].month, base = { month, import_id: id, customer: 'Bajaj', warm_up: '0', casting_defects: '0', cram: '0', casting_reported: '1', cram_reported: '1', plant_casting_total: '', plant_overall: '' };
  const crafted = [...rej0,
    { ...base, model: 'ZETA NOPROD', die: 'S1', production: '', warm_up: '4', casting_defects: '6', cram: '5' }, { ...base, model: 'ZETA NOPROD', die: 'S2', production: '0', warm_up: '1', casting_defects: '2', cram: '3' },
    { ...base, model: 'ETA BLANKCAST', die: 'S1', production: '100', casting_reported: '0', warm_up: '', casting_defects: '', cram: '3' }, { ...base, model: 'ETA BLANKCAST', die: 'S2', production: '200', warm_up: '2', casting_defects: '4', cram: '6' },
    { ...base, model: 'THETA EMPTY', die: 'S1', production: '50', casting_reported: '0', warm_up: '', casting_defects: '', cram: '1' }];
  p = await open(build('crafted', crafted, defs0));
  const zeta = await pick(p, 'ZETA NOPROD'), eta = await pick(p, 'ETA BLANKCAST'); const before = await pick(p, 'ALPHA FR'); const theta = await pick(p, 'THETA EMPTY'); await p.close();
  out.G3 = { rows: zeta.rows, foot: zeta.foot }; out.G4 = { rows: eta.rows, bars: eta.bars, theta: { chart: theta.chartText, label: theta.label }, alphaLabel: before.label };
  const g3 = checkModel(zeta, sortDies(crafted.filter((r) => r.model === 'ZETA NOPROD'))).every((x) => x === true) && zeta.rows[2][2] === '5' && zeta.rows[2][5] === '8' && zeta.rows[2][8] === '—'
    && /left out of the rates: 21 rejects on 2 dies without production/.test(zeta.foot) && zeta.rows[1][8] === 'Production 0' && zeta.rows[0][8] === 'No production recorded';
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
  // ---- G9 ----
  out.G9 = {}; const np = rej0.find((r) => r.production === '');
  for (const w of [360, 390, 768]) { p = await open(build('good', rej0, defs0), w); await p.selectOption('#rj-diemodel', np.model); await p.waitForTimeout(150);
    out.G9[w] = await p.evaluate(() => ({ sw: document.documentElement.scrollWidth, vis: [...document.querySelectorAll('#die-table td')].filter((td) => /^(Not reported|No production recorded|Not recorded)$/.test(td.textContent)).map((td) => td.offsetHeight > 0) })); await p.close(); }
  const g9 = Object.entries(out.G9).every(([w, g]) => g.sw <= +w && g.vis.length > 0 && g.vis.every(Boolean));
  out.ok = { G1: !out.G1.length, G2: g2, G3: g3, G4: g4, G5: g5, G6: g6.every(Boolean), G7: g7.every(Boolean), G8: g8, G9: g9, G10: g10 };
  for (const k of Object.keys(out.ok)) out.ok[k] = !!out.ok[k];
  out.all = Object.values(out.ok).every(Boolean) && !errs.length; out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
