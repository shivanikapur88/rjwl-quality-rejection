// Two synthetic tabs inherit the same saved draft. Their resumed punches must
// have different submission numbers, even if the operator changes no fields.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const path = require('node:path');

(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    const context = await browser.newContext();
    const url = 'http://127.0.0.1:5198/';
    await context.route('**/*', r => r.request().url() === url
      ? r.fulfill({ path: path.resolve(process.argv[2], '01-TRY-IN-BROWSER.html'), contentType: 'text/html' })
      : r.abort());
    const pages = await Promise.all([context.newPage(), context.newPage()]);
    const button = (page, name) => page.getByRole('button', { name, exact: true }).first().click();
    await Promise.all(pages.map(async page => {
      page.setDefaultTimeout(12000);
      await page.goto(url);
      await page.check('[name=station][value=MC-LINE]');
      await page.check('[name=shift][value=S1]');
      await page.click('#app form button[type=submit]');
      await button(page, 'Reject');
      await page.check('[name=category][value=MR]');
      await page.locator('[name=machineId]').first().check();
      await page.locator('[name=defect]').first().check();
      await page.selectOption('[name=modelId]', { label: 'SYN-MODEL-P83' });
      await page.locator('[name=dieId]').first().check();
      await page.fill('[name=castingDate]', '2026-12-10');
    }));
    const draft = await pages[0].evaluate(() => sessionStorage.getItem(Object.keys(sessionStorage).find(k=>k.includes('qr.draft.'))));
    assert.equal(Object.keys(JSON.parse(draft)).length, 1);
    // Practice uses a separate simulated shift per tab. Copy only the draft map
    // into the destination stint and redraw the shift before pressing Resume.
    const numbers = await Promise.all(pages.map(async page => {
      await button(page, 'Keep draft');
      await page.getByRole('button',{name:'Resume draft'}).waitFor();
      await page.evaluate(data => {
        sessionStorage.setItem(Object.keys(sessionStorage).find(k=>k.includes('qr.draft.')), data);
        const fetch = window.fetch;
        window.sentNumbers = [];
        window.fetch = (address, options) => {
          if (options?.method === 'POST' && String(address).endsWith('/submissions'))
            window.sentNumbers.push(JSON.parse(options.body).submissionId);
          return fetch(address, options);
        };
      }, draft);
      await button(page, 'Reject');
      await button(page, 'Back');
      await button(page, 'Resume draft');
      await page.click('#app form button[type=submit]');
      await page.waitForFunction(() => window.sentNumbers.length > 0);
      return page.evaluate(() => window.sentNumbers[0]);
    }));
    assert.ok(numbers.every(id => id && !(id in JSON.parse(draft))));
    assert.notEqual(numbers[0], numbers[1]);
    console.log('PASS independent submission numbers for two tabs resuming the same draft');
  } finally {
    await browser.close();
  }
})().catch(e => { console.error(e); process.exitCode = 1; });
