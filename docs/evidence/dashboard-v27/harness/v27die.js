// Dashboard v27: the die-wise rejection card, on SYNTHETIC tables made by tools/parse_die.py from tools/make_die_workbook.py.
// Usage: node v27die.js <tables dir (with die_rejects.csv, die_defects.csv, index.html)> <work dir> <harness dir> <blob dir>
// G1 every die row of every model equals an independent computation from die_rejects.csv (production, warm-up, casting defects, CRAM,
//    CR % = (warm-up + casting defects) ÷ production, CRAM % and Total % likewise, 2 decimals), and the "All dies" row sums the dies
//    with production.
// G2 ◆ marks exactly the dies whose sheet casting Total differs from warm-up + defect columns, its title names the sheet Total, and the
//    flag line counts them ("2 of 11").
// G3 a die with rejects and no production: production "Not recorded", every rate "No production recorded", counts still shown; no bar.
// G4 a die whose CRAM was not reported: CRAM, CRAM % and Total % "Not reported" (never 0); its chart says no die has both.
// G5 the model picker lists models by production with their customer (Hero / Bajaj); a listed die without entries is not shown.
// G6 the chart: one bar per die with production and CRAM, value = Total %, sorted high to low.
// G7 "Top defects" = the three largest defect quantities of that die from die_defects.csv.
// G8 no die tables: "No die-wise summary published." and the picker hidden; a load error: "The die-wise summary could not be loaded."
// G9 phones and tablets (360, 390, 768 px): no sideways scroll; "Not reported" and "No production recorded" visible.
// G10 die_defects fails to load: the table is still drawn and "Top defects" reads "Not loaded".
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const { execFileSync } = require('child_process');
const [,, tables, work, harness, blobs] = process.argv;
const parse = (f) => { const [h, ...ls] = fs.readFileSync(f, 'utf8').trim().split('\n'); const k = h.split(','); return ls.map((l) => { const v = l.split(','); return Object.fromEntries(k.map((x, i) => [x, v[i]])); }); };
const rej = parse(path.join(tables, 'die_rejects.csv')), defs = parse(path.join(tables, 'die_defects.csv'));
const build = (tag, drop = []) => { const dir = path.join(work, tag); fs.mkdirSync(dir, { recursive: true });
  for (const f of fs.readdirSync(tables)) if ((f.endsWith('.csv') && !drop.includes(f)) || f === 'index.html') fs.copyFileSync(path.join(tables, f), path.join(dir, f));
  for (const f of drop) fs.rmSync(path.join(dir, f), { force: true });
  const html = path.join(harness, `v27die_${tag}.html`); execFileSync('python3', ['-I', path.join(harness, 'build.py'), dir, html, blobs]); return 'file://' + html; };
const int = (v) => Math.round(v).toLocaleString('en-US'), pct = (v) => (v * 100).toFixed(2) + '%';
(async () => {
  const b = await chromium.launch(); const errs = []; const out = {};
  const open = async (url, w = 1366) => { const p = await b.newPage({ viewport: { width: w, height: 900 } }); p.on('pageerror', (e) => errs.push(e.message)); await p.goto(url); await p.waitForTimeout(400);
    await p.click('.rj-tab[data-tab="machines"]'); await p.waitForTimeout(300); return p; };
  const read = (p) => p.evaluate(() => ({ rows: [...document.querySelectorAll('#die-table tbody tr')].map((r) => [...r.cells].map((c) => ({ t: c.textContent, title: c.title }))),
    bars: [...document.querySelectorAll('[data-draw="dieRate"] svg g g')].map((g) => [...g.querySelectorAll('text')].map((t) => t.textContent)),
    chartText: document.querySelector('[data-draw="dieRate"]').textContent, opts: [...document.querySelectorAll('#rj-diemodel option')].map((o) => [o.value, o.textContent]),
    flag: document.querySelector('[data-draw="dieFlag"]').textContent, note: document.querySelector('[data-draw="dieNote"]').textContent }));
  const pick = async (p, m) => { await p.selectOption('#rj-diemodel', m); await p.waitForTimeout(150); return read(p); };
  let p = await open(build('good')); const first = await read(p);
  const models = [...new Set(rej.map((r) => r.model))]; const prodOf = (m) => rej.filter((r) => r.model === m).reduce((s, r) => s + (+r.production || 0), 0);
  const order = models.slice().sort((a, b) => prodOf(b) - prodOf(a) || a.localeCompare(b));
  out.G5 = first.opts; const g5 = JSON.stringify(first.opts.map((o) => o[0])) === JSON.stringify(order) && first.opts.every(([m, t]) => t === `${m} · ${rej.find((r) => r.model === m).customer}`);
  const g1 = [], g2 = [], g6 = [], g7 = []; const views = {};
  for (const m of models) { const v = await pick(p, m); views[m] = v; const mine = rej.filter((r) => r.model === m).sort((a, b) => +a.die.slice(1) - +b.die.slice(1));
    mine.forEach((r, i) => { const c = v.rows[i].map((x) => x.t), cr = (+r.warm_up || 0) + (+r.casting_defects || 0), P = +r.production, cast = r.casting_reported === '1', cram = r.cram_reported === '1';
      const rate = (n, rep) => (!rep ? 'Not reported' : P > 0 ? pct(n / P) : 'No production recorded');
      const want = [r.die, r.production === '' ? 'Not recorded' : int(P), cast ? int(+r.warm_up) : 'Not reported', null, cram ? int(+r.cram) : 'Not reported', rate(cr, cast), rate(+r.cram, cram), rate(cr + (+r.cram || 0), cast && cram)];
      const diff = cast && r.plant_casting_total !== '' && +r.plant_casting_total !== cr;
      want[3] = cast ? int(+r.casting_defects) + (diff ? ' ◆' : '') : 'Not reported';
      g1.push(JSON.stringify(c.slice(0, 8)) === JSON.stringify(want)); g2.push(diff === / ◆$/.test(c[3]) && (!diff || v.rows[i][3].title.includes(int(+r.plant_casting_total))));
      const top = defs.filter((x) => x.model === m && x.die === r.die).sort((a, b) => b.qty - a.qty).slice(0, 3).map((x) => `${x.defect} ${int(+x.qty)}`).join(' · ') || '—';
      g7.push(c[8] === top); });
    const withP = mine.filter((r) => +r.production > 0);
    if (mine.length > 1) { const tot = v.rows[mine.length].map((x) => x.t), s = (k) => withP.reduce((a, r) => a + (+r[k] || 0), 0);
      g1.push(tot[0] === 'All dies' && tot[1] === int(s('production')) && tot[3] === int(s('casting_defects')) && (withP.every((r) => r.cram_reported === '1') ? tot[7] === pct((s('warm_up') + s('casting_defects') + s('cram')) / s('production')) : tot[7] === 'Not reported')); }
    const ok = mine.filter((r) => +r.production > 0 && r.cram_reported === '1').map((r) => [r.die, ((+r.warm_up + +r.casting_defects + +r.cram) / +r.production * 100).toFixed(1) + '%', ((+r.warm_up + +r.casting_defects + +r.cram) / +r.production)]).sort((a, b) => b[2] - a[2]);
    g6.push(ok.length ? JSON.stringify(v.bars.map((x) => [x[0], x[1]])) === JSON.stringify(ok.map((x) => [x[0], x[1]])) : /No die of this model has production and CRAM recorded/.test(v.chartText)); }
  out.G1 = g1; out.G2 = { rows: g2, flag: first.flag }; out.G6 = g6; out.G7 = g7;
  const nDiff = rej.filter((r) => r.casting_reported === '1' && r.plant_casting_total !== '' && +r.plant_casting_total !== (+r.warm_up + +r.casting_defects)).length;
  const g2ok = g2.every(Boolean) && first.flag.includes(`on ${nDiff} of ${rej.filter((r) => r.casting_reported === '1').length} dies`) && nDiff > 0;
  const np = rej.find((r) => r.production === ''), nr = rej.find((r) => r.cram_reported === '0');
  const npRow = views[np.model].rows.find((x) => x[0].t === np.die).map((x) => x.t), nrRow = views[nr.model].rows.find((x) => x[0].t === nr.die).map((x) => x.t);
  out.G3 = npRow; out.G4 = { row: nrRow, chart: views[nr.model].chartText };
  const g3 = npRow[1] === 'Not recorded' && npRow.slice(5, 8).every((x) => x === 'No production recorded') && npRow[3] !== 'Not reported' && !views[np.model].bars.some((x) => x[0] === np.die);
  const g4 = nrRow[4] === 'Not reported' && nrRow[6] === 'Not reported' && nrRow[7] === 'Not reported';
  const listedEmpty = !Object.values(views).some((v) => v.rows.some((x) => x[0].t === 'S9'));
  await p.close();
  // G8 / G10
  p = await open(build('none', ['die_rejects.csv', 'die_defects.csv'])); out.G8 = { none: await p.evaluate(() => [document.querySelector('[data-draw="dieNote"]').textContent, document.querySelector('#rj-diemodel').closest('.rj-controls').offsetHeight]) }; await p.close();
  p = await open(build('good')); out.G8.error = await p.evaluate(() => { const o = dash.data; dash.data = (id) => (id === 'die_rejects' ? { status: 'error', data: [] } : o(id)); dash.draw('dieNote'); dash.draw('diePick'); return [document.querySelector('[data-draw="dieNote"]').textContent, document.querySelector('#rj-diemodel').closest('.rj-controls').offsetHeight]; });
  await p.close(); p = await open(build('good'));
  out.G10 = await p.evaluate(() => { const o = dash.data; dash.data = (id) => (id === 'die_defects' ? { status: 'error', data: [] } : o(id)); dash.draw('dieRows'); return [...document.querySelectorAll('#die-table tbody tr')].map((r) => r.cells[8].textContent); }); await p.close();
  const g8 = out.G8.none[0] === 'No die-wise summary published.' && out.G8.none[1] === 0 && out.G8.error[0] === 'The die-wise summary could not be loaded.' && out.G8.error[1] === 0;
  const g10 = out.G10.length > 1 && out.G10.slice(0, -1).every((x) => x === 'Not loaded');
  // G9
  out.G9 = {};
  for (const w of [360, 390, 768]) { p = await open(build('good'), w); await p.selectOption('#rj-diemodel', np.model); await p.waitForTimeout(150);
    out.G9[w] = await p.evaluate(() => ({ sw: document.documentElement.scrollWidth, vis: [...document.querySelectorAll('#die-table td')].filter((td) => /^(Not reported|No production recorded|Not recorded)$/.test(td.textContent)).map((td) => td.offsetHeight > 0) })); await p.close(); }
  const g9 = Object.entries(out.G9).every(([w, g]) => g.sw <= +w && g.vis.length > 0 && g.vis.every(Boolean));
  out.ok = { G1: g1.every(Boolean), G2: g2ok, G3: g3, G4: g4, G5: g5 && listedEmpty, G6: g6.every(Boolean), G7: g7.every(Boolean), G8: g8, G9: g9, G10: g10 };
  for (const k of Object.keys(out.ok)) out.ok[k] = !!out.ok[k];
  out.all = Object.values(out.ok).every(Boolean) && !errs.length; out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
