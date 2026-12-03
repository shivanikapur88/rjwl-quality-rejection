{
const m = document.getElementById('rj-parts') || window;
(m.rjFn = m.rjFn || {})['rj-3'] = function () {

dash.draw('period', (el) => { const p = dash.data('period'); const r = p.status === 'ok' && p.data && p.data[0];
if (!r) { el.textContent = '—'; return; } const mon = r.month.slice(0, 3);
el.textContent = { eyebrow: `${r.month} ${r.year} · Production days ${r.first_day}–${r.last_day}`, long: `${r.first_day}–${r.last_day} ${r.month}`,
short: `${r.first_day}–${r.last_day} ${mon}`, month: `${r.month} ${r.year}`, mon: r.month }[el.dataset.k] || '—'; });

window.RJUP = { phase: 'idle' };
const UP = window.RJUP;

UP.LIMITS = { file: 40 * 1024 * 1024, part: 120 * 1024 * 1024, total: 400 * 1024 * 1024 };
UP.readZip = async (buf) => {
if (buf.byteLength > UP.LIMITS.file) throw new Error(`The workbook is larger than ${UP.LIMITS.file / 1048576} MB.`);
const u8 = new Uint8Array(buf), dv = new DataView(buf), dec = new TextDecoder(); let unpacked = 0;
let e = -1; for (let i = u8.length - 22; i >= Math.max(0, u8.length - 65557); i--) if (dv.getUint32(i, true) === 0x06054b50) { e = i; break; }
if (e < 0) throw new Error('This file is not an Excel workbook (.xlsx or .xlsm).');
const n = dv.getUint16(e + 10, true); let off = dv.getUint32(e + 16, true); const entries = {};
for (let k = 0; k < n; k++) {
if (dv.getUint32(off, true) !== 0x02014b50) throw new Error('The workbook file is damaged.');
const nl = dv.getUint16(off + 28, true), xl = dv.getUint16(off + 30, true), cl = dv.getUint16(off + 32, true);
entries[dec.decode(u8.subarray(off + 46, off + 46 + nl))] = { method: dv.getUint16(off + 10, true), size: dv.getUint32(off + 20, true), full: dv.getUint32(off + 24, true), at: dv.getUint32(off + 42, true) };
if (off + 46 > u8.length) throw new Error('The workbook file is damaged.');
off += 46 + nl + xl + cl;
}
const text = async (name) => {
const z = entries[name]; if (!z) return null;
if (z.at + 30 > u8.length) throw new Error('The workbook file is damaged.');
const start = z.at + 30 + dv.getUint16(z.at + 26, true) + dv.getUint16(z.at + 28, true), data = u8.subarray(start, start + z.size);
if (start + z.size > u8.length) throw new Error('The workbook file is damaged.');
if (z.method === 0) { unpacked += data.length; if (data.length > UP.LIMITS.part || unpacked > UP.LIMITS.total) throw new Error('A sheet in the workbook is too large to read.'); return dec.decode(data); }
if (z.method !== 8) throw new Error('The workbook uses a compression this page cannot read.');
const cap = Math.min(UP.LIMITS.part, UP.LIMITS.total - unpacked), parts = []; let got = 0;
const reader = new Blob([data]).stream().pipeThrough(new DecompressionStream('deflate-raw')).getReader();
for (;;) { const { done, value } = await reader.read(); if (done) break; got += value.length;
if (got > cap) { try { await reader.cancel(); } catch { /* stopped */ } throw new Error(`A sheet in the workbook unpacks to more than ${Math.round(cap / 1048576)} MB; it was not read.`); }
parts.push(value); }
unpacked += got; const out = new Uint8Array(got); let o = 0; for (const p of parts) { out.set(p, o); o += p.length; }
return dec.decode(out);
};
return { names: Object.keys(entries), text };
};
const xml = (t, what = 'a sheet') => { const d = new DOMParser().parseFromString(t, 'application/xml');
if (d.getElementsByTagName('parsererror').length) throw new Error(`The workbook is damaged (${what} cannot be read).`); return d; };
const colIndex = (ref) => { let c = 0; for (const ch of ref) { const v = ch.charCodeAt(0); if (v < 65 || v > 90) break; c = c * 26 + (v - 64); } return c - 1; };
UP.readWorkbook = async (buf) => {
const zip = await UP.readZip(buf);
const wbText = await zip.text('xl/workbook.xml'); if (!wbText) throw new Error('This file is not an Excel workbook (.xlsx or .xlsm).');
const wb = xml(wbText), rels = xml((await zip.text('xl/_rels/workbook.xml.rels')) || '<r/>');
const date1904 = [...wb.getElementsByTagName('workbookPr')].some((x) => /^(1|true)$/.test(x.getAttribute('date1904') || ''));
const target = {}; for (const r of rels.getElementsByTagName('Relationship')) target[r.getAttribute('Id')] = r.getAttribute('Target');
const sheets = {}; for (const sh of wb.getElementsByTagName('sheet')) {
const rid = sh.getAttribute('r:id') || [...sh.attributes].find((a) => a.name.endsWith(':id'))?.value; let t = target[rid] || '';
t = t.startsWith('/') ? t.slice(1) : 'xl/' + t.replace(/^\.\//, ''); sheets[sh.getAttribute('name')] = t; }
const sst = []; const ss = await zip.text('xl/sharedStrings.xml');
if (ss) for (const si of xml(ss, 'the shared text').getElementsByTagName('si')) sst.push([...si.getElementsByTagName('t')].filter((t) => t.parentNode.localName !== 'rPh').map((t) => t.textContent).join(''));
const cache = {};
const grid = async (name, maxRow = 1300, maxCol = 60) => {
if (cache[name]) return cache[name];
const path = sheets[name]; if (!path) throw new Error(`The workbook has no "${name}" sheet.`);
const raw = await zip.text(path); if (raw == null) throw new Error(`The "${name}" sheet is missing from the workbook file.`);
const doc = xml(raw, `the "${name}" sheet`); const rows = []; const seen = new Set(); rows.bad = []; rows.formula = new Set();
for (const row of doc.getElementsByTagName('row')) {
const ri = +row.getAttribute('r') - 1; if (!(ri >= 0) || ri >= maxRow) continue;
if (rows[ri]) rows.bad.push(`${name}!row ${ri + 1} appears twice`);
const out = (rows[ri] = rows[ri] || new Array(maxCol).fill(null));
for (const c of row.getElementsByTagName('c')) {
const ref = c.getAttribute('r') || '', ci = colIndex(ref); if (ci < 0 || ci >= maxCol) continue;
if (seen.has(ref)) rows.bad.push(`${name}!${ref} appears twice`); seen.add(ref);
const t = c.getAttribute('t'), v = c.getElementsByTagName('v')[0]?.textContent, f = c.getElementsByTagName('f').length > 0;
if (f && (v == null || v === '') && t !== 'str') { out[ci] = { bad: 'formula without a saved value (open and save the workbook in Excel)' }; continue; }
if (t === 's' && !(+v >= 0 && +v < sst.length)) { out[ci] = { bad: 'invalid text reference' }; continue; }
if (f) rows.formula.add(ri + ':' + ci);
out[ci] = t === 's' ? sst[+v] : t === 'inlineStr' ? [...c.getElementsByTagName('t')].map((x) => x.textContent).join('')
: t === 'str' ? (v ?? '') : t === 'b' ? v === '1' : t === 'e' ? { bad: 'an Excel error value' } : v == null || v === '' ? null : +v;
}
}
for (let i = 0; i < maxRow; i++) if (!rows[i]) rows[i] = new Array(maxCol).fill(null);
rows.merges = [...doc.getElementsByTagName('mergeCell')].map((m) => { const [a, b] = (m.getAttribute('ref') || '').split(':'); const rc = (x) => [+(x.match(/\d+/) || [0])[0] - 1, colIndex(x)];
const [r1, c1] = rc(a), [r2, c2] = rc(b || a); return { ref: m.getAttribute('ref'), r1, c1, r2, c2 }; });
return (cache[name] = rows);
};
const isoOf = (serial) => new Date(Date.UTC(date1904 ? 1904 : 1899, date1904 ? 0 : 11, date1904 ? 1 : 30) + Math.round(serial) * 86400000).toISOString().slice(0, 10);
return { sheetNames: Object.keys(sheets), grid, isoOf };
};

const colName = (j) => { let s = ''; for (j += 1; j > 0; j = Math.floor((j - 1) / 26)) s = String.fromCharCode(65 + ((j - 1) % 26)) + s; return s; };
UP.extract = async (book) => {
const isSerial = (v) => typeof v === 'number' && v > 36000 && v < 60000, problems = [];
const count = (v, sheet, ri, ci) => { if (v == null || v === '') return 0;
if (typeof v === 'number' && isFinite(v) && v >= 0 && Number.isInteger(Math.round(v * 1e9) / 1e9) && Math.abs(v - Math.round(v)) < 1e-9) return Math.round(v);
if (typeof v === 'string' && /^\s*(-+|—|–)?\s*$/.test(v)) return 0;
const why = v && typeof v === 'object' && v.bad ? v.bad : typeof v === 'number' ? (v < 0 ? 'a negative number' : 'not a whole number') : `text "${String(v).slice(0, 20)}"`;
if (problems.length < 50) problems.push(`${sheet}!${colName(ci)}${ri + 1}: ${why}`); return 0; };
const num = (v) => (typeof v === 'number' && isFinite(v) ? v : 0);
const ws = (v) => String(v).split(/\s+/).filter(Boolean).join(' ');
const tr = await book.grid('Rej. Trends', 600, 20); let daily = []; let month = null; const RT = 'Rej. Trends';
const COL = { gdc_production: 1, cr: 2, mshop_production: 6, mr: 7, cram: 10, dispatch: 15, warm_up: 17, machine_setting: 18 };
const blank = (x) => x == null || (typeof x === 'string' && x.trim() === '');
const regRows = [];
for (let i = 40; i < 600; i++) { const r = tr[i]; if (!isSerial(r[0])) continue; const d = book.isoOf(r[0]);
const has = ['gdc_production', 'mshop_production', 'cr', 'mr', 'cram', 'warm_up', 'machine_setting'].some((k) => num(r[COL[k]]) > 0 || (r[COL[k]] != null && typeof r[COL[k]] !== 'number'));
const typed = ['gdc_production', 'mshop_production', 'cr', 'mr', 'cram', 'warm_up', 'machine_setting'].some((k) => !blank(r[COL[k]]));
const pre = typed && ['gdc_production', 'mshop_production', 'cr', 'mr', 'cram', 'warm_up', 'machine_setting'].every((k) => blank(r[COL[k]]) || (tr.formula.has(i + ':' + COL[k]) && r[COL[k]] === 0));
if (!month && has) month = d.slice(0, 7); regRows.push({ r, i, d, has, typed, pre }); }
if (!month) throw new Error('No production or rejection days were found in the "Rej. Trends" sheet.');
const inMonth = regRows.filter((o) => o.d.slice(0, 7) === month).sort((a, b) => (a.d < b.d ? -1 : a.d > b.d ? 1 : 0));
for (const { r, i, d, has, typed, pre } of inMonth) { if (!has && !typed) { daily.push({ date: d, _keep: false }); continue; }
const v = {}; for (const [k, j] of Object.entries(COL)) v[k] = k === 'dispatch' ? num(r[j]) : blank(r[j]) ? null : count(r[j], RT, i, j);
daily.push({ date: d, ...v, _keep: true, _pre: pre }); }
const empty = Object.fromEntries(Object.keys(COL).map((k) => [k, k === 'dispatch' ? 0 : null]));
const rw = await book.grid('Detailed Rework Data', 40, 60); const dc = rw[5].findIndex(isSerial);
if (dc < 0) throw new Error('No dates were found in the "Detailed Rework Data" sheet.');
const dataRows = rw.slice(5, 36).map((r, k) => [r, k + 5]).filter(([r]) => isSerial(r[dc]) && book.isoOf(r[dc]).slice(0, 7) === month);
const totals = rw[36]; const cols = []; let cat = null, closed = false;
const opRows = rw.slice(5, 36).map((r, k) => [r, k + 5]).filter(([r]) => isSerial(r[dc]));
for (let j = dc + 1; j < 60; j++) { if (rw[3][j]) { cat = ws(rw[3][j]); closed = false; } const sub = rw[4][j] ? ws(rw[4][j]) : '';
const cause = cat === 'Casting Rework' || cat === 'Paint Rework', qty = sub.startsWith('Rework Qty');
if (cause && qty) { closed = true; continue; }
if (!(sub && sub !== '%' && ((cause && !closed) || (qty && ['Bearing Bore U/S', 'Welding', 'Runout'].includes(cat))))) continue;
let sum = 0; for (const [r, ri] of opRows) sum += count(r[j], 'Detailed Rework Data', ri, j);
const t = totals[j], where = `Detailed Rework Data!${colName(j)}37 (${cat}${cause ? ': ' + sub : ''})`, none = t == null || (typeof t === 'string' && t.trim() === '');
if (!none && !(typeof t === 'number' && isFinite(t) && t >= 0 && Number.isInteger(t))) { problems.unshift(`${where}: the month total is ${t && t.bad ? t.bad : typeof t === 'number' ? 'not a whole count' : 'not a number'}`); continue; }
if (none ? sum > 0 : t !== sum) { problems.unshift(`${where}: the daily rows add up to ${sum} operation${sum === 1 ? '' : 's'} but the month total is ${none ? 'blank' : t}`); continue; }
if (sum) cols.push(cause ? ['Final', cat, sub, j] : [cat === 'Bearing Bore U/S' ? 'M/C shop' : 'PT', cat, cat, j]); }
const rework_daily = []; for (const [r, ri] of dataRows) for (const [st, ct, sb, j] of cols) { const q = count(r[j], 'Detailed Rework Data', ri, j); if (q) rework_daily.push({ date: book.isoOf(r[dc]), stage: st, category: ct, subtype: sb, qty: q }); }
const reworkDates = rework_daily.map((r) => r.date), act = [...daily.filter((r) => r._keep && !r._pre).map((r) => r.date), ...reworkDates].sort();
const registerLast = daily.length ? daily[daily.length - 1].date : null;
const prefilled = act.length ? daily.filter((r) => r._pre && (r.date < act[0] || r.date > act[act.length - 1])).map((r) => r.date) : [];
{ const regDates = new Set(inMonth.map((o) => o.d)), noRow = [...new Set(reworkDates)].filter((d) => !regDates.has(d)).sort();
if (noRow.length) problems.unshift(`Detailed Rework Data has rework on ${noRow.map((d) => d3.utcFormat('%-d %b')(new Date(d + 'T00:00:00Z'))).join(', ')} but Rej. Trends has no row for ${noRow.length > 1 ? 'those days' : 'that day'}`); }
const emptyAfter = act.length ? daily.filter((r) => !r._keep && r.date > act[act.length - 1]).map((r) => r.date) : [];
daily = act.length ? daily.filter((r) => r.date >= act[0] && r.date <= act[act.length - 1]).map(({ _keep, _pre, ...r }) => (_keep ? r : { date: r.date, ...empty })) : [];
if (!daily.length) throw new Error('No production or rejection days were found in the "Rej. Trends" sheet.');
const lastActive = (() => { const a = daily.filter((r) => ['gdc_production', 'mshop_production', 'cr', 'mr', 'cram', 'warm_up', 'machine_setting'].some((k) => (r[k] || 0) > 0)).map((r) => r.date);
return [...a, ...reworkDates].sort().pop() || null; })();
const days = daily.map((r) => +r.date.slice(8, 10));
const clean = (m) => ws(String(m).replace(/'/g, ''));
const nDays = new Date(Date.UTC(+month.slice(0, 4), +month.slice(5, 7), 0)).getUTCDate(), regDays = new Set(days), stageOnly = {};
const filled = (x) => (typeof x === 'number' ? x !== 0 : x != null && x !== '' && !(typeof x === 'string' && /^\s*(-+|—|–)?\s*$/.test(x)));
const blocks = async (name, hdrRow, countFrom = 3, countTo = 30) => { const rows = await book.grid(name, 5 + 39 * 31, 60); const hdr = rows[hdrRow - 1].map((v) => (v == null ? '' : ws(v))); const out = [];
for (const g of rows.merges || []) if (g.r2 >= 4 && g.r1 < 4 + 39 * 31 && g.c2 > g.c1 && g.c2 >= countFrom && g.c1 < countTo && problems.length < 50) problems.push(`${name}!${g.ref}: merged cells over counted columns`);
const rqH = hdr.findIndex((x) => /REJ/i.test(x) && /QTY/i.test(x)), scan = [3];
for (let j = 4; j < (rqH < 0 ? countTo : rqH); j++) if (hdr[j] || (name === 'GDC Stage' && j === 4)) scan.push(j);
if (rqH >= 0) scan.push(rqH);
for (let day = 1; day <= nDays; day++) { if (regDays.has(day)) continue; const date = month + '-' + String(day).padStart(2, '0');
for (let i = 4 + 39 * (day - 1); i < 4 + 39 * day; i++) { const r = rows[i]; if (!r) break; const m = r[2], noModel = m === null || m === '' || m === 0 || String(m).trim() === '---';
const hit = scan.filter((j) => filled(r[j])); if (!hit.length) continue;
const o = (stageOnly[date] = stageOnly[date] || { sheets: new Set(), cells: [] }); o.sheets.add(name);
if (noModel && o.cells.length < 3) o.cells.push(`${name}!${colName(hit[0])}${i + 1}`); } }
for (const day of days) { let cust = null; const date = month + '-' + String(day).padStart(2, '0');
for (let i = 4 + 39 * (day - 1); i < 4 + 39 * (day - 1) + 39; i++) { const r = rows[i]; if (!r) break;
if (isSerial(r[0]) && book.isoOf(r[0]) !== date && problems.length < 50) problems.push(`${name}!A${i + 1}: dated ${book.isoOf(r[0])} inside the ${date} block`);
if (r[1] !== null && r[1] !== '' && r[1] !== 0) cust = String(r[1]).trim();
const m = r[2]; if (m === null || m === '' || m === 0 || String(m).trim() === '---') {
for (const j of scan) { const v = r[j]; if (v != null && v !== '' && v !== 0 && !(typeof v === 'string' && /^\s*(-+|—|–)?\s*$/.test(v)) && problems.length < 50) { problems.push(`${name}!${colName(j)}${i + 1}: content in a row with no model`); break; } }
continue; }
out.push({ date, cust: ({ KWSA: 'Honda', HMSI: 'Honda' })[cust] || cust, m: clean(m), r, h: hdr, i, sheet: name }); } }
return out; };
const notDefect = /PRODUCTION|RECD|RECEIVED|REJ\.?\s*QTY|MODEL|PART\s*NAME|CUSTOMER|^DATE|TOTAL|^%$/i;
const headers = async (name, gdc) => { const rows = await book.grid(name, 5 + 39 * 31, 60); const H = (v) => (v == null ? '' : ws(v)); const h2 = rows[1].map(H), h3 = rows[2].map(H);
const at = (j) => h3[j] || h2[j] || '';
const need = (j, re, what) => { if (!re.test(at(j)) && problems.length < 50) problems.push(`${name}!${colName(j)}3: expected the ${what} column, found "${at(j).slice(0, 30) || 'nothing'}"`); };
need(2, /MODEL|PART/i, 'model'); need(3, /PRODUCTION|RECD|RECEIVED/i, 'production (received quantity)');
if (gdc) { need(4, /WARM/i, 'warm-up'); need(30, /REJ.*QTY/i, 'rejected quantity'); }
const rq = gdc ? 30 : h3.findIndex((x) => x.toUpperCase().includes('REJ') && x.toUpperCase().includes('QTY'));
for (let j = gdc ? 5 : 4; j < (rq < 0 ? 60 : rq); j++) if (h3[j] && notDefect.test(h3[j]) && problems.length < 50) problems.push(`${name}!${colName(j)}3: "${h3[j].slice(0, 30)}" is not a defect`); };
await headers('GDC Stage', true); for (const n of ['Machine shop MR', 'Machine shop CRAM', 'PT', 'FI']) await headers(n, false);
const vol = new Map(), defect = new Map(), dly = new Map(), defDay = new Map(), custOf = {};
const add = (map, key, f) => { const k = JSON.stringify(key); map.set(k, f(map.get(k))); };
for (const { date, cust, m, r, h, i, sheet } of await blocks('GDC Stage', 3, 3, 30)) {
const c = (j) => count(r[j], sheet, i, j);
const p = c(3), wu = c(4); let rej = 0; for (let j = 5; j < 30; j++) { if (h[j]) rej += c(j);
else if (c(j) && problems.length < 50) problems.push(`${sheet}!${colName(j)}${i + 1}: a count in a column with no defect heading`); }
if (c(30) !== rej + wu && problems.length < 50) problems.push(`${sheet}!${colName(30)}${i + 1}: Rej. Qty ${c(30)} is not its defects + warm-up (${rej + wu})`);
add(vol, ['GDC (CR)', m], (v = [0, 0, 0]) => [v[0] + p, v[1] + rej, v[2] + wu]); custOf[m] = cust;
add(dly, [date, 'GDC (CR)', m], (v = [0, 0]) => [v[0] + p, v[1] + rej]);
for (let j = 5; j < 30; j++) if (h[j] && c(j)) { add(defect, ['GDC (CR)', m, h[j]], (v = 0) => v + c(j)); add(defDay, [date, 'GDC (CR)', m, h[j].toUpperCase()], (v = 0) => v + c(j)); } }
const stage = async (name, label) => { for (const { date, cust, m, r, h, i, sheet } of await blocks(name, 3)) {
const c = (j) => count(r[j], sheet, i, j);
const rq = h.findIndex((x) => x.toUpperCase().includes('REJ') && x.toUpperCase().includes('QTY')); if (rq < 0) throw new Error(`No rejected-quantity column in "${name}".`);
const p = c(3), rej = c(rq); add(vol, [label, m], (v = [0, 0, 0]) => [v[0] + p, v[1] + rej, v[2]]); if (!(m in custOf)) custOf[m] = cust;
{ let sd = 0; for (let j = 4; j < rq; j++) if (h[j] && h[j].toUpperCase() !== 'SETTING') sd += c(j);
if (rej !== sd && problems.length < 50) problems.push(`${sheet}!${colName(rq)}${i + 1}: Rej. Qty ${rej} is not the sum of its defects (${sd})`); }
add(dly, [date, label, m], (v = [0, 0]) => [v[0] + p, v[1] + rej]);
for (let j = 4; j < rq; j++) { if (h[j] && h[j].toUpperCase() !== 'SETTING' && c(j)) { add(defect, [label, m, h[j].toUpperCase()], (v = 0) => v + c(j)); add(defDay, [date, label, m, h[j].toUpperCase()], (v = 0) => v + c(j)); }
else if (!h[j] && c(j) && problems.length < 50) problems.push(`${sheet}!${colName(j)}${i + 1}: a count in a column with no defect heading`); }
if (label === 'Machining (MR)') { const sj = h.findIndex((x) => x.toUpperCase() === 'SETTING'); if (sj >= 0) { add(vol, ['Machine setting', m], (v = [0, 0, 0]) => [v[0], v[1] + c(sj), v[2]]); add(dly, [date, 'Machine setting', m], (v = [0, 0]) => [v[0], v[1] + c(sj)]); } } } };
await stage('Machine shop MR', 'Machining (MR)'); await stage('Machine shop CRAM', 'CRAM found at machining'); await stage('PT', 'CRAM found at PT'); await stage('FI', 'CRAM found at final');
const cmp = (a, b) => { for (let i = 0; i < a.length; i++) { if (a[i] < b[i]) return -1; if (a[i] > b[i]) return 1; } return 0; };
const sorted = (map) => [...map].map(([k, v]) => [JSON.parse(k), v]).sort((a, b) => cmp(a[0], b[0]));
const model_stage = sorted(vol).filter(([, v]) => v[0] || v[1] || v[2]).map(([[s, m], v]) => ({ stage: s, customer: custOf[m] ?? '', model: m, processed: v[0], rejected: v[1], warm_up: v[2] }));
const model_defect = sorted(defect).map(([[s, m, d], q]) => ({ stage: s, model: m, defect: d.toUpperCase(), qty: q }));
const model_daily = sorted(dly).filter(([, v]) => v[0] || v[1]).map(([[d, s, m], v]) => ({ date: d, stage: s, model: m, processed: v[0], rejected: v[1] }));
const defect_daily = sorted(defDay).map(([[d, s, m, f], q]) => ({ date: d, stage: s, model: m, defect: f, qty: q }));
let skipped = 0; for (let i = 40; i < 600; i++) { const r = tr[i]; if (!isSerial(r[0]) || book.isoOf(r[0]).slice(0, 7) !== month) continue;
if (!daily.some((d) => d.date === book.isoOf(r[0]))) skipped += num(r[2]) + num(r[7]) + num(r[10]); }
const bad = [...(tr.bad || []), ...((await book.grid('GDC Stage', 5 + 39 * 31, 60)).bad || []), ...(rw.bad || [])];
for (const [date, o] of Object.entries(stageOnly).sort()) problems.unshift(`${[...o.sheets].join(', ')} ha${o.sheets.size > 1 ? 've' : 's'} entries on ${d3.utcFormat('%-d %b')(new Date(date + 'T00:00:00Z'))} but Rej. Trends has no row for that day`
+ (o.cells.length ? ` (quantities with no model: ${o.cells.join(', ')})` : ''));
return { month, daily, model_stage, model_defect, model_daily, rework_daily, defect_daily, problems: [...bad, ...problems], skipped, registerLast, lastActive, prefilled, emptyAfter };
};

UP.csv = (rows, cols) => [cols.join(','), ...rows.map((r) => cols.map((c) => { const v = r[c] ?? ''; const s = String(v); return /[",\n]/.test(s) ? '"' + s.replace(/"/g, '""') + '"' : s; }).join(','))].join('\n') + '\n';
UP.COLS = { daily: ['date', 'gdc_production', 'cr', 'mshop_production', 'mr', 'cram', 'warm_up', 'machine_setting', 'dispatch'],
model_stage: ['stage', 'customer', 'model', 'processed', 'rejected', 'warm_up'], model_defect: ['stage', 'model', 'defect', 'qty'],
model_daily: ['date', 'stage', 'model', 'processed', 'rejected'], rework_daily: ['date', 'stage', 'category', 'subtype', 'qty'],
defect_daily: ['date', 'stage', 'model', 'defect', 'qty'] };

UP.checks = (x) => window.RJRECON(x.daily, x.model_stage, x.model_defect, x.model_daily).map((r) => ({ ...r, ok: r.difference === 0 }));

UP.validate = (x) => {
const problems = [...(x.problems || []).slice(0, 6)], days = x.daily.map((r) => r.date), month = x.month;
if (x.skipped) problems.push(`${x.skipped} rejects in Rej. Trends are on days the reader could not place`);
if (!x.daily.length) problems.push('no production days');
if (new Set(days).size !== days.length) problems.push('a date appears twice in Rej. Trends');
if (days.some((d) => d.slice(0, 7) !== month)) problems.push('Rej. Trends has dates outside ' + month);
const numeric = { daily: UP.COLS.daily.slice(1), model_stage: ['processed', 'rejected', 'warm_up'], model_defect: ['qty'], model_daily: ['processed', 'rejected'], rework_daily: ['qty'], defect_daily: ['qty'] };
for (const [id, cols] of Object.entries(numeric)) for (const r of x[id]) for (const c of cols) { const v = r[c];
if (v != null && v !== '' && (typeof v !== 'number' || !isFinite(v) || v < 0)) { problems.push(`${id}: "${c}" is not a count (${String(v).slice(0, 20)})`); break; } }
if (!x.model_stage.some((r) => r.stage === 'GDC (CR)')) problems.push('the GDC Stage sheet gave no models');
{ const k = (r) => r.stage + '|' + r.model + '|' + r.defect, a = {}; for (const r of x.defect_daily) a[k(r)] = (a[k(r)] || 0) + r.qty;
const b = {}; for (const r of x.model_defect) b[k(r)] = (b[k(r)] || 0) + r.qty;
if (Object.keys(a).length !== Object.keys(b).length || Object.keys(b).some((key) => a[key] !== b[key])) problems.push('the defects by day do not add up to the month\'s defects'); }
for (const id of ['model_daily', 'rework_daily', 'defect_daily']) if (x[id].some((r) => r.date.slice(0, 7) !== month)) problems.push(`${id} has dates outside ${month}`);
if (problems.length) throw new Error('The workbook cannot be used as it is: ' + [...new Set(problems)].slice(0, 6).join('; ') + (x.problems && x.problems.length > 6 ? `; and ${x.problems.length - 6} more` : '') + '.');
return x;
};

UP.shown = () => UP.okVisit === UP.visit;
UP.busy = () => !!(UP.result || UP.job || UP.applying || UP.phase === 'reading' || UP.unseen);
UP.land = () => { if (!UP.shown()) UP.unseen = true; };
UP.masked = () => !UP.shown() && UP.phase !== 'idle' && !UP.discarded;
UP.replaced = () => ['done', 'superseded', 'partial'].includes(UP.phase);
UP.checkNow = async (target) => { const R = target || UP.receipt; if (!R) return; const mine = UP.nowSeq = (UP.nowSeq || 0) + 1; let now;
UP.set({ receiptNow: { state: 'checking', of: R.pub } });
try { const db = window.claude?.use ? await claude.use('db') : null; if (!db) throw new Error('no store');
const body = (x) => (x && (typeof x.data === 'function' ? x.data() : x)) || null, ids = Object.keys(UP.COLS), unread = new Set();
const record = async () => { try { return JSON.stringify(body(await db.doc('dash/publication').get())); } catch { unread.add('the publication record'); return undefined; } };
const pass = async () => { const o = {}; for (const id of ids) { try { const d = body(await db.doc('datasets/' + id).get()); o[id] = (d && d.updated && d.updated.pub) || null; } catch { unread.add(id); o[id] = undefined; } } return o; };
const rec0 = await record(), a = await pass(), b = await pass(), rec1 = await record(), at = new Date().toISOString(), rec = rec1 ? JSON.parse(rec1) : null;
const moved = ids.filter((id) => a[id] !== b[id]);
if (unread.size) now = { state: 'unknown', unread: [...unread], at };
else if (moved.length || rec0 !== rec1) now = { state: 'changing', moved: moved.length ? moved : ['the publication record'], at };
else { const pubs = ids.map((id) => b[id]), one = new Set(pubs).size === 1 ? pubs[0] : undefined;
if (one && one === R.pub) now = { state: 'current', at };
else if (one) now = { state: 'replaced', period: rec && rec.pub === one ? rec.period : null, pubAt: rec && rec.pub === one ? rec.at : null, at };
else if (one === null) now = { state: 'unknown', unread: [], at };
else now = { state: 'mixed', mine: ids.filter((id) => b[id] === R.pub), other: ids.filter((id) => b[id] !== R.pub), at }; }
} catch { now = { state: 'unknown', unread: [], at: new Date().toISOString() }; }
if (UP.nowSeq === mine && (UP.receipt === R || UP.outcome === R)) UP.set({ receiptNow: { ...now, of: R.pub } }); };
UP.nowText = (n) => { const t = (iso) => (iso ? new Date(iso).toLocaleString('en-GB', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', second: '2-digit' }) : ''), seen = n.at ? ` (Read ${t(n.at)}.)` : '';
return (({ current: 'The dashboard shows this publication for everyone now.', checking: 'Checking what the dashboard shows now…',
replaced: `A later publication has replaced it: the dashboard now shows ${n.period || 'another period'}${n.pubAt ? ` (published ${t(n.pubAt)})` : ''}. Check Data & KPIs (Publication read-back) before publishing again.`,
changing: `The dashboard's tables changed while they were being read (${(n.moved || []).join(', ')}), so no claim is made about what it shows now. Check Data & KPIs (Publication read-back).`,
mixed: `The dashboard's tables carry more than one publication: ${(n.mine || []).length ? (n.mine || []).join(', ') + ' this one; ' : ''}${(n.other || []).join(', ')} another. Check Data & KPIs (Publication read-back) before publishing again.`,
unknown: `What the dashboard shows now could not be read${(n.unread || []).length ? ` (${n.unread.join(', ')} not readable)` : ''}; check Data & KPIs (Publication read-back).` })[n.state] || '') + seen; };
UP.periodOf = (x) => { const a = x.daily[0].date, b = x.daily[x.daily.length - 1].date; return `${+a.slice(8)}–${+b.slice(8)} ${new Date(a + 'T00:00:00Z').toLocaleString('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' })}`; };
UP.saveOutcome = async (job, disposition, verified, at) => { const by = job.x && job.x.readBy; if (!by) return;
const o = { attempt: job.rev, pub: job.rev, file: job.fileName, period: UP.periodOf(job.x), at: at || new Date().toISOString(), disposition, verified: !!verified, by };
if (window.RJUP === UP) UP.outcome = o;
try { const db = await claude.use('db'); if (db) await db.doc('data/users/' + by + '/upload_outcome').set(o); } catch { /* kept in this page only */ } };
UP.restoreOutcome = async () => { try { const uid = await UP.whoami(); if (!uid) return; const db = await claude.use('db'); if (!db) return;
const snap = await db.doc('data/users/' + uid + '/upload_outcome').get(), d = snap && (typeof snap.data === 'function' ? snap.data() : snap);
if (d && d.by === uid && d.attempt && window.RJUP === UP && !UP.outcome) UP.outcome = d; } catch { /* nothing restored */ } };
UP.redraw = () => { if (window.RJUP !== UP) return; const f = document.activeElement && document.activeElement.id;
try { dash.draw('uploadStatus'); } catch { /* no status on the page */ }
if (f && document.activeElement !== document.getElementById(f)) { const e = document.getElementById(f); if (e && !e.disabled) e.focus(); } };
UP.set = (patch) => { Object.assign(UP, patch); if (window.RJUP !== UP) return; UP.redraw();
document.querySelectorAll('#upload-apply').forEach((b) => { b.disabled = !!UP.applying || !UP.shown() || !(['checked', 'partial', 'failed'].includes(UP.phase) || (UP.phase === 'differs' && UP.acceptDiff))
|| !!(UP.result && UP.result.otherMonth && !UP.acceptMonth); });
document.querySelectorAll('#upload-file').forEach((i) => { i.disabled = !!UP.applying || !UP.shown(); }); };

UP.whoami = async () => { try { const u = window.claude?.use ? await claude.use('user') : null; return u && typeof u.id === 'function' ? await u.id() : null; } catch { return null; } };
UP.mayEdit = async () => { try { const u = window.claude?.use ? await claude.use('user') : null; return !!(u && (await u.canEdit())); } catch { return false; } };
UP.discard = (why, some = (UP.job && UP.job.written ? UP.job.written.length : 0)) => { UP.sel = (UP.sel || 0) + 1; UP.job = null; UP.acceptDiff = false; UP.acceptMonth = false; UP.unseen = false;
UP.set({ phase: 'error', discarded: true, error: some ? why.replace('nothing was published', 'nothing more was published') : why, result: null, checkResults: null, fileName: null, state: null,
recovery: some ? `An earlier attempt left this publication partial (${some} of ${Object.keys(UP.COLS).length} tables written). A verified editor must check it under Data & KPIs (Publication read-back) and choose the workbook again to complete it.` : null }); };
UP.read = async (file) => {
if (UP.applying || !UP.shown()) return;
const sel = UP.sel = (UP.sel || 0) + 1;
UP.job = null; UP.acceptDiff = false; UP.acceptMonth = false;
UP.set({ phase: 'reading', discarded: false, recovery: null, fileName: file.name, error: null, result: null, checkResults: null });
const who = await UP.whoami(); UP.readBy = who;
if (sel !== UP.sel) return;
if (!who) { UP.discard('Your editor identity could not be confirmed, so the workbook was not read.'); return; }
try {
if (!/\.xls[xm]$/i.test(file.name)) throw new Error('Choose the .xlsm or .xlsx workbook (an older .xls file cannot be read here).');
if (file.size > UP.LIMITS.file) throw new Error(`The workbook is larger than ${UP.LIMITS.file / 1048576} MB.`);
const x = UP.validate(await UP.extract(await UP.readWorkbook(await file.arrayBuffer())));
x.readBy = who; const now = await UP.whoami();
if (sel !== UP.sel) return;
if (now !== who) { UP.discard('The editor changed while the workbook was read, so it was discarded. Choose it again.'); return; }
x.fileName = file.name; x.sel = sel;
try { const pd = dash.data('period'); const shown = pd.status === 'ok' && pd.data[0] ? pd.data[0].first.slice(0, 7) : null; x.otherMonth = shown === null ? 'unknown' : shown !== x.month ? shown : null; } catch { x.otherMonth = 'unknown'; }
const results = UP.checks(x);
UP.land(); UP.set({ phase: results.every((c) => c.ok) ? 'checked' : 'differs', result: x, checkResults: results });
} catch (e) { if (sel === UP.sel) { UP.land(); UP.set({ phase: 'error', error: e.message || String(e) }); } }
};

UP.DESC = { daily: 'GDC and machine-shop production and rejections per day, from the Rej. Trends sheet.',
model_stage: 'Per model: pieces processed and rejected at GDC (warm-up separate), machining, machine setting and CRAM found at machining, PT and final, from the stage sheets.',
model_defect: 'Parts rejected per defect, model and stage, from the stage sheets (warm-up and machine setting excluded).',
model_daily: 'Pieces processed and rejected per day, model and stage, from the stage sheets.',
rework_daily: 'Reported rework quantity per day, from Detailed Rework Data (bearing bore, PT welding and runout, casting and paint rework by cause). Counts rework operations: a wheel can count in several categories.',
defect_daily: 'Parts rejected per day, defect, model and the stage that found it, from the stage sheets (warm-up and machine setting excluded); adds up to the month table.' };
UP.TITLE = { defect_daily: 'Defects by day, model and stage' };
UP.apply = async () => {
if (UP.applying) return;
const x = UP.result; if (!x) return;
if (!UP.job || UP.job.sel !== x.sel) {
const checks = (UP.checkResults || []).map((c) => ({ ...c }));
UP.job = { sel: x.sel, x, fileName: x.fileName, checks, accepted: checks.filter((c) => !c.ok), files: {}, csv: {}, written: [], before: null };
}
const job = UP.job; job.acceptDiff = !!UP.acceptDiff; job.acceptMonth = !!UP.acceptMonth;
job.rev = job.rev || (Date.now().toString(36) + Math.random().toString(36).slice(2, 8));
const same = () => { if (UP.sel !== job.sel || UP.job !== job) throw new Error('another workbook was chosen during Replace'); };
UP.applying = true; UP.set({ phase: 'authorizing', discarded: false, step: 0, error: null });
try {
let assets, db, user, may = null; try { [assets, db, user] = await Promise.all([claude.use('assets'), claude.use('db'), claude.use('user')]); may = !!(assets && db && user && (await user.canEdit())); } catch { may = null; }
if (may === null) throw Object.assign(new Error('Your edit permission could not be confirmed (the permission check did not answer), so the workbook was discarded and nothing was published. Choose it again to retry.'), { discard: true });
if (!may) throw Object.assign(new Error('Only editors of this dashboard can upload sheets, so the workbook was discarded and nothing was published.'), { discard: true });
{ const now = await UP.whoami(); if (!now || now !== job.x.readBy) throw Object.assign(new Error(now ? 'The editor changed since this workbook was checked, so it was discarded and nothing was published. Choose it again and confirm.' : 'Your editor identity could not be confirmed, so the workbook was discarded and nothing was published.'), { discard: true }); }
same(); job.authorized = true; UP.set({ phase: 'uploading', step: 0 });
if (job.accepted.length && !job.acceptDiff) throw new Error('The checks differ; tick the confirmation to publish this workbook with them.');
if (job.x.otherMonth && !job.acceptMonth) throw new Error('This workbook is for another month than the dashboard shows; tick the confirmation to publish it.');
const lock = db.doc('dash/publish');
if (typeof lock.acquire !== 'function') throw new Error('this dashboard cannot lock publication here, so two editors could publish at once; nothing was changed');
const lease = async () => !!(await lock.acquire({ holder: job.rev, ttlMs: 120000 })).acquired;
if (!(await lease())) throw new Error('another editor is publishing right now; nothing was changed. Try again in a minute');
let shownNow = null; try { const pd = dash.data('period'); shownNow = pd.status === 'ok' && pd.data[0] ? pd.data[0].first.slice(0, 7) : null; } catch { shownNow = null; }
const need = shownNow === null ? 'unknown' : shownNow !== job.x.month ? shownNow : null;
if (need && !(job.acceptMonth && job.x.otherMonth === need)) {
job.x.otherMonth = need; UP.acceptMonth = false;
throw new Error(need === 'unknown' ? 'the month the dashboard shows could not be read; confirm the month below and press Replace again'
: 'the dashboard now shows another month than when this workbook was read; confirm below and press Replace again'); }
const ids = Object.keys(UP.COLS);
const pubCol = 'pub_' + job.rev;
for (const id of ids) { if (!job.files[id]) { const text = UP.csv(job.x[id].map((r) => ({ ...r, [pubCol]: job.rev })), [...UP.COLS[id], pubCol]); const blob = new Blob([text], { type: 'text/csv' }); const up = await assets.upload(blob, { type: 'text/csv' }); same();
if (up && up.sizeBytes != null && up.sizeBytes !== blob.size) throw new Error(`the store kept ${id}.csv at a different size`);
job.files[id] = up.id; job.csv[id] = text; } UP.set({ step: Object.keys(job.files).length }); }
const first = job.x.daily[0].date, last = job.x.daily[job.x.daily.length - 1].date, mon = new Date(first + 'T00:00:00Z').toLocaleString('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' });
const period = `${+first.slice(8)}–${+last.slice(8)} ${mon}`, at = new Date().toISOString(), done = job.written, by = 'Upload sheets: ' + job.fileName;
const acc = job.accepted.length ? ` Published with ${job.accepted.length} differing check${job.accepted.length > 1 ? 's' : ''}, reviewed by the editor: `
+ job.accepted.map((c) => `${c.check} (${c.note || 'differs by ' + (c.rebuilt - c.register)})`).join('; ') + '.' : '';
const hadSnap = !!job.before, before = job.before = job.before || {};
for (const id of ids) if (!(id in before)) { const snap = await db.doc('datasets/' + id).get(); const d = snap && (typeof snap.data === 'function' ? snap.data() : snap);
before[id] = d ? { source: d.source, description: d.description, updated: d.updated } : null; }
const bodyOf = (s) => (s && (typeof s.data === 'function' ? s.data() : s)) || null;
if (job.auditBefore === undefined) job.auditBefore = JSON.stringify(bodyOf(await db.doc('dash/publication').get()));
const want = Object.fromEntries(ids.map((id) => [id, { url: '/_blob/' + job.files[id], by, pub: job.rev, description: UP.DESC[id] + ' ' + period + '.' + acc }]));
same();
const read1 = async (id) => { const d = bodyOf(await db.doc('datasets/' + id).get());
return d && d.source ? { url: d.source.url, by: d.updated && d.updated.by, pub: d.updated && d.updated.pub, description: d.description, title: d.title } : null; };
const current = async () => { const now = {}; for (const id of ids) now[id] = await read1(id); return now; };
const pointsHere = (now, id) => !!now[id] && now[id].url === '/_blob/' + job.files[id];
const isNew = (now, id) => pointsHere(now, id) && now[id].by === want[id].by && now[id].pub === want[id].pub && now[id].description === want[id].description
&& (!UP.TITLE[id] || before[id] || now[id].title === UP.TITLE[id]);
const norm = (t) => String(t).replace(/^﻿/, '').replace(/\r\n/g, '\n').replace(/\n+$/, '');
const asBefore = (n, b) => (!b ? !n : !!n && n.url === (b.source && b.source.url) && (n.pub || null) === ((b.updated && b.updated.pub) || null) && n.description === b.description);
if (hadSnap) { const now0 = await current(), other = ids.filter((id) => !asBefore(now0[id], before[id]) && !pointsHere(now0, id));
if (other.length) { UP.job = null; UP.result = null; UP.checkResults = null;
const err = new Error(`another publication was made after this Replace began (${other.join(', ')} changed). This attempt changed nothing; choose the workbook again to publish it`); err.superseded = true; throw err; } }
let lost = false; job.verified = 0;
try {
for (const id of ids) { if (done.includes(id)) continue;
if (!(await lease())) { lost = true; throw new Error('another editor took over publishing; this page stopped and changed nothing more'); }
{ const n = await read1(id); if (!asBefore(n, before[id]) && !pointsHere({ [id]: n }, id)) { const err = new Error(`another publication was made while this page was publishing (${id} changed); it stopped and wrote nothing more`); err.superseded = true; err.stopAll = true; throw err; } }
const rec = { source: { kind: 'file', url: want[id].url, name: id + '.csv', format: 'csv' }, description: want[id].description, updated: { at, by, pub: job.rev } };
if (before[id]) await db.doc('datasets/' + id).update(rec); else await db.doc('datasets/' + id).set({ title: UP.TITLE[id] || id, ...rec });
done.push(id); }
const now = await current(), off = ids.filter((id) => !isNew(now, id));
if (off.length) throw new Error(`the store did not confirm ${off.join(', ')} with this publication's file, revision and description`);
for (const id of ids) { let res = null; try { res = await fetch('/_blob/' + job.files[id]); } catch { res = null; }
if (res && (res.status === 404 || res.status === 410)) throw new Error(`the published ${id}.csv is missing from the store`);
if (res && res.ok) { if (norm(await res.text()) !== norm(job.csv[id])) throw new Error(`the published ${id}.csv is not this workbook's`); job.verified++; } }
if (!(await lease())) { const err = new Error('another editor is publishing; this page stopped after reading its files back and records no verification'); err.superseded = true; err.stopAll = true; throw err; }
{ const now2 = await current(), gone = ids.filter((id) => !isNew(now2, id));
if (gone.length) { const err = new Error(`another publication was made while this page was reading its files back (${gone.join(', ')} changed); it wrote nothing more and records no verification`); err.superseded = true; err.stopAll = true; throw err; } }
} catch (e) {
const stateNow = async () => { let now = {}; try { now = await current(); } catch { now = Object.fromEntries(ids.map((id) => [id, undefined])); }
return Object.fromEntries(ids.map((id) => [id, now[id] === undefined ? 'could not be read' : asBefore(now[id], before[id]) ? 'previous' : pointsHere(now, id) ? 'this workbook' : 'another publication'])); };
const ended = async (msg) => { job.state = await stateNow(); job.written.splice(0, job.written.length, ...ids.filter((id) => job.state[id] !== 'previous'));
const kinds = new Set(Object.values(job.state)); UP.job = null; UP.result = null; UP.checkResults = null;
const err = new Error(msg + (kinds.has('another publication') && kinds.size > 1 ? '. The dashboard now mixes two publications (a banner says so): publish the workbook again' : '')); err.superseded = true; return err; };
if (e && e.stopAll) throw await ended(e.message);
if (lost || !(await lease().catch(() => false))) {
job.written.splice(0, job.written.length, ...done);
let mix = false; try { const now = await current(); mix = new Set(ids.map((id) => (now[id] && now[id].pub) || '')).size > 1; } catch { mix = true; }
throw new Error(mix ? 'another editor took over publishing, and a write of this page landed after theirs: the dashboard now mixes two publications (a banner says so). Publish the workbook again'
: e.message);
}
let stop = null;
for (const id of ids) {
if (!(await lease().catch(() => false))) { stop = 'lease'; break; }
let n; try { n = await read1(id); } catch { stop = 'read'; break; }
if (!pointsHere({ [id]: n }, id)) { if (asBefore(n, before[id])) continue; stop = 'other'; break; }
const b = before[id];
if (!b) { try { await db.doc('datasets/' + id).delete(); } catch { /* verified below */ } continue; }
if (!b.source) continue;
try { await db.doc('datasets/' + id).update(b); } catch { /* verified below */ } }
if (stop === 'other' || stop === 'lease') { const st0 = await stateNow(); if (stop === 'other' || Object.values(st0).includes('another publication'))
throw await ended('another publication was made while this page was undoing its writes, so it stopped: ' + ids.map((id) => `${id} (${st0[id]})`).join(', ')); }
job.state = await stateNow();
if (Object.values(job.state).includes('another publication')) throw await ended('another publication was made while this page was undoing its writes: ' + ids.map((id) => `${id} (${job.state[id]})`).join(', '));
job.written.splice(0, job.written.length, ...ids.filter((id) => job.state[id] !== 'previous'));
throw e;
}
let titleOk = false; try { const meta = db.doc('dash/meta'), t0 = await meta.get(), d0 = t0 && (typeof t0.data === 'function' ? t0.data() : t0);
if (!d0 || d0.title !== 'Rejection Analysis') await meta.update({ title: 'Rejection Analysis' });
const t1 = await meta.get(), d1 = t1 && (typeof t1.data === 'function' ? t1.data() : t1); titleOk = !!d1 && d1.title === 'Rejection Analysis'; } catch { titleOk = false; }
const check = { files: job.verified === ids.length, records: true, title: titleOk, unread: ids.length - job.verified };
const complete = check.files && check.records && check.title;
let recorded = false, overtaken = null; try { if (await lease()) { const pubDoc = db.doc('dash/publication'), rec = { pub: job.rev, at, by, period, tables: ids, files_read_back: job.verified, tables_count: ids.length,
records_read_back: true, title_read_back: titleOk, complete, differing: job.accepted.map((c) => c.check) };
const d0 = bodyOf(await pubDoc.get()), nowA = await current(), goneA = ids.filter((id) => !isNew(nowA, id));
if (goneA.length) overtaken = goneA; else if (JSON.stringify(d0) !== job.auditBefore && !(d0 && d0.pub === job.rev)) overtaken = ['the publication record'];
else { if (d0) await pubDoc.update(rec); else await pubDoc.set(rec);
const d1 = bodyOf(await pubDoc.get()); recorded = !!d1 && Object.keys(rec).every((k) => JSON.stringify(d1[k]) === JSON.stringify(rec[k]));
const nowB = await current(), goneB = ids.filter((id) => !isNew(nowB, id)); if (goneB.length) { overtaken = goneB; recorded = false; } } } else overtaken = ['the publishing lease']; } catch { recorded = false; }
if (overtaken) { UP.job = null; UP.result = null; UP.applying = false; UP.saveOutcome(job, 'superseded', false); UP.set({ phase: 'superseded', error: `another publication was made before this page could record its check (${overtaken.join(', ')}); this publication is not verified` }); return; }
UP.job = null; UP.result = null; UP.published = { fileName: job.fileName, differing: job.accepted.length };
UP.receipt = { pub: job.rev, period, at, fileName: job.fileName }; UP.saveOutcome(job, 'published', complete && recorded, at);
UP.applying = false; UP.set({ phase: 'done', recovery: null, period, checkResults: job.checks, verified: complete && recorded, check: { ...check, recorded }, tables: ids.length, receiptNow: null });
UP.checkNow();
} catch (e) {
const some = job.written.length; UP.applying = false;
if (e && e.discard) { UP.discard(e.message, some); return; }
const ph = e && e.superseded ? 'superseded' : some ? 'partial' : 'failed'; if (job.authorized) UP.saveOutcome(job, ph, false);
UP.set({ phase: ph, error: (e && (e.message || e.code)) || String(e), state: job.state || null });
} finally { if (UP.applying) { UP.applying = false; UP.set({}); } UP.land(); UP.set({}); }
};

dash.draw('uploadStatus', (el) => {
const fmt = d3.format(','), msg = (cls, text) => { const p = document.createElement('p'); p.className = 'rj-up-msg ' + cls; p.textContent = text; return p; };
const box = document.createElement('div'); box.className = 'rj-up';
if (UP.masked()) { const see = 'A verified editor can check the publication outcome in Data & KPIs (Publication read-back).';
box.append(msg('', UP.denied !== UP.visit ? 'Checking editor…' : UP.applying ? 'Your editor or edit permission could not be confirmed, so nothing of the workbook is shown. A Replace already running continues; its outcome is not shown here. ' + see
: UP.replaced() ? 'Your editor or edit permission could not be confirmed, so the outcome of this Replace is not shown here. ' + see
: 'Your editor or edit permission could not be confirmed, so nothing of the workbook is shown. Open this dialog again to check.')); el.replaceChildren(box); return; }
if (UP.phase === 'reading') box.append(msg('', `Reading ${UP.fileName}… a large workbook takes a few seconds.`));
else if (UP.phase === 'error') { box.append(msg('bad', 'Not read: ' + UP.error + (UP.recovery ? '' : ' Nothing was changed.'))); if (UP.recovery) box.append(msg('warn', UP.recovery)); }
else if (UP.phase === 'verifying') box.append(msg('', 'Checking editor…'));
else if (UP.phase === 'authorizing') box.append(msg('', 'Checking editor and permission…'));
else if (UP.phase === 'checked' || UP.phase === 'differs' || UP.phase === 'uploading' || UP.phase === 'partial' || UP.phase === 'failed') {
const x = UP.result, first = x.daily[0].date, last = x.daily[x.daily.length - 1].date;
const mon = new Date(first + 'T00:00:00Z').toLocaleString('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' });
const ruled = window.RJCRRULE(x.daily, x.model_daily), s = (k) => ruled.reduce((t, r) => t + (+r[k] || 0), 0), g = s('gdc_production'), m = s('mshop_production');
const mtd = Object.fromEntries(window.RJMTD(x.daily, x.model_daily).map((r) => [r.dept, r])), rt = (d) => RJ.rateText(mtd[d]);
const prod = (r) => +r.gdc_production > 0 || +r.mshop_production > 0, booked = (r) => ['cr', 'mr', 'cram', 'warm_up', 'machine_setting'].some((k) => +r[k] > 0);
const prodDays = x.daily.filter(prod).length, rejOnly = x.daily.filter((r) => !prod(r) && booked(r)).length;
box.append(msg('', `${UP.fileName}: ${mon}, days ${+first.slice(8)}–${+last.slice(8)}: ${prodDays} with production${rejOnly ? `, ${rejOnly} with rejects but no production` : ''}; ${fmt(x.model_stage.filter((r) => r.stage === 'GDC (CR)').length)} models.`));
{ const dm = (d) => d3.utcFormat('%-d %b')(new Date(d + 'T00:00:00Z')), notes = [], pre = x.prefilled || [];
box.append(msg('', `Reported through ${dm(last)} · Rej. Trends dated through ${x.registerLast ? dm(x.registerLast) : '—'} · last activity ${x.lastActive ? dm(x.lastActive) : 'none'}.`));
if (pre.length) notes.push(`Rej. Trends rows for ${RJ.range(pre)} hold only formula results of 0 (pre-filled, not yet reported); they are not included and certify nothing.`);
if (x.registerLast && x.registerLast > last && (x.emptyAfter || []).length) notes.push(`Rej. Trends is dated through ${dm(x.registerLast)}; its rows after ${dm(last)} have nothing entered and are not included.`);
if (x.lastActive && x.lastActive < last) notes.push(`Last day with production, rejects or rework: ${dm(x.lastActive)}; the register rows after it have only zeros or blanks.`);
if (notes.length) box.append(msg('warn', notes.join(' '))); }
const grid = document.createElement('div'); grid.className = 'rj-up-grid';
for (const [label, value] of [['GDC production', fmt(g)], ['CR', rt('CR')], ['MR', rt('MR')], ['CRAM', rt('CRAM')],
['Overall', rt('Overall')], ['Rework operations', fmt(x.rework_daily.reduce((t, r) => t + +r.qty, 0))]]) {
const d = document.createElement('div'), a = document.createElement('span'), b = document.createElement('b'); a.textContent = label; b.textContent = value; d.append(a, b); grid.append(d); }
box.append(grid);
const ul = document.createElement('ul'); ul.className = 'rj-up-checks';
for (const c of UP.checkResults || []) { const li = document.createElement('li'), a = document.createElement('span'), b = document.createElement('span');
a.textContent = c.check; b.className = c.ok && !c.unconfirmed ? 'pass' : 'differs';
b.textContent = !c.ok ? 'Differs: ' + (c.note || `by ${fmt(c.rebuilt - c.register)}`) : c.unconfirmed ? 'Unconfirmed: ' + c.note : '✓ agrees'; li.append(a, b); ul.append(li); }
box.append(ul);
const bad = (UP.checkResults || []).filter((c) => !c.ok).length, unc = (UP.checkResults || []).filter((c) => c.ok && c.unconfirmed).length;
box.append(msg(bad || unc ? 'warn' : 'ok', bad ? `${bad} check${bad > 1 ? 's differ' : ' differs'} (shown above). Publish only if these differences are understood; they stay visible under Data & KPIs, and the published descriptions name them.`
: unc ? `No check differs, but ${unc} cannot be confirmed because register cells are blank (named above). The dashboard shows those days as unknown.`
: 'Every check agrees with the register. Replace to show this workbook on the dashboard for everyone.'));
if (bad && UP.phase === 'differs') { const lab = document.createElement('label'); lab.className = 'rj-up-accept'; const cb = document.createElement('input'); cb.type = 'checkbox'; cb.id = 'upload-accept-diff'; cb.checked = !!UP.acceptDiff;
const t = document.createElement('span'); t.textContent = `I have reviewed the ${bad} difference${bad > 1 ? 's' : ''}; publish this workbook with ${bad > 1 ? 'them' : 'it'}.`; lab.append(cb, t); box.append(lab); }
if (x.otherMonth && ['checked', 'differs', 'failed', 'partial'].includes(UP.phase)) {
const mn = (k) => new Date(k + '-01T00:00:00Z').toLocaleString('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' });
box.append(msg('warn', x.otherMonth === 'unknown' ? `This workbook is for ${mn(x.month)}; the month the dashboard shows could not be read.` : `This workbook is for ${mn(x.month)}; the dashboard now shows ${mn(x.otherMonth)}.`));
const lab = document.createElement('label'); lab.className = 'rj-up-accept'; const cb = document.createElement('input'); cb.type = 'checkbox'; cb.id = 'upload-accept-month'; cb.checked = !!UP.acceptMonth;
const t = document.createElement('span'); t.textContent = x.otherMonth === 'unknown' ? `Publish ${mn(x.month)}.` : `Publish ${mn(x.month)} in place of ${mn(x.otherMonth)}.`; lab.append(cb, t); box.append(lab); }
if (UP.phase === 'uploading') box.append(msg('', `Uploading… ${UP.step || 0} of ${Object.keys(UP.COLS).length} tables.`));
if (UP.phase === 'failed') box.append(msg('bad', 'Not saved: ' + UP.error + '. The dashboard still shows the previous data. Press Replace to try again.'));
if (UP.phase === 'partial') box.append(msg('bad', `Not all tables are as before: ${((UP.job && UP.job.written) || []).map((id) => `${id} (${(UP.state && UP.state[id]) || 'this workbook'})`).join(', ')}. ${UP.error}. Press Replace again to finish; the uploaded files are reused.`));
} else if (UP.phase === 'superseded') box.append(msg('bad', 'Stopped: ' + UP.error + '.'));
else if (UP.phase === 'idle' && UP.outcome && UP.outcomeVisit === UP.visit) { const O = UP.outcome, n = UP.receiptNow && UP.receiptNow.of === O.pub ? UP.receiptNow : { state: 'checking' },
t = (iso) => (iso ? new Date(iso).toLocaleString('en-GB', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' }) : '');
const head = ({ published: `Your last Replace: published ${O.period} from ${O.file} at ${t(O.at)} (publication ${O.attempt}${O.verified ? '' : ', not fully verified'}).`,
superseded: `Your last Replace stopped at ${t(O.at)}: ${O.file} (${O.period}) was overtaken by another publication before its check was recorded, so it is not verified (attempt ${O.attempt}).`,
partial: `Your last Replace was interrupted at ${t(O.at)}: ${O.file} (${O.period}) left some tables switched (attempt ${O.attempt}). Choose the same workbook and press Replace to finish, or check Data & KPIs.`,
failed: `Your last Replace did not publish: ${O.file} (${O.period}) at ${t(O.at)}; the dashboard kept the previous data (attempt ${O.attempt}).` })[O.disposition] || `Your last Replace: ${O.file} (${O.period}), attempt ${O.attempt}.`;
box.append(msg(O.disposition === 'published' && n.state === 'current' ? 'ok' : 'warn', head + (O.disposition === 'failed' ? '' : ' ' + UP.nowText(n)))); }
else if (UP.phase === 'done') { const R = UP.receipt || {}, n = UP.receiptNow && UP.receiptNow.of === R.pub ? UP.receiptNow : { state: 'checking' }, t = (iso) => (iso ? new Date(iso).toLocaleString('en-GB', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' }) : '');
box.append(msg(n.state === 'current' ? 'ok' : 'warn', `Published ${R.period || UP.period} from ${R.fileName || 'the workbook'} at ${t(R.at)} (publication ${R.pub || '—'}). ` + UP.nowText(n)));
box.append(msg(UP.verified ? 'ok' : 'bad', 'At publication: '
+ (UP.verified ? 'every file, record and the title were read back and matched; the check is recorded for readers.'
: 'not fully verified: ' + [UP.check && !UP.check.files ? `${UP.check.unread} file${UP.check.unread === 1 ? '' : 's'} could not be read back` : '', UP.check && !UP.check.title ? 'the title could not be confirmed' : '',
UP.check && !UP.check.recorded ? 'the check could not be recorded' : ''].filter(Boolean).join('; ') + '. Readers see this under Data & KPIs.'))); }
el.replaceChildren(box);
});

(async () => {
const show = async () => { try { const [user, assets] = await Promise.all([claude.use('user'), claude.use('assets')]); return !!(assets && user && (await user.canEdit())); } catch { return false; } };
const mine = [...document.querySelectorAll('#upload-sheets')], state = UP;
if (window.claude?.use && (await show()) && window.RJUP === state) { mine.forEach((b) => { if (b.isConnected) b.hidden = false; }); UP.restoreOutcome(); }
})();
document.querySelectorAll('#upload-sheets').forEach((b) => b.addEventListener('click', () => {
const visit = UP.visit = (UP.visit || 0) + 1; UP.okVisit = null;
if (!UP.busy()) { UP.okVisit = visit; UP.set({}); }
else if (UP.result && !UP.applying && UP.phase !== 'reading' && !['done', 'superseded'].includes(UP.phase)) { const x = UP.result, back = UP.phase === 'verifying' ? (UP.verifyBack || 'checked') : UP.phase; UP.verifyBack = back; UP.set({ phase: 'verifying' });
Promise.all([UP.whoami(), UP.mayEdit()]).then(([now, ok]) => { if (UP.result !== x || UP.phase !== 'verifying' || UP.visit !== visit) return;
if (!now || now !== x.readBy || !ok) UP.discard(!ok && now === x.readBy ? 'Your edit permission could not be confirmed, so the workbook was discarded. Nothing was published.' : 'The editor changed since this workbook was checked, so it was discarded. Choose it again.');
else { UP.okVisit = visit; UP.set({ phase: back }); } }); }
else { const sel = UP.sel; UP.set({});
Promise.all([UP.whoami(), UP.mayEdit()]).then(([now, ok]) => { if (UP.visit !== visit) return;
const by = UP.job ? UP.job.x.readBy : UP.readBy;
if (now && ok && (!by || now === by)) { UP.okVisit = visit; UP.set({}); if (UP.phase === 'done' && UP.receipt) UP.checkNow(); return; }
if (!UP.applying && !UP.replaced() && UP.sel === sel) { UP.discard('Your editor or edit permission could not be confirmed, so the workbook was discarded. Choose it again.'); UP.okVisit = visit; return; }
UP.denied = visit; UP.set({}); }); }
if (UP.outcome) { const O = UP.outcome; Promise.all([UP.whoami(), UP.mayEdit()]).then(([now, ok]) => { if (UP.visit !== visit || UP.outcome !== O) return;
if (now && ok && now === O.by) { UP.outcomeVisit = visit; if (UP.phase === 'idle' && O.disposition !== 'failed') UP.checkNow(O); else UP.set({}); } }); }
document.querySelectorAll('#upload-dialog').forEach((d) => { if (!UP.unseen && (UP.phase === 'done' || UP.phase === 'error')) UP.set({ phase: 'idle', discarded: false, recovery: null }); d.showModal ? d.showModal() : (d.open = true); }); }));
document.querySelectorAll('#upload-dialog').forEach((d) => d.addEventListener('close', () => { if (UP.shown()) UP.unseen = false; UP.visit = (UP.visit || 0) + 1; UP.set({}); }));
document.querySelectorAll('#upload-file').forEach((inp) => inp.addEventListener('change', () => { const f = inp.files && inp.files[0]; if (f) { UP.read(f); inp.value = ''; } }));
document.querySelectorAll('#upload-apply').forEach((b) => b.addEventListener('click', () => UP.apply()));
RJ.on(document, 'change', 'uploadAccept', (e) => { if (e.target && e.target.id === 'upload-accept-diff') UP.set({ acceptDiff: !!e.target.checked });
if (e.target && e.target.id === 'upload-accept-month') UP.set({ acceptMonth: !!e.target.checked }); });
};
m.rjFn['rj-3'].call(window);
(m.rjParts = m.rjParts || []).push('rj-3:238e233f');
}
