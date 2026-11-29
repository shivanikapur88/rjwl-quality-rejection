// Astra second recheck: browser checks of the dashboard fixes.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(p) { await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]'); await p.waitForSelector('#nav:not([hidden])', { timeout: 15000 }); }
(async () => {
  const res = {}; const errs = [];
  const browser = await chromium.launch();
  const mk = async () => { const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 } }); const p = await ctx.newPage();
    p.on('console', m => { if (m.type() === 'error' && !/50\d|40\d|Failed to load resource/.test(m.text())) errs.push(m.text()); }); return { ctx, p }; };
  // 6. The start date is edited while the totals are on their way: every request of that load uses the applied dates.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    const entryFroms = [];
    await ctx.route('**/api/reports/entries*', r => { entryFroms.push(new URL(r.request().url()).searchParams.get('fromDate')); r.continue(); });
    await ctx.route('**/api/reports/totals*', async r => { await new Promise(res => setTimeout(res, 1500)); const j = await (await r.fetch()).json(); j.unavailableShops = ['GDC']; r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(j) }); });
    await p.fill('#from', '2026-11-27'); await p.fill('#to', '2026-11-27');
    await p.click('#filters button[type=submit]');
    await p.waitForTimeout(300); await p.fill('#from', '2026-11-25');   // edited WITHOUT pressing Show
    await p.waitForTimeout(3000);
    res.entriesFromDates = entryFroms;
    res.allRequestsUseAppliedDates = entryFroms.length >= 2 && entryFroms.every(f => f === '2026-11-27');
    await ctx.close(); }
  // 5. Counts were due but none arrived.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    await ctx.route('**/api/reports/totals*', async r => { const j = await (await r.fetch()).json();
      j.total = { ...j.total, rate: { produced: 0, rejectedWithProduction: 0, rate: null, coverage: 0, rejectedWithoutCount: 3, rejectedOnZeroCount: 0, countSlots: 0, expectedSlots: 2 } };
      r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(j) }); });
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(1500);
    res.noCountsNote = (await p.textContent('#dRate')).trim();
    res.noCountsShown = /No production counts received yet\. ⚠ Counts received for 0 of 2/.test(res.noCountsNote);
    await ctx.close(); }
  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
