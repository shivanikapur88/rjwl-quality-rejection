const dir=process.argv[2];
const {chromium}=require('playwright');
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 const page=await b.newPage({viewport:{width:800,height:1280},timezoneId:'Asia/Kolkata'});
 page.setDefaultTimeout(12000);
 page.on('pageerror',e=>console.log('error',e.message));page.on('console',m=>{if(m.type()==='error')console.log(m.text().slice(0,130))});
 if(process.env.PRACTICE_AXE) await page.addInitScript({path:process.env.PRACTICE_AXE});
 const sim='http://127.0.0.1:5198/';
 await page.route('**/*',r=>{if(r.request().url()===sim)return r.fulfill({path:dir+'/01-TRY-IN-BROWSER.html',contentType:'text/html'});console.log('unexpected',r.request().url().slice(0,60));return r.abort()});
 try{
 await page.goto(sim);await page.context().setOffline(true);await page.waitForTimeout(650);
 const shot=async name=>{
   await page.waitForTimeout(320);
   await page.evaluate(()=>{document.getElementById('toast').hidden=true;window.scrollTo(0,0)});
   if(process.env.PRACTICE_AXE) {
     for (const width of [360,390,1280,800]) {
       await page.setViewportSize({width,height:width===800?1280:900});
       const checks=await page.evaluate(async()=>{
         const {violations}=await axe.run(document,{runOnly:{type:'tag',values:['wcag2a','wcag2aa','wcag21a','wcag21aa']}});
         const clipped=[...document.querySelectorAll('button,select,label,h1,h2,h3,summary,a[download]')]
           .filter(el=>el.clientWidth && el.scrollWidth>el.clientWidth+2).map(el=>el.innerText.slice(0,40));
         return {overflow:document.documentElement.scrollWidth>innerWidth,clipped,
           violations:violations.map(v=>[v.id,v.nodes.slice(0,3).map(n=>n.target)])};
       });
       await require("./defects.cjs")(page,name+" "+width);
       const bad=checks.overflow||checks.clipped.length||checks.violations.length;
       if(bad) process.exitCode=1;
       console.log(bad?'CHECK':'OK',name,width,JSON.stringify(checks));
     }
   }
   await require('./picture.cjs')(page,dir+'/screens/'+name+'.jpg',/^2[12]-/.test(name)?'#reportDemo':null);
 };
 await page.click('#reportDemo > summary');
 const mg=page.locator('#reportDemo .mgPanel');
 if(await mg.locator('details').count()!==20 || !(await mg.innerText()).includes('3.06%')) throw Error('management report missing');
 await shot('21-management');
 await mg.locator('details').evaluateAll(items=>items.forEach(n=>n.open=true));
 if(!(await mg.innerText()).includes('SYN-CNC-01')) throw Error('machine breakdown');
 await shot('22-breakdown');
 await page.evaluate(()=>{window.print=()=>{window.printTables=document.querySelectorAll('.mgPrint details[open]').length}});
 await mg.getByRole('button',{name:'Print or save PDF'}).click();
 if(await page.evaluate(()=>window.printTables!==20 || !!document.querySelector('.mgPrint')))throw Error('print scope');
 await page.click('#reportDemo > summary');
 const txt=()=>page.locator('body').innerText();
 console.log((await txt()).slice(0,700));
 const btn=async label=>page.getByRole('button',{name:label,exact:true}).first().click();
 const pick=async (n,v)=>page.locator('input[name='+n+'][value="'+v+'"]').check();
 const submit=async()=>{await page.locator('#app form button[type=submit]').first().click();await page.waitForTimeout(1200)};
 await pick('station','MC-LINE');await pick('shift','S1');await shot('01-start');await submit();
 await btn('Reject'); await require('./previous-form.cjs')(page); await pick('category','MR');await page.locator('[name=machineId]').first().check();await page.locator('[name=defect]').first().check();await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});await page.locator('[name=dieId]').first().check();await page.fill('[name=castingDate]','2026-12-10');await pick('castingShift','S1');if(!await page.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');await shot('02-machining');
 const search = page.locator('#app input[type=search]').first();
 await search.fill('CHATTERING');
 await submit();
 await page.locator('form .error:visible').filter({hasText:'BEARING BORE O/S'}).waitFor();
 if (!await search.isVisible()) throw Error('hidden defect was saved');
 await search.fill('');
 if (!await page.locator('input[name=defect]:checked').isVisible()) throw Error('selection missing');
 console.log('PASS hidden defect blocks Save until reviewed');
 await submit();
 console.log((await txt()).slice(-980));
 const ok=require('node:assert/strict');
 const has=async t=>{await page.locator('#app').getByText(t,{exact:false}).filter({visible:true}).first().waitFor({state:'visible',timeout:4500})};
 await has('Pending For Verification');
 console.log('MR saved',await page.locator('#activity').innerText());await shot('03-summary');
 await has('Last saved on this tablet');
 await btn('Report entry');await page.selectOption('#issueType','3');await shot('13-report');await page.click('#dlgOk');
 await btn('Alerts');ok.match(await page.innerText('#dlgBody'),/Incorrect booking/);await page.click('#dlgOk');
 await btn('QM preview');await shot('14-review');await btn('Mark resolved');await page.click('#dlgOk');await page.getByText('Resolved',{exact:true}).waitFor();await page.click('#dlgOk');
 await btn('Alerts');ok.match(await page.innerText('#dlgBody'),/Resolved/);await page.click('#dlgOk');
 await btn('Preview handover');await shot('15-handover');await page.click('#dlgOk');
 ok.equal(await page.getByRole('button',{name:'Repeat last entry'}).count(),0);
 await btn('Reject'); await require('./previous-form.cjs')(page); await pick('category','MR');await page.locator('[name=machineId]').first().check();await page.locator('[name=defect]').first().check();await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});await page.locator('[name=dieId]').first().check();await page.fill('[name=castingDate]','2026-12-10');
 ok.equal(await page.inputValue('#whenFound'),'2026-12-14T08:45');
 await pick('castingShift','S1');if(!await page.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');
 await page.waitForSelector('#repeatWarning:visible');await shot('16-repeat');
 await btn('Help');ok.match(await page.innerText('#dlgBody'),/HOLD/);await page.click('#dlgOk');
 await btn('Back');await shot('17-discard');await page.click('#dlgCancel');ok.equal(await page.inputValue('[name=castingDate]'),'2026-12-10');
 await btn('My Shift Summary');await page.click('#dlgOk');await has('Pending For Verification');
 console.log('PASS reports, QM resolution, handover preview, repeat warning, help and discard');
 await btn('Reject'); await require('./previous-form.cjs')(page);await pick('category','MR');
 await page.getByRole('button',{name:'BEARING BORE O/S',exact:true}).click();
 await page.fill('[name=remarks]','Synthetic draft');
 await btn('Keep draft');await shot('18-draft');await btn('Resume draft');
 ok.equal(await page.inputValue('[name=remarks]'),'Synthetic draft');
 await btn('Record HOLD');await page.fill('#holdTag','SYN-TAG-01');await page.selectOption('#holdModel',{label:'SYN-MODEL-P83'});await shot('19-hold');await page.click('#dlgOk');
 await page.getByRole('button',{name:'View HOLD'}).waitFor();ok.equal(await page.locator('#app form').count(),0);await shot('23-held');await btn('Back to Shift');await btn('QM preview');await btn('HOLD register');
 await page.waitForSelector('.chip.hold');await shot('20-register');await btn('Mark resolved');
 await page.fill('#confirmedDie','unknown');await page.click('#dlgOk');
 await page.getByText('Choose a cavity listed for this model.',{exact:true}).waitFor();
 await page.fill('#confirmedDie','1');await page.click('#dlgOk');await page.getByText(/Confirmed cavity/).waitFor();
 ok.equal(await page.getByRole('button',{name:'Close HOLD'}).count(),0);
 ok.equal(await page.locator('#dlg [name=release]').count(),0);
 await page.click('#dlgOk');
 ok.equal(await page.locator('#app .entry').count(),1);
 console.log('PASS recent defects, draft, separate HOLD and confirmed cavity');
 await btn('Correct');await page.locator('[name=defect]').nth(1).check();await page.locator('[name=note]').fill('Synthetic review');await shot('04-correction');await submit();await has('CHATTERING');
 console.log('Correction OK');
 await btn('Reject'); await require('./previous-form.cjs')(page);await pick('category','CRAM');await page.locator('[name=machineId]').first().check();await page.locator('[name=defect]').first().check();await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});await page.locator('[name=dieId]').first().check();await page.fill('[name=castingDate]','2026-12-10');await pick('castingShift','S1');if(!await page.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');await shot('05-cram');await submit();await has('Pending For Verification');
 console.log('CRAM OK');
 await btn('Reject'); await require('./previous-form.cjs')(page);await pick('category','Setting');await page.locator('[name=machineId]').first().check();await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});ok.equal(await page.locator('[name=quantity]').count(),0);if(await page.locator('[name=dieId]').count())await page.locator('[name=dieId]').first().check();await page.fill('[name=castingDate]','2026-12-10');await pick('castingShift','S1');if(!await page.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');await shot('06-setting');await submit();console.log('Setting',await page.locator('#formula').textContent());
 await btn('Rework'); await require('./previous-form.cjs')(page);await page.locator('[name=machineId]').first().check();
 await page.fill('[name=castingDate]','2026-12-10');await pick('castingShift','S1');
 await page.locator('[name=reworkOperation]').first().check();
 await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});await page.locator('[name=dieId]').first().check();await page.locator('[name=defect]').first().check();console.log('causes',await page.locator('[name=defect]').count());await shot('07-rework');await submit();
 console.log('after rework',(await txt()).slice(-240));
 await btn('Production count');await page.locator('[name=machineId]').first().check();if(await page.locator('[name=modelId]').count())await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});await page.fill('[name=produced]','50');await shot('08-production');await submit();
 console.log('production',await page.locator('#formula').textContent());
 await btn('Change station');await pick('station','GDC-CAST');await pick('shift','S2');await submit();
 await btn('Reject'); await require('./previous-form.cjs')(page);await pick('category','Casting');await page.selectOption('[name=castingCell]','SYN-CELL-1');console.log('gdc',await page.locator('[name=defect]').count());await page.locator('[name=machineId]').first().check();await page.locator('[name=defect]').first().check();await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});await page.locator('[name=dieId]').first().check();await page.fill('[name=castingDate]','2026-12-10');await pick('castingShift','S1');if(!await page.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');await shot('09-gdc');await submit();
 await btn('Change station');await pick('station','PT-INSP');await pick('shift','S2');await submit();await btn('Reject'); await require('./previous-form.cjs')(page);await page.fill('[name=castingDate]','2026-12-11');await pick('castingShift','S1');await page.locator('[name=defect]').first().check();await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});await page.locator('[name=dieId]').first().check();if(await page.locator('[name=machineId]').count())throw Error('PT machine');if(!await page.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');await shot('10-pt');await submit();
 await page.locator('#sheet > summary').click();console.log(await page.locator('#ledger').innerText());ok.equal(await page.locator('#ledger tr').count(),8);
 console.log(await page.locator('#formula').innerText());
 // Capture the complete rate and worked example without clipping scrollable columns.
 await page.locator('#entryTables > summary').click();
 await page.setViewportSize({width:800,height:1800});
 await page.evaluate(()=>{document.getElementById('toast').hidden=true;window.scrollTo(0,0)});
 if(process.env.PRACTICE_AXE) await shot('11-calculation');
 await page.locator('#sheet').screenshot({path:dir+'/screens/11-calculation.jpg',quality:90});
 ok.match(await page.locator('#formula').innerText(),/2.04%/);
 ok.equal(await page.locator('#basis').count(),0);
 await page.selectOption('#shiftView','S1');ok.equal(await page.locator('#ledger tr').count(),6);
 await page.selectOption('#shiftView','S2');ok.equal(await page.locator('#ledger tr').count(),3);
 ok.match(await page.locator('#result').innerText(),/3.06%/);
 // A half-hundredth must round up, and a cleared field is not zero.
 for(const [id,v] of [['gross','4000'],['rejects','3'],['setting','0']])await page.fill('#'+id,v);
 ok.match(await page.locator('#result').innerText(),/0.08%/);
 await page.fill('#setting','');
 ok.match(await page.locator('#result').innerText(),/Check/);
 await page.locator('#sheet > summary').click();
 // S1 production must not silently cover an S2 reject of the same model.
 await btn('Change station');await pick('station','MC-LINE');await pick('shift','S2');await submit();
 await btn('Reject'); await require('./previous-form.cjs')(page);await pick('category','MR');
 await page.locator('[name=machineId]').first().check();
 await page.locator('[name=defect]').first().check();
 await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});
 await page.locator('[name=dieId]').first().check();
 await page.fill('[name=castingDate]','2026-12-10');await pick('castingShift','S1');if(!await page.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');
 await submit();await has('Pending For Verification');
 await page.locator('#sheet > summary').click();
 {

   for(const view of ['S2','S1+S2']){
     await page.selectOption('#shiftView',view);
     // The combined view shows the same provisional 2 / 49 as Excel.
     ok.deepEqual(await page.locator('#formula td:last-child').allTextContents(),Array(3).fill(view==='S2'?'–':'4.08%'));
     ok.match(await page.locator('#practiceCoverage').innerText(),/Missing production/);
     ok.equal(await page.locator('#formula tr').last().locator('td').nth(5).textContent(),view==='S2'?'1':'2');
   }
   await page.selectOption('#shiftView','S1');
   ok.equal(await page.locator('#formula td').last().textContent(),'2.04%');
 }
 console.log('PASS operator practice, rounding and independent shift coverage');
 }catch(e){console.log(e.stack.slice(0,500),await page.locator('#app').innerText().then(t=>t.slice(-320)));process.exitCode=1}finally{await b.close()}
})();
