// R79 (Astra's review of R78): the tablet's part. Loopback API answers only (no database); every name, number and figure is synthetic.
// Run alone (node tools/register/e2e/r79_workflow.js [check ...]). With R6X_SHOTS=<dir> the new tablet states are saved as
// r79_*_tablet.jpg (800x1280, 1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its wwwroot), as the
// before/after run against the R78 tablet code does.
// Each check is one of:
//   h1_every_kind_checked          H1: a chosen booking of every kind whose shown fields break the rules the server books by (a leak
//                                  test with no Pass or Fail, a transfer with no direction or with one place twice, a production count
//                                  with no machine or a fraction, a WIP count of an unknown area, a group rework with no booking
//                                  point, a casting reject with no defect, an unknown category) keeps Confirm off and sends nothing;
//                                  valid ones (production 0 and WIP 0 included) are confirmable. Astra's case: a FAIL leak booking
//                                  whose looked-up entry has no result keeps Confirm off with no group POST. A leak card with no result
//                                  reads "result not recorded", never Pass. R78 checked only the quantity of these kinds
//   m1_same_version_details        M1: the lookup answers the SAME version with other details (wheels): disputed, Confirm off,
//                                  "Take out" reads the list again; the same version and details with a later result recorded: the
//                                  card shows the result and Confirm stays on; two different answers for one booking: not checked
//                                  (Confirm off). R78 compared version and decidability only
//   l1_reselect_corrected_entry    L1: a v1 card while the register holds v2: the wording says what to do; Take out reads the list
//                                  again, the v2 card is chosen and confirmed at version 2 (one group POST at v2). R78 drew the same v1
//                                  card again. Then: the open row leaves the range while a choice is kept: said, with Clear
//   m2_refresh_one_read            M2: a refresh of a row shown to its 4th page reads it again in ONE request (through), never page by
//                                  page; against a server without `through` the pages are read on, as before
//   m3_late_401_after_bound        M3: no AbortController; the lookup's bound passes; its late 401 does not end the session
//   m3_late_failure_after_newer    M3: no AbortController; a newer check answers (Online); the first check's late network failure does
//                                  not mark the tablet Offline
//   m3_abort_at_bound_online       M3: with AbortController, the bound cancels the lookup: the tablet is not marked Offline by it
//   m3_late_401_after_new_signin   M3: the person signs out and another signs in while the lookup is open; its late 401 does not end the
//                                  new session (kept from B6/B7)
//   m4_access_changed_said         M4: the lookup refused with 403 access_changed shows the server's sentence (sign in again), not
//                                  "Press Refresh"; Confirm off
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H62 } = require('./r62_workflow.js');
const { helpers: H69 } = require('./r69_workflow.js');
const { helpers: H74 } = require('./r74_workflow.js');
const R75 = require('./r75_workflow.js');
const { until } = H;
const { siPage, storedView, plainRow, PLAIN, press, deferred, fastTimeout } = H69;
const { rowEntry, gid, selStatus } = H74;
const { pagedRows, openRow, refresh, CHECK_BTN, said } = R75.helpers;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  fs.mkdirSync(dir, { recursive: true });
  await page.screenshot({ path: path.join(dir, `r79_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: false });
};
const NO_ANSWER = 'did not answer within a minute';
const MISSING = /could not be shown in full/;
const choose = async (page, n) => page.getByLabel(new RegExp('Select booking: entry ' + gid(n).slice(0, 8))).check();
const rej = H.rej;
const KINDS = {
  LeakTest: { unit: 'entries', defect: 'Leak test Fail' }, Production: { unit: 'entries', defect: 'Production count' }, Transfer: { unit: 'entries', defect: 'Transfer' },
  WipCount: { unit: 'entries', defect: 'WIP count' }, Rework: { unit: 'operations', defect: 'Synthetic fault' }, Rejection: { unit: 'wheels', defect: 'Synthetic Defect A' },
};
const leak = (x = {}) => ({ wheelId: 'SYN-W-0001', castingDate: H.date, leakResult: 'Fail', machineId: 1, modelId: 1, ...x });
const noResult = () => { const p = leak(); delete p.leakResult; return p; };

/** H1: every kind's shown fields checked as the server books them. */
async function h1_every_kind_checked(browser, base) {
  const cases = [
    ['leak test FAIL', 'LeakTest', leak(), 1, true],
    ['leak test with no result', 'LeakTest', noResult(), 1, false],
    ['leak test result "fail" (not a result)', 'LeakTest', leak({ leakResult: 'fail' }), 1, false],
    ['leak test with no wheel', 'LeakTest', leak({ wheelId: ' ' }), 1, false],
    ['production of 0 (did not run)', 'Production', { machineId: 1, produced: 0, modelId: 1 }, 1, true],
    ['production with no machine', 'Production', { produced: 5, modelId: 1 }, 1, false],
    ['production of 2.5', 'Production', { machineId: 1, produced: 2.5, modelId: 1 }, 1, false],
    ['transfer', 'Transfer', { direction: 'Transfer', fromLocation: 'MC', toLocation: 'PT', quantity: 5, modelId: 1 }, 1, true],
    ['transfer with no direction', 'Transfer', { fromLocation: 'MC', toLocation: 'PT', quantity: 5, modelId: 1 }, 1, false],
    ['transfer from MC to MC', 'Transfer', { direction: 'Return', fromLocation: 'MC', toLocation: 'MC', quantity: 5, modelId: 1 }, 1, false],
    ['WIP count of 0', 'WipCount', { wipLocation: 'HT', wipBoundary: 'Closing', countedQuantity: 0, modelId: 1 }, 1, true],
    ['WIP count of an unknown area', 'WipCount', { wipLocation: 'XX', wipBoundary: 'Closing', countedQuantity: 3, modelId: 1 }, 1, false],
    ['group rework', 'Rework', { reworkStage: 'G3B4', bookingPoint: '3B', reworkOperation: 'MACHINING', defect: 'Synthetic fault', operations: 1, modelId: 1 }, 1, true],
    ['group rework with no booking point', 'Rework', { reworkStage: 'G3B4', reworkOperation: 'MACHINING', defect: 'Synthetic fault', operations: 1, modelId: 1 }, 1, false],
    ['casting reject with no defect', 'Rejection', { ...rej(null), category: 'Casting', detectionStage: 'GDC', sourceStage: 'GDC' }, 1, false],
    ['reject of an unknown category', 'Rejection', { ...rej('Synthetic Defect A'), category: 'Other' }, 1, false],
  ];
  const wrong = [];
  for (const [name, kind, payload, qty, ok] of cases) {
    const list = () => [1, 2, 3].map(n => rowEntry(n, 'Submitted', 1, { payload: n === 2 ? payload : (cases.find(c => c[1] === kind && c[4]) || [0, 0, rej('Synthetic Defect A')])[2], quantity: n === 2 ? qty : 1 }));
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { extra: { kind, category: kind === 'Rejection' ? 'MR' : null, ...KINDS[kind] } });
    try {
      await openRow(page);
      await choose(page, 2);
      await until(page, async () => /Selected: 1 of 3/.test(await selStatus(page)), 'booking 2 chosen');
      const off = await page.locator('#selConfirm').isDisabled();
      const text = await said(page.locator('#rowDrill'));
      console.log(`  r79 H1 ${name}: Confirm ${off ? 'off' : 'on'}${MISSING.test(text) ? ', said: could not be shown in full' : ''}`);
      if (name === 'leak test with no result') {
        const card = await page.locator('#card-' + gid(2)).innerText();
        if (!/result not recorded/.test(card) || /· Pass/.test(card)) wrong.push(name + ': its card reads ' + card.split('\n')[0]);
        await shot(page, 'h1_leak_no_result');
      }
      if (!ok && !off) { wrong.push(name); continue; }
      if (ok) {
        assert.equal(off, false, name + ': a booking that keeps the rules is confirmable');
        await page.locator('#selConfirm').click();
        await page.locator('#dlg').getByText('Exactly these 1 bookings are decided', { exact: false }).waitFor({ timeout: 3000 });
        await page.locator('#dlgCancel').click();
      } else {
        assert.match(text, MISSING, name + ': said as not shown in full');
        assert.equal(await page.locator('ul.stale').count(), 0, name + ': not called changed');
      }
      assert.equal(st.groups.length, 0, name + ': nothing sent');
      assert.deepEqual(st.errors, [], name + ': no page error');
    } finally { await context.close(); }
  }
  // Astra's case: the card says FAIL; the looked-up entry of the same booking has no result
  {
    let answer = false;
    const list = () => [1, 2].map(n => rowEntry(n, 'Submitted', 1, { payload: leak() }));
    const resolve = found => answer ? found.map(e => e.submissionId === gid(2) ? { ...e, payload: noResult() } : e) : null;
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { resolve, extra: { kind: 'LeakTest', category: null, ...KINDS.LeakTest } });
    try {
      await openRow(page);
      await choose(page, 2);
      answer = true;
      await refresh(page, st);
      await until(page, async () => (st.resolves || 0) >= 1 && (await page.locator('#selStatus').count()) === 1, 'looked up');
      await page.waitForTimeout(200);
      const off = await page.locator('#selConfirm').isDisabled();
      console.log(`  r79 H1 FAIL card, looked-up entry with no result: Confirm ${off ? 'off' : 'on'}; group POSTs ${st.groups.length}`);
      if (!off) wrong.push('FAIL card, looked-up entry with no result');
      if (!off) { await page.locator('#selConfirm').click(); const ok = page.locator('#dlgOk'); if (await ok.isVisible().catch(() => false)) { await ok.click(); await page.waitForTimeout(800); } }
      if (st.groups.length) wrong.push(`FAIL card, looked-up entry with no result: ${st.groups.length} group POST(s)`);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  assert.deepEqual(wrong, [], 'confirmable or shown as Pass although incomplete: ' + wrong.join('; '));
}

/** M1: the same version with other details is disputed; the same details with a later result are shown; two answers for one booking. */
async function m1_same_version_details(browser, base) {
  for (const mode of ['other wheels', 'a result recorded since', 'two different answers']) {
    const kind = mode === 'a result recorded since' ? 'Rework' : 'Rejection';
    const pay = kind === 'Rework' ? { reworkStage: 'G3B4', bookingPoint: '3B', reworkOperation: 'MACHINING', defect: 'Synthetic fault', operations: 1, modelId: 1 } : rej('Synthetic Defect A');
    const list = () => [1, 2, 3].map(n => rowEntry(n, 'Submitted', 1, { payload: pay }));
    let answer = false;
    const resolve = found => !answer ? null
      : mode === 'other wheels' ? found.map(e => e.submissionId === gid(2) ? { ...e, quantity: 2, payload: { ...e.payload, quantity: 2 } } : e)
      : mode === 'a result recorded since' ? found.map(e => e.submissionId === gid(2) ? { ...e, reworkOutcome: 'ReworkPass', outcomeByName: 'Demo SI-2', outcomeAt: `${H.date}T07:30:00Z` } : e)
      : [...found, ...found.filter(e => e.submissionId === gid(2)).map(e => ({ ...e, version: 2, versions: 2 }))];
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { resolve, extra: { kind, category: kind === 'Rejection' ? 'MR' : null, ...KINDS[kind] } });
    try {
      await openRow(page);
      await choose(page, 2);
      answer = true;
      await refresh(page, st);
      await until(page, async () => (st.resolves || 0) >= 1 && (await page.locator('#selStatus').count()) === 1, 'looked up');
      await page.waitForTimeout(200);
      const off = await page.locator('#selConfirm').isDisabled();
      const text = await said(page.locator('#rowDrill'));
      console.log(`  r79 M1 ${mode}: Confirm ${off ? 'off' : 'on'}; ${text.replace(/\s+/g, ' ').slice(0, 220)}`);
      if (mode === 'other wheels') {
        assert.equal(off, true, 'disputed: Confirm off');
        assert.match(text, /The details on this screen differ from the register's for the same version 1/);
        await shot(page, 'm1_same_version_details');
        const reads = st.reads.length;
        await page.locator('ul.stale li').getByRole('button', { name: /^Take booking .* out of the selection$/ }).click();
        await until(page, async () => st.reads.length > reads && /Selected: 0 of 3/.test(await selStatus(page)), 'taken out and the list read again');
      } else if (mode === 'a result recorded since') {
        assert.equal(off, false, 'the same booking at the same version: Confirm stays on');
        assert.equal(await page.locator('ul.stale').count(), 0, 'not called changed');
        assert.match(await page.locator('#card-' + gid(2)).innerText(), /Rework PASS recorded by Demo SI-2/, 'the card shows the result recorded since');
      } else {
        assert.equal(off, true, 'Confirm off');
        assert.match(text, /could not be checked just now/, 'two different answers: not checked');
      }
      assert.equal(st.groups.length, 0, 'nothing sent');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** L1: Take out reads the list again, so the corrected entry is chosen and confirmed; an open row that left the range. */
async function l1_reselect_corrected_entry(browser, base) {
  {
    let phase = 0;
    const list = () => [1, 2, 3].map(n => n === 2 && phase >= 2 ? rowEntry(2, 'Submitted', 2) : rowEntry(n, 'Submitted'));
    const resolve = found => phase >= 1 ? found.map(e => e.submissionId === gid(2) ? rowEntry(2, 'Submitted', 2) : e) : null;
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { resolve });
    try {
      await openRow(page);
      await choose(page, 2);
      phase = 1;                                                                          // corrected before the lookup; the list still says v1
      await refresh(page, st);
      const item = page.locator('ul.stale li');
      await item.first().waitFor({ timeout: 3000 });
      const t = await item.innerText();
      console.log(`  r79 L1 v1 card, v2 in the register: ${t.replace(/\s+/g, ' ').slice(0, 220)}`);
      assert.match(t, /This screen shows version 1\. The register now holds version 2\. Take this booking out \(the list is then read again\), check the corrected entry and choose it again\./);
      await shot(page, 'l1_v1_card_v2_register');
      phase = 2;                                                                          // the list now shows v2 too
      const reads = st.reads.length;
      await item.getByRole('button', { name: /^Take booking .* out of the selection$/ }).click();
      await until(page, async () => st.reads.length > reads && /Selected: 0 of 3/.test(await selStatus(page)), 'taken out and read again');
      const label = await page.locator('#sel-' + gid(2)).evaluate(cb => document.querySelector(`label[for="${cb.id}"]`).textContent);
      assert.match(label, /version 2$/, 'the corrected entry is on screen: ' + label);
      await choose(page, 2);
      await until(page, async () => /Selected: 1 of 3/.test(await selStatus(page)), 'v2 chosen');
      assert.equal(await page.locator('#selConfirm').isDisabled(), false, 'v2 is confirmable');
      await page.locator('#selConfirm').click();
      await page.locator('#dlg').getByText(/version 2/).first().waitFor({ timeout: 3000 });
      await page.locator('#dlgOk').click();
      await until(page, () => st.groups.length === 1, 'one group POST');
      assert.deepEqual(st.groups[0].items, [{ submissionId: gid(2), version: 2 }], 'confirmed at version 2');
      console.log(`  r79 L1 reselected: group POST items ${JSON.stringify(st.groups[0].items)}`);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    let gone = false;
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => [1, 2].map(n => rowEntry(n, 'Submitted')), { noRow: () => gone });
    try {
      await openRow(page);
      await choose(page, 1);
      gone = true;                                                                        // every booking of the row corrected elsewhere
      await refresh(page, st);
      const note = page.locator('#rowGone');
      await note.waitFor({ timeout: 3000 }).catch(async () => assert.fail('the vanished row is said: ' + await said(page.locator('#app'))));
      const t = await note.innerText();
      console.log(`  r79 L1 open row left the range: ${t.replace(/\s+/g, ' ').slice(0, 200)}`);
      assert.match(t, /The 1 booking you chose in it cannot be confirmed/);
      await shot(page, 'l1_row_gone');
      await page.locator('#rowGoneClear').click();
      await until(page, async () => (await page.locator('#rowGone').count()) === 0, 'cleared');
      assert.equal(st.groups.length, 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M2: a refresh restores a deep page with one read (through); a server without it is read page by page, as before. */
async function m2_refresh_one_read(browser, base) {
  for (const through of [true, false]) {
    const list = () => Array.from({ length: 9 }, (_, k) => rowEntry(k + 1, 'Submitted'));
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { per: 2, through });
    try {
      await openRow(page);
      for (let k = 0; k < 3; k++) {
        const n = (await page.locator('ul.list li.entry, ul.list > li').count());
        await page.locator('#rowMore').click();
        await until(page, async () => (await page.locator('ul.list > li').count()) > n, 'next page');
      }
      await page.locator('#card-' + gid(8)).waitFor({ timeout: 2000 });
      const before = st.reads.length;
      await refresh(page, st);
      await page.locator('#card-' + gid(8)).waitFor({ timeout: 4000 });
      await page.waitForTimeout(300);
      const after = st.reads.slice(before);
      const t = after.filter(s => s.includes('through=')).length, a = after.filter(s => s.includes('after=')).length;
      console.log(`  r79 M2 refresh to page 4 (server ${through ? 'with' : 'without'} through): ${after.length} reads (${t} through, ${a} page by page)`);
      if (through) { assert.equal(t, 1, 'one through read'); assert.equal(a, 0, 'no page-by-page reads'); assert.equal(after.length, 2, 'the rows, then one read of the row'); }
      else assert.equal(a, 3, 'read on page by page');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M3: the lookup press of the SI's screen whose GET is held, the bound shortened to 0.5 s in this page (fastTimeout). */
async function lookupPage(browser, base, { noAbort = true } = {}) {
  const late = deferred();
  const one = (id, n) => n === 1 ? late.p : { json: storedView(plainRow, { outcomes: [] }) };
  const r = await siPage(browser, base, () => [plainRow()], () => 'abort', one, { init: [fastTimeout] });
  await press(r.page, r.row(PLAIN), 'Rework PASS');
  await r.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
  if (noAbort) await r.page.evaluate(() => { delete window.AbortController; });
  await r.dlg.getByRole('button', { name: CHECK_BTN }).first().click();
  await until(r.page, () => r.st.gets.length === 1, 'the check reads the server');
  await r.dlg.getByText(NO_ANSWER, { exact: false }).waitFor({ timeout: 6000 }).catch(async () => assert.fail('the check is bounded: ' + await said(r.dlg)));
  return { ...r, late };
}
const signedIn = async page => (await page.locator('#login').isHidden()) && (await page.locator('#app').isVisible());
const net = page => page.locator('#net').innerText();

async function m3_late_401_after_bound(browser, base) {
  const { context, page, st, late } = await lookupPage(browser, base);
  try {
    late.release({ status: 401, json: { title: 'Synthetic: unauthorised' } });
    await page.waitForTimeout(1500);
    const ok = await signedIn(page);
    console.log(`  r79 M3 late 401 after the bound: ${ok ? 'still signed in' : 'signed out'}`);
    assert.ok(ok, 'the late 401 of an ended check does not end the session');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function m3_late_failure_after_newer(browser, base) {
  const { context, page, st, late, dlg } = await lookupPage(browser, base);
  try {
    await page.locator('#dlgOk').click();
    await page.locator('#ocBanner').getByRole('button', { name: CHECK_BTN }).first().click();   // a newer check answers
    await until(page, () => st.gets.length === 2, 'the second check reads the server');
    await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
    assert.equal(await net(page), 'Online');
    late.release('abort');                                                                 // the first check's network failure, late
    await page.waitForTimeout(1500);
    const n = await net(page);
    console.log(`  r79 M3 late network failure after a newer answer: the header says ${n}`);
    assert.equal(n, 'Online', 'a late failure of an ended check does not mark the tablet Offline');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function m3_abort_at_bound_online(browser, base) {
  const { context, page, st } = await lookupPage(browser, base, { noAbort: false });
  try {
    await page.waitForTimeout(500);
    const n = await net(page);
    console.log(`  r79 M3 lookup cancelled at its bound (AbortController): the header says ${n}`);
    assert.equal(n, 'Online', 'cancelling an ended check does not mark the tablet Offline');
    await shot(page, 'm3_bound_online');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function m3_late_401_after_new_signin(browser, base) {
  const { context, page, st, late } = await lookupPage(browser, base);
  try {
    await page.locator('#dlgOk').click();
    await H62.signOut(page);
    await H62.signIn(page, 'si.b', 'Demo SI-2');
    late.release({ status: 401, json: { title: 'Synthetic: unauthorised' } });
    await page.waitForTimeout(1500);
    const ok = await signedIn(page) && /Demo SI-2/.test(await page.locator('#who').innerText());
    console.log(`  r79 M3 late 401 after sign-out and another sign-in: ${ok ? 'the new session stays' : 'the new session ended'}`);
    assert.ok(ok);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M4: the lookup refused because this person's access changed says the server's sentence. */
async function m4_access_changed_said(browser, base) {
  const SAID = 'Your access to the register changed while this range was read, so nothing is shown. Sign in again.';
  let refuse = false;
  const resolve = () => refuse ? { status: 403, json: { status: 403, code: 'access_changed', title: SAID } } : null;
  const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => [1, 2].map(n => rowEntry(n, 'Submitted')), { resolve });
  try {
    await openRow(page);
    await choose(page, 2);
    refuse = true;
    await refresh(page, st);
    await until(page, async () => (st.resolves || 0) >= 1 && (await page.locator('#selStatus').count()) === 1, 'looked up');
    await page.waitForTimeout(200);
    const text = await said(page.locator('#rowDrill'));
    console.log(`  r79 M4 lookup refused (access_changed): ${text.replace(/\s+/g, ' ').slice(0, 200)}`);
    assert.ok(text.includes(SAID), 'the server\'s sentence is shown');
    assert.doesNotMatch(text, /Press Refresh before confirming/);
    assert.equal(await page.locator('#selConfirm').isDisabled(), true);
    await shot(page, 'm4_access_changed');
    assert.equal(st.groups.length, 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h1_every_kind_checked, m1_same_version_details, l1_reselect_corrected_entry, m2_refresh_one_read,
  m3_late_401_after_bound, m3_late_failure_after_newer, m3_abort_at_bound_online, m3_late_401_after_new_signin, m4_access_changed_said };
module.exports = async function r79(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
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
      try { await run(browser, base); pass++; console.log(`PASS: r79_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r79_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r79_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
