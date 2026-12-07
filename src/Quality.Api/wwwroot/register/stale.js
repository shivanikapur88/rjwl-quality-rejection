// B13 (Astra H2): what the server serves under the register's OLD file names (i18n.js, outbox.js, register.js at the top of /register/).
// From B13 the register's scripts live in a folder named after their build (b13/…): a name is never reused for another build, so a
// page can only load files of one build, and a worker of an older version (which knows only the old names) cannot slip its saved
// copy of one file in beside newer ones. Only a page of an OLDER build still asks for the old names; whatever it gets from the
// network under them is this guard, which stops that page before its own scripts can open the tablet's queue or send anything:
// the tablet's database and the network are closed to it, and it says that the update did not finish. The same file is served
// under all three names (Program.cs maps them here), so whichever of them comes from the network, it runs before the old screen.
(() => {
  'use strict';
  if (window.__qrStale) return;
  window.__qrStale = true;
  const stop = () => { throw new Error('The register did not finish updating on this tablet.'); };
  // the tablet's queue: no older script on this page can open it
  try { Object.defineProperty(window, 'indexedDB', { get: stop, configurable: false }); } catch { }
  // the network: nothing is sent from this page (a Reload goes through the browser, not through these)
  try { Object.defineProperty(window, 'fetch', { value: () => Promise.reject(new TypeError('The register did not finish updating on this tablet.')), configurable: false, writable: false }); } catch { }
  try { XMLHttpRequest.prototype.send = stop; } catch { }
  try { if (navigator.sendBeacon) navigator.sendBeacon = () => false; } catch { }
  const hi = (() => { try { return localStorage.getItem('qr.register.lang') === 'hi'; } catch { return false; } })();
  const say = hi
    ? ['रजिस्टर इस टैबलेट पर पूरा अपडेट नहीं हुआ', 'इसकी कुछ फ़ाइलें किसी और संस्करण की हैं, इसलिए रजिस्टर ने इस टैबलेट पर रखी एंट्रियाँ खोलने से पहले ही रोक दिया। कुछ भी भेजा, बदला या हटाया नहीं गया।', 'टैबलेट को नेटवर्क से जोड़ें और "फिर से लोड करें" दबाएँ। अगर यह स्क्रीन बनी रहे, तो टैबलेट इस्तेमाल न करें: IT को बताएँ।', 'फिर से लोड करें']
    : ['The register did not finish updating on this tablet', 'Some of its files are from another version, so the register stopped before opening the entries saved on this tablet. Nothing was sent, changed or deleted.', 'Connect the tablet to the network and press Reload. If this screen stays, do not use the tablet: tell IT.', 'Reload'];
  function show() {
    if (document.getElementById('stale')) return;
    const box = document.createElement('section'); box.className = 'card'; box.id = 'stale'; box.setAttribute('role', 'alert');
    const h = document.createElement('h2'); h.textContent = say[0];
    const p1 = document.createElement('p'); p1.className = 'note bad'; p1.textContent = say[1];
    // R53 (Fable UI/UX F15): the file name is a small line for IT, not part of the message
    const p2 = document.createElement('p'); p2.className = 'hint'; p2.lang = 'en'; p2.textContent = 'For IT: stale.js · an older page';
    const p3 = document.createElement('p'); p3.textContent = say[2];
    const b = document.createElement('button'); b.type = 'button'; b.className = 'btn primary'; b.textContent = say[3]; b.onclick = () => location.reload();
    box.append(h, p1, p2, p3, b);
    document.body.setAttribute('data-incomplete', 'stale');
    const main = document.getElementById('main') || document.body;
    main.prepend(box);
    // the older screen may still draw its own sign-in or entries: they stay hidden
    const hide = () => ['login', 'app', 'booting'].forEach(id => { const n = document.getElementById(id); if (n && !n.hidden) n.hidden = true; });
    hide();
    try { new MutationObserver(hide).observe(document.body, { subtree: true, childList: true, attributes: true, attributeFilter: ['hidden'] }); } catch { }
  }
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', show); else show();
})();
