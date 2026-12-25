// Only for a fresh synthetic fixture on loopback with the confirmed profile.
//   node r128-identity.cjs BASE
// R128 (workstream 1) on a real server: another entry is stored under the number of the maker's own count just before it arrives. The server
// must refuse the count, the tablet must keep it as NOT saved with its own values, and nothing is sent again by itself.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const {PW,login:token}=require('../e2e/seed.js');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  const p=await browser.newPage({timezoneId:'Asia/Kolkata',viewport:{width:800,height:1280}}), errors=[], sent=[];
  p.setDefaultTimeout(45000); p.on('pageerror',e=>errors.push(e.message));
  const ask=async (path,body)=>{ const r=await fetch(base+'/api/register/submissions'+path,{method:body?'POST':'GET',headers:{Authorization:'Bearer '+mine,'Content-Type':'application/json'},body:body&&JSON.stringify(body)}); return {status:r.status,json:await r.json().catch(()=>null)}; };
  const mine=await token('op.mc');
  await p.route('**/api/register/submissions',async route=>{
   if(route.request().method()!=='POST')return route.continue();
   const body=route.request().postDataJSON(); sent.push(body);
   if(sent.length===1){const other=await ask('',{...body,payload:{...body.payload,produced:150}}); assert.equal(other.status,201,JSON.stringify(other.json));}
   await route.continue();
  });
  await p.goto(base+'/register/'); await p.fill('#user','op.mc'); await p.fill('#pass',PW);
  const wait=p.waitForResponse(r=>r.url().includes('/api/register/context')&&r.ok());
  await p.click('#loginForm button[type=submit]');
  const {context:c,calendar}=await (await wait).json(); assert(c.synthetic && c.confirmedRules);
  const send=()=>p.locator('#app form button[type=submit]').first().click();
  if(!c.openShift){await p.check('[name=station][value=MC-LINE]'); await p.check('[name=shift][value='+calendar.currentShift+']'); await send();}
  await p.locator('.shiftWork').waitFor();
  await p.getByRole('button',{name:'Production count',exact:true}).first().click();
  await p.locator('[name=machineId]').last().check();
  const model=p.locator('[name=modelId] option:not([value=""])').first(); await model.waitFor({state:'attached'}); await p.selectOption('[name=modelId]',await model.getAttribute('value'));
  await p.fill('[name=produced]','200');
  const answer=p.waitForResponse(r=>r.url().endsWith('/submissions')&&r.request().method()==='POST'); await send();
  const r=await answer; assert.equal(r.status(),409); assert.equal((await r.json()).code,'submission_id_reused');
  const id=sent[0].submissionId, said=()=>p.locator('#app').innerText();
  await p.getByText('NOT saved in the register',{exact:false}).first().waitFor();
  await p.reload(); await p.getByText('NOT saved in the register',{exact:false}).first().waitFor();
  await p.waitForTimeout(4000);
  assert.match(await said(),/\b200\b/,'the count the maker entered is still shown'); assert.equal(sent.length,1,'nothing was sent again by itself');
  const kept=await ask('/'+id); assert.equal(kept.status,200); assert.equal(kept.json.submission.versions[0].payload.produced,150,'the first entry stays as it was');
  assert.deepEqual(errors,[]);
  console.log('PASS a real 409: kept on the tablet as NOT saved, sent once, the stored entry unchanged');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
