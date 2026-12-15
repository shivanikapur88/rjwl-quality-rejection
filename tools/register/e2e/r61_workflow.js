// R61 (Astra's review of R60): the group decision's receipt, the pending slot shared by the tabs of one browser, the awaiting-result
// pages and the review table's region name, with synthetic loopback API answers (no database). Every name, model and figure is
// synthetic. Run with the R56 runner (MOD=r61_workflow); each check is one of:
//   receiptUnidentified  H1: a 200 that is not this group's receipt ({}, another group number, other members, another decision)
//                        keeps the group pending and says the answer could not be confirmed; a proper receipt then clears it
//   receiptOutOfScope    H1: a receipt with outOfScope:true clears it and says the group was recorded, without its entries
//   refusedReused        H1: a 409 group_id_reused is a definitive refusal: nothing was decided, nothing stays pending
//   transientKept        H1: a 503, a network failure, a 429, a 408, a 404 without the register's code and a 401 keep it
//   tabsNoOverwrite      H2: a group confirmed in one tab while another tab's group is reserved is not sent and overwrites nothing
//   tabsNoCrossClear     H2: a late receipt for one tab's group does not clear the group another tab reserved after it
//   storageWriteFails    H2: a slot that cannot be written refuses the group: no request is made
//   amendmentWaits       H2: an amendment confirmed while another tab's group is reserved sends that group first, never the amendment
//   amendmentUnreadable  H2: storage that cannot be read refuses the amendment decision and the group: no request is made
//   outcomePaged         M2: 100+ rework bookings awaiting PASS/FAIL page on with Next (afterAt/afterId, oldest first) and Previous
//   summaryRegion        L1: the populated review table's scroll wrapper is a region named by the card's heading, after a redraw too
//   hodQueue             H3: a month-end correction by HOD A waits in the queue of the HODs (status=Submitted&hodRoute=true): HOD A
//                        is told another HOD signs it and has no buttons; HOD B approves version 2 or returns it with a reason and note
'use strict';
const assert = require('node:assert/strict');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H60 } = require('./r60_workflow.js');
const { reviewerPage, uuid, date, until, summaryEntry, group, rej, mc } = H;
const { membersOf, receiptFor, pendingKeys } = H60;

const SLOT = 'qr-reg-group-pending:';
const twoRows = (a, b) => ({ status: 'Verified', twoLevel: true, entries: a.length + b.length, truncated: false, total: a.length + b.length, before: 0,
  groups: [group('a', 'Synthetic Defect A', a), group('b', 'Synthetic Defect B', b)], watermark: '3000', arrivedBehind: 0 });
const slot = page => page.evaluate(k => Object.keys(localStorage).filter(x => x.startsWith(k)).map(x => JSON.parse(localStorage.getItem(x))), SLOT);
/** A second tab of the same browser (same storage and Web Locks): reviewerPage opens its page in the given context. */
const sameBrowser = context => ({ newContext: async () => context });
const rowOpen = (page, defect) => page.getByRole('row', { name: new RegExp(defect) }).getByRole('button', { name: 'Open' });
const toastText = page => page.locator('#toast').innerText();

/** Routes the group and single decisions of a tab into `sh` (shared by the tabs). `sh.answer(body, n, call)` gives {status, json},
 *  'abort' (network failure), or a promise (the answer is held until the test resolves it). */
async function routeDecisions(page, sh, tab) {
  await page.route('**/api/register/decisions/group', async route => {
    const call = { tab, body: JSON.parse(route.request().postData() || '{}') };
    sh.groups.push(call);
    const a = await sh.answer(call.body, sh.groups.length, call);
    if (a === 'abort') return route.abort('failed').catch(() => { });
    return route.fulfill({ status: a.status || 200, json: a.json ?? {} }).catch(() => { });
  });
  await page.route('**/api/register/submissions/*/decision', async route => {
    sh.singles.push({ tab, body: JSON.parse(route.request().postData() || '{}') });
    return route.fulfill({ json: {} });
  });
}
const held = call => new Promise(res => { call.release = res; });
const newShared = answer => ({ groups: [], singles: [], answer });

async function approveRow(page, defect, n, confirm = true) {
  await rowOpen(page, defect).click();
  await page.getByRole('button', { name: `Approve all ${n} bookings` }).click();
  if (confirm) await page.locator('#dlgOk').click();
  else await page.locator('#dlgOk').waitFor({ timeout: 4000 });
}

/** H1 (a, b): only a receipt for exactly this group (number, decision, frozen membership) settles it. */
async function receiptUnidentified(browser, base) {
  const st = { errors: [] };
  const a = [summaryEntry(611, rej('Synthetic Defect A')), summaryEntry(612, rej('Synthetic Defect A'))];
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary: () => twoRows(a, []) });
  try {
    const wrong = [
      () => ({}),
      b => ({ ...receiptFor(b), groupId: uuid(999001) }),
      b => ({ ...receiptFor(b), members: membersOf(b.items.slice(0, 1)) }),
      b => ({ ...receiptFor(b), decision: 'Verify' }),
      b => { const r = receiptFor(b); delete r.members; return r; },
    ];
    const sh = newShared((b, n) => ({ json: n <= wrong.length ? wrong[n - 1](b) : receiptFor(b) }));
    await routeDecisions(page, sh, 'A');
    await approveRow(page, 'Synthetic Defect A', 2);
    for (let n = 1; n <= wrong.length; n++) {
      await until(page, () => sh.groups.length === n, 'send ' + n);
      await page.getByText('The server answered, but the answer could not be confirmed as the receipt for this group. The group is kept on this tablet; press Check the pending group.').waitFor({ timeout: 4000 });
      const kept = await slot(page);
      assert.equal(kept.length, 1, `answer ${n} is not this group's receipt: the group stays pending`);
      assert.equal(kept[0].groupId, sh.groups[0].body.groupId);
      assert.doesNotMatch(await toastText(page), /approved and signed|Confirmed:|recorded\./, `answer ${n} is not reported as a success`);
      assert.equal(sh.groups[n - 1].body.groupId, sh.groups[0].body.groupId, 'the same group is sent again');
      assert.deepEqual(sh.groups[n - 1].body.items, sh.groups[0].body.items);
      if (n < wrong.length + 1) await page.getByRole('button', { name: 'Check the pending group' }).click();
    }
    await until(page, () => sh.groups.length === wrong.length + 1, 'the proper receipt');
    await page.getByText('2 bookings approved and signed.').waitFor({ timeout: 4000 });
    assert.deepEqual(await slot(page), [], 'a receipt for exactly this group clears it');
    assert.equal(await page.getByRole('button', { name: 'Check the pending group' }).count(), 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1 (c): recorded, but the signer can no longer see its entries: cleared, with its own message. */
async function receiptOutOfScope(browser, base) {
  const st = { errors: [] };
  const a = [summaryEntry(621, rej('Synthetic Defect A')), summaryEntry(622, rej('Synthetic Defect A'))];
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary: () => twoRows(a, []) });
  try {
    const sh = newShared(b => ({ json: { ...receiptFor(b, true), entries: [], outOfScope: true } }));
    await routeDecisions(page, sh, 'A');
    await approveRow(page, 'Synthetic Defect A', 2);
    await until(page, () => sh.groups.length === 1, 'the group');
    await page.getByText('This group was recorded. You can no longer see its entries.').waitFor({ timeout: 4000 });
    assert.deepEqual(await slot(page), [], 'recorded: no longer pending');
    assert.equal(await page.getByText(/Nothing was decided|Confirmation pending/).count(), 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1 (d): the register's own refusal of the group number is definitive: nothing was decided, nothing stays pending. */
async function refusedReused(browser, base) {
  const st = { errors: [] };
  const a = [summaryEntry(631, rej('Synthetic Defect A')), summaryEntry(632, rej('Synthetic Defect A'))];
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary: () => twoRows(a, []) });
  try {
    // R62 (Astra R61 H1): the register's refusal carries its group number among its values ("group:<id>"), which makes it definitive
    const sh = newShared(b => ({ status: 409, json: { code: 'group_id_reused', title: 'This group number was already used for another decision or another set of entries. Nothing was decided now.', args: ['group:' + b.groupId] } }));
    await routeDecisions(page, sh, 'A');
    await approveRow(page, 'Synthetic Defect A', 2);
    await until(page, () => sh.groups.length === 1, 'the group');
    await page.getByText(/^Nothing was decided: This group number was already used/).waitFor({ timeout: 4000 });
    assert.deepEqual(await slot(page), []);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1 (e): answers that do not settle the group keep it on the tablet. */
async function transientKept(browser, base) {
  const st = { errors: [] };
  const a = [summaryEntry(641, rej('Synthetic Defect A')), summaryEntry(642, rej('Synthetic Defect A'))];
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary: () => twoRows(a, []) });
  try {
    const answers = [{ status: 503, json: { title: 'Synthetic gateway failure' } }, 'abort', { status: 429, json: { code: 'too_many_attempts', title: 'Too many requests. Wait a minute and try again.' } },
      { status: 408, json: { title: 'Synthetic timeout' } }, { status: 404, json: null }, { status: 401, json: { code: 'token_expired', title: 'Your session has expired. Please sign in again.' } }];
    const sh = newShared((b, n) => answers[n - 1]);
    await routeDecisions(page, sh, 'A');
    await approveRow(page, 'Synthetic Defect A', 2);
    for (let n = 1; n <= answers.length - 1; n++) {
      await until(page, () => sh.groups.length === n, 'send ' + n);
      await page.getByText(/^Confirmation pending: .* The group is kept on this tablet; press Check the pending group\.$/).waitFor({ timeout: 4000 });
      assert.equal((await slot(page)).length, 1, `answer ${n} (${JSON.stringify(answers[n - 1]).slice(0, 40)}) keeps the group`);
      assert.equal(await page.getByText(/Nothing was decided/).count(), 0);
      await page.getByRole('button', { name: 'Check the pending group' }).click();
    }
    await until(page, () => sh.groups.length === answers.length, 'the 401');
    await page.locator('#login').waitFor({ state: 'visible', timeout: 4000 });
    assert.equal((await slot(page)).length, 1, 'a 401 ends the session; the group stays on the tablet for its signer');
    assert.ok(new Set(sh.groups.map(g => g.body.groupId)).size === 1, 'always the same group');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: two tabs of one signer: the group confirmed second is not sent while the first is reserved, and overwrites nothing. */
async function tabsNoOverwrite(browser, base) {
  const stA = { errors: [] }, stB = { errors: [] };
  const a = [summaryEntry(651, rej('Synthetic Defect A')), summaryEntry(652, rej('Synthetic Defect A'))];
  const b = [summaryEntry(653, rej('Synthetic Defect B')), summaryEntry(654, rej('Synthetic Defect B'))];
  const { context, page: A } = await reviewerPage(browser, base, stA, 'PlantQualityManager', 43, { summary: () => twoRows(a, b) });
  try {
    const { page: B } = await reviewerPage(sameBrowser(context), base, stB, 'PlantQualityManager', 43, { summary: () => twoRows(a, b) });
    const sh = newShared((body, n, call) => held(call));
    await routeDecisions(A, sh, 'A'); await routeDecisions(B, sh, 'B');
    await approveRow(B, 'Synthetic Defect B', 2, false);   // B's question is open
    await approveRow(A, 'Synthetic Defect A', 2);          // A confirms first: its slot is reserved, its answer held
    await until(A, () => sh.groups.length === 1, "A's group");
    await B.locator('#dlgOk').click();                     // B confirms while A's group is reserved
    await B.getByText('Another group decision of yours is waiting for confirmation (sent from another tab or window), so this one was not sent. Check the pending group, then decide this row again.').waitFor({ timeout: 4000 });
    await B.waitForTimeout(300);
    assert.equal(sh.groups.length, 1, "B's group is not sent");
    const kept = await slot(A);
    assert.equal(kept.length, 1);
    assert.equal(kept[0].groupId, sh.groups[0].body.groupId, "A's slot is not overwritten");
    assert.deepEqual(kept[0].items, sh.groups[0].body.items);
    sh.groups[0].release({ json: receiptFor(sh.groups[0].body) });
    await A.getByText('2 bookings approved and signed.').waitFor({ timeout: 4000 });
    assert.deepEqual(await slot(A), []);
    assert.deepEqual([...stA.errors, ...stB.errors], []);
  } finally { await context.close(); }
}

/** H2: a late receipt for A's group (already confirmed from B) does not clear the group B reserved after it. */
async function tabsNoCrossClear(browser, base) {
  const stA = { errors: [] }, stB = { errors: [] };
  const a = [summaryEntry(661, rej('Synthetic Defect A')), summaryEntry(662, rej('Synthetic Defect A'))];
  const b = [summaryEntry(663, rej('Synthetic Defect B')), summaryEntry(664, rej('Synthetic Defect B'))];
  const { context, page: A } = await reviewerPage(browser, base, stA, 'PlantQualityManager', 43, { summary: () => twoRows(a, b) });
  try {
    const { page: B } = await reviewerPage(sameBrowser(context), base, stB, 'PlantQualityManager', 43, { summary: () => twoRows(a, b) });
    const sh = newShared((body, n, call) => n === 2 ? { json: receiptFor(body, true) } : held(call));
    await routeDecisions(A, sh, 'A'); await routeDecisions(B, sh, 'B');
    await approveRow(A, 'Synthetic Defect A', 2);          // G1, answer held
    await until(A, () => sh.groups.length === 1, 'G1');
    const g1 = sh.groups[0].body.groupId;
    await B.reload();                                       // B sees G1 pending and checks it: confirmed from the record
    await B.getByRole('button', { name: 'Check the pending group' }).click();
    await until(B, () => sh.groups.length === 2, 'G1 from B');
    assert.equal(sh.groups[1].body.groupId, g1);
    await B.getByText('Confirmed: this group of 2 bookings had been recorded.').waitFor({ timeout: 4000 });
    assert.deepEqual(await slot(B), []);
    await approveRow(B, 'Synthetic Defect B', 2);          // G2, answer held
    await until(B, () => sh.groups.length === 3, 'G2');
    const g2 = sh.groups[2].body.groupId;
    assert.notEqual(g2, g1);
    sh.groups[0].release({ json: receiptFor(sh.groups[0].body) });   // A's late receipt for G1
    await A.getByText('2 bookings approved and signed.').waitFor({ timeout: 4000 });
    const kept = await slot(A);
    assert.equal(kept.length, 1, "A's receipt for G1 does not clear B's G2");
    assert.equal(kept[0].groupId, g2);
    sh.groups[2].release({ json: receiptFor(sh.groups[2].body) });
    await B.getByText('2 bookings approved and signed.').waitFor({ timeout: 4000 });
    assert.deepEqual(await slot(B), []);
    assert.deepEqual([...stA.errors, ...stB.errors], []);
  } finally { await context.close(); }
}

const failSlot = (page, what) => page.evaluate(([k, what]) => {
  const orig = Storage.prototype[what];
  Storage.prototype[what] = function (key, ...rest) {
    if (String(key).startsWith(k)) throw new DOMException('Synthetic storage failure', 'QuotaExceededError');
    return orig.call(this, key, ...rest);
  };
}, [SLOT, what]);

/** H2: the slot cannot be written: the group is refused before it is sent. */
async function storageWriteFails(browser, base) {
  const st = { errors: [] };
  const a = [summaryEntry(671, rej('Synthetic Defect A')), summaryEntry(672, rej('Synthetic Defect A'))];
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary: () => twoRows(a, []) });
  try {
    const sh = newShared(b => ({ json: receiptFor(b) }));
    await routeDecisions(page, sh, 'A');
    await rowOpen(page, 'Synthetic Defect A').waitFor({ timeout: 4000 });
    await failSlot(page, 'setItem');
    await approveRow(page, 'Synthetic Defect A', 2);
    await page.getByText(/^This tablet could not keep the group decision, so it was not sent\. Nothing was decided\./).waitFor({ timeout: 4000 });
    await page.waitForTimeout(300);
    assert.equal(sh.groups.length, 0, 'no request is made');
    assert.deepEqual(await slot(page), []);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const amendment = n => ({ submission: { submissionId: uuid(n), createdBy: 44, kind: 'Rejection', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
  createdAt: `${date}T07:30:00Z`, amendsSubmissionId: uuid(n + 1), isReversal: false, reason: 'Synthetic count correction',
  versions: [{ versionNo: 1, payload: rej('Synthetic Defect C'), submittedBy: 44, submittedAt: `${date}T07:30:00Z` }], decisions: [] }, statusText: 'Submitted', changesFromPrevious: [] });
const amendRoutes = (a, n) => ({ summary: () => twoRows(a, []), list: u => u.searchParams.get('amendments') === 'true' ? [amendment(n)] : [], counts: u => u.searchParams.get('amendments') === 'true' ? [{ kind: 'Rejection', count: 1 }] : [] });

/** H2, amendment path: B confirms an amendment while A's group is reserved: the group goes first, the amendment is not sent. */
async function amendmentWaits(browser, base) {
  const stA = { errors: [] }, stB = { errors: [] };
  const a = [summaryEntry(681, rej('Synthetic Defect A')), summaryEntry(682, rej('Synthetic Defect A'))];
  const { context, page: A } = await reviewerPage(browser, base, stA, 'PlantQualityManager', 43, amendRoutes(a, 690));
  try {
    const { page: B } = await reviewerPage(sameBrowser(context), base, stB, 'PlantQualityManager', 43, amendRoutes(a, 690));
    const sh = newShared((body, n, call) => n === 1 ? held(call) : { json: receiptFor(body, true) });
    await routeDecisions(A, sh, 'A'); await routeDecisions(B, sh, 'B');
    await B.getByRole('button', { name: 'Ratify & approve' }).click();
    await B.locator('#dlgOk').waitFor({ timeout: 4000 });   // B's question is open
    await approveRow(A, 'Synthetic Defect A', 2);
    await until(A, () => sh.groups.length === 1, "A's group");
    await B.locator('#dlgOk').click();
    await until(B, () => sh.groups.length === 2, "A's group, sent again from B first");
    await B.getByText('Confirmed: this group of 2 bookings had been recorded.').waitFor({ timeout: 4000 });
    assert.equal(sh.groups[1].body.groupId, sh.groups[0].body.groupId);
    assert.equal(sh.singles.length, 0, 'the amendment is not decided while a group waits');
    sh.groups[0].release({ json: receiptFor(sh.groups[0].body) });
    await A.getByText('2 bookings approved and signed.').waitFor({ timeout: 4000 });
    // with nothing waiting, the amendment decision goes ahead
    await B.getByRole('button', { name: 'Ratify & approve' }).click();
    await B.locator('#dlgOk').click();
    await until(B, () => sh.singles.length === 1, 'the amendment decision');
    assert.equal(sh.singles[0].body.decision, 'Approve');
    assert.deepEqual([...stA.errors, ...stB.errors], []);
  } finally { await context.close(); }
}

/** H2, amendment path: the slot cannot be read, so the tablet cannot tell whether a group waits: nothing is sent. */
async function amendmentUnreadable(browser, base) {
  const st = { errors: [] };
  const a = [summaryEntry(691, rej('Synthetic Defect A')), summaryEntry(692, rej('Synthetic Defect A'))];
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, amendRoutes(a, 695));
  try {
    const sh = newShared(b => ({ json: receiptFor(b) }));
    await routeDecisions(page, sh, 'A');
    const ratify = page.getByRole('button', { name: 'Ratify & approve' });
    await ratify.waitFor({ timeout: 4000 });
    await failSlot(page, 'getItem');
    await ratify.click();
    await page.getByText('This tablet cannot read its storage, so it cannot check for a group decision waiting here. Nothing was sent.').waitFor({ timeout: 4000 });
    assert.equal(await page.locator('#dlgOk').isVisible(), false, 'no question is asked');
    await rowOpen(page, 'Synthetic Defect A').click();
    await page.getByRole('button', { name: 'Approve all 2 bookings' }).click();
    await page.getByText('This tablet cannot read its storage, so it cannot check for a group decision waiting here. Nothing was sent.').waitFor({ timeout: 4000 });
    await page.waitForTimeout(300);
    assert.equal(sh.singles.length, 0, 'no amendment decision is sent');
    assert.equal(sh.groups.length, 0, 'no group is sent');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M2: the rework awaiting PASS/FAIL pages on from the last booking shown. */
async function outcomePaged(browser, base) {
  const st = { errors: [] };
  const at = i => new Date(Date.UTC(2032, 2, 2, 6, 0, 0) + i * 60000).toISOString();
  const sub = i => ({ submission: { submissionId: uuid(7000 + i), createdBy: 7, kind: 'Rework', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Approved', currentVersion: 1,
    createdAt: at(i), amendsSubmissionId: null, isReversal: false,
    versions: [{ versionNo: 1, payload: { modelId: 1, operations: 1, reworkGroup: 'G3B4', bookingPoint: '3B', operation: 'WELD', defect: 'Synthetic weld fault ' + i }, submittedBy: 7, submittedAt: at(i) }],
    decisions: [{ decision: 'Approve', decidedBy: 43, decidedAt: at(i), versionNo: 1 }] }, statusText: 'Approved', changesFromPrevious: [] });
  // R62 (Astra R61 L2): the screen asks for one row more than a page (101); the server answers up to that many
  const first = Array.from({ length: 101 }, (_, i) => sub(i)), second = Array.from({ length: 5 }, (_, i) => sub(100 + i));
  const { context, page } = await reviewerPage(browser, base, st, 'QualityManager', 42, {
    summary: () => ({ status: 'Submitted', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], watermark: '3000', arrivedBehind: 0 }),
    list: u => u.searchParams.get('awaitingOutcome') !== 'true' ? [] : u.searchParams.get('afterAt') ? second : first });
  try {
    const sec = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) });
    await sec.waitFor({ timeout: 4000 });
    assert.equal(await sec.getByRole('heading', { level: 2 }).innerText(), 'Rework Awaiting PASS/FAIL (100+)');
    await sec.getByText('Showing 1–100, oldest first. More are waiting: press Next.').waitFor({ timeout: 2000 });
    assert.equal(await sec.locator('li.entry').count(), 100);
    const reads = () => st.reads.filter(r => r.includes('awaitingOutcome=true'));
    const n0 = reads().length;
    await sec.getByRole('button', { name: 'Next' }).click();
    await until(page, () => reads().length > n0, 'the next page');
    const u = new URL('http://x' + reads()[reads().length - 1]);
    assert.equal(u.searchParams.get('afterAt'), first[99].submission.createdAt, 'after the last booking shown: its time');
    assert.equal(u.searchParams.get('afterId'), first[99].submission.submissionId, 'and its number');
    assert.equal(u.searchParams.get('order'), 'oldest');
    assert.equal(u.searchParams.get('limit'), '101');
    await sec.getByText('Showing 101–105, oldest first.').waitFor({ timeout: 4000 });
    assert.equal(await sec.locator('li.entry').count(), 5);
    assert.equal(await sec.getByRole('button', { name: 'Next' }).count(), 0, 'the last page has no Next');
    const n1 = reads().length;
    await sec.getByRole('button', { name: 'Previous' }).click();
    await until(page, () => reads().length > n1, 'the first page again');
    assert.equal(new URL('http://x' + reads()[reads().length - 1]).searchParams.get('afterAt'), null);
    await sec.getByText('Showing 1–100, oldest first. More are waiting: press Next.').waitFor({ timeout: 4000 });
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** L1: the populated review table (drawn into a card built earlier) is a region named by the card's heading. */
async function summaryRegion(browser, base) {
  const st = { errors: [] };
  const a = [summaryEntry(711, rej('Synthetic Defect A')), summaryEntry(712, rej('Synthetic Defect A'))];
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary: () => twoRows(a, []) });
  try {
    const named = () => page.locator('div.scroll').and(page.getByRole('region', { name: 'Verified bookings to approve (2)' }));
    const region = named();
    await region.waitFor({ timeout: 4000 });
    assert.equal(await region.locator('table.summary').count(), 1, 'the region is the review table');
    assert.equal(await region.getAttribute('tabindex'), '0');
    await rowOpen(page, 'Synthetic Defect A').click();      // a redraw names the new wrapper too
    await page.getByRole('button', { name: 'Approve all 2 bookings' }).waitFor({ timeout: 4000 });
    assert.equal(await named().count(), 1);
    assert.equal(await page.locator('.scroll[tabindex="0"]:not([role="region"])').count(), 0, 'no scroll wrapper without a region name');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H3: two HODs. HOD A corrected a returned booking after month-end; HOD B approves or returns it from the HOD queue. */
async function hodQueue(browser, base) {
  const at = `${date}T11:00:00Z`;
  const fixed = { submission: { submissionId: uuid(7300), createdBy: 7, kind: 'Rejection', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', currentVersion: 2,
    createdAt: `${date}T07:00:00Z`, amendsSubmissionId: null, isReversal: false,
    versions: [{ versionNo: 1, payload: rej('Synthetic Defect A'), submittedBy: 7, submittedAt: `${date}T07:00:00Z` },
      { versionNo: 2, payload: rej('Synthetic Defect B'), submittedBy: 43, submittedAt: at, note: 'month-end: wrong defect (synthetic)', route: 'HodResolution' }],
    decisions: [{ decision: 'Return', decidedBy: 42, decidedAt: `${date}T08:00:00Z`, versionNo: 1, reasonCode: 'WrongDefect' }] },
    statusText: 'Corrected by the HOD after month-end, awaiting another HOD', awaiting: 'another_hod', changesFromPrevious: [{ field: 'Defect', before: 'Synthetic Defect A', after: 'Synthetic Defect B' }] };
  const routes = { summary: () => twoRows([], []), list: u => u.searchParams.get('hodRoute') === 'true' && u.searchParams.get('status') === 'Submitted' ? [fixed] : [] };
  const heading = /^Corrected after month-end, awaiting another HOD/i;
  // HOD A, who corrected it: listed, told another HOD signs it, no decision buttons
  const stA = { errors: [] };
  const A = await reviewerPage(browser, base, stA, 'PlantQualityManager', 43, routes);
  try {
    const sec = A.page.locator('section', { has: A.page.getByRole('heading', { name: heading }) });
    await sec.waitFor({ timeout: 4000 });
    assert.equal(await sec.getByRole('heading', { level: 2 }).innerText(), 'Corrected After Month-End, Awaiting Another HOD (1)');
    await sec.getByText('You corrected this booking: another HOD approves or returns it.').waitFor({ timeout: 2000 });
    assert.equal(await sec.getByRole('button', { name: /Approve|Return/ }).count(), 0, 'the HOD who corrected it cannot sign it');
    assert.ok(stA.reads.some(r => r.includes('status=Submitted') && r.includes('hodRoute=true') && r.includes('order=oldest')), 'the HOD queue is read by its route');
    assert.equal(await sec.getAttribute('aria-labelledby'), 'hrTitle');
    assert.deepEqual(stA.errors, []);
  } finally { await A.context.close(); }
  // HOD B: approves version 2, then (again) returns it with a reason and a note
  const stB = { errors: [] };
  const B = await reviewerPage(browser, base, stB, 'PlantQualityManager', 44, routes);
  try {
    const sh = newShared(b => ({ json: receiptFor(b) }));
    await routeDecisions(B.page, sh, 'B');
    const sec = B.page.locator('section', { has: B.page.getByRole('heading', { name: heading }) });
    await sec.waitFor({ timeout: 4000 });
    await sec.getByText('Corrected by').first().waitFor({ timeout: 2000 });
    await sec.getByRole('button', { name: 'Approve' }).click();
    await B.page.getByText('Approving records your signature on this exact version, corrected by another HOD after month-end.', { exact: false }).waitFor({ timeout: 4000 });
    await B.page.locator('#dlgOk').click();
    await until(B.page, () => sh.singles.length === 1, 'the approval');
    assert.deepEqual([sh.singles[0].body.decision, sh.singles[0].body.version], ['Approve', 2]);
    await sec.getByRole('button', { name: 'Return' }).waitFor({ timeout: 4000 });
    await B.page.locator('section', { has: B.page.getByRole('heading', { name: heading }) }).getByRole('button', { name: 'Return' }).click();
    await B.page.locator('#dlg select[name="reason"]').selectOption('WrongModel');
    await B.page.locator('#dlgOk').click();
    await B.page.getByText('Say what is wrong.').waitFor({ timeout: 4000 });     // the note is required for an HOD correction
    assert.equal(sh.singles.length, 1, 'nothing sent without the note');
    await B.page.locator('#dlg textarea[name="note"]').fill('model was right before (synthetic)');
    await B.page.locator('#dlgOk').click();
    await until(B.page, () => sh.singles.length === 2, 'the return');
    assert.deepEqual([sh.singles[1].body.decision, sh.singles[1].body.version, sh.singles[1].body.reasonCode], ['Return', 2, 'WrongModel']);
    assert.equal(sh.groups.length, 0, 'never part of a group');
    assert.deepEqual(stB.errors, []);
  } finally { await B.context.close(); }
}

const checks = { receiptUnidentified, receiptOutOfScope, refusedReused, transientKept, tabsNoOverwrite, tabsNoCrossClear, storageWriteFails, amendmentWaits, amendmentUnreadable, outcomePaged, summaryRegion, hodQueue };
module.exports = async function r61(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
// R63: run alone (node tools/register/e2e/r61_workflow.js) with the loopback runner of r63_workflow.js
if (require.main === module) require('./r63_workflow').standalone(module.exports, 'r61_workflow').catch(e => { console.error(e); process.exitCode = 1; });
