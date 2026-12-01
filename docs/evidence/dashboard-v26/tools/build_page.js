// Build the published dashboard page from its commented source (v26: Astra's review of v25 and the Fable check).
// Usage: node build_page.js <source.html> <out.html> [--margin BYTES | --margin=BYTES]   (needs the acorn parser: npm install acorn@8.14.0)
//
// What is removed, and only that: in each inline classic or module <script>, a line whose ONLY content is a `//` comment that the
// JavaScript parser (acorn) reports as a comment. Text inside strings, template literals and regular expressions is never a comment to the
// parser, so it is never touched. Nothing else is changed: HTML comments, CSS comments, <pre>, <textarea>, attributes, scripts of other
// types (application/json, ...) and scripts inside HTML comments are copied as they are (v26, Fable: line-based HTML/CSS comment removal
// could open or close a comment and swallow markup).
// Then the build REFUSES (exit 1, the previous output left untouched) when
//  - the source is not valid UTF-8;
//  - --margin is not a whole number of bytes >= 0;
//  - any script's syntax tree differs from the source's (positions ignored), or a script does not parse;
//  - the stored document {"text": page} would leave less than --margin bytes (default 16,384) below the store's 262,144-byte limit.
// Only after every check is the output written (to a temporary file, then renamed into place).
const fs = require('fs'); const path = require('path'); const acorn = require('acorn');
const fail = (msg) => { console.log('REFUSED: ' + msg + ' (nothing written)'); process.exit(1); };
const argv = process.argv.slice(2), files = [], LIMIT = 262144; let margin = 16384;
for (let i = 0; i < argv.length; i++) {
  const a = argv[i];
  if (a === '--margin' || a.startsWith('--margin=')) { const v = a === '--margin' ? argv[++i] : a.slice(9);
    if (v === undefined || !/^\d+$/.test(v)) fail(`--margin needs a whole number of bytes >= 0 (got ${v === undefined ? 'nothing' : JSON.stringify(v)})`); margin = +v; }
  else if (a.startsWith('--')) fail(`unknown option ${a}`); else files.push(a);
}
if (files.length !== 2) fail('usage: build_page.js <source.html> <out.html> [--margin BYTES]');
const [src, out] = files;
let text; try { text = new TextDecoder('utf-8', { fatal: true }).decode(fs.readFileSync(src)); } catch (e) { fail(`${src} is not valid UTF-8 (${e.message})`); }
const strip = (node) => JSON.stringify(node, (k, v) => (k === 'start' || k === 'end' || k === 'loc' || k === 'range' || k === 'raw' ? undefined : v));
const parse = (code, kind, where, onComment) => { try { return acorn.parse(code, { ecmaVersion: 'latest', sourceType: kind, onComment }); } catch (e) { fail(`${where} does not parse: ${e.message}`); } };
// HTML comments are passed through whole (a <script> inside one is not a script); inline scripts are matched case-insensitively and a
// script with a src attribute (not data-src) is left alone.
const re = /(<!--[\s\S]*?-->)|(<script\b(?![^>]*\ssrc\s*=)([^>]*)>)([\s\S]*?)(<\/script\s*>)/gi;
const jsType = (attrs) => { const m = /\stype\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>]+))/i.exec(attrs); const t = m ? (m[1] ?? m[2] ?? m[3]).trim().toLowerCase() : '';
  return t === '' || /^(text|application)\/(x-)?(javascript|ecmascript)$/.test(t) ? 'script' : t === 'module' ? 'module' : null; };
let pos = 0, outText = '', dropped = 0, n = 0, skipped = 0;
for (let m; (m = re.exec(text));) {
  outText += text.slice(pos, m.index); pos = re.lastIndex;
  if (m[1]) { outText += m[1]; continue; }
  const kind = jsType(m[3] || '');
  if (!kind) { skipped += 1; outText += m[0]; continue; }
  n += 1; const code = m[4], comments = [];
  parse(code, kind, `script ${n}`, (block, t, s, e) => { if (!block) comments.push([s, e]); });
  const lineStarts = [0]; for (let i = 0; i < code.length; i++) if (code[i] === '\n') lineStarts.push(i + 1);
  const lines = code.split('\n'), drop = new Set();
  for (const [s, e] of comments) { let li = 0; while (li + 1 < lineStarts.length && lineStarts[li + 1] <= s) li++;
    const ls = lineStarts[li], le = ls + lines[li].length; if (code.slice(ls, s).trim() === '' && code.slice(e, le).trim() === '') drop.add(li); }
  const built = lines.filter((l, i) => !drop.has(i)).join('\n'); dropped += drop.size;
  if (strip(parse(code, kind, `script ${n} (source)`)) !== strip(parse(built, kind, `script ${n} (built)`))) fail(`script ${n}: the built syntax tree differs from the source`);
  outText += m[2] + built + m[5];
}
outText += text.slice(pos);
// Size of the stored document, measured CONSERVATIVELY: JSON with every non-ASCII character escaped (\uXXXX), which is never smaller
// than the plain UTF-8 serialization (the store refused v24 at a size between the two measures).
const docBytes = (t) => Buffer.byteLength(JSON.stringify({ text: t }).replace(/[\u0080-￿]/g, (c) => '\\u' + c.charCodeAt(0).toString(16).padStart(4, '0')), 'utf8');
const size = docBytes(outText), srcSize = docBytes(text);
console.log(`source document ${srcSize.toLocaleString('en')} bytes; published document ${size.toLocaleString('en')} bytes (dropped ${dropped} script comment lines; ${n} scripts' syntax trees unchanged; ${skipped} non-JavaScript scripts copied as they are); limit ${LIMIT.toLocaleString('en')}; headroom ${(LIMIT - size).toLocaleString('en')}`);
if (LIMIT - size < margin) fail(`less than ${margin.toLocaleString('en')} bytes of headroom`);
const tmp = path.join(path.dirname(path.resolve(out)), '.' + path.basename(out) + '.' + process.pid); fs.writeFileSync(tmp, outText); fs.renameSync(tmp, out);
