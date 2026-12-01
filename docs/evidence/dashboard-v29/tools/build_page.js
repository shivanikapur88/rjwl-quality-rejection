// Build the published dashboard from its commented source (v29: the owner's options 1 and 3).
// Usage: node build_page.js <source.html> <out dir> [--margin BYTES | --margin=BYTES]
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
const argv = process.argv.slice(2), files = [], LIMIT = 262144; let margin = 16384;
for (let i = 0; i < argv.length; i++) {
  const a = argv[i];
  if (a === '--margin' || a.startsWith('--margin=')) { const v = a === '--margin' ? argv[++i] : a.slice(9);
    if (v === undefined || !/^\d+$/.test(v)) fail(`--margin needs a whole number of bytes >= 0 (got ${v === undefined ? 'nothing' : JSON.stringify(v)})`); margin = +v; }
  else if (a.startsWith('--')) fail(`unknown option ${a}`); else files.push(a);
}
if (files.length !== 2) fail('usage: build_page.js <source.html> <out dir> [--margin BYTES]');
const [src, outDir] = files;
let text; try { text = new TextDecoder('utf-8', { fatal: true }).decode(fs.readFileSync(src)); } catch (e) { fail(`${src} is not valid UTF-8 (${e.message})`); }
const sha8 = (s) => crypto.createHash('sha256').update(s).digest('hex').slice(0, 8);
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
const tree = (doc) => { const o = []; (function w(n, d) {
  if (n.nodeName === '#comment' || n.nodeName === '#documentType') return;
  if (n.nodeName === '#text') { const v = n.value.replace(/\s+/g, ' '); if (v === ' ') return; if (o.length && o[o.length - 1].startsWith(d + 'T:')) o[o.length - 1] += v; else o.push(d + 'T:' + v); return; }   // adjacent text joins once a comment between is gone
  if (n.tagName) { const at = (n.attrs || []).filter((a) => !(['script', 'link'].includes(n.tagName) && ['src', 'href', 'rel'].includes(a.name))).map((a) => a.name + '=' + a.value).sort().join(' ');
    o.push(d + '<' + (n.tagName === 'style' || (n.tagName === 'link' && (n.attrs || []).some((a) => a.name === 'rel' && a.value === 'stylesheet')) ? 'STYLE' : n.tagName) + ' ' + at);
    if (n.tagName === 'script' || n.tagName === 'style') return; }
  for (const c of n.childNodes || []) w(c, d + ' '); if (n.content) w(n.content, d + ' '); })(doc, ''); return o.join('\n'); };

const esc = (v) => v.replace(/&/g, '&amp;').replace(/"/g, '&quot;');
const attrs = (n, skip) => n.attrs.filter((a) => !skip.includes(a.name)).map((a) => ` ${a.name}${a.value === '' ? '' : `="${esc(a.value)}"`}`).join('');   // the element's other attributes stay
const doc = parse5.parse(text, { sourceCodeLocationInfo: true });
const edits = [], parts = []; let nScript = 0, nStyle = 0, keepInline = null;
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
      const s0 = loc.startTag.endOffset, e0 = loc.endTag.startOffset, code = buildScript(text.slice(s0, e0), kind, `script ${++nScript}`);
      if (n.attrs.some((a) => a.name === 'data-keep-inline')) {
        if (!['body', 'div', 'section', 'main', 'article'].includes(n.parentNode.nodeName)) fail('the data-keep-inline script must sit directly in <body>, <div>, <section>, <main> or <article>');   // v29 (Fable): its marker stays where it is put
        edits.push({ s: s0, e: e0, rep: code, script: nScript }); if (keepInline === null) keepInline = loc.startOffset; }
      else {
        const bad = n.attrs.filter((a) => ['defer', 'async', 'integrity', 'nomodule'].includes(a.name)).map((a) => a.name);
        if (bad.length) fail(`script ${nScript} has ${bad.join(', ')}: harmless inline, but it would change how the split file loads`);   // v29 (Fable)
        // v29 (Fable): the file registers itself on its LAST line, with the hash of its code, so a file cut short or a stale file with the
        // right name is reported, and a "use strict" at its top keeps its meaning; the final file's syntax tree must be the code's plus that line
        const h = sha8(code), reg = `window.RJ_PARTS = (window.RJ_PARTS || []).concat(['rj-${nScript}:${h}']);`, body = code.replace(/\n*$/, '\n') + reg + '\n';
        const fin = parse(body, kind, `script ${nScript} (file)`), last = fin.body.pop();
        if (strip(fin) !== strip(parse(code, kind, `script ${nScript} (code)`)) || !last || last.type !== 'ExpressionStatement') fail(`script ${nScript}: the file's syntax tree is not its code plus the registration line`);
        const name = `rj-${nScript}.${sha8(body)}.js`; parts.push({ name, text: body, id: `rj-${nScript}:${h}` });
        edits.push({ s: loc.startOffset, e: loc.endOffset, rep: `<script src="${name}"${attrs(n, ['src'])}></script>`, script: nScript }); } }
    return; }
  if (n.nodeName === 'style' && loc && loc.endTag) {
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
const marker = `<div hidden id="rj-parts" data-parts="${parts.map((p) => p.id).join(' ')}"></div>\n`;
if (keepInline !== null) edits.push({ s: keepInline, e: keepInline, rep: marker }); else edits.push({ s: text.length, e: text.length, rep: '\n' + marker });
let page = text;
for (const ed of edits.sort((a, b) => b.s - a.s || b.e - a.e)) {
  let { s, e } = ed;
  if (ed.comment) { const ls = page.lastIndexOf('\n', s - 1) + 1, nl = page.indexOf('\n', e); if (page.slice(ls, s).trim() === '' && page.slice(e, nl < 0 ? page.length : nl).trim() === '') { s = ls; e = nl < 0 ? page.length : nl + 1; } }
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
const tmp = path.resolve(outDir) + '.tmp-' + process.pid; fs.rmSync(tmp, { recursive: true, force: true }); fs.mkdirSync(tmp, { recursive: true });
for (const p of all) fs.writeFileSync(path.join(tmp, p.name), p.text);
fs.writeFileSync(path.join(tmp, 'MANIFEST.json'), JSON.stringify({ files: all.map((p) => ({ name: p.name, sha256: crypto.createHash('sha256').update(p.text).digest('hex'), file_bytes: Buffer.byteLength(p.text), stored_bytes: p.bytes })) }, null, 1));
const old = path.resolve(outDir) + '.old-' + process.pid; if (fs.existsSync(outDir)) fs.renameSync(outDir, old); fs.renameSync(tmp, outDir); fs.rmSync(old, { recursive: true, force: true });
