// A peer completes a synthetic entry while this tab displays the earlier queue.
const assert=require('node:assert/strict'), {chromium}=require('playwright');
const H=require('../e2e/r58_workflow.js').helpers;
(async()=>{
 const base=process.argv[2];
 assert.equal(new URL(base).hostname,'127.0.0.1');
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  const state={errors:[]};

  const {page}=await H.makerPage(b,base,state,{submit:()=>
    ({status:503,json:{code:'database_unavailable',title:'Synthetic outage'}})});
  const open=page.getByRole('button',{name:'Hand over / close my shift'});
  await open.waitFor();
  await page.evaluate(([id,date,station])=>Outbox.put({id,owner:Outbox.ownerKey(7),server:location.origin,
   userId:7,visit:'stint-r58',kind:'Rejection',stationCode:station.code,shopId:station.shopId,
   productionDate:date,shiftCode:'S1',payload:{machineId:1,quantity:1,modelId:1,category:'MR',defect:'SYN'},
   savedAt:new Date().toISOString(),rev:'r-107',state:'awaiting',attempts:1}),[H.uuid(7107),H.date,H.mc]);
  await page.reload();
  await page.locator('#outboxCount.note.warn').waitFor();
  const second=await page.context().newPage();
  await second.goto(base+'/register/register.css');
  const before=state.posts.length;
  await second.evaluate(id=>new Promise((resolve,reject)=>{
    const db=indexedDB.open('qr-register');
    db.onsuccess=()=>{
      const tx=db.result.transaction('outbox','readwrite');
      tx.objectStore('outbox').delete(id);
      tx.oncomplete=()=>{db.result.close();resolve();};
      tx.onerror=()=>reject(tx.error);
    };
  }),H.uuid(7107));
  await page.waitForFunction(()=>document.querySelector('#outboxCount')?.className==='note' &&
    !document.querySelector('.chip.saved,.chip.awaiting'),null,{timeout:15000});
  assert.equal(state.posts.length,before);
  assert.deepEqual(state.errors,[]);
  console.log('PASS the stale queue clears after a peer removes a row, without resending');
 } finally {await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
