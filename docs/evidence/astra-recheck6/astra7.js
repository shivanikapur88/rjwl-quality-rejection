// Astra sixth recheck: the older click's calendar answer (29 Nov, shift C) arrives AFTER the newer click's (30 Nov, shift A).
// The newest calendar read must win: production day, shift in the status line and the date limit stay at 30 Nov / A.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(p) { await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]'); await p.waitForSelector('#nav:not([hidden])', { timeout: 15000 }); }
(async () => {
  const res = {}; const errs = [];
  const browser = await chromium.launch();
  const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 } }); const p = await ctx.newPage();
  p.on('console', m => { if (m.type() === 'error' && !/50\d|40\d|Failed to load resource/.test(m.text())) errs.push(m.text()); });
  await signIn(p); await p.waitForTimeout(1200);
  let calls = 0;
  await ctx.route('**/api/reports/calendar', async r => {
    const n = ++calls; const real = await (await r.fetch()).json();
    const day = n === 1 ? '2026-11-29' : '2026-11-30', shift = n === 1 ? 'C' : 'A';
    await new Promise(res => setTimeout(res, n === 1 ? 2000 : 300));   // the older click's answer is slow
    r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ ...real, productionDate: day, currentShift: shift }) });
  });
  await p.evaluate(() => { const n = Date.now; Date.now = () => n() + 3 * 60 * 1000; });   // calendar old: read on each Show
  await p.fill('#from', '2026-11-26'); await p.fill('#to', '2026-11-26'); await p.click('#filters button[type=submit]');
  await p.waitForTimeout(200);
  await p.fill('#from', '2026-11-25'); await p.fill('#to', '2026-11-25'); await p.click('#filters button[type=submit]');
  await p.waitForTimeout(4000);
  res.calendarReads = calls;
  res.status = (await p.textContent('#status')).trim();
  res.maxDate = await p.$eval('#from', e => e.max);
  res.controls = { from: await p.inputValue('#from'), to: await p.inputValue('#to') };
  res.hash = decodeURIComponent(new URL(p.url()).hash);
  res.newestCalendarWins = calls >= 2 && res.maxDate === '2026-11-30' && /30 November|Nov(ember)? 30|30 Nov/.test(res.status) && /shift A/.test(res.status) && !/shift C/.test(res.status);
  res.latestSelectionWins = res.controls.from === '2026-11-25' && /from=2026-11-25/.test(res.hash);
  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
