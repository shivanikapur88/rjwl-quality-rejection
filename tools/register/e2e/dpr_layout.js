// R128 (WS5): which DPR layout a workbook has, before it goes near a dashboard. The published morning dashboard reads the earlier layout only
// (decision 35 is open); it is not changed here. The layout is known when the workbook says it and the first day of the month stands where that
// layout has it; anything else is "unknown" and is not uploaded either.
//   layoutOf(buffer) -> { layout: 'earlier' | 'stage-wise-1' | 'unknown', why }
//   node dpr_layout.js --check DIR     every *.xlsx of DIR has the layout its name ends in (the files of RegisterR128DprLayoutTests)
'use strict';
const { readZip, patchXlsx } = require('./xlsx_patch.js');
const MARK = 'Layout version:', FIRST = { earlier: 41, 'stage-wise-1': 46 };
function layoutOf(buf) {
  const parts = new Map(readZip(buf).map(e => [e.name, e.data])), text = n => (parts.get(n) || Buffer.alloc(0)).toString('utf8');
  const plain = x => x.replace(/<rPh[\s\S]*?<\/rPh>/g, '').match(/<t(?: [^>]*)?>[^<]*/g)?.map(t => t.replace(/^<t[^>]*>/, '')).join('') ?? '';
  const at = [...text('xl/workbook.xml').matchAll(/<sheet [^>]*>/g)].map(m => m[0]).find(m => /name="Rej\. Trends"/.test(m)); if (!at) return { layout: 'unknown', why: 'no "Rej. Trends" sheet' };
  const id = /r:id="([^"]+)"/.exec(at)?.[1], rel = [...text('xl/_rels/workbook.xml.rels').matchAll(/<Relationship [^>]*>/g)].map(m => m[0]).find(m => m.includes(`Id="${id}"`));
  const xml = text('xl/' + (/Target="(?:\/xl\/)?([^"]+)"/.exec(rel || '')?.[1] || '')), strings = [...text('xl/sharedStrings.xml').matchAll(/<si>([\s\S]*?)<\/si>/g)].map(m => plain(m[1]));
  const cell = ref => { const m = new RegExp(`<c r="${ref}"([^>]*?)(?:/>|>([\\s\\S]*?)</c>)`).exec(xml); if (!m || !m[2]) return null; const v = /<v>([^<]*)<\/v>/.exec(m[2])?.[1];
    return /t="s"/.test(m[1]) ? strings[+v] : /t="inlineStr"/.test(m[1]) ? plain(m[2]) : /t="str"/.test(m[1]) ? v : v == null ? null : Number(v); };
  const said = [1, 2, 3, 4, 5, 6, 7, 8].map(r => cell('A' + r)).find(v => typeof v === 'string' && v.startsWith(MARK))?.slice(MARK.length).trim();
  const day = r => { const v = cell('A' + r); return typeof v === 'number' && v > 36000 && v < 60000 && new Date(Date.UTC(1899, 11, 30) + v * 864e5).getUTCDate() === 1; };
  const found = Object.keys(FIRST).filter(k => day(FIRST[k]));
  if (found.length !== 1) return { layout: 'unknown', why: found.length ? 'the month starts on row 41 and on row 46' : 'the first day of the month is not on row 41 or 46' };
  if (said && said !== found[0]) return { layout: 'unknown', why: `it says "${said.slice(0, 40)}", but its first day is on row ${FIRST[found[0]]}` };
  return { layout: found[0], why: said ? 'said by the workbook' : `first day on row ${FIRST[found[0]]}` };
}
module.exports = { layoutOf };
if (require.main === module && process.argv[2] === '--check') {
  const fs = require('fs'), path = require('path'), dir = process.argv[3], files = fs.readdirSync(dir).filter(f => /_(earlier|stage-wise-1)\.xlsx$/.test(f)); let bad = files.length < 8 ? 1 : 0;
  if (bad) console.log(`FAIL only ${files.length} workbooks in ${dir}, 8 expected`);
  for (const f of files) { const want = /_(earlier|stage-wise-1)\.xlsx$/.exec(f)[1], buf = fs.readFileSync(path.join(dir, f)), got = layoutOf(buf); if (got.layout !== want || got.why !== 'said by the workbook') { bad++; console.log(`FAIL ${f}: ${got.layout} (${got.why})`); }
    // the first day taken away: no longer certain, so not uploaded
    if (layoutOf(patchXlsx(buf, 'Rej. Trends', { ['A' + FIRST[want]]: 5 })).layout !== 'unknown') { bad++; console.log(`FAIL ${f}: known without its first day`); } }
  console.log(`${files.length} workbooks, ${bad} failures`); process.exitCode = bad ? 1 : 0;
}
