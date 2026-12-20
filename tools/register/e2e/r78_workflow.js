// R78 (Astra's review of R77): the tablet's part. Loopback API answers only (no database); every name, number and figure is synthetic.
// Run alone (node tools/register/e2e/r78_workflow.js [check ...]). With R6X_SHOTS=<dir> the new tablet states are saved as
// r78_*_tablet.jpg (800x1280, 1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its wwwroot), as the
// before/after run against the R77 tablet code does.
// Each check is one of:
//   m1_lookup_newer_than_card     M1 (Astra's case): a Submitted v1 booking chosen; the row is read again and still shows its v1 card,
//                                 while the lookup of the chosen booking answers v2. The choice is CHANGED ("version 1 on this
//                                 screen, version 2 in the register now: choose it again"), Confirm is off, nothing is sent. R77
//                                 judged it by the v1 card and kept Confirm on. A second case: the lookup says the booking was
//                                 verified meanwhile while the card still offers it (decided meanwhile, Confirm off)
//   m2_member_contradiction       M2 (Astra's case): a chosen booking whose entry contradicts what the confirmation would show:
//                                 quantity 0 beside payload quantity 1, a fractional quantity, an array payload, an empty booking
//                                 time, no maker's name, and (from the lookup) quantity 0 beside a card that agrees. Each keeps
//                                 Confirm off and says the booking could not be shown in full; nothing is sent. A booking that agrees
//                                 is confirmable. R77 accepted every one of these
//   l1_free_lock_bounded          L1 (Astra's case): Web Locks without AbortController, the press's lookup lock FREE: this check takes
//                                 it and its GET never answers. After the real bound (60 s) the check ends ("did not answer within a
//                                 minute"), the lock is released, a second check reads the server at once (not "another tab is
//                                 checking"), and the first GET's late answer (a recorded PASS) is not used: the press stays as it
//                                 was. R77 kept the lock for as long as that GET stayed open
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H69 } = require('./r69_workflow.js');
const { helpers: H74 } = require('./r74_workflow.js');
const R75 = require('./r75_workflow.js');
const { until } = H;
const { siPage, storedView, plainRow, plainPass, PLAIN, kept, keyOf, press, deferred } = H69;
const { rowEntry, gid, selStatus } = H74;
const { pagedRows, openRow, refresh, ref, CHECK_BTN, empty, said } = R75.helpers;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  fs.mkdirSync(dir, { recursive: true });
  await page.screenshot({ path: path.join(dir, `r78_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: false });
};
const LOCK_BUSY = 'Another tab is checking this result now. This browser cannot wait for it safely, so nothing was read or sent from here. Check again once that check has finished.';
const NO_ANSWER = 'did not answer within a minute';
const MISSING = /could not be shown in full/;
const mine = keyOf(42, 1952, 1);
const esc = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const choose = async (page, n) => page.getByLabel(new RegExp('Select booking: entry ' + gid(n).slice(0, 8))).check();
const heldChecks = page => page.evaluate(async () => ((await navigator.locks.query()).held || []).map(l => l.name).filter(n => n.startsWith('rjwl-oc-check-')).length);

/** M1, Astra's case: the row still shows the v1 card; the lookup of the chosen booking says v2 (or decided). */
async function m1_lookup_newer_than_card(browser, base) {
  for (const mode of ['v2 in the lookup', 'decided in the lookup']) {
    const list = () => [1, 2, 3].map(n => rowEntry(n, 'Submitted'));               // every read of the row: booking 2 at v1
    let answer = false;
    const resolve = found => answer ? found.map(e => e.submissionId !== gid(2) ? e : mode === 'v2 in the lookup' ? rowEntry(2, 'Submitted', 2) : rowEntry(2, 'Verified')) : null;
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { resolve });
    try {
      await openRow(page);
      await choose(page, 2);
      await until(page, async () => /Selected: 1 of 3/.test(await selStatus(page)), 'booking 2 chosen at v1');
      answer = true;                                                                  // corrected (or decided) before the lookup answers
      await refresh(page, st);
      await until(page, async () => (st.resolves || 0) >= 1 && (await page.locator('#selStatus').count()) === 1, 'looked up');
      assert.equal(await page.locator('#card-' + gid(2)).count(), 1, 'its v1 card is still on screen');
      const item = page.locator('ul.stale li');
      await item.first().waitFor({ timeout: 3000 }).catch(async () => assert.fail(`${mode}: the choice is changed: ` + await said(page.locator('#rowDrill'))));
      const t = await item.innerText();
      console.log(`  r78 M1 ${mode}: ${t.replace(/\s+/g, ' ').slice(0, 200)}`);
      assert.match(t, new RegExp(`Booking ${esc(ref(2))}, version 1`), 'named by its frozen version');
      assert.match(t, mode === 'v2 in the lookup' ? /version 1 on this screen, version 2 in the register now: choose it again|This screen shows version 1\. The register now holds version 2\./ : /decided meanwhile/);
      assert.equal(await page.locator('#selConfirm').isDisabled(), true, mode + ': Confirm off');
      if (mode === 'v2 in the lookup') await shot(page, 'm1_lookup_newer_than_card');
      // a fresh selection starts by taking it out
      await item.getByRole('button', { name: /^Take booking .* out of the selection$/ }).click();
      // R79 (Astra R78 M1): the drill shows the register's looked-up entry where it is the same booking, version and details, so a
      // booking the lookup says is decided is no longer counted as one to decide (R78: "0 of 3" from the card)
      const left = mode === 'v2 in the lookup' ? /Selected: 0 of 3/ : /Selected: 0 of (2|3)/;
      await until(page, async () => left.test(await selStatus(page)), 'taken out');
      assert.equal(st.groups.length, 0, 'nothing sent');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M2, Astra's case: entries that contradict what the confirmation shows are not members. */
async function m2_member_contradiction(browser, base) {
  const R = H74.rowEntry;
  const p1 = R(2, 'Submitted').payload;
  const cases = [
    ['agrees', {}, true],
    ['quantity 0 beside payload quantity 1', { quantity: 0 }, false],
    ['fractional quantity', { quantity: 1.5, payload: { ...p1, quantity: 1.5 } }, false],
    ['array payload', { payload: [p1] }, false],
    ['empty booking time', { createdAt: '' }, false],
    ['no maker name', { makerName: '' }, false],
    ['lookup: quantity 0, card agrees', 'lookup', false],
  ];
  const wrong = [];
  for (const [name, odd, ok] of cases) {
    const list = () => [1, 2, 3].map(n => n === 2 && odd !== 'lookup' ? R(2, 'Submitted', 1, odd) : R(n, 'Submitted'));
    const resolve = odd === 'lookup' ? found => found.map(e => e.submissionId === gid(2) ? { ...e, quantity: 0 } : e) : null;
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { resolve });
    try {
      await openRow(page);
      await choose(page, 2);
      await until(page, async () => /Selected: 1 of 3/.test(await selStatus(page)), 'booking 2 chosen');
      if (odd === 'lookup') { await refresh(page, st); await until(page, async () => (st.resolves || 0) >= 1, 'looked up'); await page.waitForTimeout(200); }
      const off = await page.locator('#selConfirm').isDisabled();
      const text = await said(page.locator('#rowDrill'));
      console.log(`  r78 M2 ${name}: Confirm ${off ? 'off' : 'on'}${MISSING.test(text) ? ', said: could not be shown in full' : ''}`);
      if (!ok && !off) { wrong.push(name); continue; }                                  // every case is tried; the misses are listed at the end
      if (ok) {
        assert.equal(off, false, 'a booking that agrees is confirmable');
        await page.locator('#selConfirm').click();
        await page.locator('#dlg').getByText('1 bookings, 1 wheel, each at the version shown.', { exact: true }).waitFor({ timeout: 3000 });
        await page.locator('#dlgCancel').click();
      } else {
        assert.equal(off, true, name + ': Confirm off');
        // R79 (Astra R78 M1): a lookup whose details differ from the card at the same version is a conflict: the choice is
        // called changed ("The details on this screen differ from the register's…"), which also keeps Confirm off
        if (odd === 'lookup' && /differ from the register's/.test(text)) assert.equal(await page.locator('ul.stale li').count(), 1, name + ': named as changed');
        else {
          assert.match(text, MISSING, name + ': said as not shown in full');
          assert.equal(await page.locator('ul.stale').count(), 0, name + ': not called changed');
        }
        if (name === 'quantity 0 beside payload quantity 1') await shot(page, 'm2_member_contradiction');
      }
      assert.equal(st.groups.length, 0, 'nothing sent');
      assert.deepEqual(st.errors, [], name + ': no page error');
    } finally { await context.close(); }
  }
  assert.deepEqual(wrong, [], 'confirmable although contradictory: ' + wrong.join('; '));
}

/** L1, Astra's case: no AbortController, a FREE lookup lock, a GET that does not answer: bounded, released, the late answer unused. */
async function l1_free_lock_bounded(browser, base) {
  const late = deferred();
  const one = (id, n) => n === 1 ? late.p : { json: storedView(plainRow, { outcomes: [] }) };
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', one);
  try {
    await press(page, row(PLAIN), 'Rework PASS');                                  // the reply is lost: one POST, the press kept
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    const before = (await kept(page))[mine];
    await page.evaluate(() => { delete window.AbortController; });                // this browser has no AbortController
    const t0 = Date.now();
    await dlg.getByRole('button', { name: CHECK_BTN }).first().click();
    await until(page, () => st.gets.length === 1, 'the check reads the server (the lock was free)');
    assert.equal(await heldChecks(page), 1, 'this check holds the press\'s lookup lock while its GET is open');
    await dlg.getByText(NO_ANSWER, { exact: false }).waitFor({ timeout: 75000 }).catch(async () => assert.fail('the check is bounded: ' + await said(dlg)));
    const s = (Date.now() - t0) / 1000;
    console.log(`  r78 L1 free lock, no AbortController, GET unanswered: the check ended after ${s.toFixed(1)} s (bound 60 s); said: ${(await said(dlg)).slice(0, 160)}`);
    assert.ok(s >= 59.5 && s <= 65, 'about 60 s: ' + s);
    await until(page, async () => (await heldChecks(page)) === 0, 'the lock is released');
    await shot(page, 'l1_free_lock_bounded');
    await page.locator('#dlgOk').click();
    // a second check reads the server at once: it is not told that another tab is checking
    const t1 = Date.now();
    await page.locator('#ocBanner').getByRole('button', { name: CHECK_BTN }).first().click();
    await until(page, () => st.gets.length === 2, 'the second check reads the server');
    assert.ok(Date.now() - t1 < 5000);
    await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
    assert.equal(await dlg.getByText(LOCK_BUSY).count(), 0, 'not told to wait for another check');
    await page.locator('#dlgOk').click();
    const between = (await kept(page))[mine];
    // the first GET's late answer: a PASS recorded by this signer. It is not used: the press is not settled or cleared by it
    late.release({ json: storedView(plainRow, { outcomes: [plainPass()] }) });
    await page.waitForTimeout(1500);
    assert.equal((await kept(page))[mine], between, 'the late answer changed nothing on this tablet');
    assert.ok(before && between, 'the press is still kept');
    console.log(`  r78 L1 late answer (a recorded PASS) after the bound: the press is kept unchanged (${between.length} bytes), GETs ${st.gets.length}, POSTs ${st.decided.length}`);
    assert.equal(st.decided.length, 1, 'one POST in all');
    assert.deepEqual(st.errors, []);
    module.exports.measured = { freeLockBoundSeconds: Number(s.toFixed(1)) };
  } finally { await context.close(); }
}

const checks = { m1_lookup_newer_than_card, m2_member_contradiction, l1_free_lock_bounded };
module.exports = async function r78(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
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
      try { await run(browser, base); pass++; console.log(`PASS: r78_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r78_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r78_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
