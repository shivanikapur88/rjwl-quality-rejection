// End of the isolated walkthrough only. Synthetic model expansion, real choices and queue replay.
const {chromium}=require('playwright'),assert=require('node:assert/strict');
const {call,login,ok,ADMIN,PW}=require('../e2e/seed.js');
const {choose,finish}=require('./steps138.cjs');
const base=process.argv[2];assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
(async()=>{
 const maker=await login('op.mc');
 const {context}=ok(await call(maker,'GET','/api/register/context'),'context');
 assert(context.synthetic&&context.confirmedRules);
 const list=[];
 for(let i=1;i<=36;i++)for(let j=1;j<=(i===7?22:1);j++)list.push({model:'SYN-M'+String(i).padStart(2,'0'),cavity:'C'+j});
 ok(await call(await login(ADMIN.username,ADMIN.password),'POST','/api/register/admin/dies',list),'dies');
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
  const p=await browser.newPage({timezoneId:'Asia/Kolkata',viewport:{width:800,height:1280}});
  p.setDefaultTimeout(8000);
  await p.goto(base+'/register/');await p.fill('#user','op.mc');await p.fill('#pass',PW);
  await p.click('#loginForm button[type=submit]');await p.waitForSelector('.shiftWork');
  await p.click('#new-Rejection');await choose(p,'machineId');await choose(p,'category','MR');
  await choose(p,'defect');
  const buttons=p.locator('.grid137 button');
  assert.ok(await buttons.count()>=38);
  assert.equal(await buttons.count(),await p.locator('[name=modelId] option:not([value=""])').count());
  for(const [width,height] of [[800,1280],[1280,800]]){
   await p.setViewportSize({width,height});
   assert.ok(await buttons.evaluateAll(bs=>bs.every(b=>b.getBoundingClientRect().height>=48)));
   console.log('Matrix',width,await buttons.count(),'vertical excess',await p.locator('.steps137').evaluate(e=>Math.max(0,e.offsetHeight-innerHeight)));
  }
  await buttons.filter({hasText:'SYN-M07'}).click();assert.equal(await buttons.count(),22);
  await p.context().setOffline(true);
  const receipts=[];
  p.on('response',r=>{if(r.request().method()==='POST'&&r.url().endsWith('/submissions'))receipts.push(r);});
  for(let n=1;n<=3;n++){
   await finish(p);await p.fill('[name=remarks]','Synthetic queue '+n);
   await p.locator('.guided137 button.btn.primary:visible').last().click();
   await p.waitForSelector('.steps137[data-step=defect]');
   assert.equal(receipts.length,0);
  }
  await p.context().setOffline(false);
  const limit=Date.now()+8000;
  while(receipts.length<3&&Date.now()<limit)await p.waitForTimeout(50);
  assert.equal(receipts.length,3);
  const ids=new Set();
  for(const r of receipts){
   assert.equal(r.status(),201);
   const sent=r.request().postDataJSON();ids.add(sent.submissionId);
   const read=ok(await call(maker,'GET','/api/register/submissions/'+sent.submissionId),'stored');
   assert.equal(read.submission.versions[0].payload.remarks,sent.payload.remarks);
  }
  assert.equal(ids.size,3);console.log('PASS: full tablet model and cavity matrices, three offline receipts read back');
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
