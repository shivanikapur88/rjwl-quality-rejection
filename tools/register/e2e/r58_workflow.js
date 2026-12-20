// R58 (Astra's review of R57): the register UI with synthetic loopback API answers (no database). Every name, model and figure is
// synthetic. Each check fails on the R57 screens and passes on R58:
//   versionChanged  H1  a kept request made from version 1 is not resent after the booking became version 2: both quantities are
//                       shown and a new request (version 2, new number) is started on purpose
//   receiptCheck    H2  an answer that is not this request's entry keeps the request; "Check rebook" asks the server and settles it
//   categoryAsked   H3  rebooked to GDC, a PT (CRAM) reject asks "what was rejected" (no silent Warm-up) and keeps its die
//   returnedPaged   H4  a returned booking of the open shift missing from the shift list is shown; "Returned to me" has its own pages
//   storageFails    M1  when the tablet cannot keep the request, nothing is sent and the form says "Not sent"
//   lateAnswer      M2  a late rebook answer (and a late correction answer) never replaces the form the person moved to
//   backdatedRoster M3  a rebook to an earlier day offers that day's machines, read from the server for that day and shift
//   arrivedBehind   M5  a later page reports work that entered behind its cursor and offers "Refresh from the first page"
//   oneLevelWords   L1  with one level the rebook says it goes for approval, not verification
'use strict';
const finishCancel = require('./finish_cancel.js');
const assert = require('node:assert/strict');

const date = '2032-03-02', other = '2032-03-03', earlier = '2032-02-27';
const shifts = [['S1', '06:00:00'], ['S2', '18:00:00']].map(([shiftCode, startTime]) => ({ shiftCode, startTime }));
const models = [1, 2].map(id => ({ id, modelName: 'SYN-MODEL-' + 'AB'[id - 1], isActive: true, dies: [{ id: 10 + id, cavityNo: 'C1', isActive: true }] }));
const shops = [{ id: 2, code: 'MC', name: 'Machine Shop (synthetic)' }];
const people = [{ id: 42, displayName: 'Demo SI' }, { id: 43, displayName: 'Demo HOD' }, { id: 7, displayName: 'Demo PE-1' }, { id: 8, displayName: 'Demo SI-2' }];
const mc = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Production', 'Rejection', 'Rework'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
const pt = { code: 'PT-SYN', name: 'Pre-treatment', shopId: 2, stage: 'PT', kinds: ['Rejection'], machines: [] };
const gdc = { code: 'GDC-SYN', name: 'Casting', shopId: 2, stage: 'GDC', kinds: ['Rejection'], machines: [{ id: 3, code: 'SYN-G3', name: 'Synthetic casting machine 3' }] };
const catalogue = {
  [mc.code]: [{ category: 'MR', name: 'Synthetic Defect A', stage: 'MC', sourceSheet: 'SYN-MC' }],
  [pt.code]: [{ category: 'CRAM', name: 'Synthetic PT Defect', stage: 'PT', sourceSheet: 'SYN-PT' }],
  [gdc.code]: [{ category: 'Casting', name: 'Synthetic Casting Defect', stage: 'GDC', sourceSheet: 'SYN-GDC' }],
};
// a page with 200 amendments is too tall to encode whole: that one is taken as the first screen (fullPage false)
const shot = async (page, name, fullPage = true) => { if (process.env.R58_SHOTS) await page.evaluate(() => window.scrollTo(0, 0)).then(() => page.screenshot({ path: require('node:path').join(process.env.R58_SHOTS, name + '.jpg'), type: 'jpeg', quality: 80, fullPage })); };
const ctxOpts = () => ({ serviceWorkers: 'block', viewport: { width: 1280, height: 800 }, deviceScaleFactor: process.env.R58_SHOTS ? 2 : 1 });
const until = async (page, test, what, ms = 8000) => {
  for (let t = 0; t < ms; t += 50) { if (await test()) return; await page.waitForTimeout(50); }
  assert.fail('timed out waiting for ' + what);
};
const uuid = n => `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`;
const mcReject = { machineId: 1, modelId: 1, category: 'MR', defect: 'Synthetic Defect A', quantity: 4, detectionStage: 'MC', sourceStage: 'MC' };
const ptReject = { modelId: 1, dieId: 11, category: 'CRAM', defect: 'Synthetic PT Defect', quantity: 2, castingDate: earlier, castingShift: 'S1', detectionStage: 'PT', sourceStage: 'GDC' };

const returnedView = (n, station, day, shift, payload, reason) => ({ submission: { submissionId: uuid(n), createdBy: 7, kind: 'Rejection', stationCode: station.code, shopId: 2, productionDate: day, shiftCode: shift,
  status: 'Returned', currentVersion: 1, createdAt: `${day}T07:10:00Z`, versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${day}T07:10:00Z` }],
  decisions: [{ decision: 'Return', decidedBy: 42, decidedAt: `${day}T08:05:00Z`, versionNo: 1, reasonCode: reason, note: null }] }, statusText: 'Returned', changesFromPrevious: [] });
const receipt = body => ({ submission: { submissionId: body.submissionId, createdBy: 7, kind: 'Rejection', stationCode: body.stationCode, shopId: 2, productionDate: body.productionDate,
  shiftCode: body.shiftCode, status: 'Submitted', currentVersion: 1, createdAt: `${date}T09:00:00Z`, versions: [{ versionNo: 1, payload: body.payload, submittedBy: 7, submittedAt: `${date}T09:00:00Z`, note: body.note || null }], decisions: [] },
  statusText: 'Pending For Verification', changesFromPrevious: [] });

/** The maker's screen (synthetic answers). `returned` (array or function of the URL) answers the "Returned" list; `rebook` and
 *  `versions` answer each request ('abort', { status, json }, or a promise of either); `one` answers GET submissions/{id};
 *  `machines` answers a station's machines for a day and shift. R74: `ctxExtra` (object, or function read at each context request)
 *  adds context fields; `cat` replaces the catalogue; `submit` answers each new entry (POST submissions) like `rebook`. */
async function makerPage(browser, base, st, { open = date, returned = [], shiftList = [], rebook, versions, one, machines, levels = 2, stations = [mc, pt, gdc], init, ctx, ctxExtra, cat, submit } = {}) {
  const context = ctx || await browser.newContext(ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  await page.addInitScript(() => sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: 7, token: 'synthetic', role: 'Inspector', gen: '0' })));
  if (init) await page.addInitScript(init);
  st.posts = []; st.reads = [];
  const answer = async (route, a, fallback) => {
    a = await a;
    if (a === 'abort') return route.abort('failed');
    if (a && a.status) return route.fulfill({ status: a.status, json: a.json });
    return route.fulfill({ json: a && a.json ? a.json : fallback });
  };
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
    st.reads.push(p + url.search);
    if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: date, currentShift: 'S1', shifts }, context: {
      userId: 7, displayName: 'Demo PE-1', registerRole: 'Operator', synthetic: true, stations, people, approvalLevels: levels,
      ...(typeof ctxExtra === 'function' ? ctxExtra() : ctxExtra || {}),   // R74: e.g. the one-weld rule
      openShift: open ? { id: 'stint-r58', stationCode: mc.code, productionDate: open, shiftCode: 'S1', startedAt: open + 'T06:00:00Z', machineIds: [1] } : null } } });
    if (p.endsWith('/models')) return route.fulfill({ json: models });
    if (p.endsWith('/catalogue')) return route.fulfill({ json: cat || catalogue });
    const sm = p.match(/\/stations\/([^/]+)\/machines$/);
    if (sm) { const code = decodeURIComponent(sm[1]); return route.fulfill({ json: machines ? machines(code, url) : (stations.find(x => x.code === code) || { machines: [] }).machines }); }
    if (method === 'POST' && p.endsWith('/submissions') && submit) {   // R74: a new entry, answered by the check
      const body = route.request().postDataJSON(); const n = st.posts.length; st.posts.push({ path: p, body });
      return answer(route, submit(body, n), receipt(body));
    }
    if (method === 'POST' && p.endsWith('/rebook')) {
      const body = route.request().postDataJSON(); const n = st.posts.length; st.posts.push({ path: p, body });
      return answer(route, rebook ? rebook(body, n) : null, receipt(body));
    }
    if (method === 'POST' && p.endsWith('/versions')) {
      const body = route.request().postDataJSON(); st.posts.push({ path: p, body });
      const id = p.split('/').slice(-2)[0];
      const list = typeof returned === 'function' ? returned(url) : returned;
      const v = list.find(x => x.submission.submissionId === id) || list[0];
      return answer(route, versions ? versions(body) : null, { submission: Object.assign({}, v.submission, { status: 'Submitted', currentVersion: 2 }), statusText: 'Pending For Verification' });
    }
    const g = p.match(/\/submissions\/([0-9a-f-]{36})$/);
    if (g && method === 'GET' && one) { const a = one(g[1]); if (a) return answer(route, a, null); }
    if (p.endsWith('/submissions') && method === 'GET') return route.fulfill({ json: url.searchParams.get('status') === 'Returned' ? (typeof returned === 'function' ? returned(url) : returned) : typeof shiftList === 'function' ? shiftList(url) : shiftList });   // R82 follow-up: a list that changes
    if (p.endsWith('/handover')) return route.fulfill({ json: { status: 'Open', exceptions: [], machines: [], unsynced: 0 } });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  return { context, page };
}
// R59: one record per request (rjwl.register.rb2.<host>.<maker>.<original>); read back as { original: record } like the R58 map
const kept = page => page.evaluate(() => { const p = `rjwl.register.rb2.${location.host}.7.`, out = {};
  for (let i = 0; i < localStorage.length; i++) { const k = localStorage.key(i); if (k.startsWith(p)) out[k.slice(p.length)] = JSON.parse(localStorage.getItem(k)); }
  return out; });

/** H1: the first request (version 1, quantity 4) gets no answer; the booking is then corrected and returned again (version 2,
 *  quantity 5). The kept request is not sent again with version 2: both quantities are shown and a new request starts on purpose. */
async function versionChanged(browser, base) {
  const st = { errors: [] };
  const ret = returnedView(600, mc, date, 'S1', mcReject, 'WrongDateShift');
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret], rebook: (b, n) => n === 0 ? 'abort' : null });
  try {
    const dlg = page.locator('#dlg'), form = page.locator('#app form');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 1, 'the first request');
    await form.getByText(/No answer from the server/).waitFor();
    assert.equal(st.posts[0].body.expectedVersion, 1);
    // meanwhile (another tablet) the booking was corrected to 5 and returned again: version 2
    Object.assign(ret.submission, { currentVersion: 2 });
    ret.submission.versions.push({ versionNo: 2, payload: { ...mcReject, quantity: 5 }, submittedBy: 7, submittedAt: `${date}T08:30:00Z` });
    ret.submission.decisions.push({ decision: 'Return', decidedBy: 42, decidedAt: `${date}T08:40:00Z`, versionNo: 2, reasonCode: 'WrongDateShift', note: null });
    await page.reload();
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByText(/was made from version 1 \(quantity 4\); the booking is now version 2 \(quantity 5\)\. That request was not booked and cannot be\./).waitFor({ timeout: 4000 });
    await shot(page, 'r58_maker_rebook_version_changed');
    assert.equal(st.posts.length, 1, 'nothing is sent before the person starts again');
    await dlg.getByRole('button', { name: 'Start again from this booking' }).click();
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    assert.equal(await form.locator('input[name="quantity"]').inputValue(), '5', 'the new request starts from the current values');
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 2, 'the new request');
    const b = st.posts[1].body;
    assert.equal(b.expectedVersion, 2, 'the new request names the version it was made from');
    assert.notEqual(b.submissionId, st.posts[0].body.submissionId, 'a new request has its own number');
    assert.equal(b.payload.quantity, 5);
    await page.getByText(/Booked again at MC-SYN · .* · shift S2\. It goes to verification\./).waitFor();
    assert.deepEqual(await kept(page), {});
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2: the server answers 200 with another entry (not this request's number): the request stays kept and the form says so; "Check
 *  rebook" then asks the server: the original is closed and linked to this request's number, whose entry matches: settled. */
async function receiptCheck(browser, base) {
  const st = { errors: [] };
  const ret = returnedView(610, mc, date, 'S1', mcReject, 'WrongDateShift');
  let stored = null;
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret],
    rebook: b => { stored = receipt(b); return { json: receipt({ ...b, submissionId: uuid(9999) }) }; },
    one: id => id === ret.submission.submissionId
      ? { json: { submission: { ...ret.submission, status: 'Voided', decisions: [...ret.submission.decisions, { decision: 'Void', decidedBy: 7, decidedAt: `${date}T09:00:00Z`, versionNo: 1, duplicateOf: stored.submission.submissionId, note: 'Rebooked at elsewhere.' }] }, statusText: 'Rebooked as a new entry' } }
      : stored && id === stored.submission.submissionId ? { json: stored } : null });
  try {
    const dlg = page.locator('#dlg'), form = page.locator('#app form');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 1, 'the request');
    await form.getByText(/The server answered, but not with the entry this request asked for, so the request is kept on this tablet\./).waitFor({ timeout: 4000 });
    assert.equal(Object.keys(await kept(page)).length, 1, 'the request is still kept');
    // R59: back on the list, every kept request is asked about at once (not only on "Check rebook"): the original is closed and
    // linked to this request's number, whose entry matches: settled
    await form.getByRole('button', { name: 'Cancel' }).click(); await finishCancel(page);
    const id8 = stored.submission.submissionId.slice(0, 8);
    await page.getByText(new RegExp(`Booked again at MC-SYN · .* · shift S2 \\(entry ${id8}\\)\\.`)).waitFor({ timeout: 4000 });
    assert.ok(st.reads.some(r => r.endsWith('/submissions/' + ret.submission.submissionId)), 'the original was read');
    assert.deepEqual(await kept(page), {}, 'settled by what the server holds');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H3: a PT (CRAM) reject booked again at GDC (Warm-up or Casting): the category is asked, not set to Warm-up; the die is kept. */
async function categoryAsked(browser, base) {
  const st = { errors: [] };
  const ret = returnedView(620, pt, date, 'S1', ptReject, 'WrongStage');
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [] });
  try {
    const dlg = page.locator('#dlg'), form = page.locator('#app form');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Station').selectOption(gdc.code);
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByRole('heading', { name: /^Book again: /i }).waitFor({ timeout: 3000 });
    assert.equal(await form.locator('input[name="category"]:checked').count(), 0, 'no category is chosen for the maker');
    await form.getByText('Choose what was rejected: this station books it differently from where it was booked.').waitFor();
    await form.locator('input[name="machineId"][value="3"]').check({ force: true });
    await form.getByRole('button', { name: 'Book again' }).click();
    await form.getByText('Choose what was rejected.', { exact: true }).waitFor({ timeout: 3000 });
    assert.equal(st.posts.length, 0, 'nothing is sent without a category');
    await page.evaluate(() => window.scrollTo(0, 0));
    await shot(page, 'r58_maker_rebook_gdc_category');   // as asked: no category chosen, the die kept
    await form.locator('input[name="category"][value="Casting"]').check({ force: true });
    assert.equal(await form.locator('input[name="dieId"][value="11"]').isChecked(), true, 'the die is kept');
    await form.locator('input[name="defect"][value="Synthetic Casting Defect"]').check({ force: true });
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 1, 'the request');
    const b = st.posts[0].body.payload;
    assert.deepEqual([b.category, b.defect, b.dieId, b.machineId, b.quantity], ['Casting', 'Synthetic Casting Defect', 11, 3, 2]);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H4: the shift list (here: past its limit) does not hold a returned booking of the open shift: "Returned to me" shows it. With
 *  more than one page of returned bookings, "Show more" reads on after the last one listed. */
async function returnedPaged(browser, base) {
  {
    const st = { errors: [] };
    const ret = returnedView(630, mc, date, 'S1', mcReject, 'WrongQuantity');
    const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [] });
    try {
      await page.getByRole('heading', { name: 'Returned to me (1)' }).waitFor({ timeout: 5000 });
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  const st = { errors: [] };
  const many = Array.from({ length: 200 }, (_, i) => returnedView(1000 + i, mc, earlier, 'S2', mcReject, 'WrongQuantity'));
  const last = returnedView(1300, mc, other, 'S2', { ...mcReject, quantity: 9 }, 'WrongQuantity');
  const { context, page } = await makerPage(browser, base, st, { open: null, returned: u => u.searchParams.get('afterId') ? [last] : many });
  try {
    await page.getByRole('heading', { name: 'Returned to me (200+)' }).waitFor({ timeout: process.env.QR_SLOW_BATCH === '1' ? 20000 : 6000 });
    await page.getByRole('button', { name: 'Show more returned bookings' }).click();
    await page.getByRole('heading', { name: 'Returned to me (201)' }).waitFor({ timeout: process.env.QR_SLOW_BATCH === '1' ? 20000 : 4000 });
    const read = st.reads.filter(r => r.includes('status=Returned') && r.includes('afterId')).pop();
    const q = new URL('http://x' + read).searchParams;
    assert.equal(q.get('afterId'), many[199].submission.submissionId, read);
    assert.equal(await page.getByRole('button', { name: 'Show more returned bookings' }).count(), 0, 'the last page');
    await page.getByRole('heading', { name: 'Start your shift' }).waitFor();
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M1: the tablet cannot keep the request: nothing is sent and the form says it was not sent. */
async function storageFails(browser, base) {
  const st = { errors: [] };
  const ret = returnedView(640, mc, date, 'S1', mcReject, 'WrongDateShift');
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret], init: () => {
    const set = Storage.prototype.setItem;
    Storage.prototype.setItem = function (k, v) { if (String(k).startsWith('rjwl.register.rb')) throw new DOMException('QuotaExceededError (synthetic)', 'QuotaExceededError'); return set.call(this, k, v); };
  } });
  try {
    const dlg = page.locator('#dlg'), form = page.locator('#app form');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByRole('button', { name: 'Book again' }).click();
    await form.getByText(/^Not sent: this tablet could not keep the request, so nothing was sent to the server\./).waitFor({ timeout: 4000 });
    await page.waitForTimeout(300);
    assert.equal(st.posts.length, 0, 'nothing is sent');
    assert.equal(await form.getByRole('button', { name: 'Book again' }).isEnabled(), true, 'the form stays open to try again');
    await shot(page, 'r58_maker_rebook_not_kept');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M2: the person sends a rebook (or a correction), leaves the form and opens another; the late answer does not replace it. */
async function lateAnswer(browser, base) {
  for (const which of ['rebook', 'correction']) {
    const st = { errors: [] };
    let release; const held = new Promise(r => { release = r; });
    const a = returnedView(650, mc, date, 'S1', mcReject, 'WrongDateShift'), b = returnedView(651, mc, date, 'S1', { ...mcReject, quantity: 7 }, 'WrongQuantity');
    const { context, page } = await makerPage(browser, base, st, { returned: [a, b], shiftList: [a, b],
      rebook: which === 'rebook' ? () => held.then(() => null) : null, versions: which === 'correction' ? () => held.then(() => null) : null });
    try {
      const dlg = page.locator('#dlg'), form = page.locator('#app form');
      if (which === 'rebook') {
        await page.getByRole('button', { name: 'Wrong station, day or shift?' }).first().click();
        await dlg.getByLabel('Shift').selectOption('S2');
        await dlg.getByRole('button', { name: 'Next' }).click();
        await form.getByRole('button', { name: 'Book again' }).click();
      } else {
        await page.getByRole('button', { name: 'Correct', exact: true }).first().click();
        await form.locator('input[name="quantity"]').fill('3');
        await form.getByRole('button', { name: 'Send correction' }).click();
      }
      await until(page, () => st.posts.length === 1, 'the request');
      await form.getByRole('button', { name: 'Cancel' }).click(); await finishCancel(page);
      await page.getByRole('button', { name: 'Correct', exact: true }).nth(1).click();
      await form.getByRole('heading', { name: /^Correct: /i }).waitFor({ timeout: 3000 });
      await form.locator('input[name="quantity"]').fill('6');
      release();
      await page.getByText(which === 'rebook' ? /Booked again at MC-SYN · .* · shift S2\./ : 'Correction sent for verification.').waitFor({ timeout: 4000 });
      await page.waitForTimeout(400);
      assert.equal(await form.getByRole('heading', { name: /^Correct: /i }).count(), 1, 'the form the person moved to is still there (' + which + ')');
      assert.equal(await form.locator('input[name="quantity"]').inputValue(), '6', 'with what they typed');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M3: booked again for an earlier day: the machines are those of that day and shift (the server's list), not today's. */
async function backdatedRoster(browser, base) {
  const st = { errors: [] };
  const ret = returnedView(660, mc, date, 'S1', mcReject, 'WrongDateShift');
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret],
    machines: (code, u) => code === mc.code && u.searchParams.get('date') === earlier ? [{ id: 9, code: 'SYN-M9-OLD', name: 'Synthetic machine 9 (moved since)' }] : [] });
  try {
    const dlg = page.locator('#dlg'), form = page.locator('#app form');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Production day').fill(earlier);
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByRole('heading', { name: /^Book again: /i }).waitFor({ timeout: 3000 });
    const read = st.reads.filter(r => r.includes('/stations/')).pop() || '';
    assert.match(read, new RegExp(`/stations/${mc.code}/machines\\?date=${earlier}&shift=S2$`));
    assert.equal(await form.locator('input[name="machineId"][value="9"]').count(), 1, 'the machine of that day is offered');
    assert.equal(await form.locator('input[name="machineId"][value="1"]').count(), 0, "today's machine is not");
    await form.locator('input[name="machineId"][value="9"]').check({ force: true });
    await shot(page, 'r58_maker_rebook_backdated_machines');
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.length === 1, 'the request');
    assert.equal(st.posts[0].body.payload.machineId, 9);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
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
      allocationPublishing: !!routes.allocations, userId, displayName: 'Synthetic ' + role, registerRole: role, synthetic: true, stations: [], openShift: null, shops, alternates: [], shopMachines: [{ id: 1, shopId: 2, code: 'SYN-M1', name: 'Synthetic machine 1', stationCode: mc.code, isActive: true }], people, approvalLevels: 2 } } });
    if (p.endsWith('/models')) return route.fulfill({ json: models });
    if (p.endsWith('/allocations') && routes.allocations) return routes.allocations(route);
    if (p.endsWith('/review/summary') && routes.summary) return route.fulfill({ json: routes.summary(url) });
    if (p.endsWith('/submissions/counts') && routes.counts) return route.fulfill({ json: routes.counts(url) });
    if (p.endsWith('/submissions/behind') && routes.behind) { const a = await routes.behind(url); return a && a.status ? route.fulfill({ status: a.status, json: a.json }) : route.fulfill({ json: a }); }
    if (p.endsWith('/submissions') && method === 'GET' && routes.list) return route.fulfill({ json: routes.list(url) });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  return { context, page };
}
const summaryEntry = (n, payload, status = 'Verified') => ({ submissionId: uuid(n), version: 1, status, statusText: 'Verified (correct entry), awaiting approval', createdAt: `${date}T07:${String(n % 60).padStart(2, '0')}:00Z`,
  createdBy: 7, makerName: 'Demo PE-1', stationCode: mc.code, machineId: 1, quantity: payload.quantity || 1, castingDate: null, verifiedBy: 42, verifierName: 'Demo SI', returnReason: null, returnNote: null, versions: 1, payload });
const group = (key, defect, list) => ({ key, shopId: 2, stationCode: mc.code, productionDate: date, shiftCode: 'S1', kind: 'Rejection', modelId: 1, defect, category: 'MR',
  status: 'Verified', quantity: list.reduce((a, e) => a + e.quantity, 0), unit: 'wheels', entries: list });
const rej = defect => ({ machineId: 1, modelId: 1, category: 'MR', defect, quantity: 1, detectionStage: 'MC', sourceStage: 'MC' });

/** M5: page 2 of the HOD's summary, and page 2 of the amendments, report work that entered behind the cursor since page 1 was read. */
async function arrivedBehind(browser, base) {
  const st = { errors: [] };
  const readAt = `${date}T09:00:00Z`;
  const p1 = [summaryEntry(1, rej('Synthetic Defect A')), summaryEntry(2, rej('Synthetic Defect A'))], p2 = [summaryEntry(3, rej('Synthetic Defect Z'))];
  const am = n => ({ submission: { submissionId: uuid(20000 + n), createdBy: 8, kind: 'Rejection', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${date}T10:${String(Math.floor(n / 60) % 60).padStart(2, '0')}:${String(n % 60).padStart(2, '0')}Z`, amendsSubmissionId: uuid(77), isReversal: false, reason: 'recount (synthetic)',
    versions: [{ versionNo: 1, payload: rej('Synthetic Defect A'), submittedBy: 8, submittedAt: `${date}T10:00:00Z` }], decisions: [] }, statusText: 'Awaiting approval', changesFromPrevious: [] });
  const all = Array.from({ length: 205 }, (_, i) => am(i));
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, {
    summary: u => u.searchParams.get('afterId')
      // R59: by commit watermark; the server lists two, one of them shown on page 1 at the same version (left out by the screen)
      ? { status: 'Verified', twoLevel: true, entries: 1, truncated: false, total: 3, before: 2, groups: [group('z', 'Synthetic Defect Z', p2)], readAt: `${date}T09:05:00Z`, watermark: '1005',
        ...(u.searchParams.get('fromWatermark') === '1000' ? { arrivedBehind: 2, behind: [{ submissionId: p1[0].submissionId, version: 1 }, { submissionId: uuid(50), version: 1 }] } : { arrivedBehind: 0 }) }
      : { status: 'Verified', twoLevel: true, entries: 2, truncated: true, total: 3, before: 0, nextAt: p1[1].createdAt, nextId: p1[1].submissionId, groups: [group('a', 'Synthetic Defect A', p1)], readAt, watermark: '1000', arrivedBehind: 0 },
    list: u => { if (u.searchParams.get('amendments') !== 'true') return []; const at = u.searchParams.get('afterId'); const i = at ? all.findIndex(v => v.submission.submissionId === at) + 1 : 0; return all.slice(i, i + 200); },
    counts: u => u.searchParams.get('amendments') !== 'true' ? [] : [{ shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', count: 205 }],
    behind: u => u.searchParams.get('changedFrom') === '1005' && u.searchParams.get('upToId') === all[199].submission.submissionId
      ? [{ submissionId: all[0].submission.submissionId, version: 1 }, { submissionId: uuid(30001), version: 1 }, { submissionId: uuid(30002), version: 1 }] : [],
  });
  try {
    await page.getByText('Showing bookings 1–2 of 3, oldest first.').waitFor({ timeout: 20000 });
    assert.equal(await page.getByText(/New work arrived on an earlier page/).count(), 0, 'nothing on the first page');
    await page.getByRole('button', { name: 'Next' }).first().click();
    const note = page.getByText('New work arrived on an earlier page (1). Refresh from the first page to see it.');
    await note.waitFor({ timeout: 4000 });
    const read = st.reads.filter(r => r.includes('/review/summary')).pop();
    assert.equal(new URL('http://x' + read).searchParams.get('fromWatermark'), '1000', 'the first page\'s watermark is sent: ' + read);
    await page.evaluate(() => window.scrollTo(0, 0));
    await shot(page, 'r58_hod_summary_new_work_behind', false);
    // the amendments' own page 2: their first page was last read with the summary's page 2 (read at 09:05), so that is the time sent
    const sec = page.locator('section', { has: page.getByRole('heading', { name: 'Amendments and reversals to approve (205)' }) });
    await sec.getByRole('button', { name: 'Next' }).click();
    await page.getByText('Showing 201–205 of 205, oldest first.').waitFor({ timeout: 4000 });
    await page.getByText('New work arrived on an earlier page (2). Refresh from the first page to see it.').waitFor({ timeout: 4000 });
    // refresh from the first page
    await page.getByRole('button', { name: 'Refresh from the first page' }).first().click();
    await page.getByText('Showing bookings 1–2 of 3, oldest first.').waitFor({ timeout: 4000 });
    assert.ok(!st.reads.filter(r => r.includes('/review/summary')).pop().includes('afterId'), 'read again from the first page');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** L1: with one level, the rebook says it goes for approval (dialog and confirmation). */
async function oneLevelWords(browser, base) {
  const st = { errors: [] };
  const ret = returnedView(670, mc, date, 'S1', mcReject, 'WrongDateShift');
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret], levels: 1 });
  try {
    const dlg = page.locator('#dlg'), form = page.locator('#app form');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByText(/the new entry goes for approval\.$/).waitFor({ timeout: 3000 });
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByRole('button', { name: 'Book again' }).click();
    await page.getByText(/Booked again at MC-SYN · .* · shift S2\. It goes for approval\./).waitFor({ timeout: 4000 });
    assert.equal(await page.getByText(/goes to verification/).count(), 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { versionChanged, receiptCheck, categoryAsked, returnedPaged, storageFails, lateAnswer, backdatedRoster, arrivedBehind, oneLevelWords };
module.exports = async function r58(browser, base) {
  for (const f of Object.values(checks)) await f(browser, base);
};
module.exports.checks = checks;
// R59: the synthetic screens and answers, shared with r59_workflow.js
module.exports.helpers = { catalogue, makerPage, reviewerPage, returnedView, receipt, uuid, mcReject, ptReject, mc, pt, gdc, date, other, earlier, until, kept, summaryEntry, group, rej, ctxOpts };
