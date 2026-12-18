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
   assert(c.synthetic && c.confirmedRules && c.stageTraceability && c.automaticDetection);
   for(const st of c.stations.filter(s=>['PO','PT','FI'].includes(s.stage)))assert(!st.kinds.includes('Production'));
   const send=()=>p.locator('#app form button[type=submit]').first().click();
   if(!c.openShift){
    await p.check('[name=station][value='+station+']');
    await p.check('[name=shift][value='+calendar.currentShift+']');
    await send();
   }
   await p.locator('.shiftWork').waitFor();
   await p.getByRole('button',{name:'Production count',exact:true}).first().click();
   await p.locator('[name=machineId]').first().check();
   const model=p.locator('[name=modelId] option:not([value=""])').first();
   await model.waitFor({state:'attached'});
   await p.selectOption('[name=modelId]',await model.getAttribute('value'));
   await p.fill('[name=produced]','200');
   if(station==='GDC-CAST'){
    await p.selectOption('[name=castingCell]',c.castingCells[0]);
    await p.locator('[name=dieId]').first().check();
   }
   const response=p.waitForResponse(r=>r.url().endsWith('/submissions')&&r.request().method()==='POST');
   await send();
   const r=await response;
   assert.equal(r.status(),201);
   const {payload}=r.request().postDataJSON();
   assert.equal(payload.produced,200);
   if(station==='GDC-CAST')assert.equal(payload.castingCell,c.castingCells[0]);
   else assert.equal(payload.grossMachining,true);
   await p.locator('.shiftWork').waitFor();
   await p.getByText(/Pending For Verification/i).first().waitFor();
   assert.deepEqual(errors,[]);
   console.log('PASS',station,'confirmed profile production POST 201, pending review');
   await p.close();
  }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
