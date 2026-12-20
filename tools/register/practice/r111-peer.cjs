// Simulate a new queue row in a second tab after opening an empty handover.
const assert=require('node:assert/strict'), {chromium}=require('playwright');
const H=require('../e2e/r58_workflow.js').helpers;
(async()=>{
 const base=process.argv[2];
 assert.equal(new URL(base).hostname,'127.0.0.1');
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  const state={errors:[]};

  const {page}=await H.makerPage(b,base,state,{init:()=>{
    // R114: hold the real retry callback while isolating redraws. Exercise it explicitly below.
    const interval=window.setInterval;
    window.setInterval=(fn,ms,...args)=>{
      if(ms!==30000)return interval(fn,ms,...args);
      window.retryQueue=()=>fn(...args);
      return 0;
    };
  },submit:()=>
    ({status:503,json:{code:'database_unavailable',title:'Synthetic outage'}})});
  const open=page.getByRole('button',{name:'Hand over / close my shift'});
  await open.waitFor();
  const enqueue=seq=>second.evaluate(([id,date,station,owner])=>new Promise((resolve,reject)=>{const db=indexedDB.open('qr-register');db.onsuccess=()=>{const tx=db.result.transaction('outbox','readwrite');tx.objectStore('outbox').put({id,owner,
    server:location.origin,userId:7,visit:'stint-r58',kind:'Rejection',stationCode:station.code,
    shopId:station.shopId,productionDate:date,shiftCode:'S1',payload:{machineId:1,quantity:1,
    modelId:1,category:'MR',defect:'SYN'},savedAt:new Date().toISOString(),rev:'r-110',
    state:'awaiting',attempts:1});tx.oncomplete=()=>{db.result.close();resolve()};tx.onabort=()=>reject(tx.error)};}),[H.uuid(seq),H.date,H.mc,owner]);
  const second=await page.context().newPage();
  await second.goto(base+'/register/register.css');
  const owner=await page.evaluate(()=>Outbox.ownerKey(7));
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
  const status=page.locator('#outboxCount');
  const expectStatus=text=>status.filter({hasText:text}).waitFor({timeout:25000});
  await expectStatus('Every entry has reached');
  await enqueue(7106);
  await expectStatus('not yet confirmed');
  await peer(7106,{state:'refused'});
  await expectStatus('not accepted');
  await peer(7106);
  await expectStatus('Every entry has reached');
  assert.equal(state.posts.length,0);
  console.log('PASS empty shift observes peer arrival, refusal and removal');
  await open.click();
  const close=page.getByRole('button',{name:'Close my shift',exact:true});
  await close.waitFor();
  assert(await close.isEnabled());
  const warning=page.locator('#handoverWaiting');
  const before=state.posts.length;
  let closes=0;
  page.on('request',r=>{if(r.url().endsWith('/shifts/close'))closes++});
  const expectCount=async n=>{
    if(n)await warning.filter({hasText:new RegExp('^'+n+' entr')}).waitFor({timeout:20000});
    else await warning.waitFor({state:'detached',timeout:20000});
    assert.equal(await close.isDisabled(),n!==0);
  };
  await enqueue(7107); await expectCount(1);
  await peer(7107,{held:'inherited'});
  await page.locator('#handoverHeld').waitFor({timeout:20000});
  assert(await close.isDisabled());
  assert.equal(await page.getByRole('button',{name:'Send now',exact:true}).count(),0);
  await peer(7107,{held:null});
  await expectCount(1);
  await enqueue(7108); await expectCount(2);
  const refused=page.locator('#handoverRefused');
  const send=page.getByRole('button',{name:'Send now',exact:true});
  await peer(7107,{state:'refused',lastError:'SYN'});
  await refused.filter({hasText:'1 entry was not accepted'}).waitFor({timeout:20000});
  await expectCount(1);
  assert(await send.isVisible());
  await peer(7108,{state:'refused',lastError:'SYN'});
  await refused.filter({hasText:'2 entries were not accepted'}).waitFor({timeout:20000});
  assert.equal(await warning.count(),0);
  assert.equal(await send.count(),0);
  assert(await close.isDisabled());
  await peer(7107);
  await refused.filter({hasText:'1 entry was not accepted'}).waitFor({timeout:20000});
  assert(await close.isDisabled());
  await peer(7108,{state:'awaiting'});
  await expectCount(1);
  assert.equal(await refused.count(),0);
  console.log('PASS mixed, all refused, one refused and retryable again');
  await peer(7108); await expectCount(0);
  assert.equal(state.posts.length,before);
  assert.equal(closes,0);
  console.log('PASS 0 to 1 to 2 to 1 to 0, no resend or automatic close');
  await page.evaluate(()=>{window.originalRead=Outbox.forOwner;Outbox.forOwner=async()=>{throw Error('synthetic read failure')};});
  await page.locator('[data-peer-error]').waitFor({timeout:15000});
  assert(await close.isDisabled());
  await page.evaluate(()=>{Outbox.forOwner=window.originalRead});
  await page.locator('[data-peer-error]').waitFor({state:'detached',timeout:15000});
  assert(await close.isEnabled());
  assert.deepEqual(state.errors,[]);
  console.log('PASS unreadable queue blocks Close until a fresh read');
  await close.click();
  const confirm=page.getByRole('button',{name:'Confirm handover',exact:true});
  await confirm.waitFor();
  await enqueue(7109);
  // Cross one polling interval while the confirmation is active.
  await page.waitForTimeout(5300);
  assert(await confirm.isVisible());
  await confirm.click();
  await expectCount(1);
  assert.equal(closes,0);
  assert.deepEqual(state.errors,[]);
  assert.equal(state.posts.length,before,'dialog redraw must not submit');
  const sent=page.waitForResponse(r=>r.request().method()==='POST' && r.url().endsWith('/api/register/submissions'),{timeout:20000});
  await page.evaluate(()=>window.retryQueue());
  await sent;
  assert.equal(state.posts.length,before+1);
  assert.equal(state.posts.at(-1).body.submissionId,H.uuid(7109));
  assert.equal(closes,0);
  console.log('PASS scheduled flush sends only the eligible ID');
  console.log('PASS dialog survives peer arrival and the final check prevents Close');
 } finally {await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
