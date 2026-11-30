// Seeds a fresh test database through the API with SYNTHETIC data only (never a plant server):
//   users (supervisor for all shops, supervisor for GDC only, inspector), one GDC and one CNC machine,
//   production counts for the current production day and shift (GDC 100, CNC 200), and rejections
//   (GDC: 5 ordinary; CNC: 3 machine setting + 2 ordinary), then publishes the synthetic analysis dataset.
// Usage: node seed.js <baseUrl> <bundle.json>
'use strict';
const fs = require('fs');
const BASE = process.argv[2] || 'http://127.0.0.1:5090';
const ADMIN = { username: 'admin', password: 'Synthetic-Admin-2026!' };
const PW = 'Synthetic-User-2026!';
async function call(token, method, path, body) {
  const r = await fetch(BASE + path, { method, headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: 'Bearer ' + token } : {}) }, body: body ? JSON.stringify(body) : undefined });
  const t = await r.text(); let j = null; try { j = JSON.parse(t); } catch { j = t; }
  return { status: r.status, body: j };
}
const ok = (r, what) => { if (r.status >= 300) throw new Error(`${what}: ${r.status} ${JSON.stringify(r.body).slice(0, 300)}`); return r.body; };
async function login(u, p) { return ok(await call(null, 'POST', '/api/auth/login', { username: u, password: p }), 'login ' + u).token; }

async function seed(bundlePath) {
  const admin = await login(ADMIN.username, ADMIN.password);
  const shops = ok(await call(admin, 'GET', '/api/shops'), 'shops');
  const byCode = Object.fromEntries(shops.map(s => [s.shopCode, s]));
  const stages = {};
  for (const c of ['GDC', 'CNC']) stages[c] = ok(await call(admin, 'GET', `/api/shops/${byCode[c].id}/stages`), 'stages')[0];
  for (const [c, code] of [['GDC', 'GDC-E1'], ['CNC', 'CNC-E1']]) {
    const r = await call(admin, 'POST', '/api/admin/machines', { shopId: byCode[c].id, machineCode: code, machineName: 'Synthetic ' + code, isActive: true });
    if (r.status >= 300 && r.status !== 409) ok(r, 'machine ' + code);
  }
  const users = [
    { employeeCode: 'SUP001', username: 'sup1', displayName: 'Synthetic Supervisor', role: 'Supervisor', password: PW, shopIds: shops.map(s => s.id) },
    { employeeCode: 'SUP002', username: 'supgdc', displayName: 'Synthetic GDC Supervisor', role: 'Supervisor', password: PW, shopIds: [byCode.GDC.id] },
    { employeeCode: 'INS001', username: 'insp1', displayName: 'Synthetic Inspector', role: 'QualityInspector', password: PW, shopIds: [byCode.GDC.id, byCode.CNC.id] },
  ];
  for (const u of users) { const r = await call(admin, 'POST', '/api/admin/users', u); if (r.status >= 300 && r.status !== 409) ok(r, 'user ' + u.username); }
  const cal = ok(await call(admin, 'GET', '/api/reports/calendar'), 'calendar');
  ok(await call(admin, 'POST', '/api/admin/production-counts', { dryRun: false, source: 'synthetic-e2e', rows: [
    { shopCode: 'GDC', machineCode: 'GDC-E1', productionDate: cal.productionDate, shiftCode: cal.currentShift, producedQuantity: 100 },
    { shopCode: 'CNC', machineCode: 'CNC-E1', productionDate: cal.productionDate, shiftCode: cal.currentShift, producedQuantity: 200 } ] }), 'counts');
  const insp = await login('insp1', PW);
  const machines = {}, phen = {};
  for (const c of ['GDC', 'CNC']) {
    machines[c] = ok(await call(insp, 'GET', `/api/shops/${byCode[c].id}/stages/${stages[c].id}/machines`), 'machines').find(m => m.machineCode === c + '-E1');
    phen[c] = ok(await call(insp, 'GET', `/api/shops/${byCode[c].id}/stages/${stages[c].id}/phenomena`), 'phenomena');
  }
  const setting = phen.CNC.find(p => /^setting$/i.test(p.phenomenonName));
  const cncOther = phen.CNC.find(p => p !== setting);
  const gdcOther = phen.GDC[0];
  const entry = (c, p, q) => call(insp, 'POST', '/api/rejection-entries', { submissionId: crypto.randomUUID(), shopId: byCode[c].id, stageId: stages[c].id, machineId: machines[c].id, phenomenonId: p.id, quantity: q, remarks: 'synthetic e2e' });
  for (const [c, p, q] of [['GDC', gdcOther, 5], ['CNC', setting, 3], ['CNC', cncOther, 2]]) ok(await entry(c, p, q), 'entry');
  const bundle = JSON.parse(fs.readFileSync(bundlePath, 'utf8'));
  const dry = ok(await call(admin, 'POST', '/api/admin/analysis-datasets', { bundle, dryRun: true }), 'dry run');
  if (dry.problems.length) throw new Error('bundle problems: ' + JSON.stringify(dry.problems.slice(0, 5)));
  const pub = ok(await call(admin, 'POST', '/api/admin/analysis-datasets', { bundle, dryRun: false, basedOnRevision: dry.currentRevision }), 'publish');
  return { cal, byCode, setting, gdcOther, cncOther, revision: pub.revision, admin, insp, PW };
}
module.exports = { seed, call, login, BASE, PW, ADMIN };
if (require.main === module) seed(process.argv[3]).then(r => console.log(JSON.stringify({ day: r.cal.productionDate, shift: r.cal.currentShift, revision: r.revision }))).catch(e => { console.error(e); process.exit(1); });
