// R128: what the tablet says and keeps when an action was not recorded. Synthetic answers on loopback, no server.
//   reused_entry_is_kept       409 submission_id_reused for a new entry: kept, said to be NOT saved, never offered as a one-press new entry;
//                              a new number only after a person says both were compared
//   reused_entry_looks_equal   the register's entry reads the same on a look-up: the copy still stays and is not said to be received
//   reused_after_lost_answer   the same answer after an unknown send
//   reused_rebook_is_kept      a rebook refused so keeps its request; sending it again needs a person to compare first
//   reused_change_is_kept      an amendment and a reversal refused so stay with their action, reason and values after the form is left
//   lost_change_is_kept        an amendment with no answer stays; a second one is stopped until it is checked; sent again it has its number
//   refused_change_can_go      after a lost send and a lasting refusal the person may remove it; a request from another tab stops this one; no room, nothing sent
//   switched_off_waits         the register switched off during a send: the entry waits and is sent again (D12)
//   clock_wrong_at_save        a tablet clock minutes wrong: Save says so and keeps the values (D13)
//   clock_refused_can_be_saved a detection time refused for the clock: put right by the measured difference once the maker confirms it (D13)
//   clock_right_again_before_sending  R129: the clock was wrong at Save and right again at the send: the difference seen at Save explains it; without one the entry
//                              says what to do and offers no form that could only be refused; a clock behind, and a right one, too
//   clock_little_ahead_waits   under two minutes ahead: sent again by itself, never refused (D13)
//   casting_cell_first         GDC names the empty casting cell, not the machine (D16)
//   count_awaiting_approval    the handover says a count waits for approval (D15)
//   save_and_next              "Save and book the next" saves once and opens an empty form (R127: an error of the program under the saved form)
//   open_in_sight              the review table keeps Open in sight at 390 and 800 (R127: cut or off the screen); after Escape or Cancel on
//                              "Wrong Entry" the focus is on that button again (R127: on the page)
//   nothing_under_open         R129: no column lies under Open at 1280, 800 and 390; on a phone every figure stands under its heading; Hindi has the button's word
//   group_refusal_words        R129: a refused selection says once that nothing was decided, in Hindi too, with the day as on the other screens
//   dashboard                  every control of the dashboard is 44 px high on a touch tablet; no cavity link; the count template names S1 and S2
//   words                      role names, changed fields in words, one booking, an empty Punch card, Hindi notes (D17, L22)
// Run alone: node tools/register/e2e/r128_tablet.js [check names]
'use strict';
const assert = require('node:assert/strict');
const H = require('./r124_offline').helpers, W = require('./r58_workflow').helpers;
const sleep = ms => new Promise(r => setTimeout(r, ms));
const until = async (f, what, ms = 8000) => { const end = Date.now() + ms; for (;;) { const v = await f(); if (v) return v; if (Date.now() > end) throw Error('not reached: ' + what); await sleep(60); } };
const text = p => p.locator('#app').innerText();
const hindi = async (p, on) => { await p.evaluate(on => { localStorage.setItem('qr.lang', on ? 'hi' : 'en'); I18N.set(on ? 'hi' : 'en'); }, on); };
const REUSED = { status: 409, json: { title: 'This submission id was already used for a different entry. The phone must make a new one.', status: 409, code: 'submission_id_reused' } };
const NONE = { status: 404, json: { title: 'Entry not found.', status: 404, code: 'not_found' } };
const entryOf = (b, n, who = 42) => ({ submission: { submissionId: b.submissionId, kind: b.kind, stationCode: b.stationCode, productionDate: b.productionDate, shiftCode: b.shiftCode, shopId: 1, status: 'Submitted', currentVersion: 1, createdBy: who,
  createdAt: b.productionDate + 'T07:00:00Z', submittedAt: b.productionDate + 'T07:00:00Z', versions: [{ versionNo: 1, payload: { ...b.payload, countedQuantity: n }, createdBy: who, createdAt: b.productionDate + 'T07:00:00Z' }], decisions: [] }, statusText: 'Submitted', changesFromPrevious: [] });

/** A tablet whose first number is already used in the register by an entry counting `held`; other numbers are taken as usual. */
async function reusedTablet(browser, base, held, first) {
  const m = H.register(), context = await H.tablet(browser, m); let used = null, posts = 0;
  await context.route('**/api/register/submissions', async r => { if (r.request().method() !== 'POST') return r.fallback(); const b = r.request().postDataJSON(); used = used || b;
    if (b.submissionId !== used.submissionId) return r.fallback(); if (++posts === 1 && first) return r.abort('connectionreset'); return r.fulfill(REUSED); });
  await context.route('**/api/register/submissions/*', r => used && r.request().url().endsWith(used.submissionId) ? r.fulfill({ json: entryOf(used, held) }) : r.fallback());
  await context.route('**/api/register/submissions/*/retire', r => r.fulfill({ json: { retired: false, held: entryOf(used, held) } }));
  const a = await H.tab(context, base); await H.form(a, 31); await H.save(a); await H.saved(a);
  await until(async () => { await H.wake(a); await sleep(150); return (await H.rows(a)).some(x => x.state === 'refused'); }, 'the refusal kept on the tablet');
  // The refusal is durable before the asynchronous shift-card redraw. Require
  // the visible refusal as well as the stored one, including after a lost reply.
  await a.locator('li.entry', { hasText: 'NOT saved in the register' }).first().waitFor();
  return { m, context, a, id: () => used.submissionId };
}
async function reused_entry_is_kept(browser, base) {
  const { m, context, a, id } = await reusedTablet(browser, base, 99);
  try {
    const card = a.locator('li.entry', { hasText: 'NOT saved' }).first(); await card.waitFor();
    assert.match(await card.innerText(), /NOT saved in the register: it already holds another entry under this number/);
    assert.equal(await card.locator('code').first().getAttribute('data-id'), id(), 'the entry number is shown');
    assert.equal(await a.getByRole('button', { name: 'Correct and send again' }).count(), 0, 'no one-press new entry');
    const row = (await H.rows(a))[0]; assert.equal(row.payload.countedQuantity, 31); assert.equal(row.code, 'receipt_mismatch');
    await H.wake(a); await sleep(400); await a.reload(); await H.saved(a); await H.wake(a); await sleep(400);
    assert.equal(m.posts.length, 0, 'never sent under another number on its own'); assert.equal((await H.rows(a)).length, 1);
    await card.getByRole('button', { name: 'Compare with the register' }).click(); const dlg = a.locator('#dlg[open]'); await dlg.waitFor();
    const said = await dlg.innerText(); assert.match(said, /On this tablet \(NOT saved\)/i); assert.match(said, /In the register/i); assert.match(said, /31/); assert.match(said, /99/);
    await a.locator('#dlgOk').click(); await dlg.getByText('Nothing was sent.', { exact: false }).waitFor(); assert.equal(m.posts.length, 0);
    await dlg.locator('input[name=compared]').check(); await a.locator('#dlgOk').click();
    await a.locator('input[name=countedQuantity]').waitFor(); assert.equal(await a.locator('input[name=countedQuantity]').inputValue(), '31'); assert.equal(m.posts.length, 0, 'opening the form sends nothing');
    await H.save(a); await until(() => m.held.size === 1, 'the new entry'); assert.notEqual([...m.held.keys()][0], id()); await until(async () => (await H.rows(a)).length === 0, 'nothing stays'); assert.deepEqual(m.errors, []);
    await hindi(a, true); assert.notEqual(await a.evaluate(() => I18N.tr('NOT saved')), 'NOT saved');
  } finally { await context.close(); }
}
async function reused_entry_looks_equal(browser, base) {
  const { m, context, a } = await reusedTablet(browser, base, 31);
  try { for (let i = 0; i < 3; i++) { await H.wake(a); await sleep(250); }
    assert.equal((await H.rows(a)).length, 1, 'the copy stays'); assert.match(await text(a), /NOT saved in the register/); assert.equal(m.posts.length, 0); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}
async function reused_after_lost_answer(browser, base) {
  const { m, context, a } = await reusedTablet(browser, base, 99, 'lost');
  try { assert.match(await text(a), /NOT saved in the register/); assert.equal(await a.getByRole('button', { name: 'Correct and send again' }).count(), 0); assert.equal(m.posts.length, 0); assert.deepEqual(m.errors, []); }
  finally { await context.close(); }
}

async function reused_rebook_is_kept(browser, base) {
  const st = { errors: [] }, ret = W.returnedView(12801, W.mc, W.date, 'S1', W.mcReject, 'WrongDateShift');
  const { context, page } = await W.makerPage(browser, base, st, { returned: [ret], shiftList: [ret], rebook: () => REUSED, one: id => id === W.uuid(12801) ? { json: ret } : NONE });
  try {
    await page.getByRole('button', { name: 'Wrong station, day or shift?' }).click(); const dl = page.locator('#dlg'); await dl.getByLabel('Shift').selectOption('S2'); await dl.getByRole('button', { name: 'Next' }).click();
    await page.locator('#app form').getByRole('button', { name: 'Book again' }).click(); await until(() => st.posts.length === 1, 'the rebook'); await until(async () => Object.keys(await W.kept(page)).length === 1, 'the request kept'); await sleep(300);
    const rec = Object.values(await W.kept(page))[0]; assert.equal(rec.body.payload.quantity, 4); assert.ok(rec.conflict, 'marked for a person');
    await page.reload(); await page.getByRole('button', { name: 'Check rebook' }).first().click(); const dlg = page.locator('#dlg[open]'); await dlg.waitFor();
    assert.equal(await page.locator('#dlgOk').innerText(), 'I have checked that entry'); await page.locator('#dlgCancel').click(); await sleep(200);
    assert.equal(Object.keys(await W.kept(page)).length, 1); assert.equal(st.posts.length, 1, 'not sent again'); assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const POSTED = W.uuid(12810);
async function posted(browser, base, submit, one, extra) {
  const st = { errors: [], posts: [] };
  const v = { submission: { submissionId: POSTED, createdBy: 7, kind: 'Rejection', stationCode: W.mc.code, shopId: 2, productionDate: W.date, shiftCode: 'S1', status: 'Approved', approvedVersion: 1, currentVersion: 1, createdAt: `${W.date}T07:00:00Z`,
    decisions: [], versions: [{ versionNo: 1, payload: W.mcReject, submittedBy: 7, submittedAt: `${W.date}T07:00:00Z` }] }, statusText: 'Approved', changesFromPrevious: [], ...extra };
  const { context, page } = await W.reviewerPage(browser, base, st, 'QualityManager', 42, { list: u => /Approved/.test(u.search) ? [v] : [], counts: () => [], summary: () => ({ status: 'Submitted', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], readAt: `${W.date}T09:00:00Z`, watermark: '1', arrivedBehind: 0 }) });
  await page.route('**/api/register/submissions', r => { if (r.request().method() !== 'POST') return r.fallback(); const b = r.request().postDataJSON(); st.posts.push(b); const a = submit(b, st.posts.length); return a === 'lost' ? r.abort('connectionreset') : r.fulfill(a || { status: 201, json: W.receipt(b) }); });
  await page.route('**/api/register/submissions/*', r => r.request().method() === 'GET' && !/counts|behind/.test(r.request().url()) ? r.fulfill(one(r.request().url().split('/').pop(), st)) : r.fallback());
  await page.route('**/api/register/context**', r => r.fulfill({ json: { calendar: { productionDate: W.date, currentShift: 'S1', shifts: [{ shiftCode: 'S1', startTime: '06:00:00' }, { shiftCode: 'S2', startTime: '18:00:00' }] }, context: { userId: 42, displayName: 'Synthetic SI',
    registerRole: 'QualityManager', synthetic: true, stations: [W.mc], openShift: null, shops: [{ id: 2, code: 'MC', name: 'Machine Shop (synthetic)' }], alternates: [], shopMachines: [], people: [], approvalLevels: 2 } } }));
  await page.reload(); await open(page); return { st, context, page };
}
const open = async page => { const back = page.locator('#app form').getByRole('button', { name: 'Cancel', exact: true }); if (await back.count()) { await back.click(); await sleep(150); if (await page.locator('#dlg[open]').count()) await page.locator('#dlgOk').click(); } await page.locator('nav.tabs button', { hasText: /^Posted/ }).click(); await page.getByRole('button', { name: 'Amend', exact: true }).first().waitFor(); };
const change = async (page, reverse, reason) => { await page.getByRole('button', { name: reverse ? 'Reverse' : 'Amend', exact: true }).first().click(); await page.locator('#app form').waitFor(); if (!reverse) await page.locator('form input[name=quantity]').fill('3'); await page.locator('form [name=reason]').fill(reason); };
const send = page => page.locator('#app form button[type=submit]').click();

async function reused_change_is_kept(browser, base) {
  for (const reverse of [false, true]) {
    const other = b => ({ json: { ...W.receipt({ ...b, payload: { ...b.payload, quantity: 9 } }), submission: { ...W.receipt({ ...b, payload: { ...b.payload, quantity: 9 } }).submission, createdBy: 42, amendsSubmissionId: POSTED, isReversal: !reverse, reason: 'SYN other reason' } } });
    const { st, context, page } = await posted(browser, base, () => REUSED, (id, st) => other(st.posts[0]));
    try {
      const reason = 'SYN my reason ' + (reverse ? 'R' : 'A');
      await change(page, reverse, reason); await send(page); await page.locator('#app form .error:visible, #app form [role=alert]:visible').filter({ hasText: 'NOT saved' }).first().waitFor();
      assert.doesNotMatch(await text(page), /phone must make a new one/); assert.equal(await page.locator('#app form button[type=submit]').isDisabled(), true, 'the number cannot be used again');
      await page.reload(); await open(page); const card = page.locator('li[data-am]'); await card.waitFor(); const said = await card.innerText();
      assert.match(said, reverse ? /Reversal of booking/ : /Amendment of booking/); assert.ok(said.includes(reason)); assert.match(said, reverse ? /× 4/ : /× 3/); assert.match(said, /NOT saved/);
      await page.getByRole('button', { name: 'Amend', exact: true }).first().click(); await page.locator('#amWaiting').waitFor(); assert.equal(await page.locator('#app form button[type=submit]').isDisabled(), true, 'no second change before the first is settled');
      await open(page); await card.getByRole('button', { name: 'Compare with the register' }).click(); const dlg = page.locator('#dlg[open]'); await dlg.waitFor(); assert.match(await dlg.innerText(), /SYN other reason/); assert.ok((await dlg.innerText()).includes(reason));
      await page.locator('#dlgOk').click(); await dlg.getByText('Nothing was removed.', { exact: false }).waitFor(); await dlg.locator('input[name=compared]').check(); await page.locator('#dlgOk').click();
      await until(async () => await page.locator('li[data-am]').count() === 0, 'removed by a person'); assert.equal(st.posts.length, 1, 'nothing sent on its own'); assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}
async function lost_change_is_kept(browser, base) {
  let stored = false; const { st, context, page } = await posted(browser, base, (b, n) => n === 1 ? 'lost' : null, (id, st) => stored ? { json: { ...W.receipt(st.posts[0]), submission: { ...W.receipt(st.posts[0]).submission, createdBy: 42, amendsSubmissionId: POSTED, isReversal: false, reason: st.posts[0].reason } } } : NONE);
  try {
    await change(page, false, 'SYN recount'); await send(page); await page.getByText('may or may not have been recorded', { exact: false }).first().waitFor(); await page.reload(); await open(page);
    const card = page.locator('li[data-am]'); await card.waitFor(); assert.match(await card.innerText(), /SYN recount/);
    await card.getByRole('button', { name: 'Check now' }).click(); await page.locator('#dlg[open]').waitFor(); assert.equal(await page.locator('#dlgOk').innerText(), 'Send the same request again'); await page.locator('#dlgOk').click();
    await until(() => st.posts.length === 2, 'sent again'); assert.deepEqual(st.posts[1], st.posts[0], 'the same number, action, reason and values'); await until(async () => await page.locator('li[data-am]').count() === 0, 'settled');
    // the answer was lost but the register has it: checking settles it and nothing is sent
    st.posts.length = 0; await change(page, false, 'SYN second'); await send(page); await page.getByText('may or may not have been recorded', { exact: false }).first().waitFor(); stored = true; await open(page);
    await page.locator('li[data-am]').getByRole('button', { name: 'Check now' }).click(); await until(async () => await page.locator('li[data-am]').count() === 0, 'found'); assert.equal(st.posts.length, 1); assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function refused_change_can_go(browser, base) {
  const NO = { status: 409, json: { title: 'This production is already recorded.', status: 409, code: 'production_already_recorded' } };
  const { st, context, page } = await posted(browser, base, (b, n) => n === 1 ? 'lost' : n === 2 || n === 3 ? NO : null, () => NONE);
  try {
    await change(page, false, 'SYN refused'); await send(page); await page.getByText('may or may not have been recorded', { exact: false }).first().waitFor(); await open(page);
    const card = page.locator('li[data-am]'), again = async () => { await card.getByRole('button', { name: 'Check now' }).click(); await page.locator('#dlgOk', { hasText: 'Send the same request again' }).click(); await page.locator('#dlgOk', { hasText: 'Remove it from this tablet' }).waitFor(); };
    await again(); assert.match(await page.locator('#dlg').innerText(), /already recorded[\s\S]*was not recorded[\s\S]*SYN refused/); await page.locator('#dlgCancel').click(); await sleep(200); assert.equal(await card.count(), 1, 'kept until the person removes it');
    await again(); await page.locator('#dlgOk').click(); await until(async () => await card.count() === 0, 'removed'); assert.equal(st.posts.length, 3);
    // the booking is free again; a request that another tab sent after this form was opened stops this one
    await change(page, true, 'SYN next'); await page.evaluate(x => localStorage.setItem(`rjwl.register.am1.${location.host}.42.${x.submissionId}`, JSON.stringify({ id: x.submissionId, at: '2026-01-01T00:00:00Z', state: 'unknown', body: x })), { ...st.posts[0], submissionId: W.uuid(12999) });
    await send(page); await page.locator('#app form .error', { hasText: 'is not confirmed' }).waitFor(); assert.equal(st.posts.length, 3, 'nothing sent');
    // no room to keep it: nothing is sent and nothing claims that it is kept
    await page.evaluate(() => { for (const k of Object.keys(localStorage)) if (k.includes('.am1.')) localStorage.removeItem(k); const set = Storage.prototype.setItem; Storage.prototype.setItem = function (k, v) { if (String(k).includes('.am1.')) throw new DOMException('full', 'QuotaExceededError'); return set.call(this, k, v); }; });
    await send(page); await page.locator('#app form .error', { hasText: 'NOT sent' }).waitFor(); assert.equal(st.posts.length, 3, 'nothing sent'); assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function switched_off_waits(browser, base) {
  for (const code of ['register_off', 'register_trial_unlisted', 'not_participant']) {
    const m = H.register(), context = await H.tablet(browser, m); let off = true, tries = 0;
    try {
      await context.route('**/api/register/submissions', r => r.request().method() === 'POST' && off ? (tries++, r.fulfill({ status: 403, json: { title: 'The register is off.', status: 403, code } })) : r.fallback());
      const a = await H.tab(context, base); await H.form(a, 41); await H.save(a); await H.saved(a); await until(() => tries > 0, 'the send'); await sleep(300);
      assert.deepEqual((await H.rows(a)).map(x => x.state), ['saved'], code + ': it waits'); assert.doesNotMatch(await text(a), /Not accepted/); assert.match(await text(a), /do not enter it again/);
      off = false; await H.wake(a); await until(async () => m.held.size === 1 && (await H.rows(a)).length === 0, 'sent when the register is back'); assert.equal(new Set(m.posts.map(p => p.id)).size, 1); assert.deepEqual(m.errors, []);
    } finally { await context.close(); }
  }
}

/** A maker's Machine Shop tablet with automatic detection. The server's clock starts at 10:30 plant time; the tablet's is `ahead` minutes from it. */
async function clockTablet(browser, base, ahead, extra = {}) {
  const st = { errors: [], taken: [] }, t0 = Date.parse(W.date + 'T05:00:00Z'), started = Date.now(), server = () => t0 + (Date.now() - started) + (st.later || 0);
  const context = await browser.newContext({ serviceWorkers: 'block', viewport: { width: 800, height: 1000 } }); await context.clock.install({ time: new Date(t0 + ahead * 60000) });
  const { page } = await W.makerPage(browser, base, st, { ctx: context, ctxExtra: () => ({ automaticDetection: true, serverUtc: new Date(server()).toISOString(), ...extra }), stations: [W.mc, W.pt, W.gdc], one: () => NONE });
  await page.route('**/api/register/submissions/*/retire', r => r.fulfill({ json: { retired: true } }));
  await page.route('**/api/register/submissions', r => { if (r.request().method() !== 'POST') return r.fallback(); const b = r.request().postDataJSON(), now = server(), at = Date.parse(b.payload.deviceCapturedAt), headers = { date: new Date(now).toUTCString() }; st.posts.push(b);
    if (Math.floor(at / 60000) * 60000 > now) return r.fulfill({ status: 400, headers, json: { title: 'Choose a detection time in this shift, no later than now.', status: 400, code: 'detection_time' } });
    if (at < now - 86400000) return r.fulfill({ status: 400, headers, json: { title: 'Check the tablet clock and refresh before saving this rejection.', status: 400, code: 'detection_capture' } });
    st.taken.push(b); return r.fulfill({ status: 201, headers, json: W.receipt(b) }); });
  await page.route('**/api/register/**', r => st.down ? r.abort('failed') : r.fallback());
  const fill = async remark => { await page.getByRole('button', { name: 'Reject', exact: true }).first().click(); await page.locator('input[name=machineId]').first().check(); await page.locator('input[name=category][value=MR]').check(); await page.locator('input[name=defect]').first().check();
    if (await page.locator('input[name=quantity]').isEditable()) await page.locator('input[name=quantity]').fill('1'); await page.locator('select[name=modelId]').selectOption('1'); if (remark) await page.locator('[name=remarks]').fill(remark); };
  const save = () => page.locator('#app form button[type=submit]').first().click(), rows = () => page.evaluate(() => Outbox.forOwner(Outbox.ownerKey(7)));
  const setClock = min => context.clock.setSystemTime(new Date(server() + min * 60000));
  return { st, context, page, fill, save, rows, setClock, server };
}
async function clock_wrong_at_save(browser, base) {
  for (const [ahead, said] of [[7, /about 7 minutes ahead of the server/], [-9, /about 9 minutes behind the server/]]) {
    const t = await clockTablet(browser, base, ahead);
    try {
      await t.fill('SYN clock'); await t.save(); const err = t.page.locator('#app form .error:visible, #app form [role=alert]:visible').filter({ hasText: 'tablet clock' }).first(); await err.waitFor(); assert.match(await err.innerText(), said);
      assert.equal(t.st.posts.length, 0, 'nothing sent'); assert.equal((await t.rows()).length, 0, 'nothing kept that could only be refused'); assert.equal(await t.page.locator('[name=remarks]').inputValue(), 'SYN clock', 'the values stay');
      await t.setClock(0); await t.save(); await until(() => t.st.taken.length === 1, 'saved once the clock is right'); assert.deepEqual(t.st.errors, []);
    } finally { await t.context.close(); }
  }
}
async function clock_refused_can_be_saved(browser, base) {
  // the clock is right when the shift is read and wrong at Save with no network: only the send can tell
  const t = await clockTablet(browser, base, 0);
  try {
    await t.fill('SYN refused ' + 'x'.repeat(480)); t.st.down = true; await t.setClock(12); await t.save(); await until(async () => (await t.rows()).length === 1, 'kept on the tablet');
    const wrong = (await t.rows())[0].payload.detectedLocal; t.st.down = false; await t.page.evaluate(() => window.dispatchEvent(new Event('online')));
    await until(async () => (await t.rows()).some(x => x.state === 'refused'), 'the refusal'); const card = t.page.locator('li.entry', { hasText: 'Not accepted' }).first(); await card.waitFor(); assert.match(await card.innerText(), /tablet clock was about 1[12] minutes ahead of the server/);
    const again = card.getByRole('button', { name: 'Correct and send again' }); await again.click(); await t.page.locator('#toast', { hasText: 'still about' }).waitFor(); assert.equal(await t.page.locator('#app form').count(), 0, 'not before the clock is right');
    await t.setClock(0); await again.click(); const dlg = t.page.locator('#dlg[open]'); await dlg.waitFor(); assert.match(await dlg.innerText(), /By the server.s clock|Time by the server/); await t.page.locator('#dlgOk').click();
    await t.page.locator('#app form').waitFor(); const right = await t.page.locator('#whenFound').inputValue(); assert.notEqual(right, wrong); assert.match(await t.page.locator('[name=remarks]').inputValue(), /SYN refused .*Tablet clock 1[12] min ahead/);
    assert.equal(await t.page.locator('#whenFound').evaluate(x => x.readOnly), true, 'the time is not typed'); const before = t.st.posts.length;
    await t.save(); await t.page.locator('#app form .error', { hasText: '500 characters' }).waitFor(); assert.equal(t.st.posts.length, before, 'too long: said before it is sent');
    await t.page.locator('[name=remarks]').evaluate(x => { x.value = x.value.replace(/x{20,}/, ''); x.dispatchEvent(new Event('input', { bubbles: true })); }); await t.save(); await until(() => t.st.taken.length === 1, 'accepted');
    const b = t.st.taken[0]; assert.equal(t.st.posts.length, before + 1); assert.equal(b.payload.detectedLocal, right); assert.ok(Math.abs(Date.parse(b.payload.deviceCapturedAt) - (Date.parse(wrong + ':00+05:30') - 12 * 60000)) <= 120000, 'the measured difference, never the time now');
    await until(async () => (await t.rows()).length === 0, 'no copy stays'); assert.deepEqual(t.st.errors, []);
  } finally { await t.context.close(); }
}
async function clock_right_again_before_sending(browser, base) {
  const online = t => { t.st.down = false; return t.page.evaluate(() => window.dispatchEvent(new Event('online'))); };
  { // 30 minutes ahead at Save without a network, right again before the send (automatic date and time)
    const t = await clockTablet(browser, base, 0);
    try {
      await t.fill('SYN jump'); t.st.down = true; await t.setClock(30); await t.save(); await until(async () => (await t.rows()).length === 1, 'kept on the tablet');
      const wrong = (await t.rows())[0].payload.detectedLocal; await t.setClock(0); await online(t); await until(async () => (await t.rows()).some(x => x.state === 'refused'), 'the refusal');
      const card = t.page.locator('li.entry', { hasText: 'Not accepted' }).first(); await card.waitFor(); assert.match(await card.innerText(), /tablet clock was about (29|30|31) minutes ahead of the server/);
      const sum = t.page.locator('section[aria-labelledby=msTitle]'); assert.match(await sum.innerText(), /Not accepted/); assert.doesNotMatch(await sum.innerText(), /Not yet sent/, 'the summary says what the card says');
      await card.getByRole('button', { name: 'Correct and send again' }).click(); await t.page.locator('#dlg[open]').waitFor(); await t.page.locator('#dlgOk').click(); await t.page.locator('#app form').waitFor(); await t.save(); await until(() => t.st.taken.length === 1, 'accepted');
      const b = t.st.taken[0]; assert.ok(Math.abs(Date.parse(b.payload.detectedLocal + ':00+05:30') - (Date.parse(wrong + ':00+05:30') - 30 * 60000)) <= 120000, 'put right by the difference seen at Save'); assert.match(b.payload.remarks, /Tablet clock (29|30|31) min ahead/);
      await until(async () => (await t.rows()).length === 0, 'no copy stays'); assert.deepEqual(t.st.errors, []);
    } finally { await t.context.close(); }
  }
  { // the same, but no difference was seen at Save (an earlier version of the app saved it): never a form that can only be refused
    const t = await clockTablet(browser, base, 0);
    try {
      await t.fill('SYN unknown'); t.st.down = true; await t.setClock(30); await t.save(); await until(async () => (await t.rows()).length === 1, 'kept on the tablet'); const id = (await t.rows())[0].id;
      assert.ok((await t.rows())[0].clockAtSave > 0); await t.page.evaluate(async id => { const x = await Outbox.get(id); delete x.clockAtSave; await Outbox.put(x); }, id); await t.setClock(0); await online(t); await until(async () => (await t.rows()).some(x => x.state === 'refused'), 'the refusal'); const posts = t.st.posts.length;
      const card = t.page.locator('li.entry', { hasText: 'Not accepted' }).first(); await card.waitFor(); assert.match(await card.innerText(), /How far it was ahead is not known/); assert.match(await card.innerText(), /press Discard and book the wheel again/);
      assert.equal(await card.getByRole('button', { name: 'Correct and send again' }).count(), 0); assert.equal(await card.getByRole('button', { name: 'Discard' }).count(), 1); assert.equal(t.st.posts.length, posts); assert.deepEqual(t.st.errors, []);
      await hindi(t.page, true); assert.match(await t.page.evaluate(() => I18N.T('Not accepted: the tablet clock was ahead when this wheel was booked, so its detection time ({0}) is later than now. How far it was ahead is not known, so the time cannot be put right here. Note the values, press Discard and book the wheel again. If its shift is over, show it to the Quality Manager first.', '10:00')), /हटाएँ.*फिर से बुक/);
    } finally { await t.context.close(); }
  }
  { // a refusal of the time while the clock was right all along is not blamed on it
    const t = await clockTablet(browser, base, 0);
    try {
      await t.page.route('**/api/register/submissions', r => r.request().method() !== 'POST' ? r.fallback() : r.fulfill({ status: 400, headers: { date: new Date(t.server()).toUTCString() }, json: { title: 'Choose a detection time in this shift, no later than now.', status: 400, code: 'detection_time' } }));
      await t.fill(); await t.save(); await until(async () => (await t.rows()).some(x => x.state === 'refused'), 'the refusal'); const row = (await t.rows())[0]; assert.equal(row.clock, undefined); assert.equal(row.clockAtSave, undefined);
      await t.page.locator('li.entry', { hasText: 'Not accepted' }).first().getByRole('button', { name: 'Correct and send again' }).waitFor();
    } finally { await t.context.close(); }
  }
}
async function clock_little_ahead_waits(browser, base) {
  const t = await clockTablet(browser, base, 1.5);
  try {
    await t.fill(); await t.save(); await until(() => t.st.posts.length >= 1, 'the first send'); await sleep(400);
    assert.deepEqual((await t.rows()).map(x => x.state), ['saved'], 'it waits'); assert.match(await text(t.page), /a little ahead of the server/); assert.doesNotMatch(await text(t.page), /Not accepted/);
    t.st.later = 120000; await t.page.evaluate(() => window.dispatchEvent(new Event('online'))); await until(() => t.st.taken.length === 1, 'taken as it is'); assert.equal(new Set(t.st.posts.map(b => b.submissionId)).size, 1); assert.equal(new Set(t.st.posts.map(b => b.payload.detectedLocal)).size, 1);
    await until(async () => (await t.rows()).length === 0, 'no copy stays'); assert.deepEqual(t.st.errors, []);
  } finally { await t.context.close(); }
}

const GDC = { ...W.gdc, kinds: ['Production', 'Rejection'] }, BAY = { code: 'RW-SYN', name: 'Rework Bay', shopId: 2, stage: 'REWORK', kinds: [], machines: [] };
/** The maker's page on another station, with the plant's rules on. */
async function onStation(browser, base, station, answers = {}) {
  const st = { errors: [] }, ctx = await browser.newContext({ serviceWorkers: 'block' }); await ctx.clock.install({ time: new Date(W.date + 'T05:00:00Z') });
  const { context, page } = await W.makerPage(browser, base, st, { ctx, stations: [W.mc, GDC, BAY], ...answers });
  await page.route('**/api/register/context**', r => r.fulfill({ json: { calendar: { productionDate: W.date, currentShift: 'S1', shifts: [{ shiftCode: 'S1', startTime: '06:00:00' }, { shiftCode: 'S2', startTime: '18:00:00' }] }, context: { userId: 7, displayName: 'Demo PE-1', registerRole: 'Operator', synthetic: true, people: [],
    stations: [W.mc, GDC, BAY], approvalLevels: 2, confirmedRules: true, makerWorkflow: true, stageTraceability: true, castingCells: ['SYN-CELL-1'], oneWheelPerPunch: true, openShift: { id: 'stint-r128', stationCode: station.code, productionDate: W.date, shiftCode: 'S1', startedAt: W.date + 'T06:00:00Z', machineIds: station.machines.map(m => m.id) } } } }));
  await page.reload(); await page.locator('#actTitle').waitFor(); return { st, context, page };
}
async function casting_cell_first(browser, base) {
  const { st, context, page } = await onStation(browser, base, GDC);
  try {
    for (const name of ['Reject', 'Production count']) {
      await page.getByRole('button', { name, exact: true }).first().click(); await page.locator('#app form').waitFor();
      if(name==='Reject'){
        await page.locator('.steps137[data-step=castingCell]').waitFor();
        assert.equal(await page.locator('.guided137 button[type=submit]:visible').count(),0);
        await require('../practice/previous-form.cjs')(page);
      }
      await page.locator('#app form button[type=submit]').first().click();
      const said = await page.locator('#app form .error:visible').first().innerText(); assert.equal(said, 'Choose the casting cell.', name); assert.equal(await page.evaluate(() => I18N.tr('Choose the casting cell.') !== ''), true);
      await page.locator('#app form').getByRole('button', { name: 'Cancel', exact: true }).click(); await sleep(150); if (await page.locator('#dlg[open]').count()) await page.locator('#dlgOk').click(); await page.locator('#actTitle').waitFor();
    }
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}
async function count_awaiting_approval(browser, base) {
  const { st, context, page } = await onStation(browser, base, GDC);
  try {
    const row = (machineId, countWaits) => ({ machineId, state: 'Production count missing', produced: null, rejects: 0, setting: 0, mr: 0, cram: 0, countWaits });
    await page.route('**/api/register/shifts/handover?**', r => r.fulfill({ json: { status: 'Open', shopId: 2, exceptions: ['1 machine with a production count awaiting approval'], machines: [row(3, 'awaiting')], pending: 1, returned: 0, missingCounts: 0, countsAwaitingApproval: 1, unconfirmedZero: 0, unsynced: 0, attendance: [], handovers: [] } }));
    await page.getByRole('button', { name: 'Hand over / close my shift' }).click(); await page.getByText('Count entered, awaiting approval').first().waitFor(); assert.doesNotMatch(await text(page), /Production count missing/);
    await hindi(page, true); await page.reload(); await page.locator('#actTitle').waitFor(); await page.locator('button', { hasText: await page.evaluate(() => I18N.tr('Hand over / close my shift')) }).first().click(); await page.getByText('गिनती दर्ज है, मंज़ूरी बाकी').first().waitFor(); assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}
async function words(browser, base) {
  // an empty Punch card says so
  let t = await onStation(browser, base, BAY);
  try { await t.page.getByText('Nothing is entered at this station now.').waitFor(); assert.equal(await t.page.getByRole('button', { name: 'New entry' }).count(), 0); assert.deepEqual(t.st.errors, []);
    // two levels: the plant's own names; a value that a person typed is never changed
    const said = await t.page.evaluate(() => { const out = {}; for (const l of ['en', 'hi']) { I18N.set(l); out[l] = [I18N.tr('Submit for the plant QM'), I18N.tr('Amendment submitted. The plant QM approves it.'), I18N.tr('Check with the Quality Manager SYN remark'), I18N.T('Changed: {0}', 'Quality Manager SYN')]; } I18N.set('en'); return out; });
    assert.deepEqual(said.en, ['Submit for the HOD', 'Amendment submitted. The HOD approves it.', 'Check with the Quality Manager SYN remark', 'Changed: Quality Manager SYN']); for (const x of said.hi.slice(0, 2)) { assert.match(x, /HOD/); assert.doesNotMatch(x, /QM|क्वालिटी मैनेजर/); } assert.match(said.hi[3], /Quality Manager SYN/);
    // D17: the sentences and tile names that were English on a Hindi screen
    const hi = await t.page.evaluate(() => { I18N.set('hi'); return ['Consolidated CR %', 'Actual MR %', 'Overall CRAM %', 'Plant rejection %', 'Includes zero', '30 Nov S1 GDC: 3 missing counts. Approved rejects retained on detection day.', '2 machines with a production count awaiting approval'].map(x => [x, I18N.tr(x)]); });
    for (const [en, h] of hi) assert.match(h, /[\u0900-\u097f]/, en);
  } finally { await t.context.close(); }
  // a correction is told in the words of the form
  const v = W.returnedView(12820, W.mc, W.date, 'S1', { ...W.mcReject, dieId: 12, modelId: 2 }, 'WrongModel'); Object.assign(v.submission, { currentVersion: 2, status: 'Submitted', decisions: [], versions: [...v.submission.versions, { versionNo: 2, payload: { ...W.mcReject, dieId: 11, modelId: 1 }, submittedBy: 7, submittedAt: `${W.date}T07:20:00Z` }] });
  v.changesFromPrevious = [{ field: 'dieId', before: '12', after: '11' }, { field: 'modelId', before: '2', after: '1' }, { field: 'castingDate', before: null, after: W.date }];
  const st = { errors: [] }, m = await W.makerPage(browser, base, st, { shiftList: [v] });
  try { const line = m.page.locator('p.diff').first(); await line.waitFor(); const said = await line.innerText(); assert.match(said, /Cavity: SYN-MODEL-B C1 → SYN-MODEL-A C1/); assert.match(said, /Model: SYN-MODEL-B → SYN-MODEL-A/); assert.doesNotMatch(said, /dieId|modelId|2032-03-02/); assert.deepEqual(st.errors, []); }
  finally { await m.context.close(); }
}

async function save_and_next(browser, base) {
  { // R129: after Save with the keyboard the next booking is one key away, not nine
    const t = await clockTablet(browser, base, 0);
    try { await t.fill('SYN keys'); await t.page.locator('#app form button[type=submit]').first().focus(); await t.page.keyboard.press('Enter'); await until(() => t.st.taken.length === 1, 'saved'); await until(() => t.page.evaluate(() => document.activeElement.id === 'new-Rejection'), 'the focus on Reject'); assert.deepEqual(t.st.errors, []); } finally { await t.context.close(); }
  }
  const { st, context, page } = await onStation(browser, base, { ...W.mc }, { submit: () => null });
  try {
    for (const twice of [false, true]) {
      const before = st.posts.length; if (!await page.locator('#app form').count()) await page.getByRole('button', { name: 'Reject', exact: true }).first().click(); await page.locator('#app form').waitFor();
      if(await page.locator('.guided137').count()) await require('../practice/previous-form.cjs')(page);
      await page.locator('input[name=machineId]').first().check(); await page.locator('input[name=category][value=MR]').check(); await page.fill('[name=castingDate]', W.earlier); await page.locator('input[name=castingShift]').first().check(); await page.locator('input[name=defect]').first().check();
      await page.selectOption('select[name=modelId]', { index: 1 }); await page.locator('input[name=dieId]').first().check();
      await page.getByRole('button', { name: 'Save and book the next', exact: true }).evaluate((b, twice) => { b.click(); if (twice) b.click(); }, twice);
      await until(() => st.posts.length === before + 1, 'one entry'); await until(async () => await page.locator('#app form input[name=machineId]:checked').count() === 0, 'an empty form'); await sleep(200);
      assert.equal(await page.locator('#app form').count(), 1); assert.deepEqual(await page.locator('#app form .error:visible').allInnerTexts(), []); assert.equal(st.posts.length, before + 1);
    }
    assert.equal(new Set(st.posts.map(p => p.body.submissionId)).size, 2); assert.deepEqual(st.errors, []);
    // L22: the last saved entry and the problem report name the day as every other screen does
    await page.getByRole('button', { name: 'Cancel', exact: true }).first().click(); await page.locator('#actTitle').waitFor(); await page.getByText(/Last saved on this tablet/).first().waitFor();
    assert.ok(!/\b20\d\d-\d\d-\d\d\b/.test(await page.locator('#app').innerText()), 'a raw date on the shift screen');
    await page.getByRole('button', { name: 'Report a Problem', exact: true }).first().click(); await page.locator('#dlg[open]').waitFor(); assert.ok(!/\b20\d\d-\d\d-\d\d\b/.test(await page.locator('#dlg').innerText()));
  } finally { await context.close(); }
}

async function open_in_sight(browser, base) {
  const R = require('./r74_workflow').helpers;
  for (const width of [390, 800]) {
    const { context, page, st } = await R.rowsPage(browser, base, 'QualityManager', 42, () => [[R.rowEntry(1, 'Submitted'), R.rowEntry(2, 'Submitted')]], () => ({ json: {} }), { width, height: 900 });
    try {
      const open = page.locator('button[aria-expanded]').filter({ hasText: 'Open' }).first(); await open.waitFor(); await open.evaluate(b => scrollTo(0, scrollY + b.getBoundingClientRect().top - 300));   // up and down only: nobody has scrolled the table
      assert.equal(await open.evaluate(b => { const r = b.getBoundingClientRect(); return r.left >= 0 && r.right <= innerWidth && document.elementFromPoint(r.right - 4, r.top + r.height / 2) === b; }), true, `Open is in sight at ${width}`);
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
      await open.click(); const wrong = page.getByRole('button', { name: 'Wrong Entry', exact: true }).first(); await wrong.waitFor();
      for (const how of ['Escape', 'Cancel']) {
        await wrong.focus(); await page.keyboard.press('Enter'); await page.locator('#dlg[open]').waitFor();
        if (how === 'Escape') await page.keyboard.press('Escape'); else await page.locator('#dlgCancel').click();
        await page.locator('#dlg[open]').waitFor({ state: 'detached' }); await sleep(100);
        assert.equal(await page.evaluate(() => document.activeElement.innerText), 'Wrong Entry', `the focus after ${how} at ${width}`);
      }
      await page.route('**/decision', r => r.fulfill({ json: {} })); await page.getByRole('button', { name: 'Correct Entry', exact: true }).first().focus(); await page.keyboard.press('Enter');
      await until(() => page.evaluate(() => /^open-/.test(document.activeElement.id)), 'the focus at the row after a decision');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

async function nothing_under_open(browser, base) {
  const R = require('./r74_workflow').helpers;
  for (const role of ['QualityManager', 'PlantQualityManager']) for (const width of [1280, 800, 390]) for (const lang of ['en', 'hi']) {
    const { context, page, st } = await R.rowsPage(browser, base, role, 42, () => [[R.rowEntry(1, 'Submitted'), R.rowEntry(2, 'Submitted')], [R.rowEntry(3, 'Verified')]], () => ({ json: {} }), { width, height: 900 });
    try {
      if (lang === 'hi') { await hindi(page, true); await page.reload(); }
      await page.locator('table.openers button[aria-expanded]').first().waitFor();
      const seen = await page.evaluate(() => [...document.querySelectorAll('table.openers tbody tr:not(.drill)')].map(tr => { const open = tr.cells[tr.cells.length - 1], o = open.getBoundingClientRect(), box = tr.closest('.scroll').getBoundingClientRect();
        return { word: open.innerText.trim(), bad: [...tr.cells].slice(0, -1).filter(c => { const range = document.createRange(); range.selectNodeContents(c); const t = range.getBoundingClientRect(); return !t.width || t.right > box.right + 1 || (t.right > o.left + 1 && t.left < o.right && t.top < o.bottom && t.bottom > o.top); }).map(c => c.innerText),
          cut: [...tr.closest('table').tHead.rows[0].cells].filter(c => c.clientWidth && c.scrollWidth > c.clientWidth + 1).map(c => c.innerText), wrapped: [...tr.closest('table').tHead.rows[0].cells].filter(c => { const n = c.firstChild; if (!n || n.nodeType !== 3 || !c.clientWidth) return false; const at = i => { const r = document.createRange(); r.setStart(n, i); r.setEnd(n, i + 1); return r.getBoundingClientRect().top; }; for (let i = 1; i < n.length; i++) if (/\S\S/.test(n.data.slice(i - 1, i + 1)) && at(i) > at(i - 1) + 5) return true; return false; }).map(c => c.innerText),
          heads: [...tr.cells].slice(0, -1).map(c => getComputedStyle(c, '::before').content) }; }));
      assert.ok(seen.length >= 1); for (const r of seen) { assert.deepEqual(r.bad, [], `${role} ${width} ${lang}: every figure is in sight beside Open`); assert.equal(r.word, lang === 'hi' ? 'खोलें' : 'Open'); assert.deepEqual([r.cut, r.wrapped], [[], []], `${role} ${width} ${lang}: no heading is cut or broken inside a word`); if (width === 390) assert.ok(r.heads.every(h => h && h !== 'none' && h !== '""'), 'each figure under its heading ' + r.heads); }
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth)); assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}
async function group_refusal_words(browser, base) {
  const R = require('./r74_workflow').helpers, title = 'Nothing was decided: entry 1 of 2 (Rejection at MC-LINE, ' + W.date + ' shift S1, 1 wheel): This entry is already verified and is awaiting approval.';
  for (const lang of ['en', 'hi']) {
    const { context, page, st } = await R.rowsPage(browser, base, 'QualityManager', 42, () => [[R.rowEntry(1, 'Submitted'), R.rowEntry(2, 'Submitted')]], b => ({ status: 409, json: { code: 'already_verified', title, args: ['group:' + b.groupId] } }), { width: 800, height: 1000 });
    try {
      if (lang === 'hi') { await hindi(page, true); await page.reload(); }
      await page.locator('button[id^=open-]').first().click(); await page.getByRole('button', { name: lang === 'hi' ? /\D2\D/ : 'Select all 2 you can decide' }).first().click(); await page.locator('#selConfirm').click(); await page.locator('#dlgOk').click();
      await page.locator('#selResult').waitFor(); const said = await page.locator('#selResult').innerText();
      assert.equal((said.match(lang === 'hi' ? /तय नहीं हुआ/g : /Nothing was decided/g) || []).length, 1, 'said once: ' + said); assert.ok(!said.includes(W.date), 'the day as on the other screens: ' + said);
      if (lang === 'hi') assert.doesNotMatch(said, /Nothing was|This entry/); assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}
async function dashboard(browser, base) {
  const context = await browser.newContext({ viewport: { width: 800, height: 1100 }, hasTouch: true, isMobile: true, serviceWorkers: 'block', acceptDownloads: true }), page = await context.newPage(), errors = [];
  try {
    page.on('pageerror', e => errors.push(String(e)));
    await page.route('**/api/**', r => { const p = new URL(r.request().url()).pathname, shift = (id, shiftCode, startTime) => ({ id, shiftCode, startTime, isActive: true });
      return p === '/api/auth/login' ? r.fulfill({ json: { token: 'SYN', role: 'Administrator', displayName: 'SYN Reader', username: 'SYN', expiresAt: '2099-01-01T00:00:00Z' } })
        : p === '/api/reports/calendar' ? r.fulfill({ json: { productionDate: W.date, shifts: [shift(1, 'S1', '08:30:00'), shift(2, 'S2', '20:30:00')], shiftCode: 'S1' } })
        : p === '/api/shops' ? r.fulfill({ json: [{ id: 1, code: 'SYN', name: 'SYN shop', isActive: true }] }) : r.fulfill({ status: 404, json: { title: 'SYN none', code: 'none' } }); });
    await page.goto(base + '/dashboard/'); await page.fill('#user', 'SYN'); await page.fill('#pass', 'SYN'); await page.click('#loginForm button[type=submit]'); await page.locator('#dash').waitFor(); await sleep(500);
    // one of each control the scripts make, in the places they make them
    const low = await page.evaluate(() => { const put = (id, html) => { const d = document.createElement('div'); d.innerHTML = html; const at = document.getElementById(id); at.hidden = false; at.append(d); };
      put('dash', '<div class="prow" tabindex="0">bar</div><button type="button" class="link-dark">Show 3 more</button><button type="button" class="rowbtn">row</button><button type="button" class="rowsbtn">rows</button><details><summary>More</summary></details><label class="check"><input type="checkbox"><span>I checked</span></label>');
      put('analysis', '<button type="button" class="rowbtn">row</button><button type="button" class="link-dark">Next day</button><a class="link-dark" href="#">Open</a><button type="button" class="hbar">bar</button>');
      return [...document.querySelectorAll('button,a[href],select,input:not([type=hidden]),summary,.prow')].map(n => [n.closest('label.check') || n, n]).filter(([n]) => n.getClientRects().length && !n.closest('.sr-only,.skip'))
        .map(([box, n]) => [n.className || n.tagName, Math.round(box.getBoundingClientRect().height)]).filter(x => x[1] < 44); });
    assert.deepEqual(low, [], 'controls under 44 px'); assert.equal(await page.locator('.cavityLink').count(), 0);
    const src = await page.evaluate(async () => (await (await fetch('analysis.js')).text())); assert.ok(!/section=cavity/.test(src), 'no link its readers can never open');
    const [d] = await Promise.all([page.waitForEvent('download'), page.locator('#prodTemplate').evaluate(b => b.click())]), csv = require('node:fs').readFileSync(await d.path(), 'utf8');
    assert.match(csv, /,S1,/); assert.match(csv, /,S2,/); assert.ok(!/,[AB],/.test(csv)); assert.deepEqual(errors, []);
  } finally { await context.close(); }
}

async function drift(browser, base){
 for(const delta of [-30,30,0]){
 const t=await clockTablet(browser,base,0);
 try{
 await t.fill("SYN clock"); t.st.down=true; await t.setClock(delta);await t.save();
 await until(async()=> (await t.rows()).length===1,'local entry');
 const r=(await t.rows())[0];
 await t.setClock(0);t.st.down=false;await t.page.evaluate(()=>window.dispatchEvent(new Event('online')));
 await until(async()=> t.st.posts.length>0 || (await t.rows()).some(x=>x.state==='refused'),'settle');
 await t.page.waitForTimeout(1500);
 const final = await t.rows();
 if (delta < 0) {
   assert.equal(t.st.posts.length, 0); assert.equal(final[0].state, 'refused');
   assert.equal(final[0].payload.detectedLocal, r.payload.detectedLocal);
 } else if (delta === 0) {
   assert.equal(t.st.taken.length, 1); assert.equal(final.length, 0);
 } else assert.equal(t.st.taken.length, 0);
 } finally { await t.context.close(); }
 }
}
const checks = { drift, reused_entry_is_kept, reused_entry_looks_equal, reused_after_lost_answer, reused_rebook_is_kept, reused_change_is_kept, lost_change_is_kept, refused_change_can_go, switched_off_waits, clock_wrong_at_save, clock_refused_can_be_saved, clock_right_again_before_sending, clock_little_ahead_waits, casting_cell_first, count_awaiting_approval, save_and_next, open_in_sight, nothing_under_open, group_refusal_words, dashboard, words };
module.exports = async function r128(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
if (require.main === module) {
  const only = process.argv.slice(2);
  require('./r63_workflow').standalone({ checks: only.length ? Object.fromEntries(Object.entries(checks).filter(([n]) => only.includes(n))) : checks }, 'r128_tablet')
    .catch(e => { console.error(e); process.exitCode = 1; });
}
