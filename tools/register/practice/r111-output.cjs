// Exercise the offline review calculations independently of connected bookings.
'use strict';
const assert=require('node:assert/strict'),vm=require('node:vm'),fs=require('node:fs');
const src=fs.readFileSync(__dirname+'/adapter.js','utf8');
const run=new vm.Script(src.slice(src.indexOf('function percentage'),src.indexOf('// Compare both'))+src.slice(src.indexOf('const idleKey='),src.indexOf('function calc()'))+
 'outputExceptions(idleCounts());stageRates(idleCounts())');
for(const hi of [false,true]) for(const stage of ['MC','GDC']){
 const data={stations:['MC','GDC','PT'].map(code=>({stage:code,code,machines:[{id:1,code:'SYN-M'}]})),
   models:[{id:1,modelName:'SYN-A',dies:[{id:2,cavityNo:'X'}],customer:'SYN'}]};
 function fact(n,code=stage,shift='S1',date='2036-09-01',category=stage==='MC'?'MR':'Casting'){
   return {submission:{submissionId:'SYN-'+category,stationCode:code,shiftCode:shift,productionDate:date,
     kind:n===null?'Rejection':'Production',versions:[{payload:{modelId:1,machineId:1,
       castingCell:code==='GDC'?'A':null,dieId:code==='GDC'||n===null?2:null,quantity:1,produced:n,category}}]}};
 }
 function check(rows,expected,n=1,first=fact(null)){
   const controls={shiftView:{value:'S1+S2'},exceptionTitle:{},exceptionNote:{},outputExceptions:{}};
   const result={};
   run.runInNewContext({data,list:[first,...rows],msg:(e,h)=>hi?h:e,$:k=>controls[k],
     find:(a,id)=>a.find(m=>m.id===id),render:(id,h,r)=>{result[id]=r;}});
   assert.equal(result.outputRows.length,expected?n:0);
   assert.equal(controls.outputExceptions.hidden,!expected);
   if(expected){
     assert.equal(result.outputRows[0][3],stage==='GDC'?'A':null);
     assert.equal(result.outputRows[0][9],expected);
     assert.equal(result.outputRows[0][0],'2036-09-01');
   }
   if(n>1)for(const row of result.outputRows){
     assert.equal(row[9],expected); assert.equal(row[12],stage==='MC'?1:null);assert.equal(row[13],stage==='MC'?rows.filter(x=>x.submission.versions[0].payload.category==='Setting').length:null);
   }
   return result.rates;
 }
 const missing=hi?'उत्पादन दर्ज नहीं है':'Missing production';
 const zero=hi?'शून्य उत्पादन पर रिजेक्ट':'Rejects at zero';
 check([],missing);
 check([fact(0)],zero);
 check([fact(100)],null);
 check([fact(1),fact(null)],hi?"कटौती जाँचें":"Check deductions",2);
 check([fact(100,stage,'S2')],missing);
 check([fact(100,stage,'S1','2036-09-02')],missing);
 const other=stage==='MC'?'GDC':'MC';
 const separate=check([fact(100),fact(0,other)],null);
 assert(!separate.some(row=>row.at(-1)?.includes(hi?'गिनती में अंतर':'Conflicting counts')));
 if(stage==='MC'){
   const setup=()=>fact(null,'MC','S1','2036-09-01','Setting');
   const cram=fact(null,'MC','S1','2036-09-01','CRAM');
   const exhausted=check([fact(1),setup()],hi?'कटौती जाँचें':'Check deductions',2,cram);
   assert.equal(exhausted.find(row=>row[0]==='MC' && row[1]==='Model').at(-1),hi?'कटौती जाँचें':'Check deductions');
   check([fact(1),cram],null,1,cram);
   check([fact(1),setup(),setup()],hi?'कटौती जाँचें':'Check deductions',3);
   const pt=check([fact(100),fact(0),fact(null,'PT','S1','2036-09-01','CRAM')],null);
   const status=pt.find(row=>row[0]==='PT' && row[1]==='Model').at(-1);
   assert.equal(status,hi?'गिनती में अंतर है':'Conflicting counts');
   // R112 (plant reply C6): PT uses MC actual production excluding setting.
   const rate=check([fact(100),fact(null,'MC','S1','2036-09-01','Setting'),fact(null,'PT','S1','2036-09-02','CRAM')],null)
     .find(row=>row[0]==='PT' && row[1]==='Model');
   assert.equal(JSON.stringify(rate.slice(3)),JSON.stringify([1,99,'1.01%',hi?'अवधि की तुलना':'Period comparison']));
 }
 if(stage==='MC'){
   const setup=fact(null,'MC','S1','2036-09-01','Setting');
   check([fact(1),setup],hi?'कटौती जाँचें':'Check deductions',2);
   check([fact(1),setup,fact(null)],hi?'कटौती जाँचें':'Check deductions',3);
 }
}
console.log('PASS exception list and totals by shift, stage and date in both languages');
