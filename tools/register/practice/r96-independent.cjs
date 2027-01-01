// Independent boundary and negative fixtures. Run on the synthetic build only.
// node tools/register/practice/r96-independent.cjs <synthetic kit folder>
const fs = require('node:fs'), path = require('node:path'), vm = require('node:vm');
const assert = require('node:assert/strict');
const {chromium} = require('playwright');
const source = fs.readFileSync(path.join(__dirname,'../../../src/Quality.Api/wwwroot/register/b14/register.js'),'utf8');
const health = source.slice(source.indexOf('function shiftHealth('),source.indexOf('function progressPanel('));
const read = file => fs.readFileSync(path.join(process.argv[2], file),'utf8');
async function check(shift,now,expected,drift,space,online) {
  const ctx={}, clockSamples=new WeakMap([[ctx,{ms:Date.now()-drift,tick:0}]]);
  let poll, disposed=false;
  const env={
    S:{ctx,cal:{shifts:[{shiftCode:'S2',startTime:'18:00:00'},{shiftCode:'S1',startTime:'06:00:00'}]}},
    el:()=>({classList:{toggle(name,flag){assert.equal(name,'healthy');assert.equal(flag,online);}},isConnected:true,append(...children){this.children=children}}),
    tr:x=>x,T:(s,...args)=>s.replace(/\{(\d+)\}/g,(_,n)=>args[n]),fmtN:String,
    visitPreview:()=>false, isoDay:()=>true, plantMinute:()=>now, addDays:()=>'2031-06-04',
    setInterval:f=>{poll=f}, clearInterval:()=>{disposed=true},queueMicrotask:()=>{},
    navigator:{onLine:online,storage:space==null?null:{estimate:async()=>({usage:500,quota:500+space})}},
    performance:{now:()=>0},clockSamples
  };
  const fixed = clockSamples.get(ctx).ms+drift;
  const view=vm.runInNewContext(health+';shiftHealth(k)',{...env,k:{date:'2031-06-03',shift},Date:class extends Date {static now(){return fixed}}});
  await poll();
  const [state,capacity,alert]=view.children;
  assert.equal(state.textContent.startsWith('Network'),online);
  assert.equal(capacity.className==='lowSpace',space!=null && space<10485760);
  if(space==null)assert.match(capacity.textContent,/unknown/);
  assert.equal(alert.textContent.includes('ends at'),expected==='near');
  assert.equal(alert.textContent.includes('Outside'),expected==='outside');
  assert.equal(alert.textContent.includes('Clock differs'),Math.abs(drift)>120000);
  view.isConnected=false; await poll();assert(disposed);
}
(async()=>{
  for(const [s,d,h] of [['S1','03',17],['S2','04',5]]){
    const t='2031-06-'+d+'T'+String(h).padStart(2,'0');
    await check(s,t+':49','normal',120000,10485760,true);
    await check(s,t+':50','near',120001,10485759,false);
    await check(s,t.slice(0,-2)+String(h+1).padStart(2,'0')+':00','outside',-120001,null,true);
  }
  console.log('PASS S1 and overnight S2, ten-minute boundaries, clock drift, quota, offline and disposal');
  // A legacy tablet report has its own storage namespace and no active shift.
  const reader=source.slice(source.indexOf('async function problemList('),source.indexOf('const deskPath ='));
  const store=Object.create({getItem(key){return this[key]}});
  const before={id:'SYN-local',owner:'SYN-a',issue:0,at:'2031-06-03T03:00:00Z'};
  store['reports.'+before.id]=JSON.stringify(before);
  store['reports.SYN-other']=JSON.stringify({...before,id:'SYN-other',owner:'SYN-b'});
  const original=JSON.stringify(store);
  let shown;
  const identity=v=>v;
  await vm.runInNewContext(reader+';problemList(false)',{
    S:{visit:1},issuePrefix:()=>'reports.',owner:()=>'SYN-a',localStorage:store,
    el:(tag,attrs,...items)=>({tag,attrs,items}),raw:identity,fmtTime:identity,fmtShortAt:identity,
    issues:['Missing defect'],issuePlace:()=>'',localOnly:'',ask:d=>{shown=d},toast:m=>assert.fail(m)
  });
  assert.deepEqual(Array.from(shown.body.slice(1),r=>r.attrs.id),['report-SYN-local']);
  assert.equal(JSON.stringify(store),original);
  console.log('PASS earlier tablet reports, owner isolation, no active shift, read-only');
  const html=read('01-TRY-IN-BROWSER.html');
  const start=html.indexOf('.append(managementPanel({');
  assert(start>0);
  const a=html.indexOf('{',start), b=html.indexOf('));\n',a);
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try{
    for(const scenario of ['matching','wrong machine','missing','total']){
      const report=JSON.parse(html.slice(a,b));assert.equal(report.synthetic,true);
      const heat=report.tables.find(t=>t.name==='Machine defect heatmap');
      const detail=heat.breakdown.find(t=>t.name==='MR detail');
      const row=detail.rows.find(r=>r[4]===heat.rows[0][1]);
      if(scenario==='wrong machine')row[2]='SYN-OTHER';
      if(scenario==='missing')row[5]=null;
      if(scenario==='total')report.tables.find(t=>t.name==='Defect Pareto').rows[0][1]++;
      const p=await browser.newPage(),url='http://127.0.0.1:5183/';
      await p.context().setOffline(true);
      await p.route('**/*',r=>r.request().url()===url?r.fulfill({body:html.slice(0,a)+JSON.stringify(report)+html.slice(b),contentType:'text/html'}):r.abort());
      await p.goto(url);await p.click('#reportDemo > summary');
      await p.locator('details').filter({has:p.locator('.mgDrill')}).last().locator('summary').first().click();
      await p.locator('.mgDrill').first().click();
      const ok=scenario==='matching';
      await p.waitForSelector('.mgCompare .'+(ok?'ok':'warn'));
      await p.selectOption('.mgCompare select',{index:1});
      assert.equal(await p.locator('.mgCompare .warn').count(),ok?0:1);
      await p.evaluate(()=>{window.print=()=>{window.printed=document.querySelectorAll('.mgPrint tr[data-defect]:not([hidden])').length}});
      await p.locator('.mgPanel').getByRole('button',{name:'Print or save PDF'}).click();
      assert.equal(await p.evaluate(()=>window.printed),heat.rows.length+detail.rows.length);
      await p.close();
      console.log('PASS report '+scenario+', selection and full print');
    }
  }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
