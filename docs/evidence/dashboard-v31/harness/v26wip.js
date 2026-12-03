// Dashboard v26: the "Stock between stages" card (Astra's reviews of v24 and v25), on SYNTHETIC WIP tables made by tools/parse_wip.py
// from tools/make_wip_workbooks.py. Pages are built from <tables dir> with its WIP table replaced per case.
// K1 summary: six stages × counted dates; "Side not counted" written where a side was not counted; totals equal the table.
// K2 R/W, R/O, R/CUT only in the MIX REWORK row.  K3 no rate in the card.  K4 the stage picker redraws the model table.
// K5 no WIP table: "No stock counts published."  K9 the table fails to load: "Stock counts could not be loaded."
// K6 partial: one model blank on every date → the stage total reads "N counted · 1 model blank"; the blank model stays in the detail
//    ("Cell blank"); a stage counted as 0 for every model shows its zeros, never "Nothing counted".
// K7 two counts of one side on one date (a later time) → the summary says "2 counts" (never their sum); the model table shows each count
//    in its own column with its own time.
// K8 phones, 360 px and 390 px: "Side not counted" and "Cell blank" are visible (non-zero height), the "Separate stock counts" line is
//    visible, the page is no wider than the screen and the stage picker ends inside it (v26: 360 px added; the picker overflowed there).
// K8 also runs at 768 and 1024 px (v26, Fable: the WIP table's screen-reader labels widened the page at tablet widths), with the
//    partial table too.
// K11 (Fable) two counts of one side at the SAME date and time → "Counted twice" (never their sum).
// K12 (Fable) two counts on one date are ordered by clock time (9:30 before 13:00–15:30), not as text.
// K13 (Fable) with no table, or a load error, the "By model" stage picker is hidden.
// K10 (v26) a model absent from one dated count (its rows removed from the table for 11 Sep) → its detail cell reads "Model not listed";
//    a listed model left blank still reads "Cell blank"; the summary for that date stays a number (the side was counted).
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const { execFileSync } = require('child_process');
const [,, tablesDir, wipGood, wipPartial, work, harnessDir, blobs] = process.argv;
const splitCsv = (l) => { const o = []; let cur = '', q = false; for (const ch of l) { if (ch === '"') q = !q; else if (ch === ',' && !q) { o.push(cur); cur = ''; } else cur += ch; } o.push(cur); return o; };
// v29: the copy below includes the page's split files (index.html names them).
const build = (tag, wipCsv) => { const dir = path.join(work, tag); fs.mkdirSync(dir, { recursive: true });
  for (const f of fs.readdirSync(tablesDir)) if ((f.endsWith('.csv') && f !== 'wip_snapshots.csv') || f === 'index.html' || /\.(js|css)$/.test(f)) fs.copyFileSync(path.join(tablesDir, f), path.join(dir, f));
  if (wipCsv != null) fs.writeFileSync(path.join(dir, 'wip_snapshots.csv'), wipCsv);
  const html = path.join(harnessDir, `v26wip_${tag}.html`); execFileSync('python3', ['-I', path.join(harnessDir, 'build.py'), dir, html, ...(blobs ? [blobs] : [])]); return 'file://' + html; };
(async () => {
  const b = await chromium.launch(); const errs = []; const out = {};
  const open = async (url, w = 1366) => { const p = await b.newPage({ viewport: { width: w, height: 900 } }); p.on('pageerror', (e) => errs.push(e.message)); await p.goto(url); await p.waitForTimeout(400);
    await p.click('.rj-tab[data-tab="data"]'); await p.waitForTimeout(300); return p; };
  const table = (p, which) => p.evaluate((which) => { const t = document.querySelector(`#wip [data-draw="${which}"] table`); if (!t) return null;
    return { head: [...t.tHead.rows[0].cells].map((c) => c.textContent), body: [...t.tBodies[0].rows].map((r) => [...r.cells].map((c) => c.textContent)) }; }, which);
  const good = fs.readFileSync(wipGood, 'utf8'), rowsGood = good.trim().split('\n').slice(1).map(splitCsv);
  // ---- K1-K4 on the good table ----
  let p = await open(build('good', good)); const s1 = await table(p, 'wipSummary'); out.K1 = s1;
  const sum = (sd, st, d) => rowsGood.filter((r) => r[0] === d && r[2] === sd && r[3] === st && r[6] !== '').reduce((t, r) => t + +r[6], 0);
  const row = (s, lab) => s.body.find((r) => r[0] === lab), dates = ['2026-09-10', '2026-09-11', '2026-09-15', '2026-09-23', '2026-09-27'];
  const k1 = s1.head.length === 6 && s1.body.length === 6 && row(s1, 'Before machining · Shot blasting OK')[1] === 'Side not counted' && row(s1, 'After machining · M/C')[2] === 'Side not counted'
    && dates.every((d, i) => [['After machining, before paint', 'R/W', 'After machining · R/W'], ['After machining, before paint', 'M/C', 'After machining · M/C']].every(([sd, st, lab]) => row(s1, lab)[i + 1] === 'Side not counted' || +row(s1, lab)[i + 1].replace(/,/g, '') === sum(sd, st, d)));
  await p.selectOption('#rj-wipstage', 'R/W'); await p.waitForTimeout(150); const rw = await table(p, 'wipModels');
  out.K2 = rw.body.filter((r) => r.slice(1).some((v) => /^[1-9]/.test(v))).map((r) => r[0]);
  await p.selectOption('#rj-wipstage', 'Shot blasting OK'); await p.waitForTimeout(150); out.K4 = (await table(p, 'wipModels')).body.map((r) => r[0]);
  out.K3 = await p.evaluate(() => !/%/.test(document.getElementById('wip').textContent)); await p.close();
  // ---- K6 partial ----
  p = await open(build('partial', fs.readFileSync(wipPartial, 'utf8'))); const s6 = await table(p, 'wipSummary');
  await p.selectOption('#rj-wipstage', 'Shot blasting OK'); await p.waitForTimeout(150); const d6 = await table(p, 'wipModels'); await p.close();
  const sb6 = row(s6, 'Before machining · Shot blasting OK'), hf = d6.body.find((r) => /HF FRONT/.test(r[0]));
  out.K6 = { summarySB: sb6, hfRow: hf, zeroDay: d6.body.map((r) => r[3]) };
  const k6 = /^[\d,]+ counted · 1 model blank$/.test(sb6[2]) && sb6[4] === '0 counted · 1 model blank' && hf && hf.slice(1).every((v) => v === 'Cell blank') && d6.body.filter((r) => !/HF FRONT/.test(r[0])).every((r) => r[3] === '0');   // 23 Sep is the third count column
  // ---- K7 two counts on one date ----
  const later = good.trim().split('\n').slice(1).filter((l) => l.startsWith('2026-09-15,13:00–15:30,Before machining')).map((l) => l.replace('13:00–15:30', '17:00'));
  p = await open(build('dupe', good.trim() + '\n' + later.join('\n') + '\n')); const s7 = await table(p, 'wipSummary');
  await p.selectOption('#rj-wipstage', 'Shot blasting OK'); await p.waitForTimeout(150); const d7 = await table(p, 'wipModels'); await p.close();
  out.K7 = { summary15: row(s7, 'Before machining · Shot blasting OK')[3], modelHead: d7.head };
  const k7 = out.K7.summary15 === '2 counts' && d7.head.filter((h) => /15 Sep/.test(h)).length === 2 && d7.head.some((h) => /17:00/.test(h));
  // ---- K10 a model not listed in one count ----
  const lines = good.trim().split('\n'), dropped = lines.filter((l, i) => i === 0 || !(l.startsWith('2026-09-11,') && /,Before machining,/.test(l) && /,SPL RR LW,/.test(l)));
  p = await open(build('notlisted', dropped.join('\n') + '\n')); const s10 = await table(p, 'wipSummary');
  await p.selectOption('#rj-wipstage', 'Shot blasting OK'); await p.waitForTimeout(150); const d10 = await table(p, 'wipModels'); await p.close();
  const rr = d10.body.find((r) => /SPL RR LW/.test(r[0])), hf10 = d10.body.find((r) => /HF FRONT/.test(r[0])), c11 = d10.head.findIndex((h) => /11 Sep/.test(h)), c15 = d10.head.findIndex((h) => /15 Sep/.test(h));
  out.K10 = { rrRow: rr, hfRow: hf10, summary11: row(s10, 'Before machining · Shot blasting OK')[2], lines: lines.length - dropped.length };
  const k10 = out.K10.lines === 2 && rr && rr[c11] === 'Model not listed' && rr.slice(1).filter((v) => v === 'Model not listed').length === 1 && hf10 && hf10[c15] === 'Cell blank' && /^[\d,]+$/.test(out.K10.summary11);
  // ---- K8 phones, 360 and 390 px ----
  out.K8 = {};
  for (const w of [360, 390, 768, 1024]) {
    p = await open(build('good', good), w);
    const g = await p.evaluate(() => { const vis = (el) => !!el && el.offsetHeight > 0 && getComputedStyle(el).display !== 'none';
      const cells = [...document.querySelectorAll('#wip [data-draw="wipSummary"] td')].filter((td) => td.textContent === 'Side not counted');
      const sel = document.querySelector('#rj-wipstage').getBoundingClientRect();
      return { notCounted: cells.length, notCountedVisible: cells.filter(vis).length, flag: vis(document.querySelector('#wip [data-draw="wipFlag"]')), flagText: document.querySelector('#wip [data-draw="wipFlag"]').textContent, sw: document.documentElement.scrollWidth, selRight: Math.round(sel.right) }; });
    await p.close();
    p = await open(build('partial', fs.readFileSync(wipPartial, 'utf8')), w);
    g.cellBlankVisible = await p.evaluate(async () => { const s = document.querySelector('#rj-wipstage'); s.value = 'Shot blasting OK'; s.dispatchEvent(new Event('change'));
      await new Promise((r) => setTimeout(r, 150)); return [...document.querySelectorAll('#wip [data-draw="wipModels"] td')].filter((td) => td.textContent === 'Cell blank' && td.offsetHeight > 0).length; });
    g.swPartial = await p.evaluate(() => document.documentElement.scrollWidth); await p.close(); out.K8[w] = g;
  }
  const k8 = [360, 390, 768, 1024].every((w) => { const g = out.K8[w]; return g.notCounted > 0 && g.notCountedVisible === g.notCounted && g.flag && /Separate stock counts/.test(g.flagText) && g.cellBlankVisible > 0 && g.sw <= w && g.swPartial <= w && g.selRight <= w; });
  // ---- K11 same date and time twice, K12 time order ----
  const same = good.trim().split('\n').slice(1).filter((l) => l.startsWith('2026-09-15,13:00–15:30,Before machining'));
  p = await open(build('sametime', good.trim() + '\n' + same.join('\n') + '\n')); const s11 = await table(p, 'wipSummary'); await p.close();
  out.K11 = row(s11, 'Before machining · Shot blasting OK')[3]; const k11 = out.K11 === 'Counted twice';
  const early = same.map((l) => l.replace('13:00–15:30', '9:30'));
  p = await open(build('timeorder', good.trim() + '\n' + early.join('\n') + '\n')); await p.selectOption('#rj-wipstage', 'Shot blasting OK'); await p.waitForTimeout(150);
  const d12 = await table(p, 'wipModels'); await p.close(); out.K12 = d12.head.filter((h) => /15 Sep/.test(h));
  const k12 = out.K12.length === 2 && /9:30/.test(out.K12[0]) && /13:00/.test(out.K12[1]);
  // ---- K5 missing table, K9 load error ----
  p = await open(build('nowip', null)); out.K5 = await p.evaluate(() => document.querySelector('#wip [data-draw="wipNote"]').textContent);
  out.K13 = { nowip: await p.evaluate(() => document.querySelector('#rj-wipstage').closest('.rj-controls').offsetHeight) }; await p.close();
  p = await open(build('good', good)); out.K9 = await p.evaluate(() => { const o = dash.data; dash.data = (id) => (id === 'wip_snapshots' ? { status: 'error', data: [] } : o(id)); dash.draw('wipNote'); dash.draw('wipPick'); return document.querySelector('#wip [data-draw="wipNote"]').textContent; });
  out.K13.error = await p.evaluate(() => document.querySelector('#rj-wipstage').closest('.rj-controls').offsetHeight); await p.close();
  out.ok = { K1: k1, K2: out.K2.length === 1 && /MIX REWORK/.test(out.K2[0]), K3: out.K3, K4: out.K4.length > 1 && out.K4.every((m) => !/MIX REWORK/.test(m)), K5: out.K5 === 'No stock counts published.',
    K6: k6, K7: k7, K8: k8, K9: out.K9 === 'Stock counts could not be loaded.', K10: k10, K11: k11, K12: k12, K13: out.K13.nowip === 0 && out.K13.error === 0 };
  for (const k of Object.keys(out.ok)) out.ok[k] = !!out.ok[k];   // a check that evaluates to undefined is reported as false, never dropped
  out.all = Object.values(out.ok).every(Boolean) && !errs.length; out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
