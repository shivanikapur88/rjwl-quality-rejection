// Service worker of the shop-floor register (installable on Android tablets and phones from Chrome). It keeps only the
// register's OWN files so the app opens without the network; it never stores anything under /api. Entries waiting to be
// sent are kept by the page in IndexedDB (outbox.js), not here, and nothing in this file reads, changes or deletes them.
//
// B13 (Astra H2): the worker serves ONE complete bundle, cache-first, from a cache of its own version; the scripts live in a folder
// named after their build (b14/), and the old names get the guard (stale.js, Program.cs).
// B14 (Astra H2): every file of the bundle is checked against the content hash written into this file when the release is built
// (BUNDLE below, from tools/register/bundle.js). A file that is empty, cut off, of another version, or answered with an error is
// refused: the install fails, nothing of this version is kept, and the version the tablet had stays in use, whole. The file that
// failed and why is recorded (cache "qr-status") and told to the open pages. "This tablet" checks the saved bundle against the same
// hashes, and "Repair the offline app" downloads it again (checked the same way) without touching the saved entries.
// B14 (Astra M2): the files are downloaded ONE AT A TIME and each body is read and checked as it arrives, so a proxy that allows
// a few HTTP/1.1 connections cannot stall the install with responses whose bodies are never read.
'use strict';
const BUILD = 'B14';
// BUNDLE-BEGIN (written by tools/register/bundle.js --write; do not edit by hand)
const BUNDLE_ID = '3128d6dc19e1fe94';
const BUNDLE = {
  'index.html': 'ac990ea0f0cc9f94079745b9b80efc8f5a734d7e74af9ef0754c36b5b099f428',
  'register.css': 'd8cf57f56685e9cca6b1d65a058bdafd29028859e38209b0d75791df0f3ed838',
  'b14/i18n.js': 'e337fea16d04eab38ff0e2d0782a357d7ff5ef6eeadd041cbea00358c46958cb',
  'b14/outbox.js': '2478a57e7e6a06a5154b0a7988385ceee9f62cdd5cac7c75618ab57077dcdcd9',
  'b14/register.js': 'f364aeec75fddc0eac3f9ddb352b9beab20a96ab22d6d6967cd41be9e2f6877d',
  'stale.js': 'bd9d5d652a9ac553eb3763fe9f43df136c64027ef3a542066a0867406ea9d29f',
  'i18n.js': 'bd9d5d652a9ac553eb3763fe9f43df136c64027ef3a542066a0867406ea9d29f',
  'outbox.js': 'bd9d5d652a9ac553eb3763fe9f43df136c64027ef3a542066a0867406ea9d29f',
  'register.js': 'bd9d5d652a9ac553eb3763fe9f43df136c64027ef3a542066a0867406ea9d29f',
  'manifest.webmanifest': '5db461c5683059676de6196f47322811ed9835532a7e40bd13fa34ad1c4b1893',
  '../dashboard/icons/icon-192.png': 'd0074adf4d9e4278f984ff6f9b0bd30e23a95376609db120a915bc033b052aaa',
  '../dashboard/icons/icon-512.png': '8b0e19d22a747c32d26494eba803282333e6d84e5c9a1316cd0743130eb7a560',
  '../dashboard/icons/maskable-512.png': 'fbe707321259b128bb2212f20333c02d030dbc9e75a276ea4647780cde320128',
  '../dashboard/icons/favicon-32.png': 'a3c0cb6cef9b1a94589f9fd76afc453af350d4bcef091841be89ad59fed71ba6',
};
// BUNDLE-END
const VERSION = 'qr-register-v15-' + BUNDLE_ID;   // one cache per bundle content: a changed file is a new version
const STATUS = 'qr-status', STATUS_KEY = new URL('__install-status', self.location).href;
const NAMES = Object.keys(BUNDLE);
const urlOf = f => new URL(f, self.location).href;
const PATHS = new Map(NAMES.map(f => [new URL(f, self.location).pathname, urlOf(f)]));
PATHS.set(new URL('./', self.location).pathname, urlOf('index.html'));   // the register's address serves its page

const hex = buf => [...new Uint8Array(buf)].map(b => b.toString(16).padStart(2, '0')).join('');
const sha = async buf => hex(await crypto.subtle.digest('SHA-256', buf));
const failure = (file, code, status) => Object.assign(new Error(`${file}: ${code}`), { file, code, status: status || null });

/** Downloads the bundle one file at a time; each body is read and checked against its hash before the next is asked for. Resolves
 *  the checked responses (kept in memory until all have passed); rejects with the first file that failed and why. */
async function download(progress) {
  const got = [];
  for (const f of NAMES) {
    let res, buf;
    try { res = await fetch(new Request(urlOf(f), { cache: 'reload', credentials: 'same-origin' })); } catch { throw failure(f, 'network'); }
    if (!res.ok) throw failure(f, 'status', res.status);
    try { buf = await res.arrayBuffer(); } catch { throw failure(f, 'interrupted'); }
    if (!buf.byteLength) throw failure(f, 'empty');
    if (await sha(buf) !== BUNDLE[f]) throw failure(f, 'differs');
    got.push([urlOf(f), new Response(buf, { status: 200, statusText: 'OK', headers: res.headers })]);
    if (progress) progress(got.length);
  }
  return got;
}
async function setStatus(s) { try { const c = await caches.open(STATUS); await c.put(STATUS_KEY, new Response(JSON.stringify(s), { headers: { 'Content-Type': 'application/json' } })); } catch { } }
async function tell(m) { try { (await self.clients.matchAll({ type: 'window', includeUncontrolled: true })).forEach(c => c.postMessage(m)); } catch { } }
const now = () => new Date().toISOString();

self.addEventListener('install', ev => {
  ev.waitUntil((async () => {
    let got;
    try { got = await download(n => tell({ type: 'qr-install', build: BUILD, done: n, total: NAMES.length })); }
    catch (e) {
      // the tablet keeps the version it had (its own cache is not touched); this version keeps nothing
      await caches.delete(VERSION);
      const s = { build: BUILD, ok: false, file: e.file || null, code: e.code || 'network', status: e.status || null, at: now() };
      await setStatus(s); await tell(Object.assign({ type: 'qr-install-failed' }, s));
      throw e;
    }
    const c = await caches.open(VERSION);
    for (const [u, r] of got) await c.put(u, r);
    await setStatus({ build: BUILD, ok: true, at: now(), total: NAMES.length });
    await self.skipWaiting();
  })());
});
self.addEventListener('activate', ev => {
  ev.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k.startsWith('qr-register-') && k !== VERSION).map(k => caches.delete(k))))
    .then(() => self.clients.claim()));
});
self.addEventListener('fetch', ev => {
  const url = new URL(ev.request.url);
  if (ev.request.method !== 'GET' || url.origin !== location.origin || url.pathname.startsWith('/api/')) return;   // network only
  const key = PATHS.get(url.pathname);
  if (!key) return;
  // from this worker's bundle only; the network only for a file the bundle lacks (shown as incomplete on "This tablet")
  ev.respondWith(caches.open(VERSION).then(c => c.match(key)).then(saved => saved || fetch(ev.request)));
});

/** B14 (Astra H2, L1): the saved bundle checked file by file against the hashes (a missing, empty or changed file is not counted). */
async function check() {
  const c = await caches.open(VERSION), missing = [];
  for (const f of NAMES) {
    const r = await c.match(urlOf(f));
    let ok = false;
    try { ok = !!r && await sha(await r.arrayBuffer()) === BUNDLE[f]; } catch { }
    if (!ok) missing.push(f);
  }
  return { saved: NAMES.length - missing.length, total: NAMES.length, missing };
}
async function lastStatus() { try { const r = await (await caches.open(STATUS)).match(STATUS_KEY); return r ? await r.json() : null; } catch { return null; } }

self.addEventListener('message', ev => {
  const d = ev.data;
  if (!d || (d.type !== 'qr-build' && d.type !== 'qr-repair')) return;
  const reply = m => { if (ev.ports && ev.ports[0]) ev.ports[0].postMessage(m); else if (ev.source) ev.source.postMessage(m); };
  const base = { build: BUILD, version: VERSION, total: NAMES.length };
  // "This tablet": which build serves the page, and how much of its bundle is saved AND checked
  if (d.type === 'qr-build') {
    ev.waitUntil(Promise.all([check(), lastStatus()]).then(([c, s]) => reply(Object.assign({ type: 'qr-build' }, base, c, { verified: c.missing.length === 0, last: s })),
      () => reply(Object.assign({ type: 'qr-build' }, base, { saved: 0, missing: NAMES.slice(), verified: false, last: null }))));
    return;
  }
  // B14 (Astra H2): "Repair the offline app": this version's bundle is downloaded again and checked; only when every file passes is
  // it saved over the old copies. The tablet's saved entries (IndexedDB) are never touched.
  ev.waitUntil((async () => {
    try {
      const got = await download();
      const c = await caches.open(VERSION);
      for (const [u, r] of got) await c.put(u, r);
      await setStatus({ build: BUILD, ok: true, at: now(), total: NAMES.length, repaired: true });
      reply(Object.assign({ type: 'qr-repair', ok: true }, base, await check()));
    } catch (e) {
      reply(Object.assign({ type: 'qr-repair', ok: false, file: e.file || null, code: e.code || 'network', status: e.status || null }, base, await check().catch(() => ({}))));
    }
  })());
});
