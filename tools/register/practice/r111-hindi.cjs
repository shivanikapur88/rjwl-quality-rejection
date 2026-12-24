// Check the server-generated management fixture including nested tables.
const vm=require('node:vm'), fs=require('node:fs'), assert=require('node:assert/strict');
const i18n=vm.runInNewContext(fs.readFileSync(__dirname+'/../../../src/Quality.Api/wwwroot/register/b14/i18n.js','utf8')+';I18N',{localStorage:{getItem:()=> 'hi'},document:{documentElement:{}}});
const report=JSON.parse(fs.readFileSync(process.argv[2],'utf8'));
assert(report.synthetic && report.confirmedRules);
const labels=new Set();
function check(t){
 labels.add(t.name);
 t.columns.forEach((c,i)=>{
  if(i && ['MR by defect and model','MR wheels by machine'].includes(t.name))return;
  labels.add(c);
  if(['Check','State','Group','Basis','Kind','Measure','Coverage','Period','Through 80%','Link','Action','Numerator','Denominator','Scope','Source','Status','Comparison'].includes(c))
   for(const row of t.rows)if(typeof row[i]==='string')labels.add(row[i]);
 });
 for(const sub of t.breakdown||[])check(sub);
}
report.tables.forEach(check);
const missing=[...labels].filter(s=>s && !/[\u0900-\u097F]/.test(i18n.tr(s)));
assert(labels.has('Machining balance') && labels.has('Source'));
assert.deepEqual(missing.filter(s=>!['MR','MR %','MC MR','CRAM','CR %','PO','PT','FI'].includes(s) && !/^\d{4}-\d{2}( \/ S(1|2|1\+S2))?$/.test(s)),[]);
console.log('PASS',labels.size,'labels including unchanged codes and period keys');
