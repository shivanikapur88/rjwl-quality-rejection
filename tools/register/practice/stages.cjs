// Synthetic local file with no external API. Exercise all production grains.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
  for(const [code,stage] of [['PT-INSP','PT'],['FI-INSP','FI'],['PO-INSP','PO'],['GDC-CAST','GDC'],['MC-LINE','MC']]){
   const p=await browser.newPage({viewport:{width:800,height:1280}});
   p.setDefaultTimeout(6000);
   const url='http://127.0.0.1:5198/';
   await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:process.argv[2]+'/01-TRY-IN-BROWSER.html',contentType:'text/html'}):r.abort());
   p.on('pageerror',e=>console.log('ERROR',e.message));
   await p.goto(url);
   await p.context().setOffline(true);
   const shot = name => require('./picture.cjs')(p,process.argv[2]+'/screens/'+name+'.jpg');
   const check=(name,val)=>p.locator('[name='+name+']'+(val?'[value="'+val+'"]':'')).first().check();
   const button=name=>p.getByRole('button',{name,exact:true}).first().click();
   const send=()=>p.locator('#app form button[type=submit]').first().click();
   const model=()=>p.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});
   await check('station',code);await check('shift','S1');await send();
   const direct=['GDC','MC'].includes(stage);
   await p.getByRole('button',{name:'Reject',exact:true}).first().waitFor();
   if(!direct)assert.equal(await p.getByRole('button',{name:'Production count',exact:true}).count(),0);
   else {
   await button('Production count');
   if(stage==='GDC')await p.selectOption('[name=castingCell]','SYN-CELL-1');
   await check('machineId');await model();await p.fill('[name=produced]','50');
   if(stage==='GDC')await check('dieId');else assert.equal(await p.locator('[name=dieId]').count(),0);
   if(stage==='GDC')await shot('25-casting-production');
   await send();} await button('Reject'); await require('./previous-form.cjs')(p);
   if(stage==='GDC')await p.selectOption('[name=castingCell]','SYN-CELL-1');
   if(stage==='GDC'||stage==='MC')await check('category',stage==='MC'?'MR':'Casting');
   if(direct)await check('machineId');else assert.equal(await p.locator('[name=machineId]').count(),0);await check('defect');await model();await check('dieId');
   assert.equal(await p.locator('[name=cavityUnreadable]').count(),0);
   await p.fill('[name=castingDate]','2026-12-10')
   await send();await p.locator('form .error:visible').waitFor();
   assert.equal(await p.locator('#ledger tr').count(),direct?2:1);
   await check('castingShift','S2');
   if(!await p.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');
   if(stage==='FI'||stage==='PO')await shot(stage==='FI'?'26-final':'27-post');
   await send();
   await p.waitForFunction(n=>document.querySelectorAll('#ledger tr').length===n,direct?3:2);
   const rows=await p.locator('#rates tr').evaluateAll(rs=>rs.map(r=>Array.from(r.cells,c=>c.textContent)));
   assert.equal(rows.length,direct?5:4); if(!direct)assert.deepEqual(rows.slice(1).map(r=>r[1]).sort(),['Cavity','Customer','Model']);
   assert.equal(rows.filter(r=>r[5]==='2.00%').length,stage==='GDC'?4:direct?3:0);
   assert.match(await p.locator('#ledger').textContent(),/S22026-12-14 08:45/);
   await p.locator('#sheet > summary').click();
   await p.evaluate(()=>{document.getElementById("toast").hidden=true;});
   assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
   if(stage==='GDC')await p.locator('#stageView').screenshot({path:process.argv[2]+'/screens/28-rates.jpg',quality:90});
   if(stage==='GDC'){
    assert(rows.slice(1).every(r=>r[6]==='Recorded'));
    await p.evaluate(async()=>{
     const saved=await (await fetch('/api/register/submissions?from=2026-12-14&shift=S1')).json();
     const entry=saved.find(x=>x.submission.kind==='Rejection').submission;
     const change=payload=>fetch('/api/register/submissions/'+entry.submissionId+'/versions',{
      method:'POST',body:JSON.stringify({expectedVersion:entry.currentVersion,payload})});
     for(const patch of [{castingDate:entry.productionDate,castingShift:'S2'},{dieId:99999999},{machineId:99999999},{detectedLocal:'2026-12-14T09:05'}]){
      const result=await change({...entry.versions[0].payload,...patch});
      if(result.status!==400)throw Error('Invalid correction accepted: '+Object.keys(patch)[0]);
     }
     const payload={...entry.versions[0].payload,detectionShift:'S2',detectedLocal:'2026-12-14T20:45',deviceCapturedAt:'2026-12-14T15:15:00.000Z'};
     // R128: the page asks, as the API does, that the maker has started the shift he books in
     const start=shiftCode=>fetch('/api/register/shift/start',{method:'POST',body:JSON.stringify({stationCode:entry.stationCode,productionDate:entry.productionDate,shiftCode})});
     await start('S2');
     const reply=await fetch('/api/register/submissions',{method:'POST',body:JSON.stringify({
      productionDate:entry.productionDate,stationCode:entry.stationCode,shiftCode:'S2',kind:'Rejection',submissionId:crypto.randomUUID(),payload})});
     await start('S1');
     if(!reply.ok)throw Error('S2 fixture refused');
    });
    await p.selectOption('#shiftView','S1+S2');
    const combined=await p.locator('#rates td:nth-child(7)').allTextContents();
    assert.deepEqual(combined,Array(4).fill('Missing production'));
   }
   if(direct){
     // Match the tablet shape: an idle count clears model and cavity.
     await p.evaluate(async stage=>{
       const records=await (await fetch('/api/register/submissions?from=2026-12-14&shift=S1')).json();
       const prod=records.find(x=>x.submission.kind==='Production').submission;
       const reply=await fetch('/api/register/submissions/'+prod.submissionId+'/versions',{method:'POST',
          body:JSON.stringify({expectedVersion:1,payload:{...prod.versions[0].payload,produced:0,modelId:null,dieId:null}})});
       if(!reply.ok)throw Error('Idle count refused '+stage);
     },stage);
     await p.selectOption('#shiftView','S1');
     const idleRows=await p.locator('#rates tr').evaluateAll(rs=>rs.slice(1).map(r=>Array.from(r.cells,c=>c.textContent)));
     assert.equal(idleRows.length,4);
     assert(idleRows.filter(r=>stage==='GDC'||r[1]!=='Cavity').every(r=>r[6]==='Rejects at zero'));
     if(stage==='MC')assert.match(await p.locator('#practiceCoverage').textContent(),/Rejects at zero/);
   }
   console.log('PASS',stage,'production, trace, blocked incomplete rejection and rates');
   await p.close();
  }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
