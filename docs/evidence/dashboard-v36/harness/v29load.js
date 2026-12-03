// Dashboard v29: the page split into files (index.html, rj.<hash>.css, rj-<n>.<hash>.js) and its load check, on a SYNTHETIC page.
// Usage: node v29load.js <tables dir with the built files> <work dir> <harness dir> <blob dir>
// L1 every part present: no load warning; the page draws (the die-wise table has rows; no page errors).
// L2 one script part missing (rj-3): a warning at the top names "rj-3", is visible, has role="alert", and its text meets 4.5:1.
// L3 the stylesheet missing: the warning names "css-1".
// L4 index.html names a file the store does not hold (a stale hash): treated as missing and named (the type drops such a <script src>).
// L5 at 360 px the warning is visible and the page does not scroll sideways.
// L7 (Fable) a script file cut short (half its lines): its last-line registration never runs, so it is named.
// L8 (Fable) a stale file served under the right name (another build's rj-3 code): its registration carries another hash, so it is named.
// L9 (Fable) a part that registers late (the last one, so the order holds): the warning, shown after the first re-check, is removed once
//    every part has arrived.
// Second Fable check (the warning is now the drawing "rjLoad", stored empty; it is "shown" when visible with text):
// L10 a stale stylesheet (its marker carries another build's hash): named as "css-1".
// L11 two script parts swapped in index.html: a warning (the part that could not run, or "ran in the wrong order").
// L12 a part that arrives after the quick re-checks (14 s): the slow re-check (every 10 s) removes the warning.
// L13 rj-1 missing: rj-1 is named as the part that did not load, the later parts that stopped with it are named apart.
// L14 (v30, Astra) a part whose code was changed while its original last-line registration was kept (the "Model average" label altered):
//     the code's SHA-256 (its function's source text) no longer matches, so the part is named; the page shows the warning.
// L9/L12 (v30): the late part is the real file run late (its code and its registration), since the check hashes the code too.
// L15 (v30, live test) the page re-mounted twice in the same window, as the dashboard does when its files change: no warning (the parts of
//     the earlier mounts never count as "wrong order").
// L16 (v30, live test) a re-mount whose rj-3 is missing: rj-3 is named (the earlier mount's registration of rj-3 does not hide it).
// L17 (v30) after two re-mounts at phone width, one tap on a clamped note opens it (a page-level listener is replaced per mount, never
//     added again: two listeners would toggle it twice and leave it shut).
// L6 every part the page names is in the folder and its name carries its own SHA-256 (first 8 hex digits), so a page always loads the
//    files it was built with; MANIFEST.json lists them with their full hashes.
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const crypto = require('crypto'); const { execFileSync } = require('child_process');
const [,, tables, work, harness, blobs] = process.argv;
const build = (tag, drop = [], rename = null, edit = null) => { const dir = path.join(work, tag); fs.rmSync(dir, { recursive: true, force: true }); fs.mkdirSync(dir, { recursive: true });
  for (const f of fs.readdirSync(tables)) if (!drop.some((d) => f.startsWith(d)) && /\.(csv|html|js|css)$/.test(f)) fs.copyFileSync(path.join(tables, f), path.join(dir, f));
  if (rename) { const idx = path.join(dir, 'index.html'); fs.writeFileSync(idx, fs.readFileSync(idx, 'utf8').replace(rename[0], rename[1])); }
  if (edit) { const f = fs.readdirSync(dir).find((x) => x.startsWith(edit[0])); fs.writeFileSync(path.join(dir, f), edit[1](fs.readFileSync(path.join(dir, f), 'utf8'))); }
  const html = path.join(harness, `v29load_${tag}.html`); execFileSync('python3', ['-I', path.join(harness, 'build.py'), dir, html, blobs]); return 'file://' + html; };
(async () => {
  const b = await chromium.launch(); const out = {}; const errs = {};
  const read = async (url, w = 1366) => { const p = await b.newPage({ viewport: { width: w, height: 900 } }); const e = []; p.on('pageerror', (x) => e.push(x.message)); await p.goto(url); await p.waitForTimeout(2200);   // v29: the check warns after its first re-check (1.5 s)
    const r = await p.evaluate(() => { const n0 = document.getElementById('rj-loadfail'), n = n0 && n0.offsetHeight > 0 && n0.textContent.trim() ? n0 : null; const cs = n && getComputedStyle(n);
      const rgb = (c) => c.match(/\d+(\.\d+)?/g).slice(0, 3).map(Number), lum = (c) => { const f = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }; return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2]); };
      const ratio = n ? (() => { const a = lum(rgb(cs.color)), c = lum(rgb(cs.backgroundColor)); return (Math.max(a, c) + 0.05) / (Math.min(a, c) + 0.05); })() : null;
      return { warn: n ? n.textContent : null, role: n && n.getAttribute('role'), visible: !!n && n.offsetHeight > 0, ratio, sw: document.documentElement.scrollWidth, parts: (document.getElementById('rj-parts') || {}).rjParts || [] }; });
    if (w === 1366) { await p.click('.rj-tab[data-tab="machines"]').catch(() => {}); await p.waitForTimeout(300); r.dieRows = await p.evaluate(() => document.querySelectorAll('#die-table tbody tr').length); }
    await p.close(); return { ...r, errs: e }; };
  const names = fs.readdirSync(tables).filter((f) => /^rj.*\.(js|css)$/.test(f)), idx = fs.readFileSync(path.join(tables, 'index.html'), 'utf8');
  out.L1 = await read(build('all'));
  out.L2 = await read(build('noscript', ['rj-3.']));
  out.L3 = await read(build('nocss', ['rj.']));
  const js1 = names.find((f) => f.startsWith('rj-1.')); out.L4 = await read(build('stale', [], [js1, js1.replace(/\.([0-9a-f]{8})\.js$/, '.00000000.js')]));
  out.L5 = await read(build('noscript', ['rj-3.']), 360);
  out.L7 = await read(build('trunc', [], null, ['rj-5.', (s) => { const l = s.split('\n'); return l.slice(0, Math.floor(l.length / 2)).join('\n') + '\n'; }]));
  out.L8 = await read(build('stale', [], null, ['rj-3.', (s) => { const t2 = s.replace(/push\('rj-3:[0-9a-f]{8}'\)/, "push('rj-3:00000000')"); if (t2 === s) throw new Error('L8 anchor not found'); return t2; }]));
  out.L10 = await read(build('stalecss', [], null, ['rj.', (s) => s.replace(/--rj-css-1: "[0-9a-f]{8}"/, '--rj-css-1: "00000000"')]));
  out.L11 = await read(build('swap', [], null, ['index.html', (s) => { const a = s.match(/rj-1\.[0-9a-f]{8}\.js/)[0], c = s.match(/rj-2\.[0-9a-f]{8}\.js/)[0]; return s.replace(a, '__A__').replace(c, a).replace('__A__', c); }]));
  out.L13 = await read(build('norj1', ['rj-1.']));
  out.L14 = await read(build('changedcode', [], null, ['rj-5.', (s) => { const t2 = s.replace('Model average ${', 'Model average 0.0% ${'); if (t2 === s) throw new Error('L14 anchor not found'); return t2; }]));
  // L9: rj-5 missing at first; after the warning appears, its registration arrives. L12: the same, arriving at 14 s
  const shown = (p) => p.evaluate(() => { const n = document.getElementById('rj-loadfail'); return !!n && n.offsetHeight > 0 && !!n.textContent.trim(); });
  const rj5 = fs.readFileSync(path.join(tables, names.find((f) => f.startsWith('rj-5.'))), 'utf8');
  for (const [k, at, wait] of [['L9', 2200, 2000], ['L12', 14000, 11000]]) { const p = await b.newPage({ viewport: { width: 1366, height: 900 } });
    await p.goto(build('late', ['rj-5.'])); await p.waitForTimeout(at); const before = await shown(p);
    await p.addScriptTag({ content: rj5 }); await p.waitForTimeout(wait);
    out[k] = { before, after: await shown(p) }; await p.close(); }
  // L15/L16: the preview re-mounts the page in the same window: the page emptied, its HTML put back, its scripts run again (one skipped)
  const remount = (p, skip) => p.evaluate((skip) => { const root = document.getElementById('dash-root'); root.replaceChildren(); const frag = document.getElementById('page').content.cloneNode(true);
    for (const l of frag.querySelectorAll('link[rel="stylesheet"]')) { const css = PARTS[l.getAttribute('href')]; if (css !== undefined) { const st = document.createElement('style'); st.textContent = css; l.replaceWith(st); } else l.remove(); }
    const codes = [...frag.querySelectorAll('script')].map((s) => { const n = s.getAttribute('src'); const t = n ? (skip && n.startsWith(skip) ? undefined : PARTS[n]) : s.textContent; s.remove(); return t; }).filter((t) => t !== undefined);
    root.append(frag); for (const code of codes) { const s = document.createElement('script'); s.textContent = '{\n' + code + '\n}'; document.body.append(s); } runAll(); }, skip);
  { const p = await b.newPage({ viewport: { width: 1366, height: 900 } }); const e = []; p.on('pageerror', (x) => e.push(x.message)); await p.goto(build('remount')); await p.waitForTimeout(1000);
    await remount(p, null); await p.waitForTimeout(600); await remount(p, null); await p.waitForTimeout(2600);
    out.L15 = { shown: await shown(p), errs: e, regs: await p.evaluate(() => (document.getElementById('rj-parts').rjParts || []).length) };
    await remount(p, 'rj-3.'); await p.waitForTimeout(2600);
    out.L16 = { warn: await p.evaluate(() => { const n = document.getElementById('rj-loadfail'); return n && n.offsetHeight > 0 ? n.textContent : null; }) }; await p.close(); }
  { const p = await b.newPage({ viewport: { width: 390, height: 900 }, hasTouch: true }); await p.goto(build('remount17')); await p.waitForTimeout(1000);
    await remount(p, null); await p.waitForTimeout(500); await remount(p, null); await p.waitForTimeout(800);
    const sel = await p.evaluate(() => { const n = [...document.querySelectorAll('[role="tabpanel"]:not([hidden]) .rj-card .rj-sub:not(.rj-noclamp)')].find((x) => x.offsetHeight > 0 && x.scrollHeight > x.clientHeight + 2); if (!n) return null; n.id = n.id || 'l17-note'; return '#' + n.id; });
    if (sel) { await p.click(sel); await p.waitForTimeout(100); }
    out.L17 = { sel, open: sel ? await p.evaluate((s) => document.querySelector(s).classList.contains('rj-open'), sel) : null }; await p.close(); }
  const man = JSON.parse(fs.readFileSync(path.join(tables, 'MANIFEST.json'), 'utf8'));
  out.L6 = names.map((f) => { const t = fs.readFileSync(path.join(tables, f), 'utf8'), h = crypto.createHash('sha256').update(t).digest('hex'); const m = man.files.find((x) => x.name === f);
    return { f, named: idx.includes(f), hashOk: f.includes('.' + h.slice(0, 8) + '.'), manifest: !!m && m.sha256 === h }; });
  out.ok = { L1: out.L1.warn === null && out.L1.dieRows > 1 && !out.L1.errs.length && out.L1.parts.length === 5,
    L2: /rj-3/.test(out.L2.warn || '') && !/rj-1|rj-2|css-1/.test(out.L2.warn) && out.L2.visible && out.L2.role === 'alert' && out.L2.ratio >= 4.5,
    L3: /css-1/.test(out.L3.warn || '') && out.L3.visible, L4: /rj-1/.test(out.L4.warn || ''), L5: out.L5.visible && out.L5.sw <= 360,
    L6: out.L6.length === 6 && out.L6.every((x) => x.named && x.hashOk && x.manifest) && man.files.some((x) => x.name === 'index.html'),
    L7: /rj-5/.test(out.L7.warn || ''), L8: /rj-3/.test(out.L8.warn || ''), L9: out.L9.before === true && out.L9.after === false,
    L10: /css-1/.test(out.L10.warn || '') && out.L10.visible, L11: !!out.L11.warn && /rj-1|rj-2|wrong order/.test(out.L11.warn), L12: out.L12.before === true && out.L12.after === false,
    L13: /part rj-1, and the parts after it that need it \(/.test(out.L13.warn || ''), L14: /part rj-5/.test(out.L14.warn || '') && !/rj-1|rj-2|rj-3|rj-4|css-1/.test(out.L14.warn) && out.L14.visible,
    L15: out.L15.shown === false && out.L15.regs === 5, L16: /part rj-3/.test(out.L16.warn || ''), L17: !!out.L17.sel && out.L17.open === true };
  out.all = Object.values(out.ok).every(Boolean); console.log(JSON.stringify(out, null, 1)); await b.close();
})();
