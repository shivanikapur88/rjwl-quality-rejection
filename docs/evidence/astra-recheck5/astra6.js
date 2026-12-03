// Astra fifth recheck: two Show presses whose calendar refreshes finish in reverse order: the LATEST press wins everywhere.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(p) { await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]'); await p.waitForSelector('#nav:not([hidden])', { timeout: 15000 }); }
(async () => {
  const res = {}; const errs = [];
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 } }); const p = await ctx.newPage();
  p.on('console', m => { if (m.type() === 'error' && !/50\d|40\d|Failed to load resource/.test(m.text())) errs.push(m.text()); });
  await signIn(p); await p.waitForTimeout(1200);
  const totals = [], entries = []; let calls = 0;
  await ctx.route('**/api/reports/totals*', r => { totals.push(new URL(r.request().url()).searchParams.get('fromDate')); r.continue(); });
  await ctx.route('**/api/reports/entries*', r => { entries.push(new URL(r.request().url()).searchParams.get('fromDate')); r.continue(); });
  await ctx.route('**/api/reports/calendar', async r => { const n = ++calls; await new Promise(res => setTimeout(res, n === 1 ? 2000 : 300)); r.continue(); });
  await p.evaluate(() => { const n = Date.now; Date.now = () => n() + 3 * 60 * 1000; });   // calendar old: read on each Show
  await p.fill('#from', '2026-11-26'); await p.fill('#to', '2026-11-26'); await p.click('#filters button[type=submit]');   // calendar answer slow
  await p.waitForTimeout(200);
  await p.fill('#from', '2026-11-25'); await p.fill('#to', '2026-11-25'); await p.click('#filters button[type=submit]');   // calendar answer fast
  await p.waitForTimeout(4000);
  res.totalsFrom = totals; res.entriesFrom = entries;
  res.controls = { from: await p.inputValue('#from'), to: await p.inputValue('#to') };
  res.hash = decodeURIComponent(new URL(p.url()).hash);
  res.latestWins = totals.length >= 1 && totals.every(f => f === '2026-11-25') && entries.every(f => f === '2026-11-25')
    && res.controls.from === '2026-11-25' && /from=2026-11-25/.test(res.hash);
  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
