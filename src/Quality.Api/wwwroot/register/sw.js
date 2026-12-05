// Service worker of the shop-floor register (installable on Android tablets and phones from Chrome). It keeps only the
// register's OWN files so the app opens without the network; it never stores anything under /api. Entries waiting to be
// sent are kept by the page in IndexedDB (outbox.js), not here.
//
// B13 (Astra H2): the worker serves ONE complete bundle. Its files are downloaded together when it installs (from the server, not
// from the browser's HTTP cache), and the install fails unless every one arrives and the page is of this build; an old worker and
// its bundle then stay in use, whole. Once installed, the page and its scripts are served from that bundle only (never a mix of the
// network and saved copies), so a page cannot run one build's screen beside another build's queue file. A new version arrives as a
// new worker with its own complete bundle; the page reloads onto it. The scripts live in a folder named after their build (b13/),
// so no older worker can supply its saved copy of them, and the old names get the guard (stale.js, Program.cs).
'use strict';
const BUILD = 'B13';
const VERSION = 'qr-register-v14';   // raise after changing any register file; B13: the build folder changes with each build
const SHELL = ['./', 'index.html', 'register.css', 'b13/i18n.js', 'b13/outbox.js', 'b13/register.js', 'stale.js', 'i18n.js', 'outbox.js', 'register.js', 'manifest.webmanifest',
  '../dashboard/icons/icon-192.png', '../dashboard/icons/icon-512.png', '../dashboard/icons/maskable-512.png', '../dashboard/icons/favicon-32.png'];
const SHELL_PATHS = new Map(SHELL.map(f => [new URL(f, self.location).pathname, new URL(f === './' ? 'index.html' : f, self.location).href]));
const FILES = [...new Set(SHELL_PATHS.values())];

self.addEventListener('install', ev => {
  ev.waitUntil((async () => {
    const got = await Promise.all(FILES.map(async u => {
      const res = await fetch(new Request(u, { cache: 'reload' }));
      if (!res.ok) throw new Error(`${u}: ${res.status}`);
      return [u, res];
    }));
    // the page must be this build (its scripts are named after it): a page of another build in the bundle would load other files
    const page = got.find(([u]) => u.endsWith('/index.html'));
    if (!page || !(await page[1].clone().text()).includes(`data-build="${BUILD}"`)) throw new Error('index.html is not ' + BUILD);
    const c = await caches.open(VERSION);
    await Promise.all(got.map(([u, res]) => c.put(u, res)));
    await self.skipWaiting();
  })().catch(async e => { await caches.delete(VERSION); throw e; }));
});
self.addEventListener('activate', ev => {
  ev.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(k => k.startsWith('qr-register-') && k !== VERSION).map(k => caches.delete(k))))
    .then(() => self.clients.claim()));
});
self.addEventListener('fetch', ev => {
  const url = new URL(ev.request.url);
  if (ev.request.method !== 'GET' || url.origin !== location.origin || url.pathname.startsWith('/api/')) return;   // network only
  const key = SHELL_PATHS.get(url.pathname);
  if (!key) return;
  // B13 (Astra H2): from this worker's bundle only; the network only for a file the bundle lacks (it never does once installed)
  ev.respondWith(caches.open(VERSION).then(c => c.match(key)).then(saved => saved || fetch(ev.request)));
});
// B13 (Astra H2): "This tablet" asks which build serves the page and whether its whole bundle is saved
self.addEventListener('message', ev => {
  if (!ev.data || ev.data.type !== 'qr-build') return;
  const reply = m => { if (ev.ports && ev.ports[0]) ev.ports[0].postMessage(m); else if (ev.source) ev.source.postMessage(m); };
  ev.waitUntil(caches.open(VERSION).then(c => Promise.all(FILES.map(u => c.match(u)))).then(r => reply({ type: 'qr-build', build: BUILD, version: VERSION, saved: r.filter(Boolean).length, total: FILES.length }),
    () => reply({ type: 'qr-build', build: BUILD, version: VERSION, saved: 0, total: FILES.length })));
});
