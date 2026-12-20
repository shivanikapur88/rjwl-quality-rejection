// Synthetic loopback API for sign-in and catalogue. Mock only the issue desk.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const {PW}=require('../e2e/seed.js');
const {randomUUID}=require('node:crypto');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
(async()=>{
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try {
    const page=await browser.newPage({viewport:{width:800,height:1280},timezoneId:'Asia/Kolkata'});
    const id=randomUUID(), bookingId=randomUUID(), effectiveId=randomUUID(), effectiveVersion=2;
    const stamp='2031-06-03T05:10:00Z';
    const candidate={bookingId,effectiveId,effectiveVersion,created:stamp,machine:'SYN-M1',defect:'CHATTERING'};
    const entries=[];
    let modelId;
    page.on('response',async r=>{if(r.url().endsWith('/api/register/models') && r.ok()) modelId=(await r.json()).find(m=>m.modelName.startsWith('SYN-MODEL-'))?.id;});
    await page.route('**/api/register/issues**',async route=>{
      const url=route.request().url();
      if(url.endsWith('/candidates'))return route.fulfill({json:[candidate]});
      if(url.endsWith('/finish')){
        entries.push(route.request().postDataJSON());
        return route.fulfill({json:{id}});
      }
      return route.fulfill({json:[{id,modelId,issue:8,created:stamp,resolved:stamp,station:'MC-LINE',date:'2031-06-03',shift:'S1',
        machine:'SYN-M1',ref:'SYN-HOLD-24',cavity:'1',finishedAt:entries.length?stamp:null,bookingId:entries.length?bookingId:null}]});
    });
    await page.goto(base+'/register/');
    await page.fill('#user','qm.a'); await page.fill('#pass',PW);
    await page.click('#loginForm button[type=submit]');
    await page.getByText(/Synthetic data/i).first().waitFor();
    await page.getByRole('button',{name:'Quality alerts',exact:true}).click();
    await page.getByRole('button',{name:'Close HOLD'}).click();
    await page.fill('#bookingSearch',bookingId.slice(0,8));
    assert.ok(modelId);
    await page.fill('#bookingSearch','SYN-IMPOSSIBLE');
    await page.getByText('No booking matches this search.').waitFor();
    assert.equal(await page.locator('#bookingLink option').count(),1);
    await page.fill('#bookingSearch','');
    await page.locator('#dlgBody').getByRole('button',{name:'Refresh',exact:true}).click();
    await page.locator('#bookingLink option').nth(1).waitFor({state:'attached'});
    assert.match(await page.locator('#bookingLink option').nth(1).textContent(), /SYN-MODEL/);
    await page.fill('#bookingSearch',bookingId.slice(0,8));
    assert.equal(await page.inputValue('#bookingLink'),'');
    await page.selectOption('#bookingLink',bookingId);
    await page.click('#dlgOk');
    await page.getByText('Check the wheel and tick the HOLD tag confirmation.',{exact:true}).waitFor();
    assert.equal(entries.length,0);
    await page.check('[name=verifiedWheel]');
    if(process.argv[3]){
      await page.click('#dlgCancel');
      await page.getByRole('button',{name:'Close HOLD'}).click();
      await page.fill('#bookingSearch',bookingId.slice(0,8));
      await page.selectOption('#bookingLink',bookingId);
      await page.check('[name=verifiedWheel]');
      await page.screenshot({path:process.argv[3],quality:90});
    }
    await page.click('#dlgOk');
    await page.locator('.issueRow').getByText(/Booked as/).waitFor();
    assert.deepEqual(entries,[{bookingId,effectiveId,effectiveVersion,released:false}]);
    console.log('PASS short reference search, explicit selection, tag confirmation and full revision submitted once');
  } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
