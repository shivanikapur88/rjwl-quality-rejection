// Only for a freshly generated synthetic practice page. No real server or plant data.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),fs=require('fs');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
 for(const lang of ['en','hi']){
 const p=await browser.newPage({timezoneId:'Asia/Kolkata',viewport:{width:lang==='hi'?390:800,height:1060}});
 const errors=[];
 p.on('pageerror',e=>errors.push(e.message));
 p.on('dialog',d=>d.accept());
 p.setDefaultTimeout(32000);
 const url='http://127.0.0.1:51391/practice';
 const html=fs.readFileSync(process.argv[2]+'/01-TRY-IN-BROWSER.html','utf8');
 await p.route('**/*',r=>r.request().url().startsWith(url)?r.fulfill({contentType:'text/html',body:html}):r.abort());
 await p.addInitScript(l=>localStorage.setItem('s87.qr.register.lang',l),lang);
 const pick=(key,val)=>p.locator('#app input[name='+key+']'+(val?'[value="'+val+'"]':'')).first().check();
 const submit=()=>p.locator('#app form button[type=submit]').first().click();
 const named=async name=>p.evaluate(x=>I18N.tr(x),name);
 const btn=async name=>{
   let label=await named(name);
   if(['Hold for review','Resume review'].includes(name)){
     const action=p.locator('#verification131 article button').filter({hasText:label}).first();
     const accessible=await action.getAttribute('aria-label');
     assert.ok(accessible.startsWith(label+' · '));
     assert.doesNotMatch(accessible,/[0-9a-f]{8}-[0-9a-f-]{27}/i);
     assert.ok(accessible.split(' · ').length >= 5);
     label=accessible;
   }
   await p.getByRole('button',{name:label,exact:true}).first().click();
 };
 try{
 await p.goto(url+'?andon=demo');
 assert.equal(await p.evaluate(()=>I18N.get()),lang);
 await pick('station','MC-LINE');await pick('shift','S1');await submit();
 const {choose,finish}=require('./steps138.cjs');
 const store=async()=>{
  await p.locator('.guided137 button.btn.primary:visible').last().click();
  await p.locator('.guided137 .note.ok').waitFor();await btn('Back');
 };
 await p.click('#new-Rejection');
 const id=await p.locator('[name=machineId]').first().getAttribute('value');
 await p.locator('.steps137 .scan132 summary').click();
 const scan=p.locator('.steps137 .scan132 input');
 await scan.fill('RJWLQR:M:999999');await scan.press('Enter');
 assert.equal(await p.locator('[name=machineId]:checked').count(),0);
 await scan.fill('RJWLQR:M:'+id);await scan.press('Enter');
 await p.waitForFunction(()=>document.querySelector('#app').innerText.includes('SYN-LTM'));
 await choose(p,'category','MR');await choose(p,'defect');
 assert.equal(await p.inputValue('[name=modelId]'),'');
 assert.equal(await p.locator('[name=dieId]:checked').count(),0);
 await p.locator('.steps137 button').filter({hasText:/^→/}).click();
 console.log('PASS',lang,'machine label, suggested model confirmed, downstream cavity required');
 await finish(p);await store();
 await p.waitForSelector('#maker131');
 assert.equal(await p.locator('#maker131 strong').first().textContent(),'1');
 console.log('PASS',lang,'one saved entry in maker summary');
 const trace=await p.evaluate(async()=> (await (await fetch('/api/register/submissions')).json())[0].submission.current.selectionTrace);
 assert.equal(trace.method,'qr');assert.equal(trace.counter,200);assert.equal(trace.usedCount,false);
 await p.click('#new-Production');await pick('machineId');
 await btn('Use displayed count');assert.equal(await p.inputValue('[name=produced]'),'200');
 await submit();await p.waitForTimeout(500);if(await p.locator('#dlgOk').isVisible())await p.click('#dlgOk');
 await p.waitForFunction(()=>document.querySelector('#new-Rework') && document.querySelector('#app').textContent.includes('SYN-LTM'));
 console.log('PASS',lang,'advisory snapshot, explicit count, retained QR origin');
 if(process.env.R131_SHOTS)await p.screenshot({path:process.env.R131_SHOTS+'/maker-'+lang+'.png',fullPage:true});
 await p.click('#new-Rework');await choose(p,'machineId');
 await choose(p,'reworkOperation');await choose(p,'defect');
 await p.locator('.steps137 button').filter({hasText:/^→/}).click();
 await finish(p);await store();
 await p.waitForFunction(()=>document.querySelectorAll('#maker131 strong')[2]?.textContent==='1');
 await p.click('#roles [data-role="8"]');
 await p.waitForSelector('#roles [data-role="8"][aria-pressed=true]');await p.waitForFunction(()=>document.querySelector("#app").innerText.length>40);
 await btn('To verify');
 await p.waitForSelector('#verification131');
 const shops=p.locator('#app .filters select').first();
 for(const option of await shops.locator('option').evaluateAll(a=>a.map(o=>o.value))){
   await shops.selectOption(option);await p.waitForTimeout(600);
   if(await p.locator('#verification131 strong').first().textContent()==='1')break;
 }
 await p.locator('#verification131 details > summary').last().click();
 await btn('Hold for review');await btn('Select eligible rejections');
 assert.equal(await p.locator('#verification131 input:checked').count(),0);
 await btn('Resume review');
 await btn('Select eligible rejections');
 assert.equal(await p.locator('#verification131 input:checked').count(),1);
 if(process.env.R131_SHOTS)await p.screenshot({path:process.env.R131_SHOTS+'/verification-'+lang+'.png',fullPage:true});
 await btn('Forward for approval');await p.click('#dlgOk');
 await p.waitForFunction(async()=> (await (await fetch('/api/register/submissions')).json()).some(x=>x.submission.status==='Verified'));
 const r=await p.evaluate(async()=> (await (await fetch('/api/register/submissions')).json()).map(x=>x.submission.status));
 assert.deepEqual(r.sort(),['Submitted','Submitted','Verified']);
 await p.waitForTimeout(700);
 const queue=p.locator('#verification131 details').last();
 if(!await queue.evaluate(x=>x.open))await queue.locator('summary').click();
 const target=queue.locator('article').filter({hasText:await named('Pending disposition')});
 await target.locator('button').first().click();
 await btn('Rework PASS');await p.click('#dlgOk');
 await p.waitForFunction(async()=> (await (await fetch('/api/register/submissions')).json()).some(x=>x.submission.decisions.some(d=>d.decision==='ReworkPass')));
 console.log('PASS',lang,'individual rework result');
 assert.deepEqual(errors,[]);
 assert.ok(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1));
 console.log('PASS',lang,'verification only, no approval, no horizontal overflow');
 }catch(e){console.log(errors, (await p.locator('#app').innerText()).slice(0,500));throw e;}
 await p.close();
 }
 }finally{await browser.close();}
})().catch(e=>{console.error(e.message.slice(0,600));process.exitCode=1;});
