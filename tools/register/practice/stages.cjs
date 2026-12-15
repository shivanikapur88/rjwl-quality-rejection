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
   const shot = name => p.screenshot({path:process.argv[2]+'/screens/'+name+'.jpg',fullPage:true,quality:90});
   const check=(name,val)=>p.locator('[name='+name+']'+(val?'[value="'+val+'"]':'')).first().check();
   const button=name=>p.getByRole('button',{name,exact:true}).first().click();
   const send=()=>p.locator('#app form button[type=submit]').first().click();
   const model=()=>p.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});
   await check('station',code);await check('shift','S1');await send();
   await button('Production count');await check('machineId');await model();await p.fill('[name=produced]','50');
   if(stage==='GDC')await check('dieId');else assert.equal(await p.locator('[name=dieId]').count(),0);
   if(stage==='GDC')await shot('25-casting-production');
   await send();await button('Reject');
   if(stage==='GDC'||stage==='MC')await check('category',stage==='MC'?'MR':'Casting');
   await check('machineId');await check('defect');await model();await check('dieId');
   assert.equal(await p.locator('[name=cavityUnreadable]').count(),0);
   await p.fill('[name=castingDate]','2026-12-10')
   await send();await p.locator('form .error:visible').waitFor();
   assert.equal(await p.locator('#ledger tr').count(),2);
   await check('castingShift','S2');
   if(!await p.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');
   if(stage==='FI'||stage==='PO')await shot(stage==='FI'?'26-final':'27-post');
   await send();
   await p.waitForFunction(()=>document.querySelectorAll('#ledger tr').length===3);
   const rows=await p.locator('#rates tr').allTextContents();
   assert.equal(rows.length,5);
   assert.equal(rows.filter(s=>s.endsWith('2.00%')).length,stage==='GDC'?4:3);
   assert.match(await p.locator('#ledger').textContent(),/S22026-12-14 08:45/);
   await p.locator('#sheet > summary').click();
   await p.evaluate(()=>{document.getElementById("toast").hidden=true;});
   assert(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
   if(stage==='GDC')await p.locator('#stageView').screenshot({path:process.argv[2]+'/screens/28-rates.jpg',quality:90});
   console.log('PASS',stage,'production, trace, blocked incomplete rejection and rates');
   await p.close();
  }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
