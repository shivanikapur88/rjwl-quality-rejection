// Run from the repository root with the local static wwwroot URL. All API responses use synthetic fixtures.
const assert = require('node:assert/strict');
const base = process.argv[2];
assert.equal(new URL(base).hostname, '127.0.0.1');
const {chromium}=require('playwright'),H=require(process.cwd()+'/tools/register/e2e/r58_workflow.js').helpers;
(async()=>{const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});try{
for(const [produced,category,status] of [[200,'Idle','Submitted'],[0,'Setting','Submitted'],[0,'MR','Submitted'],[200,'Setting','Submitted'],[200,'MR','Returned'],[200,'CRAM','Submitted'],[200,'MR','Verified'],[200,'MR','Approved'],[200,'MR','Voided']]){
const make=(n,kind,payload,s='Submitted')=>({submission:{submissionId:H.uuid(n),createdBy:7,kind,stationCode:H.mc.code,shopId:2,productionDate:H.date,shiftCode:'S1',status:s,currentVersion:1,createdAt:H.date+'T07:00:00Z',versions:[{versionNo:1,payload,submittedBy:7,submittedAt:H.date+'T07:00:00Z'}],decisions:[]},statusText:s,changesFromPrevious:[]});
const {context,page}=await H.makerPage(b,base,{errors:[]},{ctxExtra:{confirmedRules:true,stageTraceability:true,oneWheelPerPunch:true},shiftList:[make(610,'Production',{machineId:1,produced,modelId:produced?1:null,grossMachining:true,noRejectsConfirmed:!!produced}),category==='Idle'?make(611,'Production',{machineId:1,produced:0,grossMachining:true}):make(612,'Rejection',{...H.mcReject,machineId:1,category,quantity:1,defect:category==='Setting'?'SETTING':'SYN'},status)]});
const r=page.locator('section[aria-labelledby=boardTitle] tbody tr').first();await r.waitFor();await page.waitForTimeout(500);

const text = await r.innerText();
if(category==='Idle') assert.match(text,/Check counts/);
const active=!['Returned','Voided'].includes(status);
const expected='Setting '+Number(active && category==='Setting')+' · MR '+Number(active && category==='MR')+' · CRAM '+Number(active && category==='CRAM');
assert.ok(text.includes(expected),text);
assert.ok((await page.locator('.progress').innerText()).includes(expected));
if(!produced) assert.doesNotMatch(text,/Confirmed zero production/);
if(status==='Returned') assert.match(await page.locator('.progress').innerText(),/Returned for correction · 1/);
await context.close();
console.log('PASS',produced,category,status);
}
for (const mode of ['sample','missing','stale','valid']) {
 const day=mode==='stale'?'2000-01-01':H.date;
 const dailyCells=mode==='sample'?undefined:mode==='missing'?[]:[1,2].map(i=>({day,cell:'SYN-'+i,machineId:1,modelId:i,dieId:i+10}));
 const station={...H.mc,stage:'GDC',kinds:['Production'],machines:[1,2].map(id=>({id,code:'SYN-'+id,name:'Synthetic'}))};
 const state={errors:[]};
 const {page,context}=await H.makerPage(b,base,state,{stations:[station],ctxExtra:{
    confirmedRules:true,makerWorkflow:true,stageTraceability:true,dailyRequired:mode!=='sample',
    dailyCells,castingCells:['SYN-1','SYN-2']}});
 await page.setViewportSize({width:360,height:800});
 await page.locator('.actions button').filter({hasText:'Production count'}).first().click();
 const note=await page.locator('#dailyStatus').innerText();
 if(mode==='sample') assert.match(note,/Review only/);
 else if(mode!=='valid') {
    assert.match(note,/No casting assignments/);
    assert.equal(await page.locator('[name=machineId]').count(),0);
 } else {
    await page.selectOption('[name=castingCell]','SYN-1');
    assert.equal(await page.locator('[name=machineId]').count(),1);
    await page.check('[name=machineId][value="1"]');
    await page.fill('[name=produced]','10');
    assert.equal(await page.locator('[name=modelId] option').count(),2);
    await page.selectOption('[name=modelId]','1');
    await page.check('[name=dieId][value="11"]');
    await page.selectOption('[name=castingCell]','SYN-2');
    assert.equal(await page.inputValue("[name=modelId]"),"");
    assert.equal(await page.locator("[name=dieId]:checked").count(),0);
 }
 assert.deepEqual(state.errors,[]);
 assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
 console.log('PASS daily',mode);
 await context.close();
}
}finally{await b.close()}})().catch(e=>{console.error(e);process.exitCode=1});
