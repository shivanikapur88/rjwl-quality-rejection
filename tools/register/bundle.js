#!/usr/bin/env node
// B14 (Astra H2): the register's offline bundle, with a SHA-256 hash of each file as the server serves it. The hashes are written
// into the service worker (register/sw.js, between BUNDLE-BEGIN and BUNDLE-END) when the release is built; the worker refuses any
// file whose content does not match (empty, cut off, of another version), and "This tablet" checks the saved copies the same way.
//
//   node tools/register/bundle.js --write   write the hashes into sw.js (run after changing any register file)
//   node tools/register/bundle.js --check --wwwroot <extracted API>/wwwroot   verify the staged release against this checkout
//   node tools/register/bundle.js --check   exit 1 if sw.js does not hold the hashes of the files under the selected wwwroot
//
// The old script names (i18n.js, outbox.js, register.js at the top of /register/) are served the guard (stale.js) by Program.cs,
// so their hash is stale.js's. The register's address ("./") serves index.html and is not a separate file.
'use strict';
const fs = require('fs'), path = require('path'), crypto = require('crypto');
const [mode, flag, root, ...extra] = process.argv.slice(2);
if (!['--check', '--write'].includes(mode) || (flag !== undefined && (mode !== '--check' || flag !== '--wwwroot' || !root || extra.length))) {
  console.error('usage: bundle.js --write | --check [--wwwroot <published directory>]');
  process.exit(2);
}
const ROOT = root ? path.resolve(root) : path.resolve(__dirname, '../../src/Quality.Api/wwwroot');
const REG = path.join(ROOT, 'register'), SW = path.join(REG, 'sw.js');
const BUILD_DIR = 'b14';
const FILES = ['index.html', 'register.css', `${BUILD_DIR}/i18n.js`, `${BUILD_DIR}/outbox.js`, `${BUILD_DIR}/register.js`, 'stale.js',
  'i18n.js', 'outbox.js', 'register.js', 'manifest.webmanifest',
  '../dashboard/icons/icon-192.png', '../dashboard/icons/icon-512.png', '../dashboard/icons/maskable-512.png', '../dashboard/icons/favicon-32.png'];
const SERVED_AS = { 'i18n.js': 'stale.js', 'outbox.js': 'stale.js', 'register.js': 'stale.js' };

function bundle() {
  const hashes = {};
  for (const f of FILES) {
    const src = path.join(REG, SERVED_AS[f] || f);
    const buf = fs.readFileSync(src);
    if (!buf.length) throw new Error(`${f} is empty`);
    hashes[f] = crypto.createHash('sha256').update(buf).digest('hex');
  }
  const id = crypto.createHash('sha256').update(FILES.map(f => `${f}\n${hashes[f]}\n`).join('')).digest('hex').slice(0, 16);
  return { id, hashes };
}
function block({ id, hashes }) {
  return '// BUNDLE-BEGIN (written by tools/register/bundle.js --write; do not edit by hand)\n'
    + `const BUNDLE_ID = '${id}';\n`
    + 'const BUNDLE = {\n' + FILES.map(f => `  '${f}': '${hashes[f]}',`).join('\n') + '\n};\n'
    + '// BUNDLE-END';
}
const RE = /\/\/ BUNDLE-BEGIN[^\n]*\n[\s\S]*?\/\/ BUNDLE-END/;

const sw = fs.readFileSync(SW, 'utf8');
if (!RE.test(sw)) { console.error('sw.js has no BUNDLE-BEGIN/BUNDLE-END block'); process.exit(2); }
const b = bundle(), want = block(b);
if (mode === '--write') {
  const out = sw.replace(RE, want);
  if (out !== sw) fs.writeFileSync(SW, out);
  console.log(`bundle ${b.id}: ${FILES.length} files ${out !== sw ? 'written to' : 'already in'} sw.js`);
} else if (mode === '--check') {
  const have = sw.match(RE)[0];
  if (have !== want) {
    for (const [file, hash] of Object.entries(b.hashes)) {
      if (!have.includes(`'${file}': '${hash}'`)) console.error(`Mismatch: ${file}`);
    }
    console.error(`FAIL: sw.js does not hold the hashes of the register's files (run: node tools/register/bundle.js --write)`); process.exit(1); }
  if (root && !fs.readFileSync(SW).equals(fs.readFileSync(path.resolve(__dirname, '../../src/Quality.Api/wwwroot/register/sw.js')))) {
    console.error('Mismatch: staged register/sw.js differs from the release checkout');
    process.exit(1);
  }
  console.log(`OK: sw.js holds bundle ${b.id} (${FILES.length} files)`);
} else { console.error('usage: bundle.js --write | --check'); process.exit(2); }
