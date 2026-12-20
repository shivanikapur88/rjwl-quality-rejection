// Check the five synthetic exports from RegisterSheetsTests through v39 Upload sheets and its mock store.
'use strict';
const fs = require('node:fs'), path = require('node:path'), { execFileSync } = require('node:child_process');
const [page, folder] = process.argv.slice(2);
if (!folder || !page) throw Error('Usage: node worked_wheel.js <synthetic dashboard page.html> <worked export folder>');
for (const [name, stage, day] of [['accepted0', null, 0], ['PT1', 'PT', 1], ['PT2', 'PT', 2], ['FI1', 'final', 1], ['FI2', 'final', 2]]) {
  const days = {};
  for (const d of [1, 2]) days['2031-05-0' + d] = { gdc_production: 100, mshop_production: 100,
    cr: 0, mr: 0, cram: Number(d === day), warm_up: 0, machine_setting: 0 };
  const expected = path.join(folder, name + '.expected.json');
  fs.writeFileSync(expected, JSON.stringify({ days, wheel: { date: stage ? `2031-05-0${day}` : null, stage: stage && 'CRAM found at ' + stage, overall: stage ? '0.50%' : '0.00%' } }));
  const raw = execFileSync(process.execPath, [path.join(__dirname, 'dashboard_upload.js'), page, path.join(folder, name + '.xlsx'), expected], { encoding: 'utf8' });
  fs.writeFileSync(path.join(folder, name + '.result.json'), raw);
  const result = JSON.parse(raw);
  if (!result.all) throw Error(name + ': ' + JSON.stringify({ checks: result.ok, observed: result.wheel, error: result.read.error }));
  console.log('PASS ' + name + ' · ' + result.wheel.overall + ' overall · 2 PT welding operations · 6 datasets written');
}
