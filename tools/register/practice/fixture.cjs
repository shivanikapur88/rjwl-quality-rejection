// Run only after r83_plant.js on the disposable synthetic profile. Never save login responses.
const fs = require('node:fs'), path = require('node:path');
if (!/^http:\/\/127\.0\.0\.1:\d+$/.test(process.argv[2])) throw Error('Local test API required');
const {login,call,ok} = require('../e2e/seed');
async function fixture(){
  const result = {catalogue:{},stations:[]};
  const get = async (token,what) => ok(await call(token,'GET','/api/register/'+what),what);
  for(const user of ['op83.mc','op.gdc','op83.pt']){
    const token = await login(user);
    const {calendar,context} = await get(token,'context');
    if(!context.synthetic || context.approvalLevels!==2 || context.machinesAtStart) throw Error('Expected S1/S2 synthetic profile');
    const {registerRole,synthetic,oneWheelPerPunch,cavityRequired,unreadableCavityAllowed,oneWeldPerBooking,
      approvalLevels,layout,machinesAtStart,castingDateAtMachining,weldingOperations,castingShifts} = context;
    result.context ||= {registerRole,synthetic,oneWheelPerPunch,cavityRequired,unreadableCavityAllowed,oneWeldPerBooking,
      approvalLevels,layout,machinesAtStart,castingDateAtMachining,weldingOperations,castingShifts,openShift:null,date:'2026-12-14'};
    result.calendar = {...calendar,productionDate:'2026-12-14'};
    const cat = await get(token,'catalogue');
    for(const station of context.stations.filter(s=>['GDC-CAST','MC-LINE','PT-INSP'].includes(s.code))){
      result.stations.push(station);
      result.catalogue[station.code] = cat[station.code];
    }
    result.models = await get(token,'models');
  }
  if(result.stations.length!==3 || result.stations.some(s=>s.machines.some(m=>!m.code.startsWith('SYN-'))) ||
     result.models.some(m=>!m.modelName.startsWith('SYN-'))) throw Error('Wrong fixture');
  fs.writeFileSync(path.join(process.argv[3],'demo.json'),JSON.stringify(result));
}
fixture().catch(e=>{console.error(e.message);process.exitCode=1;});
