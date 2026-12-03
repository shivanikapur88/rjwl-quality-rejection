// Dashboard v33 phone and tablet audit (owner's request, 2 Dec), on a page built from SYNTHETIC tables. Complements v29design.js
// (D1 sideways scroll 360-1366, D2 text >= 12 px, D3 44 px targets on a 390 px touch phone).
// Usage: node v33mobile.js <page.html> <shots dir>
// M1 no sideways page scroll on any tab, on real device profiles (touch, device pixel ratio) in portrait and landscape, and at 320 px.
// M2 nothing visible is cut off at the viewport's left or right edge, unless it sits in a container the reader can scroll sideways.
// M3 text is not clipped inside its own box (scrollWidth > clientWidth with overflow hidden and no ellipsis).
// M4 chart labels (SVG text) do not overlap one another in any chart.
// M5 every visible button, link, select, input and tab is at least 44 px high on a touch phone profile (all profiles here).
// M6 the sticky tab rail takes at most a quarter of the screen height (landscape phones included).
// M8 (v35, Astra review of v33) the dialog POPULATED with a checked synthetic workbook (its figures, checks and, when they differ, the
//    confirmation): it fits the screen, the confirmation and both footer buttons can be reached by scrolling the dialog (touch) and by
//    the keyboard (Tab), and after the phone is rotated with the dialog open it still fits and its footer is still reachable.
// M7 the Upload sheets dialog fits the screen: its heading and close button are visible on opening, its content scrolls inside it, and its
//    controls are at least 44 px high.
const { chromium, devices } = require('playwright'); const fs = require('fs'); const path = require('path');
const [,, page, shots, wbk] = process.argv;   // v35: wbk, a synthetic workbook, populates the dialog (M8) fs.mkdirSync(shots, { recursive: true });
const PROFILES = [
  ['320 portrait', { viewport: { width: 320, height: 640 }, deviceScaleFactor: 2, isMobile: true, hasTouch: true }],
  ['Galaxy S8', devices['Galaxy S8']], ['iPhone SE', devices['iPhone SE']], ['iPhone 13', devices['iPhone 13']], ['Pixel 7', devices['Pixel 7']],
  ['iPhone 14 Pro Max', devices['iPhone 14 Pro Max']], ['iPhone 13 landscape', devices['iPhone 13 landscape']], ['Pixel 7 landscape', devices['Pixel 7 landscape']],
  ['iPad Mini', devices['iPad Mini']], ['iPad Mini landscape', devices['iPad Mini landscape']]];
const stub = () => { window.claude = { use: async (n) => (n === 'user' ? { canEdit: async () => true, id: async () => 'u-test-editor' } : n === 'assets' ? { upload: async () => { throw new Error('test: no uploads'); } } : n === 'db' ? {} : null) }; };
(async () => { const b = await chromium.launch(); const out = { profiles: {}, errs: [] };
  for (const [name, prof] of PROFILES) { const ctx = await b.newContext({ ...prof }); await ctx.addInitScript(stub); const p = await ctx.newPage(); p.on('pageerror', (e) => out.errs.push(name + ': ' + e.message));
    await p.goto('file://' + page); await p.waitForTimeout(1200); const vp = p.viewportSize(); const res = { vp, tabs: {} };
    const tabs = await p.evaluate(() => [...document.querySelectorAll('.rj-tab[data-tab]')].map((t) => t.dataset.tab));
    for (const tab of tabs) { await p.click(`.rj-tab[data-tab="${tab}"]`); await p.waitForTimeout(500);
      const r = await p.evaluate(() => { const W = innerWidth, H = innerHeight, o = { sw: document.documentElement.scrollWidth, cut: [], clipped: [], overlap: [], small: [] };
        const vis = (el) => { if (el.closest('[hidden],.rj-vh')) return false; const cs = getComputedStyle(el); if (cs.display === 'none' || cs.visibility === 'hidden' || +cs.opacity === 0) return false; const r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0; };
        const name = (el) => (el.id ? '#' + el.id : el.tagName.toLowerCase() + '.' + String(el.className && el.className.baseVal !== undefined ? el.className.baseVal : el.className).split(' ')[0]) + ' "' + (el.textContent || '').trim().slice(0, 30) + '"';
        const scroller = (el) => { for (let a = el.parentElement; a && a !== document.body; a = a.parentElement) { const cs = getComputedStyle(a); if (/(auto|scroll)/.test(cs.overflowX) && a.scrollWidth > a.clientWidth) return true; } return false; };
        const clipper = (el) => { for (let a = el.parentElement; a && a !== document.body; a = a.parentElement) { const cs = getComputedStyle(a); if (/(hidden|clip)/.test(cs.overflowX) || (a.tagName === 'svg' && cs.overflow !== 'visible')) return a; } return null; };
        for (const el of document.querySelectorAll('.rj *')) { if (el.closest('svg') && el.tagName !== 'text' && el.tagName !== 'svg') continue; if (!vis(el)) continue;
          const r = el.getBoundingClientRect(); const own = [...el.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim());
          if ((r.right > W + 1 || r.left < -1) && (own || /^(BUTTON|INPUT|SELECT|A|IMG|svg|text)$/i.test(el.tagName)) && !scroller(el)) {
            const c = clipper(el); const cr = c && c.getBoundingClientRect(); if (!c || cr.right > W + 1 || cr.left < -1 || (r.left < cr.right && r.right > cr.left && (r.right > cr.right + 1 || r.left < cr.left - 1))) o.cut.push(name(el) + ` [${Math.round(r.left)},${Math.round(r.right)}]`); }
          if (own && el.tagName !== 'text' && el.scrollWidth > el.clientWidth + 1 && el.clientWidth > 0) { const cs = getComputedStyle(el); if (/(hidden|clip)/.test(cs.overflowX) && cs.textOverflow !== 'ellipsis') o.clipped.push(name(el)); } }
        for (const svg of document.querySelectorAll('.rj svg')) { if (!vis(svg)) continue; const ts = [...svg.querySelectorAll('text')].filter(vis).map((t) => ({ t, r: t.getBoundingClientRect() }));
          for (let i = 0; i < ts.length; i++) for (let j = i + 1; j < ts.length; j++) { const a = ts[i].r, c = ts[j].r; const ox = Math.min(a.right, c.right) - Math.max(a.left, c.left), oy = Math.min(a.bottom, c.bottom) - Math.max(a.top, c.top);
            if (ox > 1 && oy > 1) o.overlap.push(`"${ts[i].t.textContent.trim().slice(0, 20)}" × "${ts[j].t.textContent.trim().slice(0, 20)}" (${(svg.closest('[data-draw]') || svg).getAttribute('data-draw') || ''})`); } }
        for (const el of document.querySelectorAll('.rj button, .rj select, .rj a[href], .rj [role="button"], .rj [role="tab"], .rj input:not([type=hidden]), .rj summary')) {
          if (!vis(el) || el.closest('svg')) continue; const r = el.getBoundingClientRect(); const t = el.type === 'checkbox' || el.type === 'radio' ? (el.closest('label') || el).getBoundingClientRect() : r; if (t.height < 43.5) o.small.push(name(el) + ` ${Math.round(t.width)}×${Math.round(t.height)}`); }
        const nav = document.querySelector('.rj-nav'); o.nav = nav ? Math.round(nav.getBoundingClientRect().height) : 0; o.navShare = o.nav / H; return o; });
      res.tabs[tab] = r; }
    // M7 the upload dialog
    await p.click('.rj-tab[data-tab="' + tabs[0] + '"]'); await p.waitForTimeout(200);
    const up = await p.$('#upload-sheets'); if (up && await up.isVisible()) { await up.click(); await p.waitForTimeout(500);
      res.dialog = await p.evaluate(() => { const d = document.getElementById('upload-dialog'); if (!d || !d.open) return { open: false }; const r = d.getBoundingClientRect(), H = innerHeight, W = innerWidth;
        const head = document.getElementById('upload-title'), hr = head && head.getBoundingClientRect(); const close = [...d.querySelectorAll('button')].find((x) => /close|cancel/i.test(x.textContent + ' ' + (x.getAttribute('aria-label') || ''))); const cr = close && close.getBoundingClientRect();
        return { open: true, fits: r.top >= -1 && r.left >= -1 && r.right <= W + 1 && r.bottom <= H + 1, headVisible: !!hr && hr.top >= 0 && hr.bottom <= H, closeVisible: !!cr && cr.top >= 0 && cr.bottom <= H && cr.right <= W, scrolls: d.scrollHeight <= d.clientHeight + 1 || /(auto|scroll)/.test(getComputedStyle(d).overflowY), box: [Math.round(r.left), Math.round(r.top), Math.round(r.width), Math.round(r.height)],
        small: [...d.querySelectorAll('button, select, input:not([type=hidden])')].filter((x) => x.getBoundingClientRect().height > 0).map((x) => { const b = (x.type === 'checkbox' || x.type === 'file' ? (x.closest('label') || x) : x).getBoundingClientRect(); return b.height < 43.5 ? (x.id || x.textContent.trim().slice(0, 20)) + ' ' + Math.round(b.width) + '×' + Math.round(b.height) : null; }).filter(Boolean) }; });
      await p.screenshot({ path: path.join(shots, `dialog_${name.replace(/ /g, '_')}.png`) }); await p.keyboard.press('Escape'); } else res.dialog = { open: false, reason: 'no Upload sheets button' };
    // M8: populated dialog
    if (wbk && up && await up.isVisible()) { await up.click(); await p.waitForTimeout(300); await p.setInputFiles('#upload-file', wbk);
      await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(window.RJUP.phase), null, { timeout: 60000 }).catch(() => {});
      const reach = () => p.evaluate(() => { const d = document.getElementById('upload-dialog'); if (!d || !d.open) return { open: false }; const W = innerWidth, H = innerHeight, dr = d.getBoundingClientRect();
        const ids = ['upload-accept-diff', 'upload-apply'], els = ids.map((i) => document.getElementById(i)).filter((e) => e && e.offsetParent).concat([...d.querySelectorAll('.rj-dialog-actions button')].slice(0, 1));
        const seen = els.map((e) => { e.scrollIntoView({ block: 'nearest' }); const r = e.getBoundingClientRect(), c = (e.closest('label') || e).getBoundingClientRect();
          return { id: e.id || e.textContent.trim(), inView: r.top >= -1 && r.bottom <= H + 1 && r.left >= -1 && r.right <= W + 1 && r.top >= dr.top - 1 && r.bottom <= dr.bottom + 1, h: Math.round(c.height) }; });
        return { open: true, phase: window.RJUP.phase, fits: dr.top >= -1 && dr.left >= -1 && dr.right <= W + 1 && dr.bottom <= H + 1, checks: d.querySelectorAll('.rj-up-checks li').length, seen }; });
      const tabTo = () => p.evaluate(async () => { const d = document.getElementById('upload-dialog'); const want = new Set(['upload-accept-diff', 'upload-apply']); const got = new Set();
        const f = [...d.querySelectorAll('button, input, [tabindex]:not([tabindex="-1"]), label')].filter((e) => e.offsetParent && !e.disabled); return f.map((e) => e.id || e.tagName); });
      const before = await reach(); const order = await tabTo();
      let kb = []; await p.evaluate(() => { const d = document.getElementById('upload-dialog'); (d.querySelector('input,button') || d).focus(); });
      for (let i = 0; i < 30; i++) { await p.keyboard.press('Tab'); const id = await p.evaluate(() => (document.activeElement && (document.activeElement.id || document.activeElement.textContent.trim().slice(0, 12))) || ''); kb.push(id); }
      // v36 (Astra): tick the confirmation by keyboard; focus stays on it, and Tab then reaches an ENABLED Replace
      let tick = null; if (before.phase === 'differs') { await p.focus('#upload-accept-diff'); await p.keyboard.press('Space'); await p.waitForTimeout(200);
        const kept = await p.evaluate(() => document.activeElement && document.activeElement.id === 'upload-accept-diff' && document.activeElement.checked); let reached = false;
        for (let i = 0; i < 6 && !reached; i++) { await p.keyboard.press('Tab'); reached = await p.evaluate(() => document.activeElement && document.activeElement.id === 'upload-apply' && !document.activeElement.disabled); }
        tick = { kept, reached }; }
      const vp0 = p.viewportSize(); await p.setViewportSize({ width: vp0.height, height: vp0.width }); await p.waitForTimeout(500); const rotated = await reach(); await p.setViewportSize(vp0); await p.waitForTimeout(300);
      res.populated = { before, rotated, kb: [...new Set(kb)], order, tick };
      await p.screenshot({ path: path.join(shots, `dialogfull_${name.replace(/ /g, '_')}.png`) }); await p.keyboard.press('Escape'); await p.waitForTimeout(200); }
    if (['320 portrait', 'iPhone 13', 'iPhone 13 landscape', 'iPad Mini'].includes(name)) for (const tab of tabs) { await p.click(`.rj-tab[data-tab="${tab}"]`); await p.waitForTimeout(400); await p.screenshot({ path: path.join(shots, `${name.replace(/ /g, '_')}_${tab}.png`), fullPage: true }); }
    out.profiles[name] = res; await ctx.close(); }
  const ok = {}; for (const [n, r] of Object.entries(out.profiles)) { const t = Object.values(r.tabs);
    ok[n] = { M1: t.every((x) => x.sw <= r.vp.width), M2: t.every((x) => !x.cut.length), M3: t.every((x) => !x.clipped.length), M4: t.every((x) => !x.overlap.length), M5: t.every((x) => !x.small.length), M6: t.every((x) => x.navShare <= 0.25), M7: !!(r.dialog && r.dialog.open && r.dialog.fits && r.dialog.headVisible && r.dialog.closeVisible && r.dialog.scrolls && !r.dialog.small.length),
      M8: !wbk || !!(r.populated && ['checked', 'differs'].includes(r.populated.before.phase) && r.populated.before.checks > 0 && [r.populated.before, r.populated.rotated].every((x) => x.open && x.fits && x.seen.length >= 2 && x.seen.every((e) => e.inView && e.h >= 43.5))
        && (r.populated.before.phase !== 'differs' || (r.populated.kb.includes('upload-accept-diff') && r.populated.tick && r.populated.tick.kept && r.populated.tick.reached)) && r.populated.kb.some((k) => k === 'Close')) }; }
  out.ok = ok; out.all = Object.values(ok).every((o) => Object.values(o).every(Boolean)) && !out.errs.length;
  console.log(JSON.stringify(out, null, 1)); await b.close(); })();
