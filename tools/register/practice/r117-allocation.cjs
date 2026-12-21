const {chromium}=require('playwright'), assert=require('node:assert/strict');
const {makerPage,mc,gdc,date,catalogue}=require('../e2e/r58_workflow.js').helpers;
(async()=>{
 const base=process.argv[2];
 assert.equal(new URL(base).hostname,'127.0.0.1');
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
  for(const current of [false,true]){
   const st={errors:[]};
   const {context,page}=await makerPage(browser,base,st,{cat:{[mc.code]:catalogue[gdc.code]},
    ctxExtra:{confirmedRules:true,makerWorkflow:true,machinesAtStart:false,dailyRequired:true,castingCells:['A'],
     stations:[{...mc,stage:'GDC',name:'Casting'}],
     dailyCells:[{day:current?date:'2001-01-01',cell:'A',machineId:1,modelId:1,dieId:11}]}});
   await page.locator('.shiftWork').waitFor();
   assert.equal(await page.locator('#allocationMissing').count(),current?0:1);
   await page.getByRole('button',{name:'Reject',exact:true}).first().click();
   await page.locator('[name=castingCell]').waitFor({state:'attached'});
   assert.equal(await page.locator('#formAllocationMissing').count(),current?0:1);
   if(!current) assert.match(await page.locator('#formAllocationMissing').innerText(),/Section Incharge/);
   assert.deepEqual(st.errors,[]);
   await context.close();
  }
  console.log('PASS stale and current allocations on board and form');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
