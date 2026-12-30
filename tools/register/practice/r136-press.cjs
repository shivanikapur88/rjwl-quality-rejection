// F3. Only run on a synthetic 01-TRY-IN-BROWSER.html. No network or real tablet.
// Expose the real refresh entry point in memory, without replacing the render/press handlers.
const {chromium}=require('playwright');
const fs=require('node:fs'), assert=require('node:assert/strict');
const html=fs.readFileSync(process.argv[2],'utf8');
const hook='async function refreshOperator(';
assert.equal(html.split(hook).length,2,'practice refresh entry point');
const body=html.replace(hook,'window.refreshF3=refreshOperator; '+hook);
const url='http://127.0.0.1:51391/practice';
async function start(browser){
  const p=await browser.newPage({timezoneId:'Asia/Kolkata',hasTouch:true,viewport:{width:900,height:900}});
  const errors=[];
  p.setDefaultTimeout(8000);
  p.on('pageerror',e=>errors.push(e.message));
  await p.route('**/*',r=>r.request().url()===url?r.fulfill({contentType:'text/html',body}):r.abort());
  await p.goto(url,{waitUntil:'domcontentloaded'});
  await p.check('[name=station][value=MC-LINE]');
  await p.check('[name=shift][value=S1]');
  await p.click('#app form button[type=submit]');
  const cdp=await p.context().newCDPSession(p);
  await p.evaluate(()=>{
    window.originalFetchF3=window.fetch;
    document.addEventListener('click',e=>{if(e.target.closest('#new-Rejection'))window.clicksF3++;},true);
  });
  return {p,errors,cdp};
}
async function run({p,errors,cdp},kind,answer){
    const b=p.locator('#new-Rejection');
    await b.focus();
    await b.scrollIntoViewIfNeeded();
    const point=await b.evaluate((el,answer)=>{
      const r=el.getBoundingClientRect();
      window.pressedF3=el;
      window.clicksF3=0;
      window.statusF3=null;
      window.fetch=window.originalFetchF3;
      if(answer){
        const request=window.fetch;
        const hold=new Promise(resolve=>window.releaseF3=resolve);
        window.fetch=async(path,...args)=>{
          const res=await request(path,...args);
          if(String(path).includes('/submissions?from=')){
            window.statusF3=res.status;
            await hold;
          }
          return res;
        };
        window.doneF3=window.refreshF3(true,{stayOnScreen:true});
      }
      return {x:Math.round(r.x+r.width/2),y:Math.round(r.y+r.height/2),id:1};
    },answer);
    const wait=fn=>p.waitForFunction(fn,null,{timeout:1200});
    if(answer)await wait(()=>window.statusF3===200);
    const touch=(type,...touchPoints)=>cdp.send('Input.dispatchTouchEvent',{type,touchPoints});
    const pointer=(type,id=1)=>p.evaluate(({type,id,kind})=>{
      window.pressedF3.dispatchEvent(new PointerEvent(type,{pointerType:kind==='pen'?'pen':'touch',pointerId:id,bubbles:true}));
    },{type,id,kind});
    const key=['Space','Enter'].includes(kind);
    const native=['touch','slide','cancel'].includes(kind);
    if(key)await p.keyboard.down(kind);
    else if(native)await touch('touchStart',point);
    else {
      await pointer('pointerdown');
      if(kind==='two')await pointer('pointerdown',2);
    }
    // Enter activates on keydown in Chromium. The answer must leave its new form intact.
    if(answer)await p.evaluate(async()=>{window.releaseF3();await window.doneF3;});
    const held=async()=>assert.ok(await p.evaluate(()=>window.pressedF3.isConnected),'pressed button detached before click');
    if(kind!=='Enter')await held();
    if(key)await p.keyboard.up(kind);
    else if(native){
      if(kind==='slide')await touch('touchMove',{...point,y:point.y>150?point.y-120:point.y+120});
      await touch(kind==='cancel'?'touchCancel':'touchEnd');
    }else if(kind==='blur')await p.evaluate(()=>window.dispatchEvent(new Event('blur')));
    else {
      await pointer(kind==='two'?'pointercancel':'pointerup');
      // A synthetic delayed click after pen lift, or a second finger still down.
      await p.waitForTimeout(60);
      await held();
      if(kind==='two')await pointer('pointercancel',2);
      else await p.evaluate(()=>window.pressedF3.click());
    }
    const opens=key||kind==='touch'||kind==='pen';
    if(opens)await p.locator('#app form [name=machineId]').first().waitFor({state:'attached',timeout:1200});
    else await wait(()=>!window.pressedF3.isConnected && document.querySelector('#new-Rejection'));
    assert.equal(await p.evaluate(()=>window.clicksF3),opens?1:0);
    assert.deepEqual(errors,[]);
    if(opens)await p.getByRole('button',{name:'Cancel',exact:true}).click();
    await b.waitFor({timeout:1200});
}
(async()=>{
  console.log('Chromium emulation only. Synthetic delayed pen, dual pointers and blur. No physical tablet or pen.');
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  const failed=[];
  try{
    const session=await start(browser);
    for(const kind of ['pen','touch','Space','Enter','slide','cancel','two','blur']){
      const normal=['touch','Space','Enter','pen'].includes(kind);
      for(const n of normal?[0,1,2,3]:[1]){
        const label=kind+' '+(n?'answer '+n:'control without answer');
        try{await run(session,kind,n>0);console.log('PASS',label);}
        catch(e){failed.push(label);console.error('FAIL',label,e.message);}
      }
    }
    assert.deepEqual(failed,[]);
  }finally{await browser.close();}
})().catch(e=>{console.error(e.message);process.exitCode=1;});
