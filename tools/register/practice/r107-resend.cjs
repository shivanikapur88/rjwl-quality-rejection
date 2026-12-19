// Synthetic handover. A background send completes without a second manual tap.
const assert=require('node:assert/strict'), {chromium}=require('playwright');
const H=require('../e2e/r58_workflow.js').helpers;
(async()=>{
 const base=process.argv[2];
 assert.equal(new URL(base).hostname,'127.0.0.1');
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  const state={errors:[]};
  let ready=false;
  const {page}=await H.makerPage(b,base,state,{submit:()=>ready ? null :
    {status:503,json:{code:'database_unavailable',title:'Synthetic outage'}}});
  const open=page.getByRole('button',{name:'Hand over / close my shift'});
  await open.waitFor();
  await page.evaluate(([id,date,station])=>Outbox.put({id,owner:Outbox.ownerKey(7),server:location.origin,
   userId:7,visit:'stint-r58',kind:'Rejection',stationCode:station.code,shopId:station.shopId,
   productionDate:date,shiftCode:'S1',payload:{machineId:1,quantity:1,modelId:1,category:'MR',defect:'SYN'},
   savedAt:new Date().toISOString(),rev:'r-107',state:'awaiting',attempts:1}),[H.uuid(7107),H.date,H.mc]);
  await open.click();
  const close=page.getByRole('button',{name:'Close my shift',exact:true});
  await page.getByText(/still on this tablet/).first().waitFor();
  assert.ok(await close.isDisabled());
  ready=true;
  await page.evaluate(()=>window.dispatchEvent(new Event('online')));
  await page.waitForFunction(async()=>!(await Outbox.forOwner(Outbox.ownerKey(7))).length);
  await page.waitForFunction(()=>!document.body.innerText.includes('still on this tablet'),null,{timeout:10000});
  assert.ok(await close.isEnabled());
  assert.equal(new Set(state.posts.map(p=>p.body.submissionId)).size,1);
  assert.deepEqual(state.errors,[]);
  console.log('PASS background delivery unblocks handover with the same submission ID');
 } finally {await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
