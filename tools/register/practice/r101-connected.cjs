const {step,choose,finish}=require('./steps138.cjs');
// Only for a fresh synthetic fixture on loopback with the confirmed profile and a daily allocation (confirmed.sh).
//   node r101-connected.cjs BASE DAILY.json
// R128: the casting cell is chosen first; the machine, model and cavity lists must then be exactly what the allocation permits.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
const {PW,call,login:token}=require('../e2e/seed.js');
const base=process.argv[2];
const plan=JSON.parse(require('node:fs').readFileSync(process.argv[3])).assignments;
const set=(rows,key)=>[...new Set(rows.map(r=>String(r[key])))].sort();
const values=async (p,selector)=>(await p.locator(selector).evaluateAll(l=>l.map(x=>x.value).filter(Boolean))).sort();
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  for (const [login,station] of [['op.mc','MC-LINE'],['op.gdc','GDC-CAST']]) {
   const p=await browser.newPage({timezoneId:'Asia/Kolkata',viewport:{width:800,height:1280}});
   p.setDefaultTimeout(45000);
   const errors=[];
   p.on('pageerror',e=>errors.push(e.message));
   await p.goto(base+'/register/');
   await p.fill('#user',login);
   await p.fill('#pass',PW);
   const wait=p.waitForResponse(r=>r.url().includes('/api/register/context')&&r.ok());
   await p.click('#loginForm button[type=submit]');
   const {context:c,calendar}=await (await wait).json();
   assert(c.makerWorkflow && c.synthetic && c.confirmedRules && c.stageTraceability && c.automaticDetection);
   for(const st of c.stations.filter(s=>['PO','PT','FI'].includes(s.stage)))assert(!st.kinds.includes('Production'));
   const send=()=>p.locator('#app form button[type=submit]').first().click();
   if(!c.openShift){
    await p.check('[name=station][value='+station+']');
    await p.check('[name=shift][value='+calendar.currentShift+']');
    await send();
   }
   await p.locator('.shiftWork').waitFor();
   const day=calendar.productionDate, cells=set(plan.filter(a=>a.day===day),'cell');
   if(station==='GDC-CAST') {
    assert.deepEqual(cells,[...c.castingCells].sort(),'the fixture allocates every cell');
    assert(cells.length>=2 && cells.every(x=>cells.every(y=>x===y || !set(plan.filter(a=>a.cell===x),'machineId').some(m=>set(plan.filter(a=>a.cell===y),'machineId').includes(m)))),'each cell has machines of its own');
    // R102. Each draft is on an isolated browser profile, under the same
    // attendance. A reload must restore the exact cell and remarks.
    for(const action of ['Rework','Reject','Production count']){
     const ctx=await browser.newContext({timezoneId:'Asia/Kolkata',viewport:{width:360,height:800}});
     const q=await ctx.newPage();
     q.setDefaultTimeout(45000);
     const click=name=>q.getByRole('button',{name,exact:true}).first().click();
     await q.goto(base+'/register/');
     await q.fill('#user',login);await q.fill('#pass',PW);
     await q.click('#loginForm button[type=submit]');
     await q.waitForSelector('.shiftWork');
     await click(action);
     const code=c.castingCells.at(-1);
     if(action==='Production count')await q.selectOption('[name=castingCell]',code);
     else {await choose(q,'castingCell',code);await finish(q);}
     await q.fill('[name=remarks]','SYN-'+action);
     await click('Keep draft');
     await q.getByRole('button',{name:'Resume draft',exact:true}).first().waitFor();
     await q.reload();
     await click('Resume draft');
     assert.equal(await q.inputValue('[name=castingCell]'),code);
     assert.equal(await q.inputValue('[name=remarks]'),'SYN-'+action);
     console.log('PASS: reload restored cell and remarks',action);
     await ctx.close();
    }
   }
   await p.getByRole('button',{name:'Rework',exact:true}).first().click();
   let cell=null, machine;
   if(station==='GDC-CAST'){
    // nothing can be chosen before the cell; each cell then offers its own machines, and going back leaves no machine of the other
    assert.deepEqual(await values(p,'[name=machineId]'),[],'a machine was offered before the casting cell');
    assert.deepEqual(await values(p,'[name=castingCell] option'),cells);
    for(cell of [...cells].reverse()){
     const machines=set(plan.filter(a=>a.cell===cell),'machineId');
     await choose(p,'castingCell',cell);
     await p.waitForFunction(want=>[...document.querySelectorAll('[name=machineId]')].map(x=>x.value).sort().join()===want,machines.join());
     assert.equal(await p.locator('[name=machineId]:checked').count(),0,'a machine of the other cell stayed chosen');
     machine=machines[0];
     await choose(p,'machineId',machine);
     const mine=plan.filter(a=>a.cell===cell && String(a.machineId)===machine);
     assert.deepEqual(await values(p,'[name=modelId] option'),set(mine,'modelId'),cell+': models');
     for(const model of set(mine,'modelId')){
      if(await step(p)!=='modelId'&&await step(p)!=='dieId')await finish(p);
      await choose(p,'modelId',model);
      assert.deepEqual(await values(p,'[name=dieId]'),set(mine.filter(a=>String(a.modelId)===model),'dieId'),cell+': cavities');
     }
    }
    console.log('PASS: each casting cell offers exactly its allocated machines, models and cavities');
   } else {
    await choose(p,'machineId');
    machine=await p.locator('[name=machineId]:checked').inputValue();
   }
   await finish(p);
   await p.locator('.trail137 [data-choice=castingDate]').click();
   await p.locator('.pairs138 button').filter({hasText:calendar.currentShift}).first().click();
   const response=p.waitForResponse(r=>r.url().endsWith('/submissions')&&r.request().method()==='POST');
   await p.locator('.guided137 button.btn.primary:visible').last().click();
   const r=await response;
   assert.equal(r.status(),201);
   const {payload}=r.request().postDataJSON();
   assert.equal(payload.operations,1);
   assert.equal(payload.castingDate,calendar.productionDate);
   assert.equal(payload.castingShift,calendar.currentShift);
   assert.ok(payload.dieId && payload.machineId && payload.modelId);
   if(station==='GDC-CAST')assert.equal(payload.castingCell,cell);
   else assert.equal(payload.bookingPoint,'3A');
   assert.equal(String(payload.machineId),machine);
   await p.locator('.guided137 .note.ok').waitFor();
   await p.getByRole('button',{name:'Back',exact:true}).first().click();
   await p.locator('.shiftWork').waitFor();
   await p.getByText(/Pending For Verification/i).first().waitFor();
   // the stored entry, read again: what was chosen, waiting for the Section Incharge, nothing decided
   const id=(await r.json()).submission.submissionId, maker=await token(login), stored=await call(maker,'GET','/api/register/submissions/'+id);
   assert.equal(stored.status,200);
   const e=stored.body.submission, kept=e.versions.at(-1).payload;
   assert.deepEqual([e.status,e.kind,e.currentVersion,e.versions.length,(e.decisions||[]).length],['Submitted','Rework',1,1,0]);
   for(const key of ['machineId','modelId','dieId','castingCell','castingDate','castingShift','reworkOperation','defect','operations'])assert.equal(kept[key]??null,payload[key]??null,'stored '+key);
   if(station==='GDC-CAST'){
    // the server refuses the same entry with the other cell's machine: the list on the screen is not the only guard
    const other=plan.find(a=>a.cell!==cell), body=r.request().postDataJSON();
    const wrong=await call(maker,'POST','/api/register/submissions',{...body,submissionId:require('node:crypto').randomUUID(),payload:{...payload,machineId:other.machineId}});
    assert.equal(wrong.status,400,JSON.stringify(wrong.body));
   }
   assert.deepEqual(errors,[]);
   console.log('PASS: '+station+' rework saved in the confirmed profile; the stored entry is as entered and awaits verification');
   await p.close();
  }
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
