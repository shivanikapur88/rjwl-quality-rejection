{
const m = document.getElementById('rj-parts') || window;
(m.rjFn = m.rjFn || {})['rj-1'] = function () {

window.RJ = window.RJ || {};
RJ.on = (target, type, key, fn) => { const k = '__rjOn_' + key; if (window[k]) target.removeEventListener(type, window[k]); window[k] = fn; target.addEventListener(type, fn); };
RJ.TARGETS = { Overall: 0.05, CR: 0.02, MR: 0.003, CRAM: 0.027 };
RJ.OVERALL = [0.05];
RJ.WARM_TARGET = 60;
RJ.FIELD = { Overall: 'overall_pct', CR: 'cr_pct', MR: 'mr_pct', CRAM: 'cram_pct' };
RJ.CRAM_STAGES = ['CRAM found at machining', 'CRAM found at PT', 'CRAM found at final'];
RJ.state = { sort: 'cram', model: 'SPL RR LW', dept: 'CRAM', study: 'Leak test|SPL RR LW', leak: 'SPL FR LW' };
RJ.pct = (v, d = 2) => (v == null || !isFinite(v)) ? '—' : (v * 100).toFixed(d) + '%';
RJ.int = (v) => (v == null || !isFinite(v)) ? '—' : d3.format(',')(Math.round(v));
RJ.inr = (v) => (v == null || !isFinite(v)) ? '—' : '₹' + d3.format(',.1f')(v / 1e5) + ' L';
RJ.day = (s) => d3.utcFormat('%-d %b')(new Date(s + 'T00:00:00Z'));
RJ.defect = (s) => {
const t = String(s).toLowerCase().replace(/\s+/g, ' ').trim().replace(/c\.i\.\s?/g, 'ci ').replace(/\bb\.\s?h\.?(?=\s|$)/g, 'b/h').replace(/\bspk\b/g, 'spoke').replace(/non filling/g, 'non-filling').replace(/\s+/g, ' ');
return (t.charAt(0).toUpperCase() + t.slice(1)).replace(/\b(ci|b\/h|o\/s|u\/s|u\/c|n\/f|od|vmc|m\/c|m\/m|dft|pt|ng)\b/gi, (m) => m.toUpperCase());
};
RJ.colors = () => [dash.colors[0], dash.colors[1] || dash.colors[0], dash.colors[2] || dash.colors[0], dash.colors[3] || dash.colors[1] || dash.colors[0]];
RJ.P = { dark: 'var(--rj-rej-dark)', rej: 'var(--rj-rej)', rej2: 'var(--rj-rej-2)', rej3: 'var(--rj-rej-3)', rej4: 'var(--rj-rej-4)', rw: 'var(--rj-rw)', rw2: 'var(--rj-rw-2)', ok: 'var(--rj-ok)', neutral: 'var(--rj-neutral)' };
RJ.ok = (id) => dash.data(id).status === 'ok';
RJ.empty = (el, s, msg) => { const err = s && s.status === 'error', text = err ? 'This data did not load.' : msg || '—'; el.replaceChildren(Object.assign(document.createElement('p'), { className: err ? 'rj-fail' : 'rj-foot', textContent: text }));
if (el.getAttribute('role') === 'img') el.setAttribute('aria-label', `${el.dataset.label || el.dataset.base || 'Chart'}: ${text}`); };
RJ.tip = (host) => { const t = document.createElement('div'); t.className = 'rj-tip'; t.hidden = true; host.append(t);
return { show(ev, text) { t.textContent = text; t.hidden = false; const b = host.getBoundingClientRect();
clearTimeout(t._h); if (ev.pointerType && ev.pointerType !== 'mouse') t._h = setTimeout(() => { t.hidden = true; }, 3500);
const x = Math.max(0, Math.min(ev.clientX - b.left + 12, host.clientWidth - t.offsetWidth)); t.style.left = x + 'px'; t.style.top = Math.max(0, ev.clientY - b.top - t.offsetHeight - 8) + 'px'; },
hide() { t.hidden = true; } }; };

RJ.hbar = (el, rows, opts = {}) => {
const W = Math.min(el.clientWidth || 260, opts.maxW || Infinity), m = { t: opts.refLabel ? 20 : 4, r: 12, b: 4 };
el.dataset.base = el.dataset.base || el.getAttribute('aria-label') || '';
el.setAttribute('aria-label', el.dataset.base + ': ' + rows.map((r) => `${r.label} ${r.text || r.value}`).join('; '));
const svg = d3.create('svg').attr('aria-hidden', 'true');
el.replaceChildren(svg.node());
const probe = svg.append('g').selectAll('text').data(rows).join('text').text((r) => r.label);
const need = (d3.max(probe.nodes(), (n) => n.getComputedTextLength()) || 80) + 12; probe.remove();
const compact = W < 480 || need > W * 0.42;
const lw = compact ? 0 : need, bh = (opts.bh || 26) + (compact ? 14 : 0), y0 = compact ? 14 : 0;
const vprobe = svg.append('g').selectAll('text').data(rows).join('text').text((r) => r.text || '');
const tw = (d3.max(vprobe.nodes(), (n) => n.getComputedTextLength()) || 0) + 10; vprobe.remove();
const H = m.t + m.b + rows.length * bh; svg.attr('viewBox', `0 0 ${W} ${H}`).attr('height', H);
const ext = opts.ref != null ? Math.max(opts.ref, d3.max(rows, (r) => r.value) || 0) : 0;
const x = d3.scaleLinear().domain([0, opts.max || ext || d3.max(rows, (r) => r.value) || 1]).range([lw, Math.max(lw + 20, W - m.r - tw - (opts.ref != null ? 12 : 0))]);
if (opts.ref != null) svg.append('line').attr('class', 'rj-refline').attr('x1', x(opts.ref)).attr('x2', x(opts.ref)).attr('y1', opts.refLabel ? 14 : 0).attr('y2', H).style('stroke', 'var(--color-fg-muted)').style('stroke-width', 1.5).attr('stroke-dasharray', '4 3');
if (opts.ref != null && opts.refLabel) svg.append('text').attr('class', 'rj-ref').attr('x', x(opts.ref)).attr('y', 10).attr('text-anchor', x(opts.ref) > W / 2 ? 'end' : 'start').attr('dx', x(opts.ref) > W / 2 ? -4 : 4).text(opts.refLabel);
const g = svg.append('g').selectAll('g').data(rows).join('g').attr('transform', (r, i) => `translate(0,${m.t + i * bh})`).attr('class', (r) => (r.group ? 'rj-hb-group' : r.sub ? 'rj-hb-sub' : null));
if (compact) g.append('text').attr('class', 'rj-label').attr('x', 0).attr('y', 11).text((r) => r.label);
else g.append('text').attr('class', 'rj-label').attr('x', lw - 8).attr('y', bh / 2).attr('dy', '0.35em').attr('text-anchor', 'end').text((r) => r.label);
g.append('rect').attr('x', lw).attr('y', (r) => y0 + (r.sub ? 8 : 5)).attr('height', (r) => bh - y0 - (r.sub ? 16 : 10)).attr('rx', 2).attr('width', (r) => Math.max(1, x(r.value) - lw)).style('fill', (r) => r.color || RJ.P.neutral)
.style('fill-opacity', (r) => (r.fade ? 0.65 : 1));
g.each(function (r) { if (!r.parts) return; let at = lw; const gr = d3.select(this), yy = y0 + 5, hh = bh - y0 - 10;
r.parts.forEach((q, i) => { const w = Math.max(0, x(q.value) - x(0)); if (w <= 0) return; gr.append('rect').attr('class', 'rj-hbpart').attr('x', at + (i ? 1 : 0)).attr('y', yy).attr('height', hh).attr('width', Math.max(1, w - (i ? 1 : 0))).style('fill', q.color).style('stroke', 'var(--color-panel)').style('stroke-width', i ? 1 : 0); at += w; }); });
g.append('text').attr('class', 'rj-val').attr('x', (r) => (opts.ref != null ? W - m.r : x(r.value) + 6)).attr('text-anchor', opts.ref != null ? 'end' : 'start')
.attr('y', y0 + (bh - y0) / 2).attr('dy', '0.35em').text((r) => r.text || '');
const tip = RJ.tip(el);
g.append('rect').attr('x', 0).attr('width', W).attr('height', bh).style('fill', 'transparent')
.on('pointermove pointerdown', (ev, r) => tip.show(ev, r.title || `${r.label}: ${r.text || r.value}`)).on('pointerleave', (ev) => { if (ev.pointerType === 'mouse') tip.hide(); });
};

RJ.stack = (el, rows, keys, colors, fmt, opts = {}) => {
const valText = (r) => fmt(d3.sum(r.parts)) + (opts.breakdown ? ' = ' + r.parts.map((v) => fmt(v)).join(' + ') : '');
const W = el.clientWidth || 260, m = { t: 4, r: 12, b: 4 };
el.dataset.base = el.dataset.base || el.getAttribute('aria-label') || '';
el.setAttribute('aria-label', el.dataset.base + ': ' + rows.map((r) => r.label + ' ' + r.parts.map((v, k) => `${keys[k]} ${fmt(v)}`).join(', ')).join('; '));
const svg = d3.create('svg').attr('aria-hidden', 'true');
el.replaceChildren(svg.node());
const probe = svg.append('g').selectAll('text').data(rows).join('text').text((r) => r.label);
const need = (d3.max(probe.nodes(), (n) => n.getComputedTextLength()) || 80) + 12; probe.remove();
const compact = W < 480 || need > W * 0.42, lw = compact ? 0 : need, bh = compact ? 40 : 26, y0 = compact ? 14 : 0;
const tot = (r) => d3.sum(r.parts);
const vprobe = svg.append('g').selectAll('text').data(rows).join('text').text(valText);
const tw = (d3.max(vprobe.nodes(), (n) => n.getComputedTextLength()) || 0) + 10; vprobe.remove();
const H = m.t + m.b + rows.length * bh; svg.attr('viewBox', `0 0 ${W} ${H}`).attr('height', H);
const x = d3.scaleLinear().domain([0, d3.max(rows, tot) || 1]).range([lw, Math.max(lw + 20, W - m.r - tw)]);
const tip = RJ.tip(el);
const g = svg.append('g').selectAll('g').data(rows).join('g').attr('transform', (r, i) => `translate(0,${m.t + i * bh})`);
if (compact) g.append('text').attr('class', 'rj-label').attr('x', 0).attr('y', 11).text((r) => r.label);
else g.append('text').attr('class', 'rj-label').attr('x', lw - 8).attr('y', bh / 2).attr('dy', '0.35em').attr('text-anchor', 'end').text((r) => r.label);
g.each(function (r) {
let acc = 0; const gg = d3.select(this);
r.parts.forEach((v, k) => { if (!v) return; gg.append('rect').attr('x', x(acc)).attr('y', y0 + 5).attr('height', bh - y0 - 10).attr('width', Math.max(0.5, x(acc + v) - x(acc))).style('fill', colors[k]).style('stroke', 'var(--color-panel)').attr('stroke-width', 1); acc += v; });
gg.append('text').attr('class', 'rj-val').attr('x', x(acc) + 6).attr('y', y0 + (bh - y0) / 2).attr('dy', '0.35em').text(valText(r));
gg.append('rect').attr('x', 0).attr('width', W).attr('height', bh).style('fill', 'transparent')
.on('pointermove pointerdown', (ev) => tip.show(ev, r.label + ': ' + r.parts.map((v, k) => `${keys[k]} ${fmt(v)}`).join(' · '))).on('pointerleave', (ev) => { if (ev.pointerType === 'mouse') tip.hide(); });
});
};

RJ.textW = (txt, weight = 600, size = 12) => { const c = (RJ._cv = RJ._cv || document.createElement('canvas')).getContext('2d');
c.font = `${weight} ${size}px ${getComputedStyle(document.body).fontFamily || 'sans-serif'}`; return Math.ceil(c.measureText(String(txt)).width); };
RJ.textV = (weight = 600, size = 12) => { const c = (RJ._cv = RJ._cv || document.createElement('canvas')).getContext('2d');
c.font = `${weight} ${size}px ${getComputedStyle(document.body).fontFamily || 'sans-serif'}`; const t = c.measureText('Hg');
const asc = t.fontBoundingBoxAscent || t.actualBoundingBoxAscent || size * 0.95, desc = t.fontBoundingBoxDescent || t.actualBoundingBoxDescent || size * 0.3; return { asc, desc, lh: Math.ceil(asc + desc) + 1 }; };
RJ.boxHitsLine = (b, pts) => { const inside = (x, y) => x >= b.x0 && x <= b.x1 && y >= b.y0 && y <= b.y1;
const seg = (p, q, r, s) => { const d = (q[0] - p[0]) * (s[1] - r[1]) - (q[1] - p[1]) * (s[0] - r[0]); if (!d) return false;
const t = ((r[0] - p[0]) * (s[1] - r[1]) - (r[1] - p[1]) * (s[0] - r[0])) / d, u = ((r[0] - p[0]) * (q[1] - p[1]) - (r[1] - p[1]) * (q[0] - p[0])) / d; return t >= 0 && t <= 1 && u >= 0 && u <= 1; };
const edges = [[[b.x0, b.y0], [b.x1, b.y0]], [[b.x1, b.y0], [b.x1, b.y1]], [[b.x1, b.y1], [b.x0, b.y1]], [[b.x0, b.y1], [b.x0, b.y0]]];
for (let i = 0; i < pts.length; i++) { if (inside(pts[i][0], pts[i][1])) return true; if (i && edges.some(([r, s]) => seg(pts[i - 1], pts[i], r, s))) return true; } return false; };
RJ.boxesMeet = (a, b) => a.x0 < b.x1 && b.x0 < a.x1 && a.y0 < b.y1 && b.y0 < a.y1;

RJ.lines = (el, series, opts = {}) => {
const W = Math.max(260, el.clientWidth), H = (opts.h || 180) + (opts.annotate ? 14 : 0);
const val = (p) => (p.nocast ? 'No casting' : RJ.pct(p.v));
const ann = opts.annotate && series.length === 1 ? series[0].points.filter((p) => p.v != null) : [];
const lastA = ann[ann.length - 1], realA = ann.filter((p) => !p.nocast), peakA = realA.length ? d3.greatest(realA, (p) => p.v) : null;
const lastLines = lastA ? [val(lastA), RJ.day(lastA.date)].concat(peakA && peakA === lastA ? ['Highest'] : []) : [];
let mr = 14; if (lastLines.length) mr = Math.max(...lastLines.map((t, i) => RJ.textW(t, i ? 400 : 600))) + 12;
if (opts.endLabels && series.length > 1) mr = Math.max(mr, ...series.map((s) => RJ.textW(s.name, 400) + 22));
if (mr > W * 0.26 && lastA && lastA.nocast) { lastLines[0] = '0 cast'; mr = Math.max(...lastLines.map((t, i) => RJ.textW(t, i ? 400 : 600))) + 12; }
const m = { t: opts.annotate ? 26 : 12, r: Math.min(mr, Math.round(W * 0.3)), b: 22, l: 44 };
const dates = series.flatMap((s) => s.points.map((p) => new Date(p.date + 'T00:00:00Z')));
const first = d3.min(dates) || new Date(), lastD = d3.max(dates) || first, x = d3.scaleUtc().domain([d3.utcMonth.floor(first), lastD]).range([m.l, W - m.r]);
const all = series.flatMap((s) => s.points.map((p) => p.v)).filter((v) => v != null);
const refs = opts.refs || (opts.ref != null ? [opts.ref] : []);
const top = Math.max(d3.max(refs) || 0, opts.avg || 0, d3.max(all) || 0) * 1.12 || 1, y = opts.fit ? d3.scaleLinear().domain([0, top]).range([H - m.b, m.t]) : d3.scaleLinear().domain([0, top]).nice(4).range([H - m.b, m.t]);
const svg = d3.create('svg').attr('viewBox', `0 0 ${W} ${H}`).attr('height', H).attr('aria-hidden', 'true');
for (const g of opts.gaps || []) { const x0 = Math.max(m.l, x(new Date(g.from + 'T00:00:00Z')) - 5), x1 = Math.min(W - m.r, x(new Date(g.to + 'T00:00:00Z')) + 5);
svg.append('rect').attr('class', 'rj-gapband').attr('x', x0).attr('y', m.t).attr('width', Math.max(4, x1 - x0)).attr('height', H - m.t - m.b);
if (x1 - x0 > RJ.textW(g.label || '', 400, 11) + 6) svg.append('text').attr('class', 'rj-anno rj-anno-ref rj-gaptext').attr('x', (x0 + x1) / 2).attr('y', m.t + 12).attr('text-anchor', 'middle').text(g.label || ''); }
svg.append('g').attr('transform', `translate(0,${H - m.b})`).call(d3.axisBottom(x).ticks(d3.utcDay.every(W < 380 ? 7 : 4)).tickFormat(d3.utcFormat(W >= 520 ? '%-d %b' : '%-d')).tickSize(0).tickPadding(6))
.call((g) => g.select('.domain').style('stroke', 'var(--cds-chart-axis)'))
.call((g) => g.selectAll('.tick').each(function () { const tx = +((this.getAttribute('transform') || '').match(/translate\(([-\d.e]+)/) || [0, 0])[1], t = this.querySelector('text'); if (!t) return;
const hw = RJ.textW(t.textContent, 400) / 2; if (tx - hw < m.l) t.setAttribute('text-anchor', 'start'); else if (tx + hw > W) t.setAttribute('text-anchor', 'end'); }));
const dec = y.domain()[1] < 0.05 ? 1 : 0;
svg.append('g').attr('transform', `translate(${m.l},0)`).call(d3.axisLeft(y).ticks(4).tickFormat((v) => (v * 100).toFixed(dec) + '%').tickSize(-(W - m.l - m.r)).tickPadding(6))
.call((g) => { g.select('.domain').remove(); g.selectAll('line').style('stroke', 'var(--cds-chart-grid)'); });
for (const v of refs) svg.append('line').attr('x1', m.l).attr('x2', W - m.r).attr('y1', y(v)).attr('y2', y(v)).style('stroke', RJ.P.neutral).attr('stroke-dasharray', '5 4');
if (opts.avg != null) svg.append('line').attr('class', 'rj-monthline').attr('x1', m.l).attr('x2', W - m.r).attr('y1', y(opts.avg)).attr('y2', y(opts.avg)).style('stroke', 'var(--color-fg)').style('stroke-width', 1).attr('stroke-dasharray', '1 3');
if (opts.yLabel) { svg.append('text').attr('class', 'rj-anno rj-anno-ref').attr('x', 0).attr('y', 13).text(opts.yLabel); }
const polys = [];
const ends = [];
for (const s of series) {
const pts = s.points.map((p) => ({ ...p, d: new Date(p.date + 'T00:00:00Z') }));
svg.append('path').datum(pts).attr('fill', 'none').style('stroke', s.color).attr('stroke-width', 2).attr('stroke-dasharray', s.dash || null).attr('d', d3.line().defined((p) => p.v != null).x((p) => x(p.d)).y((p) => y(p.v)));
polys.push(pts.filter((p) => p.v != null).map((p) => [x(p.d), y(p.v)]));
svg.append('g').selectAll('circle').data(pts.filter((p) => p.v != null)).join('circle').attr('cx', (p) => x(p.d)).attr('cy', (p) => y(p.v)).attr('r', series.length > 1 ? 2.5 : 3.5)
.style('fill', (p) => (p.nocast ? 'var(--color-bg)' : !refs.length ? s.color : p.v > d3.max(refs) ? RJ.P.rej : p.v > d3.min(refs) ? RJ.P.rw : RJ.P.ok))
.attr('data-miss', (p) => (!p.nocast && refs.length && p.v > d3.max(refs) ? `${p.v}|${d3.max(refs)}` : null))
.style('stroke', (p) => (p.nocast ? RJ.P.neutral : null)).style('stroke-width', (p) => (p.nocast ? 1.5 : null));
}
if (opts.endLabels && series.length > 1) {
const lab = series.map((s) => { const q = s.points.filter((p) => p.v != null); const l = q[q.length - 1]; return l ? { s, y: y(l.v), x: x(new Date(l.date + 'T00:00:00Z')) } : null; }).filter(Boolean).sort((a, b) => a.y - b.y);
const gapY = RJ.textV(400).lh + 3;
for (let i = 1; i < lab.length; i++) lab[i].y = Math.max(lab[i].y, lab[i - 1].y + gapY);
const over = lab.length ? lab[lab.length - 1].y - (H - m.b - 4) : 0; if (over > 0) lab.forEach((l) => { l.y -= over; });
for (const l of lab) { const x0 = W - m.r + 6; svg.append('line').attr('x1', x0).attr('x2', x0 + 10).attr('y1', l.y - 4).attr('y2', l.y - 4).style('stroke', l.s.color).attr('stroke-width', 2).attr('stroke-dasharray', l.s.dash ? '3 2' : null);
svg.append('text').attr('class', 'rj-anno rj-endlabel').attr('x', x0 + 14).attr('y', l.y).text(l.s.name); } }
const placed = [], plot = { x0: 0, x1: W, y0: 0, y1: H - m.b };
const free = (b) => b.x0 >= plot.x0 && b.x1 <= plot.x1 && b.y0 >= plot.y0 && b.y1 <= plot.y1 && !placed.some((q) => RJ.boxesMeet(q, b)) && !polys.some((p) => RJ.boxHitsLine(b, p));
const put = (cands, txt, cls, weight) => { const w = RJ.textW(txt, weight), fv = RJ.textV(weight);
for (const c of cands) { const x0 = c.anchor === 'end' ? c.x - w : c.anchor === 'middle' ? c.x - w / 2 : c.x, b = { x0, x1: x0 + w, y0: c.y - fv.asc, y1: c.y + fv.desc };
if (free(b)) { placed.push(b); svg.append('text').attr('class', cls).attr('x', c.x).attr('y', c.y).attr('text-anchor', c.anchor || 'start').text(txt); return true; } }
return false; };
if (lastA) {
const fv = RJ.textV(600), lh = fv.lh, px = x(new Date(lastA.date + 'T00:00:00Z')), py = y(lastA.v), n = lastLines.length;
const ly = Math.max(m.t + fv.asc - 4, Math.min(H - m.b - fv.desc - 4 - lh * (n - 1), py));
lastLines.forEach((t, i) => { const by = ly + 4 + lh * i; svg.append('text').attr('class', i ? 'rj-anno rj-anno-ref' : 'rj-anno').attr('x', px + 7).attr('y', by).text(t);
placed.push({ x0: px + 7, x1: px + 7 + RJ.textW(t, i ? 400 : 600), y0: by - fv.asc, y1: by + fv.desc }); });
if (peakA && peakA !== lastA) { const qx = x(new Date(peakA.date + 'T00:00:00Z')), qy = y(peakA.v), t = `Highest ${val(peakA)} · ${RJ.day(peakA.date)}`;
put([{ x: qx, y: qy - 8, anchor: 'middle' }, { x: qx - 6, y: qy - 8, anchor: 'end' }, { x: qx + 6, y: qy - 8, anchor: 'start' }, { x: qx, y: qy + 18, anchor: 'middle' },
{ x: qx - 6, y: qy + 18, anchor: 'end' }, { x: qx + 6, y: qy + 18, anchor: 'start' }, { x: qx + 8, y: qy + 4, anchor: 'start' }, { x: qx - 8, y: qy + 4, anchor: 'end' }], t, 'rj-anno', 600); }
}
for (const v of refs) { const t = 'Target ' + RJ.pct(v, 1), ty = y(v), xs = [m.l + 4, (m.l + W - m.r) / 2, W - m.r - 4];
put(xs.flatMap((xx, i) => [{ x: xx, y: ty + 13, anchor: ['start', 'middle', 'end'][i] }, { x: xx, y: ty - 5, anchor: ['start', 'middle', 'end'][i] }]), t, 'rj-anno rj-anno-ref', 400); }
const tip = document.createElement('div'); tip.className = 'rj-tip'; tip.hidden = true;
const hit = svg.append('rect').attr('x', m.l).attr('y', m.t).attr('width', W - m.l - m.r).attr('height', H - m.t - m.b).style('fill', 'transparent');
const show = (ev) => {
const k = svg.node().getBoundingClientRect().width / W, [mx] = d3.pointer(ev, svg.node());
const lines = series.map((s) => { const p = d3.least(s.points, (q) => Math.abs(x(new Date(q.date + 'T00:00:00Z')) - mx)); return p ? { s, p } : null; }).filter(Boolean);
if (!lines.length) return;
const st = (v) => (v == null || !refs.length || series.length > 1 ? '' : v > d3.max(refs) ? ' · above target' : v > d3.min(refs) ? ' · between the two targets' : ' · within target');
tip.textContent = RJ.day(lines[0].p.date) + ' · ' + lines.map(({ s, p }) => (series.length > 1 ? s.name + ' ' : '') + (p.text || (p.v == null ? 'no value' : RJ.pct(p.v))) + (p.nocast ? '' : st(p.v))).join(' · ');
clearTimeout(tip._h); if (ev.pointerType && ev.pointerType !== 'mouse') tip._h = setTimeout(() => { tip.hidden = true; }, 3500);
tip.hidden = false; const px = x(new Date(lines[0].p.date + 'T00:00:00Z')) * k;
tip.style.left = Math.max(0, Math.min(px - tip.offsetWidth / 2, el.clientWidth - tip.offsetWidth)) + 'px'; tip.style.top = '0px';
};
hit.on('pointermove', show).on('pointerdown', show).on('pointerleave', (ev) => { if (ev.pointerType === 'mouse') tip.hidden = true; });
const sayOne = (s) => { const pts = s.points.filter((p) => p.v != null); if (!pts.length) return `${s.name}: no values`;
const real = pts.filter((p) => !p.nocast).length ? pts.filter((p) => !p.nocast) : pts, nocast = pts.filter((p) => p.nocast), gaps = s.points.filter((p) => p.v == null);
const hi = d3.greatest(real, (p) => p.v), lo = d3.least(real, (p) => p.v), last = pts[pts.length - 1], above = refs.length ? real.filter((p) => p.v > d3.max(refs)).length : null;
return `${series.length > 1 ? s.name + ': ' : ''}${pts.length} day${pts.length === 1 ? '' : 's'}, last ${RJ.day(last.date)} ${last.nocast ? 'no casting (0)' : RJ.pct(last.v)}, highest ${RJ.pct(hi.v)} on ${RJ.day(hi.date)}, lowest ${RJ.pct(lo.v)} on ${RJ.day(lo.date)}`
+ (refs.length > 1 ? `, ${above} day${above === 1 ? '' : 's'} above ${RJ.pct(d3.max(refs), 0)}` : above != null ? `, ${above} day${above === 1 ? '' : 's'} above target` : '')
+ (nocast.length ? `; no casting on ${nocast.map((p) => RJ.day(p.date)).join(', ')} (shown as 0, rejects counted in the month)` : '')
+ (gaps.length ? `; no value on ${gaps.length} day${gaps.length > 1 ? 's' : ''}` : ''); };
if (!series.some((s) => s.points.some((p) => p.v != null))) el.setAttribute('aria-label', `${el.dataset.label || 'Daily rate'}: no values`);
else el.setAttribute('aria-label', `${el.dataset.label || 'Daily rate'}: ` + series.map(sayOne).join('. ')
+ (opts.gaps && opts.gaps.length ? '. ' + opts.gaps.map((g) => `${g.label}: ${RJ.day(g.from)}${g.to !== g.from ? '–' + RJ.day(g.to) : ''}`).join('; ') : ''));
const key = document.createElement('div'); key.className = 'rj-legend';
key.textContent = 'Production day, ' + lastD.toLocaleString('en-GB', { month: 'long', timeZone: 'UTC' }) + (refs.length ? ' · dashed line: target ' + refs.map((v) => RJ.pct(v, 1)).join(' / ') + (refs.length > 1 ? ' (to confirm)' : '') : '')
+ (opts.keyNote ? ' · ' + opts.keyNote : '');
if (opts.avg != null) { const s = document.createElement('span'), i = document.createElement('i'); s.className = 'rj-monthkey'; i.className = 'rj-dotline'; s.append(' · ', i, opts.avgLabel || `average ${RJ.pct(opts.avg, 1)}`); key.append(s); }
el.replaceChildren(svg.node(), tip, key);
};

RJ.vstack = (el, days, keys, colors, opts = {}) => {
const W = Math.max(260, el.clientWidth), H = opts.h || 170, m = { t: 14, r: 10, b: 22, l: 34 };
const tot = (d) => d3.sum(d.parts); const x = d3.scaleBand().domain(days.map((d) => d.date)).range([m.l, W - m.r]).padding(0.18);
const y = d3.scaleLinear().domain([0, d3.max(days, tot) || 1]).nice(4).range([H - m.b, m.t]);
const svg = d3.create('svg').attr('viewBox', `0 0 ${W} ${H}`).attr('height', H).attr('aria-hidden', 'true');
svg.append('g').attr('transform', `translate(${m.l},0)`).call(d3.axisLeft(y).ticks(4).tickFormat(d3.format('~s')).tickSize(-(W - m.l - m.r)).tickPadding(6))
.call((g) => { g.select('.domain').remove(); g.selectAll('line').style('stroke', 'var(--cds-chart-grid)'); });
const step = Math.max(1, Math.ceil(days.length / Math.max(1, Math.floor((W - m.l - m.r) / (W >= 520 ? 34 : 26)))));
svg.append('g').attr('transform', `translate(0,${H - m.b})`).call(d3.axisBottom(x).tickValues(days.filter((d, i) => i % step === 0).map((d) => d.date)).tickFormat((d) => String(+d.slice(8))).tickSize(0).tickPadding(6))
.call((g) => g.select('.domain').style('stroke', 'var(--cds-chart-axis)'));
el.replaceChildren(svg.node()); const tip = RJ.tip(el);
const g = svg.append('g').selectAll('g').data(days).join('g');
g.each(function (d) { let acc = 0; const gg = d3.select(this);
d.parts.forEach((v, k) => { if (!v) return; gg.append('rect').attr('x', x(d.date)).attr('width', x.bandwidth()).attr('y', y(acc + v)).attr('height', Math.max(0.5, y(acc) - y(acc + v))).style('fill', colors[k]); acc += v; });
if (opts.selected === d.date) gg.append('rect').attr('class', 'rj-colsel').attr('x', x(d.date) - 2).attr('width', x.bandwidth() + 4).attr('y', m.t - 6).attr('height', H - m.b - m.t + 6);
gg.append('rect').attr('x', x(d.date) - x.step() * x.paddingInner() / 2).attr('width', x.step()).attr('y', m.t).attr('height', H - m.t - m.b).style('fill', 'transparent').style('cursor', opts.onPick ? 'pointer' : null)
.on('pointermove', (ev) => tip.show(ev, d.title || `${RJ.day(d.date)}: ${RJ.int(tot(d))}`)).on('pointerleave', (ev) => { if (ev.pointerType === 'mouse') tip.hide(); })
.on('click', () => opts.onPick && opts.onPick(d.date)); });
el.dataset.base = el.dataset.base || el.getAttribute('aria-label') || '';
const hi = d3.greatest(days, tot);
el.setAttribute('aria-label', el.dataset.base + (hi ? `: ${days.filter((d) => tot(d) > 0).length} days with any, highest ${RJ.int(tot(hi))} on ${RJ.day(hi.date)}; ` + keys.map((k, i) => `${k} ${RJ.int(d3.sum(days, (d) => d.parts[i]))}`).join(', ') : ''));
};

RJ.failRow = (tb, s, cols) => { if (s && s.status === 'error') { const tr = tb.insertRow(), td = tr.insertCell(); td.colSpan = cols; td.className = 'l rj-fail'; td.textContent = 'This data did not load.'; } };
RJ.row = (tb, cells, cls) => { const tr = tb.insertRow(); if (cls) tr.className = cls;
const heads = tb.closest('table')?.tHead?.rows[0]?.cells || [];
for (const c of cells) { const td = tr.insertCell(); if (c && typeof c === 'object' && !(c instanceof Node)) { td.textContent = c.t ?? ''; if (c.c) td.className = c.c; if (c.miss) td.dataset.miss = c.miss; if (c.title) td.title = c.title; if (c.node) td.append(c.node); } else td.textContent = c ?? ''; }
[...tr.cells].forEach((td, i) => { if (heads[i]) td.dataset.label = heads[i].textContent.trim(); });
return tr; };
};
m.rjFn['rj-1'].call(window);
(m.rjParts = m.rjParts || []).push('rj-1:858d9ac7');
}
