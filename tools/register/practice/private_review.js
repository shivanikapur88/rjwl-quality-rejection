// Private page only. Render supplied identifiers as text and keep them out of logs.
{
 const hi=localStorage.getItem('private104.qr.register.lang')==='hi';
 const say=(a,b)=>hi?b:a;
 const stations=data.stations.filter(s=>['GDC','MC'].includes(s.stage));
 const entries=[
   ...data.models.map(m=>[m.customer,m.modelName,m.dies.map(d=>d.cavityNo).join(', ')].join('  ·  ')),
   ...stations.flatMap(s=>s.machines.map(m=>[s.stage,m.reviewCell,m.code,m.name].filter(Boolean).join('  ·  ')))
 ];
 const id=x=>document.getElementById(x);
 id('privateTitle').textContent=say('Models, cavities and machines','मॉडल, कैविटी और मशीनें');
 id('privateScope').textContent=say('Private lists for review. Use invented punches only. Machine assignments are provisional. PT, FI, PO machines and report examples are synthetic. Do not forward or take screenshots.',
 'निजी सूचियाँ केवल समीक्षा के लिए हैं। काल्पनिक एंट्री ही करें। मशीन आवंटन अस्थायी है। PT, FI, PO मशीनें और रिपोर्ट के उदाहरण काल्पनिक हैं। फ़ाइल आगे न भेजें और स्क्रीनशॉट न लें।');
 id('reviewToggle').textContent=[data.models.length+say(' models',' मॉडल'),data.models.reduce((n,m)=>n+m.dies.length,0)+say(' model–cavity pairs',' मॉडल–कैविटी जोड़े'),...stations.map(s=>s.stage+' '+s.machines.length)].join('  ·  ');
 id('reviewLabel').textContent=say('Search the master lists','सूचियों में खोजें');
 function lookup(){
   const q=id('lookup').value.trim().toLowerCase();
   const result=entries.filter(x=>x.toLowerCase().includes(q));
   id('matchCount').textContent=result.length+say(' matching rows',' मिलती पंक्तियाँ');
   id('matches').replaceChildren(...result.map(x=>{const li=document.createElement('li');li.textContent=x;return li;}));
 }
 id('lookup').oninput=lookup;
 lookup();
 // The selector previews two independent master links. It never assigns
 // a model to a machine or writes simulated register IDs to a daily file.
 const field=(name,en,hin)=>{id(name).textContent=say(en,hin);};
 field('pairTitle','Check a GDC cell and a model–cavity pair','जीडीसी सेल और मॉडल–कैविटी की जाँच करें');
 field('pairNote','Check which machines belong to a cell and which cavities belong to a model. Daily assignments are separate. This preview changes no bookings.','सेल की मशीनें और मॉडल की कैविटी देखें। दैनिक आवंटन अलग है। यहाँ चयन करने से कोई बुकिंग नहीं बदलती।');
 field('cellCaption','Casting cell','कास्टिंग सेल');
 field('machineCaption','Machine','मशीन');
 field('modelCaption','Model','मॉडल');
 field('dieCaption','Cavity','कैविटी');
 field('clearPair','Clear preview','चयन हटाएँ');
 const cell=id('pairCell'),machine=id('pairMachine'),model=id('pairModel'),die=id('pairDie');
 const gdc=stations.find(s=>s.stage==='GDC');
 function fill(box,rows){
   box.replaceChildren(new Option(say('Select','चुनें'),''),
     ...rows.map(([value,label])=>new Option(label,String(value))));
   box.disabled=!rows.length;
 }
 fill(cell,data.reviewCells.map(x=>[x,x]));
 fill(model,data.models.map(m=>[m.id,m.modelName]));
 const selected=()=>data.models.find(m=>String(m.id)===model.value);
 function result(){
   const m=selected(), d=m?.dies.find(v=>String(v.id)===die.value);
   const match=d?.mrMatch==='Matched', out=id('pairResult');
   out.classList.toggle('attention',!!(d && data.mrCompared && !match));
   const info=[];
   if(machine.value)info.push(cell.value+' · '+machine.selectedOptions[0].text);
   if(m) info.push([m.customer,m.modelName,d?.cavityNo].filter(Boolean).join(' · '));
   if(d && data.mrCompared) info.push(match?say('Listed on the MR template','एमआर शीट में दर्ज'):
     d.mrMatch==='Master only'?say('Master only. Review this pair in 03-Feedback.xlsx.','केवल मास्टर में। 03-Feedback.xlsx में यह जोड़ी जाँचें।'):
     say('Check this pair before use.','इस जोड़ी की जाँच करें।'));
   info.push(say('Daily assignment unconfirmed.','दैनिक आवंटन की पुष्टि बाकी है।'));
   out.textContent=info.join('  /  ');
 }
 cell.onchange=()=>{fill(machine,gdc.machines.filter(m=>m.reviewCell===cell.value).map(m=>[m.id,m.code]));result();};
 model.onchange=()=>{fill(die,(selected()?.dies||[]).map(d=>[d.id,d.cavityNo]));result();};
 machine.onchange=die.onchange=result;
 const clear=()=>{cell.value=model.value='';cell.onchange();model.onchange();};
 id('clearPair').onclick=clear;
 clear();
 // R128 (W8, decision 24): the two crack headings of the new casting sheets are shown in their place, but no maker can choose them until the plant allows it.
 new MutationObserver(()=>{
   for(const input of document.querySelectorAll('#app input[name=defect]:not(:disabled)')){
     if(!/^(hub|spoke) crack\b/i.test(input.value))continue;
     input.checked=false;input.disabled=true;
     const note=document.createElement('small');note.textContent=say('Waiting for the plant','प्लांट के निर्णय की प्रतीक्षा');
     const label=input.closest('label');label.classList.add('awaitsPlant');(label.querySelector('span')||label).append(note);
   }
 }).observe(document.body,{childList:true,subtree:true});
 // Only machine controls in the entry form need the long-list search.
 new MutationObserver(()=>{
   const first=document.querySelector('#app form input[name=machineId]');
   const box=first?.closest('.choices');
   if(!box || box.previousElementSibling?.classList.contains('machineFind'))return;
   const choices=Array.from(box.querySelectorAll('label.choice'));
   if(choices.length<10)return;
   const label=document.createElement('label'), input=document.createElement('input');
   label.className='machineFind';
   input.type='search';input.autocomplete='off';
   label.append(say('Find machine · selection stays visible','मशीन खोजें · चयन दिखाई देगा'),input);
   const count=document.createElement('span');count.role='status';label.append(count);
   const update=()=>{
     const q=input.value.trim().toLowerCase();
     for(const item of choices)item.hidden=!item.querySelector(':checked')&&!item.textContent.toLowerCase().includes(q);
     count.textContent=choices.filter(x=>!x.hidden).length+' / '+choices.length;
   };
   input.oninput=update;
   input.onkeydown=e=>{if(e.key==='Enter')e.preventDefault();};
   box.addEventListener('change',update);
   box.before(label);update();
 }).observe(document.body,{childList:true,subtree:true});
}
