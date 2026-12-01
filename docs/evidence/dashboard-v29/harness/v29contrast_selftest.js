// Self-test of harness/v29contrast.js (Astra's review of v28): three controls the audit must FAIL, and one it must pass.
//  X1 a filled bar the same colour as its card (1:1)   X2 grey text on a black-to-white gradient (passes at both ends, vanishes mid-way)
//  X3 a light dashed reference line (#8a90a0 on #f6f7f9, 2.98:1)   X0 the same page with all three fixed: must pass.
// Usage: node v29contrast_selftest.js <harness dir> <work dir>
const fs = require('fs'), path = require('path'), { execFileSync } = require('child_process');
const [harness, work] = process.argv.slice(2); fs.mkdirSync(work, { recursive: true });
const page = (bar, grad, line) => `<!doctype html><html><head><meta charset="utf-8"><style>body{margin:0;background:#fff;font:14px sans-serif} .rj{padding:16px} .card{background:#f6f7f9;padding:12px}</style></head><body><div class="rj">
<div class="card"><svg width="300" height="60"><rect x="10" y="10" width="200" height="20" style="fill:${bar}"></rect><line x1="150" x2="150" y1="0" y2="60" style="stroke:${line};stroke-width:1px" stroke-dasharray="4 3"></line></svg></div>
<div style="background:linear-gradient(90deg,#000 0%,#fff 100%);padding:12px"><span style="color:${grad}">Gradient label</span></div></div></body></html>`;
const run = (name, html) => { const f = path.join(work, name + '.html'); fs.writeFileSync(f, html); return JSON.parse(execFileSync('node', [path.join(harness, 'v29contrast.js'), f, '--widths', '1366'], { encoding: 'utf8' })); };
const bad = run('bad', page('#f6f7f9', '#777777', '#8a90a0')), good = run('good', page('#1f4e8c', '#777777', '#5b6170').replace('linear-gradient(90deg,#000 0%,#fff 100%)', '#ffffff').replace('color:#777777', 'color:#333333'));
const out = { X1: bad.marks.some((m) => m.fill && /246, 247, 249/.test(m.fill)), X2: bad.text.some((x) => /Gradient label/.test(x.text)), X3: bad.marks.some((m) => m.stroke && /138, 144, 160/.test(m.stroke)), X0: good.all, badAll: bad.all };
out.all = out.X1 && out.X2 && out.X3 && out.X0 && out.badAll === false; console.log(JSON.stringify(out));
