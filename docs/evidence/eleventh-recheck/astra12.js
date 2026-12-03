// Astra eleventh recheck (Z8): the first report (23–29 Nov) fails, 25 Nov is TYPED without pressing Show, then the network comes back
// (background reconnect). The reconnect must reload the selection the user asked for, never the typed dates.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
(async () => {
  const res = {}; const errs = [];
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 } }); const p = await ctx.newPage();
  p.on('console', m => { if (m.type() === 'error' && !/50\d|40\d|Failed to load resource/.test(m.text())) errs.push(m.text()); });
  const totals = []; let failFirst = true;
  await ctx.route('**/api/reports/totals*', async r => { const u = new URL(r.request().url()); totals.push(u.searchParams.get('fromDate') + '..' + u.searchParams.get('toDate'));
    if (failFirst) { failFirst = false; return r.fulfill({ status: 503, contentType: 'application/problem+json', body: '{"title":"down","code":"unavailable"}' }); } r.continue(); });
  await p.goto(B + '#from=2026-11-23&to=2026-11-29');
  await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]');
  await p.waitForTimeout(3000);                                                       // the first report has failed
  await p.fill('#from', '2026-11-25'); await p.fill('#to', '2026-11-25');              // typed, Show NOT pressed
  await p.evaluate(() => window.dispatchEvent(new Event('online')));                  // the network comes back
  await p.waitForTimeout(4000);
  res.totalsRequested = totals;
  res.hash = decodeURIComponent(new URL(p.url()).hash);
  res.typedNotRequested = !totals.includes('2026-11-25..2026-11-25');
  res.hashNotTyped = !/from=2026-11-25&to=2026-11-25/.test(res.hash);
  res.pass = res.typedNotRequested && res.hashNotTyped;
  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
