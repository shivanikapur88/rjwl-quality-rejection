// Run only against the disposable synthetic loopback walkthrough.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const { PW } = require('../e2e/seed.js');
const base = process.argv[2];
assert.match(base, /^http:\/\/127\.0\.0\.1:\d+$/);
(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    let page = await browser.newPage({ viewport: { width: 800, height: 1280 } });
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
    const written = page.waitForResponse(r => r.url().endsWith('/api/register/issues') && r.request().method() === 'POST');
    await page.click('#dlgOk');
    const { id } = await (await written).json();
    assert.ok(id);
    await press('Alerts');
    await page.waitForSelector('#dlg[open] .note');
    assert.match(await page.innerText('#dlgBody'), /Missing defect/);
    assert.equal(await page.getByRole('button', { name: 'Mark resolved' }).count(), 0);
    await page.click('#dlgOk');
    await leave();
    await login('op.mc');
    await press('Alerts');
    await page.waitForSelector('#dlg[open] .note');
    assert.equal(await page.locator('#report-'+id).count(), 0);
    await page.click('#dlgOk');
    await leave();
    const operator=page;
    const qm=await browser.newPage();
    page=qm;
    await page.goto(base+'/register/');
    await login('qm.a');
    await press('Quality alerts');
    await page.locator('#report-'+id).getByRole('button',{name:'Mark resolved'}).click();
    const resolution = page.waitForResponse(r => r.url().endsWith('/issues/'+id+'/resolve'));
    await page.click('#dlgOk');
    assert.ok((await resolution).ok());
    await page.getByText('Resolved', { exact: true }).first().waitFor();
    await page.click('#dlgOk');
    await leave();
    page=operator;
    await login('op.gdc');
    await press('Alerts');
    await page.waitForSelector('#dlg[open] .note');
    assert.match(await page.innerText('#dlgBody'), /Resolved/);
    assert.deepEqual(errors, []);
    console.log('PASS cross-browser report, operator isolation, QM resolution and operator status');
  } finally { await browser.close(); }
})().catch(e => { console.error(e); process.exitCode = 1; });
