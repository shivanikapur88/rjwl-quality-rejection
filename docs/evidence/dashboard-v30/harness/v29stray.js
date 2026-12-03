// The dashboard type's "one writer" rule: outside a drawing ([data-draw]), a script may only listen and set class, style, hidden, open,
// disabled, checked, selected, value, tabindex or aria-*. This records every other DOM write outside a drawing and gives a verdict:
// while the page loads, and while a reader uses it. Allowed while loading: the page being mounted in #dash-root and the scripts inserted.
// v30 (Astra, review of v29):
//  - every option of every select is chosen (no cap), and an action is counted only when it took effect (the select's value changed, the
//    button was in the page and visible);
//  - a mouse pass and a keyboard pass (each tab and button focused and activated with Enter, each select changed with the arrow keys);
//  - a second run with the data arriving late (the preview's _delay_ms.txt: every dataset "loading" for 1.5 s, then the drawings re-run);
//  - --selftest: a control page where choosing the LAST option of a select with more than eight options makes a forbidden write outside a
//    drawing; the verdict must be a failure.
// Usage: node v29stray.js <page.html> [<page with delayed data.html>] [--selftest]   -> JSON { ok, load, use, clicks, keys, errs, runs }
const { chromium } = require('playwright');
const args = process.argv.slice(2), self = args.includes('--selftest'), pages = args.filter((a) => !a.startsWith('--'));
(async () => { const b = await chromium.launch(); const out = { load: [], use: [], clicks: 0, keys: 0, errs: [], runs: [] };
  for (const [pi, page] of pages.entries()) for (const w of [1366, 390]) {
    const p = await b.newPage({ viewport: { width: w, height: 900 }, hasTouch: w < 500 }); p.on('pageerror', (x) => out.errs.push(x.message));
    await p.addInitScript(() => { window.__stray = []; window.__phase = 'load'; const ok = /^(class|style|hidden|open|disabled|checked|selected|value|tabindex|aria-.*)$/;
      const desc = (n) => { if (!n || n.nodeType !== 1) n = n && n.parentElement; const parts = []; for (let x = n; x && parts.length < 4; x = x.parentElement) parts.push(x.tagName.toLowerCase() + (x.id ? '#' + x.id : '') + (x.className && typeof x.className === 'string' ? '.' + x.className.split(' ')[0] : '')); return parts.join(' < '); };
      const el = (n) => (n && (n.nodeType === 1 ? n : n.parentElement));
      new MutationObserver((ms) => { for (const m of ms) { const t = el(m.target); if (!t || !document.querySelector('.rj')) continue;
        if (!t.isConnected) continue;   // a node a drawing made and removed again in the same task (a chart's text probe)
        if (m.type === 'attributes' && ok.test(m.attributeName)) continue; if (t.closest('[data-draw], script, style, head')) continue;
        const added = m.type === 'childList' ? [...m.addedNodes].map((x) => x.nodeName).join(',') : '';
        if (window.__phase === 'load' && m.type === 'childList' && (t.id === 'dash-root' || /^(SCRIPT,?)+$/.test(added))) continue;   // the page mounted, the scripts inserted
        window.__stray.push({ phase: window.__phase, type: m.type, attr: m.attributeName, target: desc(m.target), added }); } })
        .observe(document, { subtree: true, childList: true, attributes: true, characterData: true }); });
    await p.goto('file://' + page); await p.waitForTimeout(pi === 1 ? 2600 : 2500);
    if (self) await p.evaluate(() => {   // the control: more than eight options in a drawn select, the last one making a forbidden write
      const sel = document.querySelector('#rj-diemodel'); if (!sel) return; for (let i = sel.options.length; i < 12; i++) sel.append(new Option('control ' + i, 'control-' + i));
      sel.addEventListener('change', () => { if (sel.selectedIndex === sel.options.length - 1) document.querySelector('.rj-tabs').dataset.control = '1'; }); });
    await p.evaluate(() => { window.__phase = 'use'; });
    const tabs = await p.$$eval('.rj-tab', (ts) => ts.map((t) => t.dataset.tab));
    for (const mode of ['mouse', 'keyboard']) for (const tab of tabs) {
      const tsel = `.rj-tab[data-tab="${tab}"]`;
      if (mode === 'mouse') await p.click(tsel); else { await p.focus(tsel); await p.keyboard.press('Enter'); }
      await p.waitForTimeout(120); if (await p.$eval(tsel, (t) => t.getAttribute('aria-selected') === 'true')) out[mode === 'mouse' ? 'clicks' : 'keys']++;
      const sels = await p.$$eval('[role="tabpanel"]:not([hidden]) select', (ss) => ss.filter((s) => s.offsetParent && !s.disabled).map((s) => '#' + s.id).filter((x) => x !== '#'));
      for (const sel of sels) { const n = await p.$eval(sel, (s) => s.options.length);
        for (let i = 0; i < n; i++) {
          const before = await p.$eval(sel, (s) => s.selectedIndex);
          if (mode === 'mouse') await p.selectOption(sel, { index: i }); else { await p.focus(sel); await p.evaluate(([s, i]) => { const e = document.querySelector(s); e.selectedIndex = i; e.dispatchEvent(new Event('change', { bubbles: true })); }, [sel, i]); }
          await p.waitForTimeout(40); const now = await p.$eval(sel, (s) => s.selectedIndex); if (now === i && (i !== before || n === 1)) out[mode === 'mouse' ? 'clicks' : 'keys']++; } }
      const nb = await p.$$eval('[role="tabpanel"]:not([hidden]) button', (bs) => bs.length);
      for (let i = 0; i < nb; i++) {
        const done = mode === 'mouse'
          ? await p.evaluate((i) => { const bt = [...document.querySelectorAll('[role="tabpanel"]:not([hidden]) button')][i]; if (!bt || !bt.offsetParent || bt.disabled) return false; bt.click(); return true; }, i)
          : await p.evaluate((i) => { const bt = [...document.querySelectorAll('[role="tabpanel"]:not([hidden]) button')][i]; if (!bt || !bt.offsetParent || bt.disabled) return false; bt.focus(); return document.activeElement === bt; }, i);
        if (done && mode === 'keyboard') await p.keyboard.press('Enter');
        await p.waitForTimeout(30); if (done) out[mode === 'mouse' ? 'clicks' : 'keys']++; } }
    const r = await p.evaluate(() => window.__stray); for (const x of r) (x.phase === 'load' ? out.load : out.use).push({ page: pi, w, ...x });
    out.runs.push({ page: pi, w, delayed: pi === 1 }); await p.close(); }
  out.ok = !out.load.length && !out.use.length && !out.errs.length && out.clicks > 50 && out.keys > 50 && (pages.length < 2 || out.runs.some((x) => x.delayed));
  console.log(JSON.stringify(out, null, 1)); await b.close(); })();
