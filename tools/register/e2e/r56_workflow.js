// R56 (Astra's review of R55): the register UI with synthetic loopback API answers (no database). Every name, model and figure is
// synthetic. Each check fails on the R55 screens and passes on R56:
//   signedContents  H1  the verifier and the HOD see the contents of the version they sign (a production count of 247, not "× 1")
//   rebook          H2  a booking on the wrong shift is booked again at the right one (new linked entry, values kept)
//   adjustments     H3  amendments/reversals awaiting the HOD are shown apart from the approved figure
//   amendmentQueue  H4  the HOD's amendment queue is selected by the server, so 1000 older bookings cannot hide it
//   machineKept     M1  a one-level correction of a machine-attributed PT reject keeps its machine
//   filterReset     M2  a model filter left from another day is dropped when that model is not in the new summary
//   correctionToast L1  with two-level review a correction is "sent for verification"
'use strict';
const assert = require('node:assert/strict');

const date = '2031-06-02', other = '2031-06-03';
const shifts = [['S1', '06:00:00'], ['S2', '18:00:00']].map(([shiftCode, startTime]) => ({ shiftCode, startTime }));
const models = [1, 2].map(id => ({ id, modelName: 'SYN-MODEL-' + 'AB'[id - 1], isActive: true, dies: [{ id: 10 + id, cavityNo: 'C1', isActive: true }] }));
const shops = [{ id: 2, code: 'MC', name: 'Machine Shop (synthetic)' }];
const people = [{ id: 42, displayName: 'Demo SI' }, { id: 43, displayName: 'Demo HOD' }, { id: 7, displayName: 'Demo PE-1' }, { id: 8, displayName: 'Demo SI-2' }];
const mc = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Production', 'Rejection', 'Rework'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
const pt = { code: 'PT-SYN', name: 'Pre-treatment', shopId: 2, stage: 'PT', kinds: ['Rejection'], machines: [] };
const shot = async (page, name) => { if (process.env.R56_SHOTS) await page.screenshot({ path: require('node:path').join(process.env.R56_SHOTS, name + '.jpg'), type: 'jpeg', quality: 80, fullPage: true }); };
const ctxOpts = () => ({ serviceWorkers: 'block', viewport: { width: 1280, height: 800 }, deviceScaleFactor: process.env.R56_SHOTS ? 2 : 1 });
const until = async (page, test, what, ms = 8000) => {
  for (let t = 0; t < ms; t += 50) { if (await test()) return; await page.waitForTimeout(50); }
  assert.fail('timed out waiting for ' + what);
};
const uuid = n => `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`;

/** A summary entry as the server sends it (ReviewEntry). */
const entry = (n, status, payload, extra = {}) => Object.assign({ submissionId: uuid(n), version: 1, status,
  statusText: status === 'Verified' ? 'Verified (correct entry), awaiting approval' : 'Pending For Verification', createdAt: `${date}T07:${String(n % 60).padStart(2, '0')}:00Z`,
  createdBy: 7, makerName: 'Demo PE-1', stationCode: mc.code, machineId: payload.machineId || null, quantity: payload.quantity || 1, castingDate: null,
  verifiedBy: status === 'Verified' ? 8 : null, verifierName: status === 'Verified' ? 'Demo SI-2' : null, returnReason: null, returnNote: null, versions: 1, payload }, extra);
const group = (key, kind, modelId, defect, status, list, day = date) => ({ key, shopId: 2, stationCode: mc.code, productionDate: day, shiftCode: 'S1', kind, modelId, defect, category: kind === 'Rejection' ? 'MR' : null,
  status, quantity: list.reduce((a, e) => a + e.quantity, 0), unit: kind === 'Rejection' ? 'wheels' : 'entries', entries: list });

async function reviewerPage(browser, base, st, role, userId, routes = {}) {
  const context = await browser.newContext(ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  await page.addInitScript(id => sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: id, token: 'synthetic', role: 'Supervisor', gen: '0' })), userId);
  st.decisions = []; st.reads = [];
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
    st.reads.push(p + url.search);
    if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: date, currentShift: 'S1', shifts }, context: {
      userId, displayName: 'Synthetic ' + role, registerRole: role, synthetic: true, stations: [], openShift: null, shops, alternates: [], shopMachines: [{ id: 1, shopId: 2, code: 'SYN-M1', name: 'Synthetic machine 1', stationCode: mc.code, isActive: true }], people, approvalLevels: 2 } } });
    if (p.endsWith('/models')) return route.fulfill({ json: models });
    if (p.endsWith('/review/summary') && routes.summary) return route.fulfill({ json: routes.summary(url) });
    if (p.endsWith('/submissions/counts') && routes.counts) return route.fulfill({ json: routes.counts(url) });
    if (p.endsWith('/submissions') && method === 'GET' && routes.list) return route.fulfill({ json: routes.list(url) });
    if (p.endsWith('/decision') && method === 'POST') { st.decisions.push({ id: p.split('/').slice(-2)[0], ...route.request().postDataJSON() }); return route.fulfill({ json: {} }); }
    if (p.endsWith('/reports/morning') && routes.morning) return route.fulfill({ json: routes.morning });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  return { context, page };
}

const production = { machineId: 1, produced: 247, modelId: 1, dieId: 11, noRejectsConfirmed: true };
const prodSummary = status => ({ status, twoLevel: true, entries: 1, truncated: false, total: 1,
  groups: [group('p1', 'Production', 1, null, status, [entry(40, status, production, { quantity: 1 })])] });

/** H1: the drill-down and the decision dialogs show the signed version's contents. */
async function signedContents(browser, base) {
  for (const [role, status, button] of [['QualityManager', 'Submitted', 'Wrong Entry'], ['PlantQualityManager', 'Verified', 'Approve']]) {
    const st = { errors: [] };
    const { context, page } = await reviewerPage(browser, base, st, role, 42, { summary: u => prodSummary(u.searchParams.get('status')) });
    try {
      await page.locator('table.summary > tbody > tr').nth(0).getByRole('button', { name: 'Open' }).click();
      const card = page.locator('tr.drill li.entry').nth(0);
      await card.waitFor();
      const text = await card.innerText();
      assert.match(text, /Production · SYN-M1: 247/, `${role}: the count itself is shown, not "× 1": ${text}`);
      assert.match(text, /Model SYN-MODEL-A, die C1/);
      assert.match(text, /No rejects on this machine this shift \(confirmed\)/);
      assert.doesNotMatch(text, /Production count × 1/);
      await shot(page, `r56_${status === 'Verified' ? 'hod' : 'verifier'}_signed_contents`);
      await card.getByRole('button', { name: button, exact: true }).click();
      const dlg = page.locator('#dlg');
      await dlg.getByText('Production · SYN-M1: 247').waitFor();
      assert.match(await dlg.innerText(), /Version 1, booked by Demo PE-1/);
      if (status === 'Verified') await shot(page, 'r56_hod_approve_dialog_contents');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M2: Model A chosen on one day; the next day has only Model B bookings: the filter is dropped, not left hiding them. */
async function filterReset(browser, base) {
  const st = { errors: [] };
  const rej = (n, model, defect) => entry(n, 'Submitted', { modelId: model, defect, category: 'MR', quantity: 1, machineId: 1, detectionStage: 'MC', sourceStage: 'MC' });
  const summary = u => u.searchParams.get('from') === other
    ? { status: 'Submitted', twoLevel: true, entries: 2, truncated: false, total: 2, groups: [group('b', 'Rejection', 2, 'Synthetic Defect B', 'Submitted', [rej(51, 2, 'Synthetic Defect B'), rej(52, 2, 'Synthetic Defect B')], other)] }
    : { status: 'Submitted', twoLevel: true, entries: 1, truncated: false, total: 1, groups: [group('a', 'Rejection', 1, 'Synthetic Defect A', 'Submitted', [rej(50, 1, 'Synthetic Defect A')])] };
  const { context, page } = await reviewerPage(browser, base, st, 'QualityManager', 42, { summary });
  try {
    await page.getByRole('heading', { name: /Bookings to verify \(1\)/i }).waitFor();
    await page.getByLabel('Model').selectOption({ label: 'SYN-MODEL-A' });
    await page.getByLabel('Defect').selectOption({ label: 'Synthetic Defect A' });
    await page.getByLabel('To', { exact: true }).fill(other);
    await page.getByLabel('From', { exact: true }).fill(other);
    await page.getByRole('heading', { name: /Bookings to verify \(2\)/i }).waitFor({ timeout: 4000 }).catch(async () =>
      assert.fail('after the day changed: ' + await page.getByRole('heading', { name: /Bookings to verify/i }).innerText()));
    assert.equal(await page.getByLabel('Model').inputValue(), '', 'the selector shows "All models" and the list agrees');
    assert.equal(await page.getByLabel('Defect').inputValue(), '');
    assert.equal(await page.locator('table.summary > tbody > tr').count(), 1);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H4: 1000 older ordinary bookings await review; the amendment is still found (selected by the server) and counted. */
async function amendmentQueue(browser, base) {
  const st = { errors: [] };
  const ordinary = Array.from({ length: 1000 }, (_, i) => ({ submission: { submissionId: uuid(1000 + i), createdBy: 7, kind: 'Rejection', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1',
    status: 'Submitted', currentVersion: 1, createdAt: `${date}T06:00:00Z`, versions: [{ versionNo: 1, payload: { machineId: 1, category: 'MR', defect: 'Synthetic Defect A', quantity: 1 }, submittedBy: 7, submittedAt: `${date}T06:00:00Z` }], decisions: [] }, statusText: 'Pending For Verification', changesFromPrevious: [] }));
  const amendment = { submission: { submissionId: uuid(9001), createdBy: 8, kind: 'Rejection', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${date}T15:00:00Z`, amendsSubmissionId: uuid(77), isReversal: false, reason: 'recount (synthetic)',
    versions: [{ versionNo: 1, payload: { machineId: 1, modelId: 1, category: 'MR', defect: 'Synthetic Defect A', quantity: 3, detectionStage: 'MC', sourceStage: 'MC' }, submittedBy: 8, submittedAt: `${date}T15:00:00Z` }], decisions: [] },
    statusText: 'Awaiting approval', changesFromPrevious: [] };
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, {
    summary: () => ({ status: 'Verified', twoLevel: true, entries: 0, truncated: false, total: 0, groups: [] }),
    list: u => u.searchParams.get('amendments') === 'true' ? [amendment] : ordinary,
    counts: u => u.searchParams.get('amendments') === 'true' ? [{ shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', count: 1 }] : [{ shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', count: 1001 }],
  });
  try {
    await page.getByRole('heading', { name: 'Amendments and reversals to approve (1)' }).waitFor({ timeout: 20000 });
    assert.ok(st.reads.some(r => r.includes('/submissions?') && r.includes('amendments=true')), 'the amendments are selected by the server');
    await page.getByText('Amends a posted entry. Reason: recount (synthetic). The plant QM approves it.').waitFor();
    await shot(page, 'r56_hod_amendment_queue');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H3: two adjustments await the HOD; the approved figure is unchanged and the adjustments are named apart. */
async function adjustments(browser, base) {
  const st = { errors: [] };
  const morning = { date: '2031-06-01', source: 'Register', provisional: false, rates: [{ rate: 'CR', value: 0.01, numerator: 1, denominator: 100, working: 'synthetic' }],
    openShifts: [], topDefects: [], awaitingApproval: 0, returned: 0, leakage: [], reworkOperations: {},
    figures: { rejectedApproved: 4, rejectedAwaitingSignOff: 1, warmUpApproved: 0, settingApproved: 0, reworkOperationsApproved: 0, rcmOperationsApproved: 0, awaitingVerification: 1, awaitingApproval: 0, returned: 0, twoLevel: true, adjustmentsAwaitingApproval: 2 } };
  const { context, page } = await reviewerPage(browser, base, st, 'Management', 50, { morning });
  try {
    const card = page.locator('section', { has: page.getByRole('heading', { name: 'The three figures' }) });
    await card.waitFor();
    assert.match(await card.locator('.kpi').nth(0).innerText(), /4[\s\S]*Total rejection, approved \(wheels\)/);
    assert.match(await card.locator('.kpi').nth(2).innerText(), /3[\s\S]*Entries pending \(bookings\)/);   // 1 to verify + 2 adjustments
    await card.getByText('2 amendments or reversals await HOD approval; the approved figure changes when they are approved.').waitFor({ timeout: 3000 });
    await shot(page, 'r56_management_adjustments_apart');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The maker's screen with one returned booking. */
async function makerPage(browser, base, st, { station, levels, payload, reason }) {
  const context = await browser.newContext(ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  await page.addInitScript(() => sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: 7, token: 'synthetic', role: 'Inspector', gen: '0' })));
  const returned = { submission: { submissionId: uuid(500), createdBy: 7, kind: 'Rejection', stationCode: station.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Returned', currentVersion: 1,
    createdAt: `${date}T07:10:00Z`, versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${date}T07:10:00Z` }],
    decisions: [{ decision: 'Return', decidedBy: 42, decidedAt: `${date}T08:05:00Z`, versionNo: 1, reasonCode: reason, note: null }] }, statusText: 'Returned', changesFromPrevious: [] };
  st.posts = [];
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
    if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: date, currentShift: 'S1', shifts }, context: {
      userId: 7, displayName: 'Demo PE-1', registerRole: 'Operator', synthetic: true, stations: [station], people, approvalLevels: levels,
      openShift: { id: 'stint-r56', stationCode: station.code, productionDate: date, shiftCode: 'S1', startedAt: date + 'T06:00:00Z', machineIds: station.machines.map(m => m.id) } } } });
    if (p.endsWith('/models')) return route.fulfill({ json: models });
    // R58: the target station's machines on the booking's day and shift (here: the station's own list)
    if (/\/stations\/[^/]+\/machines$/.test(p)) return route.fulfill({ json: station.machines });
    if (p.endsWith('/catalogue')) return route.fulfill({ json: { [station.code]: [{ category: payload.category, name: payload.defect, stage: station.stage, sourceSheet: 'SYN' }] } });
    if (method === 'POST' && (p.endsWith('/versions') || p.endsWith('/rebook'))) {
      const body = route.request().postDataJSON(); st.posts.push({ path: p, body });
      // R57: a rebook's receipt is the new entry at the place booked (the toast is built from it)
      // R58 (Astra R57 H2): and it carries what was booked (first version's values and note), which the tablet checks
      const at = p.endsWith('/rebook') ? { submissionId: body.submissionId, stationCode: body.stationCode, productionDate: body.productionDate, shiftCode: body.shiftCode, currentVersion: 1,
        versions: [{ versionNo: 1, payload: body.payload, submittedBy: returned.submission.createdBy, submittedAt: date + 'T09:00:00Z', note: body.note || null }], decisions: [] } : {};
      return route.fulfill({ json: { submission: Object.assign({}, returned.submission, { status: 'Submitted' }, at), statusText: 'Pending For Verification' } });
    }
    if (p.endsWith('/submissions') && method === 'GET') return route.fulfill({ json: [returned] });
    if (p.endsWith('/handover')) return route.fulfill({ json: { status: 'Open', exceptions: [], machines: [], unsynced: 0 } });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  return { context, page };
}

const mcReject = { machineId: 1, modelId: 1, category: 'MR', defect: 'Synthetic Defect A', quantity: 4, detectionStage: 'MC', sourceStage: 'MC' };

/** H2: "Wrong date or shift": the maker books it again on shift S2; the values are kept.
 *  R57: the place is chosen first, then the target station's form opens (here the same station, so every value is kept); a retry
 *  under the same number is now sent only for a request that got no answer (r57_workflow.js rebookLost). */
async function rebook(browser, base) {
  const st = { errors: [] };
  const { context, page } = await makerPage(browser, base, st, { station: mc, levels: 2, payload: mcReject, reason: 'WrongDateShift' });
  try {
    await page.getByText('Returned by Demo SI: Wrong date or shift').waitFor();
    const btn = page.getByRole('button', { name: 'Wrong station, day or shift?' });
    await btn.waitFor({ timeout: 3000 });
    await btn.click();
    const dlg = page.locator('#dlg');
    await dlg.getByText('Reject · Machining defect (MR): Synthetic Defect A × 4').waitFor();
    await dlg.getByRole('button', { name: 'Next' }).click();
    await dlg.getByText('The station, day and shift are unchanged. Use Correct to change the values.').waitFor();
    await dlg.getByLabel('Shift').selectOption('S2');
    await shot(page, 'r56_maker_rebook_dialog');
    await dlg.getByRole('button', { name: 'Next' }).click();
    const form = page.locator('#app form');
    await form.getByLabel('Note (optional)').fill('punched on the wrong shift');
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 1, 'the rebook request');
    const { path, body } = st.posts[0];
    assert.match(path, new RegExp(`/submissions/${uuid(500)}/rebook$`));
    assert.deepEqual([body.stationCode, body.productionDate, body.shiftCode, body.expectedVersion, body.note], [mc.code, date, 'S2', 1, 'punched on the wrong shift']);
    assert.deepEqual(body.payload, { ...mcReject, bookingPoint: '3A' }, 'the values are kept as booked (R59: the booking point of the stage and category is recorded)');
    assert.match(body.submissionId, /^[0-9a-f-]{36}$/); assert.notEqual(body.submissionId, uuid(500));
    await page.getByText(/Booked again at MC-SYN · .* · shift S2\. It goes to verification\./).waitFor();
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M1: one-level review, a PT reject booked against a machine: the correction keeps the machine. */
async function machineKept(browser, base) {
  const st = { errors: [] };
  const ptReject = { machineId: 1, modelId: 1, dieId: 11, category: 'CRAM', defect: 'Synthetic PT Defect', quantity: 1, detectionStage: 'PT', sourceStage: 'GDC', castingDate: '2031-05-30', castingShift: 'S2' };
  const { context, page } = await makerPage(browser, base, st, { station: pt, levels: 1, payload: ptReject, reason: 'WrongQuantity' });
  try {
    await page.getByRole('button', { name: 'Correct', exact: true }).click();
    const form = page.locator('#app form');
    await form.locator('input[name="quantity"]').fill('2');
    await form.getByRole('button', { name: 'Send correction' }).click();
    await until(page, () => st.posts.length === 1, 'the correction');
    assert.equal(st.posts[0].body.payload.machineId, 1, 'the machine the reject was booked against is kept: ' + JSON.stringify(st.posts[0].body.payload));
    assert.equal(st.posts[0].body.payload.quantity, 2);
    await page.getByText('Correction sent for approval.').waitFor();   // one level: approval is next
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** L1: with two-level review an ordinary booking's correction goes back to the verifier. */
async function correctionToast(browser, base) {
  const st = { errors: [] };
  const { context, page } = await makerPage(browser, base, st, { station: mc, levels: 2, payload: mcReject, reason: 'WrongQuantity' });
  try {
    await page.getByRole('button', { name: 'Correct', exact: true }).click();
    const form = page.locator('#app form');
    await form.locator('input[name="quantity"]').fill('3');
    await form.getByRole('button', { name: 'Send correction' }).click();
    await until(page, () => st.posts.length === 1, 'the correction');
    await page.getByText('Correction sent for verification.').waitFor({ timeout: 3000 });
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { signedContents, rebook, adjustments, amendmentQueue, machineKept, filterReset, correctionToast };
module.exports = async function r56(browser, base) {
  for (const f of Object.values(checks)) await f(browser, base);
};
module.exports.checks = checks;
