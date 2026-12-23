// Run the actual register on loopback. No live data or persistent browser state.
const { chromium }=require('playwright'), assert=require('node:assert/strict');
const {reviewerPage,date}=require('../e2e/r58_workflow.js').helpers;
(async()=>{
 const base=process.argv[2];
 assert.equal(new URL(base).hostname,'127.0.0.1');
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  const state={errors:[]}, calls=[];
  const {page}=await reviewerPage(browser,base,state,'QualityManager',42,{
   allocations:route=>{
    if(route.request().method()==='GET') return route.fulfill({json:{version:1,rows:state.rows||[],missing:state.missing||['A','B'],uncovered:state.uncovered||[17],gaps:[],history:[
     {version:1,actor:42,reason:'SYN-first',count:1,added:1,removed:2,atUtc:date+'T04:00:00Z'},{version:0,actor:0,count:1,added:1,removed:0,atUtc:date+'T03:00:00Z'}]}});
    const body=route.request().postDataJSON();
    if(body.reason==='SYN-incomplete')return route.fulfill({json:{blocked:true,added:[],removed:[],missing:[],uncovered:[17],rosterGaps:[{station:"SYN-ROSTER",shift:"S1"}],gaps:[{station:'SYN-GDC',shift:'S2'}]}});
    if(body.reason.startsWith('SYN-refuse-'))
      return route.fulfill({status:409,json:{code:'allocation_'+body.reason.slice(11)}});
    if(body.publish && body.reason==='SYN-stop')return route.fulfill({status:409,json:{code:'allocation_recovery'}});
    calls.push(body);
    if(body.publish) return route.abort();
    return route.fulfill({json:{preview:"synthetic",added:[{day:date,cell:'A',machineId:1,modelId:2,dieId:3}],removed:[],missing:['B']}});
   }
  });
  page.setDefaultTimeout(15000);
  await page.setViewportSize({width:360,height:780});
  await page.getByText(/Daily GDC allocations/i).click();
  const click = name=>page.getByRole('button',{name}).click();
  await click(/Load allocation history/i);
  // R125: the day's list is judged before anything is changed
  const shown=page.locator('#allocationState');
  assert.match(await shown.innerText(),/No list is published for this day/);
  state.rows=[{day:date,cell:'A',machineId:1,modelId:2,dieId:3}]; state.missing=['B'];
  await click(/Load allocation history/i);
  await page.waitForFunction(()=>/Cells without published rows.*B[^]*Unassigned machine IDs.*17/i.test(document.querySelector('#allocationState')?.innerText||''));
  state.missing=[]; state.uncovered=[];
  await click(/Load allocation history/i);
  await page.waitForFunction(()=>/Every cell and machine/i.test(document.querySelector('#allocationState')?.innerText||''));
  assert.match(await page.locator('#app ol').first().innerHTML(),/\+1 −2/);
  const file=page.locator('#allocationFile'),reason=page.locator('#allocationReason');
  await reason.fill('SYN-rehearsal');
  await click(/Preview changes/i);
  assert.equal(calls.length,0);
  await file.setInputFiles({name:'SYN.csv',mimeType:'text/csv',buffer:Buffer.from('Production day,Cell,Machine ID,Model ID,Cavity ID\r\n'+date+',A,1,2,3\r\n')});
  await click(/Preview changes/i);
  const publish=page.getByRole('button',{name:/Confirm and publish/i});
  await publish.waitFor();
  assert.equal(calls[0].rows[0].dieId,3);
  assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),true);
  await reason.fill('SYN-incomplete');
  await click(/Preview changes/i);
  await page.getByText(/Check all GDC machines/i).waitFor();
  assert(!await publish.isVisible());
  await page.getByText(/Unassigned machine IDs.*17/i).waitFor();
  await page.getByText(/SYN-GDC \/ S2/).waitFor();
  await page.getByText(/No machines rostered.*SYN-ROSTER.*S1/).waitFor();
  await reason.fill('SYN-correction');
  assert.equal(await publish.isVisible(),false);
  await page.locator('#allocationSource').selectOption('0');
  await click(/Preview changes/i);
  await publish.click();
  await page.getByText(/Publication unconfirmed/i).waitFor();
  assert.equal(calls.length,3);
  assert.deepEqual(calls[2],{...calls[1],publish:true,preview:"synthetic"});
  assert.equal(calls[2].restore,0);
  assert.deepEqual(calls[2].rows,[]);
  await click(/Load allocation history/i);
  await page.locator('#allocationSource').selectOption('0');
  const refusals={day:'Check the production day',rows:'Check the assignment rows',reference:'Check cell coverage',
    duplicate:'Remove duplicate assignments',unchanged:'No assignments changed',preview:'Preview expired',
    stale:'The allocation changed',coverage:'Check roster coverage',restore:'Choose a non-empty earlier list',reason:'Enter a reason of up to'};
  for(const [code,hint] of Object.entries(refusals)){
    await reason.fill('SYN-refuse-'+code);
    await click(/Preview changes/i);
    await page.getByText(hint).first().waitFor();
    assert(!await publish.isVisible());
  }
  await reason.fill('SYN-stop');
  await click(/Preview changes/i);
  await publish.click();
  await page.getByText(/Publication stopped/).waitFor();
  assert(!await publish.isVisible());
  assert.deepEqual(state.errors,[]);
  console.log('PASS R115 360px allocation upload, invalidate, restore and lost reply');
 } finally { await browser.close(); }
})().catch(e=>{console.error(e);process.exitCode=1;});
