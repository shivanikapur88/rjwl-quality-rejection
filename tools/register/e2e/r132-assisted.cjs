// Connected regression. Synthetic, freshly seeded API only. Run with the four arguments in R132_REVIEW.md.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),fs=require('fs');
const [,,base,seedF,dailyF,snap]=process.argv; assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
const {PW}=require(process.env.SEED_JS || './seed.js'); const seed=JSON.parse(fs.readFileSync(seedF)), daily=JSON.parse(fs.readFileSync(dailyF)).assignments, M=seed.machines;
const now=(s=0)=>new Date(Date.now()+s*1000).toISOString(); const sleep=ms=>new Promise(r=>setTimeout(r,ms));
const row=(machineId,actual,age,more={})=>({machineId,modelId:1,actual,at:now(-age),shift:seed.shift,day:seed.day,source:'VMC',run:'RUN-1',cell:null,dieId:null,customer:'SYN-CUSTOMER',...more});
const rows=(...r)=>{fs.writeFileSync(snap+'.tmp',JSON.stringify(r));fs.renameSync(snap+'.tmp',snap);};
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 async function open(login,station,w=800){
  const ctx=await b.newContext({timezoneId:'Asia/Kolkata',viewport:{width:w,height:1200}}); const p=await ctx.newPage(); p.setDefaultTimeout(8000); p.errors=[]; p.on('pageerror',e=>p.errors.push(e.message));
  await p.goto(base+'/register/');await p.fill('#user',login);await p.fill('#pass',PW);await Promise.all([p.waitForResponse(r=>r.url().includes("/context")),p.click("#loginForm button[type=submit]")]);
  await p.waitForSelector('[name=station],.shiftWork');
  if(await p.locator('[name=station]').count()){await p.check('[name=station][value='+station+']');if(await p.locator('[name=shift]').count())await p.check('[name=shift][value='+seed.shift+']');const [started]=await Promise.all([
    p.waitForResponse(r=>r.url().endsWith('/shift/start')),
    p.locator('#app form button[type=submit]').first().click()]);
    assert.ok(started.ok());
    await p.getByText('Shift started.',{exact:true}).first().waitFor();
  }
  await p.waitForSelector('.shiftWork'); p.ctx=ctx; return p;
 }
 async function open2(login){const ctx=await b.newContext({timezoneId:'Asia/Kolkata',viewport:{width:800,height:1200}});const p=await ctx.newPage();p.setDefaultTimeout(15000);await p.goto(base+'/register/');await p.fill('#user',login);await p.fill('#pass',PW);await Promise.all([p.waitForResponse(r=>r.url().includes("/context")),p.click("#loginForm button[type=submit]")]);await p.waitForSelector('#signout:visible');await sleep(1500);p.ctx=ctx;return p;}
 const form=p=>p.locator('#app form').first();
 const guidedSave=async p=>{
   await p.locator('.guided137 button.btn.primary:visible').last().click();
   await p.waitForSelector('.guided137 .note.ok');
   await p.getByRole('button',{name:'Back',exact:true}).first().click();
 };
 const {choose:stepPick,finish}=require('../practice/steps138.cjs');
 const save=async p=>{if(await p.locator('.guided137').count())return guidedSave(p);await form(p).locator('button[type=submit]').first().click();await sleep(700);if(await p.locator('#dlgOk').isVisible()){const t=(await p.locator('dialog[open]').innerText().catch(()=>'')).replace(/\s+/g,' ');await p.click('#dlgOk');return 'dialog: '+t.slice(0,200);}return '';};
 const kind=async(p,k)=>{await p.click('#new-'+k);};
 assert.equal(daily.filter(a=>a.cell==='SYN-2').length,1);
 const failures=[];
 async function scenario(name,f){
   try{
     await f();
     if(process.env.R133_SHOTS && b.contexts().length)await b.contexts()[0].pages()[0].screenshot({path:process.env.R133_SHOTS+'/'+name.split(' ')[0]+'.png'});
     console.log('PASS',name);
   }
   catch(e){failures.push(name);console.error('FAIL',name,e.message.slice(0,180));}
   finally{for(const c of b.contexts()) await c.close();}
 }
 const choose=async(p,id)=>p.check('[name=machineId][value="'+id+'"]');
 const g=M['SYN-G2'];
 const cast=(dieId,actual=150)=>row(g,actual,1,{source:'GDC',cell:'SYN-2',dieId});
 const output=async p=>p.getByText('Shift output').first().waitFor();
 let assisted;
 const dispatch=async(p,press=save)=>{
   const [result]=await Promise.all([
     p.waitForResponse(r=>r.request().method()==='POST'&&r.url().endsWith('/submissions')),press(p)]);
   assert.ok(result.request().postDataJSON().payload.selectionTrace.proof);
   assert.ok(!(await result.text()).includes(result.request().postDataJSON().payload.selectionTrace.proof));
   assert.equal(result.status(),201);
   assisted??=result.request().postDataJSON();
   if(await p.locator('.guided137').count()){
     await p.locator('.guided137 .note.ok').filter({hasText:'Sent for verification.'}).waitFor();
     assert.doesNotMatch(await p.locator('#app').innerText(),/NOT saved|Compare with the register/);
     return;
   }
   await p.locator('#toast').filter({hasText:'Sent for verification.'}).waitFor();
   await p.waitForSelector('.shiftWork');
   await p.waitForFunction(()=>document.querySelector('#maker131')&&!document.body.innerText.includes('Sending…'));
   assert.doesNotMatch(await p.locator('#app').innerText(),/NOT saved|Compare with the register/);
 };
 await scenario('R134 tool and mapping evidence',async()=>{
   const p=await open('op.gdc','GDC-CAST');
   rows({...cast(2),origin:'Monitor',physicalTool:'TOOL-42',mappingRevision:'Rev-A',run:'c'.repeat(64)});
   await kind(p,'Production');await choose(p,g);await output(p);
   await p.getByText(/Physical die TOOL-42/).first().waitFor();
   assert.equal(await p.inputValue('[name=produced]'),'');
   await p.getByText('Use displayed count').click();
   assert.equal(await p.inputValue('[name=produced]'),'150');
   rows({...cast(2),origin:'Monitor',physicalTool:'TOOL-43',mappingRevision:'Rev-B',run:'d'.repeat(64)});
   await save(p);
   await p.getByText(/Run changed or unavailable/).first().waitFor();
   assert.equal(await p.inputValue('[name=produced]'),'');
 });
 await scenario('M11 scan and use',async()=>{
   const p=await open('op.mc','MC-LINE'); rows(row(M['SYN-M1'],200,1));
   await kind(p,'Production');await p.getByText('Machine QR label').first().click();
   const t=p.getByPlaceholder('Machine QR label');await t.fill('RJWLQR:M:'+M['SYN-M1']);await t.press('Enter');
   await output(p);assert.ok(await p.evaluate(()=>!!document.activeElement.closest('form')));
   await p.getByText('Use displayed count').click();assert.equal(await p.evaluate(()=>document.activeElement.name),'produced');
 });
 // Hold the real confirmation open, then invalidate the source independently.
 for(const fault of ['expired','otherRun','offline']){
  await scenario('R138 confirmation '+fault,async()=>{
   const p=await open('op.mc','MC-LINE'),id=M['SYN-M1'];
   rows(row(id,200,1));
   await kind(p,'Production');await choose(p,id);await output(p);
   await p.getByText('Use displayed count').click();
   await p.fill('[name=produced]','199');
   await p.fill('[name=remarks]','Synthetic manual count checked');
   let writes=0;
   p.on('request',r=>{if(r.method()==='POST'&&r.url().endsWith('/submissions'))writes++;});
   await form(p).locator('button[type=submit]').first().click();
   await p.locator('#dlg[open]').waitFor();
   if(fault==='expired')rows(row(id,200,302));
   if(fault==='otherRun')rows({...row(id,200,0),run:'OTHER'});
   if(fault==='offline')await p.route('**/production-preview?*',r=>r.abort());
   await p.click('#dlgOk');
   await p.locator('#entryError:visible').filter({hasText:/Reading expired or unavailable/}).waitFor();
   assert.equal(await p.inputValue('[name=produced]'),'199');
   assert.equal(writes,0);
  });
 }
 await scenario('M12 both cavities',async()=>{
   const p=await open('op.gdc','GDC-CAST');rows(cast(1));await kind(p,'Rejection');
   await stepPick(p,'castingCell','SYN-2');await stepPick(p,'machineId',g);await p.getByText('Published allocation:').waitFor();await stepPick(p,'category','Casting');
   const note=await p.getByText('Published allocation:').innerText();
   assert.match(note,/S2.*S1/);
 });
 await scenario('H1 H3 M7 assisted rejection then repeat',async()=>{
   const p=await open('op.gdc','GDC-CAST');rows(cast(2));
   let n=0;const act=async f=>{await f();n++};
   await act(()=>kind(p,'Rejection'));
   rows({...cast(2),origin:'Monitor',physicalTool:'TOOL-42',mappingRevision:'Rev-A',run:'c'.repeat(64)});
   await act(()=>stepPick(p,'castingCell','SYN-2'));await act(()=>stepPick(p,'machineId',g));await output(p);
   await act(()=>stepPick(p,'category','Casting'));
   const wheel=async()=>{
    await act(()=>p.locator('.grid137 button').nth(3).click());
    for(const key of ['modelId','dieId'])await act(()=>stepPick(p,key));
    assert.equal(await p.inputValue('[name=castingDate]'),'');assert.equal(await p.locator('[name=castingShift]:checked').count(),0);
    await act(()=>p.locator('.pairs138 button').filter({hasText:seed.shift}).first().click());
    await act(()=>p.locator('.guided137 button.btn.primary:visible').last().click());
   };
   await dispatch(p,wheel);console.log('Maker GDC actions',n);
   assert.equal(assisted.payload.selectionTrace.physicalTool,'TOOL-42');
   assert.equal(assisted.payload.selectionTrace.runRef,'c'.repeat(64));
   const repeat=p.getByRole('button',{name:/^repeat last entry$/i});
   assert.equal(await repeat.count(),0);
   const first=await open('op.gdc','GDC-CAST');await first.waitForFunction(()=>document.querySelector('#maker131 strong')?.textContent==='1');
   assert.match(await first.locator('#maker131').innerText(),/Rejected wheels\s+1/);await first.ctx.close();
   n=0;await output(p);await dispatch(p,wheel);console.log('Next wheel actions',n);
   await p.getByRole('button',{name:'Back',exact:true}).first().click();
   await p.waitForFunction(()=>document.querySelector('#maker131 strong')?.textContent==='2');
   assert.match(await p.locator('#maker131').innerText(),/Rejected wheels\s+2/);
 });
 await scenario('H1 H3 moving count and Close',async()=>{
   const p=await open('op.gdc','GDC-CAST');rows(cast(2));await kind(p,'Production');await choose(p,g);
   await p.getByText('Use displayed count').click();rows(cast(2,151));
   await dispatch(p,async page=>{
     const running=await form(page).getByText(/Running count\. Shift ends at/).count();
     await form(page).locator('button[type=submit]').first().click();
     if(running){
       const question=page.locator('#dlg[open]');
       await question.waitFor();
       assert.match(await question.innerText(),/^Save 150 Wheels Before Shift End[?]/);
       await page.click('#dlgOk');
     }
   });
   assert.match(await p.locator('#app').innerText(),/150/);
   await p.getByRole('button',{name:/Hand over \/ close my shift/}).first().click();
   const close=p.getByRole('button',{name:'Close my shift',exact:true}).first();await close.waitFor();assert.ok(await close.isEnabled());
   await close.click();
   const [answer]=await Promise.all([p.waitForResponse(r=>r.url().endsWith('/shifts/close')),p.click('#dlgOk')]);
   assert.ok(answer.ok());
 });
 await scenario('M7 M9 M10 verification queue',async()=>{
   const q=await open2('qm.b');await q.getByRole('button',{name:/^To verify/}).first().click();await q.waitForSelector('#verification131');
   const v=q.locator('#verification131');const panel=v.locator('details').last();
   await panel.locator('summary').click();
   const rows=v.locator('article').filter({has:q.locator('input[type=checkbox]')});
   await rows.nth(1).waitFor();
   await rows.first().getByRole('button',{name:/Hold for review/}).click();
   await rows.nth(1).getByRole('button',{name:/Review booking/}).click();
   const reopen=!await panel.evaluate(e=>e.open);
   if(reopen)await panel.locator('summary').click();
   assert.ok(await rows.first().locator('input').isDisabled());
   const labels=await v.locator('article :is(button,input)').evaluateAll(xs=>xs.map(x=>x.getAttribute('aria-label')));
   assert.ok(labels.every(Boolean));assert.equal(new Set(labels).size,labels.length);
   console.log('Verifier actions to inspect one and pause another, from signed-in home',4+Number(reopen));
   let actions=0;
   const click=async control=>{await control.click();actions++};
   await click(rows.first().getByRole('button',{name:/Resume review/}));
   await click(v.getByRole('button',{name:'Select eligible rejections'}));
   assert.equal(await rows.locator('input:checked').count(),2);
   await click(v.getByRole('button',{name:'Forward for approval',exact:true}));
   assert.ok(labels.every(x=>!/[0-9a-f]{8}-[0-9a-f-]{27}/i.test(x)&&x.split(' · ').length>4));
   const [forwarded]=await Promise.all([q.waitForResponse(r=>r.url().endsWith('/decisions/group')&&r.request().method()==='POST'),click(q.locator('#dlgOk'))]);
   assert.ok(forwarded.ok());assert.ok((await forwarded.text()).includes(assisted.submissionId));
   console.log('Verifier forward batch from open queue',actions);
   assert.equal(actions,4);
 });
 // Exercise the same API and identity as the signed-in page, without saving tokens in evidence.
 const {login}=require('./seed.js');
 async function post(p,user,path,data){
   const res=await p.request.post(base+'/api/register/'+path,{headers:{Authorization:'Bearer '+await login(user)},data});
   const body=await res.json();
   assert.ok(res.ok(),path+' '+res.status()+' '+body.code);
   return body;
 }
 await scenario('N1 approve and reverse assisted booking',async()=>{
   const q=await open2('qm.a');
   const id=assisted.submissionId;
   await post(q,'pqm','submissions/'+id+'/decision',{version:1,decision:'Approve'});
   const reversal={submissionId:require('crypto').randomUUID(),kind:'Rejection',
     productionDate:assisted.productionDate,shiftCode:assisted.shiftCode,stationCode:assisted.stationCode,
     amendsSubmissionId:id,payload:{...assisted.payload,selectionTrace:null},isReversal:true,reason:'duplicate'};
   const rev=await post(q,'qm.a','submissions',reversal);
   const receipt=body=>post(q,'qm.a','submissions/reversal-receipt',body);
   assert.equal((await receipt(reversal)).matches,true);
   assert.equal((await receipt({...reversal,reason:'different'})).matches,false);
   assert.ok(!JSON.stringify(rev).includes('"proof":"'));
 });
 async function mc(p){
   rows();
   await kind(p,'Rejection');
   await p.locator('.steps137 .scan132 summary').click();
   const t=p.locator('.steps137 .scan132 input');await t.fill('RJWLQR:M:'+M['SYN-M1']);await t.press('Enter');
   await p.waitForFunction(()=>document.querySelector('[name=machineId]:checked'));
   await stepPick(p,'category','MR');await finish(p);
 }
 const posted=p=>p.waitForResponse(r=>r.request().method()==='POST'&&r.url().endsWith('/submissions'));
 await scenario('N2 correct scanned cavity without a reading',async()=>{
   const p=await open('op.mc','MC-LINE');await mc(p);
   const other=Number(await p.locator('[name=dieId]').nth(1).getAttribute('value'));
   const [r]=await Promise.all([posted(p),save(p)]);
   const entry=r.request().postDataJSON();
   assert.equal(r.status(),201);assert.equal(entry.payload.selectionTrace.method,'qr');assert.ok(!entry.payload.selectionTrace.source);
   const fixed=await post(p,'op.mc','submissions/'+entry.submissionId+'/versions',
     {expectedVersion:1,note:'checked',payload:{...entry.payload,selectionTrace:null,dieId:other}});
   assert.ok(JSON.stringify(fixed).includes('"dieId":'+other));
 });
 await scenario('N9 receipt during a press opens the form once',async()=>{
   const p=await open('op.mc','MC-LINE');await mc(p);
   let release,ready;
   const paused=new Promise(resolve=>ready=resolve);
   const gate=new Promise(resolve=>release=resolve);
   await p.route('**/api/register/submissions',async r=>{
     if(r.request().method()!=='POST')return r.continue();
     const response=await r.fetch();ready();await gate;await r.fulfill({response});
   });
   await save(p);
   await Promise.race([paused,sleep(8000).then(()=>{throw Error('no receipt')})]);
   const button=p.locator('#new-Rejection');await button.waitFor();
   await p.evaluate(()=>{window.presses=0;document.addEventListener('click',e=>{if(e.target.closest('#new-Rejection'))window.presses++;});});
   await button.scrollIntoViewIfNeeded();const rect=await button.boundingBox();await p.mouse.move(rect.x+rect.width/2,rect.y+rect.height/2);
   await p.mouse.down();release();
   await p.locator('#toast').filter({hasText:'Sent for verification.'}).waitFor();
   await sleep(700);await p.mouse.up();
   assert.equal(await p.evaluate(()=>window.presses),1);
   await p.waitForSelector(".steps137[data-step=machineId]");await stepPick(p,"machineId");await p.waitForSelector(".grid137 [data-value=MR]");
 });
 await scenario('N4 real expiry kept at handover',async()=>{
   const p=await open('op.mc','MC-LINE');await mc(p);
   await p.route('**/api/register/submissions',async route=>{
     if(route.request().method()!=='POST')return route.continue();
     const data=route.request().postDataJSON();
     data.queued=true; data.savedAtUtc=now(-172850);data.payload.deviceCapturedAt=data.savedAtUtc;
     return route.continue({postData:JSON.stringify(data)});
   });
   const [r]=await Promise.all([posted(p),save(p)]);
   assert.equal((await r.json()).code,'offline_expired');
   const id=r.request().postDataJSON().submissionId;
   await p.getByText(/Expired entries stay/).first().waitFor();
   const number=p.locator(`#app code[data-id="${id}"]`);
   assert.equal(await number.innerText(),'…'+id.slice(-8));
   await number.locator('..').getByRole('button',{name:'Show the whole number',exact:true}).click();
   assert.equal(await number.innerText(),id);
   assert.ok((await p.locator('#app').textContent()).includes(id));
   await p.emulateMedia({media:'print'});assert.equal(await p.locator('button:visible').count(),0);await p.emulateMedia({media:'screen'});
   // Use a copy of the actual expired record with a different ID and earlier day.
   const prior=await p.evaluate(id=>new Promise((resolve,reject)=>{
     const req=indexedDB.open('qr-register');req.onerror=()=>reject(req.error);
     req.onsuccess=()=>{
       const db=req.result,tx=db.transaction('outbox','readwrite'),store=tx.objectStore('outbox');
       const q=store.get(id),older=crypto.randomUUID();
       q.onsuccess=()=>{
         const date=new Date(q.result.productionDate);
         date.setUTCDate(date.getUTCDate()-1);
         store.add({...q.result,id:older,productionDate:date.toISOString().slice(0,10)});
       };
       tx.oncomplete=()=>{db.close();resolve(older);};
       tx.onabort=()=>reject(tx.error);
     };
   }),id);
   async function expiryNumbers(scope){
     for(const entry of [id,prior]){
       const code=p.locator(scope+' code[data-id="'+entry+'"]');
       await code.waitFor();
       assert.equal(await code.innerText(),'…'+entry.slice(-8));
       await code.locator('..').getByRole('button',{name:'Show the whole number',exact:true}).click();
       assert.equal(await code.innerText(),entry);
     }
   }
   await p.getByRole('button',{name:/Hand over \/ close my shift/}).first().click();
   const close=p.getByRole('button',{name:'Close my shift',exact:true}).first();await close.waitFor();assert.ok(await close.isEnabled());
   await expiryNumbers('#expired135');
   assert.ok(await close.isEnabled());
   await close.click();
   const [answer]=await Promise.all([p.waitForResponse(r=>r.url().endsWith('/shifts/close')),p.click('#dlgOk')]);
   assert.ok(answer.ok());
   const stored=await p.evaluate(id=>new Promise((resolve,reject)=>{
     const request=indexedDB.open('qr-register');request.onerror=reject;
     request.onsuccess=()=>{const db=request.result,q=db.transaction('outbox').objectStore('outbox').get(id);
       q.onsuccess=()=>{db.close();resolve(q.result?.code);};q.onerror=reject;};
   }),id);
   assert.equal(stored,'offline_expired');
   await p.waitForSelector('[name=station]');
   await expiryNumbers('#supportCount');
   await p.click('#signout');
   await expiryNumbers('#dlgBody');
   await p.click('#dlgCancel');
   await p.click('#about');
   const counts=p.locator('#dlgBody tr');
   assert.match(await counts.filter({hasText:'Waiting to be sent'}).innerText(),/0 yours .*0 of other people/);
   assert.match(await counts.filter({hasText:'Expired entries'}).innerText(),/2 yours .*0 of other people/);
   await p.click('#dlgOk');
   const twoLevel=(await p.locator('#supportCount').innerText()).includes('Section Incharge');
   await p.click('#lang');
   await p.locator('#supportCount').getByText(/समय सीमा पार/).first().waitFor();
   assert.ok((await p.locator('#supportCount').innerText()).includes(twoLevel?'सेक्शन इंचार्ज':'क्वालिटी मैनेजर'));
 });
 await b.close();assert.deepEqual(failures,[]);
})().catch(e=>{console.error(e.message);process.exit(1)});
