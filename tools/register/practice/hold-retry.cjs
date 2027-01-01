// Synthetic browser only. Definite conflict must be editable. Uncertain delivery keeps its ID.
const {chromium}=require('playwright');
const assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  const page=await browser.newPage({viewport:{width:800,height:1280}});
  const url='http://127.0.0.1:5180/';
  page.setDefaultTimeout(12000);
  await page.route('**/*',r=>r.request().url()===url?r.fulfill({path:process.argv[2]+'/01-TRY-IN-BROWSER.html',contentType:'text/html'}):r.abort());
  await page.goto(url);await page.context().setOffline(true);
  const button=name=>page.getByRole('button',{name,exact:true}).first().click();
  await page.check('[name=station][value="MC-LINE"]');
  await page.check('[name=shift][value=S1]');
  await page.click('#app form button[type=submit]');
  await button('Reject'); await require('./previous-form.cjs')(page);
  await page.check('[name=category][value=MR]');
  await page.evaluate(()=>{
   const send=window.fetch;
   window.attempts=[];
   window.fetch=(url,opts)=>{
    if(String(url).endsWith('/issues')&&opts.method==='POST'){
     window.attempts.push(JSON.parse(opts.body));
     if(window.attempts.length===1)return Promise.resolve(new Response('{}',{status:409}));
    }
    return send(url,opts);
   };
  });
  await button('Record HOLD');
  await page.fill('#holdTag','SYN-BUSY');
  await page.selectOption('#holdModel',{label:'SYN-MODEL-P83'});
  await page.click('#dlgOk');
  await page.getByText(/HOLD was refused/).first().waitFor();
  await page.fill('#holdTag','SYN-AVAILABLE');
  await page.click('#dlgOk');
  await page.getByRole('button',{name:'View HOLD'}).waitFor();
  assert.deepEqual(await page.evaluate(()=>window.attempts.map(x=>x.ref)),['SYN-BUSY','SYN-AVAILABLE']);
  console.log('PASS corrected refused tag on same draft');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
