const { chromium }=require('playwright'),assert=require('node:assert/strict');
(async()=>{
const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
try{
 const page=await b.newPage({viewport:{width:800,height:1280}});
 const url='http://127.0.0.1:5119/';
 await page.route('**/*',r=>r.request().url()===url?r.fulfill({path:process.argv[2]+'/01-TRY-IN-BROWSER.html',contentType:'text/html'}):r.abort());
 await page.goto(url);await page.context().setOffline(true);
 await page.click('#reportDemo > summary');
 await page.evaluate(()=>{window.print=()=>{const c=document.querySelector('.mgPrint').cloneNode(true);queueMicrotask(()=>document.body.append(c))}});
 await page.click('.mgPanel button');
 await page.locator('.mgPrint').waitFor({state:'attached'});
 await page.emulateMedia({media:'print'});
 assert.equal(await page.locator('.mgPrint details[open]').count(),9);
 await page.pdf({format:'A4',path:process.argv[2]+'/Management-review.pdf',margin:{top:'12mm',bottom:'12mm',left:'12mm',right:'12mm'}});
} finally {await b.close()}
})()
