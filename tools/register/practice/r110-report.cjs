// Exercise the real report renderer with synthetic exceptions absent from
// the normal demonstration. Only the in-memory example changes.
const fs=require('node:fs'), assert=require('node:assert/strict');
const {chromium}=require('playwright');
const dir=process.argv[2], base='http://127.0.0.1:5198/';
const html=fs.readFileSync(dir+'/01-TRY-IN-BROWSER.html','utf8');
const marker="document.querySelector('#reportDemo').append(managementPanel(";
assert(html.includes(marker));
const start=html.indexOf(marker)+marker.length, end=html.indexOf('));\n',start);
const report=JSON.parse(html.slice(start,end));
assert(report.synthetic);
const parts=report.tables.find(t=>t.name==='Plant Head review').breakdown;
const section=name=>parts.find(t=>t.name===name);
const combined='Conflicting counts · Missing production · Check deductions · Rejects at zero';
section('Machining MR • production-day baseline').rows=[['SYN',1,1,2,'Conflicting counts'],['Total',1,1,2,combined]];
section('All approved decisions since baseline').rows=[['SYN','SYN / S1','Rejection amendment','SYN-A → SYN-B','Review',1,'2036-09-02 12:00:00']];
section('Machining movements by decision').rows=[['SYN-B','MR',1,2,1]];
section('Other activity since baseline').rows=[['SYN-B','Rework operations',1,2,1]];
section('Movement reconciliation').rows=[['MR',0,0,0,'Matched'],['MR',1,2,1,'Review']];
const counts=report.tables.flatMap(t=>t.breakdown||[]).find(t=>t.name==='MC | Approved counts');
counts.rows=['Missing production','Zero production','Mixed basis'].map(v=>['Model','SYN',1,0,null,v,'']);
// R126: rejects on a day without a count, in the summary and in the state of the stage
const summary=report.tables.find(t=>t.name==='Executive summary').breakdown;
summary.find(t=>t.name==='Data completeness').rows=[['Exceptions','Review required'],['Production on reject days','Incomplete']];
summary.find(t=>t.name==='Rejects on days without a count').rows=[['2036-09-02','S1','PO','SYN-LATE / 1','Casting',1,'No count that day','SYN-BOOKING-1'],
 [null,null,null,null,null,3,'3 more bookings. See Rejects outside the analysis rate.',null]];
report.tables.find(t=>t.name==='Stage performance').rows=[['PO',2,200,null,1,'No count on some days']];
const body=html.slice(0,start)+JSON.stringify(report)+html.slice(end);
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
  for(const hi of [false,true]){
   const page=await b.newPage({viewport:{width:360,height:800}});
   const errors=[];
   page.on('pageerror',e=>errors.push(e.message));
   await page.route('**/*',route=>route.request().url()===base?route.fulfill({body,contentType:'text/html'}):route.abort());
   await page.goto(base);
   if(hi){page.once('dialog',d=>d.accept());await page.click('#lang');await page.waitForSelector('html[lang=hi] .support');}
   const root=page.locator('#reportDemo');
   await root.locator('.mgPanel').waitFor({state:'attached',timeout:12000});
   await root.evaluate(el=>{el.open=true;for(const d of el.querySelectorAll('details'))d.open=true});
   const source=root.locator('tr').filter({has:page.locator('td:nth-child(2)',{hasText:/^SYN$/})}).locator('td:nth-child(6).mgWarning');
   assert.equal(await source.count(),3);
   if(hi)assert((await source.allTextContents()).every(s=>/[\u0900-\u097f]/.test(s)));
   const detail=root.locator('details').filter({hasText:'SYN-A → SYN-B'});
   assert.equal(await detail.count(),1);
   const warnings=await detail.locator('td.mgWarning').evaluateAll(cells=>cells.map(c=>[c.textContent,getComputedStyle(c).backgroundColor]));
   for(const label of hi?['गिनती में अंतर है','गिनती में अंतर है · उत्पादन दर्ज नहीं है · कटौती जाँचें · शून्य उत्पादन पर रिजेक्ट','जाँच करें']:['Conflicting counts',combined,'Review']){
    assert(warnings.some(([v,color])=>v===label && color==='rgb(255, 237, 204)'),JSON.stringify(warnings));
   }
   const reason=detail.locator('tr').filter({hasText:'SYN-A → SYN-B'}).locator('td').nth(4);
   assert.equal(await reason.textContent(),'Review');
   assert.doesNotMatch(await reason.getAttribute('class')||'',/mgWarning/);   // R127: words are aligned left by a class; a plain Review has no warning colour
   if(hi){
    const headings=await detail.locator('h3,th').allTextContents();
    for(const part of parts.slice(0,5))for(const key of [part.name,...part.columns])
     assert(!headings.includes(key),'Untranslated '+key);
    assert((await detail.textContent()).includes('रिजेक्ट · संशोधन'));
   }
   const late=root.locator('tr').filter({hasText:'SYN-LATE / 1'}).locator('td');
   assert.deepEqual([await late.nth(6).textContent(),await late.nth(7).textContent()],[hi?'उस दिन की गिनती नहीं है':'No count that day','SYN-BOOKING-1']);
   for(const text of hi?['कुछ दिनों की गिनती नहीं है','अधूरा']:['No count on some days','Incomplete'])
    assert(await root.locator('td.mgWarning').filter({hasText:text}).count()>0,'Not marked: '+text);
   const more=await root.locator('td').filter({hasText:hi?'3 और बुकिंग':'3 more bookings'}).count(); assert.equal(more,1);
   assert.deepEqual(errors,[]);
   console.log('PASS report headings, combined warnings, totals and raw reason',hi?'Hindi':'English');
   await page.close();
  }
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
