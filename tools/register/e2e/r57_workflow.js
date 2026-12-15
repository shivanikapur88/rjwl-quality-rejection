// R57 (Astra's review of R56): the register UI with synthetic loopback API answers (no database). Every name, model and figure is
// synthetic. Each check fails on the R56 screens and passes on R57:
//   rebookLost      H1  a rebook whose answer is lost is kept on the tablet (also across a reload) and sent again unchanged, under
//                       the same number; the confirmation is built from the server's receipt
//   rebookDiffers   H1  a changed request under a number the server already stored is refused with where the entry really is
//   rebookToPt      H2  a machining reject booked again at PT gets PT's own form: casting date and shift, PT defect, no machine
//   returnedToMe    H3  a booking returned after the handover is listed on Start and on another shift, and corrected from there
//   amendCursor     M1  the HOD's amendment pages follow on from the last entry shown (time and number), not from a position
//   summaryPages    M2  the review summary pages past its cap and filters the shift on the server
//   remarkOnce      L1  a reviewer card shows the remarks once
'use strict';
const assert = require('node:assert/strict');

const date = '2032-03-02', other = '2032-03-03', earlier = '2032-02-27';
const shifts = [['S1', '06:00:00'], ['S2', '18:00:00']].map(([shiftCode, startTime]) => ({ shiftCode, startTime }));
const models = [1, 2].map(id => ({ id, modelName: 'SYN-MODEL-' + 'AB'[id - 1], isActive: true, dies: [{ id: 10 + id, cavityNo: 'C1', isActive: true }] }));
const shops = [{ id: 2, code: 'MC', name: 'Machine Shop (synthetic)' }];
const people = [{ id: 42, displayName: 'Demo SI' }, { id: 43, displayName: 'Demo HOD' }, { id: 7, displayName: 'Demo PE-1' }, { id: 8, displayName: 'Demo SI-2' }];
const mc = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Production', 'Rejection', 'Rework'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
const pt = { code: 'PT-SYN', name: 'Pre-treatment', shopId: 2, stage: 'PT', kinds: ['Rejection'], machines: [] };
const catalogue = {
  [mc.code]: [{ category: 'MR', name: 'Synthetic Defect A', stage: 'MC', sourceSheet: 'SYN-MC' }],
  [pt.code]: [{ category: 'CRAM', name: 'Synthetic PT Defect', stage: 'PT', sourceSheet: 'SYN-PT' }],
};
const shot = async (page, name) => { if (process.env.R57_SHOTS) await page.screenshot({ path: require('node:path').join(process.env.R57_SHOTS, name + '.jpg'), type: 'jpeg', quality: 80, fullPage: true }); };
const ctxOpts = () => ({ serviceWorkers: 'block', viewport: { width: 1280, height: 800 }, deviceScaleFactor: process.env.R57_SHOTS ? 2 : 1 });
const until = async (page, test, what, ms = 8000) => {
  for (let t = 0; t < ms; t += 50) { if (await test()) return; await page.waitForTimeout(50); }
  assert.fail('timed out waiting for ' + what);
};
const uuid = n => `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`;
const mcReject = { machineId: 1, modelId: 1, category: 'MR', defect: 'Synthetic Defect A', quantity: 4, detectionStage: 'MC', sourceStage: 'MC' };

const returnedView = (n, station, day, shift, payload, reason) => ({ submission: { submissionId: uuid(n), createdBy: 7, kind: 'Rejection', stationCode: station.code, shopId: 2, productionDate: day, shiftCode: shift,
  status: 'Returned', currentVersion: 1, createdAt: `${day}T07:10:00Z`, versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${day}T07:10:00Z` }],
  decisions: [{ decision: 'Return', decidedBy: 42, decidedAt: `${day}T08:05:00Z`, versionNo: 1, reasonCode: reason, note: null }] }, statusText: 'Returned', changesFromPrevious: [] });

/** The maker's screen. `open` is the open shift's day (null: no shift open); `returned` answers the "Returned" list; `rebook`
 *  answers each rebook request (n counts from 0): 'abort' loses the answer, or { status, json }. */
async function makerPage(browser, base, st, { open = date, returned = [], shiftList = [], rebook }) {
  const context = await browser.newContext(ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  await page.addInitScript(() => sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: 7, token: 'synthetic', role: 'Inspector', gen: '0' })));
  st.posts = []; st.reads = [];
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
    st.reads.push(p + url.search);
    if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: date, currentShift: 'S1', shifts }, context: {
      userId: 7, displayName: 'Demo PE-1', registerRole: 'Operator', synthetic: true, stations: [mc, pt], people, approvalLevels: 2,
      openShift: open ? { id: 'stint-r57', stationCode: mc.code, productionDate: open, shiftCode: 'S1', startedAt: open + 'T06:00:00Z', machineIds: [1] } : null } } });
    if (p.endsWith('/models')) return route.fulfill({ json: models });
    if (p.endsWith('/catalogue')) return route.fulfill({ json: catalogue });
    // R58: the target station's machines on the booking's day and shift (here: the station's own list)
    const sm = p.match(/\/stations\/([^/]+)\/machines$/);
    if (sm) return route.fulfill({ json: ([mc, pt].find(x => x.code === decodeURIComponent(sm[1])) || { machines: [] }).machines });
    if (method === 'POST' && p.endsWith('/rebook')) {
      const body = route.request().postDataJSON(); const n = st.posts.length; st.posts.push({ path: p, body });
      const a = rebook ? rebook(body, n) : null;
      if (a === 'abort') return route.abort('failed');
      if (a && a.status) return route.fulfill({ status: a.status, json: a.json });
      return route.fulfill({ json: { submission: { submissionId: body.submissionId, createdBy: 7, kind: 'Rejection', stationCode: body.stationCode, shopId: 2, productionDate: body.productionDate,
        shiftCode: body.shiftCode, status: 'Submitted', currentVersion: 1, createdAt: `${date}T09:00:00Z`, versions: [{ versionNo: 1, payload: body.payload, submittedBy: 7, submittedAt: `${date}T09:00:00Z`, note: body.note || null }], decisions: [] },
        statusText: 'Pending For Verification', changesFromPrevious: [] } });
    }
    if (method === 'POST' && p.endsWith('/versions')) {
      const body = route.request().postDataJSON(); st.posts.push({ path: p, body });
      const v = returned[0]; return route.fulfill({ json: { submission: Object.assign({}, v.submission, { status: 'Submitted', currentVersion: 2 }), statusText: 'Pending For Verification' } });
    }
    if (p.endsWith('/submissions') && method === 'GET') return route.fulfill({ json: url.searchParams.get('status') === 'Returned' ? returned : shiftList });
    if (p.endsWith('/handover')) return route.fulfill({ json: { status: 'Open', exceptions: [], machines: [], unsynced: 0 } });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  return { context, page };
}

/** H1: the answer to a rebook is lost; after a reload the request is still on the tablet, is offered again and is sent unchanged
 *  under the same number; the toast says where the SERVER booked it. */
async function rebookLost(browser, base) {
  const st = { errors: [] };
  const ret = returnedView(500, mc, date, 'S1', mcReject, 'WrongDateShift');
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret], rebook: (b, n) => n === 0 ? 'abort' : null });
  try {
    const dlg = page.locator('#dlg');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    const form = page.locator('#app form');
    await form.getByRole('heading', { name: /^Book again: /i }).waitFor({ timeout: 3000 });
    await form.getByLabel('Note (optional)').fill('punched on the wrong shift');
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 1, 'the first rebook request');
    await form.getByText(/No answer from the server, so it is not known whether this was booked/).waitFor();
    const first = st.posts[0].body;
    assert.equal(first.shiftCode, 'S2'); assert.equal(first.note, 'punched on the wrong shift');
    // the tablet is reloaded: the request is still kept and shown on the booking
    await page.reload();
    // (R58 words it "not confirmed by the server yet" with a "Check rebook" button; R57's own words are accepted too)
    await page.getByText(/Your request to book this again at MC-SYN · .* · shift S2 (got no answer from the server\. Press "Wrong station, day or shift\?" to check it|is not confirmed by the server yet\. Press "Check rebook" to see what the server holds)\./).waitFor({ timeout: 5000 });
    await shot(page, 'r57_maker_rebook_unanswered');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByText(/Keep that place to send the same request again/).waitFor();
    assert.equal(await dlg.getByLabel('Shift').inputValue(), 'S2', 'the place of the unanswered request is offered');
    await dlg.getByRole('button', { name: 'Next' }).click();
    await until(page, () => st.posts.length === 2, 'the request sent again');
    assert.deepEqual(st.posts[1].body, first, 'the same request (number, place, values and note) is sent again');
    await page.getByText(/Booked again at MC-SYN · .* · shift S2\. It goes to verification\./).waitFor();
    // R59: kept per request (rjwl.register.rb2.<host>.<maker>.<original>); none is left once answered
    const kept = await page.evaluate(() => Object.keys(localStorage).filter(k => k.startsWith('rjwl.register.rb')));
    assert.deepEqual(kept, [], 'an answered request is forgotten');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1: after a lost answer the maker picks another day; the server already stored the first request: the refusal says where. */
async function rebookDiffers(browser, base) {
  const st = { errors: [] };
  const ret = returnedView(501, mc, date, 'S1', mcReject, 'WrongDateShift');
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret], rebook: (b, n) => n === 0 ? 'abort'
    : { status: 409, json: { title: 'This entry was already booked again elsewhere.', code: 'rebook_differs', args: [mc.code, date, 'S2', st.posts[0].body.submissionId] } } });
  try {
    const dlg = page.locator('#dlg'), form = page.locator('#app form');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 1, 'the first rebook request');
    await form.getByText(/No answer from the server/).waitFor();
    await form.getByRole('button', { name: 'Cancel' }).click(); if (await page.getByRole('button', { name: 'Discard changes', exact: true }).isVisible()) await page.click('#dlgOk');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Production day').fill(other);
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 2, 'the changed request');
    assert.equal(st.posts[1].body.submissionId, st.posts[0].body.submissionId, 'one request, one number');
    assert.equal(st.posts[1].body.productionDate, other);
    const id8 = st.posts[0].body.submissionId.slice(0, 8);
    await page.getByText(new RegExp(`This entry was already booked again at MC-SYN · .* · shift S2 \\(entry ${id8}\\)\\. Your change was not made\\. To change it, correct that entry\\.`)).waitFor({ timeout: 4000 });
    await shot(page, 'r57_maker_rebook_differs');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: a machining reject booked again at PT: PT's form, its casting date and shift, its defect; the machine is not kept. */
async function rebookToPt(browser, base) {
  const st = { errors: [] };
  const ret = returnedView(502, mc, date, 'S1', mcReject, 'WrongStage');
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret] });
  try {
    const dlg = page.locator('#dlg'), form = page.locator('#app form');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Station').selectOption(pt.code);
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByText('Pre-treatment', { exact: false }).first().waitFor({ timeout: 3000 });
    await form.getByLabel('Casting date of the wheel').waitFor();
    assert.equal(await form.locator('input[name="machineId"]').count(), 0, 'PT books no machine');
    assert.equal(await form.locator('input[name="quantity"]').inputValue(), '4', 'the quantity is kept');
    await form.getByLabel('Casting date of the wheel').fill(earlier);
    await form.locator('input[name="castingShift"][value="S2"]').check({ force: true });
    await form.locator('input[name="defect"][value="Synthetic PT Defect"]').check({ force: true });
    await form.locator('input[name="dieId"][value="11"]').check({ force: true });
    await shot(page, 'r57_maker_rebook_pt_form');
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 1, 'the rebook request');
    const b = st.posts[0].body;
    assert.equal(b.stationCode, pt.code);
    assert.equal(b.payload.machineId, undefined, 'no machining machine on a PT reject: ' + JSON.stringify(b.payload));
    assert.deepEqual([b.payload.category, b.payload.defect, b.payload.castingDate, b.payload.castingShift, b.payload.quantity, b.payload.modelId, b.payload.dieId, b.payload.detectionStage],
      ['CRAM', 'Synthetic PT Defect', earlier, 'S2', 4, 1, 11, 'PT']);
    await page.getByText(/Booked again at PT-SYN · .* · shift S1\. It goes to verification\./).waitFor();
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H3: a booking returned after the handover: listed on Start (no shift open) and on another day's shift, corrected from there. */
async function returnedToMe(browser, base) {
  for (const open of [null, other]) {
    const st = { errors: [] };
    const ret = returnedView(503, mc, date, 'S1', mcReject, 'WrongQuantity');
    const { context, page } = await makerPage(browser, base, st, { open, returned: [ret], shiftList: [] });
    try {
      const card = page.locator('section', { has: page.getByRole('heading', { name: 'Returned to me (1)' }) });
      await card.waitFor({ timeout: 5000 });
      await card.getByText('Returned by Demo SI: Wrong quantity').waitFor();
      await card.getByText(/for .* shift S1/).waitFor();
      await shot(page, open ? 'r57_maker_returned_on_shift' : 'r57_maker_returned_on_start');
      await card.getByRole('button', { name: 'Correct', exact: true }).click();
      const form = page.locator('#app form');
      await form.locator('input[name="quantity"]').fill('3');
      await form.getByRole('button', { name: 'Send correction' }).click();
      await until(page, () => st.posts.length === 1, 'the correction');
      assert.match(st.posts[0].path, new RegExp(`/submissions/${uuid(503)}/versions$`));
      await page.getByText('Correction sent for verification.').waitFor({ timeout: 3000 });
      await page.getByRole('heading', { name: open ? /Machining · Shift S1/i : 'Start your shift' }).waitFor({ timeout: 3000 });
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

async function reviewerPage(browser, base, st, role, userId, routes = {}) {
  const context = await browser.newContext(ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  await page.addInitScript(id => sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: id, token: 'synthetic', role: 'Supervisor', gen: '0' })), userId);
  st.reads = [];
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
    st.reads.push(p + url.search);
    if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: date, currentShift: 'S1', shifts }, context: {
      userId, displayName: 'Synthetic ' + role, registerRole: role, synthetic: true, stations: [], openShift: null, shops, alternates: [], shopMachines: [{ id: 1, shopId: 2, code: 'SYN-M1', name: 'Synthetic machine 1', stationCode: mc.code, isActive: true }], people, approvalLevels: 2 } } });
    if (p.endsWith('/models')) return route.fulfill({ json: models });
    if (p.endsWith('/review/summary') && routes.summary) return route.fulfill({ json: routes.summary(url) });
    if (p.endsWith('/submissions/counts') && routes.counts) return route.fulfill({ json: routes.counts(url) });
    if (p.endsWith('/submissions') && method === 'GET' && routes.list) return route.fulfill({ json: routes.list(url) });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  return { context, page };
}

const summaryEntry = (n, payload, extra = {}) => Object.assign({ submissionId: uuid(n), version: 1, status: 'Submitted', statusText: 'Pending For Verification', createdAt: `${date}T07:${String(n % 60).padStart(2, '0')}:00Z`,
  createdBy: 7, makerName: 'Demo PE-1', stationCode: mc.code, machineId: 1, quantity: payload.quantity || 1, castingDate: null, verifiedBy: null, verifierName: null, returnReason: null, returnNote: null, versions: 1, payload }, extra);
const group = (key, defect, list) => ({ key, shopId: 2, stationCode: mc.code, productionDate: date, shiftCode: 'S1', kind: 'Rejection', modelId: 1, defect, category: 'MR',
  status: 'Submitted', quantity: list.reduce((a, e) => a + e.quantity, 0), unit: 'wheels', entries: list });
const rej = (defect, extra = {}) => Object.assign({ machineId: 1, modelId: 1, category: 'MR', defect, quantity: 1, detectionStage: 'MC', sourceStage: 'MC' }, extra);

/** M1: 205 amendments: the second page follows on from the 200th shown (its time and number); no position is sent. */
async function amendCursor(browser, base) {
  const st = { errors: [] };
  const am = n => ({ submission: { submissionId: uuid(20000 + n), createdBy: 8, kind: 'Rejection', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${date}T10:${String(Math.floor(n / 60) % 60).padStart(2, '0')}:${String(n % 60).padStart(2, '0')}Z`, amendsSubmissionId: uuid(77), isReversal: false, reason: 'recount (synthetic)',
    versions: [{ versionNo: 1, payload: rej('Synthetic Defect A'), submittedBy: 8, submittedAt: `${date}T10:00:00Z` }], decisions: [] }, statusText: 'Awaiting approval', changesFromPrevious: [] });
  const all = Array.from({ length: 205 }, (_, i) => am(i));
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, {
    summary: () => ({ status: 'Verified', twoLevel: true, entries: 0, truncated: false, total: 0, groups: [] }),
    list: u => { if (u.searchParams.get('amendments') !== 'true') return []; const at = u.searchParams.get('afterId'); const i = at ? all.findIndex(v => v.submission.submissionId === at) + 1 : 0; return all.slice(i, i + 200); },
    counts: u => u.searchParams.get('amendments') === 'true' ? [{ shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', count: 205 }] : [],
  });
  try {
    const sec = page.locator('section', { has: page.getByRole('heading', { name: 'Amendments and reversals to approve (205)' }) });
    await sec.waitFor({ timeout: 5000 });
    await sec.getByText('Showing 1–200 of 205, oldest first.').waitFor();
    await sec.getByRole('button', { name: 'Next' }).click();
    await page.getByText('Showing 201–205 of 205, oldest first.').waitFor({ timeout: 4000 });
    const read = st.reads.filter(r => r.includes('/submissions?') && r.includes('amendments=true')).pop();
    const q = new URL('http://x' + read).searchParams;
    assert.equal(q.get('afterId'), all[199].submission.submissionId, 'the page follows on from the last entry shown: ' + read);
    assert.equal(q.get('afterAt'), all[199].submission.createdAt);
    assert.equal(q.get('skip'), null, 'no position is sent');
    await shot(page, 'r57_hod_amendments_page2');
    await page.getByRole('button', { name: 'Previous' }).click();
    await page.getByText('Showing 1–200 of 205, oldest first.').waitFor({ timeout: 4000 });
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M2: the summary has more bookings than one page: Next reads on from the server's cursor; the shift is filtered by the server. */
async function summaryPages(browser, base) {
  const st = { errors: [] };
  const p1 = [summaryEntry(1, rej('Synthetic Defect A')), summaryEntry(2, rej('Synthetic Defect A'))];
  const p2 = [summaryEntry(3, rej('Synthetic Defect Z'))];
  const { context, page } = await reviewerPage(browser, base, st, 'QualityManager', 42, {
    summary: u => u.searchParams.get('afterId')
      ? { status: 'Submitted', twoLevel: true, entries: 1, truncated: false, total: 3, before: 2, groups: [group('z', 'Synthetic Defect Z', p2)] }
      : { status: 'Submitted', twoLevel: true, entries: 2, truncated: true, total: 3, before: 0, nextAt: p1[1].createdAt, nextId: p1[1].submissionId, groups: [group('a', 'Synthetic Defect A', p1)] },
  });
  try {
    await page.getByText('Showing bookings 1–2 of 3, oldest first.').waitFor({ timeout: 5000 });
    await page.getByRole('button', { name: 'Next' }).click();
    await page.getByText('Showing bookings 3–3 of 3, oldest first.').waitFor({ timeout: 4000 });
    await page.getByRole('cell', { name: 'Synthetic Defect Z' }).waitFor();
    const read = st.reads.filter(r => r.includes('/review/summary')).pop();
    const q = new URL('http://x' + read).searchParams;
    assert.deepEqual([q.get('afterAt'), q.get('afterId')], [p1[1].createdAt, p1[1].submissionId], read);
    await shot(page, 'r57_verifier_summary_page2');
    await page.getByLabel('Shift', { exact: true }).selectOption('S2');
    await until(page, () => st.reads.some(r => r.includes('/review/summary') && r.includes('shift=S2') && !r.includes('afterId')), 'the shift filtered by the server (first page)');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** L1: a booking with a remark shows it once on the reviewer's card. */
async function remarkOnce(browser, base) {
  const st = { errors: [] };
  const e = summaryEntry(9, rej('Synthetic Defect A', { remarks: 'synthetic remark' }));
  const { context, page } = await reviewerPage(browser, base, st, 'QualityManager', 42, {
    summary: () => ({ status: 'Submitted', twoLevel: true, entries: 1, truncated: false, total: 1, groups: [group('a', 'Synthetic Defect A', [e])] }) });
  try {
    await page.locator('table.summary > tbody > tr').nth(0).getByRole('button', { name: 'Open' }).click();
    const card = page.locator('tr.drill li.entry').nth(0);
    await card.waitFor();
    assert.equal(await card.getByText('Remarks: synthetic remark').count(), 1, await card.innerText());
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { rebookLost, rebookDiffers, rebookToPt, returnedToMe, amendCursor, summaryPages, remarkOnce };
module.exports = async function r57(browser, base) {
  for (const f of Object.values(checks)) await f(browser, base);
};
module.exports.checks = checks;
