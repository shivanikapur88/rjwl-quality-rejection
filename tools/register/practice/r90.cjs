const {chromium}=require('playwright'),assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
 const page=await browser.newPage({viewport:{width:800,height:1280}});
 page.setDefaultTimeout(5000);
 const url="http://127.0.0.1:5180/";
 await page.route("**/*",r=>r.request().url()===url?r.fulfill({path:process.argv[2]+"/01-TRY-IN-BROWSER.html",contentType:"text/html"}):r.abort());
 await page.goto(url);await page.context().setOffline(true);
 const button=name=>page.getByRole('button',{name,exact:true}).first().click();
 const select=(name,val)=>page.locator('[name='+name+']'+(val?'[value="'+val+'"]':'')).first().check();
 const send=()=>page.locator('#app form button[type=submit]').first().click();
 const common=async()=>{await select('machineId');await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'})};
 await select('station','MC-LINE');await select('shift','S1');await send();
 await button('Reject');await select('category','MR');await common();
 await select('defect');await select('dieId');await page.fill('[name=castingDate]','2026-12-14');await select('castingShift','S2');
 if(!await page.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');await send();
 await page.getByText(/Choose a casting shift that had started/).first().waitFor();
 assert.equal(await page.locator('#ledger tr').count(),1);
 await select('castingShift','S1');await send();
 await page.waitForFunction(()=>document.querySelectorAll('#ledger tr').length===2);
 console.log('Later shift blocked, same shift accepted',await page.locator('#ledger tr').last().textContent());
 // R92: the shift already has an MR. Neither conflicting confirmation can be saved.
 await button('Production count');await common();await page.fill('[name=produced]','0');await send();
 await page.locator('#entryError').filter({hasText:/Rejects are already listed/}).waitFor();
 await page.fill('[name=produced]','50');await common();await page.check('[name=noRejects]');await send();
 await page.locator('#entryError').filter({hasText:/Rejects are already listed/}).waitFor();
 assert.equal(await page.locator('#ledger tr').count(),2);
 await button('Cancel');if(await page.locator('#dlgOk').isVisible())await page.click('#dlgOk');
 console.log('PASS conflicting zero and no-rejects confirmations stopped');
 for (let qty of ['50','55']){
 await button('Production count');await common();await page.fill('[name=produced]',qty);await send();
 if(qty==='50')await page.waitForFunction(()=>document.querySelectorAll('#ledger tr').length===3);
 else await page.getByText(/Count already recorded/).first().waitFor();
 }
 console.log('Production entries',await page.locator('#ledger tr').filter({hasText:'Production'}).count());
 console.log('Totals',await page.locator('#formula tr').last().textContent());
 assert.equal(await page.locator('#ledger tr').filter({hasText:'Production'}).count(),1);
 await button('Cancel');
 if(await page.locator('#dlgOk').isVisible())await page.click('#dlgOk');
 await button('Correct');
 await page.fill('[name=produced]','55');
 await page.fill('[name=note]','Synthetic recount');await send();
 await page.waitForFunction(()=>document.querySelector('#formula tr:last-child')?.textContent.includes('1.82%'));
 assert.equal(await page.locator('#ledger tr').filter({hasText:'Production'}).count(),1);
 console.log('PASS corrected 50 to 55, one MR at 1.82%');
 // Exercise the offline adapter directly too. A forged second count should
 // not bypass the form, and a resolved HOLD can feed only one rejection.
 const codes=await page.evaluate(async()=>{
   const post=(path,body)=>fetch('/api/register/'+path,{method:'POST',body:JSON.stringify(body)}).then(x=>x.status);
   const rows=await (await fetch('/api/register/submissions?from=2026-12-14&shift=S1')).json();
   const sample=kind=>rows.find(x=>x.submission.kind===kind).submission;
   const count=sample('Production'), entry=sample('Rejection');
   const duplicate=await post('submissions',{...count,submissionId:crypto.randomUUID(),payload:count.versions.at(-1).payload});
   const payload={...entry.versions[0].payload,holdTag:'SYN-HOLD-90'};
   const issue={id:crypto.randomUUID(),station:entry.stationCode,date:entry.productionDate,shift:entry.shiftCode,
                shop:entry.shopId,modelId:payload.modelId,ref:payload.holdTag,issue:8};
   const submit=()=>post('submissions',{...entry,submissionId:crypto.randomUUID(),payload});
   return [duplicate,await post('issues',issue),await submit(),
     await post('issues/'+issue.id+'/resolve',{cavity:'1',modelId:payload.modelId}),
     await submit(),await submit(),await post('issues/'+issue.id+'/finish',{released:true})];
 });
 assert.deepEqual(codes,[409,200,409,200,201,409,409]);
 console.log('PASS adapter count, HOLD confirmation, duplicate and release guards');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
