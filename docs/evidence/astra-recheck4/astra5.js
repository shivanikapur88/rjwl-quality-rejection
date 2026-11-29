// Astra fourth recheck: a date typed while the CALENDAR refresh is held open must not reach that load; a range that follows
// "today" still moves on with the calendar (regression).
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(p) { await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]'); await p.waitForSelector('#nav:not([hidden])', { timeout: 15000 }); }
(async () => {
  const res = {}; const errs = [];
  const browser = await chromium.launch();
  const mk = async () => { const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 } }); const p = await ctx.newPage();
    p.on('console', m => { if (m.type() === 'error' && !/50\d|40\d|Failed to load resource/.test(m.text())) errs.push(m.text()); }); return { ctx, p }; };
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    const totalsFrom = [];
    await ctx.route('**/api/reports/totals*', r => { totalsFrom.push(new URL(r.request().url()).searchParams.get('fromDate')); r.continue(); });
    let holdCal = true;
    await ctx.route('**/api/reports/calendar', async r => { if (holdCal) await new Promise(res => setTimeout(res, 1500)); r.continue(); });
    await p.evaluate(() => { const n = Date.now; Date.now = () => n() + 3 * 60 * 1000; });   // the calendar is old: refreshed on Show
    await p.fill('#from', '2026-11-27'); await p.fill('#to', '2026-11-27');
    await p.click('#filters button[type=submit]');
    await p.waitForTimeout(300); await p.fill('#from', '2026-11-25');   // typed while the calendar is being read
    await p.waitForTimeout(3000);
    res.totalsFromDates = totalsFrom;
    res.hash = decodeURIComponent(new URL(p.url()).hash);
    res.appliedSelectionUsed = totalsFrom.length >= 1 && totalsFrom[totalsFrom.length - 1] === '2026-11-27' && /from=2026-11-27/.test(res.hash);
    await ctx.close(); }
  // Regression: a 7-day range ending "today" moves on when the calendar moves to the next day.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    await p.click('.quick button[data-days="7"]'); await p.waitForTimeout(1200);
    const tok = await p.evaluate(() => JSON.parse(sessionStorage.getItem('qr.dashboard.session')).token);
    const real = JSON.parse(await (await p.request.get('http://127.0.0.1:5080/api/reports/calendar', { headers: { Authorization: 'Bearer ' + tok } })).text());
    const next = new Date(real.productionDate + 'T00:00:00Z'); next.setUTCDate(next.getUTCDate() + 1); const nextDay = next.toISOString().slice(0, 10);
    await ctx.route('**/api/reports/calendar', r => r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ ...real, productionDate: nextDay }) }));
    await p.evaluate(() => { const n = Date.now; Date.now = () => n() + 3 * 60 * 1000; });
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(1800);
    res.followsToday = { to: await p.inputValue('#to'), expected: nextDay, hashTo: new URL(p.url()).hash.includes('to=' + nextDay) };
    res.followsTodayOk = res.followsToday.to === nextDay && res.followsToday.hashTo;
    await ctx.close(); }
  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
