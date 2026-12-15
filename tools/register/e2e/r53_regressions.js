// R53: Astra R52 regressions (H1, H2, M1, M2, M3, M4) on the real register UI and IndexedDB, with synthetic loopback API answers.
'use strict';
const assert = require('node:assert/strict');

const date = '2031-06-02';
const shifts = [['A', '06:00:00'], ['B', '14:00:00'], ['C', '22:00:00']].map(([shiftCode, startTime]) => ({ shiftCode, startTime }));
const station = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Production', 'Rejection', 'WipCount'],
  machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };

/** One operator page whose API answers come from `st` (changed by the test as it goes). */
async function operatorPage(browser, base, st, init) {
  const context = await browser.newContext({ serviceWorkers: 'block' });
  const page = await context.newPage();
  await page.addInitScript(() => sessionStorage.setItem('qr.register.session',
    JSON.stringify({ userId: 42, token: 'synthetic', role: 'Inspector', gen: '0' })));
  if (init) await page.addInitScript(init);
  Object.assign(st, { starts: [], closes: [], contextReads: 0 });
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
    if (p.endsWith('/context')) {
      st.contextReads++;
      if (st.contextGate) await st.contextGate;
      if (st.contextFails) return route.abort('failed');
      return route.fulfill({ json: { calendar: { productionDate: date, currentShift: st.shift, shifts }, context: {
        userId: 42, displayName: 'Synthetic Operator', registerRole: 'Operator', synthetic: true, stations: [station],
        openShift: st.open ? { id: 'stint-r53', stationCode: station.code, productionDate: date, shiftCode: st.open,
          startedAt: date + 'T06:00:00Z', machineIds: [1] } : null } } });
    }
    if (p.endsWith('/shift/start') && method === 'POST') {
      const body = route.request().postDataJSON();
      st.starts.push(body); st.open = body.shiftCode;
      return route.fulfill({ json: {} });
    }
    if (p.endsWith('/handover')) return route.fulfill({ json: { status: 'Open', exceptions: [], machines: [], unsynced: 0 } });
    if (p.endsWith('/shifts/close') && method === 'POST') {
      const body = route.request().postDataJSON();
      st.closes.push(body);
      if (st.closeGate) await st.closeGate;
      if (st.closeAnswer === 'none') return route.fulfill({ status: 503, json: { code: 'synthetic_no_answer' } });
      st.open = null;
      if (st.failAfterClose) st.contextFails = true;
      return route.fulfill({ json: { status: 'Open', close: { ...body, outcome: 'Closed' } } });
    }
    if (p.endsWith('/submissions') && method === 'GET' && st.listFails) return route.fulfill({ status: 500, json: { code: 'synthetic_failure' } });
    if (p.endsWith('/catalogue')) return route.fulfill({ json: {} });
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  return { context, page };
}

async function h1(browser, base) {
  // The shift turns from A to B while the Start screen is open: Start draws the screen again with B chosen and starts nothing
  const st = { shift: 'A', open: null };
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('heading', { name: 'Start your shift' }).waitFor();
    assert.equal(await page.locator('input[name=shift][value=A]').isChecked(), true);
    await page.locator('input[name=machine][value="1"]').check();
    st.shift = 'B';
    await page.getByRole('button', { name: 'Start my shift' }).click();
    await page.getByText(/The production day or shift changed while this screen was open/).waitFor();
    assert.equal(st.starts.length, 0, 'nothing started on the stale calendar');
    assert.equal(await page.locator('input[name=shift][value=B]').isChecked(), true);
    assert.equal(await page.locator('input[name=machine][value="1"]').isChecked(), true, 'the machines chosen are kept');
    await page.getByRole('button', { name: 'Start my shift' }).click();
    await page.getByRole('button', { name: 'Hand over / close my shift' }).waitFor();
    assert.deepEqual(st.starts.map(s => [s.productionDate, s.shiftCode, s.machineIds]), [[date, 'B', [1]]]);
  } finally { await context.close(); }

  // A shift the person chose on purpose is kept, even when the current shift turned meanwhile
  const st2 = { shift: 'A', open: null };
  const second = await operatorPage(browser, base, st2);
  try {
    const p2 = second.page;
    await p2.getByRole('heading', { name: 'Start your shift' }).waitFor();
    await p2.locator('input[name=machine][value="1"]').check();
    await p2.locator('input[name=shift][value=C]').check();
    st2.shift = 'B';
    await p2.getByRole('button', { name: 'Start my shift' }).click();
    await p2.getByRole('button', { name: 'Hand over / close my shift' }).waitFor();
    assert.deepEqual(st2.starts.map(s => s.shiftCode), ['C']);
  } finally { await second.context.close(); }
}

async function h2(browser, base) {
  // H2: a Close whose answer comes late (no answer: 503) while the operator types in a form: the form and its value stay; the note
  // waits for the shift screen
  const st = { shift: 'A', open: 'A' };
  let release;
  st.closeGate = new Promise(r => { release = r; });
  st.closeAnswer = 'none';
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).click();
    const close = page.getByRole('button', { name: 'Close my shift', exact: true });
    await close.waitFor();
    await close.click();
    await page.click('#dlgCancel');
    assert.equal(st.closes.length, 0, 'Cancel at handover does not send a Close');
    assert.equal(await close.isEnabled(), true, 'the handover screen stays available');
    await close.click(); await page.click('#dlgOk');
    for (let i = 0; i < 50 && !st.closes.length; i++) await page.waitForTimeout(100);
    assert.equal(st.closes.length, 1);
    await page.getByRole('button', { name: 'Back', exact: true }).click();
    await page.getByRole('button', { name: 'WIP count', exact: true }).click();
    const qty = page.locator('input[name=countedQuantity]');
    await qty.fill('17');
    const answered = page.waitForResponse(r => r.url().endsWith('/shifts/close'));
    release();
    await answered;
    await page.waitForTimeout(600);
    assert.equal(await qty.isVisible(), true, 'the form is not replaced by the late answer');
    assert.equal(await qty.inputValue(), '17', 'what the operator typed is kept');
    await page.getByRole('button', { name: 'Cancel', exact: true }).click(); if (await page.getByRole('button', { name: 'Discard changes', exact: true }).isVisible()) await page.click('#dlgOk');
    const note = page.locator('#closeNote');
    await note.waitFor();
    assert.match(await note.innerText(), /No answer from the server: your shift may or may not be closed/);
  } finally { await context.close(); }
}

async function h2back(browser, base) {
  // H2 (redraw race): a Close with no answer draws the handover card again; the operator presses Back while that drawing still
  // waits for the server: the shift screen stays (with the Close's note), the late drawing does not cover it
  const st = { shift: 'A', open: 'A', closeAnswer: 'none' };
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).click();
    const close = page.getByRole('button', { name: 'Close my shift', exact: true });
    await close.waitFor();
    let release;
    st.contextGate = new Promise(r => { release = r; });
    const reads = st.contextReads;
    await close.click(); await page.click('#dlgOk');
    for (let i = 0; i < 100 && st.contextReads === reads; i++) await page.waitForTimeout(50);
    assert.ok(st.contextReads > reads, 'the card is being drawn again');
    await page.getByRole('button', { name: 'Back', exact: true }).click();
    await page.getByRole('button', { name: 'WIP count', exact: true }).waitFor();
    st.contextGate = null; release();
    await page.waitForTimeout(800);
    assert.equal(await page.getByRole('button', { name: 'WIP count', exact: true }).isVisible(), true, 'the shift screen stays');
    assert.equal(await page.getByRole('heading', { name: 'Hand over / close my shift' }).count(), 0, 'the late drawing does not cover it');
    assert.match(await page.locator('#closeNote').innerText(), /No answer from the server/);
  } finally { await context.close(); }
}

async function m1(browser, base) {
  // M1: the Close is done on the server and the next read of the shift fails: the closed stint ends here at once ("Handover
  // complete", nothing to punch, also after a reload from the kept context); "Try again" then opens the Start screen
  const st = { shift: 'A', open: 'A', closeAnswer: 'closed', failAfterClose: true };
  const { context, page } = await operatorPage(browser, base, st);
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).click();
    const close = page.getByRole('button', { name: 'Close my shift', exact: true });
    await close.waitFor();
    await close.click(); await page.click('#dlgOk');
    await page.getByRole('heading', { name: 'Handover complete' }).waitFor();
    assert.equal(st.closes.length, 1);
    assert.equal(await page.getByRole('button', { name: 'WIP count', exact: true }).count(), 0, 'nothing of the closed stint can be punched');
    assert.equal(await page.getByRole('button', { name: 'Hand over / close my shift' }).count(), 0);
    st.contextFails = false; st.failAfterClose = false;
    await page.getByRole('button', { name: 'Try again' }).click();
    await page.getByRole('heading', { name: 'Start your shift' }).waitFor();
  } finally { await context.close(); }
}

async function m2(browser, base) {
  // M2: "Repair the offline app" says success only when the worker confirms a complete bundle with its build and version
  const st = { shift: 'A', open: 'A' };
  const { context, page } = await operatorPage(browser, base, st, () => {
    window.__sw = { repair: { ok: true, version: 'synthetic' }, build: {}, redundant: false };
    const own = { state: 'activated', scriptURL: location.origin + '/register/sw.js', addEventListener() { }, removeEventListener() { },
      postMessage(msg, ports) {
        const a = window.__sw, port = ports && ports[0];
        let reply = {};
        if (msg && msg.type === 'qr-repair') { reply = a.repair; if (a.redundant) own.state = 'redundant'; }
        else if (msg && msg.type === 'qr-build') reply = a.build;
        if (port) setTimeout(() => port.postMessage(reply), 5);
      } };
    const reg = { active: own, installing: null, waiting: null, update: async () => { }, addEventListener() { } };
    const container = { get controller() { return own; }, ready: Promise.resolve(reg), register: async () => reg,
      getRegistration: async () => reg, addEventListener() { }, removeEventListener() { } };
    Object.defineProperty(Navigator.prototype, 'serviceWorker', { get: () => container, configurable: true });
  });
  try {
    await page.getByRole('button', { name: 'Hand over / close my shift' }).waitFor();
    await page.locator('#about').click();
    const button = page.locator('#repairOffline');
    await button.waitFor();
    const repair = async sw => {
      await page.evaluate(s => { window.__sw = s; }, sw);
      await button.click();
      await page.waitForFunction(() => {
        const b = document.getElementById('repairOffline');
        const p = b && b.closest('dialog') && [...b.closest('dialog').querySelectorAll('p')].find(x => /offline app (is|could|did)/.test(x.textContent));
        return b && !b.disabled && p;
      });
      return page.evaluate(() => [...document.getElementById('repairOffline').closest('dialog').querySelectorAll('p')]
        .map(x => x.textContent).find(t => /offline app (is|could|did)/.test(t)));
    };
    const full = { verified: true, saved: 14, total: 14, missing: [], build: 'B14', version: 'synthetic' };
    assert.match(await repair({ repair: { ok: true, version: 'synthetic' }, build: { ...full, saved: 13, missing: ['b14/outbox.js'] } }),
      /still incomplete: 13 of 14 files checked, missing or damaged: b14\/outbox\.js/);
    assert.match(await repair({ repair: { ok: true, version: 'synthetic' }, build: { ...full, build: undefined } }), /could not be confirmed as complete/);
    assert.match(await repair({ repair: { ok: true, version: 'synthetic' }, build: { ...full, version: 'another' } }), /could not be confirmed as complete/);
    assert.match(await repair({ repair: { ok: true, version: 'synthetic' }, build: full, redundant: true }), /could not be confirmed as complete/);
    await page.evaluate(() => { navigator.serviceWorker.controller.state = 'activated'; });   // a live worker again
    assert.match(await repair({ repair: { ok: true, version: 'synthetic' }, build: full }), /complete again: 14 of 14 files checked/);
  } finally { await context.close(); }
}

async function m3(browser, base) {
  // M3: the queue fails to open at first ("cannot store" alert); when storage comes back the alert goes by itself
  const st = { shift: 'A', open: null };
  const { context, page } = await operatorPage(browser, base, st, () => {
    window.failQueue = true;
    const open = IDBFactory.prototype.open;
    IDBFactory.prototype.open = function (...args) {
      if (args[0] === 'qr-register' && window.failQueue) throw new DOMException('synthetic storage failure', 'UnknownError');
      return open.apply(this, args);
    };
  });
  try {
    await page.getByRole('heading', { name: 'Start your shift' }).waitFor();
    const alert = page.locator('#noStore');
    await alert.waitFor();
    await page.evaluate(() => { window.failQueue = false; });
    await alert.waitFor({ state: 'detached', timeout: 15000 });
  } finally { await context.close(); }
}

async function m4(browser, base) {
  // M4: the server's list of this shift's entries cannot be read: the board never says "No count yet" or 0 rejects
  const st2 = { shift: 'A', open: 'A', listFails: true };
  const second = await operatorPage(browser, base, st2);
  try {
    const p2 = second.page;
    await p2.getByRole('button', { name: 'Hand over / close my shift' }).waitFor();
    await p2.getByText('Server figures unavailable', { exact: true }).first().waitFor();
    const text = await p2.locator('#app').innerText();
    assert.doesNotMatch(text, /No count yet|Nothing punched yet/);
    assert.match(text, /Server figures unavailable: your entries on the server could not be listed/);
  } finally { await second.context.close(); }
}

module.exports = async function r53(browser, base) {
  await h1(browser, base);
  await h2(browser, base);
  await h2back(browser, base);
  await m1(browser, base);
  await m2(browser, base);
  await m3(browser, base);
  await m4(browser, base);
};
