// Dashboard v23 (v22 suite + Astra's v22 reproductions L11 two-month tracker, L12 disputed run). Dashboard v22 (v21 suite + Astra's v21 reproductions L8-L10): leak-test coverage. Synthetic tables: tests on record 1–6 and 10–23 Sep for both models (7–9 Sep: no record).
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
  const R = (model, date, status, failures = '') => ({ model, test_date: date, status, wheels_tested: '', failures, source: 'synthetic' });
  const out = {};
  out.L1_noConfirmation = await run(null);
  out.L2_confirmed = await run([R('SPL FR LW', '2026-09-07', 'ran'), R('SPL FR LW', '2026-09-08', 'did not run'), R('SPL FR LW', '2026-09-09', 'did not run')]);
  out.L3_notKnown = await run([R('SPL FR LW', '2026-09-07', 'not known'), R('SPL FR LW', '2026-09-08', 'did not run'), R('SPL FR LW', '2026-09-09', 'did not run')]);
  out.L4_conflict = await run([R('SPL FR LW', '2026-09-03', 'did not run')]);
  out.L5_laterRuns = await run([R('SPL FR LW', '2026-09-24', 'ran'), R('SPL FR LW', '2026-09-25', 'ran'), R('SPL FR LW', '2026-09-26', 'ran')]);
  // L8 (Astra): a confirmed run on 1 Oct (the following month) extends "tested through"; the cohort stays September (headings, points).
  out.L8_nextMonthRun = await run([R('SPL FR LW', '2026-10-01', 'ran')]);
  out.L8_nextMonthRun.heads = await p.evaluate(() => { ['leakDieHead', 'leakNote', 'leakMfg'].forEach((n) => dash.draw(n)); return { die: document.querySelector('[data-draw="leakDieHead"]').textContent,
    note: document.querySelector('[data-draw="leakNote"]').textContent, points: document.querySelectorAll('#leak [data-draw="leakMfg"] circle').length }; });
  // L9 (Astra): the first recorded test is 5 Sep: casting 2 Sep (window 2-5 Sep) is NOT covered (2-4 Sep have no record).
  out.L9_firstRecordLate = await p.evaluate(() => { const o = window.__orig; dash.data = (id) => id === 'leak_tests' ? { ...o(id), data: o(id).data.filter((r) => r.test_date >= '2026-09-05') } : id === 'leak_runs' ? { status: 'missing', data: [] } : o(id);
    RJ.state.leak = 'SPL FR LW'; const c = RJ.leakCov(); return { first: c.first, s02: c.status('2026-09-02'), s06: c.status('2026-09-06'), s11: c.status('2026-09-11'), unknownStart: c.unknown.slice(0, 4) }; });
  // L10 (Astra): a model with confirmed runs, wheels tested and NO failure rows: the clean runs show at once; no rate (lag unmeasured), said so.
  out.L10_cleanRunsOnly = await p.evaluate(() => { const o = window.__orig; dash.data = (id) => id === 'leak_tests' ? { ...o(id), data: o(id).data.filter((r) => r.model !== 'SPL FR LW') }
      : id === 'leak_runs' ? { status: 'ok', data: [{ model: 'SPL FR LW', test_date: '2026-09-02', status: 'ran', wheels_tested: '640', failures: '0', source: 'synthetic' }, { model: 'SPL FR LW', test_date: '2026-09-03', status: 'ran', wheels_tested: '610', failures: '0', source: 'synthetic' }] } : o(id);
    RJ.state.leak = 'SPL FR LW'; ['leakCoverList', 'leakMfg', 'leakLag'].forEach((n) => dash.draw(n)); const c = RJ.leakCov();
    return { cov: !!c, p: c && c.p, status: c && c.status('2026-09-02'), list: [...document.querySelectorAll('[data-draw="leakCoverList"] li')].map((l) => l.textContent),
      mfg: document.querySelector('#leak [data-draw="leakMfg"]').textContent, lag: document.querySelector('[data-draw="leakLag"]').textContent }; });
  await run(null);
  // L11 (Astra): the tracker also has a LARGER August casting volume while every failure is of September-cast wheels: the cohort stays
  // September (the dashboard's month); doubling August's volume changes nothing.
  const twoMonth = (aug) => p.evaluate((aug) => { const o = window.__orig;
    dash.data = (id) => { const d = o(id); if (id === 'leak_runs') return { status: 'missing', data: [] };
      if (id === 'leak_tests') return { ...d, data: d.data.filter((r) => r.mfg_date >= '2026-09-01') };
      if (id === 'leak_mfg') return { ...d, data: [...Array.from({ length: 28 }, (_, i) => ({ model: 'SPL FR LW', mfg_date: '2026-08-' + String(i + 1).padStart(2, '0'), rejects: '0', cast: String(aug) })), ...d.data.filter((r) => r.mfg_date >= '2026-09-01')] };
      return d; };
    RJ.state.leak = 'SPL FR LW'; ['leakNote', 'leakDieHead', 'leakMfg', 'leakDie'].forEach((n) => dash.draw(n));
    return { cohort: RJ.leakCov().cohort, note: document.querySelector('[data-draw="leakNote"]').textContent, die: document.querySelector('[data-draw="leakDieHead"]').textContent,
      points: document.querySelectorAll('#leak [data-draw="leakMfg"] circle').length, dieAria: document.querySelector('[data-draw="leakDie"]').getAttribute('aria-label') }; }, aug);
  out.L11_twoMonthTracker = { aug5000: await twoMonth(5000), aug10000: await twoMonth(10000) };
  // L12 (Astra): a confirmed run with 2 plant-reported failures and none in the tracker (24 Sep) is DISPUTED: never "clean", its test
  // day is unknown (casting 21 Sep has no rate, not 0.00%); a confirmed run with an explicit 0 that agrees (25 Sep) is clean.
  out.L12_disputedRun = await run([R('SPL FR LW', '2026-09-24', 'ran', '2'), R('SPL FR LW', '2026-09-25', 'ran', '0')]);
  out.L12_disputedRun.extra = await p.evaluate(() => { const c = RJ.leakCov(); return { clean: c.clean, disputed: c.countDiff, s21: c.status('2026-09-21'), unknownHas24: c.unknown.includes('2026-09-24') }; });
  await run(null);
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
    && out.L7_redrawn.await !== 'STALE' && out.L7_redrawn.gridModel === 'SPL RR LW'
    && out.L8_nextMonthRun.last === '2026-10-01' && /cast in September · tested through 1 Oct/.test(out.L8_nextMonthRun.heads.die) && /cast in September/.test(out.L8_nextMonthRun.heads.note) && out.L8_nextMonthRun.heads.points > 0
    && out.L9_firstRecordLate.s02 === 'gap' && out.L9_firstRecordLate.s06 === 'gap' && out.L9_firstRecordLate.s11 === 'covered'
    && out.L11_twoMonthTracker.aug5000.cohort === '2026-09' && /cast in September/.test(out.L11_twoMonthTracker.aug5000.note) && /cast in September/.test(out.L11_twoMonthTracker.aug5000.die)
    && out.L11_twoMonthTracker.aug5000.points > 0 && JSON.stringify(out.L11_twoMonthTracker.aug5000) === JSON.stringify(out.L11_twoMonthTracker.aug10000)
    && out.L12_disputedRun.extra.disputed.join() === '2026-09-24' && out.L12_disputedRun.extra.clean.join() === '2026-09-25' && out.L12_disputedRun.extra.s21 === 'gap' && out.L12_disputedRun.extra.unknownHas24
    && out.L12_disputedRun.cover.some((t) => /Run confirmed, failures unresolved .*24 Sep/.test(t)) && !out.L12_disputedRun.cover.some((t) => /no failure: .*24/.test(t))
    && out.L10_cleanRunsOnly.cov && out.L10_cleanRunsOnly.p === null && out.L10_cleanRunsOnly.status === 'nolag' && out.L10_cleanRunsOnly.list.some((t) => /Confirmed runs with no failure: 2–3 Sep · 1,250 wheels/.test(t))
    && !/No leak tests recorded/.test(out.L10_cleanRunsOnly.mfg) && /cannot be measured from the tracker/.test(out.L10_cleanRunsOnly.mfg) && /not measured/.test(out.L10_cleanRunsOnly.lag);
  console.log(JSON.stringify({ ok, ...out, pageErrors: errs }, null, 1)); await b.close();
})();
