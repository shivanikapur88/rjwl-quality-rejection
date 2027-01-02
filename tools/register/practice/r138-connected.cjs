// Local, disposable confirmed-profile server only. Re-read each receipt from SQL through the API.
const {chromium}=require('playwright'),assert=require('node:assert/strict');
const {call,login,ok,ADMIN,PW}=require('../e2e/seed.js');
const {step,choose,remember}=require('./steps138.cjs');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
(async()=>{
 const admin=await login(ADMIN.username,ADMIN.password);
 const shops=ok(await call(admin,'GET','/api/shops'),'shops');
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
 for(const [station,user,shop,w,h,lang] of [
   ['GDC-CAST','op.gdc',null,800,1280,'en'],['MC-LINE','op.mc',null,1280,800,'hi'],
   ['PO-INSP','op.po','GDC',390,844,'en'],['PT-INSP','op.pt','PRE',800,1280,'hi'],['FI-INSP','op.fi','FINAL',390,844,'en']]){
  if(shop){
   const created=await call(admin,'POST','/api/admin/users',{employeeCode:'SYN138'+shop,username:user,displayName:'Synthetic '+shop,
      role:'QualityInspector',password:PW,shopIds:[shops.find(x=>x.shopCode===shop).id]});
   assert.ok([200,201,204,409].includes(created.status),String(created.status));
   const id=ok(await call(admin,'GET','/api/admin/users'),'users').find(x=>x.username===user).id;
   assert.equal((await call(admin,'PUT','/api/register/admin/users/'+id+'/stations',[station])).status,204);
  }
  const maker=await login(user);
  const {context,calendar}=ok(await call(maker,'GET','/api/register/context'),'context');
  assert(context.synthetic&&context.confirmedRules);
  const p=await browser.newPage({hasTouch:true,viewport:{width:w,height:h},timezoneId:'Asia/Kolkata'});
  p.setDefaultTimeout(8000);
  await p.addInitScript(l=>localStorage.setItem('qr.register.lang',l),lang);
  await p.goto(base+'/register/');await p.fill('#user',user);await p.fill('#pass',PW);
  await p.click('#loginForm button[type=submit]');
  if(!context.openShift){
   await p.check('[name=station][value="'+station+'"]');await p.check('[name=shift][value="'+calendar.currentShift+'"]');
   await p.click('#app form button[type=submit]');
  }
  await p.locator('.shiftWork').waitFor();
  const categories=station==='MC-LINE'?['MR','Setting','CRAM']:station==='GDC-CAST'?['Casting','WarmUp']:[''];
  const posted=[];
  p.on('request',r=>{if(r.method()==='POST'&&r.url().endsWith('/submissions'))posted.push(r.postDataJSON());});
  for(const category of [...categories,null]){
   const kind=category===null?'Rework':'Rejection';
   await p.click('#new-'+kind);await p.locator('.guided137').waitFor();
   for(let wheel=0;wheel<2;wheel++){
    let presses=wheel?0:1;
    if(wheel){
     assert.equal(await p.inputValue('[name=castingDate]'),'');
     assert.equal(await p.locator('[name=castingShift]:checked,[name=dieId]:checked,[name=defect]:checked').count(),0);
     assert.ok(['defect','modelId'].includes(await step(p)));
    }
    for(let i=0;i<12;i++){
     const key=await step(p);if(key==='review')break;
     if(key==='castingDate')await p.locator('.pairs138 button').filter({hasText:calendar.currentShift}).first().click();
     else if(key==='machineId'&&wheel===0){
       await p.waitForFunction(()=>!document.querySelector("[data-settling]"));
       const machine=p.locator('.grid137 button').first();
       await machine.scrollIntoViewIfNeeded();const rect=await machine.boundingBox(), x=rect.x+rect.width/2,y=rect.y+rect.height/2;
       await p.touchscreen.tap(x,y);const after=await step(p);
       assert.notEqual(after,key);await p.waitForTimeout(150);await p.touchscreen.tap(x,y);
       assert.equal(await step(p),after);remember(p,x,y);
     }else await choose(p,key,key==='category'?category:null);
     presses++;
    }
    assert.equal(await step(p),'review');
    const save=p.locator('.guided137 button.btn.primary:visible').last();
    const request=p.waitForResponse(r=>r.request().method()==='POST'&&r.url().endsWith('/submissions'));
    await save.dblclick();const reply=await request;
    assert.equal(reply.status(),201,station+' '+kind+' '+reply.status());
    const sent=reply.request().postDataJSON();
    const read=ok(await call(maker,'GET','/api/register/submissions/'+sent.submissionId),'read back').submission;
    const stored=read.versions.at(-1).payload;
    assert.equal(read.status,'Submitted');assert.equal(read.kind,kind);
    for(const name of ['category','machineId','castingCell','modelId','dieId','defect','reworkOperation','castingDate','castingShift'])
      assert.equal(stored[name]??null,sent.payload[name]??null,name);
    if(category)assert.equal(stored.category,category);
    assert.equal(kind==='Rework'?stored.operations:stored.quantity,1);
    assert.ok(stored.castingDate&&stored.castingShift&&stored.dieId&&stored.modelId);
    assert.equal(posted.filter(r=>r.submissionId===sent.submissionId).length,1);
    await p.locator('.guided137 .note.ok').waitFor();
    console.log('PASS: guided SQL',station,category||kind,lang,w,'wheel',wheel+1,'presses',presses+1);
   }
   await p.locator('.support button').first().click();
   await p.locator('.shiftWork').waitFor();
  }
  assert.equal(posted.length,(categories.length+1)*2);await p.close();
 }
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
