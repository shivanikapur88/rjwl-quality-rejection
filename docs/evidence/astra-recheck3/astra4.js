// Astra third recheck: browser checks of the dashboard fixes.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(p) { await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]'); await p.waitForSelector('#nav:not([hidden])', { timeout: 15000 }); }
(async () => {
  const res = {}; const errs = [];
  const browser = await chromium.launch();
  const mk = async () => { const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 } }); const p = await ctx.newPage();
    p.on('console', m => { if (m.type() === 'error' && !/50\d|40\d|Failed to load resource/.test(m.text())) errs.push(m.text()); }); return { ctx, p }; };
  // 6. Today, one explicit zero: not "no counts received".
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    await ctx.route('**/api/reports/totals*', async r => { const j = await (await r.fetch()).json();
      j.total = { ...j.total, rate: { produced: 0, rejectedWithProduction: 0, rate: null, coverage: 0, rejectedWithoutCount: 0, rejectedOnZeroCount: 2, countSlots: 0, expectedSlots: 0, countRows: 1, rosterUncertain: false } };
      r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(j) }); });
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(1500);
    res.zeroTodayNote = (await p.textContent('#dRate')).trim();
    res.zeroTodayNotNoCounts = !/No production counts received/.test(res.zeroTodayNote) && /show 0 produced/.test(res.zeroTodayNote);
    await ctx.close(); }
  // 7. Load Nov 27, edit From to Nov 25 while it loads, then a refresh fails: controls and link go back to Nov 27.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    let delay = true, fail = false;
    await ctx.route('**/api/reports/totals*', async r => {
      if (fail) return r.fulfill({ status: 500, contentType: 'application/problem+json', body: JSON.stringify({ title: 'down' }) });
      if (delay) await new Promise(res => setTimeout(res, 1500));
      r.continue();
    });
    await p.fill('#from', '2026-11-27'); await p.fill('#to', '2026-11-27');
    await p.click('#filters button[type=submit]');
    await p.waitForTimeout(300); await p.fill('#from', '2026-11-25');   // typed while loading, Show not pressed
    await p.waitForTimeout(2500);
    delay = false; fail = true;
    await p.click('.quick button[data-days="7"]'); await p.waitForTimeout(1500);   // a refresh that fails
    res.afterFailure = { from: await p.inputValue('#from'), to: await p.inputValue('#to'), hash: decodeURIComponent(new URL(p.url()).hash) };
    res.restoredToShownDates = res.afterFailure.from === '2026-11-27' && res.afterFailure.to === '2026-11-27' && /from=2026-11-27/.test(res.afterFailure.hash);
    await ctx.close(); }
  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
