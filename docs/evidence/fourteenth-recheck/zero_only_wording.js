// Astra thirteenth recheck (decision 13 wording): a selection whose received counts are all 0. Incomplete (one machine-shift has no
// count, 4 rejects on it): "0 produced", what is missing and both reject quantities. Complete: "No production".
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
const zero = (complete, todayOnly = false) => todayOnly ? ({ produced: 0, rejectedWithProduction: 0, rate: null, coverage: 0, rejectedWithoutCount: 4,
  rejectedOnZeroCount: 0, countSlots: 0, expectedSlots: 0, countRows: 1, rosterUncertain: false, rejectedInRate: 0, rejectedTotal: 4 }) : ({ produced: 0, rejectedWithProduction: 0, rate: null, coverage: complete ? 1 : 3 / 7, rejectedWithoutCount: complete ? 0 : 4,
  rejectedOnZeroCount: 3, countSlots: complete ? 2 : 1, expectedSlots: 2, countRows: complete ? 2 : 1, rosterUncertain: false, rejectedInRate: 3, rejectedTotal: complete ? 3 : 7 });
(async () => {
  const b = await chromium.launch(); const out = {}; const errs = [];
  for (const [complete, todayOnly] of [[false, false], [true, false], [false, true]]) {
    const p = await b.newPage({ viewport: { width: 1280, height: 900 } }); p.on('console', (m) => { if (m.type() === 'error') errs.push(m.text()); });
    await p.route('**/api/reports/totals*', async (r) => { const res = await r.fetch(); const j = await res.json(); if (!j.total) return r.fulfill({ response: res });
      j.total.rate = zero(complete, todayOnly); if (j.topMachines && j.topMachines.length) j.topMachines[0].rate = zero(complete, todayOnly); r.fulfill({ response: res, json: j }); });
    await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]');
    await p.waitForFunction(() => (document.getElementById('dRate')?.textContent || '').trim() !== '', null, { timeout: 30000 }); await p.waitForTimeout(600);
    out[todayOnly ? 'todayNoSlotsDue' : complete ? 'complete' : 'incomplete'] = await p.evaluate(() => ({ value: document.getElementById('tRate').textContent, note: document.getElementById('dRate').textContent,
      machineCell: document.querySelector('#machines tbody tr td:last-child')?.textContent }));
    await p.close();
  }
  const i = out.incomplete, c = out.complete;
  const t = out.todayNoSlotsDue;
  out.pass = i.value === '0 produced' && /0 produced on reported shifts; 1 machine-shift has no count yet/.test(i.note) && /3 rejected parts booked on shifts with no production/.test(i.note)
    && /4 rejected parts on shifts with no count \(left out\)/.test(i.note) && /no rate can be calculated from the reported production/.test(i.note) && !/nothing was produced/.test(i.note)
    && /0 produced/.test(i.machineCell) && c.value === 'No production' && /No production/.test(c.machineCell) && /nothing was produced in the selection/.test(c.note)
    && t.value === '0 produced' && !/No production on any/.test(t.note) && /no rate can be calculated/.test(t.note);
  out.consoleErrors = errs; console.log(JSON.stringify(out, null, 2)); await b.close();
})();
