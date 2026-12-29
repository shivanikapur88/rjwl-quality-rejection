// Execute the distributed offline bytes in an isolated page without external requests.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),fs=require('node:fs');
(async()=>{
 const raw=fs.readFileSync(process.argv[2],'utf8');
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
  for(const [lang,station,code] of [['en','GDC-CAST','SYN-G1'],['hi','MC-LINE','SYN-M1']]){
   const p=await browser.newPage({timezoneId:'Asia/Kolkata',viewport:{width:390,height:900}});
   const errors=[];
   p.on('pageerror',e=>errors.push(e.message));
   const url='http://127.0.0.1:51391/practice';
   await p.route('**/*',r=>r.request().url()===url?r.fulfill({contentType:'text/html',body:raw}):r.abort());
   await p.addInitScript(x=>localStorage.setItem('s87.qr.register.lang',x),lang);
   await p.goto(url);
   await p.check('[name=station][value="'+station+'"]');
   await p.check('[name=shift][value=S1]');
   await p.click('#app form button[type=submit]');
   await p.click('#readings135 summary');
   await p.locator('#readings135 button').nth(1).waitFor();
   assert.match(await p.innerText('#readings135'),/200/);
   await p.click('#machine135 summary');
   const quick=p.locator('#machine135 button').filter({hasText:code});
   await quick.filter({hasText:await p.innerText('#new-Rejection')}).first().click();
   await p.waitForFunction(()=>document.querySelector('[name=machineId]:checked') && document.querySelector('[name=modelId]')?.value);
   assert.equal(await p.inputValue('[name=castingDate]'),'');
   assert.equal(await p.locator('[name=castingShift]:checked').count(),0);
   await p.locator('#cast135 button').first().click();
   assert.ok(await p.inputValue('[name=castingDate]'));
   assert.equal(await p.locator('[name=castingShift]:checked').count(),1);
   assert.equal(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),true);
   assert.deepEqual(errors,[]);
   console.log('PASS machine shortcut, explicit casting day and shift, 390px',lang);
   await p.close();
  }
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
