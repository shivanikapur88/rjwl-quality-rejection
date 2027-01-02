// Synthetic dashboard only. Aim before the preview arrives, then lift or
// activate at the original coordinates. Any change of model is a failure.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('path');
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 const url='http://127.0.0.1:5198/';
 try{
  for(const [width,height] of [[390,844],[800,1280],[1280,800]]){
   const p=await b.newPage({viewport:{width,height},hasTouch:true,timezoneId:'Asia/Kolkata'});
   p.setDefaultTimeout(8000);
   await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.resolve(process.argv[2]),contentType:'text/html'}):r.abort());
   const c=await p.context().newCDPSession(p);
   for(let i=0;i<Number(process.env.R140_READS||6);i++){
    await p.goto(url);await p.check('[name=station][value=MC-LINE]');await p.check('[name=shift][value=S1]');
    await p.click('#app form button[type=submit]');
    await p.evaluate(()=>{
     const fetch0=window.fetch;
     window.fetch=async(...args)=>{
      const response=await fetch0(...args);
      if(String(args[0]).includes('production-preview'))await new Promise(resolve=>window.resume140=resolve);
      return response;
     };
    });
    const enter=l=>l.press('Enter');
    await enter(p.locator('#new-Rejection'));
    const grid=p.locator('.grid137 button:enabled');
    for(const key of ['machineId','category','defect']){
     assert.equal(await p.locator('.steps137').getAttribute('data-step'),key);
     await enter(grid.first());
    }
    await p.waitForFunction(()=>!!window.resume140);
    assert.equal(await p.locator('.steps137').getAttribute('data-step'),'modelId');
    const button=grid.nth(i%await grid.count()),wanted=await button.getAttribute('data-value');
    await button.scrollIntoViewIfNeeded();
    const boxes=()=>grid.evaluateAll(bs=>bs.map(b=>{const {x,y,width,height}=b.getBoundingClientRect();return [b.dataset.value,x,y,width,height]}));
    const before=await boxes(),box=await button.boundingBox(),x=box.x+box.width/2,y=box.y+box.height/2;
    const mouse=i%2,phase=Math.floor(i/2)%3;
    const down=async()=>{if(mouse){await p.mouse.move(x,y);await p.mouse.down()}else await c.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[{x,y}]})};
    const up=async()=>mouse?p.mouse.up():c.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]});
    if(phase!==2)await down();
    if(phase===0)await up();
    await p.evaluate(()=>resume140());
    if(phase!==0){
     await p.locator('.suggest140 button').waitFor();
     assert.deepEqual(await boxes(),before);
     if(phase===2)await down();
     await up();
    }
    await p.locator('.steps137[data-step=dieId]').waitFor();
    assert.equal(await p.inputValue('[name=modelId]'),wanted);
    console.log('stable',width,i,phase,mouse?'mouse':'touch',wanted);
   }
   await p.close();
  }
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
