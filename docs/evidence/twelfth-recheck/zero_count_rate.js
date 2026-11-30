// Decision 13 (plant rule, 30 Nov 2026): the web dashboard's wording for a rate that includes rejects booked on confirmed-zero
// machine-shifts, and for a row with no production. The real report is fetched, then its rate fields are replaced with Astra's
// worked example (100 produced, 2 + 3 rejects in the rate, 4 left out for a missing count) and a machine with only zero counts.
const { chromium } = require('playwright');
const B = 'http://127.0.0.1:5080/dashboard/';
(async () => {
  const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1280, height: 900 } }); const errs = [];
  p.on('console', (m) => { if (m.type() === 'error') errs.push(m.text()); });
  await p.route('**/api/reports/totals*', async (r) => {
    const res = await r.fetch(); const j = await res.json(); if (!j.total) return r.fulfill({ response: res });   // an error answer passes through
    j.total.rate = { produced: 100, rejectedWithProduction: 2, rate: 0.05, coverage: 0.555556, rejectedWithoutCount: 4, rejectedOnZeroCount: 3,
      countSlots: 2, expectedSlots: 3, countRows: 2, rosterUncertain: false, rejectedInRate: 5, rejectedTotal: 9 };
    if (j.topMachines && j.topMachines.length) j.topMachines[0].rate = { produced: 0, rejectedWithProduction: 0, rate: null, coverage: 1, rejectedWithoutCount: 0, rejectedOnZeroCount: 3,
      countSlots: 1, expectedSlots: 1, countRows: 1, rosterUncertain: false, rejectedInRate: 3, rejectedTotal: 3 };
    r.fulfill({ response: res, json: j });
  });
  await p.goto(B); await p.fill('#user', 'anita.s'); await p.fill('#pass', 'Demo-Pass-12345'); await p.click('#loginForm button[type=submit]');
  await p.waitForFunction(() => (document.getElementById('dRate')?.textContent || '').trim() !== '', null, { timeout: 30000 });
  await p.waitForTimeout(800);
  const out = await p.evaluate(() => ({ value: document.getElementById('tRate').textContent, note: document.getElementById('dRate').textContent,
    noProductionRows: [...document.querySelectorAll('#machines tbody tr td:last-child')].filter((td) => td.textContent.includes('No production')).length,
    noProductionTitle: [...document.querySelectorAll('#machines tbody tr td:last-child')].find((td) => td.textContent.includes('No production'))?.getAttribute('title')
      || [...document.querySelectorAll('#machines tbody tr td:last-child *')].find((x) => x.textContent.includes('No production'))?.getAttribute('title') }));
  out.pass = out.value === '5.00%' && /5 rejected of 100 produced/.test(out.note) && /incl\. 3 on shifts with no production/.test(out.note)
    && /4 left out \(no production count\)/.test(out.note) && out.noProductionRows === 1;
  out.consoleErrors = errs; console.log(JSON.stringify(out, null, 2)); await b.close();
})();
