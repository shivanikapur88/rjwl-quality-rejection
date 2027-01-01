const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 const problems=[];
 try{
 for(const kind of ['Rework','Reject','Production count']){
  const p=await browser.newPage({viewport:{width:360,height:800},timezoneId:'Asia/Kolkata'});
  p.setDefaultTimeout(20000);
  const url='http://127.0.0.1:5198/';
  await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.resolve(process.argv[2],'01-TRY-IN-BROWSER.html'),contentType:'text/html'}):r.abort());
  await p.goto(url);await p.context().setOffline(true);
  const button=name=>p.getByRole('button',{name,exact:true}).first().click();
  await p.check('[name=station][value=GDC-CAST]');await p.check('[name=shift][value=S1]');
  await p.locator('#app form button[type=submit]').first().click();
  await button(kind);if(kind!=='Production count')await require('./previous-form.cjs')(p);const cell=p.locator('[name=castingCell]');
  const code=await cell.locator('option:not([value=""])').last().getAttribute('value');
  assert.equal(code,"SYN-B");await cell.selectOption('SYN-A');
  const machines=p.locator('input[name=machineId]'); assert.equal(await machines.count(),6);
  await machines.first().check();assert.equal(await p.locator('input[name=machineId]:checked').count(),1);
  const ids=await machines.evaluateAll(ms=>ms.map(m=>m.value));
  await cell.selectOption(code);assert.equal(await machines.count(),6);
  assert.equal(await p.locator('input[name=machineId]:checked').count(),0);
  assert.ok(await machines.evaluateAll((ms,ids)=>ms.every(m=>!ids.includes(m.value)),ids));
  assert.ok(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
  await p.fill('[name=remarks]','SYN-'+kind);
  assert.equal(await cell.inputValue(),code);
  await button('Keep draft');
  await p.getByRole('button',{name:'Resume draft',exact:true}).first().waitFor();
  await button('Resume draft');
  assert.equal(await p.inputValue('[name=remarks]'),'SYN-'+kind);
  const current=await cell.inputValue();
  console.log(kind,JSON.stringify({expected:code,actual:current}));
  if(current!==code)problems.push(kind);
  await p.close();
 }
 assert.deepEqual(problems,[]);
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
