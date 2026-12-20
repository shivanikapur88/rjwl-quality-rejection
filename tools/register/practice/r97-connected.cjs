// Use a disposable synthetic S1/S2 API only. The operator's stint stays open.
const {chromium} = require('playwright');
const {PW} = require('../e2e/seed.js');
const assert = require('node:assert/strict');
const base = process.argv[2];
assert.match(base, /^http:\/\/127\.0\.0\.1:\d+$/);

async function exercise(browser, mode) {
  const ctx = await browser.newContext({timezoneId:'Asia/Kolkata'});
  ctx.setDefaultTimeout(25000);
  if (mode==='without locks') await ctx.addInitScript(()=>Object.defineProperty(navigator,'locks',{value:undefined}));
  const btn = (p,name)=>p.getByRole('button',{name,exact:true}).first();
  const errors=[], writes=[];
  const open = async()=>{
    const p=await ctx.newPage();
    p.on('pageerror',e=>errors.push(e.name));
    await p.goto(base+'/register/');
    await p.fill('#user','op.mc');
    await p.fill('#pass',PW);
    const wait=p.waitForResponse(r=>r.url().includes('/api/register/context') && r.ok());
    await p.click('#loginForm button[type=submit]');
    const body=await (await wait).json();
    assert.equal(body.context.synthetic,true);
    if(!body.context.openShift){
      await p.check('[name=station][value=MC-LINE]');
      await p.check('[name=shift][value='+body.calendar.currentShift+']');
      await p.click('#app form button[type=submit]');
    }
    await p.waitForSelector('.shiftWork');
    return p;
  };
  const notice=(p,pattern)=>p.locator('#toast').filter({hasText:pattern}).waitFor();
  try {
    const a=await open(), b=await open();
    ctx.on('request',r=>{
      if(r.method()==='POST' && /\/(shifts\/close|shift\/start|submissions)$/.test(r.url())) writes.push(r.url());
    });
    await btn(a,'Hand over / close my shift').click();
    const close=btn(a,'Close my shift'), confirm=btn(a,'Confirm handover');
    await close.click();
    await confirm.waitFor();
    if(mode==='in flight'){
      let release;
      const gate=new Promise(resolve=>{release=resolve});
      // Refuse just this synthetic request after the second tab has tried Keep.
      await a.route('**/api/register/shifts/close',async route=>{
        await gate;
        await route.fulfill({status:409,json:{code:'entries_on_tablet'}});
      });
      const sent=a.waitForRequest(r=>r.url().endsWith('/shifts/close'));
      await confirm.click();
      await sent;
      try {
        await btn(b,'Reject').click();
        await b.check('[name=category][value=MR]');
        await b.fill('[name=remarks]','SYN-in-flight');
        await btn(b,'Keep draft').click();
        await notice(b,/Shift change in progress/);
        assert.equal(await b.inputValue('[name=remarks]'),'SYN-in-flight');
        assert.equal(await b.evaluate(()=>Object.keys(localStorage).some(k=>k.startsWith('qr.recovery.'))),false);
      } finally { release(); }
      await b.waitForFunction(()=>!Object.keys(localStorage).some(k=>k.startsWith('qr.moving.')));
      await btn(b,'Keep draft').click();
      await btn(b,'Resume draft').waitFor();
      assert.deepEqual(writes,[base+'/api/register/shifts/close']);
      console.log('PASS in-flight Close kept typed values and released draft barrier on refusal');
      return;
    }
    if(mode!=='dialog'){
      await a.evaluate(()=>{
        const begin=Outbox.beginClose;
        Outbox.beginClose=async(...args)=>{
          const mark=await begin(...args);
          if (!mark.token) throw Error('Expected a new Close marker');
          window.testOwner=args[0];
          await new Promise(resolve=>{window.releaseClose=resolve});
          return mark;
        };
      });
      await confirm.click();
      await a.waitForFunction(()=>!!window.releaseClose);
    }
    await btn(b,'Reject').click();
    await b.check('[name=category][value=MR]');
    await b.fill('[name=remarks]','SYN-late');
    await btn(b,'Keep draft').click();
    if(mode==='dialog'){
      await btn(b,'Resume draft').waitFor();
      await confirm.click();
    } else {
      // R98 blocks cooperating writers at beginClose. Also exercise the
      // final scan against a legacy writer which has no such check.
      await notice(b,/Shift change in progress/);
      assert.equal(await b.evaluate(()=>Object.keys(localStorage).some(k=>k.startsWith('qr.recovery.'))),false);
      await a.evaluate(async()=>{
        const m=await Outbox.closeMark(window.testOwner);
        const k={date:m.productionDate,shift:m.shiftCode,station:'MC-LINE'};
        localStorage.setItem('qr.recovery.'+window.testOwner+'.'+JSON.stringify(k)+'.'+m.visit+'.'+crypto.randomUUID(),
          JSON.stringify({kind:'Rejection',payload:{remarks:'SYN-late'},at:new Date().toISOString()}));
        window.releaseClose();
      });
    }
    await notice(a,/Resume or discard/);
    assert.deepEqual(writes,[]);
    if(mode!=='dialog') assert.equal(await a.evaluate(()=>Outbox.closeMark(window.testOwner)),null);
    console.log('PASS late draft prevented Close and left no new marker',mode);
    if(mode!=='dialog') return;

    await a.evaluate(()=>{
      const original=Storage.prototype.getItem;
      Storage.prototype.getItem=function(key){
        if(key.startsWith('qr.recovery.')) throw Error('Synthetic read error');
        return original.call(this,key);
      };
    });
    await close.click();
    await notice(a,/Drafts could not be checked/);
    assert.equal(await confirm.isVisible(),false);
    await a.close();
    const change=btn(b,'Change station');
    await change.click();
    await b.click('#app form button[type=submit]');
    await btn(b,'Resume draft').waitFor();
    await change.click();
    await b.locator('[name=shift]:not(:checked)').first().check();
    await b.click('#app form button[type=submit]');
    await b.locator('#app form .error').filter({hasText:/Resume or discard/}).waitFor();
    assert.deepEqual(writes,[]);
    console.log('PASS unreadable storage, same shift return and changed shift refusal');
    await b.close();
    const c=await open();
    await c.evaluate(()=>{
      const key=Object.keys(localStorage).find(k=>k.startsWith('qr.recovery.'));
      const other=key.slice(0,key.lastIndexOf('}.')+2)+'old.'+crypto.randomUUID();
      localStorage.setItem(other,localStorage.getItem(key));
      localStorage.setItem(key,'{invalid');
    });
    await c.close();
    const d=await open();
    await d.locator('.earlierDrafts summary').click();
    await d.locator('.earlierDrafts').getByText('SYN-late').waitFor();
    assert.equal(await btn(d,'Resume draft').count(),0);
    await d.locator('.shiftWork').filter({hasText:'Drafts · –'}).waitFor();
    await btn(d,'Hand over / close my shift').click();
    await btn(d,'Close my shift').click();
    await notice(d,/Drafts could not be checked/);
    assert.deepEqual(writes,[]);
    console.log('PASS read-only earlier draft and malformed storage guard');
  } finally {
    await ctx.close();
    assert.deepEqual(errors,[]);
  }
}
(async()=>{
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try { for (const mode of ['dialog','locked','without locks','in flight']) await exercise(browser,mode); }
  finally { await browser.close(); }
})().catch(e=>{console.error(e);process.exitCode=1});
