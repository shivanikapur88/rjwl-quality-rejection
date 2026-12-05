// Service worker of the shop-floor register (installable on Android tablets and phones from Chrome). It keeps only the
// register's OWN files so the app opens without the network; it never stores anything under /api. Entries waiting to be
// sent are kept by the page in IndexedDB (outbox.js), not here.
'use strict';
const VERSION = 'qr-register-v13';   // raise after changing any register file
// B12 (Astra H1): a new worker is installed only when EVERY shell file downloads (addAll); otherwise the old worker and its saved
// files stay. A page can still get a mix (a new file from the network beside the old worker's saved copy of another), so the screen
// checks that its files are one build before it opens the tablet's queue (register.js, outbox.js).
const SHELL = ['./', 'index.html', 'register.css', 'i18n.js', 'outbox.js', 'register.js', 'manifest.webmanifest',
  '../dashboard/icons/icon-192.png', '../dashboard/icons/icon-512.png', '../dashboard/icons/maskable-512.png', '../dashboard/icons/favicon-32.png'];
const SHELL_PATHS = new Map(SHELL.map(f => [new URL(f, self.location).pathname, new URL(f === './' ? 'index.html' : f, self.location).href]));

self.addEventListener('install', ev => {
  ev.waitUntil(caches.open(VERSION).then(c => c.addAll([...new Set(SHELL_PATHS.values())])).then(() => self.skipWaiting()));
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
  // Network first, so a new version is used as soon as the server has it; the saved copy when the server cannot be reached.
  ev.respondWith(fetch(ev.request).then(res => {
    if (res.ok) { const copy = res.clone(); ev.waitUntil(caches.open(VERSION).then(c => c.put(key, copy))); return res; }
    if (res.status >= 500) return caches.match(key).then(saved => saved || res);
    return res;
  }, () => caches.match(key).then(saved => saved || Response.error())));
});
