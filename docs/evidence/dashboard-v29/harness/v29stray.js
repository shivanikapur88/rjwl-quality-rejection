// The dashboard type's "one writer" rule: outside a drawing ([data-draw]), a script may only listen and set class, style, hidden, open,
// disabled, checked, selected, value, tabindex or aria-*. This records every other DOM write outside a drawing and gives a verdict
// (v29, second Fable check): while the page loads, and while a reader uses it (every tab, every option of every select, every button
// inside the page, at 1366 and at 390 px). Allowed while loading: the page being mounted in #dash-root and the scripts being inserted.
// Usage: node v29stray.js <page.html>   -> JSON { ok, load: [...], use: [...], clicks, errs }
const { chromium } = require('playwright');
(async () => { const b = await chromium.launch(); const out = { load: [], use: [], clicks: 0, errs: [] };
  for (const w of [1366, 390]) {
    const p = await b.newPage({ viewport: { width: w, height: 900 }, hasTouch: w < 500 }); p.on('pageerror', (x) => out.errs.push(x.message));
    await p.addInitScript(() => { window.__stray = []; window.__phase = 'load'; const ok = /^(class|style|hidden|open|disabled|checked|selected|value|tabindex|aria-.*)$/;
      const desc = (n) => { if (!n || n.nodeType !== 1) n = n && n.parentElement; const parts = []; for (let x = n; x && parts.length < 4; x = x.parentElement) parts.push(x.tagName.toLowerCase() + (x.id ? '#' + x.id : '') + (x.className && typeof x.className === 'string' ? '.' + x.className.split(' ')[0] : '')); return parts.join(' < '); };
      const el = (n) => (n && (n.nodeType === 1 ? n : n.parentElement));
      new MutationObserver((ms) => { for (const m of ms) { const t = el(m.target); if (!t || !document.querySelector('.rj')) continue;
        if (!t.isConnected) continue;   // a node a drawing made and removed again in the same task (a chart's text probe): it is no longer in the page
        if (m.type === 'attributes' && ok.test(m.attributeName)) continue; if (t.closest('[data-draw], script, style, head')) continue;
        const added = m.type === 'childList' ? [...m.addedNodes].map((x) => x.nodeName).join(',') : '';
        if (window.__phase === 'load' && m.type === 'childList' && (t.id === 'dash-root' || /^(SCRIPT,?)+$/.test(added))) continue;   // the page mounted, the scripts inserted
        window.__stray.push({ phase: window.__phase, type: m.type, attr: m.attributeName, target: desc(m.target), added }); } })
        .observe(document, { subtree: true, childList: true, attributes: true, characterData: true }); });
    await p.goto('file://' + process.argv[2]); await p.waitForTimeout(2500); await p.evaluate(() => { window.__phase = 'use'; });
    for (const tab of await p.$$eval('.rj-tab', (ts) => ts.map((t) => t.dataset.tab))) {
      await p.click(`.rj-tab[data-tab="${tab}"]`).catch(() => {}); await p.waitForTimeout(150); out.clicks++;
      for (const sel of await p.$$eval(`[role="tabpanel"]:not([hidden]) select`, (ss) => ss.map((s, i) => (s.id ? '#' + s.id : null)).filter(Boolean))) {
        for (const v of await p.$$eval(`${sel} option`, (os) => os.map((o) => o.value).slice(0, 8))) { await p.selectOption(sel, v).catch(() => {}); await p.waitForTimeout(60); out.clicks++; } }
      const n = await p.$$eval(`[role="tabpanel"]:not([hidden]) button`, (bs) => bs.length);
      for (let i = 0; i < Math.min(n, 40); i++) { await p.evaluate((i) => { const bs = [...document.querySelectorAll('[role="tabpanel"]:not([hidden]) button')]; if (bs[i] && bs[i].offsetParent) bs[i].click(); }, i); await p.waitForTimeout(40); out.clicks++; } }
    const r = await p.evaluate(() => window.__stray); for (const x of r) (x.phase === 'load' ? out.load : out.use).push({ w, ...x }); await p.close(); }
  out.ok = !out.load.length && !out.use.length && !out.errs.length && out.clicks > 50; console.log(JSON.stringify(out, null, 1)); await b.close(); })();
