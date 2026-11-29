// Sixth full Sonnet review: browser checks of the dashboard fixes.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(p, user = 'anita.s', pw = 'Demo-Pass-12345') {
  await p.goto(B); await p.fill('#user', user); await p.fill('#pass', pw);
  await p.click('#loginForm button[type=submit]'); await p.waitForSelector('#nav:not([hidden])', { timeout: 15000 });
}
const token = p => p.evaluate(() => JSON.parse(sessionStorage.getItem('qr.dashboard.session')).token);
(async () => {
  const out = process.argv[2]; const res = {}; const errs = [];
  const browser = await chromium.launch();
  const mk = async () => { const ctx = await browser.newContext({ viewport: { width: 1280, height: 800 } }); const p = await ctx.newPage();
    p.on('console', m => { if (m.type() === 'error' && !/50\d|401|Failed to load resource/.test(m.text())) errs.push(m.text()); }); return { ctx, p }; };

  // 1. A picked day stays when "today" moves on; a 7-day range moves.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1500);
    const real = JSON.parse(await (await p.request.get('http://127.0.0.1:5080/api/reports/calendar', { headers: { Authorization: 'Bearer ' + await token(p) } })).text());
    await p.click('summary:has-text("Show as table")');
    await p.locator('#trendTable button.rowbtn').last().click();
    await p.waitForTimeout(1500);
    const picked = await p.inputValue('#to');
    const next = new Date(real.productionDate + 'T00:00:00Z'); next.setUTCDate(next.getUTCDate() + 1); const nextDay = next.toISOString().slice(0, 10);
    await ctx.route('**/api/reports/calendar', r => r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ ...real, productionDate: nextDay, currentShift: 'A' }) }));
    await p.evaluate(() => { const n = Date.now; Date.now = () => n() + 3 * 60 * 1000; });
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(1800);
    res.pickedDayKept = { picked, after: await p.inputValue('#to'), from: await p.inputValue('#from') };
    res.pickedDayKeptOk = res.pickedDayKept.after === picked && res.pickedDayKept.from === picked;
    await p.evaluate(() => { const n = Date.now; Date.now = () => n() + 3 * 60 * 1000; });
    await p.click('.quick button[data-days="7"]'); await p.waitForTimeout(1800);
    res.quickRangeFollows = (await p.inputValue('#to')) === nextDay;
    await ctx.close(); }

  // 2. "Show" after a failed start retries; 3. focus after Try again; punctuation.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    let fail = true; await ctx.route('**/api/reports/calendar', r => fail ? r.fulfill({ status: 500, contentType: 'application/problem+json', body: JSON.stringify({ title: 'calendar down' }) }) : r.continue());
    await p.reload(); await p.waitForTimeout(1500);
    fail = false; await p.click('#filters button[type=submit]'); await p.waitForTimeout(2000);
    res.showRetriesAfterFailedStart = await p.isHidden('#error') && /production date/.test(await p.textContent('#status'));
    fail = true; await p.reload(); await p.waitForTimeout(1500); fail = false;
    await p.click('#error button:has-text("Try again")'); await p.waitForTimeout(2000);
    res.focusAfterTryAgain = await p.evaluate(() => document.activeElement && document.activeElement.id);
    await ctx.route('**/api/reports/totals*', r => r.fulfill({ status: 500, contentType: 'application/problem+json', body: JSON.stringify({ title: 'totals down' }) }));
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(1500);
    res.keptSelectionMessage = (await p.textContent('#error')).trim();
    await ctx.close(); }

  // 4. First load of the numbers fails: Try again offered.
  { const { ctx, p } = await mk(); await signIn(p); await p.waitForTimeout(1200);
    let fail = true; await ctx.route('**/api/reports/totals*', r => fail ? r.fulfill({ status: 500, body: '' }) : r.continue());
    await p.reload(); await p.waitForTimeout(1500);
    res.firstLoadFailureOffersTryAgain = await p.isVisible('#error button:has-text("Try again")');
    fail = false; await p.click('#error button:has-text("Try again")'); await p.waitForTimeout(2000);
    res.firstLoadRecovered = await p.isHidden('#error') && (await p.textContent('#tParts')).trim() !== '–';
    await ctx.close(); }

  // 5. Labels page: 401 shows "session expired".
  { const { ctx, p } = await mk(); await signIn(p, 'admin', 'Demo-Admin-Pass-1'); await p.goto(B + 'labels.html'); await p.waitForTimeout(1200);
    await ctx.route('**/api/admin/machines/*/qr.svg', r => r.fulfill({ status: 401, body: '' }));
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(2500);
    res.labelsExpiredMessage = await p.isVisible('#loginError') ? (await p.textContent('#loginError')).trim() : null;
    await ctx.close(); }

  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
