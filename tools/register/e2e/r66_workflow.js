// R66 (Astra's review of R65): a rework PASS/FAIL is said as recorded only when the server's reply confirms it (this booking, the
// result pressed on the version shown, by the person signed in, bound to the booking shown, and `effective` agreeing); any other
// reply is "Result not confirmed" with a check of the stored decision; the server's outcome_binding_unknown refusal is said in English
// and Hindi; a recorded result shows what it was recorded against. A pending group is cleared only by a receipt whose every entry
// carries the one note the SAVED request produces (its member count, its own note or none) and whose members are exactly the saved
// ones. A saved group record that contradicts itself in its raw text (two signers, two versions of an entry, items and members that
// differ) is damaged and never sent, checked or settled under any sign-in. Every archive copy has its own identity and never
// overwrites another. Loopback API answers only (no database); every name, number and figure is synthetic. Run alone
// (node tools/register/e2e/r66_workflow.js) or from b14_recovery.js. With R6X_SHOTS=<dir> the new tablet states are saved as
// r66_*_tablet.jpg (1x, synthetic, mocked server). Each check is one of:
//   h2_success_needs_confirmation   H2: 200 replies with another version, another signer, another result, another binding (the
//                                   booking instead of the amendment, the amendment at another version, none), no such decision,
//                                   `effective` disagreeing or missing, another booking's number, a reply that is not JSON, and (as
//                                   booked) an amendment as `effective` or a binding to the amendment, and an `outcome` missing,
//                                   null or naming another signer, version, result or binding: each shows "Result not
//                                   confirmed" (never the success), and the list is read again; the confirming reply shows success
//   h2_check_stored_decision        H2: "Check the stored decision" reads the booking (GET submissions/{id}, its `outcome`) and says
//                                   what is stored: the result pressed (recorded), another signer's result with binding "unknown"
//                                   ("Binding unknown"), no result (outcome null: still awaiting), a read that fails, another
//                                   booking, a malformed outcome, and (a server without `outcome`) the booking's decisions
//   h2_binding_unknown_said         H2: 409 outcome_binding_unknown is a refusal (R69: "A rework result is already stored", with the
//                                   stored decision offered), in English and Hindi
//   h2_review_entry_binding         H2: a recorded result on the review list says what it was recorded against (the booking as
//                                   booked vN, amendment xxxxxxxx vN) or "Binding unknown — HOD reconciles"
//   h3_contradictory_notes_kept     H3: members' notes that differ, a count that is not the saved request's, a note suffix the saved
//                                   request did not have (or lacking the one it had), an extra, a missing or a repeated member, and
//                                   a historical answer without its basis: all kept pending
//   h3_matching_receipt_clears      H3: the exact receipt clears (with and without the saved request's own note, which is sent);
//                                   a historical one is said as found from the decision notes; the damaged record's lookup is
//                                   kept on differing notes and set aside on identical ones
//   h4_duplicate_uid_damaged        H4: "uid":43 … "uid":44 (either order) and uid / reviewer naming two signers: damaged, never
//                                   checked or sent, single decisions blocked, set aside with its exact text kept
//   h4_duplicate_member_version_damaged  H4: an entry twice at two versions (in the items, inside one item, in the members, between
//                                   items and members): damaged; neither the owner's nor another sign-in sends or checks it
//   m7_two_archives_kept            M7: two reconciliations and a damaged record set aside in the same millisecond: three archives
//   m7_archive_never_overwrites     M7: an identity that is taken is never written (another is drawn); when none is free, or the
//                                   copy does not read back exactly, the pending group is kept and the tablet says so
'use strict';
const { echoed, decisionOf, readOf } = require('./echo.js');
const assert = require('node:assert/strict');
const path = require('node:path');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H60 } = require('./r60_workflow.js');
const { helpers: H62 } = require('./r62_workflow.js');
const { helpers: H65 } = require('./r65_workflow.js');
const { uuid, date, until, summaryEntry, rej, mc } = H;
const { membersOf, receiptFor, entryOf, groupNote, signed } = H60;   // R67: receipts carry decidedBy and digest
const { regPage, newState, twoRows, rowOpen, signIn, signOut, SLOT, ARCHIVE } = H62;
const { booked, confirmed, toastAfter, stored, under, itemsOf, emptySummary } = H65;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  await page.screenshot({ path: path.join(dir, `r66_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: true });
};
const NOT_CONFIRMED = 'The server answered, but the answer could not be confirmed as the receipt for this group. The group is kept on this tablet; press Check the pending group.';
const INCOMPLETE = 'The server\'s answer was incomplete, so nothing was settled. The damaged record is kept on this tablet; press Check the damaged group again.';
const HIST_APPROVED = n => `Recorded before group records were kept — found from the decision notes: a group of ${n} bookings approved and signed by you. The HOD confirms it against the review list.`;
const CONTRADICTS = /^A group decision kept on this tablet contradicts itself:/;
const groupTraffic = st => st.reads.filter(r => /\/decisions\/group/.test(r));
/** R69 (Astra R68 H3): a press not confirmed stays kept for its booking version, and another press on that version offers its check
 *  instead of sending; these checks press the same version again and again, so the kept press is removed before each new one */
const clearPending = page => page.evaluate(() => Object.keys(localStorage).filter(k => k.startsWith('qr-reg-outcome-pending:')).forEach(k => localStorage.removeItem(k)));

// ---- the Section Incharge's rework list (user 42), with the decision POST and the single-booking GET answered by the check
const amendId = 'ab12cd34-0000-4000-8000-000000001661', otherAmend = 'ef56ab78-0000-4000-8000-000000001662';
const view = (n, payload, effective, extra = {}) => ({ submission: { submissionId: uuid(n), createdBy: 7, kind: 'Rework', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1',
  status: 'Approved', currentVersion: 1, createdAt: `${date}T07:${String(n % 60).padStart(2, '0')}:00Z`, amendsSubmissionId: null, isReversal: false,
  versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${date}T07:00:00Z` }],
  decisions: [{ decision: 'Verify', decidedBy: 44, decidedAt: `${date}T08:00:00Z`, versionNo: 1 }, { decision: 'Approve', decidedBy: 43, decidedAt: `${date}T09:00:00Z`, versionNo: 1 }], ...extra },
  statusText: 'Approved', changesFromPrevious: [], awaiting: 'outcome', effective });
const amendedRow = () => view(1651, booked, { submissionId: amendId, version: 2, payload: { ...booked, reworkOperation: 'FACE', operations: 2, defect: 'Synthetic face fault (amended)' }, authors: [8] });
const plainRow = () => view(1652, { ...booked, defect: 'Synthetic plain fault' }, null);
/** answer(call, n) → { status, json } or { status, body, contentType }; one(id, n) → the same for GET submissions/{id} (null: not routed). */
async function siPage(browser, base, rows, answer, one) {
  const st = newState({ users: { 42: { role: 'QualityManager', name: 'Demo SI' } }, summary: emptySummary, list: u => u.searchParams.get('awaitingOutcome') === 'true' ? rows() : [] });
  const { context, page } = await regPage(browser, base, st, { user: 42 });
  st.decided = []; st.gets = [];
  const fulfil = (route, a) => a.body !== undefined ? route.fulfill({ status: a.status || 200, body: a.body, contentType: a.contentType || 'application/json' }) : route.fulfill({ status: a.status || 200, json: a.json ?? {} });
  await page.route('**/api/register/submissions/*/decision', route => {
    const call = { id: route.request().url().split('/').slice(-2)[0], body: JSON.parse(route.request().postData() || '{}') };
    st.decided.push(call);
    return fulfil(route, echoed(answer(call, st.decided.length) || {}, decisionOf(call)));   // R73: the register's echo
  });
  await page.route('**/api/register/submissions/*', route => {
    const id = new URL(route.request().url()).pathname.split('/').pop();
    if (route.request().method() !== 'GET' || !/^[0-9a-f-]{36}$/.test(id) || !one) return route.fallback();
    st.gets.push(id);
    return fulfil(route, echoed(one(id, st.gets.length) || { status: 404, json: { title: 'Synthetic: not found' } }, readOf(id)));
  });
  const sec = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) });
  await sec.waitFor({ timeout: 4000 });
  const row = hasText => sec.locator('li.entry', { hasText });
  return { st, context, page, row, listReads: () => st.reads.filter(r => /awaitingOutcome=true/.test(r)).length };
}
/** the confirming reply with one change made by `f` (to the reply, its submission and its rework decision) */
const altered = (c, f) => { const r = JSON.parse(JSON.stringify(confirmed(c))); f(r, r.submission, r.submission.decisions[0], r.outcome); return r; };

/** H2: success only on a reply that confirms the result pressed; anything else is "Result not confirmed". */
async function h2_success_needs_confirmation(browser, base) {
  const wrongAmended = [
    ['another version', (r, s, d) => { d.versionNo = 2; }],
    ['another signer', (r, s, d) => { d.decidedBy = 44; }],
    ['another result', (r, s, d) => { d.decision = 'ReworkFail'; }],
    ['bound to the booking itself', (r, s, d) => { d.effectiveId = s.submissionId; d.effectiveVersion = 1; }],
    ['bound to the amendment at another version', (r, s, d) => { d.effectiveVersion = 1; }],
    ['bound to another amendment', (r, s, d) => { d.effectiveId = otherAmend; }],
    ['no binding', (r, s, d) => { delete d.effectiveId; delete d.effectiveVersion; }],
    ['no such decision', (r, s) => { s.decisions = [{ decision: 'Approve', decidedBy: 43, decidedAt: `${date}T09:00:00Z`, versionNo: 1 }]; }],
    ['effective naming another amendment', r => { r.effective = { ...r.effective, submissionId: otherAmend }; }],
    ['effective at another version', r => { r.effective = { ...r.effective, version: 3 }; }],
    ['effective null', r => { r.effective = null; }],
    ['effective missing', r => { delete r.effective; }],
    ['another booking\'s number', (r, s) => { s.submissionId = uuid(991651); }],
    ['no submission', r => { delete r.submission; }],
    // the reply's `outcome` (the stored result with its binding) must say the same
    ['outcome missing', r => { delete r.outcome; }],
    ['outcome null', r => { r.outcome = null; }],
    ['outcome by another signer', (r, s, d, o) => { o.decidedBy = 44; }],
    ['outcome on another version', (r, s, d, o) => { o.versionNo = 2; }],
    ['outcome of another result', (r, s, d, o) => { o.decision = 'ReworkFail'; }],
    ['outcome binding unknown', (r, s, d, o) => { o.binding = 'unknown'; o.boundId = null; o.boundVersion = null; }],
    ['outcome bound to the booking itself', (r, s, d, o) => { o.binding = 'booking'; o.boundId = s.submissionId; o.boundVersion = 1; }],
    ['outcome bound to the amendment at another version', (r, s, d, o) => { o.boundVersion = 1; }],
    ['outcome naming the amendment as "booking"', (r, s, d, o) => { o.binding = 'booking'; }],
  ];
  const wrongPlain = [
    ['an amendment as effective', r => { r.effective = { submissionId: amendId, version: 2, payload: booked }; }],
    ['bound to an amendment', (r, s, d) => { d.effectiveId = amendId; d.effectiveVersion = 2; }],
    ['bound to the booking at another version', (r, s, d) => { d.effectiveVersion = 2; }],
    ['outcome bound to an amendment', (r, s, d, o) => { o.binding = 'amendment'; o.boundId = amendId; o.boundVersion = 2; }],
    ['outcome bound to the booking at another version', (r, s, d, o) => { o.boundVersion = 2; }],
  ];
  let mode = 'amended';
  const answers = [...wrongAmended.map(([, f]) => c => ({ json: altered(c, f) })),
    () => ({ body: '{"submission":', contentType: 'application/json' }),                   // not JSON
    () => ({ body: 'Synthetic: OK', contentType: 'text/plain' }),
    () => ({ json: {} }),
    c => ({ json: confirmed(c) }),                                                          // the confirming reply: success
    ...wrongPlain.map(([, f]) => c => ({ json: altered(c, f) })),
    c => ({ json: confirmed(c) })];
  const names = [...wrongAmended.map(([n]) => n), 'a cut-off JSON body', 'a text body', 'an empty object', 'CONFIRMED', ...wrongPlain.map(([n]) => 'as booked: ' + n), 'CONFIRMED'];
  const { st, context, page, row, listReads } = await siPage(browser, base, () => [amendedRow(), plainRow()], (c, n) => answers[n - 1](c));
  const dlg = page.locator('#dlg');
  try {
    for (let n = 1; n <= answers.length; n++) {
      if (names[n - 1] === 'as booked: ' + wrongPlain[0][0]) mode = 'plain';
      const r = mode === 'amended' ? row('Synthetic face fault (amended)') : row('Synthetic plain fault');
      const pressed = mode === 'amended' ? 'Rework PASS' : 'Rework FAIL';
      await r.getByRole('button', { name: pressed }).waitFor({ timeout: 4000 });
      const before = listReads();
      await page.evaluate(() => { document.getElementById('toast').textContent = ''; });
      await r.getByRole('button', { name: pressed }).click();
      await page.locator('#dlgOk').click();
      await until(page, () => st.decided.length === n, names[n - 1] + ': sent');
      if (names[n - 1] === 'CONFIRMED') {
        await until(page, async () => (await page.locator('#toast').innerText().catch(() => '')) === `${pressed} recorded.`, names[n - 1] + ': success');
        continue;
      }
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
      await dlg.getByText(/^The server answered, but its reply did not confirm what was recorded/).waitFor({ timeout: 2000 });
      assert.equal(await page.getByText(/^Rework (PASS|FAIL) recorded/).count(), 0, names[n - 1] + ': never said as recorded');
      assert.equal(await page.locator('#toast').innerText(), '', names[n - 1] + ': no success toast');
      await until(page, () => listReads() > before, names[n - 1] + ': the list is read again');
      if (n === 1) {
        await dlg.getByText(`You pressed: Rework PASS on version 1, against amendment ${amendId.slice(0, 8)} v2, signed by you.`).waitFor({ timeout: 2000 });
        await shot(page, 'h2_success_needs_confirmation');
      }
      if (names[n - 1] === 'as booked: ' + wrongPlain[0][0]) await dlg.getByText('You pressed: Rework FAIL on version 1, against the booking as booked v1, signed by you.').waitFor({ timeout: 2000 });
      await page.locator('#dlgCancel').click();
      await clearPending(page);   // R69 (Astra R68 H3)
    }
    // the requests: the amendment and its version, or both null as booked
    assert.deepEqual([st.decided[0].body.effectiveId, st.decided[0].body.effectiveVersion, st.decided[0].body.version], [amendId, 2, 1]);
    const last = st.decided[st.decided.length - 1].body;
    assert.deepEqual([last.decision, last.effectiveId, last.effectiveVersion], ['ReworkFail', null, null]);
    assert.equal(st.gets.length, 0, 'nothing read unless asked');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: "Check the stored decision" says what is stored on the booking. */
async function h2_check_stored_decision(browser, base) {
  const stored1 = (d) => ({ ...amendedRow(), submission: { ...amendedRow().submission, decisions: [...amendedRow().submission.decisions, ...d] }, awaiting: null });
  // the server's `outcome`: the result stored for the current version with its binding (null: none)
  const outcome = (decision, by, binding, boundId, boundVersion, at = '10:00') => ({ versionNo: 1, decision, decidedBy: by, decidedAt: `${date}T${at}:00Z`, binding, boundId, boundVersion });
  // R67 (Astra R66 H2): with `outcomes` (every result recorded, one per version), which the check reads the pressed version from
  const gets = [
    () => ({ json: { ...stored1([{ versionNo: 1, decision: 'ReworkPass', decidedBy: 42, decidedAt: `${date}T10:00:00Z`, note: null, effectiveId: amendId, effectiveVersion: 2 }]), outcome: outcome('ReworkPass', 42, 'amendment', amendId, 2), outcomes: [outcome('ReworkPass', 42, 'amendment', amendId, 2)] } }),
    () => ({ json: { ...stored1([{ versionNo: 1, decision: 'ReworkFail', decidedBy: 44, decidedAt: `${date}T10:05:00Z`, note: null }]), outcome: outcome('ReworkFail', 44, 'unknown', null, null, '10:05'), outcomes: [outcome('ReworkFail', 44, 'unknown', null, null, '10:05')] } }),
    () => ({ json: { ...amendedRow(), outcome: null, outcomes: [] } }),
    () => ({ status: 500, json: { title: 'Synthetic: the server had a problem.' } }),
    () => ({ json: { ...amendedRow(), submission: { ...amendedRow().submission, submissionId: uuid(991652) } } }),
    () => ({ json: { ...amendedRow(), outcome: outcome('ReworkPass', 42, 'amendment', null, 2), outcomes: [] } }),          // malformed
    // a server that sends no `outcome` (nor `outcomes`): R67 (Astra R66 H2) never reads the raw decisions alone: not confirmed
    () => ({ json: stored1([{ versionNo: 1, decision: 'ReworkPass', decidedBy: 42, decidedAt: `${date}T10:00:00Z`, note: null, effectiveId: amendId, effectiveVersion: 2 }]) }),
  ];
  const { st, context, page, row } = await siPage(browser, base, () => [amendedRow()], () => ({ json: {} }), (id, n) => gets[n - 1]());
  const dlg = page.locator('#dlg');
  const check = async n => {
    await clearPending(page);   // R69 (Astra R68 H3): an earlier press kept (not established) would be checked instead of sending
    await row('Synthetic face fault (amended)').getByRole('button', { name: 'Rework PASS' }).click();
    await page.locator('#dlgOk').click();
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await dlg.getByRole('button', { name: 'Check the stored decision' }).click();
    await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
    assert.equal(st.gets.length, n, 'the booking read once');
    assert.equal(st.gets[n - 1], uuid(1651), 'this booking');
  };
  try {
    await check(1);
    await dlg.getByText(/^Stored: Rework PASS on version 1, recorded by Demo SI at /).waitFor({ timeout: 2000 });
    await dlg.getByText(`Recorded against amendment ${amendId.slice(0, 8)} v2.`).waitFor({ timeout: 2000 });
    await dlg.getByText('This is the result you pressed: it is recorded.').waitFor({ timeout: 2000 });
    await shot(page, 'h2_check_stored_decision');
    await page.locator('#dlgOk').click();
    await check(2);
    await dlg.getByText(/^Stored: Rework FAIL on version 1, recorded by Demo HOD-2 at /).waitFor({ timeout: 2000 });
    await dlg.getByText('Binding unknown — HOD reconciles').waitFor({ timeout: 2000 });
    await dlg.getByText(/^This is not exactly the result you pressed/).waitFor({ timeout: 2000 });
    assert.equal(await dlg.getByText(/it is recorded\.$/).count(), 0);
    await page.locator('#dlgOk').click();
    await check(3);
    // R69 (Astra R68 H1): nothing on the version yet is not established (R67: "Nothing was recorded; record it again from the list.")
    await dlg.getByText('No result is visible yet. Check again.').waitFor({ timeout: 2000 });
    await page.locator('#dlgOk').click();
    await check(4);
    await dlg.getByText(/^The stored decision could not be read: Synthetic: the server had a problem\./).waitFor({ timeout: 2000 });
    await page.locator('#dlgOk').click();
    await check(5);
    await dlg.getByText(/^The stored decision could not be read: the reply was not this booking\./).waitFor({ timeout: 2000 });
    await page.locator('#dlgOk').click();
    await check(6);
    await dlg.getByText(/^The stored decision could not be read: the stored result could not be read\./).waitFor({ timeout: 2000 });
    await page.locator('#dlgOk').click();
    await check(7);
    await dlg.getByText(/^Still not confirmed: the stored records of this booking disagree/).waitFor({ timeout: 2000 });
    assert.equal(await dlg.getByText('This is the result you pressed: it is recorded.').count(), 0);
    await page.locator('#dlgOk').click();
    assert.equal(await page.getByText(/^Rework PASS recorded/).count(), 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: outcome_binding_unknown is a refusal, said with its values, in English and in Hindi. */
async function h2_binding_unknown_said(browser, base) {
  // R67 (Astra R66 L1): args [PASS|FAIL, version, reason] ('' when the server does not know why)
  const refusal = { status: 409, json: { code: 'outcome_binding_unknown', title: 'Synthetic server sentence (not shown: the register\'s own words are).', args: ['PASS', '1', ''] } };
  const { st, context, page, row } = await siPage(browser, base, () => [amendedRow()], () => refusal);
  const dlg = page.locator('#dlg');
  const EN = 'A PASS result is already recorded for version 1, but the booking and version it was recorded against could not be established. Nothing was recorded now. Binding unknown — HOD reconciles.';
  try {
    await row('Synthetic face fault (amended)').getByRole('button', { name: 'Rework FAIL' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), EN, 'outcome_binding_unknown');
    // R69 (Astra R68 M2): a result IS stored for the version: "A rework result is already stored", offering the stored decision
    await dlg.getByRole('heading', { name: 'A rework result is already stored' }).waitFor({ timeout: 4000 });
    await dlg.getByText(EN).waitFor({ timeout: 2000 });
    assert.equal(await page.getByText(/^Rework (PASS|FAIL) recorded/).count(), 0);
    await shot(page, 'h2_binding_unknown_said');
    await page.locator('#dlgOk').click();
    // and in Hindi
    await page.evaluate(() => localStorage.setItem('qr.register.lang', 'hi'));
    await page.reload();
    const fail = page.getByRole('button', { name: 'रीवर्क फेल' });
    await fail.waitFor({ timeout: 4000 });
    await fail.click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'वर्ज़न 1 का PASS नतीजा पहले से दर्ज है, पर वह किस बुकिंग और किस वर्ज़न पर दर्ज हुआ था, यह तय नहीं हो सका। अभी कुछ भी दर्ज नहीं हुआ। किस बुकिंग पर दर्ज हुआ, पता नहीं — HOD मिलान करेंगे।', 'in Hindi');
    await shot(page, 'h2_binding_unknown_said_hindi');
    assert.equal(st.decided.length, 2);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: a recorded rework result on the review list says what it was recorded against. */
async function h2_review_entry_binding(browser, base) {
  const out = (n, defect, binding, extra = {}) => ({ ...summaryEntry(n, { ...booked, defect }), reworkOutcome: 'ReworkPass', outcomeByName: 'Demo SI', outcomeAt: `${date}T10:00:00Z`, outcomeBinding: binding, ...extra });
  const list = [
    out(1671, 'Synthetic as booked', 'booking', { outcomeBoundId: uuid(1671), outcomeBoundVersion: 1 }),
    out(1672, 'Synthetic amended', 'amendment', { outcomeBoundId: amendId, outcomeBoundVersion: 2 }),
    out(1673, 'Synthetic unknown', 'unknown', { outcomeBoundId: null, outcomeBoundVersion: null }),
    out(1674, 'Synthetic amendment named incompletely', 'amendment', { outcomeBoundId: amendId, outcomeBoundVersion: null }),
    out(1675, 'Synthetic older server', null),
  ];
  const rework = { key: 'w', shopId: 2, stationCode: mc.code, productionDate: date, shiftCode: 'S1', kind: 'Rework', modelId: 1, defect: 'Synthetic rework row', category: null,
    status: 'Verified', quantity: list.length, unit: 'operations', entries: list };
  const st = newState({ summary: () => ({ status: 'Verified', twoLevel: true, entries: list.length, truncated: false, total: list.length, before: 0, groups: [rework], watermark: '3000', arrivedBehind: 0 }) });
  const { context, page } = await regPage(browser, base, st, { user: 43 });
  try {
    await rowOpen(page, 'Synthetic rework row').click();
    const line = defect => page.locator('li.entry', { hasText: defect }).locator('p.outcome');
    await line('Synthetic as booked').waitFor({ timeout: 4000 });
    assert.match(await line('Synthetic as booked').innerText(), /^Rework PASS recorded by Demo SI at .+ · against the booking as booked v1$/);
    assert.match(await line('Synthetic amended').innerText(), new RegExp(`^Rework PASS recorded by Demo SI at .+ · against amendment ${amendId.slice(0, 8)} v2$`));
    assert.match(await line('Synthetic unknown').innerText(), /^Rework PASS recorded by Demo SI at .+ · Binding unknown — HOD reconciles$/);
    assert.match(await line('Synthetic amendment named incompletely').innerText(), /· Binding unknown — HOD reconciles$/, 'never the latest amendment');
    assert.doesNotMatch(await line('Synthetic older server').innerText(), /·/, 'no binding named: nothing added');
    await shot(page, 'h2_review_entry_binding');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

// ---- H3: the receipt must match the SAVED request exactly
const a2 = () => [summaryEntry(1681, rej('Synthetic Defect A')), summaryEntry(1682, rej('Synthetic Defect A'))];
/** entries whose (only) decision carries the note given per entry */
const notedEach = (b, notes, by = 43) => b.items.map((i, k) => { const e = entryOf(i, b.decision, { groupId: b.groupId, count: b.items.length, by }); e.submission.decisions[0].note = notes[k]; return e; });

/** H3: receipts that do not match the saved request exactly keep the group pending. */
async function h3_contradictory_notes_kept(browser, base) {
  const a = a2(), items = itemsOf(a), extra = { submissionId: uuid(1683), version: 1 };
  const tag = b => groupNote(b.groupId, 2);
  const wrong = [
    ['members\' notes differ', b => ({ ...receiptFor(b, true), entries: notedEach(b, [tag(b), tag(b) + ': Synthetic other note']) })],
    ['members\' notes differ by their suffix', b => ({ ...receiptFor(b, true), entries: notedEach(b, [tag(b) + ': Synthetic one', tag(b) + ': Synthetic two']) })],
    ['a count that is not the saved request\'s', b => ({ ...receiptFor(b, true), entries: notedEach(b, [groupNote(b.groupId, 3), groupNote(b.groupId, 3)]) })],
    ['a note suffix the saved request did not have', b => ({ ...receiptFor(b, true), entries: notedEach(b, [tag(b) + ': Synthetic', tag(b) + ': Synthetic']) })],
    ['an extra member', b => { const c = { ...b, items: [...b.items, extra] }; return receiptFor(c, true); }],
    ['an extra member, notes with the saved count', b => { const c = { ...b, items: [...b.items, extra] }; return { ...receiptFor(c, true), entries: notedEach(c, [tag(b), tag(b), tag(b)]) }; }],
    ['a missing member', b => { const c = { ...b, items: b.items.slice(0, 1) }; return { ...receiptFor(c, true), entries: notedEach(c, [tag(b)]) }; }],
    ['a member listed twice', b => { const r = receiptFor(b, true); return { ...r, entries: [r.entries[0], r.entries[0]] }; }],
    ['members twice in the membership', b => ({ ...receiptFor(b, true), members: `${b.items[0].submissionId}:1,${b.items[0].submissionId}:1` })],
    ['historical without its basis', b => ({ ...receiptFor(b, true), historical: true })],
  ];
  {
    const rec = { groupId: uuid(881681), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
    const st = newState({ summary: () => twoRows(a, []), answer: (c, n) => ({ json: wrong[n - 1][1](c.body) }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
    try {
      for (let n = 1; n <= wrong.length; n++) {
        await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), NOT_CONFIRMED, wrong[n - 1][0]);
        assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec, `${wrong[n - 1][0]}: the group is kept`);
        assert.deepEqual(under(await stored(page), ARCHIVE), [], `${wrong[n - 1][0]}: nothing archived`);
      }
      await shot(page, 'h3_contradictory_notes_kept');
      assert.ok(st.groups.every(g => g.body.groupId === rec.groupId && g.body.note === null), 'the same group, with no note of its own');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    // a saved request WITH a note of its own: a receipt without it, or with another, keeps it pending
    const rec = { groupId: uuid(881682), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43, note: '  Synthetic batch note ' };
    const own = [b => ({ ...receiptFor(b, true) }), b => ({ ...receiptFor(b, true), entries: notedEach(b, [tag(b) + ': Synthetic other', tag(b) + ': Synthetic other']) }),
      b => ({ ...receiptFor(b, true), entries: notedEach(b, [tag(b) + ':   Synthetic batch note ', tag(b) + ':   Synthetic batch note ']) })];
    const st = newState({ summary: () => twoRows(a, []), answer: (c, n) => ({ json: own[n - 1](c.body) }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
    try {
      for (let n = 1; n <= own.length; n++) {
        await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), NOT_CONFIRMED, 'own note ' + n);
        assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec);
      }
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** H3: the exact receipt (and the damaged record's lookup with one note shared by every entry) clears the group. */
async function h3_matching_receipt_clears(browser, base) {
  const a = a2(), items = itemsOf(a);
  for (const [n, extra, answer, said] of [
    [881691, {}, b => receiptFor(b, true), 'Confirmed: this group of 2 bookings had been recorded.'],
    [881692, { note: '  Synthetic batch note ' }, b => ({ ...receiptFor(b, true), entries: notedEach(b, [groupNote(b.groupId, 2) + ': Synthetic batch note', groupNote(b.groupId, 2) + ': Synthetic batch note']) }), 'Confirmed: this group of 2 bookings had been recorded.'],
    [881693, {}, b => ({ ...receiptFor(b, true), historical: true, basis: 'decision_notes' }), HIST_APPROVED(2)],
  ]) {
    const rec = { groupId: uuid(n), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43, ...extra };
    const st = newState({ summary: () => twoRows(a, []), answer: c => ({ json: answer(c.body) }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
    try {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), said, 'receipt ' + n);
      assert.deepEqual(await stored(page), {}, 'cleared');
      assert.equal(st.groups[0].body.note, extra.note === undefined ? null : extra.note, 'the request as saved (with its own note)');
      if (n === 881693) { assert.equal(await page.getByText(/^Confirmed: this group/).count(), 0, 'historical: not said as plainly confirmed'); await shot(page, 'h3_matching_receipt_clears'); }
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // the damaged record's read-only lookup: entries whose notes differ keep it; one note shared by every entry sets it aside
  const id = uuid(881694), text = `{"groupId":"${id}","decision":"Approve","items":[{"submissionId":"${items[0].submissionId}","ver`;
  const rec = (notes) => signed({ groupId: id, settled: 'recorded', decision: 'Approve', replayed: true, members: membersOf(items), outOfScope: false, historical: false, basis: null,
    entries: notedEach({ groupId: id, decision: 'Approve', items }, notes) });
  const answers = [rec([groupNote(id, 2), groupNote(id, 2) + ': Synthetic other']), rec([groupNote(id, 2) + ': Synthetic one', groupNote(id, 2) + ': Synthetic two']), rec([groupNote(id, 2), groupNote(id, 2)])];
  const st = newState({ summary: () => twoRows(a, []), lookup: (c, n) => ({ json: answers[n - 1] }) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
  try {
    for (let n = 1; n < answers.length; n++) {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), INCOMPLETE, 'lookup ' + n);
      assert.equal((await stored(page))[SLOT + '43'], text);
    }
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), 'Recorded: this group of 2 bookings had been approved and signed by you. The damaged record was set aside on this tablet.', 'one note');
    assert.deepEqual(under(await stored(page), ARCHIVE + '43:'), [text]);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

// ---- H4: a record that contradicts itself in its raw text
const intactText = (id, items, tail) => JSON.stringify({ groupId: id, decision: 'Approve', items, at: `${date}T09:00:00Z` }).slice(0, -1) + tail + '}';
/** the record is damaged (contradicts itself), offers no check, blocks the single decision, sends nothing, and is set aside whole */
async function contradictionShown(page, st, text, what, setAside = true) {
  await page.getByRole('heading', { name: 'Damaged group record' }).waitFor({ timeout: 4000 });
  await page.getByText(CONTRADICTS).waitFor({ timeout: 2000 });
  assert.equal(await page.getByRole('heading', { name: 'Group record of another signer' }).count(), 0, what + ': not read as one signer\'s');
  assert.equal(await page.getByRole('button', { name: 'Check the damaged group' }).count(), 0, what + ': never checked');
  assert.equal(await page.getByRole('button', { name: 'Check the pending group' }).count(), 0, what + ': never sent');
  await rowOpen(page, 'Synthetic Defect A').click();
  await toastAfter(page, () => page.getByRole('button', { name: 'Approve', exact: true }).first().click(), /^A group decision kept on this tablet is damaged\. Check it first/, what + ': the single decision');
  assert.deepEqual(groupTraffic(st), [], what + ': no group request or lookup');
  assert.equal(st.singles.length, 0, what + ': nothing decided');
  assert.equal((await stored(page))[SLOT + '43'], text, what + ': kept as it was');
  if (!setAside) return;
  await page.getByRole('button', { name: 'Set the damaged record aside' }).click();
  await toastAfter(page, () => page.locator('#dlgOk').click(), 'The damaged record was set aside on this tablet. Nothing was sent.', what + ': set aside');
  const all = await stored(page);
  assert.equal(all[SLOT + '43'], undefined);
  assert.deepEqual(under(all, ARCHIVE + '43:'), [text], what + ': its exact text archived');
}

/** H4: two signers named in one record (duplicate "uid", or uid and reviewer disagreeing). */
async function h4_duplicate_uid_damaged(browser, base) {
  const a = a2(), items = itemsOf(a);
  const cases = [
    ['"uid":43 then "uid":44', id => intactText(id, items, ',"uid":43,"uid":44')],
    ['"uid":44 then "uid":43', id => intactText(id, items, ',"uid":44,"uid":43')],
    ['"uid":43 then "uid":"44"', id => intactText(id, items, ',"uid":43,"uid":"44"')],
    ['uid 43 and reviewer 44', id => intactText(id, items, ',"uid":43,"reviewer":44')],
    ['a signer inside an item', id => intactText(id, [{ ...items[0], uid: 44 }, items[1]], ',"uid":43')],
  ];
  for (let k = 0; k < cases.length; k++) {
    const [what, make] = cases[k], text = make(uuid(881701 + k));
    const st = newState({ summary: () => twoRows(a, []) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      if (k === 0) { await page.getByText(CONTRADICTS).waitFor({ timeout: 4000 }); await shot(page, 'h4_duplicate_uid_damaged'); }
      await contradictionShown(page, st, text, what);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** H4: an entry at two versions (items, one item, members, items against members): damaged under its owner; another sign-in never sends it. */
async function h4_duplicate_member_version_damaged(browser, base) {
  const a = a2(), items = itemsOf(a), [i0, i1] = items.map(i => i.submissionId);
  const cases = [
    ['an entry twice in the items at two versions', id => intactText(id, [items[0], { ...items[0], version: 2 }, items[1]], ',"uid":43')],
    ['"version" twice inside one item', id => intactText(id, items, ',"uid":43').replace(`"submissionId":"${i0}","version":1`, `"submissionId":"${i0}","version":1,"version":2`)],
    ['members naming another version than the items', id => intactText(id, items, `,"uid":43,"members":"${i0}:2,${i1}:1"`)],
    ['an entry twice in the members', id => intactText(id, items, `,"uid":43,"members":["${i0}:1","${i0}:2","${i1}:1"]`)],
    ['members that are not the items', id => intactText(id, items, `,"uid":43,"members":"${i0}:1"`)],
    ['"items" twice', id => intactText(id, items, `,"uid":43,"items":[{"submissionId":"${i0}","version":2}]`)],
  ];
  for (let k = 0; k < cases.length; k++) {
    const [what, make] = cases[k], id = uuid(881711 + k), text = make(id);
    const st = newState({ summary: () => twoRows(a, []), logins: { 'hod.b': 44, 'hod.a': 43 } });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      if (k === 1) { await page.getByText(CONTRADICTS).waitFor({ timeout: 4000 }); await shot(page, 'h4_duplicate_member_version_damaged'); }
      await contradictionShown(page, st, text, what, false);
      // another sign-in on this tablet: nothing of this record is sent or checked, and it stays in its owner's slot
      await signOut(page);
      await signIn(page, 'hod.b', 'Demo HOD-2');
      await rowOpen(page, 'Synthetic Defect A').waitFor({ timeout: 4000 });
      assert.equal(await page.getByRole('button', { name: /^Check the (pending|damaged) group$/ }).count(), 0, what + ': nothing offered to another signer');
      assert.ok(!st.reads.some(r => r.toLowerCase().includes(id.toLowerCase())), what + ': its number never sent');
      assert.deepEqual(groupTraffic(st), [], what + ': no group request under either sign-in');
      // back to its owner: still damaged, still not checked
      await signOut(page);
      await signIn(page, 'hod.a', 'Demo HOD');
      await page.getByText(CONTRADICTS).waitFor({ timeout: 4000 });
      assert.equal(await page.getByRole('button', { name: 'Check the damaged group' }).count(), 0);
      assert.deepEqual(groupTraffic(st), []);
      assert.equal((await stored(page))[SLOT + '43'], text, what + ': kept');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

// ---- M7: archive copies
const reconcileRefusal = id => ({ status: 409, json: { code: 'group_reconcile', title: 'Synthetic: decisions of yours are already recorded under this group number.', args: ['group:' + id.toLowerCase()] } });
const NOW = 1962000000000;
const fixedClock = () => { const t = 1962000000000; Date.now = () => t; };
async function reconcile(page, rec, ok = true) {
  await page.evaluate(([k, v]) => localStorage.setItem(k, v), [SLOT + '43', JSON.stringify(rec)]);
  await page.reload();
  await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), /^Earlier decisions were found under this group number\./, 'group_reconcile');
  await page.getByRole('button', { name: 'Reconciliation completed' }).first().click();
  await toastAfter(page, () => page.locator('#dlgOk').click(), ok ? /^The group was set aside as reconciled by the HOD/ : /^The group could not be set aside, so it is kept on this tablet\./, 'reconciliation completed');
}

/** M7: two reconciliations and a damaged record set aside in the same millisecond each keep their own archive. */
async function m7_two_archives_kept(browser, base) {
  const a = a2(), items = itemsOf(a);
  const recA = { groupId: uuid(881721), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
  const recB = { groupId: uuid(881722), decision: 'Approve', items, at: `${date}T09:01:00Z`, uid: 43 };
  const st = newState({ summary: () => twoRows(a, []), answer: c => reconcileRefusal(c.body.groupId) });
  const { context, page } = await regPage(browser, base, st, { user: 43 });
  await page.addInitScript(fixedClock);
  try {
    await page.reload();
    assert.equal(await page.evaluate(() => Date.now()), NOW, 'the clock stands still');
    await reconcile(page, recA);
    await reconcile(page, recB);
    const damaged = `{"decision":"Approve","items":[{"submissionId":"${items[0].submissionId}"`;   // no group number left: set aside by the person
    await page.evaluate(([k, v]) => localStorage.setItem(k, v), [SLOT + '43', damaged]);
    await page.reload();
    await page.getByRole('button', { name: 'Set the damaged record aside' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'The damaged record was set aside on this tablet. Nothing was sent.');
    const all = await stored(page);
    const keys = Object.keys(all).filter(k => k.startsWith(ARCHIVE + '43:'));
    assert.equal(keys.length, 3, 'three archives: ' + keys.join(' '));
    assert.ok(keys.every(k => new RegExp(`^${ARCHIVE}43:${NOW}:[0-9a-f]{32}$`).test(k)), 'each with the time and its own 128-bit identity: ' + keys.join(' '));
    const kept = keys.map(k => all[k]);
    assert.deepEqual(kept.filter(t => t.startsWith('{"groupId":"' + uuid(881721))).length + kept.filter(t => t.startsWith('{"groupId":"' + uuid(881722))).length, 2, 'both reconciled groups kept');
    assert.deepEqual(kept.filter(t => t !== damaged).map(t => JSON.parse(t).groupId).sort(), [recA.groupId, recB.groupId]);
    assert.ok(kept.includes(damaged), 'and the damaged record');
    assert.equal(all[SLOT + '43'], undefined);
    await shot(page, 'm7_two_archives_kept');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M7: a taken identity is never written; no free identity, or a copy that does not read back, keeps the pending group. */
async function m7_archive_never_overwrites(browser, base) {
  const a = a2(), items = itemsOf(a);
  const hex = '5a'.repeat(16), taken = `${ARCHIVE}43:${NOW}:${hex}`, earlierStyle = `${ARCHIVE}43:${NOW}`;
  const st = newState({ summary: () => twoRows(a, []), answer: c => reconcileRefusal(c.body.groupId) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [taken]: 'Synthetic earlier archive (taken identity)', [earlierStyle]: 'Synthetic earlier archive (time only)' } });
  // the clock stands still; the first identity drawn is the taken one (5a…), then random ones unless window.__always is set
  await page.addInitScript(() => {
    const t = 1962000000000; Date.now = () => t;
    const real = crypto.getRandomValues.bind(crypto);
    window.__draws = 0;
    crypto.getRandomValues = b => { window.__draws++; if (window.__draws === 1 || sessionStorage.getItem('r66.always')) { b.fill(0x5a); return b; } return real(b); };
  });
  try {
    await page.reload();
    const recA = { groupId: uuid(881731), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
    await reconcile(page, recA);
    let all = await stored(page);
    assert.equal(all[taken], 'Synthetic earlier archive (taken identity)', 'the taken identity is not overwritten');
    assert.equal(all[earlierStyle], 'Synthetic earlier archive (time only)', 'nor a key of the time alone');
    const fresh = Object.keys(all).filter(k => k.startsWith(ARCHIVE + '43:') && k !== taken && k !== earlierStyle);
    assert.equal(fresh.length, 1, 'kept under another identity');
    assert.equal(JSON.parse(all[fresh[0]]).groupId, recA.groupId);
    // no identity free: the group stays pending, and the tablet says so
    await page.evaluate(() => sessionStorage.setItem('r66.always', '1'));
    const recB = { groupId: uuid(881732), decision: 'Approve', items, at: `${date}T09:01:00Z`, uid: 43 };
    await reconcile(page, recB, false);
    all = await stored(page);
    assert.deepEqual(JSON.parse(all[SLOT + '43']), recB, 'the pending group is kept');
    assert.equal(all[taken], 'Synthetic earlier archive (taken identity)');
    await shot(page, 'm7_archive_never_overwrites');
    // a copy that does not read back exactly: the group stays pending
    await page.evaluate(() => sessionStorage.removeItem('r66.always'));
    await page.addInitScript(() => {
      const set = Storage.prototype.setItem;
      Storage.prototype.setItem = function (k, v) { return set.call(this, k, String(k).startsWith('qr-reg-group-damaged:') ? v + ' ' : v); };
    });
    await reconcile(page, recB, false);
    all = await stored(page);
    assert.deepEqual(JSON.parse(all[SLOT + '43']), recB, 'kept when the copy does not read back');
    assert.equal(st.singles.length, 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h2_success_needs_confirmation, h2_check_stored_decision, h2_binding_unknown_said, h2_review_entry_binding,
  h3_contradictory_notes_kept, h3_matching_receipt_clears, h4_duplicate_uid_damaged, h4_duplicate_member_version_damaged,
  m7_two_archives_kept, m7_archive_never_overwrites };
module.exports = async function r66(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
// run alone (node tools/register/e2e/r66_workflow.js) with the loopback runner of r63_workflow.js
if (require.main === module) require('./r63_workflow').standalone(module.exports, 'r66_workflow').catch(e => { console.error(e); process.exitCode = 1; });
