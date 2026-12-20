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
  const enqueue=seq=>page.evaluate(([id,date,station])=>Outbox.put({id,owner:Outbox.ownerKey(7),
    server:location.origin,userId:7,visit:'stint-r58',kind:'Rejection',stationCode:station.code,
    shopId:station.shopId,productionDate:date,shiftCode:'S1',payload:{machineId:1,quantity:1,
    modelId:1,category:'MR',defect:'SYN'},savedAt:new Date().toISOString(),rev:'r-110',
    state:'awaiting',attempts:1}),[H.uuid(seq),H.date,H.mc]);
  await enqueue(7107);
  await page.reload();
  await page.locator('#outboxCount.note.warn').waitFor();
  const second=await page.context().newPage();
  await second.goto(base+'/register/register.css');
  async function peer(seq,change) {
    await second.evaluate(([id,change])=>new Promise((resolve,reject)=>{
      const db=indexedDB.open('qr-register');
      db.onerror=()=>reject(db.error);
      db.onsuccess=()=>{
        const tx=db.result.transaction('outbox','readwrite');
        const store=tx.objectStore('outbox');
        if(change){
          const read=store.get(id);
          read.onsuccess=()=>store.put({...read.result,...change});
        }else store.delete(id);
        tx.oncomplete=()=>{db.result.close();resolve();};
        tx.onabort=()=>reject(tx.error);
      };
    }),[H.uuid(seq),change]);
  }
  const before=state.posts.length;
  await peer(7107);
  await page.waitForFunction(()=>document.querySelector('#outboxCount')?.className==='note' &&
    !document.querySelector('.chip.saved,.chip.awaiting'),null,{timeout:15000});
  assert.equal(state.posts.length,before);
  assert.deepEqual(state.errors,[]);
  console.log('PASS the stale queue clears after a peer removes a row, without resending');

  // A peer can receive a refusal without removing or renumbering the entry.
  await enqueue(7108);
  await page.reload();
  await page.locator('#outboxCount.note.warn').waitFor();
  await peer(7108,{state:'refused',lastError:'SYN'});
  await page.locator('#outboxCount.note.bad').filter({hasText:/not accepted/}).waitFor({timeout:15000});
  await peer(7108);
  await page.waitForFunction(()=>document.querySelector('#outboxCount')?.className==='note',null,{timeout:15000});
  console.log('PASS peer refusal and later removal of the refused record');

  await enqueue(7109);
  await enqueue(7110);
  await open.click();
  const warning=page.locator('#handoverWaiting');
  await warning.filter({hasText:/^2 entries/}).waitFor();
  await peer(7109);
  await warning.filter({hasText:/^1 entry/}).waitFor({timeout:15000});
  assert(await page.getByRole('button',{name:'Close my shift',exact:true}).isDisabled());
  assert.deepEqual(state.errors,[]);
  console.log('PASS partial delivery keeps Close blocked and updates its count');
 } finally {await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
