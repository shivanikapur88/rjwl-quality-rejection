// R125. The analysis screen keeps the stage that found a defect, and shows the management figure beside its own rate.
// Synthetic answers on loopback. Usage: node r125-analysis.cjs <base url> [screenshot dir]
const { chromium } = require('playwright'), assert = require('node:assert/strict'), path = require('node:path');
const header = { source: 'Synthetic register 2036-09', revision: '11111111-1111-4111-8111-111111111111', periodFrom: '2036-09-01', periodTo: '2036-09-30', dataThrough: '2036-09-30',
  publishedAtUtc: '2036-09-30T10:00:00Z', from: '2036-09-01', to: '2036-09-30', inventoryStatus: null, missing: [], notes: [] };
const row = (stage, stageLabel, defect, rejected, inRate, left) => ({ model: 'SYN-A', stage, stageLabel, defect, rejected, shareOfRejects: rejected / 6, denominator: 200, denominatorBasis: 'Cast',
  denominatorLabel: 'wheels cast', rate: inRate / 200, rateLabel: 'Rejects ÷ wheels cast', rateUnavailable: null, lowVolume: false, confirmedCause: null, rateNumerator: inRate, excludedFromRate: left,
  periodRate: left ? rejected / 200 : null, periodDenominator: left ? 200 : null });
const all = [row('GDC', 'GDC stage (casting)', 'SYN shrink', 3, 3, 0), row('POSTOPS', 'Post Operations', 'SYN dent', 2, 1, 1), row('POSTOPS', 'Post Operations', 'SYN crack', 1, 1, 0)];
const answer = stage => ({ header, mode: 'count', stage: stage || null, model: null, totalRejects: 6, excludedWarmUp: 0, excludedSetting: 0, rows: all.filter(x => !stage || x.stage === stage),
  models: [{ model: 'SYN-A', rejected: 6, shareOfRejects: 1, byStage: { GDC: 3, POSTOPS: 3 }, cast: 200, machiningPieces: null, gdcRejected: 3, gdcRate: 0.015, laterRejected: 0, laterPerMachiningPiece: null,
    gdcInRate: 3, laterInRate: 0, gdcLowVolume: false, laterLowVolume: false, gdcRateNote: null, laterRateNote: null, postOpsRejected: 3, postOpsRate: 0.01, postOpsInRate: 2, postOpsRateNote: null, postOpsCast: 200 }],
  summaryChecks: [], availableModels: ['SYN-A'], lowVolumeThreshold: 100, stageSheetsFrom: null, stageSheetsTo: null });
(async () => {
  const base = process.argv[2], out = process.argv[3]; assert.equal(new URL(base).hostname, '127.0.0.1');
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    for (const [name, width, height] of [['desktop', 1366, 900], ['phone', 390, 844]]) {
      const context = await browser.newContext({ viewport: { width, height }, serviceWorkers: 'block', deviceScaleFactor: out ? 2 : 1 }), page = await context.newPage(), errors = [], asked = [];
      page.on('pageerror', e => errors.push(String(e)));
      await page.route('**/api/**', route => {
        const u = new URL(route.request().url());
        if (u.pathname === '/api/auth/login') return route.fulfill({ json: { token: 'SYN', role: 'Supervisor', displayName: 'SYN Reader', username: 'SYN', expiresAt: '2099-01-01T00:00:00Z' } });
        if (u.pathname === '/api/analysis/model-defect') { asked.push(u.searchParams.get('stage') || ''); return route.fulfill({ json: answer(u.searchParams.get('stage')) }); }
        if (u.pathname === '/api/reports/calendar') return route.fulfill({ json: { productionDate: '2036-09-30', shifts: [], shiftCode: 'S1' } });
        if (u.pathname === '/api/shops') return route.fulfill({ json: [] });
        return route.fulfill({ status: 404, json: { title: 'SYN none', code: 'none' } });
      });
      await page.goto(base + '/dashboard/#view=model'); await page.fill('#user', 'SYN'); await page.fill('#pass', 'SYN'); await page.click('#loginForm button[type=submit]');
      await page.getByText('Post Operations rejects ÷ wheels cast').first().waitFor({ state: 'attached', timeout: 6000 });
      const text = (await page.locator('main:visible, #analysis:visible').allInnerTexts()).join('\n').replace(/\s+/g, ' ');
      assert.match(text, /1\.50% \(3 ÷ 200\)/, 'GDC has its own three'); assert.match(text, /1\.00% \(2 ÷ 200\) · 1 excl\./, 'Post Operations is a column of its own');
      assert.match(text, /with them: 1\.00% \(2 ÷ 200\), as the management report counts/, 'both percentages of the row are given');
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), name + ': no sideways scrolling');
      if (out) await page.screenshot({ path: path.join(out, `r125_analysis_${name}.png`), fullPage: true });
      const stage = page.locator('select[name=stage]'); assert.ok((await stage.locator('option').allTextContents()).includes('Post Operations'));
      if (!await stage.isVisible()) await page.locator('summary', { hasText: 'Filters' }).click();
      await stage.selectOption('POSTOPS'); await page.waitForFunction(() => !/SYN shrink/.test(document.body.innerText)); assert.equal(asked.at(-1), 'POSTOPS');
      assert.deepEqual(errors, []); await context.close();
    }
    console.log('R125 analysis screen: OK');
  } finally { await browser.close(); }
})().catch(e => { console.error(e); process.exit(1); });
