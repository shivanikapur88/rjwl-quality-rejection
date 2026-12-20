// Usage: node practice-drafts.cjs <synthetic practice kit folder>. No live connections.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('node:path');
(async()=>{
const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
try{
const c=await b.newContext();const url='http://127.0.0.1:5198/';
await c.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.resolve(process.argv[2],'01-TRY-IN-BROWSER.html'),contentType:'text/html'}):r.abort());
await c.addInitScript(()=>Object.defineProperty(navigator,'locks',{value:undefined}));
const pp=await Promise.all([c.newPage(),c.newPage()]);
await Promise.all(pp.map(p=>p.goto(url)));
const write=(p,id,draftId)=>p.evaluate(async({id,draftId})=>{
 try{await Outbox.save({owner:'SYN-A',id,draftId});return 'saved'}catch(e){return e.consumed?'used':e.name}
},{id,draftId});
const hold=(p,id,tag)=>p.evaluate(async({id,tag})=>(await Outbox.holdDraft('SYN-A',id,{id:tag})).hold?'hold':'used',{id,tag});
for(let i=0;i<8;i++){
const r=await Promise.all([write(pp[0],'SYN-a'+i,'d'+i),write(pp[1],'SYN-b'+i,'d'+i)]);
assert.deepEqual(r.sort(),['saved','used']);
const h=await Promise.all([hold(pp[0],'h'+i,'T'+i),write(pp[1],'SYN-c'+i,'h'+i)]);
assert.equal(h.filter(x=>x==='used').length,1);
assert(h.includes('hold')||h.includes('saved'));
}
assert.equal(await write(pp[0],'SYN-X','fresh'),'saved');
assert.equal(await write(pp[0],'SYN-X','bad'),'ConstraintError');
assert.equal(await write(pp[1],'SYN-Y','bad'),'saved');
assert.equal(await hold(pp[0],'q','request'),'hold');
await pp[0].evaluate(()=>Outbox.releaseRefusedHold('SYN-A','q','wrong'));
assert.equal(await write(pp[1],'SYN-Z','q'),'used');
await pp[0].evaluate(()=>Outbox.releaseRefusedHold('SYN-A','q','request'));
assert.equal(await write(pp[1],'SYN-Z','q'),'saved');
console.log('PASS 8 simultaneous saves, 8 HOLD versus Save, rollback, matching and mismatched releases');
}finally{await b.close()}
})().catch(e=>{console.error(e.message.slice(0,120));process.exitCode=1})
