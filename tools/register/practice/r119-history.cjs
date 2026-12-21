// Synthetic context replies. A historical lookup must stay local to its own form.
const {chromium}=require('playwright'),assert=require('node:assert/strict');
const {makerPage,returnedView,mc,gdc,date,earlier,catalogue}=require('../e2e/r58_workflow.js').helpers;
(async()=>{
 const base=process.argv[2];
 assert.equal(new URL(base).hostname,'127.0.0.1');
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  const station={...mc,stage:'GDC',name:'Casting'};
  const payload={machineId:1,modelId:1,dieId:11,castingCell:'A',detectionStage:'GDC',sourceStage:'GDC',category:'Casting',quantity:1,defect:'Synthetic Casting Defect'};
  for(const mode of ['normal','stale','offline']){
   const state={errors:[]};
   const {context,page}=await makerPage(browser,base,state,{cat:{[mc.code]:catalogue[gdc.code]},
    returned:[returnedView(119,station,earlier,'S1',payload,'SYN')],
    ctxExtra:{makerWorkflow:true,machinesAtStart:false,stations:[station],dailyRequired:true,castingCells:['A'],
     allocationDays:[date],dailyCells:[{day:date,cell:'A',machineId:1,modelId:1,dieId:11}]}});
   page.setDefaultTimeout(15000);
   const correct=page.getByRole('button',{name:'Correct',exact:true}).first();
   await correct.waitFor();
   let release,arrive,done;
   const hold=new Promise(resolve=>release=resolve);
   const started=new Promise(resolve=>arrive=resolve);
   const finished=new Promise(resolve=>done=resolve);
   await page.route('**/api/register/context?date=*',async route=>{
    arrive(new URL(route.request().url()).searchParams.get('date'));
    await hold;
    if(mode==='offline')await route.abort();
    else await route.fulfill({json:{context:{userId:7,allocationDays:[earlier],dailyRequired:true,
     dailyCells:[{day:earlier,cell:'A',machineId:1,modelId:1,dieId:11}]}}});
    done();
   });
   await correct.click();
   const got=await Promise.race([started,page.waitForTimeout(10000).then(()=>null)]);
   assert.equal(got,earlier);
   if(mode==='stale')await page.getByRole('button',{name:/Change station/i}).click();
   release(); await finished;
   if(mode==='normal'){
    await page.getByRole('button',{name:'Cancel',exact:true}).last().click();
    await page.locator('.shiftWork').waitFor();
    assert.equal(await page.locator('#allocationMissing').count(),0);
   }else if(mode==='offline'){
    await page.getByText(/Could not check the allocation/).first().waitFor();
    await correct.waitFor();
   }else{
    await page.waitForTimeout(400);
    await page.getByRole('button',{name:/Start my shift/i}).waitFor();
   }
   assert.deepEqual(state.errors,[]);
   await context.close();
   console.log('PASS historical lookup',mode);
  }
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
