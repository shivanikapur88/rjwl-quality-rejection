// R54: Astra R53 regressions (H1, H2, H3, M1, M2, M3, L1) on the real register UI and IndexedDB, with synthetic loopback API answers.
'use strict';
const assert = require('node:assert/strict');

const date = '2031-06-02', yesterday = '2031-06-01';
const shifts = [['A', '06:00:00'], ['B', '14:00:00'], ['C', '22:00:00']].map(([shiftCode, startTime]) => ({ shiftCode, startTime }));
const station = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Production', 'Rejection', 'WipCount'],
  machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
const wait = ms => new Promise(r => setTimeout(r, ms));

/** One operator page whose API answers come from `st` (changed by the test as it goes). */
async function operatorPage(browser, base, st, init) {
  const context = await browser.newContext({ serviceWorkers: 'block' });
  const page = await context.newPage();
  if (process.env.R54_DEBUG) page.on('pageerror', e => console.log('PAGEERROR', e.stack));
  await page.addInitScript(() => sessionStorage.setItem('qr.register.session',
    JSON.stringify({ userId: 42, token: 'synthetic', role: 'Inspector', gen: '0' })));
  if (init) await page.addInitScript(init);
  Object.assign(st, { starts: [], closes: [], posts: [], settles: [], contextReads: 0, listReads: 0 });
  st.stint = st.stint || 'stint-a';
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
    if (p.endsWith('/context')) {
      st.contextReads++;
      if (st.contextGate) await st.contextGate;
      if (st.contextFails) return route.abort('failed').catch(() => { });
      if (st.recheckFails && !url.searchParams.has('date')) return route.abort('failed').catch(() => { });
      return route.fulfill({ json: { calendar: { productionDate: st.day || date, currentShift: st.shift, shifts }, context: {
        userId: 42, displayName: 'Synthetic Operator', registerRole: 'Operator', synthetic: true, stations: [station],
        openShift: st.open ? { id: st.stint, stationCode: station.code, productionDate: st.openDay || date, shiftCode: st.open,
          startedAt: date + 'T06:00:00Z', machineIds: [1] } : null } } }).catch(() => { });
    }
    if (p.endsWith('/shift/start') && method === 'POST') {
      const body = route.request().postDataJSON();
      st.starts.push(body); st.open = body.shiftCode; st.openDay = body.productionDate;
      return route.fulfill({ json: {} });
    }
    if (p.endsWith('/handover')) return route.fulfill({ json: { status: 'Open', exceptions: [], machines: [], unsynced: 0 } });
    if (p.endsWith('/settle') && method === 'POST') {
      st.settles.push(p);
      if (st.settleGate) await st.settleGate;
      const token = decodeURIComponent(p.split('/').slice(-2)[0]);
      return route.fulfill({ json: { closeId: token, outcome: 'Unknown' } }).catch(() => { });
    }
    if (p.endsWith('/shifts/close') && method === 'POST') {
      const body = route.request().postDataJSON();
      st.closes.push(body);
      if (st.closeGate) await st.closeGate;
      if (st.closeAnswer === 'none') return route.fulfill({ status: 503, json: { code: 'synthetic_no_answer' } }).catch(() => { });
      st.open = null;
      if (st.contextGateAfterClose) st.contextGate = st.contextGateAfterClose;
      return route.fulfill({ json: { status: 'Open', close: { ...body, outcome: 'Closed' } } }).catch(() => { });
    }
    if (p.endsWith('/submissions') && method === 'POST') {
      const body = route.request().postDataJSON();
      st.posts.push(body);
      return route.fulfill({ status: 201, json: { submission: { submissionId: body.submissionId, createdBy: 42, kind: body.kind, stationCode: body.stationCode,
        productionDate: body.productionDate, shiftCode: body.shiftCode, status: 'Submitted', currentVersion: 1, createdAt: date + 'T07:00:00Z',
        versions: [{ versionNo: 1, payload: body.payload }], decisions: [] } } });
    }
    if (p.endsWith('/submissions') && method === 'GET') {
      st.listReads++;
      if (st.listFails) return route.fulfill({ status: 500, json: { code: 'synthetic_failure' } });
      return route.fulfill({ json: st.list || [] });
    }
    if (p.endsWith('/catalogue')) return route.fulfill({ json: {} });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  return { context, page };
}
const until = async (page, test, what, ms = 8000) => {
  for (let t = 0; t < ms; t += 50) { if (await test()) return; await page.waitForTimeout(50); }
  assert.fail('timed out waiting for ' + what);
};
/** The page reloads with no network: the operator carries on from the shift kept on this tablet. */
async function offlineReload(page, st) {
  st.contextFails = true;
  await page.reload();
  await page.getByText(/Offline: working from the shift kept on this tablet/).waitFor();
}
async function openWipForm(page, value) {
  await page.getByRole('button', { name: 'WIP count', exact: true }).click();
  const qty = page.locator('input[name=countedQuantity]');
  await qty.fill(value);
  return qty;
}
const formError = page => page.locator('form p.error[role=alert]').filter({ hasText: /NOT saved/ });
const backOnline = async (page, st) => {
  const reads = st.contextReads;
  st.contextFails = false;
  await page.evaluate(() => window.dispatchEvent(new Event('online')));
  await until(page, () => st.contextReads > reads, 'the context read on reconnect');
  await page.waitForTimeout(800);
};

async function h1Close(browser, base) {
  // H1: a form kept open while the Close of its stint is answered "done": its Save is refused (never posted with no stint)
  const st = { shift: 'A', open: 'A' };
  let release;
  st.closeGate = new Promise(r => { release = r; });
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).click();
    await page.getByRole('button', { name: 'Close my shift', exact: true }).click(); await page.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    await until(page, () => st.closes.length === 1, 'the Close request');
    await page.getByRole('button', { name: 'Back', exact: true }).click();
    const qty = await openWipForm(page, '17');
    const reads = st.contextReads;
    release();
    await until(page, () => st.contextReads > reads, 'the context read after the Close');
    await page.waitForTimeout(600);
    assert.equal(await qty.inputValue(), '17', 'the form is kept');
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await formError(page).waitFor();
    assert.match(await formError(page).innerText(), /handed over this shift at this station, so this entry was NOT saved/);
    await page.waitForTimeout(1200);
    assert.deepEqual(st.posts, [], 'nothing is posted (never with attendanceId null)');
    assert.equal(await qty.inputValue(), '17', 'the values stay');
    assert.equal(await page.evaluate(() => Outbox.forOwner(Outbox.ownerKey(42)).then(l => l.length)), 0, 'nothing is queued');
  } finally { await context.close(); }
}

async function h1Other(browser, base) {
  // H1 (second case): offline reload, a form opened for stint A; when the network returns the context names stint B at the same
  // station: the form stays, and its Save is refused (never saved or posted under B)
  const st = { shift: 'A', open: 'A' };
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).waitFor();
    await offlineReload(page, st);
    const qty = await openWipForm(page, '23');
    st.stint = 'stint-b';
    await backOnline(page, st);
    assert.equal(await qty.isVisible(), true, 'the form is not replaced on reconnect');
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await formError(page).waitFor();
    assert.match(await formError(page).innerText(), /The shift this form was opened for is no longer the one open on this tablet, so this entry was NOT saved/);
    await page.waitForTimeout(1200);
    assert.deepEqual(st.posts, [], 'nothing is posted under the newer stint');
    assert.equal(await qty.inputValue(), '23');
  } finally { await context.close(); }
}

async function h2Typing(browser, base) {
  // H2: offline reload, typing in a form; the network returns: the form and its value stay, and Save sends the entry under the
  // stint the form was opened for
  const st = { shift: 'A', open: 'A' };
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).waitFor();
    await offlineReload(page, st);
    const qty = await openWipForm(page, '31');
    await backOnline(page, st);
    assert.equal(await qty.isVisible(), true, 'the form is not replaced on reconnect');
    assert.equal(await qty.inputValue(), '31', 'what the operator typed is kept');
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await until(page, () => st.posts.length === 1, 'the entry being sent');
    assert.equal(st.posts[0].attendanceId, 'stint-a', 'sent under the stint the form was opened for');
    assert.equal(st.posts[0].payload.countedQuantity, 31);
  } finally { await context.close(); }
}

async function h2Saving(browser, base) {
  // H2 (Save in progress): offline reload with an earlier Close unanswered; Save asks the server about that Close (held); the network
  // returns meanwhile: the form stays and shows why the entry was not saved, with the value
  const st = { shift: 'A', open: 'A', closeAnswer: 'none' };
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).click();
    await page.getByRole('button', { name: 'Close my shift', exact: true }).click(); await page.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    await page.getByText(/No answer from the server: your shift may or may not be closed/).first().waitFor();
    await offlineReload(page, st);
    const qty = await openWipForm(page, '41');
    let release;
    st.settleGate = new Promise(r => { release = r; });
    const settles = st.settles.length;
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await until(page, () => st.settles.length > settles, 'the Save asking about the earlier Close');
    await backOnline(page, st);
    release();
    await formError(page).waitFor();
    assert.match(await formError(page).innerText(), /Your Close of this shift has no answer from the server yet, so this entry was NOT saved/);
    assert.equal(await qty.isVisible(), true, 'the form is not replaced while Save runs');
    assert.equal(await qty.inputValue(), '41');
    assert.deepEqual(st.posts, []);
  } finally { await context.close(); }
}

async function h3(browser, base) {
  // H3: the Close is done; the next read of the shift is held; the page reloads with no network: the closed stint is not offered
  // for punching (the kept context was retired with the Close). Then a kept context that still names the stint (an older build)
  // is also not restored as open
  const st = { shift: 'A', open: 'A' };
  let release;
  st.contextGateAfterClose = new Promise(r => { release = r; });
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).click();
    await page.getByRole('button', { name: 'Close my shift', exact: true }).click(); await page.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    await until(page, () => st.closes.length === 1, 'the Close request');
    await page.waitForTimeout(800);
    st.contextGate = null; st.contextGateAfterClose = null;
    st.contextFails = true;
    await page.reload();
    release();
    await page.getByRole('heading', { name: 'Start your shift' }).waitFor();
    assert.equal(await page.getByRole('button', { name: 'WIP count', exact: true }).count(), 0, 'nothing of the closed stint can be punched');
    assert.equal(await page.getByRole('button', { name: 'Hand over / close my shift' }).count(), 0);
    // a context kept by an older build, still naming the handed-over stint as open
    await page.evaluate(async () => {
      const own = Outbox.ownerKey(42), row = await Outbox.getContext(own);
      const ctx = Object.assign({}, row.value.ctx, { openShift: { id: 'stint-a', stationCode: 'MC-SYN', productionDate: '2031-06-02', shiftCode: 'A', startedAt: '2031-06-02T06:00:00Z', machineIds: [1] } });
      await Outbox.putContext(own, Object.assign({}, row.value, { ctx }));
    });
    await page.reload();
    await page.getByRole('heading', { name: 'Start your shift' }).waitFor();
    assert.equal(await page.getByRole('button', { name: 'WIP count', exact: true }).count(), 0, 'not restored as open');
  } finally { await context.close(); }
}

async function m1(browser, base) {
  // M1: the calendar check on Start gets no answer: nothing starts on the first press; the choices stay; the second press starts
  const st = { shift: 'A', open: null };
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('heading', { name: 'Start your shift' }).waitFor();
    await page.locator('input[name=machine][value="1"]').check();
    await page.locator('input[name=shift][value=C]').check();
    st.recheckFails = true;
    await page.getByRole('button', { name: 'Start my shift' }).click();
    await page.getByText(/The server's calendar could not be checked, so your shift was NOT started/).waitFor();
    assert.equal(st.starts.length, 0, 'nothing started without the check');
    assert.equal(await page.locator('input[name=shift][value=C]').isChecked(), true, 'the shift chosen is kept');
    assert.equal(await page.locator('input[name=machine][value="1"]').isChecked(), true);
    await page.getByRole('button', { name: 'Start my shift' }).click();
    await until(page, () => st.starts.length === 1, 'the confirmed start');
    assert.deepEqual(st.starts.map(s => [s.productionDate, s.shiftCode]), [[date, 'C']]);
  } finally { await context.close(); }

  // M1 (separate day and shift): the person chose yesterday (the day), left the shift as offered; the shift turns A → B: the screen
  // is drawn again with B and the day kept as chosen; nothing starts until Start is pressed again
  const st2 = { shift: 'A', open: null };
  const second = await operatorPage(browser, base, st2);
  try {
    const p2 = second.page;
    await p2.getByRole('heading', { name: 'Start your shift' }).waitFor();
    await p2.locator('input[name=machine][value="1"]').check();
    await p2.locator('select[name=date]').selectOption(yesterday);
    st2.shift = 'B';
    await p2.getByRole('button', { name: 'Start my shift' }).click();
    await p2.getByText(/The production day or shift changed while this screen was open/).waitFor();
    assert.equal(st2.starts.length, 0, 'nothing started on the stale shift');
    assert.equal(await p2.locator('input[name=shift][value=B]').isChecked(), true, 'the shift follows the calendar');
    assert.equal(await p2.locator('select[name=date]').inputValue(), yesterday, 'the day chosen is kept');
    await p2.getByRole('button', { name: 'Start my shift' }).click();
    await until(p2, () => st2.starts.length === 1, 'the start');
    assert.deepEqual(st2.starts.map(s => [s.productionDate, s.shiftCode]), [[yesterday, 'B']]);
  } finally { await second.context.close(); }
}

async function m2(browser, base) {
  // M2: the list was read once (a count of 50 on SYN-M1); a later read of the SAME list fails: the board no longer presents the old
  // figures as current, and the list says when it was last read
  const sub = { submissionId: 'b2f6c7a0-0000-4000-8000-000000000054', createdBy: 42, kind: 'Production', stationCode: station.code, productionDate: date,
    shiftCode: 'A', status: 'Submitted', currentVersion: 1, createdAt: date + 'T07:00:00Z', versions: [{ versionNo: 1, payload: { machineId: 1, produced: 50 } }], decisions: [] };
  const st = { shift: 'A', open: 'A', list: [{ submission: sub }] };
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).waitFor();
    const board = page.locator('section[aria-labelledby=boardTitle]');
    await until(page, async () => /SYN-M1\s*50/.test(await board.innerText()), 'the first list on the board');
    st.listFails = true;
    const reads = st.listReads;
    await openWipForm(page, '5');
    await page.getByRole('button', { name: 'Save', exact: true }).click();
    await until(page, () => st.posts.length === 1 && st.listReads > reads, 'the refresh after the send');
    await page.getByText(/Server figures unavailable: the list could not be read again/).waitFor();
    const text = await board.innerText();
    assert.doesNotMatch(text, /Ran; confirm no rejects|\b50\b/, 'the old read is not shown as current figures');
    assert.match(text, /Server figures unavailable/);
  } finally { await context.close(); }

  // M2 (Astra's case): an empty board read once; the same list fails on the refresh after Change station or machines → Start: the
  // board never says "No count yet"
  const st2 = { shift: 'A', open: 'A' };
  const second = await operatorPage(browser, base, st2);
  try {
    const p2 = second.page;
    await p2.getByRole('button', { name: 'Hand over / close my shift' }).waitFor();
    await p2.getByText('No count yet', { exact: true }).waitFor();
    st2.listFails = true;
    const reads = st2.listReads;
    await p2.getByRole('button', { name: 'Change station or machines' }).click();
    await p2.getByRole('button', { name: 'Start my shift' }).click();
    await until(p2, () => st2.listReads > reads, 'the list read after Start');
    await p2.getByRole('button', { name: 'Hand over / close my shift' }).waitFor();
    await p2.getByText('Server figures unavailable', { exact: true }).first().waitFor();
    assert.doesNotMatch(await p2.locator('#app').innerText(), /No count yet|Nothing punched yet/);
  } finally { await second.context.close(); }
}

async function m3(browser, base) {
  // M3: Repair is confirmed only by the worker still in charge after its last answer; a failed update check is said separately
  const st = { shift: 'A', open: 'A' };
  const { context, page } = await operatorPage(browser, base, st, () => {
    window.__sw = { repair: { ok: true, version: 'synthetic' }, build: {} };
    const mk = () => ({ state: 'activated', scriptURL: location.origin + '/register/sw.js', addEventListener() { }, removeEventListener() { },
      postMessage(msg, ports) {
        const a = window.__sw, port = ports && ports[0];
        let reply = {};
        if (msg && msg.type === 'qr-repair') reply = a.repair;
        else if (msg && msg.type === 'qr-build') { reply = a.build; if (a.replaceAfterBuild) { this.state = 'redundant'; reg.active = mk(); } }
        if (port) setTimeout(() => port.postMessage(reply), 5);
      } });
    const reg = { active: null, installing: null, waiting: null, update: async () => { if (window.__sw.updateFails) throw new TypeError('synthetic network failure'); }, addEventListener() { } };
    reg.active = mk();
    window.__reg = reg;
    const container = { get controller() { return reg.active; }, ready: Promise.resolve(reg), register: async () => reg,
      getRegistration: async () => reg, addEventListener() { }, removeEventListener() { } };
    Object.defineProperty(Navigator.prototype, 'serviceWorker', { get: () => container, configurable: true });
  });
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).waitFor();
    await page.locator('#about').click();
    const button = page.locator('#repairOffline');
    await button.waitFor();
    const repair = async sw => {
      await page.evaluate(s => { window.__sw = s; window.__reg.active.state = 'activated'; }, sw);
      const before = await page.evaluate(() => [...document.getElementById('repairOffline').closest('dialog').querySelectorAll('p')].map(x => x.textContent).join('|'));
      await button.click();
      await page.waitForFunction(b0 => {
        const b = document.getElementById('repairOffline');
        const ps = b && [...b.closest('dialog').querySelectorAll('p')].map(x => x.textContent).join('|');
        return b && !b.disabled && ps !== b0 && /offline app (is|could|did|changed)/.test(ps);
      }, before);
      return page.evaluate(() => [...document.getElementById('repairOffline').closest('dialog').querySelectorAll('p')]
        .map(x => x.textContent).find(t => /offline app (is|could|did|changed)/.test(t)));
    };
    const full = { verified: true, saved: 14, total: 14, missing: [], build: 'B14', version: 'synthetic' };
    const replaced = await repair({ repair: { ok: true, version: 'synthetic' }, build: full, replaceAfterBuild: true });
    assert.match(replaced, /changed while it was being checked/, 'a worker replaced during the final check is not reported as repaired');
    assert.doesNotMatch(replaced, /complete again/);
    const unchecked = await repair({ repair: { ok: true, version: 'synthetic' }, build: full, updateFails: true });
    assert.match(unchecked, /complete again: 14 of 14 files checked.*could not be asked whether it has a newer version/);
    const ok = await repair({ repair: { ok: true, version: 'synthetic' }, build: full });
    assert.match(ok, /complete again: 14 of 14 files checked/);
    assert.doesNotMatch(ok, /could not be asked/);
  } finally { await context.close(); }
}

async function l1(browser, base) {
  // L1: the Close note stays on the shift screen across redraws (announced once) until OK is pressed
  const st = { shift: 'A', open: 'A', closeAnswer: 'none' };
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).click();
    await page.getByRole('button', { name: 'Close my shift', exact: true }).click(); await page.getByRole('button', { name: 'Confirm handover', exact: true }).click();
    await until(page, () => st.closes.length === 1, 'the Close request');
    await page.getByRole('button', { name: 'Back', exact: true }).click();
    const note = page.locator('#closeNote');
    await note.waitFor();
    assert.match(await note.innerText(), /No answer from the server/);
    // the shift screen is drawn again (a form opened and cancelled): the note is still there, without announcing it again
    await page.getByRole('button', { name: 'WIP count', exact: true }).click();
    await page.getByRole('button', { name: 'Cancel', exact: true }).click(); if (await page.getByRole('button', { name: 'Discard changes', exact: true }).isVisible()) await page.click('#dlgOk');
    await note.waitFor();
    assert.equal(await note.getAttribute('role'), null, 'not announced again');
    await page.getByRole('button', { name: 'Hand over / close my shift' }).click();
    await page.getByRole('button', { name: 'Back', exact: true }).click();
    await note.waitFor();
    await page.locator('#closeNoteOk').click();
    assert.equal(await note.count(), 0);
    await page.getByRole('button', { name: 'WIP count', exact: true }).click();
    await page.getByRole('button', { name: 'Cancel', exact: true }).click(); if (await page.getByRole('button', { name: 'Discard changes', exact: true }).isVisible()) await page.click('#dlgOk');
    await page.getByRole('button', { name: 'WIP count', exact: true }).waitFor();
    assert.equal(await note.count(), 0, 'acknowledged: not shown again');
  } finally { await context.close(); }
}

const checks = { h1Close, h1Other, h2Typing, h2Saving, h3, m1, m2, m3, l1 };
module.exports = async function r54(browser, base) {
  for (const f of Object.values(checks)) await f(browser, base);
};
module.exports.checks = checks;
