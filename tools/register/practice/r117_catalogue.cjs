// Export the actual private practice choices for local review. Never publish the output.
const fs=require('node:fs'),path=require('node:path'),assert=require('node:assert/strict');
const {chromium}=require('playwright');
(async()=>{
 const target=process.argv[3],base='http://127.0.0.1:5198/';
 for(let p=fs.realpathSync(path.dirname(target));;p=path.dirname(p)){
   assert(!fs.existsSync(path.join(p,'.git','HEAD'))&&!fs.statSync(path.join(p,'.git'),{throwIfNoEntry:false})?.isFile(),'Use a private output folder outside Git');
   if(path.dirname(p)===p)break;
 }
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
  const page=await browser.newPage({timezoneId:'Asia/Kolkata'});
  await page.route('**/*',r=>r.request().url()===base?r.fulfill({path:process.argv[2],contentType:'text/html'}):r.abort());
  await page.context().setOffline(true);
  await page.goto(base);
  const data=await page.evaluate(async()=> (await fetch('/api/register/catalogue')).json());
  const sections={'GDC-CAST':'GDC','PO-INSP':'PO','MC-LINE':'MC','PT-INSP':'PT','FI-INSP':'FI'};
  const rows=[];
  for(const [station,stage] of Object.entries(sections)){
   const n=new Map();
   if(stage==='GDC')rows.push([stage,'Warm-up',1,'Warm-up','Category']);
   for(const x of data[station]){
    if(x.category==='ReworkOperation')continue;
    const group=x.category==='ReworkCause'?x.operation:x.category;
    n.set(group,(n.get(group)||0)+1);
    rows.push([stage,group,n.get(group),x.name,x.category==='ReworkCause'?'Rework':/^Post-op/.test(x.name)?'Example':'Defect']);
   }
  }
  const own=JSON.parse(fs.readFileSync(process.argv[2],'utf8').split('const data=')[1].split(', columns=')[0]).makerOperations;
  assert.equal(rows.filter(x=>x[4]==='Rework').length,own.reduce((n,o)=>n+o.causes.length,0));   // every cause of the page's own list
  fs.writeFileSync(target,JSON.stringify(rows),{flag:'wx',mode:0o600});
  console.log(rows.length,'review choices');
 }finally{await browser.close()}
})().catch(e=>{console.error(e.name,e.actual,e.expected,e.stack.split('\n').find(x=>x.includes('r117_catalogue.cjs')));process.exitCode=1});
