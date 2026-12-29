// Shop-floor register, stage B2: the SYNTHETIC two-day shift walkthrough driven through the real screens (Chromium), with
// the failure cases, screenshots at phone, tablet and desktop widths (English and Hindi) and axe accessibility checks.
// It runs against a FRESH test database seeded by seed.js (run.sh does both). NEVER point it at a plant server.
//   node walkthrough.js <baseUrl> <outDir> [axe.min.js]
// Writes <outDir>/screenshots/*.jpg, screenshots.md, results.json and summary.txt; exits 1 if any check fails.
'use strict';
const finishCancel = require('./finish_cancel.js');
const fs = require('fs'), path = require('path');
const { chromium } = require('playwright');
const { seed, call, login, PW } = require('./seed');
const crypto = require('crypto');
const { patchXlsx } = require('./xlsx_patch');

const BASE = process.argv[2] || 'http://127.0.0.1:5091';
const OUT = process.argv[3] || 'register-e2e';
const AXE = process.argv[4] || '';
const SHOTS = path.join(OUT, 'screenshots');
if (require.main === module) fs.mkdirSync(SHOTS, { recursive: true });   // Astra R82 (eleventh review) L2: the helpers can be loaded by a check
const VIEW = { phone: { width: 390, height: 844 }, tablet: { width: 800, height: 1280 }, landscape: { width: 1280, height: 800 }, desktop: { width: 1440, height: 900 } };
const VIEW_NAME = { phone: 'phone 390×844', tablet: 'Android tablet portrait 800×1280', landscape: 'Android tablet landscape 1280×800', desktop: 'desktop 1440×900' };
const axeSrc = AXE && fs.existsSync(AXE) ? fs.readFileSync(AXE, 'utf8') : null;
const results = [], shots = [], axeRuns = [];

function check(name, ok, detail = '') {
  results.push({ name, ok: !!ok, detail: String(detail || '') });
  console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}${detail ? ' — ' + detail : ''}`);
  return !!ok;
}
// B14: the build under test (its script folder, tablet database version and app number); older builds are named by their commit
const CUR = 'B14', CUR_DIR = 'b14', CUR_DB = 7, CUR_APP = 14, NEXT = 'B15', NEXT_DIR = 'b15';
const addDays = (iso, n) => { const d = new Date(iso + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };

// ------------------------------------------------------------------------------------------------------------ browser actors
async function actor(browser, user, view, { sw = false } = {}) {
  const ctx = await browser.newContext({ viewport: VIEW[view], locale: 'en-IN', timezoneId: 'Asia/Kolkata', serviceWorkers: sw ? 'allow' : 'block' });
  // R53 (Fable UI/UX F29): "About this tablet" keeps its technical rows under "Details for IT"; the walkthrough reads them, so it opens
  // that section whenever the panel is drawn (the screenshots show it open below the operator rows)
  await ctx.addInitScript(() => { const go = () => { try { new MutationObserver(() => { const d = document.getElementById('aboutTech'); if (d && !d.open && !d.dataset.seen) { d.dataset.seen = '1'; d.open = true; } }).observe(document, { childList: true, subtree: true }); } catch { } }; go(); });
  const a = { ctx, user, errors: [] };
  a.page = await newPage(a);
  return a;
}
async function newPage(a) {
  const page = await a.ctx.newPage();
  page.on('pageerror', e => a.errors.push(e.message));
  // a refused request is logged by the browser as "Failed to load resource"; that is the refusal under test, not a script error
  page.on('console', m => { if (m.type() === 'error' && !/Failed to load resource|net::ERR_/.test(m.text())) a.errors.push(m.text()); });
  return page;
}
// B13 (Astra H2): an older build of the register as a tablet ran it: its page (which names its own scripts) and those scripts, all
// from one commit. Since B13 the current page loads its scripts from a build folder (b13/), so an older build is served whole.
const gitFile = (rev, f) => { try { return require('child_process').execFileSync('git', ['-C', path.resolve(__dirname, '../../..'), 'show', rev + ':' + f], { encoding: 'utf8', maxBuffer: 1 << 26 }); } catch { return null; } };
function oldBuild(rev) {
  const f = n => gitFile(rev, 'src/Quality.Api/wwwroot/register/' + n);
  const b = { 'index.html': f('index.html'), 'i18n.js': f('i18n.js'), 'outbox.js': f('outbox.js'), 'register.js': f('register.js'), 'sw.js': f('sw.js') };
  return Object.values(b).every(Boolean) ? b : null;
}
/** Serves build b (oldBuild) on a page or a whole context; resolves a function that stops serving it. withSw: its worker too. */
async function routeBuild(target, b, withSw = false) {
  const html = r => r.fulfill({ status: 200, contentType: 'text/html; charset=utf-8', body: b['index.html'] });
  const js = n => r => r.fulfill({ status: 200, contentType: 'text/javascript', body: b[n] });
  const routes = [[/\/register\/(index\.html)?$/, html], ...['i18n.js', 'outbox.js', 'register.js'].concat(withSw ? ['sw.js'] : []).map(n => ['**/register/' + n, js(n)])];
  for (const [u, h] of routes) await target.route(u, h);
  return async () => { for (const [u, h] of routes) await target.unroute(u, h); };
}
async function signIn(page, user) {
  if (!page.url().includes('/register/')) await page.goto(BASE + '/register/');
  await page.waitForSelector('#loginForm');
  await page.fill('#user', user); await page.fill('#pass', PW);
  await page.click('#loginForm button[type=submit]');
  await page.waitForSelector('#app:not([hidden]) h2');
  await settle(page);
}
/** Signs out; confirms "Sign out anyway" when entries are still on the tablet. */
async function signOut(page) {
  await page.locator('#signout').click();
  await page.waitForSelector('#dlg[open], #loginForm:visible', { timeout: 15000 });
  if (await page.locator('#dlg[open]').count()) await page.click('#dlgOk');
  await page.waitForSelector('#loginForm', { timeout: 15000 }); await settle(page);
}
async function settle(page) { await page.waitForLoadState('networkidle').catch(() => { }); await page.waitForTimeout(150); }
const text = page => page.evaluate(() => document.getElementById('app').innerText);

// B11: a value that reaches the screen as "null", "undefined" or "NaN" (a DOM append of a missing note) is named here
const strays = [];
async function shot(page, name, view, desc, opts = {}) {
  const prev = page.viewportSize();
  const change = VIEW[view] && (prev.width !== VIEW[view].width || prev.height !== VIEW[view].height);
  if (change) { await page.setViewportSize(VIEW[view]); await page.waitForTimeout(200); }
  const file = `${name}_${view}.jpg`;
  // R53 (Fable UI/UX F19): the synthetic evidence pack carries no company mark: the dashboard's header logo is hidden in captures
  await page.evaluate(keep => { const t = document.getElementById('toast'); if (t && !keep) t.hidden = true; document.querySelectorAll('.brand-logo').forEach(i => { i.style.visibility = 'hidden'; }); window.scrollTo(0, 0); }, !!opts.keepToast);
  await page.screenshot({ path: path.join(SHOTS, file), fullPage: true, type: 'jpeg', quality: 82 });
  shots.push({ file, view: VIEW_NAME[view], desc });
  const stray = await page.evaluate(() => document.body.innerText.split('\n').map(s => s.trim()).filter(s => /^(null|undefined|NaN|\[object Object\])$/.test(s)));
  if (stray.length) strays.push(`${file}: ${stray.join(', ')}`);
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  if (view === 'phone' || view === 'tablet') check(`layout: ${name} fits the ${VIEW_NAME[view]} without sideways scrolling`, overflow <= 0, overflow > 0 ? `${overflow}px too wide` : '');
  if (change) { await page.setViewportSize(prev); await page.waitForTimeout(100); }
}

async function axe(page, label) {
  if (!axeSrc) return;
  if (!(await page.evaluate(() => typeof window.axe !== 'undefined'))) await page.evaluate(axeSrc);
  const v = await page.evaluate(async () => (await window.axe.run(document, { runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'] } }))
    .violations.map(x => ({ id: x.id, impact: x.impact, nodes: x.nodes.length, help: x.help })));
  axeRuns.push({ label, violations: v });
  const bad = v.filter(x => x.impact === 'serious' || x.impact === 'critical');
  check(`axe: ${label} has no serious or critical WCAG 2.1 AA violation`, bad.length === 0, bad.map(x => `${x.id}×${x.nodes}`).join(', '));
}

// ------------------------------------------------------------------------------------------------------------ operator steps
const onStart = page => page.locator('h2', { hasText: /^(Start your shift|अपनी शिफ्ट शुरू करें)$/i }).isVisible();
async function startShift(page, { station, shift = 'A', date, machines = [] }) {
  // The handover heading can still be present while Close is refreshing the
  // context. Wait for an actionable destination before choosing the path.
  const change = page.getByRole('button', { name: 'Change station or machines' });
  const start = page.locator('select[name=date]');
  await start.or(change).first().waitFor({ state: 'visible', timeout: 30000 });
  if (!(await start.isVisible())) { await change.click(); await start.waitFor(); }
  await page.locator('label.choice', { has: page.locator('input[name=station]'), hasText: station }).locator('input').check();
  await page.locator(`input[name=shift][value="${shift}"]`).check();
  await page.locator('select[name=date]').selectOption(date);
  for (const c of await page.locator('input[name=machine]').all()) await c.uncheck();
  for (const m of machines) await page.locator(`input[name=machine][value="${m}"]`).check();
  await page.locator('#app form button[type=submit]').click();
  // B4 (Astra M4): a shift that is already final is refused at the start screen (its reason is shown there)
  await page.waitForSelector('#outboxCount, #app form p.error[role=alert]:not([hidden])', { timeout: 15000 });
  await settle(page);
}
async function openAction(page, label) {
  await page.locator('.actions button', { hasText: new RegExp(`^${label.replace(/[/]/g, '\\/')}$`) }).click();
  await page.waitForSelector('form h2');
}
const radio = (page, name, value) => page.locator(`input[type=radio][name="${name}"][value="${value}"]`).check();
async function pickDie(page, die) { await page.locator('label.choice', { has: page.locator('input[name=dieId]'), hasText: new RegExp(`^${die}$`) }).locator('input').check(); }
async function save(page) { await page.locator('#app form button[type=submit]').click(); await page.waitForSelector('#outboxCount', { timeout: 15000 }); }
/** Every entry of the person has reached the server: the tablet's outbox is empty and no entry shows a tablet state. */
async function sent(page) {
  await page.waitForFunction(() => { const n = document.getElementById('outboxCount'); return n && n.className === 'note' && n.textContent.length > 0 && !document.querySelector('.chip.saved, .chip.awaiting, .chip.refused'); }, null, { timeout: 30000 });
  await settle(page);
}
async function fillProduction(page, { machine, produced, model, die, noRejects }) {
  await openAction(page, 'Production count');
  await radio(page, 'machineId', machine);
  await page.locator('input[name=produced]').fill(String(produced));
  if (model) await page.locator('select[name=modelId]').selectOption({ label: model });
  if (die) await pickDie(page, die);
  if (noRejects) await page.locator('input[name=noRejects]').check();
}
async function production(page, o) { await fillProduction(page, o); await save(page); }
// R97: wait for each submission's own reply. Save hides the preceding
// error synchronously and re-enables the button after handling refusal.
const saveAndReadRefusal = async (page, expected) => {
  const submit = page.locator('#app form button[type=submit]');
  await submit.click();
  const reply = page.locator('#app form .error:visible').filter({hasText:expected});
  await reply.waitFor({timeout:10000});
  await page.locator('#app form button[type=submit]:enabled').waitFor({timeout:10000});
  return reply.innerText();
};
async function fillReject(page, { machine, category, defect, qty, model, die, remarks }) {
  await openAction(page, 'Reject');
  if (machine) await radio(page, 'machineId', machine);
  if (category && await page.locator(`input[name=category][value="${category}"]`).count()) await radio(page, 'category', category);
  if (defect) await radio(page, 'defect', defect);
  await page.locator('input[name=quantity]').fill(String(qty));
  if (model) await page.locator('select[name=modelId]').selectOption({ label: model });
  if (die) await pickDie(page, die);
  if (remarks) await page.locator('textarea[name=remarks]').fill(remarks);
}
async function reject(page, o) { await fillReject(page, o); await save(page); }
async function leak(page, { machine, wheel, cast, result }) {
  await openAction(page, 'Leak test');
  await radio(page, 'machineId', machine);
  await page.locator('input[name=wheelId]').fill(wheel);
  await page.locator('input[name=castingDate]').fill(cast);
  await radio(page, 'leakResult', result);
  await save(page);
}
async function rework(page, { stage, op, cause, n = 1 }) {
  await openAction(page, 'Rework');
  await radio(page, 'reworkStage', stage);
  await radio(page, 'reworkOperation', op);
  if (cause) await radio(page, 'defect', cause);
  await page.locator('input[name=operations]').fill(String(n));
  await save(page);
}
async function transfer(page, { dir, from, to, qty }) {
  await openAction(page, 'Transfer / return');
  await radio(page, 'direction', dir);
  await page.locator('select[name=fromLocation]').selectOption(from);
  await page.locator('select[name=toLocation]').selectOption(to);
  await page.locator('input[name=quantity]').fill(String(qty));
  await save(page);
}
async function wip(page, { area, qty }) {
  await openAction(page, 'WIP count');
  await radio(page, 'wipLocation', area);
  await page.locator('input[name=countedQuantity]').fill(String(qty));
  await save(page);
}
const card = (page, re) => page.locator('li.entry', { hasText: re });
async function closeMyShift(page) {
  await page.getByRole('button', { name: 'Hand over / close my shift' }).click();
  await page.waitForSelector('h2:text("Hand over / close my shift")');
  await settle(page);
}

// ------------------------------------------------------------------------------------------------------------ reviewer steps
/** R82 (Astra R81 L1, L2): every handover the page reads, by exactly the shop, day and shift asked (the last answer of each), so a
 *  check binds what the card shows to the answer for the shift it means. */
const HO = new WeakMap();
function watchHandover(page) {
  if (HO.has(page)) return;
  const seen = new Map(); HO.set(page, seen);
  page.on('request', async request => {
    const u = new URL(request.url());
    if (!u.pathname.endsWith('/api/register/shifts/handover') || request.method() !== 'GET') return;
    const k = [u.searchParams.get('shopId'), u.searchParams.get('productionDate'), u.searchParams.get('shiftCode')].join('|');
    // A refresh invalidates the last result immediately. A late older answer cannot replace it.
    const slot = { answer: null };
    seen.set(k, slot);
    try {
      const r = await request.response();
      if (r?.status() === 200) slot.answer = await r.json();
    } catch { /* a cancelled request leaves this slot empty */ }
  });
}
async function closeHandover(page) {
  HO.get(page).clear();
  await page.getByRole('button', { name: 'Close shift', exact: true }).click();
}
/** The QM's handover screen as drawn: the filters (shop, day, shift), the card's chip, its rows of who worked, the operators whose
 *  handover is not confirmed, the exceptions listed and whether a Close shift button is there. */
const handoverState = page => page.evaluate(() => {
  const f = document.querySelectorAll('.filters select'), d = document.querySelector('.filters input[type=date]');
  const card = [...document.querySelectorAll('section.card')].find(c => (c.querySelector('h2')?.textContent || '').toLowerCase() === 'handover and shift close');
  return { shop: f[0]?.value ?? null, date: d?.value ?? null, shift: f[1]?.value ?? null, card: !!card,
    closedChip: !!card?.querySelector('.chip.ok'), chip: card?.querySelector('.chip')?.textContent.trim() ?? null,
    closeBtn: !!card && [...card.querySelectorAll('button')].some(b => b.textContent.trim() === 'Close shift'),
    rows: card ? [...card.querySelectorAll('table tbody tr')].map(tr => [...tr.children].map(c => c.textContent.trim())) : [],
    pending: card ? [...card.querySelectorAll('.note.warn li > span')].map(x => x.textContent.trim()) : [],
    exceptions: card ? [...card.querySelectorAll('ul:not(.list) > li')].map(x => x.textContent.trim()) : [] };
});
/** R82 (Astra R81 L1, L2): waits (bounded) until the handover screen shows exactly the shop, day and shift `want`, the server's last
 *  answer for that very shift is in, and `pred(state, answer)` holds; on timeout it says so (ok false, with the last state seen and a
 *  capture of the card), never passing on another shift's screen or on a screen drawn before the answer it needs. */
async function waitHandover(page, want, pred, name, ms = 30000) {
  watchHandover(page);
  const key = [want.shop, want.date, want.shift].join('|'), end = Date.now() + ms;
  let s = null, api = null;
  while (Date.now() < end) {
    s = await handoverState(page).catch(() => null); api = HO.get(page).get(key)?.answer || null;
    if (s && s.card && s.shop === want.shop && s.date === want.date && s.shift === want.shift && api
      && String(api.shopId) === want.shop && api.productionDate === want.date && api.shiftCode === want.shift
      && s.chip === 'Shop-shift: ' + api.status && pred(s, api)) return { ok: true, s, api, detail: '' };
    await page.waitForTimeout(250);
  }
  if (name) await page.screenshot({ path: path.join(SHOTS, `FAILED_${name}.jpg`), type: 'jpeg', quality: 80 }).catch(() => { });
  return { ok: false, s, api, detail: `timed out after ${ms / 1000} s; screen ${s ? [s.shop, s.date, s.shift, s.chip].join(' / ') : 'unread'}; server ${api ? api.status : 'no answer for ' + key}` };
}
/** R82 (Astra's eighth review, low): waits (bounded) until the screen's text matches `re` (and, given, `pred(text)` holds); on
 *  timeout it says so (ok false, with the start of the last text seen and a capture), never passing on an earlier screen. */
async function waitScreen(page, re, name, ms = 30000, pred = null) {
  const end = Date.now() + ms;
  let t = '';
  while (Date.now() < end) {
    t = await text(page).catch(() => '');
    if (re.test(t) && (!pred || pred(t))) return { ok: true, t, detail: '' };
    await page.waitForTimeout(250);
  }
  if (name) await page.screenshot({ path: path.join(SHOTS, `FAILED_${name}.jpg`), type: 'jpeg', quality: 80 }).catch(() => { });
  return { ok: false, t, detail: `timed out after ${ms / 1000} s; screen: ${t.slice(0, 400).replace(/\s+/g, ' ')}` };
}
// Astra R82 (twelfth review) L1: `end` (optional) bounds every step of the filter (each action and each wait); past it, a step
// throws at once instead of waiting, so a caller that waits for this to stop is never held beyond its own deadline
async function qmFilter(page, view, { shop, date, shift }, end = Infinity) {
  const t = () => { const ms = end - Date.now(); if (ms <= 0) throw new Error('qmFilter: deadline passed'); return { timeout: Math.min(30000, ms) }; };
  const wait = async () => { if (end === Infinity) return settle(page); const o = t(); await page.waitForLoadState('networkidle', o).catch(() => { }); await page.waitForTimeout(Math.max(1, Math.min(150, end - Date.now()))); };
  watchHandover(page);
  if (view === 'handover') HO.get(page).clear();
  await page.locator('nav.tabs button', { hasText: { review: 'To review', returned: 'Returned', posted: 'Posted', handover: 'Handover' }[view] }).click(t());
  await wait();
  const sel = page.locator('.filters select').first();
  if (shop && (await sel.inputValue(t())) !== String(shop)) { await sel.selectOption(String(shop), t()); await wait(); }
  const d = page.locator('.filters input[type=date]').first();
  if (date && (await d.inputValue(t())) !== date) { await d.fill(date, t()); await wait(); }
  const s = page.locator('.filters select').nth(1);
  if (shift && (await s.inputValue(t())) !== shift) { await s.selectOption(shift, t()); await wait(); }
}
// Astra R82 (eleventh review) L2: `end` (optional) is a deadline checked immediately before each click that decides something. Past it,
// the dialog is cancelled and nothing is approved (returns false); the wait for the dialog is bounded by it too.
// Astra R82 (twelfth review) L1: the click itself is bounded by what is left of the deadline. Playwright waits for a button to become
// usable (enabled, visible, still) before it clicks; R82 (eleventh) checked the time before that wait, so an OK enabled only after the
// deadline was still clicked. Now a click that cannot be made in time is not made: the dialog is cancelled and false is returned
// R82 Fable check (twelfth review, finding 4): without a deadline (the walkthrough's own calls) a dialog that never opens or an OK
// that can never be pressed still fails the step (it throws, as before); with one, it is cancelled and false is returned. The fill is
// bounded and cancelled the same way, and a dialog that opens just after the deadline is waited for briefly so that it is cancelled
// too, never left open for the caller's next step. After an OK pressed in time, the wait for the server's answer and for the page
// to settle is bounded by the deadline as well (finding 5)
const timeLeft = end => Math.max(1, Math.min(30000, end - Date.now()));
async function dialogOk(page, fill, end = Infinity) {
  const bounded = end !== Infinity, left = () => timeLeft(end);
  const cancel = async () => {
    await page.waitForSelector('#dlg[open]', { timeout: 500 }).catch(() => null);
    if (await page.locator('#dlg[open]').count()) await page.click('#dlgCancel', { timeout: 2000 }).catch(() => { });
    return false;
  };
  const step = async f => { try { await f(); return true; } catch (e) { if (!bounded) throw e; return false; } };
  if (Date.now() >= end) return cancel();
  if (!(await step(() => page.waitForSelector('#dlg[open]', { timeout: left() })))) return cancel();
  if (fill) for (const [sel, v] of Object.entries(fill)) if (!(await step(() => page.locator('#dlg ' + sel).fill(v, { timeout: left() })))) return cancel();
  if (Date.now() >= end) return cancel();
  const done = page.waitForResponse(r => r.request().method() === 'POST' && r.url().includes('/api/register/') && (!bounded || r.url().endsWith('/decision')), { timeout: bounded ? left() : 15000 }).catch(() => null);
  if (!(await step(() => page.click('#dlgOk', { timeout: left() })))) return cancel();
  const result=await done;
  if (bounded && (!result?.ok() || !result.url().endsWith('/decision'))) {
    console.log('Approval has no successful decision receipt', result?.status());
    return false;
  }
  if (bounded) { await page.waitForLoadState('networkidle', { timeout: left() }).catch(() => { }); await page.waitForTimeout(Math.max(1, Math.min(150, end - Date.now()))); }
  else await settle(page);
  return true;
}
async function approveAll(page, end = Infinity) {
  let n = 0;
  for (let i = 0; i < 60 && Date.now() < end; i++) {
    const b = page.locator('li.entry button', { hasText: /^(Ratify & approve|पुष्टि करें और मंज़ूर करें)$/ }).first();
    // A tab can already be network-idle while its next filtered list is loading.
    // A repeated filter click then cancels that request before any row can paint.
    // Wait only inside the existing deadline. Still verify the precise count and server queue.
    if (!n && end !== Infinity && !(await b.count())) {
      await b.waitFor({state:'visible',timeout:Math.min(8000,timeLeft(end))}).catch(()=>{});
    }
    if (!(await b.count())) break;
    if (Date.now() >= end) break;   // L2: checked again immediately before the click that opens the approval
    const previous=await b.elementHandle({timeout:timeLeft(end)});
    try { await b.click({ timeout: timeLeft(end) }); } catch { if (end !== Infinity) return null; break; }   // twelfth review L1: the click is bounded too
    if (!(await dialogOk(page, null, end))) return null;
    // A receipt can precede removal of the old button. Never press it twice.
    if (previous && end!==Infinity) {
      try { await previous.waitForElementState('hidden',{timeout:timeLeft(end)}); }
      catch { return null; }
      finally { await previous.dispose(); }
    }
    n++;
  }
  return n;
}
/** Astra R82 tenth review (L1): `p`, or 'timeout' once `end` has passed; the deadline bounds every step of a loop, not only its rounds. */
const byDeadline = (p, end) => Promise.race([p, new Promise(r => setTimeout(() => r('timeout'), Math.max(0, end - Date.now())))]);

/** Astra R82 ninth review (intermittent B3 H4): approveAll stops at the first moment no "Ratify & approve" button is drawn, which a
 *  redraw can also produce. This approves until the SERVER lists no booking of the shift awaiting a decision (Submitted or Verified),
 *  drawing the review list again between rounds, within a time limit. It never closes anything; the caller's Close assertion is
 *  unchanged. Returns { ok, n, left } (left: bookings still awaiting when the time ran out). */
// Astra R82 tenth review (L1): the time limit applies to every step (each approval, the server read and the redraw), and a read that
// does not answer in time leaves the queue unproven (`left` null), never empty.
// Astra R82 (eleventh review) L2: the deadline is passed into the steps themselves (approveAll and dialogOk check it immediately before
// each approval click), and every step still running when the time is up is waited for (it stops at its next check) before this
// returns, so no approval started here carries on into the caller's next step. `read` (optional) replaces the server read in a check.
// Astra R82 (twelfth review) L1: the server read is cut off at the deadline (its request is aborted), the filter's every action is
// bounded by it, and so are the approval clicks and the waits after them. The wait for running steps at the end can outlast the
// deadline only by a step's clean-up: cancelling a dialog (at most about 2.5 s) or a click that Playwright was already making.
// `read(end)` (optional) replaces the server read in a check.
async function approveQueue(page, token, filter, ms = 30000, read = null) {
  const end = Date.now() + ms, q = { shopId: filter.shop, from: filter.date, to: filter.date, shift: filter.shift };
  const readQueue = read ? () => read(end) : () => listBy(token, q, end);
  const running = new Set(), track = p => { const t = Promise.resolve(p).catch(() => null).finally(() => running.delete(t)); running.add(t); return t; };
  let n = 0, left = null;
  while (Date.now() < end) {
    // A cancelled or timed-out approval cannot establish queue state.
    // The timer can resolve before the wall clock advances to the deadline.
    const a = await byDeadline(track(approveAll(page, end)), end);
    if (typeof a !== 'number' || Date.now() >= end) { left = null; break; }
    n += a;
    const l = await byDeadline(track(readQueue()), end);
    left = Date.now() < end && Array.isArray(l) ? l.filter(v => ['Submitted', 'Verified'].includes(v.submission.status)) : null;
    if (left && !left.length) break;
    if (Date.now() >= end) break;
    await page.waitForTimeout(Math.max(1, Math.min(500, end - Date.now())));
    await byDeadline(track(qmFilter(page, 'review', filter, end).catch(() => { })), end);
  }
  // L2: nothing started here outlives the helper (each step stops at its next deadline check; a read is only awaited)
  while (running.size) await Promise.all([...running]);
  return { ok: !!left && !left.length, n, left: left ? left.length : null };
}
const queueText = (qb, ms = 30) => qb.left === null ? `the approval queue could not be read within ${ms} s; ` : `${qb.left} booking(s) of the shift still awaiting approval after ${ms} s; `;

// ------------------------------------------------------------------------------------------------------------ server facts (read through the API)
async function list(token, q) { return (await call(token, 'GET', '/api/register/submissions?limit=1000&' + new URLSearchParams(q))).body; }
/** Astra R82 (twelfth review) L1: the same read, aborted when `end` passes (null then: the queue is not proven). */
async function listBy(token, q, end, base = BASE) {
  const ms = end - Date.now(); if (ms <= 0) return null;
  try {
    const r = await fetch(base + '/api/register/submissions?limit=1000&' + new URLSearchParams(q), { headers: { Authorization: 'Bearer ' + token }, signal: AbortSignal.timeout(ms) });
    return r.status === 200 ? await r.json() : null;
  } catch { return null; }
}
const cur = s => (s.versions.find(v => v.versionNo === s.currentVersion) || s.versions[s.versions.length - 1]).payload;

// ------------------------------------------------------------------------------------------------------------ the walkthrough
async function main() {
  const fx = await seed();   // idempotent: the same synthetic accounts, machines, station map and dies
  const D2 = fx.cal.productionDate, D1 = addDays(D2, -1);
  const M = fx.machineIds, GDC = fx.shops.GDC.id, CNC = fx.shops.CNC.id;
  console.log(`synthetic walkthrough: D1=${D1} D2=${D2} (production days of the test server)`);
  // R69 (Astra R68 L2): the two days as chosen here, for r59_screens.js (which books on a day of its own) and the evidence
  fs.writeFileSync(path.join(OUT, 'walkthrough_days.json'), JSON.stringify({ synthetic: true, D1, D2 }, null, 1));
  const tok = { qm: await login('qm.a'), pqm: await login('pqm'), mgmt: await login('mgmt') };
  // R53 (Fable UI/UX F18): the browser runs in the plant's locale, so native date fields read day/month/year (en-IN), as on the tablets
  const browser = await chromium.launch({ env: Object.assign({}, process.env, { LANG: 'en_IN.UTF-8', LANGUAGE: 'en_IN:en', LC_ALL: 'en_IN.UTF-8' }) });
  const actors = [];
  try {
    // ======================================================== Day 1, GDC casting cell: Synthetic Operator GDC on a tablet (landscape)
    const g = await actor(browser, 'op.gdc', 'landscape'); actors.push(g); const gp = g.page;
    await gp.goto(BASE + '/register/');
    await shot(gp, '01_sign_in', 'phone', 'Sign-in: each person signs in with their own ID and password or PIN; nobody picks a name from a list.');
    await axe(gp, 'sign-in');
    check('sign-in: hidden controls stay hidden ("Sign out" is not shown before anyone signs in)', !(await gp.locator('#signout').isVisible()) && !(await gp.locator('#source').isVisible()));
    await signIn(gp, 'op.gdc');
    check('sign-in: after signing in, "Sign out" and the synthetic-data badge are shown', await gp.locator('#signout').isVisible() && await gp.locator('#source').isVisible());
    check('operator: the start screen asks for station, shift, production day and machines', await onStart(gp));
    check('operator: GDC-CAST offers only its own machines SYN-G1 and SYN-G2', (await gp.locator('input[name=machine]').count()) === 2 && /SYN-G1[\s\S]*SYN-G2/.test(await text(gp)));
    // R53 (Fable UI/UX F21): the capture shows what its caption says: both GDC machines ticked
    for (const c of await gp.locator('input[name=machine]').all()) await c.check();
    await shot(gp, '02_operator_start', 'tablet', 'Operator: start the shift at a station with the machines run (two GDC casting machines).');
    await shot(gp, '02_operator_start', 'phone', 'Operator: start screen on a phone.');
    await axe(gp, 'operator start');
    await startShift(gp, { station: 'GDC-CAST', date: D1, machines: [M['SYN-G1'], M['SYN-G2']] });
    check('operator: the shift screen shows the station, shift and machines', /GDC Casting Cell · Shift A/.test(await text(gp)) && /SYN-G1, SYN-G2/.test(await text(gp)));

    await production(gp, { machine: M['SYN-G1'], produced: 100, model: 'SYN-MODEL-A', die: 'S1' }); await sent(gp);
    await production(gp, { machine: M['SYN-G2'], produced: 0 }); await sent(gp);
    await reject(gp, { machine: M['SYN-G1'], category: 'WarmUp', qty: 2, model: 'SYN-MODEL-A', die: 'S1' }); await sent(gp);
    await fillReject(gp, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 2, model: 'SYN-MODEL-A', die: 'S1' });
    await shot(gp, '03_operator_reject_form', 'tablet', 'Operator: a casting reject chosen from the GDC Stage defect list (no free text), with the model and the die that cast the wheel.');
    await shot(gp, '03_operator_reject_form', 'phone', 'Operator: the reject form on a phone.');
    await axe(gp, 'operator reject form');
    await save(gp); await sent(gp);
    await transfer(gp, { dir: 'Transfer', from: 'GDC', to: 'HT', qty: 50 }); await sent(gp);
    await transfer(gp, { dir: 'Return', from: 'HT', to: 'GDC', qty: 2 }); await sent(gp);
    let t = await text(gp);
    check('operator: the machine board shows SYN-G1 ran with rejects and SYN-G2 did not run (0 confirmed)', /SYN-G1\s+100\s+4\s+Ran with rejects/.test(t) && /SYN-G2\s+0\s+0\s+Confirmed zero production/.test(t), t.match(/SYN-G1[^\n]*\n?[^\n]*/)?.[0]);
    check('operator: each saved entry reads "Submitted for approval" once the server confirms it', (await gp.locator('.chip.submitted').count()) === 6);

    // a second production count for the same machine-shift is refused by the server; the tablet shows it and lets it be discarded
    await production(gp, { machine: M['SYN-G1'], produced: 100, model: 'SYN-MODEL-A', die: 'S1' });
    await gp.waitForSelector('.chip.refused', { timeout: 15000 }); await settle(gp);
    t = await text(gp);
    check('failure: a second production count for SYN-G1 is refused ("Not accepted") with the reason', /Not accepted/.test(t) && /already/i.test(t));
    await shot(gp, '04_operator_refused_duplicate', 'landscape', 'Failure case: a second production count for the same machine and shift is not accepted; the operator reads why and discards it.');
    await card(gp, /Not accepted/).getByRole('button', { name: 'Discard' }).click();
    await gp.waitForSelector('#dlg[open]'); await gp.click('#dlgOk'); await settle(gp);
    await gp.locator('.chip.refused').waitFor({ state: 'detached', timeout: 15000 });
    check('failure: the refused entry is discarded from the tablet', (await gp.locator('.chip.refused').count()) === 0);
    let gl = await list(tok.qm, { shopId: GDC, from: D1, to: D1, shift: 'A' });
    check('server: exactly one production count for SYN-G1 on day 1', gl.filter(v => v.submission.kind === 'Production' && cur(v.submission).machineId === M['SYN-G1']).length === 1);

    // heat-treatment WIP is counted at the HT station (a station without machines)
    await startShift(gp, { station: 'GDC-HT', date: D1 });
    await wip(gp, { area: 'HT', qty: 40 }); await sent(gp);
    await startShift(gp, { station: 'GDC-CAST', date: D1, machines: [M['SYN-G1'], M['SYN-G2']] });
    await shot(gp, '05_operator_shift', 'landscape', 'Operator: the shift screen; punch buttons for the station, the machine board (count, rejects, state in words) and the entries with their state.');
    await shot(gp, '05_operator_shift', 'tablet', 'Operator: the shift screen on a tablet held upright.');
    await shot(gp, '05_operator_shift', 'phone', 'Operator: the shift screen on a phone.');
    await axe(gp, 'operator shift');

    // ======================================================== the Quality Manager reviews day 1, GDC (desktop)
    const q = await actor(browser, 'qm.a', 'desktop'); actors.push(q); const qp = q.page;
    await signIn(qp, 'qm.a');
    await qmFilter(qp, 'review', { shop: GDC, date: D1, shift: 'A' });
    const startQm = qp.getByRole('button', { name: 'Start my shift' });
    if (await startQm.count()) { await startQm.click(); await settle(qp); }
    // B8: the list is drawn after the shift start and the reload of the context; wait for it rather than for the network to go quiet
    await qp.waitForSelector('#app h2:has-text("Entries to review")', { timeout: 15000 }).catch(() => { });
    // R82 (Astra's eighth review, low): a bounded wait for the state this check is about (the QM's shift recorded and drawn), as for
    // check 09; the first R82 run read the screen once, before the shift start was drawn
    const onShiftQm = await waitScreen(qp, /You are on shift here since/, 'qm_on_shift');
    check('reviewer: the Quality Manager records being on the shift', onShiftQm.ok, onShiftQm.detail);
    // Astra R82 tenth review: bounded state checks in place of one reading of the screen
    const seven = await waitScreen(qp, /Entries to review \(7\)/i, 'seven_to_review');
    check('reviewer: seven entries wait for review', seven.ok, seven.detail);
    await shot(qp, '06_qm_review', 'desktop', 'Quality Manager: entries to review for a shop, day and shift; Ratify & approve, Return (with a note) or Void as duplicate (with a link).');
    await shot(qp, '06_qm_review', 'landscape', 'Quality Manager: review on a tablet in landscape.');
    await shot(qp, '06_qm_review', 'phone', 'Quality Manager: review on a phone.');
    await axe(qp, 'reviewer: to review');
    await card(qp, /Cold Shot/).getByRole('button', { name: 'Return' }).click();
    await dialogOk(qp, { 'textarea[name=note]': 'Recount at the cell: 1 cold shot, not 2' });
    // Slow synthetic runners may need more time for larger batches of separate dialogs.
    // Keep a hard deadline, the exact approval count and the final Close gate.
    const batchSeconds = process.env.QR_SLOW_BATCH === '1' ? 90 : 30;
    const queue1 = await approveQueue(qp, tok.qm, { shop: GDC, date: D1, shift: 'A' }, batchSeconds * 1000);
    check('reviewer: the other six entries are ratified and approved through the screen', queue1.ok && queue1.n === 6, (queue1.ok ? '' : queueText(queue1, batchSeconds)) + `${queue1.n} approved`);

    // the operator corrects the returned entry
    await gp.reload(); await gp.waitForSelector('#outboxCount'); await settle(gp);
    const back = await waitScreen(gp, /Returned for correction/, 'returned_note', 30000, x => /Recount at the cell: 1 cold shot, not 2/.test(x));
    check('operator: the returned entry shows "Returned for correction" and the reviewer\'s note', back.ok, back.detail);
    await shot(gp, '07_operator_returned', 'tablet', 'Operator: an entry returned with the Quality Manager\'s note, ready to correct.');
    await card(gp, /Returned for correction/).getByRole('button', { name: 'Correct' }).click();
    await gp.waitForSelector('form h2');
    await gp.locator('input[name=quantity]').fill('1');
    await gp.locator('input[name=note]').fill('Recounted: 1');
    await gp.locator('#app form button[type=submit]').click();
    await gp.waitForSelector('#outboxCount'); await settle(gp);
    const changed = await waitScreen(gp, /Changed: [^\n]*2 → 1/, 'operator_changed');
    check('operator: the correction shows the change "quantity 2 → 1"', changed.ok, changed.detail);
    await qp.reload(); await qp.waitForSelector('nav.tabs'); await settle(qp);
    await qmFilter(qp, 'review', { shop: GDC, date: D1, shift: 'A' });
    const v2 = await waitScreen(qp, /version 2/, 'reviewer_version2', 30000, x => /2 → 1/.test(x));
    check('reviewer: the correction (version 2) shows what changed', v2.ok, v2.detail);
    const queue2 = await approveQueue(qp, tok.qm, { shop: GDC, date: D1, shift: 'A' });
    check('reviewer: the corrected entry is approved', queue2.ok && queue2.n === 1, (queue2.ok ? '' : queueText(queue2)) + `${queue2.n} approved`);
    gl = await list(tok.qm, { shopId: GDC, from: D1, to: D1, shift: 'A' });
    const cold = gl.find(v => cur(v.submission).defect === 'Cold Shot');
    check('server: the cold-shot reject is approved at version 2 with quantity 1', cold && cold.submission.status === 'Approved' && cold.submission.currentVersion === 2 && cur(cold.submission).quantity === 1);

    // the operator hands over; the Quality Manager closes the shop-shift
    await closeMyShift(gp);
    await shot(gp, '08_operator_handover', 'tablet', 'Operator: hand over — what is pending, returned, missing, unconfirmed or still on tablets, and each machine\'s state.');
    await axe(gp, 'operator handover');
    await gp.getByRole('button', { name: 'Close my shift' }).click(); await gp.getByRole('button', { name: 'Confirm handover', exact: true }).click(); await gp.waitForSelector('select[name=date]'); await settle(gp);
    check('operator: after closing, the tablet is back at the start screen', await onStart(gp));
    await qmFilter(qp, 'handover', { shop: GDC, date: D1, shift: 'A' });
    const isGdcOperator = a => a.userId === fx.ids['op.gdc'] && a.stationCode === 'GDC-CAST';
    // R81 (Astra R80 L2): wait (bounded) for either valid state, the Close button or the shift already Closed.
    // R82 (Astra R81 L1): bound to the shift meant: the filters show GDC, day 1, shift A; the server's answer for exactly that shift
    // is in; the card's own chip reads "Shop-shift: Closed"; its row of who worked has the operator at GDC-CAST, handed over; and the
    // server's answer for that shift says Closed with that operator's handover. A timeout is a FAIL with what was on screen.
    const want09 = { shop: String(GDC), date: D1, shift: 'A' };
    const opRow09 = s => s.rows.find(r => r[0] === 'Synthetic Operator GDC' && r[1] === 'GDC-CAST');
    const ready09 = await waitHandover(qp, want09, s => s.closeBtn || s.chip === 'Shop-shift: Closed', 'check09_handover');
    if (ready09.ok && ready09.s.closeBtn) await closeHandover(qp);
    const closed09 = ready09.ok ? await waitHandover(qp, want09, (s, api) => s.chip === 'Shop-shift: Closed' && !s.closeBtn && !!opRow09(s) && /^Handed over /.test(opRow09(s)[5] || '')
      && api.status === 'Closed' && (api.attendance || []).some(a => isGdcOperator(a) && a.handoverAt), 'check09_closed') : ready09;
    check('reviewer: day 1 shift A in GDC is Closed, with who worked it', closed09.ok, closed09.detail);
    await shot(qp, '09_qm_handover', 'desktop', 'Quality Manager: handover and shift close, with the machine states and who worked which station and machines.');
    await shot(qp, '09_qm_handover', 'phone', 'Quality Manager: handover on a phone.');
    await axe(qp, 'reviewer: handover');

    // a late entry into the closed shift is refused
    await startShift(gp, { station: 'GDC-CAST', date: D1, machines: [M['SYN-G1']] });
    if (await onStart(gp)) check('failure: a late entry into a closed shift is refused', /closed/i.test(await text(gp)), 'refused at shift start');
    else {
      await reject(gp, { machine: M['SYN-G1'], category: 'WarmUp', qty: 1, model: 'SYN-MODEL-A', die: 'S1' });
      await gp.waitForSelector('.chip.refused', { timeout: 15000 }); await settle(gp);
      check('failure: a late entry into a closed shift is refused with the reason', /This shift is closed/.test(await text(gp)));
      await shot(gp, '10_operator_late_entry_refused', 'landscape', 'Failure case: a late entry into a closed shift is not accepted; the Quality Manager reopens the shift or records an amendment.');
      await card(gp, /Not accepted/).getByRole('button', { name: 'Discard' }).click(); await gp.waitForSelector('#dlg[open]'); await gp.click('#dlgOk'); await settle(gp);
    }
    gl = await list(tok.qm, { shopId: GDC, from: D1, to: D1, shift: 'A' });
    check('server: the closed shift has no late entry', gl.filter(v => v.submission.kind === 'Rejection' && cur(v.submission).category === 'WarmUp').length === 1);

    // an amendment by a Quality Manager: never approved by its author; the plant QM approves it
    await qmFilter(qp, 'posted', { shop: GDC, date: D1, shift: 'A' });
    await card(qp, /Transfer · 50/).getByRole('button', { name: 'Amend' }).click();
    await qp.waitForSelector('form h2');
    await qp.locator('input[name=quantity]').fill('48');
    await qp.locator('textarea[name=reason]').fill('Gate count: 48 moved, not 50');
    await qp.locator('#app form button[type=submit]').click(); await qp.waitForSelector('nav.tabs'); await settle(qp);
    await qmFilter(qp, 'review', { shop: GDC, date: D1, shift: 'A' });
    const amendCard = card(qp, /Amends a posted entry/);
    await amendCard.waitFor({state:'visible',timeout:15000});
    check('self-approval: the author of the amendment is not offered Ratify & approve', (await amendCard.count()) === 1 && (await amendCard.getByRole('button', { name: 'Ratify & approve' }).count()) === 0 && /Amendments and reversals are approved by the plant QM\./.test(await amendCard.innerText()));
    await shot(qp, '11_qm_amendment_no_self_approval', 'desktop', 'Quality Manager: an amendment of a posted entry (reason required); its author cannot approve it — the plant QM does.');
    const qb = await actor(browser, 'qm.b', 'landscape'); actors.push(qb);
    await signIn(qb.page, 'qm.b'); await qmFilter(qb.page, 'review', { shop: GDC, date: D1, shift: 'A' });
    const amendB = card(qb.page, /Amends a posted entry/);
    check('amendment: another Quality Manager is told the plant QM approves amendments', (await amendB.getByRole('button', { name: 'Ratify & approve' }).count()) === 0 && /approved by the plant QM/.test(await amendB.innerText()));
    const pq = await actor(browser, 'pqm', 'desktop'); actors.push(pq);
    await signIn(pq.page, 'pqm'); await qmFilter(pq.page, 'review', { shop: GDC, date: D1, shift: 'A' });
    const queueA = await approveQueue(pq.page, tok.pqm, { shop: GDC, date: D1, shift: 'A' });
    check('amendment: the plant QM approves it', queueA.ok && queueA.n === 1, (queueA.ok ? '' : queueText(queueA)) + `${queueA.n} approved`);
    gl = await list(tok.qm, { shopId: GDC, from: D1, to: D1, shift: 'A' });
    const am = gl.find(v => v.submission.amendsSubmissionId);
    check('server: the amendment (transfer 50 → 48) is approved by the plant QM, not by its author', am && am.submission.status === 'Approved' && cur(am.submission).quantity === 48 && am.submission.decisions.at(-1).decidedBy === fx.ids.pqm);

    // ======================================================== Day 1, machining, leak test, rework and WIP: Synthetic Operator Machining (tablet portrait)
    const m = await actor(browser, 'op.mc', 'tablet'); actors.push(m); let mp = m.page;
    await signIn(mp, 'op.mc');
    await mp.locator('label.choice', { has: mp.locator('input[name=station]'), hasText: 'MC-LINE' }).locator('input').check();
    const offered = await mp.locator('input[name=machine]').evaluateAll(xs => xs.map(x => x.closest('label').innerText.split('\n')[0]));
    check('machines: MC-LINE offers only its own machines SYN-M1 and SYN-M2 (not the leak testers)', offered.join(',') === 'SYN-M1,SYN-M2', offered.join(', '));
    await startShift(mp, { station: 'MC-LINE', date: D1, machines: [M['SYN-M1'], M['SYN-M2']] });
    await production(mp, { machine: M['SYN-M1'], produced: 80, model: 'SYN-MODEL-A' }); await sent(mp);
    await production(mp, { machine: M['SYN-M2'], produced: 0 }); await sent(mp);
    await reject(mp, { machine: M['SYN-M1'], category: 'Setting', qty: 1, model: 'SYN-MODEL-A' }); await sent(mp);

    // lost acknowledgement: the server stores the entry, the answer never reaches the tablet; the same id is sent again
    let dropped = 0, lostId;
    await mp.route('**/api/register/submissions', async route => {
      if (route.request().method() === 'POST' && dropped === 0) { dropped++; lostId = route.request().postDataJSON().submissionId; await route.fetch(); return route.abort('failed'); }
      return route.continue();
    });
    await reject(mp, { machine: M['SYN-M1'], category: 'MR', defect: 'CHATTERING', qty: 1, model: 'SYN-MODEL-A' });
    for (let i = 0; i < 150 && dropped === 0; i++) await mp.waitForTimeout(100);   // the server has stored it; its answer is dropped
    await settle(mp);
    // B3 (Astra H7): the tablet looks the entry up by its id; the server holds exactly this entry, so the tablet copy is removed
    // and the server's copy is shown once. The operator is never left with a "not yet confirmed" copy of a stored entry.
    await mp.waitForFunction(() => /Every entry has reached the server/.test(document.getElementById('outboxCount')?.textContent || ''), null, { timeout: 15000 });
    t = await text(mp);
    // The operator sees both a subtotal and the actual booking. Verify each independently.
    const lostCards = mp.locator('li.entry').filter({ hasText: 'CHATTERING' });
    const lostSummary = mp.locator('section[aria-labelledby="msTitle"] tbody tr').filter({ hasText: 'CHATTERING' });
    await lostCards.first().waitFor();
    await lostSummary.first().waitFor();
    t = await text(mp);
    check('failure: after a lost answer the tablet finds the stored entry by its id and keeps no second copy', dropped === 1 && await lostCards.count() === 1
      && await lostSummary.count() === 1 && /CHATTERING × 1/.test(await lostSummary.first().innerText()) && !/Saved on this tablet|Awaiting server confirmation/.test(t));
    await shot(mp, '12_operator_lost_answer', 'tablet', 'Failure case: the server stored the entry but its answer was lost. The tablet looks the entry up by its id, finds it stored, removes its own copy and shows the server copy once.');
    await mp.unroute('**/api/register/submissions');
    await sent(mp);
    let ml = await list(tok.qm, { shopId: CNC, from: D1, to: D1, shift: 'A' });
    check('server: the resent entry is stored once (same id, no second copy)', dropped === 1 && ml.filter(v => cur(v.submission).defect === 'CHATTERING').length === 1
      && ml.some(v => v.submission.submissionId === lostId && cur(v.submission).defect === 'CHATTERING'));
    await reject(mp, { machine: M['SYN-M1'], category: 'CRAM', defect: 'CASTING CRACK', qty: 2, model: 'SYN-MODEL-A', die: 'S1' }); await sent(mp);

    // leak test at the LEAK station with two leak-testing machines
    await startShift(mp, { station: 'LEAK', date: D1, machines: [M['SYN-L1'], M['SYN-L2']] });
    await leak(mp, { machine: M['SYN-L1'], wheel: 'SYN-W-001', cast: D1, result: 'Pass' }); await sent(mp);
    await leak(mp, { machine: M['SYN-L1'], wheel: 'SYN-W-002', cast: D1, result: 'Fail' }); await sent(mp);

    // offline: saved on the tablet; the shift cannot be closed; the app is closed; on reopening the entry waits and is sent after sign-in
    await m.ctx.setOffline(true); await mp.waitForTimeout(200);
    await leak(mp, { machine: M['SYN-L2'], wheel: 'SYN-W-002', cast: D1, result: 'Pass' });
    await mp.waitForSelector('.chip.saved', { timeout: 10000 }); await mp.waitForTimeout(200);
    t = await text(mp);
    check('offline: the entry is "Saved on this tablet" and the header says the tablet is offline', /Saved on this tablet/.test(t) && /Offline/.test(await mp.locator('#net').innerText()));
    await shot(mp, '13_operator_offline_saved', 'tablet', 'Offline: the entry is saved on the tablet first (state "Saved on this tablet"); nothing is lost while the network is down.');
    await closeMyShift(mp);
    t = await text(mp);
    check('offline: closing the shift is blocked while an entry of the shift is still on the tablet', /still on this tablet/.test(t) && await mp.getByRole('button', { name: 'Close my shift' }).isDisabled());
    await shot(mp, '14_operator_close_blocked', 'tablet', 'Offline: the shift cannot be closed while an entry is still on the tablet.');
    await mp.close();                                   // the app is closed with the entry still on the tablet
    await m.ctx.setOffline(false);
    mp = m.page = await newPage(m);
    await mp.goto(BASE + '/register/'); await mp.waitForSelector('#loginForm');
    check('recovery: after the app is closed and reopened, the sign-in screen says an entry waits on this tablet', /1 entry saved on this tablet waits to be sent/.test(await mp.locator('#waiting').innerText()));
    await shot(mp, '15_sign_in_entry_waiting', 'phone', 'Recovery: the app was closed with an entry still on the tablet; on reopening, the sign-in screen says one entry waits to be sent.');
    await signIn(mp, 'op.mc'); await sent(mp);
    ml = await list(tok.qm, { shopId: CNC, from: D1, to: D1, shift: 'A' });
    check('recovery: after sign-in the waiting entry reaches the server (three leak tests, one copy each)', ml.filter(v => v.submission.kind === 'LeakTest').length === 3);

    // rework (operations) and machining WIP
    await startShift(mp, { station: 'REWORK', date: D1 });
    await rework(mp, { stage: 'PT', op: 'Welding' }); await sent(mp);
    await rework(mp, { stage: 'PT', op: 'Runout' }); await sent(mp);
    await rework(mp, { stage: 'FI', op: 'Paint', cause: 'Hanger touch' }); await sent(mp);
    await startShift(mp, { station: 'MC-WIP', date: D1 });
    await wip(mp, { area: 'MC', qty: 25 }); await sent(mp);
    await shot(mp, '16_operator_shift_machining', 'tablet', 'Operator (machining): entries across the machining line, leak test, rework bay and WIP store in one shift.');
    await closeMyShift(mp);
    await mp.getByRole('button', { name: 'Close my shift' }).click(); await mp.getByRole('button', { name: 'Confirm handover', exact: true }).click(); await mp.waitForSelector('select[name=date]'); await settle(mp);
    check('operator: the machining shift is handed over once every entry reached the server', await onStart(mp));

    await qmFilter(qp, 'review', { shop: CNC, date: D1, shift: 'A' });
    const startQm2 = qp.getByRole('button', { name: 'Start my shift' }); if (await startQm2.count()) { await startQm2.click(); await settle(qp); }
    const queueM = await approveQueue(qp, tok.qm, { shop: CNC, date: D1, shift: 'A' }, batchSeconds * 1000);
    check('reviewer: the twelve machining-shop entries of day 1 are approved', queueM.ok && queueM.n === 12, (queueM.ok ? '' : queueText(queueM, batchSeconds)) + `${queueM.n} approved`);
    await qmFilter(qp, 'handover', { shop: CNC, date: D1, shift: 'A' });
    // R82 (Astra's eighth review, low): as check 09, bound to the shift meant (machining, day 1, shift A) and to the server's answer for
    // it: wait (bounded) for the Close button or the shift already Closed, close it, then wait for the card's own chip and the server
    // to say Closed. The first R82 run looked once, right after the click, and found the screen not yet redrawn
    const wantM = { shop: String(CNC), date: D1, shift: 'A' };
    const readyM = await waitHandover(qp, wantM, s => s.closeBtn || s.chip === 'Shop-shift: Closed', 'machining_handover');
    if (readyM.ok && readyM.s.closeBtn) await closeHandover(qp);
    const closedM = readyM.ok ? await waitHandover(qp, wantM, (s, api) => s.chip === 'Shop-shift: Closed' && !s.closeBtn && api.status === 'Closed', 'machining_closed') : readyM;
    check('reviewer: day 1 shift A in the machining shop is Closed', closedM.ok, closedM.detail);
    await shot(qp, '16b_qm_handover_machining', 'desktop', 'Quality Manager: day 1 in the machining shop, closed: two machining machines with counts; the leak testers need none.');

    // ======================================================== Day 2: no casting; 20 machined with one CRAM reject
    await startShift(gp, { station: 'GDC-CAST', date: D2, machines: [M['SYN-G1'], M['SYN-G2']] });
    await production(gp, { machine: M['SYN-G1'], produced: 0 }); await sent(gp);
    await production(gp, { machine: M['SYN-G2'], produced: 0 }); await sent(gp);
    await startShift(mp, { station: 'MC-LINE', date: D2, machines: [M['SYN-M1'], M['SYN-M2']] });
    await production(mp, { machine: M['SYN-M1'], produced: 20, model: 'SYN-MODEL-A' }); await sent(mp);
    await production(mp, { machine: M['SYN-M2'], produced: 0 }); await sent(mp);
    await reject(mp, { machine: M['SYN-M1'], category: 'CRAM', defect: 'CASTING CRACK', qty: 1, model: 'SYN-MODEL-A', die: 'S1' }); await sent(mp);
    await qmFilter(qp, 'review', { shop: GDC, date: D2, shift: 'A' });
    const qd2G = await approveQueue(qp, tok.qm, { shop: GDC, date: D2, shift: 'A' });
    await qmFilter(qp, 'review', { shop: CNC, date: D2, shift: 'A' });
    const qd2C = await approveQueue(qp, tok.qm, { shop: CNC, date: D2, shift: 'A' });
    check('reviewer: the five day-2 entries are approved (the day-2 shifts stay open)', qd2G.ok && qd2C.ok && qd2G.n + qd2C.n === 5,
      (qd2G.ok ? '' : queueText(qd2G)) + (qd2C.ok ? '' : queueText(qd2C)) + `${qd2G.n} + ${qd2C.n}`);

    // ======================================================== Management: morning screen and period (read only)
    const g2 = await actor(browser, 'mgmt', 'desktop'); actors.push(g2); const xp = g2.page;
    await signIn(xp, 'mgmt');
    check('management: read only — Morning, Period, the booking-point sheets (R59) Sheets and Management; no review or close', (await xp.locator('nav.tabs button').allInnerTexts()).join(',') === 'Morning,Period,Booking points,Sheets,Management');
    t = await text(xp);
    // R59 revised (plant rule, 7 Dec): machine setting is usage and adds 0, so day 1 is 6 rejects (it was 7 with setting in CR)
    check('morning (day 1): overall 6 ÷ 100 = 6.00%', /Overall\s+6\.00%[\s\S]*?6 ÷ 100 = 6\.00%/.test(t));
    check('morning (day 1): CR 3 ÷ 100 = 3.00% (2 warm-up + 1 casting; setting adds 0)', /3 ÷ 100 = 3\.00%/.test(t));
    check('morning (day 1): MR 1 ÷ 80 = 1.25% and CRAM 2 ÷ 80 = 2.50%', /1 ÷ 80 = 1\.25%/.test(t) && /2 ÷ 80 = 2\.50%/.test(t));
    check('morning (day 1): above the 5% target is said in words', /Above the 5% target/.test(t));
    check('morning (day 1): leakage by casting date and rework in operations are shown', /Air leakage, by casting date/.test(t) && /Rework, in operations/.test(t));
    await shot(xp, '17_morning', 'desktop', 'Morning meeting (management, read only): rates with the working, open shifts, top defects, decisions waiting, leakage and rework.');
    await shot(xp, '17_morning', 'phone', 'Morning meeting on a phone.');
    await axe(xp, 'morning screen');
    await xp.locator('nav.tabs button', { hasText: 'Period' }).click(); await settle(xp);
    const from = xp.getByLabel('From'); if ((await from.inputValue()) !== D1) { await from.fill(D1); await settle(xp); }
    // The date change redraws the report asynchronously. Wait for this range and the actual die row.
    await xp.waitForFunction(([fromDay, toDay]) => {
      const dates = document.querySelectorAll('#app .filters input[type=date]');
      return dates[0]?.value === fromDay && dates[1]?.value === toDay &&
        [...document.querySelectorAll('#app tbody tr')].some(row => row.cells[0]?.innerText.trim() === 'SYN-MODEL-A S1');
    }, [D1, D2], { timeout: 30000 });
    t = await text(xp);
    check('period (day 1–2): overall 7 ÷ 100 = 7.00%', /7 ÷ 100 = 7\.00%/.test(t));
    check('period (day 1–2): die SYN-MODEL-A S1 — 100 cast, 6 casting-origin rejects, 6.00%, provisional', /SYN-MODEL-A S1\s+100\s+6\s+6\.00%\s+Provisional/.test(t));
    await shot(xp, '18_period', 'desktop', 'Period report: Σ rejects ÷ Σ production, and die-wise casting-origin rejects with exposure.');
    await shot(xp, '18_period', 'phone', 'Period report on a phone.');
    await axe(xp, 'period report');
    const per = (await call(tok.mgmt, 'GET', `/api/register/reports/period?from=${D1}&to=${D2}`)).body;
    const ov = per.rates.find(r => r.name === 'Overall');
    check('server: the period API gives 7 rejects ÷ 100 = 7.00 % overall', ov && ov.rejects === 7 && ov.production === 100 && Number(ov.rate).toFixed(2) === '7.00');

    // ======================================================== Hindi: operator and Quality Manager screens
    await gp.getByRole('button', { name: /Hindi|हिन्दी/ }).click(); await gp.waitForSelector('#outboxCount'); await settle(gp);
    t = await text(gp);
    check('Hindi: the operator screen switches to Hindi (lang="hi") and keeps the session', (await gp.evaluate(() => document.documentElement.lang)) === 'hi' && /एंट्री करें/.test(t) && /इस शिफ्ट की मेरी मशीनें/.test(t));
    await shot(gp, '19_operator_shift_hindi', 'tablet', 'Hindi: the operator\'s shift screen in Hindi (defect, model, die and machine names stay as on the sheets).');
    await shot(gp, '19_operator_shift_hindi', 'phone', 'Hindi: the operator\'s shift screen on a phone.');
    await axe(gp, 'operator shift (Hindi)');
    await gp.locator('.actions button').first().click(); await gp.waitForSelector('form h2');
    await shot(gp, '20_operator_reject_form_hindi', 'phone', 'Hindi: the reject form.');
    await axe(gp, 'operator reject form (Hindi)');
    await gp.locator('form .row.end button').first().click(); await settle(gp);
    await qp.getByRole('button', { name: /Hindi|हिन्दी/ }).click(); await qp.waitForSelector('nav.tabs'); await settle(qp);
    await qmFilter(qp, 'handover', { shop: GDC, date: D1, shift: 'A' }).catch(() => { });
    await qp.locator('nav.tabs button').nth(3).click(); await settle(qp);
    t = await text(qp);
    check('Hindi: the Quality Manager screen switches to Hindi', (await qp.evaluate(() => document.documentElement.lang)) === 'hi' && /हैंडओवर/.test(t));
    await shot(qp, '21_qm_handover_hindi', 'landscape', 'Hindi: the Quality Manager\'s handover and close screen.');
    await axe(qp, 'reviewer handover (Hindi)');

    // the installed app opens without the network: the service worker keeps the register's own files (never /api)
    const w = await actor(browser, 'offline-shell', 'tablet', { sw: true }); actors.push(w);
    await w.page.goto(BASE + '/register/'); await w.page.waitForSelector('#loginForm');
    const swReady = await w.page.evaluate(() => navigator.serviceWorker.ready.then(r => !!r.active)).catch(() => false);
    await w.ctx.setOffline(true);
    await w.page.reload().catch(() => { });
    const shellOk = await w.page.locator('#loginForm').isVisible().catch(() => false);
    check('offline: the installed app (service worker) opens its sign-in screen with no network', swReady && shellOk && /Offline/.test(await w.page.locator('#net').innerText().catch(() => '')));
    await shot(w.page, '22_app_opens_offline', 'tablet', 'Offline: the register opens from its saved files with no network and says entries stay on this tablet.');
    await w.ctx.setOffline(false);

    // ======================================================== B3: Astra's trial cases (day 2, shift B), synthetic only
    const rem = (l, r) => l.filter(v => (cur(v.submission).remarks || '') === r);
    const t1 = await actor(browser, 'op.gdc (B3 trial tablet)', 'tablet'); actors.push(t1); const tp = t1.page;
    await signIn(tp, 'op.gdc');
    await startShift(tp, { station: 'GDC-CAST', shift: 'B', date: D2, machines: [M['SYN-G1'], M['SYN-G2']] });
    // This shift accumulates 39 approved rejects during the recovery exercises.
    // Reserve the 39-against-30 exception case for the handover conflict check.
    await production(tp, { machine: M['SYN-G1'], produced: 100, model: 'SYN-MODEL-A', die: 'S1' }); await sent(tp);
    await production(tp, { machine: M['SYN-G2'], produced: 0 }); await sent(tp);

    // H3: a double tap on Save makes one entry
    await fillReject(tp, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B3-DOUBLE' });
    await tp.locator('#app form button[type=submit]').evaluate(b => { b.click(); b.click(); b.click(); });
    await tp.waitForSelector('#outboxCount', { timeout: 15000 }); await sent(tp);
    let bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B3 H3: three taps on Save make one entry on the server', rem(bl, 'SYN-B3-DOUBLE').length === 1, `${rem(bl, 'SYN-B3-DOUBLE').length} stored`);

    // H1/H2: the person changes while an entry is in flight; it is sent as the person who saved it, and nothing of theirs shows for the next
    let release; const held = new Promise(r => { release = r; });
    await tp.route('**/api/register/submissions', async route => {
      if (route.request().method() === 'POST') { await held; return route.continue(); }
      return route.continue();
    });
    await reject(tp, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B3-INFLIGHT' });
    await signOut(tp);
    await signIn(tp, 'op.mc');
    release(); await tp.waitForTimeout(1500); await settle(tp);
    t = await text(tp);
    check('B3 H1/H2: the next person on the tablet sees none of the previous person\'s entries or receipts', !/SYN-B3-INFLIGHT|SYN-B3-DOUBLE|GDC-CAST/.test(t) && !/Submitted for approval\.|Entry received/.test(await tp.locator('#toast').innerText().catch(() => '')));
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    const inflight = rem(bl, 'SYN-B3-INFLIGHT');
    check('B3 H1: the in-flight entry is stored once, as the person who saved it', inflight.length === 1 && inflight[0].submission.createdBy === fx.ids['op.gdc'], `${inflight.length} stored`);
    await tp.unroute('**/api/register/submissions');
    await signOut(tp);
    check('B3 H1: the sign-in screen has nothing waiting (the in-flight entry reached the server)', (await tp.locator('#waiting').isHidden()) || !(await tp.locator('#waiting').innerText()).trim());
    await signIn(tp, 'op.gdc'); await sent(tp);
    t = await text(tp);
    check('B3 H1: back as the first person, the entry shows once, from the server', (t.match(/SYN-B3-INFLIGHT/g) || []).length <= 1 && !/Saved on this tablet|Awaiting server confirmation/.test(t));

    // B7: the look-up of an entry by its id is the GET, or the settle (POST .../retire) that replaced the absent look-up's verdict
    const isLookup = req => { const p = new URL(req.url()).pathname; return (req.method() === 'GET' && /submissions\/[0-9a-f-]{36}$/i.test(p)) || (req.method() === 'POST' && /submissions\/[0-9a-f-]{36}\/retire$/i.test(p)); };
    // B4 (Astra H6): the first send gets no answer (the server may have it); the resend is refused and the look-up cannot answer.
    // The entry is neither received nor refused: it stays "Awaiting server confirmation" with its own id and no correction.
    let h6posts = 0, h6looks = 0;
    await tp.route('**/api/register/submissions', route => {
      if (route.request().method() !== 'POST') return route.continue();
      h6posts++;
      return h6posts === 1 ? route.abort('failed') : route.fulfill({ status: 409, contentType: 'application/problem+json', body: JSON.stringify({ status: 409, code: 'duplicate_entry', title: 'Synthetic refusal for the H6 case.' }) });
    });
    await tp.route('**/api/register/submissions/**', route => { if (!isLookup(route.request())) return route.continue(); h6looks++; return route.fulfill({ status: 503, contentType: 'application/problem+json', body: JSON.stringify({ status: 503, code: 'database_unavailable', title: 'The database is temporarily unavailable.' }) }); });
    await reject(tp, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B4-H6' });
    for (let i = 0; i < 50 && h6posts < 1; i++) await tp.waitForTimeout(100);
    await tp.locator('li.entry', { hasText: 'SYN-B4-H6' }).getByRole('button', { name: /^(Send now|Check now)$/ }).click().catch(() => { });
    for (let i = 0; i < 100 && h6looks < 1; i++) await tp.waitForTimeout(100);
    await tp.waitForTimeout(400); await settle(tp);
    const h6card = await tp.locator('li.entry', { hasText: 'SYN-B4-H6' }).innerText().catch(() => '');
    check('B4 H6: no answer, then a refused resend while the look-up cannot answer: the entry stays "Awaiting server confirmation", never refused', h6posts >= 2 && h6looks >= 1 && /Awaiting server confirmation/.test(h6card) && /Awaiting confirmation: the server may already have this entry/.test(h6card) && (await tp.locator('li.entry', { hasText: 'SYN-B4-H6' }).locator('.chip.refused').count()) === 0, `posts ${h6posts}, look-ups ${h6looks}: ${h6card.replace(/\s+/g, ' ').slice(0, 200)}`);
    await shot(tp, '29_b4_h6_awaiting_confirmation', 'tablet', 'B4 (Astra H6): the first send got no answer and the look-up cannot answer: the entry stays "Awaiting server confirmation" with its own id; no correction is offered, so no second copy can be made.');
    await tp.unroute('**/api/register/submissions'); await tp.unroute('**/api/register/submissions/**');
    await tp.locator('li.entry', { hasText: 'SYN-B4-H6' }).getByRole('button', { name: /^(Send now|Check now)$/ }).click().catch(() => { });
    await sent(tp);
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B4 H6: once the server answers, the entry is stored once under its own id', rem(bl, 'SYN-B4-H6').length === 1, `${rem(bl, 'SYN-B4-H6').length} stored`);

    // ======================================================== B5 (Astra H1): an interrupted send is never entered twice
    // The entry is marked "uncertain" on the tablet before it is sent. (a) The page is closed while the entry is on its way and the
    // server stores it; (b) a proxy answers 502 after the server stored it. Either way the next send is refused and the look-up
    // cannot answer: the entry stays "Awaiting server confirmation" under its own id and no correction is offered.
    let b5looks = 0, b5refused = 0;
    const b5refuse = route => { b5refused++; return route.fulfill({ status: 409, contentType: 'application/problem+json', body: JSON.stringify({ status: 409, code: 'shift_final', title: 'Synthetic refusal for the B5 H1 case.' }) }); };
    const b5listUrl = u => /\/api\/register\/submissions\?/.test(u.href);
    const b5listDown = route => route.request().method() === 'GET' ? b5down(route) : route.continue();
    // the look-up by id AND the shift's list are down (the server is degraded): nothing can tell the tablet whether it has the entry
    const b5down = route => route.fulfill({ status: 503, contentType: 'application/problem+json', body: JSON.stringify({ status: 503, code: 'database_unavailable', title: 'The database is temporarily unavailable.' }) });
    const b5lookupDown = async page => {
      await page.route('**/api/register/submissions/**', route => {
        if (!isLookup(route.request())) return route.continue();
        b5looks++; return b5down(route);
      });
      await page.route(b5listUrl, b5listDown);
    };
    const b5lookupUp = async page => { await page.unroute('**/api/register/submissions'); await page.unroute('**/api/register/submissions/**'); await page.unroute(b5listUrl, b5listDown); };
    const noCorrection = async (page, r) => (await page.locator('li.entry', { hasText: r }).getByRole('button', { name: 'Correct and send again' }).count()) === 0 && (await page.locator('li.entry', { hasText: r }).locator('.chip.refused').count()) === 0;
    await tp.route('**/api/register/submissions', route => route.request().method() === 'POST' ? b5refuse(route) : route.continue());
    await b5lookupDown(tp);
    // Only the closing tab can make the initial POST. A live peer can otherwise claim
    // the shared row first and receive the simulated resend refusal before any send.
    const peerUrl = tp.url();
    await tp.goto('about:blank');
    const tq = await newPage(t1); await signIn(tq, 'op.gdc');
    let closedPosted = false, releaseClosed; const holdClosed = new Promise(r => { releaseClosed = r; });
    await tq.route('**/api/register/submissions', async route => {
      if (route.request().method() !== 'POST') return route.continue();
      const storedResponse = await route.fetch().catch(() => null);
      closedPosted = storedResponse?.status() === 201;   // the server stores it; the answer never reaches the page
      await holdClosed; try { await route.abort(); } catch { }
    });
    await reject(tq, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B5-CLOSED' });
    for (let i = 0; i < 100 && !closedPosted; i++) await tq.waitForTimeout(100);
    await tq.close(); releaseClosed();
    if (!closedPosted) throw Error('B5 setup failed: the first POST did not return 201 before the tab closed');
    await tp.goto(peerUrl); await tp.waitForSelector('#outboxCount', { timeout: 20000 }); await settle(tp);
    for (let i = 0; i < 100 && b5looks < 1; i++) await tp.waitForTimeout(100);
    await tp.waitForTimeout(400); await settle(tp);
    let b5card = await tp.locator('li.entry', { hasText: 'SYN-B5-CLOSED' }).innerText().catch(() => '');
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B5 H1: the page was closed during the send (the server stored it); the resend is refused and the look-up is down: the entry stays "Awaiting server confirmation", no correction offered',
      closedPosted && b5refused >= 1 && b5looks >= 1 && /Awaiting server confirmation/.test(b5card) && await noCorrection(tp, 'SYN-B5-CLOSED') && rem(bl, 'SYN-B5-CLOSED').length === 1, `refused ${b5refused}, look-ups ${b5looks}: ${b5card.replace(/\s+/g, ' ').slice(0, 200)}`);
    await shot(tp, '33_b5_h1_closed_during_send', 'tablet', 'B5 (Astra H1): the app was closed while an entry was being sent and the server stored it. The resend is refused and the look-up cannot answer: the entry stays "Awaiting server confirmation" under its own id; no correction is offered.');
    await b5lookupUp(tp);
    await tp.locator('li.entry', { hasText: 'SYN-B5-CLOSED' }).getByRole('button', { name: /^(Send now|Check now)$/ }).click().catch(() => { });
    await sent(tp);
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B5 H1: once the look-up answers, the tablet finds the stored entry: stored once, nothing left on the tablet', rem(bl, 'SYN-B5-CLOSED').length === 1, `${rem(bl, 'SYN-B5-CLOSED').length} stored`);
    // (b) a 502 after the server stored the entry
    let p502 = 0; b5looks = 0; b5refused = 0;
    await tp.route('**/api/register/submissions', async route => {
      if (route.request().method() !== 'POST') return route.continue();
      if (++p502 === 1) { await route.fetch().catch(() => null); return route.fulfill({ status: 502, contentType: 'text/html', body: '<html><body>Bad gateway (synthetic)</body></html>' }); }
      return b5refuse(route);
    });
    await b5lookupDown(tp);
    await reject(tp, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B5-502' });
    for (let i = 0; i < 50 && p502 < 1; i++) await tp.waitForTimeout(100);
    await tp.locator('li.entry', { hasText: 'SYN-B5-502' }).getByRole('button', { name: /^(Send now|Check now)$/ }).click().catch(() => { });
    for (let i = 0; i < 100 && b5looks < 1; i++) await tp.waitForTimeout(100);
    await tp.waitForTimeout(400); await settle(tp);
    b5card = await tp.locator('li.entry', { hasText: 'SYN-B5-502' }).innerText().catch(() => '');
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B5 H1: a 502 came back after the server stored the entry; the resend is refused and the look-up is down: "Awaiting server confirmation", no correction offered',
      p502 >= 2 && b5looks >= 1 && /Awaiting server confirmation/.test(b5card) && await noCorrection(tp, 'SYN-B5-502') && rem(bl, 'SYN-B5-502').length === 1, `posts ${p502}, look-ups ${b5looks}: ${b5card.replace(/\s+/g, ' ').slice(0, 200)}`);
    await b5lookupUp(tp);
    await tp.locator('li.entry', { hasText: 'SYN-B5-502' }).getByRole('button', { name: /^(Send now|Check now)$/ }).click().catch(() => { });
    await sent(tp);
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B5 H1: after the 502, the entry is stored once under its own id', rem(bl, 'SYN-B5-502').length === 1, `${rem(bl, 'SYN-B5-502').length} stored`);

    {   // B6 cases: their own block scope
    // ======================================================== B6 (Astra H1): a second tab never resends an entry whose first send is on its way
    // Tab A's send is held on its way to the server. Tab B (same tablet, same person) opens and is told to send: it waits (one tab of
    // the browser sends at a time) and makes no second request, no refusal and no correction. Once A's send arrives the entry is stored once.
    const b6twoTabs = async (pa, pb, remarks, label) => {
      let aPosts = 0, bPosts = 0, releaseA; const holdA = new Promise(r => { releaseA = r; });
      await pa.route('**/api/register/submissions', async route => { if (route.request().method() !== 'POST') return route.continue(); aPosts++; await holdA; return route.continue(); });
      await pb.route('**/api/register/submissions', route => { if (route.request().method() === 'POST') bPosts++; return route.continue(); });
      await reject(pa, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks });
      for (let i = 0; i < 100 && aPosts < 1; i++) await pa.waitForTimeout(100);
      await pb.reload(); await pb.waitForSelector('#outboxCount', { timeout: 20000 }); await settle(pb);
      await pb.locator('li.entry', { hasText: remarks }).getByRole('button', { name: /^(Send now|Check now)$/ }).click({ timeout: 3000 }).catch(() => { });
      await pb.waitForTimeout(1500); await settle(pb);
      const card = await pb.locator('li.entry', { hasText: remarks }).innerText().catch(() => '');
      const waited = aPosts === 1 && bPosts === 0 && await noCorrection(pb, remarks) && /Awaiting server confirmation/.test(card);
      check(`B6 H1 (${label}): while tab A's send is on its way, tab B sends nothing and offers no correction; the entry waits for confirmation`, waited, `A posts ${aPosts}, B posts ${bPosts}: ${card.replace(/\s+/g, ' ').slice(0, 200)}`);
      return { release: releaseA, done: async () => { await sent(pa); await pa.unroute('**/api/register/submissions'); await pb.unroute('**/api/register/submissions'); await pb.reload(); await pb.waitForSelector('#outboxCount', { timeout: 20000 }); await sent(pb); return { aPosts, bPosts }; } };
    };
    const tb = await newPage(t1); await signIn(tb, 'op.gdc');
    let b6 = await b6twoTabs(tp, tb, 'SYN-B6-TWOTABS', 'Web Locks');
    await shot(tb, '38_b6_h1_second_tab_waits', 'tablet', 'B6 (Astra H1): a second tab of the same tablet, opened while the first tab\'s send of an entry is still on its way. It sends nothing and offers no correction: the entry stays "Awaiting server confirmation" under its own id.');
    b6.release(); let b6n = await b6.done();
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B6 H1 (Web Locks): once tab A\'s send arrives, the entry is stored once and neither tab keeps a copy', rem(bl, 'SYN-B6-TWOTABS').length === 1 && b6n.bPosts === 0, `${rem(bl, 'SYN-B6-TWOTABS').length} stored, B posts ${b6n.bPosts}`);
    await tb.close();
    // the same on a browser without Web Locks: the entry's in-flight mark keeps the second tab waiting
    const t3 = await actor(browser, 'op.gdc (B6 no Web Locks)', 'tablet'); actors.push(t3);
    await t3.ctx.addInitScript(() => { try { Object.defineProperty(Navigator.prototype, 'locks', { get: () => undefined, configurable: true }); } catch { } });
    const na = t3.page; await signIn(na, 'op.gdc');
    await startShift(na, { station: 'GDC-CAST', shift: 'B', date: D2, machines: [M['SYN-G1'], M['SYN-G2']] });
    const nb = await newPage(t3); await signIn(nb, 'op.gdc');
    check('B6 H1 (no Web Locks): the test browser really has no Web Locks', await na.evaluate(() => !navigator.locks));
    b6 = await b6twoTabs(na, nb, 'SYN-B6-NOLOCKS', 'no Web Locks');
    b6.release(); b6n = await b6.done();
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B6 H1 (no Web Locks): once tab A\'s send arrives, the entry is stored once', rem(bl, 'SYN-B6-NOLOCKS').length === 1 && b6n.bPosts === 0, `${rem(bl, 'SYN-B6-NOLOCKS').length} stored, B posts ${b6n.bPosts}`);
    await nb.close();

    // ======================================================== B6 (Astra H2, H3, M1): late answers, storage failures and open questions at handover
    const t4 = await actor(browser, 'B6 handover tabs', 'tablet'); actors.push(t4);
    const ha = t4.page, hb = await newPage(t4);
    const who = p => p.locator('#who').innerText().catch(() => '');
    const onLogin = async p => (await p.locator('#login').isVisible()) && (await p.locator('#app').isHidden());
    const loginMsg = p => p.locator('#loginError').innerText().catch(() => '');
    await signIn(hb, 'op.mc');
    // H2 (a): the operator's start-up answer is held; another tab signs out; the next person signs in; the late answer then arrives
    let ctxCalls = 0, releaseCtx; const holdCtx = new Promise(r => { releaseCtx = r; });
    await ha.route('**/api/register/context', async route => { if (++ctxCalls === 1) await holdCtx; return route.continue(); });
    await ha.goto(BASE + '/register/'); await ha.waitForSelector('#loginForm');
    await ha.fill('#user', 'op.gdc'); await ha.fill('#pass', PW); await ha.click('#loginForm button[type=submit]');
    for (let i = 0; i < 100 && ctxCalls < 1; i++) await ha.waitForTimeout(100);
    await signOut(hb);
    await ha.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    const endedMid = await onLogin(ha) && /signed out on this device/.test(await loginMsg(ha));
    await signIn(ha, 'op.mc');
    releaseCtx(); await ha.waitForTimeout(1500); await settle(ha);
    let hw = await who(ha), t6 = await text(ha);
    check('B6 H2: a start-up answer for the previous operator that arrives after a sign-out and the next sign-in is dropped: the screen stays the next person\'s',
      ctxCalls >= 2 && endedMid && /Synthetic Operator Machining/.test(hw) && !/Operator GDC/.test(hw) && !/GDC-CAST/.test(t6), `calls ${ctxCalls}, ended ${endedMid}, who "${hw}"`);
    await ha.unroute('**/api/register/context');
    // H2 (b): a sign-in on its way while another tab signs out is not completed
    await signOut(ha); await signIn(hb, 'op.gdc');
    let loginPosts = 0, releaseLogin; const holdLogin = new Promise(r => { releaseLogin = r; });
    await ha.route('**/api/auth/login', async route => { loginPosts++; await holdLogin; return route.continue(); });
    await ha.fill('#user', 'op.mc'); await ha.fill('#pass', PW); await ha.click('#loginForm button[type=submit]');
    for (let i = 0; i < 100 && loginPosts < 1; i++) await ha.waitForTimeout(100);
    await signOut(hb);
    releaseLogin(); await ha.waitForTimeout(1500); await settle(ha);
    const lm = await loginMsg(ha);
    check('B6 H2: a sign-in begun before another tab\'s sign-out is not completed; the person is asked to sign in again',
      loginPosts === 1 && await onLogin(ha) && /signed out on this device while signing in/.test(lm) && !(await who(ha)).trim(), `posts ${loginPosts}: "${lm}"`);
    await shot(ha, '39_b6_h2_sign_in_overtaken', 'tablet', 'B6 (Astra H2): a sign-in was on its way when another tab signed the tablet out. It is not completed: the screen asks the person to sign in again and shows nobody\'s work.');
    await ha.unroute('**/api/auth/login');
    // H3 (a): the sign-out key cannot be written; the other tab is still signed out and this tab says so
    await signIn(ha, 'op.mc'); await signIn(hb, 'op.gdc');
    await ha.evaluate(() => { const o = Storage.prototype.setItem; window.__b6set = o; Storage.prototype.setItem = function (k, v) { if (k === 'qr.device.signout') throw new DOMException('Synthetic storage failure', 'QuotaExceededError'); return o.call(this, k, v); }; });
    await signOut(ha);
    const am = await loginMsg(ha);
    await hb.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    const bm = await loginMsg(hb);
    check('B6 H3: with the sign-out key unwritable, the other tab is still signed out (broadcast) and this tab says the other tabs may not know',
      /could not tell its other tabs/.test(am) && await onLogin(hb) && /signed out on this device/.test(bm) && !(await who(hb)).trim(), `here "${am}", other "${bm}"`);
    await shot(ha, '40_b6_h3_other_tabs_not_told', 'tablet', 'B6 (Astra H3): the tablet could not write its sign-out note. This tab is signed out and says so; the other tab was still signed out through the browser\'s broadcast.');
    await ha.evaluate(() => { Storage.prototype.setItem = window.__b6set; });
    // H3 (b): the queue cannot be read at sign-out: the person is told the count is unknown and can still sign out
    const breakQueue = p => p.evaluate(() => { const f = () => { throw new DOMException('Synthetic read failure', 'UnknownError'); }; window.__b6q = [IDBObjectStore.prototype.getAll, IDBIndex.prototype.getAll]; IDBObjectStore.prototype.getAll = f; IDBIndex.prototype.getAll = f; });
    const mendQueue = p => p.evaluate(() => { [IDBObjectStore.prototype.getAll, IDBIndex.prototype.getAll] = window.__b6q; });
    await signIn(ha, 'op.mc');
    await breakQueue(ha);
    await ha.locator('#signout').click(); await ha.waitForSelector('#dlg[open]', { timeout: 15000 }).catch(() => { });
    const qt = await ha.locator('#dlg').innerText().catch(() => '');
    check('B6 H3: Sign out with an unreadable queue asks, saying the number of waiting entries is not known', /The Tablet Could Not Check Its Saved Entries/.test(qt) && /Sign out anyway/.test(qt), qt.replace(/\s+/g, ' ').slice(0, 200));
    await shot(ha, '41_b6_h3_queue_unreadable', 'tablet', 'B6 (Astra H3): the tablet could not read its saved entries at sign-out. It says the number is not known and that anything saved stays on the tablet; "Sign out anyway" still signs out.');
    await ha.click('#dlgOk'); await ha.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { }); await settle(ha);
    const wt = await ha.locator('#waiting').innerText().catch(() => '');
    check('B6 H3: "Sign out anyway" signs out; the sign-in screen says it could not check for waiting entries (never "nothing waiting")', await onLogin(ha) && /could not check whether entries are waiting/.test(wt), wt);
    await mendQueue(ha);
    // M1: a question open in this tab when another tab signs out is closed; it cannot act for the next person
    await signIn(ha, 'op.mc'); await signIn(hb, 'op.gdc');
    await breakQueue(ha);
    await ha.locator('#signout').click(); await ha.waitForSelector('#dlg[open]', { timeout: 15000 }).catch(() => { });
    const dlgWas = await ha.locator('#dlg[open]').count();
    await mendQueue(ha);
    await signOut(hb);
    await ha.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { }); await settle(ha);
    const dlgNow = await ha.locator('#dlg[open]').count();
    await signIn(ha, 'op.gdc'); await ha.waitForTimeout(800);
    hw = await who(ha);
    check('B6 M1: a "Sign out anyway" question left open when another tab signs out is closed unanswered; the next person stays signed in',
      dlgWas === 1 && dlgNow === 0 && /Synthetic Operator GDC/.test(hw) && !(await ha.locator('#dlg[open]').count()), `open before ${dlgWas}, after ${dlgNow}, who "${hw}"`);
    await signOut(ha); await hb.close();
    }

    {   // B7 cases (Astra's B6 review, trial cases T16–T19): their own block scope
    const who = p => p.locator('#who').innerText().catch(() => '');
    const onLogin = async p => (await p.locator('#login').isVisible()) && (await p.locator('#app').isHidden());
    const loginMsg = p => p.locator('#loginError').innerText().catch(() => '');
    const shiftB = p => startShift(p, { station: 'GDC-CAST', shift: 'B', date: D2, machines: [M['SYN-G1'], M['SYN-G2']] });
    const rejectOne = (p, remarks) => reject(p, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks });
    // the tablet's clock moved by off ms (Date and Date.now; timers are not affected)
    const moveClock = (p, off) => p.evaluate(o => { const D = window.__realDate || Date; window.__realDate = D; class FD extends D { constructor(...a) { if (a.length) super(...a); else super(D.now() + o); } static now() { return D.now() + o; } } window.Date = FD; }, off);
    const realClock = p => p.evaluate(() => { if (window.__realDate) window.Date = window.__realDate; });
    // the body of the first matching response is held after its headers arrived (Response.text waits), until releaseBody
    const holdBody = (p, re) => p.evaluate(src => { const rx = new RegExp(src); const orig = Response.prototype.text; let rel; const gate = new Promise(r => { rel = r; }); const st = { orig, rel, held: 0, taken: false }; window.__b7body = st; Response.prototype.text = async function () { if (!st.taken && rx.test(this.url)) { st.taken = true; st.held++; await gate; } return orig.call(this); }; }, re.source);
    const bodyHeld = p => p.evaluate(() => window.__b7body ? window.__b7body.held : 0).catch(() => 0);
    const releaseBody = p => p.evaluate(() => { const st = window.__b7body; if (st) { Response.prototype.text = st.orig; st.rel(); } });
    const breakSignOutKey = p => p.evaluate(() => { const o = Storage.prototype.setItem; window.__b7set = o; Storage.prototype.setItem = function (k, v) { if (k === 'qr.device.signout') throw new DOMException('Synthetic storage failure', 'QuotaExceededError'); return o.call(this, k, v); }; });
    const mendSignOutKey = p => p.evaluate(() => { if (window.__b7set) Storage.prototype.setItem = window.__b7set; });

    // ======================================================== B7 H1 / T18: a delayed commit beyond 120 s is never a second entry
    // The first send gets a 502 and never reaches the server (it is kept to be delivered later). The tablet clock is moved 130 s on,
    // the resend is refused, so the tablet asks the server to settle the entry number: the server retires it. The person discards
    // the entry and enters it again (a new number); the original request then arrives and is refused: one entry in the register.
    const t5 = await actor(browser, 'op.gdc (B7 delayed commit)', 'tablet'); actors.push(t5);
    const da = t5.page; await signIn(da, 'op.gdc'); await shiftB(da);
    let lateReq = null, lateTok = null, b7posts = 0, b7refused = 0, b7retires = 0;
    await da.route('**/api/register/submissions', async route => {
      const q = route.request(); if (q.method() !== 'POST') return route.continue();
      const b = q.postDataJSON(); b7posts++;
      if (!lateReq) { lateReq = b; lateTok = (q.headers()['authorization'] || '').replace(/^Bearer /, ''); return route.fulfill({ status: 502, contentType: 'text/html', body: '<html><body>Bad gateway (synthetic)</body></html>' }); }
      if (b.submissionId === lateReq.submissionId) { b7refused++; return route.fulfill({ status: 409, contentType: 'application/problem+json', body: JSON.stringify({ status: 409, code: 'shift_final', title: 'Synthetic refusal for the B7 H1 case.' }) }); }
      return route.continue();
    });
    await da.route('**/api/register/submissions/**', route => { if (route.request().method() === 'POST' && /\/retire$/.test(new URL(route.request().url()).pathname)) b7retires++; return route.continue(); });
    await rejectOne(da, 'SYN-B7-LATE');
    for (let i = 0; i < 100 && !lateReq; i++) await da.waitForTimeout(100);
    await moveClock(da, 130000);
    await card(da, 'SYN-B7-LATE').getByRole('button', { name: /^(Send now|Check now)$/ }).click().catch(() => { });
    for (let i = 0; i < 150 && b7retires < 1; i++) await da.waitForTimeout(100);
    // The settle request starts before the server answers and the tablet redraws.
    await card(da, 'SYN-B7-LATE').getByRole('button', { name: 'Discard' }).waitFor({ timeout: 15000 });
    const lateCard = await card(da, 'SYN-B7-LATE').innerText().catch(() => '');
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B7 H1 (T18): a 502, the clock 130 s on, then a refused resend: the tablet has the server settle the entry number; it is retired, so the entry can be corrected or discarded',
      b7refused >= 1 && b7retires >= 1 && (await card(da, 'SYN-B7-LATE').locator('.chip.refused').count()) === 1 && /Discard/.test(lateCard) && /its number is closed/.test(lateCard) && rem(bl, 'SYN-B7-LATE').length === 0,
      `posts ${b7posts}, refused ${b7refused}, settles ${b7retires}: ${lateCard.replace(/\s+/g, ' ').slice(0, 200)}`);
    await shot(da, '42_b7_h1_entry_number_retired', 'tablet', 'B7 (Astra H1, trial T18): the first send got a 502, the tablet clock moved 130 s on, and the resend was refused. The tablet asked the server to settle the entry number; the server retired it, so the earlier send can never be stored. Only now is the entry offered for correction or discarding.');
    // Delay the refresh kicked off by Discard until the next form is populated.
    await da.evaluate(() => {
      const read = Outbox.forOwner;
      const gate = new Promise(resolve => { window.releaseDiscardRefresh = resolve; });
      window.discardRefreshReads = 0;
      Outbox.forOwner = async function (...args) {
        if (!/refreshOperator/.test(new Error().stack || '')) return read(...args);
        window.discardRefreshReads++;
        await gate;
        const result = await read(...args);
        if (window.discardRefreshReads >= 2) {
          Outbox.forOwner = read;
          setTimeout(() => { window.discardRefreshDone = true; }, 0);
        }
        return result;
      };
    });
    await card(da, 'SYN-B7-LATE').getByRole('button', { name: 'Discard' }).click();
    await da.waitForSelector('#dlg[open]', { timeout: 15000 }); await da.click('#dlgOk');
    await da.waitForFunction(() => window.discardRefreshReads > 0);
    await fillReject(da, { machine: M['SYN-G1'], category:'Casting', defect:'Cold Shot', qty:1,
      model:'SYN-MODEL-A', die:'S1', remarks:'SYN-B7-LATE' });
    await da.evaluate(() => window.releaseDiscardRefresh());
    await da.waitForFunction(() => window.discardRefreshDone);
    check('R94: the late Discard refresh preserves the next form and its values',
      await da.locator('textarea[name=remarks]').inputValue() === 'SYN-B7-LATE' &&
      await da.locator('input[name=category]:checked').inputValue() === 'Casting');
    await save(da); await sent(da);
    const late = await call(lateTok, 'POST', '/api/register/submissions', lateReq);
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B7 H1 (T18): the person discards and enters it again; the original request then arrives and is refused (id_retired): one entry in the register',
      late.status === 409 && late.body && late.body.code === 'id_retired' && rem(bl, 'SYN-B7-LATE').length === 1, `late send ${late.status} ${late.body && late.body.code}, stored ${rem(bl, 'SYN-B7-LATE').length}`);
    await realClock(da); await da.unroute('**/api/register/submissions'); await da.unroute('**/api/register/submissions/**');

    // ======================================================== B7 H2 / T17: a held screen refresh never strands the outbox lock
    // Tab A's send succeeds; the screen refresh after it is held. Tab A signs out, the next person signs in there, and an entry is
    // saved in tab B: it is sent at once, because the lock was released before the refresh.
    const t6 = await actor(browser, 'B7 lock tabs', 'tablet'); actors.push(t6);
    const la = t6.page; await signIn(la, 'op.gdc'); await shiftB(la);
    const lb = await newPage(t6); await signIn(lb, 'op.gdc');
    let refreshArmed = false, refreshHeld = 0, releaseRefresh; const holdRefresh = new Promise(r => { releaseRefresh = r; });
    const listUrl = u => /\/api\/register\/submissions\?/.test(u.href);
    await la.route(listUrl, async route => { if (refreshArmed && route.request().method() === 'GET') { refreshArmed = false; refreshHeld++; await holdRefresh; } return route.continue().catch(() => { }); });
    await la.route('**/api/register/submissions', async route => { if (route.request().method() !== 'POST') return route.continue(); const resp = await route.fetch(); refreshArmed = true; return route.fulfill({ response: resp }); });
    await rejectOne(la, 'SYN-B7-LOCK-A');
    for (let i = 0; i < 150 && refreshHeld < 1; i++) await la.waitForTimeout(100);
    const lockNames = p => p.evaluate(async () => (await navigator.locks.query()).held.map(l => l.name));
    const heldDuringRefresh = await lockNames(lb);
    await signOut(la);
    await lb.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    await signIn(la, 'op.mc'); await signIn(lb, 'op.gdc');
    let lbPosts = 0; await lb.route('**/api/register/submissions', r => { if (r.request().method() === 'POST') lbPosts++; return r.continue(); });
    await rejectOne(lb, 'SYN-B7-LOCK-B');
    let lbSent = true; try { await sent(lb); } catch { lbSent = false; }
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B7 H2 (T17): with tab A\'s screen refresh still held after its send, the outbox lock is free; after the handover an entry saved in tab B is sent at once',
      refreshHeld === 1 && !heldDuringRefresh.includes('qr.register.outbox') && lbSent && lbPosts >= 1 && rem(bl, 'SYN-B7-LOCK-A').length === 1 && rem(bl, 'SYN-B7-LOCK-B').length === 1,
      `refresh held ${refreshHeld}, locks held [${heldDuringRefresh.join(', ')}], B posts ${lbPosts}, sent ${lbSent}`);
    await shot(lb, '43_b7_h2_lock_free_after_handover', 'tablet', 'B7 (Astra H2, trial T17): the other tab\'s screen refresh is still held after its send and that tab has changed person; an entry saved here was sent at once. The send lock is released before any screen refresh.');
    releaseRefresh(); await la.waitForTimeout(1200); await settle(la);
    check('B7 H2 (T17): the earlier person\'s held refresh, released afterwards, draws nothing on the next person\'s screen',
      /Synthetic Operator Machining/.test(await who(la)) && !/SYN-B7-LOCK-A|GDC-CAST/.test(await text(la)), await who(la));
    await lb.unroute('**/api/register/submissions'); await la.unroute('**/api/register/submissions'); await la.unroute(listUrl);
    await signOut(la); await lb.close();

    // ======================================================== B7 H3 / T16: a response body that arrives late is checked again
    const t7 = await actor(browser, 'B7 late body tabs', 'tablet'); actors.push(t7);
    const ba = t7.page; await signIn(ba, 'op.gdc'); await shiftB(ba);
    const bb = await newPage(t7); await signIn(bb, 'op.gdc');
    const handoverUrl = '**/api/register/shifts/handover**';
    // (a) a 401 whose body is held until the next person has signed in
    await ba.route(handoverUrl, route => route.fulfill({ status: 401, contentType: 'application/problem+json', body: JSON.stringify({ status: 401, title: 'Synthetic: the token is no longer valid.' }) }));
    await holdBody(ba, /\/api\/register\/shifts\/handover/);
    await ba.getByRole('button', { name: 'Hand over / close my shift' }).click();
    for (let i = 0; i < 100 && !(await bodyHeld(ba)); i++) await ba.waitForTimeout(100);
    const held401 = await bodyHeld(ba);
    await signOut(bb);
    await ba.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    await ba.unroute(handoverUrl);
    await signIn(ba, 'op.mc');
    await releaseBody(ba); await ba.waitForTimeout(1500); await settle(ba);
    check('B7 H3 (T16): a 401 whose body arrives after a sign-out and the next sign-in is dropped: the next person stays signed in',
      held401 === 1 && /Synthetic Operator Machining/.test(await who(ba)) && !(await onLogin(ba)), `held ${held401}, who "${await who(ba)}", message "${await loginMsg(ba)}"`);
    // (b) a handover answer whose body is held until the next person has signed in
    await signOut(ba); await signIn(ba, 'op.gdc'); await signIn(bb, 'op.gdc');
    await holdBody(ba, /\/api\/register\/shifts\/handover/);
    await ba.getByRole('button', { name: 'Hand over / close my shift' }).click();
    for (let i = 0; i < 100 && !(await bodyHeld(ba)); i++) await ba.waitForTimeout(100);
    const heldH = await bodyHeld(ba);
    await signOut(bb);
    await ba.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    await signIn(ba, 'op.mc');
    await releaseBody(ba); await ba.waitForTimeout(1500); await settle(ba);
    check('B7 H3 (T16): a handover answer whose body arrives after the next sign-in is not drawn: the screen and the name are the next person\'s',
      heldH === 1 && /Synthetic Operator Machining/.test(await who(ba)) && (await ba.locator('#app h2', { hasText: 'Hand over / close my shift' }).count()) === 0 && !/GDC-CAST/.test(await text(ba)), `held ${heldH}, who "${await who(ba)}"`);
    await shot(ba, '44_b7_h3_late_body_dropped', 'tablet', 'B7 (Astra H3, trial T16): the previous operator\'s handover answer arrived (its body late) after the next operator signed in. It is dropped: the screen and the name at the top are the next operator\'s.');
    // (c) the dashboard: a 401 whose body arrives after another sign-in in the tab neither ends the new session nor settles
    const dq = await newPage(t7);
    await dq.goto(BASE + '/dashboard/'); await dq.waitForSelector('#loginForm');
    let dres = null;
    try {
      dres = await dq.evaluate(async () => {
        const gen = localStorage.getItem('qr.device.signout') || '0', K = 'qr.dashboard.session';
        sessionStorage.setItem(K, JSON.stringify({ token: 'synthetic-old-token', role: 'Supervisor', gen, seen: [] }));
        const orig = Response.prototype.text; let rel; const gate = new Promise(r => { rel = r; });
        Response.prototype.text = async function () { await gate; return orig.call(this); };
        let settled = 'pending';
        QR.api('/api/reports/summary').then(() => { settled = 'resolved'; }, e => { settled = 'rejected: ' + e.message; });
        await new Promise(r => setTimeout(r, 800));
        sessionStorage.setItem(K, JSON.stringify({ token: 'synthetic-new-token', role: 'Supervisor', gen, seen: [] }));
        rel(); Response.prototype.text = orig;
        await new Promise(r => setTimeout(r, 1000));
        const now = JSON.parse(sessionStorage.getItem(K) || 'null');
        return { settled, token: now && now.token, expired: sessionStorage.getItem(K + '.expired') };
      });
    } catch (e) { dres = { error: e.message }; }
    check('B7 H3 (T16): dashboard: a 401 whose body arrives after the tab\'s session changed is dropped; the newer session stays',
      !!dres && dres.settled === 'pending' && dres.token === 'synthetic-new-token' && !dres.expired, JSON.stringify(dres));
    await dq.close();

    // ======================================================== B7 H4 / T19: sign-outs are ordered by generation, never by the clock
    // (a) a sign-in on its way while another tab signs out with the sign-out key unwritable: the broadcast ends the sign-in
    await signOut(ba); await signIn(bb, 'op.gdc');
    let lp = 0, releaseLogin; const holdLogin = new Promise(r => { releaseLogin = r; });
    await ba.route('**/api/auth/login', async route => { lp++; await holdLogin; return route.continue(); });
    await ba.fill('#user', 'op.mc'); await ba.fill('#pass', PW); await ba.click('#loginForm button[type=submit]');
    for (let i = 0; i < 100 && lp < 1; i++) await ba.waitForTimeout(100);
    await breakSignOutKey(bb); await signOut(bb); await mendSignOutKey(bb);
    const bbMsg = await loginMsg(bb);
    releaseLogin(); await ba.waitForTimeout(1500); await settle(ba);
    const m19 = await loginMsg(ba);
    check('B7 H4 (T19): a sign-in on its way when another tab signs out with the sign-out key unwritable is not completed; the person is asked to sign in again',
      lp === 1 && /could not tell its other tabs/.test(bbMsg) && await onLogin(ba) && /signed out on this device while signing in/.test(m19) && !(await who(ba)).trim(), `posts ${lp}, other tab "${bbMsg}", here "${m19}"`);
    await shot(ba, '45_b7_h4_pending_sign_in_ended', 'tablet', 'B7 (Astra H4, trial T19): a sign-in was on its way when another tab signed out and could not write its sign-out note. The browser\'s broadcast still ended the sign-in: nobody is signed in and the person is asked to sign in again.');
    await ba.unroute('**/api/auth/login');
    // (b) a delayed broadcast of a sign-out the session already knew of, with the tablet clock moved back 5 s, ends nothing
    await signIn(bb, 'op.gdc'); await signOut(bb);
    const g1 = await bb.evaluate(() => localStorage.getItem('qr.device.signout'));
    await moveClock(ba, -5000);
    await signIn(ba, 'op.mc');
    await bb.evaluate(g => { const c = new BroadcastChannel('qr.device'); c.postMessage({ signout: g, at: Date.now() }); c.close(); }, g1);
    await ba.waitForTimeout(1200); await settle(ba);
    check('B7 H4 (T19): a delayed broadcast of a sign-out that happened before this sign-in (clock moved back 5 s) does not sign out the newer session',
      /Synthetic Operator Machining/.test(await who(ba)) && !(await onLogin(ba)), `generation ${g1}, who "${await who(ba)}"`);
    // (c) a sign-out this session never knew of ends it, whatever the clock says
    await bb.evaluate(() => { const c = new BroadcastChannel('qr.device'); c.postMessage({ signout: 'synthetic.newer', at: 0 }); c.close(); });
    await ba.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    check('B7 H4 (T19): a broadcast of a sign-out the session never knew of ends it, whatever its time', await onLogin(ba) && /signed out on this device/.test(await loginMsg(ba)), await loginMsg(ba));
    await realClock(ba); await bb.close();

    // ======================================================== B7 M2: two tabs without Web Locks told to send at the same moment
    const t8 = await actor(browser, 'op.gdc (B7 simultaneous claim)', 'tablet'); actors.push(t8);
    await t8.ctx.addInitScript(() => { try { Object.defineProperty(Navigator.prototype, 'locks', { get: () => undefined, configurable: true }); } catch { } });
    const ma = t8.page; await signIn(ma, 'op.gdc'); await shiftB(ma);
    const mb = await newPage(t8); await signIn(mb, 'op.gdc');
    let maPosts = 0, mbPosts = 0, releaseM; const holdM = new Promise(r => { releaseM = r; });
    await ma.route('**/api/register/submissions', async route => { if (route.request().method() !== 'POST') return route.continue(); maPosts++; await holdM; return route.continue(); });
    await mb.route('**/api/register/submissions', async route => { if (route.request().method() !== 'POST') return route.continue(); mbPosts++; await holdM; return route.continue(); });
    await t8.ctx.setOffline(true);
    await rejectOne(ma, 'SYN-B7-CLAIM');
    await t8.ctx.setOffline(false);
    await Promise.all([ma.evaluate(() => window.dispatchEvent(new Event('online'))), mb.evaluate(() => window.dispatchEvent(new Event('online')))]);
    for (let i = 0; i < 50 && maPosts + mbPosts < 1; i++) await ma.waitForTimeout(100);
    await Promise.all([ma.evaluate(() => window.dispatchEvent(new Event('online'))), mb.evaluate(() => window.dispatchEvent(new Event('online')))]);
    await ma.waitForTimeout(1500);
    const claimPosts = maPosts + mbPosts;
    releaseM();
    for (let i = 0; i < 60; i++) { bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' }); if (rem(bl, 'SYN-B7-CLAIM').length) break; await ma.waitForTimeout(250); }
    check('B7 M2 (no Web Locks): two tabs told to send at the same moment: one claims the entry (one IndexedDB transaction), the other sends nothing; stored once',
      claimPosts === 1 && rem(bl, 'SYN-B7-CLAIM').length === 1, `A posts ${maPosts}, B posts ${mbPosts}, stored ${rem(bl, 'SYN-B7-CLAIM').length}`);
    await ma.unroute('**/api/register/submissions'); await mb.unroute('**/api/register/submissions');
    await ma.reload(); await ma.waitForSelector('#outboxCount', { timeout: 20000 }); await sent(ma);
    await signOut(ma); await mb.close();
    }

    {   // B8 cases (Astra's B7 review): their own block scope
    const who = p => p.locator('#who').innerText().catch(() => '');
    const onLogin = async p => (await p.locator('#login').isVisible()) && (await p.locator('#app').isHidden());
    const shiftB = p => startShift(p, { station: 'GDC-CAST', shift: 'B', date: D2, machines: [M['SYN-G1'], M['SYN-G2']] });
    const rejectOne = (p, remarks) => reject(p, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1' , remarks });
    const gdcB = async () => list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    // one IndexedDB record of the tablet, read or changed in one transaction (the tablet's own database, as a page script would)
    const idb = (p, id, patch) => p.evaluate(([id, patch]) => new Promise((res, rej) => {
      const o = indexedDB.open('qr-register'); o.onerror = () => rej(o.error);
      o.onsuccess = () => { const db = o.result, t = db.transaction('outbox', 'readwrite'), s = t.objectStore('outbox'); let out = null;
        const g = s.get(id); g.onsuccess = () => { out = g.result || null; if (out && patch) { for (const [k, v] of Object.entries(patch)) { if (v === '__delete') delete out[k]; else out[k] = v; } s.put(out); } };
        t.oncomplete = () => { db.close(); res(out); }; t.onerror = () => rej(t.error); };
    }), [id, patch || null]);
    const idbPut = (p, rec) => p.evaluate(rec => new Promise((res, rej) => {
      const o = indexedDB.open('qr-register'); o.onerror = () => rej(o.error);
      o.onsuccess = () => { const db = o.result, t = db.transaction('outbox', 'readwrite'); t.objectStore('outbox').put(rec); t.oncomplete = () => { db.close(); res(true); }; t.onerror = () => rej(t.error); };
    }), rec);
    const isRetire = r => r.request().method() === 'POST' && /\/retire$/.test(new URL(r.request().url()).pathname);

    // ======================================================== B8 H1 (trial T20): a refused entry saved by the B6 app, on disk at upgrade
    // The first send gets a 502 (the request is kept, to be delivered later). The tablet record is then rewritten exactly as the B6
    // app left such an entry after its quiet window (refused, "ever uncertain", its number never settled) and the page is loaded
    // again (the new app over the same IndexedDB). "Correct and send again" first has the server settle the old number: while the
    // server cannot answer nothing opens; once it answers the old number is retired and the correction is sent under a new one. The
    // original request then arrives and is refused: one entry in the register.
    const u8 = await actor(browser, 'op.gdc (B8 upgrade)', 'tablet'); actors.push(u8);
    const ua = u8.page; await signIn(ua, 'op.gdc'); await shiftB(ua);
    let upReq = null, upTok = null, upRetires = 0;
    await ua.route('**/api/register/submissions', async route => {
      const q = route.request(); if (q.method() !== 'POST') return route.continue();
      const b = q.postDataJSON();
      if (!upReq) { upReq = b; upTok = (q.headers()['authorization'] || '').replace(/^Bearer /, ''); }
      if (b.submissionId === upReq.submissionId) return route.fulfill({ status: 502, contentType: 'text/html', body: '<html><body>Bad gateway (synthetic)</body></html>' });
      return route.continue();
    });
    await rejectOne(ua, 'SYN-B8-UPGRADE');
    for (let i = 0; i < 100 && !upReq; i++) await ua.waitForTimeout(100);
    const b6rec = await idb(ua, upReq.submissionId, { state: 'refused', uncertain: false, everUncertain: true, unknownSince: '__delete', sending: '__delete', retired: '__delete', replacementId: '__delete', code: 'shift_final', lastError: 'The shift was closed. (synthetic B6 refusal)' });
    await ua.reload(); await ua.waitForSelector('#outboxCount', { timeout: 20000 }); await settle(ua);
    // the server cannot settle it yet: nothing opens, the entry stays as it was
    await ua.route('**/api/register/submissions/**', route => isRetire(route) ? route.abort() : route.continue());
    await card(ua, 'SYN-B8-UPGRADE').getByRole('button', { name: 'Correct and send again' }).click();
    await ua.waitForTimeout(1200);
    const toastDown = await ua.locator('#toast').innerText().catch(() => '');
    const noForm = (await ua.locator('#app form').count()) === 0;
    await ua.unroute('**/api/register/submissions/**');
    await ua.route('**/api/register/submissions/**', route => { if (isRetire(route)) upRetires++; return route.continue(); });
    await card(ua, 'SYN-B8-UPGRADE').getByRole('button', { name: 'Correct and send again' }).click();
    await ua.waitForSelector('#app form h2', { timeout: 15000 });
    await save(ua); await sent(ua);
    const upLate = await call(upTok, 'POST', '/api/register/submissions', upReq);
    bl = await gdcB();
    const upStored = rem(bl, 'SYN-B8-UPGRADE');
    check('B8 H1 (T20): a refused entry left by the B6 app is corrected only after the server settles its old number (nothing opens while it cannot answer); the original request then arrives and is refused: one entry',
      !!b6rec && b6rec.everUncertain && noForm && /could not confirm this entry yet/.test(toastDown) && upRetires >= 1 && upLate.status === 409 && upLate.body && upLate.body.code === 'id_retired'
        && upStored.length === 1 && upStored[0].submission.submissionId !== upReq.submissionId,
      `form while down ${!noForm}, toast "${toastDown}", settles ${upRetires}, late ${upLate.status} ${upLate.body && upLate.body.code}, stored ${upStored.length}`);
    await shot(ua, '46_b8_h1_upgrade_entry_settled_then_corrected', 'tablet', 'B8 (Astra H1, trial T20): an entry refused by the B6 app was still on the tablet at the upgrade. Its correction opened only after the server had settled (retired) its old number; it was sent under a new number, and the original request, delivered afterwards, was refused. One entry in the register.');
    await ua.unroute('**/api/register/submissions'); await ua.unroute('**/api/register/submissions/**');

    // ======================================================== B8 H2 (trial T21): one retired entry corrected in two tabs
    const twoId = await ua.evaluate(() => crypto.randomUUID());
    await idbPut(ua, Object.assign({}, b6rec, { id: twoId, payload: Object.assign({}, b6rec.payload, { remarks: 'SYN-B8-TWO' }), savedAt: new Date().toISOString(), state: 'refused', uncertain: false, everUncertain: true, retired: true, code: 'id_retired', lastError: 'Synthetic: this entry number is retired.' }));
    // B9 (Astra H1): the correction names the number it replaces, and the server links only a number it retired: retire it there
    await call(upTok, 'POST', `/api/register/submissions/${twoId}/retire`, {});
    const ub = await newPage(u8); await signIn(ub, 'op.gdc');
    await ua.reload(); await ua.waitForSelector('#outboxCount', { timeout: 20000 }); await settle(ua);
    await card(ua, 'SYN-B8-TWO').getByRole('button', { name: 'Correct and send again' }).click(); await ua.waitForSelector('#app form h2');
    await card(ub, 'SYN-B8-TWO').getByRole('button', { name: 'Correct and send again' }).click(); await ub.waitForSelector('#app form h2');
    await save(ua); await sent(ua);
    await ub.locator('#app form button[type=submit]').click(); await ub.waitForTimeout(1000);
    const staleMsg = await ub.locator('#app form .error').innerText().catch(() => '');
    const saveOff = await ub.locator('#app form button[type=submit]').isDisabled().catch(() => false);
    await shot(ub, '47_b8_h2_second_tab_correction_already_saved', 'tablet', 'B8 (Astra H2, trial T21): the same retired entry was opened for correction in two tabs. The first tab saved and sent it; this tab\'s Save finds the entry changed (no longer the refused entry) and saves nothing (Save stays off).');
    await ub.getByRole('button', { name: 'Cancel' }).click(); await finishCancel(ub); await settle(ub);
    for (let i = 0; i < 20; i++) { bl = await gdcB(); if (rem(bl, 'SYN-B8-TWO').length) break; await ub.waitForTimeout(250); }
    const onTablet = await ub.evaluate(() => new Promise(res => { const o = indexedDB.open('qr-register'); o.onsuccess = () => { const t = o.result.transaction('outbox'); const g = t.objectStore('outbox').getAll(); g.onsuccess = () => { res(g.result.filter(x => x.payload && x.payload.remarks === 'SYN-B8-TWO').length); o.result.close(); }; }; }));
    // R82 (Astra fourteenth review M2): the second form says its entry changed or is no longer on the tablet, never "already saved"
    check('B8 H2 (T21): one retired entry corrected in two tabs: the second form finds the entry changed (the correction already saved) and saves nothing; one entry in the register, none left on the tablet',
      /has changed or is no longer on this tablet, so your correction was NOT saved/.test(staleMsg) && !/already saved/.test(staleMsg) && saveOff && rem(bl, 'SYN-B8-TWO').length === 1 && onTablet === 0, `message "${staleMsg}", save off ${saveOff}, stored ${rem(bl, 'SYN-B8-TWO').length}, on tablet ${onTablet}`);

    // ======================================================== B8 M1: a late answer never changes an entry another send has settled
    const m1 = await ua.evaluate(async () => {
      const id = Outbox.newId();
      await Outbox.put({ id, owner: 'synthetic|b8m1', server: location.origin, userId: -1, kind: 'Rejection', payload: {}, savedAt: new Date().toISOString(), state: 'saved', attempts: 0 });
      const c1 = await Outbox.claim(id, 'tab-held', 120000, null, false);
      const c2 = await Outbox.claim(id, 'tab-later', 120000, { tab: 'tab-held', at: c1.item.sending.at }, false);
      const done = await Outbox.update(id, c2.token, x => Object.assign(x, { sending: null, state: 'refused', retired: true, lastError: 'Synthetic: retired.' }));
      const late = await Outbox.update(id, c1.token, x => { x.sending = null; x.lastError = 'The server did not confirm it yet. It is sent again automatically; do not enter it again.'; });
      const again = await Outbox.update(id, c2.token, x => { x.lastError = 'Synthetic: changed twice.'; });
      const after = await Outbox.get(id); await Outbox.del(id);
      return { tokens: !!c1.token && !!c2.token && c1.token !== c2.token, done: !!done, late, again, state: after.state, retired: after.retired, msg: after.lastError };
    });
    check('B8 M1: every claim has its own attempt token; a late answer of an earlier claim (and a second completion) leaves the retired entry and its instructions as they are',
      m1.tokens && m1.done && m1.late === null && m1.again === null && m1.state === 'refused' && m1.retired === true && m1.msg === 'Synthetic: retired.', JSON.stringify(m1));

    // ======================================================== B8 H3 (trial T22): a late tablet-queue read after the next person's form
    // Tab A has an entry of its own on the tablet. After a send, A's screen refresh reads the tablet queue; that read is held. A is
    // signed out from tab B, B (another operator) signs in in tab A, opens a form and presses Cancel after the held read came back.
    const aOnly = await ua.evaluate(() => crypto.randomUUID());
    await idbPut(ua, Object.assign({}, b6rec, { id: aOnly, payload: Object.assign({}, b6rec.payload, { remarks: 'SYN-B8-A-ONLY' }), savedAt: new Date().toISOString(), state: 'refused', uncertain: false, everUncertain: false, code: 'shift_final', lastError: 'Synthetic refusal: shown to operator A only.' }));
    await ua.reload(); await ua.waitForSelector('#outboxCount', { timeout: 20000 }); await settle(ua);
    const aSees = await card(ua, 'SYN-B8-A-ONLY').count();
    await ua.evaluate(() => {
      const orig = Outbox.forOwner; let rel; const gate = new Promise(r => { rel = r; });
      const st = { held: 0, rel, orig }; window.__b8read = st;
      Outbox.forOwner = function (o) { if (!st.held && /refreshOperator/.test(new Error().stack || '')) { st.held++; return orig.call(this, o).then(v => gate.then(() => v)); } return orig.call(this, o); };
    });
    await rejectOne(ua, 'SYN-B8-READ-SEND');
    for (let i = 0; i < 150 && !(await ua.evaluate(() => window.__b8read.held)); i++) await ua.waitForTimeout(100);
    const readHeld = await ua.evaluate(() => window.__b8read.held);
    await signOut(ub);
    await ua.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    await signIn(ua, 'op.mc');
    const hasForm = (await ua.locator('#app .actions button').count()) > 0;
    if (hasForm) { await ua.locator('#app .actions button').first().click(); await ua.waitForSelector('#app form h2'); }
    await ua.evaluate(() => { const st = window.__b8read; Outbox.forOwner = st.orig; st.rel(); });
    await ua.waitForTimeout(1000);
    if (hasForm) { await ua.getByRole('button', { name: 'Cancel' }).click(); await finishCancel(ua); await settle(ua); }
    const bText = await text(ua), bWho = await who(ua);
    check('B8 H3 (T22): a tablet-queue read of the previous operator that comes back after the next operator opened a form is dropped: after Cancel the screen shows only the next operator\'s own entries',
      aSees === 1 && readHeld === 1 && hasForm && /Synthetic Operator Machining/.test(bWho) && !/SYN-B8-A-ONLY|SYN-B8-READ-SEND|GDC-CAST/.test(bText), `A saw ${aSees}, read held ${readHeld}, form ${hasForm}, who "${bWho}"`);
    await shot(ua, '48_b8_h3_late_queue_read_dropped', 'tablet', 'B8 (Astra H3, trial T22): the previous operator\'s tablet-queue read came back after the next operator had opened a form. After Cancel the list shows the next operator\'s own entries only; the earlier operator\'s entry is not on this screen.');
    await signOut(ua);
    // the earlier person's entry is still theirs on the tablet
    await signIn(ua, 'op.gdc');
    check('B8 H3 (T22): the earlier operator\'s entry is still on the tablet for them', (await card(ua, 'SYN-B8-A-ONLY').count()) === 1);
    await card(ua, 'SYN-B8-A-ONLY').getByRole('button', { name: 'Discard' }).click(); await ua.waitForSelector('#dlg[open]', { timeout: 15000 }); await ua.click('#dlgOk'); await settle(ua);

    // ======================================================== B8 M2: a sign-out already seen before a sign-in does not refuse it
    // (a) register: tab A sees B's sign-out through the storage key, then signs in; the broadcast of that same sign-out arrives late
    await signOut(ua); await signIn(ub, 'op.gdc'); await signOut(ub);
    const gSeen = await ub.evaluate(() => localStorage.getItem('qr.device.signout'));
    let lp = 0, relLogin; const holdLogin = new Promise(r => { relLogin = r; });
    await ua.route('**/api/auth/login', async route => { lp++; await holdLogin; return route.continue(); });
    await ua.fill('#user', 'op.mc'); await ua.fill('#pass', PW); await ua.click('#loginForm button[type=submit]');
    for (let i = 0; i < 100 && lp < 1; i++) await ua.waitForTimeout(100);
    await ub.evaluate(g => { const c = new BroadcastChannel('qr.device'); c.postMessage({ signout: g }); c.close(); }, gSeen);
    await ua.waitForTimeout(500); relLogin();
    await ua.waitForSelector('#app:not([hidden]) h2', { timeout: 15000 }).catch(() => { });
    await settle(ua);
    const m2reg = /Synthetic Operator Machining/.test(await who(ua)) && !(await onLogin(ua));
    await ua.unroute('**/api/auth/login');
    // (b) a broadcast of a sign-out it never saw still ends a sign-in on its way (B7 H4 unchanged)
    await signOut(ua);
    let lp2 = 0, relLogin2; const holdLogin2 = new Promise(r => { relLogin2 = r; });
    await ua.route('**/api/auth/login', async route => { lp2++; await holdLogin2; return route.continue(); });
    await ua.fill('#user', 'op.mc'); await ua.fill('#pass', PW); await ua.click('#loginForm button[type=submit]');
    for (let i = 0; i < 100 && lp2 < 1; i++) await ua.waitForTimeout(100);
    await ub.evaluate(() => { const c = new BroadcastChannel('qr.device'); c.postMessage({ signout: 'synthetic.b8.unseen' }); c.close(); });
    await ua.waitForTimeout(500); relLogin2(); await ua.waitForTimeout(1500); await settle(ua);
    const m2unseen = await onLogin(ua);
    await ua.unroute('**/api/auth/login');
    // (c) the dashboard: the same sign-out seen through the storage key before its sign-in began
    const dq = await newPage(u8);
    await dq.goto(BASE + '/dashboard/'); await dq.waitForSelector('#loginForm');
    await signIn(ub, 'op.gdc'); await signOut(ub);
    const gSeen2 = await ub.evaluate(() => localStorage.getItem('qr.device.signout'));
    let dlp = 0, relD; const holdD = new Promise(r => { relD = r; });
    await dq.route('**/api/auth/login', async route => { dlp++; await holdD; return route.continue(); });
    await dq.fill('#user', 'qm.a'); await dq.fill('#pass', PW); await dq.click('#loginForm button[type=submit]');
    for (let i = 0; i < 100 && dlp < 1; i++) await dq.waitForTimeout(100);
    await ub.evaluate(g => { const c = new BroadcastChannel('qr.device'); c.postMessage({ signout: g }); c.close(); }, gSeen2);
    await dq.waitForTimeout(500); relD();
    const dashIn = await dq.waitForSelector('#tabs:not([hidden])', { timeout: 15000 }).then(() => true, () => false);
    check('B8 M2: a late broadcast of a sign-out the tab had already seen (storage key) before its sign-in began does not refuse that sign-in (register and dashboard); an unseen one still does',
      lp === 1 && m2reg && lp2 === 1 && m2unseen && dlp === 1 && dashIn, `register ${m2reg}, unseen ends ${m2unseen}, dashboard ${dashIn}, generation ${gSeen}`);
    await dq.unroute('**/api/auth/login'); await dq.close(); await ub.close();
    }

    {   // B9 cases (Astra's B8 review): their own block scope, on a browser of their own (a fresh tablet queue)
    const who = p => p.locator('#who').innerText().catch(() => '');
    const onLogin = async p => (await p.locator('#login').isVisible()) && (await p.locator('#app').isHidden());
    const shiftB = p => startShift(p, { station: 'GDC-CAST', shift: 'B', date: D2, machines: [M['SYN-G1'], M['SYN-G2']] });
    const rejectOne = (p, remarks) => reject(p, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks });
    const gdcB = async () => list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    const ready = async p => { if (await onStart(p)) await shiftB(p); await settle(p); };
    const reloadTo = async p => { await p.reload(); await p.waitForSelector('#outboxCount', { timeout: 20000 }); await settle(p); };
    const queue = p => p.evaluate(() => new Promise((res, rej) => {
      const o = indexedDB.open('qr-register'); o.onerror = () => rej(o.error);
      o.onsuccess = () => { const db = o.result, g = db.transaction('outbox').objectStore('outbox').getAll(); g.onsuccess = () => { db.close(); res(g.result); }; g.onerror = () => rej(g.error); };
    }));
    const put = (p, rec) => p.evaluate(rec => new Promise((res, rej) => {
      const o = indexedDB.open('qr-register'); o.onerror = () => rej(o.error);
      o.onsuccess = () => { const db = o.result, t = db.transaction('outbox', 'readwrite'); t.objectStore('outbox').put(rec); t.oncomplete = () => { db.close(); res(true); }; t.onerror = () => rej(t.error); };
    }), rec);
    const storedWith = async (r, n = 1) => { let l = []; for (let i = 0; i < 60; i++) { l = rem(await gdcB(), r); if (l.length >= n) break; await new Promise(z => setTimeout(z, 250)); } return l; };
    const opTok = await login('op.gdc');
    // a tablet record shaped as the app writes it, for op.gdc's GDC shift B, from one of op.gdc's stored rejects
    const base = (await gdcB()).find(v => v.submission.kind === 'Rejection' && v.submission.stationCode === 'GDC-CAST');
    const rec = (id, remarks, extra) => Object.assign({ id, owner: new URL(BASE).origin + '|' + base.submission.createdBy, server: new URL(BASE).origin, userId: base.submission.createdBy, visit: null,
      kind: 'Rejection', stationCode: 'GDC-CAST', productionDate: base.submission.productionDate, shiftCode: base.submission.shiftCode, payload: Object.assign({}, cur(base.submission), { remarks }),
      savedAt: new Date().toISOString(), state: 'refused', attempts: 1, uncertain: false, lastError: 'Synthetic refusal.', code: 'invalid_entry' }, extra || {});

    // ======================================================== B9 H1 (trial T23): an older app's correction form left open
    // One tab runs the B8 app (its files from commit 3b72ba3); it saves an entry before the new app opens, then opens the correction of
    // a retired entry. The B9 app opens in another tab of the same browser and corrects the same entry; the old tab then presses Save.
    const b8 = oldBuild('3b72ba3'), oldReg = b8 && b8['register.js'], oldOut = b8 && b8['outbox.js'];
    const u9 = await actor(browser, 'op.gdc (B9 mixed versions)', 'tablet'); actors.push(u9);
    const oa = u9.page;
    let t23 = { ok: false, detail: 'the B8 files (commit 3b72ba3) could not be read from git' };
    let na = null;
    if (oldReg && oldOut && base) {
      await routeBuild(oa, b8);
      await signIn(oa, 'op.gdc'); await ready(oa);
      const oldVersion = await oa.evaluate(() => typeof Outbox.save === 'undefined');
      // (a) an entry saved by the old app while it is the only one open: the server refuses it as out of date; it stays on the tablet
      await rejectOne(oa, 'SYN-B9-OLDAPP');
      let oldRec = null; for (let i = 0; i < 60; i++) { oldRec = (await queue(oa)).find(x => x.payload && x.payload.remarks === 'SYN-B9-OLDAPP'); if (oldRec && oldRec.state === 'refused') break; await oa.waitForTimeout(250); }
      // (b) the old app opens the correction of a retired entry (its number retired on the server by op.gdc)
      const X = crypto.randomUUID();
      await call(opTok, 'POST', `/api/register/submissions/${X}/retire`, {});
      await put(oa, rec(X, 'SYN-B9-MIXED', { retired: true, everUncertain: true, code: 'id_retired', lastError: 'Synthetic: this entry number is retired.' }));
      await reloadTo(oa);
      await card(oa, 'SYN-B9-MIXED').getByRole('button', { name: 'Correct and send again' }).click(); await oa.waitForSelector('#app form h2');
      await oa.locator('input[name=quantity]').fill('9');
      // (c) the B9 app opens in another tab: it sends the old app's entry, then corrects the retired one
      na = await newPage(u9); await signIn(na, 'op.gdc'); await ready(na);
      // B10 (Astra H1): an entry the older version saved is held after the upgrade until the operator checks it and presses Send
      await na.waitForTimeout(1500);
      const heldOld = (await queue(na)).find(x => x.payload && x.payload.remarks === 'SYN-B9-OLDAPP');
      const storedBeforeSend = rem(await gdcB(), 'SYN-B9-OLDAPP').length;
      await card(na, 'SYN-B9-OLDAPP').getByRole('button', { name: 'Send', exact: true }).click(); await na.waitForSelector('#dlg[open]'); await na.click('#dlgOk');
      const oldSent = await storedWith('SYN-B9-OLDAPP');
      await card(na, 'SYN-B9-MIXED').getByRole('button', { name: 'Correct and send again' }).click(); await na.waitForSelector('#app form h2');
      await na.locator('input[name=quantity]').fill('9'); await save(na); await sent(na);
      // (d) the old tab's form presses Save
      await oa.locator('#app form button[type=submit]').click(); await oa.waitForTimeout(1500);
      const oldErr = await oa.locator('#app form .error').innerText().catch(() => '');
      await shot(oa, '49_b9_h1_old_app_form_cannot_save', 'tablet', 'B9 (Astra H1, trial T23): a tab still running the B8 app had a correction form open when the B9 app opened in another tab and saved the correction. The old tab\'s Save stores nothing: the newer app has taken over the tablet\'s queue. The register holds one correction.');
      const mixed = await storedWith('SYN-B9-MIXED');
      await oa.waitForTimeout(1500);
      const mixedAfter = rem(await gdcB(), 'SYN-B9-MIXED');
      const ids = mixedAfter.map(v => v.submission.submissionId);
      t23 = { ok: oldVersion && !!oldRec && oldRec.state === 'refused' && oldRec.code === 'app_out_of_date' && !!heldOld && heldOld.held === 'inherited' && storedBeforeSend === 0 && oldSent.length === 1 && /Not saved/.test(oldErr)
          && mixed.length === 1 && mixedAfter.length === 1 && ids[0] !== X && cur(mixedAfter[0].submission).quantity === 9,
        detail: `old app entry ${oldRec && oldRec.state}/${oldRec && oldRec.code}, after the upgrade held ${heldOld && heldOld.held} (stored ${storedBeforeSend}), after Send stored ${oldSent.length}; old form "${oldErr.slice(0, 60)}"; retired ${X}; stored ${mixedAfter.length} under ${ids.join(',')}; shown "${await who(na)}"` };
      await oa.close();
    }
    check('B9 H1 (T23): a correction form left open in a tab of the older app cannot save once the new app has opened the tablet\'s queue; the old app\'s own entry is refused as out of date, kept, held after the upgrade (B10) and sent once the operator presses Send; one correction stored', t23.ok, t23.detail);
    if (!na) { na = await newPage(u9); await signIn(na, 'op.gdc'); await ready(na); }

    // ======================================================== B9 H2 (trial T24): an old Discard question and a newer offline correction
    const nb = await newPage(u9); await signIn(nb, 'op.gdc'); await ready(nb);
    const sd = crypto.randomUUID();
    await put(na, rec(sd, 'SYN-B9-STALE'));
    await reloadTo(na); await reloadTo(nb);
    await card(na, 'SYN-B9-STALE').getByRole('button', { name: 'Discard' }).click(); await na.waitForSelector('#dlg[open]');
    await u9.ctx.setOffline(true);
    await card(nb, 'SYN-B9-STALE').getByRole('button', { name: 'Correct and send again' }).click(); await nb.waitForSelector('#app form h2');
    await nb.locator('input[name=quantity]').fill('11'); await save(nb);
    const offlineCopy = (await queue(nb)).find(x => x.id === sd);
    await na.click('#dlgOk'); await na.waitForTimeout(800);
    const staleToast = await na.locator('#toast').innerText().catch(() => '');
    const kept = (await queue(na)).find(x => x.id === sd);
    await shot(na, '50_b9_h2_stale_discard_keeps_correction', 'tablet', 'B9 (Astra H2, trial T24): this tab asked "Discard this entry?" for a refused entry; meanwhile another tab corrected it offline (quantity 9 → 11). Confirming the old question discards nothing: the correction stays on the tablet and is sent.');
    await u9.ctx.setOffline(false);
    await nb.evaluate(() => window.dispatchEvent(new Event('online')));
    const staleStored = await storedWith('SYN-B9-STALE');
    // "Send again" of a card whose entry changed meanwhile writes nothing either (the tablet's own function, in the page)
    const requeueStale = await na.evaluate(id => Outbox.requeue(id, '2000-01-01T00:00:00.000Z', 'nobody'), sd);
    check('B9 H2 (T24): a Discard question left open does not remove a correction saved meanwhile in another tab (offline, same number); the correction is sent; a stale "Send again" writes nothing',
      !!offlineCopy && offlineCopy.state !== 'refused' && offlineCopy.payload.quantity === 11 && !!kept && kept.payload.quantity === 11 && /not discarded/i.test(staleToast)
        && staleStored.length === 1 && cur(staleStored[0].submission).quantity === 11 && requeueStale === false,
      `copy ${offlineCopy && offlineCopy.state}/${offlineCopy && offlineCopy.payload.quantity}, after Discard ${kept ? 'kept' : 'gone'}, toast "${staleToast}", stored ${staleStored.length} (${staleStored.map(v => v.submission.submissionId).join(',')})`);
    await reloadTo(nb); await sent(nb);   // the send may have been made by the other tab: this tab's list is drawn again

    // ======================================================== B9 H4 (trial T25): A's save completes after B opened a form
    await reloadTo(na);
    await na.evaluate(() => { const orig = Outbox.save; let rel; const gate = new Promise(r => { rel = r; }); window.__b9save = { rel, held: 0 };
      Outbox.save = function (item) { return orig.call(this, item).then(v => { window.__b9save.held++; return gate.then(() => v); }); }; });
    await fillReject(na, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B9-SAVEHOLD' });
    await na.locator('#app form button[type=submit]').click();
    for (let i = 0; i < 100 && !(await na.evaluate(() => window.__b9save.held)); i++) await na.waitForTimeout(100);
    const saveHeld = await na.evaluate(() => window.__b9save.held);
    await signOut(nb);
    await na.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    await signIn(na, 'op.mc');
    const bForm = (await na.locator('#app .actions button').count()) > 0;
    if (bForm) { await na.locator('#app .actions button').first().click(); await na.waitForSelector('#app form h2'); await na.locator('#app form input[type=number]').first().fill('17'); }
    await na.evaluate(() => window.__b9save.rel()); await na.waitForTimeout(1200);
    const formKept = (await na.locator('#app form h2').count()) === 1, typed = await na.locator('#app form input[type=number]').first().inputValue().catch(() => '');
    const bWho = await who(na), aSaved = (await queue(na)).filter(x => x.payload && x.payload.remarks === 'SYN-B9-SAVEHOLD');
    await shot(na, '51_b9_h4_save_completion_keeps_next_form', 'tablet', 'B9 (Astra H4, trial T25): the previous operator\'s Save finished after the next operator had signed in and typed 17 in a form. The next operator\'s form and value stay; the previous operator\'s entry is saved on the tablet for them.');
    check('B9 H4 (T25): a Save of operator A that completes after B signed in and opened a form leaves B\'s form and typed value; A\'s entry is saved on the tablet for A and sent when A signs in',
      saveHeld === 1 && bForm && formKept && typed === '17' && /Synthetic Operator Machining/.test(bWho) && aSaved.length === 1 && aSaved[0].owner !== undefined,
      `held ${saveHeld}, B form ${bForm}, kept ${formKept}, typed "${typed}", shown "${bWho}", A's entry ${aSaved.map(x => x.id).join(',')}`);
    await na.getByRole('button', { name: 'Cancel' }).click(); await finishCancel(na); await settle(na);
    await signOut(na); await signIn(na, 'op.gdc'); await ready(na); await sent(na);
    const holdStored = await storedWith('SYN-B9-SAVEHOLD');
    check('R96: the committed save clears the original draft after the user changes',
      await na.evaluate(() => !Object.keys(localStorage).some(key => key.startsWith('qr.recovery.') &&
        localStorage.getItem(key)?.includes('SYN-B9-SAVEHOLD'))) && holdStored.length === 1);

    // ======================================================== B9 H3 (trial T26): a second tab punches after the handover screen opened
    await signIn(nb, 'op.gdc'); await ready(nb);
    await closeMyShift(na);
    const closeOn = !(await na.getByRole('button', { name: 'Close my shift' }).isDisabled());
    // R111 watches an empty handover too. Hold the confirmation open so
    // the new entry always reaches the atomic check, even on slow hosts.
    await na.getByRole('button', { name: 'Close my shift' }).click();
    await na.getByRole('button', { name: 'Confirm handover', exact: true }).waitFor();
    await nb.route('**/api/register/submissions', r => r.request().method() === 'POST' ? r.abort() : r.continue());
    await rejectOne(nb, 'SYN-B9-HANDOVER');
    let closePosts = 0; await na.route('**/api/register/shifts/close', r => { closePosts++; return r.continue(); });
    // the entry's sends are held on the whole tablet (this tab also tries to send it when the screen is drawn again)
    await na.route('**/api/register/submissions', r => r.request().method() === 'POST' ? r.abort() : r.continue());
    await na.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    const hoToast = await na.waitForFunction(() => /still on this tablet/.test((document.getElementById('toast') || {}).textContent || ''), null, { timeout: 5000 }).then(() => true, () => false);
    await na.waitForTimeout(1500); await settle(na);
    const hv = await text(na), closeOff = await na.getByRole('button', { name: 'Close my shift' }).isDisabled();
    await shot(na, '52_b9_h3_close_rechecks_the_tablet', 'tablet', 'B9 (Astra H3, trial T26): the handover screen was open with nothing on the tablet; another tab then saved an entry of the shift. Confirming handover counts the tablet again: one entry is still here, so the shift is not handed over.');
    await na.unroute('**/api/register/submissions'); await nb.unroute('**/api/register/submissions'); await reloadTo(nb); await sent(nb);
    const hoStored = await storedWith('SYN-B9-HANDOVER');
    // the other order: a Close in progress marks the shift; a save of that shift in another tab is refused and its values stay
    const uid = base.submission.createdBy;
    // B10 (Astra H2): a Close in progress holds its Web Lock for as long as it runs (a mark whose lock is free is resolved with the server)
    const mark = await na.evaluate(([o, d, s]) => new Promise(res => { navigator.locks.request('qr.register.close.' + o, () => new Promise(rel => { window.__b9closeRel = rel; Outbox.beginClose(o, d, s).then(res, () => res(null)); })); }),
      [new URL(BASE).origin + '|' + uid, base.submission.productionDate, base.submission.shiftCode]);
    await fillReject(nb, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B9-DURINGCLOSE' });
    await nb.locator('#app form button[type=submit]').click(); await nb.waitForTimeout(800);
    const closingMsg = await nb.locator('#app form .error').innerText().catch(() => '');
    const notSaved = !(await queue(nb)).some(x => x.payload && x.payload.remarks === 'SYN-B9-DURINGCLOSE');
    await na.evaluate(([o, t]) => Outbox.endClose(o, t).then(() => window.__b9closeRel()), [new URL(BASE).origin + '|' + uid, mark.token]);
    await nb.locator('#app form button[type=submit]').click(); await nb.waitForSelector('#outboxCount', { timeout: 15000 }); await sent(nb);
    const afterClose = await storedWith('SYN-B9-DURINGCLOSE');
    await na.unroute('**/api/register/shifts/close');
    check('B9 H3 (T26): Close counts the tablet again when pressed: an entry another tab saved after the handover screen opened keeps the shift open (no close sent); while a Close is in progress, a save of that shift in another tab is refused with its values kept',
      closeOn && closePosts === 0 && hoToast && /still on this tablet/.test(hv) && closeOff && hoStored.length === 1 && mark && mark.left === 0 && !!mark.token && /being closed in another tab/.test(closingMsg) && notSaved && afterClose.length === 1 && holdStored.length === 1,
      `close enabled ${closeOn}, close requests ${closePosts}, toast ${hoToast}, note ${/still on this tablet/.test(hv)}, close off ${closeOff}, stored ${hoStored.length}, held-save entry ${holdStored.length}, mark ${JSON.stringify(mark)}, message "${closingMsg.slice(0, 60)}", saved during close ${!notSaved}, then stored ${afterClose.length}`);
    await na.getByRole('button', { name: 'Back' }).click().catch(() => { }); await settle(na);

    // ======================================================== B9 M1: an empty retire answer, and an entry only marked uncertain
    const e1 = crypto.randomUUID(), e2 = crypto.randomUUID();
    await put(na, rec(e1, 'SYN-B9-EMPTYREPLY', { everUncertain: true }));
    await put(na, rec(e2, 'SYN-B9-UNCERTAIN', { uncertain: true }));
    await reloadTo(na);
    let empties = 0;
    await na.route('**/api/register/submissions/**', r => { if (r.request().method() === 'POST' && /\/retire$/.test(new URL(r.request().url()).pathname)) { empties++; return r.fulfill({ status: 200, contentType: 'application/json', body: '{}' }); } return r.continue(); });
    await card(na, 'SYN-B9-EMPTYREPLY').getByRole('button', { name: 'Correct and send again' }).click(); await na.waitForTimeout(1200);
    const emptyToast = await na.locator('#toast').innerText().catch(() => ''), emptyNoForm = (await na.locator('#app form').count()) === 0;
    const e1After = (await queue(na)).find(x => x.id === e1);
    await na.unroute('**/api/register/submissions/**');
    let retires = 0; await na.route('**/api/register/submissions/**', r => { if (r.request().method() === 'POST' && /\/retire$/.test(new URL(r.request().url()).pathname)) retires++; return r.continue(); });
    await card(na, 'SYN-B9-UNCERTAIN').getByRole('button', { name: 'Discard' }).click(); await na.waitForSelector('#dlg[open]'); await na.click('#dlgOk'); await na.waitForTimeout(1200);
    const e2Gone = !(await queue(na)).some(x => x.id === e2);
    await card(na, 'SYN-B9-EMPTYREPLY').getByRole('button', { name: 'Discard' }).click(); await na.waitForSelector('#dlg[open]'); await na.click('#dlgOk'); await na.waitForTimeout(1200);
    await na.unroute('**/api/register/submissions/**');
    check('B9 M1: a retire answer of 200 "{}" settles nothing (no form, no new number, the entry unchanged); an entry marked only uncertain is settled by the server before it is discarded',
      empties >= 1 && emptyNoForm && /could not confirm/.test(emptyToast) && !!e1After && e1After.code === 'invalid_entry' && !e1After.replacementId && !e1After.settled && retires >= 1 && e2Gone,
      `empty answers ${empties}, toast "${emptyToast}", after: code ${e1After && e1After.code}, replacement ${e1After && e1After.replacementId}; retire calls for the uncertain entry ${retires}, discarded ${e2Gone}`);

    // ======================================================== B9 M3: "About this tablet" opened by A, answered after B signed in
    await put(na, rec(crypto.randomUUID(), 'SYN-B9-PANEL'));
    await reloadTo(na);
    await na.evaluate(() => { const orig = Outbox.counts; let rel; const gate = new Promise(r => { rel = r; }); window.__b9panel = { rel, held: 0 };
      Outbox.counts = function (o) { window.__b9panel.held++; return orig.call(this, o).then(v => gate.then(() => v)); }; });
    await na.click('#about');
    for (let i = 0; i < 100 && !(await na.evaluate(() => window.__b9panel.held)); i++) await na.waitForTimeout(100);
    const panelHeld = await na.evaluate(() => window.__b9panel.held);
    await signOut(nb);
    await na.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    await signIn(na, 'op.mc');
    await na.evaluate(() => window.__b9panel.rel()); await na.waitForTimeout(1000);
    const lateDialog = await na.locator('#dlg[open]').count();
    await na.click('#about'); await na.waitForSelector('#dlg[open]');
    const panelText = await na.locator('#dlg').innerText();
    await shot(na, '53_b9_m3_tablet_panel_for_next_operator', 'tablet', 'B9 (Astra M3): the previous operator opened "About this tablet" and its queue read came back after the next operator signed in: nothing was shown then. Opened by the next operator, it counts their entries (0) and other people\'s (1) from one read.');
    await na.click('#dlgOk');
    check('B9 M3: a tablet panel opened by A whose queue read returns after B signed in is not shown; B\'s own panel counts B\'s and other people\'s entries from one read',
      panelHeld === 1 && lateDialog === 0 && /0 yours · 1 of other people/.test(panelText) && /Synthetic Operator Machining/.test(await who(na)), `held ${panelHeld}, late dialog ${lateDialog}, panel "${(panelText.match(/Waiting to be sent[^\n]*\n?[^\n]*/) || [''])[0].replace(/\s+/g, ' ')}"`);

    // ======================================================== B9 M4: a sign-out already seen, delivered again as a storage event
    await signOut(na);
    await signIn(nb, 'op.gdc'); await signOut(nb);
    const gKnown = await na.evaluate(() => localStorage.getItem('qr.device.signout'));
    const heldLogin = async (p, user, deliver) => {
      let n = 0, rel; const hold = new Promise(r => { rel = r; });
      await p.route('**/api/auth/login', async route => { n++; await hold; return route.continue(); });
      await p.fill('#user', user); await p.fill('#pass', PW); await p.click('#loginForm button[type=submit]');
      for (let i = 0; i < 100 && n < 1; i++) await p.waitForTimeout(100);
      await p.evaluate(g => window.dispatchEvent(new StorageEvent('storage', { key: 'qr.device.signout', oldValue: null, newValue: g })), deliver);
      await p.waitForTimeout(400); rel(); await p.waitForTimeout(1500); await settle(p);
      await p.unroute('**/api/auth/login');
      return n;
    };
    const n1 = await heldLogin(na, 'op.mc', gKnown);
    // A login response can precede the authenticated screen on a busy tablet.
    await na.locator('#who').filter({hasText:'Synthetic Operator Machining'}).waitFor({timeout:15000});
    const regIn = /Synthetic Operator Machining/.test(await who(na)) && !(await onLogin(na));
    await signOut(na);
    const n2 = await heldLogin(na, 'op.mc', 'synthetic.b9.unseen');
    const unseenEnds = await onLogin(na);
    const dq = await newPage(u9); await dq.goto(BASE + '/dashboard/'); await dq.waitForSelector('#loginForm');
    await signIn(nb, 'op.gdc'); await signOut(nb);
    const gKnown2 = await dq.evaluate(() => localStorage.getItem('qr.device.signout'));
    let dn = 0, relD; const holdD = new Promise(r => { relD = r; });
    await dq.route('**/api/auth/login', async route => { dn++; await holdD; return route.continue(); });
    await dq.fill('#user', 'qm.a'); await dq.fill('#pass', PW); await dq.click('#loginForm button[type=submit]');
    for (let i = 0; i < 100 && dn < 1; i++) await dq.waitForTimeout(100);
    await dq.evaluate(g => window.dispatchEvent(new StorageEvent('storage', { key: 'qr.device.signout', oldValue: null, newValue: g })), gKnown2);
    await dq.waitForTimeout(400); relD();
    const dashIn = await dq.waitForSelector('#tabs:not([hidden])', { timeout: 15000 }).then(() => true, () => false);
    check('B9 M4: a sign-out the tab already saw, delivered again as a storage event during a held sign-in, does not refuse it (register and dashboard); an unseen one still does',
      n1 === 1 && regIn && n2 === 1 && unseenEnds && dn === 1 && dashIn, `register ${regIn}, unseen ends ${unseenEnds}, dashboard ${dashIn}, generation ${gKnown}`);
    await dq.unroute('**/api/auth/login'); await dq.close(); await nb.close();
    }

    // H4: a QM close while an operator's entry is still on the tablet does not close the shift
    await tp.route('**/api/register/submissions', route => route.request().method() === 'POST'
      ? route.fulfill({ status: 503, contentType: 'application/problem+json', body: JSON.stringify({ status: 503, code: 'database_unavailable', title: 'The database is temporarily unavailable.' }) })
      : route.continue());
    await reject(tp, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B3-RESEND' });
    await tp.waitForTimeout(500);
    await closeMyShift(tp);
    t = await text(tp);
    check('B3 H4: the operator cannot close while an entry is still being resent', /still on this tablet/.test(t) && await tp.getByRole('button', { name: 'Close my shift' }).isDisabled());
    await shot(tp, '23_b3_close_blocked_during_resend', 'tablet', 'B3 trial: the server is not taking entries; one entry is still on the tablet, so the operator cannot close the shift.');
    const q3 = await actor(browser, 'qm.a (B3 trial)', 'desktop'); actors.push(q3); const q3p = q3.page;
    await signIn(q3p, 'qm.a');
    await qmFilter(q3p, 'handover', { shop: GDC, date: D2, shift: 'B' });
    const startQ3 = q3p.getByRole('button', { name: 'Start my shift' }); if (await startQ3.count()) { await startQ3.click(); await settle(q3p); }
    // The handover screen has no approval buttons. Review the existing batch
    // before the blocked punch is released. The final queue gate still applies.
    await qmFilter(q3p, 'review', { shop: GDC, date: D2, shift: 'B' });
    const initialB = await approveQueue(q3p, tok.qm, { shop: GDC, date: D2, shift: 'B' }, batchSeconds * 1000);
    if (!initialB.ok) throw new Error('Existing shift B batch incomplete. ' + queueText(initialB, batchSeconds));
    await qmFilter(q3p, 'handover', { shop: GDC, date: D2, shift: 'B' });
    // R82 (Astra R81 L2): the close is pressed once the card for GDC, day 2, shift B is drawn with its Close button; the check then
    // waits (bounded) for that shift's answer AFTER the close (exceptions open) and the card drawn from it, instead of reading the
    // page once: the chip, the listed exception, the operator still waiting for handover and their row "Not handed over"
    const wantB = { shop: String(GDC), date: D2, shift: 'B' };
    const readyB = await waitHandover(q3p, wantB, s => s.closeBtn, 'b3_h4_before_close');
    if (readyB.ok) await closeHandover(q3p);
    const EX_OPEN = 'Shift ended — exceptions open', NOT_HANDED = 'Handover not confirmed: Synthetic Operator GDC at GDC-CAST';
    const openB = readyB.ok ? await waitHandover(q3p, wantB, (s, api) => api.status === EX_OPEN && s.chip === 'Shop-shift: ' + EX_OPEN
      && s.exceptions.some(x => x.startsWith(NOT_HANDED)) && s.pending.some(x => x.startsWith('Synthetic Operator GDC at GDC-CAST'))
      && s.rows.some(r => r[0] === 'Synthetic Operator GDC' && r[1] === 'GDC-CAST' && r[5] === 'Not handed over')
      && (api.handovers || []).some(isGdcOperator), 'b3_h4_exceptions_open') : readyB;
    check('B3 H4: the QM close leaves the shift with exceptions open: the operator has not handed over', openB.ok, openB.detail);
    await shot(q3p, '24_b3_qm_close_pending_handover', 'desktop', 'B3 trial: the Quality Manager closes while an operator still has an entry on the tablet: the shift stays "exceptions open" with "Handover not confirmed".');
    await tp.unroute('**/api/register/submissions');
    await tp.getByRole('button', { name: /^(Send now|Check now)$/ }).click(); await settle(tp);
    await tp.waitForFunction(() => !document.body.innerText.includes('still on this tablet'), null, { timeout: 30000 });
    await tp.getByRole('button', { name: 'Close my shift' }).click(); await tp.getByRole('button', { name: 'Confirm handover', exact: true }).click(); await tp.waitForSelector('select[name=date]'); await settle(tp);
    check('B3 H4: once the entry is sent, the operator hands over', await onStart(tp));
    await qmFilter(q3p, 'review', { shop: GDC, date: D2, shift: 'B' });
    // Astra R82 ninth review: the final Close is pressed only once the server lists nothing of this shift awaiting approval (a redraw
    // could end approveAll early, leaving 15 bookings awaiting and the shift with exceptions open)
    const queueB = await approveQueue(q3p, tok.qm, { shop: GDC, date: D2, shift: 'B' });
    // Astra R82 tenth review (L1): Close is attempted only once the queue is proven empty; otherwise the check fails without closing
    if (queueB.ok) await qmFilter(q3p, 'handover', { shop: GDC, date: D2, shift: 'B' });
    const readyFinal = queueB.ok ? await waitHandover(q3p, wantB, s => s.closeBtn || s.chip === 'Shop-shift: Closed', 'b3_h4_before_final')
      : { ok: false, detail: 'Close not attempted' };
    if (readyFinal.ok && readyFinal.s.closeBtn) await closeHandover(q3p);
    const finalB = readyFinal.ok ? await waitHandover(q3p, wantB, (s, api) =>
      api.status === 'Closed' && s.closedChip && !s.closeBtn && !s.pending.length && !(api.handovers || []).length
      && !s.exceptions.some(x => x.includes('Handover not confirmed'))
      && (api.attendance || []).some(a => isGdcOperator(a) && a.handoverAt), 'b3_h4_close_card') : readyFinal;
    check('B3 H4: after the handover the QM closes the shift', finalB.ok, (queueB.ok ? '' : queueText(queueB)) + (finalB.detail || ''));
    bl = await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' });
    check('B3 H4: the resent entry is stored once', rem(bl, 'SYN-B3-RESEND').length === 1);

    // M5 + service worker: an operator reloads the installed app with no network and carries on; the handover runs with the service worker on
    const t2 = await actor(browser, 'op.mc (B3 service-worker tablet)', 'tablet', { sw: true }); actors.push(t2); const sp = t2.page;
    await sp.goto(BASE + '/register/'); await sp.waitForSelector('#loginForm');
    await sp.evaluate(() => navigator.serviceWorker.ready.then(() => true)).catch(() => false);
    await sp.reload(); await sp.waitForSelector('#loginForm');
    const swControls = await sp.evaluate(() => !!navigator.serviceWorker.controller);
    await signIn(sp, 'op.mc');
    await startShift(sp, { station: 'MC-LINE', shift: 'B', date: D2, machines: [M['SYN-M1']] });
    await t2.ctx.setOffline(true); await sp.waitForTimeout(200);
    await sp.reload().catch(() => { });
    await sp.waitForSelector('#outboxCount', { timeout: 15000 }).catch(() => { });
    t = await text(sp).catch(() => '');
    check('B3 M5: reloaded with no network, the operator carries on from the shift kept on the tablet (service worker on)', swControls && /Offline: working from the shift kept on this tablet/.test(t) && /MC-LINE|Machining/.test(t));
    await shot(sp, '25_b3_offline_reload', 'tablet', 'B3 trial: the app was reloaded with no network. The operator carries on from the shift kept on this tablet (at most 16 hours); entries are saved here.');
    await production(sp, { machine: M['SYN-M1'], produced: 12, model: 'SYN-MODEL-A', noRejects: true });
    await sp.waitForSelector('.chip.saved', { timeout: 10000 });
    check('B3 M5: an entry saved after the offline reload is "Saved on this tablet"', /Saved on this tablet/.test(await text(sp)));
    await t2.ctx.setOffline(false);
    await sp.evaluate(() => window.dispatchEvent(new Event('online')));
    await sent(sp);
    let cl = await list(tok.qm, { shopId: CNC, from: D2, to: D2, shift: 'B' });
    check('B3 M5: back online, the entry reaches the server once', cl.filter(v => v.submission.kind === 'Production' && cur(v.submission).produced === 12).length === 1);
    await closeMyShift(sp);
    await sp.getByRole('button', { name: 'Close my shift' }).click(); await sp.getByRole('button', { name: 'Confirm handover', exact: true }).click(); await sp.waitForSelector('select[name=date]'); await settle(sp);
    const hv = (await call(tok.qm, 'GET', `/api/register/shifts/handover?shopId=${CNC}&productionDate=${D2}&shiftCode=B`)).body;
    check('B3 service worker: the operator\'s handover is recorded with the service worker controlling the page', await onStart(sp) && !(hv.exceptions || []).some(x => /Handover not confirmed: Synthetic Operator Machining/.test(x)), (hv.exceptions || []).join(' | '));

    // ======================================================== B3: the plant's DPR sheets beside the register (synthetic)
    // Day 1's other shifts did not run: the plant QM says so, and day 1 becomes a complete day (every expected shift final).
    for (const shop of [GDC, CNC]) for (const sh of ['B', 'C']) {
      const r = await call(tok.pqm, 'POST', '/api/register/shifts/not-worked', { shopId: shop, productionDate: D1, shiftCode: sh, note: 'Synthetic walkthrough: one shift on day 1.' });
      if (r.status !== 200) check(`B3 sheets: shift ${sh} of day 1 confirmed as not worked`, false, JSON.stringify(r.body).slice(0, 200));
    }
    const month = D1.slice(0, 7);
    const sx = await actor(browser, 'pqm (B3 sheets)', 'desktop'); actors.push(sx); const kp = sx.page;
    await signIn(kp, 'pqm');
    await kp.locator('nav.tabs button', { hasText: 'Sheets' }).click(); await settle(kp);
    const mi = kp.getByLabel('Month', { exact: true }); if ((await mi.inputValue()) !== month) { await mi.fill(month); await mi.dispatchEvent('change'); await settle(kp); }
    const [dl] = await Promise.all([kp.waitForEvent('download', {timeout: 90000}), kp.getByRole('button', { name: 'Download the register month as a DPR workbook' }).click()]);
    const exportFile = path.join(OUT, `Register_DPR_${month}_SYNTHETIC.xlsx`); await dl.saveAs(exportFile); await settle(kp);
    t = await text(kp);
    check('B3 sheets: the plant QM downloads the register month as a DPR workbook; only day 1 (every shift final) is filled', dl.suggestedFilename() === `Register_DPR_${month}_SYNTHETIC.xlsx` && /downloaded: 1 complete day \(/.test(t), t.match(/Register_DPR[^\n]*/) ? t.match(/Register_DPR[^\n]*/)[0] : '');
    fs.writeFileSync(path.join(OUT, 'register_export_expected.json'), JSON.stringify({ days: { [D1]: { gdc_production: 100, cr: 3, mshop_production: 80, mr: 1, cram: 2, warm_up: 2, machine_setting: 0 } } }, null, 1));
    // the plant's sheet is the same as the register: reconciled, every figure agrees, and the run is kept
    await kp.setInputFiles('input[type=file]', exportFile);
    await kp.getByRole('button', { name: 'Reconcile with the register' }).click();
    await kp.getByText(/The register and the sheets agree on all \d+ figures compared/).first().waitFor({ timeout: process.env.QR_SLOW_BATCH === '1' ? 150000 : 60000 }); await settle(kp);
    t = await text(kp);
    check('B3 sheets: the same workbook reconciles: every figure agrees, day 1 compared', /The register and the sheets agree on all \d+ figures compared/.test(t) && /Every figure compared agrees/.test(t), t.slice(0, 600).replace(/\s+/g, ' '));
    check('B4 H2: the month is not over, so the result says "Interim result: monthly reconciliation incomplete" and lists every date', /Interim result: monthly reconciliation incomplete/.test(t) && /Every date of the month:/.test(t) && !/Monthly reconciliation complete/.test(t));
    await shot(kp, '26_b3_sheets_agree', 'desktop', 'B3 sheets (plant QM): the register month downloaded as a DPR workbook, and the same workbook reconciled: every figure agrees; the run is kept.');
    await axe(kp, 'sheets: reconcile');
    // the plant's sheet records 101 cast on day 1: the day, the figure and both values are shown
    const trow = 41 + Number(D1.slice(8, 10)) - 1;
    const sheetFile = path.join(OUT, `Plant_DPR_${month}_SYNTHETIC_one_figure_changed.xlsx`);
    fs.writeFileSync(sheetFile, patchXlsx(fs.readFileSync(exportFile), 'Rej. Trends', { ['B' + trow]: 101 }));
    await kp.setInputFiles('input[type=file]', sheetFile);
    await kp.getByRole('button', { name: 'Reconcile with the register' }).click();
    await kp.waitForFunction(() => /do not agree/.test(document.getElementById('app').innerText), null, { timeout: process.env.QR_SLOW_BATCH === '1' ? 150000 : 60000 }); await settle(kp);
    t = await text(kp);
    const row = await kp.locator('table tbody tr', { hasText: 'Differs' }).first().innerText().catch(() => '');
    check('B3 sheets: a sheet with 101 cast on day 1 is found: day 1, GDC production, register 100, sheet 101', /1 of \d+ figures do not agree|\d+ of \d+ figures do not agree/.test(t) && /100\s+101\s+Differs/.test(row), row.replace(/\s+/g, ' '));
    await shot(kp, '27_b3_sheets_differs', 'desktop', 'B3 sheets: the plant\'s sheet has one figure written differently (101 cast instead of 100): the day, the figure and both values are listed.');
    await shot(kp, '27_b3_sheets_differs', 'tablet', 'B3 sheets on a tablet (portrait).');
    const runsNow = (await call(tok.pqm, 'GET', `/api/register/reconciliations?month=${month}`)).body;
    check('B3 sheets: both runs are kept (newest first), with file name and fingerprint', Array.isArray(runsNow) && runsNow.length >= 2 && /one_figure_changed/.test(runsNow[0].fileName) && runsNow[0].fileSha256.length === 64 && runsNow[0].differs >= 1);
    // a Quality Manager (not plant) reconciles but does not export; management exports but does not reconcile
    const qmOnly = (await call(tok.qm, 'GET', `/api/register/export/dpr?month=${month}`));
    check('B3 sheets: the shop Quality Manager cannot download the export (plant QM and Management only)', qmOnly.status === 403);
    await kp.getByRole('button', { name: 'This tablet' }).click(); await kp.waitForSelector('#dlg[open] table'); await settle(kp);
    t = await kp.locator('#dlg').innerText();
    check('B3 trial kit: "About this tablet" shows the version, storage, entries waiting and offline readiness', /App version/.test(t) && /Storage kept by the browser/.test(t) && /Waiting to be sent/.test(t) && /Opens without the network/.test(t));
    await shot(kp, '28_b3_about_this_tablet', 'desktop', 'B3 trial kit: "About this tablet" — app version, network, whether the browser keeps the saved entries, entries waiting, and whether the app opens without the network.');
    await axe(kp, 'about this tablet');
    await kp.click('#dlgOk');

    // ======================================================== B4: reopened runs, long file names, a sign-out during a download (synthetic)
    await kp.locator('table tbody tr').filter({ hasText: 'one_figure_changed' }).first().getByRole('button', { name: /Open/ }).click().catch(() => { });
    await kp.waitForFunction(() => /Interim result/.test(document.getElementById('app').innerText) && /Every date of the month/.test(document.getElementById('app').innerText), null, { timeout: 15000 }).catch(() => { });
    t = await text(kp);
    check('B4: a reopened run shows the same summary as a new one (status, coverage, figures that do not agree)', /Interim result/.test(t) && /Every date of the month/.test(t) && /Differs/.test(t));
    const longName = path.join(OUT, 'Plant_DPR_' + month + '_SYNTHETIC_' + 'a_very_long_workbook_name_from_a_shared_folder_'.repeat(3) + 'final.xlsx');
    fs.copyFileSync(sheetFile, longName);
    await kp.setViewportSize(VIEW.phone);
    await kp.setInputFiles('input[type=file]', longName);
    await kp.getByRole('button', { name: 'Reconcile with the register' }).click();
    // wait for THIS run's result (its name heads the result), not the text of the run opened before it
    await kp.waitForFunction(() => { const t = document.getElementById('app').innerText; return /do not agree/.test(t) && /a_very_long_workbook_name[^\n]*final\.xlsx · \d{4}-\d{2}/.test(t) && !/Reading Plant_DPR/.test(t); }, null, { timeout: 60000 }); await settle(kp);
    check('B5: the "nullnull" text under the download note is gone (absent notes are not written as text)', !/nullnull|\bnull\b/.test(await text(kp)));
    await shot(kp, '30_b4_sheets_long_name', 'phone', 'B4 (Astra M7): the Sheets tab on a phone with a 170-character workbook name: the name wraps and the table scrolls inside its card; the page does not scroll sideways.');
    await kp.setViewportSize(VIEW.desktop);
    fs.unlinkSync(longName);
    // H7: the plant QM starts a download and signs out before it arrives; the next person sees nothing of it and no file is saved
    let downloads = 0; kp.on('download', () => { downloads++; });
    let releaseExport; const exportHeld = new Promise(r => { releaseExport = r; });
    await kp.route('**/api/register/export/dpr**', async route => { await exportHeld; try { await route.continue(); } catch { } });
    await kp.getByRole('button', { name: 'Download the register month as a DPR workbook' }).click();
    await kp.waitForTimeout(300);
    await signOut(kp); await signIn(kp, 'mgmt');
    releaseExport(); await kp.waitForTimeout(1500); await settle(kp);
    t = await text(kp);
    check('B4 H7: a download started before sign-out is cancelled: no file is saved and the next person sees no message of it', downloads === 0 && !/downloaded/.test(t) && /Synthetic Management/.test(await kp.locator('#who').innerText()), `downloads ${downloads}`);
    await kp.unroute('**/api/register/export/dpr**');
    // M6: a queue that cannot be read is never shown as "nothing waiting"
    // (B9: the panel reads both counts through Outbox.counts; every queue read fails here)
    await kp.evaluate(() => { Outbox.forOwner = Outbox.counts = Outbox.othersCount = () => Promise.reject(new Error('synthetic: the queue cannot be read')); });
    await kp.getByRole('button', { name: 'This tablet' }).click(); await kp.waitForSelector('#dlg[open] table'); await settle(kp);
    t = await kp.locator('#dlg').innerText();
    check('B4 M6: when the waiting entries cannot be read, "This tablet" says so and does not show 0 waiting', /Could not check waiting entries/.test(t) && !/0 yours/.test(t));
    await kp.click('#dlgOk');
    await kp.reload(); await kp.waitForSelector('#app:not([hidden]) h2'); await settle(kp);

    // ======================================================== B4: the register inside the Quality web dashboard (one sign-in)
    const dq = await actor(browser, 'qm.a (B4 dashboard)', 'desktop'); actors.push(dq); const dp = dq.page;
    const dashSignIn = async () => { await dp.waitForSelector('#loginForm'); await dp.fill('#user', 'qm.a'); await dp.fill('#pass', PW); await dp.click('#loginForm button[type=submit]'); await dp.waitForSelector('#tabs:not([hidden])'); await settle(dp); };
    await dp.goto(BASE + '/dashboard/'); await dashSignIn();
    await dp.waitForSelector('#regGroup:not([hidden])', { timeout: 15000 }).catch(() => { });
    const regTabs = await dp.locator('#tabs a[data-reg]:not([hidden])').evaluateAll(xs => xs.map(x => x.dataset.reg));
    // R82 (Sonnet check M3): Booking points too, as the register offers it to a Quality Manager
    check('B4 dashboard: a supervisor (register Quality Manager) sees the "Shop-floor register" tabs To review, Handover & close, Morning, Period and Booking points, and not Sheets', regTabs.join(',') === 'review,handover,morning,period,rejsheets', regTabs.join(','));
    await shot(dp, '31_b4_dashboard_register_tabs', 'desktop', 'B4: the Quality web dashboard with the "Shop-floor register" tab group; only the screens of the person\'s register role are offered.');
    await axe(dp, 'dashboard with the register tabs');
    await dp.locator('#tabs a[data-reg=morning]').click();
    await dp.waitForSelector('#app:not([hidden]) h2', { timeout: 20000 }); await settle(dp);
    const regNav = await dp.locator('#app nav.tabs button').allInnerTexts();
    check('B4 dashboard: the register opens signed in on the chosen screen (Morning), with "Back to dashboard"', dp.url().includes('/register/#view=morning') && await dp.locator('#login').isHidden() && await dp.locator('#toDash').isVisible() && /Synthetic QM A/.test(await dp.locator('#who').innerText()) && /Morning/.test(await dp.locator('#app nav.tabs button[aria-current=page]').innerText()));
    check('B4 H5: the shop Quality Manager has no Sheets tab in the register', regNav.length > 0 && !regNav.some(x => /Sheets/.test(x)), regNav.join(', '));
    await shot(dp, '32_b4_register_from_dashboard', 'desktop', 'B4: the register opened from the dashboard tab, already signed in, with "Back to dashboard" in the header.');
    await shot(dp, '32_b4_register_from_dashboard', 'phone', 'B4: the same on a phone.');
    await dp.locator('#toDash').click(); await dp.waitForSelector('#tabs:not([hidden])'); await settle(dp);
    check('B4 dashboard: "Back to dashboard" returns signed in', await dp.locator('#login').isHidden() && dp.url().includes('/dashboard/'));
    await dp.locator('#logout').click(); await dp.waitForSelector('#loginForm'); await settle(dp);
    await dp.goto(BASE + '/register/#view=review'); await dp.waitForSelector('#loginForm'); await settle(dp);
    check('B4 dashboard: signing out of the dashboard signs out of the register too', await dp.locator('#login').isVisible() && await dp.locator('#app').isHidden());
    await signIn(dp, 'qm.a');
    check('B4 dashboard: signing in to the register opens the screen named in the address (#view=review)', /To review/.test(await dp.locator('#app nav.tabs button[aria-current=page]').innerText()));
    await dp.locator('#toDash').click(); await dp.waitForSelector('#tabs:not([hidden])'); await settle(dp);
    check('B4 dashboard: a supervisor\'s sign-in at the register is also the dashboard\'s', await dp.locator('#login').isHidden());
    await dp.locator('#tabs a[data-reg=handover]').click(); await dp.waitForSelector('#app:not([hidden]) h2', { timeout: 20000 }); await settle(dp);
    await signOut(dp);
    await dp.goto(BASE + '/dashboard/'); await dp.waitForSelector('#loginForm'); await settle(dp);
    check('B4 dashboard: signing out of the register signs out of the dashboard too', await dp.locator('#login').isVisible() && await dp.locator('#tabs').isHidden());

    // ======================================================== B5 (Astra H2): a sign-out reaches every tab of the browser
    // (1) the register opened in a new tab from the dashboard (the new tab copies the session); signing out of the dashboard signs it out
    await dp.goto(BASE + '/dashboard/'); await dashSignIn();
    const [rp] = await Promise.all([dq.ctx.waitForEvent('page'), dp.evaluate(() => { window.open('../register/#view=morning', '_blank'); })]);
    await rp.waitForSelector('#app:not([hidden]) h2', { timeout: 20000 }); await settle(rp);
    const rpSigned = /Synthetic QM A/.test(await rp.locator('#who').innerText());
    await dp.locator('#logout').click(); await dp.waitForSelector('#loginForm'); await settle(dp);
    await rp.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    const rpGone = await rp.evaluate(() => ({ app: document.getElementById('app').hidden && document.getElementById('app').children.length === 0, keys: ['qr.register.session', 'qr.dashboard.session'].filter(k => sessionStorage.getItem(k)).length, msg: document.getElementById('loginError').textContent }));
    check('B5 H2: a register tab opened from the dashboard is signed out when the dashboard signs out; nothing of the session stays on screen or in the tab',
      rpSigned && rpGone.app && rpGone.keys === 0 && /signed out on this device/.test(rpGone.msg), JSON.stringify(rpGone));
    await shot(rp, '34_b5_h2_other_tab_signed_out', 'desktop', 'B5 (Astra H2): the supervisor signed out of the dashboard; the register tab opened from it is signed out too and says so.');
    // (2) a second dashboard tab; signing out of the register in the first tab signs the second out
    await dp.goto(BASE + '/dashboard/'); await dashSignIn();
    const [d2p] = await Promise.all([dq.ctx.waitForEvent('page'), dp.evaluate(() => { window.open('./', '_blank'); })]);
    await d2p.waitForSelector('#tabs:not([hidden])', { timeout: 20000 }); await settle(d2p);
    await dp.locator('#tabs a[data-reg=handover]').click(); await dp.waitForSelector('#app:not([hidden]) h2', { timeout: 20000 }); await settle(dp);
    await signOut(dp);
    await d2p.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    const d2Gone = await d2p.evaluate(() => ({ tabs: document.getElementById('tabs').hidden, login: !document.getElementById('login').hidden, msg: document.getElementById('loginError').textContent, keys: ['qr.register.session', 'qr.dashboard.session'].filter(k => sessionStorage.getItem(k)).length }));
    check('B5 H2: a second dashboard tab is signed out when the register is signed out in the first tab', d2Gone.tabs && d2Gone.login && d2Gone.keys === 0 && /signed out on this device/.test(d2Gone.msg), JSON.stringify(d2Gone));
    // (3) back to the page after the sign-out (back-forward cache): no screen of the earlier session is shown
    await dp.goBack().catch(() => { }); await settle(dp);
    check('B5 H2: going back after the sign-out shows no screen of the earlier session', !(await dp.locator('#app:not([hidden]) h2').count()) && !(await dp.locator('#tabs:not([hidden])').count()));
    await rp.close(); await d2p.close();

    // B5 (Astra M5): the dashboard with the register tabs fits an Android tablet in portrait and landscape
    await dp.goto(BASE + '/dashboard/'); await dp.waitForSelector('#loginForm'); await dashSignIn();
    await dp.waitForSelector('#regGroup:not([hidden])', { timeout: 15000 }).catch(() => { });
    for (const v of ['tablet', 'landscape']) {
      await dp.setViewportSize(VIEW[v]); await dp.waitForTimeout(300);
      const over = await dp.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      check(`B5 M5: the dashboard with the register tabs has no sideways scroll at ${VIEW_NAME[v]}`, over <= 0, `${over}px too wide`);
    }
    await shot(dp, '35_b5_dashboard_tabs_tablet', 'tablet', 'B5 (Astra M5): the dashboard with the shop-floor register tabs on an Android tablet (portrait); the tab strip scrolls inside itself, the page does not.');
    await dp.setViewportSize(VIEW.desktop);
    await dp.locator('#logout').click(); await dp.waitForSelector('#loginForm'); await settle(dp);

    // B5 (Astra H3): the two service workers. The register's saved files survive the dashboard's worker installing; the register
    // then reopens with no network.
    const sw2 = await actor(browser, 'B5 both service workers', 'tablet', { sw: true }); actors.push(sw2); const wp = sw2.page;
    await wp.goto(BASE + '/register/'); await wp.waitForSelector('#loginForm');
    await wp.evaluate(() => navigator.serviceWorker.ready.then(() => true)).catch(() => false);
    for (let i = 0; i < 50 && !(await wp.evaluate(() => caches.keys().then(k => k.some(x => x.startsWith('qr-register-'))))); i++) await wp.waitForTimeout(100);
    await wp.goto(BASE + '/dashboard/'); await wp.waitForSelector('#loginForm');
    const dashActive = await wp.evaluate(async () => { for (let i = 0; i < 100; i++) { const r = await navigator.serviceWorker.getRegistration('./'); if (r && r.active && r.active.state === 'activated') return true; await new Promise(x => setTimeout(x, 100)); } return false; });
    await wp.waitForTimeout(500);
    const cacheNames = await wp.evaluate(() => caches.keys());
    await sw2.ctx.setOffline(true);
    await wp.goto(BASE + '/register/').catch(() => { });
    const regOffline = await wp.locator('#loginForm').isVisible().catch(() => false);
    await sw2.ctx.setOffline(false);
    check('B5 H3: with the dashboard\'s worker installed after the register\'s, the register\'s saved files are kept and it opens with no network',
      dashActive && cacheNames.some(k => k.startsWith('qr-register-')) && cacheNames.some(k => k.startsWith('qr-dashboard-')) && regOffline, cacheNames.join(', '));

    // B5 (Astra H6): the administrator checks and publishes the register month through the dashboard's own buttons. The unchanged
    // month is published; a month amended between the check and the publish is refused.
    const ad = await actor(browser, 'admin (B5 publish)', 'desktop'); actors.push(ad); const ap = ad.page;
    await ap.goto(BASE + '/dashboard/'); await ap.waitForSelector('#loginForm');
    await ap.fill('#user', 'admin'); await ap.fill('#pass', 'Synthetic-Admin-2026!'); await ap.click('#loginForm button[type=submit]');
    await ap.waitForSelector('#anaCard:not([hidden])', { timeout: 20000 }); await settle(ap);
    const regCheck = async () => {
      await ap.fill('#regMonth', month); await ap.locator('#regMonth').dispatchEvent('change');
      await ap.click('#regCheck');
      await ap.waitForFunction(() => !document.getElementById('regApply').disabled || document.querySelector('#regResult .error'), null, { timeout: process.env.QR_SLOW_BATCH === '1' ? 120000 : 30000 });
      if (await ap.locator('#regPeriodBox').isVisible()) await ap.check('#regPeriodOk');
    };
    const regPublish = async () => {
      const n = await ap.locator('#regResult p').count();
      await ap.click('#regApply');
      await ap.waitForFunction(k => document.querySelectorAll('#regResult p').length > k, n, { timeout: process.env.QR_SLOW_BATCH === '1' ? 120000 : 30000 });
      return (await ap.locator('#regResult p').last().innerText());
    };
    await regCheck();
    const pub1 = await regPublish();
    check('B5 H6: the unchanged register month, checked and published through the dashboard\'s buttons, is published', /Published register \d{4}-\d{2}: revision/.test(pub1), pub1);
    await shot(ap, '36_b5_h6_register_month_published', 'desktop', 'B5 (Astra H6): the administrator checked and published the register month from the dashboard; the publish carries the checked bundle\'s fingerprint.');
    await regCheck();
    // between the check and the publish, an approved warm-up count of day 1 is amended (Quality Manager) and approved (plant QM)
    const d1a = await list(tok.qm, { shopId: GDC, from: D1, to: D1, shift: 'A' });
    const wu = d1a.find(v => v.submission.kind === 'Rejection' && cur(v.submission).category === 'WarmUp' && v.submission.status === 'Approved' && !v.submission.amendsSubmissionId);
    const amendId = crypto.randomUUID();
    const am5 = wu && await call(tok.qm, 'POST', '/api/register/submissions', { submissionId: amendId, kind: wu.submission.kind, stationCode: wu.submission.stationCode, productionDate: wu.submission.productionDate, shiftCode: wu.submission.shiftCode,
      payload: Object.assign({}, cur(wu.submission), { quantity: cur(wu.submission).quantity + 1 }), amendsSubmissionId: wu.submission.submissionId, isReversal: false, reason: 'Synthetic B5: warm-up count corrected' });
    const ap5 = am5 && am5.status < 300 && await call(tok.pqm, 'POST', `/api/register/submissions/${amendId}/decision`, { version: 1, decision: 'Approve', note: null });
    const pub2 = await regPublish();
    check('B5 H6: a month amended between the check and the publish is refused ("changed since it was checked")', !!(ap5 && ap5.status < 300) && /changed since it was checked/.test(pub2) && !/Published register/.test(pub2), `${am5 && am5.status}/${ap5 && ap5.status}: ${pub2}`);
    await shot(ap, '37_b5_h6_amended_month_refused', 'desktop', 'B5 (Astra H6): the register month was amended after it was checked; the publish is refused and the administrator checks again.');

    {   // B10 cases (Astra's B9 review): their own block scope, on a browser context of their own (a fresh tablet queue), GDC shift C of day 2
    const shiftC = p => startShift(p, { station: 'GDC-CAST', shift: 'C', date: D2, machines: [M['SYN-G1'], M['SYN-G2']] });
    const ready = async p => { if (await onStart(p)) await shiftC(p); await settle(p); };
    const reloadTo = async p => {
      await p.reload();
      try { await p.waitForSelector('#outboxCount', { timeout: 20000 }); }
      catch (e) { const s = await p.evaluate(() => ({ incomplete: document.body.getAttribute('data-incomplete'), h2: [...document.querySelectorAll('h2')].filter(h => h.offsetParent).map(h => h.textContent).join(' | '), toast: (document.getElementById('toast') || {}).textContent || '' })).catch(x => ({ error: String(x) })); throw new Error(`reload did not reach an operator screen: ${JSON.stringify(s)}; ${e.message}`); }
      await settle(p);
    };
    // reloads onto the start screen or the shift screen, then makes sure the shift is started (shift C)
    const reloadOn = async p => { await p.reload(); await p.waitForSelector('#app:not([hidden]) h2', { timeout: 20000 }); await settle(p); await ready(p); };
    const gdcC = async () => list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'C' });
    const queue = p => p.evaluate(() => new Promise((res, rej) => {
      const o = indexedDB.open('qr-register'); o.onerror = () => rej(o.error);
      o.onsuccess = () => { const db = o.result, g = db.transaction('outbox').objectStore('outbox').getAll(); g.onsuccess = () => { db.close(); res(g.result); }; g.onerror = () => rej(g.error); };
    }));
    const put = (p, rec) => p.evaluate(rec => new Promise((res, rej) => {
      const o = indexedDB.open('qr-register'); o.onerror = () => rej(o.error);
      o.onsuccess = () => { const db = o.result, t = db.transaction('outbox', 'readwrite'); t.objectStore('outbox').put(rec); t.oncomplete = () => { db.close(); res(true); }; t.onerror = () => rej(t.error); };
    }), rec);
    const storedWith = async (r, n = 1) => { let l = []; for (let i = 0; i < 60; i++) { l = rem(await gdcC(), r); if (l.length >= n) break; await new Promise(z => setTimeout(z, 250)); } return l; };
    const opTok = await login('op.gdc');
    const base = (await list(tok.qm, { shopId: GDC, from: D2, to: D2, shift: 'B' })).find(v => v.submission.kind === 'Rejection' && v.submission.stationCode === 'GDC-CAST' && v.submission.createdBy);
    const uid = base.submission.createdBy, own = new URL(BASE).origin + '|' + uid;
    const rec = (id, remarks, extra, payload) => Object.assign({ id, owner: own, server: new URL(BASE).origin, userId: uid, visit: null,
      kind: 'Rejection', stationCode: 'GDC-CAST', productionDate: D2, shiftCode: 'C', payload: Object.assign({}, cur(base.submission), { machineId: M['SYN-G1'], remarks }, payload || {}),
      savedAt: new Date().toISOString(), state: 'refused', attempts: 1, uncertain: false, lastError: 'Synthetic refusal.', code: 'invalid_entry' }, extra || {});
    const b8 = oldBuild('3b72ba3'), oldReg = b8 && b8['register.js'], oldOut = b8 && b8['outbox.js'];
    const u10 = await actor(browser, 'op.gdc (B10)', 'tablet'); actors.push(u10);

    // ======================================================== B10 H1 (trial T27): two corrections of one entry, both saved before the upgrade
    // A tab runs the B8 app (commit 3b72ba3, tablet database version 2). Two copies of one reject are on its queue, as B7 and B8 screens
    // saved them (two numbers, quantity 9 and 11), not sent. The tab closes; the B10 app opens on the same tablet.
    const oa = u10.page;
    let t27 = { ok: false, detail: 'the B8 files (commit 3b72ba3) could not be read from git' };
    let na;
    const L9 = crypto.randomUUID(), L11 = crypto.randomUUID();
    if (oldReg && oldOut && base) {
      await routeBuild(oa, b8);
      await signIn(oa, 'op.gdc'); await ready(oa);
      const dbv = await oa.evaluate(() => new Promise(res => { const o = indexedDB.open('qr-register'); o.onsuccess = () => { const v = o.result.version; o.result.close(); res(v); }; o.onerror = () => res(null); }));
      await u10.ctx.setOffline(true);
      const t0 = new Date().toISOString();
      await put(oa, rec(L9, 'SYN-B10-LEGACY-9', { state: 'saved', attempts: 0, lastError: null, code: null, savedAt: t0 }, { quantity: 9 }));
      await put(oa, rec(L11, 'SYN-B10-LEGACY-11', { state: 'saved', attempts: 0, lastError: null, code: null, savedAt: t0 }, { quantity: 11 }));
      await oa.close();
      await u10.ctx.setOffline(false);
      na = await newPage(u10); await signIn(na, 'op.gdc'); await ready(na);
      await na.waitForTimeout(3000); await reloadTo(na);
      const q = await queue(na), h9 = q.find(x => x.id === L9), h11 = q.find(x => x.id === L11);
      const storedBefore = rem(await gdcC(), 'SYN-B10-LEGACY-9').length + rem(await gdcC(), 'SYN-B10-LEGACY-11').length;
      const page27 = await text(na);
      await shot(na, '54_b10_h1_inherited_entries_held', 'tablet', 'B10 (Astra H1, trial T27): two copies of one reject (quantity 9 and 11, two entry numbers) were saved by the older version before the upgrade. The new version sends neither on its own: each is marked "Check before sending", with a note that the other has the same action, machine, day and shift.');
      await card(na, 'SYN-B10-LEGACY-9').getByRole('button', { name: 'Discard' }).click(); await na.waitForSelector('#dlg[open]'); await na.click('#dlgOk'); await na.waitForTimeout(800);
      await card(na, 'SYN-B10-LEGACY-11').getByRole('button', { name: 'Send', exact: true }).click(); await na.waitForSelector('#dlg[open]'); await na.click('#dlgOk');
      const s11 = await storedWith('SYN-B10-LEGACY-11'); await na.waitForTimeout(1500);
      const s9 = rem(await gdcC(), 'SYN-B10-LEGACY-9'), s11b = rem(await gdcC(), 'SYN-B10-LEGACY-11');
      t27 = { ok: dbv === 2 && !!h9 && !!h11 && h9.held === 'inherited' && h11.held === 'inherited' && storedBefore === 0 && /Check before sending/.test(page27) && /same action, machine, day and shift/.test(page27)
          && s9.length === 0 && s11.length === 1 && s11b.length === 1 && s11b[0].submission.submissionId === L11 && cur(s11b[0].submission).quantity === 11 && !(await queue(na)).some(x => x.id === L9 || x.id === L11),
        detail: `old database version ${dbv}; tablet ${L9} (9) held ${h9 && h9.held}, ${L11} (11) held ${h11 && h11.held}; stored before a person acted ${storedBefore}; after Discard of ${L9} and Send of ${L11}: server rows ${s11b.map(v => v.submission.submissionId + ' qty ' + cur(v.submission).quantity).join(',')}, rows of ${L9} ${s9.length}` };
    }
    check('B10 H1 (T27): two corrections of one entry saved by the older version before the upgrade are both held (neither sent on its own) with a same-details warning; the operator discards one and sends the other: exactly one stored, under its own number', t27.ok, t27.detail);
    if (!na) { na = await newPage(u10); await signIn(na, 'op.gdc'); await ready(na); }
    const nb = await newPage(u10); await signIn(nb, 'op.gdc'); await ready(nb);

    // ======================================================== B10 H4 (trial T30): a stored POST answered 201 with an incomplete receipt
    // as in Astra's repro, the look-ups then say the entry is absent (the list is empty, the number not found)
    let empties = 0, fwd = 0;
    const subsRe = /\/api\/register\/submissions(\/[0-9a-f-]{36})?(\?.*)?$/;
    const missingReceipt = async r => {
      const u = new URL(r.request().url());
      if (r.request().method() === 'GET') return /submissions$/.test(u.pathname) ? r.fulfill({ status: 200, contentType: 'application/json', body: '[]' })
        : r.fulfill({ status: 404, contentType: 'application/problem+json', body: JSON.stringify({ status: 404, code: 'not_found', title: 'Not found.' }) });
      if (r.request().method() !== 'POST' || !/submissions$/.test(u.pathname)) return r.continue();
      if (r.request().frame().page() !== na || empties) return r.abort();   // later sends wait until the tablet's state is checked
      const resp = await r.fetch(); fwd = resp.status(); empties++;
      return r.fulfill({ status: 201, contentType: 'application/json', body: '{}' });
    };
    // Both watchers can now read an initially empty queue. Keep the simulated
    // absence consistent in both tabs until the real stored identity is checked.
    await na.route(subsRe, missingReceipt);
    await nb.route(subsRe, missingReceipt);
    await reject(na, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B10-EMPTYRECEIPT' });
    for (let i = 0; i < 60 && !empties; i++) await na.waitForTimeout(250);
    await na.waitForTimeout(800); await reloadTo(na);
    const er = (await queue(na)).find(x => x.payload && x.payload.remarks === 'SYN-B10-EMPTYRECEIPT');
    const erCard = card(na, 'SYN-B10-EMPTYRECEIPT'), erText = await erCard.innerText().catch(() => '');
    const erCorrect = await erCard.getByRole('button', { name: 'Correct and send again' }).count();
    const erStored = await storedWith('SYN-B10-EMPTYRECEIPT');
    await shot(na, '55_b10_h4_incomplete_receipt_stays_awaiting', 'tablet', 'B10 (Astra H4, trial T30): the server stored the entry, but its answer was "201 {}" with no receipt. The tablet keeps the entry as awaiting confirmation under its own number; it does not offer a correction under a new number.');
    await na.unroute(subsRe, missingReceipt); await nb.unroute(subsRe, missingReceipt);
    await na.evaluate(() => window.dispatchEvent(new Event('online'))); await na.getByRole('button', { name: /^(Send now|Check now)$/ }).first().click().catch(() => { });
    await reloadTo(na); await sent(na);
    const erAfter = rem(await gdcC(), 'SYN-B10-EMPTYRECEIPT');
    check('B10 H4 (T30): a POST the server stored but answered "201 {}" leaves the entry awaiting under its own number (no correction offered); the next send is answered with the stored entry and the tablet copy goes; one row on the server',
      empties === 1 && fwd === 201 && !!er && er.state === 'awaiting' && !!er.unknownSince && /Awaiting server confirmation/.test(erText) && erCorrect === 0 && erStored.length === 1 && erAfter.length === 1 && erAfter[0].submission.submissionId === er.id && !(await queue(na)).some(x => x.id === er.id),
      `server answered ${fwd}, tablet showed 201 {}; tablet ${er && er.id} ${er && er.state}; correct offered ${erCorrect}; server rows ${erAfter.map(v => v.submission.submissionId).join(',')}`);

    // ======================================================== B10 M2: a discard question and a newer revision saved with the same time
    const sameAt = '2031-01-01T00:00:00.000Z', m2 = crypto.randomUUID();
    await put(na, rec(m2, 'SYN-B10-SAMECLOCK', { savedAt: sameAt, rev: 'synthetic-rev-1' }, { quantity: 9 }));
    await reloadTo(na);
    await card(na, 'SYN-B10-SAMECLOCK').getByRole('button', { name: 'Discard' }).click(); await na.waitForSelector('#dlg[open]');
    await put(nb, rec(m2, 'SYN-B10-SAMECLOCK', { savedAt: sameAt, rev: 'synthetic-rev-2' }, { quantity: 11 }));   // a newer refused revision, its clock unchanged
    await na.click('#dlgOk'); await na.waitForTimeout(800);
    const m2Toast = await na.locator('#toast').innerText().catch(() => ''), m2Kept = (await queue(na)).find(x => x.id === m2);
    check('B10 M2: a Discard question opened on one revision does not remove a newer revision saved under the same number with the same clock time (the revision token decides, not savedAt)',
      !!m2Kept && m2Kept.payload.quantity === 11 && m2Kept.rev === 'synthetic-rev-2' && /not discarded/i.test(m2Toast), `kept ${m2Kept ? m2Kept.rev + ' qty ' + m2Kept.payload.quantity : 'none'}, toast "${m2Toast}"`);
    await na.evaluate(([id, o]) => Outbox.discard(id, 'synthetic-rev-2', o), [m2, own]);

    // ======================================================== B10 M1: a correction of a correction keeps the original number
    const X = crypto.randomUUID(), Y = crypto.randomUUID();
    const rx = await call(opTok, 'POST', `/api/register/submissions/${X}/retire`, {}), ry = await call(opTok, 'POST', `/api/register/submissions/${Y}/retire`, {});
    await put(na, rec(Y, 'SYN-B10-CHAIN', { replaces: X, retired: true, everUncertain: true, code: 'id_retired', lastError: 'Synthetic: this entry number is retired.' }, { quantity: 9 }));
    await reloadTo(na);
    // Either tab can claim the shared queue. Observe both without intercepting the send.
    const bodies = [], observeChain = request => {
      if (request.method() === 'POST' && new URL(request.url()).pathname === '/api/register/submissions')
        bodies.push(request.postDataJSON());
    };
    u10.ctx.on('request', observeChain);
    await card(na, 'SYN-B10-CHAIN').getByRole('button', { name: 'Correct and send again' }).click(); await na.waitForSelector('#app form h2');
    await na.locator('input[name=quantity]').fill('12'); await save(na); await sent(na);
    u10.ctx.off('request', observeChain);
    const chain = rem(await gdcC(), 'SYN-B10-CHAIN'), sentBody = bodies.find(b => b.payload && b.payload.remarks === 'SYN-B10-CHAIN') || {};
    const second = await call(opTok, 'POST', '/api/register/submissions', { submissionId: crypto.randomUUID(), kind: 'Rejection', stationCode: 'GDC-CAST', productionDate: D2, shiftCode: 'C', payload: Object.assign({}, chain[0] ? cur(chain[0].submission) : {}, { quantity: 13 }), replacesSubmissionId: X, app: CUR_APP });
    check('B10 M1: a correction of an entry that was itself a correction is sent with the original number and the earlier attempt; one stored; another correction naming the original is refused as already corrected',
      rx.status === 200 && ry.status === 200 && chain.length === 1 && cur(chain[0].submission).quantity === 12 && sentBody.replacesSubmissionId === X && sentBody.replacesAttemptId === Y && sentBody.submissionId === chain[0].submission.submissionId && second.status === 409 && second.body.code === 'already_corrected',
      `original ${X}, attempt ${Y}, sent ${sentBody.submissionId} (replaces ${sentBody.replacesSubmissionId}, attempt ${sentBody.replacesAttemptId}); server rows ${chain.map(v => v.submission.submissionId).join(',')}; second correction ${second.status} ${second.body && second.body.code}`);

    // ======================================================== B10 H2 (trial T28) and H3 (trial T29): two Closes at once; a form left open across the handover
    // R96 shares draft recovery across tabs. Test that guard first, then model
    // the loss of just the named synthetic draft while its form stays open.
    // Keep IndexedDB and all other drafts intact for the existing race checks.
    const loseTestDraft = async (page, remark) => {
      // Autosave now serialises with the IndexedDB Close marker. Wait for the
      // actual fixture row before simulating its loss across tabs.
      await page.waitForFunction(remark => Object.keys(localStorage).some(k =>
        k.startsWith('qr.recovery.') && JSON.parse(localStorage.getItem(k)).payload.remarks === remark),
        remark, { timeout: 15000 });
      return page.evaluate(remark => {
        const keys = Object.keys(localStorage).filter(k => k.startsWith('qr.recovery.') &&
          JSON.parse(localStorage.getItem(k)).payload.remarks === remark);
        if (keys.length !== 1 || !remark.startsWith('SYN-')) throw Error('Expected one recoverable test draft for '+remark);
        localStorage.removeItem(keys[0]);
      }, remark);
    };
    const nc = await newPage(u10); await signIn(nc, 'op.gdc'); await ready(nc);
    await fillReject(nc, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 1, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B10-OPENFORM' });
    await reloadTo(na); await reloadTo(nb);
    await closeMyShift(na); await closeMyShift(nb);
    let postsA = 0, postsB = 0, relA; const holdA = new Promise(r => { relA = r; });
    await na.route('**/api/register/shifts/close', async r => { postsA++; await holdA; return r.continue(); });
    await nb.route('**/api/register/shifts/close', r => { postsB++; return r.continue(); });
    await na.getByRole('button', { name: 'Close my shift' }).click();
    await na.waitForFunction(() => document.getElementById('toast')?.textContent.includes('Resume or discard your drafts'));
    check('R96: another tab’s unfinished draft blocks handover before confirmation',
      postsA === 0 && !(await na.locator('#dlg[open]').count()));
    await loseTestDraft(nc, 'SYN-B10-OPENFORM');
    await na.getByRole('button', { name: 'Close my shift' }).click(); await na.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    for (let i = 0; i < 60 && !postsA; i++) await na.waitForTimeout(100);
    await nb.getByRole('button', { name: 'Close my shift' }).click(); await nb.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    const busyToast = await nb.waitForFunction(() => /already being closed in another tab/.test((document.getElementById('toast') || {}).textContent || ''), null, { timeout: 5000 }).then(() => true, () => false);
    await shot(nb, '56_b10_h2_second_close_refused', 'tablet', 'B10 (Astra H2, trial T28): Close my shift was pressed in two tabs at once. The first Close is running (it holds the tablet\'s close lock); the second does nothing and says the shift is already being closed in another tab.');
    // the open form saves while the first Close runs: refused; again with its clock 121 s behind: still refused (the mark has no time limit)
    const duringMsg = await saveAndReadRefusal(nc, /being closed in another tab/);
    await nc.evaluate(() => { const real = Date.now.bind(Date); Date.now = () => real() - 121000; });
    const skewMsg = await saveAndReadRefusal(nc, /being closed in another tab/);
    const notSavedDuring = !(await queue(nc)).some(x => x.payload && x.payload.remarks === 'SYN-B10-OPENFORM');
    relA();
    await na.waitForSelector('select[name=date]', { timeout: 20000 }).catch(() => { }); await settle(na);
    const closedA = await onStart(na);
    // after the handover the open form's Save is refused: its stint was handed over on this tablet; the values stay
    const afterMsg = await saveAndReadRefusal(nc, /handed over this shift/), kept = await nc.locator('#app form input[name=quantity]').inputValue().catch(() => '');
    const notSavedAfter = !(await queue(nc)).some(x => x.payload && x.payload.remarks === 'SYN-B10-OPENFORM');
    await shot(nc, '57_b10_h3_form_after_handover_not_saved', 'tablet', 'B10 (Astra H3, trial T29): this reject form was open in another tab when the operator handed over the shift. Its Save now stores nothing ("You handed over this shift at this station"); the values stay on the screen.');
    // the server refuses a punch of that stint after the handover as well (a tablet that never saw the Close)
    const late = await call(opTok, 'POST', '/api/register/submissions', { submissionId: crypto.randomUUID(), kind: 'Rejection', stationCode: 'GDC-CAST', productionDate: D2, shiftCode: 'C', payload: Object.assign({}, cur(base.submission), { machineId: M['SYN-G1'], remarks: 'SYN-B10-LATEPOST' }), app: CUR_APP });
    const lateRows = rem(await gdcC(), 'SYN-B10-LATEPOST').length, openRows = rem(await gdcC(), 'SYN-B10-OPENFORM').length;
    await na.unroute('**/api/register/shifts/close'); await nb.unroute('**/api/register/shifts/close');
    check('B10 H2 (T28): two Closes at once: the second Close sends nothing and says the shift is already being closed; a save of the shift during the first Close is refused, also with the tab\'s clock 121 s behind (no time limit)',
      postsA === 1 && postsB === 0 && busyToast && /being closed in another tab/.test(duringMsg) && /being closed in another tab/.test(skewMsg) && notSavedDuring && closedA,
      `close requests: first tab ${postsA}, second tab ${postsB}; second-tab toast ${busyToast}; save during Close "${duringMsg.slice(0, 50)}", with clock −121 s "${skewMsg.slice(0, 50)}"; first Close ended on the start screen ${closedA}`);
    check('B10 H3 (T29): a form open before the handover cannot save after it (values kept, nothing on the tablet); the server refuses a punch of the handed-over stint (409, no row)',
      /handed over this shift/.test(afterMsg) && kept === '1' && notSavedAfter && openRows === 0 && late.status === 409 && ['stint_ended', 'shift_closed'].includes(late.body.code) && lateRows === 0,
      `form "${afterMsg.slice(0, 60)}", quantity kept "${kept}", on tablet ${!notSavedAfter}; late POST ${late.status} ${late.body && late.body.code}, rows ${lateRows}`);
    await nc.close(); await nb.close();

    // ======================================================== B11 (Astra's B10 review): trial additions to T27-T30
    const gitAt = (rev, f) => { try { return require('child_process').execFileSync('git', ['-C', path.resolve(__dirname, '../../..'), 'show', rev + ':' + f], { encoding: 'utf8', maxBuffer: 1 << 26 }); } catch { return null; } };
    const b9 = oldBuild('f9a4f53'), b9Reg = b9 && b9['register.js'], b9Out = b9 && b9['outbox.js'];
    const dbVersion = p => p.evaluate(() => new Promise(res => { const o = indexedDB.open('qr-register'); o.onsuccess = () => { const v = o.result.version; o.result.close(); res(v); }; o.onerror = () => res(null); }));
    const toastLike = (p, re, ms = 8000) => p.waitForFunction(src => new RegExp(src).test((document.getElementById('toast') || {}).textContent || ''), re.source, { timeout: ms }).then(() => true, () => false);
    const markOf = p => p.evaluate(o => Outbox.closeMark(o), own);
    const formMsg = p => p.locator('#app form .error').innerText().catch(() => '');
    const u11 = await actor(browser, 'op.gdc (B11)', 'tablet'); actors.push(u11);

    // B11 H1 (T27, B9 step): two copies of one reject saved by the B8 app; the B9 app then opens the tablet's queue once (its sign-in
    // screen only: nothing is sent); then the B11 app opens. Both copies are held, whatever version last opened the queue.
    let t27b = { ok: false, detail: 'the B8 or B9 files could not be read from git' };
    let n11;
    const K9 = crypto.randomUUID(), K11 = crypto.randomUUID();
    if (oldReg && oldOut && b9Reg && b9Out) {
      const o8 = u11.page;
      await routeBuild(o8, b8);
      await signIn(o8, 'op.gdc'); await ready(o8);
      const v8 = await dbVersion(o8);
      await u11.ctx.setOffline(true);
      const t0 = new Date().toISOString();
      await put(o8, rec(K9, 'SYN-B11-LEGACY-9', { state: 'saved', attempts: 0, lastError: null, code: null, savedAt: t0 }, { quantity: 9 }));
      await put(o8, rec(K11, 'SYN-B11-LEGACY-11', { state: 'saved', attempts: 0, lastError: null, code: null, savedAt: t0 }, { quantity: 11 }));
      await o8.close();
      await u11.ctx.setOffline(false);
      const o9 = await newPage(u11);
      await routeBuild(o9, b9);
      await o9.goto(BASE + '/register/'); await o9.waitForSelector('#loginForm'); await o9.waitForTimeout(1500);
      const v9 = await dbVersion(o9), q9 = await queue(o9);
      const unmarked = q9.filter(x => (x.id === K9 || x.id === K11) && !x.held).length;
      await o9.close();
      n11 = await newPage(u11); await signIn(n11, 'op.gdc'); await ready(n11);
      await n11.waitForTimeout(3000); await reloadTo(n11);
      const q = await queue(n11), h9 = q.find(x => x.id === K9), h11 = q.find(x => x.id === K11), v11 = await dbVersion(n11);
      const before = rem(await gdcC(), 'SYN-B11-LEGACY-9').length + rem(await gdcC(), 'SYN-B11-LEGACY-11').length;
      const pg = await text(n11);
      await shot(n11, '58_b11_h1_b9_opened_queue_held', 'tablet', 'B11 (Astra H1, trial T27): two copies of one reject were saved by the B8 version; the B9 version then opened the tablet\'s queue once without sending them. The B11 version holds both ("Check before sending"), each warning of the other; neither was sent.');
      await card(n11, 'SYN-B11-LEGACY-9').getByRole('button', { name: 'Discard' }).click(); await n11.waitForSelector('#dlg[open]'); await n11.click('#dlgOk'); await n11.waitForTimeout(800);
      await card(n11, 'SYN-B11-LEGACY-11').getByRole('button', { name: 'Send', exact: true }).click(); await n11.waitForSelector('#dlg[open]'); await n11.click('#dlgOk');
      const s11 = await storedWith('SYN-B11-LEGACY-11'); await n11.waitForTimeout(1500);
      const s9 = rem(await gdcC(), 'SYN-B11-LEGACY-9'), s11b = rem(await gdcC(), 'SYN-B11-LEGACY-11');
      t27b = { ok: v8 === 2 && v9 === 3 && unmarked === 2 && v11 === CUR_DB && !!h9 && !!h11 && h9.held === 'inherited' && h11.held === 'inherited' && h9.inheritedFrom === 3 && before === 0 && /Check before sending/.test(pg) && /same action, machine, day and shift/.test(pg)
          && s9.length === 0 && s11.length === 1 && s11b.length === 1 && s11b[0].submission.submissionId === K11 && cur(s11b[0].submission).quantity === 11,
        detail: `database versions B8 ${v8}, after B9 opened it ${v9} (entries left unmarked by B9: ${unmarked}), B11 ${v11}; tablet ${K9} (9) held ${h9 && h9.held} from ${h9 && h9.inheritedFrom}, ${K11} (11) held ${h11 && h11.held}; stored before a person acted ${before}; after Discard of ${K9} and Send of ${K11}: server rows ${s11b.map(v => v.submission.submissionId + ' qty ' + cur(v.submission).quantity).join(',')}, rows of ${K9} ${s9.length}` };
    }
    check('B11 H1 (T27): an old queue opened once by B9 (database version 3) before B11: both older copies are held (neither sent by B9 or B11 on its own); the operator discards one and sends the other: exactly one stored, under its own number', t27b.ok, t27b.detail);
    if (!n11) { n11 = await newPage(u11); await signIn(n11, 'op.gdc'); await ready(n11); }

    // B11 H2 (T30): a stored POST answered 201 with the right number, person, place, day, shift and version 1 but payload {}, and one
    // answered with a complete receipt of different content; the look-ups say absent. Both stay awaiting under their own numbers.
    // The send loop stops at an entry whose outcome is uncertain (no later entry overtakes it), so the two answers are tried in turn.
    const pfwd = [];
    const partialRun = async (rk, qty, change) => {
      let seen = false;
      await n11.route(subsRe, async r => {
        const u = new URL(r.request().url());
        if (r.request().method() === 'GET') return /submissions$/.test(u.pathname) ? r.fulfill({ status: 200, contentType: 'application/json', body: '[]' })
          : r.fulfill({ status: 404, contentType: 'application/problem+json', body: JSON.stringify({ status: 404, code: 'not_found', title: 'Not found.' }) });
        if (r.request().method() !== 'POST' || !/submissions$/.test(u.pathname)) return r.continue();
        if (seen) return r.abort();
        const resp = await r.fetch(); pfwd.push(resp.status()); seen = true;
        const b = await resp.json();
        b.submission.versions = b.submission.versions.map(v => v.versionNo !== 1 ? v : Object.assign({}, v, { payload: change(v.payload) }));
        return r.fulfill({ status: 201, contentType: 'application/json', body: JSON.stringify(b) });
      });
      await reject(n11, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty, model: 'SYN-MODEL-A', die: 'S1', remarks: rk });
      for (let i = 0; i < 60 && !seen; i++) await n11.waitForTimeout(250);
      await n11.waitForTimeout(800); await reloadTo(n11);
      const it = (await queue(n11)).find(x => x.payload && x.payload.remarks === rk);
      const correct = await card(n11, rk).getByRole('button', { name: 'Correct and send again' }).count(), txt = await card(n11, rk).innerText().catch(() => '');
      return { it, correct, txt };
    };
    const sendAll = async () => { await n11.unroute(subsRe); await n11.getByRole('button', { name: /^(Send now|Check now)$/ }).first().click().catch(() => { }); await reloadTo(n11); await sent(n11); };
    const P1 = await partialRun('SYN-B11-PARTIAL', 9, () => ({}));
    await shot(n11, '59_b11_h2_partial_receipt_stays_awaiting', 'tablet', 'B11 (Astra H2, trial T30): the server stored a reject of 9, but its 201 answer carried an empty payload while the look-ups said "absent" (the resend shown here was then cut off, so its note says there is no answer yet). The entry stays "Awaiting server confirmation" under its own number; no correction is offered.');
    await sendAll();
    const P2 = await partialRun('SYN-B11-OTHERRECEIPT', 4, v => Object.assign({}, v, { quantity: (v.quantity || 0) + 1 }));
    await sendAll();
    const pr = P1.it, po = P2.it, prCorrect = P1.correct, poCorrect = P2.correct, prText = P1.txt;
    const prRows = rem(await gdcC(), 'SYN-B11-PARTIAL'), poRows = rem(await gdcC(), 'SYN-B11-OTHERRECEIPT');
    check('B11 H2 (T30): a 201 whose receipt has the right number, person, place, day, shift and version but an empty payload, and a 201 naming different content, with the look-ups absent: each stays awaiting under its own number (no "different entry", no correction); the next send is answered with the stored entry; one row each, same numbers',
      pfwd.length === 2 && pfwd.every(s => s === 201) && !!pr && !!po && pr.state === 'awaiting' && po.state === 'awaiting' && pr.code !== 'receipt_mismatch' && po.code !== 'receipt_mismatch' && prCorrect === 0 && poCorrect === 0 && /Awaiting server confirmation/.test(prText)
        && prRows.length === 1 && prRows[0].submission.submissionId === pr.id && cur(prRows[0].submission).quantity === 9 && poRows.length === 1 && poRows[0].submission.submissionId === po.id && cur(poRows[0].submission).quantity === 4,
      `server answered ${pfwd.join(',')}; tablet ${pr && pr.id} ${pr && pr.state} (${pr && pr.code}), ${po && po.id} ${po && po.state} (${po && po.code}); correct offered ${prCorrect}/${poCorrect}; server rows ${prRows.map(v => v.submission.submissionId + ' qty ' + cur(v.submission).quantity).join(',')} | ${poRows.map(v => v.submission.submissionId + ' qty ' + cur(v.submission).quantity).join(',')}`);

    // B11 H3 (T28): a Close whose answer is lost before it reaches the server. Its mark stays; a form open in another tab cannot save
    // ("no answer yet", values kept); the shift screen shows the Close with its number; Check says the server has not seen it; Cancel
    // settles it as never done (the server records it), and the form then saves
    const n11b = await newPage(u11); await signIn(n11b, 'op.gdc'); await ready(n11b);
    await fillReject(n11b, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 2, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B11-LOSTCLOSE' });
    await loseTestDraft(n11b, 'SYN-B11-LOSTCLOSE');
    await reloadTo(n11); await closeMyShift(n11);
    const visit11 = await n11.evaluate(() => null);
    const lost = []; await n11.route('**/api/register/shifts/close', r => { try { lost.push(JSON.parse(r.request().postData())); } catch { } return r.abort(); });
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    const lostToast = await toastLike(n11, /may or may not be closed/);
    await n11.waitForSelector('#closePending', { timeout: 15000 }).catch(() => { });
    const mk = await markOf(n11);
    await n11b.locator('#app form button[type=submit]').click(); await n11b.waitForTimeout(1200);
    const pendMsg = await formMsg(n11b), pendKept = await n11b.locator('#app form input[name=quantity]').inputValue().catch(() => '');
    const pendNotSaved = !(await queue(n11b)).some(x => x.payload && x.payload.remarks === 'SYN-B11-LOSTCLOSE');
    await shot(n11, '60_b11_h3_close_without_answer', 'tablet', 'B11 (Astra H3, trial T28): Close my shift was pressed and its answer was lost before it reached the server. The Close keeps its number on the tablet; until it is settled nothing of the shift is saved here. "Check the Close" asks the server about that number; "Cancel the Close" settles it as never done.');
    await n11.getByRole('button', { name: 'Check the Close' }).click(); await n11.waitForTimeout(1200);
    const checkMsg = await n11.locator('#closePending .note[role=status]').innerText().catch(() => '');
    await n11.getByRole('button', { name: 'Cancel the Close' }).click(); await n11.waitForSelector('#dlg[open]'); await n11.click('#dlgOk');
    const cancelToast = await toastLike(n11, /Close cancelled for/);
    const settled = mk ? await call(opTok, 'POST', `/api/register/shifts/close/${mk.token}/settle`, { cancel: false }) : { body: {} };
    await n11b.locator('#app form button[type=submit]').click(); await n11b.waitForSelector('#outboxCount', { timeout: 15000 }).catch(() => { }); await sent(n11b).catch(() => { });
    const lostRows = rem(await gdcC(), 'SYN-B11-LOSTCLOSE');
    await n11.unroute('**/api/register/shifts/close');
    check('B11 H3 (T28): a Close whose answer is lost keeps its number; a form in another tab cannot save meanwhile (values kept); Check asks the server about that Close (not seen); Cancel settles it as never done on the server, and the form then saves once',
      lost.length === 1 && !!mk && lost[0].closeId === mk.token && !!lost[0].attendanceId && lost[0].attendanceId === mk.visit && lostToast && /no answer from the server yet/.test(pendMsg) && pendKept === '2' && pendNotSaved
        && /has not received that Close/.test(checkMsg) && cancelToast && settled.body.outcome === 'Cancelled' && !(await markOf(n11)) && lostRows.length === 1,
      `close sent ${lost.length} (number ${lost[0] && lost[0].closeId}, stint ${lost[0] && lost[0].attendanceId}); mark ${mk && mk.token}; other tab "${pendMsg.slice(0, 60)}", quantity kept "${pendKept}", saved ${!pendNotSaved}; check "${checkMsg.slice(0, 50)}"; cancel toast ${cancelToast}; server ${settled.body.outcome}; stored after ${lostRows.length}`);

    // B11 H3 (T28): a Close that reached the server but whose answer was lost. Pressed again, it is sent under the SAME number: the
    // server answers it without closing twice. A form open across it cannot save (handed over).
    await reloadTo(n11); await reloadTo(n11b);
    await fillReject(n11b, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 3, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B11-REACHED' });
    await loseTestDraft(n11b, 'SYN-B11-REACHED');
    await closeMyShift(n11);
    const reached = []; let dropFirst = true, blockCtx = true;
    // the network is down after the Close reached the server: its answer and the context look-ups are lost, so the tablet cannot
    // tell whether the shift closed (with the network up, the handover screen reads the context and shows the Close to check)
    await n11.route('**/api/register/context', r => blockCtx ? r.abort() : r.continue());
    await n11.route('**/api/register/shifts/close', async r => { try { reached.push(JSON.parse(r.request().postData())); } catch { } if (dropFirst) { dropFirst = false; await r.fetch(); return r.abort(); } return r.continue(); });
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    const reachedToast = await toastLike(n11, /may or may not be closed/);
    await n11.waitForSelector('#closePending', { timeout: 15000 }).catch(() => { });
    blockCtx = false;
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    await n11.waitForSelector('select[name=date]', { timeout: 20000 }).catch(() => { }); await settle(n11);
    const backToStart = await onStart(n11);
    await n11.unroute('**/api/register/context');
    const st = reached[0] ? await call(opTok, 'POST', `/api/register/shifts/close/${reached[0].closeId}/settle`, { cancel: false }) : { body: {} };
    await n11b.locator('#app form button[type=submit]').click(); await n11b.waitForTimeout(1500);
    const reachedMsg = await formMsg(n11b);
    const reachedRows = rem(await gdcC(), 'SYN-B11-REACHED');
    await n11.unroute('**/api/register/shifts/close');
    check('B11 H3 (T28): a Close done on the server whose answer was lost is sent again under the same number when pressed again; the server answers it (one Close), the tablet ends on the start screen, and a form open across it cannot save',
      reached.length === 2 && reached[0].closeId === reached[1].closeId && reached[0].attendanceId === reached[1].attendanceId && reachedToast && backToStart && st.body.outcome === 'Closed' && st.body.attendanceId === reached[0].attendanceId && /handed over this shift/.test(reachedMsg) && reachedRows.length === 0,
      `close requests ${reached.length}, numbers ${reached.map(x => x.closeId).join(' / ')}; start screen ${backToStart}; server ${st.body.outcome} for stint ${st.body.attendanceId}; form "${reachedMsg.slice(0, 50)}", rows ${reachedRows.length}`);

    // B11 H3 (T28), network up: a Close done on the server whose answer was lost. The handover screen reads the shift again: it has
    // ended, so the start screen shows the Close with its number; "Check the Close" finds it done, and the mark goes
    await ready(n11); await closeMyShift(n11);
    let upPosts = 0; await n11.route('**/api/register/shifts/close', async r => { upPosts++; await r.fetch(); return r.abort(); });
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    await n11.waitForSelector('#closePending', { timeout: 20000 }).catch(() => { }); await settle(n11);
    const upStart = await onStart(n11), upBanner = await n11.locator('#closePending').count(), upMark = await markOf(n11);
    await shot(n11, '62_b11_h3_close_done_answer_lost_check', 'tablet', 'B11 (Astra H3, trial T28): a Close reached the server but its answer was lost. With the network up, the register reads the shift again: it has ended, so the start screen shows that Close with its number until it is checked.');
    await n11.getByRole('button', { name: 'Check the Close' }).click();
    const upToast = await toastLike(n11, /Close completed for/);
    // The success toast precedes the async shift refresh. Wait for the
    // pending banner to go and the Start screen to return before checking both.
    const upSettled = await n11.waitForFunction(() =>
      !document.querySelector('#closePending') &&
      [...document.querySelectorAll('#app h2')].some(n => n.getClientRects().length &&
        /^(Start your shift|अपनी शिफ्ट शुरू करें)$/i.test(n.textContent.trim())),
      null, { timeout: 15000 }).then(() => true, () => false);
    const upAfter = await markOf(n11), upBannerAfter = await n11.locator('#closePending').count();
    await n11.unroute('**/api/register/shifts/close');
    check('B11 H3 (T28), network up: a Close done on the server whose answer was lost leaves the tablet on the start screen with that Close shown; "Check the Close" finds it done and settles its mark',
      upPosts === 1 && upStart && upBanner === 1 && !!upMark && upToast && upSettled && !upAfter && upBannerAfter === 0,
      `close requests ${upPosts}; start screen ${upStart}, Close shown ${upBanner} (number ${upMark && upMark.token}); check toast ${upToast}; Start settled ${upSettled}; mark after ${!!upAfter}, shown after ${upBannerAfter}`);

    // B11 M1 (T28): sign-out in another tab while a Close is on its way. The Close's request finishes (it is not dropped), its lock is
    // released, and after signing in again the operator can start and close a shift (no "already being closed")
    await ready(n11); await reloadTo(n11b);
    await closeMyShift(n11);
    let relS; const holdS = new Promise(r => { relS = r; }); let sPosts = 0;
    await n11.route('**/api/register/shifts/close', async r => { sPosts++; await holdS; return r.continue(); });
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    for (let i = 0; i < 60 && !sPosts; i++) await n11.waitForTimeout(100);
    await signOut(n11b);
    await n11.waitForSelector('#loginForm', { state: 'visible', timeout: 15000 }).catch(() => { });
    relS(); await n11.waitForTimeout(2500);
    const heldLocks = await n11.evaluate(async () => ((await navigator.locks.query()).held || []).map(l => l.name));
    const stuck = heldLocks.some(n => n.startsWith('qr.register.close.'));
    const mkAfter = await markOf(n11);
    await n11.unroute('**/api/register/shifts/close');
    await signIn(n11, 'op.gdc');
    const startAfter = await onStart(n11);
    await ready(n11); await closeMyShift(n11);
    let m1Posts = 0; await n11.route('**/api/register/shifts/close', r => { m1Posts++; return r.continue(); });
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    await n11.waitForSelector('select[name=date]', { timeout: 20000 }).catch(() => { }); await settle(n11);
    const closedAgain = await onStart(n11), busyAfter = /already being closed/.test(await n11.locator('#toast').innerText().catch(() => ''));
    await n11.unroute('**/api/register/shifts/close');
    check('B11 M1 (T28): a sign-out in another tab during a Close does not strand the close lock: the Close request finishes and the lock is released; signed in again, the operator starts and closes a shift normally',
      sPosts === 1 && !stuck && !mkAfter && startAfter && m1Posts === 1 && closedAgain && !busyAfter,
      `close requests ${sPosts}; locks held after release ${JSON.stringify(heldLocks)}; mark left ${!!mkAfter}; start screen after sign-in ${startAfter}; next Close requests ${m1Posts}, closed ${closedAgain}, "already being closed" ${busyAfter}`);
    await n11b.close();

    // B11 H3 (T28) without Web Locks: the first Close is on its way; a second Close sends nothing (its outcome is not known yet) and a
    // form in a third tab cannot save; once the first Close is answered, the form's stint is handed over
    const u12 = await actor(browser, 'op.gdc (B11, no Web Locks)', 'tablet'); actors.push(u12);
    await u12.ctx.addInitScript(() => { try { Object.defineProperty(Navigator.prototype, 'locks', { get: () => undefined, configurable: true }); } catch { } });
    await u12.page.close();
    const w1 = await newPage(u12), w2 = await newPage(u12), w3 = await newPage(u12);
    await signIn(w1, 'op.gdc'); await ready(w1); await signIn(w2, 'op.gdc'); await ready(w2); await signIn(w3, 'op.gdc'); await ready(w3);
    const noLocks = await w1.evaluate(() => !navigator.locks);
    await fillReject(w3, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 5, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B11-NOLOCKS' });
    await loseTestDraft(w3, 'SYN-B11-NOLOCKS');
    await closeMyShift(w1); await closeMyShift(w2);
    let relW; const holdW = new Promise(r => { relW = r; }); let wp1 = 0, wp2 = 0;
    await w1.route('**/api/register/shifts/close', async r => { wp1++; await holdW; return r.continue(); });
    await w2.route('**/api/register/shifts/close', r => { wp2++; return r.continue(); });
    await w1.getByRole('button', { name: 'Close my shift' }).click(); await w1.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    for (let i = 0; i < 60 && !wp1; i++) await w1.waitForTimeout(100);
    await w2.getByRole('button', { name: 'Close my shift' }).click(); await w2.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    const w2Toast = await toastLike(w2, /earlier Close of your shift has no answer/);
    await w2.waitForSelector('#closePending', { timeout: 10000 }).catch(() => { });
    await shot(w2, '61_b11_h3_no_web_locks_second_close_waits', 'tablet', 'B11 (Astra H3, trial T28): a browser without Web Locks. The first tab\'s Close is on its way; a Close pressed in a second tab sends nothing: the server has not seen the first Close yet, so it is shown with its number until it is answered, checked or cancelled.');
    const w3During = await saveAndReadRefusal(w3, /no answer from the server yet/);
    relW();
    await w1.waitForSelector('select[name=date]', { timeout: 20000 }).catch(() => { }); await settle(w1);
    const w1Closed = await onStart(w1);
    const w3After = await saveAndReadRefusal(w3, /handed over this shift/);
    const wRows = rem(await gdcC(), 'SYN-B11-NOLOCKS');
    await w1.unroute('**/api/register/shifts/close'); await w2.unroute('**/api/register/shifts/close');
    check('B11 H3 (T28) without Web Locks: while the first Close is on its way, a second Close sends nothing and says the earlier Close has no answer yet, and a save in a third tab is refused (values kept); after the first Close is answered, that form cannot save (handed over); one close request in all',
      noLocks && wp1 === 1 && wp2 === 0 && w2Toast && /no answer from the server yet/.test(w3During) && w1Closed && /handed over this shift/.test(w3After) && wRows.length === 0,
      `Web Locks off ${noLocks}; close requests: first tab ${wp1}, second tab ${wp2}; second-tab toast ${w2Toast}; third tab during "${w3During.slice(0, 50)}", after "${w3After.slice(0, 50)}"; first Close on the start screen ${w1Closed}; rows ${wRows.length}`);
    await w1.close(); await w2.close(); await w3.close();

    // ======================================================== B12 (Astra's B11 review)
    // ======================================================== B13 (Astra's B12 review)
    // B13 H2 (T27c, Astra's repros): one bundle, with the service worker. The B10 build (e5be4bf) is installed as the tablet's app (its
    // worker keeps each of its files) and the queue holds two unsent copies of one reject (database version 4). The server then has B13.
    // (a) The B13 page arrives but b13/register.js and b13/outbox.js do not (503): nothing runs over the queue, the page says the
    // update did not finish. (b) The page does not arrive either: the old worker supplies its saved B10 page, register.js and outbox.js,
    // and the network gives i18n.js under its old name, which is now the guard: the B10 screen cannot open the queue or send.
    // (c) Everything downloads: the B13 worker installs its whole bundle, B13 holds both copies (database version 6) and sends nothing;
    // This tablet names the worker's build. (d) An offline reload comes from that bundle. (e) A next version whose files do not all
    // arrive does not replace it, and a page of another build offered by the network is not used.
    const b10 = oldBuild('e5be4bf');
    let t27c = { ok: false, detail: 'the B10 build could not be read from git' }, t27cb = { ok: false, detail: 'not run' }, t27cc = { ok: false, detail: 'not run' };
    const u13sw = await actor(browser, 'op.gdc (B13 service worker)', 'tablet', { sw: true }); actors.push(u13sw);
    const workerOf = p => p.evaluate(() => new Promise(res => {
      const c = navigator.serviceWorker.controller; if (!c) { res(null); return; }
      const ch = new MessageChannel(), t = setTimeout(() => res({}), 3000); ch.port1.onmessage = e => { clearTimeout(t); res(e.data); }; c.postMessage({ type: 'qr-build' }, [ch.port2]);
    }));
    if (b10) {
      const cx = u13sw.ctx, px = u13sw.page;
      let postsX = 0;
      await cx.route('**/api/register/submissions', r => { if (r.request().method() === 'POST') postsX++; return r.continue(); });
      const stopB10 = await routeBuild(cx, b10, true);
      await px.goto(BASE + '/register/'); await px.waitForSelector('#loginForm');
      const swReady = await px.evaluate(() => Promise.race([navigator.serviceWorker.ready.then(() => true), new Promise(r => setTimeout(() => r(false), 15000))]));
      await px.reload(); await px.waitForSelector('#loginForm');   // now served through the B10 worker, which saves each file
      const peek = await newPage(u13sw); await peek.goto(BASE + '/register/manifest.webmanifest');   // reads the queue without running the register
      const v10 = await dbVersion(peek);
      const X9 = crypto.randomUUID(), X11 = crypto.randomUUID(), t0 = new Date().toISOString();
      await put(peek, rec(X9, 'SYN-B13-BUNDLE-9', { state: 'saved', attempts: 0, lastError: null, code: null, savedAt: t0 }, { quantity: 9 }));
      await put(peek, rec(X11, 'SYN-B13-BUNDLE-11', { state: 'saved', attempts: 0, lastError: null, code: null, savedAt: t0 }, { quantity: 11 }));
      await stopB10();
      const untouched = async () => { const q = (await queue(peek)).filter(x => x.id === X9 || x.id === X11); return q.length === 2 && q.every(x => !x.held && x.state === 'saved'); };
      let fails = 0;
      const fail503 = r => { fails++; return r.fulfill({ status: 503, contentType: 'text/plain', body: 'Synthetic: this file did not download.' }); };
      // (b) first, while the old worker still holds its B10 page: the page and the old screen and queue scripts do not arrive, and
      // neither do the B13 scripts (so the B13 worker cannot install); the old worker supplies its saved copies; the network gives
      // i18n.js under its old name, which is now the guard
      const pageRe = /\/register\/(index\.html)?$/;
      await cx.route(pageRe, fail503); await cx.route('**/register/register.js', fail503); await cx.route('**/register/outbox.js', fail503);
      await cx.route(`**/register/${CUR_DIR}/register.js`, fail503); await cx.route(`**/register/${CUR_DIR}/outbox.js`, fail503);
      const errsBefore = u13sw.errors.length;
      await px.reload(); await px.waitForTimeout(3500);
      const b = await px.evaluate(() => ({ stale: !!document.getElementById('stale') && window.__qrStale === true, text: (document.getElementById('stale') || {}).innerText || '', build: document.documentElement.getAttribute('data-build'), b10: typeof Outbox !== 'undefined' && Outbox.VERSION === 4 }));
      const vB = await dbVersion(peek), okB = await untouched(), postsB = postsX, failsB = fails;
      await shot(px, '67_b13_h2_old_page_stopped_by_guard', 'tablet', 'B13 (Astra H2, trial T27c): the page did not arrive, so the old worker supplied its saved B10 page, screen and queue scripts; the network gave the language file under its old name, which is now the guard. The B10 screen cannot open the tablet\'s queue or send: nothing changed, nothing sent.');
      // the stopped B10 screen fails when it reaches for the queue or the network: those are the guard working, not errors of the register
      const stoppedErrors = u13sw.errors.splice(errsBefore);
      for (const [u, h] of [[pageRe, fail503], ['**/register/register.js', fail503], ['**/register/outbox.js', fail503]]) await cx.unroute(u, h);
      // (a) the B13 page arrives but its screen and queue scripts still do not: the B13 worker cannot install, the old one stays
      await px.reload(); await px.waitForTimeout(4500);
      const a = await px.evaluate(() => { const b = document.getElementById('booting'); return { booting: !!b && getComputedStyle(b).visibility === 'visible', text: b ? b.innerText : '', build: document.documentElement.getAttribute('data-build'), login: !document.getElementById('login').hidden }; });
      const wA = await workerOf(px);
      const vA = await dbVersion(peek), okA = await untouched(), postsA = postsX, failsA = fails - failsB;
      await shot(px, '68_b13_h2_scripts_did_not_arrive', 'tablet', 'B13 (Astra H2, trial T27c): the B13 page arrived but its screen and queue scripts did not (503). Nothing ran over the tablet\'s queue (still database version 4, both older entries unchanged, nothing sent); the page says the update did not finish, and the old worker is still the tablet\'s app.');
      for (const [u, h] of [[`**/register/${CUR_DIR}/register.js`, fail503], [`**/register/${CUR_DIR}/outbox.js`, fail503]]) await cx.unroute(u, h);
      t27c = { ok: swReady && v10 === 4 && failsA >= 2 && a.booting && /did not finish updating/.test(a.text) && a.build === CUR && !a.login && !!wA && wA.build === undefined && vA === 4 && okA && postsA === 0,
        detail: `B10 worker ready ${swReady}, database with B10 ${v10}; (b) b13 scripts refused ${failsA}×, page ${a.build}, opening note shown ${a.booting}, sign-in shown ${a.login}, worker still the old one ${!!wA && wA.build === undefined}, database ${vA}, entries unchanged ${okA}, POSTs ${postsA}` };
      t27cb = { ok: failsB >= 2 && b.stale && /did not finish updating/.test(b.text) && b.build === null && vB === 4 && okB && postsB === 0,
        detail: `(a) page, old and b13 scripts refused ${failsB}× (old worker's copies used), B10 page ${b.build === null}, B10 queue file loaded ${b.b10}, guard shown ${b.stale}, database ${vB}, entries unchanged ${okB}, POSTs ${postsB}; the stopped B10 screen's failures (${stoppedErrors.length}): ${stoppedErrors.slice(0, 2).join(' | ').slice(0, 160)}` };
      // (c) everything downloads: B13 through the old worker, which then hands over to the B13 worker and its bundle
      await px.reload(); await px.waitForSelector('#loginForm', { timeout: 20000 });
      let wb = null; for (let i = 0; i < 40; i++) { wb = await workerOf(px); if (wb && wb.build === CUR) break; await px.waitForTimeout(500); }
      await px.reload(); await px.waitForSelector('#loginForm', { timeout: 20000 });
      const wb2 = await workerOf(px);
      await signIn(px, 'op.gdc'); await px.waitForTimeout(3000);
      const v13 = await dbVersion(peek), qx = await queue(peek), h9 = qx.find(x => x.id === X9), h11 = qx.find(x => x.id === X11);
      const rowsX = rem(await gdcC(), 'SYN-B13-BUNDLE-9').length + rem(await gdcC(), 'SYN-B13-BUNDLE-11').length;
      // (d) an offline reload: from the bundle, and This tablet says so
      await cx.setOffline(true);
      await px.reload(); await px.waitForSelector('#app:not([hidden]) h2', { timeout: 20000 }).catch(() => { });
      const offBuild = await px.evaluate(() => document.documentElement.getAttribute('data-build'));
      await px.click('#about'); await px.waitForSelector('#inventory', { timeout: 10000 }).catch(() => { });
      const panel = await px.locator('#dlg').innerText().catch(() => '');
      await shot(px, '69_b13_h2_offline_reload_bundle', 'tablet', 'B13 (Astra H2, trial T27c/T27d): reloaded with the network off. "About this tablet" shows that the page and its files are B13 and that the B13 worker keeps its whole bundle; both older copies are held for the cutover inventory.');
      await px.click('#dlgOk').catch(() => { });
      await cx.setOffline(false);
      // (e) the network offers a page of another build (B14, whose files do not download): the worker serves the page from its own
      // bundle, so the B14 page is never used. (A worker whose files do not all download never installs: case (a).)
      const page14 = fs.readFileSync(path.resolve(__dirname, '../../../src/Quality.Api/wwwroot/register/index.html'), 'utf8').replace(`data-build="${CUR}"`, `data-build="${NEXT}"`).replace(new RegExp(CUR_DIR + '/', 'g'), NEXT_DIR + '/');
      let b14 = 0;
      const html14 = r => r.fulfill({ status: 200, contentType: 'text/html; charset=utf-8', body: page14 }), files14 = r => { b14++; return r.fulfill({ status: 503, contentType: 'text/plain', body: 'Synthetic: B14 did not download.' }); };
      await cx.route(pageRe, html14); await cx.route(`**/register/${NEXT_DIR}/**`, files14);
      await px.reload(); await px.waitForSelector('#app:not([hidden]) h2', { timeout: 20000 }).catch(() => { });
      const e = { build: await px.evaluate(() => document.documentElement.getAttribute('data-build')), worker: await workerOf(px), b14 };
      await cx.unroute(pageRe, html14); await cx.unroute(`**/register/${NEXT_DIR}/**`, files14);
      const full = w => !!w && w.build === CUR && w.verified === true && w.saved === w.total && w.total > 10;
      t27cc = { ok: full(wb) && full(wb2) && v13 === CUR_DB && !!h9 && !!h11 && h9.held === 'inherited' && h11.held === 'inherited' && h9.inheritedFrom === 4 && postsX === 0 && rowsX === 0
          && offBuild === CUR && panel.includes('page, screen, queue and language files: ' + CUR) && new RegExp(`Yes: version ${CUR} is kept on this tablet, all \\d+ files checked`).test(panel) && panel.includes(X9) && panel.includes(X11) && !/SYN-B13-BUNDLE/.test(panel)
          && e.build === CUR && full(e.worker) && e.b14 === 0,
        detail: `(c) worker ${wb && wb.build} ${wb && wb.saved}/${wb && wb.total}, after reload ${wb2 && wb2.build}; database ${v13}; ${X9} held ${h9 && h9.held} from ${h9 && h9.inheritedFrom}, ${X11} held ${h11 && h11.held}; POSTs ${postsX}, server rows ${rowsX}; (d) offline reload page ${offBuild}, panel names the build ${panel.includes('files: ' + CUR)} and the worker's checked bundle ${/is kept on this tablet, all \d+ files checked/.test(panel)}, lists both numbers ${panel.includes(X9) && panel.includes(X11)}, remarks shown ${/SYN-B13-BUNDLE/.test(panel)}; (e) ${NEXT} page offered by the network, its files asked for ${e.b14}×, page still ${e.build}, worker ${e.worker && e.worker.build} ${e.worker && e.worker.saved}/${e.worker && e.worker.total}` };
      await peek.close();
    }
    check('B13 H2 (T27c b): the page arrives but its screen and queue scripts do not: nothing runs over the queue (database still version 4, entries unchanged, nothing sent) and the page says the update did not finish', t27c.ok, t27c.detail);
    check('B13 H2 (T27c a): the old worker supplies its B10 page, screen and queue scripts and the network the language file: the guard stops the B10 screen before it opens the queue or sends (database version 4, entries unchanged, nothing sent)', t27cb.ok, t27cb.detail);
    check('B13 H2 (T27c c-e): once everything downloads the B13 worker serves its whole bundle; B13 holds both older copies (database version 6) and sends nothing; an offline reload comes from that bundle and This tablet says so; a page of another build offered by the network is not used', t27cc.ok, t27cc.detail);
    // B12 H1 / B13 L1: the server accepts exactly the current app: a B11 or B12 screen is out of date, an unknown version is not supported
    const appEntry = n => call(opTok, 'POST', '/api/register/submissions', { submissionId: crypto.randomUUID(), kind: 'Rejection', stationCode: 'GDC-CAST', productionDate: D2, shiftCode: 'C', payload: Object.assign({}, cur(base.submission), { machineId: M['SYN-G1'], remarks: 'SYN-B13-APP' + n }), app: n });
    const [old11, old12, new14] = [await appEntry(CUR_APP - 2), await appEntry(CUR_APP - 1), await appEntry(CUR_APP + 1)];
    check('B13 L1: an entry from a B11 or B12 screen (app 11, 12) is refused as out of date, one from an unknown version (app 14) as not supported; none is stored',
      old11.status === 409 && old11.body.code === 'app_out_of_date' && old12.status === 409 && old12.body.code === 'app_out_of_date' && new14.status === 409 && new14.body.code === 'app_not_supported' && (await gdcC()).filter(v => /SYN-B13-APP/.test(cur(v.submission).remarks || '')).length === 0,
      `11: ${old11.status} ${old11.body && old11.body.code}; 12: ${old12.status} ${old12.body && old12.body.code}; 14: ${new14.status} ${new14.body && new14.body.code}`);

    // B12 H2 (T30c): the server stores a reject of 9 with a remark; its 201 and every look-up (by number, and the retire answer) carry
    // the right number, person, place, day, shift and quantity but leave out the remark. The tablet keeps it awaiting under its
    // number (never "different entry", never Correct); once the answers are whole, one row.
    const dropRemark = sub => { if (sub && Array.isArray(sub.versions)) sub.versions = sub.versions.map(v => v.versionNo !== 1 ? v : Object.assign({}, v, { payload: (({ remarks, ...rest }) => rest)(v.payload || {}) })); return sub; };
    let nrPosts = 0, nrLooks = 0;
    await n11.route(subsRe, async r => {
      const u = new URL(r.request().url()), m = r.request().method();
      if (m === 'GET' && /submissions$/.test(u.pathname)) return r.fulfill({ status: 200, contentType: 'application/json', body: '[]' });
      if (m === 'GET') { nrLooks++; const resp = await r.fetch(); if (resp.status() !== 200) return r.fulfill({ response: resp }); const b = await resp.json(); dropRemark(b.submission); return r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(b) }); }
      if (m !== 'POST' || !/submissions$/.test(u.pathname)) return r.continue();
      // the first answer leaves the remark out (an incomplete receipt); a resend's answer names another remark (a complete receipt
      // of different content), so the tablet looks the number up, and the look-up leaves the remark out too
      nrPosts++; const resp = await r.fetch(); const b = await resp.json();
      if (nrPosts === 1) dropRemark(b.submission);
      else if (b.submission && Array.isArray(b.submission.versions)) b.submission.versions = b.submission.versions.map(v => v.versionNo !== 1 ? v : Object.assign({}, v, { payload: Object.assign({}, v.payload, { remarks: 'SYN-B12-OTHER-REMARK' }) }));
      return r.fulfill({ status: resp.status(), contentType: 'application/json', body: JSON.stringify(b) });
    });
    await n11.route('**/api/register/submissions/*/retire', async r => { nrLooks++; const resp = await r.fetch(); const b = await resp.json(); if (b.held) dropRemark(b.held.submission); return r.fulfill({ status: resp.status(), contentType: 'application/json', body: JSON.stringify(b) }); });
    await reloadOn(n11);   // the B11 Close cases leave this tab on the start screen
    await reject(n11, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 9, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B12-NOREMARK' });
    for (let i = 0; i < 60 && nrPosts < 1; i++) await n11.waitForTimeout(250);
    for (let i = 0; i < 6 && nrLooks < 1; i++) { await n11.getByRole('button', { name: /^(Send now|Check now)$/ }).first().click().catch(() => { }); await n11.waitForTimeout(2000); }
    await n11.waitForTimeout(800); await reloadTo(n11); await n11.waitForTimeout(1500);
    const nr = (await queue(n11)).find(x => x.payload && x.payload.remarks === 'SYN-B12-NOREMARK');
    const nrCorrect = await card(n11, 'SYN-B12-NOREMARK').getByRole('button', { name: 'Correct and send again' }).count();
    const nrRows1 = rem(await gdcC(), 'SYN-B12-NOREMARK').length;
    await shot(n11, '65_b12_h2_receipt_without_remark_awaits', 'tablet', 'B12 (Astra H2, trial T30c): the server stored the reject with its remark, but its answer and the look-ups left the remark out. The tablet does not call it a different entry and offers no correction: it stays "Awaiting server confirmation" under its own number.');
    await n11.unroute(subsRe); await n11.unroute('**/api/register/submissions/*/retire');
    await n11.getByRole('button', { name: /^(Send now|Check now)$/ }).first().click().catch(() => { }); await reloadTo(n11); await sent(n11).catch(() => { });
    const nrRows = rem(await gdcC(), 'SYN-B12-NOREMARK');
    check('B12 H2 (T30c): a receipt and look-ups that leave out only the remark the tablet sent: the entry stays awaiting under its number (no "different entry", no Correct); once the answers are whole, it is confirmed: one row, same number, quantity 9',
      nrPosts >= 2 && nrLooks >= 1 && !!nr && nr.state === 'awaiting' && nr.code !== 'receipt_mismatch' && nrCorrect === 0 && nrRows1 === 1 && nrRows.length === 1 && nrRows[0].submission.submissionId === nr.id && cur(nrRows[0].submission).quantity === 9 && !(await queue(n11)).some(x => x.payload && x.payload.remarks === 'SYN-B12-NOREMARK'),
      `POSTs ${nrPosts}, look-ups ${nrLooks}; tablet ${nr && nr.id} ${nr && nr.state} (${nr && nr.code}); Correct offered ${nrCorrect}; server rows while answers were partial ${nrRows1}, after ${nrRows.map(v => v.submission.submissionId + ' qty ' + cur(v.submission).quantity).join(', ')}`);

    // No receipt, whether or not the server ever received the number.
    for (const committed of [false, true]) {
      await reloadOn(n11); await closeMyShift(n11);
      await n11.route('**/api/register/shifts/close', async route => {
        if (committed) await route.fetch();
        await route.fulfill({ status: 204 });
      });
      await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click();
      const unconfirmed = await toastLike(n11, /without confirming/);
      const saved = await markOf(n11);
      const server = saved && await call(opTok, 'POST', `/api/register/shifts/close/${saved.token}/settle`, { cancel: false });
      check('B14: 204 retains the Close number, committed=' + committed,
        unconfirmed && !!saved && server?.body.outcome === (committed ? 'Closed' : 'Unknown'), saved?.token || 'missing number');
      await n11.unroute('**/api/register/shifts/close');
      await n11.getByRole('button', { name: committed ? 'Check the Close' : 'Cancel the Close' }).click();
      if (!committed) await n11.click('#dlgOk');
      await n11.waitForFunction(() => !document.querySelector('#closePending'));
    }
    await reloadOn(n11);
    // B12 H3 (T28e): a Close answered "200 {}" (the stint is still open on the server) keeps its mark: a save in another tab is not
    // refused as handed over but waits for that Close; a settle answer naming ANOTHER close number settles nothing (mark kept, the
    // form still cannot save); Cancel the Close then settles it with its own number, and the form saves once.
    const n12b = await newPage(u11); await signIn(n12b, 'op.gdc'); await ready(n12b);
    await fillReject(n12b, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 3, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B12-EMPTYCLOSE' });
    await loseTestDraft(n12b, 'SYN-B12-EMPTYCLOSE');
    await reloadTo(n11); await closeMyShift(n11);
    let emptyCloses = 0; await n11.route('**/api/register/shifts/close', r => { emptyCloses++; return r.fulfill({ status: 200, contentType: 'application/json', body: '{}' }); });
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    const unconfToast = await toastLike(n11, /without confirming this Close/);
    await n11.waitForSelector('#closePending', { timeout: 15000 }).catch(() => { });
    const mk12 = await markOf(n11);
    const ctxOpen = (await call(opTok, 'GET', `/api/register/context?date=${D2}`)).body.context.openShift;
    await n12b.locator('#app form button[type=submit]').click(); await n12b.waitForTimeout(1200);
    const e1 = await formMsg(n12b);
    let wrongSettles = 0; await n11.route('**/api/register/shifts/close/*/settle', r => { wrongSettles++; return r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ closeId: crypto.randomUUID(), outcome: 'Cancelled', attendanceId: null }) }); });
    await n11.getByRole('button', { name: 'Check the Close' }).click(); await n11.waitForTimeout(1200);
    const wrongMsg = await n11.locator('#closePending .note[role=status]').innerText().catch(() => '');
    const mkAfterWrong = await markOf(n11);
    await shot(n11, '66_b12_h3_settle_names_another_close', 'tablet', 'B12 (Astra H3, trial T28e): the Close was answered "200 {}" without its receipt, so the tablet kept it; then the server\'s answer to "Check the Close" named another close number. Nothing is settled: the Close keeps its number and nothing of the shift is saved until it is.');
    await n12b.locator('#app form button[type=submit]').click(); await n12b.waitForTimeout(1200);
    const e2 = await formMsg(n12b), notSaved12 = !(await queue(n12b)).some(x => x.payload && x.payload.remarks === 'SYN-B12-EMPTYCLOSE');
    await n11.unroute('**/api/register/shifts/close/*/settle'); await n11.unroute('**/api/register/shifts/close');
    await n11.getByRole('button', { name: 'Cancel the Close' }).click(); await n11.waitForSelector('#dlg[open]'); await n11.click('#dlgOk');
    const cancelled12 = await toastLike(n11, /Close cancelled for/);
    await n12b.locator('#app form button[type=submit]').click(); await n12b.waitForSelector('#outboxCount', { timeout: 15000 }).catch(() => { }); await sent(n12b).catch(() => { });
    const ecRows = rem(await gdcC(), 'SYN-B12-EMPTYCLOSE');
    check('B12 H3 (T28e): a Close answered 200 {} keeps its mark (the stint is still open); a save elsewhere waits for that Close instead of "handed over"; a settle answer naming another close number settles nothing; Cancel the Close settles it and the form then saves once',
      emptyCloses === 1 && unconfToast && !!mk12 && !!ctxOpen && ctxOpen.id === mk12.visit && /no answer from the server yet/.test(e1) && !/handed over/.test(e1) && wrongSettles === 1 && /about another Close/.test(wrongMsg) && !!mkAfterWrong && mkAfterWrong.token === mk12.token
        && /no answer from the server yet/.test(e2) && notSaved12 && cancelled12 && !(await markOf(n11)) && ecRows.length === 1,
      `close answered 200 {} ${emptyCloses}×, toast ${unconfToast}; mark ${mk12 && mk12.token} kept, server stint still open ${!!ctxOpen}; save "${e1.slice(0, 50)}"; wrong-number settle ${wrongSettles}×: "${wrongMsg.slice(0, 50)}", mark kept ${!!mkAfterWrong}; save "${e2.slice(0, 40)}" saved ${!notSaved12}; cancel ${cancelled12}; rows ${ecRows.length}`);
    await n12b.close();

    // B13 H1 (T27d, Astra's repros): (a) entries a B11 and a B12 screen saved (database version 5, not held, origin 11) are held when
    // B13 first opens the queue, in the upgrade, and the cutover inventory lists them signed out, with quantity, unit and details for
    // each kind (M4); signing in sends nothing. (b) A B11 tab left open over the queue cannot save once B13 has opened it.
    const b11 = oldBuild('64c9edc'), b12 = oldBuild('64871df');
    let t27d = { ok: false, detail: 'the B11 or B12 build could not be read from git' }, t27d2 = { ok: false, detail: 'not run' };
    if (b11 && b12) {
      const u13h = await actor(browser, 'op.gdc (B13 cutover)', 'tablet'); actors.push(u13h);
      let postsH = 0; await u13h.ctx.route('**/api/register/submissions', r => { if (r.request().method() === 'POST') postsH++; return r.continue(); });
      const o11 = u13h.page; await routeBuild(o11, b11);
      await o11.goto(BASE + '/register/'); await o11.waitForSelector('#loginForm'); await o11.evaluate(() => Outbox.durable());
      const vB11 = await dbVersion(o11);
      const t0 = new Date().toISOString(), sub0 = cur(base.submission);
      const mk = (id, kind, station, payload) => Object.assign(rec(id, payload.remarks, { kind, stationCode: station, state: 'saved', attempts: 0, lastError: null, code: null, savedAt: t0, origin: 11 }), { payload });
      const ids = { wip: crypto.randomUUID(), rw7: crypto.randomUUID(), rw12: crypto.randomUUID(), prod: crypto.randomUUID(), tr: crypto.randomUUID(), leak: crypto.randomUUID(), rej12: crypto.randomUUID() };
      await put(o11, mk(ids.wip, 'WipCount', 'GDC-CAST', { wipLocation: 'SYN-WIP-1', countedQuantity: 9, remarks: 'SYN-B13-WIP-9' }));
      await put(o11, mk(ids.rw7, 'Rework', 'REWORK', { reworkStage: 'PT', reworkOperation: 'Welding', operations: 7, remarks: 'SYN-B13-RW-7' }));
      await put(o11, mk(ids.rw12, 'Rework', 'REWORK', { reworkStage: 'PT', reworkOperation: 'Welding', operations: 12, remarks: 'SYN-B13-RW-12' }));
      await put(o11, mk(ids.prod, 'Production', 'GDC-CAST', { machineId: M['SYN-G1'], produced: 40, modelId: sub0.modelId, dieId: sub0.dieId, remarks: 'SYN-B13-PROD-40' }));
      await put(o11, mk(ids.tr, 'Transfer', 'GDC-CAST', { fromLocation: 'SYN-A', toLocation: 'SYN-B', quantity: 5, remarks: 'SYN-B13-TR-5' }));
      await put(o11, mk(ids.leak, 'LeakTest', 'GDC-CAST', { machineId: M['SYN-G1'], wheelId: 'SYN-W-777', castingDate: D2, leakResult: 'Fail', remarks: 'SYN-B13-LEAK' }));
      await o11.close();
      // the B12 screen opens the same queue (version 5: no upgrade, nothing held) and saves one more
      const o12 = await newPage(u13h); await routeBuild(o12, b12);
      await o12.goto(BASE + '/register/'); await o12.waitForSelector('#loginForm'); await o12.waitForTimeout(1500);
      const vB12 = await dbVersion(o12);
      await put(o12, mk(ids.rej12, 'Rejection', 'GDC-CAST', Object.assign({}, sub0, { machineId: M['SYN-G1'], quantity: 4, remarks: 'SYN-B13-B12SAVED' })));
      const unheldB12 = (await queue(o12)).filter(x => Object.values(ids).includes(x.id) && !x.held).length;
      await o12.close();
      // B13 opens it, signed out: every one is held, and the cutover inventory lists each with its quantity, unit and details
      const o13 = await newPage(u13h); await o13.goto(BASE + '/register/'); await o13.waitForSelector('#loginForm'); await o13.waitForTimeout(1500);
      const v13h = await dbVersion(o13), q13 = (await queue(o13)).filter(x => Object.values(ids).includes(x.id));
      await o13.click('#about'); await o13.waitForSelector('#inventory', { timeout: 10000 }).catch(() => { });
      const inv = await o13.locator('#inventory').innerText().catch(() => '');
      await shot(o13, '70_b13_h1_m4_inventory_of_b11_and_b12_entries', 'tablet', 'B13 (Astra H1, M4, trial T27d): entries saved by a B11 and a B12 screen (database version 5) are held when B13 first opens the queue, and the cutover inventory lists every one signed out: rework in operations with its stage and operation, counts in pieces, the transfer route, the WIP location and the leak-test wheel. Remarks and names are not shown.');
      await o13.click('#dlgOk').catch(() => { });
      await signIn(o13, 'op.gdc'); await o13.waitForTimeout(3000);
      const q13b = (await queue(o13)).filter(x => Object.values(ids).includes(x.id));
      const rowsH = (await gdcC()).filter(v => /SYN-B13-(WIP|RW|PROD|TR|LEAK|B12SAVED)/.test(cur(v.submission).remarks || '')).length;
      const has = s => inv.toLowerCase().includes(s.toLowerCase());   // the inventory's headings are in Title Case
      t27d = { ok: vB11 === 5 && vB12 === 5 && unheldB12 === 7 && v13h === CUR_DB && q13.length === 7 && q13.every(x => x.held === 'inherited' && x.inheritedFrom === 5) && Object.values(ids).every(has)
          && has('9 pieces') && has('7 operations') && has('12 operations') && has('PT · Welding') && has('40 pieces') && has('SYN-A · SYN-B') && has('SYN-WIP-1') && has('SYN-W-777') && has('4 pieces') && !/SYN-B13-/.test(inv)
          && postsH === 0 && rowsH === 0 && q13b.length === 7 && q13b.every(x => x.held),
        detail: `database: B11 ${vB11}, B12 ${vB12} (entries left unheld by B12: ${unheldB12}), B13 ${v13h}; held from 5: ${q13.filter(x => x.held === 'inherited' && x.inheritedFrom === 5).length} of ${q13.length}; inventory lists every number ${Object.values(ids).every(has)}, WIP "9 pieces" ${has('9 pieces')}, rework "7 operations" ${has('7 operations')} and "12 operations" ${has('12 operations')} with "PT · Welding" ${has('PT · Welding')}, transfer route ${has('SYN-A · SYN-B')}, leak wheel ${has('SYN-W-777')}, remarks shown ${/SYN-B13-/.test(inv)}; after sign-in: POSTs ${postsH}, server rows ${rowsH}, still held ${q13b.filter(x => x.held).length}` };

      // (b) a B11 tab with a form open over the queue; B13 opens on the same tablet; the B11 tab then saves
      const u13s = await actor(browser, 'op.gdc (B13 stale form)', 'tablet'); actors.push(u13s);
      const s11 = u13s.page; await routeBuild(s11, b11);
      let postsS = 0; await s11.route('**/api/register/submissions', r => { if (r.request().method() === 'POST') postsS++; return r.continue(); });
      await signIn(s11, 'op.gdc'); await ready(s11);
      await fillReject(s11, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 6, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B13-STALEFORM' });
      const vS11 = await dbVersion(s11);
      const s13 = await newPage(u13s); await s13.goto(BASE + '/register/'); await s13.waitForSelector('#loginForm'); await s13.waitForTimeout(1500);
      const vS13 = await dbVersion(s13);
      await s13.click('#about'); await s13.waitForSelector('#inventory', { timeout: 10000 }).catch(() => { });
      const invS = await s13.locator('#inventory').innerText().catch(() => ''); await s13.click('#dlgOk').catch(() => { });
      await s11.locator('#app form button[type=submit]').click(); await s11.waitForTimeout(2500);
      const s11State = await s11.evaluate(() => ({ outdated: !!document.getElementById('outdated'), msg: ((document.querySelector('#app form .error') || {}).innerText || (document.getElementById('toast') || {}).textContent || '') }));
      const direct = await s11.evaluate(() => Outbox.forOwner('x').then(() => 'opened', e => (e && e.name) || String(e)));
      await shot(s11, '71_b13_h1_old_tab_cannot_save', 'tablet', 'B13 (Astra H1, trial T27d): a B11 tab with a form open over the tablet\'s queue. B13 opened the queue in another tab (database version 6), so the B11 tab can no longer save: it says a newer version was opened and the entry is not stored on the tablet or sent.');
      const staleOnTablet = (await queue(s13)).filter(x => x.payload && x.payload.remarks === 'SYN-B13-STALEFORM').length;
      const staleRows = rem(await gdcC(), 'SYN-B13-STALEFORM').length;
      t27d2 = { ok: vS11 === 5 && vS13 === CUR_DB && /No entry on this tablet is held/.test(invS) && s11State.outdated && direct === 'VersionError' && staleOnTablet === 0 && postsS === 0 && staleRows === 0,
        detail: `database: B11 tab ${vS11}, after B13 opened it ${vS13}; inventory before the B11 save "${invS.replace(/\s+/g, ' ').slice(0, 60)}"; B11 tab: newer-version notice ${s11State.outdated}, message "${s11State.msg.slice(0, 60)}", its queue file now gets ${direct}; on the tablet ${staleOnTablet}, POSTs ${postsS}, server rows ${staleRows}` };
      await s13.close();
    }
    check('B13 H1 (T27d a): entries a B11 and a B12 screen saved (database version 5) are held when B13 opens the queue (version 6), listed in the cutover inventory signed out with quantity, unit and details (M4), and not sent after sign-in', t27d.ok, t27d.detail);
    check('B13 H1 (T27d b): a B11 tab with a form open cannot save once B13 has opened the queue: nothing on the tablet, nothing sent', t27d2.ok, t27d2.detail);

    // B13 M1 (T28f): a Close answered 200 with a receipt naming this number, this stint and Closed but another day and shift (the stint
    // is still open on the server) keeps its mark; a settle answer naming Closed for another shift settles nothing; Cancel settles it.
    await reloadOn(n11);
    await closeMyShift(n11);
    let rc1Posts = 0, rc1Body = null;
    await n11.route('**/api/register/shifts/close', r => { rc1Posts++; rc1Body = r.request().postDataJSON(); return r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ status: 'ExceptionsOpen', close: { closeId: rc1Body.closeId, attendanceId: rc1Body.attendanceId, outcome: 'Closed', shopId: GDC, productionDate: addDays(D2, -1), shiftCode: 'A' } }) }); });
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    const rc1Toast = await toastLike(n11, /without confirming this Close/);
    await n11.waitForSelector('#closePending', { timeout: 15000 }).catch(() => { });
    const rc1Mark = await markOf(n11), rc1Open = (await call(opTok, 'GET', `/api/register/context?date=${D2}`)).body.context.openShift;
    let rc1Settles = 0;
    await n11.route('**/api/register/shifts/close/*/settle', r => { rc1Settles++; return r.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ closeId: rc1Body.closeId, outcome: 'Closed', attendanceId: rc1Body.attendanceId, shopId: GDC, productionDate: D2, shiftCode: 'A' }) }); });
    await n11.getByRole('button', { name: 'Check the Close' }).click(); await n11.waitForTimeout(1200);
    const rc1Msg = await n11.locator('#closePending .note[role=status]').innerText().catch(() => '');
    const rc1Kept = await markOf(n11);
    await shot(n11, '72_b13_m1_receipt_names_another_shift', 'tablet', 'B13 (Astra M1, trial T28f): the Close\'s answer named this Close\'s number and stint but another day and shift, and so did the answer to "Check the Close". Neither settles it: the stint is still open, the Close keeps its number and nothing of the shift is saved until it is settled.');
    await n11.unroute('**/api/register/shifts/close/*/settle'); await n11.unroute('**/api/register/shifts/close');
    await n11.getByRole('button', { name: 'Cancel the Close' }).click(); await n11.waitForSelector('#dlg[open]'); await n11.click('#dlgOk');
    const rc1Cancel = await toastLike(n11, /Close cancelled for/);
    check('B13 M1 (T28f): a Close receipt with the right number, stint and Closed but another day and shift keeps the mark (the stint is open); a Closed settle answer for another shift settles nothing; Cancel the Close then settles it',
      rc1Posts === 1 && rc1Toast && !!rc1Mark && rc1Mark.token === rc1Body.closeId && !!rc1Open && rc1Open.id === rc1Body.attendanceId && rc1Settles === 1 && /about another Close/.test(rc1Msg) && !!rc1Kept && rc1Kept.token === rc1Mark.token && rc1Cancel && !(await markOf(n11)),
      `close answered 1×${rc1Posts}, toast ${rc1Toast}; mark ${rc1Mark && rc1Mark.token} (request ${rc1Body && rc1Body.closeId}); server stint open ${!!rc1Open}; settle ${rc1Settles}×: "${rc1Msg.slice(0, 50)}", mark kept ${!!rc1Kept}; cancelled ${rc1Cancel}`);

    // B13 M2 (T28g): the server's answer is known but the tablet cannot record it (the write that removes the mark fails). Cancelled:
    // the screen says the server cancelled it AND that the tablet still has to record it; the Close keeps its number and "Check the
    // Close"; once the tablet can write, Check settles it. Closed directly: the same, and the start screen shows the Close to check.
    const breakWrites = p => p.evaluate(() => { window.__endClose = Outbox.endClose; Outbox.endClose = () => Promise.reject(new Error('Synthetic: the tablet could not write.')); });
    const mendWrites = p => p.evaluate(() => { if (window.__endClose) Outbox.endClose = window.__endClose; });
    await reloadOn(n11);
    await closeMyShift(n11);
    await n11.route('**/api/register/shifts/close', r => r.fulfill({ status: 200, contentType: 'application/json', body: '{}' }));
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click(); await toastLike(n11, /without confirming this Close/);
    await n11.waitForSelector('#closePending', { timeout: 15000 }).catch(() => { });
    await n11.unroute('**/api/register/shifts/close');
    await breakWrites(n11);
    await n11.getByRole('button', { name: 'Cancel the Close' }).click(); await n11.waitForSelector('#dlg[open]'); await n11.click('#dlgOk'); await n11.waitForTimeout(1500);
    const m2Msg = await n11.locator('#closePending .note[role=status]').innerText().catch(() => '');
    const m2Mark = await markOf(n11), m2Num = await n11.locator('#closePending code').getAttribute('data-id').catch(() => '');
    const m2Server = m2Mark ? (await call(opTok, 'POST', `/api/register/shifts/close/${m2Mark.token}/settle`, { cancel: false })).body.outcome : null;
    await shot(n11, '73_b13_m2_cancelled_on_server_not_recorded', 'tablet', 'B13 (Astra M2, trial T28g): the server cancelled the Close, but the tablet could not record it. The screen says both: the shift stays open on the server, and nothing of it is saved here until the tablet records it. The Close keeps its number and "Check the Close".');
    await mendWrites(n11);
    await n11.getByRole('button', { name: 'Check the Close' }).click();
    const m2Done = await toastLike(n11, /Close cancelled for/), m2After = await markOf(n11);
    // closed on the server directly, the tablet cannot record it
    await reloadOn(n11);
    await closeMyShift(n11);
    await breakWrites(n11);
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    const m2cToast = await toastLike(n11, /closed your shift, but this tablet could not record it/, 15000);
    await n11.waitForSelector('#closePending', { timeout: 15000 }).catch(() => { });
    const m2cMark = await markOf(n11), m2cOpen = (await call(opTok, 'GET', `/api/register/context?date=${D2}`)).body.context.openShift, m2cBanner = await n11.locator('#closePending').count();
    await mendWrites(n11);
    await n11.getByRole('button', { name: 'Check the Close' }).click();
    const m2cDone = await toastLike(n11, /Close completed for/), m2cAfter = await markOf(n11);
    check('B13 M2 (T28g): a Close the server cancelled, or closed, that the tablet could not record: the screen says the server\'s outcome and that the tablet still has to record it; the Close keeps its number and "Check the Close" until the tablet records it, then it is settled',
      /Close cancelled for/.test(m2Msg) && /could not record the result/.test(m2Msg) && !!m2Mark && m2Num === m2Mark.token && m2Server === 'Cancelled' && m2Done && !m2After
        && m2cToast && !!m2cMark && !m2cOpen && m2cBanner === 1 && m2cDone && !m2cAfter,
      `cancelled: "${m2Msg.slice(0, 70)}", mark kept ${!!m2Mark}, number shown ${m2Num === (m2Mark && m2Mark.token)}, server says ${m2Server}; after the tablet can write: settled ${m2Done}, mark ${!!m2After}; closed: toast ${m2cToast}, mark kept ${!!m2cMark}, server stint open ${!!m2cOpen}, Close shown ${m2cBanner}; then settled ${m2cDone}, mark ${!!m2cAfter}`);

    // ======================================================== B14 (Astra's B13 review)
    // B14 M4 (T28i): a save that finds a Close whose outcome the server knows but the tablet cannot record says that outcome (never
    // "the server could not be reached"), keeps the values and points to "Check the Close"; once the tablet can write it saves (cancelled)
    // or says the shift was handed over (closed).
    await reloadOn(n11);
    await closeMyShift(n11);
    await n11.route('**/api/register/shifts/close', r => r.fulfill({ status: 200, contentType: 'application/json', body: '{}' }));
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click(); await toastLike(n11, /without confirming this Close/);
    await n11.unroute('**/api/register/shifts/close');
    const m4Mark = await markOf(n11);
    const m4Srv = m4Mark ? (await call(opTok, 'POST', `/api/register/shifts/close/${m4Mark.token}/settle`, { cancel: true })).body.outcome : null;
    const f4 = await newPage(u11); await signIn(f4, 'op.gdc'); await ready(f4);
    await fillReject(f4, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 3, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B14-M4-CANCELLED' });
    await breakWrites(f4);
    await f4.locator('#app form button[type=submit]').click(); await f4.waitForTimeout(2000);
    const m4c = await formMsg(f4), m4cKept = await f4.locator('textarea[name=remarks]').inputValue().catch(() => '');
    const m4cOnTablet = (await queue(f4)).filter(x => x.payload && x.payload.remarks === 'SYN-B14-M4-CANCELLED').length;
    await shot(f4, '74_b14_m4_save_finds_unrecorded_cancel', 'tablet', 'B14 (Astra M4, trial T28i): the server cancelled the earlier Close, but this tablet could not record that. The save says so (not "the server cannot be reached"), keeps every value in the form, and points to "Check the Close" on the shift screen.');
    await mendWrites(f4);
    await f4.locator('#app form button[type=submit]').click(); await f4.waitForSelector('#outboxCount', { timeout: 15000 }).catch(() => { }); await sent(f4).catch(() => { });
    const m4cRows = rem(await gdcC(), 'SYN-B14-M4-CANCELLED').length;
    // closed on the server, its answer lost (a form is open in the other tab); the tablet cannot record it when that form saves
    await fillReject(f4, { machine: M['SYN-G1'], category: 'Casting', defect: 'Cold Shot', qty: 2, model: 'SYN-MODEL-A', die: 'S1', remarks: 'SYN-B14-M4-CLOSED' });
    await loseTestDraft(f4, 'SYN-B14-M4-CLOSED');
    await reloadOn(n11);
    await closeMyShift(n11);
    await n11.route('**/api/register/shifts/close', async r => { await r.fetch().catch(() => null); return r.abort('connectionreset'); });
    await n11.getByRole('button', { name: 'Close my shift' }).click(); await n11.getByRole('button', { name: 'Confirm handover', exact: true }).click(); await toastLike(n11, /No answer from the server/, 15000);
    await n11.unroute('**/api/register/shifts/close');
    await breakWrites(f4);
    await f4.locator('#app form button[type=submit]').click(); await f4.waitForTimeout(2000);
    const m4d = await formMsg(f4), m4dKept = await f4.locator('textarea[name=remarks]').inputValue().catch(() => '');
    await mendWrites(f4);
    await f4.locator('#app form button[type=submit]').click(); await f4.waitForTimeout(2000);
    const m4dAfter = await formMsg(f4), m4dRows = rem(await gdcC(), 'SYN-B14-M4-CLOSED').length;
    check('B14 M4 (T28i): a save that finds a Close the server cancelled, or closed, but the tablet could not record says the server\'s outcome (not "cannot be reached"), keeps the values and points to "Check the Close"; once the tablet can write, the cancelled case saves once and the closed case is refused as handed over',
      m4Srv === 'Cancelled' && /Close cancelled for/.test(m4c) && /Check the Close/.test(m4c) && !/cannot be reached|could not be reached/.test(m4c) && m4cKept === 'SYN-B14-M4-CANCELLED' && m4cOnTablet === 0 && m4cRows === 1
        && /Close completed for/.test(m4d) && /Check the Close/.test(m4d) && !/could not be reached/.test(m4d) && m4dKept === 'SYN-B14-M4-CLOSED' && /handed over/.test(m4dAfter) && m4dRows === 0,
      `server: ${m4Srv}; cancelled: "${m4c.slice(0, 70)}", values kept ${m4cKept === 'SYN-B14-M4-CANCELLED'}, on tablet ${m4cOnTablet}, stored after the tablet could write ${m4cRows}; closed: "${m4d.slice(0, 70)}", values kept ${m4dKept === 'SYN-B14-M4-CLOSED'}, then "${m4dAfter.slice(0, 50)}", stored ${m4dRows}`);
    await f4.close();

    // B14 M1 (T28j): a wholly cached B13 app (its page and scripts as its worker kept them) can sign in but cannot start a shift or close
    // one: the server refuses both (app_out_of_date) and nothing changes.
    const b13 = (() => { const f = n => gitFile('8e1d13c', 'src/Quality.Api/wwwroot/register/' + n); const b = { 'index.html': f('index.html'), 'b13/i18n.js': f('b13/i18n.js'), 'b13/outbox.js': f('b13/outbox.js'), 'b13/register.js': f('b13/register.js') }; return Object.values(b).every(Boolean) ? b : null; })();
    let t28j = { ok: false, detail: 'the B13 build could not be read from git' };
    if (b13) {
      const u13c = await actor(browser, 'op.gdc (cached B13 app)', 'tablet'); actors.push(u13c);
      const c13 = u13c.page;
      await c13.route(/\/register\/(index\.html)?$/, r => r.fulfill({ status: 200, contentType: 'text/html; charset=utf-8', body: b13['index.html'] }));
      for (const n of ['i18n.js', 'outbox.js', 'register.js']) await c13.route(`**/register/b13/${n}`, r => r.fulfill({ status: 200, contentType: 'text/javascript', body: b13['b13/' + n] }));
      const c13Posts = [];
      await c13.route(/\/api\/register\/(shift\/start|shifts\/close)$/, async r => { const resp = await r.fetch(); c13Posts.push({ url: new URL(r.request().url()).pathname, body: r.request().postDataJSON(), status: resp.status(), code: ((await resp.json().catch(() => ({}))) || {}).code }); return r.fulfill({ response: resp }); });
      const openNow = async () => (await call(opTok, 'GET', `/api/register/context?date=${D2}`)).body.context.openShift;
      const before = await openNow();
      if (before) await call(opTok, 'POST', '/api/register/shift/end', {});
      await signIn(c13, 'op.gdc');
      const b13Build = await c13.evaluate(() => document.documentElement.getAttribute('data-build'));
      let startMsg = '';
      if (await onStart(c13)) {
        await startShift(c13, { station: 'GDC-CAST', shift: 'C', date: D2, machines: [M['SYN-G1']] }).catch(() => { });
        startMsg = await c13.locator('#app form p.error[role=alert]').innerText().catch(() => '');
      }
      const startedByB13 = await openNow();
      // the shift is started from the current app; the cached B13 app then presses Close
      const st = await call(opTok, 'POST', '/api/register/shift/start', { stationCode: 'GDC-CAST', productionDate: D2, shiftCode: 'C', machineIds: [M['SYN-G1']], app: CUR_APP });
      await c13.reload(); await c13.waitForSelector('#app:not([hidden]) h2', { timeout: 20000 }); await settle(c13);
      await closeMyShift(c13);
      await c13.getByRole('button', { name: 'Close my shift' }).click();
      const c13Toast = await toastLike(c13, /older version of the register/, 15000);
      await shot(c13, '75_b14_m1_cached_b13_close_refused', 'tablet', 'B14 (Astra M1, trial T28j): a wholly cached B13 app (page and scripts kept by its worker) pressed "Close my shift". The server refuses a Close from an older app: nothing was changed, the shift stays open, and the screen says to reload the register.', { keepToast: true });
      const after = await openNow(), closeReq = c13Posts.find(x => x.url.endsWith('/shifts/close')), startReq = c13Posts.find(x => x.url.endsWith('/shift/start'));
      t28j = { ok: b13Build === 'B13' && !!startReq && startReq.status === 409 && startReq.code === 'app_out_of_date' && /older version of the register/.test(startMsg) && !startedByB13 && st.status === 200
          && !!closeReq && closeReq.body.app === undefined && closeReq.status === 409 && closeReq.code === 'app_out_of_date' && c13Toast && !!after && after.id === st.body.id,
        detail: `page ${b13Build}; start from B13: ${startReq && startReq.status} ${startReq && startReq.code} "${startMsg.slice(0, 50)}", stint started ${!!startedByB13}; Close from B13 (app sent: ${closeReq && closeReq.body.app}): ${closeReq && closeReq.status} ${closeReq && closeReq.code}, toast ${c13Toast}; stint still open ${!!after && after.id === (st.body && st.body.id)}` };
      await call(opTok, 'POST', '/api/register/shift/end', {});
    }
    check('B14 M1 (T28j): a wholly cached B13 app can sign in but cannot start a shift or close one: the server refuses both as out of date, nothing changes, and the screen says to reload', t28j.ok, t28j.detail);

    // B14 H1 (T28h, Astra's repro): a lost Close followed by a shop change. op.two works in GDC and CNC. (a) Its Close of the GDC stint
    // reaches the server but the answer is lost: the mark stays. It starts at MC-LINE (CNC) and presses Close: the earlier Close is NOT
    // sent again for CNC under its number; it is settled by its number with its own details (GDC), its outcome is said, and a new Close is
    // offered, which closes the CNC stint. (b) The same with a Close that never reached the server: the earlier one is "not seen yet", its
    // mark stays and nothing is sent for CNC; Cancel the Close settles it (cancelled on the server), then the CNC Close goes.
    await call(fx.admin, 'POST', '/api/admin/users', { employeeCode: 'SYNOP3', username: 'op.two', displayName: 'Synthetic Operator Two Shops', role: 'QualityInspector', password: PW, shopIds: [GDC, CNC] });
    const twoId = (await call(fx.admin, 'GET', '/api/admin/users')).body.find(u => u.username === 'op.two').id;
    await call(fx.admin, 'PUT', `/api/register/admin/users/${twoId}/stations`, ['GDC-CAST', 'MC-LINE']);
    const ownTwo = new URL(BASE).origin + '|' + twoId, markTwo = p => p.evaluate(o => Outbox.closeMark(o), ownTwo);
    const twoTok = await login('op.two');
    const openTwo = async () => (await call(twoTok, 'GET', `/api/register/context?date=${D2}`)).body.context.openShift;
    const u14 = await actor(browser, 'op.two (B14 Close and shop change)', 'tablet'); actors.push(u14);
    const t1 = u14.page; await signIn(t1, 'op.two');
    const closes = [], settlesTwo = [];
    await t1.route('**/api/register/shifts/close/*/settle', r => { settlesTwo.push(r.request().url().split('/close/')[1].split('/')[0]); return r.continue(); });
    const lose = { mode: null };
    await t1.route('**/api/register/shifts/close', async r => {
      closes.push(r.request().postDataJSON());
      if (lose.mode === 'answer') { await r.fetch().catch(() => null); return r.abort('connectionreset'); }
      if (lose.mode === 'request') return r.abort('connectionreset');
      return r.continue();
    });
    const pressClose = async () => { await t1.getByRole('button', { name: 'Close my shift' }).click(); await t1.getByRole('button', { name: 'Confirm handover', exact: true }).click(); };
    // (a) answer lost
    await startShift(t1, { station: 'GDC-CAST', shift: 'C', date: D2, machines: [M['SYN-G1']] });
    const gdcStint = (await openTwo() || {}).id;
    await closeMyShift(t1); lose.mode = 'answer'; await pressClose();
    const aLost = await toastLike(t1, /No answer from the server/, 15000); lose.mode = null;
    const aMark = await markTwo(t1);
    await t1.waitForSelector('#app:not([hidden]) h2', { timeout: 15000 }); await settle(t1);
    await startShift(t1, { station: 'MC-LINE', shift: 'C', date: D2, machines: [M['SYN-M1']] });
    const cncStint = (await openTwo() || {}).id;
    // The GDC Close's answer is still unknown while the operator works in CNC. Since the handover is scoped to the shop being closed
    // (83df15b), the GDC Close's mark does not hold a CNC entry: the CNC Save goes through (even with the tablet unable to record a
    // Close outcome), the GDC mark stays for its own settlement below, and the CNC shift stays open. (R52: B14's check expected
    // this Save to be refused under the GDC mark, which the shop-scoped handover no longer does.)
    const cncForm = await newPage(u14); await signIn(cncForm, 'op.two');
    await fillReject(cncForm, { machine: M['SYN-M1'], category: 'MR', defect: 'CHATTERING', qty: 3, model: 'SYN-MODEL-A' });
    await breakWrites(cncForm);
    await cncForm.locator('#app form button[type=submit]').click();
    const cncSaved = await sent(cncForm).then(() => true, () => false);
    const scoped = await formMsg(cncForm);
    check('B14 + shop-scoped handover: a CNC Save while the GDC Close has no answer is saved and sent for CNC; the GDC Close keeps its mark and the CNC shift stays open',
      cncSaved && !/not saved/i.test(scoped) && (await openTwo())?.id === cncStint && (await markTwo(t1))?.token === aMark.token,
      `saved and sent ${cncSaved}; form message "${scoped}"; CNC stint open ${(await openTwo())?.id === cncStint}; GDC mark kept ${(await markTwo(t1))?.token === (aMark && aMark.token)}`);
    await cncForm.close();
    await closeMyShift(t1);
    const n0 = closes.length, s0 = settlesTwo.length;
    await pressClose();
    const aEarlier = await toastLike(t1, /earlier Close on this tablet .* it was done/, 15000);
    // the handover screen is drawn again once the earlier Close is settled: its "no answer yet" card must be gone
    const aCardGone = await t1.waitForFunction(() => !document.getElementById('closePending') && /Hand over \/ close my shift/i.test((document.querySelector('#app h2') || {}).textContent || ''), null, { timeout: 15000 }).then(() => true, () => false);
    await settle(t1);
    // R52 (Fable UI/UX F01, F02): the outcome stays on the handover card beside the button (not only a 5-second toast), and names the
    // earlier Close's shop and the station of the shift that is still open
    const aNote = await t1.locator('#closeNote').innerText().catch(() => '');
    check('R52 UI/UX: the earlier Close\'s outcome stays on the handover card and names its shop (not a number) and the station still open',
      /earlier Close on this tablet \((?!\d+,)[^,]+, .* it was done\. Your shift at Machining line is still open/.test(aNote), `card note "${aNote}"`);
    const aAfter = { posts: closes.length - n0, settles: settlesTwo.slice(s0), mark: await markTwo(t1), open: await openTwo(), cardGone: aCardGone };
    await shot(t1, '76_b14_h1_earlier_close_settled_after_shop_change', 'tablet', 'B14 (Astra H1, trial T28h): the GDC Close\'s answer was lost; the operator then started at MC-LINE (another shop) and pressed "Close my shift". The earlier Close was not sent again for this shop: it was settled by its number with its own shop, day and shift ("it was done"), and this shift stays open until "Close my shift" is pressed again.', { keepToast: true });
    await t1.waitForSelector('h2:text("Hand over / close my shift")', { timeout: 15000 }).catch(() => { }); await settle(t1);
    const n1 = closes.length; await pressClose();
    const aClosed = await toastLike(t1, /Your shift is closed/, 15000);
    const aNew = closes[n1], aSrv = aMark ? (await call(twoTok, 'POST', `/api/register/shifts/close/${aMark.token}/settle`, { cancel: false })).body : {};
    const aOpenEnd = await openTwo();
    const h1a = !!aMark && aMark.shopId === GDC && aMark.visit === gdcStint && aLost && aEarlier && aAfter.posts === 0 && aAfter.settles.length === 1 && aAfter.settles[0] === aMark.token && !aAfter.mark && aAfter.cardGone && !!aAfter.open && aAfter.open.id === cncStint
      && aClosed && !!aNew && aNew.closeId !== aMark.token && aNew.shopId === CNC && aNew.attendanceId === cncStint && aNew.app === CUR_APP && !aOpenEnd && aSrv.outcome === 'Closed' && aSrv.shopId === GDC && aSrv.attendanceId === gdcStint;
    check('B14 H1 (T28h a): a GDC Close whose answer was lost, then a Close at MC-LINE (another shop): the earlier Close is not sent again for the new shop; it is settled by its number with its own shop (done), said, and a new Close (new number, CNC stint, current app) closes the CNC shift',
      h1a, `lost Close: toast ${aLost}, mark ${aMark && aMark.token} shop ${aMark && aMark.shopId} stint ${aMark && aMark.visit === gdcStint}; first press at CNC: close requests ${aAfter.posts}, settles ${aAfter.settles.length} (${aAfter.settles[0] === (aMark && aMark.token) ? 'its own number' : 'other'}), toast ${aEarlier}, mark left ${!!aAfter.mark}, its card gone ${aAfter.cardGone}, CNC stint open ${!!aAfter.open && aAfter.open.id === cncStint}; second press: toast ${aClosed}, new number ${!!aNew && aNew.closeId !== (aMark && aMark.token)}, shop ${aNew && aNew.shopId}, stint ${aNew && aNew.attendanceId === cncStint}, app ${aNew && aNew.app}, open after ${!!aOpenEnd}; server on the first number: ${aSrv.outcome} shop ${aSrv.shopId}`);
    // (b) the Close never reached the server
    await t1.waitForSelector('#app:not([hidden]) h2', { timeout: 15000 }); await settle(t1);
    await startShift(t1, { station: 'GDC-CAST', shift: 'C', date: D2, machines: [M['SYN-G1']] });
    const gdc2 = (await openTwo() || {}).id;
    await closeMyShift(t1); lose.mode = 'request'; await pressClose();
    const bLost = await toastLike(t1, /No answer from the server/, 15000); lose.mode = null;
    const bMark = await markTwo(t1);
    await t1.getByRole('button', { name: 'Back' }).click().catch(() => { }); await settle(t1);
    await startShift(t1, { station: 'MC-LINE', shift: 'C', date: D2, machines: [M['SYN-M1']] });
    const cnc2 = (await openTwo() || {}).id;
    await closeMyShift(t1);
    // The pending result and cancellation each redraw handover. The toast
    // precedes the first redraw, so capture each outgoing card separately.
    const beforePending = await t1.locator('[data-close-guard=close]').elementHandle();
    const n2 = closes.length; await pressClose();
    const bPending = await toastLike(t1, /earlier Close of your shift has no answer from the server yet/, 15000);
    await t1.waitForFunction(old => !old.isConnected, beforePending, { timeout: 15000 });
    await t1.locator('#closePending').waitFor({ state: 'visible', timeout: 15000 });
    const bAfter = { posts: closes.length - n2, mark: await markTwo(t1) };
    const oldClose = await t1.locator('[data-close-guard=close]').elementHandle();
    await t1.getByRole('button', { name: 'Cancel the Close' }).click(); await t1.waitForSelector('#dlg[open]'); await t1.click('#dlgOk');
    const bCancelled = await toastLike(t1, /Close cancelled for/, 15000);
    await t1.waitForSelector('h2:text("Hand over / close my shift")', { timeout: 15000 }).catch(() => { }); await settle(t1);
    // Cancellation redraws handover asynchronously. Wait for the replacement button.
    await t1.waitForFunction(old => !old.isConnected, oldClose, { timeout: 15000 });
    const n3 = closes.length; await pressClose();
    const bClosed = await toastLike(t1, /Your shift is closed/, 15000);
    const bNew = closes[n3], bSrv = bMark ? (await call(twoTok, 'POST', `/api/register/shifts/close/${bMark.token}/settle`, { cancel: false })).body.outcome : null;
    check('B14 H1 (T28h b): a GDC Close that never reached the server, then a Close at MC-LINE: nothing is sent for the new shop and the earlier Close keeps its mark ("no answer yet"); Cancel the Close settles it (cancelled on the server), then a new Close closes the CNC shift',
      !!bMark && bMark.visit === gdc2 && bLost && bPending && bAfter.posts === 0 && !!bAfter.mark && bAfter.mark.token === bMark.token && bCancelled && bClosed && !!bNew && bNew.closeId !== bMark.token && bNew.shopId === CNC && bNew.attendanceId === cnc2 && bSrv === 'Cancelled' && !(await openTwo()),
      `lost Close ${bLost}, mark ${bMark && bMark.token}; press at CNC: toast ${bPending}, close requests ${bAfter.posts}, mark kept ${!!bAfter.mark && bAfter.mark.token === (bMark && bMark.token)}; cancel ${bCancelled}; new Close ${bClosed} (shop ${bNew && bNew.shopId}, stint ${bNew && bNew.attendanceId === cnc2}); server on the first number ${bSrv}`);

    // B14 M3 (T27h): another window holds the queue at version 6 and does not let go (a frozen or older tab). B14 waits a few seconds,
    // then says what to do (close the other windows, reopen, keep the site's data); "About this tablet" answers instead of waiting. When the
    // other window lets go, the queue opens on its own: version 7, its entry held for checking, and the note goes.
    const u14b = await actor(browser, 'op.gdc (B14 blocked upgrade)', 'tablet'); actors.push(u14b);
    const holdP = u14b.page; await holdP.goto(BASE + '/register/manifest.webmanifest');
    const K6 = crypto.randomUUID();
    const heldV = await holdP.evaluate(r => new Promise(res => {
      const o = indexedDB.open('qr-register', 6);
      o.onupgradeneeded = () => { const db = o.result, s = db.createObjectStore('outbox', { keyPath: 'id' }); s.createIndex('owner', 'owner', { unique: false }); db.createObjectStore('context', { keyPath: 'owner' }); db.createObjectStore('closing', { keyPath: 'owner' }); };
      o.onsuccess = () => { const db = o.result; window.__held = db; const t = db.transaction('outbox', 'readwrite'); t.objectStore('outbox').put(r); t.oncomplete = () => res(db.version); t.onerror = () => res(null); };
      o.onerror = () => res(null);
    }), rec(K6, 'SYN-B14-HELD6', { state: 'saved', attempts: 0, lastError: null, code: null, origin: 13 }));
    const pb = await newPage(u14b); const tb0 = Date.now();
    await pb.goto(BASE + '/register/');
    const noteShown = await pb.waitForSelector('#dbBlocked', { timeout: 15000 }).then(() => true, () => false);
    const noteMs = Date.now() - tb0, noteText = await pb.locator('#dbBlocked').innerText().catch(() => '');
    // R53 (Fable UI/UX F03): the note itself, readable, before "About this tablet" is opened over it
    await pb.waitForFunction(() => /still waiting to open/.test((document.getElementById('dbBlocked') || {}).textContent || ''), null, { timeout: 15000 }).catch(() => { });
    await shot(pb, '77a_b14_m3_upgrade_held_note', 'tablet', 'R53 (Fable UI/UX F03): the note shown while another register window holds the saved entries: three numbered steps (close the other windows, reopen and try again, do not clear the site\'s data) and a Try again button.');
    const tp0 = Date.now(); await pb.click('#about'); const panelOk = await pb.waitForSelector('#inventory', { timeout: 15000 }).then(() => true, () => false);
    const panelMs = Date.now() - tp0, bPanel = await pb.locator('#dlg').innerText().catch(() => '');
    await shot(pb, '77_b14_m3_upgrade_held_by_another_window', 'tablet', 'B14 (Astra M3, trial T27h): another window of the register holds the tablet\'s queue at version 6 and does not let go. After a few seconds the register says so: close the other windows, reopen the register and try again, and do not clear the site\'s data. "About this tablet" answers at once: the entries are not open yet.');
    await pb.click('#dlgOk').catch(() => { });
    await holdP.evaluate(() => window.__held.close());
    const noteGone = await pb.waitForSelector('#dbBlocked', { state: 'detached', timeout: 15000 }).then(() => true, () => false);
    const vAfter = await dbVersion(holdP), h6 = (await queue(holdP)).find(x => x.id === K6);
    check('B14 M3 (T27h): an upgrade held by another window: after a bounded wait the register says to close the other windows, reopen and retry, and to keep the site\'s data; This tablet answers instead of waiting; when the window lets go the queue opens (version 7) with its entry held, and the note goes',
      heldV === 6 && noteShown && noteMs < 12000 && /still waiting to open/.test(noteText) && /do not clear the browser's data/i.test(noteText) && panelOk && panelMs < 10000 && /Waiting for the saved entries to open/.test(bPanel)
        && /Tablet database\s*Waiting for the tablet database to open/.test(bPanel) && /once the saved entries open/.test(bPanel) && !/Could not read the held entries|Not reported by this browser\s*Opens/.test(bPanel)
        && noteGone && vAfter === CUR_DB && !!h6 && h6.held === 'inherited' && h6.inheritedFrom === 6,
      `held at ${heldV}; note after ${noteMs} ms ${noteShown}: "${noteText.replace(/\s+/g, ' ').slice(0, 80)}"; panel in ${panelMs} ms ${panelOk}, says not open yet ${/Not open yet/.test(bPanel)}, database row held ${/Tablet database\s*Not open yet/.test(bPanel)}, inventory waits ${/once the other window/.test(bPanel)}; after the window let go: note gone ${noteGone}, database ${vAfter}, entry held ${h6 && h6.held} from ${h6 && h6.inheritedFrom}`);

    // B14 H2, M2, L1 (T27g): the offline app is checked file by file against the hashes of this build. On a fresh tablet: (a) a file that
    // arrives empty (200), (b) a download cut off by the proxy, (c) a proxy's stale copy of a file from the previous build: each time the
    // worker is not installed, the file and the reason are recorded and told, and nothing is kept. (d) "Repair the offline app" installs it
    // (files downloaded one at a time); the saved entries are untouched. (e) An offline reload opens from it. (f) A saved file damaged on
    // the tablet: "Offline app incomplete — 13 of 14 files saved", the file named; Repair makes it whole again, entries untouched.
    const u14sw = await actor(browser, 'op.gdc (B14 offline app)', 'tablet', { sw: true }); actors.push(u14sw);
    {
      const cx = u14sw.ctx, px = u14sw.page;
      const fromWorker = r => !!r.request().serviceWorker();
      const statusOf = () => px.evaluate(async u => { try { const r = await (await caches.open('qr-status')).match(u); return r ? await r.json() : null; } catch { return null; } }, BASE + '/register/__install-status');
      const waitStatus = async pred => { let s = null; for (let i = 0; i < 60; i++) { s = await statusOf(); if (pred(s)) break; await px.waitForTimeout(500); } return s; };
      const regOf = () => px.evaluate(async () => { const r = await navigator.serviceWorker.getRegistration(); return { controller: !!navigator.serviceWorker.controller, active: !!(r && r.active) }; });
      const panelOf = async () => { await px.click('#about'); await px.waitForSelector('#inventory', { timeout: 15000 }).catch(() => { }); return px.locator('#dlg').innerText().catch(() => ''); };
      const b13reg = gitFile('8e1d13c', 'src/Quality.Api/wwwroot/register/b13/register.js');
      const cases = [
        ['empty', `**/register/${CUR_DIR}/outbox.js`, r => fromWorker(r) ? r.fulfill({ status: 200, contentType: 'text/javascript', body: '' }) : r.continue()],
        ['network', `**/register/${CUR_DIR}/register.js`, r => fromWorker(r) ? r.abort('connectionreset') : r.continue()],
        ['differs', `**/register/${CUR_DIR}/register.js`, r => fromWorker(r) ? r.fulfill({ status: 200, contentType: 'text/javascript', body: b13reg || '/* stale */' }) : r.continue()],
      ];
      const got = [];
      for (const [code, url, h] of cases) {
        await cx.route(url, h);
        if (!got.length) { await px.goto(BASE + '/register/'); await px.waitForSelector('#loginForm'); } else { await px.reload(); await px.waitForSelector('#loginForm', { timeout: 20000 }); }
        const told = await toastLike(px, /was not saved: file/, 15000);
        const s = await waitStatus(x => x && x.ok === false && x.code === code);
        got.push({ code, told, s, reg: await regOf() });
        await cx.unroute(url, h);
      }
      const panelA = await panelOf();
      await shot(px, '78_b14_h2_offline_app_refused_file_named', 'tablet', 'B14 (Astra H2, trial T27g): a fresh tablet behind a proxy that served the previous build\'s copy of b14/register.js. The offline app was not installed (nothing of it is kept): "About this tablet" names the file and why, and offers "Repair the offline app".');
      await px.click('#dlgOk').catch(() => { });
      // (d) repair, one file at a time; an entry saved on the tablet stays as it is
      await signIn(px, 'op.gdc'); await settle(px);
      const KS = crypto.randomUUID(); await put(px, rec(KS, 'SYN-B14-KEEP'));
      let inflight = 0, maxIn = 0, swGets = 0;
      const isBundle = u => { const p = new URL(u).pathname; return p.startsWith('/register/') || p.startsWith('/dashboard/icons/'); };
      const meter = async r => { if (!fromWorker(r)) return r.continue(); swGets++; inflight++; maxIn = Math.max(maxIn, inflight); try { const resp = await r.fetch(); await new Promise(z => setTimeout(z, 40)); await r.fulfill({ response: resp }); } finally { inflight--; } };
      await cx.route(isBundle, meter);
      await panelOf();
      await px.click('#repairOffline');
      const repaired1 = await px.waitForFunction(() => /The offline app is saved: version/.test((document.querySelector('#dlg p[role=status]') || {}).textContent || ''), null, { timeout: 60000 }).then(() => true, () => false);
      const repairMsg1 = await px.locator('#dlg p[role=status]').innerText().catch(() => '');
      await px.click('#dlgOk').catch(() => { });
      await cx.unroute(isBundle, meter);
      await px.reload(); await px.waitForSelector('#app:not([hidden]) h2', { timeout: 20000 }); await settle(px);
      const wD = await workerOf(px), sD = await statusOf();
      // (e) offline reload
      await cx.setOffline(true);
      await px.reload(); await px.waitForSelector('#app:not([hidden]) h2', { timeout: 20000 }).catch(() => { });
      const offB = await px.evaluate(() => document.documentElement.getAttribute('data-build'));
      const panelE = await panelOf();
      await shot(px, '79_b14_h2_repaired_offline_reload', 'tablet', 'B14 (Astra H2, L1, trial T27g): after "Repair the offline app" the tablet reloaded with the network off. The page comes from the checked bundle, and "About this tablet" says "Yes" only because every file is present and matches this build.');
      await px.click('#dlgOk').catch(() => { });
      await cx.setOffline(false);
      // (f) a saved file damaged on the tablet
      const ver = wD && wD.version;
      await px.evaluate(([v, u]) => caches.open(v).then(c => c.put(u, new Response(''))), [ver, BASE + `/register/${CUR_DIR}/i18n.js`]);
      const panelF = await panelOf();
      await shot(px, '80_b14_l1_offline_app_incomplete', 'tablet', 'B14 (Astra L1, H2, trial T27g): one saved file of the offline app was damaged on the tablet. "About this tablet" says "Offline app incomplete — 13 of 14 files saved" and names the file (never "Yes"); "Repair the offline app" downloads and checks it again.');
      await px.click('#repairOffline');
      const repaired2 = await px.waitForFunction(() => /The offline app is complete again/.test((document.querySelector('#dlg p[role=status]') || {}).textContent || ''), null, { timeout: 60000 }).then(() => true, () => false);
      const repairMsg2 = await px.locator('#dlg p[role=status]').innerText().catch(() => '');
      await px.click('#dlgOk').catch(() => { });
      const wF = await workerOf(px), keep = (await queue(px)).find(x => x.id === KS);
      const named = (g, f) => !!g.s && g.s.ok === false && g.s.file === f && g.s.build === CUR && g.told && !g.reg.controller && !g.reg.active;
      check('B14 H2 (T27g a-c): on a fresh tablet a file that arrives empty, a download cut off by the proxy, or a proxy\'s copy of the previous build\'s file is refused: the offline app is not installed, nothing of it is kept, and the file and reason are recorded, told and shown on This tablet',
        named(got[0], `${CUR_DIR}/outbox.js`) && named(got[1], `${CUR_DIR}/register.js`) && named(got[2], `${CUR_DIR}/register.js`) && /Not yet: the offline app did not finish saving/.test(panelA) && new RegExp(`Did not finish: version ${CUR}, file ${CUR_DIR}/register.js \\(it is not the file of this version\\)`).test(panelA),
        got.map(g => `${g.code}: ${g.s && g.s.file} ${g.s && g.s.code}, told ${g.told}, worker ${g.reg.active}`).join('; ') + `; panel names it ${/Did not finish/.test(panelA)}`);
      check('B14 H2, M2 (T27g d-e): "Repair the offline app" installs it, downloading one file at a time (never two at once), and the saved entry is untouched; an offline reload opens from the checked bundle and This tablet says Yes',
        repaired1 && maxIn === 1 && swGets >= 14 && !!wD && wD.build === CUR && wD.verified === true && wD.saved === wD.total && !!sD && sD.ok === true && offB === CUR && new RegExp(`Yes: version ${CUR} is kept on this tablet, all ${wD.total} files checked`).test(panelE),
        `repair: "${repairMsg1.slice(0, 60)}"; worker downloads ${swGets}, at most ${maxIn} at once; worker ${wD && wD.build} ${wD && wD.saved}/${wD && wD.total} checked ${wD && wD.verified}; offline page ${offB}; panel Yes ${/Yes: version/.test(panelE)}`);
      check('B14 L1, H2 (T27g f): a damaged saved file makes This tablet say "Offline app incomplete — 13 of 14 files saved" with the file named (never Yes); Repair makes it whole again and the saved entries are untouched',
        /Offline app incomplete — 13 of 14 files saved/.test(panelF) && panelF.includes(`missing or damaged: ${CUR_DIR}/i18n.js`) && !/Yes: version/.test(panelF) && repaired2 && /14 of 14 files checked/.test(repairMsg2) && !!wF && wF.verified === true && wF.saved === wF.total && !!keep && keep.payload.remarks === 'SYN-B14-KEEP' && keep.state === 'refused',
        `panel: incomplete ${/Offline app incomplete/.test(panelF)}, names the file ${panelF.includes(CUR_DIR + '/i18n.js')}; repair "${repairMsg2.slice(0, 60)}"; worker ${wF && wF.saved}/${wF && wF.total} checked ${wF && wF.verified}; saved entry kept ${!!keep}`);
    }
    }

    check('screens: no screenshot shows a stray "null", "undefined" or "NaN" line', strays.length === 0, strays.slice(0, 5).join(' | '));
    for (const a of actors) check(`no script errors in the ${a.user} session`, a.errors.length === 0, a.errors.slice(0, 3).join(' | '));
  } catch (e) {
    check('walkthrough ran to the end', false, e.stack || e.message);
    // R52: where each screen stood when the walkthrough stopped (synthetic data only): its heading, buttons and a screenshot
    for (const a of actors) for (const [i, pg] of a.ctx.pages().entries()) {
      try {
        if (pg.isClosed()) continue;
        const where = await pg.evaluate(() => ({ h2: [...document.querySelectorAll('#app h2')].map(h => h.textContent.trim()),
          buttons: [...document.querySelectorAll('#app button')].filter(b => b.offsetParent).map(b => b.textContent.trim()).slice(0, 12),
          notes: [...document.querySelectorAll('.note, .toast, [role=alert]')].filter(n => n.offsetParent).map(n => n.textContent.trim().slice(0, 160)).slice(0, 6) }));
        console.log(`stopped (${a.user}, page ${i + 1}):`, JSON.stringify(where));
        await pg.screenshot({ path: path.join(OUT, `stopped_${a.user.replace(/[^a-z0-9]+/gi, '_')}_${i + 1}.png`) });
      } catch { }
    }
    for (const a of actors) if (a.errors.length) console.log(`page errors (${a.user}):`, a.errors.slice(0, 5).join(' | '));
  } finally {
    await browser.close();
  }
}

if (require.main === module) main().then(() => {
  const failed = results.filter(r => !r.ok);
  fs.writeFileSync(path.join(OUT, 'results.json'), JSON.stringify({ base: BASE, synthetic: true, checks: results, axe: axeRuns, screenshots: shots }, null, 2));
  const lines = results.map(r => `${r.ok ? 'PASS' : 'FAIL'}  ${r.name}${r.detail && !r.ok ? ' — ' + r.detail : ''}`);
  lines.push('', `${results.length - failed.length} of ${results.length} checks passed; ${shots.length} screenshots; axe ${axeSrc ? 'run on ' + axeRuns.length + ' screens' : 'NOT run (no axe.min.js given)'}.`);
  fs.writeFileSync(path.join(OUT, 'summary.txt'), lines.join('\n') + '\n');
  const md = ['# Register walkthrough screenshots (synthetic data only)', '', 'Every figure, name and code in these screenshots is synthetic (`Register:SyntheticData=true`, accounts and machines from `seed.js`).', '',
    '| Screenshot | Width | What it shows |', '|---|---|---|', ...shots.map(s => `| [${s.file}](screenshots/${s.file}) | ${s.view} | ${s.desc} |`)];
  fs.writeFileSync(path.join(OUT, 'screenshots.md'), md.join('\n') + '\n');
  console.log(lines.at(-1));
  process.exit(failed.length ? 1 : 0);
});
// Astra R82 (eleventh review) L2: the approval helpers, for the deadline check in r82_workflow.js
module.exports = { dialogOk, approveAll, approveQueue, byDeadline, listBy, qmFilter };
