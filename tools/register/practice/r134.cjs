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
   await p.click('#new-Production');
   await p.locator('label.choice').filter({hasText:code}).first().click();
   const label=await p.evaluate(()=>I18N.tr('Use displayed count'));
   await p.getByRole('button',{name:label}).waitFor();
   assert.equal(await p.inputValue('[name=produced]'),'');
   assert.ok(await p.inputValue('[name=modelId]'));
   if(lang==='en'){
    assert.equal(await p.inputValue('[name=castingCell]'),'SYN-CELL-1');
    assert.equal(await p.locator('[name=dieId]:checked').count(),1);
    assert.match(await p.innerText('#app'),/Physical die T-1/);
   }
   if(lang==='en'){
    const quick=p.getByRole('button',{name:'Confirm 200 gross wheels and save'});
    await p.fill('[name=produced]','198');
    assert.equal(await quick.isVisible(),false);
    await p.fill('[name=produced]','');
    await quick.click();
    await p.click('#dlgOk');
    await p.waitForSelector('.shiftWork');
    await p.getByRole('button',{name:'Correct',exact:true}).first().waitFor();
    const bookings=await p.evaluate(async()=>await (await fetch('/api/register/submissions')).json());
    assert.equal(bookings.length,1);
    assert.equal(bookings[0].submission.current.produced,200);
   }else{
    await p.getByRole('button',{name:label}).click();
    assert.equal(await p.inputValue('[name=produced]'),'200');
   }
   assert.equal(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth+1),true);
   assert.deepEqual(errors,[]);
   console.log('PASS',lang,station,'machine first, assisted count confirmed, 390px');
   await p.close();
  }
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
