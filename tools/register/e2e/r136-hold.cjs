// Only the loopback seed created by r132-assisted.sh. No device or production connection.
const {chromium}=require('playwright'), assert=require('node:assert/strict'), fs=require('node:fs');
const [,,base,seedFile]=process.argv, seed=JSON.parse(fs.readFileSync(seedFile));
const {PW,login}=require('./seed.js');
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
 for(const hi of [false,true]){
 const ctx=await b.newContext({timezoneId:'Asia/Kolkata',viewport:{width:390,height:900}});
 const p=await ctx.newPage(); p.setDefaultTimeout(8000);
 const click=(en,hn)=>p.getByRole('button',{name:hi?hn:en,exact:true}).first().click();
 await p.goto(base+'/register/');
 await p.fill('#user','op.mc');await p.fill('#pass',PW);await Promise.all([p.waitForResponse(r=>r.url().endsWith('/context')),p.click('#loginForm button[type=submit]')]);
 await p.waitForSelector('[name=station],.shiftWork');
 if(await p.locator('[name=station]').count()){
  await p.check('[name=station][value=MC-LINE]');
  await p.check('[name=shift][value='+seed.shift+']');
  await p.click('#app form button[type=submit]');
 }
 await p.waitForSelector('.shiftWork');
 if(hi)await p.click('#lang');
 const tag='SYN-'+Date.now();
 await p.click('#new-Rejection');
 const {choose}=require('../practice/steps138.cjs');
 await choose(p,'machineId',seed.machines['SYN-M1']);
 await choose(p,'category','MR');await choose(p,'defect');await choose(p,'modelId');
 await p.waitForFunction(()=>!document.querySelector("[data-settling]"));
 await p.locator('.steps137[data-step=dieId] > div:last-child > button').last().click();
 await p.fill('#holdTag',tag);
 await p.selectOption('#holdModel',{index:1});
 const [report]=await Promise.all([p.waitForResponse(r=>r.request().method()==='POST'&&r.url().endsWith('/issues')),p.click('#dlgOk')]);
 assert.ok(report.ok(),String(report.status()));
 const issue=await report.json();
 assert.equal(issue.machine,'SYN-M1');
 await click('Back to Shift','शिफ्ट पर वापस जाएँ');
 const token=await login('qm.a');
 const confirmation=await p.request.post(base+'/api/register/issues/'+issue.id+'/resolve',
  {headers:{Authorization:'Bearer '+token},data:{modelId:issue.modelId,cavity:'S1'}});
 assert.ok(confirmation.ok(),String(confirmation.status())+' '+(await confirmation.json()).code);
 async function prepare(){
  await click('Alerts','सूचनाएँ');
  await p.locator('.issueRow').first().waitFor();
  await p.locator(".issueRow").filter({hasText:tag}).getByRole('button',{name:hi?'होल्ड का विवरण तैयार करें':'Prepare HOLD details'}).click();
 }
 await prepare();await p.click('#dlgCancel');await p.waitForSelector('.shiftWork');
 assert.equal(await p.locator('form [name=holdTag]').count(),0);
 // Intercept only the recheck to model another person's change while the
 // dialog is open. The final preparation and submission use the unmodified API.
 if(!hi)for(const change of ['machine','released','booked','person','closed']){
   await prepare();
   const endpoint=['released','booked'].includes(change)?'issues':'context';
   const pattern='**/api/register/'+endpoint;
   let intercepted=false;
   const alter=async route=>{
     const res=await route.fetch(), data=await res.json();
     if(endpoint==='issues'){
       const current=data.find(r=>r.id===issue.id);
       if(change==='released')current.finishedAt=new Date().toISOString();
       else current.bookingId=require('node:crypto').randomUUID();
     }else if(change==='machine')data.context.openShift.machineIds=[];
     else if(change==='person')data.context.userId+=1;
     else data.context.openShift=null;
     intercepted=true;
     await route.fulfill({response:res,json:data});
   };
   await p.route(pattern,alter,{times:1});
   await p.evaluate(()=>document.querySelector('#toast').hidden=true);
   await p.click('#dlgOk');
   await p.locator('#toast').filter({hasText:change==='machine'?/Machine unavailable/:/HOLD details changed/}).waitFor();
   assert.ok(intercepted);
   assert.equal(await p.locator('form [name=holdTag]').count(),0);
   if(change==='person'||change==='closed'){
     await p.reload();
     await p.waitForSelector('.shiftWork');
   }
 }
 // Keep another tablet on the live confirmation while the first books.
 const peer=await b.newPage({timezoneId:'Asia/Kolkata',viewport:{width:800,height:1280}});
 peer.setDefaultTimeout(8000);
 await peer.goto(base+'/register/');
 await peer.fill('#user','op.mc');await peer.fill('#pass',PW);
 await peer.click('#loginForm button[type=submit]');
 await peer.locator('.shiftWork').waitFor();
 await peer.getByRole('button',{name:'Alerts',exact:true}).first().click();
 await peer.locator('.issueRow').filter({hasText:tag}).getByRole('button',{name:'Prepare HOLD details'}).click();
 await peer.locator('#dlgOk').waitFor();
 if(hi)await peer.context().setOffline(true);
 await prepare();await p.click('#dlgOk');
 assert.equal(await p.inputValue('form [name=holdTag]'),tag);
 assert.equal(Number(await p.inputValue('[name=machineId]:checked')),seed.machines['SYN-M1']);
 assert.match(await p.locator('#app form').innerText(),/S1/);
 await p.check('[name=category][value=MR]');
 await p.selectOption('[name=modelId]',String(issue.modelId));
 await p.check('[name=dieId][value="1"]');
 await p.locator('[name=defect]').first().check();
 await p.fill('[name=castingDate]',seed.day);await p.check('[name=castingShift][value='+seed.shift+']');
 if(process.env.R136_SHOTS)await p.screenshot({path:process.env.R136_SHOTS+'/hold-'+(hi?'hi':'en')+'.png'});
 const [stored]=await Promise.all([p.waitForResponse(r=>r.request().method()==='POST'&&r.url().endsWith('/submissions')),
 p.locator('#app form button[type=submit]').first().click()]);
 assert.equal(stored.status(),201,(await stored.json()).code);
 const entry=stored.request().postDataJSON();
 assert.equal(entry.payload.holdTag,tag);
 const headers={Authorization:'Bearer '+await login('op.mc')};
 const read=await p.request.get(base+'/api/register/submissions/'+entry.submissionId,{headers});
 assert.equal((await read.json()).submission.versions[0].payload.holdTag,tag);
 const after=await p.request.get(base+'/api/register/issues',{headers});
 assert.equal((await after.json()).find(r=>r.id===issue.id)?.bookingState,'waiting');
 await p.locator('.shiftWork').waitFor();await click('Alerts','सूचनाएँ');
 const held=p.locator('.issueRow').filter({hasText:tag});
 await held.getByText(hi?'बुकिंग मंज़ूरी के इंतज़ार में है।':'Booking awaiting approval.').waitFor();
 assert.equal(await held.getByRole('button',{name:hi?'होल्ड का विवरण तैयार करें':'Prepare HOLD details'}).count(),0);
 if(hi)await peer.context().setOffline(false);
 await peer.click('#dlgOk');
 await peer.locator('#toast').filter({hasText:/HOLD details changed/}).waitFor();
 assert.equal(await peer.locator('form [name=holdTag]').count(),0);
 await peer.close();
 const twice=await p.request.post(base+'/api/register/submissions',{headers,data:{...entry,submissionId:require('node:crypto').randomUUID()}});
 assert.equal(twice.status(),409);
 assert.match((await twice.json()).code,/hold/);
 console.log('PASS R136 HOLD cancel, prepare, store, read and duplicate refusal '+(hi?'hi':'en'));
 await ctx.close();
 }
 }finally{await b.close();}
})().catch(e=>{console.error(e.stack);process.exitCode=1;});
