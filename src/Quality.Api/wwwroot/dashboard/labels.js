// Feature #8: printable machine QR labels (administrators). QR images come from GET /api/admin/machines/{id}/qr.svg.
'use strict';
(() => {
  const { api, wireLogin, el, text, make, session, clear } = QR;
  const urls = [];

  wireLogin(async s => {
    if (s.role !== 'Administrator') {
      // Shown in the page, not hidden in the header (a supervisor reaching this page sees why it is empty).
      const card = make('section', 'card narrow'); card.append(make('h1', '', 'Machine QR labels'), make('p', 'muted', 'Printing machine labels is for administrators. Ask an administrator to print or replace a label.'));
      document.querySelector('main').append(card); return;
    }
    el('page').hidden = false;
    try {
      for (const sh of await api('/api/shops')) el('shop').append(new Option(sh.shopName, sh.id));
      el('filters').addEventListener('submit', ev => { ev.preventDefault(); load(); });
      // Changing the shop or the inactive option shows the matching labels at once, so Print never prints a stale selection.
      el('shop').addEventListener('change', load); el('inactive').addEventListener('change', load);
      el('print').addEventListener('click', () => window.print());   // enabled only once every QR image has loaded
      await load();
    } catch (e) { text(el('error'), e.message); el('error').hidden = false; }
  });

  let loadSeq = 0;
  async function load() {
    const seq = ++loadSeq;   // a second quick "Show" must not add its labels to the first one's (labels of two shops)
    el('error').hidden = true;
    urls.splice(0).forEach(u => URL.revokeObjectURL(u));
    const host = el('labels'); host.replaceChildren();
    const q = new URLSearchParams({ shopId: el('shop').value });
    if (el('inactive').value !== 'true') q.set('isActive', 'true');
    try {
      el('print').disabled = true;   // nothing to print until this selection's labels are loaded
      const machines = await api('/api/admin/machines?' + q);
      if (seq !== loadSeq) return;
      const s = session();
      if (!s) { location.reload(); return; }   // signed out meanwhile: show the sign-in form
      if (!machines.length) { host.append(make('p', 'muted', 'No machines in this shop.')); return; }
      let ready = 0;
      for (const m of machines) {
        const card = make('div', 'label');
        const img = make('img'); img.alt = `QR code for machine ${m.machineCode}`;
        card.append(img, make('div', 'code', m.machineCode), make('div', 'name', m.machineName), make('div', 'name', m.shopName + (m.isActive ? '' : ' · INACTIVE')));
        host.append(card);
        // The SVG needs the bearer token, so fetch it and show it through a blob: URL (allowed by the page's CSP).
        // B7 (Astra H3): a 401 that arrives after the person changed never ends the later session
        async function loadImage() {
          try {
            const r = await fetch(`/api/admin/machines/${m.id}/qr.svg`, { headers: { Authorization: 'Bearer ' + s.token }, cache: 'no-store' });
            if (r.status === 401 && session()?.token === s.token) QR.expire();
            if (!r.ok) throw new Error('QR image unavailable');
            const blob = await r.blob();
            if (seq !== loadSeq || session()?.token !== s.token) return;
            const u = URL.createObjectURL(blob); urls.push(u);
            img.src = u;
            await img.decode();
            if (seq === loadSeq && session()?.token === s.token && ++ready === machines.length) el('print').disabled = false;
          } catch {
            if (seq !== loadSeq || session()?.token !== s.token) return;
            const error = make('div', 'error', 'QR code could not be loaded');
            const retry = make('button', 'noprint', 'Retry');
            retry.type = 'button';
            retry.addEventListener('click', () => { error.replaceWith(img); loadImage(); }, { once: true });
            error.append(' ', retry);
            img.replaceWith(error);
          }
        }
        loadImage();
      }
    } catch (e) { if (seq === loadSeq) { text(el('error'), e.message); el('error').hidden = false; } }
  }
})();
