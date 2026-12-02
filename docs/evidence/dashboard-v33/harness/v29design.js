// Dashboard v26 design checks from the Fable check, on a page built from SYNTHETIC tables. Usage: node v26design.js <page.html>
// D1 no sideways page scroll on any tab at 360, 390, 768, 1024 and 1366 px, light and dark (prefers-color-scheme emulated).
// D2 no visible text under 12 px on any tab (HTML and SVG text), at 390, 1024 and 1366 px (v29: 1024 added).
// D3 on a touch phone (390 px, coarse pointer), every visible button, select, link and chip on every tab is at least 44 px high, and
//    every clickable grid cell (td[data-k]) at least 44 × 44 px (chart marks drawn in SVG are not counted; they have a keyboard and
//    table route).
// D4 KPI tile footers are not clamped on phones, and the status pill keeps a gap to the text after it.
const { chromium, devices } = require('playwright');
const url = 'file://' + process.argv[2];
(async () => {
  const b = await chromium.launch(); const out = { D1: [], D2: [], D3: [], errors: [] };
  const tabsOf = (p) => p.evaluate(() => [...document.querySelectorAll('.rj-tab[data-tab]')].map((t) => t.dataset.tab));
  const go = async (p, tab) => { await p.click(`.rj-tab[data-tab="${tab}"]`); await p.waitForTimeout(250); };
  for (const scheme of ['light', 'dark']) for (const w of [360, 390, 768, 1024, 1366]) {
    const ctx = await b.newContext({ viewport: { width: w, height: 900 }, colorScheme: scheme }); const p = await ctx.newPage(); p.on('pageerror', (e) => out.errors.push(e.message));
    await p.goto(url); await p.waitForTimeout(500);
    for (const tab of await tabsOf(p)) { await go(p, tab); const sw = await p.evaluate(() => document.documentElement.scrollWidth); if (sw > w) out.D1.push({ scheme, w, tab, sw });
      if (scheme === 'light' && (w === 390 || w === 1024 || w === 1366)) {   // v29 (Fable): 1024 too (a chart there had scaled its text down)
        const small = await p.evaluate(() => { const o = []; const all = document.querySelectorAll('.rj *');
          for (const el of all) { if (!el.offsetParent && el.tagName !== 'text' && el.tagName !== 'tspan') continue; const own = [...el.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim()); if (!own) continue;
            const r = el.getBoundingClientRect(); if (!r.width || !r.height) continue; const cs = getComputedStyle(el); if (cs.visibility === 'hidden' || cs.display === 'none' || el.closest('.rj-vh')) continue;
            const fs = parseFloat(cs.fontSize); if (fs < 11.95) o.push({ tag: el.tagName, cls: String(el.className && el.className.baseVal !== undefined ? el.className.baseVal : el.className).slice(0, 40), fs, text: el.textContent.trim().slice(0, 30) }); }
          return o; });
        for (const s of small) out.D2.push({ w, tab, ...s }); } }
    await ctx.close(); }
  // D3 + D4: touch phone
  const ctx = await b.newContext({ ...devices['iPhone 12'], viewport: { width: 390, height: 844 } }); const p = await ctx.newPage(); p.on('pageerror', (e) => out.errors.push(e.message));
  await p.goto(url); await p.waitForTimeout(500); out.coarse = await p.evaluate(() => matchMedia('(pointer: coarse)').matches);
  for (const tab of await tabsOf(p)) { await go(p, tab);
    const bad = await p.evaluate(() => [...document.querySelectorAll('.rj button, .rj select, .rj a[href], .rj [role="button"], .rj input')].filter((el) => el.offsetParent && !el.closest('svg') && !el.closest('.rj-vh'))
      .map((el) => ({ tag: el.tagName, id: el.id, cls: String(el.className).slice(0, 40), text: (el.textContent || el.getAttribute('aria-label') || '').trim().slice(0, 24), h: Math.round(el.getBoundingClientRect().height) })).filter((x) => x.h < 44)
      .concat([...document.querySelectorAll('.rj td[data-k]')].filter((el) => el.offsetParent).map((el) => ({ tag: 'TD', cls: 'cell ' + el.dataset.k, h: Math.round(el.getBoundingClientRect().height), w: Math.round(el.getBoundingClientRect().width) })).filter((x) => x.h < 43.5 || x.w < 43.5)));
    for (const x of bad) out.D3.push({ tab, ...x }); }
  await go(p, (await tabsOf(p))[0]);
  out.D4 = await p.evaluate(() => { const f = [...document.querySelectorAll('.rj-kpis .rj-kpi-foot')].filter((e) => e.offsetParent); const pill = document.querySelector('.rj-kpis .rj-kpi-foot .rj-pill');
    const next = pill && pill.nextElementSibling; return { clamped: f.filter((e) => getComputedStyle(e).webkitLineClamp !== 'none' && getComputedStyle(e).webkitLineClamp !== '').length, gap: pill && next ? Math.round(next.getBoundingClientRect().left - pill.getBoundingClientRect().right) : null, sameLine: pill && next ? Math.abs(next.getBoundingClientRect().top - pill.getBoundingClientRect().top) < 4 : null }; });
  await ctx.close();
  out.ok = { D1: !out.D1.length, D2: !out.D2.length, D3: out.coarse && !out.D3.length, D4: out.D4.clamped === 0 && (out.D4.sameLine === false || out.D4.gap >= 4) };
  out.all = Object.values(out.ok).every(Boolean) && !out.errors.length; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
