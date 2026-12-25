// R77 (Astra R76 rehearsal table, "isolated synthetic rehearsal with ApprovalLevels=2"): the failed-migration and page-52
// confirmation cases through the REAL screens and API, on fresh test databases of their own (run.sh: QRR77_*, since R78), with two approval levels and the
// review rows read one booking per page (run.sh restarts the API with Register:ApprovalLevels = 2 and
// Register:ReviewRows:RowPage = 1 for this phase). SYNTHETIC data only (its own model, users and bookings); NEVER point it at a
// plant server.
//   node r77_rehearsal.js <baseUrl> <outDir>
// Page 52: the Section Incharge opens a row of 52 bookings, reads it to page 52, chooses the first and the 52nd, presses Refresh and
//   confirms. The dialog the signer saw (count, wheels, members) is written beside the decisions the server stored.
// Failed migration: a lost rework result kept as R75 kept it during a carried-over check ({ oc: 4 }, `check`, `upg`, no `lo`), with
//   the tablet's storage capped at that record's length (the takeover fits) and two characters below it (nothing fits). Two checks:
//   never "Send the same result again", one POST attempted (it never reached the server), nothing stored.
// Writes <outDir>/r77_rehearsal.json and <outDir>/screenshots/r77_rehearsal_*.jpg; exits 1 on a failure.
'use strict';
const R77M = 'SYN-MODEL-R77';
const fs = require('fs'), path = require('path');
const { chromium } = require('playwright');
const { call, login, ok, PW } = require('./seed');

const BASE = process.argv[2] || 'http://127.0.0.1:5091';
const OUT = process.argv[3] || 'register-e2e';
const SHOTS = path.join(OUT, 'screenshots');
fs.mkdirSync(SHOTS, { recursive: true });
const VIEW = { tablet: { width: 800, height: 1280 }, desktop: { width: 1440, height: 900 } };
const OC = 'qr-reg-outcome-pending:';
const NOT_VISIBLE = 'No result is visible yet. Check again.';
const LOOKUP_ONLY = 'This result was being checked in an earlier register version when this tablet was updated, and that check may have kept it for the HOD. It can only be checked, never sent again. If nothing is recorded on it, the HOD reconciles it.';
const results = [], shots = [];
const check = (name, good, detail = '') => { results.push({ name, ok: !!good, detail: String(detail || '') }); console.log(`${good ? 'PASS' : 'FAIL'}  ${name}${detail ? ' — ' + detail : ''}`); return !!good; };
const PEOPLE = [
  { employeeCode: 'SYN77M', username: 'op77.mc', displayName: 'Synthetic Maker R77', role: 'QualityInspector', shops: ['CNC'], stations: ['MC-LINE'] },
  { employeeCode: 'SYN77Q', username: 'qm77.a', displayName: 'Synthetic Section Incharge R77', role: 'Supervisor', shops: ['CNC'] },
];

async function settle(page) { await page.waitForLoadState('networkidle').catch(() => { }); await page.waitForTimeout(200); }
async function signIn(page, user) {
  await page.goto(BASE + '/register/');
  await page.waitForSelector('#loginForm');
  await page.fill('#user', user); await page.fill('#pass', PW);
  await page.click('#loginForm button[type=submit]');
  await page.waitForSelector('#app:not([hidden]) h2'); await settle(page);
}
async function shot(page, name, desc) {
  await page.evaluate(() => { const t = document.getElementById('toast'); if (t) t.hidden = true; document.querySelectorAll('.brand-logo').forEach(i => { i.style.visibility = 'hidden'; }); });
  const file = `r77_rehearsal_${name}.jpg`;
  await page.screenshot({ path: path.join(SHOTS, file), fullPage: false, type: 'jpeg', quality: 82 });
  shots.push({ file, desc });
}
async function until(page, fn, what, ms = 10000) {
  const end = Date.now() + ms;
  for (; ;) { if (await fn()) return true; if (Date.now() > end) throw new Error('timed out: ' + what); await page.waitForTimeout(100); }
}
const said = async loc => (await loc.innerText()).replace(/\s+/g, ' ').trim();
const kept = page => page.evaluate(p => Object.fromEntries(Object.keys(localStorage).filter(k => k.startsWith(p)).map(k => [k, localStorage.getItem(k)])), OC);

(async () => {
  const addDays = (d, n) => new Date(Date.parse(d + 'T00:00:00Z') + n * 864e5).toISOString().slice(0, 10);
  const pqm = await login('pqm');
  const cal = ok(await call(pqm, 'GET', '/api/reports/calendar'), 'calendar');
  // the day after the current production day (R59's day: a shift starts only on the day before, the day or the day after), on a
  // model of its own, so the rows read here hold this rehearsal's bookings alone
  const day = cal.productionDate;   // R128: a day that has begun; the database is its own
  if (ok(await call(pqm, 'GET', '/api/register/models'), 'models').some(m => m.modelName === R77M))
    throw new Error(`${R77M} already exists: the rehearsal runs on a fresh test database only; stopping before any write`);

  // ---- fixture (writes)
  const admin = await login('admin', 'Synthetic-Admin-2026!');
  const shops = Object.fromEntries(ok(await call(admin, 'GET', '/api/shops'), 'shops').map(s => [s.shopCode, s]));
  for (const u of PEOPLE) {
    const r = await call(admin, 'POST', '/api/admin/users', { employeeCode: u.employeeCode, username: u.username, displayName: u.displayName, role: u.role, password: PW, shopIds: u.shops.map(c => shops[c].id) });
    if (r.status >= 300 && r.status !== 409) ok(r, 'user ' + u.username);
  }
  const ids = Object.fromEntries(ok(await call(admin, 'GET', '/api/admin/users'), 'users').map(u => [u.username, u.id]));
  for (const u of PEOPLE.filter(x => x.stations)) if ((await call(admin, 'PUT', `/api/register/admin/users/${ids[u.username]}/stations`, u.stations)).status !== 204) throw new Error('stations ' + u.username);
  const machines = Object.fromEntries(ok(await call(admin, 'GET', '/api/admin/machines'), 'machines').map(m => [m.machineCode, m.id]));
  ok(await call(admin, 'POST', '/api/register/admin/dies', [{ model: R77M, cavity: 'S1' }]), 'R77 die');
  const model = ok(await call(admin, 'GET', '/api/register/models'), 'models').find(m => m.modelName === R77M);
  const S1 = model.dies.find(d => d.cavityNo === 'S1').id, MC = machines['SYN-M2'];
  const mk = await login('op77.mc'), si = await login('qm77.a');
  let shift = null;
  for (const c of [cal.currentShift, ...cal.shifts.map(x => x.shiftCode).filter(x => x !== cal.currentShift)]) {
    const r = await call(mk, 'POST', '/api/register/shift/start', { stationCode: 'MC-LINE', productionDate: day, shiftCode: c, machineIds: [MC], app: 14 });
    if (r.status === 200) { shift = c; break; }
    if (!(r.status === 409 && r.body && r.body.code === 'shift_final')) throw new Error('op77.mc could not start a shift: ' + r.status + ' ' + JSON.stringify(r.body).slice(0, 200));
  }
  check(`op77.mc starts the shift at MC-LINE (shift ${shift}, ${day})`, !!shift);
  const book = async (kind, payload) => {
    const r = await call(mk, 'POST', '/api/register/submissions', { submissionId: require('crypto').randomUUID(), kind, stationCode: 'MC-LINE', productionDate: day, shiftCode: shift, payload, app: 14 });
    if (r.status !== 201) throw new Error(`booking refused: ${r.status} ${JSON.stringify(r.body).slice(0, 300)}`);
    return r.body.submission.submissionId;
  };
  const mr = [];
  for (let i = 0; i < 52; i++) mr.push(await book('Rejection', { machineId: MC, category: 'MR', detectionStage: 'MC', sourceStage: 'MC', quantity: 1, defect: 'CHATTERING', modelId: model.id, dieId: S1, castingDate: addDays(day, -2), bookingPoint: '3A' }));
  const rework = await book('Rework', { reworkStage: 'G3B4', bookingPoint: '3B', reworkOperation: 'MACHINING', defect: 'Machining fault 1', operations: 1, modelId: model.id });
  check('booked: 52 MR CHATTERING wheels (one punch each) and 1 rework at 3B, on the R77 model', mr.length === 52 && !!rework);

  const report = { synthetic: true, base: BASE, approvalLevels: 2, rowPage: 1, day, shift, model: R77M, bookings: { mr: mr.length, rework: 1 } };
  const browser = await chromium.launch();
  const toReview = async page => {
    await page.locator('nav.tabs button', { hasText: /^To (review|verify)/ }).click(); await settle(page);
    await page.getByLabel('To', { exact: true }).fill(day); await settle(page);
    await page.getByLabel('From', { exact: true }).fill(day); await settle(page);
    await page.getByLabel('Shop').selectOption(String(shops.CNC.id)); await settle(page);
  };
  try {
    // ---- page 52: what the signer saw beside what the server stored
    {
      const ctx = await browser.newContext({ viewport: VIEW.desktop, locale: 'en-IN', timezoneId: 'Asia/Kolkata', serviceWorkers: 'block' });
      const page = await ctx.newPage(); const errors = [];
      page.on('pageerror', e => errors.push(e.message));
      let groups = 0; page.on('request', r => { if (r.method() === 'POST' && /\/api\/register\/decisions\/group$/.test(r.url())) groups++; });
      await signIn(page, 'qm77.a'); await toReview(page);
      await page.getByLabel('Review group').selectOption('MR+CRAM'); await settle(page);
      const row = page.locator('table.summary.rows > tbody > tr', { hasText: R77M }).filter({ hasText: 'CHATTERING' }).first();
      await row.getByRole('button', { name: /Open the bookings of/ }).waitFor({ state: 'visible', timeout: 30000 });
      const headers = (await page.locator('table.summary.rows > thead th').allTextContents()).map(x => x.trim());
      const cells = (await row.locator('td').allInnerTexts()).map(x => x.trim());
      check('the R77 CHATTERING row counts 52 bookings, all pending', cells[headers.indexOf('Total entries')] === '52' && cells[headers.indexOf('Pending')] === '52', cells.join(' | '));
      await row.getByRole('button', { name: /Open the bookings of/ }).click();
      await page.locator('#selStatus').waitFor({ timeout: 10000 });
      const cards = page.locator('#rowDrill li.entry');
      check('the row opens on one booking (Register:ReviewRows:RowPage = 1)', (await cards.count()) === 1, String(await cards.count()));
      for (let n = 1; n < 52; n++) {
        await page.locator('#rowMore').click();
        await until(page, async () => (await cards.count()) === n + 1, `page ${n + 1}`, 20000);
      }
      check('read to page 52: 52 bookings on screen', (await cards.count()) === 52);
      const chosen = [];
      for (const i of [0, 51]) {
        const box = cards.nth(i).locator('.selpick input[type=checkbox]');
        const label = await cards.nth(i).locator('.selpick label').innerText();
        const prefix = (label.match(/Select booking: entry ([0-9a-f]{8})/) || [])[1];
        const id = mr.find(x => x.replace(/-/g, '').startsWith(prefix));
        chosen.push({ page: i + 1, id, label: label.replace(/\s+/g, ' ').trim() });
        await box.check();
      }
      check('the first and the 52nd booking are chosen, each found among the rehearsal\'s own bookings', chosen.every(c => c.id) && chosen[0].id !== chosen[1].id, JSON.stringify(chosen.map(c => c.id)));
      await until(page, async () => /Selected: 2 of 52/.test(await page.locator('#selStatus').innerText()), 'Selected: 2 of 52');
      await page.locator('#rowsRefresh').click(); await settle(page);
      await page.locator('#selConfirm').waitFor({ timeout: 10000 });
      const onScreen = await cards.count();
      report.page52 = { cardsAfterRefresh: onScreen };
      check('after Refresh neither chosen booking is called changed or missing', (await page.locator('ul.stale').count()) === 0 && (await page.locator('#selMissing').count()) === 0, `${onScreen} bookings on screen after Refresh`);
      await until(page, async () => !(await page.locator('#selConfirm').isDisabled()), 'Confirm on');
      await page.locator('#selConfirm').click();
      const dlg = page.locator('#dlg');
      await dlg.getByText(/each at the version shown\./).first().waitFor({ timeout: 5000 });
      const dialogText = await said(dlg);
      const members = (await dlg.locator('ol.members li').allInnerTexts()).map(x => x.replace(/\s+/g, ' ').trim());
      check('the signer sees "2 bookings, 2 wheels, each at the version shown."', (await dlg.getByText('2 bookings, 2 wheels, each at the version shown.', { exact: true }).count()) === 1, dialogText.slice(0, 300));
      check('the signer sees both members, each with its entry, version 1 and its maker', members.length === 2 && members.every(m => / · version 1 · /.test(m) && /booked by Synthetic Maker R77 at /.test(m)), members.join(' | '));
      await shot(page, 'page52_confirmation', 'Section Incharge (two levels, one booking per page): bookings 1 and 52 chosen, Refresh pressed; the confirmation counts 2 bookings, 2 wheels, and names both');
      await dlg.locator('#dlgOk').click();
      await page.locator('#selResult').waitFor({ timeout: 10000 });
      const result = await said(page.locator('#selResult'));
      // what the server stored
      const stored = [];
      for (const id of mr) {
        const v = ok(await call(si, 'GET', `/api/register/submissions/${id}`), 'read ' + id);
        for (const d of (v.submission.decisions || []).filter(d => d.decision === 'Verify')) stored.push({ id, versionNo: d.versionNo, decision: d.decision, decidedBy: d.decidedBy, decidedAt: d.decidedAt, note: d.note, status: v.submission.status });
      }
      report.page52 = { ...report.page52, chosen, signerSaw: { dialogText, members, result }, stored, groupPosts: groups };
      check('stored: exactly the two chosen bookings are verified, at version 1, by qm77.a', stored.length === 2 && stored.every(s => s.versionNo === 1 && s.decidedBy === ids['qm77.a'])
        && stored.map(s => s.id).sort().join() === chosen.map(c => c.id).sort().join(), JSON.stringify(stored).slice(0, 400));
      check('one group was sent', groups === 1, String(groups));
      check('the result line says the group was recorded', /recorded|Verified|verified/.test(result), result);
      check('no script errors in the page-52 session', errors.length === 0, errors.join(' | '));
      await ctx.close();
    }

    // ---- failed migration: an R75 press with a carried-over check, storage capped
    report.migration = [];
    for (const room of ['takeover fits', 'nothing fits']) {
      const ctx = await browser.newContext({ viewport: VIEW.tablet, locale: 'en-IN', timezoneId: 'Asia/Kolkata', serviceWorkers: 'block' });
      await ctx.addInitScript(() => {
        const set = Storage.prototype.setItem, get = Storage.prototype.getItem;
        Storage.prototype.setItem = function (k, v) {
          const cap = Number(get.call(this, '__r77cap') || 0);
          if (cap && String(k).startsWith('qr-reg-outcome-pending:') && String(v).length > cap) throw new DOMException('Synthetic: storage full', 'QuotaExceededError');
          return set.call(this, k, v);
        };
      });
      const page = await ctx.newPage(); const errors = [];
      page.on('pageerror', e => errors.push(e.message));
      let posts = 0, gets = 0;
      page.on('request', r => { if (r.method() === 'GET' && r.url().includes(`/api/register/submissions/${rework}`)) gets++; });
      // the reply is lost: the POST is cut before it reaches the server
      await page.route('**/api/register/submissions/*/decision', route => { posts++; return route.abort('failed'); });
      await signIn(page, 'qm77.a'); await toReview(page);
      const sec = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) });
      await sec.waitFor({ timeout: 10000 });
      const item = sec.locator('li.entry', { hasText: 'Machining fault 1' }).first();
      await item.getByRole('button', { name: 'Rework PASS', exact: true }).click();
      await page.locator('#dlgOk').click();
      await page.locator('#dlg').getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 10000 });
      const keys = Object.keys(await kept(page));
      check(`${room}: the lost result is kept on the tablet under one key`, keys.length === 1, keys.join(', '));
      const key = keys[0];
      const r75 = await page.evaluate(k => {
        const p = JSON.parse(localStorage.getItem(k)).press; delete p.lo; p.check = 'c'.repeat(32); p.upg = true;
        const t = JSON.stringify({ oc: 4, press: p }); localStorage.setItem(k, t); return t;
      }, key);
      const cap = room === 'takeover fits' ? r75.length : r75.length - 2;
      await page.evaluate(c => localStorage.setItem('__r77cap', String(c)), cap);
      await page.reload(); await settle(page);
      if (await page.locator('#loginForm').isVisible()) await signIn(page, 'qm77.a');
      await page.waitForTimeout(800);
      const afterLoad = (await kept(page))[key];
      check(`${room}: the migration could not be kept, so the original bytes stay`, afterLoad === r75, `${(afterLoad || '').length}/${cap}`);
      const rounds = [];
      for (const round of [1, 2]) {
        const g0 = gets;
        await page.locator('#ocBanner').getByRole('button', { name: 'Check the stored decision' }).first().click();
        const dlg = page.locator('#dlg');
        await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 10000 });
        await page.waitForTimeout(300);
        const text = (await kept(page))[key];
        const sendAgain = await dlg.getByRole('button', { name: 'Send the same result again' }).count();
        const lookupOnly = await dlg.getByText(LOOKUP_ONLY).count();
        const rec = text ? JSON.parse(text) : null, p = rec && (rec.press || rec);
        rounds.push({ round, gets: gets - g0, keptBytes: text ? text.length : 0, cap, format: rec && rec.oc, lo: p && p.lo === true, check: p && p.check !== undefined, sendAgain, lookupOnly, said: (await said(dlg)).slice(0, 300) });
        check(`${room} check ${round}: never "Send the same result again"`, sendAgain === 0);
        if (room === 'takeover fits') {
          check(`${room} check ${round}: rewritten in this build's format, still lookup-only, its own check marker cleared`, rec && rec.oc === 5 && p.lo === true && p.check === undefined, text);
          check(`${room} check ${round}: the dialog says it can only be checked`, lookupOnly === 1);
          if (round === 1) await shot(page, 'migration_lookup_only', 'Section Incharge tablet (two levels): an R75 press with a carried-over check, storage capped at its length; the check keeps it lookup-only, no Send again');
        } else check(`${room} check ${round}: nothing fits, so the original bytes stay exactly`, text === r75, `${(text || '').length}/${cap}`);
        await page.locator('#dlgOk').click(); await settle(page);
      }
      const v = ok(await call(si, 'GET', `/api/register/submissions/${rework}`), 'read rework');
      const outcomes = (v.submission.decisions || []).filter(d => d.decision === 'ReworkPass' || d.decision === 'ReworkFail');
      check(`${room}: one POST attempted (it never reached the server), none after`, posts === 1, String(posts));
      check(`${room}: the server stores no result for the rework booking`, outcomes.length === 0, JSON.stringify(outcomes));
      check(`${room}: no script errors`, errors.length === 0, errors.join(' | '));
      report.migration.push({ room, cap, r75Bytes: r75.length, postsAttempted: posts, storedOutcomes: outcomes.length, rounds });
      await ctx.close();
    }
  } finally { await browser.close(); }
  const bad = results.filter(r => !r.ok).length;
  // R78 (Astra R77 L2): the database the rehearsal ran on (its own, not the walkthrough's or the R59 screens')
  fs.writeFileSync(path.join(OUT, 'r77_rehearsal.json'), JSON.stringify({ database: process.env.R77_DATABASE || null, ...report, checks: results, screenshots: shots }, null, 2));
  console.log(`r77_rehearsal: ${results.length - bad} of ${results.length} checks pass`);
  process.exitCode = bad ? 1 : 0;
})().catch(e => { console.error(e); process.exitCode = 1; });
