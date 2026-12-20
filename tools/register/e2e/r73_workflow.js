// R73 (Astra's review of R72): a rework PASS/FAIL kept on the tablet is now kept as { oc: 3, press } (R70, R71 and R72 read only a
// press kept flat, so they read this one as a kept record they cannot read: it stays in its slot, blocks another press of that
// booking version, and they never check, settle, clear or send it); before a check that could need a hold, the check writes its own
// marker (`check`) into the press's slot and reads it back, so a hold the tablet cannot save still leaves the press lookup-only in
// every tab; `sending` stays after a second send until a check settles the press (no third send); a stored note is resolved once
// per version (an entry without a note is not "no note"); a refusal settles a press only with the register's own status, code and
// echo of that very request; a malformed decision time is never a match. Loopback API answers only (no database); every name, number
// and figure is synthetic.
// Run alone (node tools/register/e2e/r73_workflow.js [check ...]) or from b14_recovery.js. With R6X_SHOTS=<dir> the new tablet states
// are saved as r73_*_tablet.jpg (800x1280, 1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its
// wwwroot), as the before/after run against the R72 tablet code does. The mixed-build checks serve the register.js of R70 (9609d45),
// R71 (8573174) and R72 (fb1e058), read with git, or from R6X_R70_REGISTER / R6X_R71_REGISTER / R6X_R72_REGISTER=<file>, to one tab.
// Each check is one of:
//   h1_old_tabs_leave_press     H1 (Astra's case): this tab's first PASS, its reply held; a tab of the same browser running R70, R71
//                               or R72, with every lookup answering a contradictory stored result (another signer's FAIL) or the
//                               register's 404: the old tab lists the press as one it cannot read, offers no check and no second
//                               send, refuses another press of that version without a request, and the exact text survives in both
//                               tabs (R72 wrote the press flat: R70 and R71 checked it, and settled it on a contradictory lookup)
//   h2_two_tabs_hold_refused    H2 (Astra's trial check): two already-open tabs; this tablet's storage refuses the hold. (a) before any
//                               second send: the first reply lost, the check refused 404 by the register: the check's marker stays,
//                               so neither tab offers "Send the same result again" once access is restored (R72: the other tab
//                               sent a second request). (b) after a second send whose reply is lost: still lookup-only in both
//                               tabs, two requests in all. (c) storage refusing every write: the dialog does not promise that other
//                               tabs honour the hold. The POST count and the stored decision count are recorded
//   m1_note_only_in_outcome     M1 (Astra's case): the note missing from the signed row and the entry, another note in `outcome`, PASS
//                               pressed with no note: not "recorded" (the reply nor the check); every copy saying "no note" (null):
//                               recorded
//   m2_refusal_needs_echo       M2 (Astra's case): a 400 with code not_found, a 404 not_found without the register's echo, an echo of
//                               another booking or version: the press stays pending; the register's own 404 for this request settles
//                               it; on a second send, the register's 403 outcome_section_incharge keeps it for the HOD (no third
//                               send) and a 401 leaves it pending
//   l1_malformed_time           L1 (Astra's case): the same decidedAt "not-a-date" in all three copies: not "recorded", kept
//   hi_new_messages             the new sentences in Hindi
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { execFileSync } = require('node:child_process');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H69 } = require('./r69_workflow.js');
const { until, uuid } = H;
const { siPage, storedView, rawOf, outc, plainRow, plainPass, PLAIN, OWN, kept, press, checkStored, deferred, NOT_VISIBLE, STILL, RECORDED, unwrap } = H69;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  await page.screenshot({ path: path.join(dir, `r73_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: true });
};
const UNREADABLE = 'A rework result kept on this tablet cannot be read, so it cannot be checked here. Ask the HOD to check the review list; its text stays on this tablet.';
const GONE = 'This booking cannot be read from the server now: you may no longer review its shop and shift. The result you pressed is kept on this tablet for the HOD to reconcile.';
const DISAGREE = 'Still not confirmed: the stored records of this booking disagree, so this tablet cannot say what was recorded. Ask the HOD before recording anything.';
const HOLD_NOT_SAVED = 'This tablet could not save that this result is kept for the HOD. This screen will not send it again, but another open tab of the register, or the app after a reload, may offer to: do not send it again from anywhere. Show it to the HOD.';
const HOLD_REASON_NOT_SAVED = 'This tablet could not save why this result is kept for the HOD, but it did save that it can only be checked: no tab on this tablet will send it again. Show it to the HOD.';
const SENDING = 'This result was already sent a second time, and that send did not settle what is stored, so it can only be checked now, not sent again. If nothing is recorded on it, the HOD reconciles it.';
const CHECKING = 'Another check of this result on this tablet is under way, or did not finish and could not save its answer, so it can only be checked here, not sent again. If nothing is recorded on it, the HOD reconciles it.';
const NOT_SECTION_INCHARGE = 'You can no longer record rework results for this booking (only the Section Incharge of its shop records them). The result you pressed is kept on this tablet for the HOD to reconcile.';
const NOT_FOUND = { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.' } };
const SEND_AGAIN_BTN = 'Send the same result again';
const CHECK_BTN = 'Check the stored decision';
const empty = () => ({ json: storedView(plainRow, { outcomes: [] }) });
const parsed = o => Object.fromEntries(Object.entries(o).map(([k, v]) => [k, unwrap(v)]));
const one = o => Object.values(parsed(o))[0];
const noResend = async (dlg, what) => assert.equal(await dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, what + ': "Send the same result again" is not offered');
const said = async dlg => (await dlg.innerText()).replace(/\s+/g, ' ').slice(0, 400);

/** The tablet code of an earlier round (the build an open page may still run during the upgrade). */
const OLD = { R70: { ref: '9609d45', env: 'R6X_R70_REGISTER', not: 'ocSettle' }, R71: { ref: '8573174', env: 'R6X_R71_REGISTER', not: 'ocHeldHere' },
  R72: { ref: 'fb1e058', env: 'R6X_R72_REGISTER', not: 'ocCheckStart' } };
const oldJs = {};
function oldRegister(name) {
  if (oldJs[name]) return oldJs[name];
  const o = OLD[name];
  if (process.env[o.env]) return (oldJs[name] = fs.readFileSync(process.env[o.env], 'utf8'));
  try {
    oldJs[name] = execFileSync('git', ['show', `${o.ref}:src/Quality.Api/wwwroot/register/b14/register.js`], { cwd: path.resolve(__dirname, '../../..'), encoding: 'utf8', maxBuffer: 16 << 20 });
  } catch { assert.fail(`the mixed-build checks need ${name}'s register.js: run them in a git checkout, or set ${o.env}=<file>`); }
  return oldJs[name];
}
/** Opens another tab of `A`'s browser running `name`'s register.js (only that tab: the next page that loads it). The register runs in
 *  a closure, so the build is told by the text served: it is the old one, and it lacks what the next round added. */
async function oldTab(browser, base, A, name, answer, get) {
  const js = oldRegister(name);
  assert.ok(!js.includes(`function ${OLD[name].not}(`) && !js.includes(`const ${OLD[name].not} =`), `${name}'s code has no ${OLD[name].not}`);
  let served = false;
  const handler = route => {
    if (served) return route.fallback();
    served = true;
    return route.fulfill({ status: 200, body: js, contentType: 'text/javascript', headers: { 'Cache-Control': 'no-store' } });
  };
  await A.context.route('**/register/b14/register.js', handler);
  const B = await siPage(browser, base, () => [plainRow()], answer, get, { context: A.context, st: A.st });
  await A.context.unroute('**/register/b14/register.js', handler);
  assert.equal(served, true, `the other tab runs ${name}'s code`);
  return B;
}

/** H1, Astra's mixed-build case: an R70, R71 or R72 tab cannot check, settle or send this tab's press. */
async function h1_old_tabs_leave_press(browser, base) {
  const contradictory = () => ({ json: storedView(plainRow, { outcomes: [outc(1, 'ReworkFail', 45, 'booking', OWN, 1)] }) });
  // R6X_OLD=R71 (or a comma list) runs the older builds named only (the before/after run reports each one)
  const names = process.env.R6X_OLD ? process.env.R6X_OLD.split(',') : Object.keys(OLD);
  for (const name of names) for (const [lookup, get] of [['a contradictory lookup', contradictory], ['a 404 lookup', () => NOT_FOUND]]) {
    const what = `${name}, ${lookup}`;
    const aReply = deferred();
    const A = await siPage(browser, base, () => [plainRow()], (c, n) => n === 1 ? aReply.p : 'abort', () => get());
    try {
      await press(A.page, A.row(PLAIN), 'Rework PASS');                         // this tab: the reply is held
      await until(A.page, () => A.st.decided.length === 1, 'A sent');
      const first = await kept(A.page);
      const B = await oldTab(browser, base, A, name, () => 'abort', () => get());
      await B.banner.locator('section').first().waitFor({ timeout: 4000 });
      if (await B.banner.getByRole('button', { name: CHECK_BTN }).count()) {   // the build before R73: the old tab reads the press
        await checkStored(B.page, B.dlg, B.banner);
        await B.page.waitForTimeout(1000);
        const now = await kept(A.page);
        assert.fail(`${what}: the ${name} tab read the press and checked it (${B.st ? A.st.gets.length : '?'} lookups); the press was then ${
          !Object.keys(now).length ? 'cleared in both tabs' : JSON.stringify(now) === JSON.stringify(first) ? 'kept as it was' : 'rewritten'}; it said: ${await said(B.dlg)}`);
      }
      await B.banner.getByText(UNREADABLE).waitFor({ timeout: 4000 });
      assert.equal(await B.page.getByRole('button', { name: CHECK_BTN }).count(), 0, what + ': the old tab offers no check');
      assert.equal(await B.page.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, what + ': nor a second send');
      if (name === 'R70' && lookup === 'a contradictory lookup') await shot(B.page, 'h1_r70_tab_cannot_read');
      // the old tab: another press of the same version is refused, without a request
      await B.row(PLAIN).getByRole('button', { name: 'Rework PASS' }).click();
      await B.page.locator('#dlgOk').click().catch(() => { });
      await B.page.waitForTimeout(800);
      if (await B.dlg.isVisible()) await B.page.keyboard.press('Escape');
      assert.equal(A.st.decided.length, 1, what + ': one request in all');
      assert.equal(A.st.gets.length, 0, what + ': no lookup from either tab');
      // the exact text in both tabs
      assert.deepEqual(await kept(A.page), first, what + ': the exact text survives');
      assert.deepEqual(await kept(B.page), first, what + ': the same in the old tab');
      assert.ok([3, 4, 5].includes(JSON.parse(Object.values(first)[0]).oc), 'kept as { oc: 3, press } (R73, R74), { oc: 4, press } (R75: Astra R74 H3) or { oc: 5, press } (R76: Astra R75 H1)');
      // this tab: its reply is lost; it checks the press: the lookup decides (a contradictory one is "not exactly the result you
      // pressed", a 404 holds it for the HOD)
      aReply.release('abort');
      await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      await A.page.locator('#dlgOk').click();
      await A.dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
      if (lookup === 'a 404 lookup') await A.dlg.getByText(GONE).waitFor({ timeout: 4000 });
      else await A.dlg.getByText(/^This is not exactly the result you pressed/).waitFor({ timeout: 4000 });
      assert.equal(A.st.decided.length, 1);
      assert.deepEqual(A.st.errors, []);
    } finally { await A.context.close(); }
  }
}

/** H2, Astra's trial check: two already-open tabs; the hold cannot be saved; no tab sends the press again. */
async function h2_two_tabs_hold_refused(browser, base) {
  // this browser's storage refuses any write that records a hold (Synthetic: a full or failing storage)
  const refuseHold = () => {
    const set = Storage.prototype.setItem;
    Storage.prototype.setItem = function (k, v) { if (String(v).includes('"hold"')) throw new DOMException('Synthetic: storage refused', 'QuotaExceededError'); return set.call(this, k, v); };
  };
  for (const variant of ['before any second send', 'after a second send lost its reply']) {
    let lookups = [() => NOT_FOUND];
    const A = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => (lookups[n - 1] || empty)(), { init: [refuseHold] });
    try {
      const B = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => (lookups[n - 1] || empty)(), { context: A.context, st: A.st });
      await press(A.page, A.row(PLAIN), 'Rework PASS');                         // the first reply is lost
      await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      if (variant.startsWith('after')) {
        lookups = [empty, () => NOT_FOUND];
        await checkStored(A.page, A.dlg);
        await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
        await A.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();     // the second reply is lost too
        await until(A.page, () => A.st.decided.length === 2, 'sent again');
        await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      }
      // the check is refused 404 by the register; the hold cannot be saved
      await checkStored(A.page, A.dlg);
      await A.dlg.getByText(GONE).waitFor({ timeout: 4000 });
      const waiting = B.dlg.getByRole('heading', { name: 'A result is already waiting' }), stored = B.dlg.getByRole('heading', { name: 'Stored rework result' });
      if (!await A.dlg.getByText(HOLD_REASON_NOT_SAVED).waitFor({ timeout: 2000 }).then(() => true, () => false)) {
        // the build before R73: what the already-open tab does once access is restored (Astra's trial count)
        const aSaid = await said(A.dlg), n = A.st.decided.length;
        await A.page.locator('#dlgOk').click();
        lookups = [];
        await press(B.page, B.row(PLAIN), 'Rework PASS');
        await waiting.or(stored).waitFor({ timeout: 4000 }).catch(() => { });
        if (await waiting.isVisible()) await checkStored(B.page, B.dlg).catch(() => { });
        await B.page.waitForTimeout(1000);
        const offered = await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count() > 0;
        if (offered) { await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click(); await until(B.page, () => A.st.decided.length > n, 'B sent').catch(() => { }); }
        assert.fail(`${variant}: tab A said "${aSaid.slice(0, 260)}…"; once access was restored the already-open tab ${offered
          ? `offered "Send the same result again" and sent it: ${A.st.decided.length} POSTs in all` : `offered no second send: ${A.st.decided.length} POST(s)`}, 0 decisions stored`);
      }
      await noResend(A.dlg, variant + ', tab A');
      const k = one(await kept(A.page));
      assert.equal(k.hold, undefined, variant + ': no hold saved');
      if (variant.startsWith('before')) assert.match(k.check, /^[0-9a-f]{32}$/, variant + ': the check\'s marker stays in the slot');
      else assert.equal(k.sending, true, variant + ': still marked sending');
      if (variant.startsWith('before')) await shot(A.page, 'h2_marker_kept');
      await A.page.locator('#dlgOk').click();
      // access restored: every lookup reads the booking, and nothing is stored on it
      lookups = [];
      // tab B (open all along) presses the same result: the press already waiting is offered for a check
      await press(B.page, B.row(PLAIN), 'Rework PASS');
      // (the press waiting is checked at once; nothing is sent)
      await waiting.or(stored).waitFor({ timeout: 4000 }).catch(async () => assert.fail(`${variant}, tab B pressed again: ${await said(B.dlg)}`));
      if (await waiting.isVisible()) await checkStored(B.page, B.dlg);
      await B.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
      await B.dlg.getByText(variant.startsWith('before') ? CHECKING : SENDING).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`${variant}, tab B: ${await said(B.dlg)}`));
      await noResend(B.dlg, variant + ', tab B');
      if (variant.startsWith('before')) await shot(B.page, 'h2_other_tab_checks_only');
      await B.dlg.getByRole('button', { name: 'Check again' }).click();
      await B.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
      await noResend(B.dlg, variant + ', tab B, Check again');
      await B.page.locator('#dlgOk').click();
      await checkStored(A.page, A.dlg, A.banner);
      await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
      await noResend(A.dlg, variant + ', tab A, access restored');
      await A.page.locator('#dlgOk').click();
      await A.page.reload();
      await checkStored(A.page, A.dlg, A.banner);
      await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
      await noResend(A.dlg, variant + ', tab A, after a reload');
      const posts = variant.startsWith('before') ? 1 : 2;
      assert.equal(A.st.decided.length, posts, `${variant}: ${posts} POST${posts > 1 ? 's' : ''} in all`);
      console.log(`  r73 H2 ${variant}: ${A.st.decided.length} POST(s), 0 decisions stored (every reply was lost), ${A.st.gets.length} lookups`);
      assert.deepEqual(A.st.errors, []);
    } finally { await A.context.close(); }
  }
  {
    // (c) storage refusing every write once the press is kept: no marker, no hold; the dialog does not promise other tabs honour it
    const refuseLater = () => {
      const set = Storage.prototype.setItem;
      Storage.prototype.setItem = function (k, v) { if (window.__refuse && String(k).startsWith('qr-reg-outcome-pending:')) throw new DOMException('Synthetic: storage refused', 'QuotaExceededError'); return set.call(this, k, v); };
    };
    const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', () => NOT_FOUND, { init: [refuseLater] });
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      const first = await kept(page);
      await page.evaluate(() => { window.__refuse = true; });
      await checkStored(page, dlg);
      await dlg.getByText(GONE).waitFor({ timeout: 4000 });
      await dlg.getByText(HOLD_NOT_SAVED).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`every write refused: ${await said(dlg)}`));
      assert.equal(await dlg.getByText(HOLD_REASON_NOT_SAVED).count(), 0, 'no promise that every tab honours it');
      await noResend(dlg, 'every write refused');
      assert.deepEqual(await kept(page), first, 'the press as it was');
      assert.equal(st.decided.length, 1);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M1, Astra's case: the note only in `outcome`; the entry and the signed row have none. */
async function m1_note_only_in_outcome(browser, base) {
  const noNote = o => { const { note, ...rest } = o; return rest; };
  const p = plainPass();
  const cases = [
    ['row and entry without a note, outcome "Synthetic note B"', () => storedView(plainRow, { outcomes: [noNote(p)], raws: [noNote(rawOf(p))], outcome: { ...p, note: 'Synthetic note B' } }), false],
    ['row and entry without a note, outcome without one', () => storedView(plainRow, { outcomes: [noNote(p)], raws: [noNote(rawOf(p))], outcome: noNote(p) }), false],
    ['every copy says no note (null)', () => storedView(plainRow, { outcomes: [{ ...p, note: null }], raws: [{ ...rawOf(p), note: null }], outcome: { ...p, note: null } }), true],
  ];
  for (const [what, view, recorded] of cases) {
    const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => ({ json: view() }), () => ({ json: view() }));
    try {
      await page.evaluate(() => { document.getElementById('toast').textContent = ''; });
      await press(page, row(PLAIN), 'Rework PASS');                             // no note
      assert.equal(st.decided.length === 1 || await until(page, () => st.decided.length === 1, 'sent').then(() => true), true);
      assert.equal(st.decided[0].body.note ?? null, null, 'pressed with no note');
      if (!recorded) {
        await dlg.getByRole('heading', { name: 'Result not confirmed' }).or(page.locator('#toast', { hasText: 'Rework PASS recorded.' })).waitFor({ timeout: 6000 })
          .catch(async () => assert.fail(`${what}: ${await said(dlg)} | toast: ${await page.locator('#toast').innerText().catch(() => '')}`));
        assert.equal(await page.locator('#toast').innerText().catch(() => ''), '', what + ': said "Rework PASS recorded." and cleared the press');
        assert.equal(Object.keys(await kept(page)).length, 1, what + ': kept');
        await page.locator('#dlgOk').click();
        await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
        await dlg.getByText(DISAGREE).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`${what}: ${await said(dlg)}`));
        assert.equal(await dlg.getByText(RECORDED).count(), 0, what + ': not "recorded as pressed"');
        assert.equal(Object.keys(await kept(page)).length, 1, what + ': still kept');
        if (what.includes('Synthetic note B')) await shot(page, 'm1_note_only_in_outcome');
      } else {
        await page.locator('#toast', { hasText: 'Rework PASS recorded.' }).waitFor({ timeout: 6000 });
        assert.deepEqual(await kept(page), {}, what + ': confirmed and cleared');
      }
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M2, Astra's case: a refusal settles a first press only as the register's own answer to that request. */
async function m2_refusal_needs_echo(browser, base) {
  const req = (over = {}) => ({ action: 'decision', submissionId: OWN, version: 1, decision: 'ReworkPass', ...over });
  const cases = [
    ['400 with code not_found', { status: 400, json: { code: 'not_found', title: 'Synthetic: not found.' } }, false],
    ['404 not_found without the register\'s echo', { status: 404, noEcho: true, json: { code: 'not_found', title: 'Synthetic: not found.' } }, false],
    ['404 not_found echoing another booking', { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.', request: req({ submissionId: uuid(1999) }) } }, false],
    ['404 not_found echoing another version', { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.', request: req({ version: 2 }) } }, false],
    ['404 not_found echoing a read', { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.', request: { action: 'read', submissionId: OWN } } }, false],
    ['the register\'s 404 not_found for this request', { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.' } }, true],
  ];
  for (const [what, answer, settles] of cases) {
    const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => answer, () => empty());
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: settles ? 'Rework result not recorded' : 'Result not confirmed' }).waitFor({ timeout: 6000 })
        .catch(async () => assert.fail(`${what}: ${await said(dlg)}`));
      assert.equal(Object.keys(await kept(page)).length, settles ? 0 : 1, what + (settles ? ': settled' : ': kept, pending'));
      if (what.startsWith('400')) await shot(page, 'm2_400_not_found_pending');
      assert.equal(st.decided.length, 1);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // on a second send: the register's 403 outcome_section_incharge holds it for the HOD; a 401 leaves it pending
  for (const [what, second] of [['403 outcome_section_incharge', { status: 403, json: { code: 'outcome_section_incharge', title: 'Synthetic: only the Section Incharge records rework results.' } }],
    ['401', { status: 401, json: { title: 'Synthetic: signed out.' } }]]) {
    const posts = ['abort', second];
    const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1] || 'abort', () => empty());
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      await checkStored(page, dlg);
      await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
      await dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();
      await until(page, () => st.decided.length === 2, 'sent again');
      if (what.startsWith('403')) {
        await dlg.getByText(NOT_SECTION_INCHARGE).waitFor({ timeout: 4000 }).catch(async () => assert.fail(`${what}: ${await said(dlg)}`));
        await noResend(dlg, what);
        assert.equal(one(await kept(page)).hold, 'outcome_section_incharge', what + ': held for the HOD, saved');
        await shot(page, 'm2_section_incharge_held');
        await page.locator('#dlgOk').click();
        await checkStored(page, dlg, banner);
        await dlg.getByText(NOT_SECTION_INCHARGE).waitFor({ timeout: 4000 });
        await noResend(dlg, what + ', checked again');
      } else {
        await page.waitForTimeout(1500);
        assert.equal(Object.keys(await kept(page)).length, 1, what + ': kept, pending');
        assert.equal(one(await kept(page)).hold, undefined, what + ': not held');
      }
      assert.equal(st.decided.length, 2, what + ': no third send');
    } finally { await context.close(); }
  }
}

/** L1, Astra's case: an identical malformed decision time in every copy is not a match. */
async function l1_malformed_time(browser, base) {
  const p = { ...plainPass(), decidedAt: 'not-a-date' };
  const view = () => storedView(plainRow, { outcomes: [{ ...p, note: null }], raws: [{ ...rawOf(p), note: null }], outcome: { ...p, note: null } });
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => ({ json: view() }), () => ({ json: view() }));
  try {
    await page.evaluate(() => { document.getElementById('toast').textContent = ''; });
    await press(page, row(PLAIN), 'Rework PASS');
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).or(page.locator('#toast', { hasText: 'Rework PASS recorded.' })).waitFor({ timeout: 6000 });
    assert.equal(await page.locator('#toast').innerText().catch(() => ''), '', 'said "Rework PASS recorded." on a malformed time');
    assert.equal(Object.keys(await kept(page)).length, 1, 'kept');
    await page.locator('#dlgOk').click();
    await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
    assert.equal(await dlg.getByText(RECORDED).count(), 0, 'the check does not say recorded');
    await dlg.getByText(STILL).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`the check: ${await said(dlg)}`));
    assert.equal(Object.keys(await kept(page)).length, 1, 'still kept');
    await shot(page, 'l1_malformed_time');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The new sentences in Hindi. */
async function hi_new_messages(browser, base) {
  const { context, page, st } = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), () => empty());
  try {
    const missing = await page.evaluate(list => list.filter(s => !I18N.has(s)), [HOLD_NOT_SAVED, HOLD_REASON_NOT_SAVED, SENDING, CHECKING, NOT_SECTION_INCHARGE]);
    assert.deepEqual(missing, [], 'every new sentence has Hindi');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h1_old_tabs_leave_press, h2_two_tabs_hold_refused, m1_note_only_in_outcome, m2_refusal_needs_echo, l1_malformed_time, hi_new_messages };
module.exports = async function r73(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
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
      try { await run(browser, base); pass++; console.log(`PASS: r73_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r73_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r73_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
