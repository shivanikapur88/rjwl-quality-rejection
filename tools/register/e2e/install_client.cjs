// R128 (W12). The client of install_rehearsal.sh: synthetic entries that must be the same before and after every step. Loopback only.
//   node install_client.cjs BASE STATE.json seed | save | check | send ID.json | again ID.json | token | publish 200|409
'use strict';
const assert = require('node:assert/strict'), fs = require('node:fs'), { randomUUID } = require('node:crypto');
const [,, base, file, what, arg] = process.argv; assert.match(base, /^http:\/\/127\.0\.0\.1:\d+$/);
const { seed, call, login, ok } = require('./seed.js');
const read = () => JSON.parse(fs.readFileSync(file)), write = s => fs.writeFileSync(file, JSON.stringify(s, null, 1));
const url = '/api/register/submissions', before = day => new Date(Date.parse(day) - 86400000).toISOString().slice(0, 10);
const entry = s => ({ submissionId: randomUUID(), kind: 'Rejection', stationCode: 'MC-LINE', productionDate: s.day, shiftCode: s.shift, app: 14, queued: true,
  payload: { ...s.found, machineId: s.machine, category: 'MR', detectionStage: 'MC', sourceStage: 'MC', quantity: 1, defect: 'CHATTERING', modelId: s.model, dieId: s.die, castingDate: before(s.day), bookingPoint: '3A' } });
// found on the tablet while the fixture's shift runs; the entries are sent later, as from a tablet that was offline
const found = shift => { const at = new Date(Math.floor(Date.now() / 60000) * 60000); return { detectedLocal: new Date(at.getTime() + 330 * 60000).toISOString().slice(0, 16), detectionShift: shift, detectionSource: 'tablet', deviceCapturedAt: at.toISOString() }; };
// what is stored, without what a later release may add beside it
const stored = async (who, id) => { const b = ok(await call(who, 'GET', `${url}/${id}`), 'read ' + id), v = b.submission, last = v.versions.at(-1), p = last.payload; const x = { id: v.submissionId, status: v.status, version: last.versionNo, by: last.submittedBy, at: last.submittedAt, day: v.productionDate, shift: v.shiftCode, machine: p.machineId, defect: p.defect, quantity: p.quantity, model: p.modelId, die: p.dieId, casting: p.castingDate, found: p.detectedLocal };
  assert(x.id === id && x.defect === 'CHATTERING' && x.quantity === 1 && x.status, 'the entry reads ' + JSON.stringify(x)); return x; };
const rows = (s, one) => [['SYN-1', 'SYN-G1', s.model, s.die], ['SYN-1', 'SYN-G1', s.model, s.die2], ['SYN-2', 'SYN-G2', s.model, s.die2]].filter((_, i) => !(one && i === 1)).map(([cell, m, modelId, dieId]) => ({ day: s.day, cell, machineId: s.machines[m], modelId, dieId }));
const change = (s, more) => ({ day: s.day, version: 0, reason: 'SYN rehearsal', rows: rows(s, true), ...more });
(async () => {
  if (what === 'seed') {
    const x = await seed(), mk = await login('op.mc'), day = x.cal.productionDate, shift = x.cal.currentShift;
    ok(await call(mk, 'POST', '/api/register/shift/start', { stationCode: 'MC-LINE', productionDate: day, shiftCode: shift, machineIds: [x.machineIds['SYN-M1']], app: 14 }), 'shift start');
    const m = ok(await call(mk, 'GET', '/api/register/models'), 'models').find(m => m.modelName === 'SYN-MODEL-A'), die = n => m.dies.find(d => d.cavityNo === n).id;
    const s = { day, shift, machines: x.machineIds, machine: x.machineIds['SYN-M1'], model: m.id, die: die('S1'), die2: die('S2'), entries: [], found: found(shift) }; write(s);
    const operations = ['1', '2', '3A', '4', '5'].map(point => ({ point, name: 'SYN-Op', causes: ['SYN-A'] })); fs.writeFileSync(file.replace('.json', '-flow.json'), JSON.stringify({ operations, assignments: rows(s) }));
    return 'accounts, machines and a shift';
  }
  const s = read();
  if (what === 'token' || what === 'publish') {
    const qm = await login('qm.a');
    if (what === 'token') { const p = ok(await call(qm, 'POST', '/api/register/allocations', change(s, { publish: false })), 'preview'); assert(p.preview, 'no preview value'); s.token = p.preview; write(s); return 'a value protected by the stored key'; }
    const r = await call(qm, 'POST', '/api/register/allocations', change(s, { publish: true, preview: s.token })); assert.equal(r.status, Number(arg), JSON.stringify(r.body).slice(0, 300));
    if (arg === '409') assert.equal(r.body.code, 'allocation_preview'); return `the protected value: ${r.status}`;
  }
  const mk = await login('op.mc');
  if (what === 'save') { const e = entry(s), r = await call(mk, 'POST', url, e); assert.equal(r.status, 201, JSON.stringify(r.body).slice(0, 300)); s.entries.push({ sent: e, stored: await stored(mk, e.submissionId) }); write(s); return `entry ${s.entries.length} stored`; }
  if (what === 'check') { assert(s.entries.length > 0); for (const e of s.entries) { assert.deepEqual(await stored(mk, e.sent.submissionId), e.stored); const r = await call(mk, 'POST', url, e.sent); assert.equal(r.status, 200, 'sent again: ' + r.status); } return `${s.entries.length} entries unchanged, and none is stored twice when it is sent again`; }
  if (what === 'send') { const e = entry(s); fs.writeFileSync(arg, JSON.stringify(e)); const r = await call(mk, 'POST', url, e).catch(x => ({ status: 'no answer' })); assert.equal(r.status, 'no answer', 'the save was answered: ' + r.status); return 'the save got no answer'; }
  if (what === 'again') { const e = JSON.parse(fs.readFileSync(arg)), first = await call(mk, 'POST', url, e); assert.equal(first.status, 201, `${first.status} ${JSON.stringify(first.body).slice(0, 200)}`); assert.equal((await call(mk, 'POST', url, e)).status, 200); s.entries.push({ sent: e, stored: await stored(mk, e.submissionId) }); write(s); return 'sent again under its own number: stored once'; }
  throw new Error('unknown: ' + what);
})().then(t => console.log(t)).catch(e => { console.error(String(e.message || e).slice(0, 400)); process.exit(1); });
