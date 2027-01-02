// Same-position taps on an actual touch surface emulated by Chromium.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('path');
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 const bad=[];
 try{
 for(const [width,height] of [[800,1280],[1280,800],[390,844]]){
 const p=await b.newPage({viewport:{width,height},hasTouch:true,timezoneId:'Asia/Kolkata'});
 p.setDefaultTimeout(8000);
 const url='http://127.0.0.1:5198/';
 await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.resolve(process.argv[2]),contentType:'text/html'}):r.abort());
 for(const station of ['MC-LINE','FI-INSP','GDC-CAST'])for(const kind of ['Rejection','Rework'])for(const delay of [100,150,300]){
  await p.goto(url);await p.check('[name=station][value="'+station+'"]');await p.check('[name=shift][value=S1]');
  await p.click('#app form button[type=submit]');
  await p.click('#new-'+kind);
  if(!await p.locator('.guided137').count()){bad.push([width,station,kind,'classic']);continue;}
  assert.equal(await p.locator('#toast:visible').count(),0,'The shift confirmation must not cover a guided choice');
  const step=()=>p.locator('.steps137').getAttribute('data-step');
  const state=()=>p.evaluate(()=>[document.querySelector('.steps137')?.dataset.step,document.querySelector('.steps137')?.innerText,document.querySelector('[name=castingDate]')?.value].join('|'));
  let previous;
  async function twice(control){
   await p.waitForFunction(()=>!document.querySelector("[data-settling]"));
   await control.scrollIntoViewIfNeeded();
   const box=await control.boundingBox(),x=box.x+box.width/2,y=box.y+box.height/2;
   const key=await step();
   if(previous&&Math.hypot(x-previous.x,y-previous.y)<=26)await p.waitForTimeout(510);
   previous={x,y};await p.touchscreen.tap(x,y);
   const after=await state();
   if(key!=="castingDate")assert.notEqual(await step(),key,"first contact must advance "+key);
   console.log("contact",width,station,kind,delay,key,await step(),x,y);
   await p.waitForTimeout(delay);await p.touchscreen.tap(x,y);
   if(after!==await state())bad.push([width,station,kind,key,delay]);
  }
  for(let j=0;j<10;j++){
   const key=await step();
   if(key==='review')break;
   if(key==='castingDate'){
    const day=p.locator('.days137 button:enabled').last();
    await day.scrollIntoViewIfNeeded();
    const top=await day.evaluate(n=>n.offsetTop);
    await twice(day);
    assert.equal(await day.evaluate(n=>n.offsetTop),top);
    assert.ok(await p.evaluate(()=>document.activeElement.closest('.steps137 .quick')!=null));
    await twice(p.locator('.steps137 .quick button').filter({hasText:/^Shift S/}).first());
    break;
   }
   const options=p.locator('.grid137 button');
   if(key==='machineId')assert.ok(await p.locator('.steps137 .scan132').count() || !process.argv[2].includes('03-Dashboard'));
   await twice(key==='category'?options.filter({hasText:/Casting defect$|Machining defect/}).first():options.first());
  }
  assert.equal(await step(),'review');
  await p.waitForFunction(()=>!document.querySelector('[data-settling]'));
  const before=await p.locator('.trail137').innerText();
  await p.locator('.trail137 button').filter({hasText:/^Defect|^Cause/}).first().click();
  await p.waitForFunction(()=>!document.querySelector('[data-settling]'));
  await p.locator('.grid137 button[aria-pressed=true]').first().click();
  assert.equal(await step(),'review');assert.equal(await p.locator('.trail137').innerText(),before);
  assert.equal(await p.evaluate(async()=>(await(await fetch('/api/register/submissions')).json()).length),0);
  console.log('checked',width,station,kind,delay);
 }
 await p.close();
 }
 assert.deepEqual(bad,[]);
 }finally{await b.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
