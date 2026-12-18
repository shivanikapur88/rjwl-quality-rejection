// Disposable synthetic, legacy two-level S1/S2 server only. Run after r98-connected.
const assert = require('node:assert/strict');
const {chromium} = require('playwright');
const {PW} = require('../e2e/seed.js');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
const btn=(page,name)=>page.getByRole('button',{name,exact:true}).first();
const keys=page=>page.evaluate(()=>Object.keys(localStorage).filter(k=>k.startsWith('qr.recovery.')));
async function run(browser,mode) {
  const ctx=await browser.newContext({viewport:{width:360,height:800},timezoneId:'Asia/Kolkata'});
  ctx.setDefaultTimeout(25000);
  const errors=[];
  // R102. Simulate a failed local marker while IndexedDB stays available.
  if(mode==='marker')await ctx.addInitScript(()=>{
    window.blocked=0;
    const original=Storage.prototype.setItem;
    Storage.prototype.setItem=function(key,value){
      if(String(key).startsWith('qr.ended.')){
        window.blocked++;
        throw new DOMException('Synthetic quota failure','QuotaExceededError');
      }
      return original.apply(this,arguments);
    };
  });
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
    if(mode==='lost' || mode==='marker'){
      const b=await open();
      await btn(b,'Reject').click();
      await btn(a,'Hand over / close my shift').click();
      let status;
      await a.route('**/api/register/shifts/close',async r=>{
        status=(await r.fetch()).status();
        await r.abort();
      });
      await btn(a,'Close my shift').click();
      await btn(a,'Confirm handover').click();
      await a.waitForSelector('#closePending');
      assert.equal(status,200);
      await b.evaluate(()=>{
        window.said=0;
        new MutationObserver(()=>{if(document.querySelector('#toast').textContent.includes('Shift change in progress'))window.said++;})
          .observe(document.querySelector('#toast'),{childList:true});
      });
      await b.locator('[name=remarks]').pressSequentially('SYN-lost');
      await b.locator('#toast').filter({hasText:'Shift change in progress'}).waitFor();
      assert.equal(await b.evaluate(()=>window.said),1);
      await btn(b,'Keep draft').click();
      await b.locator('#entryError').filter({hasText:'Shift change in progress'}).waitFor();
      assert.deepEqual(await keys(b),[]);
      assert.equal(await b.inputValue('[name=remarks]'),'SYN-lost');
      await btn(a,'Check the Close').click();
      await a.waitForSelector('select[name=date]');
      if (mode==='marker') {
        await a.waitForFunction(()=>window.blocked>0);
        assert.equal(await b.evaluate(()=>Object.keys(localStorage).some(k=>k.startsWith('qr.ended.'))),false);
        await b.fill('[name=remarks]','SYN-lost-again');
        await b.locator('#toast').filter({hasText:'shift changed or ended'}).waitFor();
      }
      await btn(b,'Keep draft').click();
      await b.locator('#entryError').filter({hasText:'shift changed or ended'}).waitFor();
      assert.deepEqual(await keys(b),[]);
      assert.equal(await b.inputValue('[name=remarks]'),mode==='marker'?'SYN-lost-again':'SYN-lost');
      assert.equal(await btn(b,'Resume draft').count(),0);
      await b.locator('#toast').filter({hasText:'shift changed or ended'}).waitFor();
      console.log('PASS',mode,'unanswered Close stops autosave and Keep, one automatic warning, values retained until settlement');
      return;
    }
    await btn(a,'Reject').click();
    await a.fill('[name=remarks]','SYN-first');
    await btn(a,'Keep draft').click();
    await btn(a,'Resume draft').waitFor();
    assert.match(await a.locator('.chip.draft').locator('..').innerText(),/Reject · /);
    await a.evaluate(()=>{
      const key=Object.keys(localStorage).find(k=>k.startsWith('qr.recovery.'));
      const row=JSON.parse(localStorage[key]);
      const root=key.slice(0,key.lastIndexOf('}.')+2);
      const prefix=key.slice(0,key.lastIndexOf('.')+1);
      localStorage.setItem(root+'old.bad','{broken');
      for(let i=0;i<3;i++)localStorage.setItem(root+'old.'+i,JSON.stringify({...row,payload:{remarks:'SYN-'+i}}));
      localStorage.setItem(key,'{bad-current');
      localStorage.setItem(prefix+crypto.randomUUID(),JSON.stringify({...row,kind:'LeakTest'}));
    });
    await a.close();
    const b=await open();
    assert.equal(await b.locator('.earlierDrafts summary').count(),3);
    await b.locator('.earlierDrafts summary').first().click();
    await btn(b,'Remove earlier draft').click();
    await b.click('#dlgOk');
    await b.waitForFunction(()=>document.querySelectorAll('.earlierDrafts summary').length===2);
    assert.equal(await b.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),true);
    const card=b.locator('section.card').filter({has:b.getByRole('heading',{name:/unsent drafts/i})});
    await card.getByText(/unavailable at this station/).waitFor();
    await card.getByText(/cannot be read/).waitFor();
    for(let i=2;i>0;i--){
      await card.getByRole('button',{name:'Set aside'}).first().click();
      await b.click('#dlgOk');
      await b.waitForFunction(n=>Object.keys(localStorage).filter(k=>k.startsWith('qr.quarantine.')).length===n,3-i);
    }
    await b.waitForFunction(()=>!document.body.innerText.includes('Drafts · –'));
    const copies=await b.evaluate(()=>Object.keys(localStorage).filter(k=>k.startsWith('qr.quarantine.')).map(k=>JSON.parse(localStorage[k]).text));
    assert(copies.includes('{bad-current'));
    assert(copies.some(x=>x.includes('LeakTest')));
    assert.equal((await keys(b)).length,3);
    await btn(b,'Hand over / close my shift').click();
    await btn(b,'Close my shift').click();
    await btn(b,'Confirm handover').waitFor();
    console.log('PASS readable neighbours, confirmed cleanup, unsupported kind, exact quarantine, handover unblocked, 360px layout');
  } finally {await ctx.close();assert.deepEqual(errors,[]);}
}
(async()=>{
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try {for(const mode of ['damaged','lost','marker'])await run(browser,mode);}
  finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
