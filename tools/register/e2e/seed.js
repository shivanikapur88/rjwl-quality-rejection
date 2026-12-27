// Seeds a FRESH test database through the API with SYNTHETIC data only (never a plant server) for the register walkthrough:
//   accounts: two operators (GDC; machining, leak test and rework), two Quality Managers, the plant QM and management;
//   machines: two GDC casting machines, two machining machines and two leak-testing machines, each mapped to its station;
//   a synthetic model and die master (SYN-MODEL-A with dies S1, S2; SYN-MODEL-B with S1).
// Usage: node seed.js <baseUrl>
'use strict';
const BASE = process.argv[2] || 'http://127.0.0.1:5091';
const ADMIN = { username: 'admin', password: 'Synthetic-Admin-2026!' };
const PW = 'Synthetic-User-2026!';
async function call(token, method, path, body) {
  const r = await fetch(BASE + path, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: 'Bearer ' + token } : {}) }, body: body ? JSON.stringify(body) : undefined });
  const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch { j = t; }
  return { status: r.status, body: j };
}
const ok = (r, what) => { if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 300)}`); return r.body; };
async function login(u, p = PW) { return ok(await call(null, 'POST', '/api/auth/login', { username: u, password: p }), 'login ' + u).token; }

const USERS = [
  { employeeCode: 'SYNOP1', username: 'op.gdc', displayName: 'Synthetic Operator GDC', role: 'QualityInspector', shops: ['GDC'], stations: ['GDC-CAST', 'GDC-HT'] },
  { employeeCode: 'SYNOP2', username: 'op.mc', displayName: 'Synthetic Operator Machining', role: 'QualityInspector', shops: ['CNC'], stations: ['MC-LINE', 'MC-WIP', 'LEAK', 'REWORK'] },
  { employeeCode: 'SYNQM1', username: 'qm.a', displayName: 'Synthetic QM A', role: 'Supervisor', shops: ['GDC', 'CNC'] },
  { employeeCode: 'SYNQM2', username: 'qm.b', displayName: 'Synthetic QM B', role: 'Supervisor', shops: ['GDC', 'CNC'] },
  { employeeCode: 'SYNPQM', username: 'pqm', displayName: 'Synthetic Plant QM', role: 'PlantQualityManager', shops: ['GDC', 'CNC', 'PRE', 'FINAL'] },
  { employeeCode: 'SYNMGT', username: 'mgmt', displayName: 'Synthetic Management', role: 'Management', shops: ['GDC', 'CNC', 'PRE', 'FINAL'] },
];
const MACHINES = [['GDC', 'SYN-G1', 'GDC-CAST'], ['GDC', 'SYN-G2', 'GDC-CAST'], ['CNC', 'SYN-M1', 'MC-LINE'], ['CNC', 'SYN-M2', 'MC-LINE'], ['CNC', 'SYN-L1', 'LEAK'], ['CNC', 'SYN-L2', 'LEAK']];

async function seed() {
  const admin = await login(ADMIN.username, ADMIN.password);
  const shops = Object.fromEntries(ok(await call(admin, 'GET', '/api/shops'), 'shops').map(s => [s.shopCode, s]));
  const ids = {};
  for (const u of USERS) {
    const r = await call(admin, 'POST', '/api/admin/users', { employeeCode: u.employeeCode, username: u.username, displayName: u.displayName, role: u.role, password: PW, shopIds: u.shops.map(c => shops[c].id) });
    if (r.status >= 300 && r.status !== 409) ok(r, 'user ' + u.username);
  }
  for (const u of ok(await call(admin, 'GET', '/api/admin/users'), 'users')) ids[u.username] = u.id;
  for (const u of USERS.filter(x => x.stations)) {
    const r = await call(admin, 'PUT', `/api/register/admin/users/${ids[u.username]}/stations`, u.stations); if (r.status !== 204) ok(r, 'stations ' + u.username);
  }
  const existing = ok(await call(admin, 'GET', '/api/admin/machines'), 'machines');
  const machineIds = {};
  for (const [shop, code] of MACHINES) {
    let m = existing.find(x => x.machineCode === code);
    if (!m) m = ok(await call(admin, 'POST', '/api/admin/machines', { shopId: shops[shop].id, machineCode: code, machineName: 'Synthetic ' + code, isActive: true }), 'machine ' + code);
    machineIds[code] = m.id;
  }
  for (const station of [...new Set(MACHINES.map(m => m[2]))]) {
    const r = await call(admin, 'PUT', `/api/register/admin/stations/${station}/machines`, MACHINES.filter(m => m[2] === station).map(m => machineIds[m[1]]));
    if (r.status !== 204) ok(r, 'station machines ' + station);
  }
  ok(await call(admin, 'POST', '/api/register/admin/dies', [{ model: 'SYN-MODEL-A', cavity: 'S1' }, { model: 'SYN-MODEL-A', cavity: 'S2' }, { model: 'SYN-MODEL-B', cavity: 'S1' }]), 'dies');
  const cal = ok(await call(admin, 'GET', '/api/reports/calendar'), 'calendar');
  return { shops, ids, machineIds, cal, admin };
}
module.exports = { ADMIN, seed, call, login, ok, PW, BASE, USERS };
if (require.main === module) seed().then(r => console.log(JSON.stringify({ day: r.cal.productionDate, shift: r.cal.currentShift, machines: r.machineIds }))).catch(e => { console.error(e); process.exit(1); });
