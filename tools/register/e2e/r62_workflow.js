// R62 (Astra's review of R61): the group decision is settled only by the register's own answer for its number, it is sent only
// under the session of the signer who confirmed it, a damaged pending record is never read as an empty slot, browsers without Web
// Locks sign no new group, the dashboard's entries card shows only the list asked for last, the HODs' return of a month-end
// correction, the HOD queue's self-approval rule and its page size. Loopback API answers only (no database); every name, model,
// number and figure is synthetic. Run with the R56 runner (MOD=r62_workflow); each check is one of:
//   h1_proxy403_keeps_slot        H1: a 503, then a proxy's 403 (gateway_policy), a 409 without the group marker and a 400 carrying
//                                 ANOTHER group's marker keep the group pending; its receipt then clears it
//   h1_marker_refusal_clears      H1: a 4xx carrying "group:<this number>" is definitive: nothing was decided, nothing stays pending
//   h1_role_change_receipt        H1: the signer lost the reviewer role while the group was pending: the group is still shown (on
//                                 the screen of the new role) and the recorded receipt (outOfScope, no entries) settles it
//   h2_signer_change_during_lock  H2: A confirms while another tab holds A's slot lock, signs out, B signs in, the lock is released:
//                                 nothing is reserved or sent (never with B's token). A group A left pending stays in A's slot under
//                                 B, is never sent or shown to B, and A settles it after signing in again
//   h3_damaged_record_blocks_and_settles  H3: a cut-off record blocks group and single decisions and is never overwritten; its
//                                 number is settled with the server (recorded, not_recorded) or, when unreadable, set aside by the
//                                 person; the text is archived (qr-reg-group-damaged:<uid>:<time>), never deleted. R63 (Astra R62
//                                 H3): the number is checked with the read-only lookup (GET decisions/group/{id}), never the
//                                 closing settle, and a recorded answer lists its entries (Astra R62 H2)
//   h3_no_weblocks_pauses_group   H3: without navigator.locks no new group is offered or sent; a pending group can still be checked,
//                                 and single decisions go on
//   m1_dashboard_delayed_usage_rows  M1: a delayed setting-usage answer released after Back to the rejections changes neither the
//                                 rows shown nor the focus
//   m7_hod_return_label_and_reason   M7: HOD B returns HOD A's month-end correction "to the HODs for correction" with a reason code
//                                 (and note); a returned month-end correction is labelled for the HODs in the Returned list
//   l1_earlier_contributor_no_actions  L1: no decision buttons for the maker or the author of any version
//   l2_exactly_100                L2: exactly 100 waiting rows (HOD queue, rework awaiting PASS/FAIL) are not "100+"
'use strict';
const assert = require('node:assert/strict');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H60 } = require('./r60_workflow.js');
const { uuid, date, until, summaryEntry, group, rej, mc, ctxOpts } = H;
const { membersOf, receiptFor, entryOf, signed } = H60;   // R67: receipts carry decidedBy and digest

const SLOT = 'qr-reg-group-pending:', ARCHIVE = 'qr-reg-group-damaged:';
const shifts = [['S1', '06:00:00'], ['S2', '18:00:00']].map(([shiftCode, startTime]) => ({ shiftCode, startTime }));
const models = [1, 2].map(id => ({ id, modelName: 'SYN-MODEL-' + 'AB'[id - 1], isActive: true, dies: [{ id: 10 + id, cavityNo: 'C1', isActive: true }] }));
const shops = [{ id: 2, code: 'MC', name: 'Machine Shop (synthetic)' }];
const people = [{ id: 42, displayName: 'Demo SI' }, { id: 43, displayName: 'Demo HOD' }, { id: 44, displayName: 'Demo HOD-2' }, { id: 7, displayName: 'Demo PE-1' }];
const twoRows = (a, b) => ({ status: 'Verified', twoLevel: true, entries: a.length + b.length, truncated: false, total: a.length + b.length, before: 0,
  groups: [group('a', 'Synthetic Defect A', a), ...(b.length ? [group('b', 'Synthetic Defect B', b)] : [])], watermark: '3000', arrivedBehind: 0 });
const hods = () => ({ 43: { role: 'PlantQualityManager', name: 'Demo HOD' }, 44: { role: 'PlantQualityManager', name: 'Demo HOD-2' } });
const fulfil = (route, a) => a === 'abort' ? route.abort('failed').catch(() => { }) : route.fulfill({ status: a.status || 200, json: a.json ?? {} }).catch(() => { });
const held = call => new Promise(res => { call.release = res; });
const toastText = page => page.locator('#toast').innerText();
const slots = page => page.evaluate(([a, b]) => Object.fromEntries(Object.keys(localStorage).filter(k => k.startsWith(a) || k.startsWith(b)).map(k => [k, localStorage.getItem(k)])), [SLOT, ARCHIVE]);
const rowOpen = (page, defect) => page.getByRole('row', { name: new RegExp(defect) }).getByRole('button', { name: 'Open' });

/** A register page whose loopback API answers as the person of the bearer token ("synthetic-<user id>"). st.users: id → {role, name};
 *  st.logins: username → id; st.answer(call, n), st.settle(call, n) and st.lookup(call, n) answer the group POST, the settle POST
 *  and (R63) the read-only lookup GET decisions/group/{id} ({status, json}, 'abort', or a promise). opts.user: signed in at the first load; opts.seed: localStorage written once before the first load;
 *  opts.noLocks: navigator.locks is removed; opts.hash: the address's #view=…; opts.context: open as another tab of that context. */
async function regPage(browser, base, st, opts = {}) {
  const context = opts.context || await browser.newContext(ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  Object.assign(st, { reads: st.reads || [], groups: st.groups || [], settles: st.settles || [], lookups: st.lookups || [], singles: st.singles || [] });
  if (opts.noLocks) await page.addInitScript(() => { Object.defineProperty(Navigator.prototype, 'locks', { get: () => undefined, configurable: true }); });
  await page.addInitScript(([id, seed]) => {
    if (sessionStorage.getItem('r62.init')) return;
    sessionStorage.setItem('r62.init', '1');
    if (id) sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: id, token: 'synthetic-' + id, role: 'Supervisor', gen: '0' }));
    for (const [k, v] of Object.entries(seed || {})) localStorage.setItem(k, v);
  }, [opts.user || null, opts.seed || null]);
  await page.route('**/api/auth/login', route => {
    const b = JSON.parse(route.request().postData() || '{}'), id = st.logins && st.logins[b.username];
    if (!id) return route.fulfill({ status: 401, json: { title: 'Synthetic: unknown user' } });
    return route.fulfill({ json: { token: 'synthetic-' + id, userId: id, displayName: st.users[id].name, role: 'Supervisor' } });
  });
  await page.route('**/api/register/**', async route => {
    const req = route.request(), url = new URL(req.url()), p = url.pathname, method = req.method();
    const auth = req.headers().authorization || '', uid = Number((auth.match(/synthetic-(\d+)/) || [])[1]) || null;
    st.reads.push(p + url.search);
    if (p.endsWith('/decisions/group') && method === 'POST') {
      const call = { uid, auth, body: JSON.parse(req.postData() || '{}') }; st.groups.push(call);
      return fulfil(route, await st.answer(call, st.groups.length));
    }
    const m = p.match(/\/decisions\/group\/([^/]+)\/settle$/);
    if (m && method === 'POST') { const call = { uid, auth, id: m[1] }; st.settles.push(call); return fulfil(route, await st.settle(call, st.settles.length)); }
    const lk = p.match(/\/decisions\/group\/([^/]+)$/);
    if (lk) { const call = { uid, auth, id: lk[1], method }; st.lookups.push(call); return fulfil(route, await st.lookup(call, st.lookups.length)); }
    if (/\/submissions\/[^/]+\/decision$/.test(p) && method === 'POST') { st.singles.push({ uid, auth, body: JSON.parse(req.postData() || '{}') }); return route.fulfill({ json: {} }); }
    if (p.endsWith('/context')) {
      const u = st.users[uid]; if (!u) return route.fulfill({ status: 401, json: { code: 'token_expired', title: 'Synthetic: no session' } });
      return route.fulfill({ json: { calendar: { productionDate: date, currentShift: 'S1', shifts }, context: { userId: uid, displayName: u.name, registerRole: u.role, synthetic: true, stations: [],
        openShift: null, shops, alternates: [], shopMachines: [{ id: 1, shopId: 2, code: 'SYN-M1', name: 'Synthetic machine 1', stationCode: mc.code, isActive: true }], people, approvalLevels: 2 } } });
    }
    if (p.endsWith('/models')) return route.fulfill({ json: models });
    if (p.endsWith('/review/summary') && st.summary) return route.fulfill({ json: st.summary(url, uid) });
    if (p.endsWith('/submissions/counts') && st.counts) return route.fulfill({ json: st.counts(url, uid) });
    if (p.endsWith('/submissions') && method === 'GET' && st.list) return route.fulfill({ json: st.list(url, uid) });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/' + (opts.hash || ''));
  return { context, page };
}
const newState = (extra = {}) => ({ errors: [], users: hods(), logins: {}, answer: b => ({ json: receiptFor(b.body) }), settle: () => ({ status: 500, json: {} }), lookup: () => ({ status: 500, json: {} }), ...extra });
async function approveRow(page, defect, n) {
  await rowOpen(page, defect).click();
  await page.getByRole('button', { name: `Approve all ${n} bookings` }).click();
  await page.locator('#dlgOk').click();
}
const pendingText = /^Confirmation pending: .* The group is kept on this tablet; press Check the pending group\.$/;

/** H1: a proxy's 403 and other answers without this group's marker keep the group; its receipt then clears it. */
async function h1_proxy403_keeps_slot(browser, base) {
  const a = [summaryEntry(1101, rej('Synthetic Defect A')), summaryEntry(1102, rej('Synthetic Defect A'))];
  const answers = [{ status: 503, json: { title: 'Synthetic gateway failure' } },
    { status: 403, json: { code: 'gateway_policy', title: 'Synthetic proxy policy refusal.' } },
    { status: 409, json: { code: 'group_id_reused', title: 'Synthetic refusal without a group number.' } },
    { status: 400, json: { code: 'stale_version', title: 'Synthetic refusal of another group.', args: ['group:' + uuid(990001)] } }];
  const st = newState({ summary: () => twoRows(a, []), answer: (c, n) => n <= answers.length ? answers[n - 1] : { json: receiptFor(c.body) } });
  const { context, page } = await regPage(browser, base, st, { user: 43 });
  try {
    await approveRow(page, 'Synthetic Defect A', 2);
    for (let n = 1; n <= answers.length; n++) {
      await until(page, () => st.groups.length === n, 'send ' + n);
      await until(page, async () => (await toastText(page)).includes(answers[n - 1].json.title), 'the answer ' + n + ' on screen');
      assert.match(await toastText(page), pendingText);
      const kept = Object.entries(await slots(page)).filter(([k]) => k.startsWith(SLOT));
      assert.equal(kept.length, 1, `answer ${n} (${answers[n - 1].status} ${answers[n - 1].json.code || ''}) keeps the group`);
      assert.equal(JSON.parse(kept[0][1]).groupId, st.groups[0].body.groupId);
      assert.equal(await page.getByText(/Nothing was decided/).count(), 0, `answer ${n} is not "nothing was decided"`);
      await page.getByRole('button', { name: 'Check the pending group' }).click();
    }
    await until(page, () => st.groups.length === answers.length + 1, 'the receipt');
    await page.getByText('2 bookings approved and signed.').waitFor({ timeout: 4000 });
    assert.deepEqual(await slots(page), {}, 'the receipt clears it');
    assert.equal(new Set(st.groups.map(g => g.body.groupId)).size, 1, 'always the same group');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1: the register's refusal carrying this group's number is definitive. */
async function h1_marker_refusal_clears(browser, base) {
  const a = [summaryEntry(1111, rej('Synthetic Defect A')), summaryEntry(1112, rej('Synthetic Defect A'))];
  const b = [summaryEntry(1113, rej('Synthetic Defect B')), summaryEntry(1114, rej('Synthetic Defect B'))];
  const st = newState({ summary: () => twoRows(a, b), answer: (c, n) => n === 1
    ? { status: 409, json: { code: 'group_id_reused', title: 'This group number was already used for another decision or another set of entries. Nothing was decided now.', args: ['group:' + c.body.groupId] } }
    : { status: 409, json: { code: 'stale_version', title: 'Synthetic stale version.', args: ['1', '2', 'group:' + c.body.groupId] } } });
  const { context, page } = await regPage(browser, base, st, { user: 43 });
  try {
    await approveRow(page, 'Synthetic Defect A', 2);
    await until(page, () => st.groups.length === 1, 'the first group');
    await page.getByText(/^Nothing was decided: This group number was already used/).waitFor({ timeout: 4000 });
    assert.deepEqual(await slots(page), {});
    await approveRow(page, 'Synthetic Defect B', 2);
    await until(page, () => st.groups.length === 2, 'the second group');
    await page.getByText(/^Nothing was decided: a booking in this row changed/).waitFor({ timeout: 4000 });
    assert.deepEqual(await slots(page), {});
    assert.equal(await page.getByText(/Confirmation pending/).count(), 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1: the signer is no longer a reviewer: the pending group is shown on the new role's screen and the recorded receipt settles it. */
async function h1_role_change_receipt(browser, base) {
  const a = [summaryEntry(1121, rej('Synthetic Defect A')), summaryEntry(1122, rej('Synthetic Defect A'))];
  const st = newState({ summary: () => twoRows(a, []), answer: (c, n) => n === 1 ? { status: 503, json: { title: 'Synthetic gateway failure' } }
    : { json: signed({ groupId: c.body.groupId, decision: c.body.decision, replayed: true, entries: [], members: membersOf(c.body.items), outOfScope: true }) } });
  const { context, page } = await regPage(browser, base, st, { user: 43 });
  try {
    await approveRow(page, 'Synthetic Defect A', 2);
    await until(page, () => st.groups.length === 1, 'the group');
    await page.getByText(pendingText).waitFor({ timeout: 4000 });
    st.users[43].role = 'Management';   // the reviewer role is removed
    await page.reload();
    await page.locator('#who').getByText(/Demo HOD/).waitFor({ timeout: 4000 });
    const banner = page.locator('#gpBanner');
    await banner.getByText(/^Confirmation pending: approval of a group of 2 bookings/).waitFor({ timeout: 4000 });
    await banner.getByRole('button', { name: 'Check the pending group' }).click();
    await until(page, () => st.groups.length === 2, 'the check');
    await page.getByText('This group was recorded. You can no longer see its entries.').waitFor({ timeout: 4000 });
    assert.deepEqual(await slots(page), {}, 'the recorded receipt settles it');
    assert.equal(st.groups[1].body.groupId, st.groups[0].body.groupId);
    assert.ok(st.groups.every(g => g.uid === 43), 'sent by its signer');
    await until(page, async () => (await banner.isHidden()), 'the note goes');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function signOut(page) {
  await page.locator('#signout').click();
  await page.locator('#login').waitFor({ state: 'visible', timeout: 4000 });
}
async function signIn(page, user, name) {
  await page.fill('#user', user); await page.fill('#pass', 'Synthetic-Pass-1');
  await page.locator('#loginForm button[type=submit]').click();
  await page.locator('#who').getByText(name).waitFor({ timeout: 4000 });
}

/** H2: a person change while the slot lock is held (before the reservation) and after the reservation. */
async function h2_signer_change_during_lock(browser, base) {
  const a = [summaryEntry(1131, rej('Synthetic Defect A')), summaryEntry(1132, rej('Synthetic Defect A'))];
  const b = [summaryEntry(1133, rej('Synthetic Defect B')), summaryEntry(1134, rej('Synthetic Defect B'))];
  const st = newState({ summary: () => twoRows(a, b), logins: { 'hod.a': 43, 'hod.b': 44 } });
  const { context, page } = await regPage(browser, base, st, { user: 43 });
  try {
    // another tab of this browser holds A's slot lock
    const other = await context.newPage();
    await other.goto(base + '/register/manifest.webmanifest');
    await other.evaluate(() => new Promise(ok => { navigator.locks.request(`rjwl-gp-${location.host}-43`, () => { ok(); return new Promise(r => { window.__release = r; }); }); }));
    await approveRow(page, 'Synthetic Defect A', 2);      // A confirms: the reservation waits for the lock
    await page.waitForTimeout(300);
    assert.equal(st.groups.length, 0, 'nothing is sent while the lock is held');
    await signOut(page);
    await signIn(page, 'hod.b', 'Demo HOD-2');
    await rowOpen(page, 'Synthetic Defect A').waitFor({ timeout: 4000 });
    await other.evaluate(() => window.__release());
    await page.waitForTimeout(600);
    assert.equal(st.groups.filter(g => g.uid === 44).length, 0, "A's group never goes with B's token");
    assert.equal(st.groups.length, 0, 'nothing is sent at all: A confirmed it, A is no longer signed in');
    assert.deepEqual(await slots(page), {}, 'nothing was reserved under A or B');
    assert.equal(await page.getByText(/Confirmation pending|Nothing was decided/).count(), 0, 'B is told nothing of it');
    // after the reservation: A's group is left pending (no answer), then B signs in
    // R65 (Astra R64 H2): each receipt's decisions are those of the signer who sent the group (A: 43, B: 44)
    st.answer = (c, n) => c.uid === 43 && n === 1 ? { status: 503, json: { title: 'Synthetic gateway failure' } } : { json: receiptFor(c.body, false, c.uid) };
    await signOut(page);
    await signIn(page, 'hod.a', 'Demo HOD');
    await approveRow(page, 'Synthetic Defect A', 2);
    await until(page, () => st.groups.length === 1, "A's group");
    await page.getByText(pendingText).waitFor({ timeout: 4000 });
    const gA = st.groups[0].body.groupId;
    await signOut(page);
    await signIn(page, 'hod.b', 'Demo HOD-2');
    await rowOpen(page, 'Synthetic Defect B').waitFor({ timeout: 4000 });
    assert.equal(await page.getByText(/Confirmation pending/).count(), 0, "A's group is not shown to B");
    assert.equal(JSON.parse((await slots(page))[SLOT + '43']).groupId, gA, "A's group stays in A's slot");
    await approveRow(page, 'Synthetic Defect B', 2);      // B's own group is not held up by A's
    await until(page, () => st.groups.length === 2, "B's group");
    await page.getByText('2 bookings approved and signed.').waitFor({ timeout: 4000 });
    assert.equal(st.groups[1].uid, 44);
    assert.notEqual(st.groups[1].body.groupId, gA);
    assert.equal(JSON.parse((await slots(page))[SLOT + '43']).groupId, gA, "B's receipt leaves A's slot alone");
    await signOut(page);
    await signIn(page, 'hod.a', 'Demo HOD');
    await page.getByRole('button', { name: 'Check the pending group' }).click();
    await until(page, () => st.groups.length === 3, "A's check");
    await page.getByText('2 bookings approved and signed.').waitFor({ timeout: 4000 });
    assert.deepEqual(await slots(page), {});
    assert.ok(st.groups.filter(g => g.body.groupId === gA).every(g => g.uid === 43 && g.auth === 'Bearer synthetic-43'), "A's group only ever with A's token");
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H3: damaged records: blocked, settled by number (recorded / not recorded), or set aside; archived, never deleted. */
async function h3_damaged_record_blocks_and_settles(browser, base) {
  const a = [summaryEntry(1141, rej('Synthetic Defect A')), summaryEntry(1142, rej('Synthetic Defect A'))];
  const idR = uuid(881141), idN = uuid(881142);
  const cut = id => `{"groupId":"${id}","decision":"Approve","items":[{"submissionId":"${uuid(1141)}","ver`;
  const archived = all => Object.entries(all).filter(([k]) => k.startsWith(ARCHIVE + '43:'));
  // (a) the number can be read: blocked, then settled as recorded
  {
    const items = a.map(e => ({ submissionId: e.submissionId, version: 1 }));
    const st = newState({ summary: () => twoRows(a, []), lookup: (c, n) => n === 1 ? { status: 503, json: { title: 'Synthetic gateway failure' } }
      : { json: signed({ groupId: c.id, settled: 'recorded', decision: 'Approve', replayed: true, entries: items.map(i => entryOf(i, 'Approve', { groupId: c.id, count: items.length })), members: membersOf(items), outOfScope: false }) } });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: cut(idR) } });
    try {
      await page.getByText('Damaged group record').waitFor({ timeout: 4000 });
      await rowOpen(page, 'Synthetic Defect A').click();
      await page.getByRole('button', { name: 'Approve all 2 bookings' }).click();
      await page.getByText(/^A group decision kept on this tablet is damaged\. Check it first/).waitFor({ timeout: 4000 });
      assert.equal(await page.locator('#dlg').isVisible(), false, 'no question is asked');
      await page.getByRole('button', { name: 'Approve', exact: true }).first().waitFor({ timeout: 4000 });   // the row stays open after the redraw
      await page.getByRole('button', { name: 'Approve', exact: true }).first().click();
      await page.getByText(/^A group decision kept on this tablet is damaged\. Check it first/).waitFor({ timeout: 4000 });
      await page.waitForTimeout(300);
      assert.equal(st.groups.length, 0, 'no group is sent over a damaged record');
      assert.equal(st.singles.length, 0, 'no single decision either');
      assert.equal((await slots(page))[SLOT + '43'], cut(idR), 'the damaged record is not overwritten');
      await page.getByRole('button', { name: 'Check the damaged group' }).click();
      await until(page, () => st.lookups.length === 1, 'the lookup');
      await page.getByText(/^Not confirmed yet: /).waitFor({ timeout: 4000 });
      assert.equal((await slots(page))[SLOT + '43'], cut(idR), 'a 503 keeps it');
      await page.getByRole('button', { name: 'Check the damaged group' }).click();
      await until(page, () => st.lookups.length === 2, 'the lookup again');
      await page.getByText('Recorded: this group of 2 bookings had been approved and signed by you. The damaged record was set aside on this tablet.').waitFor({ timeout: 4000 });
      assert.deepEqual([st.lookups[0].id, st.lookups[0].uid, st.lookups[0].method], [idR, 43, 'GET'], 'the number read from the record, by its signer, read-only');
      assert.equal(st.settles.length, 0, 'the closing settle is never asked for a damaged record');
      const all = await slots(page);
      assert.equal(all[SLOT + '43'], undefined, 'the slot is free');
      assert.deepEqual(archived(all).map(([, v]) => v), [cut(idR)], 'the damaged text is archived as it was');
      await page.getByRole('button', { name: 'Approve all 2 bookings' }).click();   // the row is still open
      await page.locator('#dlgOk').click();
      await until(page, () => st.groups.length === 1, 'a new group now');
      assert.notEqual(st.groups[0].body.groupId, idR);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // (b) the number was never recorded: the server closes it
  {
    const st = newState({ summary: () => twoRows(a, []), lookup: c => ({ json: { groupId: c.id, settled: 'not_recorded', decision: null, replayed: false, entries: [], members: null, outOfScope: false } }) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: cut(idN) } });
    try {
      await page.getByRole('button', { name: 'Check the damaged group' }).click();
      await page.getByText('Nothing was recorded under this group number, and it can no longer be recorded. Decide those bookings again. The damaged record was set aside on this tablet.').waitFor({ timeout: 4000 });
      const all = await slots(page);
      assert.equal(all[SLOT + '43'], undefined);
      assert.deepEqual(archived(all).map(([, v]) => v), [cut(idN)]);
      assert.equal(st.groups.length + st.settles.length, 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // (c) no number can be read: the person checks with the HOD, then sets it aside (archived, not deleted)
  {
    const junk = '{"decis';
    const st = newState({ summary: () => twoRows(a, []) });
    const { context, page } = await regPage(browser, base, st, { user: 43, seed: { [SLOT + '43']: junk } });
    try {
      await page.getByText(/its group number cannot be read, so this tablet cannot tell whether it was recorded\. Check the review list with the HOD/).waitFor({ timeout: 4000 });
      assert.equal(await page.getByRole('button', { name: 'Check the damaged group' }).count(), 0);
      await page.getByRole('button', { name: 'Set the damaged record aside' }).click();
      await page.locator('#dlg').getByText(/kept on this tablet as evidence; it is not deleted/).waitFor({ timeout: 4000 });
      await page.locator('#dlgOk').click();
      await page.getByText('The damaged record was set aside on this tablet. Nothing was sent.').waitFor({ timeout: 4000 });
      const all = await slots(page);
      assert.equal(all[SLOT + '43'], undefined);
      assert.deepEqual(archived(all).map(([, v]) => v), [junk]);
      assert.equal(st.settles.length + st.lookups.length + st.groups.length, 0, 'nothing was sent');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** H3: no Web Locks: no new group; a pending group can still be checked; single decisions go on. */
async function h3_no_weblocks_pauses_group(browser, base) {
  const a = [summaryEntry(1151, rej('Synthetic Defect A')), summaryEntry(1152, rej('Synthetic Defect A'))];
  const rec = { groupId: uuid(881151), decision: 'Approve', items: a.map(e => ({ submissionId: e.submissionId, version: 1 })), at: `${date}T09:00:00Z`, uid: 43 };
  const st = newState({ summary: () => twoRows(a, []), answer: c => ({ json: receiptFor(c.body, true) }) });
  const { context, page } = await regPage(browser, base, st, { user: 43, noLocks: true, seed: { [SLOT + '43']: JSON.stringify(rec) } });
  try {
    assert.equal(await page.evaluate(() => navigator.locks === undefined), true);
    await page.getByText(/^Confirmation pending: approval of a group of 2 bookings/).waitFor({ timeout: 4000 });
    await rowOpen(page, 'Synthetic Defect A').click();
    await page.getByText(/^Group decisions are paused on this browser/).waitFor({ timeout: 4000 });
    assert.equal(await page.getByRole('button', { name: /^Approve all/ }).count(), 0, 'no new group is offered');
    await page.getByRole('button', { name: 'Check the pending group' }).click();
    await until(page, () => st.groups.length === 1, 'the pending group is checked');
    assert.equal(st.groups[0].body.groupId, rec.groupId);
    await page.getByText('Confirmed: this group of 2 bookings had been recorded.').waitFor({ timeout: 4000 });
    assert.deepEqual(await slots(page), {});
    await page.getByRole('button', { name: 'Approve', exact: true }).first().waitFor({ timeout: 4000 });   // the row stays open after the redraw
    await page.getByRole('button', { name: 'Approve', exact: true }).first().click();
    await page.locator('#dlgOk').click();
    await until(page, () => st.singles.length === 1, 'a single decision');
    assert.equal(st.singles[0].body.decision, 'Approve');
    assert.equal(st.groups.length, 1, 'no new group was sent');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M1: the dashboard's entries card: a delayed usage answer does not replace the rejections the person went back to. */
async function m1_dashboard_delayed_usage_rows(browser, base) {
  const errors = [];
  const context = await browser.newContext(ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => errors.push(String(e)));
  await page.addInitScript(() => sessionStorage.setItem('qr.dashboard.session', JSON.stringify({ token: 'synthetic-dash', userId: 5, displayName: 'Synthetic Supervisor', role: 'Supervisor', gen: '0', signedAt: Date.now() })));
  const day = '2032-03-02';
  const entry = (id, name, qty) => ({ entryId: id, serverCreatedAtUtc: `${day}T08:00:00Z`, productionDate: day, shiftCode: 'S1', shopCode: 'MC', machineCode: 'SYN-M1', phenomenonName: name, quantity: qty, inspectorEmployeeCode: 'SYN001', remarks: null, correctsEntryId: null });
  const list = items => ({ items, hasMore: false, unavailableShops: [] });
  const total = { quantity: 5, entries: 2, previousQuantity: 0, previousEntries: 0, rate: null };
  const totals = { fromDate: day, toDate: day, previousFromDate: '2032-03-01', previousToDate: '2032-03-01', total, byDayShift: [], topPhenomena: [], topMachines: [], shops: [], phenomenaCount: 0,
    unavailableShops: [], problems: [], settingUsage: { quantity: 3, entries: 1, shops: ['MC'], from: '2032-03-01' } };
  let usageHold = null, usageAsked = 0, rejAsked = 0;
  await page.route('**/api/**', async route => {
    const u = new URL(route.request().url()), p = u.pathname;
    if (p === '/api/reports/calendar') return route.fulfill({ json: { productionDate: day, currentShift: 'S1', timeZone: 'Asia/Kolkata', shifts: [{ shiftCode: 'S1', shiftName: 'Shift 1', startTime: '06:00', sortOrder: 1 }] } });
    if (p === '/api/shops') return route.fulfill({ json: [{ id: 2, shopName: 'Machine Shop (synthetic)', shopCode: 'MC' }] });
    if (p === '/api/reports/totals') return route.fulfill({ json: totals });
    if (p === '/api/corrections/count') return route.fulfill({ json: 0 });
    if (p === '/api/reports/entries') {
      if (u.searchParams.get('settingUsage') === 'true') { usageAsked++; await new Promise(r => { usageHold = r; }); return route.fulfill({ json: list([entry(901, 'Synthetic setting usage', 3)]) }).catch(() => { }); }
      rejAsked++;
      return route.fulfill({ json: list(rejAsked === 1 ? [entry(801, 'Synthetic crack', 2), entry(802, 'Synthetic porosity', 3)] : [entry(803, 'Synthetic blowhole', 4)]) });
    }
    return route.fulfill({ status: 404, json: { title: 'Synthetic: not mocked' } });
  });
  try {
    await page.goto(base + '/dashboard/#from=' + day + '&to=' + day);
    const rows = () => page.locator('#entries tbody tr').allInnerTexts();
    await until(page, async () => (await rows()).length === 2, 'the rejections of the selection');
    await page.locator('#usageTile:not([hidden])').waitFor({ timeout: 4000 });
    await page.locator('#usageShow').click();
    await until(page, () => usageAsked === 1 && !!usageHold, 'the usage request (held)');
    await page.locator('#usageBack').click();
    await until(page, async () => { const r = await rows(); return r.length === 1 && /Synthetic blowhole/.test(r[0]); }, 'the rejections again');
    await page.locator('#from').focus();
    usageHold();   // the delayed usage answer arrives
    await page.waitForTimeout(500);
    assert.equal(await page.locator('#entriesTitle').innerText(), 'Entries in this selection');
    const shown = await rows();
    assert.equal(shown.length, 1, 'the rows of the rejection list only');
    assert.match(shown[0], /Synthetic blowhole/);
    assert.equal(await page.locator('#entries').getByText('Synthetic setting usage').count(), 0, 'no setting usage row under the rejections');
    assert.equal(await page.locator('#entriesMode').isHidden(), true);
    assert.equal(await page.evaluate(() => document.activeElement && document.activeElement.id), 'from', 'focus is not moved by the late answer');
    assert.deepEqual(errors, []);
  } finally { await context.close(); }
}

/** The HOD queue entry: version 1 by the maker, version 2 the HOD's month-end correction (route HodResolution). */
const hodFixed = (n, { createdBy = 7, versions } = {}) => {
  const vs = versions || [{ versionNo: 1, payload: rej('Synthetic Defect A'), submittedBy: createdBy, submittedAt: `${date}T07:00:00Z` },
    { versionNo: 2, payload: rej('Synthetic Defect B'), submittedBy: 43, submittedAt: `${date}T11:00:00Z`, note: 'month-end: wrong defect (synthetic)', route: 'HodResolution' }];
  return { submission: { submissionId: uuid(n), createdBy, kind: 'Rejection', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', currentVersion: vs.length,
    createdAt: new Date(Date.UTC(2032, 2, 2, 7, 0, 0) + n * 1000).toISOString(), amendsSubmissionId: null, isReversal: false, versions: vs,
    decisions: [{ decision: 'Return', decidedBy: 42, decidedAt: `${date}T08:00:00Z`, versionNo: 1, reasonCode: 'WrongDefect' }] },
    statusText: 'Corrected by the HOD after month-end, awaiting another HOD', awaiting: 'another_hod', changesFromPrevious: [] };
};
const hodQueue = list => u => u.searchParams.get('hodRoute') === 'true' && u.searchParams.get('status') === 'Submitted' ? list.slice(0, Number(u.searchParams.get('limit')) || list.length) : [];
const hodSection = page => page.locator('section', { has: page.getByRole('heading', { name: /^Corrected after month-end, awaiting another HOD/i }) });

/** M7: the HODs' return of an HOD's month-end correction, and its label in the Returned list. */
async function m7_hod_return_label_and_reason(browser, base) {
  {
    const st = newState({ summary: () => twoRows([], []), list: hodQueue([hodFixed(1161)]) });
    const { context, page } = await regPage(browser, base, st, { user: 44 });
    try {
      const sec = hodSection(page);
      await sec.getByRole('button', { name: 'Return to the HODs for correction', exact: true }).click();
      const dlg = page.locator('#dlg');
      assert.equal(await page.locator('#dlgTitle').innerText(), 'Return to the HODs for Correction');
      assert.equal(await page.locator('#dlgOk').innerText(), 'Return to the HODs for correction');
      await dlg.getByText('The month is closed, so the maker can no longer correct this booking. An HOD (not the maker) corrects it with the reason, and another HOD then signs it.').waitFor({ timeout: 2000 });
      assert.equal(await dlg.getByText(/Return to the maker|Note for the maker/).count(), 0, 'the maker is not offered');
      await page.locator('#dlgOk').click();
      await page.getByText('Choose the reason.').waitFor({ timeout: 4000 });
      await dlg.locator('select[name="reason"]').selectOption('Other');
      await page.locator('#dlgOk').click();
      await page.getByText('Say what is wrong.').waitFor({ timeout: 4000 });
      assert.equal(st.singles.length, 0, 'nothing sent without the reason and the note');
      await dlg.locator('textarea[name="note"]').fill('die number is wrong (synthetic)');
      await page.locator('#dlgOk').click();
      await until(page, () => st.singles.length === 1, 'the return');
      assert.deepEqual([st.singles[0].body.decision, st.singles[0].body.version, st.singles[0].body.reasonCode, st.singles[0].body.note], ['Return', 2, 'Other', 'die number is wrong (synthetic)']);
      await page.getByText('Returned to the HODs for correction.').waitFor({ timeout: 4000 });
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    const returned = (n, { awaiting, route, by = 43 }) => {
      const v = hodFixed(n);
      const s = v.submission; s.status = 'Returned';
      s.versions[1] = { ...s.versions[1], submittedBy: by, route };
      if (route === undefined) delete s.versions[1].route;
      s.decisions.push({ decision: 'Return', decidedBy: 44, decidedAt: `${date}T12:00:00Z`, versionNo: 2, reasonCode: 'Other', note: 'synthetic' });
      return { ...v, statusText: awaiting ? 'Returned to the HODs for correction (month closed)' : 'Returned for correction', awaiting };
    };
    const plain = hodFixed(1173, { versions: [{ versionNo: 1, payload: rej('Synthetic Defect C'), submittedBy: 7, submittedAt: `${date}T07:00:00Z` }] });
    plain.submission.status = 'Returned'; plain.statusText = 'Returned for correction'; delete plain.awaiting;
    const list = [returned(1171, { awaiting: 'hod_correction', route: 'HodResolution' }), returned(1172, { awaiting: undefined, route: undefined }), plain];
    const st = newState({ summary: () => twoRows([], []), list: u => u.searchParams.get('status') === 'Returned' && !u.searchParams.get('hodRoute') ? list : [],
      counts: () => [{ shiftCode: 'S1', status: 'Returned', count: 3 }] });
    const { context, page } = await regPage(browser, base, st, { user: 44, hash: '#view=returned' });
    try {
      await page.getByRole('heading', { name: 'Returned for correction (3)' }).waitFor({ timeout: 4000 });
      const label = 'Returned to the HODs: correct it after month-end (last corrected by Demo HOD)';
      await until(page, async () => await page.getByText(label, { exact: true }).count() === 2, 'the label on both month-end corrections');
      assert.equal(await page.locator('.chip', { hasText: 'Returned to the HODs for correction (month closed)' }).count(), 2);
      const ordinary = page.locator('li.entry', { hasText: 'Synthetic Defect C' });
      assert.equal(await ordinary.getByText(label).count(), 0, 'an ordinary return is not labelled for the HODs');
      assert.equal(await ordinary.locator('.chip').innerText(), 'Returned for correction');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** L1: the maker, or the author of any version, gets no decision buttons in the HOD queue. */
async function l1_earlier_contributor_no_actions(browser, base) {
  const v1 = by => ({ versionNo: 1, payload: rej('Synthetic Defect A'), submittedBy: by, submittedAt: `${date}T07:00:00Z` });
  const v = (no, by, defect, route) => ({ versionNo: no, payload: rej(defect), submittedBy: by, submittedAt: `${date}T1${no}:00:00Z`, note: 'synthetic', ...(route ? { route } : {}) });
  const earlier = hodFixed(1181, { versions: [v1(7), v(2, 44, 'Synthetic Defect B'), v(3, 43, 'Synthetic Defect C', 'HodResolution')] });
  const made = hodFixed(1182, { createdBy: 44, versions: [v1(44), v(2, 43, 'Synthetic Defect D', 'HodResolution')] });
  const other = hodFixed(1183);
  const st = newState({ summary: () => twoRows([], []), list: hodQueue([earlier, made, other]) });
  const { context, page } = await regPage(browser, base, st, { user: 44 });
  try {
    const sec = hodSection(page);
    await sec.waitFor({ timeout: 4000 });
    const card = n => sec.locator('li.entry').nth(n);
    await card(0).getByText('You wrote an earlier version of this booking, so another HOD approves or returns it.').waitFor({ timeout: 2000 });
    assert.equal(await card(0).getByRole('button').count(), 0, 'no actions for the author of version 2');
    await card(1).getByText('You made this booking, so another HOD approves or returns it.').waitFor({ timeout: 2000 });
    assert.equal(await card(1).getByRole('button').count(), 0, 'no actions for the maker');
    assert.equal(await card(2).getByRole('button', { name: 'Approve' }).count(), 1, 'actions for an HOD who wrote no version');
    assert.equal(await card(2).getByRole('button', { name: 'Return to the HODs for correction' }).count(), 1);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** L2: exactly 100 waiting rows are not "100+" (the HOD queue and the rework awaiting PASS/FAIL). */
async function l2_exactly_100(browser, base) {
  {
    const all = Array.from({ length: 100 }, (_, i) => hodFixed(12000 + i));
    const st = newState({ summary: () => twoRows([], []), list: hodQueue(all) });
    const { context, page } = await regPage(browser, base, st, { user: 44 });
    try {
      const sec = hodSection(page);
      await sec.waitFor({ timeout: 4000 });
      assert.equal(await sec.getByRole('heading', { level: 2 }).innerText(), 'Corrected After Month-End, Awaiting Another HOD (100)');
      assert.equal(await sec.locator('li.entry').count(), 100);
      assert.equal(await sec.getByText(/More are waiting/).count(), 0);
      assert.equal(await sec.getByRole('button', { name: 'Next' }).count(), 0);
      const read = st.reads.filter(r => r.includes('hodRoute=true')).pop();
      assert.equal(new URL('http://x' + read).searchParams.get('limit'), '101', 'one row more than a page is asked for');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    const at = i => new Date(Date.UTC(2032, 2, 2, 6, 0, 0) + i * 60000).toISOString();
    const sub = i => ({ submission: { submissionId: uuid(13000 + i), createdBy: 7, kind: 'Rework', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Approved', currentVersion: 1,
      createdAt: at(i), amendsSubmissionId: null, isReversal: false,
      versions: [{ versionNo: 1, payload: { modelId: 1, operations: 1, reworkGroup: 'G3B4', bookingPoint: '3B', operation: 'WELD', defect: 'Synthetic weld fault ' + i }, submittedBy: 7, submittedAt: at(i) }],
      decisions: [{ decision: 'Approve', decidedBy: 43, decidedAt: at(i), versionNo: 1 }] }, statusText: 'Approved', changesFromPrevious: [] });
    const all = Array.from({ length: 100 }, (_, i) => sub(i));
    const st = newState({ users: { 42: { role: 'QualityManager', name: 'Demo SI' } },
      summary: () => ({ status: 'Submitted', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], watermark: '3000', arrivedBehind: 0 }),
      list: u => u.searchParams.get('awaitingOutcome') === 'true' ? all.slice(0, Number(u.searchParams.get('limit')) || 100) : [] });
    const { context, page } = await regPage(browser, base, st, { user: 42 });
    try {
      const sec = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) });
      await sec.waitFor({ timeout: 4000 });
      assert.equal(await sec.getByRole('heading', { level: 2 }).innerText(), 'Rework Awaiting PASS/FAIL (100)');
      assert.equal(await sec.locator('li.entry').count(), 100);
      assert.equal(await sec.getByText(/More are waiting/).count(), 0);
      assert.equal(await sec.getByRole('button', { name: 'Next' }).count(), 0);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

const checks = { h1_proxy403_keeps_slot, h1_marker_refusal_clears, h1_role_change_receipt, h2_signer_change_during_lock, h3_damaged_record_blocks_and_settles,
  h3_no_weblocks_pauses_group, m1_dashboard_delayed_usage_rows, m7_hod_return_label_and_reason, l1_earlier_contributor_no_actions, l2_exactly_100 };
module.exports = async function r62(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
module.exports.helpers = { regPage, newState, approveRow, twoRows, hods, hodFixed, hodQueue, hodSection, slots, toastText, rowOpen, signIn, signOut, pendingText, SLOT, ARCHIVE };
// R63: run alone (node tools/register/e2e/r62_workflow.js) with the loopback runner of r63_workflow.js
if (require.main === module) require('./r63_workflow').standalone(module.exports, 'r62_workflow').catch(e => { console.error(e); process.exitCode = 1; });
