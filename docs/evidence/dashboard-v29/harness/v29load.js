// Dashboard v29: the page split into files (index.html, rj.<hash>.css, rj-<n>.<hash>.js) and its load check, on a SYNTHETIC page.
// Usage: node v29load.js <tables dir with the built files> <work dir> <harness dir> <blob dir>
// L1 every part present: no load warning; the page draws (the die-wise table has rows; no page errors).
// L2 one script part missing (rj-3): a warning at the top names "rj-3", is visible, has role="alert", and its text meets 4.5:1.
// L3 the stylesheet missing: the warning names "css-1".
// L4 index.html names a file the store does not hold (a stale hash): treated as missing and named (the type drops such a <script src>).
// L5 at 360 px the warning is visible and the page does not scroll sideways.
// L6 every part the page names is in the folder and its name carries its own SHA-256 (first 8 hex digits), so a page always loads the
//    files it was built with; MANIFEST.json lists them with their full hashes.
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const crypto = require('crypto'); const { execFileSync } = require('child_process');
const [,, tables, work, harness, blobs] = process.argv;
const build = (tag, drop = [], rename = null) => { const dir = path.join(work, tag); fs.rmSync(dir, { recursive: true, force: true }); fs.mkdirSync(dir, { recursive: true });
  for (const f of fs.readdirSync(tables)) if (!drop.some((d) => f.startsWith(d)) && /\.(csv|html|js|css)$/.test(f)) fs.copyFileSync(path.join(tables, f), path.join(dir, f));
  if (rename) { const idx = path.join(dir, 'index.html'); fs.writeFileSync(idx, fs.readFileSync(idx, 'utf8').replace(rename[0], rename[1])); }
  const html = path.join(harness, `v29load_${tag}.html`); execFileSync('python3', ['-I', path.join(harness, 'build.py'), dir, html, blobs]); return 'file://' + html; };
(async () => {
  const b = await chromium.launch(); const out = {}; const errs = {};
  const read = async (url, w = 1366) => { const p = await b.newPage({ viewport: { width: w, height: 900 } }); const e = []; p.on('pageerror', (x) => e.push(x.message)); await p.goto(url); await p.waitForTimeout(500);
    const r = await p.evaluate(() => { const n = document.getElementById('rj-loadfail'); const cs = n && getComputedStyle(n);
      const rgb = (c) => c.match(/\d+(\.\d+)?/g).slice(0, 3).map(Number), lum = (c) => { const f = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }; return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2]); };
      const ratio = n ? (() => { const a = lum(rgb(cs.color)), c = lum(rgb(cs.backgroundColor)); return (Math.max(a, c) + 0.05) / (Math.min(a, c) + 0.05); })() : null;
      return { warn: n ? n.textContent : null, role: n && n.getAttribute('role'), visible: !!n && n.offsetHeight > 0, ratio, sw: document.documentElement.scrollWidth, parts: window.RJ_PARTS || [] }; });
    if (w === 1366) { await p.click('.rj-tab[data-tab="machines"]').catch(() => {}); await p.waitForTimeout(300); r.dieRows = await p.evaluate(() => document.querySelectorAll('#die-table tbody tr').length); }
    await p.close(); return { ...r, errs: e }; };
  const names = fs.readdirSync(tables).filter((f) => /^rj.*\.(js|css)$/.test(f)), idx = fs.readFileSync(path.join(tables, 'index.html'), 'utf8');
  out.L1 = await read(build('all'));
  out.L2 = await read(build('noscript', ['rj-3.']));
  out.L3 = await read(build('nocss', ['rj.']));
  const js1 = names.find((f) => f.startsWith('rj-1.')); out.L4 = await read(build('stale', [], [js1, js1.replace(/\.([0-9a-f]{8})\.js$/, '.00000000.js')]));
  out.L5 = await read(build('noscript', ['rj-3.']), 360);
  const man = JSON.parse(fs.readFileSync(path.join(tables, 'MANIFEST.json'), 'utf8'));
  out.L6 = names.map((f) => { const t = fs.readFileSync(path.join(tables, f), 'utf8'), h = crypto.createHash('sha256').update(t).digest('hex'); const m = man.files.find((x) => x.name === f);
    return { f, named: idx.includes(f), hashOk: f.includes('.' + h.slice(0, 8) + '.'), manifest: !!m && m.sha256 === h }; });
  out.ok = { L1: out.L1.warn === null && out.L1.dieRows > 1 && !out.L1.errs.length && out.L1.parts.length === 5,
    L2: /rj-3/.test(out.L2.warn || '') && !/rj-1|rj-2|css-1/.test(out.L2.warn) && out.L2.visible && out.L2.role === 'alert' && out.L2.ratio >= 4.5,
    L3: /css-1/.test(out.L3.warn || '') && out.L3.visible, L4: /rj-1/.test(out.L4.warn || ''), L5: out.L5.visible && out.L5.sw <= 360,
    L6: out.L6.length === 6 && out.L6.every((x) => x.named && x.hashOk && x.manifest) && man.files.some((x) => x.name === 'index.html') };
  out.all = Object.values(out.ok).every(Boolean); console.log(JSON.stringify(out, null, 1)); await b.close();
})();
