// R55: the plant's two-level review on the real register UI, with synthetic loopback API answers (no database).
// Maker (Process Engineer) -> Verifier (Section Incharge: Correct Entry / Wrong Entry with a reason) -> Approver (HOD), and the
// three figures for management. Every name, model and figure here is synthetic.
'use strict';
const assert = require('node:assert/strict');

const date = '2031-06-02';
const shifts = [['S1', '06:00:00'], ['S2', '18:00:00']].map(([shiftCode, startTime]) => ({ shiftCode, startTime }));
const models = [1, 2].map(id => ({ id, modelName: 'SYN-MODEL-' + 'AB'[id - 1], isActive: true, dies: [{ id: 10 + id, cavityNo: 'C1', isActive: true }] }));
const shops = [{ id: 2, code: 'MC', name: 'Machine Shop (synthetic)' }];
const people = [{ id: 42, displayName: 'Demo SI' }, { id: 43, displayName: 'Demo HOD' }, { id: 7, displayName: 'Demo PE-1' }, { id: 8, displayName: 'Demo SI-2' }];
const station = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Production', 'Rejection', 'Rework'],
  machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
// R55_SHOTS=<directory>: also saves the screens of the two-level review (synthetic data only) for the round's evidence
const shot = async (page, name) => { if (process.env.R55_SHOTS) await page.screenshot({ path: require('node:path').join(process.env.R55_SHOTS, name + '.jpg'), type: 'jpeg', quality: 80, fullPage: true }); };
const ctxOpts = () => ({ serviceWorkers: 'block', viewport: { width: 1280, height: 800 }, deviceScaleFactor: process.env.R55_SHOTS ? 2 : 1 });
const until = async (page, test, what, ms = 8000) => {
  for (let t = 0; t < ms; t += 50) { if (await test()) return; await page.waitForTimeout(50); }
  assert.fail('timed out waiting for ' + what);
};

/** Ten synthetic bookings of one defect, one model, one shift (the plant's example), plus one of another model. */
function summary(status, verifiedBy) {
  const entry = (n, model, qty) => ({ submissionId: `00000000-0000-4000-8000-0000000000${String(n).padStart(2, '0')}`, version: 1, status,
    statusText: status === 'Verified' ? 'Verified (correct entry), awaiting approval' : 'Pending For Verification', createdAt: `${date}T07:${String(n).padStart(2, '0')}:00Z`,
    createdBy: 7, makerName: 'Demo PE-1', stationCode: station.code, machineId: 1, quantity: qty, castingDate: null,
    verifiedBy: status === 'Verified' ? (n === 15 ? 42 : verifiedBy) : null, verifierName: status === 'Verified' ? (n === 15 ? 'Demo SI' : 'Demo SI-2') : null,
    returnReason: null, returnNote: null, versions: 1, payload: { modelId: model, defect: 'Synthetic Defect A', category: 'MR', quantity: qty, machineId: 1, detectionStage: 'MC', sourceStage: 'MC' } });
  const ten = Array.from({ length: 10 }, (_, i) => entry(15 + i, 1, 1));
  const group = (key, modelId, defect, list) => ({ key, shopId: 2, stationCode: station.code, productionDate: date, shiftCode: 'S1', kind: 'Rejection', modelId, defect, category: 'MR',
    status, quantity: list.reduce((a, e) => a + e.quantity, 0), unit: 'wheels', entries: list });
  return { status, twoLevel: true, entries: 11, truncated: false,
    groups: [group('g1', 1, 'Synthetic Defect A', ten), group('g2', 2, 'Synthetic Defect B', [Object.assign(entry(30, 2, 3), { payload: { modelId: 2, defect: 'Synthetic Defect B', quantity: 3 } })])] };
}

async function reviewerPage(browser, base, st, role, userId) {
  const context = await browser.newContext(ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  await page.addInitScript(id => sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: id, token: 'synthetic', role: 'Supervisor', gen: '0' })), userId);
  st.decisions = []; st.summaryReads = [];
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
    if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: date, currentShift: 'S1', shifts }, context: {
      userId, displayName: 'Synthetic ' + role, registerRole: role, synthetic: true, stations: [], openShift: null, shops, alternates: [], shopMachines: [{ id: 1, shopId: 2, code: 'SYN-M1', name: 'Synthetic machine 1', stationCode: station.code, isActive: true }], people, approvalLevels: 2 } } });
    if (p.endsWith('/models')) return route.fulfill({ json: models });
    if (p.endsWith('/review/summary')) { st.summaryReads.push(url.searchParams.get('status')); return route.fulfill({ json: summary(url.searchParams.get('status'), 8) }); }
    if (p.endsWith('/decision') && method === 'POST') { st.decisions.push({ id: p.split('/').slice(-2)[0], ...route.request().postDataJSON() }); return route.fulfill({ json: {} }); }
    if (p.endsWith('/reports/morning')) return route.fulfill({ json: st.morning });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  return { context, page };
}

/** The verifier sees ten bookings as ONE row, filters, opens it and decides each booking on its own. */
async function verifier(browser, base) {
  const st = { errors: [] };
  const { context, page } = await reviewerPage(browser, base, st, 'QualityManager', 42);
  try {
    await page.getByRole('heading', { name: /Bookings to verify \(11\)/i }).waitFor();
    assert.equal(st.summaryReads[0], 'Submitted', 'the verifier starts on bookings awaiting verification');
    assert.match(await page.locator('#who').innerText(), /Section Incharge \(verifier\)/);
    const rows = page.locator('table.summary > tbody > tr');
    assert.equal(await rows.count(), 2, 'ten bookings of one defect make one row');
    assert.match(await rows.nth(0).innerText(), /SYN-MODEL-A[\s\S]*Synthetic Defect A[\s\S]*10 wheels[\s\S]*10/);
    // filters: model and defect
    await page.getByLabel('Model').selectOption({ label: 'SYN-MODEL-B' });
    assert.equal(await rows.count(), 1); assert.match(await rows.nth(0).innerText(), /SYN-MODEL-B/);
    await page.getByLabel('Model').selectOption({ label: 'All models' });
    await page.getByLabel('Defect').selectOption({ label: 'Synthetic Defect A' });
    assert.equal(await rows.count(), 1);
    // drill-down: ten separate bookings
    await rows.nth(0).getByRole('button', { name: 'Open' }).click();
    const cards = page.locator('tr.drill li.entry');
    assert.equal(await cards.count(), 10);
    // the opened row spans the whole table (the bookings are laid out across it, not squeezed under the date)
    assert.equal(await page.locator('tr.drill > td').evaluate(td => td.colSpan), 9);   // R59: nine columns with the booking point
    await shot(page, 'r55_verifier_summary_drilldown');
    // Correct Entry on booking #15
    await cards.nth(0).getByRole('button', { name: 'Correct Entry' }).click();
    await until(page, () => st.decisions.length === 1, 'the Verify decision');
    assert.deepEqual([st.decisions[0].decision, st.decisions[0].version, st.decisions[0].reasonCode], ['Verify', 1, null]);
    assert.match(st.decisions[0].id, /15$/);
    // Wrong Entry on booking #19: a reason is required, Other needs a note
    await page.getByRole('heading', { name: /Bookings to verify/i }).waitFor();
    // after a decision the list is read again with the filters and the open row kept: the reviewer carries on with the next booking
    assert.equal(await page.getByLabel('Defect').inputValue(), 'Synthetic Defect A');
    await page.locator('table.summary > tbody > tr').nth(0).getByRole('button', { name: 'Close' }).waitFor();
    await page.locator('tr.drill li.entry').nth(4).getByRole('button', { name: 'Wrong Entry' }).click();
    const dlg = page.locator('#dlg');
    await dlg.getByRole('button', { name: 'Return to the maker' }).click();
    await dlg.getByText('Choose the reason.').waitFor();
    await dlg.getByLabel('What is wrong?').selectOption('Other');
    await dlg.getByRole('button', { name: 'Return to the maker' }).click();
    await dlg.getByText('Say what is wrong.').waitFor();
    await dlg.getByLabel('What is wrong?').selectOption('WrongQuantity');
    await shot(page, 'r55_verifier_wrong_entry_reason');
    await dlg.getByRole('button', { name: 'Return to the maker' }).click();
    await until(page, () => st.decisions.length === 2, 'the Return decision');
    assert.deepEqual([st.decisions[1].decision, st.decisions[1].reasonCode], ['Return', 'WrongQuantity']);
    assert.match(st.decisions[1].id, /19$/);
    assert.equal(st.decisions.length, 2, 'the other eight bookings were not decided');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The approver sees verified bookings; one they verified themselves has no Approve; another is approved on its own. */
async function approver(browser, base) {
  const st = { errors: [] };
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 42);
  try {
    await page.getByRole('heading', { name: /Verified bookings to approve \(11\)/i }).waitFor();
    assert.equal(st.summaryReads[0], 'Verified', 'the approver starts on verified bookings');
    assert.match(await page.locator('#who').innerText(), /HOD \(approver\)/);
    await page.locator('table.summary > tbody > tr').nth(0).getByRole('button', { name: 'Open' }).click();
    const cards = page.locator('tr.drill li.entry');
    await cards.nth(0).getByText('You verified this booking, so another approver signs it.').waitFor();
    assert.equal(await cards.nth(0).getByRole('button', { name: 'Approve' }).count(), 0);
    assert.match(await cards.nth(1).innerText(), /Verified as a correct entry by Demo SI-2/);
    await shot(page, 'r55_approver_verified_bookings');
    await cards.nth(1).getByRole('button', { name: 'Approve' }).click();
    await page.locator('#dlg').getByRole('button', { name: 'Approve' }).click();
    await until(page, () => st.decisions.length === 1, 'the Approve decision');
    assert.deepEqual([st.decisions[0].decision, st.decisions[0].version], ['Approve', 1]);
    assert.match(st.decisions[0].id, /16$/);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** Management reads the three figures first. */
async function management(browser, base) {
  const st = { errors: [], morning: { date: '2031-06-01', source: 'Register', provisional: false, rates: [{ rate: 'CR', value: 0.01, numerator: 1, denominator: 100, working: 'synthetic' }],
    openShifts: [], topDefects: [], awaitingApproval: 5, returned: 1, leakage: [], reworkOperations: {},
    figures: { rejectedApproved: 12, rejectedAwaitingSignOff: 5, warmUpApproved: 2, settingApproved: 1, reworkOperationsApproved: 9, rcmOperationsApproved: 4, awaitingVerification: 3, awaitingApproval: 2, returned: 1, twoLevel: true } } };
  const { context, page } = await reviewerPage(browser, base, st, 'Management', 50);
  try {
    const card = page.locator('section', { has: page.getByRole('heading', { name: 'The three figures' }) });
    await card.waitFor();
    const kpis = card.locator('.kpi');
    assert.equal(await kpis.count(), 3);
    // R59 revised (plant rules): total rejection (wheels, Warm-Up in it), total rework (operations, RCM in it), pending bookings
    assert.match(await kpis.nth(0).innerText(), /12[\s\S]*Total rejection, approved \(wheels\)/);
    assert.match(await kpis.nth(1).innerText(), /9[\s\S]*Total rework, approved \(operations\)/);
    assert.match(await kpis.nth(2).innerText(), /5[\s\S]*Entries pending \(bookings\)/);   // 3 to verify + 2 to approve + 0 adjustments
    assert.match(await card.innerText(), /Of which Warm-Up: 2 wheels\. Of which RCM: 4 operations\. Machine setting usage: 1 wheels \(adds 0\)\. Pending entries: 3 to verify, 2 to approve, 0 adjustments; 1 returned\./);
    await page.getByText('3 pending for verification · 2 awaiting approval · 1 returned for correction').waitFor();
    await shot(page, 'r55_management_three_figures');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The maker sees a wrong entry with its reason, the Date | Model | Qty summary, and "Save and book the next" clears the form. */
async function maker(browser, base) {
  const st = { errors: [], posts: [] };
  const context = await browser.newContext(ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  await page.addInitScript(() => sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: 7, token: 'synthetic', role: 'Inspector', gen: '0' })));
  const sub = (n, status, qty, decisions) => ({ submission: { submissionId: `00000000-0000-4000-8000-0000000001${n}`, createdBy: 7, kind: 'Rejection', stationCode: station.code, shopId: 2,
    productionDate: date, shiftCode: 'S1', status, currentVersion: 1, createdAt: `${date}T07:${n}:00Z`, versions: [{ versionNo: 1, payload: { machineId: 1, modelId: 1, category: 'MR', defect: 'Synthetic Defect A', quantity: qty, detectionStage: 'MC', sourceStage: 'MC' } }], decisions },
    statusText: status, changesFromPrevious: [] });
  const list = [sub('10', 'Approved', 2, []), sub('11', 'Verified', 1, [{ decision: 'Verify', decidedBy: 42, decidedAt: `${date}T08:00:00Z`, versionNo: 1 }]),
    sub('12', 'Returned', 4, [{ decision: 'Return', decidedBy: 42, decidedAt: `${date}T08:05:00Z`, versionNo: 1, reasonCode: 'WrongQuantity', note: null }])];
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
    if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: date, currentShift: 'S1', shifts }, context: {
      userId: 7, displayName: 'Demo PE-1', registerRole: 'Operator', synthetic: true, stations: [station], people, approvalLevels: 2,
      openShift: { id: 'stint-r55', stationCode: station.code, productionDate: date, shiftCode: 'S1', startedAt: date + 'T06:00:00Z', machineIds: [1] } } } });
    if (p.endsWith('/models')) return route.fulfill({ json: models });
    if (p.endsWith('/catalogue')) return route.fulfill({ json: { [station.code]: [{ category: 'MR', name: 'Synthetic Defect A', stage: 'MC', sourceSheet: 'MR' }] } });
    if (p.endsWith('/submissions') && method === 'POST') {
      const body = route.request().postDataJSON(); st.posts.push(body);
      return route.fulfill({ status: 201, json: { submission: { submissionId: body.submissionId, createdBy: 7, kind: body.kind, stationCode: body.stationCode, productionDate: body.productionDate,
        shiftCode: body.shiftCode, status: 'Submitted', currentVersion: 1, createdAt: date + 'T09:00:00Z', versions: [{ versionNo: 1, payload: body.payload }], decisions: [] } } });
    }
    if (p.endsWith('/submissions') && method === 'GET') return route.fulfill({ json: list });
    if (p.endsWith('/handover')) return route.fulfill({ json: { status: 'Open', exceptions: [], machines: [], unsynced: 0 } });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  try {
    await page.getByRole('heading', { name: 'My bookings: summary' }).waitFor();
    assert.match(await page.locator('#who').innerText(), /· Quality maker$/);
    await page.getByText('Returned by Demo SI: Wrong quantity').waitFor();
    await shot(page, 'r55_maker_summary_and_returned');
    const sum = await page.locator('section', { has: page.getByRole('heading', { name: 'My bookings: summary' }) }).locator('tbody tr').allInnerTexts();
    assert.equal(sum.length, 3, 'one row per model and state');
    assert.ok(sum.some(r => /SYN-MODEL-A\s+Rejected wheels\s+Machining defect \(MR\) · Synthetic Defect A × 2\s+2\s+Approved/.test(r)), sum.join(' | '));
    assert.ok(sum.some(r => /SYN-MODEL-A\s+Rejected wheels\s+Machining defect \(MR\) · Synthetic Defect A × 1\s+1\s+Verified/.test(r)), sum.join(' | '));
    assert.ok(sum.some(r => /SYN-MODEL-A\s+Rejected wheels\s+Machining defect \(MR\) · Synthetic Defect A × 4\s+4\s+Returned/.test(r)), sum.join(' | '));
    // Save and book the next: the form opens again, empty (the plant's "clear after save")
    await page.getByRole('button', { name: 'Reject', exact: true }).click().catch(async () => page.locator('.actions button').nth(1).click());
    const form = page.locator('#app form');
    await form.waitFor();
    assert.ok(await form.getByRole('button', { name: 'Save and book the next' }).count() === 1);
    const strays = async () => (await form.innerText()).split('\n').map(x => x.trim()).filter(x => /^(null|undefined|NaN)$/.test(x));
    assert.deepEqual(await strays(), [], 'a new form shows no stray "null" line (no saved note yet)');
    const fill = async () => {
      await form.locator('input[name="machineId"][value="1"]').check();
      await form.locator('input[name="category"][value="MR"]').check();
      await form.locator('input[name="defect"]').first().check();
      await form.locator('input[name="quantity"]').fill('2');
      await form.locator('select[name="modelId"]').selectOption('1');
      if (await form.locator('input[name="dieId"]').count()) await form.locator('input[name="dieId"]').first().check();   // MR asks no die
    };
    await fill();
    await form.getByRole('button', { name: 'Save and book the next' }).click();
    await until(page, () => st.posts.length === 1, 'the booking sent to the server');
    assert.equal(st.posts[0].payload.quantity, 2);
    await page.getByText('Saved: Reject · Machining defect (MR): Synthetic Defect A × 2. The form is clear for the next booking.').waitFor();
    await page.getByText('Sent for verification.').waitFor();
    await shot(page, 'r55_maker_form_clear_after_save');
    // the same kind of form is open again, every field empty; the station, day and shift stay
    const again = page.locator('#app form');
    await again.getByRole('heading', { name: 'Reject' }).waitFor();
    assert.match(await again.innerText(), /Machining · .* · shift S1/);
    assert.deepEqual((await again.innerText()).split('\n').map(x => x.trim()).filter(x => /^(null|undefined|NaN)$/.test(x)), []);
    assert.equal(await again.locator('input[name="quantity"]').inputValue(), '');
    assert.equal(await again.locator('input[name="defect"]:checked').count(), 0);
    assert.equal(await again.locator('select[name="modelId"]').inputValue(), '');
    // plain Save (the Enter-key default) goes back to the shift screen
    await fill();
    await again.locator('input[name="quantity"]').press('Enter');
    await page.getByRole('heading', { name: 'My bookings: summary' }).waitFor();
    await until(page, () => st.posts.length === 2, 'the second booking');
    assert.notEqual(st.posts[0].submissionId, st.posts[1].submissionId, 'each booking has its own number');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { verifier, approver, management, maker };
module.exports = async function r55(browser, base) {
  for (const f of Object.values(checks)) await f(browser, base);
};
module.exports.checks = checks;
