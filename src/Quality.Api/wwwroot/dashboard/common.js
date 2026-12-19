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
  // B6 (Astra H3): a sign-out is also announced on a BroadcastChannel, which reaches the other tabs when the storage key cannot be
  // written; bumpGen says whether the key was written, so the page can tell the person when the other tabs may not know.
  const BC = (() => { try { return new BroadcastChannel('qr.device'); } catch { return null; } })();
  // B7 (Astra H4): sign-outs are ordered by their generation, never by this computer's clock. Every generation this page has learnt
  // of is remembered; a sign-in records those known when it began, and a broadcast of any other ends the session or the sign-in.
  const seenGens = new Set();
  const noteGen = g => { if (g) seenGens.add(g); };
  let visit = 0;   // moves on at every sign-out seen here: a sign-in on its way when it moves is refused
  const bumpGen = () => {
    const g = Date.now().toString(36) + '.' + Math.random().toString(36).slice(2, 8);
    let ok = false;
    noteGen(g); visit++;
    try { localStorage.setItem(GEN, g); ok = localStorage.getItem(GEN) === g; } catch { }
    try { if (BC) BC.postMessage({ signout: g }); } catch { }
    return ok;
  };
  // B6 (Astra H3): a generation that cannot be read is not a verified one: no session is treated as current without it
  const fresh = s => { if (!s) return true; const g = genNow(); return g !== null && (s.gen || '0') === g; };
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
  // B8 (Astra M2) / B9 (Astra M4): a sign-out this tab already learnt of is old news, whether it comes again as a storage event or
  // as a broadcast: a sign-in begun after it is not refused by a late copy of it. Both deliveries go through this ONE check.
  function signoutNews(g) {
    if (!g) return true;
    const s = session();
    const known = seenGens.has(g) || !!(s && s.token && (s.gen === g || (Array.isArray(s.seen) && s.seen.includes(g))));
    noteGen(g);
    if (known) return false;
    visit++;
    return true;
  }
  window.addEventListener('storage', e => { if (e.key === GEN || e.key === null) { if (e.key === GEN) signoutNews(e.newValue); checkSignedOut(); } });
  if (BC) BC.onmessage = e => {
    const g = e.data && e.data.signout; if (!g) return;
    const s = session();
    if (signoutNews(g) && s && s.token) endedElsewhere();
  };
  window.addEventListener('focus', checkSignedOut);
  window.addEventListener('pageshow', checkSignedOut);
  document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') checkSignedOut(); });

  /** Session over (401): sign-in form after a reload, with "Your session has expired" (Fable review; used by every page). */
  function expire() {
    clearAll();
    try { sessionStorage.setItem(KEY + '.expired', '1'); } catch { }
    location.reload();
  }

  // B6 (Astra H2): an answer that arrives after the person on this page changed (signed out here or in another tab, or signed in
  // again) is dropped: nothing after it runs, so it can neither draw the earlier person's data nor end the new session with a 401
  const dropped = () => new Promise(() => { });
  const sameSession = s => { const now = session(); return (!s && !now) || !!(s && now && s.token === now.token); };
  async function api(path, opts = {}, binary = false) {
    if (checkSignedOut()) throw new Error('You were signed out on this device.');   // B5 (Astra H2): before every privileged call
    const s = session();
    const headers = Object.assign({ Accept: 'application/json' }, opts.headers || {});
    if (s && s.token) headers.Authorization = 'Bearer ' + s.token;
    if (opts.body && !(opts.body instanceof Blob)) headers['Content-Type'] = 'application/json';
    let r;
    try { r = await fetch(path, Object.assign({}, opts, { headers, cache: 'no-store' })); }
    catch { if (s && !sameSession(s)) return dropped(); throw new Error('Cannot reach the server. Check the network and try again.'); }
    if (s && (!sameSession(s) || !fresh(session()))) return dropped();
    // B7 (Astra H3): the body is read first, and the person is checked again once it has arrived: a body that outlives a sign-out
    // or a new sign-in is dropped like a late answer, and a late 401 never ends the session that came after it
    let body;
    try { body = binary && r.ok ? await r.blob() : await r.text(); }
    catch { if (s && (!sameSession(s) || !fresh(session()))) return dropped(); throw new Error('Cannot reach the server. Check the network and try again.'); }
    if (s && (!sameSession(s) || !fresh(session()))) return dropped();
    if (r.status === 401 && s) { expire(); throw new Error('Your session has expired.'); }
    const type = r.headers.get('Content-Type') || '';
    const parsed = () => { if (!body) return null; return JSON.parse(body); };
    if (!r.ok) {
      const msg = 'The server had a problem (' + r.status + '). Please try again.';
      let problem;
      try { problem = parsed(); } catch { }
      const error = new Error(problem?.title || msg);
      error.status = r.status;
      error.code = problem?.code;
      throw error;
    }
    if (binary && !(body instanceof Blob && type.includes('spreadsheetml.sheet'))) throw new Error('Excel report unavailable.');
    return type.includes('json') ? parsed() : body;
  }

  async function login(username, password) {
    // B6 (Astra H2, H3): the sign-in is bound to the sign-out generation read BEFORE it is sent. A sign-out in another tab while it
    // was on its way ends it; a browser that cannot keep the generation cannot sign in safely on a shared device.
    noteGen(genNow());
    const g0 = genNow(), v0 = visit, seen = [...seenGens];
    if (g0 === null) throw new Error('This browser blocks the site storage the dashboard needs to sign out safely on a shared device. Allow site data for this site, then sign in.');
    const r = await api('/api/auth/login', { method: 'POST', body: JSON.stringify({ username, password }) });
    if (genNow() !== g0 || visit !== v0) throw new Error('You were signed out on this device while signing in. Please sign in again.');
    if (r.role !== 'Supervisor' && r.role !== 'Administrator') throw new Error('The dashboard is for supervisors and administrators.');
    r.gen = g0; r.seen = seen; r.signedAt = Date.now();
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
    el('logout').addEventListener('click', () => {   // B5 (Astra H2): every tab of this browser signs out
      const told = bumpGen(); clearAll();
      if (!told) try { sessionStorage.setItem(KEY + '.untold', '1'); } catch { }   // B6 (Astra H3): the person is told
      location.reload();
    });
    if (valid(s)) { el('nav').hidden = false; text(el('who'), s.displayName + ' (' + s.role + ')'); if (s.role === 'Administrator' && el('labelsLink')) el('labelsLink').hidden = false; onReady(s); return; }
    if (s && s.token && !fresh(s)) clearAll(); else clear();   // B5: a stale session takes the register's copy in this tab with it
    el('login').hidden = false;
    let expired = false;
    try { expired = sessionStorage.getItem(KEY + '.expired') === '1'; sessionStorage.removeItem(KEY + '.expired'); } catch { }
    if (expired) { text(el('loginError'), 'Your session has expired. Please sign in again.'); el('loginError').hidden = false; }
    let elsewhere = false;
    try { elsewhere = sessionStorage.getItem(KEY + '.elsewhere') === '1'; sessionStorage.removeItem(KEY + '.elsewhere'); } catch { }
    if (elsewhere) { text(el('loginError'), 'You were signed out on this device. Please sign in again.'); el('loginError').hidden = false; }
    let untold = false;
    try { untold = sessionStorage.getItem(KEY + '.untold') === '1'; sessionStorage.removeItem(KEY + '.untold'); } catch { }
    if (untold) { text(el('loginError'), 'Signed out here, but this browser could not tell its other tabs. Close any other dashboard or register tab.'); el('loginError').hidden = false; }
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
