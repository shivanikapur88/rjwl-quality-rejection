// R128 (W11). The operations matrix and the daily allocation for the confirmed profile, from a freshly seeded synthetic register.
// Two casting cells with different machines, models and cavities, so a screen that offers one machine too many is found.
//   node confirmed_fixture.cjs BASE SEED.json EMPTY.json DAILY.json
const assert=require('node:assert/strict'), fs=require('node:fs');
const {call,login,ok}=require('../e2e/seed.js');
const [,,base,seedFile,emptyFile,dailyFile]=process.argv;
assert.match(base,/^http:\/\/127\.0\.0\.1:\d+$/); assert.equal(process.argv.length,6);
(async()=>{
 const maker=await login('op.gdc'), c=ok(await call(maker,'GET','/api/register/context'),'context');
 assert.equal(c.context.synthetic,true);
 const models=ok(await call(maker,'GET','/api/register/models'),'models'), machines=JSON.parse(fs.readFileSync(seedFile)).machines;
 const row=(cell,machine,model,cavity)=>{
  const m=models.find(x=>x.modelName===model), d=m?.dies.find(x=>x.cavityNo===cavity);
  assert(machines[machine]&&m&&d,`${machine} ${model} ${cavity} is not seeded`);
  return {day:c.calendar.productionDate,cell,machineId:machines[machine],modelId:m.id,dieId:d.id};
 };
 const operations=['1','2','3A','4','5'].map(point=>({point,name:'SYN-Op',causes:['SYN-A','SYN-B']}));
 const assignments=[row('SYN-1','SYN-G1','SYN-MODEL-A','S1'),row('SYN-1','SYN-G1','SYN-MODEL-A','S2'),
  row('SYN-2','SYN-G2','SYN-MODEL-A','S2'),row('SYN-2','SYN-G2','SYN-MODEL-B','S1')];
 fs.writeFileSync(emptyFile,JSON.stringify({operations,assignments:[]}));
 fs.writeFileSync(dailyFile,JSON.stringify({operations,assignments}));
 console.log(`PASS: ${assignments.length} synthetic allocations written`);
})().catch(e=>{console.error(e);process.exitCode=1});
