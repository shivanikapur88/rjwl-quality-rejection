(()=>{
const data=DATA_OBJECT, columns=MR_COLUMNS, $=id=>document.getElementById(id), list=[], c=data.context;
Object.assign(c,{displayName:'Practice',userId:7,people:[],stations:data.stations,openShift:null,shops:data.stations.map(s=>({id:s.shopId,name:s.name,code:s.stage})),castingShifts:{cutover:c.castingShifts.cutover,before:['S1','S2']}});
for (const st of data.stations)st.kinds=st.kinds.filter(k=>k!=='Transfer');
data.calendar.currentShift='S1';
const base={context:c,calendar:data.calendar},find=(a,id)=>a.find(m=>m.id===id);
const render=(id,head,rows)=>{
 const table=document.createElement('table');
 for(let [i,r] of [head,...rows].entries()){let tr=table.insertRow();for(let v of r){let cell=document.createElement(i?'td':'th');cell.textContent=v??'–';tr.append(cell);}}
 $(id).replaceChildren(table);
};
// Integer hundredths of a percent, half up as in the register export.
function percentage(e,d){
 const scaled=(BigInt(e)*20000n+BigInt(d))/(2n*BigInt(d));
 return (scaled/100n)+'.'+String(scaled%100n).padStart(2,'0');
}
function recalc(){
 const a=$('gross').valueAsNumber, b=$('rejects').valueAsNumber, k=$('setting').valueAsNumber;
 $('result').textContent=[a,b,k].every(Number.isSafeInteger)&&a>=b&&b>=k&&k>=0&&a>k?'D = '+(a-k)+'  ·  E = '+(b-k)+'  ·  Final rejection '+percentage(b-k,a-k)+'%  ·  Balance after these deductions '+(a-b):'Check A ≥ B ≥ C ≥ 0 and A > C. Use whole wheels.';
}
['gross','rejects','setting'].forEach(id=>$(id).oninput=recalc);recalc();
function calc(){
 const rows=[],cav=new Map(),byModel=new Map(),tot=new Map(), buckets=new Map();
 function counts(map,key){if(!map.has(key))map.set(key,columns.map(()=>0));return map.get(key)}
 for(const {submission:s,found} of list){
  if ($('shiftView').value!=='S1+S2' && $('shiftView').value!==s.shiftCode) continue;
  const p=s.versions.at(-1).payload,m=find(data.models,p.modelId),model=m?.modelName||'—',die=m?.dies?.find(x=>x.id===p.dieId)?.cavityNo||'—',st=data.stations.find(x=>x.code===s.stationCode),machine=find(st.machines,p.machineId)?.code||'—';
  rows.push([s.productionDate,s.shiftCode,st.stage,machine,model,die,p.castingDate,found?.replace('T',' '),s.kind,p.category||p.reworkOperation,p.defect,p.quantity??p.produced??p.operations]);
  if(st.stage!=='MC'||!(s.kind==='Production'||s.kind==='Rejection'&&['MR','Setting'].includes(p.category)))continue;
  const key=JSON.stringify([s.productionDate,s.shiftCode,p.modelId]);
  if(!buckets.has(key))buckets.set(key,{model,values:[0,0,0,false]});
  const t=buckets.get(key).values;
  if(s.kind==='Production'){t[0]+=p.produced;t[3]=true;continue;}
  const set=p.category==='Setting',i=columns.indexOf(set?'SETTING':p.defect);
  if(i<0){$('activity').textContent='Unmapped defect. Check the practice entry.';continue;}
  t[1]+=p.quantity;if(set)t[2]+=p.quantity;
  counts(cav,model+' / '+die)[i]+=p.quantity;counts(byModel,model)[i]+=p.quantity;
 }
 render('ledger',['Day','Shift','Stage','Machine','Model','Cavity','Cast on','Found at','Entry','Type','Defect','Qty'],rows);
 for(const [id,map,label] of [['cav',cav,'Model / cavity'],['breakdown',byModel,'Model']])render(id,[label,...columns.map(v=>v==='DENT'?'DENT MR':v),'Total'],[...map].map(([k,v])=>[k,...v,v.reduce((x,y)=>x+y,0)]));
 // A missing or inconsistent count invalidates the selected basis up the hierarchy.
 const net=$('basis').value==='net';
 for(const {model,values:[n,b,k,seen]} of buckets.values()){
   if(!tot.has(model))tot.set(model,[0,0,0,true]);
   const t=tot.get(model);
   t[0]+=n;t[1]+=b;t[2]+=k;
   t[3]=t[3]&&seen&&n>=(net?b-k:b);
 }
 const customers=new Map();
 for(const [name,t] of tot){
   const key='Customer '+({'SYN-MODEL-A':'SYN-1','SYN-MODEL-B':'SYN-2'}[name]||'SYN-3');
   if(!customers.has(key))customers.set(key,[0,0,0,true]);
   const g=customers.get(key);for(let i=0;i<3;i++)g[i]+=t[i];g[3]=g[3]&&t[3];
 }
 const grand=[0,0,0,!!tot.size];
 for(const t of tot.values()){for(let i=0;i<3;i++)grand[i]+=t[i];grand[3]=grand[3]&&t[3];}
 render('formula',['Model / customer','A','B','C','D','E','Final %'],[...tot,...customers,['Overall',grand]].map(([name,[n,b,k,ok]])=>{const a=n+($('basis').value==='net'?k:0),d=a-k;return [name,ok?a:null,b,k,ok?d:null,b-k,ok&&a>=b&&d>0?percentage(b-k,d)+'%':null]}));
}
$('shiftView').onchange=calc;$('basis').onchange=calc;calc();
let found;
new MutationObserver(()=>{
 const note=$('detectedAt');
 if(!note||$('whenFound'))return;
 const label=document.createElement('label');label.className='proposal';label.textContent='When was the defect found? (Practice only) ';
 const input=document.createElement('input');input.type='datetime-local';input.id='whenFound';
 const {productionDate,shiftCode}=c.openShift;
 const next=new Date(Date.parse(productionDate+'T00:00:00Z')+86400000).toISOString().slice(0,10);
 input.min=productionDate+(shiftCode==='S1'?'T06:00':'T18:00');
 input.max=shiftCode==='S1'?productionDate+'T17:59':next+'T05:59';
 input.value=productionDate+(shiftCode==='S1'?'T08:45':'T20:45');
 input.required=true;label.append(input);note.after(label);
}).observe($('app'),{subtree:true,childList:true});
document.addEventListener('submit',()=>{found=$('whenFound')?.value},true);
window.fetch=async (url,o={})=>{
 const u=new URL(url,'http://localhost'),p=u.pathname;
 const ok=(data,status=200)=>new Response(JSON.stringify(data),{status,headers:{'Content-Type':'application/json'}});
 if(o.method==='POST'){
 const b=JSON.parse(o.body||'{}');
 if(p.endsWith('/shift/start')){
 const st=data.stations.find(x=>x.code===b.stationCode);
 c.openShift={id:crypto.randomUUID(),userId:7,shopId:st.shopId,stationCode:st.code,productionDate:b.productionDate,shiftCode:b.shiftCode,startedAt:new Date().toISOString(),machineIds:st.machines.map(m=>m.id)};
 $('activity').textContent=st.name+' · '+b.shiftCode+' · Practice mode';return ok(c.openShift);
 }
 if(p.endsWith('/versions')){
 const r=list.find(x=>x.submission.submissionId===p.split('/').at(-2));
 if(!r||r.submission.currentVersion!==b.expectedVersion)return ok({title:'Practice entry changed.'},409);
 const s=r.submission;s.currentVersion++;
 s.versions.push({versionNo:s.currentVersion,payload:b.payload,submittedBy:7,submittedAt:new Date().toISOString(),note:b.note});
 calc();$('activity').textContent='Practice correction saved · No data sent';return ok(r);
 }
 if(p.endsWith('/submissions')){
 const old=list.find(x=>x.submission.submissionId===b.submissionId);if(old)return ok(old);
 const now=new Date().toISOString();
 const r={found,submission:{submissionId:b.submissionId,createdBy:7,kind:b.kind,stationCode:b.stationCode,shopId:c.openShift.shopId,productionDate:b.productionDate,shiftCode:b.shiftCode,status:'Submitted',currentVersion:1,createdAt:now,versions:[{versionNo:1,payload:b.payload,submittedBy:7,submittedAt:now}],decisions:[]},statusText:'Pending For Verification',changesFromPrevious:[]};
 list.unshift(r);calc();$('activity').textContent='Saved in practice only · '+list.length+(list.length===1?' entry · ':' entries · ')+(found?'Found '+found.replace('T',' at ')+' · ':'')+'No data sent';return ok(r,201);
 }
 return ok({title:'Outside this local demo. Use Reset to start again.'},400);
 }
 if(p.endsWith('/context'))return ok(base);
 if(p.endsWith('/models'))return ok(data.models);
 if(p.endsWith('/catalogue'))return ok(data.catalogue);
 if(p.endsWith('/submissions'))return ok(u.searchParams.get('status')==='Returned'?[]:list.filter(({submission:s})=>s.productionDate===u.searchParams.get('from')&&s.shiftCode===u.searchParams.get('shift')));
 if(p.includes('/submissions/'))return ok(list.find(x=>x.submission.submissionId===p.split('/').pop())||null);
 if(p.endsWith('/handover'))return ok({status:'Open',exceptions:[],machines:[],unsynced:0});
 return ok([]);
};
sessionStorage.setItem('qr.register.session',JSON.stringify({userId:7,token:'synthetic',role:'Inspector',gen:localStorage.getItem('qr.device.signout')||'0'}));
$('restartDemo').onclick=()=>{if(confirm('Clear the practice entries and restart?'))location.reload()};
})();
// Language selection reloads this self-contained simulation.
document.getElementById('lang').addEventListener('click', e => {
  if (!confirm(document.documentElement.lang === 'hi'
    ? 'भाषा बदलने से अभ्यास की एंट्रियाँ और रिपोर्ट मिट जाएँगी। आगे बढ़ें?'
    : 'Changing language restarts practice and clears entries and reports. Continue?')) e.stopImmediatePropagation();
}, true);
