// Astra recheck: browser checks of the dashboard fixes.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(p) { await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]'); await p.waitForSelector('#nav:not([hidden])', { timeout: 15000 }); }
(async () => {
  const res = {}; const errs = [];
  const browser = await chromium.launch();
  const mk = async () => { const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 } }); const p = await ctx.newPage();
    p.on('console', m => { if (m.type() === 'error' && !/50\d|40\d|Failed to load resource/.test(m.text())) errs.push(m.text()); }); return { ctx, p }; };
  // 5. Totals leave GDC out: the entries are asked again with excludeShops=GDC (server side, before the limit).
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    const entryUrls = [];
    await ctx.route('**/api/reports/entries*', r => { entryUrls.push(r.request().url()); r.continue(); });
    await ctx.route('**/api/reports/totals*', async r => { const j = await (await r.fetch()).json(); j.unavailableShops = ['GDC']; r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(j) }); });
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(2000);
    res.secondRequestExcludesGdc = entryUrls.some(u => new URL(u).searchParams.get('excludeShops') === 'GDC');
    res.listHasNoGdc = await p.evaluate(() => ![...document.querySelectorAll('#entries tbody tr')].some(tr => /\bGDC\b/.test(tr.textContent)));
    res.listNotEmpty = await p.evaluate(() => document.querySelectorAll('#entries tbody tr').length > 0);
    res.entriesNote = (await p.textContent('#entriesNote')).trim();
    await ctx.close(); }
  // 6. A retired shift code with a hyphen (N-1) is kept and sent.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    let sent = null; await ctx.route('**/api/reports/totals*', r => { sent = new URL(r.request().url()).searchParams.get('shiftCode'); r.continue(); });
    await p.goto(B + '#from=2026-11-20&to=2026-11-21&shift=N-1'); await p.waitForTimeout(2000);
    res.retiredN1 = { selected: await p.inputValue('#shift'), sent, error: (await p.isVisible('#error')) ? (await p.textContent('#error')).trim().slice(0, 60) : null };
    res.retiredN1Kept = res.retiredN1.selected === 'N-1' && res.retiredN1.sent === 'N-1' && !res.retiredN1.error;
    await ctx.close(); }
  // 4. Rate undefined (0 produced) still shows completeness.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    await ctx.route('**/api/reports/totals*', async r => { const j = await (await r.fetch()).json();
      j.total = { ...j.total, rate: { produced: 0, rejectedWithProduction: 0, rate: null, coverage: 0, rejectedWithoutCount: 2, rejectedOnZeroCount: 0, countSlots: 1, expectedSlots: 2 } };
      r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(j) }); });
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(1500);
    res.undefinedRateNote = (await p.textContent('#dRate')).trim();
    res.undefinedRateShowsCompleteness = /⚠ Counts received for 1 of 2/.test(res.undefinedRateNote);
    await ctx.close(); }
  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
