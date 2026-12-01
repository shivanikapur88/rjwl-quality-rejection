// Records DOM writes made outside any [data-draw] element (the dashboard type's "one writer" rule allows only listening and setting
// class/style/hidden/open/disabled/checked/selected/value/tabindex/aria-* there). Usage: node v29stray.js <page.html> [wait ms]
const { chromium } = require('playwright');
(async () => { const b = await chromium.launch(); const p = await b.newPage({ viewport: { width: 1366, height: 900 } }); const e = []; p.on('pageerror', (x) => e.push(x.message));
  await p.addInitScript(() => { window.__stray = []; const ok = /^(class|style|hidden|open|disabled|checked|selected|value|tabindex|aria-.*)$/;
    const desc = (n) => { if (!n || n.nodeType !== 1) n = n && n.parentElement; const parts = []; for (let x = n; x && parts.length < 4; x = x.parentElement) parts.push(x.tagName.toLowerCase() + (x.id ? '#' + x.id : '') + (x.className && typeof x.className === 'string' ? '.' + x.className.split(' ')[0] : '')); return parts.join(' < '); };
    const inDraw = (n) => { const el = n && (n.nodeType === 1 ? n : n.parentElement); return !!(el && el.closest('[data-draw]')); };
    new MutationObserver((ms) => { for (const m of ms) { if (!document.querySelector('.rj')) continue; if (m.type === 'attributes' && ok.test(m.attributeName)) continue; if (inDraw(m.target)) continue;
      const added = m.type === 'childList' ? [...m.addedNodes].map((x) => x.nodeName).join(',') : ''; window.__stray.push({ type: m.type, attr: m.attributeName, target: desc(m.target), added }); } })
      .observe(document, { subtree: true, childList: true, attributes: true, characterData: true }); });
  await p.goto('file://' + process.argv[2]); await p.waitForTimeout(+(process.argv[3] || 4000));
  const r = await p.evaluate(() => window.__stray); const c = {}; for (const x of r) { const k = JSON.stringify(x); c[k] = (c[k] || 0) + 1; }
  console.log(JSON.stringify({ errs: e, stray: Object.entries(c).map(([k, n]) => ({ n, ...JSON.parse(k) })) }, null, 1)); await b.close(); })();
