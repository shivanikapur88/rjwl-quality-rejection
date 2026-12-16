// Fresh synthetic S1/S2 profile. Sign in normally and inject only a time discrepancy.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const { PW } = require('../e2e/seed.js');
const base = process.argv[2];
assert.match(base, /^http:\/\/127\.0\.0\.1:\d+$/);
(async () => {
  const browser = await chromium.launch({executablePath: process.env.CHROMIUM_PATH});
  try {
    const page = await browser.newPage({timezoneId:'Asia/Kolkata',viewport:{width:800,height:1280}});
    let shiftStarts=0, simulated=false;
    page.on('request', r=>{ if (r.url().endsWith('/shift/start')) shiftStarts++; });
    await page.route('**/api/register/context*', async route=>{
      const response = await route.fetch();
      const json = await response.json();
      assert.equal(json.context.synthetic,true);
      if (simulated) json.context.serverUtc=new Date(Date.now()-300000).toISOString();
      await route.fulfill({response,json});
    });
    await page.goto(base+'/register/');
    await page.fill('#user','op.mc'); await page.fill('#pass',PW);
    await page.click('#loginForm button[type=submit]');
    await page.locator('#clockSample').filter({hasText:/difference about \d+ seconds/}).waitFor();
    await page.check('[name=station][value=MC-LINE]');
    simulated=true;
    await page.getByRole('button',{name:'Start my shift'}).click();
    await page.getByText(/Check the tablet clock and start the current shift/).first().waitFor();
    assert.equal(shiftStarts,0);
    console.log('PASS clock comparison displayed and five-minute skew stopped before shift start');
  } finally { await browser.close(); }
})().catch(e=>{console.error(e);process.exitCode=1});
