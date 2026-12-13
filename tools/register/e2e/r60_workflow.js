// R60 (Astra's review of R59 revised): the group decision on the reviewer's screen, with synthetic loopback API answers (no
// database). Every name, model and figure is synthetic. groupBatches, groupPending and outcomeList fail on the R59 screens and pass
// on R60; groupRefused held on R59 too and guards that R60 does not keep a refused group pending:
//   groupBatches   a row of 205 bookings is offered as an explicit batch of 200 with "5 remain"; the group sent holds 200
//   groupPending   the server's answer is a 503 (the group may be recorded): the screen says confirmation is pending (never
//                  "nothing was decided"), keeps the group number and list on the tablet across a reload, and sends the same
//                  group again before any other decision; the replayed answer confirms it and clears it
//   groupRefused   a 409 refusal is an answer: nothing was decided, and nothing stays pending
//   outcomeList    the Section Incharge sees approved rework still waiting for PASS/FAIL and records it from that list
'use strict';
const assert = require('node:assert/strict');
const { helpers: H } = require('./r58_workflow.js');
const { reviewerPage, uuid, date, until, summaryEntry, group, rej, mc } = H;

const shot = async (page, name) => { if (process.env.R60_SHOTS) await page.evaluate(() => window.scrollTo(0, 0)).then(() => page.screenshot({ path: require('node:path').join(process.env.R60_SHOTS, name + '.jpg'), type: 'jpeg', quality: 80, fullPage: true })); };
const summaryOf = list => ({ status: 'Verified', twoLevel: true, entries: list.length, truncated: false, total: list.length, before: 0, groups: [group('a', 'Synthetic Defect A', list)], watermark: '3000', arrivedBehind: 0 });
// R61 (Astra R60 H1): a receipt names its group, decision and frozen membership as recorded (DecisionGroup.MembersOf: "id:version",
// sorted by entry id, joined with ","); the tablet settles a pending group only on a receipt for exactly that group
const membersOf = items => items.map(i => `${i.submissionId.toLowerCase()}:${i.version}`).sort().join(',');
// R63 (Astra R62 H2): an in-scope receipt lists the group's entries (SubmissionViews), exactly the members; the tablet checks them
// R64 (Astra R63 H3): each entry's history holds the group's decision on the member's version (the tablet checks it)
// R65 (Astra R64 H2): each entry's decision is the signer's (decidedBy) and carries the group's note as the server writes it
// (RegisterService.GroupNote: "Group <32 hex> (<n> entry|entries)"); the tablet accepts a receipt only with both
const groupNote = (groupId, n) => `Group ${String(groupId).toLowerCase().replace(/-/g, '')} (${n} ${n === 1 ? 'entry' : 'entries'})`;
const entryOf = (i, decision, g = {}) => ({ submission: { submissionId: i.submissionId, currentVersion: i.version, status: decision === 'Verify' ? 'Verified' : 'Approved',
  decisions: [{ versionNo: i.version, decision, decidedBy: g.by || 43, decidedAt: '2032-03-02T09:00:00Z', note: g.groupId ? groupNote(g.groupId, g.count) : null }] }, statusText: 'Synthetic', changesFromPrevious: [], effective: null });
// R67 (Astra R66 M1): every group receipt carries its signer and the digest of the request it records (DecisionGroup.Digest): SHA-256
// of "<group number, 32 lower-case hex>\n<decision>\n<members>\n<the note as written on every member>\n<signer>"
const writtenNote = (groupId, n, note) => groupNote(groupId, n) + (typeof note === 'string' && note.trim() ? ': ' + note.trim() : '');
const digestOf = (groupId, decision, members, written, by) => require('node:crypto').createHash('sha256')
  .update(`${String(groupId).toLowerCase().replace(/-/g, '')}\n${decision}\n${members}\n${written}\n${by}`, 'utf8').digest('hex');
/** the receipt `r` signed by `by` for the request with its own `note` (the count from r.members) */
const signed = (r, by = 43, note = null) => ({ ...r, decidedBy: by,
  digest: digestOf(r.groupId, r.decision, r.members, writtenNote(r.groupId, String(r.members || '').split(',').filter(Boolean).length, note), by) });
const receiptFor = (b, replayed = false, by = 43) => signed({ groupId: b.groupId, decision: b.decision, replayed, entries: b.items.map(i => entryOf(i, b.decision, { groupId: b.groupId, count: b.items.length, by })), members: membersOf(b.items) }, by, b.note);
const pendingKeys = page => page.evaluate(() => Object.keys(localStorage).filter(k => k.startsWith('qr-reg-group-pending:')));
/** Routes the group decision; each answer comes from `answer(body, n)` ({status, json}); every request body is kept. */
async function routeGroup(page, st, answer) {
  st.groups = [];
  await page.route('**/api/register/decisions/group', async route => {
    const body = JSON.parse(route.request().postData() || '{}');
    st.groups.push(body);
    const a = await answer(body, st.groups.length);
    return route.fulfill({ status: a.status || 200, json: a.json ?? {} });
  });
  st.singles = [];
  await page.route('**/api/register/submissions/*/decision', async route => { st.singles.push(JSON.parse(route.request().postData() || '{}')); return route.fulfill({ json: {} }); });
}

async function groupBatches(browser, base) {
  const st = { errors: [] };
  const list = Array.from({ length: 205 }, (_, i) => summaryEntry(100 + i, rej('Synthetic Defect A')));
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary: () => summaryOf(list) });
  try {
    await routeGroup(page, st, b => ({ json: receiptFor(b) }));
    await page.getByRole('button', { name: 'Open' }).click();
    const btn = page.getByRole('button', { name: 'Approve the next 200 bookings' });
    await btn.waitFor({ timeout: 4000 });
    assert.equal(await page.getByRole('button', { name: /^Approve all/ }).count(), 0, 'no button offers more than 200');
    await page.getByText('This row has 205 bookings to decide; one group takes at most 200. 5 remain after this batch: open the row again for the next batch.').waitFor({ timeout: 2000 });
    await shot(page, 'r60_hod_group_batch_of_200');
    await btn.click();
    await page.locator('#dlgOk').click();
    await until(page, () => st.groups.length === 1, 'the group');
    assert.equal(st.groups[0].items.length, 200);
    assert.deepEqual(st.groups[0].items.map(i => i.submissionId), list.slice(0, 200).map(e => e.submissionId), 'the oldest 200, as listed');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function groupPending(browser, base) {
  const st = { errors: [] };
  const list = [summaryEntry(301, rej('Synthetic Defect A')), summaryEntry(302, rej('Synthetic Defect A'))];
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary: () => summaryOf(list) });
  try {
    // first send: the server recorded it but the answer is a 503; the second send is answered from the record (replayed)
    await routeGroup(page, st, (b, n) => n === 1 ? { status: 503, json: { title: 'Synthetic gateway failure' } } : { json: receiptFor(b, true) });
    await page.getByRole('button', { name: 'Open' }).click();
    await page.getByRole('button', { name: 'Approve all 2 bookings' }).click();
    await page.locator('#dlgOk').click();
    await until(page, () => st.groups.length === 1, 'the first send');
    await page.getByText(/^Confirmation pending: approval of a group of 2 bookings was sent at/).waitFor({ timeout: 4000 });
    assert.equal(await page.getByText(/Nothing was decided/).count(), 0, 'a 503 is never read as "nothing was decided"');
    assert.equal((await pendingKeys(page)).length, 1, 'the group is kept on the tablet');
    await shot(page, 'r60_hod_group_confirmation_pending');

    // a reload keeps it; a single decision first sends the SAME group again (never a new number), and the replay confirms it
    await page.reload();
    await page.getByRole('button', { name: 'Check the pending group' }).waitFor({ timeout: 4000 });
    await page.getByRole('button', { name: 'Open' }).click();
    await page.getByRole('button', { name: 'Approve', exact: true }).first().click();
    await until(page, () => st.groups.length === 2, 'the same group again');
    assert.equal(st.singles.length, 0, 'no other decision before the group is confirmed');
    assert.equal(st.groups[1].groupId, st.groups[0].groupId);
    assert.deepEqual(st.groups[1].items, st.groups[0].items);
    await page.getByText('Confirmed: this group of 2 bookings had been recorded.').waitFor({ timeout: 4000 });
    assert.equal((await pendingKeys(page)).length, 0, 'confirmed: no longer pending');
    assert.equal(await page.getByRole('button', { name: 'Check the pending group' }).count(), 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function groupRefused(browser, base) {
  const st = { errors: [] };
  const list = [summaryEntry(401, rej('Synthetic Defect A')), summaryEntry(402, rej('Synthetic Defect A'))];
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary: () => summaryOf(list) });
  try {
    // R62 (Astra R61 H1): the register's refusal carries its group number among its values ("group:<id>"), which makes it definitive
    await routeGroup(page, st, b => ({ status: 409, json: { code: 'stale_version', title: 'Nothing was decided: entry 2 of 2 changed.', args: ['group:' + b.groupId] } }));
    await page.getByRole('button', { name: 'Open' }).click();
    await page.getByRole('button', { name: 'Approve all 2 bookings' }).click();
    await page.locator('#dlgOk').click();
    await until(page, () => st.groups.length === 1, 'the group');
    await page.getByText(/^Nothing was decided: a booking in this row changed/).waitFor({ timeout: 4000 });
    assert.equal((await pendingKeys(page)).length, 0, 'a refusal is an answer: nothing stays pending');
    assert.equal(await page.getByText(/Confirmation pending/).count(), 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function outcomeList(browser, base) {
  const st = { errors: [] };
  const sub = { submission: { submissionId: uuid(501), createdBy: 7, kind: 'Rework', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Approved', currentVersion: 1,
    createdAt: `${date}T07:00:00Z`, amendsSubmissionId: null, isReversal: false,
    versions: [{ versionNo: 1, payload: { modelId: 1, operations: 2, reworkStage: 'G3B4', bookingPoint: '3B', reworkOperation: 'WELD', defect: 'Synthetic weld fault' }, submittedBy: 7, submittedAt: `${date}T07:00:00Z` }],
    decisions: [{ decision: 'Verify', decidedBy: 44, decidedAt: `${date}T08:00:00Z`, versionNo: 1 }, { decision: 'Approve', decidedBy: 43, decidedAt: `${date}T09:00:00Z`, versionNo: 1 }] }, statusText: 'Approved', changesFromPrevious: [] };
  const { context, page } = await reviewerPage(browser, base, st, 'QualityManager', 42, {
    summary: () => ({ status: 'Submitted', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], watermark: '3000', arrivedBehind: 0 }),
    list: u => u.searchParams.get('awaitingOutcome') === 'true' ? [sub] : [] });
  try {
    await routeGroup(page, st, () => ({ json: {} }));
    const sec = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) });
    await sec.waitFor({ timeout: 4000 });
    assert.match(await sec.innerText(), /Approved/);
    await shot(page, 'r60_si_rework_awaiting_outcome');
    await sec.getByRole('button', { name: 'Rework PASS' }).click();
    await page.locator('#dlgOk').click();
    await until(page, () => st.singles.length === 1, 'the result');
    assert.equal(st.singles[0].decision, 'ReworkPass');
    assert.equal(st.singles[0].version, 1);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { groupBatches, groupPending, groupRefused, outcomeList };
module.exports = async function r60(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
module.exports.helpers = { membersOf, receiptFor, entryOf, groupNote, pendingKeys, routeGroup, summaryOf, digestOf, writtenNote, signed };
// R63: run alone (node tools/register/e2e/r60_workflow.js) with the loopback runner of r63_workflow.js
if (require.main === module) require('./r63_workflow').standalone(module.exports, 'r60_workflow').catch(e => { console.error(e); process.exitCode = 1; });
