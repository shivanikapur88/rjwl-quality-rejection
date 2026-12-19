// Fresh local synthetic S1/S2 API only. Leaves one synthetic stint open, no booking.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const {PW}=require('../e2e/seed.js');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
(async()=>{
  const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try {
    const ctx=await b.newContext({timezoneId:'Asia/Kolkata',viewport:{width:800,height:1280}});
    const errors=[], posts=[];
    ctx.on('request',r=>{if(r.method()==='POST' && r.url().includes('/submissions'))posts.push(r.url())});
    const open=async()=>{
      const p=await ctx.newPage();
      p.on('pageerror',e=>errors.push(e.name));
      await p.goto(base+'/register/');
      await p.fill('#user','op.mc');await p.fill('#pass',PW);
      const response=p.waitForResponse(r=>r.url().includes('/api/register/context') && r.ok());
      await p.click('#loginForm button[type=submit]');
      const body=await (await response).json();
      assert.equal(body.context.synthetic,true);
      if(!body.context.openShift){
        await p.check('[name=station][value=MC-LINE]');
        await p.check('[name=shift][value='+body.calendar.currentShift+']');
        await p.click('#app form button[type=submit]');
      }
      await p.waitForSelector('.shiftWork');
      return p;
    };
    let p=await open();
    const press=name=>p.getByRole('button',{name,exact:true}).first().click();
    await press('Reject');
    await p.check('[name=category][value=MR]');
    await p.fill('[name=remarks]','SYN-draft-recovery');
    await p.waitForFunction(()=>Object.keys(localStorage).some(k=>k.startsWith('qr.recovery.') && localStorage[k].includes('SYN-draft-recovery')));
    await p.evaluate(()=>{
      const key=Object.keys(localStorage).find(k=>k.startsWith('qr.recovery.'));
      const owner=key.slice('qr.recovery.'.length,key.indexOf('.{'));
      for(const id of ['SYN-a','SYN-b']){
        localStorage['qr.register.problem.synthetic.'+id]=JSON.stringify({
          owner:id==='SYN-a'?owner:'another',id,issue:1,at:new Date().toISOString(),station:'MC-LINE'
        });
      }
    });
    await p.close(); p=await open();
    await press('Earlier tablet reports');
    await p.waitForSelector('#report-SYN-a');
    assert.equal(await p.locator('#report-SYN-b').count(),0);
    await p.click('#dlgOk');
    await press('Resume draft');
    assert.equal(await p.inputValue('[name=remarks]'),'SYN-draft-recovery');
    await ctx.setOffline(true);
    await p.waitForFunction(()=>document.querySelector('.shiftHealth')?.innerText.includes('Offline'));
    assert.deepEqual(posts,[]);assert.deepEqual(errors,[]);
    console.log('PASS connected recovery after tab exit, earlier tablet reports scoped to owner, offline status and no automatic send');
  }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
