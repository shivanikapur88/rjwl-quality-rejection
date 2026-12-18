// Loopback static register with synthetic, returned pre-trace rows.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const H=require('../e2e/r58_workflow.js').helpers;
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  for(const stage of ['PO','PT','FI']){
   const station={...H.pt,stage,code:stage+'-SYN'};
   const old={...H.ptReject,detectionStage:stage,category:stage==='PO'?'Casting':'CRAM'};
   if(stage==='PO'){delete old.castingDate;delete old.castingShift;}
   const r=H.returnedView(10601,station,H.date,'S1',old,'WrongQuantity');
   const st={errors:[]};
   const {page,context}=await H.makerPage(browser,process.argv[2],st,{
     stations:[H.mc,station],returned:[r],ctxExtra:{stageTraceability:true,confirmedRules:true,automaticDetection:true}});
   try{
    page.setDefaultTimeout(15000);
    await page.getByRole('button',{name:'Correct',exact:true}).first().click();
    const form=page.locator('#app form');
    await form.getByText(/earlier rejection has no machine/).waitFor();
    assert.equal(await form.locator('[name=machineId]').count(),0);
    await form.locator('[name=remarks]').fill('SYN remarks');
    if(await form.locator('[name=note]').count())await form.locator('[name=note]').fill('SYN note');
    const post=page.waitForRequest(r=>r.method()==='POST'&&r.url().endsWith('/versions'));
    await form.locator('button[type=submit]').click();
    assert.deepEqual((await post).postDataJSON().payload,{...old,remarks:'SYN remarks'});
    assert.deepEqual(st.errors,[]);
    console.log('PASS',stage,'unchanged legacy identity');
   } finally {await context.close();}
  }
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
