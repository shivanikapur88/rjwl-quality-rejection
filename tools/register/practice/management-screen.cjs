// Connected synthetic review. Exercise the dedicated management tab, scope and download.
const {chromium}=require('playwright');
const {PW}=require('../e2e/seed');
const assert=require('node:assert/strict');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
(async()=>{
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try {
    const page=await browser.newPage({viewport:{width:800,height:1280}});
    const errors=[];
    page.on('pageerror',e=>errors.push(e.message));
    await page.goto(base+'/register/');
    await page.fill('#user','mgmt');
    await page.fill('#pass',PW);
    await page.click('#loginForm button[type=submit]');
    const first=page.waitForResponse(r=>r.url().includes('/reports/management?'));
    await page.locator('nav.tabs').getByRole('button',{name:'Management',exact:true}).click();
    const report=await (await first).json();
    assert.equal(report.synthetic,true);
    assert.equal(report.shift,'S1+S2');
    const panel=page.locator('#app .mgPanel');
    await panel.waitFor();
    assert.equal(await panel.locator('details').count(),18);
    await page.getByLabel('Reported shifts').selectOption('S2');
    assert.equal(await panel.count(),0);
    await page.getByRole('button',{name:'Management report',exact:true}).click();
    await panel.waitFor();
    assert.match(await panel.locator('.mgBanner').innerText(),/S2/);
    const [download]=await Promise.all([page.waitForEvent('download'),panel.getByRole('button',{name:'Download latest Excel report'}).click()]);
    assert.match(download.suggestedFilename(),/S2\.xlsx$/);
    assert.deepEqual(errors,[]);
    console.log('PASS management tab, change of scope, refresh and S2 workbook');
  } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
