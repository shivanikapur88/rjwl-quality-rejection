// Two pages share the real IndexedDB queue. No API, network or Web Locks.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const path=require('node:path');
(async () => {
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try {
    const context=await browser.newContext();
    const url='http://127.0.0.1:5198/';
    await context.route('**/*',route=>route.request().url()===url
      ?route.fulfill({body:'<!doctype html><title>Queue test</title>',contentType:'text/html'})
      :route.abort());
    const pages=await Promise.all([context.newPage(),context.newPage()]);
    for(const page of pages){
      await page.goto(url);
      await page.addScriptTag({path:path.resolve(__dirname,'../../../src/Quality.Api/wwwroot/register/b14/outbox.js')});
      await page.evaluate(()=>{Outbox.attach('B14');});
    }
    const write=(page,id,draftId)=>page.evaluate(async({id,draftId})=>{
      try{await Outbox.save({owner:'SYN-A',id,draftId});return 'saved';}
      catch(e){return e.consumed?'used':e.name;}
    },{id,draftId});
    const race=await Promise.all(pages.map((page,i)=>write(page,'SYN-'+i,'one')));
    assert.deepEqual([...race].sort(),['saved','used']);
    const id='SYN-'+race.indexOf('saved');
    assert.equal(await write(pages[1],id,'two'),'ConstraintError');
    assert.equal(await pages[0].evaluate(()=>Outbox.draftState('SYN-A','two')),undefined);
    await pages[0].evaluate(id=>Outbox.del(id),id);
    assert.equal(await write(pages[1],'SYN-3','one'),'used');
    assert.equal(await write(pages[1],'SYN-4','two'),'saved');
    const reserve=page=>page.evaluate(()=>Outbox.holdDraft('SYN-A','three',{id:crypto.randomUUID()}));
    const held=await Promise.all(pages.map(reserve));
    assert.equal(held[0].hold.id,held[1].hold.id);
    assert.equal(await write(pages[0],'SYN-5','three'),'used');
    await pages[1].evaluate(()=>Outbox.finishDraft('SYN-A','three'));
    assert.equal(await write(pages[0],'SYN-6','three'),'used');
    console.log('PASS one save, atomic rollback, stale replay blocked, one HOLD identity, no reject after HOLD');
  }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
