// R72 (Astra's review of R71): a rework PASS/FAIL kept on the tablet now keeps its identity as `pid` (R70 and R71 kept `pressId`), so
// an R70 or R71 page still open in another tab reads it as a press kept by an earlier app (lookup-only) and never sends it again;
// a second send is marked `sending` with `resent`, under the signer's lock, before it goes, and only that send's own answer clears
// it, so a hold the tablet cannot save leaves the press lookup-only after a reload; the register's own not_found or not_reviewer
// to a CHECK keeps the press for the HOD too (saved with it); a gateway's 403/404 names no reason; every present copy of a stored
// note must agree, and `outcome` and its entry must give the same reason for an unknown binding; a reply to a booking corrected or
// closed since says the result "was already recorded". Loopback API answers only (no database); every name, number and figure is
// synthetic.
// Run alone (node tools/register/e2e/r72_workflow.js [check ...]) or from b14_recovery.js. With R6X_SHOTS=<dir> the new tablet states
// are saved as r72_*_tablet.jpg (800x1280, 1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its
// wwwroot), as the before/after run against the R71 tablet code does. The mixed-build checks serve R70's register.js (commit
// 9609d45, read with git, or from R6X_R70_REGISTER=<file>) to one tab only.
// Each check is one of:
//   h1_r70_tab_cannot_resend_new_press  H1 (Astra's mixed-build case): this tab's first PASS is held; an R70 tab of the same browser
//                                        lists the press and checks it (nothing visible yet) but offers no "Send the same result
//                                        again" (R71 kept `pressId`, and R70 sent it again without marking it: two requests, then
//                                        the late 404 cleared the press); the late 404 then settles it here, one request in all
//   h1_r70_press_sent_again_here_kept   H1: the reverse: an R70 tab's press, its reply held; this tab sends it again (rewritten as
//                                        pid, resent) and loses that reply; R70's late 404 then cannot clear it (its exact text
//                                        changed): kept in both tabs
//   m1_three_notes_disagree             M1 (Astra's case): the `outcomes` entry has no note, the signed decision row A, `outcome` B:
//                                        not "recorded", "Still not confirmed"; and an unknown binding whose `outcome` and entry give
//                                        different reasons: "Still not confirmed" (the same reasons: "recorded, binding unknown")
//   m2_check_404_holds                  M2 (Astra's case 1): a lost reply; the check is refused 404 not_found by the register: held
//                                        for the HOD and saved; a later readable, empty check offers no "Send the same result
//                                        again"; a gateway's 404 without the register's code names no reason and holds nothing
//   m2_hold_write_refused               M2 (Astra's case 2): a second send refused not_reviewer, nothing stored, and the tablet's
//                                        storage refuses the hold: the dialog says it could not be saved; no "Send the same result
//                                        again" after Check again, nor after a reload (the press is still marked sending)
//   wording_already_recorded            a replay to a booking returned since: "Rework PASS was already recorded on version 1."
//   hi_new_messages                     the new sentences in Hindi
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { execFileSync } = require('node:child_process');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H65 } = require('./r65_workflow.js');
const { helpers: H69 } = require('./r69_workflow.js');
const { until } = H;
const { toastAfter } = H65;
const { siPage, storedView, rawOf, outc, plainRow, plainPass, PLAIN, OWN, kept, keyOf, press, checkStored, deferred, NO_REPLY, NOT_VISIBLE, STILL, RECORDED } = H69;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  await page.screenshot({ path: path.join(dir, `r72_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: true });
};
const NOT_REVIEWER = 'You no longer review this booking\'s shop and shift. The result you pressed is kept on this tablet for the HOD to reconcile.';
const GONE = 'This booking cannot be read from the server now: you may no longer review its shop and shift. The result you pressed is kept on this tablet for the HOD to reconcile.';
const DISAGREE = 'Still not confirmed: the stored records of this booking disagree, so this tablet cannot say what was recorded. Ask the HOD before recording anything.';
const HOLD_NOT_SAVED = 'This tablet could not save that this result is kept for the HOD. It is not offered for sending again here, but do not send it again after the app is reloaded: show it to the HOD.';
const SENDING = 'A second send of this result was not answered on this tablet (the app was closed while it was on its way, or this tablet could not save its answer), so it can only be checked here, not sent again. If nothing is recorded on it, the HOD reconciles it.';
const ALREADY = 'Rework {0} was already recorded on version {1}.';
const MINE_UNKNOWN = 'This result of yours is recorded, but the booking it was recorded against could not be established. The HOD reconciles it against the review list; do not record it again.';
const NOT_FOUND = { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.' } };
const NOT_REV = { status: 403, json: { code: 'not_reviewer', title: 'You do not review this shop and shift.' } };
const GATEWAY_404 = { status: 404, json: { title: 'Synthetic gateway: not found.' } };
const SEND_AGAIN_BTN = 'Send the same result again';
const empty = () => ({ json: storedView(plainRow, { outcomes: [] }) });
const parsed = o => Object.fromEntries(Object.entries(o).map(([k, v]) => [k, JSON.parse(v)]));
const one = o => Object.values(parsed(o))[0];
const noResend = async (dlg, what) => assert.equal(await dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, what + ': "Send the same result again" is not offered');

/** R70's tablet code (the build an open page may still run during the upgrade). */
let r70js = null;
function r70Register() {
  if (r70js) return r70js;
  if (process.env.R6X_R70_REGISTER) return (r70js = fs.readFileSync(process.env.R6X_R70_REGISTER, 'utf8'));
  try {
    r70js = execFileSync('git', ['show', '9609d45:src/Quality.Api/wwwroot/register/b14/register.js'], { cwd: path.resolve(__dirname, '../../..'), encoding: 'utf8', maxBuffer: 16 << 20 });
  } catch { assert.fail('the mixed-build checks need R70\'s register.js: run them in a git checkout, or set R6X_R70_REGISTER=<file>'); }
  return r70js;
}
/** Opens another tab of `A`'s browser running R70's register.js (only that tab: the next page that loads it). */
async function r70Tab(browser, base, A, answer, get) {
  const js = r70Register();
  let serve = true;
  await A.context.route('**/register/b14/register.js', route => {
    if (!serve) return route.fallback();
    serve = false;
    return route.fulfill({ status: 200, body: js, contentType: 'text/javascript', headers: { 'Cache-Control': 'no-store' } });
  });
  const B = await siPage(browser, base, () => [plainRow()], answer, get, { context: A.context, st: A.st });
  assert.equal(serve, false, 'the other tab runs R70\'s code');
  const marker = await B.page.evaluate(() => typeof ocSettle);   // R71 added ocSettle: R70 has none
  assert.equal(marker, 'undefined', 'the other tab is R70');
  return B;
}

/** H1, Astra's mixed-build case: an R70 tab does not send this tab's press again. */
async function h1_r70_tab_cannot_resend_new_press(browser, base) {
  const aReply = deferred();
  const posts = [() => aReply.p, () => 'abort', () => 'abort'];
  const A = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1](), () => empty());
  try {
    await press(A.page, A.row(PLAIN), 'Rework PASS');                         // this tab: the reply is held
    await until(A.page, () => A.st.decided.length === 1, 'A sent');
    const first = await kept(A.page);
    const B = await r70Tab(browser, base, A, (c, n) => posts[n - 1](), () => empty());
    await B.banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await checkStored(B.page, B.dlg, B.banner);
    await B.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    const offered = await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count();
    if (offered) {   // the build before R72: the R70 tab sends it again, its reply lost; the late 404 then clears it in both tabs
      await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();
      await until(B.page, () => A.st.decided.length === 2, 'B sent again');
      aReply.release(NOT_FOUND);
      await A.page.waitForTimeout(1500);
      assert.fail(`the R70 tab offered "Send the same result again" and sent the press a second time; after the late 404 the press was ${Object.keys(await kept(A.page)).length ? 'kept' : 'cleared in both tabs'}`);
    }
    await shot(B.page, 'h1_r70_tab_lookup_only');
    assert.match(one(first).pid, /^[0-9a-f]{32}$/, 'kept with pid');
    assert.equal(one(first).pressId, undefined, 'no pressId: an R70/R71 page reads it as lookup-only');
    await B.page.locator('#dlgOk').click();
    assert.equal(A.st.decided.length, 1, 'one request in all');
    assert.deepEqual(await kept(B.page), first, 'the press is unchanged');
    // the late 404 to the only request: a single attempt, so it settles the press ("Rework result not recorded")
    aReply.release(NOT_FOUND);
    await A.dlg.getByRole('heading', { name: 'Rework result not recorded' }).waitFor({ timeout: 6000 });
    assert.deepEqual(await kept(A.page), {}, 'settled by the refusal of its only request');
    assert.equal(A.st.decided.length, 1);
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** H1, the reverse: a press kept by an R70 tab, sent again here, is not cleared by R70's late refusal. */
async function h1_r70_press_sent_again_here_kept(browser, base) {
  const bReply = deferred();
  const posts = [() => bReply.p, () => 'abort'];
  const A = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1](), () => empty());
  try {
    const B = await r70Tab(browser, base, A, (c, n) => posts[n - 1](), () => empty());
    await press(B.page, B.row(PLAIN), 'Rework PASS');                         // the R70 tab: its reply is held
    await until(B.page, () => A.st.decided.length === 1, 'the R70 tab sent');
    const r70 = one(await kept(B.page));
    assert.match(r70.pressId, /^[0-9a-f]{32}$/, 'R70 kept pressId');
    await A.page.reload();
    await A.banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await checkStored(A.page, A.dlg, A.banner);
    await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await A.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();
    await until(A.page, () => A.st.decided.length === 2, 'sent again here');
    await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await A.dlg.getByText(NO_REPLY).waitFor({ timeout: 2000 });
    assert.deepEqual(A.st.decided[1].body, A.st.decided[0].body, 'the identical request');
    const after = one(await kept(A.page));
    await A.page.locator('#dlgCancel').click();
    bReply.release(NOT_FOUND);                                               // R70's first send refused late
    await B.page.waitForTimeout(1500);
    assert.equal(Object.keys(await kept(A.page)).length, 1, 'kept: R70 clears only its exact first text');
    assert.deepEqual(one(await kept(B.page)), after);
    assert.equal(after.resent, true);
    assert.equal(after.pid, r70.pressId, 'the same press, kept as pid');
    assert.equal(after.pressId, undefined);
    assert.equal(after.sending, undefined, 'its reply was lost: no longer sending');
    assert.equal(A.st.decided.length, 2);
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** M1: every present copy of the note, and the unknown binding's reason, must agree. */
async function m1_three_notes_disagree(browser, base) {
  const A = 'Synthetic note A', B = 'Synthetic note B';
  const noNote = o => { const { note, ...rest } = o; return rest; };
  const unk = reason => outc(1, 'ReworkPass', 42, 'unknown', null, null, '10:00', reason);
  const cases = [
    ['entry none, decision A, outcome B', () => storedView(plainRow, { outcomes: [noNote(plainPass())], raws: [{ ...rawOf(plainPass()), note: A }], outcome: { ...plainPass(), note: B } }), DISAGREE],
    ['unknown binding, reasons differ', () => storedView(plainRow, { outcomes: [{ ...unk('synthetic_reason_a'), note: A }], raws: [{ ...rawOf(unk(null)), note: A }], outcome: { ...unk('synthetic_reason_b'), note: A } }), DISAGREE],
    ['unknown binding, same reason', () => storedView(plainRow, { outcomes: [{ ...unk('synthetic_reason_a'), note: A }], raws: [{ ...rawOf(unk(null)), note: A }], outcome: { ...unk('synthetic_reason_a'), note: A } }), MINE_UNKNOWN],
  ];
  for (const [what, view, expect] of cases) {
    const { st, context, page, row: r, dlg } = await siPage(browser, base, () => [plainRow()], () => ({ json: view() }), () => ({ json: view() }));
    try {
      await page.evaluate(() => { document.getElementById('toast').textContent = ''; });
      await r(PLAIN).getByRole('button', { name: 'Rework PASS' }).click();
      await page.locator('#dlg textarea').fill(A);
      await page.locator('#dlgOk').click();
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).or(page.locator('#toast', { hasText: 'Rework PASS recorded.' })).waitFor({ timeout: 6000 });
      assert.equal(await page.locator('#toast').innerText().catch(() => ''), '', what + ': said "Rework PASS recorded." and cleared the press');
      assert.equal(Object.keys(await kept(page)).length, 1, what + ': kept');
      await page.locator('#dlgOk').click();   // Check the stored decision
      await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
      await dlg.getByText(expect).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`${what}: expected "${expect.slice(0, 60)}…", the check said: ${(await dlg.innerText()).replace(/\s+/g, ' ').slice(0, 300)}`));
      assert.equal(await dlg.getByText(RECORDED).count(), 0, what + ': not "recorded as pressed"');
      if (expect === DISAGREE) {
        assert.equal(Object.keys(await kept(page)).length, 1, what + ': still kept');
        if (what.startsWith('entry none')) await shot(page, 'm1_three_notes_disagree');
      }
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M2, Astra's case 1: the register's own 404 to the CHECK holds the press (saved); a gateway's 404 does not. */
async function m2_check_404_holds(browser, base) {
  {
    const gets = [() => NOT_FOUND, empty, empty];
    const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => gets[Math.min(n, gets.length) - 1]());
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      const first = await kept(page);
      await page.locator('#dlgOk').click();   // Check the stored decision: 404 not_found from the register
      await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
      await dlg.getByText(GONE).waitFor({ timeout: 2000 });
      await dlg.getByText(STILL).waitFor({ timeout: 2000 });
      await page.locator('#dlgOk').click();
      // read access restored: the booking is readable and empty: still lookup-only (R71 offered "Send the same result again")
      await checkStored(page, dlg, banner);
      await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
      await noResend(dlg, 'after access is restored');
      await dlg.getByText(GONE).waitFor({ timeout: 2000 });
      assert.deepEqual(one(await kept(page)), { ...one(first), hold: 'not_found' }, 'held, saved with the press');
      await page.locator('#dlgOk').click();
      await banner.getByText(GONE).waitFor({ timeout: 4000 });
      await checkStored(page, dlg, banner);
      await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
      await shot(page, 'm2_check_404_held');
      await dlg.getByRole('button', { name: 'Check again' }).click();
      await until(page, () => st.gets.length === 4, 'checked again');
      await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
      await noResend(dlg, 'after Check again');
      assert.equal(st.decided.length, 1, 'never sent again');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    // a gateway's 404 (no register code): no reason, nothing held; a later readable, empty check offers the second send
    const gets = [() => GATEWAY_404, empty];
    const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => gets[Math.min(n, gets.length) - 1]());
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      const first = await kept(page);
      await page.locator('#dlgOk').click();
      await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
      await dlg.getByText(/^The stored decision could not be read/).waitFor({ timeout: 2000 });
      assert.equal(await dlg.getByText(GONE).count(), 0, 'no reason the register did not give');
      assert.equal(await dlg.getByText(NOT_REVIEWER).count(), 0);
      assert.deepEqual(await kept(page), first, 'unresolved, nothing held');
      await page.locator('#dlgOk').click();
      await checkStored(page, dlg, banner);
      await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
      await dlg.getByRole('button', { name: SEND_AGAIN_BTN }).waitFor({ timeout: 2000 });
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M2, Astra's case 2: the tablet's storage refuses the hold: said so, and the press stays lookup-only, also after a reload. */
async function m2_hold_write_refused(browser, base) {
  // this browser's storage refuses any write that records a hold (Synthetic: a full or failing storage)
  const refuseHold = () => {
    const set = Storage.prototype.setItem;
    Storage.prototype.setItem = function (k, v) { if (String(v).includes('"hold"')) throw new DOMException('Synthetic: storage refused', 'QuotaExceededError'); return set.call(this, k, v); };
  };
  const posts = ['abort', NOT_REV];
  const A = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1] || 'abort', () => empty(), { init: [refuseHold] });
  try {
    await press(A.page, A.row(PLAIN), 'Rework PASS');
    await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    const first = one(await kept(A.page));
    await checkStored(A.page, A.dlg);
    await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await A.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();
    await until(A.page, () => A.st.gets.length === 2, 'checked after the refusal');
    await A.dlg.getByText(NOT_REVIEWER).waitFor({ timeout: 4000 });
    await noResend(A.dlg, 'the first dialog');
    await A.dlg.getByRole('button', { name: 'Check again' }).click();
    await until(A.page, () => A.st.gets.length === 3, 'checked again');
    await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await noResend(A.dlg, 'after Check again (the hold was not saved)');
    // said: not saved; the press is as written before the second send: resent and still sending
    await A.dlg.getByText(HOLD_NOT_SAVED).waitFor({ timeout: 2000 });
    assert.deepEqual(one(await kept(A.page)), { ...first, resent: true, sending: true }, 'resent and sending; no hold saved');
    await shot(A.page, 'm2_hold_not_saved');
    await A.page.locator('#dlgOk').click();
    // reloaded (this page's memory gone): still lookup-only, the banner says why
    await A.page.reload();
    await A.banner.getByText(SENDING).waitFor({ timeout: 6000 });
    await shot(A.page, 'm2_sending_after_reload');
    await checkStored(A.page, A.dlg, A.banner);
    await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await A.dlg.getByText(SENDING).waitFor({ timeout: 2000 });
    await noResend(A.dlg, 'after a reload');
    assert.equal(A.st.decided.length, 2, 'never sent a third time');
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** A replay to a booking returned since is said as the result stored before. */
async function wording_already_recorded(browser, base) {
  const returned = () => { const v = storedView(plainRow, { outcomes: [{ ...plainPass(), note: null }] }); v.submission.status = 'Returned'; return v; };
  const posts = ['abort', { json: returned() }];
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1], () => empty());
  try {
    await press(page, row(PLAIN), 'Rework PASS');
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await page.locator('#dlgOk').click();
    await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await toastAfter(page, () => dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click(), 'Rework PASS was already recorded on version 1.', 'the replay said as stored before');
    assert.deepEqual(await kept(page), {});
    assert.equal(st.decided[1].body.version, 1);
    assert.equal(OWN.length, 36);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The new sentences in Hindi. */
async function hi_new_messages(browser, base) {
  const { context, page, st } = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), () => empty());
  try {
    const missing = await page.evaluate(list => list.filter(s => !I18N.has(s)), [HOLD_NOT_SAVED, SENDING, ALREADY]);
    assert.deepEqual(missing, [], 'every new sentence has Hindi');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h1_r70_tab_cannot_resend_new_press, h1_r70_press_sent_again_here_kept, m1_three_notes_disagree, m2_check_404_holds, m2_hold_write_refused,
  wording_already_recorded, hi_new_messages };
module.exports = async function r72(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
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
      try { await run(browser, base); pass++; console.log(`PASS: r72_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r72_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r72_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
