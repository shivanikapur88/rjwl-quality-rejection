// Read-only offline checks. Do not log master values, request screenshots or submit bookings.
'use strict';
const {chromium}=require('playwright'), fs=require('node:fs');
const html=fs.readFileSync(process.argv[2],'utf8');
const data=JSON.parse(html.split('const data=')[1].split(', columns=')[0]);
const check=(b,reason)=>{if(!b)throw Error(reason);};
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try {
  for(const width of [360,800]){
   const hi=width===800;
   const ctx=await b.newContext({viewport:{width,height:980}});
   const p=await ctx.newPage(),url='http://127.0.0.1:5198/';
   let errors=0;
   p.on('pageerror',()=>errors++);
   await p.route('**/*',r=>r.request().url()===url?r.fulfill({body:html,contentType:'text/html'}):r.abort());
   await ctx.setOffline(true);
   await p.goto(url);
   if(hi){p.on('dialog',d=>d.accept());await p.click('#lang');await p.waitForLoadState('load');}
   await p.locator('#compareTitle').click();
   check((await p.locator('#compareTitle').innerText()).includes(hi?'आधार':'bases'),'language');
   const rates=()=>p.locator('#basisResult').innerText();
   check((await rates()).includes('3.00%') && (await rates()).includes('3.06%'),'calculation');
   await p.fill('#basisSetup','200');
   check((await rates()).includes('—') && !(await rates()).includes('Infinity'),'zero denominator');
   await p.fill('#basisGross','0');
   check(!(await rates()).includes('%'),'invalid gross');
   check(await p.locator('#ledger tr').count()===1,'calculator wrote a booking');
   if(data.reviewCells){
    await p.locator('#pairTitle').click();
    const counts=await p.evaluate(()=>{
      const byId=k=>document.getElementById(k);
      const [cell,machine,model,die,out]=['pairCell','pairMachine','pairModel','pairDie','pairResult'].map(byId);
      const choose=(e,i)=>{e.selectedIndex=i;e.dispatchEvent(new Event('change'));};
      let machines=0,pairs=0,review=0;
      for(let i=1;i<cell.length;i++){
        choose(cell,i);
        if(machine.value||machine.disabled)throw Error('machine');
        machines+=machine.length-1;
        choose(machine,1);
      }
      for(let i=1;i<model.length;i++){
        choose(model,i);
        if(die.value||die.disabled)throw Error('cavity');
        for(let j=1;j<die.length;j++){
          choose(die,j);
          pairs++;
          if(out.classList.contains('attention'))review++;
          if(!out.textContent.includes(die.selectedOptions[0].text))throw Error('identifier');
        }
      }
      byId('clearPair').click();
      if(model.value||cell.value||!machine.disabled||!die.disabled)throw Error('reset');
      return {machines,pairs,review};
    });
    const dies=data.models.flatMap(x=>x.dies);
    check(counts.pairs===dies.length && counts.review===dies.filter(d=>data.mrCompared && d.mrMatch!=='Matched').length,'crosswalk');
    check(counts.machines===data.stations.find(s=>s.stage==='GDC').machines.length,'roster');
   }
   check(await p.evaluate(()=>document.documentElement.scrollWidth<=innerWidth),'overflow');
   check(!errors,'page error');
   console.log('PASS',width,hi?'Hindi':'English',data.reviewCells?'private preview':'synthetic preview');
   await ctx.close();
  }
 } finally{await b.close();}
})().catch(e=>{console.error(e.message.slice(0,100));process.exitCode=1;});
