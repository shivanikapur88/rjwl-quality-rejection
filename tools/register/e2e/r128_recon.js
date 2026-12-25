// R128 (M1, M3, WS5): the result of a reconciliation as the screen shows it, in English and in Hindi, and the warning beside the new layout.
// Mocked answers and synthetic data only.
//   each_outcome_first           each outcome is named first, with its open points; an unqualified "agree" stands only beside a clear workbook
//   reopened_and_earlier_runs    a reopened run shows its outcome; a run of an earlier version says that formulas were not checked
//   new_layout_warning           the download of the new layout says that it is not for the morning dashboard
// Run alone: node tools/register/e2e/r128_recon.js [check names]
const assert = require('node:assert/strict');
const { reviewerPage } = require('./r58_workflow').helpers;

const point = (kind, where, what) => ({ kind, where, what, recorded: '6.00%', expected: null, date: null });
const CASES = {
  calculated: ['Calculation reconciled', 'गणना का मिलान हो गया', []], saved: ['Saved values reconciled', 'सेव किए गए मानों का मिलान हो गया', []],
  formulas_open: ['Formula verification incomplete', 'फ़ॉर्मूलों की जाँच अधूरी', [point('Not verified', 'Rej. Trends!D46', 'the formula has no saved result')]],
  errors: ['Workbook contains errors', 'वर्कबुक में त्रुटियाँ हैं', [point('Excel error', 'Rej. Trends!D46', 'CR %: an Excel error value (#DIV/0!)')]],
  review: ['Workbook requires review', 'वर्कबुक को देखकर जाँचना ज़रूरी है', [point('To look at', 'Rej. Trends!D46', 'CR % is saved as text')]],
};
const summary = (outcome, more = {}) => ({ agree: 3, differ: 0, registerOnly: 0, sheetOnly: 0, allAgree: true, monthComplete: true, periodComplete: true, coverage: [], controls: [], lines: [], notes: [],
  outcome, clean: outcome === 'calculated' || outcome === 'saved', layout: 'stage-wise-1', checks: { formulas: outcome === 'saved' ? 0 : 12, verified: outcome === 'saved' ? 0 : 11, open: CASES[outcome][2] }, ...more });
const sheets = page => page.locator('nav.tabs button').filter({ hasText: /^(Sheets|शीट)/ }).click();
const AGREE = 'Monthly reconciliation complete: the register and the sheets agree.', NOT_CLEAR = 'The workbook itself is not clear: see its result above.';

async function each_outcome_first(browser, base) {
  for (const hindi of [false, true]) {
    const st = { errors: [] }, { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, {}); let now = 'calculated';
    try {
      if (hindi) { await page.evaluate(() => localStorage.setItem('qr.register.lang', 'hi')); await page.reload(); }
      await page.route('**/api/register/reconciliations**', r => r.fulfill({ json: [] })); await page.route('**/api/register/reconcile', r => r.fulfill({ json: { month: '2032-03', summary: summary(now) } }));
      await sheets(page); const file = page.locator('input[type=file]'); await file.waitFor();
      for (const [code, [en, hi, open]] of Object.entries(CASES)) {
        now = code; await file.setInputFiles({ name: `SYN-${code}.xlsx`, mimeType: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', buffer: Buffer.from('synthetic') });
        const card = page.locator('section.card').filter({ has: file }); await card.locator('button.primary').click(); await card.getByRole('heading', { name: new RegExp(`SYN-${code}`) }).waitFor();
        const first = card.locator('p.note strong').first(); assert.equal(await first.innerText(), hindi ? hi : en, code);
        const text = await card.innerText(); if (!hindi) { assert(text.includes(AGREE)); assert.equal(text.includes(NOT_CLEAR), open.length > 0, code); }
        const table = card.locator('table').filter({ hasText: 'Rej. Trends!D46' }); assert.equal(await table.count(), open.length ? 1 : 0, code);
        // what was found in a cell stays as written; its kind and the table's title are translated
        if (hindi && open.length) assert(/^[^A-Za-z]*(Excel)?[^A-Za-z]*$/.test(await table.locator('.chip').innerText() + await table.locator('caption').innerText()), code + ': the kind and the title are in Hindi');
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), true, 'no sideways scroll');
      }
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

async function reopened_and_earlier_runs(browser, base) {
  const st = { errors: [] }, { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, {});
  try {
    const run = (id, fileName, verdict) => ({ id, month: '2032-03', runAt: '2032-03-31T05:00:00Z', fileName, fileSha256: 'a'.repeat(64), agree: 3, differs: 0, registerOnly: 0, sheetOnly: 0, controls: 0, monthComplete: true, verdict });
    const runs = [run(2, 'SYN-NEW.xlsx', 'Monthly reconciliation complete: the figures agree, workbook requires review. …'), run(1, 'SYN-OLD.xlsx', 'Monthly reconciliation complete: agrees. …')];
    const { outcome, clean, checks, layout, ...before } = summary('review');
    await page.route('**/api/register/reconciliations**', r => { const id = Number(/reconciliations\/(\d+)/.exec(r.request().url())?.[1]); return r.fulfill({ json: id ? { ...runs.find(x => x.id === id), detail: id === 2 ? summary('review') : before } : runs }); });
    await sheets(page); const row = n => page.getByRole('row').filter({ hasText: n }); await row('SYN-NEW').waitFor();
    assert.equal(await row('SYN-NEW').getByText('Workbook not clear').count(), 1); assert.equal(await row('SYN-OLD').getByText('Workbook not clear').count(), 0);
    await row('SYN-NEW').getByRole('button').click(); await page.getByText('Workbook requires review', { exact: true }).waitFor(); await page.getByText(NOT_CLEAR, { exact: false }).first().waitFor();
    await row('SYN-OLD').getByRole('button').click(); await page.getByText('This run was made before formulas and percentages were checked. Compare the workbook again.').waitFor();
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function new_layout_warning(browser, base) {
  const st = { errors: [] }, { context, page } = await reviewerPage(browser, base, st, 'PlantQualityManager', 43, {});
  try {
    await page.route('**/api/register/reconciliations**', r => r.fulfill({ json: [] }));
    await page.route('**/api/register/export/dpr**', r => { const next = r.request().url().includes('stage-wise-1'); return r.fulfill({ body: Buffer.from('synthetic'), headers: { 'Content-Disposition': `attachment; filename=${next ? 'NEW' : 'OLD'}.xlsx`, 'X-Register-Dashboard': next ? 'does-not-read' : 'reads', 'X-Register-Days': '2032-03-01' } }); });
    await sheets(page); const said = page.getByText('NEW.xlsx: not for the morning dashboard.', { exact: false });
    await page.getByRole('button', { name: 'Download in the new layout' }).click(); await said.waitFor();
    await page.getByRole('button', { name: 'Download the register month as a DPR workbook' }).click(); await page.getByText('OLD.xlsx downloaded', { exact: false }).waitFor(); assert.equal(await page.getByText('OLD.xlsx: not for', { exact: false }).count(), 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { each_outcome_first, reopened_and_earlier_runs, new_layout_warning };
module.exports = async function r128(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
if (require.main === module) {
  const only = process.argv.slice(2);
  require('./r63_workflow').standalone({ checks: only.length ? Object.fromEntries(Object.entries(checks).filter(([n]) => only.includes(n))) : checks }, 'r128_recon')
    .catch(e => { console.error(e); process.exitCode = 1; });
}
