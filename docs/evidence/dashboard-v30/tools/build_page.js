// Build the published dashboard from its commented source (v29: the owner's options 1 and 3).
// Usage: node build_page.js <source.html> <out dir> [--margin BYTES | --margin=BYTES] [--no-load-check]
//   --no-load-check (test fixtures only): build a split page that has no <script data-keep-inline>; MANIFEST.json then records
//   "load_check": false, and a build to be published must show "load_check": true (v29, second Fable check).
// Needs: npm install acorn@8.14.0 parse5@7.1.2 css-tree@2.3.1
//
// Output (option 3): the page is split into documents of the dashboard store (files/<name>, each its own 256 KB document):
//   index.html            the HTML only, with <link rel="stylesheet" href="rj.<hash>.css"> and <script src="rj-<n>.<hash>.js"> in place of
//                         the inline style and scripts (the dashboard type loads a file the page names, and runs scripts in order);
//   rj.<hash>.css          the stylesheet; rj-<n>.<hash>.js one file per inline script, in the source's order.
// File names carry the first 8 hex digits of the file's SHA-256, so a published page always loads exactly the files it was built with.
// Each script file registers itself on its last line (window.RJ_PARTS, "rj-<n>:<hash of its code>") and each stylesheet sets
// --rj-css-<n>: "<hash>" on #rj-parts in a top-level rule; #rj-parts lists what the page expects. A small script kept inline
// (data-keep-inline) compares them, re-checks for a few seconds, and shows which part is missing, cut short or stale (v29, Fable).
//
// What is removed, and how each removal is proved harmless before anything is written (option 1):
//  - scripts: comment-only lines, end-of-line // comments and lines holding only a /* */ comment (found by acorn), and the indentation
//    at the start of each line unless the line starts inside a template literal; each script's syntax tree must equal the source's;
//  - CSS: every comment and the indentation of each line, found by a tokenizer that skips strings and url(); the stylesheet that css-tree
//    generates from the built CSS must equal the one it generates from the source (css-tree drops comments, never rules);
//  - HTML: comment nodes found by parse5 (never inside <script>, <style>, <textarea> or attributes), and the line they leave empty; the
//    element tree, attributes and non-blank text must equal the source's.
// The build REFUSES (exit 1, the previous output untouched) on invalid UTF-8, a bad --margin, a script that does not parse, any check
// above failing, or any document that would leave less than --margin bytes (default 16,384) below the store's 262,144-byte limit.
const fs = require('fs'); const path = require('path'); const crypto = require('crypto');
const acorn = require('acorn'); const parse5 = require('parse5'); const csstree = require('css-tree');
const fail = (msg) => { console.log('REFUSED: ' + msg + ' (nothing written)'); process.exit(1); };
const argv = process.argv.slice(2), files = [], LIMIT = 262144; let margin = 16384, noLoadCheck = false;
for (let i = 0; i < argv.length; i++) {
  const a = argv[i];
  if (a === '--no-load-check') { noLoadCheck = true; continue; }
  if (a === '--margin' || a.startsWith('--margin=')) { const v = a === '--margin' ? argv[++i] : a.slice(9);
    if (v === undefined || !/^\d+$/.test(v)) fail(`--margin needs a whole number of bytes >= 0 (got ${v === undefined ? 'nothing' : JSON.stringify(v)})`); margin = +v; }
  else if (a.startsWith('--')) fail(`unknown option ${a}`); else files.push(a);
}
if (files.length !== 2) fail('usage: build_page.js <source.html> <out dir> [--margin BYTES]');
const [src, outDir] = files;
let text; try { text = new TextDecoder('utf-8', { fatal: true }).decode(fs.readFileSync(src)); } catch (e) { fail(`${src} is not valid UTF-8 (${e.message})`); }
const sha8 = (s) => crypto.createHash('sha256').update(s).digest('hex').slice(0, 8), sha256 = (s) => crypto.createHash('sha256').update(s).digest('hex');
const strip = (node) => JSON.stringify(node, (k, v) => (k === 'start' || k === 'end' || k === 'loc' || k === 'range' || k === 'raw' ? undefined : v));
const parse = (code, kind, where, onComment) => { try { return acorn.parse(code, { ecmaVersion: 'latest', sourceType: kind, onComment }); } catch (e) { fail(`${where} does not parse: ${e.message}`); } };
const jsType = (attrs) => { const a = attrs.find((x) => x.name === 'type'); const t = a ? a.value.trim().toLowerCase() : '';
  return t === '' || /^(text|application)\/(x-)?(javascript|ecmascript)$/.test(t) ? 'script' : t === 'module' ? 'module' : null; };
const stats = { commentLines: 0, eolComments: 0, indentBytes: 0, cssCommentBytes: 0, htmlComments: 0 };

// ---- scripts: comments, then indentation, then the syntax-tree check
function buildScript(code, kind, where) {
  const comments = [];
  const ast0 = parse(code, kind, where, (block, t, s, e) => comments.push([block, s, e]));
  const cuts = [];
  for (const [block, s, e] of comments) {
    const ls = code.lastIndexOf('\n', s - 1) + 1, nl = code.indexOf('\n', e), le = nl < 0 ? code.length : nl;
    if (code.slice(ls, s).trim() === '' && code.slice(e, le).trim() === '') { cuts.push([ls, nl < 0 ? le : nl + 1]); stats.commentLines++; }
    else if (!block && code.slice(e, le).trim() === '') { let a = s; while (a > ls && (code[a - 1] === ' ' || code[a - 1] === '\t')) a--; cuts.push([a, e]); stats.eolComments++; }
  }
  let built = code; for (const [a, b] of cuts.sort((x, y) => y[0] - x[0])) built = built.slice(0, a) + built.slice(b);
  // indentation: a line start inside a template literal's text keeps its spaces (they are part of the string)
  const tpl = []; (function walk(n) { if (!n || typeof n.type !== 'string') return; if (n.type === 'TemplateElement') tpl.push([n.start, n.end]);
    for (const k in n) { const v = n[k]; if (Array.isArray(v)) v.forEach(walk); else if (v && typeof v.type === 'string') walk(v); } })(parse(built, kind, where + ' (after comments)'));
  const inTpl = (i) => tpl.some(([a, b]) => i > a && i <= b);
  let out = '', i = 0;
  while (i < built.length) { const nl = built.indexOf('\n', i), end = nl < 0 ? built.length : nl, line = built.slice(i, end);
    if (inTpl(i)) out += line; else { const t = line.replace(/^[ \t]+/, ''); stats.indentBytes += line.length - t.length; out += t; }
    if (nl < 0) break; out += '\n'; i = nl + 1; }
  if (strip(ast0) !== strip(parse(out, kind, where + ' (built)'))) fail(`${where}: the built syntax tree differs from the source`);
  return out;
}
// ---- CSS: a tokenizer that knows strings and url(), then css-tree's check
function buildCss(css, where) {
  if (/@charset/i.test(css)) fail(`${where}: @charset is not allowed (an external stylesheet would be decoded differently)`);   // v29 (Fable)
  let out = '', i = 0;
  while (i < css.length) {
    const c = css[i];
    if (c === '/' && css[i + 1] === '*') { const e = css.indexOf('*/', i + 2); if (e < 0) fail(`${where}: an unclosed CSS comment`); stats.cssCommentBytes += e + 2 - i; i = e + 2; continue; }
    if (c === '"' || c === "'") { let j = i + 1; while (j < css.length && css[j] !== c) { if (css[j] === '\\') j++; if (css[j] === '\n') fail(`${where}: a CSS string runs over a line`); j++; } out += css.slice(i, j + 1); i = j + 1; continue; }
    if (/^url\(/i.test(css.slice(i, i + 4)) && !/^url\(\s*['"]/i.test(css.slice(i, i + 6))) { const e = css.indexOf(')', i); if (e < 0) fail(`${where}: an unclosed url(`); out += css.slice(i, e + 1); i = e + 1; continue; }   // v29 (Fable): never loops
    out += c; i++;
  }
  out = out.split('\n').map((l) => { const t = l.replace(/^[ \t]+/, ''); stats.indentBytes += l.length - t.length; return t; }).filter((l, k, arr) => l.trim() !== '' || k === arr.length - 1).join('\n');
  const gen = (s) => { try { return csstree.generate(csstree.parse(s, { onParseError: (e) => { throw e; } })); } catch (e) { fail(`${where}: CSS does not parse (${e.message})`); } };
  if (gen(css) !== gen(out)) fail(`${where}: the built stylesheet differs from the source`);
  return out;
}
// ---- the HTML tree, for the before/after check (comments dropped, blank text collapsed, split scripts/styles compared by name only)
// v29 (second Fable check): adjacent text nodes are joined BEFORE their whitespace is collapsed, as the browser joins them once the comment
// between them is gone ("a " + " b" is "a b", never "a  b")
const tree = (doc) => { const o = [], raw = []; (function w(n, d) {
  if (n.nodeName === '#comment' || n.nodeName === '#documentType') return;
  if (n.nodeName === '#text') { const k = o.length - 1;
    if (k >= 0 && raw[k] !== undefined && o[k].startsWith(d + 'T:')) { raw[k] += n.value; o[k] = d + 'T:' + raw[k].replace(/\s+/g, ' '); return; }
    if (n.value.replace(/\s+/g, ' ') === ' ' || n.value === '') return; o.push(d + 'T:' + n.value.replace(/\s+/g, ' ')); raw[o.length - 1] = n.value; return; }
  if (n.tagName) { const at = (n.attrs || []).filter((a) => !(['script', 'link'].includes(n.tagName) && ['src', 'href', 'rel'].includes(a.name))).map((a) => a.name + '=' + a.value).sort().join(' ');
    o.push(d + '<' + (n.tagName === 'style' || (n.tagName === 'link' && (n.attrs || []).some((a) => a.name === 'rel' && a.value === 'stylesheet')) ? 'STYLE' : n.tagName) + ' ' + at);
    if (n.tagName === 'script' || n.tagName === 'style') return; }
  for (const c of n.childNodes || []) w(c, d + ' '); if (n.content) w(n.content, d + ' '); })(doc, ''); return o.join('\n'); };

const esc = (v) => v.replace(/&/g, '&amp;').replace(/"/g, '&quot;');
const attrs = (n, skip) => n.attrs.filter((a) => !skip.includes(a.name)).map((a) => ` ${a.name}${a.value === '' ? '' : `="${esc(a.value)}"`}`).join('');   // the element's other attributes stay
const doc = parse5.parse(text, { sourceCodeLocationInfo: true });
const edits = [], parts = []; let nScript = 0, nStyle = 0, keepInline = null, loadCheck = null;
const LOADCHECK_SRC = fs.readFileSync(path.join(__dirname, 'load_check.js'), 'utf8');
(function walk(n) {
  const loc = n.sourceCodeLocation;
  if (n.nodeName === '#comment' && loc) {   // a comment inside <pre> (or <listing>) stays: there its line break is visible text
    for (let a = n.parentNode; a; a = a.parentNode) if (a.tagName === 'pre' || a.tagName === 'listing') return;
    edits.push({ s: loc.startOffset, e: loc.endOffset, rep: '', comment: true }); stats.htmlComments++; return; }
  if (n.nodeName === 'script' && loc && loc.startTag) {
    if (!loc.endTag) fail('a <script> element has no end tag');
    const kind = n.attrs.some((a) => a.name === 'src') ? null : jsType(n.attrs);
    if (kind) {
      for (let a = n.parentNode; a; a = a.parentNode) if (a.nodeName === 'template' || a.nodeName === '#document-fragment') fail('a <script> inside <template> would be counted as a part of the page');   // v29 (Fable)
      for (let a = n.parentNode; a; a = a.parentNode) if (a.nodeName === 'svg') fail('a <script> inside <svg>: SVG ignores a script\'s src, so it cannot be split out');   // v29 (second Fable check)
      const s0 = loc.startTag.endOffset, e0 = loc.endTag.startOffset, code = buildScript(text.slice(s0, e0), kind, `script ${++nScript}`);
      if (n.attrs.some((a) => a.name === 'data-keep-inline')) {
        if (!['body', 'div', 'section', 'main', 'article'].includes(n.parentNode.nodeName)) fail('the data-keep-inline script must sit directly in <body>, <div>, <section>, <main> or <article>');   // v29 (Fable): its marker stays where it is put
        // v30 (Astra): the load check is one known implementation, tools/load_check.js, inserted here; the source holds an empty placeholder
        // (or that exact file), so an emptied or edited checker can never be built and certified
        if (keepInline !== null) fail('more than one <script data-keep-inline>: the page has one load check');
        if (text.slice(s0, e0).trim() !== '' && text.slice(s0, e0).trim() !== LOADCHECK_SRC.trim()) fail('the <script data-keep-inline> must be empty (the build inserts tools/load_check.js) or exactly that file');
        loadCheck = buildScript(LOADCHECK_SRC, 'script', 'tools/load_check.js');
        edits.push({ s: s0, e: e0, rep: loadCheck, script: nScript }); keepInline = loc.startOffset; }
      else {
        const bad = n.attrs.filter((a) => ['defer', 'async', 'integrity', 'nomodule'].includes(a.name)).map((a) => a.name);
        if (bad.length) fail(`script ${nScript} has ${bad.join(', ')}: harmless inline, but it would change how the split file loads`);   // v29 (Fable)
        // v29 (Fable): the file registers itself on its LAST line, with the hash of its code, so a file cut short or a stale file with the
        // right name is reported. v30 (Astra): the code is a function kept in window.RJ_PART_FN and called at once (with this = window); the
        // load check hashes that function's source text, so code changed under a kept registration line is reported too. The dashboard
        // type runs each script in its own scope already, so nothing the code declares was shared before either. The final file's syntax
        // tree must be exactly: one block holding the mount's marker, the function (whose body is the code's syntax tree), its call, and the
        // registration as the last statement. v30 (live test): the function and the registration are kept on this mount's #rj-parts element,
        // not on window: the dashboard re-mounts the page in the same window when its files change, and window would keep the earlier
        // mount's parts (a false "wrong order", or a missing part hidden by the earlier mount's registration).
        const id = `rj-${nScript}`, fnText = 'function () {\n' + code.replace(/\n*$/, '\n') + '}', full = sha256(fnText), h = full.slice(0, 8);
        const reg = `(m.rjParts = m.rjParts || []).push('${id}:${h}');`;
        const body = `{\nconst m = document.getElementById('rj-parts') || window;\n(m.rjFn = m.rjFn || {})['${id}'] = ${fnText};\nm.rjFn['${id}'].call(window);\n${reg}\n}\n`;
        const fin = parse(body, kind, `script ${nScript} (file)`), blk = fin.body.length === 1 && fin.body[0].type === 'BlockStatement' ? fin.body[0].body : [];
        const fe = blk[1] && blk[1].expression && blk[1].expression.right;
        if (blk.length !== 4 || blk[0].type !== 'VariableDeclaration' || !fe || fe.type !== 'FunctionExpression' || fe.params.length || fe.async || fe.generator || body.slice(fe.start, fe.end) !== fnText
          || strip(fe.body.body) !== strip(parse(code, kind, `script ${nScript} (code)`).body) || blk[2].type !== 'ExpressionStatement' || blk[3].type !== 'ExpressionStatement')
          fail(`script ${nScript}: the file's syntax tree is not one block of the mount's marker, its code wrapped in its function, the call and the registration`);
        const name = `${id}.${sha8(body)}.js`; parts.push({ name, text: body, id: `${id}:${h}`, code: `${id}:${full}` });
        edits.push({ s: loc.startOffset, e: loc.endOffset, rep: `<script src="${name}"${attrs(n, ['src'])}></script>`, script: nScript }); } }
    return; }
  if (n.nodeName === 'style' && loc && loc.endTag) {
    // v29 (second Fable check): a stylesheet that may never apply would raise a permanent false "css" alarm
    for (let a = n.parentNode; a; a = a.parentNode) if (a.nodeName === 'template' || a.nodeName === '#document-fragment' || a.nodeName === 'svg') fail('a <style> inside <template> or <svg> cannot be split out with a load marker');
    const media = n.attrs.find((a) => a.name === 'media'); if (media && !/^\s*(all|screen)?\s*$/i.test(media.value)) fail(`a <style media="${media.value}">: its load marker would not apply on screen; move the rules into an @media block`);
    // v29 (Fable): each stylesheet sets its own property, carrying its hash, in a rule that must be at the top level of the built file
    const body0 = buildCss(text.slice(loc.startTag.endOffset, loc.endTag.startOffset), `style ${++nStyle}`), h = sha8(body0);
    const css = body0 + `\n#rj-parts { --rj-css-${nStyle}: "${h}"; }\n`;
    const top = csstree.parse(css).children.toArray(), lastRule = top[top.length - 1];
    if (!lastRule || lastRule.type !== 'Rule' || csstree.generate(lastRule.prelude) !== '#rj-parts') fail(`style ${nStyle}: its load marker would not be a top-level rule (an unclosed block?)`);
    const name = `rj${nStyle > 1 ? '-' + nStyle : ''}.${sha8(css)}.css`; parts.push({ name, text: css, id: `css-${nStyle}:${h}` });
    edits.push({ s: loc.startOffset, e: loc.endOffset, rep: `<link rel="stylesheet" href="${name}"${attrs(n, ['rel', 'href'])}>` }); return; }
  for (const c of n.childNodes || []) walk(c); if (n.content) walk(n.content);
})(doc);
// v29 (Astra): the scripts must run in the order they are written. If the HTML parser moved one (e.g. out of a <div> misplaced inside a
// table), its place in the page no longer matches its place in the source: refuse rather than copy by source position. Ranges must not overlap.
const sc = edits.filter((x) => x.script).sort((a, b) => a.script - b.script);
for (let k = 1; k < sc.length; k++) if (sc[k].s < sc[k - 1].s) fail(`script ${sc[k].script} comes before script ${sc[k - 1].script} in the source but after it in the page (the browser moves it); fix the markup`);
const rg = edits.filter((x) => x.e > x.s).sort((a, b) => a.s - b.s);
for (let k = 1; k < rg.length; k++) if (rg[k].s < rg[k - 1].e) fail('two parts of the page overlap in the source; fix the markup');
const marker = `<div hidden id="rj-parts" data-parts="${parts.map((p) => p.id).join(' ')}" data-code="${parts.filter((p) => p.code).map((p) => p.code).join(' ')}"></div>\n`;
// v29 (second Fable check): a page split into parts without its inline load check would fail silently, so the build refuses it
if (keepInline === null && parts.length && !noLoadCheck) fail('no <script data-keep-inline> load check: a page split into parts must carry one');
if (keepInline !== null) edits.push({ s: keepInline, e: keepInline, rep: marker }); else edits.push({ s: text.length, e: text.length, rep: '\n' + marker });
let page = text;
for (const ed of edits.sort((a, b) => b.s - a.s || b.e - a.e)) {
  let { s, e } = ed;
  // v29 (second Fable check): only the comment itself is removed, never the line break around it, so text in a white-space: pre element
  // (which the HTML tree check cannot see) keeps every line
  page = page.slice(0, s) + ed.rep + page.slice(e);
}
// the HTML check: the built page's tree (with the marker div left out) equals the source's
const builtTree = tree(parse5.parse(page.replace(marker, ''))), srcTree = tree(parse5.parse(text));
if (builtTree !== srcTree) { const a = srcTree.split('\n'), b = builtTree.split('\n'); const k = a.findIndex((x, i) => x !== b[i]); fail(`the built HTML tree differs from the source near: ${JSON.stringify(a[k])} / ${JSON.stringify(b[k])}`); }
// sizes: each document {"text": ...} measured conservatively (JSON with non-ASCII escaped)
const docBytes = (t) => Buffer.byteLength(JSON.stringify({ text: t }).replace(/[\u0080-￿]/g, (c) => '\\u' + c.charCodeAt(0).toString(16).padStart(4, '0')), 'utf8');
const all = [{ name: 'index.html', text: page }, ...parts].map((p) => ({ ...p, bytes: docBytes(p.text) }));
console.log(`source document ${docBytes(text).toLocaleString('en')} bytes; built into ${all.length} documents (removed ${stats.commentLines} script comment lines, ${stats.eolComments} end-of-line comments, ${stats.indentBytes.toLocaleString('en')} bytes of indentation, ${stats.cssCommentBytes.toLocaleString('en')} bytes of CSS comments, ${stats.htmlComments} HTML comments; ${nScript} scripts' syntax trees, the stylesheet and the HTML tree unchanged)`);
for (const p of all) console.log(`  ${p.name.padEnd(24)} ${p.bytes.toLocaleString('en').padStart(9)} bytes; headroom ${(LIMIT - p.bytes).toLocaleString('en')}`);
console.log(`  total ${all.reduce((s, p) => s + p.bytes, 0).toLocaleString('en')} bytes; limit ${LIMIT.toLocaleString('en')} per document`);
const tight = all.filter((p) => LIMIT - p.bytes < margin); if (tight.length) fail(`less than ${margin.toLocaleString('en')} bytes of headroom in ${tight.map((p) => p.name).join(', ')}`);
// write: a new folder, then swapped into place. v29 (Fable): an existing folder is replaced only if it is an earlier build (holds MANIFEST.json)
if (fs.existsSync(outDir) && fs.readdirSync(outDir).length && !fs.existsSync(path.join(outDir, 'MANIFEST.json'))) fail(`${outDir} is not empty and is not an earlier build (no MANIFEST.json); choose an empty folder`);
// v29 (second Fable check): only the files the earlier build's MANIFEST names are replaced or removed; any other file in the folder (a
// table, a note) is left alone, and a new file is never written over a file the earlier build did not make
const tmp = path.resolve(outDir) + '.tmp-' + process.pid; fs.rmSync(tmp, { recursive: true, force: true }); fs.mkdirSync(tmp, { recursive: true });
for (const p of all) fs.writeFileSync(path.join(tmp, p.name), p.text);
fs.writeFileSync(path.join(tmp, 'MANIFEST.json'), JSON.stringify({ load_check: loadCheck !== null, load_check_sha256: loadCheck === null ? null : sha256(loadCheck), files: all.map((p) => ({ name: p.name, sha256: crypto.createHash('sha256').update(p.text).digest('hex'), file_bytes: Buffer.byteLength(p.text), stored_bytes: p.bytes })) }, null, 1));
fs.mkdirSync(outDir, { recursive: true });
let oldNames = []; try { oldNames = JSON.parse(fs.readFileSync(path.join(outDir, 'MANIFEST.json'), 'utf8')).files.map((f) => f.name); } catch (e) { if (fs.existsSync(path.join(outDir, 'MANIFEST.json'))) { fs.rmSync(tmp, { recursive: true, force: true }); fail(`${outDir}/MANIFEST.json cannot be read`); } }
const foreign = all.map((p) => p.name).filter((n) => fs.existsSync(path.join(outDir, n)) && !oldNames.includes(n));
if (foreign.length) { fs.rmSync(tmp, { recursive: true, force: true }); fail(`${outDir} holds ${foreign.join(', ')}, which no earlier build made; not overwritten`); }
fs.rmSync(path.join(outDir, 'MANIFEST.json'), { force: true });   // removed first: a build stopped half-way leaves no MANIFEST that would vouch for mixed files
for (const n of oldNames) if (!all.some((p) => p.name === n) && /^[\w.-]+$/.test(n)) fs.rmSync(path.join(outDir, n), { force: true });
for (const p of all) fs.renameSync(path.join(tmp, p.name), path.join(outDir, p.name));
fs.renameSync(path.join(tmp, 'MANIFEST.json'), path.join(outDir, 'MANIFEST.json')); fs.rmSync(tmp, { recursive: true, force: true });
