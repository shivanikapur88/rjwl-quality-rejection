// R128 (D3): plays the requests that RegisterR128PracticeTests sent to the API against practice_server.js and compares every answer.
// node r128_compare.cjs TRANSCRIPT.json      exit 0: every answer agrees; 1: differences, each named with its request.
const fs = require('fs'), { createPracticeServer } = require('./practice_server.js');
const t = JSON.parse(fs.readFileSync(process.argv[2])), who = Object.entries(t.contexts), makers = who.filter(([k]) => k.startsWith('Op')).map(([, x]) => x.context);
const hod = t.contexts.Hod.context, roles = { Operator: 'Operator', QualityManager: 'QualityManager', PlantQualityManager: 'PlantQualityManager', Management: 'Management' };
let now;
const server = createPracticeServer({ stations: makers.flatMap(c => c.stations), models: t.models, catalogue: Object.assign({}, ...Object.values(t.catalogues)), calendar: t.contexts.Hod.calendar, layout: hod.layout, shops: hod.shops,
  castingCells: makers[0].castingCells, castingShifts: makers[0].castingShifts, makerWorkflow: makers[0].makerWorkflow,
  users: who.map(([, { context: c }]) => ({ id: c.userId, name: c.displayName, role: roles[c.registerRole], shops: c.registerRole === 'PlantQualityManager' ? null : [...new Set([...(c.shops || []).map(s => s.id), ...c.stations.map(s => s.shopId)])] })) },
{ practice: false, now: () => now });

// Left out, because they hold no figure and no rule: signatures and row digests (made with the server's own key and format), sequence numbers and
// watermarks (the server's own counters), trace ids and links of an error, and the read time. Attendance ids are random on both sides and are matched.
const leave = new Set(['signature', 'payloadHash', 'seq', 'approvalSeq', 'watermark', 'traceId', 'type', 'readAt', 'closeId']), rowDigest = /\/review\//, ids = new Map();
const time = /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}/;
function tidy(x, path, server) {
  if (Array.isArray(x)) return x.map(v => tidy(v, path, server));
  if (x && typeof x === 'object') return Object.fromEntries(Object.entries(x).filter(([k, v]) => v !== null && v !== undefined && !leave.has(k) && !(k === 'digest' && rowDigest.test(path))).sort(([a], [b]) => a < b ? -1 : 1).map(([k, v]) => [k, tidy(v, path, server)]));
  if (typeof x === 'string') { if (time.test(x)) return new Date(/Z$|[+-]\d\d:\d\d$/.test(x) ? x : x + 'Z').toISOString(); return server ? ids.get(x) || x : x; }
  return x;
}
function pair(a, b) {   // the API's random attendance id, with the practice's own one
  if (!a || !b || typeof a !== 'object' || typeof b !== 'object') return;
  for (const k of ['id', 'attendanceId']) if ((k === 'attendanceId' || 'startedAt' in a) && a[k] && b[k] && !ids.has(a[k])) ids.set(a[k], b[k]);
  for (const k of Object.keys(a)) if (k in b) pair(a[k], b[k]);
}
function differ(a, b, at, out) {
  if (a && b && typeof a === 'object' && typeof b === 'object' && Array.isArray(a) === Array.isArray(b)) { for (const k of new Set([...Object.keys(a), ...Object.keys(b)])) differ(a[k], b[k], at + '.' + k, out); return; }
  if (a !== b) out.push(`${at}: the server ${JSON.stringify(a)?.slice(0, 300)}, the practice ${JSON.stringify(b)?.slice(0, 300)}`);
}
let bad = 0; const codes = new Set();
t.log.forEach((r, i) => {
  now = new Date(r.at).toISOString();
  const body = r.body && JSON.parse(JSON.stringify(r.body), (k, v) => typeof v === 'string' && ids.get(v) || v);
  const mine = server.handle(t.contexts[r.as].context.userId, r.method, r.path, body), out = [];
  if (!mine) out.push('the practice has no answer to this request');
  else {
    pair(r.answer, mine.body); differ(r.status, mine.status, 'status', out);
    let a = tidy(r.answer, r.path, true), b = tidy(mine.body, r.path);
    if (r.path.includes('/submissions/counts') && Array.isArray(a)) [a, b] = [a, b].map(x => x.map(v => JSON.stringify(v)).sort());   // the server gives these counts in no fixed order
    if (a) delete a.request;
    differ(a || {}, b || {}, 'answer', out);
  }
  if (r.answer?.code) codes.add(r.answer.code);
  if (out.length) { bad++; if (bad <= 25) console.log(`#${i + 1} ${r.as} ${r.method} ${r.path} ${JSON.stringify(r.body)?.slice(0, 260) || ''}\n  ` + out.slice(0, 8).join('\n  ')); }
});
console.log(bad ? `FAIL ${bad} of ${t.log.length} answers differ` : `PASS ${t.log.length} answers of the practice register agree with the API, ${codes.size} refusal codes among them`);
process.exitCode = bad ? 1 : 0;
