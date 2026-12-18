// Disposable synthetic, legacy two-level S1/S2 server only. Run after r98-connected.
const assert = require('node:assert/strict');
const {chromium} = require('playwright');
const {PW} = require('../e2e/seed.js');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
const btn=(page,name)=>page.getByRole('button',{name,exact:true}).first();
const keys=page=>page.evaluate(()=>Object.keys(localStorage).filter(k=>k.startsWith('qr.recovery.')));
async function run(browser,mode) {
  const ctx=await browser.newContext({viewport:{width:360,height:800},timezoneId:'Asia/Kolkata'});
  ctx.setDefaultTimeout(25000);
  const errors=[];
  async function open(){
    const p=await ctx.newPage();
    p.on('pageerror',e=>errors.push(e.message));
    await p.goto(base+'/register/');
    await p.fill('#user','op.mc');
    await p.fill('#pass',PW);
    const wait=p.waitForResponse(r=>r.url().includes('/api/register/context')&&r.ok());
    await p.click('#loginForm button[type=submit]');
    const {context,calendar}=await (await wait).json();
    assert.equal(context.synthetic,true);
    if(!context.openShift){
      await p.check('[name=station][value=MC-LINE]');
      await p.check('[name=shift][value='+calendar.currentShift+']');
      await p.click('#app form button[type=submit]');
    }
    await p.waitForSelector('.shiftWork');
    return p;
  }
  try {
    const a=await open();
    const b=await open();
    await btn(b,'Reject').click();
    await btn(a,'Change station').click();
    const next=a.locator('[name=shift]:not(:checked)').first();
    await next.check();
    const target=await a.locator("[name=shift]:checked").inputValue();
    let status;
    await a.route('**/api/register/shift/start',async route=>{
      const response=await route.fetch();status=response.status();
      console.log('Start',target,status);
      await route.abort();
    });
    await a.click('#app form button[type=submit]');
    for(let i=0;status===undefined && i<250;i++) await a.waitForTimeout(100);
    assert.equal(status,200);
    await b.fill('[name=remarks]','SYN-lost-start');
    await btn(b,'Keep draft').click();
    await b.locator('#toast:visible').waitFor();
    const rows=(await keys(b)).length;
    console.log('Other tab after Keep',rows,await b.locator('#toast').innerText());
    const c=await open();
    console.log('Fresh view earlier',await c.locator('.earlierDrafts summary').count(),'active',await btn(c,'Resume draft').count());
    assert.deepEqual(errors,[]);
    assert.equal(rows,0,'no draft for a superseded attendance');
  }finally{await ctx.close()}
}
(async()=>{const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});try{await run(b)}finally{await b.close()}})()
