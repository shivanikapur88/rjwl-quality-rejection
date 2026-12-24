// Run only against a seeded local synthetic instance.
const assert = require('node:assert/strict');
const { BASE, call, login, ok } = require('../e2e/seed.js');
assert.match(BASE, /^http:\/\/127\.0\.0\.1:\d+$/);
(async () => {
  const operator = await login('op.gdc'), reader = await login('mgmt');
  const context = ok(await call(operator,'GET','/api/register/context'),'context');
  assert.equal(context.context.synthetic,true);
  const month = context.calendar.productionDate.slice(0,7);
  const path = '/api/register/reports/management?month='+month+'&shift=';
  for (const suffix of ['S1','S1&excel=true']) assert.equal((await call(operator,'GET',path+suffix)).status,403);
  assert.equal((await call(reader,'GET',path+'A')).status,400);
  for (const shift of ['S1','S2','S1+S2']) {
    const data = ok(await call(reader,'GET',path+encodeURIComponent(shift)),shift);
    const excel = await fetch(BASE+path+encodeURIComponent(shift)+'&excel=true',{headers:{Authorization:'Bearer '+reader}});
    assert.equal(excel.status,200);
    assert.equal(Buffer.from(await excel.arrayBuffer()).subarray(0,2).toString(),'PK');
    assert.equal(data.synthetic,true);
    assert.equal(data.month,month);
    assert.equal(data.shift,shift);
    assert.equal(data.tables.length,20);
    for (const table of data.tables) for (const row of table.rows) assert.equal(row.length,table.columns.length);
  }
  console.log('PASS management scope, JSON, shift selection and operator exclusion');
})().catch(e=>{ console.error(e); process.exitCode=1; });
