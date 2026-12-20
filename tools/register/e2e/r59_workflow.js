// R59 (Astra's review of R58): the maker's kept rebook requests and the reviewer's earlier-page check, with synthetic loopback API
// answers (no database). Every name, model and figure is synthetic. Each check fails on the R58 screens and passes on R59:
//   legacyUnknown   a request kept by R57 (no source version, quantity 4) for a booking now returned at version 2 (quantity 7):
//                   moved into its own record, never sent (also after a reload), shown with both quantities; starting again opens 7
//   lookupGuards    an empty 200 answer, another maker's booking, an unrelated booking, a failed read, or a replacement that is not
//                   this maker's keep the request; the Void link plus a matching replacement settles it
//   receiptRules    one comparison for the send and later checks: an unrequested remark, a changed quantity or kind, or a removed
//                   field do not confirm; a blank note and an explicit empty field do; a real conflict stays in view
//   twoTabs         tab A's check is held, tab B keeps a newer request for the same booking, A's answer arrives: B's request survives;
//                   two bookings are settled independently
//   reloadMidSend   a reload after the durable write while the request is on its way: the request is listed, nothing is resent
//                   on its own, and "Check rebook" offers the same request again
//   lateAnswers     a held roster read and a held "Check rebook": another form opened meanwhile keeps its 17; storage is settled
//   pagesUnchecked  a later page whose earlier pages could not be checked says so and offers Retry (summary and amendments)
'use strict';
const assert = require('node:assert/strict');
const { helpers: H } = require('./r58_workflow.js');
const { makerPage, reviewerPage, returnedView, receipt, uuid, mcReject, mc, date, until, kept, summaryEntry, group, rej } = H;

const shot = async (page, name, fullPage = true) => { if (process.env.R59_SHOTS) await page.evaluate(() => window.scrollTo(0, 0)).then(() => page.screenshot({ path: require('node:path').join(process.env.R59_SHOTS, name + '.jpg'), type: 'jpeg', quality: 80, fullPage })); };
const rebookPosts = st => st.posts.filter(p => p.path.endsWith('/rebook'));
/** A returned booking at version 2: version 1 had quantity 4, version 2 has quantity 7. */
const returnedV2 = n => {
  const v = returnedView(n, mc, date, 'S1', { ...mcReject, quantity: 7 }, 'WrongDateShift');
  v.submission.currentVersion = 2;
  v.submission.versions = [{ versionNo: 1, payload: { ...mcReject, quantity: 4 }, submittedBy: 7, submittedAt: `${date}T07:10:00Z` }, { versionNo: 2, payload: { ...mcReject, quantity: 7 }, submittedBy: 7, submittedAt: `${date}T07:40:00Z` }];
  v.submission.decisions = [{ decision: 'Return', decidedBy: 42, decidedAt: `${date}T07:30:00Z`, versionNo: 1, reasonCode: 'WrongQuantity' }, { decision: 'Return', decidedBy: 42, decidedAt: `${date}T08:05:00Z`, versionNo: 2, reasonCode: 'WrongDateShift' }];
  return v;
};
/** A kept request seeded into this tablet's storage once per tab (a reload does not seed it again). */
const seed = (records, legacy) => {
  const key = legacy ? 'rjwl.register.rebook.7' : null;
  return `(() => { if (sessionStorage.getItem('r59.seeded')) return; sessionStorage.setItem('r59.seeded', '1');
    const recs = ${JSON.stringify(records)};
    ${key ? `localStorage.setItem('${key}', JSON.stringify(recs));` : `for (const [o, r] of Object.entries(recs)) localStorage.setItem('rjwl.register.rb2.' + location.host + '.7.' + o, JSON.stringify(r));`} })()`;
};
const request = (id, origStation, q, extra = {}) => ({ id, body: { stationCode: origStation, productionDate: date, shiftCode: 'S2', payload: { ...mcReject, quantity: q }, note: null }, ...extra });
const voidedLinked = (v, to) => ({ json: { submission: { ...v.submission, status: 'Voided', decisions: [...v.submission.decisions, { decision: 'Void', decidedBy: 7, decidedAt: `${date}T09:00:00Z`, versionNo: v.submission.currentVersion, duplicateOf: to }] }, statusText: 'Rebooked' } });
const pendingCard = page => page.locator('section', { has: page.getByRole('heading', { name: /^Pending rebooks/i }) });

async function legacyUnknown(browser, base) {
  const st = { errors: [] };
  const ret = returnedV2(700), orig = ret.submission.submissionId;
  const old = uuid(9001);
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret], one: id => id === orig ? { json: ret } : null,
    init: seed({ [orig]: { id: old, body: { stationCode: mc.code, productionDate: date, shiftCode: 'S2', payload: { ...mcReject, quantity: 4 }, note: null }, at: `${date}T08:30:00Z` } }, true) });
  try {
    await pendingCard(page).getByRole('heading', { name: 'Pending rebooks (1)' }).waitFor({ timeout: 5000 });
    const recs = await kept(page);
    assert.equal(recs[orig] && recs[orig].id, old, 'moved into its own record');
    assert.equal(recs[orig].expectedVersion, null, 'its version stays unknown');
    assert.equal(await page.evaluate(() => localStorage.getItem('rjwl.register.rebook.7')), null, 'the old map is emptied');
    await pendingCard(page).getByText(/without the version it was made from/).first().waitFor({ timeout: 3000 });
    await shot(page, 'r59_maker_legacy_pending_rebook');
    await page.reload();
    await pendingCard(page).getByRole('heading', { name: 'Pending rebooks (1)' }).waitFor({ timeout: 5000 });
    await page.waitForTimeout(500);
    assert.equal(rebookPosts(st).length, 0, 'nothing is sent, before or after the reload');
    // the booking: both quantities, and only a fresh start
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    const dlg = page.locator('#dlg');
    await dlg.getByText(/\(quantity 4\) was kept by an earlier version .* The booking is now version 2 \(quantity 7\)\./).waitFor({ timeout: 3000 });
    await shot(page, 'r59_maker_legacy_both_quantities', false);
    await dlg.getByRole('button', { name: 'Start again from this booking' }).click();
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    const form = page.locator('#app form');
    assert.equal(await form.locator('input[name="quantity"]').inputValue(), '7', 'starting again opens with 7');
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => rebookPosts(st).length === 1, 'the new request');
    const body = rebookPosts(st)[0].body;
    assert.equal(body.expectedVersion, 2); assert.equal(body.payload.quantity, 7); assert.notEqual(body.submissionId, old, 'a new number');
    assert.ok(!st.posts.some(p => p.body && p.body.payload && p.body.payload.quantity === 4), 'nothing ever sent 4');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function lookupGuards(browser, base) {
  const ret = returnedView(710, mc, date, 'S1', mcReject, 'WrongDateShift'), orig = ret.submission.submissionId, rid = uuid(9101);
  const rec = request(rid, mc.code, 4, { expectedVersion: 1, rev: 1, v: 2, kind: 'Rejection' });
  const good = receipt({ submissionId: rid, ...rec.body });
  const cases = {
    'an empty 200 answer': () => ({ json: {} }),
    'another maker\'s booking': () => ({ json: { submission: { ...ret.submission, createdBy: 8 } } }),
    'an unrelated booking': () => ({ json: { submission: { ...ret.submission, submissionId: uuid(711) } } }),
    'a failed read': () => 'abort',
    'a replacement of another maker': id => id === orig ? voidedLinked(ret, rid) : { json: { submission: { ...good.submission, createdBy: 8 } } },
    'an unrelated replacement': id => id === orig ? voidedLinked(ret, rid) : { json: { submission: { ...good.submission, submissionId: uuid(9102) } } },
  };
  for (const [what, ans] of Object.entries(cases)) {
    const st = { errors: [] };
    const { context, page } = await makerPage(browser, base, st, { returned: [], one: id => id === orig || id === rid ? ans(id) : null, init: seed({ [orig]: rec }) });
    try {
      await pendingCard(page).waitFor({ timeout: 5000 });
      await page.waitForTimeout(400);
      assert.equal(Object.keys(await kept(page)).length, 1, what + ': kept after the sweep');
      await pendingCard(page).getByRole('button', { name: 'Check rebook' }).click();
      await page.getByText(/request stays on this tablet/i).first().waitFor({ timeout: 3000 });
      assert.equal(Object.keys(await kept(page)).length, 1, what + ': kept after Check rebook');
      assert.deepEqual(st.errors, []);
    } catch (e) { e.message = what + ': ' + e.message; throw e; } finally { await context.close(); }
  }
  // the Void link and a matching replacement: settled
  const st = { errors: [] };
  const { context, page } = await makerPage(browser, base, st, { returned: [], one: id => id === orig ? voidedLinked(ret, rid) : id === rid ? { json: good } : null, init: seed({ [orig]: rec }) });
  try {
    await page.getByText(new RegExp(`Booked again at MC-SYN · .* · shift S2 \\(entry ${rid.slice(0, 8)}\\)\\.`)).waitFor({ timeout: 5000 });
    assert.deepEqual(await kept(page), {});
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function receiptRules(browser, base) {
  const variants = [
    ['an unrequested remark', b => ({ payload: { ...b.payload, remarks: 'added by the server' } }), false],
    ['a changed quantity', b => ({ payload: { ...b.payload, quantity: b.payload.quantity + 1 } }), false],
    ['a removed field', b => { const p = { ...b.payload }; delete p.defect; return { payload: p }; }, false],
    ['another kind', () => ({ kind: 'Rework' }), false],
    ['a blank note and an explicit empty field', b => ({ payload: { ...b.payload, remarks: null, wheelId: '  ' }, note: '   ' }), true],
  ];
  for (const [what, change, confirms] of variants) {
    const st = { errors: [] };
    const ret = returnedView(720, mc, date, 'S1', mcReject, 'WrongDateShift'), orig = ret.submission.submissionId;
    let stored = null;
    const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret],
      rebook: b => { const c = change(b); const r = receipt({ ...b, payload: c.payload || b.payload, note: c.note !== undefined ? c.note : b.note }); if (c.kind) r.submission.kind = c.kind; stored = r; return { json: r }; },
      one: id => id === orig && stored ? voidedLinked(ret, stored.submission.submissionId) : stored && id === stored.submission.submissionId ? { json: stored } : null });
    try {
      const dlg = page.locator('#dlg'), form = page.locator('#app form');
      await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
      await dlg.getByLabel('Shift').selectOption('S2');
      await dlg.getByRole('button', { name: 'Next' }).click();
      await form.getByRole('button', { name: 'Book again' }).click();
      await until(page, () => rebookPosts(st).length === 1, 'the request');
      if (confirms) {
        await page.getByText(/Booked again at MC-SYN · .* · shift S2\. It goes to verification\./).waitFor({ timeout: 4000 });
        assert.deepEqual(await kept(page), {}, what + ' confirms');
      } else {
        await form.getByText(/not with the entry this request asked for/).waitFor({ timeout: 4000 });
        assert.equal(Object.keys(await kept(page)).length, 1, what + ' does not confirm');
        // the later check uses the same rule: the entry the server holds differs, so the request stays, marked, in view
        await form.getByRole('button', { name: 'Cancel' }).click();
        if (what === 'another kind') {
          // an entry of another kind is not this request's replacement at all: the answer says nothing, the request stays as it was
          await pendingCard(page).getByText(/was not about this booking and request/).waitFor({ timeout: 4000 });
          assert.ok(!(await kept(page))[orig].conflict);
        } else {
          await pendingCard(page).getByText(/The server holds entry .* with other values/).waitFor({ timeout: 4000 });
          assert.ok((await kept(page))[orig].conflict, what + ': marked as a conflict');
        }
        if (what === 'an unrequested remark') await shot(page, 'r59_maker_rebook_conflict_kept');
      }
      assert.deepEqual(st.errors, []);
    } catch (e) { e.message = what + ': ' + e.message; throw e; } finally { await context.close(); }
  }
}

async function twoTabs(browser, base) {
  const ret = returnedView(730, mc, date, 'S1', mcReject, 'WrongDateShift'), O = ret.submission.submissionId;
  const ret2 = returnedView(731, mc, date, 'S1', mcReject, 'WrongDateShift'), O2 = ret2.submission.submissionId;
  const r1 = request(uuid(9301), mc.code, 4, { expectedVersion: 1, rev: 1, v: 2, kind: 'Rejection' });
  const r2 = request(uuid(9302), mc.code, 4, { expectedVersion: 1, rev: 1, v: 2, kind: 'Rejection' });
  const closed = { json: { submission: { ...ret.submission, status: 'Approved' } } };
  let release; const held = new Promise(r => { release = r; });
  const stA = { errors: [] }, stB = { errors: [] };
  const { context, page: a } = await makerPage(browser, base, stA, { returned: [], one: id => id === O ? held.then(() => closed) : id === O2 ? { json: { submission: { ...ret2.submission, status: 'Approved' } } } : null,
    init: seed({ [O]: r1, [O2]: r2 }) });
  try {
    await until(a, () => stA.reads.some(r => r.endsWith('/submissions/' + O)), 'tab A asks about the first booking');
    // tab B keeps a newer request for the same booking (under the same lock the register uses)
    const { page: b } = await makerPage(browser, base, stB, { ctx: context, returned: [], one: () => 'abort' });
    const newer = { ...request(uuid(9303), mc.code, 5), expectedVersion: 2, rev: 1, v: 2, kind: 'Rejection', savedAt: `${date}T09:30:00Z` };
    await b.evaluate(([o, rec]) => navigator.locks.request('rjwl-rb2-' + location.host + '-7', () => localStorage.setItem('rjwl.register.rb2.' + location.host + '.7.' + o, JSON.stringify(rec))), [O, newer]);
    release();
    await until(a, async () => !(await kept(a))[O2], 'the second booking settled on its own');
    const after = await kept(a);
    assert.equal(after[O] && after[O].id, newer.id, 'the newer request of tab B survives the settled answer of tab A');
    assert.equal(after[O2], undefined);
    assert.deepEqual(stA.errors, []); assert.deepEqual(stB.errors, []);
  } finally { await context.close(); }
}

async function reloadMidSend(browser, base) {
  const st = { errors: [] };
  const ret = returnedView(740, mc, date, 'S1', mcReject, 'WrongDateShift'), orig = ret.submission.submissionId;
  const { context, page } = await makerPage(browser, base, st, { returned: [ret], shiftList: [ret], rebook: () => new Promise(() => { }), one: id => id === orig ? { json: ret } : null });
  try {
    const dlg = page.locator('#dlg'), form = page.locator('#app form');
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click();
    await dlg.getByLabel('Shift').selectOption('S2');
    await dlg.getByRole('button', { name: 'Next' }).click();
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => rebookPosts(st).length === 1, 'the request on its way');
    const first = rebookPosts(st)[0].body;
    await page.reload();
    await pendingCard(page).getByRole('heading', { name: 'Pending rebooks (1)' }).waitFor({ timeout: 5000 });
    await page.waitForTimeout(600);
    assert.equal(rebookPosts(st).length, 1, 'nothing is resent on its own');
    await pendingCard(page).getByRole('button', { name: 'Check rebook' }).click();
    await dlg.getByRole('button', { name: 'Send the same request again' }).click();
    await until(page, () => rebookPosts(st).length === 2, 'sent again on purpose');
    assert.deepEqual(rebookPosts(st)[1].body, first, 'the same request');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function lateAnswers(browser, base) {
  // a held roster read: the person opens another booking's correction and types 17
  {
    const st = { errors: [] };
    let release; const held = new Promise(r => { release = r; });
    const a = returnedView(750, mc, date, 'S1', mcReject, 'WrongDateShift'), b = returnedView(751, mc, date, 'S1', { ...mcReject, quantity: 7 }, 'WrongQuantity');
    const { context, page } = await makerPage(browser, base, st, { returned: [a, b], shiftList: [a, b], machines: () => null });
    await page.route('**/api/register/stations/*/machines*', async route => { await held; route.fulfill({ json: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] }); });
    try {
      const dlg = page.locator('#dlg'), form = page.locator('#app form');
      await page.getByRole('button', { name: 'Wrong station, day or shift?' }).first().click();
      await dlg.getByLabel('Shift').selectOption('S2');
      await dlg.getByRole('button', { name: 'Next' }).click();
      await page.getByRole('button', { name: 'Correct', exact: true }).nth(1).click();
      await form.locator('input[name="quantity"]').fill('17');
      release();
      await page.waitForTimeout(600);
      assert.equal(await form.getByRole('heading', { name: /^Correct: /i }).count(), 1, 'the correction stays open');
      assert.equal(await form.locator('input[name="quantity"]').inputValue(), '17');
      assert.equal(await page.getByRole('heading', { name: /^Book again/i }).count(), 0, 'the late roster opened nothing');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // a held "Check rebook": its answer settles the storage but leaves the form and the 17
  {
    const st = { errors: [] };
    const a = returnedView(760, mc, date, 'S1', mcReject, 'WrongDateShift'), b = returnedView(761, mc, date, 'S1', { ...mcReject, quantity: 7 }, 'WrongQuantity');
    const orig = a.submission.submissionId, rid = uuid(9601);
    const rec = request(rid, mc.code, 4, { expectedVersion: 1, rev: 1, v: 2, kind: 'Rejection' });
    const good = receipt({ submissionId: rid, ...rec.body });
    let release; const held = new Promise(r => { release = r; });
    let checks = 0;
    const { context, page } = await makerPage(browser, base, st, { returned: [a, b], shiftList: [a, b], init: seed({ [orig]: rec }),
      one: id => id === orig ? (checks++ === 0 ? { json: a } : held.then(() => voidedLinked(a, rid))) : id === rid ? { json: good } : null });
    try {
      const form = page.locator('#app form');
      await pendingCard(page).getByRole('heading', { name: 'Pending rebooks (1)' }).waitFor({ timeout: 5000 });
      await until(page, () => checks >= 1, 'the first sweep');
      await page.waitForTimeout(300);
      await pendingCard(page).getByRole('button', { name: 'Check rebook' }).click();
      await until(page, () => checks >= 2, 'the held check');
      await page.getByRole('button', { name: 'Correct', exact: true }).nth(1).click();
      await form.locator('input[name="quantity"]').fill('17');
      release();
      await until(page, async () => Object.keys(await kept(page)).length === 0, 'the storage settled');
      await page.waitForTimeout(300);
      assert.equal(await form.getByRole('heading', { name: /^Correct: /i }).count(), 1, 'the correction stays open');
      assert.equal(await form.locator('input[name="quantity"]').inputValue(), '17');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

async function pagesUnchecked(browser, base) {
  const st = { errors: [] };
  const p1 = [summaryEntry(1, rej('Synthetic Defect A')), summaryEntry(2, rej('Synthetic Defect A'))], p2 = [summaryEntry(3, rej('Synthetic Defect Z'))];
  const am = n => ({ submission: { submissionId: uuid(40000 + n), createdBy: 8, kind: 'Rejection', stationCode: mc.code, shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${date}T10:${String(Math.floor(n / 60) % 60).padStart(2, '0')}:${String(n % 60).padStart(2, '0')}Z`, amendsSubmissionId: uuid(77), isReversal: false, reason: 'recount (synthetic)',
    versions: [{ versionNo: 1, payload: rej('Synthetic Defect A'), submittedBy: 8, submittedAt: `${date}T10:00:00Z` }], decisions: [] }, statusText: 'Awaiting approval', changesFromPrevious: [] });
  const all = Array.from({ length: 203 }, (_, i) => am(i));
  let summaryLater = 0, behindCalls = 0;
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, {
    // page 2 of the summary: the first answer cannot list what arrived behind (no list); the retry can
    summary: u => u.searchParams.get('afterId')
      ? (summaryLater++ === 0 ? { status: 'Verified', twoLevel: true, entries: 1, truncated: false, total: 3, before: 2, groups: [group('z', 'Synthetic Defect Z', p2)], watermark: '2005', arrivedBehind: 0 }
        : { status: 'Verified', twoLevel: true, entries: 1, truncated: false, total: 3, before: 2, groups: [group('z', 'Synthetic Defect Z', p2)], watermark: '2006', arrivedBehind: 0, behind: [] })
      : { status: 'Verified', twoLevel: true, entries: 2, truncated: true, total: 3, before: 0, nextAt: p1[1].createdAt, nextId: p1[1].submissionId, groups: [group('a', 'Synthetic Defect A', p1)], watermark: '2000', arrivedBehind: 0 },
    list: u => { if (u.searchParams.get('amendments') !== 'true') return []; const at = u.searchParams.get('afterId'); const i = at ? all.findIndex(v => v.submission.submissionId === at) + 1 : 0; return all.slice(i, i + 200); },
    counts: u => u.searchParams.get('amendments') !== 'true' ? [] : [{ shopId: 2, productionDate: date, shiftCode: 'S1', status: 'Submitted', count: 203 }],
    // the amendments' check fails once, then answers
    behind: () => behindCalls++ === 0 ? { status: 500, json: { title: 'synthetic failure' } } : [],
  });
  try {
    const unchecked = page.getByText('Earlier pages could not be checked for work that arrived after they were read.');
    await page.getByText('Showing bookings 1–2 of 3, oldest first.').waitFor({ timeout: 20000 });
    assert.equal(await unchecked.count(), 0);
    await page.getByRole('button', { name: 'Next' }).first().click();
    await unchecked.first().waitFor({ timeout: 4000 });
    await shot(page, 'r59_hod_earlier_pages_unchecked', false);
    await page.getByRole('button', { name: 'Retry' }).first().click();
    await until(page, async () => summaryLater >= 2 && (await unchecked.count()) === 0, 'the summary checked on retry');
    // the amendments' page 2: a failed check is shown, never read as "nothing arrived"
    const sec = page.locator('section', { has: page.getByRole('heading', { name: 'Amendments and reversals to approve (203)' }) });
    await sec.getByRole('button', { name: 'Next' }).click();
    await page.getByText('Showing 201–203 of 203, oldest first.').waitFor({ timeout: 4000 });
    await sec.getByText('Earlier pages could not be checked for work that arrived after they were read.').waitFor({ timeout: 4000 });
    await sec.getByRole('button', { name: 'Retry' }).click();
    await until(page, async () => behindCalls >= 2 && (await sec.getByText(/could not be checked/).count()) === 0, 'the amendments checked on retry');
    const call = st.reads.filter(r => r.includes('/submissions/behind')).pop();
    assert.equal(new URL('http://x' + call).searchParams.get('changedFrom'), '2006', 'the watermark of the amendments\' first page, as last read');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** Section 9 A4: the 12 directed moves among GDC, MC, PT and FI, and the moves into and out of Post Operations and between MR
 *  and CRAM, through the screen's own fitFor (the form a rebook opens at the target station), extracted from register.js and run
 *  in a sandbox with a synthetic catalogue. Each move must leave only what the target books: its categories, its own defect list,
 *  machines only where the stage has them, the casting day and shift only at PT and FI, and Warm-Up only at GDC. */
async function directedMoves() {
  const vm = require('node:vm');
  const src = require('node:fs').readFileSync(require('node:path').join(__dirname, '../../../src/Quality.Api/wwwroot/register/b14/register.js'), 'utf8');
  const cut = (from, to) => { const a = src.indexOf(from), b = src.indexOf(to, a); assert.ok(a > 0 && b > a, 'register.js: ' + from); return src.slice(a, b); };
  const helpers = cut('  const POINTS0 = ', '  /** R59: the catalogue version');
  const fit = cut('  function fitFor(kind, p0, station, machines) {', '  /** Sends one rebook request');
  const dies = cut('  const dieCats = ', '  const cavityStrict');   // R59 revised: MR joins the die categories under the plant workflow
  const opt = (stage, category, name, extra) => ({ stage, category, name, ...extra });
  const catalogue = {
    'GDC-1': [opt('GDC', 'Casting', 'Cold Shot'), opt('GDC', 'Casting', 'Shared casting'), opt('GDC', 'ReworkCause', 'Rcm fault 1', { operation: 'WELD' })].map(o => o.category === 'ReworkCause' ? { ...o, stage: 'G12' } : o),
    'PO-1': [opt('PO', 'Casting', 'Post-op fault 1'), opt('PO', 'Casting', 'Shared casting')],
    'MC-1': [opt('MC', 'MR', 'CHATTERING'), opt('MC', 'CRAM', 'AIR LEAKAGE'), opt('MC', 'CRAM', 'Shared CRAM'),
      opt('G3A', 'ReworkCause', 'Chatter fault 1', { operation: 'GROOVE' }), opt('G3B4', 'ReworkCause', 'Weld fault 1', { operation: 'WELD' })],
    'PT-1': [opt('PT', 'CRAM', 'POROSITY'), opt('PT', 'CRAM', 'Shared CRAM'), opt('G3B4', 'ReworkCause', 'Weld fault 1', { operation: 'WELD' })],
    'FI-1': [opt('FI', 'CRAM', 'PAINT PEEL OFF'), opt('FI', 'CRAM', 'Shared CRAM'), opt('G5', 'ReworkCause', 'Weld fault 1', { operation: 'WELD' })],
  };
  const sb = { S: { ctx: {}, catalogue }, tr: x => x, T: x => x };
  vm.createContext(sb);
  vm.runInContext(helpers + dies + fit + '\nthis.fitFor = fitFor; this.catsAt = catsAt;', sb);
  const st = { GDC: { code: 'GDC-1', stage: 'GDC', machines: [{ id: 11 }] }, PO: { code: 'PO-1', stage: 'PO', machines: [] },
    MC: { code: 'MC-1', stage: 'MC', machines: [{ id: 21 }] }, PT: { code: 'PT-1', stage: 'PT', machines: [] }, FI: { code: 'FI-1', stage: 'FI', machines: [] } };
  const from = {
    GDC: { category: 'Casting', defect: 'Shared casting', machineId: 11, modelId: 1, dieId: 5, quantity: 1, detectionStage: 'GDC', sourceStage: 'GDC', bookingPoint: '1' },
    MC: { category: 'CRAM', defect: 'Shared CRAM', machineId: 21, modelId: 1, dieId: 5, quantity: 1, detectionStage: 'MC', sourceStage: 'GDC', bookingPoint: '3B' },
    PT: { category: 'CRAM', defect: 'POROSITY', modelId: 1, dieId: 5, castingDate: '2032-03-01', castingShift: 'S1', quantity: 1, detectionStage: 'PT', sourceStage: 'GDC', bookingPoint: '4' },
    FI: { category: 'CRAM', defect: 'Shared CRAM', modelId: 1, dieId: 5, castingDate: '2032-03-01', castingShift: 'S2', quantity: 1, detectionStage: 'FI', sourceStage: 'GDC', bookingPoint: '5' },
  };
  const invariant = (label, t, r) => {
    const cats = [...sb.catsAt(t)];
    assert.ok(!r.category || cats.includes(r.category), `${label}: category ${r.category} is booked at ${t}`);
    assert.ok(!r.defect || catalogue[st[t].code].some(o => o.category === r.category && o.name === r.defect), `${label}: defect ${r.defect} is on ${t}'s list`);
    assert.ok(!['PO', 'PT', 'FI'].includes(t) || r.machineId === undefined, `${label}: no machine at ${t}`);
    assert.ok(r.machineId === undefined || st[t].machines.some(m => m.id === r.machineId), `${label}: only a machine of ${t}`);
    assert.ok(['PT', 'FI'].includes(t) || (r.castingDate === undefined && r.castingShift === undefined), `${label}: casting day and shift only at PT and FI`);
    assert.ok(r.category !== 'WarmUp' || t === 'GDC', `${label}: Warm-Up only at GDC`);
    assert.equal(r.detectionStage, undefined); assert.equal(r.sourceStage, undefined); assert.equal(r.bookingPoint, undefined, `${label}: the booking point is derived again`);
    assert.equal(r.quantity, 1); assert.equal(r.modelId, 1);
  };
  const four = ['GDC', 'MC', 'PT', 'FI']; let n = 0;
  for (const a of four) for (const b of four) if (a !== b) { invariant(`${a}→${b}`, b, sb.fitFor('Rejection', from[a], st[b])); n++; }
  assert.equal(n, 12, 'twelve directed moves');
  const R = (a, b) => sb.fitFor('Rejection', from[a] || a, st[b]);
  // specific outcomes
  assert.equal(R('PT', 'GDC').category, undefined, 'PT → GDC asks again: never becomes Warm-Up');
  assert.equal(R('PT', 'FI').defect, undefined, 'POROSITY is not on the FI list');
  assert.equal(R('MC', 'PT').defect, 'Shared CRAM', 'a CRAM defect both lists hold is kept');
  assert.equal(R('GDC', 'MC').category, undefined, 'casting is not booked at machining: asked again');
  assert.equal(R('GDC', 'MC').dieId, 5, 'the die is kept until a category is chosen');
  assert.equal(R('MC', 'GDC').machineId, undefined, 'a machining machine is not a GDC machine');
  assert.equal(R('FI', 'PT').castingShift, 'S2', 'PT and FI keep the casting day and shift');
  // Post Operations
  const warm = { ...from.GDC, category: 'WarmUp', defect: undefined };
  const toPo = sb.fitFor('Rejection', warm, st.PO); invariant('GDC Warm-Up→PO', 'PO', toPo);
  assert.equal(toPo.category, 'Casting', 'PO books casting only: Warm-Up becomes the one category asked');
  const castToPo = sb.fitFor('Rejection', from.GDC, st.PO); invariant('GDC→PO', 'PO', castToPo); assert.equal(castToPo.defect, 'Shared casting');
  const poToGdc = sb.fitFor('Rejection', { ...from.GDC, defect: 'Post-op fault 1', machineId: undefined, bookingPoint: '2', detectionStage: 'PO' }, st.GDC);
  invariant('PO→GDC', 'GDC', poToGdc); assert.equal(poToGdc.category, 'Casting'); assert.equal(poToGdc.defect, undefined, 'a PO-only fault is not on the GDC list');
  // MR and CRAM: a machining booking keeps its own category; an MR booking taken to PT is asked again as CRAM without its MR defect
  const mr = { ...from.MC, category: 'MR', defect: 'CHATTERING', dieId: undefined, bookingPoint: '3A' };
  const mrToPt = sb.fitFor('Rejection', mr, st.PT); invariant('MR→PT', 'PT', mrToPt); assert.equal(mrToPt.category, 'CRAM'); assert.equal(mrToPt.defect, undefined);
  const mrStays = sb.fitFor('Rejection', mr, st.MC); assert.equal(mrStays.category, 'MR'); assert.equal(mrStays.defect, 'CHATTERING');
  // rework: kept only where the target books the same rework group with the same operation and phenomenon
  const rw = { reworkStage: 'G3B4', reworkOperation: 'WELD', defect: 'Weld fault 1', operations: 2, bookingPoint: '3B', modelId: 1 };
  const rwPt = sb.fitFor('Rework', rw, st.PT); assert.equal(rwPt.reworkStage, 'G3B4'); assert.equal(rwPt.bookingPoint, '4', '3B → 4: same group, point derived again');
  for (const t of ['GDC', 'FI', 'PO']) { const r = sb.fitFor('Rework', rw, st[t]); assert.equal(r.reworkStage, undefined, `G3B4 rework is not booked at ${t}`); assert.equal(r.defect, undefined); assert.equal(r.operations, 2); }
  const g3a = { reworkStage: 'G3A', reworkOperation: 'GROOVE', defect: 'Chatter fault 1', operations: 1, bookingPoint: '3A' };
  for (const t of ['GDC', 'PT', 'FI']) assert.equal(sb.fitFor('Rework', g3a, st[t]).reworkStage, undefined, `G3A rework stays at machining, not ${t}`);
}

const checks = { directedMoves, legacyUnknown, lookupGuards, receiptRules, twoTabs, reloadMidSend, lateAnswers, pagesUnchecked };
module.exports = async function r59(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
