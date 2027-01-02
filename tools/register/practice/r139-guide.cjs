// Capture the actual, unmodified synthetic page. Keep the text beside each image
// in the engineering manifest for a second check against the PDF.
const {chromium}=require('playwright'),assert=require('node:assert/strict'),path=require('path'),fs=require('fs');
const kit=path.resolve(process.argv[2]),dir=path.join(kit,'steps139');
const file=path.join(kit,'01-TRY-IN-BROWSER.html');
const titles={'MC-LINE':'Machining','GDC-CAST':'GDC','PO-INSP':'Post Operations','PT-INSP':'PT','FI-INSP':'FI'};
// Each route shows a cause/defect and the final review. Vary the middle
// illustration so the reader sees every kind of choice without ten calendars.
const featured={
 'MC-LINE':['category','machineId'],'GDC-CAST':['castingCell','reworkOperation'],
 'PO-INSP':['modelId','castingDate'],'PT-INSP':['dieId','reworkOperation'],
 'FI-INSP':['castingDate','castingDate']
};
const notes={
 category:['rejection type','Choose the reason for this booking. Setting records one setting wheel. CRAM is a casting defect found at machining.'],
 machineId:['machine','Select the machine for this operation. Check the selection before continuing.'],
 castingCell:['casting cell','Select the cell for this wheel. Choose the machine in the next step.'],
 reworkOperation:['operation','Choose the operation performed. The next step shows its causes.'],
 modelId:['model','Choose the actual model. Check the wheel before using a suggestion.'],
 dieId:['cavity','Check the casting cavity. If it is unreadable, use the HOLD process.'],
 castingDate:['casting date','Use a date and shift together, or select a calendar day and then its shift. Check the casting date on the wheel.']
};
const rows=[];
const press=l=>l.press('Enter');
(async()=>{
 fs.mkdirSync(dir,{recursive:true});
 const b=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
 try{
 for(const station of Object.keys(titles))for(const kind of ['Rejection','Rework']){
  const p=await b.newPage({viewport:{width:650,height:1100},timezoneId:'Asia/Kolkata',deviceScaleFactor:1.5});
  const url='http://127.0.0.1:5198/';
  p.setDefaultTimeout(8000);
  await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:file,contentType:'text/html'}):r.abort());
  const panel=p.locator('.steps137'),form=p.locator('.guided137'),step=()=>panel.getAttribute('data-step');
  let panelStep;const capture=async(title,note,target=['machineId','castingCell','reworkOperation','defect'].includes(panelStep)?form:panel)=>{
   const name=String(rows.length+1).padStart(2,'0')+'-'+station+'-'+kind+'-'+await step()+'.jpg';
   const data=await target.evaluate(root=>{
    const fonts=[];
    const walker=document.createTreeWalker(root,NodeFilter.SHOW_TEXT);
    while(walker.nextNode()){
     const n=walker.currentNode;
     if(n.textContent.trim()&&n.parentElement.getClientRects().length)fonts.push(parseFloat(getComputedStyle(n.parentElement).fontSize));
    }
    return {text:root.innerText,min:Math.min(...fonts),width:root.offsetWidth,height:root.offsetHeight};
   });
   assert(data.text.includes('Step '),name);
   await target.screenshot({path:path.join(dir,name),type:'jpeg',quality:95});
   assert.equal(await target.innerText(),data.text);
   rows.push({...data,name,title:titles[station]+'  /  '+title,note});
   console.log(name,data.width,data.height,data.min);
  };
  const variants=kind==='Rework'?['Rework']:station==='MC-LINE'?['MR','Setting','CRAM']:station==='GDC-CAST'?['Casting','WarmUp']:['Reject'];
  for(const variant of variants){
   await p.goto(url);await p.check('[name=station][value="'+station+'"]');await p.check('[name=shift][value=S1]');
   await p.click('#app form button[type=submit]');await p.click('#new-'+kind);
   const extra=variant!==variants[0],repeat=variant==='MR';
   for(let wheel=0;wheel<=(repeat?1:0);wheel++){
    for(let n=0;n<12;n++){
     const key=panelStep=await step();
     if(key==='review')break;
     if(!extra&&!wheel){
      if(key==='defect')await capture(variant+' · '+(kind==='Rework'?'cause':'defect'),'Check the earlier choices above the list. Select the observed '+(kind==='Rework'?'cause for this operation.':'defect for this wheel.'));
      if(kind==='Rejection'&&['MC-LINE','GDC-CAST'].includes(station)&&['modelId','dieId','castingDate'].includes(key))await capture(variant+' · '+notes[key][0],notes[key][1]);
      if(key===featured[station][Number(kind==='Rework')])await capture(variant+' · '+notes[key][0],notes[key][1]);
     }
     if(key==='castingDate')await press(p.locator('.pairs138 button').first());
     else{
      const grid=p.locator('.grid137 button:enabled');
      await press(key==='category'?p.locator('.grid137 button[data-value="'+variant+'"]').first():grid.first());
     }
    }
    assert.equal(await step(),'review');
    if(repeat&&!wheel){
     const old=await panel.elementHandle();
     await press(form.locator('button.btn.primary:visible').last());
     await p.waitForFunction(n=>!n.isConnected,old,{timeout:8000});
     await panel.waitFor();
     continue;
    }
    if(repeat)await p.locator('#repeatWarning').waitFor();
    const label={WarmUp:'Warm-Up',Setting:'Machine setting'}[variant]||variant;
    await capture(label+(repeat?' · similar entry':' · review'),repeat?
     'This matches a recent entry. Check that it is a different wheel. Go back if this would duplicate an entry.':
     'Check every choice. Use a completed field to change it. Save and book the next records one '+(kind==='Rework'?'operation.':'wheel.'),form);
   }
  }
  await p.close();
 }
 assert.equal(rows.length,39);
 // Additional screens in the same practice build. Use the actual saved entry
 // in both queue captures, without changing permissions or injecting a result.
 {
  const url='http://127.0.0.1:5198/';
  const p=await b.newPage({viewport:{width:650,height:1100},deviceScaleFactor:1.5,timezoneId:'Asia/Kolkata'});
  p.setDefaultTimeout(8000);
  let pageFile=file;
  p.on('dialog',d=>d.accept());
  await p.route('**/*',r=>r.request().url()===url?r.fulfill({path:pageFile,contentType:'text/html'}):r.abort());
  const app=p.locator('#app'),button=name=>app.getByRole('button',{name,exact:true}).first();
  async function extra(title,note,l,marker){
   const name=String(rows.length+1).padStart(2,'0')+'-example-'+title.split(' ')[0]+'.jpg';
   await l.waitFor();
   const data=await l.evaluate(root=>{
    const fonts=[],w=document.createTreeWalker(root,NodeFilter.SHOW_TEXT);
    while(w.nextNode()){
     const t=w.currentNode;
     if(t.textContent.trim()&&t.parentElement.getClientRects().length)fonts.push(parseFloat(getComputedStyle(t.parentElement).fontSize));
    }
    return {text:root.innerText,min:Math.min(...fonts),width:root.offsetWidth,height:root.offsetHeight};
   });
   console.log(name,data.width,data.height,data.min,data.text.slice(0,48));
   assert(data.text.includes(marker),data.text);
   await l.screenshot({path:path.join(dir,name),type:'jpeg',quality:95});
   assert.equal(await l.innerText(),data.text);
   rows.push({...data,name,title,note,marker});
  }
  async function start(){
   await p.goto(url);await p.check('[name=station][value=MC-LINE]');await p.check('[name=shift][value=S1]');
   await p.click('#app form button[type=submit]');await p.locator('.shiftWork').waitFor();
  }
  await start();
  await extra('Shift board','Choose the booking type for the wheel in front of you.',p.locator('#new-Rejection').locator('..'),'Reject');
  await press(p.locator('#newEntry137'));
  await extra('New entry','Choose Reject or Rework. Back to Shift leaves this choice without saving.',p.locator('#choose137').locator('..'),'Rework');
  await press(p.locator('#choose137 button').filter({hasText:/Reject/}).first());
  await press(p.locator('.grid137 button').first());
  await press(button('Keep draft'));
  await extra('Draft kept','Resume your own draft from the same tablet. No wheel is booked by keeping a draft.',p.locator('button').filter({hasText:/^Resume draft/i}).first().locator('..'),'Resume');
  await start();
  await press(button('Production count'));
  await p.locator('[name=machineId]').first().check();await p.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});await p.fill('[name=produced]','60');
  await extra('Production count','This form does not use steps yet. Confirm the shift total before you save.',app.locator('[name=produced]').locator('..'),'Total machined');
  await start();
  await press(p.locator('#new-Rejection'));
  for(let i=0;i<8;i++){
   const k=await p.locator('.steps137').getAttribute('data-step');
   if(k==='review')break;
   await press(k==='castingDate'?p.locator('.pairs138 button').first():p.locator('.grid137 button:enabled').first());
  }
  await press(p.locator('.guided137 button.btn.primary:visible').last());
  const saved=p.locator('.guided137 .note.ok').first();await saved.waitFor();
  await extra('Saved wheel','Check the receipt before starting the next wheel. The exercise stays on this computer.',saved,await saved.innerText());
  await press(p.locator('.support button').first());await p.locator('.shiftWork').waitFor();
  for(const [role,tab,action,title,note] of [
   [8,'To verify','Verify','First check','The Section Incharge checks the selected record and returns mistakes for correction.'],
   [9,'To approve','Approve','Approval','Only the final approval posts this practice rejection.']
  ]){
   await p.click('#roles [data-role="'+role+'"]');await button(tab).click();
   const shop=app.locator("select").first();if(await shop.count()){const val=await shop.locator("option").evaluateAll(xs=>xs.find(x=>/Machin|CNC/i.test(x.textContent))?.value);if(val)await shop.selectOption(val);}
   const r=app.locator('tbody tr').first();await r.waitFor();
   await extra(title,note,r.locator('../..'),await r.locator('td').first().innerText());
   if(role===8){
    await r.getByRole('button').last().click();
    await app.locator('input[type=checkbox]:enabled').first().check();
    await app.getByRole('button',{name:/^Correct Entry for the selected/}).first().click();
    await p.click('#dlgOk');await p.locator('#dlgOk').waitFor({state:'hidden'});
   }
  }
  await start();await press(p.locator('#new-Rejection'));
  await require('./previous-form.cjs')(p);
  await p.locator('[name=category][value=MR]').check();await p.locator('[name=machineId]').first().check();
  await p.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});await button('Record HOLD').click();
  await p.fill('#holdTag','SYN-07');
  await extra('HOLD tag','This form does not use steps yet. Use a physical tag for an unreadable cavity. This example uses a resumed older draft.',p.locator('#dlgBody'),'HOLD');
  pageFile=path.join(kit,'03-Dashboard-Practice.html');await start();await press(p.locator('#new-Rejection'));
  await press(p.locator('.grid137 button').first());
  await p.getByText(/Shift output/).first().waitFor();
  await press(p.locator('.grid137 button').first());await press(p.locator('.grid137 button').first());
  await extra('Dashboard suggestion','Simulated source. Compare the wheel and choose the actual model. The suggestion does not select it for you.',p.locator('.steps137'),'Suggested selection');
  await p.close();
 }
 assert.equal(rows.length,48);
 fs.writeFileSync(path.join(dir,'pages.json'),JSON.stringify(rows,null,2));
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
