// No screenshots or private identifiers in the logs. The route is fulfilled locally, with networking disabled.
const {chromium}=require('playwright'), assert=require('node:assert/strict');
const grid=require('./defects.cjs');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 const stations=['GDC-CAST','PO-INSP','MC-LINE','PT-INSP','FI-INSP'];
 const sizes=[[7,2],[7,2,2],[3,1,2,3],[7,3,2,3],[7,4,1]];
 let total=0,forms=0;
 try {
  for(const hi of [false,true])for(const [i,station] of stations.entries())for(const rework of [false,true]){
   const p=await browser.newPage({viewport:{width:360,height:800},timezoneId:'Asia/Kolkata'});
   let errors=0;
   p.setDefaultTimeout(25000);
   p.on('pageerror',()=>errors++);
   p.on('dialog',d=>d.accept());
   const url='http://127.0.0.1:5198/';
   await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:process.argv[2],contentType:'text/html'}):r.abort());
   await p.context().setOffline(true);
   await p.goto(url);
   if(hi){await p.click('#lang');await p.waitForLoadState('load');}
   const pick=(key,v)=>p.locator('[name='+key+']'+(v?'[value="'+v+'"]':'')).first().check();
   const send=()=>p.locator('#app form button[type=submit]').first().click();
   await pick('station',station);await pick('shift','S1');await send();
   const name=rework?(hi?'रीवर्क':'Rework'):(hi?'रिजेक्ट':'Reject');
   await p.getByRole('button',{name,exact:true}).first().click(); await require('./previous-form.cjs')(p);
   if(!i)await p.selectOption('[name=castingCell]',{index:1});
   if(!i||i===2)await pick('machineId');else assert.equal(await p.locator('[name=machineId]').count(),0);
   if(!rework&&(!i||i===2))await pick('category',i?'MR':'Casting');
   await p.fill('[name=castingDate]','2026-12-10');await pick('castingShift','S2');
   if(rework){
    const options=p.locator('[name=reworkOperation]');
    assert.equal(await options.count(),sizes[i].length);
    for(const [j,n] of sizes[i].entries()){
     await options.nth(j).check();
     assert.equal(await p.locator('[name=defect]').count(),n);
     for(let k=0;k<n;k++){
      const def=p.locator('[name=defect]').nth(k);
      await def.check();assert(await def.isChecked());total++;
     }
     await grid(p,station);
    }
   }else{
    await pick('defect');assert(await p.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value));
    await grid(p,station);
   }
   await p.selectOption('[name=modelId]',{index:1});await pick('dieId');
   for(const width of [360,800]){
    await p.setViewportSize({width,height:1000});
    await grid(p,station);
    assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
   }
   await send();
   await p.waitForFunction(()=>document.querySelectorAll('#ledger tr').length===2);
   assert.equal(errors,0);
   console.log('PASS',++forms,hi?'hi':'en',i,rework?'rework':'reject');
   await p.close();
  }
  assert.equal(total,112);
  console.log('PASS 20 forms, 112 cause selections');
 } finally {await browser.close();}
})().catch(e=>{console.error(e.name,e.stack.split('\n').filter(s=>s.includes('r116_screens.cjs')).pop());process.exitCode=1;});
