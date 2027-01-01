// Offline matrix regression. Use invented records. Read choice labels only from the supplied local fixture.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const path=require('node:path');
const checkGrid=require('./defects.cjs');
(async()=>{
 const dir=path.resolve(process.argv[2]);
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
  const stages=['GDC-CAST','PO-INSP','MC-LINE','PT-INSP','FI-INSP'];
  const sizes=[[7,2],[7,2,2],[3,1,2,3],[7,3,2,3],[7,4,1]];
  let total=0;
  for(const [i,station] of stages.entries()){
   const p=await browser.newPage({viewport:{width:800,height:1280},timezoneId:'Asia/Kolkata'});
   const url='http://127.0.0.1:5198/',errors=[];
   p.on('pageerror',e=>errors.push(e.message));
   p.setDefaultTimeout(20000);
   await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.join(dir,'01-TRY-IN-BROWSER.html'),contentType:'text/html'}):r.abort());
   await p.goto(url);await p.context().setOffline(true);
   const pick=(key,v)=>p.locator('[name='+key+']'+(v?'[value="'+v+'"]':'')).first().check();
   const send=()=>p.locator('#app form button[type=submit]').first().click();
   const btn=name=>p.getByRole('button',{name,exact:true}).first().click();
   await pick('station',station);await pick('shift','S1');await send();
   await btn('Rework'); await require('./previous-form.cjs')(p);
   assert.equal(await p.locator('[name=castingCell]').count(),i===0?1:0);
   assert.equal(await p.locator('[name=machineId]').count()>0,i===0||i===2);
   assert.equal(await p.locator('[name=reworkOperation]').count(),sizes[i].length);
   assert.equal(await p.locator('[name=operations]').count(),0);
   if(!i)await p.selectOption('[name=castingCell]','SYN-CELL-1');
   if(!i||i===2)await pick('machineId');
   await p.fill('[name=castingDate]','2026-12-10');await pick('castingShift','S2');
   for(const [j,n] of sizes[i].entries()){
    await p.locator('[name=reworkOperation]').nth(j).check();
    assert.equal(await p.locator('[name=defect]').count(),n);
    assert.equal(await p.locator('[name=defect]:checked').count(),0);
    for(let k=0;k<n;k++){
     await p.locator('[name=defect]').nth(k).check();
     assert.ok(await p.locator('[name=defect]').nth(k).isChecked());
     total++;
    }
    await checkGrid(p,station);
   }
   await send();await p.locator('form .error:visible').waitFor();
   assert.equal(await p.locator('#ledger tr').count(),1);
   await p.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});
   await pick('dieId');
   await p.evaluate(()=>{document.querySelector('#toast').hidden=true;scrollTo(0,0)});
   await require('./picture.cjs')(p,path.join(dir,'screens',String(29+i)+'-rework-'+i+'.jpg'));
   await p.setViewportSize({width:360,height:800});await checkGrid(p,station);
   assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
   await send();await p.waitForFunction(()=>document.querySelectorAll('#ledger tr').length===2);
   const text=await p.locator('#ledger').textContent();
   for(const value of ['Rework','2026-12-10','S2','SYN-MODEL-P83',...(!i?['SYN-CELL-1']:[])])assert.ok(text.includes(value),value);
   if (!i) {
    assert.equal(await p.getByRole('button',{name:'Repeat last entry'}).count(),0);
    await btn('Rework'); await require('./previous-form.cjs')(p);await p.selectOption('[name=castingCell]','SYN-CELL-1');
    assert.equal(await p.inputValue('[name=castingCell]'),'SYN-CELL-1');
    assert.equal(await p.locator('#ledger tr').count(),2);
   }
   assert.deepEqual(errors,[]);
   console.log('PASS',station,'choices, missing trace refused, one saved with casting details, tablet and phone');
   await p.close();
  }
  assert.equal(total,56);console.log('PASS all 56 selections');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
