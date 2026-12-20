// R64 (Astra's review of R63): earlier decisions found under a group number keep the group on the tablet (lookup "reconcile" and a
// retry's group_reconcile alike, never "Nothing was decided"), a receipt that contradicts what the tablet still knows never settles a
// group (the decision and the entry numbers and versions still legible in a damaged record, the decision on each entry's own version,
// each settled state read strictly), a cut-off record naming another signer in quotes is that signer's, the empty number is never a
// group or entry number, and a rework reversed and reinstated by an amendment is shown and decided as it stands now. Loopback API
// answers only (no database); every name, number and figure is synthetic. Run alone (node tools/register/e2e/r64_workflow.js) or
// from b14_recovery.js; each check is one of:
//   h2_lookup_reconcile_keeps        H2: a damaged record's lookup answering "reconcile" (200, or a marked 409 group_reconcile) keeps
//                                    the record with the reconcile words; a "reconcile" carrying members is incomplete
//   h2_retry_group_reconcile_keeps   H2: an intact pending group answered with a marked group_reconcile stays in the slot, unchanged,
//                                    with the reconcile words (never "Nothing was decided"), also when a decision sends it again;
//                                    the receipt for exactly this group then clears it
//   h3_contradictory_receipts_kept   H3: a damaged record reading "Approve" with a Verify receipt, "not_recorded"/"open"/"reconcile"
//                                    answers carrying a decision, a replay, members, out of scope or historical, and receipts whose
//                                    membership leaves out a legible entry, changes its version or has another number of items keep
//                                    the record (incomplete, "Check the damaged group" stays); the matching receipt sets it aside
//   h3_receipt_versions_checked      H3: an intact group at version 2 is kept on a receipt whose entries were decided at version 1, on
//                                    a receipt with another decision in the entries' history, and on a receipt saying "not_recorded";
//                                    the matching receipt clears it
//   m1_quoted_owner_is_foreign       M1: a record cut off right after "uid":"44" is signer 44's: the banner of another signer's record,
//                                    and no request at all; the signer's own quoted number at the end is damaged, not foreign
//   m2_empty_guid_damaged            M2: the empty number as the group number (intact or cut off) is damaged with no number to check
//                                    and no request; as a member's number, damaged before any send
//   m4_effective_rework_shown        M4: a rework reinstated by an amendment shows the amendment's operation and quantity under the
//                                    original booking, PASS/FAIL sends effectiveId (null when the booking stands as booked); an
//                                    amendment that cannot be read records nothing; outcome_booking_changed shows the server's sentence
//                                    and reads the list again
'use strict';
const { echoed, decisionOf, readOf } = require('./echo.js');
const assert = require('node:assert/strict');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H60 } = require('./r60_workflow.js');
const { helpers: H62 } = require('./r62_workflow.js');
const { uuid, date, until, summaryEntry, rej, mc } = H;
const { membersOf, receiptFor, entryOf, signed } = H60;   // R67: receipts carry decidedBy and digest
const { regPage, newState, twoRows, rowOpen, SLOT, ARCHIVE } = H62;

const FOREIGN = 'qr-reg-group-foreign:';
const EMPTY = '00000000-0000-0000-0000-000000000000';
// R64: with R64_SHOTS=<dir>, the reconcile message and the amended rework row are also saved as screenshots (synthetic, mocked)
const shot = async (page, name) => { const dir = process.env.R64_SHOTS; if (!dir) return; await page.screenshot({ path: require('node:path').join(dir, name + '.jpg'), type: 'jpeg', quality: 80, fullPage: true }); };
const stored = page => page.evaluate(() => Object.fromEntries(Object.keys(localStorage).filter(k => k.startsWith('qr-reg-group-')).map(k => [k, localStorage.getItem(k)])));
const under = (all, prefix) => Object.entries(all).filter(([k]) => k.startsWith(prefix)).map(([, v]) => v);
const itemsOf = list => list.map(e => ({ submissionId: e.submissionId, version: 1 }));
const tagOf = (id, items) => ({ groupId: id, count: items.length });   // R65 (Astra R64 H2): the group's note on each entry's decision
const recorded = (id, items, extra = {}) => signed({ groupId: id, settled: 'recorded', decision: 'Approve', replayed: true, entries: items.map(i => entryOf(i, 'Approve', tagOf(id, items))), members: membersOf(items), outOfScope: false, historical: false, basis: null, ...extra });
// R65 (Astra R64 M1): "reconcile" is historical with the basis "decision_notes", as the server sends it
const RECONCILE_BASIS = { historical: true, basis: 'decision_notes' };
const bare = (id, settled, extra = {}) => ({ groupId: id, settled, decision: null, replayed: false, entries: [], members: null, outOfScope: false, historical: false, basis: null, ...extra });
const cut = (id, items, decision = 'Approve') => `{"groupId":"${id}","decision":"${decision}","items":[{"submissionId":"${items[0].submissionId}","ver`;
// the items list is closed (two items, each number and version legible); the text is cut off after it
const closed = (id, items) => JSON.stringify({ groupId: id, decision: 'Approve', items }).slice(0, -1) + ',"at":"2032-';
const reconcileRefusal = id => ({ status: 409, json: { code: 'group_reconcile', title: 'Synthetic: decisions of yours are already recorded under this group number.', args: ['group:' + id.toLowerCase()] } });
const RECONCILE = 'Earlier decisions were found under this group number. This check made no new decision. Reconcile them with the HOD; the group stays on this tablet.';
const INCOMPLETE = 'The server\'s answer was incomplete, so nothing was settled. The damaged record is kept on this tablet; press Check the damaged group again.';
const NOT_CONFIRMED = 'The server answered, but the answer could not be confirmed as the receipt for this group. The group is kept on this tablet; press Check the pending group.';
const AS_AMENDED = id => `As amended (amendment approved): shown as it stands now. Booked as entry ${id.slice(0, 8)}.`;
const groupTraffic = st => st.reads.filter(r => /\/decisions\/group/.test(r));
async function toastAfter(page, act, text, what) {
  await page.evaluate(() => { const t = document.getElementById('toast'); t.textContent = ''; });
  await act();
  await until(page, async () => { const s = await page.locator('#toast').innerText().catch(() => ''); return typeof text === 'string' ? s === text : text.test(s); }, what || String(text));
}

/** H2: the lookup's "reconcile" (and a marked 409 group_reconcile) keeps the damaged record and says so in the reconcile words. */
async function h2_lookup_reconcile_keeps(browser, base) {
  const a = [summaryEntry(1401, rej('Synthetic Defect A')), summaryEntry(1402, rej('Synthetic Defect A'))], items = itemsOf(a);
  const id = uuid(881401), text = cut(id, items);
  const answers = [c => ({ json: bare(c.id, 'reconcile', RECONCILE_BASIS) }), c => reconcileRefusal(c.id), c => ({ json: bare(c.id, 'reconcile', { ...RECONCILE_BASIS, members: membersOf(items) }) })];
  const st = newState({ summary: () => twoRows(a, []), lookup: (c, n) => answers[n - 1](c) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
  try {
    for (let n = 1; n <= 2; n++) {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), RECONCILE, 'reconcile ' + n);
      assert.deepEqual([st.lookups.length, st.lookups[n - 1].method], [n, 'GET']);
      assert.equal((await stored(page))[SLOT + '43'], text, 'the record stays in the slot');
      await page.locator('.gp-said').getByText(RECONCILE).waitFor({ timeout: 4000 });
      assert.equal(await page.getByText(/Nothing was decided|Decide those bookings again/).count(), 0, 'never "nothing was decided"');
      await page.getByRole('button', { name: 'Check the damaged group' }).waitFor({ timeout: 2000 });
    }
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), INCOMPLETE, '"reconcile" with members');
    assert.equal((await stored(page))[SLOT + '43'], text);
    assert.equal(st.groups.length + st.settles.length + st.singles.length, 0, 'nothing sent, closed or decided');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: an intact pending group answered with group_reconcile stays in the slot with its number and membership. */
async function h2_retry_group_reconcile_keeps(browser, base) {
  const a = [summaryEntry(1411, rej('Synthetic Defect A')), summaryEntry(1412, rej('Synthetic Defect A'))], items = itemsOf(a);
  const rec = { groupId: uuid(881411), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
  const st = newState({ summary: () => twoRows(a, []), answer: (c, n) => n <= 2 ? reconcileRefusal(c.body.groupId) : { json: receiptFor(c.body, true) } });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
  try {
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), RECONCILE, 'the retry');
    assert.equal(st.groups[0].body.groupId, rec.groupId);
    assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec, 'the group, its number and membership stay in the slot');
    await page.locator('.gp-said').getByText(RECONCILE).waitFor({ timeout: 4000 });
    assert.equal(await page.getByText(/Nothing was decided/).count(), 0, 'never "Nothing was decided"');
    await shot(page, 'r64_h2_group_reconcile_kept_tablet');
    // a decision sends the same group again first: the same answer, the same words, still kept, nothing else decided
    await rowOpen(page, 'Synthetic Defect A').click();
    await toastAfter(page, () => page.getByRole('button', { name: 'Approve all 2 bookings' }).click(), RECONCILE, 'the decision sends the group again');
    assert.deepEqual([st.groups.length, st.groups[1].body.groupId], [2, rec.groupId]);
    assert.equal(await page.locator('#dlg').isVisible(), false, 'no new group is asked for');
    assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec);
    await page.reload();
    await page.getByRole('button', { name: 'Check the pending group' }).first().waitFor({ timeout: 4000 });
    assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec, 'kept across a reload');
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), 'Confirmed: this group of 2 bookings had been recorded.', 'the receipt');
    assert.deepEqual(await stored(page), {}, 'the receipt for exactly this group clears it');
    assert.equal(st.singles.length + st.lookups.length + st.settles.length, 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H3: answers that contradict the damaged record, or themselves, keep it; the matching receipt sets it aside. */
async function h3_contradictory_receipts_kept(browser, base) {
  const a = [summaryEntry(1421, rej('Synthetic Defect A')), summaryEntry(1422, rej('Synthetic Defect A'))], items = itemsOf(a);
  const other = { submissionId: uuid(991421), version: 1 };
  // the cut-off record still reads "Approve" and the first entry number
  {
    const id = uuid(881421), text = cut(id, items);
    const answers = [
      { ...recorded(id, items), decision: 'Verify', entries: items.map(i => entryOf(i, 'Verify', tagOf(id, items))) },   // case 1: a Verify receipt
      bare(id, 'not_recorded', { decision: 'Approve', replayed: true }),                                // case 3: the reviewer's repro
      bare(id, 'not_recorded', { historical: true }),
      bare(id, 'not_recorded', { outOfScope: true }),
      bare(id, 'not_recorded', { members: membersOf(items) }),
      bare(id, 'open', { decision: 'Verify' }),
      bare(id, 'open', { replayed: true }),
      bare(id, 'open', { entries: items.map(i => entryOf(i, 'Approve', tagOf(id, items))) }),
      bare(id, 'reconcile', { ...RECONCILE_BASIS, decision: 'Approve' }),
      recorded(id, [other, items[1]]),                                                                   // the legible entry missing
    ];
    const st = newState({ summary: () => twoRows(a, []), lookup: (c, n) => ({ json: answers[n - 1] }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      for (let n = 1; n <= answers.length; n++) {
        await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), INCOMPLETE, 'answer ' + n);
        const all = await stored(page);
        assert.equal(all[SLOT + '43'], text, `answer ${n} keeps the record`);
        assert.deepEqual(under(all, ARCHIVE), [], `answer ${n} archives nothing`);
        await page.getByRole('button', { name: 'Check the damaged group' }).waitFor({ timeout: 4000 });
        assert.equal(await page.getByRole('button', { name: 'Set the damaged record aside' }).count(), 0, `answer ${n} offers no set-aside`);
        assert.equal(await page.getByText(/Decide those bookings again|had been verified as correct entries by you/).count(), 0, `answer ${n}: never "decide again", never recorded`);
      }
      assert.equal(st.groups.length + st.settles.length + st.singles.length, 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // the items list is closed: each entry number, its version and the number of items are legible
  {
    const id = uuid(881422), text = closed(id, items);
    const answers = [
      recorded(id, [items[0]]),                                                                         // one item, not two
      recorded(id, [items[0], other]),                                                                  // a legible entry left out
      recorded(id, items.map(i => ({ ...i, version: 2 }))),                                             // another version
      recorded(id, [...items, other]),                                                                  // three items, not two
      recorded(id, items),                                                                              // the matching receipt
    ];
    const st = newState({ summary: () => twoRows(a, []), lookup: (c, n) => ({ json: answers[n - 1] }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      for (let n = 1; n < answers.length; n++) {
        await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), INCOMPLETE, 'closed answer ' + n);
        assert.equal((await stored(page))[SLOT + '43'], text, `closed answer ${n} keeps the record`);
      }
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(),
        'Recorded: this group of 2 bookings had been approved and signed by you. The damaged record was set aside on this tablet.', 'the matching receipt');
      const all = await stored(page);
      assert.equal(all[SLOT + '43'], undefined);
      assert.deepEqual(under(all, ARCHIVE + '43:'), [text], 'archived exactly');
      assert.equal(st.groups.length + st.settles.length, 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** H3: an intact group is settled only by a receipt whose entries hold its decision on each member's version. */
async function h3_receipt_versions_checked(browser, base) {
  const a = [summaryEntry(1431, rej('Synthetic Defect A')), summaryEntry(1432, rej('Synthetic Defect A'))];
  const items = a.map(e => ({ submissionId: e.submissionId, version: 2 }));
  const rec = { groupId: uuid(881431), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
  const wrong = [
    b => ({ ...receiptFor(b, true), entries: b.items.map(i => entryOf({ ...i, version: 1 }, 'Approve', tagOf(b.groupId, b.items))) }),   // case 2: decided at version 1
    b => ({ ...receiptFor(b, true), entries: b.items.map(i => entryOf(i, 'Verify', tagOf(b.groupId, b.items))) }),                      // another decision on version 2
    b => { const r = receiptFor(b, true); r.entries.forEach(e => { delete e.submission.decisions; }); return r; },
    b => ({ ...receiptFor(b, true), settled: 'not_recorded' }),
  ];
  const st = newState({ summary: () => twoRows(a, []), answer: (c, n) => ({ json: n <= wrong.length ? wrong[n - 1](c.body) : receiptFor(c.body, true) }) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
  try {
    for (let n = 1; n <= wrong.length; n++) {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), NOT_CONFIRMED, 'receipt ' + n);
      assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec, `receipt ${n} keeps the group`);
      await page.getByRole('button', { name: 'Check the pending group' }).first().waitFor({ timeout: 4000 });
    }
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), 'Confirmed: this group of 2 bookings had been recorded.', 'the matching receipt');
    assert.deepEqual(await stored(page), {});
    assert.ok(st.groups.every(g => g.body.groupId === rec.groupId && g.body.items.every(i => i.version === 2)), 'the same group at version 2 each time');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M1: a record cut off right after "uid":"44" is signer 44's; no request is made from signer 43's session. */
async function m1_quoted_owner_is_foreign(browser, base) {
  const a = [summaryEntry(1441, rej('Synthetic Defect A')), summaryEntry(1442, rej('Synthetic Defect A'))], items = itemsOf(a);
  const intact = JSON.stringify({ groupId: uuid(881441), decision: 'Approve', items, at: `${date}T09:00:00Z` }).slice(0, -1);
  {
    const text = intact + ',"uid":"44"';
    const st = newState({ summary: () => twoRows(a, []), lookup: c => ({ json: bare(c.id, 'open') }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await page.getByRole('heading', { name: 'Group record of another signer' }).waitFor({ timeout: 4000 });
      assert.equal(await page.getByRole('heading', { name: 'Damaged group record' }).count(), 0, 'not read as damaged');
      assert.equal(await page.getByRole('button', { name: /^Check the (damaged|pending) group$/ }).count(), 0, 'nothing to check with the server');
      await rowOpen(page, 'Synthetic Defect A').click();
      await toastAfter(page, () => page.getByRole('button', { name: 'Approve all 2 bookings' }).click(), /^A group decision saved in your place on this tablet belongs to another signer\./);
      await page.reload();
      await page.getByRole('heading', { name: 'Group record of another signer' }).waitFor({ timeout: 4000 });
      assert.deepEqual(groupTraffic(st), [], 'zero group requests (no lookup, no settle, no send)');
      assert.equal(st.singles.length, 0);
      assert.equal((await stored(page))[SLOT + '43'], text, 'kept as it is');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    // the signer's own number, quoted, at the very end: damaged (cut off), not another signer's
    const text = intact + ',"uid":"43"';
    const st = newState({ summary: () => twoRows(a, []) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await page.getByRole('heading', { name: 'Damaged group record' }).waitFor({ timeout: 4000 });
      assert.equal(await page.getByRole('heading', { name: 'Group record of another signer' }).count(), 0);
      assert.deepEqual(groupTraffic(st), []);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M2: the empty number is never a group or entry number: damaged, and never sent or looked up. */
async function m2_empty_guid_damaged(browser, base) {
  const a = [summaryEntry(1451, rej('Synthetic Defect A')), summaryEntry(1452, rej('Synthetic Defect A'))], items = itemsOf(a);
  const good = { groupId: uuid(881451), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
  for (const [what, text] of [['the empty group number', JSON.stringify({ ...good, groupId: EMPTY })], ['the empty group number, cut off', cut(EMPTY, items)]]) {
    const st = newState({ summary: () => twoRows(a, []), answer: () => ({ status: 400, json: { code: 'validation', title: 'Synthetic refusal of the empty number.' } }),
      lookup: c => ({ json: bare(c.id, 'open') }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await page.getByRole('heading', { name: 'Damaged group record' }).waitFor({ timeout: 4000 });
      await page.getByText(/its group number cannot be read/).waitFor({ timeout: 2000 });
      assert.equal(await page.getByRole('button', { name: /^Check the (damaged|pending) group$/ }).count(), 0, what + ': no lookup with the empty number');
      await rowOpen(page, 'Synthetic Defect A').click();
      await toastAfter(page, () => page.getByRole('button', { name: 'Approve all 2 bookings' }).click(), /^A group decision kept on this tablet is damaged\. Check it first/);
      assert.deepEqual(groupTraffic(st), [], what + ': zero requests');
      // set aside after the HOD's check: its text is archived exactly, still with no request
      await page.getByRole('button', { name: 'Set the damaged record aside' }).click();
      await toastAfter(page, () => page.locator('#dlgOk').click(), 'The damaged record was set aside on this tablet. Nothing was sent.');
      const all = await stored(page);
      assert.equal(all[SLOT + '43'], undefined);
      assert.deepEqual(under(all, ARCHIVE + '43:'), [text], what + ': the text is preserved');
      assert.deepEqual(groupTraffic(st), [], what + ': still zero requests');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    const text = JSON.stringify({ ...good, items: [{ submissionId: EMPTY, version: 1 }, items[1]] });
    const st = newState({ summary: () => twoRows(a, []) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await page.getByRole('heading', { name: 'Damaged group record' }).waitFor({ timeout: 4000 });
      assert.equal(await page.getByRole('button', { name: 'Check the pending group' }).count(), 0, 'an empty member number: not a pending group');
      await rowOpen(page, 'Synthetic Defect A').click();
      await toastAfter(page, () => page.getByRole('button', { name: 'Approve all 2 bookings' }).click(), /^A group decision kept on this tablet is damaged\./);
      assert.equal(st.groups.length, 0, 'never sent');
      assert.equal((await stored(page))[SLOT + '43'], text);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M4: the PASS/FAIL list shows a reinstated rework as amended and sends the amendment it was recorded against. */
async function m4_effective_rework_shown(browser, base) {
  const booked = { modelId: 1, bookingPoint: '3A', reworkStage: 'G3A', reworkOperation: 'BORE', operations: 1, defect: 'Synthetic bore fault' };
  const view = (n, payload, effective) => ({ submission: { submissionId: uuid(n), createdBy: 7, kind: 'Rework', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Approved', currentVersion: 1,
    createdAt: `${date}T07:${String(n % 60).padStart(2, '0')}:00Z`, amendsSubmissionId: null, isReversal: false,
    versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${date}T07:00:00Z` }],
    decisions: [{ decision: 'Verify', decidedBy: 44, decidedAt: `${date}T08:00:00Z`, versionNo: 1 }, { decision: 'Approve', decidedBy: 43, decidedAt: `${date}T09:00:00Z`, versionNo: 1 }] },
    statusText: 'Approved', changesFromPrevious: [], awaiting: 'outcome', effective });
  const amendId = uuid(1471);
  const amended = view(1461, booked, { submissionId: amendId, version: 1, payload: { ...booked, reworkOperation: 'FACE', operations: 2, defect: 'Synthetic face fault (amended)' } });
  const plain = view(1462, { ...booked, defect: 'Synthetic plain fault' }, null);
  const broken = view(1463, { ...booked, defect: 'Synthetic unreadable amendment' }, { submissionId: 'not-a-number', payload: null });
  let refuse = false;
  const st = newState({ users: { 42: { role: 'QualityManager', name: 'Demo SI' } }, summary: () => ({ status: 'Submitted', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], watermark: '3000', arrivedBehind: 0 }),
    list: u => u.searchParams.get('awaitingOutcome') === 'true' ? [amended, plain, broken] : [] });
  const { context, page } = await regPage(browser, base, st, { user: 42 });
  const decided = [];
  // R66 (Astra R65 H2): a result is said as recorded only when the reply confirms it, so the mock answers as the server does: the
  // booking with the result on the version sent, by the signer (42), bound to the booking shown, and `effective` as shown
  const confirming = c => {
    const v = [amended, plain].find(x => x.submission.submissionId === c.id), b = c.body;
    return { ...v, submission: { ...v.submission, decisions: [...v.submission.decisions, { versionNo: b.version, decision: b.decision, decidedBy: 42, decidedAt: `${date}T10:00:00Z`, note: null,
      effectiveId: b.effectiveId || c.id, effectiveVersion: b.effectiveId ? b.effectiveVersion : b.version }] }, effective: b.effectiveId ? v.effective : null,
      outcome: { versionNo: b.version, decision: b.decision, decidedBy: 42, decidedAt: `${date}T10:00:00Z`, binding: b.effectiveId ? 'amendment' : 'booking', boundId: b.effectiveId || c.id, boundVersion: b.effectiveId ? b.effectiveVersion : b.version },
      // R67 (Astra R66 H2): and every result recorded on the booking (`outcomes`), which must agree
      outcomes: [{ versionNo: b.version, decision: b.decision, decidedBy: 42, decidedAt: `${date}T10:00:00Z`, binding: b.effectiveId ? 'amendment' : 'booking', boundId: b.effectiveId || c.id, boundVersion: b.effectiveId ? b.effectiveVersion : b.version, reason: null }] };
  };
  await page.route('**/api/register/submissions/*/decision', route => {
    const c = { id: route.request().url().split('/').slice(-2)[0], body: JSON.parse(route.request().postData() || '{}') };
    decided.push(c);
    return refuse ? route.fulfill({ status: 409, json: { code: 'outcome_booking_changed', title: 'Synthetic: the booking in force changed since this list was read. Check the list again.', request: decisionOf(c) } }) : route.fulfill({ json: confirming(c) });
  });
  const listReads = () => st.reads.filter(r => /awaitingOutcome=true/.test(r)).length;
  try {
    const sec = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) });
    await sec.waitFor({ timeout: 4000 });
    const row = hasText => sec.locator('li.entry', { hasText });
    const am = row('Synthetic face fault (amended)');
    await am.waitFor({ timeout: 4000 });
    const amText = await am.innerText();
    assert.match(amText, /FACE × 2 operations/i, 'the amended operation and quantity: ' + amText);
    assert.doesNotMatch(amText, /BORE|× 1 operation\b|Synthetic bore fault/i, 'not the original booking');
    assert.match(amText, new RegExp(`${mc.code} · `), 'the original booking\'s station');
    await am.getByText(AS_AMENDED(uuid(1461))).waitFor({ timeout: 2000 });
    assert.equal(await row('Synthetic plain fault').getByText(/As amended/).count(), 0, 'a booking as booked has no note');
    const br = row('Synthetic unreadable amendment');
    await br.getByText('This booking was changed by an amendment that cannot be read here, so its result cannot be recorded from this list. Refresh the list, or ask the HOD.').waitFor({ timeout: 2000 });
    assert.equal(await br.getByRole('button', { name: /^Rework (PASS|FAIL)$/ }).count(), 0, 'nothing recorded against an unreadable amendment');
    await shot(page, 'r64_m4_rework_as_amended_tablet');
    // PASS on the amended booking: sent against the amendment in force
    await am.getByRole('button', { name: 'Rework PASS' }).click();
    await page.locator('#dlg').getByText(AS_AMENDED(uuid(1461))).waitFor({ timeout: 4000 });
    await page.locator('#dlg').getByText(/FACE × 2 operations/).waitFor({ timeout: 2000 });
    await page.locator('#dlgOk').click();
    await until(page, () => decided.length === 1, 'the PASS');
    assert.deepEqual([decided[0].id, decided[0].body.decision, decided[0].body.version, decided[0].body.effectiveId], [uuid(1461), 'ReworkPass', 1, amendId]);
    // FAIL on the booking as booked: effectiveId null
    await sec.waitFor({ timeout: 4000 });
    await row('Synthetic plain fault').getByRole('button', { name: 'Rework FAIL' }).click();
    await page.locator('#dlgOk').click();
    await until(page, () => decided.length === 2, 'the FAIL');
    assert.equal(decided[1].body.decision, 'ReworkFail');
    assert.ok(Object.prototype.hasOwnProperty.call(decided[1].body, 'effectiveId') && decided[1].body.effectiveId === null, 'effectiveId null for a booking as booked');
    // the amendment in force changed meanwhile: the server's sentence, and the list is read again
    refuse = true;
    await am.getByRole('button', { name: 'Rework PASS' }).waitFor({ timeout: 4000 });
    const before = listReads();
    await am.getByRole('button', { name: 'Rework PASS' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'Synthetic: the booking in force changed since this list was read. Check the list again.', 'the refusal');
    await until(page, () => listReads() > before, 'the list read again');
    assert.equal(decided[2].body.effectiveId, amendId);
    await row('Synthetic face fault (amended)').waitFor({ timeout: 4000 });
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h2_lookup_reconcile_keeps, h2_retry_group_reconcile_keeps, h3_contradictory_receipts_kept, h3_receipt_versions_checked,
  m1_quoted_owner_is_foreign, m2_empty_guid_damaged, m4_effective_rework_shown };
module.exports = async function r64(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
// run alone (node tools/register/e2e/r64_workflow.js) with the loopback runner of r63_workflow.js
if (require.main === module) require('./r63_workflow').standalone(module.exports, 'r64_workflow').catch(e => { console.error(e); process.exitCode = 1; });
