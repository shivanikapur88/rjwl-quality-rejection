// Additional tablet sizes on the synthetic 38-model connected profile.
const {chromium}=require('playwright'),assert=require('node:assert/strict');
const base=process.argv[2];
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/);
const api=require('../e2e/seed.js');
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 const failures=[];
 try{
 for(const user of ['op.mc','op.gdc','op.po','op.pt','op.fi']){
  const me=await api.login(user);
  assert(api.ok(await api.call(me,'GET','/api/register/context'),'synthetic').context.synthetic);
  for(const lang of ['en','hi']){
   const p=await b.newPage({viewport:{width:1024,height:768},timezoneId:'Asia/Kolkata'});
   p.setDefaultTimeout(8000);
   await p.addInitScript(l=>localStorage.setItem('qr.register.lang',l),lang);
   if(process.env.PRACTICE_AXE)await p.addInitScript({path:process.env.PRACTICE_AXE});
   await p.goto(base+'/register/');await p.fill('#user',user);await p.fill('#pass',api.PW);await p.click('#loginForm button[type=submit]');
   for(const kind of ['Rejection','Rework']){
    await p.locator('#new-'+kind).press('Enter');
    assert.equal(await p.evaluate(()=>document.documentElement.lang),lang);
    let step;
    for(let i=0;i<12;i++){
     step=await p.locator('.steps137').getAttribute('data-step');
     for(const [width,height] of [[1024,768],[768,1024],[1440,900]]){
      await p.setViewportSize({width,height});
      const metrics=await p.evaluate(()=>{
       const root=document.documentElement;
       const buttons=[...document.querySelectorAll('.guided137 button')].filter(x=>x.offsetHeight);
       return [root.scrollHeight-innerHeight,root.scrollWidth-innerWidth,Math.min(...buttons.map(b=>b.offsetHeight))];
      });
      if(process.env.PRACTICE_AXE && user==='op.mc'){
       const issues=await p.evaluate(async()=> (await axe.run(document,{runOnly:['wcag2a','wcag2aa','wcag21a','wcag21aa','wcag22aa']})).violations.map(v=>[v.impact,v.id,v.nodes[0].target]));
       console.log('axe',lang,step,width,JSON.stringify(issues));
       if(issues.some(([impact])=>['serious','critical'].includes(impact)))failures.push([user,kind,lang,step,width,issues]);
      }
      console.log('size',user,kind,lang,step,width,...metrics);
      if((step!=='modelId'&&metrics[0]>0)||metrics[1]>0||metrics[2]<48)failures.push([user,kind,lang,step,width,...metrics]);
     }
     if(step==='review')break;
     const grid=p.locator('.grid137 button:enabled');
     if(step==='machineId')for(const text of await grid.allInnerTexts())assert.doesNotMatch(text,/SYN-[A-Z]\d+Synthetic/);
     const pick=step==='castingDate'?p.locator('.pairs138 button'):step==='category'?p.locator('.grid137 [data-value=MR],.grid137 [data-value=Casting]'):grid;
     await pick.first().press('Enter');
    }
    assert.equal(step,'review');
    if(process.env.PRACTICE_AXE)await p.addInitScript({path:process.env.PRACTICE_AXE});
   await p.goto(base+'/register/');await p.locator('.shiftWork').waitFor();
   }
   await p.close();
  }
 }
 assert.deepEqual(failures,[]);
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
