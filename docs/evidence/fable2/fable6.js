// Complete Fable review (after the fifth Sonnet review): browser checks of the dashboard / desktop-app fixes.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
async function signIn(page) {
  await page.goto(B);
  await page.fill('#user', 'anita.s'); await page.fill('#pass', 'Demo-Pass-12345');
  await page.click('#loginForm button[type=submit]');
  await page.waitForSelector('#nav:not([hidden])', { timeout: 15000 });
}
(async () => {
  const out = process.argv[2]; const res = {}; const errs = [];
  const browser = await chromium.launch();
  const mk = async (w, h) => { const ctx = await browser.newContext({ viewport: { width: w, height: h } }); const p = await ctx.newPage();
    p.on('console', m => { if (m.type() === 'error' && !/503|500|401|Failed to load resource/.test(m.text())) errs.push(m.text()); }); return { ctx, p }; };

  // M1: start-up failure offers "Try again" and recovers.
  { const { ctx, p } = await mk(1280, 800); await signIn(p); await p.waitForTimeout(1500);
    let fail = true;
    await ctx.route('**/api/reports/calendar', r => fail ? r.fulfill({ status: 503, body: '' }) : r.continue());
    await p.reload(); await p.waitForTimeout(1500);
    res.startFailedShowsTryAgain = await p.isVisible('#error button:has-text("Try again")');
    fail = false; await p.click('#error button:has-text("Try again")'); await p.waitForTimeout(2000);
    res.recoveredAfterTryAgain = (await p.isHidden('#error')) && /production date/.test(await p.textContent('#status'));
    res.statusShowsTime = /Numbers as of \d/.test(await p.textContent('#status'));
    // M2: the calendar moves on while the window stays open (served date changes, 3 minutes pass).
    const real = JSON.parse(await (await p.request.get('http://127.0.0.1:5080/api/reports/calendar', { headers: { Authorization: 'Bearer ' + await p.evaluate(() => JSON.parse(sessionStorage.getItem('qr.dashboard.session')).token) } })).text());
    const next = new Date(real.productionDate + 'T00:00:00Z'); next.setUTCDate(next.getUTCDate() + 1); const nextDay = next.toISOString().slice(0, 10);
    await ctx.route('**/api/reports/calendar', r => r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ ...real, productionDate: nextDay, currentShift: 'A' }) }));
    await p.evaluate(() => { const n = Date.now; Date.now = () => n() + 3 * 60 * 1000; });
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(2000);
    res.calendarRefreshed = { to: await p.inputValue('#to'), max: await p.getAttribute('#to', 'max'), expected: nextDay, status: (await p.textContent('#status')).slice(0, 70) };
    res.calendarRefreshedOk = res.calendarRefreshed.to === nextDay && res.calendarRefreshed.max === nextDay;
    await ctx.close(); }

  // L1 future end date clamped; M3 focus ring inside quick buttons; L3 entries error; L5 1024 bar height.
  { const { ctx, p } = await mk(1024, 800); await signIn(p); await p.waitForTimeout(1500);
    const today = await p.getAttribute('#to', 'max');
    await p.goto(B + '#from=2026-11-20&to=2099-12-25'); await p.waitForTimeout(1800);
    res.futureToClamped = (await p.inputValue('#to')) === today;
    res.filterBarHeight1024 = await p.evaluate(() => document.querySelector('#dash > .filters').getBoundingClientRect().height);
    await p.screenshot({ path: out + '/fable6-1024.png' });
    await p.focus('#from'); for (let i = 0; i < 12; i++) { await p.keyboard.press('Tab'); if (await p.evaluate(() => document.activeElement.closest('.quick') !== null)) break; }
    res.quickFocusOutlineOffset = await p.evaluate(() => getComputedStyle(document.activeElement).outlineOffset);
    await ctx.route('**/api/reports/entries*', r => r.fulfill({ status: 500, body: '' }));
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(1500);
    res.entriesErrorIsAlert = await p.evaluate(() => !!document.querySelector('#entries p.error[role=alert]'));
    await ctx.close(); }

  // L2 expired session message.
  { const { ctx, p } = await mk(1280, 800); await signIn(p); await p.waitForTimeout(1500);
    await ctx.route('**/api/reports/totals*', r => r.fulfill({ status: 401, body: '' }));
    await p.click('#filters button[type=submit]'); await p.waitForTimeout(2500);
    res.expiredMessage = await p.isVisible('#loginError') ? await p.textContent('#loginError') : null;
    res.userFocused = await p.evaluate(() => document.activeElement && document.activeElement.id);
    await ctx.close(); }

  // L4 phone chart shows the newest day; L5 labels header one line and help gap.
  { const { ctx, p } = await mk(360, 780); await signIn(p); await p.waitForTimeout(1500);
    const today = await p.getAttribute('#to', 'max'); const d = new Date(today + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() - 25);
    await p.goto(B + '#from=' + d.toISOString().slice(0, 10) + '&to=' + today); await p.waitForTimeout(2000);
    res.phoneChartScrolledToEnd = await p.evaluate(() => { const h = document.getElementById('trend'); return h.scrollWidth <= h.clientWidth || Math.abs(h.scrollLeft + h.clientWidth - h.scrollWidth) < 2; });
    await p.screenshot({ path: out + '/fable6-phone-trend.png' });
    await ctx.close(); }
  { const { ctx, p } = await mk(360, 780);
    await p.goto(B); await p.fill('#user', 'admin'); await p.fill('#pass', 'Demo-Admin-Pass-1'); await p.click('#loginForm button[type=submit]');
    await p.waitForSelector('#nav:not([hidden])'); await p.goto(B + 'labels.html'); await p.waitForTimeout(1500);
    res.labelsBrandHeight = await p.evaluate(() => document.querySelector('.brand').getBoundingClientRect().height);
    res.labelsHelpGap = await p.evaluate(() => { const f = document.querySelector('form'); const h = document.querySelector('p.help'); return Math.round(h.getBoundingClientRect().top - f.getBoundingClientRect().bottom); });
    await p.screenshot({ path: out + '/fable6-labels-360.png' });
    await ctx.close(); }

  // L6 / desktop app: dark theme-color, manifest still installable.
  { const { ctx, p } = await mk(1280, 800); await p.goto(B);
    res.themeColors = await p.evaluate(() => [...document.querySelectorAll('meta[name=theme-color]')].map(m => m.media + ' ' + m.content));
    const cdp = await ctx.newCDPSession(p); await p.waitForTimeout(1500);
    res.installabilityErrors = (await cdp.send('Page.getInstallabilityErrors')).installabilityErrors;
    await ctx.close(); }

  res.consoleErrors = errs;
  console.log(JSON.stringify(res, null, 2));
  await browser.close();
})();
