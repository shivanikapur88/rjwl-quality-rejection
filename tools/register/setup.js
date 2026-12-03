// Plant set-up for the shop-floor register from two CSV files (B3). A DRY RUN unless --apply is given: the server checks every
// line (accounts, roles, shops, stations, machine codes, a machine at two stations) and lists the changes; with any problem
// nothing is written. The administrator's token is read from REGISTER_TOKEN (never put it on the command line or in a file
// that is committed).
//
//   operators.csv   username,stations          e.g.  op.gdc.1,"GDC-CAST;GDC-HT"
//   stations.csv    station,machines           e.g.  GDC-CAST,"G01;G02;G03"
//
// Usage: REGISTER_TOKEN=... node tools/register/setup.js https://server [--operators operators.csv] [--stations stations.csv]
//        [--effective-from YYYY-MM-DD] [--apply]
'use strict';
const fs = require('fs');
const args = process.argv.slice(2);
const base = args[0];
const opt = n => { const i = args.indexOf(n); return i > 0 ? args[i + 1] : null; };
if (!base || !/^https?:\/\//.test(base)) { console.error('Give the server address first, e.g. https://quality.example'); process.exit(2); }
const token = process.env.REGISTER_TOKEN;
if (!token) { console.error('Set REGISTER_TOKEN to an administrator token.'); process.exit(2); }

/** A small CSV reader: commas, double quotes, "" inside quotes; the first line is the header. */
function csv(file) {
  const text = fs.readFileSync(file, 'utf8').replace(/^﻿/, '');
  const rows = []; let row = [], cell = '', inQ = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (inQ) { if (c === '"' && text[i + 1] === '"') { cell += '"'; i++; } else if (c === '"') inQ = false; else cell += c; }
    else if (c === '"') inQ = true;
    else if (c === ',') { row.push(cell); cell = ''; }
    else if (c === '\n' || c === '\r') { if (c === '\r' && text[i + 1] === '\n') i++; row.push(cell); cell = ''; if (row.some(x => x.trim())) rows.push(row); row = []; }
    else cell += c;
  }
  row.push(cell); if (row.some(x => x.trim())) rows.push(row);
  const head = rows.shift().map(h => h.trim().toLowerCase());
  return rows.map(r => Object.fromEntries(head.map((h, i) => [h, (r[i] || '').trim()])));
}
const list = s => s.split(/[;|]/).map(x => x.trim()).filter(Boolean);
const body = {
  dryRun: !args.includes('--apply'),
  effectiveFrom: opt('--effective-from') || undefined,
  operators: opt('--operators') ? csv(opt('--operators')).map(r => ({ username: r.username, stations: list(r.stations || '') })) : [],
  stations: opt('--stations') ? csv(opt('--stations')).map(r => ({ station: r.station, machines: list(r.machines || '') })) : [],
};
(async () => {
  const r = await fetch(new URL('/api/register/admin/setup', base), { method: 'POST', headers: { Authorization: 'Bearer ' + token, 'Content-Type': 'application/json' }, body: JSON.stringify(body) });
  const b = await r.json().catch(() => null);
  if (!r.ok) { console.error(`Refused (${r.status}): ${b && (b.title || b.detail) || ''}`); process.exit(1); }
  console.log(b.dryRun ? 'DRY RUN: nothing was written.' : b.applied ? 'APPLIED.' : 'NOT APPLIED.');
  if (b.problems.length) { console.log(`\n${b.problems.length} problem(s); fix them and run again:`); b.problems.forEach(p => console.log('  ' + p)); }
  console.log(`\n${b.changes.length} change(s):`); b.changes.forEach(c => console.log('  ' + c));
  process.exit(b.problems.length ? 1 : 0);
})().catch(e => { console.error(e.message); process.exit(1); });
