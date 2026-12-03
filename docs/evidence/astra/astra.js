// Astra (Codex) review: browser checks of the dashboard fixes.
const { chromium } = require('playwright');
const fs = require('fs'); const path = require('path');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(p, user = 'anita.s', pw = 'Demo-Pass-12345') {
  await p.goto(B); await p.fill('#user', user); await p.fill('#pass', pw);
  await p.click('#loginForm button[type=submit]'); await p.waitForSelector('#nav:not([hidden])', { timeout: 15000 });
}
(async () => {
  const out = process.argv[2]; const res = {}; const errs = [];
  const browser = await chromium.launch();
  const mk = async () => { const ctx = await browser.newContext({ viewport: { width: 1280, height: 900 } }); const p = await ctx.newPage();
    p.on('console', m => { if (m.type() === 'error' && !/50\d|40\d|Failed to load resource/.test(m.text())) errs.push(m.text()); }); return { ctx, p }; };

  // 3. A clean selection (100 produced, 0 rejected): 0.00% without "counts missing"; the counts line is shown.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1500);
    await ctx.route('**/api/reports/totals*', async r => {
      const real = await (await r.fetch()).json();
      real.total = { ...real.total, quantity: 0, entries: 0, rate: { produced: 100, rejectedWithProduction: 0, rate: 0, coverage: null, rejectedWithoutCount: 0, rejectedOnZeroCount: 0, countSlots: 1, expectedSlots: 1 } };
      r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(real) });
    });
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(1500);
    res.cleanRate = (await p.textContent('#tRate')).trim();
    res.cleanNote = (await p.textContent('#dRate')).trim();
    res.cleanNoMissingWarning = !/missing|Partial/.test(res.cleanNote);
    await ctx.unroute('**/api/reports/totals*');
    await ctx.route('**/api/reports/totals*', async r => {
      const real = await (await r.fetch()).json();
      real.total = { ...real.total, rate: { produced: 1000, rejectedWithProduction: 10, rate: 0.01, coverage: 1, rejectedWithoutCount: 0, rejectedOnZeroCount: 0, countSlots: 40, expectedSlots: 63 } };
      r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(real) });
    });
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(1500);
    res.incompleteCountsNote = (await p.textContent('#dRate')).trim();
    res.incompleteCountsWarned = /⚠ Counts received for 40 of 63/.test(res.incompleteCountsNote);
    await p.screenshot({ path: out + '/astra-counts-line.png', clip: { x: 0, y: 200, width: 1280, height: 330 } });
    await ctx.close(); }

  // 2. CSV: an unquoted 1,200 is refused with its line number before anything is sent.
  { const { ctx, p } = await mk(); await signIn(p, 'admin', 'Demo-Admin-Pass-1'); await p.waitForTimeout(1500);
    let posted = 0; await ctx.route('**/api/admin/production-counts', r => { posted++; r.continue(); });
    const f = path.join(out, 'astra-1200.csv'); fs.writeFileSync(f, 'shop,machine,date,shift,produced\nGDC,DEV-GDC-01,2026-11-20,A,1,200\n');
    await p.setInputFiles('#prodFile', f); await p.click('#prodCheck'); await p.waitForTimeout(1200);
    res.csvMessage = (await p.textContent('#prodResult')).trim().slice(0, 200);
    res.csvRefusedBeforeSending = posted === 0 && /Line 2: 6 fields, but the header has 5/.test(res.csvMessage);
    res.saveStaysDisabled = await p.isDisabled('#prodApply');
    fs.unlinkSync(f);
    await ctx.close(); }

  // 8. A link with a shift that is no longer in the calendar keeps it.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    let sent = null; await ctx.route('**/api/reports/totals*', r => { sent = new URL(r.request().url()).searchParams.get('shiftCode'); r.continue(); });
    await p.goto(B + '#from=2026-11-20&to=2026-11-21&shift=D'); await p.waitForTimeout(2000);
    res.retiredShiftKept = { selected: await p.inputValue('#shift'), sentToServer: sent, error: (await p.isVisible('#error')) ? (await p.textContent('#error')).trim().slice(0, 80) : null };
    res.retiredShiftNotSilentlyAll = res.retiredShiftKept.selected === 'D' && res.retiredShiftKept.sentToServer === 'D';
    await ctx.close(); }

  // 7. Entries follow the totals' shops when a shop is left out of the totals.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    await ctx.route('**/api/reports/totals*', async r => { const j = await (await r.fetch()).json(); j.unavailableShops = ['GDC']; r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(j) }); });
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(1800);
    res.entriesWithoutGdc = await p.evaluate(() => ![...document.querySelectorAll('#entries tbody tr')].some(tr => /\bGDC\b/.test(tr.textContent)));
    res.entriesNote = (await p.textContent('#entriesNote')).trim();
    await ctx.close(); }

  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
