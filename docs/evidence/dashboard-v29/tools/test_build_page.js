// Tests for build_page.js v29 (the page split into files; comments and indentation removed only where proved harmless).
// Usage: node test_build_page.js <tools dir> <work dir>
// B1 Astra's v25 case: a backtick in a string, then a template literal holding a "//" line and "<!-- keep this marker -->": both kept, the
//    string and a regular expression holding "//" kept, the script's comment lines dropped.
// B2 a size refusal (--margin above the limit) exits 1 and leaves the previous output folder exactly as it was.
// B3 the syntax-tree guard: a copy of the builder that also drops every line starting with "//" refuses B1's source.
// B4 a script that does not parse is refused.
// B5 HTML and CSS: a CSS banner comment opened by several "/*" lines is removed whole and the rule after it kept; an HTML comment whose
//    text holds "<!--" is removed up to its real end and the element after it kept; <pre>, <textarea> and a multi-line attribute keep
//    their comment-like text, character for character.
// B6 <SCRIPT> and <script data-src>: split into files and syntax-checked; a type="application/json" script left inline, unchanged.
// B7 --margin: no value, "abc" or a negative number refused; --margin=N read.   B8 invalid UTF-8 refused.
// B9 end-of-line and block comments removed and indentation removed, except inside a template literal, whose text (spaces included)
//    is kept; "//" in strings and regular expressions kept; an inline /* */ between code kept.
// B10 text that only looks like a script (in <textarea>, <title>) is untouched and an HTML comment holding a <script> is removed as a
//    comment, never run; the real script after them is built.
// B11 (v29) the split: index.html names one stylesheet and one file per script, in order, by names carrying their own SHA-256; each script
//    file registers itself in window.RJ_PARTS; the stylesheet sets --rj-css-part; #rj-parts lists the parts; the data-keep-inline script
//    stays inline; MANIFEST.json lists every document with its full hash.
// B12 (v29) CSS strings and url() holding "/*" or "//" are kept; the generated stylesheet equals the source's.
// B14 (v29, Astra) a script the browser would move is refused (see below).
// B15 (v29, Fable) refused, each quickly and without writing: defer / async / integrity on a script to be split, a script inside <template>,
//    a data-keep-inline script inside <p>, @charset, an unclosed url(, an unclosed @media block (its load marker would not be top level),
//    and a non-empty output folder that is not an earlier build (left untouched).
// B16 (v29, Fable; whitespace before a directive is allowed) each file registers on its LAST line with the hash of its code, so "use strict" stays the first statement; two
//    stylesheets get their own markers; MANIFEST gives file and stored sizes.
// B13 (v29) indentation inside a template literal that a builder strips anyway is refused by the syntax-tree check (a copy of the builder
//    that strips every line is refused).
const fs = require('fs'); const path = require('path'); const crypto = require('crypto'); const { spawnSync } = require('child_process');
const [tools, work] = process.argv.slice(2); fs.mkdirSync(work, { recursive: true });
const builder = path.join(tools, 'build_page.js');
const run = (script, src, out, extra = []) => spawnSync('node', [script, src, out, ...extra], { encoding: 'utf8', env: process.env });
const all = (dir) => (fs.existsSync(dir) ? fs.readdirSync(dir).filter((f) => f !== 'MANIFEST.json').sort().map((f) => fs.readFileSync(path.join(dir, f), 'utf8')).join('\n=====\n') : '');
const W = (name, txt) => { const p = path.join(work, name); fs.writeFileSync(p, txt); return p; };
const res = {};
const SRC = ['<!doctype html><html><head><style>', '/* a style note to drop */', '.a { color: red; }', '</style></head><body>', '<!-- an HTML note to drop -->', '<div class="a">x</div>', '<script>',
  '// a script note to drop', "const s = 'it`s';", 'const tpl = `line one', '// keep this line: it is text inside a template literal', '<!-- keep this marker -->', 'end`;',
  'const re = /\\/\\/ not a comment/;', 'window.out = [s, tpl, String(re)];', '</script></body></html>', ''].join('\n');
const src = W('b1.src.html', SRC);
// B1
let out = path.join(work, 'b1'); let r = run(builder, src, out); let t = all(out);
res.B1 = { exit: r.status, kept: ['// keep this line: it is text inside a template literal', '<!-- keep this marker -->', "const s = 'it`s';", 'const re = /\\/\\/ not a comment/;', '.a { color: red; }'].map((x) => t.includes(x)),
  dropped: ['a script note to drop', 'a style note to drop', 'an HTML note to drop'].map((x) => !t.includes(x)) };
res.B1.ok = r.status === 0 && res.B1.kept.every(Boolean) && res.B1.dropped.every(Boolean);
// B2
out = path.join(work, 'b2'); fs.rmSync(out, { recursive: true, force: true }); fs.mkdirSync(out); fs.writeFileSync(path.join(out, 'index.html'), 'PREVIOUS OUTPUT');
r = run(builder, src, out, ['--margin', '300000']); res.B2 = { exit: r.status, message: r.stdout.trim().split('\n').pop(), kept: fs.readdirSync(out).join(',') === 'index.html' && fs.readFileSync(path.join(out, 'index.html'), 'utf8') === 'PREVIOUS OUTPUT' };
res.B2.ok = r.status === 1 && res.B2.kept;
// B3
const code = fs.readFileSync(builder, 'utf8'); const a3 = "let built = code; for (const [a, b] of cuts.sort((x, y) => y[0] - x[0])) built = built.slice(0, a) + built.slice(b);";
if (!code.includes(a3)) throw new Error('B3 anchor missing');
const mut = path.join(tools, '.build_page_oldrule.js'); fs.writeFileSync(mut, code.replace(a3, a3 + " built = built.split('\\n').filter((l) => !l.trim().startsWith('//')).join('\\n');"));
r = run(mut, src, path.join(work, 'b3')); fs.rmSync(mut); res.B3 = { exit: r.status, message: r.stdout.trim().split('\n').pop() }; res.B3.ok = r.status === 1 && /syntax tree differs/.test(res.B3.message);
// B4
r = run(builder, W('b4.src.html', '<html><body><script>\nconst x = ;\n</script></body></html>\n'), path.join(work, 'b4')); res.B4 = { exit: r.status, message: r.stdout.trim().split('\n').pop() }; res.B4.ok = r.status === 1 && /does not parse/.test(res.B4.message);
// B5
const B5 = { css: ['<style>\n/* ==========\n/* Section\n/* ========== */\n.a { color: red; }\n</style><div class="a">x</div>\n', (o) => o.includes('.a { color: red; }') && !o.includes('Section')],
  html: ['<div>one</div>\n<!-- start of a note\n<!-- inner note -->\n<div id="keep">visible</div>\n', (o) => o.includes('<div id="keep">visible</div>') && !o.includes('inner note')],
  pre: ['<pre id="p">a\n<!-- note -->\nb</pre>\n', (o) => o.includes('<pre id="p">a\n<!-- note -->\nb</pre>')], textarea: ['<textarea id="t">a\n<!-- keep me -->\nb</textarea>\n', (o) => o.includes('<!-- keep me -->')],
  attr: ['<div title="line one\n<!-- keep in attribute -->\nline three">x</div>\n', (o) => o.includes('<!-- keep in attribute -->')] };
res.B5 = {}; for (const [k, [v, ok]] of Object.entries(B5)) { const o = path.join(work, 'b5' + k); const rr = run(builder, W('b5' + k + '.src.html', v), o); res.B5[k] = rr.status === 0 && ok(all(o)); }
res.B5.ok = Object.values(res.B5).every(Boolean);
// B6
const B6 = { upper: ['<SCRIPT>\n// drop\nconst t = `\n<!-- keep this marker -->\n// keep\n`;\n</SCRIPT>\n', (o) => o.includes('<!-- keep this marker -->') && o.includes('// keep') && !o.includes('// drop') && /<script src="rj-1\.[0-9a-f]{8}\.js">/.test(o)],
  datasrc: ['<script data-src="x">\n// drop\nconst t = 1;\n</script>\n', (o) => !o.includes('// drop') && /<script src="rj-1\.[0-9a-f]{8}\.js" data-src="x">/.test(o)],   // its other attributes stay
  json: ['<script type="application/json" id="d">\n{"a": 1}\n// not js\n</script>\n', (o) => o.includes('<script type="application/json" id="d">\n{"a": 1}\n// not js\n</script>')] };
res.B6 = {}; for (const [k, [v, ok]] of Object.entries(B6)) { const o = path.join(work, 'b6' + k); const rr = run(builder, W('b6' + k + '.src.html', v), o); res.B6[k] = rr.status === 0 && ok(all(o)); }
res.B6.ok = Object.values(res.B6).every(Boolean);
// B7
const big = W('big.src.html', '<p>' + 'x'.repeat(300000) + '</p>\n'); res.B7 = {};
for (const extra of [['--margin'], ['--margin', 'abc'], ['--margin', '-100000']]) { const rr = run(builder, big, path.join(work, 'b7'), extra); res.B7[extra.join(' ')] = rr.status === 1 && /--margin needs/.test(rr.stdout); }
const small = W('small.src.html', '<p>x</p>\n'); res.B7['--margin=262100'] = run(builder, small, path.join(work, 'b7s'), ['--margin=262100']).status === 1; res.B7['--margin=0'] = run(builder, small, path.join(work, 'b7s'), ['--margin=0']).status === 0;
res.B7.ok = Object.values(res.B7).every(Boolean);
// B8
const lat = path.join(work, 'latin1.src.html'); fs.writeFileSync(lat, Buffer.concat([Buffer.from('<p>Machine '), Buffer.from([0xb7]), Buffer.from(' shift</p>\n')]));
r = run(builder, lat, path.join(work, 'b8')); res.B8 = { exit: r.status }; res.B8.ok = r.status === 1 && /not valid UTF-8/.test(r.stdout);
// B9
const tail = W('b9.src.html', ['<script>', '    const a = 1;   // tail one', '    const u = "http://x // y";  // tail two', '    const re = /\\/\\/x/; // tail three', '    const tp = `a // keep in template', '        indented template text', '    b`; // tail four',
  '    /* a block note */', '    /**', '     * a doc block', '     */', '    const z = 1 /* inline kept */ + 2;', '    window.out = [a, u, String(re), tp, z];', '</script>', ''].join('\n'));
r = run(builder, tail, path.join(work, 'b9')); t = all(path.join(work, 'b9'));
res.B9 = { exit: r.status, removed: ['tail one', 'tail two', 'tail three', 'tail four', 'a block note', 'a doc block', '\n    const a'].map((x) => !t.includes(x)),
  kept: ['\nconst a = 1;\n', 'const u = "http://x // y";\n', 'const re = /\\/\\/x/;\n', '`a // keep in template\n        indented template text\n    b`;\n', 'const z = 1 /* inline kept */ + 2;'].map((x) => t.includes(x)) };
res.B9.ok = r.status === 0 && res.B9.removed.every(Boolean) && res.B9.kept.every(Boolean);
// B10
const TX = ['<title>Example <script>x = 1; // keep in title</script></title>', '<textarea id="ex">', '<script>', 'const shown = 1; // keep: shown text', '</script>', '</textarea>',
  '<!-- <script>old(); // a commented-out script</script> -->', '<script>', 'const real = 2; // drop me', '</script>', ''].join('\n');
r = run(builder, W('b10.src.html', TX), path.join(work, 'b10')); t = all(path.join(work, 'b10'));
res.B10 = { exit: r.status, kept: ['// keep in title', '// keep: shown text'].map((x) => t.includes(x)), commentGone: !t.includes('old();'), dropped: !t.includes('drop me'), real: t.includes('const real = 2;') };
res.B10.ok = r.status === 0 && res.B10.kept.every(Boolean) && res.B10.commentGone && res.B10.dropped && res.B10.real;
// B11
const SPLIT = W('b11.src.html', '<style>\n.a { color: red; }\n</style>\n<div class="a">x</div>\n<script>\nwindow.A = 1;\n</script>\n<script>\nwindow.B = window.A + 1;\n</script>\n<script data-keep-inline>\nwindow.C = 3;\n</script>\n');
out = path.join(work, 'b11'); r = run(builder, SPLIT, out); const idx = fs.existsSync(path.join(out, 'index.html')) ? fs.readFileSync(path.join(out, 'index.html'), 'utf8') : '';
const fl = fs.existsSync(out) ? fs.readdirSync(out) : [], man = fs.existsSync(path.join(out, 'MANIFEST.json')) ? JSON.parse(fs.readFileSync(path.join(out, 'MANIFEST.json'), 'utf8')) : { files: [] };
const h8 = (f) => crypto.createHash('sha256').update(fs.readFileSync(path.join(out, f), 'utf8')).digest('hex');
const order = [...idx.matchAll(/(?:href|src)="(rj[^"]+)"/g)].map((m) => m[1]);
res.B11 = { exit: r.status, files: fl, order,
  checks: [order.length === 3 && /^rj\.[0-9a-f]{8}\.css$/.test(order[0]) && /^rj-1\./.test(order[1]) && /^rj-2\./.test(order[2]), order.every((f) => fl.includes(f) && f.includes('.' + h8(f).slice(0, 8) + '.')),
    order.filter((f) => f.endsWith('.js')).every((f, i) => /\nwindow\.RJ_PARTS = \(window\.RJ_PARTS \|\| \[\]\)\.concat\(\['rj-\d:[0-9a-f]{8}'\]\);\n$/.test(fs.readFileSync(path.join(out, f), 'utf8'))),
    /#rj-parts \{ --rj-css-1: "[0-9a-f]{8}"; \}\n$/.test(fs.readFileSync(path.join(out, order[0] || 'none'), { encoding: 'utf8', flag: 'a+' })), /data-parts="css-1:[0-9a-f]{8} rj-1:[0-9a-f]{8} rj-2:[0-9a-f]{8}"/.test(idx),
    /<script data-keep-inline>\nwindow\.C = 3;\n<\/script>/.test(idx), man.files.length === 4 && man.files.every((x) => fl.includes(x.name) && x.sha256 === h8(x.name))] };
res.B11.ok = r.status === 0 && res.B11.checks.every(Boolean);
// B12
const CSS = W('b12.src.html', '<style>\n  .q::before { content: "/* not a comment */ // nor this"; }\n  .u { background: url(data:image/svg+xml;utf8,<svg//>); }\n  /* real */\n  .v { color: blue; }\n</style>\n<p class="q u v">x</p>\n');
r = run(builder, CSS, path.join(work, 'b12')); t = all(path.join(work, 'b12'));
res.B12 = { exit: r.status, kept: ['content: "/* not a comment */ // nor this";', 'url(data:image/svg+xml;utf8,<svg//>)', '.v { color: blue; }'].map((x) => t.includes(x)), dropped: !t.includes('real */') };
res.B12.ok = r.status === 0 && res.B12.kept.every(Boolean) && res.B12.dropped;
// B13
const a13 = "if (inTpl(i)) out += line; else {"; if (!code.includes(a13)) throw new Error('B13 anchor missing');
const mut2 = path.join(tools, '.build_page_striptpl.js'); fs.writeFileSync(mut2, code.replace(a13, 'if (false) out += line; else {'));
r = run(mut2, tail, path.join(work, 'b13')); fs.rmSync(mut2); res.B13 = { exit: r.status, message: r.stdout.trim().split('\n').pop() }; res.B13.ok = r.status === 1 && /syntax tree differs/.test(res.B13.message);
// B14 (v29, Astra): markup the browser repairs by moving a script (a <div> misplaced inside a table) is refused, never built to run twice.
const MOVE = W('b14.src.html', '<table><tr><td><script>\nwindow.n = (window.n || 0) + 1;\n</script></td></tr><div><script>\nwindow.m = (window.m || 0) + 1;\n</script></div></table>\n');
r = run(builder, MOVE, path.join(work, 'b14')); res.B14 = { exit: r.status, message: r.stdout.trim().split('\n').pop() }; res.B14.ok = r.status === 1 && /comes before script/.test(res.B14.message);
// B15
const REF = { defer: '<script defer>\nwindow.a = 1;\n</script>\n', async: '<script async>\nwindow.a = 1;\n</script>\n', integrity: '<script integrity="sha256-x">\nwindow.a = 1;\n</script>\n',
  template: '<template><script>\nwindow.a = 1;\n</script></template>\n', keepinp: '<p>text <script data-keep-inline>\nwindow.a = 1;\n</script></p>\n',
  charset: '<style>\n@charset "utf-8";\n.a { color: red; }\n</style>\n', url: '<style>\n.a { background: url(x.png; }\n</style>\n', media: '<style>\n@media print {\n.a { color: red; }\n</style>\n' };
res.B15 = {}; for (const [k, v] of Object.entries(REF)) { const t0 = Date.now(); const rr = spawnSync('node', [builder, W('b15' + k + '.src.html', v), path.join(work, 'b15' + k)], { encoding: 'utf8', env: process.env, timeout: 20000 });
  res.B15[k] = rr.status === 1 && /REFUSED/.test(rr.stdout) && Date.now() - t0 < 15000 && !fs.existsSync(path.join(work, 'b15' + k)); }
const foreign = path.join(work, 'b15foreign'); fs.rmSync(foreign, { recursive: true, force: true }); fs.mkdirSync(foreign); fs.writeFileSync(path.join(foreign, 'data.csv'), 'keep');
r = run(builder, small, foreign); res.B15.foreign = r.status === 1 && /not an earlier build/.test(r.stdout) && fs.readFileSync(path.join(foreign, 'data.csv'), 'utf8') === 'keep';
res.B15.ok = Object.values(res.B15).every(Boolean);
// B16
out = path.join(work, 'b16'); r = run(builder, W('b16.src.html', '<style>\n.a { color: red; }\n</style>\n<style>\n.b { color: blue; }\n</style>\n<script>\n"use strict";\nwindow.s = 1;\n</script>\n'), out);
const f16 = fs.existsSync(out) ? fs.readdirSync(out) : [], js16 = f16.find((f) => f.endsWith('.js')), m16 = f16.includes('MANIFEST.json') ? JSON.parse(fs.readFileSync(path.join(out, 'MANIFEST.json'), 'utf8')) : { files: [] };
const css16 = f16.filter((f) => f.endsWith('.css')).map((f) => fs.readFileSync(path.join(out, f), 'utf8')).join('\n');
res.B16 = { exit: r.status, strictFirst: js16 ? fs.readFileSync(path.join(out, js16), 'utf8').trimStart().startsWith('"use strict";') : false, markers: /--rj-css-1:/.test(css16) && /--rj-css-2:/.test(css16),
  manifest: m16.files.every((x) => x.file_bytes > 0 && x.stored_bytes >= x.file_bytes) };
res.B16.ok = r.status === 0 && res.B16.strictFirst && res.B16.markers && res.B16.manifest;
res.all = Object.keys(res).every((k) => res[k].ok); console.log(JSON.stringify(res, null, 1));
