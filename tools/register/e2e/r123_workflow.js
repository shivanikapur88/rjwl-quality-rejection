// R123: tablet corrections from the independent checks. Mocked answers and synthetic data only.
//   rebook_check_after_sign_out    a check of pending rebooks that is still waiting at sign-out does not stop the next person's check
//   reconcile_result_kept          the result of a reconciliation stays when the list of earlier runs cannot be read
//   problem_list_after_cancel      Cancel on "Resolve this problem?" shows the list again
//   amendment_return_names_reviser a returned amendment names the Quality Manager who revises it
//   cover_one_request              two quick presses of "Hand over" send one request
//   masters_kept_after_failed_read a failed read of the defect or model list never replaces the good list kept for offline use
//   close_at_station_taken_away    closing a shift at a station that was taken away says so and shows the start screen
//   correct_entry_one_request      two quick presses of "Correct Entry" send one decision
//   reviewer_start_and_late_close  "Start my shift" sends one request; a late Close answer does not leave the screen chosen meanwhile
// Run alone: node tools/register/e2e/r123_workflow.js [check names]
const assert = require('node:assert/strict');
const { makerPage, reviewerPage, kept, uuid, mc, mcReject, date, until } = require('./r58_workflow').helpers;

const signOut = async page => {
  await page.locator('#signout').click();
  await page.locator('#dlg[open], #loginForm:visible').first().waitFor();
  if (await page.locator('#dlg[open]').count()) await page.locator('#dlgOk').click();
  await page.locator('#loginForm').waitFor({ state: 'visible' });
};
const signIn = async page => {
  await page.fill('#user', 'synthetic'); await page.fill('#pass', 'synthetic');
  await page.locator('#loginForm button[type=submit]').click();
  await page.locator('#signout').waitFor({ state: 'visible' });
};

async function rebook_check_after_sign_out(browser, base) {
  const st = { errors: [] }, orig = uuid(12301), asked = [];
  const record = { id: uuid(12302), expectedVersion: 1, kind: 'Rejection', savedAt: `${date}T07:00:00.000Z`,
    body: { submissionId: uuid(12302), kind: 'Rejection', stationCode: mc.code, productionDate: date, shiftCode: 'S1', payload: mcReject } };
  const init = new Function(`if (!sessionStorage.getItem('seeded')) { sessionStorage.setItem('seeded', '1'); localStorage.setItem('rjwl.register.rb2.' + location.host + '.7.${orig}', ${JSON.stringify(JSON.stringify(record))}); }`);
  const { context, page } = await makerPage(browser, base, st, { init, one: id => id === orig ? new Promise(r => asked.push(() => r({ status: 503, json: { title: 'Synthetic' } }))) : null });
  try {
    await page.route('**/api/auth/login', r => r.fulfill({ json: { token: 'synthetic2', userId: 7, displayName: 'Demo PE-1', role: 'Inspector' } }));
    await until(page, () => asked.length === 1, 'the first check');
    assert.equal(Object.keys(await kept(page)).length, 1);
    await signOut(page); await signIn(page);
    await until(page, () => asked.length === 2, 'the check of the next sign-in, while the first is unanswered');
    asked[0]();   // the earlier answer arrives late: it ends only its own check
    await page.waitForTimeout(300);
    await signOut(page); await signIn(page);
    await until(page, () => asked.length === 3, 'the check of the third sign-in');
    asked[2]();
    await page.getByText('The server could not be asked now.', { exact: false }).waitFor();
    assert.equal(Object.keys(await kept(page)).length, 1, 'the request stays on the tablet');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function reconcile_result_kept(browser, base) {
  const st = { errors: [] };
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, {});
  try {
    let lists = 0, posts = 0;
    await page.route('**/api/register/reconciliations**', r => ++lists === 1 ? r.fulfill({ json: [] }) : r.fulfill({ status: 500, json: { title: 'Synthetic list failure' } }));
    await page.route('**/api/register/reconcile', r => { posts++; return r.fulfill({ json: { month: '2032-03', summary: { agree: 3, differ: 0, registerOnly: 0, sheetOnly: 0, allAgree: true, monthComplete: true, periodComplete: true, coverage: [], controls: [], lines: [], notes: [] } } }); });
    await page.locator('nav.tabs button', { hasText: /^Sheets$/ }).click();
    const go = page.getByRole('button', { name: 'Reconcile with the register' }); await go.waitFor();
    await page.locator('input[type=file]').setInputFiles({ name: 'SYN-DPR.xlsx', mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', buffer: Buffer.from('synthetic') });
    await go.click();
    await until(page, () => lists === 2, 'the list of earlier runs');
    await page.locator('#toast:visible').filter({ hasText: 'Synthetic list failure' }).waitFor();
    const card = page.locator('section.card', { hasText: 'Reconcile a DPR workbook' });
    assert.equal(await card.getByRole('heading', { name: /SYN-DPR\.xlsx/ }).count(), 1, 'the result stays');
    assert.equal(await card.locator('.error').count(), 0);
    assert.equal(posts, 1);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function problem_list_after_cancel(browser, base) {
  const st = { errors: [] };
  const { context, page } = await reviewerPage(browser, base, st, 'QualityManager', 42, {});
  try {
    await page.addInitScript(day => { const id = '11111111-1111-4111-8111-111111111111'; localStorage.setItem('qr.register.problem.synthetic.' + id,
      JSON.stringify({ station: 'SYN-MC', date: day, shift: 'S1', shop: 2, id, issue: 1, at: day + 'T07:00:00.000Z', owner: location.origin + '|7' })); }, date);
    await page.reload(); await page.locator('nav.tabs').waitFor();
    await page.getByRole('button', { name: /Earlier tablet reports/i }).first().click();
    const title = page.locator('#dlg[open] #dlgTitle');
    await title.filter({ hasText: 'Tablet problems' }).waitFor();
    await page.getByRole('button', { name: 'Mark resolved' }).click();
    await title.filter({ hasText: 'Resolve this problem?' }).waitFor();
    await page.locator('#dlgCancel').click();
    await title.filter({ hasText: 'Tablet problems' }).waitFor();
    assert.equal(await page.getByRole('button', { name: 'Mark resolved' }).count(), 1, 'the problem is still open');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function amendment_return_names_reviser(browser, base) {
  const st = { errors: [] }, id = uuid(12311);
  const s = { submissionId: id, createdBy: 42, kind: 'Rejection', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${date}T07:00:00Z`, amendsSubmissionId: uuid(12310), isReversal: false, reason: 'Synthetic recount', decisions: [],
    versions: [{ versionNo: 1, payload: mcReject, submittedBy: 42, submittedAt: `${date}T07:00:00Z` }] };
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, {
    summary: () => ({ status: 'Verified', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], readAt: `${date}T09:00:00Z`, watermark: '1000', arrivedBehind: 0 }),
    list: u => u.searchParams.get('amendments') === 'true' ? [{ submission: s, statusText: 'Awaiting approval', changesFromPrevious: [] }] : [],
    counts: u => u.searchParams.get('amendments') === 'true' ? [{ shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', count: 1 }] : [] });
  try {
    let sent = null;
    await page.route(`**/api/register/submissions/${id}/decision`, r => { sent = r.request().postDataJSON(); return r.fulfill({ json: {} }); });
    const sec = page.locator('section', { has: page.getByRole('heading', { name: 'Amendments and reversals to approve (1)' }) });
    await sec.getByRole('button', { name: 'Return', exact: true }).click();
    await page.locator('#dlg[open] textarea').fill('Synthetic note');
    await page.locator('#dlgOk').click();
    await page.locator('#toast:visible').filter({ hasText: 'Returned to the Section Incharge who raised it.' }).waitFor();
    assert.equal(sent.decision, 'Return');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function cover_one_request(browser, base) {
  const st = { errors: [] };
  const { context, page } = await reviewerPage(browser, base, st, 'QualityManager', 42, {});
  try {
    let posts = 0, release;
    await page.route('**/api/register/shifts/handover?**', r => r.fulfill({ json: { shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Open', attendance: [], handovers: [], exceptions: [], machines: [], unsynced: 0 } }));
    await page.route('**/api/register/shifts/cover', async r => { posts++; await new Promise(go => { release = go; }); return r.fulfill({ json: {} }); });
    await page.locator('nav.tabs button', { hasText: /handover/i }).click();
    await page.getByLabel('Supervisor username or employee ID').fill('SYN-SI-2');
    const press = page.getByRole('button', { name: 'Hand over', exact: true });
    await press.evaluate(b => { b.click(); b.click(); });
    await until(page, () => posts > 0, 'the request');
    await page.waitForTimeout(200);
    assert.equal(posts, 1);
    assert.equal(await press.isDisabled(), true);
    release();
    await page.locator('#toast:visible').filter({ hasText: 'SYN-SI-2 now covers this shift.' }).waitFor();
    assert.equal(await press.isDisabled(), false);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const closeButton = page => page.getByRole('button', { name: 'Hand over / close my shift' });
const keptMasters = page => page.evaluate(() => Outbox.getContext(location.origin + '|7').then(k => k && [Object.keys(k.value.catalogue || {}).length, (k.value.models || []).length]));

async function masters_kept_after_failed_read(browser, base) {
  const st = { errors: [] };
  const { context, page } = await makerPage(browser, base, st, {});
  try {
    await closeButton(page).waitFor();
    const good = await keptMasters(page);
    assert.ok(good[0] > 0 && good[1] > 0, 'the first start keeps the lists: ' + good);
    await page.route('**/api/register/catalogue', r => r.fulfill({ status: 500, json: { title: 'Synthetic' } }));
    await page.route('**/api/register/models', r => r.abort('failed'));
    await page.reload(); await closeButton(page).waitFor();
    assert.deepEqual(await keptMasters(page), good, 'a failed read does not replace the kept lists');
    await page.route('**/api/register/context**', r => r.abort('failed'));
    await page.reload(); await closeButton(page).waitFor();   // offline
    await page.getByRole('button', { name: /^Reject$/ }).click();
    const form = page.locator('#app form'); await form.waitFor();
    assert.ok(!/0 on the sheet|model and die list is empty/i.test(await form.innerText()), 'the offline form has its lists');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function close_at_station_taken_away(browser, base) {
  const st = { errors: [] }; let stations;
  const { context, page } = await makerPage(browser, base, st, { ctxExtra: () => stations ? { stations } : {} });
  try {
    await closeButton(page).waitFor();
    stations = [];
    await closeButton(page).click();
    await page.locator('#toast:visible').filter({ hasText: 'You are not assigned to this station.' }).waitFor();
    await page.getByRole('heading', { name: 'No station assigned' }).waitFor();
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function correct_entry_one_request(browser, base) {
  const st = { errors: [] };
  const payload = { machineId: 1, modelId: 1, category: 'MR', defect: 'Synthetic Defect A', quantity: 1, detectionStage: 'MC', sourceStage: 'MC' };
  const e = { submissionId: uuid(5), version: 1, status: 'Submitted', statusText: 'Pending', createdAt: date + 'T07:05:00Z', createdBy: 7, makerName: 'Demo PE-1', stationCode: mc.code, machineId: 1, quantity: 1, castingDate: null, verifiedBy: null, verifierName: null, returnReason: null, returnNote: null, versions: 1, payload };
  const g = { key: 'k1', shopId: 2, stationCode: mc.code, productionDate: date, shiftCode: 'S1', kind: 'Rejection', modelId: 1, defect: payload.defect, category: 'MR', status: 'Submitted', quantity: 1, unit: 'wheels', entries: [e] };
  const { context, page } = await reviewerPage(browser, base, st, 'QualityManager', 42, {
    summary: () => ({ status: 'Submitted', twoLevel: true, entries: 1, truncated: false, total: 1, before: 0, groups: [g], readAt: date + 'T09:00:00Z', watermark: '1000', arrivedBehind: 0 }),
    counts: () => [{ shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', count: 1 }] });
  try {
    let posts = 0;
    await page.route('**/api/register/submissions/*/decision', r => ++posts === 1 ? r.fulfill({ json: {} }) : r.fulfill({ status: 409, json: { title: 'Synthetic second decision', code: 'already_decided' } }));
    await page.getByRole('button', { name: 'Open', exact: true }).first().click();
    const press = page.locator('#app li').getByRole('button', { name: 'Correct Entry', exact: true }).first(); await press.waitFor();
    await press.evaluate(b => { b.click(); b.click(); });
    await page.locator('#toast:visible').filter({ hasText: 'Verified as a correct entry.' }).waitFor();
    await page.waitForTimeout(300);
    assert.equal(posts, 1);
    assert.equal(await page.locator('#toast').textContent(), 'Verified as a correct entry.');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function reviewer_start_and_late_close(browser, base) {
  const st = { errors: [] };
  const { context, page } = await reviewerPage(browser, base, st, 'QualityManager', 42, {});
  try {
    let starts = 0, release;
    await page.route('**/api/register/shift/start', async r => { starts++; await new Promise(go => setTimeout(go, 200)); return r.fulfill({ json: {} }); });
    await page.route('**/api/register/shifts/handover?**', r => r.fulfill({ json: { shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Open', attendance: [], handovers: [], exceptions: [], machines: [], unsynced: 0, pending: 1 } }));
    await page.route('**/api/register/shifts/close', async r => { await new Promise(go => { release = go; }); return r.fulfill({ json: { status: 'Closed' } }); });
    await page.locator('nav.tabs button', { hasText: /handover/i }).click();
    const start = page.getByRole('button', { name: 'Start my shift' }); await start.waitFor();
    await start.evaluate(b => { b.click(); b.click(); });
    await page.locator('#toast:visible').filter({ hasText: 'Shift started.' }).waitFor();
    assert.equal(starts, 1);
    await page.getByRole('button', { name: 'Close shift', exact: true }).click();
    await until(page, () => !!release, 'the Close');
    await page.locator('nav.tabs button', { hasText: /^Morning$/ }).click();
    release();
    await page.locator('#toast:visible').filter({ hasText: 'Shift closed.' }).waitFor();
    await page.waitForTimeout(200);
    assert.equal(await page.evaluate(() => location.hash), '#view=morning', 'the person stays on the screen they chose');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { rebook_check_after_sign_out, reconcile_result_kept, problem_list_after_cancel, amendment_return_names_reviser, cover_one_request,
  masters_kept_after_failed_read, close_at_station_taken_away, correct_entry_one_request, reviewer_start_and_late_close };
module.exports = async function r123(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
if (require.main === module) {
  const only = process.argv.slice(2);
  require('./r63_workflow').standalone({ checks: only.length ? Object.fromEntries(Object.entries(checks).filter(([n]) => only.includes(n))) : checks }, 'r123_workflow')
    .catch(e => { console.error(e); process.exitCode = 1; });
}
