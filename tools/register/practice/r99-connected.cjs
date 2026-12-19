// Disposable synthetic, legacy two-level S1/S2 server only. Run after r98-recovery.
const assert = require('node:assert/strict');
const {chromium} = require('playwright');
const {PW} = require('../e2e/seed.js');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
const btn=(page,name)=>page.getByRole('button',{name,exact:true}).first();
const keys=page=>page.evaluate(()=>Object.keys(localStorage).filter(k=>k.startsWith('qr.recovery.')));
async function run(browser,mode) {
  const ctx=await browser.newContext({viewport:{width:360,height:800},timezoneId:'Asia/Kolkata'});
  ctx.setDefaultTimeout(30000);
  if(mode==='revision') await ctx.addInitScript(()=>Object.defineProperty(navigator,'locks',{value:undefined}));
  const errors=[];
  let attendance;
  async function open(){
    const p=await ctx.newPage();
    p.on('pageerror',e=>errors.push(e.message));
    await p.goto(base+'/register/');
    await p.fill('#user','op.mc');
    await p.fill('#pass',PW);
    const wait=p.waitForResponse(r=>r.url().includes('/api/register/context')&&r.ok());
    await p.click('#loginForm button[type=submit]');
    const {context,calendar}=await (await wait).json();
    assert.equal(context.synthetic,true);
    attendance=context.openShift;
    if(!context.openShift){
      await p.check('[name=station][value=MC-LINE]');
      await p.check('[name=shift][value='+calendar.currentShift+']');
      await p.click('#app form button[type=submit]');
    }
    await p.waitForSelector('.shiftWork');
    return p;
  }
  try {
    const a=await open();
    const produce=async(page,value)=>{
      await page.locator('.actions button').filter({hasText:/Production count/i}).first().click();
      const f=page.locator('#app form');
      await f.locator('[name=machineId]').first().check();
      await f.locator('[name=produced]').fill(value);
      await f.locator('[name=modelId]').selectOption({index:1});
      return f.locator('button[type=submit]').first();
    };
    if(mode==='aside'){
      if(!attendance) await open();
      await a.evaluate(x=>{
        const own=location.origin+'|'+x.userId+'.';
        const prefix='qr.recovery.'+own+JSON.stringify({date:x.productionDate,shift:x.shiftCode,station:x.stationCode})+'.';
        const at=new Date().toISOString();
        for(const [ref,id,text] of [['bad-copy',x.id,'{'],['old-copy','wrong','{'],
          ['new-copy',x.id,JSON.stringify({at,kind:'Production',payload:{produced:71}})]]){
          localStorage.setItem('qr.quarantine.'+own+ref,JSON.stringify({key:prefix+id+'.test',at,text}));
        }
      },attendance);
      assert.equal(await a.locator('.setAsideList').count(),0);
      for(const page of ctx.pages()) await page.close();
      const q=await ctx.newPage();
      await q.goto(base+'/register/');
      await q.fill('#user','pqm');
      await q.fill('#pass',PW);
      await q.click('#loginForm button[type=submit]');
      const {qmFilter}=require('../e2e/walkthrough.js');
      await qmFilter(q,'handover',{shop:attendance.shopId,date:attendance.productionDate,shift:attendance.shiftCode});
      const list=q.locator('.setAsideList');
      await list.waitFor({timeout:10000});
      const content=await list.innerText();
      assert.match(content,/bad-copy/);
      assert.match(content,/new-copy/);
      assert.doesNotMatch(content,/old-copy/);
      assert.equal(await list.locator('button').count(),0);
    }else if(mode==='start'){
      const b=await open();
      const save=await produce(b,'67');
      // Start needs a clean stint. Keep the form open but clear the unsaved test count.
      await btn(b,'Cancel').click();
      await b.click('#dlgOk');
      await b.waitForSelector('.shiftWork');
      await b.locator('.actions button').filter({hasText:/Production count/i}).first().click();
      let posts=0;
      b.on('request',r=>{if(r.method()==='POST' && r.url().endsWith('/submissions'))posts++});
      await btn(a,'Change station').click();
      await a.locator('[name=shift]:not(:checked)').first().check();
      const target=await a.inputValue('[name=shift]:checked');
      await a.route('**/api/register/shift/start',async r=>{
        const response=await r.fetch();
        assert.equal(response.status(),200);
        assert.equal((await response.json()).shiftCode,target);
        await r.abort();
      });
      const failed=a.waitForEvent('requestfailed',{predicate:r=>r.url().endsWith('/shift/start')});
      await a.click('#app form button[type=submit]');await failed;
      await a.close();
      await b.locator('[name=machineId]').first().check();
      await b.fill('[name=produced]','67');
      await b.selectOption('[name=modelId]',{index:1});
      await save.click();
      await b.locator('#entryError').filter({hasText:'Shift change not confirmed'}).waitFor();
      await btn(b,'Keep draft').click();
      await b.locator('#toast').filter({hasText:'Shift change not confirmed'}).waitFor();
      assert.equal(posts,0);
      assert.deepEqual(await keys(b),[]);
      const c=await open();
      await btn(c,'Reject').click();
      await c.fill('[name=remarks]','SYN-new-attendance');
      await btn(c,'Keep draft').click();
      await btn(c,'Resume draft').waitFor();
    } else if(mode==='json'){
      await btn(a,'Reject').click();
      await a.fill('[name=remarks]','SYN-format');
      await btn(a,'Keep draft').click();
      await btn(a,'Resume draft').waitFor();
      const [key]=await keys(a);
      await a.evaluate(k=>{localStorage[k]=JSON.stringify(JSON.parse(localStorage[k]),null,2)},key);
      await a.close();
      const b=await open();
      await btn(b,'Discard draft').click();await b.click('#dlgOk');
      await b.waitForFunction(k=>localStorage.getItem(k)===null,key);
    } else if(mode==='hold'||mode==='damaged'){
      const ids=[];
      await ctx.route('**/api/register/issues',async route=>{
        const request=route.request();
        if(request.method()!=='POST')return route.continue();
        ids.push(request.postDataJSON().id);
        if(ids.length===1)return route.abort();
        return route.fulfill({status:409,json:{title:'Synthetic tag conflict'}});
      });
      await btn(a,'Reject').click();
      await a.check('[name=category][value=MR]');
      await btn(a,'Record HOLD').click();
      await a.fill('#holdTag','SYN-R99');
      await a.selectOption('#holdModel',{index:1});
      await a.click('#dlgOk');await a.getByText(/No confirmation/).first().waitFor();
      await a.click('#dlgCancel');
      await btn(a,'Check pending HOLD').waitFor();
      const [key]=await keys(a);
      if(mode==='damaged')await a.evaluate(k=>localStorage[k]='{broken',key);
      await a.close();
      const b=await open();
      const action=mode==='damaged'?'Set aside':'Discard draft';
      await btn(b,action).click();await b.click('#dlgOk');
      await b.locator('#toast').filter({hasText:'A HOLD is waiting'}).waitFor();
      assert.deepEqual(await keys(b),[key]);
      // Even if the browser loses the draft text, the reservation gates Close.
      assert(await b.evaluate(async k=>{
        const id=k.split('.').at(-1),owner=k.slice('qr.recovery.'.length,k.indexOf('.{'));
        return (await Outbox.beginClose(owner,'2031-01-01','S1')).pendingHold===true;
      },key));
      await btn(b,'Check pending HOLD').click();
      await b.locator('#toast').filter({hasText:'HOLD was refused'}).waitFor();
      assert.equal(ids.length,2);assert.equal(ids[0],ids[1]);
      await btn(b,'Check pending HOLD').waitFor({state:'hidden'});
      if(mode==='damaged'){
        await btn(b,action).click();await b.click('#dlgOk');
        await b.waitForFunction(k=>localStorage.getItem(k)===null,key);
      }else{
        await btn(b,'Resume draft').click();
        await btn(b,'Record HOLD').waitFor();
        assert.equal(ids.length,2);
      }
    } else {
      const save=await produce(a,'51');
      await a.evaluate(cancel=>{
        const method=cancel?'guardDraft':'save';
        const fn=Outbox[method];
        Outbox[method]=async(...args)=>{
          Outbox[method]=fn;
          await new Promise(r=>window.releaseWrite=r);
          return fn(...args);
        };
      },mode==='cancel');
      let sent=0;
      await a.route('**/api/register/submissions',async route=>{
        if(route.request().method()!=='POST')return route.continue();
        sent++;assert.equal(route.request().postDataJSON().payload.produced,51);
        return route.fulfill({status:409,json:{title:'Synthetic refusal'}});
      });
      await save.click();await a.waitForFunction(()=>!!window.releaseWrite);
      let b;
      if(mode==='cancel')await btn(a,'Cancel').click();
      else{
        b=await open();
        await btn(b,'Resume draft').click();
        await b.fill('[name=produced]','53');
        await btn(b,'Keep draft').click();await btn(b,'Resume draft').waitFor();
      }
      const posted=a.waitForResponse(r=>r.request().method()==='POST'&&r.url().endsWith('/submissions'));
      await a.evaluate(()=>releaseWrite());await posted;
      if(b){
        await btn(b,'Resume draft').click();
        await b.locator('.revisionReview').filter({hasText:'53'}).waitFor();
        assert.equal((await keys(b)).length,1);
        assert.equal(await b.locator('#app form').count(),0);
      }else{
        assert.deepEqual(await keys(a),[]);
        assert.equal(await a.locator('#app form').count(),0);
      }
      assert.equal(sent,1);
    }
    assert.deepEqual(errors,[]);
    console.log('PASS R99',mode);
  } finally {await ctx.close()}
}
(async()=>{
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try {for(const mode of ['start','json','hold','damaged','revision','cancel','aside'])await run(browser,mode)}
  finally {await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
