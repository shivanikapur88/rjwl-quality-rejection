  (() => {
    // The dashboard's load check (v30: one known implementation; build_page.js inserts this file into the page's
    // <script data-keep-inline>, so an emptied or edited inline copy can never be certified).
    // Each script part is expected by name and by the hash of its registration (#rj-parts data-parts), so a part cut short (its last-line
    // registration never runs) or a stale file under the right name is reported. v30 (Astra): each part's code is a function kept in
    // its mount's #rj-parts (rjFn); its source text (Function.prototype.toString, exactly the code that ran) must have the full SHA-256 listed in
    // #rj-parts data-code, so a part whose code was changed is reported even when its registration line was kept. Each stylesheet sets
    // --rj-css-<n> to its hash. The warning is the drawing "rjLoad" (stored empty, the dashboard type's one-writer rule); it waits 1.5 s,
    // re-checks every 1.5 s for 12 s, then every 10 s while a part is missing, and clears itself once every part has arrived. Parts that
    // ran in the wrong order are reported; when a script part is missing, the first one is named as the cause.
    // v30 (live test): the parts register on THIS mount's #rj-parts element (box.rjParts, box.rjFn), never on window: the dashboard re-mounts
    // the page in the same window when its files change, so window would still hold the earlier mount's parts. A check whose marker has
    // left the page (an earlier mount) stops and writes nothing.
    const box = document.getElementById('rj-parts'); if (!box) return;
    const want = (box.dataset.parts || '').split(' ').filter(Boolean), order = want.filter((p) => !p.startsWith('css')).map((p) => p.split(':')[0]);
    const code = Object.fromEntries((box.dataset.code || '').split(' ').filter(Boolean).map((p) => p.split(':')));
    // SHA-256 of a string's UTF-8 bytes (FIPS 180-4), for the parts' source text
    const sha256 = (str) => {
      const K = [], H = [], prime = (n) => { for (let d = 2; d * d <= n; d++) if (n % d === 0) return false; return true; };
      for (let n = 2, i = 0; i < 64; n++) if (prime(n)) { if (i < 8) H[i] = (Math.sqrt(n) % 1) * 2 ** 32 >>> 0; K[i++] = (Math.cbrt(n) % 1) * 2 ** 32 >>> 0; }
      const b = new TextEncoder().encode(str), len = ((b.length + 9 + 63) >> 6) << 6, m = new Uint8Array(len); m.set(b); m[b.length] = 0x80;
      const dv = new DataView(m.buffer); dv.setUint32(len - 4, (b.length * 8) >>> 0); dv.setUint32(len - 8, Math.floor(b.length / 0x20000000));
      const w = new Uint32Array(64), r = (x, n) => (x >>> n) | (x << (32 - n));
      for (let o = 0; o < len; o += 64) {
        for (let i = 0; i < 16; i++) w[i] = dv.getUint32(o + i * 4);
        for (let i = 16; i < 64; i++) w[i] = (w[i - 16] + (r(w[i - 15], 7) ^ r(w[i - 15], 18) ^ (w[i - 15] >>> 3)) + w[i - 7] + (r(w[i - 2], 17) ^ r(w[i - 2], 19) ^ (w[i - 2] >>> 10))) >>> 0;
        let [a, b2, c, d, e, f, g, h] = H;
        for (let i = 0; i < 64; i++) {
          const t1 = (h + (r(e, 6) ^ r(e, 11) ^ r(e, 25)) + ((e & f) ^ (~e & g)) + K[i] + w[i]) >>> 0, t2 = ((r(a, 2) ^ r(a, 13) ^ r(a, 22)) + ((a & b2) ^ (a & c) ^ (b2 & c))) >>> 0;
          h = g; g = f; f = e; e = (d + t1) >>> 0; d = c; c = b2; b2 = a; a = (t1 + t2) >>> 0;
        }
        H.splice(0, 8, ...[a, b2, c, d, e, f, g, h].map((x, i) => (H[i] + x) >>> 0));
      }
      return H.map((x) => x.toString(16).padStart(8, '0')).join('');
    };
    const seen = {}, codeOk = (id) => { const fn = (box.rjFn || {})[id]; if (typeof fn !== 'function' || !code[id]) return false;
      if (!(id in seen)) seen[id] = sha256(Function.prototype.toString.call(fn)) === code[id]; return seen[id]; };
    const missing = () => { const got = box.rjParts || [];
      return want.filter((p) => { const [id, h] = p.split(':'); return id.startsWith('css') ? getComputedStyle(box).getPropertyValue('--rj-' + id).trim().replace(/["']/g, '') !== h : !got.includes(p) || !codeOk(id); }).map((p) => p.split(':')[0]); };
    const ran = () => (box.rjParts || []).map((p) => p.split(':')[0]).filter((id) => order.includes(id));
    const say = (el) => { const m = missing(), r = ran(), swapped = !m.length && r.some((id, i) => id !== order[i]);
      if (!m.length && !swapped) { el.textContent = ''; el.style.display = 'none'; return true; }
      const css = m.filter((id) => id.startsWith('css')), js = m.filter((id) => !id.startsWith('css'));
      const what = [css.length ? `the stylesheet (${css.join(', ')})` : '', js.length ? `part ${js[0]}` + (js.length > 1 ? `, and the parts after it that need it (${js.slice(1).join(', ')})` : '') : ''].filter(Boolean).join(' and ');
      el.textContent = swapped ? `Parts of this dashboard ran in the wrong order (${r.join(', ')}), so figures below may be wrong. Reload the page. If this stays, tell the dashboard's editor.`
        : `Part of this dashboard did not load or did not run completely, or is not the published version: ${what}. Figures below may be missing, incomplete or wrong. Reload the page. If this stays, tell the dashboard's editor.`;
      el.style.display = 'block'; return false; };
    const t0 = Date.now(); let timer = null, target = null;
    const tick = () => { timer = null; if (!box.isConnected || !target || say(target)) return; timer = setTimeout(tick, Date.now() - t0 < 12000 ? 1500 : 10000); };
    dash.draw('rjLoad', (el) => { if (!box.isConnected) return; target = el; if (!timer) timer = setTimeout(tick, Math.max(0, 1500 - (Date.now() - t0))); });
    // When a part is missing, a drawing that needs it can throw before "rjLoad" is reached; the warning must not depend on that, so if the
    // drawing has not run after 1.5 s the check takes its element itself (a write outside a drawing, made only when the page is broken).
    setTimeout(() => { if (!target && box.isConnected) { target = document.getElementById('rj-loadfail'); if (target && !timer) tick(); } }, 1500);
  })();
