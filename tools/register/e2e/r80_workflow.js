// R80 (the owner's review of R79): the tablet's part. Loopback API answers only (no database); every name, number and figure is
// synthetic. Run alone (node tools/register/e2e/r80_workflow.js [check ...]). With R6X_SHOTS=<dir> the new tablet states are saved
// as r80_*_tablet.jpg (1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its wwwroot), as
// the before/after run against the R79 tablet code does.
// Each check is one of:
//   q1_bounds_in_confirmation      1: a chosen booking whose quantity is above the server's bound (a transfer of 100000, a rejection
//                                  of 100000 wheels, a rework of 100000 operations, a production count of 100000, a WIP count of
//                                  1000000) or a leak test with no casting date keeps Confirm off and sends nothing; the largest
//                                  values the server takes (99999; a WIP count of 999999) and a leak test with its casting date are
//                                  confirmable. R79 confirmed a transfer of 100000 (posInt went to 2147483647) and a leak test
//                                  with no casting date
//   q1_form_bounds                 1: the operator's form refuses a transfer of 100000 before Save: the browser's check (the input's
//                                  max) stops it, and where the browser does not check, the tablet's own check says "Enter a number
//                                  of 99999 or less." (a WIP count: 999999, its input's max now 999999 as on the server, was 99999);
//                                  nothing is kept or sent. 99999 is sent
//   q2_range_31_days               2: the review range is up to 31 days counting both ends: choosing a From 40 days before To moves
//                                  To to From + 30 and says so; the summary is asked for 31 days, never 32. R79 asked for 41 days and
//                                  the server (before R80) took 32
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H74 } = require('./r74_workflow.js');
const R75 = require('./r75_workflow.js');
const { until } = H;
const { rowEntry, gid, selStatus } = H74;
const { pagedRows, openRow, said } = R75.helpers;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  fs.mkdirSync(dir, { recursive: true });
  await page.screenshot({ path: path.join(dir, `r80_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: false });
};
const MISSING = /could not be shown in full/;
const choose = async (page, n) => page.getByLabel(new RegExp('Select booking: entry ' + gid(n).slice(0, 8))).check();
const rej = H.rej;
const KINDS = {
  LeakTest: { unit: 'entries', defect: 'Leak test Fail' }, Production: { unit: 'entries', defect: 'Production count' }, Transfer: { unit: 'entries', defect: 'Transfer' },
  WipCount: { unit: 'entries', defect: 'WIP count' }, Rework: { unit: 'operations', defect: 'Synthetic fault' }, Rejection: { unit: 'wheels', defect: 'Synthetic Defect A' },
};
const leak = (x = {}) => ({ wheelId: 'SYN-W-0001', castingDate: H.date, leakResult: 'Fail', machineId: 1, modelId: 1, ...x });
const move = q => ({ direction: 'Transfer', fromLocation: 'MC', toLocation: 'PT', quantity: q, modelId: 1 });
const rework = n => ({ reworkStage: 'G3B4', bookingPoint: '3B', reworkOperation: 'MACHINING', defect: 'Synthetic fault', operations: n, modelId: 1 });

/** 1: the server's bounds in the confirmation of chosen bookings. */
async function q1_bounds_in_confirmation(browser, base) {
  const noDate = leak(); delete noDate.castingDate;
  const cases = [
    ['transfer of 99999', 'Transfer', move(99999), 1, true],
    ['transfer of 100000', 'Transfer', move(100000), 1, false],
    ['rejection of 99999 wheels', 'Rejection', { ...rej('Synthetic Defect A'), quantity: 99999 }, 99999, true],
    ['rejection of 100000 wheels', 'Rejection', { ...rej('Synthetic Defect A'), quantity: 100000 }, 100000, false],
    ['rework of 99999 operations', 'Rework', rework(99999), 99999, true],
    ['rework of 100000 operations', 'Rework', rework(100000), 100000, false],
    ['production of 99999', 'Production', { machineId: 1, produced: 99999, modelId: 1 }, 1, true],
    ['production of 100000', 'Production', { machineId: 1, produced: 100000, modelId: 1 }, 1, false],
    ['WIP count of 999999', 'WipCount', { wipLocation: 'HT', wipBoundary: 'Closing', countedQuantity: 999999, modelId: 1 }, 1, true],
    ['WIP count of 1000000', 'WipCount', { wipLocation: 'HT', wipBoundary: 'Closing', countedQuantity: 1000000, modelId: 1 }, 1, false],
    ['leak test with its casting date', 'LeakTest', leak(), 1, true],
    ['leak test with no casting date', 'LeakTest', noDate, 1, false],
    ['leak test with casting date "soon"', 'LeakTest', leak({ castingDate: 'soon' }), 1, false],
  ];
  const wrong = [];
  for (const [name, kind, payload, qty, ok] of cases) {
    const good = (cases.find(c => c[1] === kind && c[4]) || [])[2];
    const list = () => [1, 2, 3].map(n => rowEntry(n, 'Submitted', 1, { payload: n === 2 ? payload : good, quantity: n === 2 ? qty : (kind === 'Rejection' || kind === 'Rework' ? 99999 : 1) }));
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { extra: { kind, category: kind === 'Rejection' ? 'MR' : null, ...KINDS[kind] } });
    try {
      await openRow(page);
      await choose(page, 2);
      await until(page, async () => /Selected: 1 of 3/.test(await selStatus(page)), 'booking 2 chosen');
      const off = await page.locator('#selConfirm').isDisabled();
      const text = await said(page.locator('#rowDrill'));
      console.log(`  r80 1 ${name}: Confirm ${off ? 'off' : 'on'}${MISSING.test(text) ? ', said: could not be shown in full' : ''}`);
      if (name === 'transfer of 100000') await shot(page, 'q1_transfer_100000');
      if (!ok && !off) { wrong.push(name); continue; }
      if (ok) {
        assert.equal(off, false, name + ': a booking within the server\'s bounds is confirmable');
        await page.locator('#selConfirm').click();
        await page.locator('#dlg').getByText('Exactly these 1 bookings are decided', { exact: false }).waitFor({ timeout: 3000 });
        await page.locator('#dlgCancel').click();
      } else {
        assert.match(text, MISSING, name + ': said as not shown in full');
      }
      assert.equal(st.groups.length, 0, name + ': nothing sent');
      assert.deepEqual(st.errors, [], name + ': no page error');
    } finally { await context.close(); }
  }
  assert.deepEqual(wrong, [], 'confirmable although outside the server\'s bounds');
}

/** 1: the operator's form says the bound before Save. */
async function q1_form_bounds(browser, base) {
  const st = { errors: [] };
  const station = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Transfer', 'WipCount'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
  const { context, page } = await H.makerPage(browser, base, st, { stations: [station], submit: () => null });
  try {
    const form = page.locator('#app form');
    const open = async label => { await page.locator('.actions button', { hasText: new RegExp(`^${label.replace(/[/]/g, '\\/')}$`) }).click(); await page.waitForSelector('form h2'); };
    const save = () => form.locator('button[type=submit]').click();
    const posts = () => st.posts.filter(p => p.path.endsWith('/submissions')).length;
    await open('Transfer / return');
    await form.locator('select[name=toLocation]').selectOption('PT');
    await form.locator('input[name=quantity]').fill('100000');
    await save();
    // the browser's own check (the input's max) stops Save first: nothing is sent
    await page.waitForTimeout(300);
    assert.equal(await form.locator('input[name=quantity]').evaluate(n => n.validity.rangeOverflow), true, 'the input is over its max');
    assert.equal(posts(), 0, 'a transfer of 100000 is not sent (browser check)');
    // R80: the tablet's own check holds the same bound where the browser does not check (as on a browser without form checks)
    await form.evaluate(f => { f.noValidate = true; });
    await save();
    await form.getByText('Enter a number of 99999 or less.', { exact: true }).waitFor({ timeout: 3000 });
    console.log('  r80 1 form: transfer of 100000 refused before Save');
    await shot(page, 'q1_form_transfer_100000');
    await page.waitForTimeout(300);
    assert.equal(posts(), 0, 'a transfer of 100000 is not sent');
    await form.locator('input[name=quantity]').fill('99999');
    await save();
    await until(page, () => posts() === 1, 'the transfer of 99999 is sent');
    assert.equal(st.posts.find(p => p.path.endsWith('/submissions')).body.payload.quantity, 99999);
    await open('WIP count');
    await form.locator('input[type=radio][name="wipLocation"][value="HT"]').check();
    await form.locator('input[name=countedQuantity]').fill('1000000');
    assert.equal(await form.locator('input[name=countedQuantity]').getAttribute('max'), '999999', 'a WIP count goes to 999999, as on the server');
    await form.evaluate(f => { f.noValidate = true; });
    await save();
    await form.getByText('Enter a number of 999999 or less.', { exact: true }).waitFor({ timeout: 3000 });
    console.log('  r80 1 form: WIP count of 1000000 refused before Save');
    await page.waitForTimeout(300);
    assert.equal(posts(), 1, 'a count of 1000000 is not sent');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** 2: a review range is held to 31 days counting both ends. */
async function q2_range_31_days(browser, base) {
  const st = { errors: [] };
  const summary = u => ({ status: u.searchParams.get('status') || 'Verified', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], readAt: `${H.date}T09:00:00Z`, watermark: '1000', arrivedBehind: 0 });
  const { context, page } = await H.reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary });
  const asked = () => st.reads.filter(r => r.includes('/review/summary')).map(r => new URL('http://x' + r).searchParams).map(q => [q.get('from'), q.get('to')]);
  const days = ([f, t]) => Math.round((Date.parse(t) - Date.parse(f)) / 864e5) + 1;
  try {
    await until(page, async () => asked().length >= 1, 'the first summary read');
    const dates = page.locator('#app .filters input[type=date]');
    const set = async (i, v) => { await dates.nth(i).fill(v); await page.waitForTimeout(300); };   // fill fires the change
    // From 40 days before the day shown: To moves to From + 30
    await set(0, '2032-01-22');
    // R81 (Astra R80): the note now names the date that moved ("The maximum range is 31 days. To date changed to …"); R80's wording
    // is accepted too, so this check still runs on the R80 tablet
    await page.getByText(/^(A range can be up to 31 days, so the other date was moved\.|The maximum range is 31 days\. To date changed to .+\.)$/).waitFor({ timeout: 4000 });
    await until(page, async () => asked().some(([f]) => f === '2032-01-22'), 'the moved range read');
    let last = asked().pop();
    console.log(`  r80 2 From 2032-01-22: asked ${last.join(' – ')} (${days(last)} days)`);
    assert.deepEqual(last, ['2032-01-22', '2032-02-21']);
    await shot(page, 'q2_range_moved');
    // To 31 days after From is kept as chosen; 32 days moves From
    await set(1, '2032-02-21');
    await set(1, '2032-02-22');
    await until(page, async () => asked().some(([, t]) => t === '2032-02-22'), 'the To read');
    last = asked().pop();
    console.log(`  r80 2 To 2032-02-22: asked ${last.join(' – ')} (${days(last)} days)`);
    assert.deepEqual(last, ['2032-01-23', '2032-02-22']);
    for (const r of asked()) assert.ok(days(r) <= 31, 'never more than 31 days: ' + r.join(' – '));
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { q1_bounds_in_confirmation, q1_form_bounds, q2_range_31_days };
module.exports = async function r80(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;

/** Run alone: serves the register (this checkout's wwwroot, or R6X_WWW=<dir>) on loopback and prints one PASS/FAIL line per check. */
async function standalone() {
  const http = require('node:http');
  const { chromium } = require('playwright');
  const www = path.resolve(process.env.R6X_WWW || path.resolve(__dirname, '../../../src/Quality.Api/wwwroot'));
  const types = { '.js': 'text/javascript', '.css': 'text/css', '.html': 'text/html', '.png': 'image/png', '.svg': 'image/svg+xml', '.json': 'application/json', '.webmanifest': 'application/manifest+json' };
  const server = http.createServer((req, res) => {
    let f = decodeURIComponent(new URL(req.url, 'http://localhost').pathname);
    if (f.endsWith('/')) f += 'index.html';
    const file = path.join(www, path.normalize(f));
    if (!file.startsWith(www + path.sep) || !fs.existsSync(file) || !fs.statSync(file).isFile()) { res.writeHead(404).end(); return; }
    res.writeHead(200, { 'Content-Type': types[path.extname(file)] || 'application/octet-stream', 'Cache-Control': 'no-store' });
    fs.createReadStream(file).pipe(res);
  });
  await new Promise(r => server.listen(0, '127.0.0.1', r));
  const base = `http://127.0.0.1:${server.address().port}`;
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined });
  let pass = 0, fail = 0;
  const only = process.argv.slice(2);
  try {
    for (const [name, run] of Object.entries(checks)) {
      if (only.length && !only.includes(name)) continue;
      try { await run(browser, base); pass++; console.log(`PASS: r80_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r80_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r80_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
