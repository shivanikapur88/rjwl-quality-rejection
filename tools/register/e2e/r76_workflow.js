// R76 (Astra's review of R75): the tablet's part. Loopback API answers only (no database); every name, number and figure is synthetic.
// Run alone (node tools/register/e2e/r76_workflow.js [check ...]). With R6X_SHOTS=<dir> the new tablet states are saved as
// r76_*_tablet.jpg (800x1280, 1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its wwwroot), as the
// before/after run against the R75 tablet code does. The mixed-build checks take R73/R74/R75's register.js from git (or R6X_R7x_REGISTER).
// Each check is one of:
//   h1_failed_hold_stays_lookup_only  H1 (Astra's case): an R74 tab's check is refused by the register (404 not_found, its echo) and the
//                                 tablet cannot save the hold (storage refuses it), so only its check marker stays. This build opens:
//                                 the press is migrated lookup-only (`lo`). Its check answers empty: "never sent again", no "Send the
//                                 same result again"; checked again: the same. A stored matching decision then settles and clears it.
//                                 R75 offered "Send the same result again" after the empty answer
//   old_tabs_cannot_use_press     H1/H3: R73, R74 and R75 tabs beside this build list its { oc: 5 } press as unreadable, offer no check
//                                 and send nothing (r75's h3_old_tab_cannot_use_press, with R75 added)
//   m1_r74_signed_out_lock_owner  M1 (Astra's case): an R74 tab's check holds the press's lookup lock and its GET never answers; that
//                                 tab is signed out (still open). Signed in again, this build's check waits, then gives up (the wait is
//                                 shortened in this test): "Close or reload every other tab", no GET. A sign-out during the wait cancels
//                                 it at once (no lock request left pending). Once the R74 tab is closed, the check runs
//   l1_old_dialog_get             L1 (Astra's case): an R74 confirmation already open when this build migrates the press may still make
//                                 one GET; it sends nothing and the { oc: 5 } press survives exactly. This build's open dialog whose
//                                 slot now holds another press stops BEFORE the GET ("Nothing was read or sent"); a slot emptied
//                                 meanwhile is still read (a read only)
//   h2_row_restarts_on_change     H2 (Astra's case): a row of 5 bookings read 2 at a time; booking 2 (chosen) is corrected into another
//                                 row before the second page: the second page's digest differs, so the row is read again from its first
//                                 booking (said), the cards end as 1, 3, 4, 5 (each once; R75 showed 1, 2, 4, 5 and lost 3), and the
//                                 chosen booking 2 is named as no longer in this row
//   m2_filters_after_refusal      M2 (Astra's case): a range that is refused (range_too_large) keeps Shop, From, To, Show, Shift (and
//                                 Review group) on screen and usable; narrowing From on that same screen reaches a valid row
//   m3_selected_beyond_loaded_pages  M3 (Astra's case): 52 bookings read one a page; booking 52 is chosen; Refresh reads the row again
//                                 only as far as its bound (51): it is said that the last page was not read again, booking 52 is NOT
//                                 called changed, Confirm stays enabled and the group sends it at version 1. Control: booking 52
//                                 really corrected to version 2 is named "now at version 2" and Confirm is disabled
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
const { siPage, storedView, plainRow, plainPass, PLAIN, kept, keyOf, press, deferred, tablet, NOT_VISIBLE, RECORDED, unwrap } = H69;
const { rowEntry, gid, selStatus } = H74;
const { OLD, serveOld, pagedRows, openRow, refresh, ref, FMT, LOOKUP_ONLY, CHECK_BTN, SEND_AGAIN_BTN, CHECK_WAIT, empty, said } = R75.helpers;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  fs.mkdirSync(dir, { recursive: true });
  await page.screenshot({ path: path.join(dir, `r76_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: false });
};
const LOCK_TIMEOUT = 'Another tab is still checking this result and has not finished after more than a minute. It may be a tab of an earlier register version that was signed out during its check. Nothing was read or sent from here. Close or reload every other tab of the register on this tablet, then check again.';
const GONE_HERE = 'This result is no longer kept on this tablet as this screen showed it: another result is kept for this booking version now, or a newer version of the register app took it over. Nothing was read or sent. Close this to see what is kept now.';
const RESTARTED = 'This row changed while its bookings were being shown (a booking was corrected, decided, added or taken out), so it was read again from its first booking. Your choices are kept at the versions you chose; any that changed are listed here.';
const NOT_FOUND = { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.' } };
const pendingChecks = page => page.evaluate(async () => ((await navigator.locks.query()).pending || []).map(l => l.name).filter(n => n.startsWith('rjwl-oc-check-')).length);
const mine = keyOf(42, 1952, 1);

/** H1, Astra's case: a hold an R74 check could not save leaves its marker; this build keeps that press lookup-only for good. */
async function h1_failed_hold_stays_lookup_only(browser, base) {
  const context = await browser.newContext(tablet());
  // the R74 tab's storage refuses the hold (window.__noHold, set in that tab only)
  await context.addInitScript(() => {
    const set = Storage.prototype.setItem;
    Storage.prototype.setItem = function (k, v) { if (window.__noHold && String(v).includes('"hold"')) throw new DOMException('Synthetic: storage refused', 'QuotaExceededError'); return set.call(this, k, v); };
  });
  let stored = false;
  const one = (id, n) => n === 1 ? NOT_FOUND : stored ? { json: storedView(plainRow, { outcomes: [plainPass()] }) } : empty();
  try {
    const done = await serveOld(context, 'R74');
    const A = await siPage(browser, base, () => [plainRow()], () => 'abort', one, { context });
    await done();
    await A.page.evaluate(() => { window.__noHold = true; });
    await press(A.page, A.row(PLAIN), 'Rework PASS');                             // R74: the reply is lost
    await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await A.dlg.getByRole('button', { name: CHECK_BTN }).first().click();         // the register refuses the read: R74 keeps it for the HOD...
    await until(A.page, () => A.st.gets.length === 1, 'the R74 tab looked up');
    await A.page.waitForTimeout(400);
    const left = JSON.parse((await kept(A.page))[mine]);
    assert.equal(left.oc, 3, 'R74 keeps { oc: 3 }');
    assert.equal(left.press.hold, undefined, '...but could not save the hold');
    assert.match(String(left.press.check), /^[0-9a-f]{32}$/, 'only its check marker stays');
    // this build opens beside it: the press is migrated lookup-only
    const B = await siPage(browser, base, () => [plainRow()], () => 'abort', one, { context, st: A.st });
    await until(B.page, async () => JSON.parse((await kept(B.page))[mine]).oc === FMT, 'migrated');
    const p = unwrap((await kept(B.page))[mine]);
    assert.equal(p.lo, true, 'lookup-only for good');
    assert.equal(p.upg, true);
    for (const round of [1, 2]) {
      await B.banner.getByRole('button', { name: CHECK_BTN }).first().click();
      await until(B.page, () => A.st.gets.length === 1 + round, 'checked');
      await B.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 6000 });
      await B.dlg.getByText(LOOKUP_ONLY).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`check ${round}: ${await said(B.dlg)}`));
      assert.equal(await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, `check ${round}: never "Send the same result again"`);
      assert.equal(unwrap((await kept(B.page))[mine]).lo, true, `check ${round}: still lookup-only`);
      if (round === 1) await shot(B.page, 'h1_failed_hold_lookup_only');
      await B.page.locator('#dlgOk').click();
    }
    // a stored matching decision settles it
    stored = true;
    await B.banner.getByRole('button', { name: CHECK_BTN }).first().click();
    await B.dlg.getByText(RECORDED).waitFor({ timeout: 6000 });
    assert.deepEqual(await kept(B.page), {}, 'settled: cleared');
    assert.equal(A.st.decided.length, 1, 'one POST in all');
    assert.deepEqual(A.st.errors, []);
  } finally { await context.close(); }
}

/** H1/H3: the old tabs (R73, R74 and now R75) cannot use a press this build keeps. */
async function old_tabs_cannot_use_press(browser, base) {
  assert.deepEqual(Object.keys(OLD), ['R73', 'R74', 'R75']);
  await R75.checks.h3_old_tab_cannot_use_press(browser, base);
}

/** M1, Astra's case: an R74 tab signed out during its lookup holds the lock for ever; this build's wait is cancellable and bounded. */
async function m1_r74_signed_out_lock_owner(browser, base) {
  const context = await browser.newContext(tablet());
  // the wait for another tab's lookup (75 s) is shortened in this browser only
  await context.addInitScript(() => { const t = window.setTimeout; window.setTimeout = (f, ms, ...a) => t(f, ms === 75000 ? 3000 : ms, ...a); });
  const never = deferred();
  const one = (id, n) => n === 1 ? never.p : empty();
  try {
    const done = await serveOld(context, 'R74');
    const A = await siPage(browser, base, () => [plainRow()], () => 'abort', one, { context });
    await done();
    await press(A.page, A.row(PLAIN), 'Rework PASS');
    await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await A.dlg.getByRole('button', { name: CHECK_BTN }).first().click();         // R74's GET never answers
    await until(A.page, () => A.st.gets.length === 1, 'the R74 tab looked up');
    const B = await siPage(browser, base, () => [plainRow()], () => 'abort', one, { context, st: A.st });
    await H62.signOut(A.page);                                                    // R74 keeps its lookup lock (the tab stays open)
    if (await B.page.locator('#login').waitFor({ state: 'visible', timeout: 3000 }).then(() => true, () => false)) await H62.signIn(B.page, 'si.a', 'Demo SI');
    // the check waits, then gives up: said, nothing read
    const t0 = Date.now();
    await B.banner.getByRole('button', { name: CHECK_BTN }).first().click();
    await B.page.locator('#toast', { hasText: CHECK_WAIT }).waitFor({ timeout: 4000 });
    await B.dlg.getByText(LOCK_TIMEOUT).waitFor({ timeout: 8000 }).catch(async () => assert.fail('the wait is bounded: ' + await said(B.dlg)));
    assert.ok(Date.now() - t0 >= 2500, 'after the (shortened) wait');
    assert.equal(A.st.gets.length, 1, 'no GET from this tab');
    assert.equal(await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0);
    await shot(B.page, 'm1_lock_wait_gave_up');
    await B.page.locator('#dlgOk').click();
    assert.equal(await pendingChecks(B.page), 0, 'no lock request left waiting');
    // a sign-out during the wait cancels it at once
    await B.banner.getByRole('button', { name: CHECK_BTN }).first().click();
    await until(B.page, async () => (await pendingChecks(B.page)) === 1, 'waiting again');
    await H62.signOut(B.page);
    await until(B.page, async () => (await pendingChecks(B.page)) === 0, 'the sign-out cancelled the wait');
    await B.page.waitForTimeout(300);
    assert.equal(await B.page.locator('#dlg[open]').count(), 0, 'nothing drawn for the next person');
    assert.equal(A.st.gets.length, 1);
    // the R74 tab closed (its lock goes with it): the check runs
    await A.page.close();
    await H62.signIn(B.page, 'si.a', 'Demo SI');
    await B.banner.getByRole('button', { name: CHECK_BTN }).first().click();
    await until(B.page, () => A.st.gets.length === 2, 'looked up once the R74 tab was closed');
    await B.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 6000 });
    assert.equal(await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, 'the R74 check\'s marker made it lookup-only');
    assert.equal(A.st.decided.length, 1, 'one POST in all');
    assert.deepEqual(A.st.errors, []);
    never.release(empty());
  } finally { await context.close(); }
}

/** L1, Astra's case: an old dialog may GET once after migration (sends nothing); this build's dialog stops before the GET. */
async function l1_old_dialog_get(browser, base) {
  for (const name of ['R73', 'R74']) {
    const context = await browser.newContext(tablet());
    try {
      const done = await serveOld(context, name);
      const A = await siPage(browser, base, () => [plainRow()], () => 'abort', () => empty(), { context });
      await done();
      await press(A.page, A.row(PLAIN), 'Rework PASS');
      await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      const B = await siPage(browser, base, () => [plainRow()], () => 'abort', () => empty(), { context, st: A.st });
      await until(B.page, async () => JSON.parse((await kept(B.page))[mine]).oc === FMT, 'migrated');
      const migrated = (await kept(B.page))[mine];
      // the old dialog, open since before the migration, is pressed
      await A.dlg.getByRole('button', { name: CHECK_BTN }).first().click();
      await A.page.waitForTimeout(800);
      console.log(`  r76 L1 ${name} dialog open across the migration: GETs ${A.st.gets.length}, POSTs ${A.st.decided.length}, said: ${(await said(A.dlg)).slice(0, 120)}`);
      assert.ok(A.st.gets.length <= 1, name + ': at most one GET');
      if (await A.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count()) {
        await A.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();
        await A.page.waitForTimeout(400);
        console.log(`  r76 L1 ${name} Send again pressed: POSTs ${A.st.decided.length}, said: ${(await said(A.dlg)).slice(0, 160)}`);
      }
      assert.equal(A.st.decided.length, 1, name + ': nothing more is sent');
      assert.equal((await kept(B.page))[mine], migrated, name + ': the { oc: 5 } press survives exactly');
      assert.deepEqual(A.st.errors, []);
    } finally { await context.close(); }
  }
  // this build: the slot now holds ANOTHER press of the version: stopped before the GET
  {
    const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', () => empty());
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      const other = await page.evaluate(k => { const r = JSON.parse(localStorage.getItem(k)); r.press.pid = 'e'.repeat(32); const t = JSON.stringify(r); localStorage.setItem(k, t); return t; }, mine);
      await dlg.getByRole('button', { name: CHECK_BTN }).first().click();
      await dlg.getByText(GONE_HERE).waitFor({ timeout: 4000 }).catch(async () => assert.fail('stopped before the GET: ' + await said(dlg)));
      assert.equal(st.gets.length, 0, 'no GET');
      assert.equal((await kept(page))[mine], other, 'the other press is left exactly');
      await shot(page, 'l1_gone_before_get');
      assert.equal(st.decided.length, 1);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', () => empty());
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      await page.evaluate(k => localStorage.removeItem(k), mine);
      await dlg.getByRole('button', { name: CHECK_BTN }).first().click();
      await until(page, () => st.gets.length === 1, 'an emptied slot is read');
      await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 6000 });
      assert.equal(await dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, 'and never sent again from here');
      assert.equal(st.decided.length, 1);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** H2, Astra's case: a booking leaves the row between two of its pages: the row is read again from its first booking. */
async function h2_row_restarts_on_change(browser, base) {
  let list = [1, 2, 3, 4, 5].map(n => rowEntry(n, 'Submitted'));
  const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => list, { per: 2 });
  try {
    await openRow(page);
    const cards = page.locator('#rowDrill li.entry');
    assert.equal(await cards.count(), 2);
    await page.getByLabel(new RegExp('Select booking: entry ' + gid(2).slice(0, 8))).check();
    await until(page, async () => /Selected: 1 of 2/.test(await selStatus(page)), 'booking 2 chosen');
    list = list.filter(e => e.submissionId !== gid(2));                           // corrected into another row
    await page.locator('#rowMore').click();
    await page.locator('#rowRestarted').waitFor({ timeout: 4000 }).catch(async () => assert.fail('the row is read again: ' + await said(page.locator('#app'))));
    assert.equal(await page.locator('#rowRestarted').innerText(), RESTARTED);
    const ids = async () => (await cards.evaluateAll(ls => ls.map(l => l.id.replace('card-', ''))));
    assert.deepEqual(await ids(), [gid(1), gid(3)], 'read again from its first booking');
    const item = page.locator('ul.stale li');
    assert.equal(await item.count(), 1, 'the chosen booking is named');
    assert.match(await item.innerText(), new RegExp(`Booking ${ref(2).replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}, version 1.*no longer in this row`));
    assert.equal(await page.locator('#selConfirm').isDisabled(), true);
    await shot(page, 'h2_row_restarted');
    await page.locator('#rowMore').click();
    await until(page, async () => (await cards.count()) === 4, 'the rest');
    assert.deepEqual(await ids(), [1, 3, 4, 5].map(gid), 'each booking once: 1, 3, 4, 5');
    assert.equal(await page.locator('#rowMore').count(), 0);
    assert.ok(st.resolves >= 1, 'the chosen booking was looked up by number');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M2, Astra's case: the refusal of a wide range keeps the range's filters; narrowing it on that screen reaches a valid row. */
async function m2_filters_after_refusal(browser, base) {
  const list = () => [1, 2].map(n => rowEntry(n, 'Submitted'));
  const refuse = url => url.searchParams.get('from') !== url.searchParams.get('to') ? { code: 'range_too_large', title: 'Synthetic.', args: ['20500', '20000'] } : null;
  const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { refuse });
  try {
    const field = label => page.locator('.filters label', { hasText: new RegExp(`^${label}$`) });
    const input = async label => page.locator('#' + await field(label).getAttribute('for'));
    const to = await input('To');
    const day = await to.inputValue();
    const later = new Date(Date.parse(day + 'T00:00:00Z') + 20 * 864e5).toISOString().slice(0, 10);
    await to.fill(later);                       // fill fires change: the screen is drawn again
    await page.getByText('This range holds 20,500 bookings, more than the 20,000 one screen counts.', { exact: false }).waitFor({ timeout: 4000 });
    for (const l of ['Shop', 'From', 'To', 'Show', 'Shift']) {
      const i = await input(l);
      assert.equal(await i.isVisible(), true, l + ' is on screen');
      assert.equal(await i.isEnabled(), true, l + ' is usable');
    }
    assert.equal(await page.locator('table.summary.rows').count(), 0, 'no rows shown as totals');
    await shot(page, 'm2_refusal_keeps_filters');
    // narrowed on that same screen: From = To
    const f2 = await input('From');
    await f2.fill(later);                       // fill fires change: the screen is drawn again
    await page.locator('table.summary.rows').waitFor({ timeout: 4000 });
    assert.ok(st.reads.some(s => s.includes(`from=${later}&to=${later}`)), 'read with the narrowed range');
    await openRow(page);
    assert.equal(await page.locator('#rowDrill li.entry').count(), 2, 'a valid row reached');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M3, Astra's case: a chosen booking beyond the pages read again is looked up by number, never called changed. */
async function m3_selected_beyond_loaded_pages(browser, base) {
  for (const changed of [false, true]) {
    let list = Array.from({ length: 52 }, (_, i) => rowEntry(i + 1, 'Submitted'));
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => list, { per: 1 });
    try {
      await openRow(page);
      const cards = page.locator('#rowDrill li.entry');
      for (let n = 1; n < 52; n++) {
        await page.locator('#rowMore').click();
        await until(page, async () => (await cards.count()) === n + 1, `page ${n + 1}`);
      }
      await page.getByLabel(new RegExp('Select booking: entry ' + gid(52).slice(0, 8))).check();
      await until(page, async () => /Selected: 1 of 52/.test(await selStatus(page)), 'booking 52 chosen');
      if (changed) list = list.map(e => e.submissionId === gid(52) ? { ...e, version: 2 } : e);
      await refresh(page, st);
      await until(page, async () => (await cards.count()) === 51, 'read again as far as its bound (51 bookings)');
      await page.getByText('Before Refresh this row was shown further than the 51 bookings read again now.', { exact: false }).waitFor({ timeout: 4000 });
      assert.ok(st.resolves >= 1, 'the chosen booking was looked up by number');
      if (!changed) {
        assert.equal(await page.locator('ul.stale').count(), 0, 'booking 52 is not called changed');
        assert.equal(await page.locator('#selConfirm').isDisabled(), false, 'Confirm stays enabled');
        await shot(page, 'm3_beyond_loaded_pages');
        await page.locator('#selConfirm').click();
        await page.locator('#dlg').getByText('Exactly these 1 bookings are decided', { exact: false }).waitFor({ timeout: 3000 });
        // R77 (Astra R76 H2): the actual wheel total of the frozen member (R76 said "1 bookings, 0 wheels": booking 52 was not on screen)
        await page.locator('#dlg').getByText('1 bookings, 1 wheel, each at the version shown.', { exact: true }).waitFor({ timeout: 3000 })
          .catch(async () => assert.fail('the wheel total of booking 52: ' + await said(page.locator('#dlg'))));
        await page.locator('#dlgOk').click();
        await until(page, async () => (await page.locator('#selResult').count()) === 1, 'confirmed');
        assert.deepEqual(st.groups.map(g => g.items), [[{ submissionId: gid(52), version: 1 }]], 'sent at the version chosen');
      } else {
        const item = page.locator('ul.stale li');
        assert.equal(await item.count(), 1, 'control: the corrected booking is named');
        assert.match(await item.innerText(), /now at version 2/);
        assert.equal(await page.locator('#selConfirm').isDisabled(), true);
        assert.equal(st.groups.length, 0);
      }
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

const checks = { h1_failed_hold_stays_lookup_only, old_tabs_cannot_use_press, m1_r74_signed_out_lock_owner, l1_old_dialog_get, h2_row_restarts_on_change, m2_filters_after_refusal, m3_selected_beyond_loaded_pages };
module.exports = async function r76(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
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
      try { await run(browser, base); pass++; console.log(`PASS: r76_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r76_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r76_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
