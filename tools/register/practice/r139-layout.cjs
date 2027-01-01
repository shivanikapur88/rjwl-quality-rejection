// Run after r138-volume has provisioned the synthetic 38-model catalogue.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('path');
const base=process.argv[2],real=/^http:\/\/127\.0\.0\.1:\d+$/.test(base);
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
 const p=await b.newPage({hasTouch:true,timezoneId:'Asia/Kolkata',viewport:{width:1280,height:800}});
 p.setDefaultTimeout(8000);
 if(real){
  const {PW,login,ok,call}=require('../e2e/seed.js');
  const ctx=ok(await call(await login('op.mc'),'GET','/api/register/context'),'synthetic').context;
  assert(ctx.synthetic&&ctx.confirmedRules);
  await p.goto(base+'/register/');await p.fill('#user','op.mc');await p.fill('#pass',PW);await p.click('#loginForm button[type=submit]');
 }else{
  const url='http://127.0.0.1:5198/';
  await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.resolve(base),contentType:'text/html'}):r.abort());
  await p.goto(url);await p.check('[name=station][value="MC-LINE"]');await p.check('[name=shift][value=S1]');
  await p.click('#app form button[type=submit]');
 }
 await p.click('#new-Rejection');
 const panel=p.locator('.steps137'), at=()=>panel.getAttribute('data-step');
 for(let n=0;n<10&&await at()!=='castingDate';n++){
  const key=await at(),grid=p.locator('.grid137 button:enabled');
  if(real&&key==='modelId')assert(await grid.count()>=38);
  await (key==='category'?grid.filter({hasText:/Machining defect/}):grid).first().press('Enter');
 }
 assert.equal(await at(),'castingDate');
 const read=()=>p.locator('.days137 button').first().getAttribute('aria-label');
 const months=new Set([await read()]);
 for(let i=0;i<4;i++){
  await p.getByRole('button',{name:'Previous month',exact:true}).tap();months.add(await read());await p.waitForTimeout(300);
 }
 console.log('month advances',months.size-1);
 for(let i=0;i<4;i++){
  const next=p.getByRole('button',{name:'Next month',exact:true});if(await next.isEnabled())await next.press('Enter');
 }
 await p.locator('.days137 button:enabled').last().press('Enter');
 for(const key of ['castingDate','review']){
  assert.equal(await at(),key);
  for(const [width,height] of [[1280,800],[800,1280]]){
   await p.setViewportSize({width,height});
   const report=await p.evaluate(()=>({excess:document.documentElement.scrollHeight-innerHeight,
    elements:[...document.querySelectorAll('body>*,#app>*,.guided137>*,.steps137>*')].filter(x=>x.offsetHeight)
     .map(x=>[x.id||x.className||x.tagName,x.offsetHeight]),
    min:Math.min(...[...document.querySelectorAll('.steps137 button')].filter(x=>x.offsetHeight).map(x=>x.offsetHeight))}));
   console.log(key,width,JSON.stringify(report));assert(report.min>=48);
  }
  if(key==='castingDate')await p.locator('.shift138 button').first().press('Enter');
 }
 assert.equal(months.size,5);
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
