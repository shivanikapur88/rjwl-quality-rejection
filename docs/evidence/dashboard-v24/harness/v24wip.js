// Dashboard v24: the "Stock between stages" card on SYNTHETIC WIP counts (tools/make_wip_workbooks.py → tools/parse_wip.py).
// K1 the summary lists six stages × the counted dates; a side not counted on a date is BLANK (not 0), a blank plant cell is blank;
//    totals equal the table. K2 R/W, R/O and R/CUT sit only in the MIX REWORK row of the by-model table (not spread over models).
// K3 no rate anywhere in the card. K4 choosing a stage redraws the by-model table. K5 without the table: "No stock counts published."
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const { execFileSync } = require('child_process');
const [,, pageUrl, synDir, work] = process.argv;
(async () => {
  const b = await chromium.launch(); const errs = []; const out = {};
  const open = async (url, w = 1366) => { const p = await b.newPage({ viewport: { width: w, height: 900 } }); p.on('pageerror', (e) => errs.push(e.message)); await p.goto(url); await p.waitForTimeout(400);
    await p.click('.rj-tab[data-tab="data"]'); await p.waitForTimeout(300); return p; };
  const splitCsv = (l) => { const o = []; let cur = '', q = false; for (const ch of l) { if (ch === '"') q = !q; else if (ch === ',' && !q) { o.push(cur); cur = ''; } else cur += ch; } o.push(cur); return o; };
  const csv = fs.readFileSync(path.join(synDir, 'wip_snapshots.csv'), 'utf8').trim().split('\n').slice(1).map(splitCsv);
  let p = await open(pageUrl);
  out.K1_summary = await p.evaluate(() => { const t = document.querySelector('#wip [data-draw="wipSummary"] table'); const head = [...t.tHead.rows[0].cells].map((c) => c.textContent);
    const body = [...t.tBodies[0].rows].map((r) => [...r.cells].map((c) => ({ t: c.textContent, blank: c.classList.contains('rj-nocount'), title: c.title }))); return { head, body }; });
  const sum = (side, stage, d) => csv.filter((r) => r[0] === d && r[2] === side && r[3] === stage && r[6] !== '').reduce((t, r) => t + +r[6], 0);
  const k1 = out.K1_summary, dates = ['2026-09-10', '2026-09-11', '2026-09-15', '2026-09-23', '2026-09-27'];
  const row = (label) => k1.body.find((r) => r[0].t === label);
  out.K1_ok = k1.head.length === 6 && k1.body.length === 6 && row('Before machining · Shot blasting OK')[1].blank && row('After machining · M/C')[2].blank
    && /not counted/.test(row('Before machining · Shot blasting OK')[1].title)
    && dates.every((d, i) => [['Before machining', 'Shot blasting OK', 'Before machining · Shot blasting OK'], ['After machining, before paint', 'R/W', 'After machining · R/W']]
      .every(([sd, st, lab]) => row(lab)[i + 1].blank || +row(lab)[i + 1].t.replace(/,/g, '') === sum(sd, st, d)));
  await p.selectOption('#rj-wipstage', 'R/W'); await p.waitForTimeout(150);
  out.K2_mixRework = await p.evaluate(() => [...document.querySelectorAll('#wip [data-draw="wipModels"] tbody tr')].map((r) => r.cells[0].textContent));
  await p.selectOption('#rj-wipstage', 'Shot blasting OK'); await p.waitForTimeout(150);
  out.K4_models = await p.evaluate(() => [...document.querySelectorAll('#wip [data-draw="wipModels"] tbody tr')].map((r) => r.cells[0].textContent));
  out.K4_blankRow = await p.evaluate(() => { const r = [...document.querySelectorAll('#wip [data-draw="wipModels"] tbody tr')].find((x) => /HF FRONT/.test(x.cells[0].textContent)); return r ? [...r.cells].map((c) => c.title || c.textContent) : null; });
  out.K3_noRate = await p.evaluate(() => !/%/.test(document.getElementById('wip').textContent));
  out.note = await p.evaluate(() => document.querySelector('#wip [data-draw="wipNote"]').textContent);
  await p.close();
  p = await open(pageUrl, 390); out.phone = await p.evaluate(() => ({ sw: document.documentElement.scrollWidth })); await p.close();
  // K5: the same page without the WIP table
  const dir = path.join(work, 'nowip'); fs.mkdirSync(dir, { recursive: true }); for (const f of fs.readdirSync(synDir)) if ((f.endsWith('.csv') && f !== 'wip_snapshots.csv') || f === 'index.html') fs.copyFileSync(path.join(synDir, f), path.join(dir, f));
  const html = path.join(path.dirname(pageUrl.replace('file://', '')), 'v24_nowip.html'); execFileSync('python3', ['-I', path.join(__dirname, 'build.py'), dir, html]);
  p = await open('file://' + html); out.K5_missing = await p.evaluate(() => document.querySelector('#wip [data-draw="wipNote"]').textContent); await p.close();
  out.ok = out.K1_ok && out.K2_mixRework.length === 1 && /MIX REWORK/.test(out.K2_mixRework[0]) && out.K4_models.length > 1 && out.K4_models.every((m) => !/MIX REWORK/.test(m))
    && out.K4_blankRow && out.K4_blankRow.some((t) => /left blank/.test(t)) && out.K3_noRate && out.phone.sw <= 390 && out.K5_missing === 'No stock counts published.';
  out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
