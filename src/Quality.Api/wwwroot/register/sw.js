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
const BUNDLE_ID = 'e0f2501c8157a8c7';
const BUNDLE = {
  'index.html': '1e5e85fdf48cf9a43bd66115b61ff5ab77b0f56af7010a60a66e7d8caa4df6c0',
  'register.css': '599ce17705eb0f3689f99c96c95cfa448905d387daa34fd119f9df5d036f9022',
  'b14/i18n.js': '00962623aa6522a685482410d8a6babf020e3397d190cf9a0a6d9973e1026e70',
  'b14/outbox.js': '7ac2c417dd5a0f7426a9603ce546b7b0fe6292c09a5dc5c68ef42daed243c32c',
  'b14/register.js': '40a637c4a01c1697426d000ca1e48327bda5d0710e38e49a3903e8c6dc4395c1',
  'stale.js': '3a3baee1a59ce7ee6ec9d5b3f8534e4b21a9ab98f08a686e660b3b2fc34b90d6',
  'i18n.js': '3a3baee1a59ce7ee6ec9d5b3f8534e4b21a9ab98f08a686e660b3b2fc34b90d6',
  'outbox.js': '3a3baee1a59ce7ee6ec9d5b3f8534e4b21a9ab98f08a686e660b3b2fc34b90d6',
  'register.js': '3a3baee1a59ce7ee6ec9d5b3f8534e4b21a9ab98f08a686e660b3b2fc34b90d6',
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
const PATHS = new Map(NAMES.map(f => [new URL(f, self.location).pathname, f]));
PATHS.set(new URL('./', self.location).pathname, 'index.html');   // the register's address serves its page

const hex = buf => [...new Uint8Array(buf)].map(b => b.toString(16).padStart(2, '0')).join('');
const sha = async buf => hex(await crypto.subtle.digest('SHA-256', buf));
const failure = (file, code, status) => Object.assign(new Error(`${file}: ${code}`), { file, code, status: status || null });

// Response bodies have already been decoded by fetch. Preserve policy headers and supply
// the bundle's own media type so the checked bytes remain usable behind a proxy.
const TYPES = { js: 'text/javascript', html: 'text/html', css: 'text/css', png: 'image/png', webmanifest: 'application/manifest+json' };
async function checked(f, res) {
  if (res.status !== 200) throw failure(f, 'status', res.status);
  let buf;
  try { buf = await res.arrayBuffer(); } catch { throw failure(f, 'interrupted'); }
  if (!buf.byteLength) throw failure(f, 'empty');
  if (await sha(buf) !== BUNDLE[f]) throw failure(f, 'differs');
  const headers = new Headers(res.headers);
  headers.delete('Content-Encoding');
  headers.delete('Content-Length');
  headers.set('Content-Type', TYPES[f.split('.').pop()]);
  return new Response(buf, { headers });
}
async function downloadFile(f) {
  let res;
  try { res = await fetch(new Request(urlOf(f), { cache: 'reload', credentials: 'same-origin' })); }
  catch { throw failure(f, 'network'); }
  return checked(f, res);
}
async function download(progress) {
  const got = [];
  for (const f of NAMES) {
    got.push([urlOf(f), await downloadFile(f)]);
    if (progress) progress(got.length);
  }
  return got;
}
async function setStatus(s) { try { const c = await caches.open(STATUS); await c.put(STATUS_KEY, new Response(JSON.stringify(s), { headers: { 'Content-Type': 'application/json' } })); } catch { } }
async function tell(m) { try { (await self.clients.matchAll({ type: 'window', includeUncontrolled: true })).forEach(c => c.postMessage(m)); } catch { } }
const now = () => new Date().toISOString();

self.addEventListener('install', ev => {
  ev.waitUntil((async () => {
    // An update to the worker alone shares VERSION with the active worker. Its
    // existing cache must survive a failed download or cache write.
    const existed = await caches.has(VERSION);
    try {
      const got = await download(n => tell({ type: 'qr-install', build: BUILD, done: n, total: NAMES.length }));
      const cache = await caches.open(VERSION);
      for (const [url, response] of got) await cache.put(url, response);
    } catch (e) {
      if (!existed) await caches.delete(VERSION);
      const s = { build: BUILD, ok: false, file: e.file || null, code: e.code || 'storage', status: e.status || null, at: now() };
      await setStatus(s); await tell(Object.assign({ type: 'qr-install-failed' }, s));
      throw e;
    }
    await setStatus({ build: BUILD, ok: true, at: now(), total: NAMES.length });
    await self.skipWaiting();
  })());
});
self.addEventListener('activate', ev => {
  ev.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k.startsWith('qr-register-') && k !== VERSION).map(k => caches.delete(k))))
    .then(() => self.clients.claim()));
});
// Both routes to the home page use the canonical index.html download. Never
// serve proxy or cache bytes before checking them against this worker's manifest.
async function serve(f) {
  let cache;
  try {
    cache = await caches.open(VERSION);
    const saved = await cache.match(urlOf(f));
    if (saved) return await checked(f, saved);
  } catch { /* Try the canonical network copy. */ }
  try {
    const good = await downloadFile(f);
    if (cache) await cache.put(urlOf(f), good.clone()).catch(() => {});
    return good;
  } catch {
    if (f === 'index.html') return new Response(
      '<!doctype html><html lang="en"><meta charset="utf-8"><title>Register recovery</title><h1>Connect and reopen the register</h1><p>Keep the saved entries on this tablet.</p><p lang="hi">नेटवर्क जोड़ें और रजिस्टर फिर से खोलें। टैबलेट का डेटा न मिटाएँ।</p><a href="./">Retry / फिर से खोलें</a></html>',
      { status: 503, headers: { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-store' } });
    return Response.error();
  }
}
self.addEventListener('fetch', ev => {
  const url = new URL(ev.request.url);
  if (ev.request.method !== 'GET' || url.origin !== location.origin) return;
  const file = PATHS.get(url.pathname);
  if (file) ev.respondWith(serve(file));
});

/** B14 (Astra H2, L1): the saved bundle checked file by file against the hashes (a missing, empty or changed file is not counted). */
async function check() {
  const c = await caches.open(VERSION), missing = [];
  for (const f of NAMES) {
    const r = await c.match(urlOf(f));
    let ok = false;
    try { if (r) { await checked(f, r); ok = true; } } catch { }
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
