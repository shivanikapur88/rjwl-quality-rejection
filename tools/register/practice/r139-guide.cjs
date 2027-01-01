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
  const capture=async(title,note,target=panel)=>{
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
     const key=await step();
     if(key==='review')break;
     if(!extra&&!wheel){
      if(key==='defect')await capture(variant+' · '+(kind==='Rework'?'cause':'defect'),'Check the earlier choices above the list. Select the observed '+(kind==='Rework'?'cause for this operation.':'defect for this wheel.'));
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
 assert.equal(rows.length,33);
 fs.writeFileSync(path.join(dir,'pages.json'),JSON.stringify(rows,null,2));
 }finally{await b.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
