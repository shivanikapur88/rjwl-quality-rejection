// Synthetic practice file or confirmed.sh's disposable API. Never send a fixture to a live service.
const {chromium}=require('playwright'), assert=require('node:assert/strict'), path=require('path');
const file=process.argv[2], connected=/^http:\/\/127\.0\.0\.1:\d+$/.test(file);
const stations={'MC-LINE':'op.mc','GDC-CAST':'op.gdc','PO-INSP':'op.po','PT-INSP':'op.pt','FI-INSP':'op.fi'};
const state=p=>p.evaluate(()=>JSON.stringify([document.querySelector('dialog[open]')?.innerText,!!document.querySelector('.guided137'),!!document.querySelector('#choose137'),
 document.querySelector('.steps137')?.dataset.step,document.querySelector('.steps137')?.innerText,
 ...Array.from(document.querySelectorAll('.guided137 :checked')).map(c=>[c.name,c.value]),
 document.querySelector('.guided137 [name=castingDate]')?.value,document.querySelector('.guided137 select')?.value]));
const enter=async l=>{await l.scrollIntoViewIfNeeded();await l.press('Enter');};
(async()=>{
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 const failed=[];let pairs=0,wheels=0,nav=0,alternatives=0;
 try{
 for(const [width,height] of [[390,844],[1280,800],[800,1280],[1440,900]]){
 for(const [station,user] of Object.entries(stations)){
 const p=await b.newPage({hasTouch:true,viewport:{width,height},timezoneId:'Asia/Kolkata'});
 p.setDefaultTimeout(8000);
 await p.addInitScript(()=>{window.starts=[];addEventListener('pointerdown',e=>starts.push(e.timeStamp),true)});
 const cdp=await p.context().newCDPSession(p);
 let maker,api,day,shift='S1';
 if(connected){
  api=require('../e2e/seed.js');maker=await api.login(user);
  const ctx=api.ok(await api.call(maker,'GET','/api/register/context'),'synthetic profile');
  assert(ctx.context.synthetic&&ctx.context.confirmedRules);shift=ctx.calendar.currentShift;day=ctx.calendar.productionDate;
  await p.goto(file+'/register/');await p.fill('#user',user);await p.fill('#pass',api.PW);
  await p.click('#loginForm button[type=submit]');
  if(!ctx.context.openShift){
   await p.check('[name=station][value="'+station+'"]');await p.check('[name=shift][value="'+shift+'"]');
   await p.click('#app form button[type=submit]');
  }
 }else{
  const url='http://127.0.0.1:5198/';
  await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:path.resolve(file),contentType:'text/html'}):r.abort());
  await p.goto(url);await p.check('[name=station][value="'+station+'"]');await p.check('[name=shift][value=S1]');
  await p.click('#app form button[type=submit]');
 }
 const panel=p.locator('.steps137'),step=()=>panel.getAttribute('data-step');
 const posts=[];
 p.on('request',r=>{if(r.method()==='POST'&&r.url().endsWith('/submissions'))posts.push(r.postDataJSON())});
 const count=()=>p.evaluate(async()=> (await(await fetch('/api/register/submissions')).json()).length);
 const bad=(...a)=>{failed.push([station,width,...a]);console.log('FAIL',station,width,...a)};
 let previous;
 async function pair(btn,name,onFirst){
  await p.waitForFunction(()=>!document.querySelector("[data-settling]"));
  const i=pairs++,delay=[100,150,300,450][i%4],distance=[0,10,14,20][(i+Math.floor(i/4))%4];
  const device=width===1440?'mouse':i%13===6?'pen':(i+Math.floor(i/16))%2?'touch':'mouse';
  await btn.scrollIntoViewIfNeeded();const box=await btn.boundingBox(),x=Math.floor(box.x+box.width/2),y=Math.floor(box.y+box.height/2);
  const tap=async(x,y)=>{
   if(device==='mouse')return p.mouse.click(x,y);
   if(device==='touch')return p.touchscreen.tap(x,y);
   for(const type of ['mousePressed','mouseReleased'])await cdp.send('Input.dispatchMouseEvent',{type,x,y,pointerType:'pen',button:'left',clickCount:1});
  };
  if(previous&&Math.hypot(x-previous.x,y-previous.y)<30)await p.waitForTimeout(510);
  previous={x,y};
  const before=await state(p);const t=Date.now();await tap(x,y);
  if(onFirst)await onFirst();
  const one=await state(p);if(before===one)bad(name,'first ignored');
  await p.waitForTimeout(Math.max(0,delay-(Date.now()-t)));
  const [dx,dy]=[[1,0],[0,-1],[-1,0],[0,1]][Math.floor(i/3)%4];
  await tap(x+dx*distance,y+dy*distance);
  const two=await state(p),dt=await p.evaluate(()=>starts.at(-1)-starts.at(-2));
  console.log('pair',station,width,name,device,delay,distance,dt,one===two);
  if(dt>500)console.log("outside window",dt);
  if(one!==two)bad(name,device,delay,distance,dt,'changed');
 }
 await p.locator('.shiftWork').waitFor();
 for(const kind of ['Rejection','Rework'])for(const picker of [false,true]){
  try{
   const intended={castingShift:shift,castingDate:day};
   const direct=p.locator('#new-'+kind),label=await direct.innerText();
   if(picker){
    await pair(p.locator('#newEntry137'),'New');
    await pair(p.locator('#choose137 button').filter({hasText:label}).first(),'choose '+kind);
   }else await pair(direct,'open '+kind);
   await panel.waitFor();
   for(let j=0;j<12;j++){
    const key=await step();if(key==='review')break;
    if(key==='castingDate'){
     if(!picker&&kind==='Rejection'){
      const prev=p.getByRole('button',{name:'Previous month',exact:true});
      const next=p.getByRole('button',{name:'Next month',exact:true});
      const first=()=>p.locator('.days137 button').first().getAttribute('aria-label');
      const initial=await first(),months=new Set([initial]);
      // A separate sequence from the preceding double tap on the cavity.
      await p.waitForTimeout(510);
      for(let n=0;n<4;n++){await prev.tap();months.add(await first());await p.waitForTimeout(300)}
      if(months.size!==5)bad('months',months.size-1);
      for(let n=0;n<4;n++)if(await next.isEnabled()){await next.click();await p.waitForTimeout(150)}
      if(await first()!==initial)bad('next month');
      await p.waitForTimeout(510);
      nav++;
     }
     if(!picker)await pair(p.locator('.pairs138 button').filter({hasText:shift}).first(),key);
     else{
      await pair(p.locator('.days137 button:enabled').last(),'day');
      await pair(p.locator('.shift138 button').filter({hasText:shift}).first(),'shift');
     }
    }else{
     const grid=p.locator('.grid137 button:enabled');
     if(key==='modelId'&&width===390&&station==='MC-LINE'&&connected&&!picker&&kind==='Rejection'){
      const nextPage=p.getByRole('button',{name:'Next page',exact:true});
      const prevPage=p.getByRole('button',{name:'Previous page',exact:true});
      const item=()=>grid.first().innerText(),pages=[await item()];
      await p.waitForTimeout(510);
      for(let page=0;page<4;page++){await nextPage.tap();pages.push(await item());await p.waitForTimeout(150)}
      assert.equal(new Set(pages).size,5);
      for(let page=3;page>=0;page--){await prevPage.click();assert.equal(await item(),pages[page]);await p.waitForTimeout(150)}
      await p.waitForTimeout(510);
     }
     // Sweep all the enabled alternatives of this step on the upright
     // tablet, including subsequent grid pages. Revisit via a visible chip.
     if(width===800&&!picker){
      const more=p.getByRole('button',{name:'Next page',exact:true});
      const sizes=[];
      do{
       sizes.push(await grid.count());
       if(!await more.count()||!await more.isEnabled())break;
       await enter(more);
      }while(sizes.length<100);
      for(let pg=sizes.length-1;pg>=0;pg--){
       for(let i=sizes[pg]-1;i>=(pg?0:1);i--){
        await pair(grid.nth(i),key+'-'+pg+'-'+i);
        alternatives++;
        await enter(p.locator('.trail137 [data-choice="'+key+'"]'));
        assert.equal(await step(),key);
        for(let j=0;j<pg;j++)await enter(more);
       }
       if(pg)await enter(p.getByRole('button',{name:'Previous page',exact:true}));
      }
     }
     const target=key==='category'?grid.filter({hasText:/Casting defect$|Machining defect/}).first():grid.first();
     intended[key]=await target.getAttribute('data-value');
     await pair(target,key);
    }
   }
   assert.equal(await step(),'review');
   const response=connected?p.waitForResponse(r=>r.request().method()==='POST'&&r.url().endsWith('/submissions'),{timeout:8000}).catch(()=>null):null;
   const old=await panel.elementHandle(),n=connected?posts.length:await count();
   const save=p.locator('.guided137 button.btn.primary:visible').last();
   await pair(save,'save '+kind,async()=>{
    await p.waitForFunction(x=>!x.isConnected,old,{timeout:8000});
    await panel.waitFor();
   });
   if(connected){
    const receipt=await response;
    assert.equal(receipt?.status(),201,'one stored wheel '+(receipt?await receipt.status():'no response'));
    await p.locator('.guided137 .note.ok').waitFor();
    assert.equal(posts.length,n+1);
    const sent=posts[n];
    const row=api.ok(await api.call(maker,'GET','/api/register/submissions/'+sent.submissionId),'receipt').submission;
    assert.equal(row.kind,kind);assert.equal(row.status,'Submitted');
    for(const [key,value] of Object.entries(intended))
     assert.equal(String(row.versions.at(-1).payload[key]),value,'intended '+key);
    for(const k of ['defect','modelId','dieId','castingDate','castingShift','machineId','category','reworkOperation'])
     assert.equal(row.versions.at(-1).payload[k]??null,sent.payload[k]??null,k);
   }else{await p.waitForFunction(async n=>(await(await fetch('/api/register/submissions')).json()).length>n,n,{timeout:8000});assert.equal(await count(),n+1)}
   wheels++;
   await enter(p.locator('.support button').first());
   await p.locator('.shiftWork').waitFor();
  }catch(e){bad(kind,picker,e.message.slice(0,170));break}
 }
 await p.close();
 }
 }
 console.log({connected,pairs,wheels,nav,alternatives,failures:failed.length});
 assert.equal(failed.length,0);assert.equal(wheels,80);assert.equal(nav,20);assert(alternatives>0);
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
