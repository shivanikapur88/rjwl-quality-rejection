// R71 (Astra's review of R70): a rework PASS/FAIL whose second send was started (in this tab or another) is marked "resent" in its
// slot, under the signer's lock, BEFORE that send; the refusal of its FIRST send then never clears it (the stored decision of the
// version pressed decides); a press is cleared once established whatever it records about itself; every present copy of the stored
// note must agree (the `outcomes` entry, its signed decision row and the current `outcome`), else the press is kept and "Still not
// confirmed"; a second send refused not_reviewer or not_found with nothing stored keeps the press for the HOD in its slot ("hold"), so
// "Check again", another tab and every screen keep it lookup-only until a check settles it; the note is trimmed of the same characters
// as on the server. Loopback API answers only (no database); every name, number and figure is synthetic.
// Run alone (node tools/register/e2e/r71_workflow.js) or from b14_recovery.js. With R6X_SHOTS=<dir> the new tablet states are saved
// as r71_*_tablet.jpg (800x1280, 1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its wwwroot), as
// the before/after run against the R70 tablet code does.
// Each check is one of:
//   h1_late_first_404_after_resend    H1 (Astra's two-tab case): tab A's first send is held; tab B checks the same press (nothing
//                                      visible), sends it again and loses that reply; A's first send is then refused 404 not_found. The
//                                      press stays in both tabs (marked resent, then held for the HOD), A is shown the stored decision,
//                                      never "Rework result not recorded", and a FAIL pressed in B is not sent
//   h1_late_first_confirm_after_resend H1: the same, but A's first send is then confirmed: the press is cleared in both tabs although
//                                      B marked it resent
//   m2_notes_disagree_not_confirmed    M2: a reply whose `outcomes` entry carries note A while its signed decision row and `outcome`
//                                      carry note B is not "recorded": kept, and the check says "Still not confirmed"; the same with the
//                                      entry and `outcome` agreeing but the decision row differing; an older reply with no note in
//                                      `outcomes` still confirms from the decision row
//   m3_hold_survives_check_again       M3 (Astra's case): a lost reply, a second send refused not_reviewer, nothing on v1: no "Send the
//                                      same result again" in that dialog, after "Check again", in another tab (a fresh page reading the
//                                      slot) and from the banner; the banner says why; a check that finds the result settles it
//   l1_note_trimmed_like_the_server    L1: a note pressed as U+0085 SYN U+0085 is kept and sent as SYN and confirmed by the server's SYN
//                                      (R70 kept U+0085 and read the honest reply as another note)
//   hi_new_messages                    the new sentence in Hindi
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H65 } = require('./r65_workflow.js');
const { helpers: H69 } = require('./r69_workflow.js');
const { until } = H;
const { toastAfter } = H65;
const { siPage, storedView, rawOf, plainRow, plainPass, PLAIN, kept, keyOf, press, checkStored, deferred, NO_REPLY, NOT_VISIBLE, WAITING, STILL, RECORDED, unwrap, wrap } = H69;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  await page.screenshot({ path: path.join(dir, `r71_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: true });
};
const FIRST_REFUSED = 'The register refused this send, but meanwhile the result was sent again or checked (in this or another tab), so this tablet checked what is stored for the version you pressed.';
const NOT_REVIEWER = 'You no longer review this booking\'s shop and shift. The result you pressed is kept on this tablet for the HOD to reconcile.';
const GONE = 'This booking cannot be read from the server now: you may no longer review its shop and shift. The result you pressed is kept on this tablet for the HOD to reconcile.';
const ANSWERED = 'The server answered, but its reply did not confirm what was recorded, so this tablet does not say the result was recorded. Do not record it again before checking.';
const DISAGREE = 'Still not confirmed: the stored records of this booking disagree, so this tablet cannot say what was recorded. Ask the HOD before recording anything.';
const NOT_FOUND = { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.' } };
const NOT_REV = { status: 403, json: { code: 'not_reviewer', title: 'You do not review this shop and shift.' } };
const SEND_AGAIN_BTN = 'Send the same result again';
const empty = () => ({ json: storedView(plainRow, { outcomes: [] }) });
const parsed = o => Object.fromEntries(Object.entries(o).map(([k, v]) => [k, unwrap(v)]));
/** the kept presses `o` with `marks` recorded (resent, hold), as parsed objects */
const marked = (o, marks) => Object.fromEntries(Object.entries(parsed(o)).map(([k, v]) => [k, { ...v, ...marks }]));
const noResend = async (dlg, what) => assert.equal(await dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, what + ': "Send the same result again" is not offered');

/** H1, Astra's two-tab case: a late 404 to the FIRST send after another tab sent the same press again. */
async function h1_late_first_404_after_resend(browser, base) {
  const aReply = deferred();
  const posts = [() => aReply.p, () => 'abort'];
  const A = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1](), () => empty());
  try {
    await press(A.page, A.row(PLAIN), 'Rework PASS');                         // A: the reply is held
    await until(A.page, () => A.st.decided.length === 1, 'A sent');
    const first = await kept(A.page);
    assert.deepEqual(Object.keys(first), [keyOf(42, 1952)]);
    // tab B of the same browser: the press is listed; its check finds nothing on v1 yet; it sends the same result again, reply lost
    const B = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1](), () => empty(), { context: A.context, st: A.st });
    await B.banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await checkStored(B.page, B.dlg, B.banner);
    await B.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();
    await until(B.page, () => A.st.decided.length === 2, 'B sent again');
    await B.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await B.dlg.getByText(NO_REPLY).waitFor({ timeout: 2000 });
    assert.deepEqual(A.st.decided[1].body, A.st.decided[0].body, 'the identical request');
    assert.equal(Object.keys(await kept(B.page)).length, 1, 'kept in B');
    await B.page.locator('#dlgCancel').click();
    // A's first send is refused 404 not_found now: never "Rework result not recorded"; the stored decision decides and keeps it
    aReply.release(NOT_FOUND);
    await A.dlg.getByRole('heading', { name: 'Stored rework result' }).or(A.dlg.getByRole('heading', { name: 'Rework result not recorded' })).waitFor({ timeout: 6000 });
    assert.equal(await A.dlg.getByRole('heading', { name: 'Rework result not recorded' }).count(), 0,
      `the late refusal of the first send was taken as the press's answer, the press ${Object.keys(await kept(A.page)).length ? 'kept' : 'cleared in both tabs'}`);
    await A.dlg.getByText(FIRST_REFUSED).waitFor({ timeout: 2000 });
    await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 2000 });
    await A.dlg.getByText(GONE).waitFor({ timeout: 2000 });
    await A.dlg.getByText(STILL).waitFor({ timeout: 2000 });
    await noResend(A.dlg, 'A, after the 404');
    // the press records that a second send was started (before it was sent) and that it is held for the HOD
    const held = marked(first, { resent: true, sending: true, hold: 'not_found' });
    assert.deepEqual(parsed(await kept(A.page)), held, 'kept in A, resent and held for the HOD');
    assert.deepEqual(parsed(await kept(B.page)), held, 'kept in B');
    await shot(A.page, 'h1_late_first_404_kept');
    await A.page.locator('#dlgOk').click();
    // a FAIL pressed in B on that version is not reserved or sent
    await B.row(PLAIN).getByRole('button', { name: 'Rework FAIL' }).click();
    await B.dlg.getByRole('heading', { name: 'A result is already waiting' }).waitFor({ timeout: 4000 });
    await B.dlg.getByText(WAITING).waitFor({ timeout: 2000 });
    await shot(B.page, 'h1_other_tab_fail_not_sent');
    assert.equal(A.st.decided.length, 2, 'no FAIL sent for that version');
    assert.deepEqual(parsed(await kept(B.page)), held);
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** H1: the same, but the first send is then confirmed: cleared in both tabs (the same press, although marked resent). */
async function h1_late_first_confirm_after_resend(browser, base) {
  const aReply = deferred();
  const posts = [() => aReply.p, () => 'abort'];
  const A = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1](), () => empty());
  try {
    await press(A.page, A.row(PLAIN), 'Rework PASS');
    await until(A.page, () => A.st.decided.length === 1, 'A sent');
    const B = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1](), () => empty(), { context: A.context, st: A.st });
    await B.banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await checkStored(B.page, B.dlg, B.banner);
    await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();
    await B.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    assert.equal(Object.values(parsed(await kept(B.page)))[0].resent, true);
    await toastAfter(A.page, async () => aReply.release({ json: storedView(plainRow, { outcomes: [{ ...plainPass(), note: null }] }) }), 'Rework PASS recorded.', 'the first send confirmed');
    assert.deepEqual(await kept(A.page), {}, 'cleared: the same press');
    assert.deepEqual(await kept(B.page), {});
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** M2: copies of the stored note that disagree never confirm a press. */
async function m2_notes_disagree_not_confirmed(browser, base) {
  const A = 'Synthetic note A', B = 'Synthetic note B';
  const pass = note => ({ ...plainPass(), note });
  const row = note => ({ ...rawOf(plainPass()), note });
  const cases = [
    ['entry A; decision and outcome B', () => storedView(plainRow, { outcomes: [pass(A)], raws: [row(B)], outcome: pass(B) })],
    ['entry and outcome A; decision B', () => storedView(plainRow, { outcomes: [pass(A)], raws: [row(B)], outcome: pass(A) })],
    ['entry and decision A; outcome B', () => storedView(plainRow, { outcomes: [pass(A)], raws: [row(A)], outcome: pass(B) })],
  ];
  for (const [what, view] of cases) {
    const { st, context, page, row: r, dlg } = await siPage(browser, base, () => [plainRow()], () => ({ json: view() }), () => ({ json: view() }));
    try {
      await page.evaluate(() => { document.getElementById('toast').textContent = ''; });
      await r(PLAIN).getByRole('button', { name: 'Rework PASS' }).click();
      await page.locator('#dlg textarea').fill(A);
      await page.locator('#dlgOk').click();
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).or(page.locator('#toast', { hasText: 'Rework PASS recorded.' })).waitFor({ timeout: 6000 });
      assert.equal(await page.locator('#toast').innerText().catch(() => ''), '', what + ': said "Rework PASS recorded." and cleared the press');
      await dlg.getByText(ANSWERED).waitFor({ timeout: 2000 });
      assert.equal(Object.keys(await kept(page)).length, 1, what + ': kept');
      await page.locator('#dlgOk').click();   // Check the stored decision
      await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
      await dlg.getByText(DISAGREE).waitFor({ timeout: 2000 });
      assert.equal(await dlg.getByText(RECORDED).count(), 0, what + ': not "recorded as pressed"');
      assert.equal(Object.keys(await kept(page)).length, 1, what + ': still kept');
      if (what.startsWith('entry A;')) await shot(page, 'm2_notes_disagree');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // an older reply (no note in `outcomes`): the decision row's note is the stored one, and it confirms
  const older = () => storedView(plainRow, { outcomes: [plainPass()].map(o => { const { note, ...rest } = { ...o, note: undefined }; return rest; }), raws: [row(A)] });
  const { st, context, page, row: r } = await siPage(browser, base, () => [plainRow()], () => ({ json: older() }), () => ({ json: older() }));
  try {
    await r(PLAIN).getByRole('button', { name: 'Rework PASS' }).click();
    await page.locator('#dlg textarea').fill(A);
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'Rework PASS recorded.', 'older reply confirmed from the decision row');
    assert.deepEqual(await kept(page), {});
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M3, Astra's case: "kept for the HOD" lasts beyond one dialog. */
async function m3_hold_survives_check_again(browser, base) {
  const gets = [empty, empty, empty, empty, empty, () => ({ json: storedView(plainRow, { outcomes: [{ ...plainPass(), note: null }] }) })];
  const posts = ['abort', NOT_REV];
  const A = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1] || 'abort', (id, n) => gets[Math.min(n, gets.length) - 1]());
  try {
    await press(A.page, A.row(PLAIN), 'Rework PASS');
    await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    const first = await kept(A.page);
    await checkStored(A.page, A.dlg);
    await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await A.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();
    await until(A.page, () => A.st.gets.length === 2, 'checked after the refusal');
    await A.dlg.getByText(NOT_REVIEWER).waitFor({ timeout: 4000 });
    await noResend(A.dlg, 'the first dialog');
    // Check again: the same empty booking: still held (R70 offered "Send the same result again" again, and a third POST)
    await A.dlg.getByRole('button', { name: 'Check again' }).click();
    await until(A.page, () => A.st.gets.length === 3, 'checked again');
    await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await A.dlg.getByText(NOT_REVIEWER).waitFor({ timeout: 2000 });
    await noResend(A.dlg, 'after Check again');
    assert.deepEqual(parsed(await kept(A.page)), marked(first, { resent: true, sending: true, hold: 'not_reviewer' }), 'held in its slot');
    await shot(A.page, 'm3_hold_after_check_again');
    await A.page.locator('#dlgOk').click();
    // the banner says why, and its check keeps it lookup-only
    await A.banner.getByText(NOT_REVIEWER).waitFor({ timeout: 4000 });
    await checkStored(A.page, A.dlg, A.banner);
    await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await noResend(A.dlg, 'from the banner');
    await A.page.locator('#dlgOk').click();
    // another tab (a fresh page that reads the slot): the same
    const B = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1] || 'abort', (id, n) => gets[Math.min(n, gets.length) - 1](), { context: A.context, st: A.st });
    await B.banner.getByText(NOT_REVIEWER).waitFor({ timeout: 4000 });
    await shot(B.page, 'm3_hold_other_tab');
    await checkStored(B.page, B.dlg, B.banner);
    await B.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await noResend(B.dlg, 'in another tab');
    await B.page.locator('#dlgOk').click();
    assert.equal(A.st.decided.length, 2, 'never sent a third time');
    // a check that finds the result settles it
    await checkStored(B.page, B.dlg, B.banner);
    await B.dlg.getByText(RECORDED).waitFor({ timeout: 4000 });
    assert.deepEqual(await kept(B.page), {}, 'settled');
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** L1: the note is trimmed of the same characters as on the server. */
async function l1_note_trimmed_like_the_server(browser, base) {
  const view = () => storedView(plainRow, { outcomes: [{ ...plainPass(), note: 'SYN' }], raws: [{ ...rawOf(plainPass()), note: 'SYN' }] });
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => ({ json: view() }), () => ({ json: view() }));
  try {
    await row(PLAIN).getByRole('button', { name: 'Rework PASS' }).click();
    await page.locator('#dlg textarea').fill('\u0085SYN\u0085');
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'Rework PASS recorded.', 'the honest reply confirms');
    assert.equal(await dlg.getByRole('heading', { name: 'A rework result is already stored' }).count(), 0, 'not read as another note');
    assert.equal(st.decided[0].body.note, 'SYN', 'kept and sent trimmed as the server trims');
    assert.deepEqual(await kept(page), {});
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The new sentence in Hindi. */
async function hi_new_messages(browser, base) {
  const { context, page, st } = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), () => empty());
  try {
    const missing = await page.evaluate(list => list.filter(s => !I18N.has(s)), [FIRST_REFUSED]);
    assert.deepEqual(missing, [], 'every new sentence has Hindi');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h1_late_first_404_after_resend, h1_late_first_confirm_after_resend, m2_notes_disagree_not_confirmed, m3_hold_survives_check_again,
  l1_note_trimmed_like_the_server, hi_new_messages };
module.exports = async function r71(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;

/** Run alone: serves the register (this checkout's wwwroot, or R6X_WWW=<dir>) on loopback and prints one PASS/FAIL line per check. */
async function standalone() {
  const http = require('node:http'), fs = require('node:fs');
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
      try { await run(browser, base); pass++; console.log(`PASS: r71_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r71_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r71_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
