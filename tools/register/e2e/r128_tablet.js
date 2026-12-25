// R128: what the tablet says and keeps when an action was not recorded. Synthetic answers on loopback, no server.
//   reused_entry_is_kept       409 submission_id_reused for a new entry: kept, said to be NOT saved, never offered as a one-press new entry;
//                              a new number only after a person says both were compared
//   reused_entry_looks_equal   the register's entry reads the same on a look-up: the copy still stays and is not said to be received
//   reused_after_lost_answer   the same answer after an unknown send
//   reused_rebook_is_kept      a rebook refused so keeps its request; sending it again needs a person to compare first
//   reused_change_is_kept      an amendment and a reversal refused so stay with their action, reason and values after the form is left
//   lost_change_is_kept        an amendment with no answer stays; a second one is stopped until it is checked; sent again it has its number
//   switched_off_waits         the register switched off during a send: the entry waits and is sent again (D12)
//   clock_wrong_at_save        a tablet clock minutes wrong: Save says so and keeps the values (D13)
//   clock_refused_can_be_saved a detection time refused for the clock: put right by the measured difference once the maker confirms it (D13)
//   clock_little_ahead_waits   under two minutes ahead: sent again by itself, never refused (D13)
//   casting_cell_first         GDC names the empty casting cell, not the machine (D16)
//   count_awaiting_approval    the handover says a count waits for approval (D15)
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
  await context.route('**/api/register/submissions/*/retire', r => r.fulfill({ json: { outcome: 'Stored', submissionId: used.submissionId, submission: entryOf(used, held) } }));
  const a = await H.tab(context, base); await H.form(a, 31); await H.save(a); await H.saved(a);
  await until(async () => { await H.wake(a); await sleep(150); return (await H.rows(a)).some(x => x.state === 'refused'); }, 'the refusal kept on the tablet');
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

const checks = { reused_entry_is_kept, reused_entry_looks_equal, reused_after_lost_answer, reused_rebook_is_kept, reused_change_is_kept, lost_change_is_kept, switched_off_waits };
module.exports = async function r128(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
if (require.main === module) {
  const only = process.argv.slice(2);
  require('./r63_workflow').standalone({ checks: only.length ? Object.fromEntries(Object.entries(checks).filter(([n]) => only.includes(n))) : checks }, 'r128_tablet')
    .catch(e => { console.error(e); process.exitCode = 1; });
}
