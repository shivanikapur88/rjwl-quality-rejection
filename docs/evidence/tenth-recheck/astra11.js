// Astra tenth recheck (Z8): Show 24 Nov is held, 25 Nov is TYPED without pressing Show, then the tab is shown again (background
// refresh). The background refresh must not request or commit the typed 25 Nov; the held Show 24 Nov must win.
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
  const totals = []; let held = 0;
  await ctx.route('**/api/reports/totals*', async r => {
    const u = new URL(r.request().url()); const range = u.searchParams.get('fromDate') + '..' + u.searchParams.get('toDate'); totals.push(range);
    if (range === '2026-11-24..2026-11-24' && held++ === 0) await new Promise(res => setTimeout(res, 3000));   // Show 24 Nov is slow
    r.continue();
  });
  await p.evaluate(() => { const n = Date.now; Date.now = () => n() + 6 * 60 * 1000; });   // numbers old: the tab refresh is due
  await p.fill('#from', '2026-11-24'); await p.fill('#to', '2026-11-24'); await p.click('#filters button[type=submit]');   // Show 24 Nov (held)
  await p.waitForTimeout(300);
  await p.fill('#from', '2026-11-25'); await p.fill('#to', '2026-11-25');                  // typed, Show NOT pressed
  await p.evaluate(() => document.dispatchEvent(new Event('visibilitychange')));          // the tab is shown again
  await p.waitForTimeout(5000);
  res.totalsRequested = totals;
  res.hash = decodeURIComponent(new URL(p.url()).hash);
  res.typedNotRequested = !totals.includes('2026-11-25..2026-11-25');
  res.shownIs24 = /from=2026-11-24&to=2026-11-24/.test(res.hash) && totals[totals.length - 1] === '2026-11-24..2026-11-24';
  res.pass = res.typedNotRequested && res.shownIs24;
  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
