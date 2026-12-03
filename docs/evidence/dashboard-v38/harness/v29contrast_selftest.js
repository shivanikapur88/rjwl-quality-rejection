// Self-test of harness/v29contrast.js (Astra's review of v28): three controls the audit must FAIL, and one it must pass.
//  X1 a filled bar the same colour as its card (1:1)   X2 grey text on a black-to-white gradient (passes at both ends, vanishes mid-way)
//  X3 a light dashed reference line (#8a90a0 on #f6f7f9, 2.98:1)   X0 the same page with all three fixed: must pass.
//  v29 (mutation check): X2's grey is #767676, which passes at BOTH ends of the gradient (4.62:1 on black, 4.54:1 on white) and fails only
//  mid-way, so an audit that measures gradients at their stops alone misses it; X4 a page whose ONLY fault is the 1:1 bar: its overall
//  result must be a failure (chart marks count toward the result); X5 visible text marked aria-hidden (#9aa0aa on white, 2.6:1) must be
//  measured and fail: it is hidden from screen readers only, not from the eye.
// Usage: node v29contrast_selftest.js <harness dir> <work dir>
const fs = require('fs'), path = require('path'), { execFileSync } = require('child_process');
const [harness, work] = process.argv.slice(2); fs.mkdirSync(work, { recursive: true });
const page = (bar, grad, line) => `<!doctype html><html><head><meta charset="utf-8"><style>body{margin:0;background:#fff;font:14px sans-serif} .rj{padding:16px} .card{background:#f6f7f9;padding:12px}</style></head><body><div class="rj">
<div class="card"><svg width="300" height="60"><rect x="10" y="10" width="200" height="20" style="fill:${bar}"></rect><line x1="150" x2="150" y1="0" y2="60" style="stroke:${line};stroke-width:1px" stroke-dasharray="4 3"></line></svg></div>
<div style="background:linear-gradient(90deg,#000 0%,#fff 100%);padding:12px"><span style="color:${grad}">Gradient label</span></div></div></body></html>`;
const run = (name, html) => { const f = path.join(work, name + '.html'); fs.writeFileSync(f, html); return JSON.parse(execFileSync('node', [path.join(harness, 'v29contrast.js'), f, '--widths', '1366'], { encoding: 'utf8' })); };
const bad = run('bad', page('#f6f7f9', '#767676', '#8a90a0')), good = run('good', page('#1f4e8c', '#767676', '#5b6170').replace('linear-gradient(90deg,#000 0%,#fff 100%)', '#ffffff').replace('color:#767676', 'color:#333333'));
const hid = run('ariahidden', page('#1f4e8c', '#333333', '#5b6170').replace('linear-gradient(90deg,#000 0%,#fff 100%)', '#ffffff').replace('</div></body>', '<p aria-hidden="true" style="color:#9aa0aa">12</p></div></body>'));
const marksOnly = run('marksonly', page('#f6f7f9', '#333333', '#5b6170').replace('linear-gradient(90deg,#000 0%,#fff 100%)', '#ffffff'));
const out = { X1: bad.marks.some((m) => m.fill && /246, 247, 249/.test(m.fill)), X2: bad.text.some((x) => /Gradient label/.test(x.text)), X3: bad.marks.some((m) => m.stroke && /138, 144, 160/.test(m.stroke)), X0: good.all, badAll: bad.all, X4: marksOnly.all === false && !marksOnly.text.length && marksOnly.marks.length > 0, X5: hid.text.some((x) => x.text === '12') && hid.all === false };
out.all = out.X1 && out.X2 && out.X3 && out.X0 && out.badAll === false && out.X4 && out.X5; console.log(JSON.stringify(out));
