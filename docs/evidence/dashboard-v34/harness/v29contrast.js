// Dashboard v29 colour-contrast audit (v28 + Astra's review of v28: marks count toward the result; meaningful SVG strokes, e.g. reference
// lines, are measured at 3:1; the column labels phones show in table cells (td::before) are measured; gradients are sampled between their
// stops, not only at them; ratios are compared unrounded).
// Original v28 header: Dashboard v28 colour-contrast audit (Astra's review of v27; the owner: "check colour contrasts also"), on a page built from SYNTHETIC
// tables. Usage: node v28contrast.js <page.html> [--widths 390,1366]
// For every tab, light and dark (dark = the preview's stand-in tokens below, as the local preview carries light tokens only), at each
// width, every visible element with its own text is measured against the background actually behind it:
//  - the text colour (with its opacity) over the nearest ancestor backgrounds, alpha-composited down to the page;
//  - a gradient background counts at its WORST stop for that text (e.g. the lightest part of the hero gradient);
//  - SVG text uses its fill against the HTML background behind the chart.
// Required (WCAG 2.2, 1.4.3): 4.5:1 for normal text, 3:1 for large text (≥ 24 px, or ≥ 18.66 px and bold).
// C2 (non-text, 1.4.11): chart bars and filled marks (rect/path with a fill) against the chart background, 3:1, reported separately.
const { chromium } = require('playwright');
// Dark stand-in: every colour token the page reads (v28: --cds-text-secondary, chart, popover and border tokens added; without them the
// audit measured light-theme chart text on a dark background).
const DARK = ':root{--color-fg:#e8eaef;--color-fg-muted:#a3a9b6;--color-bg:#15171c;--color-panel:#1e2128;--color-border-line:#2c3039;--cds-chart-grid:#262a32;--cds-chart-axis:#3a3f4a;--color-ok:#4ade80;--color-bad:#f87171;--color-warn:#fbbf24;'
  + '--cds-text-secondary:#a3a9b6;--cds-chart-muted:#5b6170;--cds-chart-status-critical:#f87171;--cds-chart-reference:#8a90a0;--cds-surface-popover:#1e2128;--cds-border:#2c3039}';
const wi = process.argv.indexOf('--widths'); const widths = wi > 0 ? process.argv[wi + 1].split(',').map(Number) : [390, 1366];
(async () => {
  const b = await chromium.launch(); const out = { text: [], marks: [], measured: 0, errors: [] };
  for (const scheme of ['light', 'dark']) for (const w of widths) {
    const p = await b.newPage({ viewport: { width: w, height: 900 } }); p.on('pageerror', (e) => out.errors.push(e.message));
    await p.goto('file://' + process.argv[2]); if (scheme === 'dark') await p.addStyleTag({ content: DARK }); await p.waitForTimeout(500);
    const tabs = await p.evaluate(() => [...document.querySelectorAll('.rj-tab[data-tab]')].map((t) => t.dataset.tab));
    for (const tab of (tabs.length ? tabs : [null])) { if (tab) { await p.click(`.rj-tab[data-tab="${tab}"]`); await p.waitForTimeout(250); }   // a page without tabs is measured once
      const r = await p.evaluate(() => {
        const cv = document.createElement('canvas').getContext('2d');
        const parse = (c) => { if (!c || c === 'transparent') return [0, 0, 0, 0]; cv.clearRect(0, 0, 1, 1); cv.fillStyle = '#000'; cv.fillStyle = c; cv.fillRect(0, 0, 1, 1); const d = cv.getImageData(0, 0, 1, 1).data;
          const m = /rgba?\(([^)]+)\)/.exec(c); const a = m && m[1].split(',').length === 4 ? +m[1].split(',')[3] : (c.startsWith('color(') && /\/\s*([\d.]+)/.test(c) ? +/\/\s*([\d.]+)/.exec(c)[1] : 1);
          return [d[0], d[1], d[2], a]; };
        const over = (top, bot) => { const a = top[3] + bot[3] * (1 - top[3]); if (!a) return [0, 0, 0, 0]; return [0, 1, 2].map((i) => (top[i] * top[3] + bot[i] * bot[3] * (1 - top[3])) / a).concat([a]); };
        const lum = (c) => { const f = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }; return 0.2126 * f(c[0]) + 0.7152 * f(c[1]) + 0.0722 * f(c[2]); };
        const ratio = (a, b2) => { const x = lum(a), y = lum(b2); return (Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05); };
        const stops0 = (img) => [...img.matchAll(/(rgba?\([^)]*\)|#[0-9a-f]{3,8}\b|color\([^)]*\))/gi)].map((m) => parse(m[1]));
        // v29: every colour along the gradient, sampled in 10 steps between consecutive stops
        const stops = (img) => { const s = stops0(img), o = []; for (let i = 0; i < s.length; i++) { o.push(s[i]); if (i + 1 < s.length) for (let k = 1; k < 10; k++) { const f = k / 10; o.push([0, 1, 2, 3].map((j) => s[i][j] + (s[i + 1][j] - s[i][j]) * f)); } } return o; };
        // every background candidate behind an element: a list of possible colours (several for a gradient), composited to the page
        const backs = (el) => { const layers = []; for (let n = el; n && n.nodeType === 1; n = n.parentElement) { const cs = getComputedStyle(n);
            const img = cs.backgroundImage && cs.backgroundImage !== 'none' && /gradient/.test(cs.backgroundImage) ? stops(cs.backgroundImage) : null; const bg = parse(cs.backgroundColor);
            if (img && img.length) layers.push(img); else if (bg[3] > 0) layers.push([bg]); if ((bg[3] >= 1 && !img) || (img && img.every((s) => s[3] >= 1))) break; }
          let res = [[255, 255, 255, 1]]; const bodyBg = parse(getComputedStyle(document.body).backgroundColor); if (bodyBg[3] > 0) res = [over(bodyBg, [255, 255, 255, 1])];
          for (const L of layers.reverse()) { const next = []; for (const base of res) for (const c of L) next.push(over(c, base)); res = next; } return res; };
        const fails = [], marks = []; let measured = 0;
        const vis = (el) => { const r = el.getBoundingClientRect(); if (!r.width || !r.height) return false; for (let n = el; n && n.nodeType === 1; n = n.parentElement) { const cs = getComputedStyle(n); if (cs.display === 'none' || cs.visibility === 'hidden' || +cs.opacity === 0) return false; } return !el.closest('.rj-vh,[hidden]'); };   // v29 (Fable): text hidden only from screen readers (aria-hidden) is still seen, so it is measured
        const opa = (el) => { let o = 1; for (let n = el; n && n.nodeType === 1; n = n.parentElement) o *= +getComputedStyle(n).opacity; return o; };
        for (const el of document.querySelectorAll('.rj *')) {
          const own = [...el.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim()); if (!own || !vis(el)) continue;
          const cs = getComputedStyle(el), svg = el instanceof SVGElement; let fg = parse(svg ? cs.fill : cs.color); fg = [fg[0], fg[1], fg[2], fg[3] * opa(el)];
          const host = svg ? el.closest('svg').parentElement : el; const bgs = backs(host);
          const fs = parseFloat(cs.fontSize), bold = +cs.fontWeight >= 700 || cs.fontWeight === 'bold', large = fs >= 24 || (fs >= 18.66 && bold), need = large ? 3 : 4.5;
          const worst = Math.min(...bgs.map((bg) => ratio(over(fg, bg), bg))); measured++;
          if (worst < need) fails.push({ text: el.textContent.trim().slice(0, 40), tag: el.tagName, cls: String(el.className && el.className.baseVal !== undefined ? el.className.baseVal : el.className).slice(0, 50), ratio: +worst.toFixed(2), need, fs });
        }
        // bands and outlines are not data marks. v32: the daily chart's loss band (.rj-lossband) is a faint region behind the line; the
        // values it shades are carried by the line and the red dots, which are measured below and above
        // v33 (Astra): the dots (circles) are measured too, and every mark in a chart with a loss band is measured against the band as
        // painted (its fill at its opacity over each background), not only against the panel
        const withBand = (el, bgs) => { const band = el.closest('svg') && el.closest('svg').querySelector('.rj-lossband'); if (!band) return bgs;
          const bc = getComputedStyle(band), bf = parse(bc.fill); return [...bgs, ...bgs.map((bg) => over([bf[0], bf[1], bf[2], bf[3] * +bc.fillOpacity], bg))]; };
        for (const el of document.querySelectorAll('.rj svg rect, .rj svg path, .rj svg circle')) { if (!vis(el) || el.closest('.rj-gapband, .rj-colsel') || /rj-gapband|rj-colsel|rj-lossband/.test(el.className.baseVal || '')) continue; const cs = getComputedStyle(el); const f = parse(cs.fill); if (!f[3] || cs.fill === 'none') continue;
          const fo = +cs.fillOpacity * opa(el); const bgs = withBand(el, backs(el.closest('svg').parentElement));
          // a hollow marker (a circle filled with the surface, drawn by its ring) is measured by its ring, in the stroke loop below
          if (el.tagName.toLowerCase() === 'circle' && cs.stroke && cs.stroke !== 'none' && parseFloat(cs.strokeWidth) > 0 && Math.max(...bgs.map((bg) => ratio(over([f[0], f[1], f[2], f[3] * fo], bg), bg))) < 1.5) continue; const worst = Math.min(...bgs.map((bg) => ratio(over([f[0], f[1], f[2], f[3] * fo], bg), bg)));
          if (worst < 3) marks.push({ cls: String(el.className.baseVal || '').slice(0, 40), fill: cs.fill, ratio: +worst.toFixed(2), chart: (el.closest('[data-draw]') || {}).dataset?.draw }); }
        // v29: meaningful strokes (reference lines, outlines) at 3:1; axis ticks, domain lines and grid lines are decorative
        const visLine = (el) => { const r = el.getBoundingClientRect(); if (!r.width && !r.height) return false; for (let n = el; n && n.nodeType === 1; n = n.parentElement) { const cs = getComputedStyle(n); if (cs.display === 'none' || cs.visibility === 'hidden' || +cs.opacity === 0) return false; } return true; };   // a vertical line has no width
        for (const el of document.querySelectorAll('.rj svg line, .rj svg path, .rj svg polyline, .rj svg circle')) { if (!visLine(el) || el.closest('.tick, .domain') || /grid|domain|tick|gapband/.test(el.className.baseVal || '')) continue;
          const cs = getComputedStyle(el); if (!cs.stroke || cs.stroke === 'none' || !(parseFloat(cs.strokeWidth) > 0)) continue; const f = parse(cs.stroke); if (!f[3]) continue;
          const so = +cs.strokeOpacity * opa(el), bgs = withBand(el, backs(el.closest('svg').parentElement)), worst = Math.min(...bgs.map((bg) => ratio(over([f[0], f[1], f[2], f[3] * so], bg), bg)));
          if (worst < 3) marks.push({ cls: String(el.className.baseVal || el.tagName).slice(0, 40), stroke: cs.stroke, ratio: +worst.toFixed(2), chart: (el.closest('[data-draw]') || {}).dataset?.draw }); }
        // v29: the column labels a phone shows inside table cells (td::before, from data-label)
        for (const td of document.querySelectorAll('.rj td[data-label]')) { if (!vis(td)) continue; const ps = getComputedStyle(td, '::before'); if (!ps.content || ps.content === 'none' || ps.content === 'normal' || ps.display === 'none') continue;
          let fg = parse(ps.color); fg = [fg[0], fg[1], fg[2], fg[3] * opa(td)]; const bgs = backs(td), fs = parseFloat(ps.fontSize), need = fs >= 24 ? 3 : 4.5;
          const worst = Math.min(...bgs.map((bg) => ratio(over(fg, bg), bg))); measured++;
          if (worst < need) fails.push({ text: 'label: ' + td.dataset.label.slice(0, 30), tag: 'TD::before', cls: '', ratio: +worst.toFixed(2), need, fs }); }
        return { fails, marks, measured }; });
      out.measured += r.measured; for (const f of r.fails) out.text.push({ scheme, w, tab, ...f }); for (const m of r.marks) out.marks.push({ scheme, w, tab, ...m }); }
    await p.close(); }
  out.ok = { text: !out.text.length, marks: !out.marks.length }; out.all = out.ok.text && out.ok.marks && !out.errors.length;   // v29: marks count
  console.log(JSON.stringify(out, null, 1)); await b.close();
})();
