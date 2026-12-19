// R65 (Astra's review of R64): a group receipt settles a group only when each entry holds THIS group's decision (this signer, this
// group's note, the member's version) and an out-of-scope receipt lists no entries; an intact group the server answered with
// group_reconcile can be closed by its signer once the HOD has reconciled it ("Reconciliation completed"), its record kept; a
// cut-off record is read from its complete JSON tokens only and each settled state carries only its own fields; a group found
// from the decision notes is said with that basis; the shift table not readable (503) is retried with the same number (outbox and
// rebook); the author of the amendment in force, and a booking with no valid operation or count, cannot record PASS/FAIL; the
// result names the amendment AND its version, and the server's refusals (booking changed, already recorded, version missing,
// amender, production clash) are said plainly, never as a success. Loopback API answers only (no database); every name, number and
// figure is synthetic. Run alone (node tools/register/e2e/r65_workflow.js) or from b14_recovery.js. With R6X_SHOTS=<dir> the new
// tablet states are saved as r65_*.jpg (1x, synthetic, mocked server). Each check is one of:
//   h2_receipt_needs_this_groups_decision  H2: an intact group is kept on a receipt whose entries were decided by another signer at
//                                    the same version, under another group's note, a wrong count, a "02" count, no note, an
//                                    untrimmed note, or out of scope WITH entries; this group's receipt (with a note after
//                                    ": ") clears it, and an out-of-scope receipt with no entries clears another
//   h2_lookup_needs_this_groups_decision  H2: the damaged record's lookup: another signer's decisions keep it (incomplete); this
//                                    signer's under this group's note set it aside
//   h3_reconciliation_completed      H3: an intact group answered group_reconcile offers "Reconciliation completed" (only then);
//                                    after the confirmation the record is archived (number, members and versions, signer, "reconciled
//                                    by HOD", time), the slot is free, and a single approval and a new group decision are sent
//   m1_complete_tokens_only          M1: "version":2 (with a space) at the cut is not a version, "version":2, is; "uid":44 at the cut
//                                    is nobody's, "uid":44, is signer 44's; not_recorded/open/reconcile/recorded carrying fields
//                                    not theirs (basis among them) are incomplete
//   m2_historical_basis_shown        M2: a historical answer (lookup and receipt) is said as found from the decision notes, confirmed
//                                    by the HOD; a historical receipt with another basis is not confirmed
//   m3_shift_calendar_outbox_retry   M3: a booking answered 503 shift_calendar_unavailable stays queued with its number and is booked
//                                    exactly once when the server recovers
//   m3_shift_calendar_rebook_retry   M3: a rebook answered 503 shift_calendar_unavailable keeps its request (same new number) and the
//                                    same request is booked exactly once when sent again
//   m5_amender_cannot_record         M5: PASS/FAIL disabled (with the reason) for the author of the amendment in force; the server's
//                                    outcome_amender refusal is shown as a refusal
//   m6_operation_required            M6: PASS/FAIL disabled (with the reason) for a booking in force with no valid operation or count
//   h4_effective_version_bound       H4: PASS/FAIL sends effectiveId and effectiveVersion (null, null as booked); an amendment approved
//                                    while the dialog is open, outcome_booking_changed (to an amendment or to the booking as booked),
//                                    outcome_recorded and outcome_effective_version are shown in a refusal dialog naming the
//                                    bookings, never as a success, and the list is read again
//   approval_production_clash_said   the HOD's approval of an amendment refused with approval_production_clash shows its sentence
'use strict';
const { echoed, decisionOf, readOf } = require('./echo.js');
const assert = require('node:assert/strict');
const path = require('node:path');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H60 } = require('./r60_workflow.js');
const { helpers: H62 } = require('./r62_workflow.js');
const { uuid, date, until, summaryEntry, rej, mc, makerPage, returnedView } = H;
const { membersOf, receiptFor, entryOf, groupNote, signed } = H60;   // R67: receipts carry decidedBy and digest
const { regPage, newState, twoRows, rowOpen, approveRow, SLOT, ARCHIVE } = H62;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  await page.screenshot({ path: path.join(dir, name + '.jpg'), type: 'jpeg', quality: 80, fullPage: true });
};
const stored = page => page.evaluate(() => Object.fromEntries(Object.keys(localStorage).filter(k => k.startsWith('qr-reg-group-')).map(k => [k, localStorage.getItem(k)])));
const under = (all, prefix) => Object.entries(all).filter(([k]) => k.startsWith(prefix)).map(([, v]) => v);
const itemsOf = list => list.map(e => ({ submissionId: e.submissionId, version: 1 }));
const tagOf = (id, items, by) => ({ groupId: id, count: items.length, by });
const recorded = (id, items, extra = {}, by = 43) => signed({ groupId: id, settled: 'recorded', decision: 'Approve', replayed: true, entries: items.map(i => entryOf(i, 'Approve', tagOf(id, items, by))), members: membersOf(items), outOfScope: false, historical: false, basis: null, ...extra }, by);
const bare = (id, settled, extra = {}) => ({ groupId: id, settled, decision: null, replayed: false, entries: [], members: null, outOfScope: false, historical: false, basis: null, ...extra });
const cut = (id, items, decision = 'Approve') => `{"groupId":"${id}","decision":"${decision}","items":[{"submissionId":"${items[0].submissionId}","ver`;
/** entries whose (only) decision carries `note` exactly */
const noted = (b, note, by = 43) => b.items.map(i => { const e = entryOf(i, b.decision, tagOf(b.groupId, b.items, by)); e.submission.decisions[0].note = note; return e; });
const INCOMPLETE = 'The server\'s answer was incomplete, so nothing was settled. The damaged record is kept on this tablet; press Check the damaged group again.';
const NOT_CONFIRMED = 'The server answered, but the answer could not be confirmed as the receipt for this group. The group is kept on this tablet; press Check the pending group.';
const RECONCILE = 'Earlier decisions were found under this group number. This check made no new decision. Reconcile them with the HOD; the group stays on this tablet.';
const SET_ASIDE = ' The damaged record was set aside on this tablet.';
const HIST_APPROVED = n => `Recorded before group records were kept — found from the decision notes: a group of ${n} bookings approved and signed by you. The HOD confirms it against the review list.`;
const NOTES = { historical: true, basis: 'decision_notes' };
const reconcileRefusal = id => ({ status: 409, json: { code: 'group_reconcile', title: 'Synthetic: decisions of yours are already recorded under this group number.', args: ['group:' + id.toLowerCase()] } });
async function toastAfter(page, act, text, what) {
  await page.evaluate(() => { const t = document.getElementById('toast'); t.textContent = ''; });
  await act();
  await until(page, async () => { const s = await page.locator('#toast').innerText().catch(() => ''); return typeof text === 'string' ? s === text : text.test(s); }, what || String(text));
}

/** H2: an intact group is settled only by a receipt whose entries hold this group's decision by this signer. */
async function h2_receipt_needs_this_groups_decision(browser, base) {
  const a = [summaryEntry(1501, rej('Synthetic Defect A')), summaryEntry(1502, rej('Synthetic Defect A'))], items = itemsOf(a);
  const hex = id => id.toLowerCase().replace(/-/g, '');
  const wrong = [
    ['another signer at the same version', b => receiptFor(b, true, 44)],
    ['another group\'s note', b => ({ ...receiptFor(b, true), entries: noted(b, groupNote(uuid(991501), 2)) })],
    ['a wrong count', b => ({ ...receiptFor(b, true), entries: noted(b, groupNote(b.groupId, 3)) })],
    ['a count with a leading zero', b => ({ ...receiptFor(b, true), entries: noted(b, `Group ${hex(b.groupId)} (02 entries)`) })],
    ['"entry" for two', b => ({ ...receiptFor(b, true), entries: noted(b, `Group ${hex(b.groupId)} (2 entry)`) })],
    ['the number with its dashes', b => ({ ...receiptFor(b, true), entries: noted(b, `Group ${b.groupId.toLowerCase()} (2 entries)`) })],
    ['no note', b => ({ ...receiptFor(b, true), entries: noted(b, null) })],
    ['an untrimmed note', b => ({ ...receiptFor(b, true), entries: noted(b, groupNote(b.groupId, 2) + ':  synthetic ') })],
    ['out of scope with entries', b => ({ ...receiptFor(b, true), outOfScope: true })],
    // R66 (Astra R65 H3): the saved request had no note of its own, so a note after ": " is not the one it produced (R65 accepted
    // this receipt as this group's: it is now kept pending, and this group's exact note below clears it)
    ['a note the saved request did not have', b => ({ ...receiptFor(b, true), entries: noted(b, groupNote(b.groupId, 2) + ': Synthetic group note') })],
  ];
  {
    const rec = { groupId: uuid(881501), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
    const st = newState({ summary: () => twoRows(a, []), answer: (c, n) => ({ json: n <= wrong.length ? wrong[n - 1][1](c.body)
      : { ...receiptFor(c.body, true), entries: noted(c.body, groupNote(c.body.groupId, 2)) } }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
    try {
      for (let n = 1; n <= wrong.length; n++) {
        await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), NOT_CONFIRMED, wrong[n - 1][0]);
        assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec, `${wrong[n - 1][0]}: the group is kept`);
        assert.deepEqual(under(await stored(page), ARCHIVE), [], `${wrong[n - 1][0]}: nothing archived`);
      }
      await shot(page, 'r65_h2_foreign_receipt_kept_tablet');
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), 'Confirmed: this group of 2 bookings had been recorded.', 'this group\'s receipt');
      assert.deepEqual(await stored(page), {}, 'this group\'s receipt clears it');
      assert.ok(st.groups.every(g => g.body.groupId === rec.groupId && g.uid === 43), 'always the same group, by its signer');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    const rec = { groupId: uuid(881502), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
    const st = newState({ summary: () => twoRows(a, []), answer: c => ({ json: { ...receiptFor(c.body, true), entries: [], outOfScope: true } }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
    try {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), 'This group was recorded. You can no longer see its entries.', 'out of scope, no entries');
      assert.deepEqual(await stored(page), {});
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** H2: the damaged record's lookup is settled only by this signer's decisions under this group's note. */
async function h2_lookup_needs_this_groups_decision(browser, base) {
  const a = [summaryEntry(1511, rej('Synthetic Defect A')), summaryEntry(1512, rej('Synthetic Defect A'))], items = itemsOf(a);
  const id = uuid(881511), text = cut(id, items);
  const answers = [recorded(id, items, {}, 44), { ...recorded(id, items), entries: items.map(i => entryOf(i, 'Approve')) }, recorded(id, items, { outOfScope: true }), recorded(id, items)];
  const st = newState({ summary: () => twoRows(a, []), lookup: (c, n) => ({ json: answers[n - 1] }) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
  try {
    for (let n = 1; n < answers.length; n++) {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), INCOMPLETE, 'answer ' + n);
      assert.equal((await stored(page))[SLOT + '43'], text, `answer ${n} keeps the record`);
    }
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), 'Recorded: this group of 2 bookings had been approved and signed by you.' + SET_ASIDE, 'this signer\'s decisions');
    assert.deepEqual(under(await stored(page), ARCHIVE + '43:'), [text]);
    assert.equal(st.groups.length + st.settles.length + st.singles.length, 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H3: "Reconciliation completed" archives the reconciled group and frees its signer. */
async function h3_reconciliation_completed(browser, base) {
  const a = [summaryEntry(1521, rej('Synthetic Defect A')), summaryEntry(1522, rej('Synthetic Defect A'))], items = itemsOf(a);
  const b = [summaryEntry(1523, rej('Synthetic Defect B')), summaryEntry(1524, rej('Synthetic Defect B'))];
  const rec = { groupId: uuid(881521), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
  const st = newState({ summary: () => twoRows(a, b), answer: c => c.body.groupId === rec.groupId ? reconcileRefusal(c.body.groupId) : { json: receiptFor(c.body) } });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
  const done = page.getByRole('button', { name: 'Reconciliation completed' });
  try {
    await page.getByRole('button', { name: 'Check the pending group' }).first().waitFor({ timeout: 4000 });
    assert.equal(await done.count(), 0, 'not offered before the server says "reconcile"');
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), RECONCILE, 'group_reconcile');
    await done.first().waitFor({ timeout: 4000 });
    // still blocked: a single decision sends the group again first and decides nothing
    await rowOpen(page, 'Synthetic Defect A').click();
    await toastAfter(page, () => page.getByRole('button', { name: 'Approve', exact: true }).first().click(), RECONCILE, 'the single decision sends the group first');
    assert.equal(st.singles.length, 0, 'nothing decided while the group waits');
    await shot(page, 'r65_h3_reconciliation_completed_offered_tablet');
    // asked first; cancelled: nothing changes
    await done.first().click();
    await page.locator('#dlg').getByText(/Press this only after the HOD has reconciled them/).waitFor({ timeout: 4000 });
    await page.locator('#dlgCancel').click();
    assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec, 'cancelled: kept');
    const groupsBefore = st.groups.length;
    await done.first().click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'The group was set aside as reconciled by the HOD; its record is kept on this tablet. Nothing was sent. You can decide again.');
    const all = await stored(page);
    assert.equal(all[SLOT + '43'], undefined, 'the slot is free');
    const kept = under(all, ARCHIVE + '43:').map(t => JSON.parse(t));
    assert.equal(kept.length, 1, 'one copy, where damaged records are set aside');
    const k = kept[0];
    assert.deepEqual([k.groupId, k.decision, k.uid, k.reviewer, k.disposition], [rec.groupId, 'Approve', 43, 43, 'reconciled by HOD']);
    assert.deepEqual(k.items, items, 'the frozen membership: entries and versions');
    assert.equal(k.members, membersOf(items));
    assert.ok(!Number.isNaN(Date.parse(k.dispositionAt)), 'with the time');
    assert.deepEqual(JSON.parse(k.record), rec, 'and the record as it was kept');
    assert.equal(st.groups.length, groupsBefore, 'nothing was sent');
    assert.equal(await done.count(), 0);
    // the reviewer's next ordinary decisions go ahead: a single approval, then a new group
    await page.getByRole('button', { name: 'Approve', exact: true }).first().waitFor({ timeout: 4000 });   // the row stays open after the redraw
    await page.getByRole('button', { name: 'Approve', exact: true }).first().click();
    await page.locator('#dlgOk').click();
    await until(page, () => st.singles.length === 1, 'the single approval');
    assert.equal(st.singles[0].body.decision, 'Approve');
    assert.equal(st.groups.length, groupsBefore, 'the old group is not sent again');
    await approveRow(page, 'Synthetic Defect B', 2);
    await until(page, () => st.groups.length === groupsBefore + 1, 'the new group');
    const g = st.groups[st.groups.length - 1].body;
    assert.notEqual(g.groupId, rec.groupId);
    assert.deepEqual(g.items.map(i => i.submissionId), b.map(e => e.submissionId));
    await page.getByText('2 bookings approved and signed.').waitFor({ timeout: 4000 });
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M1: complete JSON tokens only, and each settled state with only its own fields. */
async function m1_complete_tokens_only(browser, base) {
  const a = [summaryEntry(1531, rej('Synthetic Defect A')), summaryEntry(1532, rej('Synthetic Defect A'))], items = itemsOf(a);
  const head = id => `{"groupId":"${id}","decision":"Approve","items":[{"submissionId":"${items[0].submissionId}","version":`;
  // the membership names the first entry at version 3: it agrees with a record whose version is cut off, not with one reading 2
  const at3 = id => recorded(id, [{ ...items[0], version: 3 }, items[1]]);
  for (const [n, tail, settles] of [[881531, '2 ', true], [881532, '2', true], [881533, '2,', false], [881534, '2 ,', false]]) {
    const id = uuid(n), text = head(id) + tail;
    const st = newState({ summary: () => twoRows(a, []), lookup: c => ({ json: at3(c.id) }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), settles ? /^Recorded: this group of 2 bookings/ : INCOMPLETE, JSON.stringify(tail));
      assert.equal((await stored(page))[SLOT + '43'], settles ? undefined : text, `cut after "version":${JSON.stringify(tail)}`);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // the signer's number: whole only before a delimiter
  const intact = JSON.stringify({ groupId: uuid(881535), decision: 'Approve', items, at: `${date}T09:00:00Z` }).slice(0, -1);
  for (const [tail, foreign] of [[',"uid":44 ', false], [',"uid":44', false], [',"uid":44,"x":"', true], [',"uid":44 ,', true]]) {
    const text = intact + tail;
    const st = newState({ summary: () => twoRows(a, []), lookup: c => ({ json: bare(c.id, 'open') }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await page.getByRole('heading', { name: foreign ? 'Group record of another signer' : 'Damaged group record' }).waitFor({ timeout: 4000 });
      assert.equal(await page.getByRole('heading', { name: foreign ? 'Damaged group record' : 'Group record of another signer' }).count(), 0, JSON.stringify(tail));
      if (!foreign) await shot(page, 'r65_m1_uid_cut_damaged_tablet');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // each settled state with fields not its own: incomplete (the record is kept); a plain "not_recorded" then sets it aside
  const id = uuid(881536), text = head(id).replace(/"version":$/, '"ver');
  const answers = [
    bare(id, 'not_recorded', { basis: 'decision_notes' }),
    bare(id, 'not_recorded', { replayed: 'yes' }),
    bare(id, 'open', { basis: 'decision_notes' }),
    bare(id, 'open', { historical: true, basis: 'decision_notes' }),
    bare(id, 'reconcile'),                                               // reconcile without its basis
    bare(id, 'reconcile', { historical: true }),
    bare(id, 'reconcile', { historical: true, basis: 'review_list' }),
    bare(id, 'reconcile', { ...NOTES, outOfScope: true }),
    recorded(id, items, { basis: 'decision_notes' }),                    // a basis on a non-historical answer
    recorded(id, items, { historical: true, basis: 'review_list' }),
    recorded(id, items, { historical: 'true', basis: 'decision_notes' }),
    bare(id, 'not_recorded'),
  ];
  const st = newState({ summary: () => twoRows(a, []), lookup: (c, n) => ({ json: answers[n - 1] }) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
  try {
    for (let n = 1; n < answers.length; n++) {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), INCOMPLETE, 'state answer ' + n);
      assert.equal((await stored(page))[SLOT + '43'], text, `state answer ${n} keeps the record`);
    }
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(),
      'Nothing was recorded under this group number, and it can no longer be recorded. Decide those bookings again.' + SET_ASIDE, 'plain not_recorded');
    assert.deepEqual(under(await stored(page), ARCHIVE + '43:'), [text]);
    assert.equal(st.groups.length + st.settles.length, 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M2: a group found from the decision notes is said with that basis; the HOD confirms it. */
async function m2_historical_basis_shown(browser, base) {
  const a = [summaryEntry(1541, rej('Synthetic Defect A')), summaryEntry(1542, rej('Synthetic Defect A'))], items = itemsOf(a);
  {
    const id = uuid(881541), text = cut(id, items);
    const st = newState({ summary: () => twoRows(a, []), lookup: c => ({ json: recorded(c.id, items, NOTES) }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), HIST_APPROVED(2) + SET_ASIDE, 'historical lookup');
      await shot(page, 'r65_m2_historical_basis_lookup_tablet');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    const rec = { groupId: uuid(881542), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
    const st = newState({ summary: () => twoRows(a, []), answer: (c, n) => ({ json: { ...receiptFor(c.body, true), ...(n === 1 ? { historical: true, basis: 'review_list' } : NOTES) } }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
    try {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), NOT_CONFIRMED, 'another basis');
      assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec);
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), HIST_APPROVED(2), 'historical receipt');
      assert.equal(await page.getByText(/^Confirmed: this group/).count(), 0, 'not said as plainly confirmed');
      assert.deepEqual(await stored(page), {});
      await shot(page, 'r65_m2_historical_basis_receipt_tablet');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M3: the outbox keeps a booking answered shift_calendar_unavailable (503) and books it once when the server recovers. */
async function m3_shift_calendar_outbox_retry(browser, base) {
  const day = '2032-03-02', station = { code: 'WIP-SYN', name: 'Synthetic WIP area', shopId: 2, stage: 'MC', kinds: ['WipCount'], machines: [] };
  const errors = [], posts = new Map();
  let down = true;
  const context = await browser.newContext({ serviceWorkers: 'block', viewport: { width: 1280, height: 800 }, deviceScaleFactor: 1 });
  try {
    const page = await context.newPage();
    page.on('pageerror', e => errors.push(String(e)));
    await page.addInitScript(() => sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: 42, token: 'synthetic', role: 'Inspector', gen: '0' })));
    await page.route('**/api/register/**', async route => {
      const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
      if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: day, currentShift: 'S1', shifts: [{ shiftCode: 'S1', startTime: '06:00:00' }] }, context: {
        userId: 42, displayName: 'Synthetic Operator', registerRole: 'Operator', synthetic: true, stations: [station],
        openShift: { id: 'stint-r65', stationCode: station.code, productionDate: day, shiftCode: 'S1', startedAt: day + 'T06:00:00Z', machineIds: [] } } } });
      if (p.endsWith('/submissions') && method === 'POST') {
        const body = route.request().postDataJSON(), list = posts.get(body.submissionId) || [];
        posts.set(body.submissionId, list);
        if (down) { list.push(503); return route.fulfill({ status: 503, json: { code: 'shift_calendar_unavailable', title: 'Synthetic: the shift table could not be read.', args: ['S1', day] } }); }
        list.push(201);
        return route.fulfill({ status: 201, json: { submission: { submissionId: body.submissionId, createdBy: 42, kind: body.kind, stationCode: body.stationCode, shopId: 2, productionDate: body.productionDate,
          shiftCode: body.shiftCode, status: 'Submitted', currentVersion: 1, createdAt: `${day}T09:00:00Z`, versions: [{ versionNo: 1, payload: body.payload, submittedBy: 42, submittedAt: `${day}T09:00:00Z` }], decisions: [] },
          statusText: 'Pending For Verification', changesFromPrevious: [] } });
      }
      if (p.endsWith('/handover')) return route.fulfill({ json: { status: 'Open', exceptions: [], machines: [], unsynced: 0 } });
      if (p.endsWith('/catalogue')) return route.fulfill({ json: {} });
      return route.fulfill({ json: [] });
    });
    await page.goto(base + '/register/');
    await page.getByRole('button', { name: 'WIP count', exact: true }).click();
    await page.locator('input[name=countedQuantity]').fill('7');
    await page.locator('#app form button[type=submit]').click();
    await until(page, () => posts.size === 1, 'the first send');
    const id = [...posts.keys()][0];
    const queued = () => page.evaluate(() => Outbox.forOwner(Outbox.ownerKey(42)));
    await until(page, async () => { const q = await queued(); return q.length === 1 && !q[0].sending && q[0].lastError; }, 'the answer recorded on the queued booking');
    const [it] = await queued();
    assert.equal(it.id, id, 'kept under its own number');
    assert.notEqual(it.state, 'refused', 'never refused');
    assert.match(it.lastError, /^The shift table could not be read just now, so the machine cannot be checked against the hours of shift S1 on .+ It is sent again automatically; do not enter it again\.$/);
    await page.getByText(/The shift table could not be read just now/).first().waitFor({ timeout: 4000 });
    assert.equal(await page.getByText('Not accepted').count(), 0, 'not shown as not accepted');
    await shot(page, 'r65_m3_shift_calendar_queued_tablet');
    // the server recovers; the booking goes again under the same number, once
    down = false;
    await page.evaluate(() => window.dispatchEvent(new Event('online')));
    await until(page, async () => (await queued()).length === 0, 'booked', 12000);
    await page.waitForTimeout(300);
    assert.deepEqual([...posts.keys()], [id], 'one submission number only');
    assert.deepEqual(posts.get(id), [503, 201], 'exactly one success, same number');
    assert.deepEqual(errors, []);
  } finally { await context.close(); }
}

/** M3: a rebook answered shift_calendar_unavailable (503) keeps its request; the same request is booked once when sent again. */
async function m3_shift_calendar_rebook_retry(browser, base) {
  const st = { errors: [] }, results = new Map();
  const payload = { machineId: 1, modelId: 1, category: 'MR', defect: 'Synthetic Defect A', quantity: 4, detectionStage: 'MC', sourceStage: 'MC' };
  const ret = returnedView(1551, mc, date, 'S1', payload, 'WrongDateShift');
  const answer = b => {
    const list = results.get(b.submissionId) || []; results.set(b.submissionId, list);
    if ([...results.values()].flat().length === 0) { list.push(503); return { status: 503, json: { code: 'shift_calendar_unavailable', title: 'Synthetic: the shift table could not be read.', args: ['S2', date] } }; }
    list.push(200); return null;   // the receipt for this request
  };
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret], rebook: answer });
  const keptRb = () => page.evaluate(() => { const p = `rjwl.register.rb2.${location.host}.7.`, out = {};
    for (let i = 0; i < localStorage.length; i++) { const k = localStorage.key(i); if (k.startsWith(p)) out[k.slice(p.length)] = JSON.parse(localStorage.getItem(k)); }
    return out; });
  try {
    const dlg = page.locator('#dlg'), form = page.locator('#app form');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 1, 'the first request');
    await page.getByText(/The shift table could not be read just now, so the machine cannot be checked against the hours of shift S2 .* Your request is kept on this tablet: book it again at the same station, day and shift to send the same request\./).waitFor({ timeout: 4000 });
    const first = st.posts[0].body;
    const k1 = await keptRb();
    assert.deepEqual(Object.keys(k1), [ret.submission.submissionId], 'the request is kept');
    assert.equal(k1[ret.submission.submissionId].id, first.submissionId, 'with its new number');
    await shot(page, 'r65_m3_shift_calendar_rebook_kept_tablet');
    // sent again: the same place sends the same request (number, version, values)
    await page.reload();
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByRole('button', { name: 'Next' }).click();
    await until(page, () => st.posts.length === 2, 'the same request again');
    const second = st.posts[1].body;
    assert.deepEqual(second, first, 'the very same request');
    await page.getByText(/Booked again at MC-SYN · .* · shift S2\. It goes to verification\./).waitFor({ timeout: 4000 });
    assert.deepEqual(await keptRb(), {}, 'settled by its receipt');
    assert.deepEqual([...results.entries()], [[first.submissionId, [503, 200]]], 'exactly one success, same number');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

// ---- the Section Incharge's rework list (PASS/FAIL)
const booked = { modelId: 1, bookingPoint: '3A', reworkStage: 'G3A', reworkOperation: 'BORE', operations: 1, defect: 'Synthetic bore fault' };
const outcomeView = (n, payload, effective) => ({ submission: { submissionId: uuid(n), createdBy: 7, kind: 'Rework', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Approved', currentVersion: 1,
  createdAt: `${date}T07:${String(n % 60).padStart(2, '0')}:00Z`, amendsSubmissionId: null, isReversal: false,
  versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${date}T07:00:00Z` }],
  decisions: [{ decision: 'Verify', decidedBy: 44, decidedAt: `${date}T08:00:00Z`, versionNo: 1 }, { decision: 'Approve', decidedBy: 43, decidedAt: `${date}T09:00:00Z`, versionNo: 1 }] },
  statusText: 'Approved', changesFromPrevious: [], awaiting: 'outcome', effective });
// R66 (Astra R65 H2): the reply that confirms a result (as the server answers it): the booking with the result on the version sent, by
// the signer, bound to the booking shown (the amendment and its version, or the booking itself at its version), `effective` as shown,
// and the stored `outcome` with its binding
const confirmed = (c, by = 42) => { const b = c.body; return { submission: { submissionId: c.id, currentVersion: b.version, status: 'Approved',
  decisions: [{ versionNo: b.version, decision: b.decision, decidedBy: by, decidedAt: `${date}T10:00:00Z`, note: b.note ?? null, effectiveId: b.effectiveId || c.id, effectiveVersion: b.effectiveId ? b.effectiveVersion : b.version }] },
  statusText: 'Approved', changesFromPrevious: [], effective: b.effectiveId ? { submissionId: b.effectiveId, version: b.effectiveVersion, payload: booked, authors: [8] } : null,
  outcome: { versionNo: b.version, decision: b.decision, decidedBy: by, decidedAt: `${date}T10:00:00Z`, binding: b.effectiveId ? 'amendment' : 'booking', boundId: b.effectiveId || c.id, boundVersion: b.effectiveId ? b.effectiveVersion : b.version },
  // R67 (Astra R66 H2): and every result recorded on the booking, one per version, as the server established it
  outcomes: [{ versionNo: b.version, decision: b.decision, decidedBy: by, decidedAt: `${date}T10:00:00Z`, binding: b.effectiveId ? 'amendment' : 'booking', boundId: b.effectiveId || c.id, boundVersion: b.effectiveId ? b.effectiveVersion : b.version, reason: null,
    // R70 (Astra R69 M1): and the note stored with it (the request's note, as the server keeps it)
    note: b.note ?? null }] }; };
const emptySummary = () => ({ status: 'Submitted', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], watermark: '3000', arrivedBehind: 0 });
/** The SI's screen (user 42) with the rework list `rows()`; each PASS/FAIL request is kept and answered by `answer(body, n)`. */
async function siPage(browser, base, rows, answer) {
  const st = newState({ users: { 42: { role: 'QualityManager', name: 'Demo SI' } }, summary: emptySummary, list: u => u.searchParams.get('awaitingOutcome') === 'true' ? rows() : [] });
  const { context, page } = await regPage(browser, base, st, { user: 42 });
  st.decided = [];
  await page.route('**/api/register/submissions/*/decision', route => {
    const call = { id: route.request().url().split('/').slice(-2)[0], body: JSON.parse(route.request().postData() || '{}') };
    st.decided.push(call);
    const a = echoed(answer(call, st.decided.length) || {}, decisionOf(call));   // R73: the register's echo
    return route.fulfill({ status: a.status || 200, json: a.json ?? {} });
  });
  const sec = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) });
  await sec.waitFor({ timeout: 4000 });
  const row = hasText => sec.locator('li.entry', { hasText });
  return { st, context, page, sec, row, listReads: () => st.reads.filter(r => /awaitingOutcome=true/.test(r)).length };
}

/** M5: the author of the amendment in force records no result. */
async function m5_amender_cannot_record(browser, base) {
  const mineId = uuid(1571), otherId = uuid(1572);
  const rows = () => [
    outcomeView(1561, booked, { submissionId: mineId, version: 1, payload: { ...booked, defect: 'Synthetic amended by me' }, authors: [8, 42] }),
    outcomeView(1562, booked, { submissionId: otherId, version: 1, payload: { ...booked, defect: 'Synthetic amended by another' }, authors: [8] }),
    outcomeView(1563, booked, { submissionId: uuid(1573), version: 1, payload: { ...booked, defect: 'Synthetic unreadable authors' }, authors: 'someone' }),
  ];
  const { st, context, page, row } = await siPage(browser, base, rows, () => ({ status: 403, json: { code: 'outcome_amender', title: 'Synthetic server sentence (not shown: the register\'s own words are).', args: [] } }));
  try {
    const mine = row('Synthetic amended by me');
    await mine.getByText('You made the amendment in force; another Section Incharge records the result.').waitFor({ timeout: 4000 });
    for (const name of ['Rework PASS', 'Rework FAIL']) assert.equal(await mine.getByRole('button', { name }).isDisabled(), true, name + ' disabled for the amendment\'s author');
    const other = row('Synthetic amended by another');
    assert.equal(await other.getByText(/You made the amendment/).count(), 0);
    assert.equal(await other.getByRole('button', { name: 'Rework PASS' }).isEnabled(), true);
    assert.equal(await row('Synthetic unreadable authors').getByRole('button', { name: /^Rework (PASS|FAIL)$/ }).count(), 0, 'an unreadable list of authors records nothing');
    await shot(page, 'r65_m5_amender_disabled_tablet');
    await mine.getByRole('button', { name: 'Rework PASS' }).click({ force: true }).catch(() => { });
    await page.waitForTimeout(200);
    assert.equal(st.decided.length, 0, 'a disabled button sends nothing');
    // the server's own refusal (an author the list did not name): said as a refusal, in the register's words
    await other.getByRole('button', { name: 'Rework PASS' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'You made the amendment in force for this rework booking, so another eligible Section Incharge records its result. Nothing was recorded.', 'outcome_amender');
    await page.locator('#dlg').getByRole('heading', { name: 'Rework result not recorded' }).waitFor({ timeout: 4000 });
    assert.equal(st.decided[0].body.effectiveId, otherId);
    await page.locator('#dlgOk').click();
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M6: no result is recorded against a booking with no valid operation or number of operations. */
async function m6_operation_required(browser, base) {
  const REASON = 'This booking names no valid operation or number of operations, so its result cannot be recorded. Refresh the list, or ask the HOD.';
  const eff = (n, payload) => ({ submissionId: uuid(n), version: 1, payload, authors: [8] });
  const rows = () => [
    outcomeView(1581, { ...booked, defect: 'Synthetic empty amendment' }, eff(1591, {})),
    outcomeView(1582, booked, eff(1592, { ...booked, operations: 0, defect: 'Synthetic zero operations' })),
    outcomeView(1583, booked, eff(1593, { ...booked, operations: 1.5, defect: 'Synthetic part operation' })),
    outcomeView(1584, booked, eff(1594, { ...booked, reworkOperation: ' ', defect: 'Synthetic blank operation' })),
    outcomeView(1585, { ...booked, operations: null, defect: 'Synthetic booked with no count' }, null),
    outcomeView(1586, booked, eff(1596, { ...booked, operations: 2, defect: 'Synthetic valid amendment' })),
  ];
  const { context, page, row, st } = await siPage(browser, base, rows, () => ({ json: {} }));
  try {
    const bad = [['Synthetic empty amendment', 'an empty payload'], ['Synthetic zero operations', '0 operations'], ['Synthetic part operation', '1.5 operations'],
      ['Synthetic blank operation', 'a blank operation'], ['Synthetic booked with no count', 'no count as booked']];
    // the first row's payload is {}: found by its amendment note, the only row with no title of its own
    const rowsAll = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) }).locator('li.entry');
    await until(page, async () => (await rowsAll.count()) === 6, 'six rows');
    const first = rowsAll.first();
    await first.getByText(REASON).waitFor({ timeout: 4000 });
    for (const name of ['Rework PASS', 'Rework FAIL']) assert.equal(await first.getByRole('button', { name }).isDisabled(), true, `${bad[0][1]}: ${name} disabled`);
    for (const [text, what] of bad.slice(1)) {
      const r = row(text);
      await r.getByText(REASON).waitFor({ timeout: 2000 });
      for (const name of ['Rework PASS', 'Rework FAIL']) assert.equal(await r.getByRole('button', { name }).isDisabled(), true, `${what}: ${name} disabled`);
    }
    const ok = row('Synthetic valid amendment');
    assert.equal(await ok.getByText(REASON).count(), 0);
    assert.equal(await ok.getByRole('button', { name: 'Rework PASS' }).isEnabled(), true, 'a valid operation and count enable PASS/FAIL');
    await shot(page, 'r65_m6_operation_required_tablet');
    assert.equal(st.decided.length, 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H4: the result names the amendment and its version; the server's refusals are said plainly, never as a success. */
async function h4_effective_version_bound(browser, base) {
  // synthetic numbers whose first 8 digits differ, so the sentences name each booking legibly
  const amendId = 'ab12cd34-0000-4000-8000-000000001611', nextId = 'ef56ab78-0000-4000-8000-000000001612';
  let version = 2, inForce = amendId;
  const rows = () => [
    outcomeView(1601, booked, inForce ? { submissionId: inForce, version, payload: { ...booked, reworkOperation: 'FACE', operations: 2, defect: 'Synthetic face fault (amended)' }, authors: [8] } : null),
    outcomeView(1602, { ...booked, defect: 'Synthetic plain fault' }, null),
  ];
  const answers = [];
  const { st, context, page, row, listReads } = await siPage(browser, base, rows, (c, n) => answers[n - 1] ? answers[n - 1](c) : { json: {} });
  const am = () => row(/Synthetic face fault \(amended\)|Synthetic bore fault/).first();
  const refusal = page.locator('#dlg');
  try {
    await am().getByText(`Amendment in force: ${amendId.slice(0, 8)}, version 2. The result is recorded against it.`).waitFor({ timeout: 4000 });
    // 1. PASS against the amendment at version 2: both sent; the answer names that booking
    // R66 (Astra R65 H2): answered with a reply that confirms it (R65's answer named the booking only, with no such decision)
    answers[0] = c => ({ json: confirmed(c) });
    await am().getByRole('button', { name: 'Rework PASS' }).click();
    await refusal.getByText(`Amendment in force: ${amendId.slice(0, 8)}, version 2. The result is recorded against it.`).waitFor({ timeout: 4000 });
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'Rework PASS recorded.', 'the PASS');
    assert.deepEqual([st.decided[0].id, st.decided[0].body.decision, st.decided[0].body.effectiveId, st.decided[0].body.effectiveVersion], [uuid(1601), 'ReworkPass', amendId, 2]);
    // 2. FAIL on the booking as booked: effectiveId and effectiveVersion both null
    answers[1] = c => ({ json: confirmed(c) });   // R66: a confirming reply (R65's was { effective: null } alone)
    await row('Synthetic plain fault').getByRole('button', { name: 'Rework FAIL' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'Rework FAIL recorded.', 'the FAIL');
    const b1 = st.decided[1].body;
    assert.ok(Object.prototype.hasOwnProperty.call(b1, 'effectiveId') && b1.effectiveId === null && Object.prototype.hasOwnProperty.call(b1, 'effectiveVersion') && b1.effectiveVersion === null, 'null, null as booked');
    // 3. an amendment approved again while the dialog is open: the server refuses; the refusal is shown, never a success
    await am().getByRole('button', { name: 'Rework PASS' }).waitFor({ timeout: 4000 });
    await am().getByRole('button', { name: 'Rework PASS' }).click();
    await refusal.getByText(/version 2\. The result is recorded against it\./).waitFor({ timeout: 4000 });
    version = 3;   // approved meanwhile (another tablet), while this dialog is open
    answers[2] = () => ({ status: 409, json: { code: 'outcome_booking_changed', title: 'Synthetic server sentence.', args: [amendId, '2', amendId, '3'] } });
    let before = listReads();
    const changed = `Nothing was recorded: the booking in force changed since the list was read. You were shown amendment ${amendId.slice(0, 8)} v2; now amendment ${amendId.slice(0, 8)} v3 is in force. The list is refreshed: record the result against the booking as it stands now.`;
    await toastAfter(page, () => page.locator('#dlgOk').click(), changed, 'booking changed while the dialog was open');
    assert.deepEqual([st.decided[2].body.effectiveId, st.decided[2].body.effectiveVersion], [amendId, 2], 'sent against the version shown');
    await refusal.getByRole('heading', { name: 'Rework result not recorded' }).waitFor({ timeout: 4000 });
    await refusal.getByText(changed).waitFor({ timeout: 2000 });
    await until(page, () => listReads() > before, 'the list read again');
    await am().getByText(`Amendment in force: ${amendId.slice(0, 8)}, version 3. The result is recorded against it.`).waitFor({ timeout: 4000 });
    assert.equal(await page.getByText(/Rework PASS recorded/).count(), 0, 'never said as recorded');
    await shot(page, 'r65_h4_booking_changed_refusal_tablet');
    await page.locator('#dlgOk').click();
    // 4. changed to another amendment, then to the booking as booked
    answers[3] = () => ({ status: 409, json: { code: 'outcome_booking_changed', title: 'Synthetic server sentence.', args: [amendId, '3', nextId, '1'] } });
    await am().getByRole('button', { name: 'Rework FAIL' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), new RegExp(`You were shown amendment ${amendId.slice(0, 8)} v3; now amendment ${nextId.slice(0, 8)} v1 is in force\\.`), 'to another amendment');
    await page.locator('#dlgOk').click();
    inForce = null;
    answers[4] = () => ({ status: 409, json: { code: 'outcome_booking_changed', title: 'Synthetic server sentence.', args: [amendId, '3', '', ''] } });
    await am().getByRole('button', { name: 'Rework PASS' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), new RegExp(`You were shown amendment ${amendId.slice(0, 8)} v3; now the booking as booked is in force\\.`), 'to the booking as booked');
    await page.locator('#dlgOk').click();
    await row('Synthetic bore fault').waitFor({ timeout: 4000 });
    assert.equal(await row('Synthetic bore fault').getByText(/Amendment in force/).count(), 0, 'now shown as booked');
    // 5. already recorded: what and against which booking
    answers[5] = () => ({ status: 409, json: { code: 'outcome_recorded', title: 'Synthetic server sentence.', args: ['FAIL', amendId, '3'] } });
    await row('Synthetic bore fault').getByRole('button', { name: 'Rework PASS' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), `The rework result is already recorded: FAIL, against amendment ${amendId.slice(0, 8)} v3. A different result needs a correction of the booking first.`, 'outcome_recorded');
    assert.deepEqual([st.decided[5].body.effectiveId, st.decided[5].body.effectiveVersion], [null, null]);
    await page.locator('#dlgOk').click();
    answers[6] = () => ({ status: 409, json: { code: 'outcome_recorded', title: 'Synthetic server sentence.', args: ['PASS', '', ''] } });
    await row('Synthetic plain fault').getByRole('button', { name: 'Rework PASS' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'The rework result is already recorded: PASS, against the booking as booked. A different result needs a correction of the booking first.', 'outcome_recorded as booked');
    await page.locator('#dlgOk').click();
    // 6. the version missing (an older tablet's request): the server's refusal in the register's words
    answers[7] = () => ({ status: 400, json: { code: 'outcome_effective_version', title: 'Synthetic server sentence.', args: [] } });
    before = listReads();
    await row('Synthetic plain fault').getByRole('button', { name: 'Rework FAIL' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'Refresh the list: the version of the amendment shown is missing, so the result cannot be bound to it. Nothing was recorded.', 'outcome_effective_version');
    await until(page, () => listReads() > before, 'the list read again');
    await page.locator('#dlgOk').click();
    // 7. a 200 bound to another booking than the one shown is never said as recorded
    // R66 (Astra R65 H2): it is "Result not confirmed" (R65 said "Rework PASS recorded against amendment …, not the booking shown")
    answers[8] = () => ({ json: { effective: { submissionId: nextId, version: 1, payload: booked } } });
    await row('Synthetic plain fault').getByRole('button', { name: 'Rework PASS' }).click();
    await page.locator('#dlgOk').click();
    await refusal.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    assert.equal(await page.getByText(/Rework PASS recorded/).count(), 0, 'never said as recorded');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The HOD's approval of a production amendment refused because that production was recorded again since. */
async function approval_production_clash_said(browser, base) {
  const CLASH = 'This machine\'s production for this shift (and die) was recorded again after this amendment was made. Approving it would count the production twice. Nothing was approved: return the amendment, or amend the entry recorded since.';
  const am = { submission: { submissionId: uuid(1621), createdBy: 44, kind: 'Production', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${date}T07:30:00Z`, amendsSubmissionId: uuid(1622), isReversal: false, reason: 'Synthetic count correction',
    versions: [{ versionNo: 1, payload: { machineId: 1, modelId: 1, dieId: 11, produced: 40 }, submittedBy: 44, submittedAt: `${date}T07:30:00Z` }], decisions: [] }, statusText: 'Submitted', changesFromPrevious: [] };
  const a = [summaryEntry(1623, rej('Synthetic Defect A'))];
  const st = newState({ summary: () => twoRows(a, []), list: u => u.searchParams.get('amendments') === 'true' ? [am] : [], counts: u => u.searchParams.get('amendments') === 'true' ? [{ kind: 'Production', count: 1 }] : [] });
  const { context, page } = await regPage(browser, base, st, { user: 43 });
  const decided = [];
  await page.route('**/api/register/submissions/*/decision', route => { decided.push(JSON.parse(route.request().postData() || '{}')); return route.fulfill({ status: 409, json: { code: 'approval_production_clash', title: CLASH, args: [] } }); });
  try {
    await page.getByRole('button', { name: 'Ratify & approve' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), CLASH, 'the clash');
    assert.equal(decided[0].decision, 'Approve');
    await page.getByRole('button', { name: 'Ratify & approve' }).waitFor({ timeout: 4000 });   // still waiting: nothing was approved
    await shot(page, 'r65_approval_production_clash_tablet');
    // and in Hindi
    await page.evaluate(() => { localStorage.setItem('qr.register.lang', 'hi'); });
    await page.reload();
    const ratify = page.getByRole('button', { name: 'पुष्टि करें और मंज़ूर करें' });
    await ratify.waitFor({ timeout: 4000 });
    await ratify.click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), /^यह संशोधन बनने के बाद इस मशीन का इस शिफ्ट \(और डाई\) का प्रोडक्शन फिर से दर्ज हुआ।/, 'the clash in Hindi');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h2_receipt_needs_this_groups_decision, h2_lookup_needs_this_groups_decision, h3_reconciliation_completed, m1_complete_tokens_only,
  m2_historical_basis_shown, m3_shift_calendar_outbox_retry, m3_shift_calendar_rebook_retry, m5_amender_cannot_record, m6_operation_required,
  h4_effective_version_bound, approval_production_clash_said };
module.exports = async function r65(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
// R66: the rework list and its answers, shared with r66_workflow.js
module.exports.helpers = { outcomeView, siPage, booked, confirmed, toastAfter, stored, under, itemsOf, emptySummary };
// run alone (node tools/register/e2e/r65_workflow.js) with the loopback runner of r63_workflow.js
if (require.main === module) require('./r63_workflow').standalone(module.exports, 'r65_workflow').catch(e => { console.error(e); process.exitCode = 1; });
