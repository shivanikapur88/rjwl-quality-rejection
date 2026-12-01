// Dashboard v21: leak-test coverage (Astra). Synthetic tables: tests on record 1–6 and 10–23 Sep for both models (7–9 Sep: no record).
// L1 no confirmation: casting dates whose follow-up window touches 7–9 Sep have NO rate (gap), never 0; later dates await tests.
// L2 plant confirms 7 Sep ran and 8–9 Sep did not run: no unknown day remains, those dates get rates.
// L3 the plant answers "not known" for 7 Sep: it stays unknown (gap).
// L4 a day confirmed "did not run" that has recorded failures is a conflict, named; it still counts as tested (failures exist).
// L5 confirmed runs after the last failure extend the covered period. L6 confirmation for the OTHER model changes nothing for this one.
// L7 the footnote (leakAwait) and the die × date grid are redrawn when the model changes.
const { chromium } = require('playwright');
const [,, pageUrl] = process.argv;
(async () => {
  const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1366, height: 900 } }); const errs = []; p.on('pageerror', (e) => errs.push(e.message));
  await p.goto(pageUrl); await p.waitForTimeout(500); await p.click('.rj-tab[data-tab="defects"]'); await p.waitForTimeout(300);
  const run = (runs) => p.evaluate((runs) => {
    window.__orig = window.__orig || dash.data; const o = window.__orig;
    dash.data = (id) => id === 'leak_runs' ? (runs ? { status: 'ok', data: runs } : { status: 'missing', data: [] }) : o(id);
    RJ.state.leak = 'SPL FR LW'; const c = RJ.leakCov(); const st = (d) => c.status(d);
    ['leakMfg', 'leakAwait', 'leakCoverList'].forEach((n) => dash.draw(n));
    return { last: c.last, p: c.p, unknown: c.unknown, conflicts: c.conflicts, s02: st('2026-09-02'), s05: st('2026-09-05'), s08: st('2026-09-08'), s12: st('2026-09-12'), s21: st('2026-09-21'),
      gapBands: document.querySelectorAll('#leak [data-draw="leakMfg"] .rj-gapband').length, await: document.querySelector('[data-draw="leakAwait"]').textContent,
      cover: [...document.querySelectorAll('[data-draw="leakCoverList"] li')].map((l) => l.textContent) }; }, runs);
  const R = (model, date, status) => ({ model, test_date: date, status, wheels_tested: '', failures: '', source: 'synthetic' });
  const out = {};
  out.L1_noConfirmation = await run(null);
  out.L2_confirmed = await run([R('SPL FR LW', '2026-09-07', 'ran'), R('SPL FR LW', '2026-09-08', 'did not run'), R('SPL FR LW', '2026-09-09', 'did not run')]);
  out.L3_notKnown = await run([R('SPL FR LW', '2026-09-07', 'not known'), R('SPL FR LW', '2026-09-08', 'did not run'), R('SPL FR LW', '2026-09-09', 'did not run')]);
  out.L4_conflict = await run([R('SPL FR LW', '2026-09-03', 'did not run')]);
  out.L5_laterRuns = await run([R('SPL FR LW', '2026-09-24', 'ran'), R('SPL FR LW', '2026-09-25', 'ran'), R('SPL FR LW', '2026-09-26', 'ran')]);
  out.L6_otherModelOnly = await run([R('SPL RR LW', '2026-09-07', 'ran'), R('SPL RR LW', '2026-09-08', 'did not run'), R('SPL RR LW', '2026-09-09', 'did not run')]);
  await run(null);
  // L7: stale footnote and grid after a model switch
  await p.evaluate(() => { document.querySelector('[data-draw="leakAwait"]').textContent = 'STALE'; document.querySelector('[data-draw="leakModelName"]').textContent = 'STALE'; });
  await p.click('#leakSeg button[data-leak="SPL RR LW"]'); await p.waitForTimeout(200);
  out.L7_redrawn = await p.evaluate(() => ({ await: document.querySelector('[data-draw="leakAwait"]').textContent, gridModel: document.querySelector('[data-draw="leakModelName"]').textContent, state: RJ.state.leak }));
  const ok = out.L1_noConfirmation.unknown.join() === '2026-09-07,2026-09-08,2026-09-09' && out.L1_noConfirmation.s05 === 'gap' && out.L1_noConfirmation.s02 === 'covered' && out.L1_noConfirmation.s12 === 'covered' && out.L1_noConfirmation.s21 === 'awaiting' && out.L1_noConfirmation.gapBands > 0
    && out.L2_confirmed.unknown.length === 0 && out.L2_confirmed.s05 === 'covered' && out.L2_confirmed.gapBands === 0
    && out.L3_notKnown.unknown.join() === '2026-09-07' && out.L3_notKnown.s05 === 'gap'
    && out.L4_conflict.conflicts.join() === '2026-09-03' && out.L4_conflict.s02 === 'covered'
    && out.L5_laterRuns.last === '2026-09-26' && out.L5_laterRuns.s21 !== 'awaiting'
    && out.L6_otherModelOnly.unknown.length === 3
    && out.L7_redrawn.await !== 'STALE' && out.L7_redrawn.gridModel === 'SPL RR LW';
  console.log(JSON.stringify({ ok, ...out, pageErrors: errs }, null, 1)); await b.close();
})();
