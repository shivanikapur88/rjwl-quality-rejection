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
  // R124: FI has its own list, as the register does (script 22): no run-out, three paint defects. Not the PT list.
  const names = stage==='PO' ? ['Post-op fault 1','Post-op fault 2','Post-op fault 3','Post-op fault 4','Post-op other']
   : choices.map(d=>d.name).filter(n=>n!=='RUN OUT').flatMap(n=>n==='GAS BLOCK' ? ['OVER DIE COAT',n] : /^OTHERS/.test(n) ? ['PAINT PEEL OFF','OVER DFT',n] : [n]);
  data.catalogue[code]=names.map((name,i)=>({...choices[0],stage,id:10000+id+i,stableKey:'SYN-'+stage+'-'+(i+1),
   category:stage==='PO'?'Casting':'CRAM',name,heading:name,sourceSheet:stage,requiresRemark:/oth/i.test(name)}));
 }
 station.machines=[{id,code:'SYN-'+stage+'1',name:'Synthetic '+stage}];
 station.kinds=station.kinds.filter(k=>k!=='Production');
}
// Private review only: the six lists of the plant's own booking sheets, in their order. A name the register has keeps its register row; a name without one
// gets a practice row that has no export column. The plant's heading is kept with each name.
Object.entries(data.suppliedDefects||{}).forEach(([key,list],n)=>{
 const [stage,category]=key.split(' '),st=data.stations.find(s=>s.stage===stage),was=data.catalogue[st.code],mine=stage==='PO'||stage==='FI'?[]:was.filter(d=>d.category===category);
 data.catalogue[st.code]=[...was.filter(d=>d.category!==category),...list.map((x,i)=>{
  const row=mine.find(d=>d.name===x.name);
  return row?{...row,heading:x.heading}:{...was.find(d=>d.category===category),id:10700+100*n+i,name:x.name,heading:x.heading,stableKey:'REVIEW-'+stage+'-'+category+'-'+(i+1),sourceColumn:null,exportAlias:null,requiresRemark:/^oth/i.test(x.name)};
 })];
});
if(data.makerOperations){
 c.makerWorkflow=true;
 for(const st of data.stations){
  const bp=c.layout.bookingPoints.find(x=>x.stage===st.stage && data.makerOperations.some(op=>op.point===x.code));
  if(!bp)throw Error('Missing practice operation list');
  if(!st.kinds.includes('Rework'))st.kinds.push('Rework');
  const rows=data.catalogue[st.code].filter(o=>!o.category.startsWith('Rework'));
  data.makerOperations.filter(x=>x.point===bp.code).forEach((x,index)=>{
   const operation=bp.code+'-'+x.name,stage=bp.reworkGroup;
   rows.push({operation,stage,category:'ReworkOperation',name:x.name,optionNo:index+1});
   x.causes.forEach((name,j)=>rows.push({operation,stage,category:'ReworkCause',name,optionNo:j+1}));
  });
  data.catalogue[st.code]=rows;
 }
}
Object.assign(c,{confirmedRules:true,castingCells:data.reviewCells || ['SYN-CELL-1','SYN-CELL-2'],stageTraceability:true,automaticDetection:true,displayName:'Practice',userId:7,people:[],stations:data.stations,openShift:null,shops:data.stations.map(s=>({id:s.shopId,name:s.name,code:s.stage})),castingShifts:{cutover:c.castingShifts.cutover,before:['S1','S2']}});
for (const st of data.stations)st.kinds=st.kinds.filter(k=>k!=='Transfer');
const hindi=localStorage.getItem('qr.register.lang')==='hi';
const msg=(en,hi)=>hindi?hi:en;
$('reviewProfile').textContent = [
 msg('Offline practice · Simulated handover','ऑफ़लाइन अभ्यास · शिफ्ट सौंपने का अभ्यास'),
 data.reviewCells ? msg('Private static roster','निजी स्थिर सूची') : msg('Sample roster','नमूना सूची'),
 msg('No daily assignments. PO, PT and FI machines are examples.','दैनिक सूची उपलब्ध नहीं है। PO, PT और FI की मशीनें उदाहरण हैं।')
  + (data.suppliedDefects ? '' : msg(' PO defect options are examples.',' PO के डिफ़ेक्ट विकल्प उदाहरण हैं।')),
 msg('Practice totals update here until reload. Excel downloads and PDFs are fixed examples.',
     'पेज फिर खोलने तक अभ्यास के कुल यहाँ बदलते हैं। एक्सेल और पीडीएफ स्थिर उदाहरण हैं।')
].join(' · ');
if(hindi){
 const put=(sel,text)=>document.querySelector(sel).textContent=text;
 put('.trybar b',document.querySelector('.trybar b').textContent.split(' · ')[0]+' · ऑपरेटर अभ्यास');
 put('.trybar span','केवल अभ्यास के आँकड़े');
 put('#restartDemo','रीसेट करें');
 put('#activity','स्टेशन और फिर शिफ्ट S1 या S2 चुनें।');
 put('#reportDemo summary','प्रबंधन रिपोर्ट · उदाहरण शिफ्ट');
 put('#reportDemo p','जून 2031 का काल्पनिक उदाहरण। अभ्यास की एंट्रियों से यह रिपोर्ट नहीं बदलती। विवरण के लिए अनुभाग खोलें। प्रिंट में सभी अनुभाग आते हैं।');
 put('#help summary','निर्देश और एक्सेल डाउनलोड');
 const guide=[
 'मशीनिंग लाइन और S1 या S2 चुनें। मशीन चुने बिना शुरू करें। GDC और PT देखने के लिए स्टेशन बदलें।',
 'रिजेक्ट, SYN-M1 और मशीनिंग डिफ़ेक्ट चुनें। डिफ़ेक्ट, SYN-MODEL-P83, कैविटी 1 और दिखाई गई तारीख या उससे पहले की कास्टिंग तारीख चुनें। हर पहिया अलग दर्ज करें।',
 'सेव करके अपनी एंट्रियाँ देखें। GDC में SYN-G1 और PT में कास्टिंग शिफ्ट आज़माएँ। रीवर्क के लिए कास्टिंग की तारीख और शिफ्ट, ऑपरेशन, कारण, मॉडल और कैविटी चुनें। GDC में सेल और मशीन, और मशीनिंग में मशीन चुनें। हर रीवर्क ऑपरेशन अलग दर्ज करें।',
 'फ़ॉर्मूले के लिए उत्पादन और सेटिंग दर्ज करें। नीचे शीट खोलें। B में केवल मशीनिंग के MR और सेटिंग शामिल हैं।',
 'फ़ॉर्म में मदद देखें। कोई मान बदलकर वापस जाएँ और बदलाव हटाना रद्द करें। दो मिनट में पिछली एंट्री दोहराकर चेतावनी देखें।',
 'समस्या दर्ज करें और अलर्ट व QM पूर्वावलोकन देखें। समस्या हल करें और स्थिति जाँचें। डेटा कहीं नहीं भेजा जाता। हैंडओवर का पूर्वावलोकन भी देखें।',
 'हाल का डिफ़ेक्ट चुनें या नाम से खोजें। ड्राफ़्ट सहेजकर दोबारा खोलें। कैविटी न पढ़ पाने पर होल्ड दर्ज करें। पुष्टि के बाद उसी टैग और कैविटी के साथ रिजेक्शन दर्ज करें।'];
 document.querySelectorAll('#help li').forEach((li,i)=>li.textContent=guide[i]);
 put('#help p','अभ्यास में होल्ड और पुष्टि का समय S1 में 08:30 और 08:45, S2 में 20:30 और 20:45 है। सामान्य एंट्री में सेव का समय और होल्ड पर कैविटी की पुष्टि का समय दर्ज होता है। कास्टिंग की तारीख, शिफ्ट और कैविटी भी ज़रूरी हैं। HOLD का समाधान सेक्शन इंचार्ज करते हैं। डिफ़ेक्ट मिलने का समय सर्वर को मिलने के समय से अलग है। अभ्यास में पहले और बाद में S1 और S2 हैं।');
 put('#help p+p','केवल अभ्यास के लिए। असली डेटा न डालें। लॉगिन, स्वीकृति, सिंक या हैंडओवर लाइव नहीं हैं। रीलोड या भाषा बदलने पर सेव की गई अभ्यास एंट्रियाँ मिट जाती हैं। उसी स्टेशन और शिफ्ट में ड्राफ़्ट दोबारा खोलें। रीसेट से ड्राफ़्ट भी मिट जाते हैं।');
 put('#overview','प्रबंधन रिपोर्ट (.xlsx)');put('#example','उदाहरण शिफ्ट (.xlsx)');put('#blank','खाली मशीन मास्टर (.xlsx)');
 put('#sheet summary','अभ्यास की एंट्रियाँ और मशीनिंग की गणना');
 put('#sheet p','शिफ्ट चुनें। हर एंट्री और डिफ़ेक्ट के सभी 20 कॉलम देखने के लिए तालिका खोलें।');
 document.querySelector('#sheet label').firstChild.nodeValue='शिफ्ट ';
 put('#entryTables summary','एंट्री का विवरण और डिफ़ेक्ट की संख्या');
 put('#entryTables p','सभी कॉलम देखने के लिए दाएँ स्क्रॉल करें। समय केवल अभ्यास के लिए है।');
 put('#entryTables h3','मशीन शॉप MR · मॉडल और कैविटी');put('#entryTables h3+p','कुल में सेटिंग के पहिए शामिल हैं।');
 put('#sheet > h3','मशीनिंग उत्पादन');

 put('#sheet > h3+p','सेटिंग सहित कुल गिनती दर्ज करें। वास्तविक उत्पादन D = A − C। वास्तविक रिजेक्शन E = B − C। MR के बाद शेष = D − E। अंतिम प्रतिशत = E ÷ D × 100।');
 put('#stageView h3','चरण के अनुसार रिजेक्शन');
 put('#stageView p','अवधि की पुष्टि बाकी है। PO, PT और FI की मशीन दरों के लिए स्वीकृत मिलान चाहिए। मशीनिंग में केवल MR गिनें। PO में कास्टिंग का उत्पादन लें। PT और FI के लिए कुल मशीनिंग में से सेटिंग एक बार घटाएँ। कैविटी की दर के लिए इसी अवधि का मॉडल और कैविटी अनुसार कास्टिंग उत्पादन लें।');
 put('#stageView+h3','उदाहरण');put('#stageView+h3+p','200 में से 4 सेटिंग घटाने पर 196। 6 रिजेक्ट के बाद 190 शेष। दर 6 ÷ 196 = 3.06%।');
 document.querySelectorAll('.numbers label').forEach((n,i)=>n.firstChild.nodeValue=['कुल उत्पादन A ','कुल रिजेक्ट B ','सेटिंग C '][i]);
}
const labels={'MR balance':'MR के बाद शेष',Cell:'सेल','Group':'समूह','Name':'नाम','Rejects':'रिजेक्ट','Rate %':'दर %','Production':'उत्पादन','Customer':'ग्राहक','Casting shift':'कास्टिंग शिफ्ट',Day:'दिन',Shift:'शिफ्ट',Stage:'चरण',Machine:'मशीन',Model:'मॉडल',Cavity:'कैविटी','Cast on':'कास्टिंग तारीख','Found at':'मिलने का समय',Entry:'एंट्री',Type:'प्रकार',Defect:'डिफ़ेक्ट',Qty:'मात्रा',Total:'कुल',Overall:'कुल','Model / cavity':'मॉडल / कैविटी','Model / customer':'मॉडल / ग्राहक','Final %':'अंतिम %',Rejection:'रिजेक्शन',Production:'उत्पादन',Rework:'रीवर्क',Setting:'सेटिंग'};
data.calendar.currentShift='S1';
const base={context:c,calendar:data.calendar},find=(a,id)=>a.find(m=>m.id===id);
const render=(id,head,rows)=>{
 const table=document.createElement('table');
 for(let [i,r] of [head,...rows].entries()){let tr=table.insertRow();for(let v of r){let cell=document.createElement(i?'td':'th');cell.textContent=(hindi && Object.hasOwn(labels,v)?labels[v]:v)??'–';if(i&&typeof v==='number'&&v>0)cell.className='hit';
   if(i && id==='rates' && tr.cells.length===6 && v && ![msg('Recorded','दर्ज है'),msg('Period comparison','अवधि की तुलना')].includes(v))
     cell.className='mgWarning';
   tr.append(cell);}}
 $(id).replaceChildren(table);
};
// Integer hundredths of a percent, half up as in the register export.
function percentage(e,d){
 const scaled=(BigInt(e)*20000n+BigInt(d))/(2n*BigInt(d));
 return (scaled/100n)+'.'+String(scaled%100n).padStart(2,'0');
}
// Compare both bases to explain the approved denominator without writing any report state.
$('compareTitle').textContent=msg('PT and FI · Compare production bases','PT और FI · उत्पादन के आधार की तुलना');
$('compareNote').textContent=msg('Use the after-setting rate for PT and FI. Gross is shown for comparison only. These practice values stay out of reports.',
 'PT और FI के लिए सेटिंग घटाने के बाद वाली दर लें। कुल गिनती केवल तुलना के लिए है। अभ्यास के आँकड़े रिपोर्ट में नहीं जाएँगे।');
$('basisA').textContent=msg('Total machined','कुल मशीनिंग');
$('basisC').textContent=msg('Setting wheels','सेटिंग के पहिए');
$('basisLoss').textContent=msg('PT or FI rejects','PT या FI रिजेक्ट');
function compareBases(){
 const [a,c,n]=['basisGross','basisSetup','basisRejects'].map(k=>$(k).valueAsNumber);
 const rate=d=>d>0? n+' ÷ '+d+' = '+percentage(n,d)+'%':'—';
 const bad=![a,c,n].every(k=>Number.isSafeInteger(k)&&k>=0)||c>a;
 $('basisResult').textContent=bad?msg('Use whole counts. Setting cannot exceed total machined.',
   'पूरी गिनती भरें। सेटिंग कुल मशीनिंग से अधिक नहीं हो सकती।'):
   msg('Gross','कुल')+' · '+rate(a)+'   /   '+msg('After setting','सेटिंग घटाकर')+' · '+rate(a-c)+
   (n>a-c?msg(' · Check production and timing.',' · उत्पादन और समय जाँचें।'):'');
}
for(const key of ['basisGross','basisSetup','basisRejects'])$(key).oninput=compareBases;
compareBases();
function recalc(){
 const a=$('gross').valueAsNumber, b=$('rejects').valueAsNumber, k=$('setting').valueAsNumber;
 $('result').textContent=[a,b,k].every(Number.isSafeInteger)&&a>=b&&b>=k&&k>=0&&a>k?'D = '+(a-k)+'  ·  E = '+(b-k)+msg('  ·  Final rejection ','  ·  अंतिम रिजेक्शन ')+percentage(b-k,a-k)+msg('%  ·  Balance after these deductions ','%  ·  कटौती के बाद शेष ')+(a-b):msg('Check A ≥ B ≥ C ≥ 0 and A > C. Use whole wheels.','A ≥ B ≥ C ≥ 0 और A > C जाँचें। पूरे पहिए गिनें।');
}
['gross','rejects','setting'].forEach(id=>$(id).oninput=recalc);recalc();
// A tablet idle count covers a machine, not a model. Retain it for
// warning checks without inventing a model, customer or cavity row.
const idleKey=(s,p)=>JSON.stringify([stageKey(s),s.productionDate,s.shiftCode,p.machineId,p.castingCell??null]);
const stageKey=s=>data.stations.find(x=>x.code===s.stationCode)?.stage;
function idleCounts(){
 const idle=new Set();
 for(const {submission:s} of list){
   const p=s.versions.at(-1).payload;
   if(s.kind==='Production' && p.produced===0 && p.modelId==null && p.dieId==null)idle.add(idleKey(s,p));
 }
 return idle;
}
const machineKey=(s,p)=>JSON.stringify([stageKey(s),s.productionDate,s.shiftCode,p.machineId]);
function conflictingMachines(){
 const counts=new Map();
 for(const {submission:s} of list){
   if(s.kind!=='Production'||!['S1+S2',s.shiftCode].includes($('shiftView').value))continue;
   const p=s.versions.at(-1).payload, key=machineKey(s,p);
   if(p.machineId!=null)counts.set(key,(counts.get(key)||0)|(p.produced===0?1:p.produced>0?2:0));
 }
 return new Set([...counts].filter(([,mask])=>mask===3).map(([key])=>key));
}
function stageRates(idle, conflicts=conflictingMachines()){
 // Index the evidence separately. CRAM must never add an MR group or quantity.
 const keyOf=(s,p)=>JSON.stringify([s.stationCode,s.productionDate,s.shiftCode,p.machineId,p.modelId]);
 const cram=new Set();
 for(const {submission:s} of list) {
   const p=s.versions.at(-1).payload;
   if(s.kind==='Rejection' && p.category==='CRAM')cram.add(keyOf(s,p));
 }
 const groups=new Map();
 for(const {submission:s} of list){
   if(!['Production','Rejection'].includes(s.kind) || !['S1+S2',s.shiftCode].includes($('shiftView').value))continue;
   const st=data.stations.find(x=>x.code===s.stationCode), p=s.versions.at(-1).payload;
   if(st.stage==='MC' && s.kind==='Rejection' && !['MR','Setting'].includes(p.category))continue;
   const m=find(data.models,p.modelId), name=m?.modelName, cavity=m?.dies.find(x=>x.id===p.dieId)?.cavityNo;
   const machine=find(st.machines,p.machineId).code;
   const customer=m?.customer || 'SYN-CUSTOMER-'+({'SYN-MODEL-A':'1','SYN-MODEL-B':'2'}[name]||'3');
   for(const [dimension,label] of [['Model',name],['Customer',customer],['Machine',machine],['Cavity',name+' / '+cavity]]){
     if(!m && dimension!=='Machine')continue;
     if(dimension==='Cavity'&&!cavity)continue;
     const key=JSON.stringify([st.stage,dimension,label]);
     if(!groups.has(key))groups.set(key,new Map());
     const cells=groups.get(key), id=JSON.stringify([s.productionDate,s.shiftCode,p.machineId,p.modelId,st.stage==='GDC'?p.dieId:null,p.castingCell??null]);
     if(!cells.has(id))cells.set(id,{made:0,qty:0,setup:0,recorded:false,seen:idle.has(idleKey(s,p))});
     const cell=cells.get(id);
     if(conflicts.has(machineKey(s,p)))cell.conflict=true;
     if(s.kind==='Production'){cell.made+=p.produced;cell.seen=cell.recorded=true;}
     else if(st.stage==='MC'&&p.category==='Setting'){
       cell.setup+=p.quantity;
       cell.cram=cram.has(keyOf(s,p));
     }
     else if(st.stage!=='MC'||p.category==='MR')cell.qty+=p.quantity;
   }
 }
 const output=[];
 for(const [key,cells] of [...groups].sort(([a],[b])=>a.localeCompare(b))){
   const [stage,dim,label]=JSON.parse(key);
   const cavity=dim==='Cavity', down=['PT','FI'].includes(stage);
   const source=cavity || stage==='PO'?'GDC':down?'MC':stage;
   const den=dim==='Machine' && source!==stage ? null : groups.get(JSON.stringify([source,dim,label]));
   let count=0,units=0;
   for(const cell of cells.values())count+=cell.qty;
   // A machine-only idle entry can explain a warning, never a model count.
   const counts=den ? [...den.values()].filter(x=>x.recorded) : [];
   const input=counts.reduce((sum,x)=>sum+x.made,0);
   units=input;
   // R112 (plant reply C6): MC, PT and FI use machining actual production, excluding setting.
   if(input && source==='MC' && !cavity) for(const cell of den.values()) units-=cell.setup;
   const observed=Array.from(cells.values());
   let check=null;
   if(stage==='GDC'||stage==='MC'&&!cavity){
     const problems=[];
     if(observed.some(x=>x.conflict))problems.push(msg('Conflicting counts','गिनती में अंतर है'));
     if(observed.some(x=>!x.seen))problems.push(msg('Missing production','उत्पादन दर्ज नहीं है'));
     if(observed.some(x=>(x.qty+x.setup>x.made || x.cram && x.setup===x.made) && x.made>0))problems.push(msg('Check deductions','कटौती जाँचें'));
     if(observed.some(x=>x.seen&&!x.made&&x.qty+x.setup))problems.push(msg('Rejects at zero','शून्य उत्पादन पर रिजेक्ट'));
     if(problems.length)check=problems.join(' · ');
     else if(observed.every(x=>!x.made))check=msg('Zero production','शून्य उत्पादन');
     else if(observed.some(x=>!x.made))check=msg('Includes zero','शून्य शामिल है');
     else check=msg('Recorded','दर्ज है');
   }
   const conflict=msg('Conflicting counts','गिनती में अंतर है');
   if(!check)check=den==null && dim==='Machine' && source!==stage ? msg('Mapping pending','मिलान बाकी है') :
     !counts.length ? msg('Missing production','उत्पादन दर्ज नहीं है') :
     units===0 ? (count ? msg('Rejects at zero','शून्य उत्पादन पर रिजेक्ट') : msg('Zero production','शून्य उत्पादन')) :
     units<count ? msg('Check deductions','कटौती जाँचें') :
     cavity||down ? msg('Period comparison','अवधि की तुलना') : msg('Recorded','दर्ज है');
   if(counts.some(x=>x.conflict) && !check.includes(conflict)){
     const plain=[msg('Zero production','शून्य उत्पादन'),msg('Includes zero','शून्य शामिल है'),
       msg('Recorded','दर्ज है'),msg('Period comparison','अवधि की तुलना')];
     check=plain.includes(check)?conflict:conflict+' · '+check;
   }
   output.push([stage,dim,label,count,units>=0 && counts.length?units:null,units>0?percentage(count,units)+'%':null,check]);

 }
 // R124, as in the report: a stage without its own count says what is known to be wrong with the production it uses,
 // and one model's count never hides another's.
 const gaps=[msg('Missing production','उत्पादन दर्ज नहीं है'),msg('Check deductions','कटौती जाँचें'),msg('Rejects at zero','शून्य उत्पादन पर रिजेक्ट')];
 const clash=msg('Conflicting counts','गिनती में अंतर है'), rowOf=(stage,dim,label)=>output.find(r=>r[0]===stage&&r[1]===dim&&r[2]===label);
 for(const dim of ['Model','Customer','Cavity'])for(const row of output.filter(r=>r[1]===dim && r[0]!=='GDC' && (r[0]!=='MC'||dim==='Cavity'))){
   const own=dim!=='Customer'?[]:data.models.filter(m=>(m.customer||'SYN-CUSTOMER-'+({'SYN-MODEL-A':'1','SYN-MODEL-B':'2'}[m.modelName]||'3'))===row[2]).map(m=>rowOf(row[0],'Model',m.modelName));
   const states=[row,rowOf(dim==='Cavity'||row[0]==='PO'?'GDC':'MC',dim,row[2]),...own].filter(Boolean).map(r=>r[6]);
   const found=gaps.filter(g=>states.some(s=>s.includes(g)));
   if(found.length)row[6]=[...row[6].includes(clash)?[clash]:[],...found].join(' · ');
 }
 render('rates',['Stage','Group','Name','Rejects','Production','Rate %',msg('Coverage','उत्पादन जाँच')],output);
}
function outputExceptions(idle){
 const counts=new Map(), losses=[], later=new Map();
 const keyOf=(s,p)=>JSON.stringify([stageKey(s),p.machineId,p.modelId,stageKey(s)==='GDC'?p.dieId:null,p.castingCell??null]);
 for(const {submission:s} of list){
   const stage=stageKey(s),p=s.versions.at(-1).payload;
   if(!['GDC','MC'].includes(stage)||!['Production','Rejection'].includes(s.kind)||
      !['S1+S2',s.shiftCode].includes($('shiftView').value))continue;
   const key=JSON.stringify([machineKey(s,p),p.modelId,stage==='GDC'?p.dieId:null,p.castingCell??null]);
   if(!counts.has(key))counts.set(key,{gross:0,setup:0,rejected:0,seen:idle.has(idleKey(s,p))});
   const cell=counts.get(key);
   if(s.kind==='Production'){
     if(p.produced>0 && p.machineId && p.modelId && (stage!=='GDC'||p.dieId && p.castingCell)){
       const id=keyOf(s,p);
       if(!later.has(id))later.set(id,new Set());
       later.get(id).add(s.productionDate);
     }
     cell.gross+=p.produced;cell.seen=true;continue;
   }
   if(stage==='MC'&&p.category==='Setting')cell.setup+=p.quantity;
   if(stage==='MC'&&p.category==='CRAM')cell.cram=true;
   if(stage==='GDC'||p.category==='MR')cell.rejected+=p.quantity;
   losses.push({s,stage,p,cell});
 }
 const rows=[];
 for(const {s,stage,p,cell} of losses){
   const actual=cell.gross-cell.setup;
   const overrun=cell.gross>0 && actual>=0 && cell.rejected>actual && (stage==='GDC'||['MR','Setting'].includes(p.category));
   const invalid=overrun || stage==='MC' && cell.gross>0 && (cell.setup>cell.gross || cell.cram && actual===0);
   if(!invalid && cell.gross>0 && !(stage==='MC'&&p.category!=='Setting'&&cell.gross===cell.setup))continue;
   const m=find(data.models,p.modelId), station=data.stations.find(x=>x.code===s.stationCode);
   rows.push([s.productionDate,s.shiftCode,stage,stage==='GDC'?p.castingCell:null,find(station.machines,p.machineId)?.code,
     m?.modelName,m?.dies.find(x=>x.id===p.dieId)?.cavityNo,p.category,p.quantity,
     invalid?msg('Check deductions','कटौती जाँचें'):cell.seen?msg('Rejects at zero','शून्य उत्पादन पर रिजेक्ट'):msg('Missing production','उत्पादन दर्ज नहीं है'),s.submissionId,
     [...(later.get(keyOf(s,p))||[])].sort().find(d=>d>s.productionDate)||null,
     stage==='MC'&&cell.seen?cell.gross:null,stage==='MC'?cell.setup:null]);
 }
 $('exceptionTitle').textContent=msg('Output exceptions · GDC and MC','उत्पादन की जाँच बाकी है · GDC और MC');
 $('exceptionNote').textContent=msg('Selected shifts only. Gross and setting totals repeat for each affected entry. Do not add them again. A later count does not move a loss.', 'केवल चुनी हुई शिफ्टें। कुल और सेटिंग की दोहराई हुई गिनती फिर से न जोड़ें। ये एंट्रियाँ पता चलने के दिन ही गिनी गई हैं। इन्हें अगले दिन नहीं जोड़ा गया है।');
 $('outputExceptions').hidden=!rows.length;
 render('outputRows',['Day','Shift','Stage',msg('Cell','सेल'),'Machine','Model','Cavity','Type','Qty',msg('Check','जाँच'),msg('Booking','बुकिंग'),msg('Next day observed','अगला उत्पादन दिन'),msg('Gross input','कुल गिनती'),msg('Setting in group','समूह में सेटिंग')],rows);
}
function calc(){
 const idle=idleCounts();
 const conflicts=conflictingMachines();
 stageRates(idle,conflicts);
 outputExceptions(idle);
 let recordedIdle=false,mcConflict=false;
 const rows=[],cav=new Map(),byModel=new Map(),tot=new Map(), buckets=new Map();
 function counts(map,key){if(!map.has(key))map.set(key,columns.map(()=>0));return map.get(key)}
 for(const {submission:s,found} of list){
  if ($('shiftView').value!=='S1+S2' && $('shiftView').value!==s.shiftCode) continue;
  const p=s.versions.at(-1).payload,m=find(data.models,p.modelId),model=m?.modelName||'—',die=m?.dies?.find(x=>x.id===p.dieId)?.cavityNo||'—',st=data.stations.find(x=>x.code===s.stationCode),machine=find(st.machines,p.machineId)?.code||'—';
  rows.push([s.productionDate,s.shiftCode,st.stage,machine,model,die,p.castingDate,p.castingShift,p.detectedLocal?.replace('T',' '),s.kind,p.category||p.reworkOperation,p.defect,p.quantity??p.produced??p.operations,p.castingCell]);
  if(st.stage!=='MC'||!(s.kind==='Production'||s.kind==='Rejection'&&['MR','Setting'].includes(p.category)))continue;
  if(conflicts.has(machineKey(s,p)))mcConflict=true;
  const key=JSON.stringify([s.productionDate,s.shiftCode,p.modelId,p.machineId]);
  if(s.kind==='Production' && p.produced===0 && p.modelId==null){recordedIdle=true;continue;}
  if(!buckets.has(key))buckets.set(key,{model,recorded:false,values:[0,0,0,idle.has(idleKey(s,p))]});
  const t=buckets.get(key).values;
  if(s.kind==='Production'){t[0]+=p.produced;t[3]=true;buckets.get(key).recorded=true;continue;}
  const set=p.category==='Setting',i=columns.indexOf(set?'SETTING':p.defect);
  if(i<0){$('activity').textContent='Unmapped defect. Check the practice entry.';continue;}
  t[1]+=p.quantity;if(set)t[2]+=p.quantity;
  counts(cav,model+' / '+die)[i]+=p.quantity;counts(byModel,model)[i]+=p.quantity;
 }
 render('ledger',['Day','Shift','Stage','Machine','Model','Cavity','Cast on','Casting shift','Found at','Entry','Type','Defect','Qty','Cell'],rows);
 for(const [id,map,label] of [['cav',cav,'Model / cavity'],['breakdown',byModel,'Model']])render(id,[label,...columns.map(v=>v==='DENT'?'DENT MR':v),'Total'],[...map].map(([k,v])=>[k,...v,v.reduce((x,y)=>x+y,0)]));
 // A missing count leaves the shift review incomplete.

 const warnings=new Set();
 if(mcConflict)warnings.add(msg('Conflicting counts','गिनती में अंतर है'));

 for(const {model,recorded,values:[n,b,k,seen]} of buckets.values()){
   if(!seen)warnings.add(msg('Missing production','उत्पादन दर्ज नहीं है'));
   else if(!n&&b)warnings.add(msg('Rejects at zero','शून्य उत्पादन पर रिजेक्ट'));
   else if(b>n)warnings.add(msg('Check deductions','कटौती जाँचें'));
   else if(!n)warnings.add(msg('Zero production','शून्य उत्पादन'));
   if(!tot.has(model))tot.set(model,[0,0,0,false]);
   const t=tot.get(model);
   t[0]+=n;t[1]+=b;t[2]+=k;
   t[3]=t[3]||recorded;
 }
 if(recordedIdle && !warnings.size)warnings.add([...buckets.values()].some(x=>x.values[0]>0)?msg('Includes zero','शून्य शामिल है'):msg('Zero production','शून्य उत्पादन'));
 let note=$('practiceCoverage');
 if(!note){
   note=document.createElement('p');note.id='practiceCoverage';note.setAttribute('role','status');
   note.className='note warn';$('formula').before(note);
 }
 note.hidden=!warnings.size;
 note.textContent=[...warnings].join(' · ')+(warnings.size?msg('. Rates with missing or conflicting counts are provisional. Check the machine, model and shift.','। अधूरी या गलत गिनती पर दर अस्थायी है। मशीन, मॉडल और शिफ्ट जाँचें।'):'');
 const customers=new Map();
 for(const [name,t] of tot){
   const key=data.models.find(x=>x.modelName===name)?.customer || 'SYN-CUSTOMER-'+({'SYN-MODEL-A':'1','SYN-MODEL-B':'2'}[name]||'3');
   if(!customers.has(key))customers.set(key,[0,0,0,false]);
   const g=customers.get(key);for(let i=0;i<3;i++)g[i]+=t[i];g[3]=g[3]||t[3];
 }
 const grand=[0,0,0,recordedIdle];
 for(const t of tot.values()){for(let i=0;i<3;i++)grand[i]+=t[i];grand[3]=grand[3]||t[3];}
 render('formula',['Model / customer','A','B','C','D','E','MR balance','Final %'],[...tot,...customers,['Overall',grand]].map(([name,[a,b,k,ok]])=>{
   const actual=!ok ? null : a===0 ? 0 : a>=k ? a-k : null;
   return [name,ok?a:null,b,k,actual,b-k,actual!==null && actual>=b-k?actual-(b-k):null,
     actual>0?percentage(b-k,actual)+'%':null];
 }));
}
$('shiftView').onchange=calc;calc();
// Practice clock in IST. Keep the production date and overnight shift together.
function practiceInstant(day,shift,minute=45){
 return new Date(day+(shift==='S2'?'T20:':'T08:')+minute+':00+05:30').toISOString();
}
const issues=[];
window.fetch=async (url,o={})=>{
 const u=new URL(url,'http://localhost'),p=u.pathname;
 const ok=(data,status=200)=>new Response(JSON.stringify(data),{status,headers:{'Content-Type':'application/json'}});
 if(p.endsWith('/issues') && o.method!=='POST'){
   // Practice dates are fixed. Compare confirmation to the selected demo shift,
   // never to the calendar date of the computer opening the kit.
   const selected=c.openShift;
   return ok(issues.map(r=>({...r,holdCheckedAtUtc:r.issue===8?(selected?practiceInstant(selected.productionDate,selected.shiftCode):r.resolved||r.created):null,practiceEarlier:!!(r.resolved&&!r.finishedAt&&selected&&
     r.resolved<practiceInstant(selected.productionDate,selected.shiftCode))})));
 }
 if(o.method==='POST'){
 const b=JSON.parse(o.body||'{}');
 if(p.endsWith('/issues')) {
   if (b.issue===8 && issues.some(i=>i.issue===8 && !i.finishedAt && i.shop===b.shop && i.ref.toLowerCase()===b.ref.toLowerCase())) return ok({},409);
   const r={...b,created:b.issue===8?practiceInstant(b.date,b.shift,30):new Date().toISOString()};
   if(b.issue===8)r.holdReviewAtUtc=new Date(Date.parse(r.created)+86400000).toISOString();
   issues.unshift(r);return ok(r);
 }
 if(p.endsWith('/confirmation')){
   const h=issues.find(i=>i.issue===8&&!i.finishedAt&&i.station===b.station&&i.ref.toUpperCase()===b.tag);
   return h?.resolved ? ok({resolved:h.resolved}) : ok({},404);
 }
 if(p.endsWith('/resolve')){
   const r=issues.find(i=>i.id===p.split('/').at(-2));
   if(!r || r.resolved || (r.issue===8&&!b.cavity))return ok({},409);
   if (r.issue===8 && !find(data.models,b.modelId)?.dies.some(d=>d.isActive&&d.cavityNo===b.cavity))return ok({},400);
   r.modelId=b.modelId;
   const now=c.openShift;
   const stamp=now?practiceInstant(now.productionDate,now.shiftCode):practiceInstant(r.date,r.shift);
   if(r.issue===8 && stamp<r.created)return ok({code:'hold_mismatch'},409);
   r.resolved=stamp;r.cavity=b.cavity;return ok(r);
 }
 if(p.endsWith('/finish'))return ok({code:'hold_mismatch',args:[]},409);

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
       (prev.modelId===value.modelId && (prev.dieId??null)===(value.dieId??null) && prev.castingCell===value.castingCell));
   });
 }
 function holdOk(s,value,old){
   const tag=v=>v?.holdTag?.trim().toUpperCase()||'';
   const t=tag(value);
   if(old && tag(old)!==t)return false;
   if(!t)return true;
   const st=data.stations.find(x=>x.code===s.stationCode);
   const h=issues.find(i=>i.issue===8&&!i.finishedAt&&i.ref.toUpperCase()===t&&i.station===s.stationCode);
   return !!h?.resolved && value.detectionSource==='hold' && h.resolved===value.deviceCapturedAt &&
     h.modelId===value.modelId && value.quantity===1 &&
     (!h.machine||h.machine===find(st.machines,value.machineId)?.code) &&
     find(data.models,value.modelId)?.dies.some(d=>d.id===value.dieId&&d.cavityNo===h.cavity) &&
     !list.some(({submission:r})=>r.submissionId!==s.submissionId && r.shopId===h.shop && r.productionDate>=h.date &&
       tag(r.versions.at(-1).payload)===t);
 }
 const conflict=()=>ok({code:'production_already_recorded',title:msg('Count already recorded. Correct the existing count.','गिनती दर्ज है। मौजूदा गिनती सुधारें।')},409);
 function valid(s,v){
   const st=data.stations.find(x=>x.code===s.stationCode);
   if(!st?.kinds.includes(s.kind) || !v)return false;
   // Validate corrections before replacing the stored version or redrawing the ledger.
   if(['Production','Rejection'].includes(s.kind) && !find(st.machines,v.machineId))return false;
   const model=find(data.models,v.modelId);
   if(v.modelId!=null && !model?.isActive)return false;
   if(v.dieId!=null && !model?.dies.some(d=>d.id===v.dieId && d.isActive))return false;
   if(s.kind==='Production' && (!Number.isSafeInteger(v.produced) || v.produced<0 ||
     (v.produced>0 && (!model || (st.stage==='GDC' && !v.dieId)))))return false;
   if(data.reviewCells && st.stage==='GDC' && ['Production','Rework','Rejection'].includes(s.kind) &&
      !st.machines.some(m=>m.id===v.machineId && m.reviewCell===v.castingCell))return false;
   if(s.kind==='Production')return st.stage==='MC'?v.grossMachining===true:st.stage==='GDC'&&c.castingCells.includes(v.castingCell);
   if(c.makerWorkflow && ['Rework','Rejection'].includes(s.kind) && st.stage==='GDC' && !c.castingCells.includes(v.castingCell))return false;
   if(s.kind==='Rework'){
     if(!c.makerWorkflow)return v.operations===1;
     const age=(Date.parse(s.productionDate)-Date.parse(v.castingDate))/86400000;
     const bp=c.layout.bookingPoints.find(b=>b.code===v.bookingPoint && b.stage===st.stage && b.reworkGroup===v.reworkStage);
     return v.operations===1 && !!bp && age>=0 && age<=366 && ['S1','S2'].includes(v.castingShift) &&
       !(age===0 && s.shiftCode==='S1' && v.castingShift==='S2') &&
       (['GDC','MC'].includes(st.stage)?!!find(st.machines,v.machineId):!v.machineId) &&
       data.catalogue[st.code].some(o=>o.category==='ReworkCause' && o.operation===v.reworkOperation && o.name===v.defect) &&
       find(data.models,v.modelId)?.dies.some(d=>d.id===v.dieId&&d.isActive);
   }
   if(s.kind!=='Rejection')return true;
   const age=(Date.parse(s.productionDate)-Date.parse(v.castingDate))/86400000;
   return !(age===0 && s.shiftCode==='S1' && v.castingShift==='S2') &&
     v.quantity===1&&v.machineId&&v.modelId&&v.dieId&&age>=0&&age<=366&&
     ['S1','S2'].includes(v.castingShift)&&v.detectedLocal&&v.deviceCapturedAt&&v.detectionShift===s.shiftCode;
 }
 if(p.endsWith('/versions')){
 const r=list.find(x=>x.submission.submissionId===p.split('/').at(-2));
 if(!r||r.submission.currentVersion!==b.expectedVersion)return ok({title:'Practice entry changed.'},409);
 const s=r.submission;
 if(!valid(s,b.payload))return ok({code:"validation"},400);
 if(s.kind==='Rejection' && ['detectedLocal','deviceCapturedAt','detectionShift','detectionSource']
     .some(k=>(b.payload[k]??null)!==(s.versions.at(-1).payload[k]??null)))return ok({code:'validation'},400);
 if(!holdOk(s,b.payload,s.versions.at(-1).payload))return ok({code:'hold_mismatch',args:[]},409);
 if(duplicate(s,b.payload))return conflict();
 s.currentVersion++;
 s.versions.push({versionNo:s.currentVersion,payload:b.payload,submittedBy:7,submittedAt:new Date().toISOString(),note:b.note});
 calc();$('activity').textContent=msg('Practice correction saved · No data sent','अभ्यास में सुधार सेव हुआ · डेटा नहीं भेजा गया');return ok(r);
 }
 if(p.endsWith('/submissions')){
 const old=list.find(x=>x.submission.submissionId===b.submissionId);if(old)return ok(old);
 if(!valid(b,b.payload))return ok({code:'validation'},400);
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
