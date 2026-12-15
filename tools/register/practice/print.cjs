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
 await page.evaluate(()=>{document.title='Machining Management Review · Synthetic Worked Shift'});
 // Start the close-out review on a fresh page with queues and rework activity.
 await page.addStyleTag({content:'@media print { .mgPrint details:nth-of-type(7) {break-before:page} .mgPrint h3 {break-after:avoid} .mgPrint .mgScroll {break-inside:avoid} }'});
 await page.pdf({format:'A4',displayHeaderFooter:true,headerTemplate:'<span></span>',
   footerTemplate:'<div style="display:flex;width:100%;justify-content:space-between;margin:0 12mm;font:9px Arial;color:#123954"><span>QUALITY &nbsp; / &nbsp; MACHINING &nbsp; · &nbsp; SYNTHETIC WORKED SHIFT</span><span>Management review &nbsp; · &nbsp; <span class="pageNumber"></span> of <span class="totalPages"></span></span></div>',path:process.argv[2]+'/Management-review.pdf',margin:{top:'12mm',bottom:'12mm',left:'12mm',right:'12mm'}});
} finally {await b.close()}
})()
