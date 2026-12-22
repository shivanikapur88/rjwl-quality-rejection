// Writes docs/register/hindi_review.csv: every English sentence of the register screens with its Hindi, for a Hindi-speaking
// reviewer at the plant (B3, tablet trial). Columns: id, english, hindi, reviewer_ok (blank), reviewer_hindi (blank), comment (blank).
// The reviewer fills the last three; corrections go back into src/Quality.Api/wwwroot/register/b14/i18n.js.
// Run: node tools/register/hindi_review.js [out.csv]
'use strict';
const fs = require('fs'), path = require('path'), vm = require('vm');
const root = path.join(__dirname, '..', '..');
const src = fs.readFileSync(path.join(root, 'src', 'Quality.Api', 'wwwroot', 'register', 'b14', 'i18n.js'), 'utf8');
// read the HI table itself (not the patterns): the object literal between "const HI = {" and the matching "};"
const start = src.indexOf('const HI = {'), end = src.indexOf('\n  };', start);
const sandbox = {}; vm.createContext(sandbox);
const HI = vm.runInContext('(' + src.slice(start + 'const HI = '.length, end + 4).replace(/;\s*$/, '') + ')', sandbox);
const q = s => '"' + String(s).replace(/"/g, '""') + '"';
const rows = Object.entries(HI).sort(([a], [b]) => a.localeCompare(b, 'en'));
// Stable across insertions, reordering and Hindi corrections. Preserve the English
// sentence for matching older numeric reviewer feedback against the original sheet.
const key = en => 'HI-' + require('node:crypto').createHash('sha256').update(en).digest('hex').slice(0, 16);
if (new Set(rows.map(([en]) => key(en))).size !== rows.length) throw Error('Review ID collision');
const out = ['id,english,hindi,reviewer_ok,reviewer_hindi,comment', ...rows.map(([en, hi]) => [key(en), q(en), q(hi), '', '', ''].join(','))].join('\r\n') + '\r\n';
const file = process.argv[2] || path.join(root, 'docs', 'register', 'hindi_review.csv');
fs.mkdirSync(path.dirname(file), { recursive: true });
fs.writeFileSync(file, '﻿' + out);   // BOM so Excel opens the Devanagari correctly
console.log(`${rows.length} sentences written to ${path.relative(root, file)}`);
