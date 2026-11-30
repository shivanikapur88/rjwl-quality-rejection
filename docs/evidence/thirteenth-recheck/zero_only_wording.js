// Astra thirteenth recheck (decision 13 wording): a selection whose received counts are all 0. Incomplete (one machine-shift has no
// count, 4 rejects on it): "0 produced", what is missing and both reject quantities. Complete: "No production".
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
const zero = (complete) => ({ produced: 0, rejectedWithProduction: 0, rate: null, coverage: complete ? 1 : 3 / 7, rejectedWithoutCount: complete ? 0 : 4,
  rejectedOnZeroCount: 3, countSlots: complete ? 2 : 1, expectedSlots: 2, countRows: complete ? 2 : 1, rosterUncertain: false, rejectedInRate: 3, rejectedTotal: complete ? 3 : 7 });
(async () => {
  const b = await chromium.launch(); const out = {}; const errs = [];
  for (const complete of [false, true]) {
    const p = await b.newPage({ viewport: { width: 1280, height: 900 } }); p.on('console', (m) => { if (m.type() === 'error') errs.push(m.text()); });
    await p.route('**/api/reports/totals*', async (r) => { const res = await r.fetch(); const j = await res.json(); if (!j.total) return r.fulfill({ response: res });
      j.total.rate = zero(complete); if (j.topMachines && j.topMachines.length) j.topMachines[0].rate = zero(complete); r.fulfill({ response: res, json: j }); });
    await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]');
    await p.waitForFunction(() => (document.getElementById('dRate')?.textContent || '').trim() !== '', null, { timeout: 30000 }); await p.waitForTimeout(600);
    out[complete ? 'complete' : 'incomplete'] = await p.evaluate(() => ({ value: document.getElementById('tRate').textContent, note: document.getElementById('dRate').textContent,
      machineCell: document.querySelector('#machines tbody tr td:last-child')?.textContent }));
    await p.close();
  }
  const i = out.incomplete, c = out.complete;
  out.pass = i.value === '0 produced' && /0 produced on reported shifts; 1 machine-shift has no count yet/.test(i.note) && /3 rejected parts booked on shifts with no production/.test(i.note)
    && /4 rejected parts on shifts with no count \(left out\)/.test(i.note) && /0 produced/.test(i.machineCell) && c.value === 'No production' && /No production/.test(c.machineCell);
  out.consoleErrors = errs; console.log(JSON.stringify(out, null, 2)); await b.close();
})();
