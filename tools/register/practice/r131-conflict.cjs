// Fixture responses only. No changes to the tablet code or to a server.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),fs=require('fs');
(async()=>{
 const dir=process.argv[2], raw=fs.readFileSync(dir+'/01-TRY-IN-BROWSER.html','utf8');
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
 const p=await b.newPage({timezoneId:'Asia/Kolkata',viewport:{width:390,height:930}});
 p.setDefaultTimeout(40000);
 const url='http://127.0.0.1:52399/fixture?andon=demo';
 await p.route('**/*',r=>r.request().url()===url?r.fulfill({contentType:'text/html',body:raw}):r.abort());
 await p.goto(url);
 const ids=await p.evaluate(async()=>{
   const orig=window.fetch;
   const ctx=await (await orig('/api/register/context')).json(),available=ctx.context;
   const station=available.stations.find(x=>x.stage==='GDC');
   const models=(await (await orig('/api/register/models')).json());
   const [a,b]=models.filter(x=>x.isActive&&x.dies.some(d=>d.isActive));
   const row={day:ctx.calendar.productionDate,cell:'SYN-CELL-1',modelId:a.id,dieId:a.dies.find(d=>d.isActive).id,machineId:station.machines[0].id};
   window.fetch=async(path,options)=>{
     const name=String(path);
     if(name.includes('production-preview'))return new Response(JSON.stringify({state:'allocation',signal:{...row,source:'GDC',run:'synthetic',actual:200,modelId:b.id,shift:'S1',at:new Date().toISOString()}}));
     const res=await orig(path,options);
     if(name.includes('/register/context')){
       const body=await res.json();body.context.dailyCells=[row];body.context.dailyRequired=true;return new Response(JSON.stringify(body));
     }
     return res;
   };
   return [a.id,b.id];
 });
 await p.check('[name=station][value=GDC-CAST]');await p.check('[name=shift][value=S1]');await p.click('#app form button[type=submit]');
 await p.click('#new-Rejection');await p.check('[name=category][value=Casting]');
 if(!(await p.locator('[name=machineId]').count()))await p.selectOption('[name=castingCell]','SYN-CELL-1');
 await p.locator('[name=machineId]').first().check();
 await p.getByText(/Published allocation:/).first().waitFor();
 assert.equal(await p.inputValue('[name=modelId]'),'');
 for(const id of ids)assert.equal(await p.locator('[name=modelId] option[value="'+id+'"]').count(),1);
 assert.equal(await p.inputValue('[name=castingDate]'),'');
 assert.equal(await p.locator('[name=castingShift]:checked').count(),0);
 assert.equal(await p.locator('[name=quantity]').count(),0);
 console.log('PASS GDC asks for a choice, casting date and shift remain manual, one wheel');
 }finally{await b.close();}
})().catch(e=>{console.error(e.message.slice(0,400));process.exitCode=1;});
