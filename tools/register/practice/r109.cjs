// Exercise historical rows that cannot be created by the normal practice form.
'use strict';
const fs=require('node:fs'), vm=require('node:vm'), assert=require('node:assert/strict');
const source=fs.readFileSync(__dirname+'/adapter.js','utf8');
function block(a,b){
 const start=source.indexOf(a), end=source.indexOf(b,start);
 assert(start>=0 && end>start);
 return source.slice(start,end);
}
const script=new vm.Script(block('function percentage','// Compare both')+
 block('const idleKey=','function calc()')+'stageRates(idleCounts())');
for(const stage of ['MC','GDC'])for(const hi of [false,true]){
 const data={stations:[{code:'SYN',stage,machines:[{id:1,code:'SYN-1'}]}],
  models:[1,2].map(id=>({id,modelName:'SYN-'+id,dies:[{id:1,cavityNo:'01'}],customer:'SYN'}))};
 function count(n,modelId,shiftCode='S1'){
   return {submission:{stationCode:'SYN',shiftCode,productionDate:'2035-01-02',kind:'Production',
    versions:[{payload:{machineId:1,modelId,dieId:stage==='GDC'&&modelId?1:null,produced:n}}]}};
 }
 for(const reverse of [false,true]){
  const reject=()=>{
   const row=count(1,1),s=row.submission;
   s.kind='Rejection';
   s.versions[0].payload={...s.versions[0].payload,category:stage==='MC'?'MR':'Casting',quantity:1,produced:null};
   return row;
  };
  const list=[count(2,1),count(0,null),reject(),reject(),reject()];
  if(reverse)list.reverse();
  let rows;
  script.runInNewContext({list,data,msg:(en,h)=>hi?h:en,$:()=>({value:'S1+S2'}),
   find:(a,id)=>a.find(m=>m.id===id),render:(_,h,r)=>{rows=r;}});
  assert(rows.length>=3);
  for(const r of rows)assert.equal(r.at(-1),hi?'गिनती में अंतर है · कटौती जाँचें':'Conflicting counts · Check deductions');
 }
 for(const zero of [count(0,null),count(0,2),count(0,2,'S2')])for(const reverse of [false,true]){
  const list=[count(200,1),zero];
  if(reverse)list.reverse();
  let rows;
  script.runInNewContext({list,data,msg:(en,h)=>hi?h:en,$:()=>({value:'S1+S2'}),
   find:(a,id)=>a.find(m=>m.id===id),render:(_,h,r)=>{rows=r;}});
  assert(rows.length>=3);
  for(const r of rows)assert.equal(r.at(-1).includes(hi?'गिनती में अंतर':'Conflicting counts'),zero.submission.shiftCode==='S1');
 }
}
console.log('PASS both stages, languages, row orders, zero types and separate shifts');
