// Offline practice package. Never send requests to an external host.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const path = require('node:path');
(async()=>{
 const kit=path.resolve(process.argv[2]);
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
  const page=await browser.newPage({viewport:{width:800,height:1280},timezoneId:'Asia/Kolkata'});
  const errors=[];
  page.on('pageerror',e=>errors.push(e.message));
  page.setDefaultTimeout(15000);
  const url='http://127.0.0.1:5198/';
  await page.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.join(kit,'01-TRY-IN-BROWSER.html'),contentType:'text/html'}):r.abort());
  await page.goto(url);
  await page.context().setOffline(true);
  const click=n=>page.getByRole('button',{name:n,exact:true}).first().click();
  const pick=(name,value)=>page.locator('[name='+name+']'+(value?'[value="'+value+'"]':'')).first().check();
  const send=()=>page.locator('#app form button[type=submit]').first().click();
  const model=()=>page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});
  const shot=async name=>{
   await page.evaluate(()=>{document.querySelector('#toast').hidden=true;scrollTo(0,0)});
   await require('./picture.cjs')(page,path.join(kit,'screens',name+'.jpg'));
  };
  const rows=n=>page.waitForFunction(n=>document.querySelectorAll('#ledger tr').length===n+1,n);
  const start=async code=>{
   await pick('station',code);await pick('shift','S1');await send();
   await page.locator('.shiftWork').waitFor();
  };
  assert.match(await page.textContent('#reportDemo'),/Setting is deducted once/);
  await start('MC-LINE');await click('Reject');
  await click('Record HOLD');await page.fill('#holdTag','SYN-100');await page.selectOption('#holdModel',{label:'SYN-MODEL-P83'});
  await page.click('#dlgOk');await click('Back to Shift');await click('QM preview');await click('HOLD register');
  await click('Mark resolved');assert.match(await page.locator('#dlg').innerText(),/Confirmation sets the detection time/);await page.fill('#confirmedDie','1');await page.click('#dlgOk');
  await page.getByText(/Confirmed cavity/).waitFor();
  assert.doesNotMatch(await page.locator('#dlg').innerText(),/Confirmed in an earlier shift\./);
  const stamp=await page.evaluate(async()=> (await (await fetch('/api/register/issues')).json()).find(x=>x.issue===8));
  assert.equal(Date.parse(stamp.resolved)-Date.parse(stamp.created),900000);
  assert.equal(Date.parse(stamp.holdReviewAtUtc)-Date.parse(stamp.created),86400000);
  assert.equal(stamp.holdCheckedAtUtc,stamp.resolved);
  await shot('24-confirmation');
  await page.click('#dlgOk');await click('Reject'); await require('./previous-form.cjs')(page);await pick('category','MR');await pick('machineId');await pick('defect');
  await model();await pick('dieId');await page.fill('[name=castingDate]','2026-12-10');await pick('castingShift','S1');
  await page.fill('[name=holdTag]','SYN-100');await send();await rows(1);
  const held=await page.evaluate(async()=> (await (await fetch('/api/register/submissions?from=2026-12-14&shift=S1')).json())[0].submission.versions[0].payload);
  assert.equal(held.detectionSource,'hold');assert.equal(held.detectedLocal,'2026-12-14T08:45');
  console.log('PASS HOLD confirmation recorded, no release');
  await click('Production count');await pick('machineId');await page.fill('[name=produced]','0');await send();await rows(2);
  assert.equal(await page.locator('#formula td').last().textContent(),'–');
  await page.locator('#sheet > summary').click();
  await page.locator('#practiceCoverage').waitFor({state:'visible'});
  assert.match(await page.locator('#practiceCoverage').innerText(),/^Rejects at zero\./);
  assert.equal(await page.locator('#formula tr').last().locator('td').nth(5).textContent(),'1');
  await page.evaluate(()=>{document.querySelector('#toast').hidden=true;document.querySelector('#practiceCoverage').scrollIntoView({block:'center'});});
  await page.screenshot({path:path.join(kit,'screens','12-zero-count.jpg'),quality:90});
  await page.locator('#sheet > summary').click();
  console.log('PASS zero and one reject recorded without inventing a rate');
  await click('Change station');await start('GDC-CAST');await click('Production count');await pick('machineId');await model();
  await pick('dieId');await page.fill('[name=produced]','25');await send();await page.locator('#entryError:visible').waitFor();
  await page.selectOption('[name=castingCell]','SYN-CELL-1');await send();await rows(3);
  const rates=await page.locator('#rates tr').evaluateAll(rs=>rs.map(r=>Array.from(r.cells,c=>c.textContent)));
  assert(rates.some(r=>r[0]==='MC'&&r[1]==='Cavity'&&r[3]==='1'&&r[4]==='25'&&r[5]==='4.00%'));
  // Add an isolated S2 case through the offline adapter, without a real endpoint.
  await page.evaluate(async base=>{
   const add=async(kind,payload)=>{
    const result=await fetch('/api/register/submissions',{method:'POST',body:JSON.stringify({
     submissionId:crypto.randomUUID(),kind,productionDate:'2026-12-14',stationCode:'MC-LINE',shiftCode:'S2',payload})});
    if(!result.ok)throw Error(String(result.status));
   };
   const start=shiftCode=>fetch('/api/register/shift/start',{method:'POST',body:JSON.stringify({stationCode:'MC-LINE',productionDate:'2026-12-14',shiftCode})});
   await start('S2');   // R128: the page asks, as the API does, that the maker has started the shift he books in
   await add('Production',{machineId:base.machineId,modelId:base.modelId,produced:1,grossMachining:true});
   for(let i=0;i<2;i++)await add('Rejection',{...base,category:'Setting',defect:null,holdTag:null,detectionSource:'tablet',
    detectionShift:'S2',detectedLocal:'2026-12-14T20:45',deviceCapturedAt:'2026-12-14T15:15:00.000Z'});
  },held);
  await page.locator('#sheet > summary').click();
  await page.selectOption('#shiftView','S2');
  const total=await page.locator('#formula tr').last().locator('td').allTextContents();
  assert.deepEqual(total.slice(1),['1','2','2','–','0','–','–']);
  assert.match(await page.locator('#practiceCoverage').textContent(),/Check deductions/);
  console.log('PASS setting above production leaves actual, balance and rate blank');
  assert.deepEqual(errors,[]);
  console.log('PASS casting cell required and downstream cavity uses 1 / 25');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
