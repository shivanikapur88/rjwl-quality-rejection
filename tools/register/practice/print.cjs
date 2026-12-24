const { chromium }=require('playwright'),assert=require('node:assert/strict');
// a second argument names the period on the pages of a report that is not the worked shift
const period=/^[\d-]+$/.test(process.argv[3]||'')?process.argv[3]:'';
(async()=>{
const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
try{
 const page=await b.newPage({viewport:{width:800,height:1280}});
 const url='http://127.0.0.1:5119/';
 await page.route('**/*',r=>r.request().url()===url?r.fulfill({path:process.argv[2]+'/01-TRY-IN-BROWSER.html',contentType:'text/html'}):r.abort());
 await page.goto(url);await page.context().setOffline(true);
 await page.click('#reportDemo > summary');
 await page.evaluate(()=>{window.print=()=>{const c=document.querySelector('.mgPrint').cloneNode(true);queueMicrotask(()=>document.body.append(c))}});
 await page.locator('.mgPanel > button',{hasText:process.argv[4]==='summary'?'Print summary':'Print or save PDF'}).click();
 await page.locator('.mgPrint').waitFor({state:'attached'});
 await page.emulateMedia({media:'print'});
 assert.equal(await page.locator('.mgPrint details[open]').count(),process.argv[4]==='summary'?8:20);
 await page.evaluate(p=>{document.title=p?'Rejection management report · '+p+' · Synthetic example':'Machining Management Review · Synthetic Worked Shift'},period);
 // Start the close-out review on a fresh page with queues and rework activity.
 await page.addStyleTag({content:'@media print { .mgPrint h3 {break-after:avoid} }'});
 await page.pdf({format:'A4',displayHeaderFooter:true,headerTemplate:'<span></span>',
   footerTemplate:'<div style="display:flex;width:100%;justify-content:space-between;margin:0 12mm;font:9px Arial;color:#123954"><span>QUALITY &nbsp; / &nbsp; '+(period?'SYNTHETIC EXAMPLE &nbsp; · &nbsp; '+period:'MACHINING &nbsp; · &nbsp; SYNTHETIC WORKED SHIFT')+'</span><span>Management review &nbsp; · &nbsp; <span class="pageNumber"></span> of <span class="totalPages"></span></span></div>',path:process.argv[2]+'/'+(process.argv[4]==='summary'?'Summary':'Management-review')+'.pdf',margin:{top:'12mm',bottom:'12mm',left:'12mm',right:'12mm'}});
} finally {await b.close()}
})()
