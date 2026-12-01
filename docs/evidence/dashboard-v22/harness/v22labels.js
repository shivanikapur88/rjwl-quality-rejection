// Dashboard v22: chart-label edge cases, STRICT overlap test (any shared area beyond 0.5 px), run under several fonts (Astra, v21 review:
// the result must not depend on one font's metrics). The browser, the font and its measured metrics are recorded.
// v21 header follows: For each case and width the page's own RJ.lines draws the chart; then every written
// label is checked: inside the chart (not clipped), not overlapping another label, not crossing a data line (sampled along the path).
// Cases: last day without casting, peak on the last day, a single day, a peak just above the target near the left edge, a flat month at
// the target, gaps, and a two-series chart whose screen-reader summary must name each series.
const { chromium } = require('playwright');
const [,, pageUrl, ...fonts] = process.argv;
const D = (n) => `2026-09-${String(n).padStart(2, '0')}`;
const CASES = {
  lastNoCasting: { s: [{ pts: Array.from({ length: 30 }, (_, i) => ({ date: D(i + 1), v: i === 29 ? 0 : 0.03 + 0.02 * Math.sin(i), nocast: i === 29 })) }], o: { ref: 0.02, annotate: true, yLabel: '% rejected' } },
  peakLastDay: { s: [{ pts: Array.from({ length: 30 }, (_, i) => ({ date: D(i + 1), v: i === 29 ? 0.12 : 0.04 + 0.01 * Math.cos(i) })) }], o: { ref: 0.05, annotate: true } },
  singleDay: { s: [{ pts: [{ date: D(3), v: 0.031 }] }], o: { ref: 0.02, annotate: true } },
  peakNearTargetLeft: { s: [{ pts: Array.from({ length: 30 }, (_, i) => ({ date: D(i + 1), v: i === 1 ? 0.0212 : 0.012 + 0.002 * Math.sin(i) })) }], o: { ref: 0.02, annotate: true } },
  flatAtTarget: { s: [{ pts: Array.from({ length: 30 }, (_, i) => ({ date: D(i + 1), v: 0.05 })) }], o: { ref: 0.05, annotate: true } },
  gaps: { s: [{ pts: Array.from({ length: 20 }, (_, i) => ({ date: D(i + 1), v: i >= 3 && i <= 8 ? null : 0.01 + 0.004 * Math.sin(i) })) }], o: { h: 160, gaps: [{ from: D(4), to: D(9), label: 'No test record' }] } },
  twoSeries: { s: [{ name: 'PT runout', pts: Array.from({ length: 30 }, (_, i) => ({ date: D(i + 1), v: 0.01 + 0.003 * Math.sin(i) })) }, { name: 'Casting rework', pts: Array.from({ length: 30 }, (_, i) => ({ date: D(i + 1), v: 0.004 + 0.002 * Math.cos(i) })) }], o: { h: 220 } },
};
(async () => {
  const b = await chromium.launch(); const runs = [];
  for (const font of fonts.length ? fonts : ['']) {
  const p = await b.newPage({ viewport: { width: 1400, height: 900 } }); const errs = []; p.on('pageerror', (e) => errs.push(e.message));
  await p.goto(pageUrl); if (font) await p.addStyleTag({ content: `body, .rj, .rj svg text { font-family: ${font} !important; }` }); await p.waitForTimeout(500);
  const meta = await p.evaluate(() => ({ userAgent: navigator.userAgent, fontFamily: getComputedStyle(document.body).fontFamily, metrics600: RJ.textV(600), metrics400: RJ.textV(400) }));
  const res = await p.evaluate(({ CASES, widths }) => {
    const out = [];
    for (const [name, c] of Object.entries(CASES)) for (const w of widths) {
      const el = document.createElement('div'); el.className = 'rj-chart'; el.style.width = w + 'px'; el.dataset.label = name; document.querySelector('.rj').append(el);
      RJ.lines(el, c.s.map((s, i) => ({ name: s.name || 'Rate', color: i ? 'var(--rj-rw-2)' : 'var(--rj-neutral)', points: s.pts })), c.o);
      const svg = el.querySelector('svg'), vb = svg.viewBox.baseVal, texts = [...svg.querySelectorAll('text.rj-anno')].map((t) => ({ txt: t.textContent, b: t.getBBox() }));
      const clipped = texts.filter(({ b }) => b.x < -0.5 || b.y < -0.5 || b.x + b.width > vb.width + 0.5 || b.y + b.height > vb.height + 0.5).map((t) => t.txt);
      const overlaps = []; for (let i = 0; i < texts.length; i++) for (let j = i + 1; j < texts.length; j++) { const a = texts[i].b, q = texts[j].b;
        if (a.x < q.x + q.width - 0.5 && q.x < a.x + a.width - 0.5 && a.y < q.y + q.height - 0.5 && q.y < a.y + a.height - 0.5) overlaps.push(texts[i].txt + ' / ' + texts[j].txt); }
      const crossings = []; for (const path of svg.querySelectorAll('path[fill="none"]')) { const L = path.getTotalLength(); if (!L) continue;
        for (let s = 0; s <= L; s += 1) { const pt = path.getPointAtLength(s); for (const t of texts) { const r = t.b; if (pt.x > r.x + 0.5 && pt.x < r.x + r.width - 0.5 && pt.y > r.y + 2 && pt.y < r.y + r.height - 2) { if (!crossings.includes(t.txt)) crossings.push(t.txt); } } } }
      const highest = texts.some((t) => /Highest/.test(t.txt));
      out.push({ name, w, labels: texts.map((t) => t.txt), clipped, overlaps, crossings, highest, aria: el.getAttribute('aria-label') });
      el.remove(); }
    return out; }, { CASES, widths: [260, 320, 390, 600, 900] });
  const fails = res.filter((r) => r.clipped.length || r.overlaps.length || r.crossings.length
    || (['peakLastDay', 'singleDay', 'lastNoCasting', 'peakNearTargetLeft'].includes(r.name) && !r.highest)
    || (r.name === 'twoSeries' && !(/PT runout: /.test(r.aria) && /Casting rework: /.test(r.aria)))
    || (r.name === 'gaps' && !/no value on 6 days/.test(r.aria)));
  runs.push({ font: font || '(page default)', ...meta, cases: res.length, fails, pageErrors: errs, sample: res.filter((r) => r.w === 320).map((r) => ({ name: r.name, labels: r.labels, aria: r.aria.slice(0, 220) })) });
  await p.close(); }
  console.log(JSON.stringify({ ok: runs.every((r) => !r.fails.length && !r.pageErrors.length), runs }, null, 1));
  await b.close();
})();
