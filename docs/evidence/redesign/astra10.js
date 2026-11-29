// Astra ninth recheck #8: starting on 23 Nov, a "7 days" click whose calendar read is slow, then the tab becomes visible
// again (automatic background refresh). The deliberate range must win over the background refresh.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(p) { await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]'); await p.waitForSelector('#nav:not([hidden])', { timeout: 15000 }); }
(async () => {
  const res = {}; const errs = [];
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 } }); const p = await ctx.newPage();
  p.on('console', m => { if (m.type() === 'error' && !/50\d|40\d|Failed to load resource/.test(m.text())) errs.push(m.text()); });
  await signIn(p); await p.waitForTimeout(1200);
  await p.fill('#from', '2026-11-23'); await p.fill('#to', '2026-11-23'); await p.click('#filters button[type=submit]'); await p.waitForTimeout(2000);
  const totals = []; let calls = 0;
  await ctx.route('**/api/reports/totals*', r => { const u = new URL(r.request().url()); totals.push(u.searchParams.get('fromDate') + '..' + u.searchParams.get('toDate')); r.continue(); });
  await ctx.route('**/api/reports/calendar', async r => { const n = ++calls; await new Promise(res => setTimeout(res, n === 1 ? 2500 : 200)); r.continue(); });
  await p.evaluate(() => { const n = Date.now; Date.now = () => n() + 6 * 60 * 1000; });   // calendar and numbers old: read again, and the tab refresh is due
  await p.click('.quick button[data-days="7"]');                                        // its calendar read is held
  await p.waitForTimeout(200);
  await p.evaluate(() => document.dispatchEvent(new Event('visibilitychange')));       // the tab is shown again
  await p.evaluate(() => window.dispatchEvent(new Event('online')));                    // and the network comes back
  await p.waitForTimeout(5000);
  res.totalsRequested = totals;
  res.controls = { from: await p.inputValue('#from'), to: await p.inputValue('#to') };
  res.hash = decodeURIComponent(new URL(p.url()).hash);
  res.rangeWins = res.controls.from !== '2026-11-23' && res.controls.to !== '2026-11-23' || (res.controls.from !== res.controls.to);
  res.rangeWins = res.rangeWins && !/from=2026-11-23&to=2026-11-23/.test(res.hash) && totals.length >= 1 && totals[totals.length - 1] === res.controls.from + '..' + res.controls.to;
  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
