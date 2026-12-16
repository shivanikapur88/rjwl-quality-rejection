(()=>{
const data=DATA_OBJECT, columns=MR_COLUMNS, $=id=>document.getElementById(id), list=[], c=data.context;
// Practice-only rosters. Never depend on the private masters.
const pt = data.stations.find(s => s.stage === 'PT');
for (const [stage, name, id] of [['PT','Pre-treatment',301],['FI','Final inspection',401],['PO','Post operations',501]]) {
 const code = stage + '-INSP';
 const station = stage==='PT' ? pt : {code,stage,name,shopId:id,kinds:['Rejection']};
 if(stage!=='PT'){
  data.stations.push(station);
  const choices = data.catalogue[pt.code].filter(d=>d.category==='CRAM');
  const names = stage==='PO' ? ['Post-op fault 1','Post-op fault 2','Post-op fault 3','Post-op fault 4','Post-op other'] : choices.map(d=>d.name);
  data.catalogue[code]=names.map((name,i)=>({...choices[i],stage,id:10000+id+i,stableKey:'SYN-'+stage+'-'+(i+1),
   category:stage==='PO'?'Casting':'CRAM',name,heading:name,sourceSheet:stage,requiresRemark:stage==='PO'?i===4:choices[i].requiresRemark}));
 }
 station.machines=[{id,code:'SYN-'+stage+'1',name:'Synthetic '+stage}];
 station.kinds.push('Production');
}
Object.assign(c,{stageTraceability:true,automaticDetection:true,displayName:'Practice',userId:7,people:[],stations:data.stations,openShift:null,shops:data.stations.map(s=>({id:s.shopId,name:s.name,code:s.stage})),castingShifts:{cutover:c.castingShifts.cutover,before:['S1','S2']}});
for (const st of data.stations)st.kinds=st.kinds.filter(k=>k!=='Transfer');
const hindi=localStorage.getItem('qr.register.lang')==='hi';
const msg=(en,hi)=>hindi?hi:en;
if(hindi){
 const put=(sel,text)=>document.querySelector(sel).textContent=text;
 put('.trybar b','R96 · ऑपरेटर अभ्यास');
 put('.trybar span','केवल अभ्यास के आँकड़े');
 put('#restartDemo','रीसेट करें');
 put('#activity','स्टेशन और फिर शिफ्ट S1 या S2 चुनें।');
 put('#reportDemo summary','प्रबंधन रिपोर्ट · उदाहरण शिफ्ट');
 put('#reportDemo p','जून 2031 का काल्पनिक उदाहरण। अभ्यास की एंट्रियों से यह रिपोर्ट नहीं बदलती। विवरण के लिए अनुभाग खोलें। प्रिंट में सभी अनुभाग आते हैं।');
 put('#help summary','निर्देश और एक्सेल डाउनलोड');
 const guide=[
 'मशीनिंग लाइन और S1 या S2 चुनें। मशीन चुने बिना शुरू करें। GDC और PT देखने के लिए स्टेशन बदलें।',
 'रिजेक्ट, SYN-M1 और मशीनिंग डिफ़ेक्ट चुनें। डिफ़ेक्ट, SYN-MODEL-P83, कैविटी 1 और दिखाई गई तारीख या उससे पहले की कास्टिंग तारीख चुनें। हर पहिया अलग दर्ज करें।',
 'सेव करके अपनी एंट्रियाँ देखें। GDC में SYN-G1 और PT में कास्टिंग शिफ्ट आज़माएँ। रीवर्क के लिए 3B, वेल्डिंग और कारण चुनें। हर वेल्ड अलग दर्ज करें।',
 'फ़ॉर्मूले के लिए उत्पादन और सेटिंग दर्ज करें। नीचे शीट खोलें। B में केवल मशीनिंग के MR और सेटिंग शामिल हैं।',
 'फ़ॉर्म में मदद देखें। कोई मान बदलकर वापस जाएँ और बदलाव हटाना रद्द करें। दो मिनट में पिछली एंट्री दोहराकर चेतावनी देखें।',
 'समस्या दर्ज करें और अलर्ट व QM पूर्वावलोकन देखें। समस्या हल करें और स्थिति जाँचें। डेटा कहीं नहीं भेजा जाता। हैंडओवर का पूर्वावलोकन भी देखें।',
 'हाल का डिफ़ेक्ट चुनें या नाम से खोजें। ड्राफ़्ट सहेजकर दोबारा खोलें। कैविटी न पढ़ पाने पर होल्ड दर्ज करें और QM पूर्वावलोकन में टैग देखें।'];
 document.querySelectorAll('#help li').forEach((li,i)=>li.textContent=guide[i]);
 put('#help p','सेव करते समय दोष मिलने की तारीख और समय अपने आप दर्ज होते हैं। कास्टिंग की तारीख, शिफ्ट और कैविटी भी ज़रूरी हैं। HOLD का समाधान सेक्शन इंचार्ज करते हैं। डिफ़ेक्ट मिलने का समय सर्वर को मिलने के समय से अलग है। अभ्यास में पहले और बाद में S1 और S2 हैं।');
 put('#help p+p','केवल अभ्यास के लिए। असली डेटा न डालें। लॉगिन, स्वीकृति, सिंक या हैंडओवर लाइव नहीं हैं। रीलोड या भाषा बदलने पर सेव की गई अभ्यास एंट्रियाँ मिट जाती हैं। उसी स्टेशन और शिफ्ट में ड्राफ़्ट दोबारा खोलें। रीसेट से ड्राफ़्ट भी मिट जाते हैं।');
 put('#overview','प्रबंधन रिपोर्ट (.xlsx)');put('#example','उदाहरण शिफ्ट (.xlsx)');put('#blank','खाली मशीन मास्टर (.xlsx)');
 put('#sheet summary','अभ्यास की एंट्रियाँ और मशीनिंग की गणना');
 put('#sheet p','शिफ्ट चुनें। हर एंट्री और डिफ़ेक्ट के सभी 20 कॉलम देखने के लिए तालिका खोलें।');
 document.querySelector('#sheet label').firstChild.nodeValue='शिफ्ट ';
 put('#entryTables summary','एंट्री का विवरण और डिफ़ेक्ट की संख्या');
 put('#entryTables p','सभी कॉलम देखने के लिए दाएँ स्क्रॉल करें। समय केवल अभ्यास के लिए है।');
 put('#entryTables h3','मशीन शॉप MR · मॉडल और कैविटी');put('#entryTables h3+p','कुल में सेटिंग के पहिए शामिल हैं।');
 put('#sheet > h3','उत्पादन का आधार');put('label[for=basis]','क्या गिनती में सेटिंग के पहिए शामिल हैं?');
 put('#basis option','सेटिंग सहित गिनती (A)');put('#basis option+option','सेटिंग रहित गिनती (D)');
 put('#basis+p','A कुल उत्पादन है। B में सेटिंग C शामिल है। D = A − C और E = B − C। प्रतिशत = E ÷ D × 100। डैश दिखे तो दिन, शिफ्ट और मॉडल के हिसाब से उत्पादन जाँचें। आधार बदलने से दर्ज गिनती नहीं बदलती।');
 put('#stageView h3','चरण के अनुसार रिजेक्शन');
 put('#stageView p','ऊपर शिफ्ट और उत्पादन का आधार चुनें। मशीनिंग में केवल MR गिना जाता है। कैविटी का प्रतिशत केवल कास्टिंग में दिखता है। उत्पादन अधूरा या गलत होने पर डैश दिखता है।');
 put('#stageView+h3','उदाहरण');put('#stageView+h3+p','उदाहरण में 200 में से 4 सेटिंग के पहिए घटाने पर 196 बचते हैं। दर 6 ÷ 196 = 3.06% है। 6 ÷ 200 = 3.00% है। नीचे सेटिंग सहित उत्पादन भरें।');
 document.querySelectorAll('.numbers label').forEach((n,i)=>n.firstChild.nodeValue=['कुल उत्पादन A ','कुल रिजेक्ट B ','सेटिंग C '][i]);
}
const labels={'Group':'समूह','Name':'नाम','Rejects':'रिजेक्ट','Rate %':'दर %','Production':'उत्पादन','Customer':'ग्राहक','Casting shift':'कास्टिंग शिफ्ट',Day:'दिन',Shift:'शिफ्ट',Stage:'चरण',Machine:'मशीन',Model:'मॉडल',Cavity:'कैविटी','Cast on':'कास्टिंग तारीख','Found at':'मिलने का समय',Entry:'एंट्री',Type:'प्रकार',Defect:'डिफ़ेक्ट',Qty:'मात्रा',Total:'कुल',Overall:'कुल','Model / cavity':'मॉडल / कैविटी','Model / customer':'मॉडल / ग्राहक','Final %':'अंतिम %',Rejection:'रिजेक्शन',Production:'उत्पादन',Rework:'रीवर्क',Setting:'सेटिंग'};
data.calendar.currentShift='S1';
const base={context:c,calendar:data.calendar},find=(a,id)=>a.find(m=>m.id===id);
const render=(id,head,rows)=>{
 const table=document.createElement('table');
 for(let [i,r] of [head,...rows].entries()){let tr=table.insertRow();for(let v of r){let cell=document.createElement(i?'td':'th');cell.textContent=(hindi && Object.hasOwn(labels,v)?labels[v]:v)??'–';if(i&&typeof v==='number'&&v>0)cell.className='hit';tr.append(cell);}}
 $(id).replaceChildren(table);
};
// Integer hundredths of a percent, half up as in the register export.
function percentage(e,d){
 const scaled=(BigInt(e)*20000n+BigInt(d))/(2n*BigInt(d));
 return (scaled/100n)+'.'+String(scaled%100n).padStart(2,'0');
}
function recalc(){
 const a=$('gross').valueAsNumber, b=$('rejects').valueAsNumber, k=$('setting').valueAsNumber;
 $('result').textContent=[a,b,k].every(Number.isSafeInteger)&&a>=b&&b>=k&&k>=0&&a>k?'D = '+(a-k)+'  ·  E = '+(b-k)+msg('  ·  Final rejection ','  ·  अंतिम रिजेक्शन ')+percentage(b-k,a-k)+msg('%  ·  Balance after these deductions ','%  ·  कटौती के बाद शेष ')+(a-b):msg('Check A ≥ B ≥ C ≥ 0 and A > C. Use whole wheels.','A ≥ B ≥ C ≥ 0 और A > C जाँचें। पूरे पहिए गिनें।');
}
['gross','rejects','setting'].forEach(id=>$(id).oninput=recalc);recalc();
function stageRates(){
 const groups=new Map(), gross=$('basis').value==='gross';
 for(const {submission:s} of list){
   if(!['Production','Rejection'].includes(s.kind) || !['S1+S2',s.shiftCode].includes($('shiftView').value))continue;
   const st=data.stations.find(x=>x.code===s.stationCode), p=s.versions.at(-1).payload;
   if(st.stage==='MC' && s.kind==='Rejection' && !['MR','Setting'].includes(p.category))continue;
   if(s.kind==='Production' && !p.produced)continue;
   const m=find(data.models,p.modelId), name=m.modelName, cavity=m.dies.find(x=>x.id===p.dieId)?.cavityNo;
   const machine=find(st.machines,p.machineId).code;
   const customer=m.customer || 'SYN-CUSTOMER-'+({'SYN-MODEL-A':'1','SYN-MODEL-B':'2'}[name]||'3');
   for(const [dimension,label] of [['Model',name],['Customer',customer],['Machine',machine],['Cavity',name+' / '+cavity]]){
     if(dimension==='Cavity'&&!cavity)continue;
     const key=JSON.stringify([st.stage,dimension,label]);
     if(!groups.has(key))groups.set(key,new Map());
     const cells=groups.get(key), id=JSON.stringify([s.productionDate,s.shiftCode,p.machineId,p.modelId,st.stage==='GDC'?p.dieId:null]);
     if(!cells.has(id))cells.set(id,{made:0,qty:0,setup:0});
     const cell=cells.get(id);
     if(s.kind==='Production')cell.made+=p.produced;
     else if(st.stage==='MC'&&p.category==='Setting')cell.setup+=p.quantity;
     else if(st.stage!=='MC'||p.category==='MR')cell.qty+=p.quantity;
   }
 }
 const output=[];
 for(const [key,cells] of [...groups].sort(([a],[b])=>a.localeCompare(b))){
   let count=0,units=0,ok=true;
   for(const {made,qty,setup} of cells.values()){
     const base=made-(gross?setup:0);
     if(made<=0 || base<qty)ok=false;
     count+=qty;units+=base;
   }
   output.push([...JSON.parse(key),count,ok?units:null,ok&&units>0?percentage(count,units)+'%':null]);
 }
 render('rates',['Stage','Group','Name','Rejects','Production','Rate %'],output);
}
function calc(){
 stageRates();
 const rows=[],cav=new Map(),byModel=new Map(),tot=new Map(), buckets=new Map();
 function counts(map,key){if(!map.has(key))map.set(key,columns.map(()=>0));return map.get(key)}
 for(const {submission:s,found} of list){
  if ($('shiftView').value!=='S1+S2' && $('shiftView').value!==s.shiftCode) continue;
  const p=s.versions.at(-1).payload,m=find(data.models,p.modelId),model=m?.modelName||'—',die=m?.dies?.find(x=>x.id===p.dieId)?.cavityNo||'—',st=data.stations.find(x=>x.code===s.stationCode),machine=find(st.machines,p.machineId)?.code||'—';
  rows.push([s.productionDate,s.shiftCode,st.stage,machine,model,die,p.castingDate,p.castingShift,p.detectedLocal?.replace('T',' '),s.kind,p.category||p.reworkOperation,p.defect,p.quantity??p.produced??p.operations]);
  if(st.stage!=='MC'||!(s.kind==='Production'||s.kind==='Rejection'&&['MR','Setting'].includes(p.category)))continue;
  const key=JSON.stringify([s.productionDate,s.shiftCode,p.modelId,p.machineId]);
  if(!buckets.has(key))buckets.set(key,{model,values:[0,0,0,false]});
  const t=buckets.get(key).values;
  if(s.kind==='Production'){t[0]+=p.produced;t[3]=true;continue;}
  const set=p.category==='Setting',i=columns.indexOf(set?'SETTING':p.defect);
  if(i<0){$('activity').textContent='Unmapped defect. Check the practice entry.';continue;}
  t[1]+=p.quantity;if(set)t[2]+=p.quantity;
  counts(cav,model+' / '+die)[i]+=p.quantity;counts(byModel,model)[i]+=p.quantity;
 }
 render('ledger',['Day','Shift','Stage','Machine','Model','Cavity','Cast on','Casting shift','Found at','Entry','Type','Defect','Qty'],rows);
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
   const key=data.models.find(x=>x.modelName===name)?.customer || 'SYN-CUSTOMER-'+({'SYN-MODEL-A':'1','SYN-MODEL-B':'2'}[name]||'3');
   if(!customers.has(key))customers.set(key,[0,0,0,true]);
   const g=customers.get(key);for(let i=0;i<3;i++)g[i]+=t[i];g[3]=g[3]&&t[3];
 }
 const grand=[0,0,0,!!tot.size];
 for(const t of tot.values()){for(let i=0;i<3;i++)grand[i]+=t[i];grand[3]=grand[3]&&t[3];}
 render('formula',['Model / customer','A','B','C','D','E','Final %'],[...tot,...customers,['Overall',grand]].map(([name,[n,b,k,ok]])=>{const a=n+($('basis').value==='net'?k:0),d=a-k;return [name,ok?a:null,b,k,ok?d:null,b-k,ok&&a>=b&&d>0?percentage(b-k,d)+'%':null]}));
}
$('shiftView').onchange=calc;$('basis').onchange=calc;calc();
const issues=[];
window.fetch=async (url,o={})=>{
 const u=new URL(url,'http://localhost'),p=u.pathname;
 const ok=(data,status=200)=>new Response(JSON.stringify(data),{status,headers:{'Content-Type':'application/json'}});
 if(p.endsWith('/issues') && o.method!=='POST')return ok(issues);
 if(o.method==='POST'){
 const b=JSON.parse(o.body||'{}');
 if(p.endsWith('/issues')) {
   if (b.issue===8 && issues.some(i=>i.issue===8 && !i.finishedAt && i.shop===b.shop && i.ref.toLowerCase()===b.ref.toLowerCase())) return ok({},409);
   const r={...b,created:new Date().toISOString()};
   issues.unshift(r);return ok(r);
 }
 if(p.endsWith('/resolve')){
   const r=issues.find(i=>i.id===p.split('/').at(-2));
   if(!r || r.resolved || (r.issue===8&&!b.cavity))return ok({},409);
   if (r.issue===8 && !find(data.models,b.modelId)?.dies.some(d=>d.isActive&&d.cavityNo===b.cavity))return ok({},400);
   r.modelId=b.modelId;
   r.resolved=new Date().toISOString();r.cavity=b.cavity;return ok(r);
 }
 if(p.endsWith('/finish')){
   const r=issues.find(i=>i.id===p.split('/').at(-2));
   // Practice has no approved bookings, so only release can be simulated.
   if(!r?.resolved || !b.released || b.bookingId)return ok({},409);
   if(list.some(({submission:s})=>s.shopId===r.shop && s.productionDate===r.date &&
      s.shiftCode===r.shift && s.versions.at(-1).payload.holdTag?.trim().toUpperCase()===r.ref.toUpperCase()))
     return ok({code:'hold_mismatch',args:[]},409);
   r.finishedAt=new Date().toISOString();return ok(r);
 }
 if(p.endsWith('/shift/start')){
 const st=data.stations.find(x=>x.code===b.stationCode);
 c.openShift={id:crypto.randomUUID(),userId:7,shopId:st.shopId,stationCode:st.code,productionDate:b.productionDate,shiftCode:b.shiftCode,startedAt:new Date().toISOString(),machineIds:st.machines.map(m=>m.id)};
 $('activity').textContent=st.name+' · '+b.shiftCode+msg(' · Practice mode',' · अभ्यास');return ok(c.openShift);
 }
 function duplicate(s,value){
   return s.kind==='Production' && list.some(({submission:t})=>{
     if(t.kind!=='Production'||t.submissionId===s.submissionId||t.productionDate!==s.productionDate||t.shiftCode!==s.shiftCode)return false;
     const prev=t.versions.at(-1).payload;
     return prev.machineId===value.machineId && (!prev.produced || !value.produced ||
       (prev.modelId===value.modelId && (prev.dieId??null)===(value.dieId??null)));
   });
 }
 function holdOk(s,value,old){
   const tag=v=>v?.holdTag?.trim().toUpperCase()||'';
   const t=tag(value);
   if(old && tag(old)!==t)return false;
   if(!t)return true;
   const st=data.stations.find(x=>x.code===s.stationCode);
   const h=issues.find(i=>i.issue===8&&!i.finishedAt&&i.ref.toUpperCase()===t&&i.station===s.stationCode);
   return !!h?.resolved && (h.date<s.productionDate || h.date===s.productionDate && h.shift===s.shiftCode) &&
     h.modelId===value.modelId && value.quantity===1 &&
     (!h.machine||h.machine===find(st.machines,value.machineId)?.code) &&
     find(data.models,value.modelId)?.dies.some(d=>d.id===value.dieId&&d.cavityNo===h.cavity) &&
     !list.some(({submission:r})=>r.submissionId!==s.submissionId && r.shopId===h.shop && r.productionDate>=h.date &&
       tag(r.versions.at(-1).payload)===t);
 }
 const conflict=()=>ok({code:'production_already_recorded',title:msg('Count already recorded. Correct the existing count.','गिनती दर्ज है। मौजूदा गिनती सुधारें।')},409);
 if(p.endsWith('/versions')){
 const r=list.find(x=>x.submission.submissionId===p.split('/').at(-2));
 if(!r||r.submission.currentVersion!==b.expectedVersion)return ok({title:'Practice entry changed.'},409);
 const s=r.submission;
 if(!holdOk(s,b.payload,s.versions.at(-1).payload))return ok({code:'hold_mismatch',args:[]},409);
 if(duplicate(s,b.payload))return conflict();
 s.currentVersion++;
 s.versions.push({versionNo:s.currentVersion,payload:b.payload,submittedBy:7,submittedAt:new Date().toISOString(),note:b.note});
 calc();$('activity').textContent=msg('Practice correction saved · No data sent','अभ्यास में सुधार सेव हुआ · डेटा नहीं भेजा गया');return ok(r);
 }
 if(p.endsWith('/submissions')){
 const old=list.find(x=>x.submission.submissionId===b.submissionId);if(old)return ok(old);
 const chosen=data.models.find(m=>m.id===b.payload.modelId);
 if((b.payload.modelId!=null&&!chosen?.isActive)||(b.payload.dieId!=null&&!chosen?.dies.some(d=>d.id===b.payload.dieId&&d.isActive)))
   return ok({code:'validation',title:msg('Choose an active model and cavity.','सक्रिय मॉडल और कैविटी चुनें।')},400);
 if(!holdOk(b,b.payload))return ok({code:'hold_mismatch',args:[]},409);
 if(duplicate(b,b.payload))return conflict();
 const now=new Date().toISOString();
 const found=b.payload.detectedLocal;const r={found,submission:{submissionId:b.submissionId,createdBy:7,kind:b.kind,stationCode:b.stationCode,shopId:c.openShift.shopId,productionDate:b.productionDate,shiftCode:b.shiftCode,status:'Submitted',currentVersion:1,createdAt:now,versions:[{versionNo:1,payload:b.payload,submittedBy:7,submittedAt:now}],decisions:[]},statusText:'Pending For Verification',changesFromPrevious:[]};
 list.unshift(r);calc();$('activity').textContent=hindi?'अभ्यास में सेव हुआ · कुल एंट्रियाँ '+list.length+' · डेटा नहीं भेजा गया':'Saved in practice only · '+list.length+(list.length===1?' entry · ':' entries · ')+(found?'Found '+found.replace('T',' at ')+' · ':'')+'No data sent';return ok(r,201);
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
$('restartDemo').onclick=()=>{if(confirm(msg('Clear the practice entries and restart?','अभ्यास की एंट्रियाँ हटाकर फिर शुरू करें?'))){
 for(const k of Object.keys(localStorage)) if(k.startsWith('qr.recovery.') || k.startsWith('qr.quarantine.') || k.startsWith('qr.recent.') || k.startsWith('practice.used.'))localStorage.removeItem(k);
 for(const k of Object.keys(sessionStorage)) if(k.startsWith('qr.draft.'))sessionStorage.removeItem(k);
 location.reload();
}};
})();
window.addEventListener('pagehide', e=>{
 if(!e.persisted) indexedDB.deleteDatabase('sam87-practice-'+practiceId);
});
// Language selection reloads this self-contained simulation.
document.getElementById('lang').addEventListener('click', e => {
  if (!confirm(document.documentElement.lang === 'hi'
    ? 'भाषा बदलने से अभ्यास की एंट्रियाँ और रिपोर्ट मिट जाएँगी। आगे बढ़ें?'
    : 'Changing language restarts practice and clears entries and reports. Continue?')) e.stopImmediatePropagation();
}, true);
