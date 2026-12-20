// R67 (Astra's review of R66): a rework PASS/FAIL whose reply is lost (no reply, a timeout, a 5xx, an unreadable or incomplete
// answer) is kept on the tablet under its signer until "Check the stored decision" establishes what is stored for the version
// pressed; the check reads that version from the server's `outcomes` and cross-checks it with the booking's decisions and its
// `outcome` (records that disagree stay "not confirmed"); History, the review row and the check say a stored result's binding only
// as the server established it (with the reason when it is unknown); the outcome_binding_unknown refusal names its reason. A group
// record's members are read from its items AND its members; every group receipt must name the saved signer and carry the digest of
// the saved request (SHA-256 computed on the tablet); a confirmation archives only the exact text the person reviewed. Loopback API
// answers only (no database); every name, number and figure is synthetic. Run alone (node tools/register/e2e/r67_workflow.js) or
// from b14_recovery.js. With R6X_SHOTS=<dir> each new tablet state is saved as r67_*_tablet.jpg (1x, synthetic, mocked server).
// Each check is one of:
//   h1_network_failure_panel        H1: the PASS POST fails (no reply): "Result not confirmed" with "Check the stored decision"; the
//                                   pressed result is kept under the signer's key (booking, version, signer, PASS/FAIL, the amendment
//                                   shown, what the booking showed) and shown as a banner; the check finds it recorded and clears it
//   h1_storage_failure_not_sent     H1, R69 (Astra R68 H2): storage that cannot keep the record: nothing is sent, the confirmation
//                                   stays open ("Could not save this request on this tablet. Nothing sent."); R67's
//                                   h1_storage_failure_in_memory (kept in memory and sent) is replaced by it
//   h1_server_error_panel           H1: a 503, a 500 with a text body, a cut-off 200, a proxy's 404 without a code and a timeout each
//                                   keep the result "not confirmed"; R69: another press on that version sends nothing and offers the
//                                   check; the register's refusal (409 with a code) keeps nothing; a check that finds nothing on the
//                                   version yet keeps it ("No result is visible yet. Check again.")
//   h1_reload_same_signer_only      H1: the record and its banner survive a reload, show on another register screen, never for another
//                                   signer (their sign-in reads nothing of it), and come back for the signer
//   h2_case_a_v1_pass_then_v2       H2 (a): PASS recorded on v1 and the booking corrected to v2: "PASS was recorded on v1. Version 2 is
//                                   awaiting a result." (or v2's own result); nothing on v1 and the booking at v2: said so
//   h2_case_b_outcome_without_history  H2 (b): a matching `outcome` with no decision in the history (or no `outcomes`): not confirmed
//   h2_outcomes_decisions_disagree  H2: outcomes and decisions disagreeing on signer, time, result, a missing or extra row, two results on
//                                   a version, or `outcome` not the current version's entry: "Still not confirmed", the record kept
//   h2_recorded_differently_said    H2: another result, signer or binding is said exactly; binding unknown with its reason
//   h3_history_server_binding       H3: History (and the review row) show the binding the server established: "unknown" with its
//                                   reason for a raw amendment number, the booking for an early PASS the server established, and
//                                   "Binding not confirmed" for a result no `outcomes` entry accounts for; never the raw number
//   l1_reason_wording               L1: outcome_binding_unknown with a known reason (English and Hindi), with none, with an unknown one
//                                   (R69: in the dialog "A rework result is already stored", which offers the stored decision)
//   m1_members_vs_items             M1: members read whole naming A v2 with the items cut off: a receipt for B v1 is incomplete, A v2's
//                                   sets it aside; members and items naming different entries: the record contradicts itself
//   m1_receipt_signer_digest        M1: receipts with another signer, another note in the digest, no signer or digest, the digest of
//                                   other members, a signer as text, or (in scope) a wrong digest stay pending; the right one clears;
//                                   a damaged record's out-of-scope lookup the same
//   sha256_vectors                  M1: the tablet's SHA-256 (plain JavaScript, no crypto.subtle) on the standard vectors "" and "abc",
//                                   multi-block and UTF-8 texts, in Node and in the browser
//   m4_slot_changed_during_confirmation  M4: the slot replaced while "Reconciliation completed" (or "Set it aside") is open: by a
//                                   damaged record, by the same group at v2, by another damaged text: nothing archived, slot untouched
//   m4_empty_slot_archive           M4: the slot emptied while the confirmation is open: "already" only with an archive of exactly the
//                                   reviewed text under this signer; otherwise nothing was confirmed
'use strict';
const { echoed, decisionOf, readOf } = require('./echo.js');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const crypto = require('node:crypto');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H60 } = require('./r60_workflow.js');
const { helpers: H62 } = require('./r62_workflow.js');
const { helpers: H65 } = require('./r65_workflow.js');
const { uuid, date, until, summaryEntry, rej, mc, ctxOpts } = H;
const { membersOf, receiptFor, entryOf, groupNote, signed, digestOf, writtenNote } = H60;
const { regPage, newState, twoRows, signIn, signOut, SLOT, ARCHIVE } = H62;
const { booked, toastAfter, stored, under, itemsOf, emptySummary } = H65;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  await page.screenshot({ path: path.join(dir, `r67_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: true });
};
const OC = 'qr-reg-outcome-pending:';
const NO_REPLY = 'No reply came back from the server (the network failed, or it took too long), so this tablet does not know whether the result was recorded. Do not record it again before checking.';
const SERVER = s => `The server had a problem (${s}) and did not say whether the result was recorded, so this tablet does not say it was. Do not record it again before checking.`;
const ANSWERED = /^The server answered, but its reply did not confirm what was recorded/;
const KEPT = 'What you pressed is kept on this tablet under your sign-in and shown on every screen until a check finds what is stored for that version.';
const NOT_KEPT = 'This tablet could not keep what you pressed in its storage, so it is shown only until the register is reloaded. Check it now.';
const CLEARED = 'This check found what is stored for the version you pressed, so it is no longer listed as not confirmed on this tablet.';
const STILL = 'It stays listed on this tablet as not confirmed. Check it again later, or ask the HOD.';
const DISAGREE = 'Still not confirmed: the stored records of this booking disagree, so this tablet cannot say what was recorded. Ask the HOD before recording anything.';
const RECORDED = 'This is the result you pressed: it is recorded.';
const NOT_EXACTLY = /^This is not exactly the result you pressed/;
const NOT_CONFIRMED = 'The server answered, but the answer could not be confirmed as the receipt for this group. The group is kept on this tablet; press Check the pending group.';
const INCOMPLETE = 'The server\'s answer was incomplete, so nothing was settled. The damaged record is kept on this tablet; press Check the damaged group again.';
const CONTRADICTS = /^A group decision kept on this tablet contradicts itself:/;
const RECONCILE = /^Earlier decisions were found under this group number\./;
const CHANGED = 'The kept record changed while you were confirming. Nothing was archived. Review it again.';
const MISSING = 'The kept record is no longer on this tablet and no archived copy of it was found, so nothing was confirmed. Review the screen again.';
const REASON = {
  outside_history: 'The stored booking and version are not this booking at that version, nor a version of one of its own amendments.',
  not_in_force: 'The stored booking and version were not the work in force when the result was recorded.',
  before_binding: 'It was recorded before the register kept that, after an amendment of the booking had been approved.',
  order_unclear: 'The recorded order of its approvals and this result disagrees with their recorded times.',
};

// ---- the Section Incharge's rework list (user 42; another Section Incharge, 45), the PASS/FAIL POST and GET submissions/{id}
const amendId = 'ab12cd34-0000-4000-8000-000000001761';
const view = (n, payload, effective) => ({ submission: { submissionId: uuid(n), createdBy: 7, kind: 'Rework', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1',
  status: 'Approved', currentVersion: 1, createdAt: `${date}T07:${String(n % 60).padStart(2, '0')}:00Z`, amendsSubmissionId: null, isReversal: false,
  versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${date}T07:00:00Z` }],
  decisions: [{ decision: 'Verify', decidedBy: 44, decidedAt: `${date}T08:00:00Z`, versionNo: 1 }, { decision: 'Approve', decidedBy: 43, decidedAt: `${date}T09:00:00Z`, versionNo: 1 }] },
  statusText: 'Approved', changesFromPrevious: [], awaiting: 'outcome', effective });
const AMENDED = 'Synthetic face fault (amended)', PLAIN = 'Synthetic plain fault';
const amendedRow = () => view(1751, booked, { submissionId: amendId, version: 2, payload: { ...booked, reworkOperation: 'FACE', operations: 2, defect: AMENDED }, authors: [8] });
const plainRow = () => view(1752, { ...booked, defect: PLAIN }, null);
/** an `outcomes` entry (as the server sends it) */
const outc = (versionNo, decision, by, binding, boundId, boundVersion, at = '10:00', reason = null) => ({ versionNo, decision, decidedBy: by, decidedAt: `${date}T${at}:00Z`, binding, boundId, boundVersion, reason });
/** the raw decision row of an `outcomes` entry (with the raw stored binding given)
 *  R69 (Astra R68 M1): by default with the binding stored with it as the server stores it since R65 (the booking or amendment the
 *  entry names; none for "unknown"), since the stored binding must now agree with the entry (R67 stored none by default) */
const rawOf = (o, effectiveId = o.binding === 'unknown' ? null : o.boundId, effectiveVersion = o.binding === 'unknown' ? null : o.boundVersion) => ({ versionNo: o.versionNo, decision: o.decision, decidedBy: o.decidedBy, decidedAt: o.decidedAt, note: null, effectiveId, effectiveVersion });
/** GET submissions/{id} in R67: the booking `row()` at version `current`, holding these results (`outcomes`, with their raw rows unless
 *  `raws` is given) and `outcome` (the current version's entry unless given) */
function storedView(row, { current = 1, outcomes = [], raws, outcome, noOutcomes = false } = {}) {
  const r = row(), s = r.submission, versions = [...s.versions];
  for (let v = 2; v <= current; v++) versions.push({ versionNo: v, payload: s.versions[0].payload, submittedBy: 7, submittedAt: `${date}T11:0${v}:00Z` });
  const out = { ...r, awaiting: null, submission: { ...s, currentVersion: current, versions, decisions: [...s.decisions, ...(raws || outcomes.map(o => rawOf(o)))] },
    outcome: outcome !== undefined ? outcome : outcomes.find(o => o.versionNo === current) || null, outcomes };
  if (noOutcomes) delete out.outcomes;
  return out;
}
const asPressedAmended = () => outc(1, 'ReworkPass', 42, 'amendment', amendId, 2);
/** answer(call, n) → { status, json } | { status, body, contentType } | 'abort' | 'hold'; one(id, n) → the same for GET submissions/{id} */
async function siPage(browser, base, rows, answer, one, opts = {}) {
  const st = newState({ users: { 42: { role: 'QualityManager', name: 'Demo SI' }, 45: { role: 'QualityManager', name: 'Demo SI-2' } }, logins: { 'si.a': 42, 'si.b': 45 },
    summary: emptySummary, list: u => u.searchParams.get('awaitingOutcome') === 'true' ? rows() : [] });
  const context = await browser.newContext(ctxOpts());
  for (const s of opts.init || []) await context.addInitScript(s);
  const { page } = await regPage(browser, base, st, { user: 42, context });
  st.decided = []; st.gets = [];
  const fulfil = (route, a) => a === 'abort' ? route.abort('failed').catch(() => { }) : a === 'hold' ? new Promise(() => { })
    : a.body !== undefined ? route.fulfill({ status: a.status || 200, body: a.body, contentType: a.contentType || 'application/json' }) : route.fulfill({ status: a.status || 200, json: a.json ?? {} });
  await page.route('**/api/register/submissions/*/decision', route => {
    const call = { id: route.request().url().split('/').slice(-2)[0], body: JSON.parse(route.request().postData() || '{}'), auth: route.request().headers().authorization };
    st.decided.push(call);
    return fulfil(route, echoed(answer(call, st.decided.length) || {}, decisionOf(call)));   // R73: the register's echo
  });
  await page.route('**/api/register/submissions/*', route => {
    const id = new URL(route.request().url()).pathname.split('/').pop();
    if (route.request().method() !== 'GET' || !/^[0-9a-f-]{36}$/.test(id) || !one) return route.fallback();
    st.gets.push({ id, auth: route.request().headers().authorization });
    return fulfil(route, echoed(one(id, st.gets.length) || { status: 404, json: { title: 'Synthetic: not found' } }, readOf(id)));
  });
  const sec = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) });
  await sec.waitFor({ timeout: 4000 });
  const row = hasText => sec.locator('li.entry', { hasText });
  return { st, context, page, row, dlg: page.locator('#dlg'), banner: page.locator('#ocBanner') };
}
// R73 (Astra R72 H1): a kept press is { oc: 3, press } (one kept flat by R70–R72 is read as it is)
const ocUnwrap = text => { const r = JSON.parse(text); return r && typeof r === 'object' && (r.oc === 3 || r.oc === 4 || r.oc === 5) ? r.press : r; };   // R75: { oc: 4 } (Astra R74 H3); R76: { oc: 5 }
const kept = page => page.evaluate(p => Object.fromEntries(Object.keys(localStorage).filter(k => k.startsWith(p)).map(k => [k, localStorage.getItem(k)])), OC);
const keyOf = (uid, n, v = 1) => `${OC}${uid}:${uuid(n)}:${v}`;
async function press(page, row, name) { await row.getByRole('button', { name }).click(); await page.locator('#dlgOk').click(); }
/** presses `name` on the row, which ends in "Result not confirmed" with `cause` */
async function pressLost(page, dlg, row, name, cause) {
  await press(page, row, name);
  await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
  await dlg.getByText(cause).waitFor({ timeout: 2000 });
}
/** "Check the stored decision" (from the open dialog, or from the banner) up to the stored-result dialog */
async function checkStored(page, dlg, from) {
  await (from || dlg).getByRole('button', { name: 'Check the stored decision' }).first().click();
  await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
}
const bannerCards = banner => banner.locator('section');

/** H1: no reply: the panel, the kept record and the banner; the check finds the result recorded and clears it. */
async function h1_network_failure_panel(browser, base) {
  const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [amendedRow(), plainRow()], () => 'abort',
    () => ({ json: storedView(amendedRow, { outcomes: [asPressedAmended()] }) }));
  try {
    await pressLost(page, dlg, row(AMENDED), 'Rework PASS', NO_REPLY);
    await dlg.getByText(`You pressed: Rework PASS on version 1, against amendment ${amendId.slice(0, 8)} v2, signed by you.`).waitFor({ timeout: 2000 });
    await dlg.getByText(KEPT).waitFor({ timeout: 2000 });
    const k = await kept(page), r = ocUnwrap(k[keyOf(42, 1751)]);
    assert.deepEqual(Object.keys(k), [keyOf(42, 1751)], 'kept under the signer, booking and version');
    assert.deepEqual([r.uid, r.submissionId, r.version, r.decision, r.effectiveId, r.effectiveVersion], [42, uuid(1751), 1, 'ReworkPass', amendId, 2]);
    assert.ok(typeof r.what === 'string' && /FACE/.test(r.what), 'what the booking showed: ' + r.what);
    // the banner, behind the dialog, on this screen
    await banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    assert.match(await banner.innerText(), new RegExp(`You pressed Rework PASS on version 1 of .*FACE.* \\(entry ${uuid(1751).slice(0, 8)}(…[0-9a-f]{4})?\\) at .+, against amendment ${amendId.slice(0, 8)} v2\\.`));
    assert.equal(await page.getByText(/^Rework (PASS|FAIL) recorded/).count(), 0, 'never said as recorded');
    await shot(page, 'h1_network_failure_panel');
    assert.equal(st.gets.length, 0, 'nothing read unless asked');
    await checkStored(page, dlg);
    assert.deepEqual(st.gets.map(g => g.id), [uuid(1751)]);
    await dlg.getByText(`Recorded against amendment ${amendId.slice(0, 8)} v2.`).waitFor({ timeout: 2000 });
    await dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
    await dlg.getByText(CLEARED).waitFor({ timeout: 2000 });
    await shot(page, 'h1_network_failure_checked');
    assert.deepEqual(await kept(page), {}, 'established: cleared');
    await page.locator('#dlgOk').click();
    await until(page, async () => (await bannerCards(banner).count()) === 0, 'the banner is gone');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1, R69 (Astra R68 H2): storage that cannot keep the record: nothing is sent; the confirmation stays open and says so.
 *  (R67 kept it in memory and sent it: h1_storage_failure_in_memory.) */
async function h1_storage_failure_not_sent(browser, base) {
  const failWrites = () => { const set = Storage.prototype.setItem; Storage.prototype.setItem = function (k, v) { if (String(k).startsWith('qr-reg-outcome-pending:')) throw new Error('Synthetic quota'); return set.call(this, k, v); }; };
  const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [amendedRow(), plainRow()], () => 'abort',
    () => ({ json: storedView(plainRow, { outcomes: [] }) }), { init: [failWrites] });
  try {
    await press(page, row(PLAIN), 'Rework FAIL');
    await dlg.getByText('Could not save this request on this tablet. Nothing sent.').waitFor({ timeout: 4000 });
    assert.equal(await dlg.getByRole('heading', { name: 'Record rework FAIL' }).isVisible(), true, 'the confirmation stays open');
    await shot(page, 'h1_storage_failure_not_sent');
    assert.equal(st.decided.length, 0, 'nothing sent');
    assert.deepEqual(await kept(page), {}, 'storage kept nothing');
    await page.locator('#dlgCancel').click();
    assert.equal(await bannerCards(banner).count(), 0, 'nothing listed');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1: a 5xx, a text body, a cut-off 200, a proxy's 404 and a timeout keep it; the register's refusal does not. */
async function h1_server_error_panel(browser, base) {
  // the 60-second timeout of a rework result is shortened in this page only
  const fastTimeout = () => { const t = window.setTimeout; window.setTimeout = (f, ms, ...a) => t(f, ms === 60000 ? 400 : ms, ...a); };
  const answers = [
    [{ status: 503, json: { title: 'Synthetic gateway failure' } }, SERVER('503')],
    [{ status: 500, body: 'Synthetic: internal error', contentType: 'text/plain' }, SERVER('500')],
    [{ body: '{"submission":{"submissionId":', contentType: 'application/json' }, ANSWERED],
    [{ status: 404, json: { title: 'Synthetic proxy: not found' } }, SERVER('404')],
    ['hold', NO_REPLY],
  ];
  const refusal = { status: 409, json: { code: 'outcome_booking_changed', title: 'Synthetic', args: [amendId, '2', amendId, '3'] } };
  let mode = 'lost';
  const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [amendedRow(), plainRow()],
    (c, n) => mode === 'refuse' ? refusal : answers[n - 1][0], () => ({ json: storedView(amendedRow, { outcomes: [] }) }), { init: [fastTimeout] });
  try {
    for (let n = 1; n <= answers.length; n++) {
      await pressLost(page, dlg, row(AMENDED), 'Rework PASS', answers[n - 1][1]);
      assert.deepEqual(Object.keys(await kept(page)), [keyOf(42, 1751)], `answer ${n}: kept`);
      if (n === 1) await shot(page, 'h1_server_error_panel');
      await page.locator('#dlgCancel').click();
      // R69 (Astra R68 H3): a press still waiting on this version is checked before another is sent, so each answer is tried on a
      // fresh slot (R67 pressed again over the kept one)
      if (n < answers.length) await page.evaluate(k => localStorage.removeItem(k), keyOf(42, 1751));
    }
    assert.equal(st.decided.length, answers.length);
    // R69 (Astra R68 H3): another press on that version while the PASS is unconfirmed sends nothing and offers its check (R67 sent it,
    // and put the PASS back when the register refused it)
    mode = 'refuse';
    await row(AMENDED).getByRole('button', { name: 'Rework FAIL' }).click();
    await dlg.getByRole('heading', { name: 'A result is already waiting' }).waitFor({ timeout: 4000 });
    await dlg.getByRole('button', { name: 'Check the stored decision' }).waitFor({ timeout: 2000 });
    assert.equal(st.decided.length, answers.length, 'nothing sent');
    assert.equal(ocUnwrap((await kept(page))[keyOf(42, 1751)]).decision, 'ReworkPass', 'the earlier press is kept');
    await page.locator('#dlgCancel').click();
    // a refusal with nothing earlier on that booking: nothing kept
    await press(page, row(PLAIN), 'Rework PASS');
    await dlg.getByRole('heading', { name: 'Rework result not recorded' }).waitFor({ timeout: 4000 });
    assert.equal((await kept(page))[keyOf(42, 1752)], undefined, 'a refusal keeps nothing');
    await page.locator('#dlgOk').click();
    // the check: nothing on version 1, still at it. R69 (Astra R68 H1): not established (a request on its way may yet be recorded):
    // kept (R67 cleared it and said "record it again")
    await checkStored(page, dlg, banner);
    await dlg.getByText('No result is visible yet. Check again.').waitFor({ timeout: 2000 });
    assert.deepEqual(Object.keys(await kept(page)), [keyOf(42, 1751)]);
    await page.locator('#dlgOk').click();
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1: the record survives a reload, shows on another screen, never for another signer, and comes back for its signer. */
async function h1_reload_same_signer_only(browser, base) {
  const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [amendedRow(), plainRow()], () => 'abort',
    () => ({ json: storedView(amendedRow, { outcomes: [asPressedAmended()] }) }));
  try {
    await pressLost(page, dlg, row(AMENDED), 'Rework PASS', NO_REPLY);
    await page.locator('#dlgCancel').click();
    await page.reload();
    await banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await banner.getByRole('button', { name: 'Check the stored decision' }).waitFor({ timeout: 2000 });
    await shot(page, 'h1_banner_after_reload');
    // another register screen
    await page.getByRole('navigation', { name: 'Register views' }).getByRole('button', { name: 'Morning' }).click();
    await until(page, () => page.evaluate(() => location.hash === '#view=morning'), 'the Morning screen');
    await banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await shot(page, 'h1_banner_on_morning');
    // another signer: nothing of it, and nothing of it read
    await signOut(page);
    assert.equal(await bannerCards(banner).count(), 0, 'not on the sign-in screen');
    await signIn(page, 'si.b', 'Demo SI-2');
    // the address still names the Morning screen; then the review list with the same booking awaiting its result
    await page.getByRole('navigation', { name: 'Register views' }).getByRole('button', { name: 'To verify' }).click();
    await page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) }).waitFor({ timeout: 4000 });
    assert.equal(await bannerCards(banner).count(), 0, 'never shown to another signer');
    assert.equal(await page.getByText(/^You pressed Rework/).count(), 0);
    assert.ok(Object.keys(await kept(page)).includes(keyOf(42, 1751)), 'still kept for its signer');
    assert.equal(st.gets.length, 0, 'nothing checked under another sign-in');
    await shot(page, 'h1_other_signer_no_banner');
    await signOut(page);
    await signIn(page, 'si.a', 'Demo SI');
    await banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await checkStored(page, dlg, banner);
    await dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
    assert.deepEqual(st.gets.map(g => g.auth), ['Bearer synthetic-42'], 'checked under its own signer');
    assert.deepEqual(await kept(page), {});
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2 (a): PASS on v1, then the booking corrected to v2. */
async function h2_case_a_v1_pass_then_v2(browser, base) {
  const own = uuid(1752), pass1 = outc(1, 'ReworkPass', 42, 'booking', own, 1);
  const gets = [
    () => storedView(plainRow, { current: 2, outcomes: [pass1] }),
    () => storedView(plainRow, { current: 2, outcomes: [pass1, outc(2, 'ReworkFail', 44, 'booking', own, 2, '12:00')] }),
    () => storedView(plainRow, { current: 2, outcomes: [] }),
    () => storedView(plainRow, { current: 2, outcomes: [outc(2, 'ReworkPass', 44, 'booking', own, 2, '12:00')] }),
  ];
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => ({ json: gets[n - 1]() }));
  const lost = async () => { await pressLost(page, dlg, row(PLAIN), 'Rework PASS', NO_REPLY); await checkStored(page, dlg); };
  try {
    await lost();
    await dlg.getByText(/^Stored: Rework PASS on version 1, recorded by Demo SI at /).waitFor({ timeout: 2000 });
    await dlg.getByText('Recorded against the booking as booked v1.').waitFor({ timeout: 2000 });
    await dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
    await dlg.getByText('PASS was recorded on v1. Version 2 is awaiting a result.').waitFor({ timeout: 2000 });
    assert.equal(await dlg.getByText(/^No rework result is stored|record it again/i).count(), 0, 'never "record it again"');
    await shot(page, 'h2_case_a_v1_pass_then_v2');
    assert.deepEqual(await kept(page), {});
    await page.locator('#dlgOk').click();
    await lost();
    await dlg.getByText(/^PASS was recorded on v1\. Version 2 has its own result: Rework FAIL, recorded by Demo HOD-2 at /).waitFor({ timeout: 2000 });
    await page.locator('#dlgOk').click();
    await lost();
    await dlg.getByText('Nothing was recorded on version 1. The booking was corrected since: version 2 is awaiting a result.').waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(page), {});
    await page.locator('#dlgOk').click();
    await lost();
    await dlg.getByText(/^Nothing was recorded on version 1\. The booking was corrected since: version 2 has its own result, Rework PASS, recorded by Demo HOD-2 at /).waitFor({ timeout: 2000 });
    await page.locator('#dlgOk').click();
    assert.equal(st.gets.length, 4);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2 (b): a matching `outcome` with an empty decision history (or no `outcomes`) is not "recorded". */
async function h2_case_b_outcome_without_history(browser, base) {
  const gets = [
    () => storedView(amendedRow, { outcomes: [asPressedAmended()], raws: [] }),
    () => storedView(amendedRow, { outcomes: [asPressedAmended()], noOutcomes: true }),
    () => storedView(amendedRow, { outcomes: [asPressedAmended()] }),
  ];
  const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [amendedRow()], () => 'abort', (id, n) => ({ json: gets[n - 1]() }));
  try {
    await pressLost(page, dlg, row(AMENDED), 'Rework PASS', NO_REPLY);
    await checkStored(page, dlg);
    await dlg.getByText(DISAGREE).waitFor({ timeout: 2000 });
    await dlg.getByText(STILL).waitFor({ timeout: 2000 });
    assert.equal(await dlg.getByText(RECORDED).count(), 0, 'never "it is recorded"');
    await shot(page, 'h2_case_b_outcome_without_history');
    assert.deepEqual(Object.keys(await kept(page)), [keyOf(42, 1751)], 'the record is kept');
    await page.locator('#dlgOk').click();
    await banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await checkStored(page, dlg, banner);
    await dlg.getByText(DISAGREE).waitFor({ timeout: 2000 });
    assert.deepEqual(Object.keys(await kept(page)), [keyOf(42, 1751)]);
    await page.locator('#dlgOk').click();
    // the same result with its history: recorded
    await checkStored(page, dlg, banner);
    await dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(page), {});
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: `outcomes`, the decisions and `outcome` that disagree keep it "not confirmed". */
async function h2_outcomes_decisions_disagree(browser, base) {
  const o = asPressedAmended;
  const cases = [
    ['the decision by another signer', () => storedView(amendedRow, { outcomes: [o()], raws: [rawOf({ ...o(), decidedBy: 44 })] })],
    ['the decision at another time', () => storedView(amendedRow, { outcomes: [o()], raws: [rawOf({ ...o(), decidedAt: `${date}T10:05:00Z` })] })],
    ['the decision of another result', () => storedView(amendedRow, { outcomes: [o()], raws: [rawOf({ ...o(), decision: 'ReworkFail' })] })],
    ['`outcome` null for the current version', () => storedView(amendedRow, { outcomes: [o()], outcome: null })],
    ['`outcome` with another binding', () => storedView(amendedRow, { outcomes: [o()], outcome: outc(1, 'ReworkPass', 42, 'unknown', null, null) })],
    ['two results on the version', () => storedView(amendedRow, { outcomes: [o()], raws: [rawOf(o()), rawOf({ ...o(), decidedAt: `${date}T10:01:00Z` })] })],
    ['two entries for the version', () => storedView(amendedRow, { outcomes: [o(), outc(1, 'ReworkPass', 42, 'unknown', null, null, '10:01')] })],
    ['a decision with no entry', () => storedView(amendedRow, { outcomes: [], raws: [rawOf(o())], outcome: null })],
    ['an entry of a later version with no decision', () => storedView(amendedRow, { current: 2, outcomes: [o(), outc(2, 'ReworkPass', 44, 'unknown', null, null, '12:00')], raws: [rawOf(o())] })],
  ];
  const gets = [...cases.map(([, f]) => f), () => storedView(amendedRow, { outcomes: [o()] })];
  const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [amendedRow()], () => 'abort', (id, n) => ({ json: gets[n - 1]() }));
  try {
    await pressLost(page, dlg, row(AMENDED), 'Rework PASS', NO_REPLY);
    await page.locator('#dlgCancel').click();
    for (let n = 1; n <= cases.length; n++) {
      await checkStored(page, dlg, banner);
      await dlg.getByText(DISAGREE).waitFor({ timeout: 2000 }).catch(() => { throw new Error(cases[n - 1][0] + ': not said as disagreeing'); });
      assert.equal(await dlg.getByText(RECORDED).count(), 0, cases[n - 1][0]);
      assert.deepEqual(Object.keys(await kept(page)), [keyOf(42, 1751)], cases[n - 1][0] + ': kept');
      if (n === 1) await shot(page, 'h2_outcomes_decisions_disagree');
      await page.locator('#dlgOk').click();
    }
    await checkStored(page, dlg, banner);
    await dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(page), {});
    assert.equal(st.gets.length, cases.length + 1);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: what is stored, when it is not what was pressed, is said exactly; binding unknown with its reason. */
async function h2_recorded_differently_said(browser, base) {
  const cases = [
    ['another result', outc(1, 'ReworkFail', 42, 'amendment', amendId, 2), [/^Stored: Rework FAIL on version 1, recorded by Demo SI at /, `Recorded against amendment ${amendId.slice(0, 8)} v2.`, NOT_EXACTLY]],
    ['another signer', outc(1, 'ReworkPass', 44, 'amendment', amendId, 2), [/^Stored: Rework PASS on version 1, recorded by Demo HOD-2 at /, NOT_EXACTLY]],
    ['another binding (the booking itself)', outc(1, 'ReworkPass', 42, 'booking', uuid(1751), 1), ['Recorded against the booking as booked v1.', NOT_EXACTLY]],
    ['another version of the amendment', outc(1, 'ReworkPass', 42, 'amendment', amendId, 1), [`Recorded against amendment ${amendId.slice(0, 8)} v1.`, NOT_EXACTLY]],
    ['binding unknown, yours, with its reason', outc(1, 'ReworkPass', 42, 'unknown', null, null, '10:00', 'not_in_force'), ['Binding unknown — HOD reconciles', REASON.not_in_force,
      'This result of yours is recorded, but the booking it was recorded against could not be established. The HOD reconciles it against the review list; do not record it again.']],
    ['binding unknown, another signer\'s', outc(1, 'ReworkFail', 44, 'unknown', null, null, '10:00', 'outside_history'), ['Binding unknown — HOD reconciles', REASON.outside_history, NOT_EXACTLY]],
    ['binding unknown, no reason', outc(1, 'ReworkPass', 44, 'unknown', null, null), ['Binding unknown — HOD reconciles', NOT_EXACTLY]],
  ];
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [amendedRow()], () => 'abort', (id, n) => ({ json: storedView(amendedRow, { outcomes: [cases[n - 1][1]] }) }));
  try {
    for (let n = 1; n <= cases.length; n++) {
      const [what, , said] = cases[n - 1];
      await pressLost(page, dlg, row(AMENDED), 'Rework PASS', NO_REPLY);
      await checkStored(page, dlg);
      for (const s of said) await dlg.getByText(s).first().waitFor({ timeout: 2000 }).catch(() => { throw new Error(`${what}: "${s}" not said`); });
      assert.equal(await dlg.getByText(RECORDED).count(), 0, what + ': not "as pressed"');
      if (what === 'binding unknown, no reason') assert.equal(await dlg.locator('p', { hasText: /^(The stored booking|It was recorded before|The recorded order)/ }).count(), 0, 'no reason sentence');
      assert.deepEqual(await kept(page), {}, what + ': established, cleared');
      if (n === 1) await shot(page, 'h2_recorded_differently_said');
      if (n === 5) await shot(page, 'h2_binding_unknown_with_reason');
      await page.locator('#dlgOk').click();
    }
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H3: History and the review row show the binding the server established, never a raw stored number. */
async function h3_history_server_binding(browser, base) {
  const out = (n, defect, extra) => ({ ...summaryEntry(n, { ...booked, defect }), reworkOutcome: 'ReworkPass', outcomeByName: 'Demo SI', outcomeAt: `${date}T10:00:00Z`, ...extra });
  const list = [
    out(1781, 'Synthetic raw amendment number', { outcomeBinding: 'unknown', outcomeBoundId: null, outcomeBoundVersion: null, outcomeBindingReason: 'not_in_force' }),
    out(1782, 'Synthetic early legacy PASS', { outcomeBinding: 'booking', outcomeBoundId: uuid(1782), outcomeBoundVersion: 1, outcomeBindingReason: null }),
    out(1783, 'Synthetic result unaccounted for', { outcomeBinding: 'unknown', outcomeBoundId: null, outcomeBoundVersion: null, outcomeBindingReason: null }),
  ];
  const rework = { key: 'w', shopId: 2, stationCode: mc.code, productionDate: date, shiftCode: 'S1', kind: 'Rework', modelId: 1, defect: 'Synthetic rework row', category: null,
    status: 'Verified', quantity: list.length, unit: 'operations', entries: list };
  const st = newState({ summary: () => ({ status: 'Verified', twoLevel: true, entries: list.length, truncated: false, total: list.length, before: 0, groups: [rework], watermark: '3000', arrivedBehind: 0 }) });
  const { context, page } = await regPage(browser, base, st, { user: 43 });
  const sub = (n, pass, outcomes) => ({ submission: { submissionId: uuid(n), createdBy: 7, kind: 'Rework', currentVersion: 1, status: 'Verified',
    versions: [{ versionNo: 1, payload: booked, submittedBy: 7, submittedAt: `${date}T07:00:00Z` }],
    decisions: [{ decision: 'Verify', decidedBy: 44, decidedAt: `${date}T08:00:00Z`, versionNo: 1 }, pass] }, statusText: 'Verified', changesFromPrevious: [], effective: null,
    outcome: outcomes[0] || null, outcomes });
  const pass = { versionNo: 1, decision: 'ReworkPass', decidedBy: 42, decidedAt: `${date}T10:00:00Z`, note: null };
  const gets = {
    // the raw row names an amendment; the server established that it cannot be told (not in force then)
    [uuid(1781)]: sub(1781, { ...pass, effectiveId: amendId, effectiveVersion: 1 }, [outc(1, 'ReworkPass', 42, 'unknown', null, null, '10:00', 'not_in_force')]),
    // an early PASS with no raw binding, which the server established as the booking itself
    [uuid(1782)]: sub(1782, { ...pass, effectiveId: null, effectiveVersion: null }, [outc(1, 'ReworkPass', 42, 'booking', uuid(1782), 1)]),
    // a raw amendment number and no `outcomes` entry for it
    [uuid(1783)]: sub(1783, { ...pass, effectiveId: amendId, effectiveVersion: 2 }, []),
  };
  await page.route('**/api/register/submissions/*', route => {
    const id = new URL(route.request().url()).pathname.split('/').pop();
    return route.request().method() === 'GET' && gets[id] ? route.fulfill({ json: gets[id] }) : route.fallback();
  });
  try {
    await page.getByRole('row', { name: /Synthetic rework row/ }).getByRole('button', { name: 'Open' }).click();
    const entry = defect => page.locator('li.entry', { hasText: defect });
    await entry('Synthetic raw amendment number').locator('p.outcome').waitFor({ timeout: 4000 });
    // the review row: the reason when the server names one
    assert.match(await entry('Synthetic raw amendment number').locator('p.outcome').innerText(), new RegExp(`· Binding unknown — HOD reconciles ${REASON.not_in_force.replace(/\./g, '\\.')}$`));
    assert.match(await entry('Synthetic early legacy PASS').locator('p.outcome').innerText(), /· against the booking as booked v1$/);
    const historyLine = async defect => {
      await entry(defect).getByRole('button', { name: 'History' }).click();
      const li = entry(defect).locator('ol.history li', { hasText: /^Rework PASS recorded by/ });
      await li.waitFor({ timeout: 4000 });
      return li.innerText();
    };
    const raw = await historyLine('Synthetic raw amendment number');
    assert.match(raw, new RegExp(`^Rework PASS recorded by Demo SI at .+ · Binding unknown — HOD reconciles ${REASON.not_in_force.replace(/\./g, '\\.')}$`), raw);
    assert.doesNotMatch(raw, new RegExp(amendId.slice(0, 8)), 'never the raw amendment number');
    const early = await historyLine('Synthetic early legacy PASS');
    assert.match(early, /^Rework PASS recorded by Demo SI at .+ · against the booking as booked v1$/, early);
    const none = await historyLine('Synthetic result unaccounted for');
    assert.match(none, /^Rework PASS recorded by Demo SI at .+ · Binding not confirmed$/, none);
    assert.doesNotMatch(none, new RegExp(amendId.slice(0, 8)));
    await shot(page, 'h3_history_server_binding');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** L1: outcome_binding_unknown names the reason only when it is known, in English and Hindi. */
async function l1_reason_wording(browser, base) {
  const refusals = [['FAIL', '2', 'before_binding'], ['PASS', '1', ''], ['PASS', '1', 'synthetic_new_reason'], ['PASS', '1', 'order_unclear']];
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [amendedRow()],
    (c, n) => ({ status: 409, json: { code: 'outcome_binding_unknown', title: 'Synthetic server sentence (not shown).', args: refusals[n - 1] } }));
  const MAIN = (pf, v) => `A ${pf} result is already recorded for version ${v}, but the booking and version it was recorded against could not be established. Nothing was recorded now.`;
  const said = [`${MAIN('FAIL', 2)} ${REASON.before_binding} Binding unknown — HOD reconciles.`, `${MAIN('PASS', 1)} Binding unknown — HOD reconciles.`, `${MAIN('PASS', 1)} Binding unknown — HOD reconciles.`];
  try {
    for (let n = 1; n <= 3; n++) {
      await row(AMENDED).getByRole('button', { name: 'Rework FAIL' }).click();
      await toastAfter(page, () => page.locator('#dlgOk').click(), said[n - 1], 'refusal ' + n);
      // R69 (Astra R68 M2): a result IS stored for the version: the stored decision is offered (R67: "Rework result not recorded")
      await dlg.getByRole('heading', { name: 'A rework result is already stored' }).waitFor({ timeout: 4000 });
      await dlg.getByText(said[n - 1]).waitFor({ timeout: 2000 });
      if (n === 1) await shot(page, 'l1_reason_wording');
      assert.deepEqual(await kept(page), {}, 'a refusal is an answer: nothing kept');
      await page.locator('#dlgOk').click();
    }
    await page.evaluate(() => localStorage.setItem('qr.register.lang', 'hi'));
    await page.reload();
    const fail = page.getByRole('button', { name: 'रीवर्क फेल' });
    await fail.waitFor({ timeout: 4000 });
    await fail.click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'वर्ज़न 1 का PASS नतीजा पहले से दर्ज है, पर वह किस बुकिंग और किस वर्ज़न पर दर्ज हुआ था, यह तय नहीं हो सका। अभी कुछ भी दर्ज नहीं हुआ। इसकी मंज़ूरियों और इस नतीजे का दर्ज क्रम उनके दर्ज समय से मेल नहीं खाता। किस बुकिंग पर दर्ज हुआ, पता नहीं — HOD मिलान करेंगे।', 'in Hindi');
    await shot(page, 'l1_reason_wording_hindi');
    assert.equal(st.decided.length, 4);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

// ---- M1: group records and receipts
const a2 = () => [summaryEntry(1791, rej('Synthetic Defect A')), summaryEntry(1792, rej('Synthetic Defect A'))];
/** a recorded lookup answer for `items` (in scope), signed by `by` */
const lookupFor = (id, items, by = 43, extra = {}) => signed({ groupId: id, settled: 'recorded', decision: 'Approve', replayed: true, members: membersOf(items), outOfScope: false, historical: false, basis: null,
  entries: items.map(i => entryOf(i, 'Approve', { groupId: id, count: items.length, by })), ...extra }, by);

/** M1: a record's members and items are read together. */
async function m1_members_vs_items(browser, base) {
  const a = a2(), [A, B] = a.map(e => e.submissionId);
  // (a) members read whole: A v2; the items cut off before an entry number is whole. A receipt for B v1 is not this record's; A v2's is.
  for (const [k, text] of [
    ['members as text', id => `{"groupId":"${id}","decision":"Approve","members":"${A}:2","items":[{"submissionId":"${B.slice(0, 20)}`],
    ['members as a list cut off', id => `{"groupId":"${id}","decision":"Approve","members":["${A}:2",`],
  ].entries()) {
    const id = uuid(881901 + k), t = text[1](id);
    const st = newState({ summary: () => twoRows(a, []), lookup: (c, n) => ({ json: n === 1 ? lookupFor(id, [{ submissionId: B, version: 1 }]) : lookupFor(id, [{ submissionId: A, version: 2 }]) }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: t } });
    try {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), INCOMPLETE, text[0] + ': B v1');
      assert.equal((await stored(page))[SLOT + '43'], t, text[0] + ': kept');
      if (k === 0) await shot(page, 'm1_members_vs_items');
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), /^Recorded: this group of 1 bookings had been approved and signed by you\. The damaged record was set aside on this tablet\.$/, text[0] + ': A v2');
      assert.deepEqual(under(await stored(page), ARCHIVE + '43:'), [t]);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // (b) members read whole name A only, the items name B: the record contradicts itself (never checked)
  {
    const id = uuid(881905), t = `{"groupId":"${id}","decision":"Approve","members":"${A}:2","items":[{"submissionId":"${B}","ver`;
    const st = newState({ summary: () => twoRows(a, []) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: t } });
    try {
      await page.getByText(CONTRADICTS).waitFor({ timeout: 4000 });
      assert.equal(await page.getByRole('button', { name: 'Check the damaged group' }).count(), 0, 'never checked');
      assert.equal(st.lookups.length, 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M1: a receipt must name the saved signer and carry the digest of the saved request. */
async function m1_receipt_signer_digest(browser, base) {
  const a = a2(), items = itemsOf(a);
  const oos = (b, extra = {}) => ({ ...receiptFor(b, true), entries: [], outOfScope: true, ...extra });
  const wrong = [
    ['another signer (signed by them)', b => signed(oos(b), 44)],
    ['the signer of the saved request, another signer in the digest', b => ({ ...oos(b), decidedBy: 43, digest: signed(oos(b), 44).digest })],
    ['a digest of another note', b => signed(oos(b), 43, 'Synthetic other note')],
    ['no signer and no digest', b => { const r = oos(b); delete r.decidedBy; delete r.digest; return r; }],
    ['a signer and no digest', b => { const r = oos(b); delete r.digest; return r; }],
    ['the digest of other members', b => ({ ...oos(b), digest: digestOf(b.groupId, b.decision, membersOf(b.items.map(i => ({ ...i, version: 2 }))), writtenNote(b.groupId, 2, null), 43) })],
    ['the digest of another decision', b => ({ ...oos(b), digest: digestOf(b.groupId, 'Verify', membersOf(b.items), writtenNote(b.groupId, 2, null), 43) })],
    ['the digest in capitals', b => { const r = oos(b); return { ...r, digest: r.digest.toUpperCase() }; }],
    ['the signer as text', b => ({ ...oos(b), decidedBy: '43' })],
    ['in scope, a wrong digest', b => ({ ...receiptFor(b, true), digest: '0'.repeat(64) })],
    ['in scope, another signer named', b => ({ ...receiptFor(b, true), decidedBy: 44 })],
  ];
  const answers = [...wrong.map(([, f]) => f), b => oos(b)];
  const rec = { groupId: uuid(881911), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
  const st = newState({ summary: () => twoRows(a, []), answer: (c, n) => ({ json: answers[n - 1](c.body) }) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
  try {
    for (let n = 1; n <= wrong.length; n++) {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), NOT_CONFIRMED, wrong[n - 1][0]);
      assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec, wrong[n - 1][0] + ': pending');
      if (n === 1) await shot(page, 'm1_receipt_wrong_signer_kept');
    }
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), 'This group was recorded. You can no longer see its entries.', 'the right receipt');
    assert.deepEqual(await stored(page), {}, 'cleared');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
  // a damaged record's lookup: out of scope, another signer named: incomplete; the saved signer and digest: set aside
  const id = uuid(881912), text = `{"groupId":"${id}","decision":"Approve","items":[{"submissionId":"${items[0].submissionId}","ver`;
  const out = by => signed({ groupId: id, settled: 'recorded', decision: 'Approve', replayed: true, members: membersOf(items), outOfScope: true, historical: false, basis: null, entries: [] }, by);
  const st2 = newState({ summary: () => twoRows(a, []), lookup: (c, n) => ({ json: n === 1 ? out(44) : n === 2 ? { ...out(43), digest: out(44).digest } : out(43) }) });
  const r2 = await regPage(browser, base, st2, { user: 43, seed: { [SLOT + '43']: text } });
  try {
    for (const what of ['another signer', 'another signer\'s digest']) {
      await toastAfter(r2.page, () => r2.page.getByRole('button', { name: 'Check the damaged group' }).click(), INCOMPLETE, what);
      assert.equal((await stored(r2.page))[SLOT + '43'], text);
    }
    await toastAfter(r2.page, () => r2.page.getByRole('button', { name: 'Check the damaged group' }).click(), 'This group was recorded. You can no longer see its entries. The damaged record was set aside on this tablet.', 'the right lookup');
    assert.deepEqual(under(await stored(r2.page), ARCHIVE + '43:'), [text]);
    assert.deepEqual(st2.errors, []);
  } finally { await r2.context.close(); }
}

/** M1: the tablet's SHA-256 (plain JavaScript) on the standard vectors, in Node and in the browser. */
async function sha256_vectors(browser, base) {
  const src = fs.readFileSync(path.resolve(__dirname, '../../../src/Quality.Api/wwwroot/register/b14/register.js'), 'utf8');
  const a = src.indexOf('  const SHA_PRIMES'), b = src.indexOf('  /** R67 (Astra R66 M1): the digest the server sends');
  assert.ok(a > 0 && b > a, 'the tablet has its own SHA-256');
  const code = src.slice(a, b);
  assert.doesNotMatch(code, /subtle/, 'no crypto.subtle');
  const vectors = [['', 'e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855'], ['abc', 'ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad'],
    ['abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq', '248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1']];
  const extra = ['a'.repeat(55), 'a'.repeat(56), 'a'.repeat(64), 'a'.repeat(1000), 'Synthetic note: हिन्दी नोट ✓ 😀',
    `${uuid(881921).replace(/-/g, '')}\nApprove\n${uuid(1).toLowerCase()}:1,${uuid(2).toLowerCase()}:3\nGroup ${uuid(881921).replace(/-/g, '')} (2 entries): Synthetic\n43`];
  const node = new vm.Script(code + ';this.sha256Hex = sha256Hex;'), sb = { TextEncoder };
  vm.createContext(sb); node.runInContext(sb);
  for (const [t, want] of vectors) assert.equal(sb.sha256Hex(t), want, `Node: "${t.slice(0, 10)}"`);
  for (const t of extra) assert.equal(sb.sha256Hex(t), crypto.createHash('sha256').update(t, 'utf8').digest('hex'), 'Node: ' + t.slice(0, 12));
  // the same without TextEncoder (the tablet's own UTF-8)
  const sb2 = {}; vm.createContext(sb2); node.runInContext(sb2);
  for (const t of extra) assert.equal(sb2.sha256Hex(t), crypto.createHash('sha256').update(t, 'utf8').digest('hex'), 'own UTF-8: ' + t.slice(0, 12));
  // in the browser, on the register's own page (served over plain http)
  const context = await browser.newContext(ctxOpts()), page = await context.newPage();
  try {
    await page.goto(base + '/register/');
    const got = await page.evaluate(([c, ts]) => { const f = new Function(c + ';return sha256Hex;')(); return ts.map(t => f(t)); }, [code, [...vectors.map(v => v[0]), ...extra]]);
    assert.deepEqual(got, [...vectors.map(v => v[1]), ...extra.map(t => crypto.createHash('sha256').update(t, 'utf8').digest('hex'))]);
  } finally { await context.close(); }
}

// ---- M4: a confirmation archives only the exact text the person reviewed
const reconcileRefusal = id => ({ status: 409, json: { code: 'group_reconcile', title: 'Synthetic: decisions of yours are already recorded under this group number.', args: ['group:' + id.toLowerCase()] } });
async function reconcileOpen(page, rec) {
  await page.evaluate(([k, v]) => localStorage.setItem(k, v), [SLOT + '43', JSON.stringify(rec)]);
  await page.reload();
  await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), RECONCILE, 'group_reconcile');
  await page.getByRole('button', { name: 'Reconciliation completed' }).first().click();
  await page.locator('#dlg').getByRole('heading', { name: 'Reconciliation completed?' }).waitFor({ timeout: 4000 });
}
const setSlot = (page, text) => page.evaluate(([k, v]) => v === null ? localStorage.removeItem(k) : localStorage.setItem(k, v), [SLOT + '43', text]);

/** M4: the slot replaced while the confirmation is open: nothing archived, the slot untouched. */
async function m4_slot_changed_during_confirmation(browser, base) {
  const a = a2(), items = itemsOf(a), id = uuid(881931);
  const rec = { groupId: id, decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
  const v2 = { ...rec, items: [{ ...items[0], version: 2 }, items[1]] };
  const damaged = `{"groupId":"${id}","decision":"Appr`;
  const st = newState({ summary: () => twoRows(a, []), answer: c => reconcileRefusal(c.body.groupId) });
  const { context, page } = await regPage(browser, base, st, { user: 43 });
  try {
    for (const [what, replacement] of [['a damaged replacement', damaged], ['the same group with member v2', JSON.stringify(v2)]]) {
      await reconcileOpen(page, rec);
      await setSlot(page, replacement);
      await toastAfter(page, () => page.locator('#dlgOk').click(), CHANGED, what);
      const all = await stored(page);
      assert.equal(all[SLOT + '43'], replacement, what + ': the slot is untouched');
      assert.deepEqual(under(all, ARCHIVE), [], what + ': nothing archived');
      if (what === 'the same group with member v2') {
        await shot(page, 'm4_slot_changed_during_confirmation');
        // it is checked with the server again before it can be confirmed
        assert.equal(await page.getByRole('button', { name: 'Reconciliation completed' }).count(), 0, 'reviewed again first');
        await page.getByRole('button', { name: 'Check the pending group' }).first().waitFor({ timeout: 4000 });
      }
    }
    // a damaged record's "Set it aside": replaced by another damaged text while open
    const d1 = '{"decision":"Approve","items":[{"submissionId":"' + items[0].submissionId + '"', d2 = '{"decision":"Approve","items":[{"submissionId":"' + items[1].submissionId + '"';
    await setSlot(page, d1);
    await page.reload();
    await page.getByRole('button', { name: 'Set the damaged record aside' }).click();
    await setSlot(page, d2);
    await toastAfter(page, () => page.locator('#dlgOk').click(), CHANGED, 'set aside: replaced');
    const all = await stored(page);
    assert.equal(all[SLOT + '43'], d2);
    assert.deepEqual(under(all, ARCHIVE), [], 'nothing archived');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M4: the slot emptied while the confirmation is open: "already" only with an archive of exactly the reviewed text. */
async function m4_empty_slot_archive(browser, base) {
  const a = a2(), items = itemsOf(a), id = uuid(881941);
  const rec = { groupId: id, decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 }, text = JSON.stringify(rec);
  const v2 = JSON.stringify({ ...rec, items: [{ ...items[0], version: 2 }, items[1]] });
  const copy = record => JSON.stringify({ groupId: id, decision: 'Approve', uid: 43, reviewer: 43, items, members: membersOf(items), at: rec.at, disposition: 'reconciled by HOD', dispositionAt: `${date}T11:00:00Z`, record });
  const archiveKey = (uid, n) => `${ARCHIVE}${uid}:1962000000000:${String(n).repeat(32).slice(0, 32)}`;
  const st = newState({ summary: () => twoRows(a, []), answer: c => reconcileRefusal(c.body.groupId) });
  const { context, page } = await regPage(browser, base, st, { user: 43 });
  const clearArchives = () => page.evaluate(p => Object.keys(localStorage).filter(k => k.startsWith(p)).forEach(k => localStorage.removeItem(k)), ARCHIVE);
  try {
    const cases = [
      ['another tab archived exactly this record', { [archiveKey(43, 'a')]: copy(text) }, 'The group had already been set aside as reconciled by the HOD; its record is kept on this tablet. Nothing was sent. You can decide again.'],
      ['no archive', {}, MISSING],
      ['an archive of another record (v2)', { [archiveKey(43, 'b')]: copy(v2) }, MISSING],
      ['an archive of this record under another signer', { [archiveKey(44, 'c')]: copy(text) }, MISSING],
    ];
    for (const [what, archives, said] of cases) {
      await clearArchives();
      await reconcileOpen(page, rec);
      await page.evaluate(([k, as]) => { localStorage.removeItem(k); for (const [x, v] of Object.entries(as)) localStorage.setItem(x, v); }, [SLOT + '43', archives]);
      await toastAfter(page, () => page.locator('#dlgOk').click(), said, what);
      const all = await stored(page);
      assert.equal(all[SLOT + '43'], undefined);
      assert.deepEqual(Object.keys(all).filter(k => k.startsWith(ARCHIVE)).sort(), Object.keys(archives).sort(), what + ': no archive written');
      if (said === MISSING && what === 'no archive') await shot(page, 'm4_empty_slot_missing');
    }
    // a damaged record's "Set it aside" with the slot emptied: found archived (exact text) or not
    const d = '{"decision":"Approve","items":[{"submissionId":"' + items[0].submissionId + '"';
    for (const [what, archives, said] of [['archived exactly', { [archiveKey(43, 'd')]: d }, 'The damaged record was set aside on this tablet. Nothing was sent.'], ['not archived', { [archiveKey(43, 'e')]: d + ' ' }, MISSING]]) {
      await clearArchives();
      await setSlot(page, d);
      await page.reload();
      await page.getByRole('button', { name: 'Set the damaged record aside' }).click();
      await page.evaluate(([k, as]) => { localStorage.removeItem(k); for (const [x, v] of Object.entries(as)) localStorage.setItem(x, v); }, [SLOT + '43', archives]);
      await toastAfter(page, () => page.locator('#dlgOk').click(), said, 'set aside: ' + what);
    }
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h1_network_failure_panel, h1_storage_failure_not_sent, h1_server_error_panel, h1_reload_same_signer_only,
  h2_case_a_v1_pass_then_v2, h2_case_b_outcome_without_history, h2_outcomes_decisions_disagree, h2_recorded_differently_said,
  h3_history_server_binding, l1_reason_wording, m1_members_vs_items, m1_receipt_signer_digest, sha256_vectors,
  m4_slot_changed_during_confirmation, m4_empty_slot_archive };
module.exports = async function r67(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
// run alone (node tools/register/e2e/r67_workflow.js) with the loopback runner of r63_workflow.js
if (require.main === module) require('./r63_workflow').standalone(module.exports, 'r67_workflow').catch(e => { console.error(e); process.exitCode = 1; });
