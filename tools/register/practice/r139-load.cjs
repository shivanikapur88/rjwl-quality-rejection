// Original seven contact positions, including zero-based option indexes.
// Run at low priority alongside the synthetic SQL pair. Divide wall time
// from hardware event time to identify delays in input scheduling.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('path');
const {separate}=require('./steps138.cjs');
const tests=[
 ['MC-LINE','Rejection','category',2,150],['MC-LINE','Rejection','castingDate',0,300],
 ['MC-LINE','Rework','machineId',1,150],['MC-LINE','Rework','machineId',0,300],
 ['GDC-CAST','Rework','modelId',2,300],['FI-INSP','Rework','defect',6,100],
 ['FI-INSP','Rework','castingDate',2,100]];
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 let failures=0,ok=0;
 try{
 const p=await browser.newPage({hasTouch:true,viewport:{width:390,height:844},timezoneId:'Asia/Kolkata'});
 const url='http://127.0.0.1:5198/';
 await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.resolve(process.argv[2]),contentType:'text/html'}):r.abort());
 p.setDefaultTimeout(8000);
 await p.addInitScript(()=>{
  window.taps=[];
  for(const type of ['pointerdown','click'])addEventListener(type,e=>{
   if(e.pointerType==='touch')taps.push({type,t:e.timeStamp,processed:performance.now(),target:e.target.tagName});
  },true);
 });
 const state=()=>p.evaluate(()=>JSON.stringify([document.querySelector('.steps137')?.dataset.step,
  document.querySelector('.steps137')?.innerText,...Array.from(document.querySelectorAll('.guided137 :checked')).map(c=>c.value),
  document.querySelector('[name=castingDate]')?.value,document.querySelector('dialog[open]')?.innerText]));
 for(let run=1;run<=10;run++)for(const [station,kind,key,i,ms] of tests){
  const log={run,station,kind,key,i,ms,utc:new Date().toISOString()};
  try{
   await p.goto(url);await p.check('[name=station][value="'+station+'"]');await p.check('[name=shift][value=S1]');
   await p.click('#app form button[type=submit]');await p.click('#new-'+kind);
   const step=()=>p.locator('.steps137').getAttribute('data-step');
   for(let j=0;j<10&&await step()!==key;j++){
    const grid=p.locator('.grid137 button');
    await separate((await step()==='category'?grid.filter({hasText:/Casting defect$|Machining defect/}):grid).first());
   }
   assert.equal(await step(),key);
   await p.waitForFunction(()=>!document.querySelector("[data-settling]"));
   const btn=p.locator(key==='castingDate'?'.days137 button:enabled,.pairs138 button':'.grid137 button').nth(i);
   await btn.scrollIntoViewIfNeeded();
   const rect=await btn.boundingBox(),x=rect.x+rect.width/2,y=rect.y+rect.height/2;
   await p.waitForTimeout(510);
   const before=await state();await p.touchscreen.tap(x,y);const one=await state();
   await p.waitForTimeout(ms);await p.touchscreen.tap(x,y);const two=await state();
   log.taps=await p.evaluate(()=>taps);
   const downs=log.taps.filter(t=>t.type==='pointerdown');
   log.first=before!==one;log.second=one!==two;
   assert.equal(downs.length,2);log.dt=downs[1].t-downs[0].t;
   assert(log.first&&!log.second);ok++;
  }catch(e){log.failure=e.message.slice(0,150);failures++}
  console.log(JSON.stringify(log));
 }
 console.log({ok,failures});assert.equal(ok,70);
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
