// Use only a fresh local disposable R98 synthetic API with the seeded MC operator.
const {chromium}=require('playwright'), assert=require('node:assert/strict');
const {PW}=require('../e2e/seed.js');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
const button=(p,name)=>p.getByRole('button',{name,exact:true}).first();
const draft=async (p,val)=>{
 await button(p,'Reject').click(); await p.check('[name=category][value=MR]'); await p.fill('[name=remarks]',val);
 await button(p,'Keep draft').click(); await button(p,'Resume draft').waitFor();
};
async function run(browser,test){
 const ctx=await browser.newContext({timezoneId:'Asia/Kolkata',viewport:{width:800,height:1280}});
 ctx.setDefaultTimeout(10000);
 try{
 if(test==='no-locks')await ctx.addInitScript(()=>Object.defineProperty(navigator,'locks',{value:undefined}));
 const open=async()=>{
 const p=await ctx.newPage(); await p.goto(base+'/register/');
 await p.fill('#user','op.mc'); await p.fill('#pass',PW);
 const resp=p.waitForResponse(r=>r.url().includes('/api/register/context')&&r.ok());
 await p.click('#loginForm button[type=submit]');const d=await(await resp).json();assert.equal(d.context.synthetic,true);
 if(!d.context.openShift){await p.check('[name=station][value=MC-LINE]');await p.check('[name=shift][value='+d.calendar.currentShift+']');await p.click('#app form button[type=submit]')}
 await p.waitForSelector('.shiftWork');return p;
 };
 const a=await open();
 if(test==='overlap'){
 const b=await open();
 for (const p of [a,b]) {
   await button(p,'Change station').click();
   await p.locator('[name=shift]:not(:checked)').first().check();
 }
 let release;const hold=new Promise(r=>release=r);
 await a.route('**/api/register/shift/start',async route=>{await hold;await route.continue()});
 const sent=a.waitForRequest(r=>r.url().endsWith('/shift/start'));
 await a.click('#app form button[type=submit]');await sent;
 const second=b.waitForResponse(r=>r.url().endsWith('/shift/start'));
 await b.click('#app form button[type=submit]');
 const secondReply=await second; assert.equal(secondReply.status(),200);const active=(await secondReply.json()).id;assert.ok(active);await b.waitForSelector('.shiftWork');
 await draft(b,'SYN-pending-first');await b.close();
 const first=a.waitForResponse(r=>r.url().endsWith('/shift/start'));
 release();const firstReply=await first; assert.equal(firstReply.status(),200); assert.equal((await firstReply.json()).id,active);
 await a.waitForSelector('.shiftWork');const c=await open();
 console.log('overlap fresh resume buttons',await button(c,'Resume draft').count(),'read-only',await c.locator('.earlierDrafts').count());
 assert.equal(await button(c,'Resume draft').count(),1,'Start stranded a newer draft');return;
 }
 if(test==='no-locks'){
 await draft(a,'SYN-original');const b=await open();
 for (const p of [a,b]) {await button(p,'Resume draft').click();await p.waitForSelector('[name=remarks]')}
 await b.fill('[name=remarks]','SYN-edited');await button(b,'Keep draft').click();await button(b,'Resume draft').waitFor();await b.close();
 await button(a,'Keep draft').click();
 await a.locator('#toast').filter({hasText:'This draft changed'}).waitFor();
 assert.equal(await a.inputValue('[name=remarks]'),'SYN-original');
 const c=await open();await button(c,'Resume draft').click();
 console.log('no-locks fresh remarks after stale Keep',await c.inputValue('[name=remarks]'));assert.equal(await c.inputValue('[name=remarks]'),'SYN-edited');return;
 }
 if(test==='discard'){
 await draft(a,'SYN-first'); const b=await open();
 await button(a,'Discard draft').click();await button(a,'Discard changes').waitFor();
 await button(b,'Resume draft').click();await b.fill('[name=remarks]','SYN-edited');
 await button(b,'Keep draft').click();await button(b,'Resume draft').waitFor();await b.close();
 const exists=()=>a.evaluate(()=>Object.keys(localStorage).some(k=>k.startsWith('qr.recovery.')&&localStorage[k].includes('SYN-edited')));
 assert(await exists()); await button(a,'Discard changes').click();await a.waitForSelector('#dlg[open]',{state:'hidden'});
 const c=await open();console.log('stale discard, edited draft remains',await exists(),'resume buttons',await button(c,'Resume draft').count());assert(await exists(),'Discard removed an unseen revision');return;
 }
 const b=await open(), idle=await open();
 await button(b,'Reject').click();
 const refreshed=idle.waitForResponse(r=>r.url().endsWith('/api/register/context') && r.ok());
 if(test==='switch'){
 await button(a,'Change station').click();
 await a.locator('[name=shift]:not(:checked)').first().check();
 const res=a.waitForResponse(r=>r.url().endsWith('/shift/start'));
 await a.click('#app form button[type=submit]');assert.equal((await res).status(),200);await a.waitForSelector('.shiftWork');
 }else{
 await button(a,'Hand over / close my shift').click();await button(a,'Close my shift').click();
 const res=a.waitForResponse(r=>r.url().endsWith('/shifts/close'));await button(a,'Confirm handover').click();assert.equal((await res).status(),200);await a.waitForSelector('select[name=date]');
 }
 const refreshedShift=(await (await refreshed).json()).context.openShift;
 if(test==='close'){
   assert.equal(refreshedShift,null);
   await idle.waitForSelector('select[name=date]');
 } else {
   assert.ok(refreshedShift?.id);
   await idle.waitForSelector('.shiftWork');
 }
 await b.check('[name=category][value=MR]');
 await b.fill('[name=remarks]','SYN-late-'+test);
 await button(b,'Keep draft').click();
 await b.locator('#toast').filter({hasText:'This shift changed or ended'}).waitFor();
 assert.equal(await b.inputValue('[name=remarks]'),'SYN-late-'+test);
 assert.equal(await b.evaluate(()=>Object.keys(localStorage).some(k=>k.startsWith('qr.recovery.'))),false);
 }finally{await ctx.close()}
}
(async()=>{const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});try{for(const t of ['discard','no-locks','overlap','switch','close']){
    await run(browser,t);
    console.log('PASS R98',t);
  }}finally{await browser.close()}})().catch(e=>{console.error(e);process.exitCode=1});
