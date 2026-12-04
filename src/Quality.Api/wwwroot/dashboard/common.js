// Shared by the dashboard pages: sign-in, token handling and API calls. No external libraries (plant networks may be offline).
'use strict';
const QR = (() => {
  const KEY = 'qr.dashboard.session';
  const session = () => { try { return JSON.parse(sessionStorage.getItem(KEY) || 'null'); } catch { return null; } };
  const save = s => { try { sessionStorage.setItem(KEY, JSON.stringify(s)); } catch { /* private mode: session lasts this page only */ } };
  const clear = () => { try { sessionStorage.removeItem(KEY); } catch { } };
  // B4 (one sign-in): the register in this tab adopts the dashboard's session; signing out (or expiry) here ends both.
  const REG = 'qr.register.session';
  const clearAll = () => { clear(); try { sessionStorage.removeItem(REG); } catch { } };
  // B5 (Astra H2): the device-wide sign-out generation shared with the register (localStorage, every tab of this browser). A
  // sign-out in any tab moves it on; a session signed in under an earlier one (a tab opened from this one copies its
  // sessionStorage; a page restored from the back-forward cache) is over, and its page is cleared.
  const GEN = 'qr.device.signout';
  const genNow = () => { try { return localStorage.getItem(GEN) || '0'; } catch { return null; } };
  const bumpGen = () => { try { localStorage.setItem(GEN, Date.now().toString(36) + '.' + Math.random().toString(36).slice(2, 8)); } catch { } };
  const fresh = s => { const g = genNow(); return !s || g === null || (s.gen || '0') === g; };
  // No expiry check against this PC's clock (it may be wrong by hours): the server decides; a 401 clears the session.
  const valid = s => !!(s && s.token) && fresh(s);
  /** Signed out in another tab: nothing privileged stays on screen; the page is drawn again with the sign-in form. */
  function endedElsewhere() {
    clearAll();
    document.querySelectorAll('main, #nav, #tabs').forEach(n => { n.hidden = true; });
    try { sessionStorage.setItem(KEY + '.elsewhere', '1'); } catch { }
    location.reload();
  }
  // also a page still showing a signed-in screen with no session left (restored by Back after the sign-out cleared this tab)
  const checkSignedOut = () => {
    const s = session(), nav = document.getElementById('nav'), shown = !!(nav && !nav.hidden);
    if ((s && s.token && !fresh(s)) || (shown && !(s && s.token))) { endedElsewhere(); return true; }
    return false;
  };
  window.addEventListener('storage', e => { if (e.key === GEN || e.key === null) checkSignedOut(); });
  window.addEventListener('focus', checkSignedOut);
  window.addEventListener('pageshow', checkSignedOut);
  document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') checkSignedOut(); });

  /** Session over (401): sign-in form after a reload, with "Your session has expired" (Fable review; used by every page). */
  function expire() {
    clearAll();
    try { sessionStorage.setItem(KEY + '.expired', '1'); } catch { }
    location.reload();
  }

  async function api(path, opts = {}) {
    if (checkSignedOut()) throw new Error('You were signed out on this device.');   // B5 (Astra H2): before every privileged call
    const s = session();
    const headers = Object.assign({ Accept: 'application/json' }, opts.headers || {});
    if (s && s.token) headers.Authorization = 'Bearer ' + s.token;
    if (opts.body && !(opts.body instanceof Blob)) headers['Content-Type'] = 'application/json';
    let r;
    try { r = await fetch(path, Object.assign({}, opts, { headers, cache: 'no-store' })); }
    catch { throw new Error('Cannot reach the server. Check the network and try again.'); }
    if (r.status === 401 && s) { expire(); throw new Error('Your session has expired.'); }
    if (!r.ok) {
      let msg = 'The server had a problem (' + r.status + '). Please try again.';
      try { const p = await r.json(); if (p && p.title) msg = p.title; } catch { }
      throw new Error(msg);
    }
    const type = r.headers.get('Content-Type') || '';
    return type.includes('json') ? r.json() : r.text();
  }

  async function login(username, password) {
    const r = await api('/api/auth/login', { method: 'POST', body: JSON.stringify({ username, password }) });
    if (r.role !== 'Supervisor' && r.role !== 'Administrator') throw new Error('The dashboard is for supervisors and administrators.');
    r.gen = genNow() || '0';
    save(r);
    try { sessionStorage.removeItem(REG); } catch { }   // the register then opens as this person, never as whoever used it before
    return r;
  }

  const el = id => document.getElementById(id);
  const fmt = n => new Intl.NumberFormat().format(n);
  const text = (node, s) => { node.textContent = s; return node; };
  const make = (tag, cls, s) => { const n = document.createElement(tag); if (cls) n.className = cls; if (s !== undefined) n.textContent = s; return n; };

  function wireLogin(onReady) {
    const s = session();
    el('logout').addEventListener('click', () => { bumpGen(); clearAll(); location.reload(); });   // B5 (Astra H2): every tab of this browser signs out
    if (valid(s)) { el('nav').hidden = false; text(el('who'), s.displayName + ' (' + s.role + ')'); if (s.role === 'Administrator' && el('labelsLink')) el('labelsLink').hidden = false; onReady(s); return; }
    if (s && s.token && !fresh(s)) clearAll(); else clear();   // B5: a stale session takes the register's copy in this tab with it
    el('login').hidden = false;
    let expired = false;
    try { expired = sessionStorage.getItem(KEY + '.expired') === '1'; sessionStorage.removeItem(KEY + '.expired'); } catch { }
    if (expired) { text(el('loginError'), 'Your session has expired. Please sign in again.'); el('loginError').hidden = false; }
    let elsewhere = false;
    try { elsewhere = sessionStorage.getItem(KEY + '.elsewhere') === '1'; sessionStorage.removeItem(KEY + '.elsewhere'); } catch { }
    if (elsewhere) { text(el('loginError'), 'You were signed out on this device. Please sign in again.'); el('loginError').hidden = false; }
    el('user').focus();
    el('loginForm').addEventListener('submit', async ev => {
      ev.preventDefault();
      el('loginError').hidden = true;
      try { await login(el('user').value.trim(), el('pass').value); location.reload(); }
      catch (e) { text(el('loginError'), e.message); el('loginError').hidden = false; el('pass').focus(); el('pass').select(); }
    });
  }

  // ---- desktop app (installable web app) ----
  // The service worker keeps only the dashboard's own files (see sw.js); report data always comes from the server.
  if ('serviceWorker' in navigator && window.isSecureContext)
    window.addEventListener('load', () => { navigator.serviceWorker.register('sw.js').catch(() => { /* still works as a web page */ }); });
  // Edge and Chrome offer installation; show an "Install app" button where they do (hidden once installed).
  let installPrompt = null;
  window.addEventListener('beforeinstallprompt', ev => {
    ev.preventDefault(); installPrompt = ev;
    const b = document.getElementById('install'); if (b) b.hidden = false;
  });
  window.addEventListener('appinstalled', () => { const b = document.getElementById('install'); if (b) b.hidden = true; installPrompt = null; });
  document.addEventListener('DOMContentLoaded', () => {
    const b = document.getElementById('install');
    if (b) b.addEventListener('click', async () => { if (!installPrompt) return; installPrompt.prompt(); await installPrompt.userChoice; installPrompt = null; b.hidden = true; });
  });

  return { api, session, clear, expire, wireLogin, el, fmt, text, make };
})();
