// R69 (Astra's review of R68): a rework PASS/FAIL whose check finds the booking still at the version pressed with NO result on it is
// kept ("No result is visible yet. Check again."), with "Check again" and "Send the same result again" (the identical request; the
// register keeps one result per version, so it records it or confirms the one already recorded, never twice); a press is written to
// this tablet and read back before anything is sent, or nothing is sent; each press has its own identity and its slot is reserved
// and cleared under a Web Lock of its signer, only while it holds exactly that press; a second press on a version still waiting is
// offered the check instead; a browser without Web Locks sends no rework result; only the register's own refusals of a rework result
// settle a press (a coded 429, a 401 or a gateway's coded 4xx leave it pending); the binding stored with a decision must agree with
// the one the server established (GET, History, the review row); a group receipt or refusal clears the slot only while it holds the
// exact text sent; a "not_recorded" lookup naming a signer or digest is incomplete. Loopback API answers only (no database); every
// name, number and figure is synthetic. Run alone (node tools/register/e2e/r69_workflow.js) or from b14_recovery.js. With
// R6X_SHOTS=<dir> the new tablet states are saved as r69_*_tablet.jpg (800x1280, 1x, synthetic, mocked server). R6X_WWW=<dir> serves
// another copy of the register (its wwwroot), as the before/after run against the R68 tablet code does.
// Each check is one of:
//   h1_empty_lookup_keeps_press     H1: the check finds the booking at the version pressed and no result: "No result is visible yet.
//                                   Check again." with "Check again" and "Send the same result again"; the press stays kept and listed
//   h1_delayed_post_after_empty_get H1: the original POST (its reply lost to the tablet's timeout) is recorded by the server only AFTER
//                                   the empty check: the press was kept, and the next check finds it recorded as pressed and clears it
//   h1_send_same_again_confirms     H1: "Send the same result again" sends the identical request (version, result, booking shown, note);
//                                   a lost reply keeps the same press (same text and pressId); the confirming reply clears it
//   h2_storage_failure_nothing_sent H2: storage that throws, or reads back something else: the confirmation stays open with "Could not
//                                   save this request on this tablet. Nothing sent.", and no request is made
//   h3_two_tabs_distinct_press      H3: tab A's press (reply held), cleared in tab B by a check (the booking corrected since), then B's
//                                   own press on that version: A's late refusal leaves B's press (another pressId) where it is
//   h3_second_press_offers_check    H3: PASS/FAIL on a version whose press is waiting (same tab, or reserved by another tab while this
//                                   tab's confirmation was open) sends nothing and offers "Check the stored decision"
//   h3_no_locks_refuses             H3: a browser without Web Locks sends no rework result and says so; nothing is kept
//   m2_coded_429_pending            M2: 429 with a code (its own, or a register code), 408 with a code, a gateway's 403/400 with codes
//                                   of its own: "Result not confirmed" and the press kept
//   m2_401_pending                  M2: a 401 ends the session; the press stays and is shown to its signer after signing in again
//   m2_register_refusal_clears      M2: stale_version, outcome_booking_changed, not_reviewer: "Rework result not recorded", cleared;
//                                   outcome_recorded: "A rework result is already stored" with the stored decision offered, cleared
//   m1_contradictory_binding_not_confirmed  M1: a decision stored against the booking at v1 and `outcomes` saying the booking at v77
//                                   (Astra's case), the booking stored and an amendment established, a legacy decision and an
//                                   amendment, another amendment version: "Still not confirmed" and kept; History and the review row
//                                   say "Binding not confirmed"
//   m1_legacy_and_unknown_still_ok  M1: a legacy decision (no stored binding) established as the booking, and a stored amendment
//                                   established as unknown, are read as before (GET and History)
//   h4_receipt_slot_changed_kept    H4: the slot replaced while the group is on its way (same group number, member A v2 for A v1):
//                                   the receipt for the request sent leaves the new text and says the record changed
//   h4_refusal_slot_changed_kept    H4: the same with the register's refusal of the group number
//   m3_not_recorded_with_signer_incomplete  M3: "not_recorded" (and "open", "reconcile") naming a signer or a digest: incomplete,
//                                   the damaged record kept; a clean "not_recorded" sets it aside
//   hi_new_messages                 the new sentences in Hindi (the empty lookup and the waiting press)
'use strict';
const { echoed, decisionOf, readOf } = require('./echo.js');
const assert = require('node:assert/strict');
const path = require('node:path');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H60 } = require('./r60_workflow.js');
const { helpers: H62 } = require('./r62_workflow.js');
const { helpers: H65 } = require('./r65_workflow.js');
const { uuid, date, until, summaryEntry, rej, mc, ctxOpts } = H;
const { membersOf, receiptFor, signed } = H60;
const { regPage, newState, twoRows, signIn, SLOT, ARCHIVE } = H62;
const { booked, confirmed, toastAfter, stored, under, itemsOf, emptySummary } = H65;

const tablet = () => ({ ...ctxOpts(), viewport: { width: 800, height: 1280 }, deviceScaleFactor: 1 });
const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  await page.screenshot({ path: path.join(dir, `r69_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: true });
};
const OC = 'qr-reg-outcome-pending:';
const NO_REPLY = 'No reply came back from the server (the network failed, or it took too long), so this tablet does not know whether the result was recorded. Do not record it again before checking.';
const SERVER = s => `The server had a problem (${s}) and did not say whether the result was recorded, so this tablet does not say it was. Do not record it again before checking.`;
const NOT_VISIBLE = 'No result is visible yet. Check again.';
const SEND_AGAIN = 'Send the same result again sends exactly what you pressed: the same version, result and booking. The register keeps one result per version, so sending the same result again either records it or confirms the one already recorded, and can never record it twice.';
const NOT_SAVED = 'Could not save this request on this tablet. Nothing sent.';
const PAUSED = 'Rework results are paused on this browser: it cannot keep a pressed result safely between its tabs. Nothing was sent. Use an up-to-date browser.';
const WAITING = 'A result for this booking version is already waiting on this tablet: it was pressed, but the server has not confirmed it. Nothing was sent now. Check the stored decision first.';
// R73 (Astra R72 H2)
const SENDING = 'This result was already sent a second time, and that send did not settle what is stored, so it can only be checked now, not sent again. If nothing is recorded on it, the HOD reconciles it.';
const STILL = 'It stays listed on this tablet as not confirmed. Check it again later, or ask the HOD.';
const CLEARED = 'This check found what is stored for the version you pressed, so it is no longer listed as not confirmed on this tablet.';
const DISAGREE = 'Still not confirmed: the stored records of this booking disagree, so this tablet cannot say what was recorded. Ask the HOD before recording anything.';
const RECORDED = 'This is the result you pressed: it is recorded.';
const MINE_UNKNOWN = 'This result of yours is recorded, but the booking it was recorded against could not be established. The HOD reconciles it against the review list; do not record it again.';
const NOT_EXACTLY = /^This is not exactly the result you pressed/;
const GP_CHANGED_SEND = 'The kept record changed while it was being sent. It was left on this tablet as it is now. Review it again.';
const INCOMPLETE = 'The server\'s answer was incomplete, so nothing was settled. The damaged record is kept on this tablet; press Check the damaged group again.';
const NOT_IN_FORCE = 'The stored booking and version were not the work in force when the result was recorded.';

// ---- the Section Incharge's rework list (user 42; another Section Incharge, 45), the PASS/FAIL POST and GET submissions/{id}
const amendId = 'ab12cd34-0000-4000-8000-000000001961';
const view = (n, payload, effective) => ({ submission: { submissionId: uuid(n), createdBy: 7, kind: 'Rework', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1',
  status: 'Approved', currentVersion: 1, createdAt: `${date}T07:${String(n % 60).padStart(2, '0')}:00Z`, amendsSubmissionId: null, isReversal: false,
  versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${date}T07:00:00Z` }],
  decisions: [{ decision: 'Verify', decidedBy: 44, decidedAt: `${date}T08:00:00Z`, versionNo: 1 }, { decision: 'Approve', decidedBy: 43, decidedAt: `${date}T09:00:00Z`, versionNo: 1 }] },
  statusText: 'Approved', changesFromPrevious: [], awaiting: 'outcome', effective });
const AMENDED = 'Synthetic face fault (amended)', PLAIN = 'Synthetic plain fault';
const amendedRow = () => view(1951, booked, { submissionId: amendId, version: 2, payload: { ...booked, reworkOperation: 'FACE', operations: 2, defect: AMENDED }, authors: [8] });
const plainRow = () => view(1952, { ...booked, defect: PLAIN }, null);
const OWN = uuid(1952);
/** an `outcomes` entry (as the server sends it) */
const outc = (versionNo, decision, by, binding, boundId, boundVersion, at = '10:00', reason = null) => ({ versionNo, decision, decidedBy: by, decidedAt: `${date}T${at}:00Z`, binding, boundId, boundVersion, reason });
/** its decision row, with the binding stored with it (since R65: the booking or amendment shown; none for an unknown one) */
const rawOf = (o, effectiveId = o.binding === 'unknown' ? null : o.boundId, effectiveVersion = o.binding === 'unknown' ? null : o.boundVersion) => ({
  versionNo: o.versionNo, decision: o.decision, decidedBy: o.decidedBy, decidedAt: o.decidedAt, note: null, effectiveId, effectiveVersion });
/** GET submissions/{id}: the booking `row()` at version `current`, holding these results (`outcomes`, with their raw rows unless
 *  `raws` is given) and `outcome` (the current version's entry unless given) */
function storedView(row, { current = 1, outcomes = [], raws, outcome } = {}) {
  const r = row(), s = r.submission, versions = [...s.versions];
  for (let v = 2; v <= current; v++) versions.push({ versionNo: v, payload: s.versions[0].payload, submittedBy: 7, submittedAt: `${date}T11:0${v}:00Z` });
  return { ...r, awaiting: null, submission: { ...s, currentVersion: current, versions, decisions: [...s.decisions, ...(raws || outcomes.map(o => rawOf(o)))] },
    outcome: outcome !== undefined ? outcome : outcomes.find(o => o.versionNo === current) || null, outcomes };
}
const plainPass = () => outc(1, 'ReworkPass', 42, 'booking', OWN, 1);
/** answer(call, n) and one(id, n) give { status, json } | { status, body, contentType } | 'abort' | a promise of one of them */
function routes(page, st, answer, one) {
  // R73 (Astra R72 M2): a coded refusal is echoed as the register's own (echo.js)
  const fulfil = (route, a) => a === 'abort' ? route.abort('failed').catch(() => { })
    : a.body !== undefined ? route.fulfill({ status: a.status || 200, body: a.body, contentType: a.contentType || 'application/json' }).catch(() => { })
    : route.fulfill({ status: a.status || 200, json: a.json ?? {} }).catch(() => { });
  return Promise.all([
    page.route('**/api/register/submissions/*/decision', async route => {
      const call = { id: route.request().url().split('/').slice(-2)[0], body: JSON.parse(route.request().postData() || '{}'), auth: route.request().headers().authorization, page };
      st.decided.push(call);
      return fulfil(route, echoed((await answer(call, st.decided.length)) || {}, decisionOf(call)));
    }),
    page.route('**/api/register/submissions/*', async route => {
      const id = new URL(route.request().url()).pathname.split('/').pop();
      if (route.request().method() !== 'GET' || !/^[0-9a-f-]{36}$/.test(id) || !one) return route.fallback();
      st.gets.push({ id, auth: route.request().headers().authorization });
      return fulfil(route, echoed((await one(id, st.gets.length)) || { status: 404, json: { title: 'Synthetic: not found' } }, readOf(id)));
    })]);
}
/** The SI's screen (user 42) with the rework list `rows()`; opts.context: another tab of that browser (same storage and locks). */
async function siPage(browser, base, rows, answer, one, opts = {}) {
  const st = opts.st || newState({ users: { 42: { role: 'QualityManager', name: 'Demo SI' }, 45: { role: 'QualityManager', name: 'Demo SI-2' } }, logins: { 'si.a': 42, 'si.b': 45 },
    summary: emptySummary, list: u => u.searchParams.get('awaitingOutcome') === 'true' ? rows() : [] });
  st.decided = st.decided || []; st.gets = st.gets || [];
  const context = opts.context || await browser.newContext(tablet());
  if (!opts.context) for (const s of opts.init || []) await context.addInitScript(s);
  const { page } = await regPage(browser, base, st, { user: 42, context, noLocks: opts.noLocks });
  await routes(page, st, answer, one);
  const sec = page.locator('section', { has: page.getByRole('heading', { name: opts.heading || /^Rework awaiting PASS\/FAIL/i }) });
  await sec.waitFor({ timeout: 4000 });
  const row = hasText => sec.locator('li.entry', { hasText });
  return { st, context, page, row, dlg: page.locator('#dlg'), banner: page.locator('#ocBanner') };
}
/** R73 (Astra R72 H1): a kept press's text is { oc: 3, press } (a press kept flat by R70–R72 is read as it is) */
const unwrap = text => { const r = JSON.parse(text); return r && typeof r === 'object' && (r.oc === 3 || r.oc === 4 || r.oc === 5) ? r.press : r; };   // R75: { oc: 4 } (Astra R74 H3); R76: { oc: 5 } (Astra R75 H1)
const wrap = press => JSON.stringify({ oc: 3, press });
const kept = page => page.evaluate(p => Object.fromEntries(Object.keys(localStorage).filter(k => k.startsWith(p)).map(k => [k, localStorage.getItem(k)])), OC);
const keyOf = (uid, n, v = 1) => `${OC}${uid}:${uuid(n)}:${v}`;
const clearPending = page => page.evaluate(p => Object.keys(localStorage).filter(k => k.startsWith(p)).forEach(k => localStorage.removeItem(k)), OC);
async function press(page, row, name) { await row.getByRole('button', { name }).click(); await page.locator('#dlgOk').click(); }
async function pressLost(page, dlg, row, name, cause) {
  await press(page, row, name);
  await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
  await dlg.getByText(cause).waitFor({ timeout: 2000 });
}
async function checkStored(page, dlg, from) {
  await (from || dlg).getByRole('button', { name: 'Check the stored decision' }).first().click();
  await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
}
const bannerCards = banner => banner.locator('section');
// the 60-second timeout of a rework result is shortened in this page only
const fastTimeout = () => { const t = window.setTimeout; window.setTimeout = (f, ms, ...a) => t(f, ms === 60000 ? 500 : ms, ...a); };
const deferred = () => { let release; const p = new Promise(r => { release = r; }); return { p, release }; };

/** H1: the booking still at the version pressed and nothing on it: kept, "Check again" and "Send the same result again" offered. */
async function h1_empty_lookup_keeps_press(browser, base) {
  const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [plainRow()], () => 'abort', () => ({ json: storedView(plainRow, { outcomes: [] }) }));
  try {
    await pressLost(page, dlg, row(PLAIN), 'Rework PASS', NO_REPLY);
    const before = await kept(page);
    assert.deepEqual(Object.keys(before), [keyOf(42, 1952)]);
    await checkStored(page, dlg);
    await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 2000 });
    await dlg.getByText(SEND_AGAIN).waitFor({ timeout: 2000 });
    await dlg.getByText(STILL).waitFor({ timeout: 2000 });
    await dlg.getByRole('button', { name: 'Check again' }).waitFor({ timeout: 2000 });
    await dlg.getByRole('button', { name: 'Send the same result again' }).waitFor({ timeout: 2000 });
    assert.equal(await dlg.getByText(/record it again from the list|Nothing was recorded/).count(), 0, 'never "nothing was recorded"');
    assert.deepEqual(await kept(page), before, 'the press is kept, unchanged');
    await shot(page, 'h1_empty_lookup');
    await dlg.getByRole('button', { name: 'Check again' }).click();
    await until(page, () => st.gets.length === 2, 'checked again');
    await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    assert.deepEqual(await kept(page), before);
    await page.locator('#dlgOk').click();
    await banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    assert.equal(st.decided.length, 1, 'nothing sent by a check');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1: the original POST is recorded by the server only after the empty check: the press was kept and the next check confirms it. */
async function h1_delayed_post_after_empty_get(browser, base) {
  let committed = false;
  const original = deferred();
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()],
    // the original request reaches the server late: it is still on its way when the tablet gives up (its timeout), and is
    // recorded when the test releases it
    () => original.p.then(() => { committed = true; return { json: confirmed({ id: OWN, body: st.decided[0].body }) }; }),
    () => ({ json: storedView(plainRow, { outcomes: committed ? [plainPass()] : [] }) }), { init: [fastTimeout] });
  try {
    await pressLost(page, dlg, row(PLAIN), 'Rework PASS', NO_REPLY);
    await checkStored(page, dlg);
    await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 2000 });
    assert.deepEqual(Object.keys(await kept(page)), [keyOf(42, 1952)], 'kept after the empty check');
    // the delayed original is recorded now, after the empty check
    original.release();
    await until(page, () => committed, 'the original recorded');
    await dlg.getByRole('button', { name: 'Check again' }).click();
    await dlg.getByText(RECORDED).waitFor({ timeout: 4000 });
    await dlg.getByText(CLEARED).waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(page), {}, 'confirmed by the next check, then cleared');
    assert.equal(st.decided.length, 1, 'sent once');
    assert.equal(st.gets.length, 2);
    await page.locator('#dlgOk').click();
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1: "Send the same result again": the identical request; a lost reply keeps the same press. R73 (Astra R72 H2): once that second
 *  send is lost the press is checked only (no third send); the check that finds it recorded clears it. */
async function h1_send_same_again_confirms(browser, base) {
  const answers = ['abort', 'abort'];
  let stored = { outcomes: [] };
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [amendedRow()], (c, n) => answers[n - 1],
    () => ({ json: storedView(amendedRow, stored) }));
  try {
    await row(AMENDED).getByRole('button', { name: 'Rework FAIL' }).click();
    await page.locator('#dlg textarea').fill('Synthetic note on the result');
    await page.locator('#dlgOk').click();
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    const k1 = await kept(page), rec = unwrap(k1[keyOf(42, 1951)]);
    assert.match(rec.pid, /^[0-9a-f]{32}$/, 'the press has its own identity');   // R72 (Astra R71 H1): kept as pid
    assert.equal(rec.note, 'Synthetic note on the result');
    await checkStored(page, dlg);
    await dlg.getByRole('button', { name: 'Send the same result again' }).click();
    await until(page, () => st.decided.length === 2, 'sent again');
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    assert.deepEqual(st.decided[1].body, st.decided[0].body, 'the identical request');
    assert.equal(st.decided[1].id, st.decided[0].id);
    assert.deepEqual([st.decided[0].body.version, st.decided[0].body.decision, st.decided[0].body.effectiveId, st.decided[0].body.effectiveVersion, st.decided[0].body.note],
      [1, 'ReworkFail', amendId, 2, 'Synthetic note on the result']);
    // R71 (Astra R70 H1): the same press (same pressId and fields), marked resent before it was sent again
    assert.deepEqual(Object.fromEntries(Object.entries(await kept(page)).map(([k, v]) => [k, unwrap(v)])), { [keyOf(42, 1951)]: { ...unwrap(k1[keyOf(42, 1951)]), resent: true, sending: true } }, 'the same press, marked resent (R73: and sending, until a check settles it)');
    await checkStored(page, dlg);
    await dlg.getByText(SENDING).waitFor({ timeout: 4000 });
    assert.equal(await dlg.getByRole('button', { name: 'Send the same result again' }).count(), 0, 'R73: no third send after a lost second send');
    // the second send was recorded after all: the next check finds it and clears the press
    const o = { ...outc(1, 'ReworkFail', 42, 'amendment', amendId, 2), note: 'Synthetic note on the result' };
    stored = { outcomes: [o], raws: [{ ...rawOf(o), note: o.note }] };
    await dlg.getByRole('button', { name: 'Check again' }).click();
    await dlg.getByText(RECORDED).waitFor({ timeout: 4000 });
    assert.equal(st.decided.length, 2, 'two requests in all');
    assert.deepEqual(await kept(page), {}, 'cleared by the check that found it');
    await page.locator('#dlgOk').click();
    assert.equal(await page.locator('#ocBanner section').count(), 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: a press this tablet cannot keep is never sent; the confirmation stays open. */
async function h2_storage_failure_nothing_sent(browser, base) {
  const cases = [
    ['the write throws', () => { const set = Storage.prototype.setItem; Storage.prototype.setItem = function (k, v) { if (String(k).startsWith('qr-reg-outcome-pending:')) throw new DOMException('Synthetic quota', 'QuotaExceededError'); return set.call(this, k, v); }; }],
    ['it reads back otherwise', () => { const set = Storage.prototype.setItem; Storage.prototype.setItem = function (k, v) { return set.call(this, k, String(k).startsWith('qr-reg-outcome-pending:') ? String(v).slice(0, 40) : v); }; }],
  ];
  for (const [what, init] of cases) {
    const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), null, { init: [init] });
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByText(NOT_SAVED).waitFor({ timeout: 4000 });
      assert.equal(await dlg.getByRole('heading', { name: 'Record rework PASS' }).isVisible(), true, what + ': the confirmation stays open');
      if (what === 'the write throws') await shot(page, 'h2_storage_failure');
      await page.waitForTimeout(300);
      assert.equal(st.decided.length, 0, what + ': no request made');
      assert.deepEqual(await kept(page), {}, what + ': nothing kept');
      await page.locator('#dlgCancel').click();
      assert.equal(await bannerCards(banner).count(), 0, what + ': nothing listed');
      assert.equal(await page.getByText(/^Rework (PASS|FAIL) recorded/).count(), 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** H3: A's late answer clears only A's own press, never B's press kept since on the same version. */
async function h3_two_tabs_distinct_press(browser, base) {
  const aReply = deferred();
  const gets = [() => storedView(plainRow, { current: 2, outcomes: [] })];
  const answer = (c, n) => n === 1 ? aReply.p : 'abort';
  const A = await siPage(browser, base, () => [plainRow()], answer, (id, n) => ({ json: gets[Math.min(n, gets.length) - 1]() }));
  try {
    await press(A.page, A.row(PLAIN), 'Rework PASS');                       // A: the reply is held
    await until(A.page, () => A.st.decided.length === 1, 'A sent');
    const pA = await kept(A.page);
    assert.deepEqual(Object.keys(pA), [keyOf(42, 1952)]);
    // tab B of the same browser: A's press is listed; its check finds the booking corrected since (nothing on v1): cleared there
    const B = await siPage(browser, base, () => [plainRow()], answer, (id, n) => ({ json: gets[Math.min(n, gets.length) - 1]() }), { context: A.context, st: A.st });
    await B.banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await checkStored(B.page, B.dlg, B.banner);
    await B.dlg.getByText('Nothing was recorded on version 1. The booking was corrected since: version 2 is awaiting a result.').waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(B.page), {});
    await B.page.locator('#dlgOk').click();
    // B presses on that version (its list still shows v1): a press of its own, whose reply is lost
    await pressLost(B.page, B.dlg, B.row(PLAIN), 'Rework PASS', NO_REPLY);
    const pB = await kept(B.page);
    assert.notEqual(unwrap(pB[keyOf(42, 1952)]).pid, unwrap(pA[keyOf(42, 1952)]).pid, 'each press has its own identity');   // R72: pid
    // A's late answer: the register refused A's request (the booking was at v2): A's own press only is cleared, and it is gone
    aReply.release({ status: 409, json: { code: 'stale_version', title: 'Synthetic stale version.', args: ['1', '2'] } });
    // R71 (Astra R70 H1): A's own press is no longer in its slot (it was settled in B), so the refusal of A's first send is not
    // taken as its answer: the stored decision of v1 decides (nothing recorded on it, corrected since), and B's press stays exactly
    await A.dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
    await A.dlg.getByText('Nothing was recorded on version 1. The booking was corrected since: version 2 is awaiting a result.').waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(A.page), pB, 'B\'s press stays, exactly');
    await shot(B.page, 'h3_two_tabs_b_kept');
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** H3: a version whose press is waiting is checked, never pressed again (same tab, and a tab whose confirmation was open). */
async function h3_second_press_offers_check(browser, base) {
  const A = await siPage(browser, base, () => [plainRow(), amendedRow()], () => 'abort', () => ({ json: storedView(plainRow, { outcomes: [plainPass()] }) }));
  try {
    await pressLost(A.page, A.dlg, A.row(PLAIN), 'Rework PASS', NO_REPLY);
    await A.page.locator('#dlgCancel').click();
    await A.row(PLAIN).getByRole('button', { name: 'Rework FAIL' }).click();
    await A.dlg.getByRole('heading', { name: 'A result is already waiting' }).waitFor({ timeout: 4000 });
    await A.dlg.getByText(WAITING).waitFor({ timeout: 2000 });
    await A.dlg.getByText('You pressed: Rework PASS on version 1, against the booking as booked v1, signed by you.').waitFor({ timeout: 2000 });
    await shot(A.page, 'h3_second_press_offers_check');
    assert.equal(A.st.decided.length, 1, 'nothing sent');
    await checkStored(A.page, A.dlg);
    await A.dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(A.page), {});
    await A.page.locator('#dlgOk').click();
    // tab B opens its confirmation on the amended booking; tab A presses on it meanwhile (its reply lost); B's OK sends nothing
    const B = await siPage(browser, base, () => [plainRow(), amendedRow()], () => 'abort', null, { context: A.context, st: A.st });
    await B.row(AMENDED).getByRole('button', { name: 'Rework FAIL' }).click();
    await B.dlg.getByRole('heading', { name: 'Record rework FAIL' }).waitFor({ timeout: 4000 });
    await pressLost(A.page, A.dlg, A.row(AMENDED), 'Rework PASS', NO_REPLY);
    const n = A.st.decided.length, pA = await kept(A.page);
    await B.page.locator('#dlgOk').click();
    await B.dlg.getByRole('heading', { name: 'A result is already waiting' }).waitFor({ timeout: 4000 });
    await B.dlg.getByRole('button', { name: 'Check the stored decision' }).waitFor({ timeout: 2000 });
    assert.equal(A.st.decided.length, n, 'B sent nothing');
    assert.deepEqual(await kept(B.page), pA, 'A\'s press untouched');
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** H3: no Web Locks: no rework result is sent. */
async function h3_no_locks_refuses(browser, base) {
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), null, { noLocks: true });
  try {
    await toastAfter(page, () => row(PLAIN).getByRole('button', { name: 'Rework PASS' }).click(), PAUSED, 'paused');
    assert.equal(await dlg.isVisible(), false, 'no confirmation');
    await page.waitForTimeout(200);
    assert.equal(st.decided.length, 0);
    assert.deepEqual(await kept(page), {});
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M2: throttling and a gateway's own codes leave the press pending. */
async function m2_coded_429_pending(browser, base) {
  const answers = [
    { status: 429, json: { code: 'rate_limited', title: 'Synthetic gateway: too many requests.' } },
    { status: 429, json: { code: 'stale_version', title: 'Synthetic gateway: slow down.', args: ['1', '2'] } },
    { status: 408, json: { code: 'outcome_recorded', title: 'Synthetic gateway: timeout.', args: ['PASS', '', ''] } },
    { status: 403, json: { code: 'gateway_policy', title: 'Synthetic proxy policy refusal.' } },
    { status: 400, json: { code: 'synthetic_unfamiliar', title: 'Synthetic unfamiliar refusal.' } },
  ];
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], (c, n) => answers[n - 1]);
  try {
    for (let n = 1; n <= answers.length; n++) {
      await pressLost(page, dlg, row(PLAIN), 'Rework PASS', SERVER(String(answers[n - 1].status)));
      assert.deepEqual(Object.keys(await kept(page)), [keyOf(42, 1952)], `${answers[n - 1].status} ${answers[n - 1].json.code}: kept`);
      assert.equal(await dlg.getByText(/Nothing was recorded/).count(), 0);
      if (n === 1) await shot(page, 'm2_coded_429_pending');
      await page.locator('#dlgCancel').click();
      if (n < answers.length) await clearPending(page);
    }
    assert.equal(st.decided.length, answers.length);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M2: a 401 leaves the press for its signer, shown once they sign in again. */
async function m2_401_pending(browser, base) {
  const { st, context, page, row, banner } = await siPage(browser, base, () => [plainRow()], () => ({ status: 401, json: { code: 'token_expired', title: 'Synthetic: session ended' } }));
  try {
    await press(page, row(PLAIN), 'Rework PASS');
    await page.locator('#login').waitFor({ state: 'visible', timeout: 4000 });
    assert.deepEqual(Object.keys(await kept(page)), [keyOf(42, 1952)], 'kept');
    await signIn(page, 'si.a', 'Demo SI');
    await banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    assert.equal(st.decided.length, 1);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M2: the register's own refusals settle a press; outcome_recorded offers the stored decision. */
async function m2_register_refusal_clears(browser, base) {
  const refusals = [
    { status: 409, json: { code: 'stale_version', title: 'Synthetic.', args: ['1', '2'] } },
    { status: 409, json: { code: 'outcome_booking_changed', title: 'Synthetic.', args: ['', '', amendId, '2'] } },
    { status: 403, json: { code: 'not_reviewer', title: 'You do not review this shop and shift.' } },
  ];
  const answers = [...refusals, { status: 409, json: { code: 'outcome_recorded', title: 'Synthetic.', args: ['FAIL', '', ''] } }];
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], (c, n) => answers[n - 1],
    () => ({ json: storedView(plainRow, { outcomes: [outc(1, 'ReworkFail', 44, 'booking', OWN, 1)] }) }));
  try {
    for (let n = 1; n <= refusals.length; n++) {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Rework result not recorded' }).waitFor({ timeout: 4000 });
      assert.deepEqual(await kept(page), {}, refusals[n - 1].json.code + ': cleared');
      await page.locator('#dlgOk').click();
    }
    await press(page, row(PLAIN), 'Rework PASS');
    await dlg.getByRole('heading', { name: 'A rework result is already stored' }).waitFor({ timeout: 4000 });
    await dlg.getByText('The rework result is already recorded: FAIL, against the booking as booked. A different result needs a correction of the booking first.').waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(page), {}, 'outcome_recorded: cleared');
    await shot(page, 'm2_outcome_recorded_offers_check');
    await dlg.getByRole('button', { name: 'Check the stored decision' }).click();
    await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
    await dlg.getByText(/^Stored: Rework FAIL on version 1, recorded by Demo HOD-2 at /).waitFor({ timeout: 2000 });
    await dlg.getByText(NOT_EXACTLY).waitFor({ timeout: 2000 });
    assert.equal(st.decided.length, answers.length);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The HOD's review list (user 43) with rework rows `list` and History answered from `gets` (id → GET body). */
async function historyPage(browser, base, list, gets) {
  const rework = { key: 'w', shopId: 2, stationCode: mc.code, productionDate: date, shiftCode: 'S1', kind: 'Rework', modelId: 1, defect: 'Synthetic rework row', category: null,
    status: 'Verified', quantity: list.length, unit: 'operations', entries: list };
  const st = newState({ summary: () => ({ status: 'Verified', twoLevel: true, entries: list.length, truncated: false, total: list.length, before: 0, groups: [rework], watermark: '3000', arrivedBehind: 0 }) });
  const context = await browser.newContext(tablet());
  const { page } = await regPage(browser, base, st, { user: 43, context });
  await page.route('**/api/register/submissions/*', route => {
    const id = new URL(route.request().url()).pathname.split('/').pop();
    return route.request().method() === 'GET' && gets[id] ? route.fulfill({ json: gets[id] }) : route.fallback();
  });
  await page.getByRole('row', { name: /Synthetic rework row/ }).getByRole('button', { name: 'Open' }).click();
  const entry = defect => page.locator('li.entry', { hasText: defect });
  const historyLine = async defect => {
    await entry(defect).getByRole('button', { name: 'History' }).click();
    const li = entry(defect).locator('ol.history li', { hasText: /^Rework PASS recorded by/ });
    await li.waitFor({ timeout: 4000 });
    return li.innerText();
  };
  return { st, context, page, entry, historyLine };
}
const histOut = (n, defect, extra) => ({ ...summaryEntry(n, { ...booked, defect }), reworkOutcome: 'ReworkPass', outcomeByName: 'Demo SI', outcomeAt: `${date}T10:00:00Z`, ...extra });
const histSub = (n, pass, outcomes) => ({ submission: { submissionId: uuid(n), createdBy: 7, kind: 'Rework', currentVersion: 1, status: 'Verified',
  versions: [{ versionNo: 1, payload: booked, submittedBy: 7, submittedAt: `${date}T07:00:00Z` }],
  decisions: [{ decision: 'Verify', decidedBy: 44, decidedAt: `${date}T08:00:00Z`, versionNo: 1 }, pass] }, statusText: 'Verified', changesFromPrevious: [], effective: null,
  outcome: outcomes[0] || null, outcomes });
const histPass = { versionNo: 1, decision: 'ReworkPass', decidedBy: 42, decidedAt: `${date}T10:00:00Z`, note: null };

/** M1: a binding the server established that contradicts the binding stored with the decision is never "confirmed". */
async function m1_contradictory_binding_not_confirmed(browser, base) {
  const p = plainPass();
  const cases = [
    ['Astra\'s case: stored the booking at v1, established the booking at v77', { outcomes: [outc(1, 'ReworkPass', 42, 'booking', OWN, 77)], raws: [rawOf(p, OWN, 1)] }],
    ['stored the booking, established an amendment', { outcomes: [outc(1, 'ReworkPass', 42, 'amendment', amendId, 2)], raws: [rawOf(p, OWN, 1)] }],
    ['a legacy decision (none stored), established an amendment', { outcomes: [outc(1, 'ReworkPass', 42, 'amendment', amendId, 2)], raws: [rawOf(p, null, null)] }],
    ['stored amendment v2, established amendment v3', { outcomes: [outc(1, 'ReworkPass', 42, 'amendment', amendId, 3)], raws: [rawOf(p, amendId, 2)] }],
  ];
  const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => ({ json: storedView(plainRow, cases[n - 1][1]) }));
  try {
    await pressLost(page, dlg, row(PLAIN), 'Rework PASS', NO_REPLY);
    await page.locator('#dlgCancel').click();
    for (let n = 1; n <= cases.length; n++) {
      await checkStored(page, dlg, banner);
      await dlg.getByText(DISAGREE).waitFor({ timeout: 2000 }).catch(() => { throw new Error(cases[n - 1][0] + ': not said as disagreeing'); });
      assert.equal(await dlg.getByText(NOT_EXACTLY).count(), 0, cases[n - 1][0]);
      assert.deepEqual(Object.keys(await kept(page)), [keyOf(42, 1952)], cases[n - 1][0] + ': kept');
      if (n === 1) await shot(page, 'm1_contradictory_binding_get');
      await page.locator('#dlgOk').click();
    }
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
  // History and the review row
  const list = [histOut(1971, 'Synthetic booking v77', { outcomeBinding: 'booking', outcomeBoundId: uuid(1971), outcomeBoundVersion: 77, outcomeBindingReason: null }),
    histOut(1972, 'Synthetic stored booking established amendment', { outcomeBinding: 'amendment', outcomeBoundId: amendId, outcomeBoundVersion: 2, outcomeBindingReason: null })];
  const gets = {
    [uuid(1971)]: histSub(1971, { ...histPass, effectiveId: uuid(1971), effectiveVersion: 1 }, [outc(1, 'ReworkPass', 42, 'booking', uuid(1971), 77)]),
    [uuid(1972)]: histSub(1972, { ...histPass, effectiveId: uuid(1972), effectiveVersion: 1 }, [outc(1, 'ReworkPass', 42, 'amendment', amendId, 2)]),
  };
  const h = await historyPage(browser, base, list, gets);
  try {
    await h.entry('Synthetic booking v77').locator('p.outcome').waitFor({ timeout: 4000 });
    assert.match(await h.entry('Synthetic booking v77').locator('p.outcome').innerText(), /· Binding not confirmed$/, 'the review row');
    const astra = await h.historyLine('Synthetic booking v77');
    assert.match(astra, /^Rework PASS recorded by Demo SI at .+ · Binding not confirmed$/, astra);
    assert.doesNotMatch(astra, /v77/);
    const other = await h.historyLine('Synthetic stored booking established amendment');
    assert.match(other, /^Rework PASS recorded by Demo SI at .+ · Binding not confirmed$/, other);
    await shot(h.page, 'm1_contradictory_binding_history');
    assert.deepEqual(h.st.errors, []);
  } finally { await h.context.close(); }
}

/** M1: a legacy decision established as the booking, and a stored amendment established as unknown, are read as before. */
async function m1_legacy_and_unknown_still_ok(browser, base) {
  const p = plainPass();
  const gets = [
    () => storedView(plainRow, { outcomes: [p], raws: [rawOf(p, null, null)] }),
    () => storedView(plainRow, { outcomes: [outc(1, 'ReworkPass', 42, 'unknown', null, null, '10:00', 'not_in_force')], raws: [rawOf(p, amendId, 1)] }),
  ];
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => ({ json: gets[n - 1]() }));
  try {
    await pressLost(page, dlg, row(PLAIN), 'Rework PASS', NO_REPLY);
    await checkStored(page, dlg);
    await dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(page), {});
    await page.locator('#dlgOk').click();
    await pressLost(page, dlg, row(PLAIN), 'Rework PASS', NO_REPLY);
    await checkStored(page, dlg);
    await dlg.getByText(MINE_UNKNOWN).waitFor({ timeout: 2000 });
    await dlg.getByText(NOT_IN_FORCE).waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(page), {});
    await page.locator('#dlgOk').click();
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
  const list = [histOut(1981, 'Synthetic legacy PASS', { outcomeBinding: 'booking', outcomeBoundId: uuid(1981), outcomeBoundVersion: 1, outcomeBindingReason: null }),
    histOut(1982, 'Synthetic unknown binding', { outcomeBinding: 'unknown', outcomeBoundId: null, outcomeBoundVersion: null, outcomeBindingReason: 'not_in_force' })];
  const gets2 = {
    [uuid(1981)]: histSub(1981, { ...histPass, effectiveId: null, effectiveVersion: null }, [outc(1, 'ReworkPass', 42, 'booking', uuid(1981), 1)]),
    [uuid(1982)]: histSub(1982, { ...histPass, effectiveId: amendId, effectiveVersion: 1 }, [outc(1, 'ReworkPass', 42, 'unknown', null, null, '10:00', 'not_in_force')]),
  };
  const h = await historyPage(browser, base, list, gets2);
  try {
    await h.entry('Synthetic legacy PASS').locator('p.outcome').waitFor({ timeout: 4000 });
    assert.match(await h.entry('Synthetic legacy PASS').locator('p.outcome').innerText(), /· against the booking as booked v1$/);
    assert.match(await h.historyLine('Synthetic legacy PASS'), /^Rework PASS recorded by Demo SI at .+ · against the booking as booked v1$/);
    const unknown = await h.historyLine('Synthetic unknown binding');
    assert.ok(unknown.endsWith('· Binding unknown — HOD reconciles ' + NOT_IN_FORCE), unknown);
    assert.deepEqual(h.st.errors, []);
  } finally { await h.context.close(); }
}

// ---- H4: a group receipt or refusal clears the slot only while it holds the exact text sent
const a2 = () => [summaryEntry(1991, rej('Synthetic Defect A')), summaryEntry(1992, rej('Synthetic Defect A'))];
async function slotChangedWhileSent(browser, base, reply, name) {
  const a = a2(), items = itemsOf(a), id = uuid(881991);
  const rec = { groupId: id, decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
  const v2 = JSON.stringify({ ...rec, items: [{ ...items[0], version: 2 }, items[1]] });
  const hold = deferred();
  const st = newState({ summary: () => twoRows(a, []), answer: () => hold.p });
  const context = await browser.newContext(tablet());
  const { page } = await regPage(browser, base, st, { user: 43, context, seed: { [SLOT + '43']: JSON.stringify(rec) } });
  try {
    await page.getByRole('button', { name: 'Check the pending group' }).first().click();
    await until(page, () => st.groups.length === 1, 'sent');
    // another tab keeps the same group number with member A at v2 meanwhile
    await page.evaluate(([k, v]) => localStorage.setItem(k, v), [SLOT + '43', v2]);
    await toastAfter(page, () => hold.release(reply(st.groups[0].body)), GP_CHANGED_SEND, name);
    assert.equal((await stored(page))[SLOT + '43'], v2, 'the new text is left as it is');
    assert.deepEqual(under(await stored(page), ARCHIVE), []);
    await page.getByRole('button', { name: 'Check the pending group' }).first().waitFor({ timeout: 4000 });
    await shot(page, name);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}
async function h4_receipt_slot_changed_kept(browser, base) {
  await slotChangedWhileSent(browser, base, b => ({ json: receiptFor(b, true) }), 'h4_receipt_slot_changed');
}
async function h4_refusal_slot_changed_kept(browser, base) {
  await slotChangedWhileSent(browser, base, b => ({ status: 409, json: { code: 'stale_version', title: 'Synthetic stale version.', args: ['1', '2', 'group:' + b.groupId.toLowerCase()] } }), 'h4_refusal_slot_changed');
}

/** M3: an answer that is not "recorded" names no signer and no digest. */
async function m3_not_recorded_with_signer_incomplete(browser, base) {
  const a = a2(), items = itemsOf(a), id = uuid(881995);
  const text = `{"groupId":"${id}","decision":"Approve","items":[{"submissionId":"${items[0].submissionId}","ver`;
  const bare = (settled, extra = {}) => ({ groupId: id, settled, decision: null, replayed: false, entries: [], members: null, outOfScope: false, historical: false, basis: null, ...extra });
  const answers = [
    bare('not_recorded', { decidedBy: 44, digest: 'a'.repeat(64) }),     // Astra's case: another signer and a digest
    bare('not_recorded', { decidedBy: 43 }),
    bare('not_recorded', { digest: 'b'.repeat(64) }),
    bare('open', { decidedBy: 43 }),
    bare('reconcile', { historical: true, basis: 'decision_notes', digest: 'c'.repeat(64) }),
    bare('not_recorded', { decidedBy: null, digest: null }),
  ];
  const st = newState({ summary: () => twoRows(a, []), lookup: (c, n) => ({ json: answers[n - 1] }) });
  const context = await browser.newContext(tablet());
  const { page } = await regPage(browser, base, st, { user: 43, context, seed: { [SLOT + '43']: text } });
  try {
    for (let n = 1; n < answers.length; n++) {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), INCOMPLETE, 'answer ' + n);
      assert.equal((await stored(page))[SLOT + '43'], text, 'answer ' + n + ': kept');
      assert.deepEqual(under(await stored(page), ARCHIVE), [], 'answer ' + n + ': nothing archived');
      if (n === 1) await shot(page, 'm3_not_recorded_with_signer');
      await page.getByRole('button', { name: 'Check the damaged group' }).waitFor({ timeout: 4000 });
    }
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), /^Nothing was recorded under this group number, and it can no longer be recorded\. Decide those bookings again\. The damaged record was set aside on this tablet\.$/, 'a clean not_recorded');
    assert.deepEqual(under(await stored(page), ARCHIVE + '43:'), [text]);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The new sentences in Hindi. */
async function hi_new_messages(browser, base) {
  const { context, page, row, dlg, st } = await siPage(browser, base, () => [plainRow()], () => 'abort', () => ({ json: storedView(plainRow, { outcomes: [] }) }),
    { heading: /^PASS\/FAIL के लिए बाकी रीवर्क/, init: [() => { if (!sessionStorage.getItem('r69.hi')) { sessionStorage.setItem('r69.hi', '1'); localStorage.setItem('qr.register.lang', 'hi'); } }] });
  try {
    await page.getByRole('button', { name: 'रीवर्क पास' }).click();
    await page.locator('#dlgOk').click();
    await dlg.getByRole('heading', { name: 'नतीजे की पुष्टि नहीं हुई' }).waitFor({ timeout: 6000 });
    await dlg.getByRole('button', { name: 'दर्ज फ़ैसला जाँचें' }).click();
    await dlg.getByText('अभी कोई नतीजा नहीं दिख रहा। फिर से जाँचें।').waitFor({ timeout: 4000 });
    await dlg.getByRole('button', { name: 'वही नतीजा फिर से भेजें' }).waitFor({ timeout: 2000 });
    await dlg.getByRole('button', { name: 'फिर से जाँचें' }).waitFor({ timeout: 2000 });
    await shot(page, 'hi_empty_lookup');
    await page.locator('#dlgOk').click();
    await page.getByRole('button', { name: 'रीवर्क फेल' }).click();
    await dlg.getByRole('heading', { name: 'एक नतीजा पहले से इंतज़ार में है' }).waitFor({ timeout: 4000 });
    await shot(page, 'hi_second_press_offers_check');
    assert.equal(st.decided.length, 1);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h1_empty_lookup_keeps_press, h1_delayed_post_after_empty_get, h1_send_same_again_confirms, h2_storage_failure_nothing_sent,
  h3_two_tabs_distinct_press, h3_second_press_offers_check, h3_no_locks_refuses, m2_coded_429_pending, m2_401_pending, m2_register_refusal_clears,
  m1_contradictory_binding_not_confirmed, m1_legacy_and_unknown_still_ok, h4_receipt_slot_changed_kept, h4_refusal_slot_changed_kept,
  m3_not_recorded_with_signer_incomplete, hi_new_messages };
module.exports = async function r69(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
// R70: the rework screen, its mocks and its waits, for r70_workflow.js
module.exports.helpers = { unwrap, wrap, siPage, storedView, outc, rawOf, plainRow, amendedRow, plainPass, PLAIN, AMENDED, OWN, amendId, kept, keyOf, press, pressLost, checkStored, deferred, fastTimeout, tablet,
  NO_REPLY, SERVER, NOT_VISIBLE, SEND_AGAIN, WAITING, STILL, CLEARED, RECORDED, NOT_EXACTLY, OC };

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
  try {
    for (const [name, run] of Object.entries(checks)) {
      try { await run(browser, base); pass++; console.log(`PASS: r69_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r69_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r69_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
