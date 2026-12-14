// Run only against the disposable synthetic loopback walkthrough.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const { PW } = require('../e2e/seed.js');
const base = process.argv[2];
assert.match(base, /^http:\/\/127\.0\.0\.1:\d+$/);
(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    const page = await browser.newPage({ viewport: { width: 800, height: 1280 } });
    const errors = [];
    page.on('pageerror', e => errors.push(e.message));
    page.setDefaultTimeout(15000);
    await page.goto(base + '/register/');
    const press = name => page.getByRole('button', { name, exact: true }).click();
    async function login(user) {
      await page.fill('#user', user);
      await page.fill('#pass', PW);
      await page.click('#loginForm button[type=submit]');
      await page.waitForSelector('#app:not([hidden]) h2');
      await page.getByText(/Synthetic data/i).first().waitFor();
      assert.equal(await page.getByRole('button', { name: 'QM preview' }).count(), 0);
    }
    async function leave() {
      await page.click('#signout');
      await page.waitForSelector('#dlg[open], #loginForm:visible');
      if (await page.isVisible('#dlg[open]')) await page.click('#dlgOk');
      await page.waitForSelector('#loginForm');
    }
    await login('op.gdc');
    await press('Report a Problem');
    assert.equal(await page.locator('#issueType option').count(), 8);
    await page.selectOption('#issueType','1');
    await page.click('#dlgOk');
    await press('My reports');
    assert.match(await page.innerText('#dlgBody'), /Missing defect/);
    assert.equal(await page.getByRole('button', { name: 'Mark resolved' }).count(), 0);
    await page.click('#dlgOk');
    await leave();
    await login('op.mc');
    await press('My reports');
    assert.equal(await page.locator('.issueRow').count(), 0);
    await page.click('#dlgOk');
    await leave();
    await login('qm.a');
    await press('Tablet problems');
    await press('Mark resolved');
    await page.click('#dlgOk');
    await page.getByText('Resolved', { exact: true }).waitFor();
    await page.click('#dlgOk');
    await leave();
    await login('op.gdc');
    await press('My reports');
    assert.match(await page.innerText('#dlgBody'), /Resolved/);
    assert.deepEqual(errors, []);
    console.log('PASS same-browser report, operator isolation, QM resolution and operator status');
  } finally { await browser.close(); }
})().catch(e => { console.error(e); process.exitCode = 1; });
