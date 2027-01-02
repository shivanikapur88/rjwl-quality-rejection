// Synthetic booking intent, independent of the payload submitted by the client.
// Pass the practice HTML or the disposable confirmed.sh loopback origin.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('path');
const file=process.argv[2],sql=/^http:\/\/127\.0\.0\.1:\d+$/.test(file);
const sleep=ms=>new Promise(r=>setTimeout(r,ms));
const plans=[[0,300],[0,300,600],[0,200,400,600],[0,700],[0,300],[0,300],[0,300],[0,300],[0,818],[0,1000]];
// Optional sharding only for supplemental load runs. The suite always runs every pattern.
const index=process.env.R140_PATTERN;
const indices=process.env.R140_CYCLES&&index!=null?[Number(index)]:plans.map((_,i)=>i);
assert(indices.every(i=>plans[i]));
const cycles=Number(process.env.R140_CYCLES||1);
assert(Number.isInteger(cycles)&&cycles>=1);
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
  const p=await browser.newPage({hasTouch:true,viewport:{width:390,height:844},timezoneId:'Asia/Kolkata'});
  p.setDefaultTimeout(8000);
  await p.addInitScript(()=>{
   window.events140=[];
   addEventListener('pointerdown',e=>events140.push(e.timeStamp),true);
  });
  const cdp=await p.context().newCDPSession(p);
  let api,user,cal,misses=0,stored=0;
  if(sql){
   api=require('../e2e/seed.js');user=await api.login('op.po');
   const ctx=api.ok(await api.call(user,'GET','/api/register/context'),'context');
   assert(ctx.context.synthetic&&ctx.context.confirmedRules);cal=ctx.calendar;
   await p.goto(file+'/register/');await p.fill('#user','op.po');await p.fill('#pass',api.PW);
   await p.click('#loginForm button[type=submit]');
  }else{
   const url='http://127.0.0.1:5198/';
   await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.resolve(file),contentType:'text/html'}):r.abort());
   await p.goto(url);
   await p.check('[name=station][value=PO-INSP]');await p.check('[name=shift][value=S1]');
   await p.click('#app form button[type=submit]');
   cal=await p.evaluate(async()=>(await(await fetch('/api/register/context')).json()).calendar);
  }
  const enter=l=>l.press('Enter'),panel=p.locator('.steps137'),step=()=>panel.getAttribute('data-step');
  const posts=[];
  p.on('request',r=>{if(r.method()==='POST'&&r.url().endsWith('/submissions'))posts.push(r.postDataJSON())});
  for(const i of indices){
   const hits={};
   for(let attempt=0,valid=0;valid<cycles;attempt++){
   assert(attempt<cycles*3+5,'excess timing misses');
   const plan=plans[i],device=['touch','mouse','pen'][(attempt+i)%3],cpu=(attempt+i)%2?6:1;
   let measured=true;const observed={};
   await cdp.send('Emulation.setCPUThrottlingRate',{rate:cpu});
   async function burst(l,name){
    await p.waitForFunction(()=>!document.querySelector('[data-settling]'));
    // Resolve and measure the live target together, even if a board refresh
    // replaced the earlier node while the request was being scheduled.
    const b=await l.evaluate(el=>{
     el.scrollIntoView({block:'nearest',behavior:'instant'});
     const {x,y,width,height}=el.getBoundingClientRect();
     return {x,y,width,height};
    }),x=Math.floor(b.x+b.width/2),y=Math.floor(b.y+b.height/2);
    const dx=i>=4&&i<8?[25,32,40,48][i-4]:0;
    const n=await p.evaluate(()=>events140.length),t=performance.now();
    for(const delay of plan){
     await sleep(Math.max(0,t+delay-performance.now()));
     const xx=x+(delay?(x>195?-dx:dx):0);
     if(device==='touch')await p.touchscreen.tap(xx,y);
     else if(device==='mouse')await p.mouse.click(xx,y);
     else for(const type of ['mousePressed','mouseReleased'])
      await cdp.send('Input.dispatchMouseEvent',{type,x:xx,y,pointerType:'pen',button:'left',clickCount:1});
    }
    const times=await p.evaluate(n=>events140.slice(n).map(t=>Math.round(t-events140[n])),n);
    assert.equal(times.length,plan.length);
    const hit=times.every((ms,j)=>Math.abs(ms-plan[j])<=50);
    console.log('burst',i,attempt,name,device,cpu,dx,times.join('/'),hit?'measured':'timing miss');
    measured&&=hit;
    observed[name]=(observed[name]??true)&&hit;
   }
   await p.locator('.shiftWork').waitFor();
   const start=posts.length;
   for(const kind of ['Rejection','Rework']){
    const opener=p.locator('#new-'+kind);
    const text=await opener.innerText();
    await burst(opener,kind);
    const initial=await step();
    assert.equal(initial,kind==='Rejection'?'defect':'reworkOperation');
    await enter(p.locator('.support button').first());await p.locator('.shiftWork').waitFor();
    await burst(p.locator('#newEntry137'),'New');
    await burst(p.locator('#choose137 button').filter({hasText:text}).first(),'choose'+kind);
    assert.equal(await step(),initial);
    if(kind==='Rework'){
     await enter(p.locator('.support button').first());await p.locator('.shiftWork').waitFor();
    }else{
     const wanted={};
     for(const key of ['defect','modelId','dieId']){
      assert.equal(await step(),key);
      const btn=p.locator('.grid137 button:enabled').first();
      const value=await btn.getAttribute('data-value');
      wanted[key]=key==='defect'?value:Number(value);
      if(key==='defect')await burst(btn,key);else await enter(btn);
     }
     assert.equal(await step(),'castingDate');
     await burst(p.locator('.trail137 [data-choice=defect]'),'chip');
     assert.equal(await step(),'defect');
     await enter(p.locator('.grid137 button[aria-pressed=true]').first());
     assert.equal(await step(),'castingDate');
     const date=p.locator('.pairs138 button').first();
     wanted.castingShift=(await date.innerText()).match(/S[12]/)[0];
     wanted.castingDate=cal.productionDate;
     await burst(date,'date');assert.equal(await step(),'review');
     const old=await panel.elementHandle();
     const response=sql?p.waitForResponse(r=>r.request().method()==='POST'&&r.url().endsWith('/submissions')).catch(()=>null):null;
     await burst(p.locator('.guided137 button.btn.primary:visible').last(),'save');
     await p.waitForFunction(x=>!x.isConnected,old,{timeout:8000});
     assert.equal(await step(),'defect');
     let row;
     if(sql){
      assert.equal((await response)?.status(),201);assert.equal(posts.length,start+1);
      row=api.ok(await api.call(user,'GET','/api/register/submissions/'+posts[start].submissionId),'stored').submission;
     }else{
      const rows=await p.evaluate(async()=>(await(await fetch('/api/register/submissions')).json()).map(x=>x.submission));
      assert.equal(rows.length,stored+1);row=rows.find(r=>!ids.has(r.submissionId));
     }
     assert(!ids.has(row.submissionId));ids.add(row.submissionId);
     const actual=row.versions.at(-1).payload;
     assert.equal(row.kind,'Rejection');assert.equal(row.stationCode,'PO-INSP');
     for(const [key,val] of Object.entries(wanted))assert.equal(actual[key],val,key);
     assert.equal(actual.quantity,1);
     console.log('intent',sql?'SQL':'practice',++stored,JSON.stringify(wanted),'match');
     await enter(p.locator('.support button').first());await p.locator('.shiftWork').waitFor();
    }
   }
   if(!measured)misses++;
   for(const [key,ok] of Object.entries(observed))hits[key]=(hits[key]||0)+Number(ok);
   assert.equal(Object.keys(hits).length,9);
   valid=Math.min(...Object.values(hits));
   console.log("completed",attempt,"minimum per target",valid,JSON.stringify(hits));
   }
  }
  console.log('verified',cycles*indices.length,'timing retries',misses,'bookings checked',stored);
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
const ids=new Set();
