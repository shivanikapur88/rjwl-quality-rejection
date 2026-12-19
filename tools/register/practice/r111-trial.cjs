// R111. Fresh synthetic SupervisedTrial with no assignments for the selected day.
// --ready expects both shifts fully assigned and customer and reference checks passing.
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
    const start=p.waitForResponse(r=>r.url().endsWith('/shift/start'));
    await send();
    const r=await start;
    if(process.argv.includes('--ready')){
     assert.equal(r.status(),200);
     await p.locator('.shiftWork').waitFor();
     await p.getByRole('button',{name:'Production count',exact:true}).first().click();
     const first=async name=>{
       const selector='[name='+name+']';
       const option=p.locator(selector+' option:not([value=""])').first();
       await option.waitFor({state:'attached'});
       const value=await option.getAttribute('value');
       await p.selectOption(selector,value);
       return value;
     };
     if(station==='GDC-CAST')await first('castingCell');
     await p.locator('[name=machineId]').first().check();
     await first('modelId');
     if(station==='GDC-CAST')await p.locator('[name=dieId]').first().check();
     await p.fill('[name=produced]','200');
     const receipt=p.waitForResponse(r=>r.url().endsWith('/submissions')&&r.request().method()==='POST');
     await send();
     const posted=await receipt;
     assert.equal(posted.status(),201);
     const body=posted.request().postDataJSON(),v=body.payload;
     assert.equal(v.produced,200);
     if(station==='GDC-CAST')assert(c.dailyCells.some(a=>a.day===body.productionDate && a.cell===v.castingCell &&
        a.machineId===v.machineId && a.modelId===v.modelId && a.dieId===v.dieId));
     else assert.equal(v.grossMachining,true);
     assert.deepEqual(errors,[]);
     console.log('PASS supervised trial Start and production at '+station);
     await p.close();
     continue;
    }
    assert.equal(r.status(),409);
    assert.equal((await r.json()).code,'trial_not_ready');
    assert.equal(await p.locator('.shiftWork').count(),0);
    assert.deepEqual(errors,[]);
    console.log('PASS incomplete trial blocks Start at '+station);
   }else throw new Error('Use a fresh synthetic attendance fixture.');
   await p.close();
  }
 } finally {await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
