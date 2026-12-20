// Run against the synthetic loopback seed only.
const assert = require('node:assert/strict');
const { randomUUID } = require('node:crypto');
const { BASE, call, login, ok } = require('../e2e/seed.js');
assert.match(BASE, /^http:\/\/127\.0\.0\.1:\d+$/);
(async () => {
  const operator = await login('op.gdc'), qm = await login('qm.a');
  const context = ok(await call(operator,'GET','/api/register/context'),'context');
  assert.equal(context.context.synthetic,true);
  const path = '/api/register/issues', id = randomUUID();
  const record = { id, date:context.calendar.productionDate, station:'GDC-CAST',
    shift:context.calendar.currentShift, issue:8, ref:'SYN-HOLD-'+id.slice(0,8) };
  const send = data => call(operator,'POST',path,data);
  assert.equal((await send({...record,ref:' '})).status,400);
  for (const change of [{machine:'SYN-NOT-IN-ROSTER'}, {shift:'invalid'}, {issue:9},
    {ref:'SYN-\nTAG'}, {date:'1899-01-01'}, {ref:'X'.repeat(81)}])
    assert.equal((await send({...record,...change})).status,400);
  assert.equal((await send(record)).body.id,id);
  assert.equal((await send(record)).body.id,id);
  assert.equal((await send({...record,ref:'different'})).status,409);
  const rows = ok(await call(qm,'GET',path),'QM issues');
  assert.equal(rows.filter(r=>r.id===id).length,1);
  const resolve = (who,cavity)=>call(who,'POST',path+'/'+id+'/resolve',{cavity});
  assert.equal((await resolve(operator,'1')).status,403);
  assert.equal((await resolve(qm,'')).status,409);
  assert.equal((await resolve(qm,'S2')).status,200);
  assert.equal((await resolve(qm,'S2')).status,200);
  assert.equal((await resolve(qm,'S1')).status,409);
  const held = ok(await call(operator,'GET',path),'issues').find(r=>r.id===id);
  assert.ok(held.resolved && held.cavity==='S2');
  console.log('PASS shared HOLD, retries, conflicts, cavity confirmation and resolution');
})().catch(e=>{console.error(e);process.exitCode=1;});
