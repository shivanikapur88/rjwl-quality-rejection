// R124: the tablet through an unreliable network, in two tabs, with a register that keeps what it accepted. Synthetic data, no server.
//   fault_storm              25 entries saved in two tabs while requests are lost, answers are lost, the server is busy, the network drops and
//                            tabs are reloaded or closed: each entry reaches the register once, under one number, and nothing stays behind
//   refused_never_resent     a refused entry is not sent again by the clock, a reload, the other tab or the network coming back
//   expiry_and_next_person   the session ends while entries wait: they stay, the next person neither sees nor sends them, their owner sends them
//   shift_changed_elsewhere  the shift is changed in one tab while the other has an open form: nothing is saved under the old or the new shift
//   save_during_close        an entry saved while the shift is being closed in another tab is refused with its values kept
//   lost_close_answer        the answer to Close is lost: the shift is not offered again and Close is not sent under a second number
//   catalogue_failure        the lists cannot be read: the saved copy stays in use
//   double_presses           Save, Start and Close pressed twice send one request each
//   storage_refused          the tablet cannot store: the form stays with its values, and nothing says the entry was saved
//   repeated_warnings        a long offline time does not repeat the same message
//   stay_after_lost_change   a shift change gets no answer and the person stays: the shift they are on is started again and takes entries
//   change_answer_lost       the change did arrive: choosing it again shows it as started, and nothing is started twice
//   first_start_answer_lost  the first Start of the day gets no answer: pressed again it says the shift started
//   server_busy_reload       the page is loaded while the server answers with an error: the shift kept on the tablet stays in use
//   conflict_is_not_refusal  a database conflict is tried again under the same number, never shown as refused
//   old_app_sent_once        a server that wants a newer app is not asked again and again by the same version
//   late_decision_keeps_form a decision answered late does not close an amendment form opened meanwhile
// R124_SEED sets the order of the faults (printed). Run alone: node tools/register/e2e/r124_offline.js [check names]
'use strict';
const assert = require('node:assert/strict');
const date = '2031-05-01';
const station = { code: 'GDC-SYN', name: 'GDC', shopId: 1, stage: 'GDC', kinds: ['WipCount'], machines: [] };
const other = { code: 'CNC-SYN', name: 'CNC', shopId: 2, stage: 'MC', kinds: ['WipCount'], machines: [] };
const sleep = ms => new Promise(r => setTimeout(r, ms));
const until = async (f, what, ms = 20000) => { const end = Date.now() + ms; for (;;) { const v = await f(); if (v) return v; if (Date.now() > end) throw Error('not reached: ' + what); await sleep(60); } };
const rng = seed => () => { seed = (seed + 0x6D2B79F5) | 0; let t = Math.imul(seed ^ seed >>> 15, 1 | seed); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; };

/** A register that keeps what it accepts, by number, and answers a repeat as the real one does. fault(kind, body) chooses what goes wrong. */
function register() {
  const m = { held: new Map(), posts: [], starts: [], closes: [], refuse: new Set(), expired: new Set(), fault: () => null, open: { 42: { station, id: 'stint-1' }, 43: { station, id: 'stint-9' } }, lists: () => ({ json: {} }), errors: [], gone: new Set() };
  const receipt = b => ({ submission: { submissionId: b.submissionId, kind: b.kind, stationCode: b.stationCode, productionDate: b.productionDate, shiftCode: b.shiftCode, shopId: 1, status: 'Submitted', currentVersion: 1, createdBy: b.userId,
    createdAt: date + 'T07:00:00Z', submittedAt: date + 'T07:00:00Z', versions: [{ versionNo: 1, payload: b.payload, createdBy: b.userId, createdAt: date + 'T07:00:00Z' }], decisions: [] } });
  m.answer = async route => {
    const q = route.request(), url = new URL(q.url()), who = Number((q.headers().authorization || '').replace(/^Bearer synthetic-(\d+).*/, '$1')) || 42, path = url.pathname.replace('/api/register', '');
    const go = (status, json) => route.fulfill({ status, json }).catch(() => { });
    if (m.expired.has(q.headers().authorization)) return go(401, { title: 'Signed out' });
    if (path === '/context') { const x = m.fault('context'); if (x === 'error') return go(500, { title: 'Something went wrong. Please try again.', code: 'server_error' }); const o = m.open[who]; return go(200, { calendar: { productionDate: date, currentShift: 'S1', shifts: [{ shiftCode: 'S1', startTime: '06:00:00' }, { shiftCode: 'S2', startTime: '18:00:00' }] }, context: { userId: who, displayName: 'Synthetic ' + who, registerRole: 'Operator', synthetic: true, stations: [station, other],
      openShift: o && { id: o.id, stationCode: o.station.code, productionDate: date, shiftCode: 'S1', startedAt: date + 'T01:00:00Z', machineIds: [] } } }); }
    if (path === '/submissions' && q.method() === 'POST') {
      const b = Object.assign(q.postDataJSON(), { userId: who }); m.posts.push({ id: b.submissionId, who, n: b.payload.countedQuantity });
      const f = m.fault('submit', b);
      if (f === 'lost') return route.abort('connectionreset').catch(() => { });
      if (f === 'busy') return go(503, { title: 'Busy', code: 'busy' });
      if (f === 'conflict') return go(409, { title: 'Someone else was changing the same data at the same moment. Please try again.', status: 409, code: 'concurrent_change' });
      if (f === 'old') return go(409, { title: 'This register app is out of date.', status: 409, code: 'app_out_of_date' });
      if (m.refuse.has(b.payload.countedQuantity)) return go(422, { title: 'Synthetic refusal', status: 422, code: 'synthetic_refusal' });
      const had = m.held.get(b.submissionId); if (!had) m.held.set(b.submissionId, b); else assert.deepEqual(had.payload, b.payload, 'a repeat carries the same content');
      if (f === 'slow') await sleep(250);
      if (f === 'reply') return route.abort('connectionreset').catch(() => { });
      return go(had ? 200 : 201, receipt(m.held.get(b.submissionId)));
    }
    const one = path.match(/^\/submissions\/([0-9a-f-]{36})(\/retire)?$/);
    if (one) { const b = m.held.get(one[1]); if (one[2]) return go(200, { outcome: 'Retired', submissionId: one[1] }); return b ? go(200, receipt(b)) : go(404, { title: 'Not found', code: 'not_found' }); }
    if (path === '/submissions') return go(200, [...m.held.values()].filter(b => b.userId === who).map(b => receipt(b).submission));
    if (path === '/shift/start') { const b = q.postDataJSON(); m.starts.push(b); if (m.fault('start', b) === 'lost') return route.abort('connectionreset').catch(() => { }); await sleep(120); const st = [station, other].find(s => s.code === b.stationCode); m.open[who] = { station: st, id: 'stint-' + (m.starts.length + 1) };
      return m.fault('start', b) === 'reply' ? route.abort('connectionreset').catch(() => { }) : go(200, { id: m.open[who].id, stationCode: st.code, productionDate: date, shiftCode: 'S1' }); }
    if (path === '/shifts/handover') return go(200, { status: 'Open', shopId: 1, exceptions: [], machines: [], unsynced: Number(url.searchParams.get('unsyncedOnDevice')), attendance: [], handovers: [] });
    if (path === '/shifts/close') { const b = q.postDataJSON(); m.closes.push(b); if (m.fault('close', b) === 'hold') await m.release; m.open[who] = null; return m.fault('close', b) === 'reply' ? route.abort('connectionreset').catch(() => { }) : go(200, { status: 'Closed', close: { ...b, outcome: 'Closed' } }); }
    const settle = path.match(/^\/shifts\/close\/([0-9a-f-]{36})\/settle$/);
    if (settle) { const b = m.closes.find(c => c.closeId === settle[1]); return go(200, b ? { ...b, outcome: 'Closed' } : { closeId: settle[1], outcome: q.postDataJSON().cancel ? 'Cancelled' : 'Unknown' }); }
    if (path === '/catalogue' || path === '/models') { const f = await m.lists(path); return f ? go(f.status || 200, f.json) : route.abort('connectionreset').catch(() => { }); }
    return go(200, []);
  };
  return m;
}
async function tablet(browser, m, user = 42) {
  const context = await browser.newContext({ serviceWorkers: 'block' });
  await context.addInitScript(u => { if (location.protocol === 'about:') return; if (!sessionStorage.getItem('seeded')) { sessionStorage.setItem('seeded', '1'); sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: u, token: 'synthetic-' + u, role: 'Inspector', gen: '0' })); } }, user);
  await context.route('**/api/register/**', m.answer);
  await context.route('**/api/auth/login', r => { const u = Number(r.request().postDataJSON().username.replace(/\D/g, '')); return r.fulfill({ json: { token: 'synthetic-' + u + '-b', userId: u, displayName: 'Synthetic ' + u, role: 'Inspector' } }); });
  context.setDefaultTimeout(8000); context.on('page', p => p.on('pageerror', e => m.errors.push(String(e))));
  return context;
}
const tab = async (context, base) => { const p = await context.newPage(); await p.goto(base + '/register/'); await p.getByRole('button', { name: 'WIP count', exact: true }).waitFor(); return p; };
const rows = (p, u = 42) => p.evaluate(x => Outbox.forOwner(Outbox.ownerKey(x)), u);
const form = async (p, n) => { await p.getByRole('button', { name: 'WIP count', exact: true }).click(); await p.locator('input[name=countedQuantity]').fill(String(n)); };
const save = p => p.locator('#app form button[type=submit]').click();
const saved = p => p.getByRole('button', { name: 'WIP count', exact: true }).waitFor();
const wake = p => p.evaluate(() => window.dispatchEvent(new Event('online')));
const counts = m => [...m.held.values()].map(b => b.payload.countedQuantity).sort((a, b) => a - b);

async function fault_storm(browser, base) {
  const seed = Number(process.env.R124_SEED || 124), r = rng(seed), m = register(), n = 25; console.log('  seed ' + seed);
  const context = await tablet(browser, m);
  try {
    let healed = false; const used = {};
    // The fault order must not consume the random stream used for tablet actions.
    const cycle=['lost','reply','busy','slow',null,'lost',null,'reply',null];
    let attempt=0;
    m.fault = k => {
      if (healed || k !== 'submit') return null;
      const f=cycle[attempt++ % cycle.length]; used[f]=(used[f]||0)+1; return f;
    };
    const tabs = [await tab(context, base), await tab(context, base)];
    for (let i = 1; i <= n; i++) {
      const t = r() < .5 ? 0 : 1, x = r();
      if (x < .2) { await context.setOffline(true); } else if (x < .45) await context.setOffline(false);
      await form(tabs[t], 100 + i); await save(tabs[t]); await saved(tabs[t]);
      if (r() < .3) await wake(tabs[1 - t]);
      if (r() < .25) { await context.setOffline(false); if (r() < .5) { await tabs[t].reload(); await saved(tabs[t]); } else { await tabs[t].close(); tabs[t] = await tab(context, base); } }
    }
    healed = true; await context.setOffline(false);
    await until(async () => { await wake(tabs[0]); await sleep(150); return (await rows(tabs[0])).length === 0; }, 'an empty queue', 40000);
    assert.deepEqual(counts(m), Array.from({ length: n }, (_, i) => 101 + i), 'each entry once');
    const numbers = new Map(); for (const p of m.posts) { if (!numbers.has(p.n)) numbers.set(p.n, new Set()); numbers.get(p.n).add(p.id); }
    assert.ok([...numbers.values()].every(s => s.size === 1), 'an entry keeps its number');
    assert.ok(used.lost && used.reply && used.busy && used.slow, JSON.stringify(used)); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function refused_never_resent(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    m.refuse.add(7); const a = await tab(context, base); await form(a, 7); await save(a); await saved(a);
    await until(async () => (await rows(a)).some(x => x.state === 'refused'), 'the refusal'); const sent = m.posts.length;
    m.refuse.clear();   // the server would take it now: only a person may send it
    const b = await tab(context, base); for (const p of [a, b]) { await wake(p); await sleep(250); } await a.reload(); await saved(a); await wake(a); await sleep(400);
    assert.equal(m.posts.length, sent, 'not sent again on its own'); assert.equal(m.held.size, 0);
    assert.ok(await b.getByText('Synthetic refusal').first().isVisible(), 'the reason is shown');
    await a.getByRole('button', { name: 'Correct and send again' }).first().click(); assert.equal(await a.locator('input[name=countedQuantity]').inputValue(), '7', 'opened with its values'); await save(a);
    await until(() => m.held.size === 1, 'sent by a person'); await until(async () => (await rows(a)).length === 0, 'no copy stays'); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function expiry_and_next_person(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    const a = await tab(context, base); await context.setOffline(true); await form(a, 8); await save(a); await saved(a);
    m.expired.add('Bearer synthetic-42'); await context.setOffline(false); await wake(a);
    await a.locator('#loginForm').waitFor({ state: 'visible' }); assert.equal(m.held.size, 0); assert.equal((await rows(a)).length, 1, 'the entry stays');
    const signIn = async u => { await a.fill('#user', 'syn' + u); await a.fill('#pass', 'synthetic'); await a.locator('#loginForm button[type=submit]').click(); await a.locator('#signout').waitFor({ state: 'visible' }); };
    await signIn(43); await saved(a); await wake(a); await sleep(500);
    assert.equal(m.held.size, 0, 'not sent for the next person'); assert.ok(!(await a.locator('#app').innerText()).includes('8 '), 'its values are not shown');
    assert.equal((await rows(a, 43)).length, 0); await a.locator('#signout').click(); await sleep(200); if (await a.locator('#dlg[open]').count()) await a.locator('#dlgOk').click();
    await a.locator('#loginForm').waitFor({ state: 'visible' }); await signIn(42); await until(() => m.held.size === 1, 'its owner sends it');
    assert.equal([...m.held.values()][0].userId, 42); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function shift_changed_elsewhere(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    const a = await tab(context, base), b = await tab(context, base); await form(a, 9);
    m.open[42] = { station: other, id: 'stint-5' }; await b.reload(); await saved(b);   // started on another station (another tablet or tab)
    await b.evaluate(() => localStorage.setItem('qr.ended.stint-1', 'changed')); await sleep(200);
    await save(a); await sleep(500);
    assert.equal(m.posts.length, 0); assert.equal((await rows(b)).length, 0, 'nothing saved under either shift');
    assert.equal(await a.locator('input[name=countedQuantity]').inputValue(), '9', 'the values stay'); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

const closing = async p => { await p.getByRole('button', { name: 'Hand over / close my shift' }).click(); const c = p.getByRole('button', { name: 'Close my shift', exact: true }); await c.waitFor(); return c; };
async function save_during_close(browser, base) {
  const m = register(), context = await tablet(browser, m); let release; m.release = new Promise(r => { release = r; });
  try {
    m.fault = k => k === 'close' ? 'hold' : null; const a = await tab(context, base), b = await tab(context, base); await form(b, 10);
    const c = await closing(a); await c.click(); await a.locator('#toast:visible').waitFor(); assert.equal(m.closes.length, 0, 'an open form with values stops the Close'); assert.equal(await a.locator('#dlg[open]').count(), 0);
    await b.locator('input[name=countedQuantity]').fill(''); await b.reload(); await saved(b); const old = b.getByRole('button', { name: 'Discard draft' }); if (await old.count()) { await old.first().click(); await b.locator('#dlgOk').click(); await old.first().waitFor({ state: 'detached' }); }
    await b.getByRole('button', { name: 'WIP count', exact: true }).click(); await b.locator('input[name=countedQuantity]').waitFor();
    await (await closing(a).catch(() => a.getByRole('button', { name: 'Close my shift', exact: true }))).click(); await a.locator('#dlgOk').click(); await until(() => m.closes.length === 1, 'the Close');
    await b.locator('input[name=countedQuantity]').fill('10'); await save(b); await b.getByText('NOT saved', { exact: false }).first().waitFor(); assert.equal((await rows(b)).length, 0);
    assert.equal(await b.locator('input[name=countedQuantity]').inputValue(), '10'); release(); await sleep(400);
    await save(b); await sleep(500); assert.equal(m.posts.length, 0, 'nothing is added to a shift handed over'); assert.equal((await rows(b)).length, 0); assert.deepEqual(m.errors, []);
  } finally { release(); await context.close(); }
}

async function lost_close_answer(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    m.fault = k => k === 'close' ? 'reply' : null; const a = await tab(context, base); await (await closing(a)).click(); await a.locator('#dlgOk').click();
    await until(() => m.closes.length >= 1, 'the Close'); await sleep(500); m.fault = () => null; await a.reload(); await sleep(1200);
    assert.equal(new Set(m.closes.map(c => c.closeId)).size, 1, 'one number'); assert.equal(await a.getByRole('button', { name: 'WIP count', exact: true }).count(), 0, 'the shift is not offered again'); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function catalogue_failure(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    const list = (v, name) => ({ json: v === '/models' ? [{ id: 1, code: name, name }] : { version: name, defects: [], operations: [] } });
    m.lists = p => list(p, 'SYN-GOOD'); const a = await tab(context, base); await sleep(300);
    const kept = () => a.evaluate(async () => JSON.stringify((await Outbox.getContext(Outbox.ownerKey(42)))?.value || null));
    assert.match(await kept(), /SYN-GOOD/); for (const f of [() => null, () => ({ status: 500, json: {} })]) { m.lists = f; await a.reload(); await saved(a); await sleep(300); assert.match(await kept(), /SYN-GOOD/, 'the good list stays'); }
    await context.setOffline(false); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function double_presses(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    const a = await tab(context, base); await form(a, 11); await a.locator('#app form button[type=submit]').evaluate(b => { b.click(); b.click(); }); await saved(a);
    await until(async () => m.held.size === 1 && (await rows(a)).length === 0, 'one entry'); assert.equal(m.posts.length, 1);
    const c = await closing(a); await c.evaluate(b => { b.click(); b.click(); }); await a.locator('#dlgOk').evaluate(b => { b.click(); b.click(); }); await until(() => m.closes.length, 'the Close'); await sleep(400); assert.equal(m.closes.length, 1);
    assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function storage_refused(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    const a = await tab(context, base); await form(a, 12);
    await a.evaluate(() => { const add = IDBObjectStore.prototype.add; IDBObjectStore.prototype.add = function (v) { if (this.name === 'outbox') throw new DOMException('full', 'QuotaExceededError'); return add.apply(this, arguments); }; });
    await save(a); await a.locator('#app form .error:visible, #app form [role=alert]:visible, #toast:visible').first().waitFor();
    assert.equal(await a.locator('input[name=countedQuantity]').inputValue(), '12'); assert.equal((await rows(a)).length, 0); assert.equal(m.posts.length, 0);
    assert.ok(!/Last saved on this tablet/.test(await a.locator('#app').innerText())); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function repeated_warnings(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    const a = await tab(context, base); await a.evaluate(() => { window.said = []; new MutationObserver(() => { const t = document.querySelector('#toast'); if (t && t.textContent && window.said.at(-1) !== t.textContent + t.className) window.said.push(t.textContent + t.className); }).observe(document.querySelector('#toast'), { childList: true, characterData: true, subtree: true, attributes: true }); });
    m.fault = k => k === 'submit' ? 'lost' : null; await form(a, 13); await save(a); await saved(a); await sleep(400); await a.evaluate(() => { window.said = []; });
    for (let i = 0; i < 6; i++) { await wake(a); await sleep(300); }
    const said = await a.evaluate(() => window.said.filter(x => x.includes('show'))); assert.ok(said.length <= 1, 'no message is repeated on its own: ' + JSON.stringify(said));
    assert.equal((await rows(a)).length, 1); assert.equal(m.held.size, 0); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

const changeTo = async (p, st) => { await p.getByRole('button', { name: 'Change station', exact: false }).first().click(); await p.locator(`form input[name=station][value=${st.code}]`).check(); };
const pressStart = p => p.getByRole('button', { name: 'Start my shift', exact: true }).click();
async function stay_after_lost_change(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    m.fault = k => k === 'start' ? 'lost' : null; const a = await tab(context, base); await changeTo(a, other); await pressStart(a); await until(() => m.starts.length === 1, 'the change');
    await a.locator('form .error:visible').waitFor(); m.fault = () => null; await a.reload(); await saved(a);
    await form(a, 21); await a.getByText('Shift change not confirmed', { exact: false }).first().waitFor(); await save(a); await sleep(400);
    assert.equal(m.posts.length, 0, 'nothing is saved while the change is open'); assert.equal((await rows(a)).length, 0); await a.reload(); await saved(a);
    await changeTo(a, station); await pressStart(a); await until(() => m.starts.length === 2, 'the shift started again'); await saved(a);
    const [lost, stay] = m.starts; assert.equal(stay.renew, true); assert.equal(stay.expectedAttendanceId, lost.expectedAttendanceId); assert.equal(stay.stationCode, station.code);
    assert.equal(await a.getByText('Shift change not confirmed', { exact: false }).count(), 0); await form(a, 22); await save(a); await until(() => m.held.size === 1, 'the entry');
    assert.equal([...m.held.values()][0].attendanceId, m.open[42].id, 'under the new attendance'); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function change_answer_lost(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    m.fault = k => k === 'start' ? 'reply' : null; const a = await tab(context, base); await changeTo(a, other); await pressStart(a); await until(() => m.starts.length === 1, 'the change'); await a.locator('form .error:visible').waitFor();
    m.fault = () => null; await pressStart(a); await a.locator('#toast').filter({ hasText: 'Shift started.' }).waitFor(); await saved(a); assert.equal(m.starts.length, 1, 'not started twice');
    await form(a, 23); await save(a); await until(() => m.held.size === 1, 'the entry'); assert.equal([...m.held.values()][0].stationCode, other.code); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function first_start_answer_lost(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    m.open[42] = null; m.fault = k => k === 'start' ? 'reply' : null; const a = await context.newPage(); await a.goto(base + '/register/'); await a.getByRole('button', { name: 'Start my shift', exact: true }).waitFor();
    await pressStart(a); await until(() => m.starts.length === 1, 'the Start'); await a.locator('form .error:visible').waitFor(); m.fault = () => null; await pressStart(a);
    await a.locator('#toast').filter({ hasText: 'Shift started.' }).waitFor(); await saved(a); assert.equal(m.starts.length, 1); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function server_busy_reload(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    const a = await tab(context, base); await sleep(300); m.fault = k => k === 'context' ? 'error' : k === 'submit' ? 'busy' : null; await a.reload(); await saved(a);
    await form(a, 24); await save(a); await saved(a); assert.equal((await rows(a)).length, 1, 'kept on the tablet'); m.fault = () => null; await a.reload(); await until(async () => m.held.size === 1 && (await rows(a)).length === 0, 'sent afterwards');
    assert.equal(new Set(m.posts.map(p => p.id)).size, 1); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function conflict_is_not_refusal(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    let n = 0; m.fault = k => k === 'submit' && ++n === 1 ? 'conflict' : null; const a = await tab(context, base); await form(a, 25); await save(a); await saved(a); await until(() => m.posts.length >= 1, 'the first send'); await sleep(300);
    assert.ok(!(await rows(a)).some(x => x.state === 'refused'), 'not shown as refused'); await wake(a); await until(async () => m.held.size === 1 && (await rows(a)).length === 0, 'the second send');
    assert.equal(new Set(m.posts.map(p => p.id)).size, 1); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function old_app_sent_once(browser, base) {
  const m = register(), context = await tablet(browser, m);
  try {
    m.fault = k => k === 'submit' ? 'old' : null; const a = await tab(context, base); await form(a, 26); await save(a); await saved(a); await until(async () => (await rows(a)).some(x => x.state === 'refused'), 'the refusal'); const sent = m.posts.length;
    for (let i = 0; i < 4; i++) { await wake(a); await sleep(250); } await a.reload(); await saved(a); await wake(a); await sleep(400); assert.equal(m.posts.length, sent, 'the same version does not ask again');
    await a.evaluate(() => new Promise((ok, no) => { const o = indexedDB.open(...[Outbox.DB || 'qr-register']); o.onsuccess = () => { const db = o.result, t = db.transaction('outbox', 'readwrite'), g = t.objectStore('outbox').getAll(); g.onsuccess = () => { for (const x of g.result) t.objectStore('outbox').put({ ...x, refusedApp: 1 }); }; t.oncomplete = () => { db.close(); ok(); }; t.onerror = no; }; o.onerror = no; }));
    m.fault = () => null; await wake(a); await until(async () => m.held.size === 1 && (await rows(a)).length === 0, 'an entry an older version sent is sent again'); assert.equal(new Set(m.posts.map(p => p.id)).size, 1); assert.deepEqual(m.errors, []);
  } finally { await context.close(); }
}

async function late_decision_keeps_form(browser, base) {
  const { reviewerPage, uuid, mc, mcReject, date: day } = require('./r58_workflow').helpers, st = { errors: [] }, id = uuid(12402);
  const one = (n, extra) => ({ submissionId: n, createdBy: 42, kind: 'Rejection', stationCode: mc.code, shopId: 2, productionDate: day, shiftCode: 'S1', currentVersion: 1, createdAt: `${day}T07:00:00Z`, decisions: [], versions: [{ versionNo: 1, payload: mcReject, submittedBy: 42, submittedAt: `${day}T07:00:00Z` }], ...extra });
  const amendment = one(id, { status: 'Submitted', amendsSubmissionId: uuid(12401), isReversal: false, reason: 'Synthetic recount' }), posted = one(uuid(12403), { status: 'Approved', approvedVersion: 1 });
  const { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, {
    summary: () => ({ status: 'Verified', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], readAt: `${day}T09:00:00Z`, watermark: '1000', arrivedBehind: 0 }),
    list: u => u.searchParams.get('amendments') === 'true' ? [{ submission: amendment, statusText: 'Awaiting approval', changesFromPrevious: [] }] : /Approved/.test(u.search) ? [{ submission: posted, statusText: 'Approved', changesFromPrevious: [] }] : [],
    counts: u => u.searchParams.get('amendments') === 'true' ? [{ shopId: 2, productionDate: day, shiftCode: 'S1', status: 'Submitted', count: 1 }] : [] });
  try {
    await page.route('**/api/register/context**', r => r.fulfill({ json: { calendar: { productionDate: day, currentShift: 'S1', shifts: [{ shiftCode: 'S1', startTime: '06:00:00' }, { shiftCode: 'S2', startTime: '18:00:00' }] }, context: { userId: 43, displayName: 'Synthetic PQM', registerRole: 'PlantQualityManager', synthetic: true, stations: [mc], openShift: null, shops: [{ id: 2, code: 'MC', name: 'Machine Shop (synthetic)' }], alternates: [], shopMachines: [], people: [], approvalLevels: 2 } } }));
    await page.reload(); await page.locator('nav.tabs').waitFor();
    let answer; await page.route(`**/api/register/submissions/${id}/decision`, async r => { await new Promise(go => { answer = go; }); return r.fulfill({ json: {} }); });
    const sec = page.locator('section', { has: page.getByRole('heading', { name: 'Amendments and reversals to approve (1)' }) });
    await sec.getByRole('button', { name: 'Return', exact: true }).click(); await page.locator('#dlg[open] textarea').fill('Synthetic note'); await page.locator('#dlgOk').click(); await until(() => answer, 'the decision');
    await page.locator('nav.tabs button', { hasText: /^Posted/ }).click(); await page.getByRole('button', { name: 'Amend', exact: true }).first().click();
    await page.getByRole('button', { name: 'Submit for the HOD' }).waitFor(); await page.locator('#app form textarea, #app form input[name=reason], #app form [name=remarks]').first().fill('SYN typed'); answer(); await sleep(700);
    assert.equal(await page.getByRole('button', { name: 'Submit for the HOD' }).count(), 1, 'the form stays'); assert.ok(await page.evaluate(() => [...document.querySelectorAll('#app form textarea, #app form input')].some(x => x.value === 'SYN typed')), 'with its values'); assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { fault_storm, refused_never_resent, expiry_and_next_person, shift_changed_elsewhere, save_during_close, lost_close_answer, catalogue_failure, double_presses, storage_refused, repeated_warnings, stay_after_lost_change, change_answer_lost, first_start_answer_lost, server_busy_reload, conflict_is_not_refusal, old_app_sent_once, late_decision_keeps_form };
module.exports = async function r124(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks; module.exports.helpers = { register, tablet, tab, rows, form, save, saved, wake };
if (require.main === module) {
  const only = process.argv.slice(2);
  require('./r63_workflow').standalone({ checks: only.length ? Object.fromEntries(Object.entries(checks).filter(([n]) => only.includes(n))) : checks }, 'r124_offline')
    .catch(e => { console.error(e); process.exitCode = 1; });
}
