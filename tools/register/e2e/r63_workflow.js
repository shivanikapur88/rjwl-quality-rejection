// R63 (Astra's review of R62): a group is settled only by a complete answer (its frozen membership, and its entries unless out of
// scope), a record that names another signer is never checked with the server, a damaged record is checked with the read-only
// lookup (GET decisions/group/{id}), never the closing settle, a record with a bad number, version or decision is damaged before any
// send, the dashboard's entries card keeps the list asked for last, the maker's returned list keeps the HODs' bookings apart, and the
// HOD's return of a month-end correction needs its note. Loopback API answers only (no database); every name, model, number and
// figure is synthetic. Run alone (node tools/register/e2e/r63_workflow.js: a loopback server for the static pages and Chromium) or
// from b14_recovery.js; each check is one of:
//   h2_incomplete_receipt_keeps_damaged  H2: a lookup answering "recorded" without a membership, without entries, with entries of
//                                 other bookings, an unsorted membership, a version 0, an entry missing, or "open" with members keeps
//                                 the damaged record, says the answer was incomplete, and "Check the damaged group" stays
//   h2_entries_mismatch_keeps_pending  H2: a group-send receipt whose entries are not exactly the frozen members (others, none, one
//                                 missing, one twice, no entries) or whose membership differs keeps the group pending; the receipt
//                                 for exactly this group then clears it
//   h2_valid_receipt_clears       H2: a complete recorded answer (and an out-of-scope one) sets the damaged record aside, archived
//   h3_owner_mismatch_no_settle   H3: B's record in A's slot (intact, or cut off with B's number readable) is never sent, settled or
//                                 looked up; it is set aside only once its exact text is copied and read back
//   h3_damaged_uses_readonly_lookup  H3: a damaged record is checked with GET (never POST settle); "open" keeps the slot and offers
//                                 to set it aside
//   historical_recorded_clears    groups recorded before group records existed ("historical") settle like recorded ones
//   reconcile_keeps_copy          "reconcile": nothing is decided again; the record is set aside only once its copy is kept
//   m1_bad_guid_goes_damaged      M1: valid JSON with a cut-off group number, a member that is not an entry number, a version 0 or
//                                 "1", or an unknown decision is damaged: no group is sent
//   m2_dashboard_usage_retry_race M2: the rejections asked again without an unavailable shop, answered after the setting-usage list
//                                 was opened, do not replace that list (heading and rows checked after both answers)
//   l1_returned_to_hods_heading   L1: a booking returned to the HODs after month-end is not counted under "Returned to me"
//   l2_hod_return_needs_note      L2: the HODs' return dialog needs a note for every reason; the verifier's only for Other
'use strict';
const assert = require('node:assert/strict');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H60 } = require('./r60_workflow.js');
const { helpers: H62 } = require('./r62_workflow.js');
const { uuid, date, until, summaryEntry, group, rej, mc, ctxOpts, makerPage, returnedView } = H;
const { membersOf, receiptFor, entryOf, signed } = H60;   // R67: receipts carry decidedBy and digest
const { regPage, newState, approveRow, twoRows, hodFixed, hodQueue, hodSection, rowOpen, SLOT, ARCHIVE } = H62;

const FOREIGN = 'qr-reg-group-foreign:';
// R63: with R63_SHOTS=<dir>, the three new tablet states are also saved as screenshots (synthetic, mocked server); off by default
const shot = async (page, name) => { const dir = process.env.R63_SHOTS; if (!dir) return; await page.screenshot({ path: require('node:path').join(dir, name + '.jpg'), type: 'jpeg', quality: 80, fullPage: true }); };
const stored = page => page.evaluate(() => Object.fromEntries(Object.keys(localStorage).filter(k => k.startsWith('qr-reg-group-')).map(k => [k, localStorage.getItem(k)])));
const under = (all, prefix) => Object.entries(all).filter(([k]) => k.startsWith(prefix)).map(([, v]) => v);
const itemsOf = list => list.map(e => ({ submissionId: e.submissionId, version: 1 }));
const tagOf = (id, items) => ({ groupId: id, count: items.length });   // R65 (Astra R64 H2): the group's note on each entry's decision
const recorded = (id, items, extra = {}) => signed({ groupId: id, settled: 'recorded', decision: 'Approve', replayed: true, entries: items.map(i => entryOf(i, 'Approve', tagOf(id, items))), members: membersOf(items), outOfScope: false, ...extra });
const cut = (id, items, decision = 'Approve') => `{"groupId":"${id}","decision":"${decision}","items":[{"submissionId":"${items[0].submissionId}","ver`;
const INCOMPLETE = 'The server\'s answer was incomplete, so nothing was settled. The damaged record is kept on this tablet; press Check the damaged group again.';
const NOT_CONFIRMED = 'The server answered, but the answer could not be confirmed as the receipt for this group. The group is kept on this tablet; press Check the pending group.';
const OPEN = 'Nothing is recorded under this group number so far. A request still on its way may yet be recorded. Check again later, or show this to the HOD.';
// R64 (Astra R63 H2): the same words for the lookup's "reconcile" and a retry's group_reconcile
const RECONCILE = 'Earlier decisions were found under this group number. This check made no new decision. Reconcile them with the HOD; the group stays on this tablet.';
/** Clears the toast, runs `act`, and waits until the toast says `text` (a string: exactly; a RegExp: matching). */
async function toastAfter(page, act, text, what) {
  await page.evaluate(() => { const t = document.getElementById('toast'); t.textContent = ''; });
  await act();
  await until(page, async () => { const s = await page.locator('#toast').innerText().catch(() => ''); return typeof text === 'string' ? s === text : text.test(s); }, what || String(text));
}
/** Makes every localStorage write under `prefix` fail (a full or blocked store), or restores writes. */
const failWrites = (page, prefix) => page.evaluate(p => {
  if (!window.__setItem) window.__setItem = Storage.prototype.setItem;
  Storage.prototype.setItem = p ? function (k, v) { if (String(k).startsWith(p)) throw new DOMException('Synthetic: storage full', 'QuotaExceededError'); return window.__setItem.call(this, k, v); } : window.__setItem;
}, prefix);
const noGroupTraffic = st => st.reads.filter(r => /\/decisions\/group/.test(r));

/** H2: a damaged record is kept on any incomplete or contradictory lookup answer. */
async function h2_incomplete_receipt_keeps_damaged(browser, base) {
  const a = [summaryEntry(1301, rej('Synthetic Defect A')), summaryEntry(1302, rej('Synthetic Defect A'))], items = itemsOf(a);
  const id = uuid(881301), text = cut(id, items);
  const other = [{ submissionId: uuid(991301), version: 1 }, { submissionId: uuid(991302), version: 1 }];
  const answers = [
    { groupId: id, settled: 'recorded', decision: 'Approve', replayed: true },                                   // the reviewer's repro
    (() => { const r = recorded(id, items); delete r.entries; return r; })(),
    { ...recorded(id, items), entries: other.map(i => entryOf(i, 'Approve', tagOf(id, items))) },
    { ...recorded(id, items), members: [...membersOf(items).split(',')].reverse().join(',') },
    { ...recorded(id, items), members: membersOf(items.map(i => ({ ...i, version: 0 }))) },
    { ...recorded(id, items), entries: [entryOf(items[0], 'Approve', tagOf(id, items))] },
    { ...recorded(id, items), decision: 'Return' },
    { groupId: id, settled: 'open', decision: null, replayed: false, entries: [], members: membersOf(items), outOfScope: false },
  ];
  const st = newState({ summary: () => twoRows(a, []), lookup: (c, n) => ({ json: answers[n - 1] || {} }) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
  try {
    await page.getByRole('heading', { name: 'Damaged group record' }).waitFor({ timeout: 4000 });
    for (let n = 1; n <= answers.length; n++) {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), INCOMPLETE, 'answer ' + n + ' said incomplete');
      assert.equal(st.lookups.length, n);
      const all = await stored(page);
      assert.equal(all[SLOT + '43'], text, `answer ${n} keeps the damaged record`);
      assert.deepEqual(under(all, ARCHIVE), [], `answer ${n} archives nothing`);
      await page.getByRole('button', { name: 'Check the damaged group' }).waitFor({ timeout: 4000 });
      assert.equal(await page.locator('.gp-said').innerText(), INCOMPLETE, 'the note says the answer was incomplete');
      assert.equal(await page.getByRole('button', { name: 'Set the damaged record aside' }).count(), 0, 'an incomplete answer offers no set-aside');
    }
    assert.equal(await page.getByText(/had been approved and signed by you/).count(), 0, 'never reported as recorded');
    assert.equal(st.settles.length + st.groups.length + st.singles.length, 0, 'nothing closed, sent or decided');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: an intact pending group is kept on a receipt whose entries are not exactly its frozen members. */
async function h2_entries_mismatch_keeps_pending(browser, base) {
  const a = [summaryEntry(1311, rej('Synthetic Defect A')), summaryEntry(1312, rej('Synthetic Defect A'))], items = itemsOf(a);
  const rec = { groupId: uuid(881311), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
  const other = { submissionId: uuid(991311), version: 1 };
  const wrong = [
    b => ({ groupId: b.groupId, settled: 'recorded', decision: 'Approve', replayed: true }),
    b => ({ ...receiptFor(b, true), entries: [other, other].map((i, k) => entryOf(k ? { ...i, submissionId: uuid(991312) } : i, 'Approve', tagOf(b.groupId, b.items))) }),
    b => ({ ...receiptFor(b, true), entries: [] }),
    b => ({ ...receiptFor(b, true), entries: [entryOf(b.items[0], 'Approve', tagOf(b.groupId, b.items))] }),
    b => ({ ...receiptFor(b, true), entries: [entryOf(b.items[0], 'Approve', tagOf(b.groupId, b.items)), entryOf(b.items[0], 'Approve', tagOf(b.groupId, b.items))] }),
    b => { const r = receiptFor(b, true); delete r.entries; return r; },
    b => ({ ...receiptFor(b, true), members: membersOf(b.items.map(i => ({ ...i, version: 2 }))) }),
  ];
  const st = newState({ summary: () => twoRows(a, []), answer: (c, n) => ({ json: n <= wrong.length ? wrong[n - 1](c.body) : receiptFor(c.body, true) }) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: JSON.stringify(rec) } });
  try {
    for (let n = 1; n <= wrong.length; n++) {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), NOT_CONFIRMED, 'answer ' + n);
      assert.equal(st.groups.length, n);
      assert.equal(st.groups[n - 1].body.groupId, rec.groupId, 'the same group is sent again');
      assert.deepEqual(JSON.parse((await stored(page))[SLOT + '43']), rec, `answer ${n} keeps the group pending, unchanged`);
    }
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the pending group' }).first().click(), 'Confirmed: this group of 2 bookings had been recorded.', 'the receipt');
    assert.deepEqual(await stored(page), {}, 'the receipt for exactly this group clears it');
    assert.equal(st.settles.length + st.lookups.length, 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: a complete recorded answer (in scope with its entries, or out of scope) sets the damaged record aside. */
async function h2_valid_receipt_clears(browser, base) {
  const a = [summaryEntry(1321, rej('Synthetic Defect A')), summaryEntry(1322, rej('Synthetic Defect A'))], items = itemsOf(a);
  for (const [n, answer, said, decision] of [
    [881321, id => recorded(id, items), 'Recorded: this group of 2 bookings had been approved and signed by you. The damaged record was set aside on this tablet.'],
    [881322, id => recorded(id, items, { entries: [], outOfScope: true }), 'This group was recorded. You can no longer see its entries. The damaged record was set aside on this tablet.'],
    // R64 (Astra R63 H3): a Verify receipt settles a damaged record only when its text says Verify, or no longer says a decision
    // (a Verify receipt for a record that still reads "Approve" is kept: see r64_workflow h3_contradictory_receipts_kept)
    [881323, id => signed({ ...recorded(id, items), decision: 'Verify', entries: items.map(i => entryOf(i, 'Verify', tagOf(id, items))) }), 'Recorded: this group of 2 bookings had been verified as correct entries by you. The damaged record was set aside on this tablet.', 'Verify'],
    [881324, id => signed({ ...recorded(id, items), decision: 'Verify', entries: items.map(i => entryOf(i, 'Verify', tagOf(id, items))) }), 'Recorded: this group of 2 bookings had been verified as correct entries by you. The damaged record was set aside on this tablet.', null],
  ]) {
    const id = uuid(n), text = decision === null ? `{"groupId":"${id}","deci` : cut(id, items, decision);
    const st = newState({ summary: () => twoRows(a, []), lookup: c => ({ json: answer(c.id) }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), said);
      const all = await stored(page);
      assert.equal(all[SLOT + '43'], undefined, 'the slot is free');
      assert.deepEqual(under(all, ARCHIVE + '43:'), [text], 'the damaged text is archived as it was');
      assert.deepEqual([st.lookups.length, st.lookups[0].method, st.settles.length], [1, 'GET', 0]);
      await page.getByRole('heading', { name: 'Damaged group record' }).waitFor({ state: 'detached', timeout: 4000 });
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** H3: B's record in A's slot is never sent, settled or looked up, and is set aside only once its copy is kept. */
async function h3_owner_mismatch_no_settle(browser, base) {
  const a = [summaryEntry(1331, rej('Synthetic Defect A')), summaryEntry(1332, rej('Synthetic Defect A'))], items = itemsOf(a);
  const recB = { groupId: uuid(881331), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 44 };
  const intact = JSON.stringify(recB);
  const cutB = intact.replace(/"at":/, '"uid":44,"at":').slice(0, -12);   // cut off, B's number still readable
  for (const text of [intact, cutB]) {
    const st = newState({ summary: () => twoRows(a, []), logins: { 'hod.a': 43, 'hod.b': 44 }, settle: c => ({ json: { groupId: c.id, settled: 'not_recorded', entries: [], members: null } }),
      lookup: c => ({ json: { groupId: c.id, settled: 'open', entries: [], members: null } }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await page.getByRole('heading', { name: 'Group record of another signer' }).waitFor({ timeout: 4000 });
      if (text === intact) await shot(page, 'r63_h3_group_record_of_another_signer_tablet');
      await page.getByText('A group decision saved in your place on this tablet belongs to another signer, so it is not checked or sent under your sign-in. The original signer must check it on their own sign-in, or the HOD reconciles it. No other decision can be made here until it is set aside.').waitFor({ timeout: 2000 });
      assert.equal(await page.getByRole('button', { name: /^Check the (damaged|pending) group$/ }).count(), 0, 'nothing to check with the server');
      await rowOpen(page, 'Synthetic Defect A').click();
      await toastAfter(page, () => page.getByRole('button', { name: 'Approve all 2 bookings' }).click(), /^A group decision saved in your place on this tablet belongs to another signer\. Set it aside first/);
      assert.equal(await page.locator('#dlg').isVisible(), false, 'no question is asked');
      // the copy cannot be written: nothing is set aside
      await failWrites(page, FOREIGN);
      await page.getByRole('button', { name: 'Keep a copy and set it aside' }).click();
      await page.locator('#dlg').getByText(/set aside only once that copy is kept/).waitFor({ timeout: 4000 });
      await toastAfter(page, () => page.locator('#dlgOk').click(), /^The other signer's record could not be copied, so it is kept where it is\./);
      let all = await stored(page);
      assert.equal(all[SLOT + '43'], text, 'kept where it is');
      assert.deepEqual(under(all, FOREIGN), [], 'no copy, no set-aside');
      await failWrites(page, null);
      await page.getByRole('button', { name: 'Keep a copy and set it aside' }).click();
      await toastAfter(page, () => page.locator('#dlgOk').click(), 'The other signer\'s record was set aside on this tablet; its copy is kept. Nothing was sent.');
      all = await stored(page);
      assert.equal(all[SLOT + '43'], undefined, 'the slot is free');
      const copies = Object.entries(all).filter(([k]) => k.startsWith(FOREIGN + '43:'));
      assert.equal(copies.length, 1);
      assert.equal(await page.evaluate(k => localStorage.getItem(k), copies[0][0]), text, 'the exact text is kept and reads back');
      assert.deepEqual(noGroupTraffic(st), [], 'no settle, no lookup and no group send for another signer\'s record');
      // A decides on: a new group of A's own
      await page.getByRole('button', { name: 'Approve all 2 bookings' }).click();
      await page.locator('#dlgOk').click();
      await until(page, () => st.groups.length === 1, "A's own group");
      assert.notEqual(st.groups[0].body.groupId, recB.groupId);
      assert.equal(st.groups[0].auth, 'Bearer synthetic-43');
      assert.equal(st.settles.length + st.lookups.length, 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** H3: a damaged record is checked with the read-only lookup; "open" keeps it and lets the person set it aside. */
async function h3_damaged_uses_readonly_lookup(browser, base) {
  const a = [summaryEntry(1341, rej('Synthetic Defect A')), summaryEntry(1342, rej('Synthetic Defect A'))], items = itemsOf(a);
  const id = uuid(881341), text = cut(id, items);
  const st = newState({ summary: () => twoRows(a, []), lookup: c => ({ json: { groupId: c.id, settled: 'open', decision: null, replayed: false, entries: [], members: null, outOfScope: false } }) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
  try {
    await page.getByRole('heading', { name: 'Damaged group record' }).waitFor({ timeout: 4000 });
    assert.equal(await page.getByRole('button', { name: 'Set the damaged record aside' }).count(), 0, 'before the check: no set-aside');
    for (let n = 1; n <= 2; n++) {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), OPEN);
      assert.equal(st.lookups.length, n);
      assert.deepEqual([st.lookups[n - 1].method, st.lookups[n - 1].id, st.lookups[n - 1].auth], ['GET', id, 'Bearer synthetic-43'], 'a read-only GET for the number read');
      assert.equal(st.settles.length, 0, 'never the closing settle');
      assert.equal((await stored(page))[SLOT + '43'], text, '"open" keeps the slot');
      assert.equal(await page.locator('.gp-said').innerText(), OPEN);
    }
    await shot(page, 'r63_h3_damaged_record_lookup_open_tablet');
    assert.ok(st.reads.every(r => !/\/settle$/.test(r)), 'no settle request at all');
    await page.getByRole('button', { name: 'Set the damaged record aside' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'The damaged record was set aside on this tablet. Nothing was sent.');
    const all = await stored(page);
    assert.equal(all[SLOT + '43'], undefined);
    assert.deepEqual(under(all, ARCHIVE + '43:'), [text], 'archived exactly');
    assert.equal(st.groups.length + st.settles.length, 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** A group recorded before group records existed ("historical") is settled like a recorded one.
 *  R66 (Astra R65 H3): a historical answer names its basis ("decision_notes", as the server sends it): one without it is not
 *  confirmed, so these answers carry it. */
async function historical_recorded_clears(browser, base) {
  const a = [summaryEntry(1351, rej('Synthetic Defect A')), summaryEntry(1352, rej('Synthetic Defect A'))], items = itemsOf(a);
  for (const [n, answer, said] of [
    [881351, id => recorded(id, items, { historical: true, basis: 'decision_notes' }), 'Recorded before group records were kept — found from the decision notes: a group of 2 bookings approved and signed by you. The HOD confirms it against the review list. The damaged record was set aside on this tablet.'],
    [881352, id => recorded(id, items, { historical: true, basis: 'decision_notes', outOfScope: true, entries: [] }), 'Recorded before group records were kept — found from the decision notes; the HOD confirms it against the review list. You can no longer see its entries. The damaged record was set aside on this tablet.'],
  ]) {
    const id = uuid(n), text = cut(id, items);
    const st = newState({ summary: () => twoRows(a, []), lookup: c => ({ json: answer(c.id) }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), said);
      const all = await stored(page);
      assert.equal(all[SLOT + '43'], undefined);
      assert.deepEqual(under(all, ARCHIVE + '43:'), [text]);
      assert.equal(st.settles.length + st.groups.length, 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** "reconcile": nothing is decided again; the record is set aside only once its copy is kept. */
async function reconcile_keeps_copy(browser, base) {
  const a = [summaryEntry(1361, rej('Synthetic Defect A')), summaryEntry(1362, rej('Synthetic Defect A'))], items = itemsOf(a);
  const id = uuid(881361), text = cut(id, items);
  const st = newState({ summary: () => twoRows(a, []), lookup: c => ({ json: { groupId: c.id, settled: 'reconcile', decision: null, replayed: false, entries: [], members: null, outOfScope: false, historical: true, basis: 'decision_notes' } }) });
  const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
  try {
    await toastAfter(page, () => page.getByRole('button', { name: 'Check the damaged group' }).click(), RECONCILE);
    assert.equal((await stored(page))[SLOT + '43'], text, 'kept');
    assert.equal(await page.locator('.gp-said').innerText(), RECONCILE);
    await failWrites(page, ARCHIVE);
    await page.getByRole('button', { name: 'Set the damaged record aside' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), /^The damaged record could not be set aside, so it is kept on this tablet\./);
    let all = await stored(page);
    assert.equal(all[SLOT + '43'], text, 'no copy, no set-aside');
    assert.deepEqual(under(all, ARCHIVE), []);
    await page.getByText(RECONCILE).first().waitFor({ timeout: 4000 });   // still said after the redraw
    await failWrites(page, null);
    await page.getByRole('button', { name: 'Set the damaged record aside' }).click();
    await toastAfter(page, () => page.locator('#dlgOk').click(), 'The damaged record was set aside on this tablet. Nothing was sent.');
    all = await stored(page);
    assert.equal(all[SLOT + '43'], undefined);
    assert.deepEqual(under(all, ARCHIVE + '43:'), [text], 'the copy is kept exactly');
    assert.equal(st.settles.length + st.groups.length + st.singles.length, 0, 'nothing closed or decided again');
    assert.equal(st.lookups[0].method, 'GET');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M1: valid JSON with a bad number, version or decision is damaged before any send. */
async function m1_bad_guid_goes_damaged(browser, base) {
  const a = [summaryEntry(1371, rej('Synthetic Defect A')), summaryEntry(1372, rej('Synthetic Defect A'))], items = itemsOf(a);
  const good = { groupId: uuid(881371), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 43 };
  const cases = [
    ['a cut-off group number', { ...good, groupId: good.groupId.slice(0, 30) }, false],
    ['a member that is not an entry number', { ...good, items: [{ submissionId: items[0].submissionId.slice(0, 20), version: 1 }, items[1]] }, true],
    ['version 0', { ...good, items: [{ ...items[0], version: 0 }, items[1]] }, true],
    ['version "1"', { ...good, items: [{ ...items[0], version: '1' }, items[1]] }, true],
    ['an unknown decision', { ...good, decision: 'Return' }, true],
  ];
  for (const [what, rec, readable] of cases) {
    const text = JSON.stringify(rec);
    const st = newState({ summary: () => twoRows(a, []), answer: () => ({ status: 400, json: { code: 'validation', title: 'Synthetic validation refusal without a group number.' } }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: text } });
    try {
      await page.getByRole('heading', { name: 'Damaged group record' }).waitFor({ timeout: 4000 });
      assert.equal(await page.getByRole('button', { name: 'Check the pending group' }).count(), 0, what + ': not shown as a pending group');
      assert.equal(await page.getByRole('button', { name: 'Check the damaged group' }).count(), readable ? 1 : 0, what + ': checked by its number only when it can be read');
      if (!readable) await page.getByText(/its group number cannot be read/).waitFor({ timeout: 2000 });
      await rowOpen(page, 'Synthetic Defect A').click();
      await toastAfter(page, () => page.getByRole('button', { name: 'Approve all 2 bookings' }).click(), /^A group decision kept on this tablet is damaged\. Check it first/);
      await page.reload();
      // Reload includes session restoration and the first review read.
      await page.getByRole('heading', { name: 'Damaged group record' }).waitFor({ timeout: 15000 });
      assert.equal(st.groups.length, 0, what + ': no group is sent');
      assert.equal((await stored(page))[SLOT + '43'], text, what + ': the record is not overwritten');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M2: the rejections asked again without the unavailable shop arrive after the setting-usage list was opened. */
async function m2_dashboard_usage_retry_race(browser, base) {
  const errors = [];
  const context = await browser.newContext(ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => errors.push(String(e)));
  await page.addInitScript(() => sessionStorage.setItem('qr.dashboard.session', JSON.stringify({ token: 'synthetic-dash', userId: 5, displayName: 'Synthetic Supervisor', role: 'Supervisor', gen: '0', signedAt: Date.now() })));
  const day = '2032-03-02';
  const entry = (id, shop, name, qty) => ({ entryId: id, serverCreatedAtUtc: `${day}T08:00:00Z`, productionDate: day, shiftCode: 'S1', shopCode: shop, machineCode: 'SYN-M1', phenomenonName: name, quantity: qty, inspectorEmployeeCode: 'SYN001', remarks: null, correctsEntryId: null });
  const list = (items, unavailableShops = []) => ({ items, hasMore: false, unavailableShops });
  const total = { quantity: 5, entries: 2, previousQuantity: 0, previousEntries: 0, rate: null };
  const totals = { fromDate: day, toDate: day, previousFromDate: '2032-03-01', previousToDate: '2032-03-01', total, byDayShift: [], topPhenomena: [], topMachines: [], shops: [], phenomenaCount: 0,
    unavailableShops: ['GDC'], problems: [], settingUsage: { quantity: 3, entries: 1, shops: ['MC'], from: '2032-03-01' } };
  let retryHold = null, retries = 0, usageAsked = 0;
  await page.route('**/api/**', async route => {
    const u = new URL(route.request().url()), p = u.pathname;
    if (p === '/api/reports/calendar') return route.fulfill({ json: { productionDate: day, currentShift: 'S1', timeZone: 'Asia/Kolkata', shifts: [{ shiftCode: 'S1', shiftName: 'Shift 1', startTime: '06:00', sortOrder: 1 }] } });
    if (p === '/api/shops') return route.fulfill({ json: [{ id: 1, shopName: 'Casting Shop (synthetic)', shopCode: 'GDC' }, { id: 2, shopName: 'Machine Shop (synthetic)', shopCode: 'MC' }] });
    if (p === '/api/reports/totals') return route.fulfill({ json: totals });
    if (p === '/api/corrections/count') return route.fulfill({ json: 0 });
    if (p === '/api/reports/entries') {
      if (u.searchParams.get('settingUsage') === 'true') { usageAsked++; return route.fulfill({ json: list([entry(901, 'MC', 'Synthetic setting usage', 3)], ['GDC']) }); }
      if (u.searchParams.get('excludeShops') === 'GDC') {
        retries++;
        if (retries === 1) await new Promise(r => { retryHold = r; });   // the main loader's retry is held
        return route.fulfill({ json: list([entry(801, 'MC', 'Synthetic crack', 2), entry(802, 'MC', 'Synthetic porosity', 3)], ['GDC']) }).catch(() => { });
      }
      // the first read cannot leave GDC out: the loader asks again with GDC excluded
      return route.fulfill({ json: list([entry(801, 'MC', 'Synthetic crack', 2), entry(701, 'GDC', 'Synthetic GDC row', 9)]) });
    }
    return route.fulfill({ status: 404, json: { title: 'Synthetic: not mocked' } });
  });
  try {
    await page.goto(base + '/dashboard/#from=' + day + '&to=' + day);
    const rows = () => page.locator('#entries tbody tr').allInnerTexts();
    await until(page, () => retries === 1 && !!retryHold, 'the retry without GDC (held)');
    await page.locator('#usageTile:not([hidden])').waitFor({ timeout: 4000 });
    await page.locator('#usageShow').click();
    await until(page, async () => usageAsked === 1 && (await rows()).some(r => /Synthetic setting usage/.test(r)), 'the usage rows');
    retryHold();   // the held rejection list arrives now
    await until(page, () => page.evaluate(() => !document.body.classList.contains('busy')), 'the load finished');
    await page.waitForTimeout(500);
    assert.equal(await page.locator('#entriesTitle').innerText(), 'Machine setting usage in this selection', 'the heading of the list asked for last');
    let shown = await rows();
    assert.equal(shown.length, 1, 'only the usage row: ' + shown.join(' | '));
    assert.match(shown[0], /Synthetic setting usage/);
    assert.equal(await page.locator('#entries').getByText(/Synthetic (crack|porosity|GDC row)/).count(), 0, 'no rejection under the setting-usage heading');
    assert.equal(await page.locator('#entriesMode').isHidden(), false);
    // Back to the rejections: the rejection list, under its own heading, without the unavailable shop
    await page.locator('#usageBack').click();
    await until(page, async () => (await rows()).length === 2, 'the rejections again');
    assert.equal(await page.locator('#entriesTitle').innerText(), 'Entries in this selection');
    shown = await rows();
    assert.match(shown.join(' | '), /Synthetic crack[\s\S]*Synthetic porosity|Synthetic porosity[\s\S]*Synthetic crack/);
    assert.equal(await page.locator('#entries').getByText(/Synthetic (setting usage|GDC row)/).count(), 0);
    assert.deepEqual(errors, []);
  } finally { await context.close(); }
}

/** L1: the maker's "Returned to me" counts only what the maker corrects; the HODs' bookings have their own read-only heading. */
async function l1_returned_to_hods_heading(browser, base) {
  const toHods = n => {
    const v = returnedView(n, mc, date, 'S1', rej('Synthetic Defect A'), 'WrongDefect');
    const s = v.submission;
    s.currentVersion = 2;
    s.versions.push({ versionNo: 2, payload: rej('Synthetic Defect B'), submittedBy: 43, submittedAt: `${date}T11:00:00Z`, note: 'month-end: wrong defect (synthetic)', route: 'HodResolution' });
    s.decisions.push({ decision: 'Return', decidedBy: 44, decidedAt: `${date}T12:00:00Z`, versionNo: 2, reasonCode: 'WrongDefect', note: 'synthetic' });
    return { ...v, statusText: 'Returned to the HODs for correction (month closed)', awaiting: 'hod_correction' };
  };
  const mine = returnedView(1381, mc, date, 'S1', rej('Synthetic Defect C'), 'WrongQuantity');
  {
    const st = { errors: [] };
    const { context, page } = await makerPage(browser, base, st, { returned: [toHods(1382), mine] });
    try {
      const card = page.locator('section', { has: page.getByRole('heading', { name: /^Returned to me/i }) });
      await card.getByRole('heading', { level: 2, name: 'Returned to me (1)' }).waitFor({ timeout: 4000 });
      await card.getByRole('heading', { name: 'Returned to the HODs (1)' }).waitFor({ timeout: 2000 });
      await card.getByText('The HODs correct these after month-end. Nothing to do here.').waitFor({ timeout: 2000 });
      await shot(page, 'r63_l1_returned_to_me_and_to_the_hods_tablet');
      const [myList, hodList] = [card.locator('ul.list').nth(0), card.locator('ul.list').nth(1)];
      assert.equal(await myList.locator('li.entry').count(), 1);
      assert.match(await myList.innerText(), /Synthetic Defect C/);
      assert.equal(await myList.getByRole('button', { name: 'Correct', exact: true }).count(), 1, 'the maker corrects their own');
      assert.equal(await hodList.locator('li.entry').count(), 1);
      await hodList.getByText('Returned to the HODs: correct it after month-end (last corrected by Demo HOD)').waitFor({ timeout: 2000 });
      assert.equal(await hodList.getByRole('button', { name: 'Correct', exact: true }).count(), 0, 'nothing for the maker to correct');
      assert.equal(await page.getByRole('heading', { name: /^Returned to me \(2\)/i }).count(), 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    const st = { errors: [] };
    const { context, page } = await makerPage(browser, base, st, { returned: [toHods(1383)] });
    try {
      await page.getByRole('heading', { level: 2, name: 'Returned to the HODs (1)' }).waitFor({ timeout: 4000 });
      assert.equal(await page.getByRole('heading', { name: /^Returned to me/i }).count(), 0, 'no "Returned to me" for a booking only the HODs correct');
      assert.equal(await page.getByText(/Correct them here/).count(), 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** L2: the HODs' return dialog needs a note for every reason; the verifier's return needs one only for Other. */
async function l2_hod_return_needs_note(browser, base) {
  {
    const st = newState({ summary: () => twoRows([], []), list: hodQueue([hodFixed(1391)]) });
    const { context, page } = await regPage(browser, base, st, { user: 44 });
    try {
      await hodSection(page).getByRole('button', { name: 'Return to the HODs for correction', exact: true }).click();
      const dlg = page.locator('#dlg');
      await dlg.locator('select[name="reason"]').selectOption('WrongDefect');
      await page.locator('#dlgOk').click();
      await dlg.getByText('Say what is wrong.').waitFor({ timeout: 4000 });
      assert.equal(await dlg.isVisible(), true, 'the dialog stays open');
      assert.equal(st.singles.length, 0, 'a reason without a note is not sent');
      await dlg.locator('textarea[name="note"]').fill('the defect is another one (synthetic)');
      await page.locator('#dlgOk').click();
      await until(page, () => st.singles.length === 1, 'the return');
      assert.deepEqual([st.singles[0].body.decision, st.singles[0].body.reasonCode, st.singles[0].body.note], ['Return', 'WrongDefect', 'the defect is another one (synthetic)']);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    const a = [summaryEntry(1392, rej('Synthetic Defect A'), 'Submitted')];
    const summary = () => ({ status: 'Submitted', twoLevel: true, entries: 1, truncated: false, total: 1, before: 0, groups: [{ ...group('a', 'Synthetic Defect A', a), status: 'Submitted' }], watermark: '3000', arrivedBehind: 0 });
    const st = newState({ users: { 42: { role: 'QualityManager', name: 'Demo SI' } }, summary });
    const { context, page } = await regPage(browser, base, st, { user: 42 });
    try {
      await rowOpen(page, 'Synthetic Defect A').click();
      await page.getByRole('button', { name: 'Wrong Entry' }).click();
      const dlg = page.locator('#dlg');
      await dlg.getByText('Note for the maker (required for Other)').waitFor({ timeout: 4000 });
      await dlg.locator('select[name="reason"]').selectOption('WrongDefect');
      await page.locator('#dlgOk').click();
      await until(page, () => st.singles.length === 1, "the verifier's return without a note");
      assert.deepEqual([st.singles[0].body.decision, st.singles[0].body.reasonCode, st.singles[0].body.note], ['Return', 'WrongDefect', null]);
      await rowOpen(page, 'Synthetic Defect A').click().catch(() => { });
      await page.getByRole('button', { name: 'Wrong Entry' }).click();
      await dlg.locator('select[name="reason"]').selectOption('Other');
      await page.locator('#dlgOk').click();
      await dlg.getByText('Say what is wrong.').waitFor({ timeout: 4000 });
      assert.equal(st.singles.length, 1, 'Other needs its note');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

const checks = { h2_incomplete_receipt_keeps_damaged, h2_entries_mismatch_keeps_pending, h2_valid_receipt_clears, h3_owner_mismatch_no_settle,
  h3_damaged_uses_readonly_lookup, historical_recorded_clears, reconcile_keeps_copy, m1_bad_guid_goes_damaged, m2_dashboard_usage_retry_race,
  l1_returned_to_hods_heading, l2_hod_return_needs_note };
module.exports = async function r63(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;

/** Runs a check module alone: the static pages (register and dashboard) from a loopback server, Chromium, each check printed with
 *  its result and a count. The API is mocked by each check in the browser. */
async function standalone(mod, label) {
  const http = require('node:http'), fs = require('node:fs'), path = require('node:path');
  const { chromium } = require('playwright');
  const www = path.resolve(__dirname, '../../../src/Quality.Api/wwwroot');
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
  let browser, pass = 0, fail = 0;
  try {
    browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined });
    for (const [name, run] of Object.entries(mod.checks)) {
      try { await run(browser, base); pass++; console.log(`PASS: ${label} ${name}`); }
      catch (e) { fail++; console.log(`FAIL: ${label} ${name}\n${(e && e.stack) || e}`); }
    }
  } finally {
    try { await browser?.close(); }
    finally { await new Promise(r => server.close(r)); }
  }
  console.log(`${label}: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
module.exports.standalone = standalone;
if (require.main === module) standalone(module.exports, 'r63_workflow').catch(e => { console.error(e); process.exitCode = 1; });
