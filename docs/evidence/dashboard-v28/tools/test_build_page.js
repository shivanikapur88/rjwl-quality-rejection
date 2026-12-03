// Tests for build_page.js (dashboard v26, Astra's review of v25). Usage: node test_build_page.js <tools dir> <work dir> [<previous build_page.py>]
// B1 Astra's reproduction: a backtick inside an ordinary string, then a template literal holding a "//" line and "<!-- keep this marker -->"
//    → both template lines, the string and a regular expression holding "//" are kept; the real script comment line is dropped; the
//    HTML and CSS comment lines are kept (v26, Fable: only script comments are removed).
// B2 a size refusal (--margin above the limit) exits 1 and leaves the previous output byte for byte (the size is checked before writing).
// B3 the syntax-tree guard: a copy of build_page.js that drops every line starting with "//" (the old rule) must REFUSE B1's source
//    because the template literal's text changes.
// B4 a script that does not parse is refused, nothing written.
// B5 (Fable) markup is copied as it is: a CSS banner comment, nested HTML comment text, <pre>, <textarea> and a multi-line attribute
//    holding comment-like lines are byte for byte unchanged.
// B6 (Fable) <SCRIPT> (upper case) and <script data-src=...> are still syntax-checked scripts (their template text kept); a
//    type="application/json" script is copied as it is and a type="module" script is parsed as a module (no false refusal).
// B7 (Fable) --margin with no value, "abc" or a negative number is refused; --margin=N is read.
// B8 (Fable) a source that is not valid UTF-8 is refused.
// B10 (v28) see below.
// B9 (v27) end-of-line `//` comments and lines holding only a `/* */` comment are removed; "//" inside strings, regular expressions and
//    template literals, and an inline /* */ between code, are kept; the code itself is unchanged (its syntax tree is compared too).
// With the previous build_page.py, B1 is also run on it to show the reproduction (reported, not asserted).
const fs = require('fs'); const path = require('path'); const { spawnSync } = require('child_process');
const [tools, work, prev] = process.argv.slice(2); fs.mkdirSync(work, { recursive: true });
const builder = path.join(tools, 'build_page.js'), env = { ...process.env };
const run = (script, src, out, extra = []) => spawnSync('node', [script, src, out, ...extra], { encoding: 'utf8', env });
const SRC = ['<!doctype html><html><head><style>', '/* a style note to drop */', '.a { color: red; }', '</style></head><body>', '<!-- an HTML note to drop -->', '<div class="a">x</div>', '<script>',
  '// a script note to drop', "const s = 'it`s';", 'const tpl = `line one', '// keep this line: it is text inside a template literal', '<!-- keep this marker -->', 'end`;',
  'const re = /\\/\\/ not a comment/;', '  /* a block comment, kept (only // lines are dropped) */', 'window.out = [s, tpl, String(re)];', '</script></body></html>', ''].join('\n');
const res = {}; const src = path.join(work, 'b1.source.html'); fs.writeFileSync(src, SRC);
// B1
let out = path.join(work, 'b1.html'); let r = run(builder, src, out); const b1 = fs.existsSync(out) ? fs.readFileSync(out, 'utf8') : '';
res.B1 = { exit: r.status, kept: ['// keep this line: it is text inside a template literal', '<!-- keep this marker -->', "const s = 'it`s';", 'const re = /\\/\\/ not a comment/;'].map((x) => b1.includes(x)),
  dropped: ['a script note to drop'].map((x) => !b1.includes(x)), markup_kept: ['/* a style note to drop */', '<!-- an HTML note to drop -->'].map((x) => b1.includes(x)) };
res.B1.ok = r.status === 0 && res.B1.kept.every(Boolean) && res.B1.dropped.every(Boolean) && res.B1.markup_kept.every(Boolean);   // v26 (Fable): HTML and CSS comments are no longer removed
if (prev) { const po = path.join(work, 'b1.prev.html'); spawnSync('python3', ['-I', prev, src, po]); const t = fs.readFileSync(po, 'utf8');
  res.B1.previous_builder = { template_line_kept: t.includes('// keep this line'), marker_kept: t.includes('<!-- keep this marker -->') }; }
// B2
fs.writeFileSync(out, 'PREVIOUS OUTPUT'); r = run(builder, src, out, ['--margin', '300000']);
res.B2 = { exit: r.status, message: r.stdout.trim().split('\n').pop(), previous_kept: fs.readFileSync(out, 'utf8') === 'PREVIOUS OUTPUT' }; res.B2.ok = r.status === 1 && res.B2.previous_kept;
// B3
const mut = path.join(work, 'build_page_oldrule.js'); const code = fs.readFileSync(builder, 'utf8');
const a = "let built = code; for (const [a, b] of cuts.sort((x, y) => y[0] - x[0])) built = built.slice(0, a) + built.slice(b);";
if (!code.includes(a)) throw new Error('B3 anchor missing');
fs.writeFileSync(mut, code.replace(a, a + " built = built.split('\\n').filter((l) => !l.trim().startsWith('//')).join('\\n');"));
fs.writeFileSync(out, 'PREVIOUS OUTPUT'); r = spawnSync('node', [mut, src, out], { encoding: 'utf8', env: { ...env, NODE_PATH: env.NODE_PATH } });
res.B3 = { exit: r.status, message: r.stdout.trim().split('\n').pop(), previous_kept: fs.readFileSync(out, 'utf8') === 'PREVIOUS OUTPUT' }; res.B3.ok = r.status === 1 && /syntax tree differs/.test(res.B3.message) && res.B3.previous_kept;
// B4
const bad = path.join(work, 'b4.source.html'); fs.writeFileSync(bad, '<html><body><script>\nconst x = ;\n</script></body></html>\n'); fs.writeFileSync(out, 'PREVIOUS OUTPUT'); r = run(builder, bad, out);
res.B4 = { exit: r.status, message: r.stdout.trim().split('\n').pop(), previous_kept: fs.readFileSync(out, 'utf8') === 'PREVIOUS OUTPUT' }; res.B4.ok = r.status === 1 && /does not parse/.test(res.B4.message) && res.B4.previous_kept;
// B5
const MARKUP = { css_banner: '<style>\n/* ==========\n/* Section\n/* ========== */\n.a { color: red; }\n</style><div class="a">x</div>\n',
  html_nested: '<div>one</div>\n<!-- start of a note\n<!-- inner note -->\n<div id="keep">visible</div>\n',
  pre: '<pre id="p">a\n<!-- note -->\nb</pre>\n', textarea: '<textarea id="t">a\n<!-- keep me -->\nb</textarea>\n',
  attr: '<div title="line one\n<!-- keep in attribute -->\nline three">x</div>\n' };
res.B5 = {}; for (const [k, v] of Object.entries(MARKUP)) { const s = path.join(work, k + '.src.html'), o = path.join(work, k + '.html'); fs.writeFileSync(s, v); const rr = run(builder, s, o); res.B5[k] = rr.status === 0 && fs.readFileSync(o, 'utf8') === v; }
res.B5.ok = Object.values(res.B5).every(Boolean);
// B6
const SCR = { upper: ['<SCRIPT>\n// drop\nconst t = `\n<!-- keep this marker -->\n// keep\n`;\n</SCRIPT>\n', (o) => o.includes('<!-- keep this marker -->') && o.includes('// keep') && !o.includes('// drop')],
  datasrc: ['<script data-src="x">\n// drop\nconst t = `\n<!-- keep this marker -->\n`;\n</script>\n', (o) => o.includes('<!-- keep this marker -->') && !o.includes('// drop')],
  json: ['<script type="application/json" id="d">\n{"a": 1}\n// not js\n</script>\n', (o, v) => o === v],
  module: ['<script type="module">\n// drop\nimport x from "./x.js";\nawait x();\n</script>\n', (o) => !o.includes('// drop') && o.includes('await x();')] };
res.B6 = {}; for (const [k, [v, ok]] of Object.entries(SCR)) { const s = path.join(work, k + '.src.html'), o = path.join(work, k + '.html'); fs.writeFileSync(s, v); const rr = run(builder, s, o); res.B6[k] = rr.status === 0 && ok(fs.readFileSync(o, 'utf8'), v); }
res.B6.ok = Object.values(res.B6).every(Boolean);
// B7
const big = path.join(work, 'big.src.html'); fs.writeFileSync(big, '<p>' + 'x'.repeat(300000) + '</p>\n'); res.B7 = {};
for (const extra of [['--margin'], ['--margin', 'abc'], ['--margin', '-100000']]) { fs.writeFileSync(out, 'PREVIOUS OUTPUT'); const rr = run(builder, big, out, extra); res.B7[extra.join(' ')] = rr.status === 1 && /--margin needs/.test(rr.stdout) && fs.readFileSync(out, 'utf8') === 'PREVIOUS OUTPUT'; }
const small = path.join(work, 'small.src.html'); fs.writeFileSync(small, '<p>x</p>\n'); res.B7['--margin=262140'] = run(builder, small, out, ['--margin=262140']).status === 1; res.B7['--margin=0'] = run(builder, small, out, ['--margin=0']).status === 0;
res.B7.ok = Object.values(res.B7).every(Boolean);
// B8
const lat = path.join(work, 'latin1.src.html'); fs.writeFileSync(lat, Buffer.concat([Buffer.from('<p>Machine '), Buffer.from([0xb7]), Buffer.from(' shift</p>\n')])); fs.writeFileSync(out, 'PREVIOUS OUTPUT');
r = run(builder, lat, out); res.B8 = { exit: r.status, message: r.stdout.trim(), previous_kept: fs.readFileSync(out, 'utf8') === 'PREVIOUS OUTPUT' }; res.B8.ok = r.status === 1 && /not valid UTF-8/.test(r.stdout) && res.B8.previous_kept;
// B9
const tail = path.join(work, 'b9.src.html'), tailOut = path.join(work, 'b9.html');
fs.writeFileSync(tail, ['<script>', 'const a = 1;   // tail one', 'const u = "http://x // y";  // tail two', 'const re = /\\/\\/x/; // tail three', 'const tp = `a // keep in template', 'b`; // tail four',
  '/* a block note */', '  /**', '   * a doc block', '   */', 'const z = 1 /* inline kept */ + 2;', 'window.out = [a, u, String(re), tp, z];', '</script>', ''].join('\n'));
r = run(builder, tail, tailOut); const b9 = fs.existsSync(tailOut) ? fs.readFileSync(tailOut, 'utf8') : '';
res.B9 = { exit: r.status, removed: ['tail one', 'tail two', 'tail three', 'tail four', 'a block note', 'a doc block'].map((x) => !b9.includes(x)),
  kept: ['const a = 1;\n', 'const u = "http://x // y";\n', 'const re = /\\/\\/x/;\n', '`a // keep in template\nb`;\n', 'const z = 1 /* inline kept */ + 2;'].map((x) => b9.includes(x)) };
res.B9.ok = r.status === 0 && res.B9.removed.every(Boolean) && res.B9.kept.every(Boolean);
// B10 (v28, Astra): text that only looks like a script is never touched: a <textarea> showing a <script> example with a // comment, the
//    same inside <title> and inside an HTML comment; the real script after them is still built.
const tx = path.join(work, 'b10.src.html'), txOut = path.join(work, 'b10.html');
const TX = ['<title>Example <script>x = 1; // keep in title</script></title>', '<textarea id="ex">', '<script>', 'const shown = 1; // keep: shown text', '</script>', '</textarea>',
  '<!-- <script>old(); // keep in comment</script> -->', '<script>', 'const real = 2; // drop me', '</script>', ''].join('\n');
fs.writeFileSync(tx, TX); r = run(builder, tx, txOut); const b10 = fs.existsSync(txOut) ? fs.readFileSync(txOut, 'utf8') : '';
res.B10 = { exit: r.status, kept: ['// keep in title', '// keep: shown text', '// keep in comment'].map((x) => b10.includes(x)), dropped: !b10.includes('drop me'), real: b10.includes('const real = 2;') };
res.B10.ok = r.status === 0 && res.B10.kept.every(Boolean) && res.B10.dropped && res.B10.real;
res.all = ['B1', 'B2', 'B3', 'B4', 'B5', 'B6', 'B7', 'B8', 'B9', 'B10'].every((k) => res[k].ok); console.log(JSON.stringify(res, null, 1));
