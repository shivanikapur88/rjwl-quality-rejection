// Only for a fresh synthetic fixture on loopback with the confirmed profile.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const {PW}=require('../e2e/seed.js');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  for (const [login,station] of [['op.mc','MC-LINE'],['op.gdc','GDC-CAST']]) {
   const p=await browser.newPage({timezoneId:'Asia/Kolkata',viewport:{width:800,height:1280}});
   p.setDefaultTimeout(45000);
   const errors=[];
   p.on('pageerror',e=>errors.push(e.message));
   await p.goto(base+'/register/');
   await p.fill('#user',login);
   await p.fill('#pass',PW);
   const wait=p.waitForResponse(r=>r.url().includes('/api/register/context')&&r.ok());
   await p.click('#loginForm button[type=submit]');
   const {context:c,calendar}=await (await wait).json();
   assert(c.makerWorkflow && c.synthetic && c.confirmedRules && c.stageTraceability && c.automaticDetection);
   for(const st of c.stations.filter(s=>['PO','PT','FI'].includes(s.stage)))assert(!st.kinds.includes('Production'));
   const send=()=>p.locator('#app form button[type=submit]').first().click();
   if(!c.openShift){
    await p.check('[name=station][value='+station+']');
    await p.check('[name=shift][value='+calendar.currentShift+']');
    await send();
   }
   await p.locator('.shiftWork').waitFor();
   if(station==='GDC-CAST') {
    // R102. Each draft is on an isolated browser profile, under the same
    // attendance. A reload must restore the exact cell and remarks.
    for(const action of ['Rework','Reject','Production count']){
     const ctx=await browser.newContext({timezoneId:'Asia/Kolkata',viewport:{width:360,height:800}});
     const q=await ctx.newPage();
     q.setDefaultTimeout(45000);
     const click=name=>q.getByRole('button',{name,exact:true}).first().click();
     await q.goto(base+'/register/');
     await q.fill('#user',login);await q.fill('#pass',PW);
     await q.click('#loginForm button[type=submit]');
     await q.waitForSelector('.shiftWork');
     await click(action);
     const code=c.castingCells.at(-1);
     await q.selectOption('[name=castingCell]',code);
     await q.fill('[name=remarks]','SYN-'+action);
     await click('Keep draft');
     await q.getByRole('button',{name:'Resume draft',exact:true}).first().waitFor();
     await q.reload();
     await click('Resume draft');
     assert.equal(await q.inputValue('[name=castingCell]'),code);
     assert.equal(await q.inputValue('[name=remarks]'),'SYN-'+action);
     console.log('PASS reload restored cell and remarks',action);
     await ctx.close();
    }
   }
   await p.getByRole('button',{name:'Rework',exact:true}).first().click();
   await p.locator('[name=machineId]').first().check();
   if(station==='GDC-CAST')await p.selectOption('[name=castingCell]',c.castingCells[0]);
   await p.fill('[name=castingDate]',calendar.productionDate);
   await p.check('[name=castingShift][value='+calendar.currentShift+']');
   await p.locator('[name=reworkOperation]').first().check();
   await p.locator('[name=defect]').first().check();
   const model=p.locator('[name=modelId] option:not([value=""])').first();
   await model.waitFor({state:'attached'});
   await p.selectOption('[name=modelId]',await model.getAttribute('value'));
   await p.locator('[name=dieId]').first().check();
   const response=p.waitForResponse(r=>r.url().endsWith('/submissions')&&r.request().method()==='POST');
   await send();
   const r=await response;
   assert.equal(r.status(),201);
   const {payload}=r.request().postDataJSON();
   assert.equal(payload.operations,1);
   assert.equal(payload.castingDate,calendar.productionDate);
   assert.equal(payload.castingShift,calendar.currentShift);
   assert.ok(payload.dieId && payload.machineId && payload.modelId);
   if(station==='GDC-CAST')assert.equal(payload.castingCell,c.castingCells[0]);
   else assert.equal(payload.bookingPoint,'3A');
   await p.locator('.shiftWork').waitFor();
   await p.getByText(/Pending For Verification/i).first().waitFor();
   assert.deepEqual(errors,[]);
   console.log('PASS',station,'confirmed profile rework POST 201, pending review');
   await p.close();
  }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
