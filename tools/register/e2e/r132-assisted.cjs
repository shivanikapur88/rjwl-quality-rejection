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
 const save=async p=>{await form(p).locator('button[type=submit]').first().click();await sleep(700);if(await p.locator('#dlgOk').isVisible()){const t=(await p.locator('dialog[open]').innerText().catch(()=>'')).replace(/\s+/g,' ');await p.click('#dlgOk');return 'dialog: '+t.slice(0,200);}return '';};
 const kind=async(p,k)=>{await p.click('#new-'+k);};
 assert.equal(daily.filter(a=>a.cell==='SYN-2').length,1);
 const failures=[];
 async function scenario(name,f){
   try{await f();console.log('PASS',name);}
   catch(e){failures.push(name);console.error('FAIL',name,e.message.slice(0,180));}
   finally{for(const c of b.contexts()) await c.close();}
 }
 const choose=async(p,id)=>p.check('[name=machineId][value="'+id+'"]');
 const g=M['SYN-G2'];
 const cast=(dieId,actual=150)=>row(g,actual,1,{source:'GDC',cell:'SYN-2',dieId});
 const output=async p=>p.getByText('Shift output').first().waitFor();
 const dispatch=async p=>{
   const [result]=await Promise.all([
     p.waitForResponse(r=>r.request().method()==='POST'&&r.url().endsWith('/submissions')),save(p)]);
   assert.ok(result.request().postDataJSON().payload.selectionTrace.proof);
   assert.ok(!(await result.text()).includes(result.request().postDataJSON().payload.selectionTrace.proof));
   assert.equal(result.status(),201);
   await p.locator('#toast').filter({hasText:'Sent for verification.'}).waitFor();
   await p.waitForSelector('.shiftWork');
   await p.waitForFunction(()=>document.querySelector('#maker131')&&!document.body.innerText.includes('Sending…'));
   assert.doesNotMatch(await p.locator('#app').innerText(),/NOT saved|Compare with the register/);
 };
 await scenario('M11 scan and use',async()=>{
   const p=await open('op.mc','MC-LINE'); rows(row(M['SYN-M1'],200,1));
   await kind(p,'Production');await p.getByText('Machine QR label').first().click();
   const t=p.getByPlaceholder('Machine QR label');await t.fill('RJWLQR:M:'+M['SYN-M1']);await t.press('Enter');
   await output(p);assert.ok(await p.evaluate(()=>!!document.activeElement.closest('form')));
   await p.getByText('Use displayed count').click();assert.equal(await p.evaluate(()=>document.activeElement.name),'produced');
 });
 await scenario('M12 both cavities',async()=>{
   const p=await open('op.gdc','GDC-CAST');rows(cast(1));await kind(p,'Rejection');
   await p.check('[name=category][value=Casting]');await choose(p,g);
   const note=await p.getByText('Published allocation:').innerText();
   assert.match(note,/S2.*S1/);
 });
 await scenario('H1 H3 M7 assisted rejection then repeat',async()=>{
   const p=await open('op.gdc','GDC-CAST');rows(cast(2));
   let n=0;const act=async f=>{await f();n++};
   await act(()=>kind(p,'Rejection'));await act(()=>p.check('[name=category][value=Casting]'));
   await act(()=>choose(p,g));await output(p);
   await act(()=>p.locator('[name=defect]').nth(3).check());
   const trace=async()=>{
     assert.equal(await p.inputValue('[name=castingDate]'),'');assert.equal(await p.locator('[name=castingShift]:checked').count(),0);
     await act(()=>p.fill('[name=castingDate]',seed.day));await act(()=>p.check('[name=castingShift][value='+seed.shift+']'));
   };
   await trace();await act(()=>dispatch(p));console.log('Maker GDC actions',n);
   const repeat=p.getByRole('button',{name:/^repeat last entry$/i});
   await repeat.waitFor();
   await p.waitForFunction(()=>document.querySelector('#maker131 strong')?.textContent==='1');
   assert.match(await p.locator('#maker131').innerText(),/Rejected wheels\s+1/);
   n=0;await act(()=>repeat.click());await act(()=>p.click('#dlgOk'));await output(p);await trace();
   if(!await p.locator('[name=dieId]:checked').count())await act(()=>p.locator('[name=dieId]').first().check());
   await act(()=>dispatch(p));console.log('Repeat actions',n);
   await p.waitForFunction(()=>document.querySelector('#maker131 strong')?.textContent==='2');
   assert.match(await p.locator('#maker131').innerText(),/Rejected wheels\s+2/);
 });
 await scenario('H1 H3 moving count and Close',async()=>{
   const p=await open('op.gdc','GDC-CAST');rows(cast(2));await kind(p,'Production');await choose(p,g);
   await p.getByText('Use displayed count').click();rows(cast(2,151));
   await dispatch(p);assert.match(await p.locator('#app').innerText(),/150/);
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
   await click(q.locator('#dlgOk'));
   console.log('Verifier forward batch from open queue',actions);
   assert.equal(actions,4);
 });
 await b.close();assert.deepEqual(failures,[]);
})().catch(e=>{console.error(e.message);process.exit(1)});
