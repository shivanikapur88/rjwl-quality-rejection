// Astra eighth recheck: a "7 days" click whose calendar read is slow, then a day picked in the trend table (23 Nov). The
// older quick range must not replace the newer single-day report.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(p) { await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]'); await p.waitForSelector('#nav:not([hidden])', { timeout: 15000 }); }
(async () => {
  const res = {}; const errs = [];
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 } }); const p = await ctx.newPage();
  p.on('console', m => { if (m.type() === 'error' && !/50\d|40\d|Failed to load resource/.test(m.text())) errs.push(m.text()); });
  await signIn(p); await p.waitForTimeout(1200);
  await p.fill('#from', '2026-11-20'); await p.fill('#to', '2026-11-27'); await p.click('#filters button[type=submit]'); await p.waitForTimeout(2000);
  const totals = []; let calls = 0;
  await ctx.route('**/api/reports/totals*', r => { const u = new URL(r.request().url()); totals.push(u.searchParams.get('fromDate') + '..' + u.searchParams.get('toDate')); r.continue(); });
  await ctx.route('**/api/reports/calendar', async r => { const n = ++calls; await new Promise(res => setTimeout(res, n === 1 ? 2500 : 200)); r.continue(); });
  await p.evaluate(() => { const n = Date.now; Date.now = () => n() + 3 * 60 * 1000; });   // calendar old: read again
  await p.click('.quick button[data-days="7"]');                                        // its calendar read is held
  await p.waitForTimeout(200);
  const day = p.locator('#trendTable button.rowbtn').filter({ hasText: '23' }).first();
  res.dayButtonFound = await day.count() > 0;
  await day.evaluate(b => b.click());   // the table is in a collapsed section; same handler as a tap
  await p.waitForTimeout(5000);
  res.totalsRequested = totals;
  res.controls = { from: await p.inputValue('#from'), to: await p.inputValue('#to') };
  res.hash = decodeURIComponent(new URL(p.url()).hash);
  res.pickedDayWins = res.controls.from === '2026-11-23' && res.controls.to === '2026-11-23' && /from=2026-11-23&to=2026-11-23/.test(res.hash)
    && totals.length >= 1 && totals[totals.length - 1] === '2026-11-23..2026-11-23';
  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
