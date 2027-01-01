const {separate}=require('./steps138.cjs');
// Synthetic browser exercise, including real durable saves in the practice register.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('path');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 const file=process.argv[2], n=Number(process.argv[3]||11);
 try{
 for(const station of ['GDC-CAST','PO-INSP','MC-LINE','PT-INSP','FI-INSP']){
 if(file.includes('03-Dashboard')&&!['GDC-CAST','MC-LINE'].includes(station))continue;
 for(const kind of ['Rejection','Rework']){
  const p=await browser.newPage({timezoneId:'Asia/Kolkata',viewport:{width:kind==='Rework'?390:800,height:960}});
  const errors=[];p.on('pageerror',e=>errors.push(e.message));p.setDefaultTimeout(8000);
  const url='http://127.0.0.1:5198/';
  await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.resolve(file),contentType:'text/html'}):r.abort());
  try{
   if(kind==='Rework')await p.addInitScript(()=>localStorage.setItem('s87.qr.register.lang','hi'));
   await p.goto(url);await p.check('[name=station][value="'+station+'"]');await p.check('[name=shift][value=S1]');
   await p.click('#app form button[type=submit]');
   const count=()=>p.evaluate(async()=> (await(await fetch('/api/register/submissions')).json()).length);
   const guided=p.locator('.guided137'), save=guided.locator('button.btn.primary:visible').last();
   await p.click('#newEntry137');
   const label=await p.locator('#new-'+kind).innerText();
   await separate(p.locator('#choose137 button').filter({hasText:label}).first());
   await guided.waitFor();
   const actions=[];
   const capture=async step=>{
    if(process.env.R137_SCREEN_DIR)await p.screenshot({path:path.join(process.env.R137_SCREEN_DIR,station+'-'+kind+'-'+step+'.png'),fullPage:true});
   };
   if(process.env.R137_RECOVERY && kind==='Rejection'){
     await separate(p.locator('.grid137 button').first());
     const at=await p.locator('.steps137').getAttribute('data-step');
     await p.getByRole('button',{name:'Previous step',exact:true}).click();
     await separate(p.locator('.grid137 button').first());
     await p.getByRole('button',{name:'Keep draft',exact:true}).click();
     await p.getByRole('button',{name:'Resume draft',exact:true}).click();
     await guided.waitFor();assert.equal(await p.locator('.steps137').getAttribute('data-step'),at);
     assert.equal(await count(),0);
   }
   for(let i=0;i<n;i++){
    let clicks=i?0:2;
    if(i){
     for(const key of ['defect','dieId','castingShift'])assert.equal(await guided.locator('[name='+key+']:checked').count(),0);
     assert.equal(await guided.locator('[name=castingDate]').inputValue(),'');
     if(kind==='Rework')assert.equal(await guided.locator('[name=reworkOperation]:checked').count(),1);
     if(['GDC-CAST','MC-LINE'].includes(station))assert.equal(await guided.locator('[name=machineId]:checked').count(),1);
    }
    for(let j=0;j<12;j++){
     const step=await p.locator('.steps137').getAttribute('data-step');
     if(i===0)await capture(step);
     if(step==='review')break;
     assert.ok(!await guided.locator('button[type=submit]').isVisible());
     if(step==='castingDate'){
      await separate(p.locator('.steps137 > div:last-child .quick button').first());
      await separate(p.locator('.steps137 > div:last-child .quick').nth(1).locator('button').first());clicks+=2;
     }else{
      let options=p.locator('.grid137 button');
      if(step==='category')options=options.filter({hasText:station==='GDC-CAST'?'Casting':'MR'});
      if(step==='modelId'&&!(file.includes('03-Dashboard')&&station==='MC-LINE'&&i===1))options=options.filter({hasText:'SYN-MODEL-P83'});
      await separate(options.first());clicks++;
     }
    }
    assert.equal(await p.locator('.steps137').getAttribute('data-step'),'review');
    assert.ok(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
    const old=await guided.elementHandle();
    if(file.includes('03-Dashboard')&&station==='MC-LINE'&&i===1){
     await save.click();clicks++;
     await guided.locator('[name=remarks]').fill('Synthetic different model checked');clicks++;
     assert.equal(await count(),1);
    }
    await save.click();clicks++;
    await p.waitForFunction(x=>!x.isConnected,old);
    await guided.waitFor();
    // The form reopens once the outbox is durable. Wait separately for delivery.
    const deadline=Date.now()+8000;
    let seen=await count();
    while(seen<i+1 && Date.now()<deadline){
      await p.waitForTimeout(60);seen=await count();
    }
    assert.equal(seen,i+1);
    const rows=await p.evaluate(async()=> (await(await fetch('/api/register/submissions')).json()).map(x=>x.submission));
    assert.equal(new Set(rows.map(s=>s.submissionId)).size,i+1);
    for(const row of rows){
      assert.equal(row.kind,kind);
      assert.equal(kind==='Rejection'?row.current.quantity:row.current.operations,1);
      assert.ok(row.current.castingDate && row.current.castingShift && row.current.dieId && row.current.modelId);
    }
    actions.push(clicks);
   }
   assert.deepEqual(errors,[]);console.log('PASS',station,kind,n,'stored. Actions',actions.join(','));
  }catch(e){console.error(station,kind,errors,(await p.locator('#app').innerText()).slice(-650));throw e;}
  finally{await p.close();}
 }
 }
 }finally{await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
