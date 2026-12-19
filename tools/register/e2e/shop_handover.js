// Real register UI and IndexedDB, synthetic shop assignments and loopback API responses.
'use strict';
const assert = require('node:assert/strict');

module.exports = async function shopHandover(browser, base) {
  const date = '2031-05-01';
  const stations = ['GDC', 'CNC'].map((name, i) => ({
    code: name + '-SYN', name, shopId: i + 1, stage: i ? 'MC' : 'GDC', kinds: ['WipCount'], machines: [],
  }));
  for (const source of stations) {
    const other = stations.find(s => s !== source);
    let current = source;
    const counts = [], closes = [];
    const context = await browser.newContext({ serviceWorkers: 'block' });
    try {
      const page = await context.newPage();
      await page.addInitScript(() => sessionStorage.setItem('qr.register.session',
        JSON.stringify({ userId: 42, token: 'synthetic', role: 'Inspector', gen: '0' })));
      await page.route('**/api/register/**', async route => {
        const url = new URL(route.request().url());
        let body = [];
        if (url.pathname.endsWith('/context')) body = { calendar: {}, context: {
          userId: 42, displayName: 'Synthetic Operator', registerRole: 'Operator', synthetic: true, stations,
          openShift: { id: 'stint-' + current.code, stationCode: current.code, productionDate: date,
            shiftCode: 'A', startedAt: date + 'T06:00:00Z', machineIds: [7] },
        }};
        else if (url.pathname.endsWith('/handover')) {
          const unsynced = Number(url.searchParams.get('unsyncedOnDevice'));
          counts.push([Number(url.searchParams.get('shopId')), unsynced]);
          const conflict = 'Conflicting production and rejection counts';
          body = { status: 'Open', exceptions: [conflict], machines: [
            {machineId:7,state:conflict,produced:30,rejects:39}], unsynced };
        } else if (url.pathname.endsWith('/close')) {
          const request = route.request().postDataJSON();
          closes.push(request);
          body = { status: 'Open', close: { ...request, outcome: 'Closed' } };
        } else if (url.pathname.endsWith('/submissions') && route.request().method() === 'POST') {
          return route.fulfill({ status: 503, json: { code: 'test_offline' } });
        } else if (url.pathname.endsWith('/catalogue')) body = {};
        await route.fulfill({ json: body });
      });
      await page.goto(base + '/register/');
      await page.getByRole('button', { name: 'WIP count', exact: true }).click();
      await page.locator('input[name=countedQuantity]').fill('7');
      await page.locator('#app form button[type=submit]').click();
      await page.locator('#outboxCount').waitFor();
      const ownRows = () => page.evaluate(() => Outbox.forOwner(Outbox.ownerKey(42)));
      const [punch] = await ownRows();
      assert.equal(punch.shopId, source.shopId);
      const openHandover = async () => {
        await page.getByRole('button', { name: 'Hand over / close my shift' }).click();
        const close = page.getByRole('button', { name: 'Close my shift', exact: true });
        await close.waitFor();
        return close;
      };
      assert.ok(await (await openHandover()).isDisabled());
      assert.deepEqual(counts.at(-1), [source.shopId, 1]);
      const warning = page.locator('.chip.missing').filter({hasText:'Conflicting production and rejection counts'});
      await warning.waitFor();
      assert.match(await page.locator('.kpi').filter({hasText:'Machines with conflicting counts'}).innerText(), /^1\s/);
      assert.match(await warning.locator('xpath=ancestor::tr').innerText(), /30\s+39/);
      current = other;
      await page.reload();
      const close = await openHandover();
      assert.ok(await close.isEnabled());
      assert.deepEqual(counts.at(-1), [other.shopId, 0]);
      await Promise.all([page.waitForResponse(r => r.url().endsWith('/shifts/close')), close.click().then(() => page.click('#dlgOk'))]);
      assert.equal(closes.length, 1);
      assert.deepEqual([closes[0].shopId, closes[0].unsyncedOnDevice, closes[0].attendanceId],
        [other.shopId, 0, 'stint-' + other.code]);
      assert.deepEqual((await ownRows()).map(o => o.id), [punch.id]);

      // Exercise both transaction orders on an isolated owner's queue, including old rows
      // whose station is known and those whose station has disappeared from the context.
      const facts = await page.evaluate(async ({ date, source, other, stations }) => {
        const owner = Outbox.ownerKey(43);
        const row = { id: crypto.randomUUID(), owner, productionDate: date, shiftCode: 'A',
          stationCode: source.code, state: 'refused' };
        const begin = shop => Outbox.beginClose(owner, date, 'A', null, 'other-stint', shop.shopId, shop.name, stations);
        await Outbox.put(row);
        const same = await begin(source);
        const mark = await begin(other);
        const during = async (shopId, stationCode) => {
          try { await Outbox.save({ ...row, id: crypto.randomUUID(), shopId, stationCode }); return 'saved'; }
          catch (e) { if (e.closing) return 'held'; throw e; }
        };
        const saveSame = await during(other.shopId, other.code);
        const saveOther = await during(source.shopId, source.code);
        await Outbox.endClose(owner, mark.token);
        await Outbox.put({ ...row, stationCode: 'UNMAPPED-SYN' });
        const unknown = await begin(other);
        return { same: same.left, otherOpened: !!mark.token, saveSame, saveOther, unknown: unknown.left };
      }, { date, source, other, stations });
      assert.deepEqual(facts, { same: 1, otherOpened: true, saveSame: 'held', saveOther: 'saved', unknown: 1 });
    } finally { await context.close(); }
  }
};
