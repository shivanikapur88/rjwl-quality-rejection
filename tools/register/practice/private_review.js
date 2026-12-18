// Private page only. Render supplied identifiers as text and keep them out of logs.
{
 const hi=localStorage.getItem('private104.qr.register.lang')==='hi';
 const say=(a,b)=>hi?b:a;
 const stations=data.stations.filter(s=>['GDC','MC'].includes(s.stage));
 const entries=[
   ...data.models.map(m=>[m.modelName,m.dies.map(d=>d.cavityNo).join(', ')].join('  ·  ')),
   ...stations.flatMap(s=>s.machines.map(m=>[s.stage,m.code,m.name].join('  ·  ')))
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
