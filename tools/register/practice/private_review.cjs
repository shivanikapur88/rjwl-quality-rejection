// Offline, read-only browser checks. Do not print private catalogue values.
const { chromium }=require('playwright'), {pathToFileURL}=require('url');
const path=process.argv[2], html=require('fs').readFileSync(path,'utf8');
const data=JSON.parse(html.split('const data=')[1].split(', columns=')[0]);
const check=(ok,msg)=>{if(!ok)throw Error(msg)};
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
 for(const stage of ['MC','GDC']){
 const s=data.stations.find(s=>s.stage===stage), p=await b.newPage({viewport:{width:stage==='MC'?390:800,height:980}});
 p.setDefaultTimeout(12000);
 let errors=0; p.on('pageerror',()=>errors++);
 await p.context().setOffline(true);
 if(process.env.INTERCEPT){const url='http://127.0.0.1:5198/';await p.route('**/*',r=>r.request().url()===url?r.fulfill({body:html,contentType:'text/html'}):r.abort());await p.goto(url)}else await p.goto(pathToFileURL(path).href);
 if(stage==='GDC'){
   p.on('dialog',d=>d.accept());
   await p.click('#lang');await p.waitForLoadState('load');
 }
 check(!/SYN-(M1|G1|MODEL-P83)\b/.test(await p.locator('#help').textContent()),'sample identifiers in instructions');
 await p.click('#reviewToggle');
 const n=await p.locator('#matches li').count();
 check(n===data.models.length+data.stations.filter(t=>['MC','GDC'].includes(t.stage)).reduce((a,t)=>a+t.machines.length,0),'master list');
 await p.fill('#lookup','___absent___');check(await p.locator('#matches li').count()===0,'search');
 await p.click('#reviewToggle');
 await p.check('[name=station][value='+s.code+']');await p.check('[name=shift][value=S1]');
 await p.locator('#app form button[type=submit]').first().click();
 await p.getByRole('button',{name:stage==='MC'?'Reject':'रिजेक्ट',exact:true}).first().click();
 await require('./previous-form.cjs')(p);
 await p.check('[name=category][value='+(stage==='MC'?'MR':'Casting')+']');
 if(stage==='GDC')for(const x of await p.locator('input[name=defect]').evaluateAll(a=>a.map(i=>[i.value,i.disabled])))check(x[1]===/^(hub|spoke) crack\b/i.test(x[0]),'a crack heading that awaits the plant');
 const machines=p.locator('input[name=machineId]');
 const byCell=stage==='GDC' && data.reviewCells?.length;
 const options=byCell ? data.reviewCells : [null];
 for(const cell of options){
  if(byCell)await p.selectOption('[name=castingCell]',cell);
  const expected=s.machines.filter(m=>!byCell || m.reviewCell===cell);
  const seen=await machines.evaluateAll(ms=>ms.map(m=>Number(m.value)));
  check(seen.length===expected.length && expected.every(m=>seen.includes(m.id)),'station or cell machine list');
  if(byCell)check(await p.locator('input[name=machineId]:checked').count()===0,'previous machine retained');
  if(!seen.length)continue;
  await machines.first().check();
  if(await p.locator('.machineFind input').count()){
   await p.fill('.machineFind input','___absent___');
   check(await p.locator('input[name=machineId]:visible').count()===1,'keep selection');
   await p.fill('.machineFind input','');
  }
 }
 for (const m of data.models){
 await p.selectOption('[name=modelId]',String(m.id));
 const ids=await p.locator('input[name=dieId]').evaluateAll(a=>a.map(x=>+x.value));
 check(ids.length===m.dies.length&&m.dies.every(d=>ids.includes(d.id)),'cavities');
 }
 check(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),'overflow');
 check(!errors,'page errors');
 console.log(stage,'PASS',s.machines.length,'machines',data.models.length,'models');
 await p.close();
 }
 }finally{await b.close()}
})().catch(e=>{console.error(e.name,e.message.slice(0,75));process.exitCode=1});
