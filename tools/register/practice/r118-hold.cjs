const {chromium}=require('playwright');
(async()=>{
const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
try{
const p=await browser.newPage({timezoneId:'Asia/Kolkata'});
const url='http://127.0.0.1:5198/';
await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:process.argv[2],contentType:'text/html'}):r.abort());
await p.context().setOffline(true);
await p.goto(url);
console.log(await p.evaluate(async()=>{
const d=JSON.parse(document.documentElement.innerHTML.split('const data=')[1].split(', columns=')[0]);
const model=d.models[0];
const post=async(path,b)=>{const a=await fetch('/api/register/'+path,{method:'POST',body:JSON.stringify(b)});if(a.status>=400)throw Error('mock '+a.status);return a.json()};
const date='2026-12-10',id='syn-1';
const start=(shiftCode,productionDate=date)=>post('shift/start',{stationCode:'MC-LINE',productionDate,shiftCode});
const read=async()=> (await (await fetch('/api/register/issues')).json()).find(x=>x.id===id);
await start('S1');
await post('issues',{id,issue:8,date,shift:'S1',station:'MC-LINE',ref:'SYN-1'});
await start('S2');
await post('issues/'+id+'/resolve',{modelId:model.id,cavity:model.dies[0].cavityNo});
const r=await read();
if(r.practiceEarlier!==false||r.resolved!=='2026-12-10T15:15:00.000Z')throw Error('Wrong shift');
await start('S1','2026-12-11');
if(!(await read()).practiceEarlier)throw Error('Earlier confirmation missing');
return 'PASS S1 placement, S2 confirmation and next-day warning';
}));
}finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
