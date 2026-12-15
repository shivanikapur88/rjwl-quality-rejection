// R77 (Astra's review of R76): the tablet's part. Loopback API answers only (no database); every name, number and figure is synthetic.
// Run alone (node tools/register/e2e/r77_workflow.js [check ...]). With R6X_SHOTS=<dir> the new tablet states are saved as
// r77_*_tablet.jpg (800x1280, 1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its wwwroot), as the
// before/after run against the R76 tablet code does.
// Each check is one of:
//   h1_capped_migration_keeps_lo  H1 (Astra's case): a press kept by R75 ({ oc: 4 }) with a check marker carried over (`check`, `upg`),
//                                 and this tablet's storage capped at that record's length. This build cannot write the longer
//                                 { oc: 5 } record with `lo` (the original bytes stay). Its check takes the marker over in a record
//                                 that still carries `lo` (it fits), the empty answer clears the marker only: "never sent again", no
//                                 "Send the same result again", one POST in all. With the cap 2 bytes lower even that write fails:
//                                 the original bytes stay exactly and the press is still never offered for sending. R76 rewrote the
//                                 press shorter WITHOUT `lo`, the empty answer cleared the marker, and "Send the same result again"
//                                 sent a second POST
//   h2_page52_confirmation_total  H2 (Astra's case): 52 bookings read one a page; bookings 1 and 52 chosen; Refresh reads the row as far
//                                 as its bound (51), booking 52 is looked up. The confirmation says "2 bookings, 2 wheels" and lists
//                                 both by entry, booking and maker (R76: "2 bookings, 1 wheel", booking 52 by its reference only).
//                                 When the lookup answers booking 52 without its details, Confirm stays off ("Press Refresh")
//   m1_resolution_before_card     M1 (Astra's case): a chosen booking still on screen as a card but absent from the newer lookup is
//                                 named as no longer in this row and Confirm is off (R76: 0 changed, Confirm on). When the lookup
//                                 fails, the choice is "not checked just now: Press Refresh" and Confirm is off
//   l1_held_press_slot_replaced   L1 (Astra's case): a press held for the HOD (checked again: "Check again" offered); its slot then
//                                 holds ANOTHER press; "Check again" in that open dialog stops before the GET ("Nothing was read or sent"). A slot that cannot be read: the same
//                                 stop, said as such. R76 read the server again (its early return for a held press came first)
//   l2_no_abortcontroller_stops   L2 (Astra's case): Web Locks without AbortController, another check holding the press's lookup lock:
//                                 the check stops at once ("cannot wait for it safely"), no GET, no lock request left waiting. R76
//                                 waited with no end
//   l2_lock_wait_real_duration    L2 (Astra's request): the bounded wait measured once at its real duration (75 s): the check gives up
//                                 after it, no GET
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H69 } = require('./r69_workflow.js');
const { helpers: H74 } = require('./r74_workflow.js');
const R75 = require('./r75_workflow.js');
const { until } = H;
const { siPage, storedView, plainRow, PLAIN, kept, keyOf, press, tablet, NOT_VISIBLE, unwrap } = H69;
const { rowEntry, gid, selStatus } = H74;
const { pagedRows, openRow, refresh, ref, FMT, LOOKUP_ONLY, CHECK_BTN, SEND_AGAIN_BTN, empty, said } = R75.helpers;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  fs.mkdirSync(dir, { recursive: true });
  await page.screenshot({ path: path.join(dir, `r77_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: false });
};
const GONE_HERE = 'This result is no longer kept on this tablet as this screen showed it: another result is kept for this booking version now, or a newer version of the register app took it over. Nothing was read or sent. Close this to see what is kept now.';
const SLOT_UNKNOWN = 'This tablet cannot read what it keeps for this result just now, so nothing was read or sent. Close this and check again; if it keeps happening, reload the register.';
const LOCK_BUSY = 'Another tab is checking this result now. This browser cannot wait for it safely, so nothing was read or sent from here. Check again once that check has finished.';
const LOCK_TIMEOUT = 'Another tab is still checking this result and has not finished after more than a minute. It may be a tab of an earlier register version that was signed out during its check. Nothing was read or sent from here. Close or reload every other tab of the register on this tablet, then check again.';
const NOT_FOUND = { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.' } };
const mine = keyOf(42, 1952, 1);
const holdLock = (page, key) => page.evaluate(([uid, id, v]) => { navigator.locks.request(`rjwl-oc-check-${location.host}-${uid}-${id}-${v}`, () => new Promise(() => { })); }, key.match(/:(\d+):([0-9a-f-]+):(\d+)$/).slice(1));
const pendingChecks = page => page.evaluate(async () => ((await navigator.locks.query()).pending || []).map(l => l.name).filter(n => n.startsWith('rjwl-oc-check-')).length);

/** H1, Astra's case: an R75 press with a carried-over check marker, storage capped at its length. */
async function h1_capped_migration_keeps_lo(browser, base) {
  for (const room of ['takeover fits', 'nothing fits']) {
    const context = await browser.newContext(tablet());
    // the tablet keeps no longer record than the cap (an outcome key only; the cap itself sits under a key of its own)
    await context.addInitScript(() => {
      const set = Storage.prototype.setItem, get = Storage.prototype.getItem;
      Storage.prototype.setItem = function (k, v) {
        const cap = Number(get.call(this, '__r77cap') || 0);
        if (cap && String(k).startsWith('qr-reg-outcome-pending:') && String(v).length > cap) throw new DOMException('Synthetic: storage full', 'QuotaExceededError');
        return set.call(this, k, v);
      };
    });
    try {
      const A = await siPage(browser, base, () => [plainRow()], () => 'abort', () => empty(), { context });
      await press(A.page, A.row(PLAIN), 'Rework PASS');                             // the reply is lost: one POST
      await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      // the press as R75 keeps it while a check of an earlier tab is carried over: { oc: 4 }, `check` and `upg`, no `lo`
      const r75 = await A.page.evaluate(([k, room]) => {
        const p = JSON.parse(localStorage.getItem(k)).press; delete p.lo; p.check = 'c'.repeat(32); p.upg = true;
        // Install both in a single task. No migration may run between the fixture write and its cap.
        const t = JSON.stringify({ oc: 4, press: p });
        localStorage.setItem(k, t);
        localStorage.setItem('__r77cap', String(room === 'takeover fits' ? t.length : t.length - 2));
        return t;
      }, [mine, room]);
      const cap = room === 'takeover fits' ? r75.length : r75.length - 2;
      await A.page.close();
      const B = await siPage(browser, base, () => [plainRow()], () => 'abort', () => empty(), { context, st: A.st });
      await B.page.waitForTimeout(800);
      assert.equal((await kept(B.page))[mine], r75, `${room}: the migration could not be kept: the original bytes stay`);
      for (const round of [1, 2]) {
        await B.banner.getByRole('button', { name: CHECK_BTN }).first().click();
        await until(B.page, () => A.st.gets.length === round, `${room}: checked (${round})`);
        await B.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 6000 });
        await B.page.waitForTimeout(300);
        const text = (await kept(B.page))[mine];
        console.log(`  r77 H1 ${room} check ${round}: kept ${text.length}/${cap} bytes, said: ${(await said(B.dlg)).slice(0, 140)}`);
        assert.equal(await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, `${room} check ${round}: never "Send the same result again"`);
        if (room === 'takeover fits') {
          const p = unwrap(text);
          assert.equal(JSON.parse(text).oc, FMT, 'rewritten by its check in this build\'s format');
          assert.equal(p.lo, true, 'still lookup-only');
          assert.equal(p.check, undefined, 'the empty answer cleared its own marker only');
          await B.dlg.getByText(LOOKUP_ONLY).waitFor({ timeout: 2000 });
          if (round === 1) await shot(B.page, 'h1_capped_lookup_only');
        } else assert.equal(text, r75, 'nothing fits: the original bytes stay exactly');
        await B.page.locator('#dlgOk').click();
      }
      assert.equal(A.st.decided.length, 1, `${room}: one POST in all`);
      assert.deepEqual(A.st.errors, []);
    } finally { await context.close(); }
  }
}

/** H2, Astra's case: page 52, two chosen (one on screen, one beyond the pages read again): the confirmation counts both. */
async function h2_page52_confirmation_total(browser, base) {
  for (const details of [true, false]) {
    const list = () => Array.from({ length: 52 }, (_, i) => rowEntry(i + 1, 'Submitted'));
    const resolve = details ? null : found => found.map(e => e.submissionId === gid(52) ? (({ payload, ...rest }) => rest)(e) : e);
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { per: 1, resolve });
    try {
      await openRow(page);
      const cards = page.locator('#rowDrill li.entry');
      for (let n = 1; n < 52; n++) {
        await page.locator('#rowMore').click();
        await until(page, async () => (await cards.count()) === n + 1, `page ${n + 1}`);
      }
      for (const n of [1, 52]) await page.getByLabel(new RegExp('Select booking: entry ' + gid(n).slice(0, 8))).check();
      await until(page, async () => /Selected: 2 of 52/.test(await selStatus(page)), 'bookings 1 and 52 chosen');
      await refresh(page, st);
      await until(page, async () => (await cards.count()) === 51, 'read again as far as its bound (51 bookings)');
      assert.ok(st.resolves >= 1, 'the chosen bookings were looked up');
      assert.equal(await page.locator('ul.stale').count(), 0, 'neither is called changed');
      if (!details) {
        await page.locator('#selMissing').waitFor({ timeout: 3000 }).catch(async () => assert.fail('a member without its details is said: ' + await said(page.locator('#rowDrill'))));
        assert.equal(await page.locator('#selConfirm').isDisabled(), true, 'Confirm stays off');
        await shot(page, 'h2_member_details_missing');
        assert.equal(st.groups.length, 0);
        continue;
      }
      assert.equal(await page.locator('#selConfirm').isDisabled(), false, 'Confirm on');
      await page.locator('#selConfirm').click();
      const dlg = page.locator('#dlg');
      await dlg.getByText('2 bookings, 2 wheels, each at the version shown.', { exact: true }).waitFor({ timeout: 3000 })
        .catch(async () => assert.fail('the wheel total of both members: ' + await said(dlg)));
      const members = await dlg.locator('ol.members li').allInnerTexts();
      console.log('  r77 H2 confirmation members: ' + members.join(' | '));
      assert.equal(members.length, 2);
      for (const [i, n] of [[0, 1], [1, 52]]) {
        assert.ok(members[i].startsWith(`Entry ${ref(n)} · version 1 · `), `member ${n} by its entry and version: ${members[i]}`);
        assert.match(members[i], /booked by Demo PE-1 at /, `member ${n} with its maker (from its own entry)`);
      }
      await shot(page, 'h2_page52_confirmation');
      await page.locator('#dlgOk').click();
      await until(page, async () => (await page.locator('#selResult').count()) === 1, 'confirmed');
      assert.deepEqual(st.groups.map(g => g.items), [[{ submissionId: gid(1), version: 1 }, { submissionId: gid(52), version: 1 }]], 'sent: exactly those two at version 1');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M1, Astra's case: the lookup's answer comes before a card still on screen. */
async function m1_resolution_before_card(browser, base) {
  for (const mode of ['omitted', 'failed']) {
    const list = () => [1, 2, 3].map(n => rowEntry(n, 'Submitted'));
    let answer = null;
    const resolve = found => answer === 'omitted' ? found.filter(e => e.submissionId !== gid(2)) : answer === 'failed' ? { status: 500, json: { title: 'Synthetic: lookup failed.' } } : null;
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { resolve });
    try {
      await openRow(page);
      await page.getByLabel(new RegExp('Select booking: entry ' + gid(2).slice(0, 8))).check();
      await until(page, async () => /Selected: 1 of 3/.test(await selStatus(page)), 'booking 2 chosen');
      answer = mode;
      await refresh(page, st);
      await until(page, async () => (st.resolves || 0) >= 1 && (await page.locator('#selStatus').count()) === 1, 'looked up');
      assert.equal(await page.locator('#card-' + gid(2)).count(), 1, 'its card is still on screen');
      if (mode === 'omitted') {
        const item = page.locator('ul.stale li');
        await item.first().waitFor({ timeout: 3000 }).catch(async () => assert.fail('the lookup comes first: ' + await said(page.locator('#rowDrill'))));
        assert.match(await item.innerText(), new RegExp(`Booking ${ref(2).replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}, version 1.*no longer in this row`));
        await shot(page, 'm1_resolution_before_card');
      } else {
        await page.getByText('could not be checked just now', { exact: false }).waitFor({ timeout: 3000 })
          .catch(async () => assert.fail('a failed lookup says Press Refresh: ' + said(page.locator('#rowDrill'))));
      }
      assert.equal(await page.locator('#selConfirm').isDisabled(), true, mode + ': Confirm off');
      assert.equal(st.groups.length, 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** L1, Astra's case: a held press whose slot then holds another press (or cannot be read): Check again reads nothing. */
async function l1_held_press_slot_replaced(browser, base) {
  for (const slot of ['another press', 'unreadable']) {
    const one = (id, n) => n === 1 ? NOT_FOUND : empty();
    const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', one);
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      await dlg.getByRole('button', { name: CHECK_BTN }).first().click();         // refused: kept for the HOD
      await until(page, () => st.gets.length === 1, 'looked up');
      await until(page, async () => unwrap((await kept(page))[mine]).hold === 'not_found', 'the hold is saved with the press');
      await page.locator('#dlgOk').click();
      // checked again: nothing recorded, the press is held: its dialog offers "Check again"
      await page.locator('#ocBanner').getByRole('button', { name: CHECK_BTN }).first().click();
      await until(page, () => st.gets.length === 2, 'looked up again');
      await dlg.getByRole('button', { name: 'Check again' }).waitFor({ timeout: 4000 }).catch(async () => assert.fail('held: ' + await said(dlg)));
      let other = null;
      if (slot === 'another press') other = await page.evaluate(k => { const r = JSON.parse(localStorage.getItem(k)); r.press.pid = 'e'.repeat(32); delete r.press.hold; const t = JSON.stringify(r); localStorage.setItem(k, t); return t; }, mine);
      else await page.evaluate(k => { const g = Storage.prototype.getItem; Storage.prototype.getItem = function (x) { if (x === k) throw new DOMException('Synthetic: unreadable', 'SecurityError'); return g.call(this, x); }; }, mine);
      await dlg.getByRole('button', { name: 'Check again' }).click();
      await dlg.getByText(slot === 'another press' ? GONE_HERE : SLOT_UNKNOWN).waitFor({ timeout: 4000 }).catch(async () => assert.fail(`${slot}: stopped before the GET: ${await said(dlg)}`));
      assert.equal(st.gets.length, 2, slot + ': no further GET');
      if (other) assert.equal((await kept(page))[mine], other, 'the other press is left exactly');
      await shot(page, slot === 'another press' ? 'l1_held_slot_replaced' : 'l1_slot_unreadable');
      assert.equal(st.decided.length, 1);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** L2, Astra's case: Web Locks without AbortController: a check that would have to wait stops at once. */
async function l2_no_abortcontroller_stops(browser, base) {
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', () => empty());
  try {
    await press(page, row(PLAIN), 'Rework PASS');
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await holdLock(page, mine);                                                    // another check holds the press's lookup lock
    await page.evaluate(() => { delete window.AbortController; });                // this browser has no AbortController
    const t0 = Date.now();
    await dlg.getByRole('button', { name: CHECK_BTN }).first().click();
    await dlg.getByText(LOCK_BUSY).waitFor({ timeout: 4000 }).catch(async () => assert.fail('stopped at once: ' + await said(dlg)));
    console.log(`  r77 L2 without AbortController: stopped after ${Date.now() - t0} ms`);
    assert.ok(Date.now() - t0 < 4000);
    assert.equal(st.gets.length, 0, 'no GET');
    assert.equal(await pendingChecks(page), 0, 'no lock request left waiting (the holder\'s own is held, not pending)');
    await shot(page, 'l2_no_abortcontroller');
    assert.equal(st.decided.length, 1);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** L2, Astra's request: the wait for another tab's lookup, measured once at its real duration (75 s). */
async function l2_lock_wait_real_duration(browser, base) {
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', () => empty());
  try {
    await press(page, row(PLAIN), 'Rework PASS');
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await holdLock(page, mine);
    const t0 = Date.now();
    await dlg.getByRole('button', { name: CHECK_BTN }).first().click();
    await dlg.getByText(LOCK_TIMEOUT).waitFor({ timeout: 90000 }).catch(async () => assert.fail('the wait is bounded: ' + await said(dlg)));
    const s = (Date.now() - t0) / 1000;
    console.log(`  r77 L2 real lock wait: gave up after ${s.toFixed(1)} s (bound 75 s), GETs ${st.gets.length}`);
    assert.ok(s >= 74.5 && s <= 80, 'about 75 s: ' + s);
    assert.equal(st.gets.length, 0, 'no GET');
    assert.equal(st.decided.length, 1);
    assert.deepEqual(st.errors, []);
    module.exports.measured = { lockWaitSeconds: Number(s.toFixed(1)) };
  } finally { await context.close(); }
}

const checks = { h1_capped_migration_keeps_lo, h2_page52_confirmation_total, m1_resolution_before_card, l1_held_press_slot_replaced, l2_no_abortcontroller_stops, l2_lock_wait_real_duration };
module.exports = async function r77(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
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
      try { await run(browser, base); pass++; console.log(`PASS: r77_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r77_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r77_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
