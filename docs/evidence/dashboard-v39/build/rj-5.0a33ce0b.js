{
const m = document.getElementById('rj-parts') || window;
(m.rjFn = m.rjFn || {})['rj-5'] = function () {

const mtdRow = (dept) => { const s = dash.data('mtd'); return s.status === 'ok' ? s.data.find((r) => r.dept === dept) : null; };
dash.draw('kpi', (el) => { const r = mtdRow(el.dataset.dept); el.textContent = r ? RJ.pct(r.pct) : '—'; });
dash.draw('targetText', (el) => { el.textContent = RJ.pct(RJ.OVERALL[0], 0); });
dash.draw('mtdQty', (el) => { const r = mtdRow(el.dataset.dept); el.textContent = r && r.days > 0 && r[el.dataset.field] != null ? RJ.int(r[el.dataset.field]) : '—'; });
RJ.matched = (r) => (r.partial_pct != null && r.produced > 0 ? `matched days ${RJ.pct(r.partial_pct)}` : 'no production on the complete days');
RJ.incompleteText = (r) => { const days = r.incomplete_days ? r.incomplete_days.split(' ') : [];
return `Incomplete: ${RJ.range(days)} blank · ${RJ.matched(r)}`; };
RJ.rateText = (r) => (!r ? '—' : r.pct != null && isFinite(r.pct) ? RJ.pct(r.pct) : r.incomplete_days ? RJ.incompleteText(r) : 'No production · target not assessed');
RJ.incompleteTitle = (r) => `No official month rate: a register input is blank on ${RJ.range((r.incomplete_days || '').split(' ').filter(Boolean))}. Matched days only: ${RJ.matched(r)}`
+ (r.omitted_rejects || r.omitted_produced ? `, leaving out ${RJ.int(r.omitted_rejects)} rejects and ${RJ.int(r.omitted_produced)} produced on those days.` : '.');
dash.draw('pill', (el) => { const r = mtdRow(el.dataset.dept), d = el.dataset.dept, t = RJ.TARGETS[d];
if (r && r.pct == null && r.incomplete_days) { el.textContent = RJ.incompleteText(r); el.className = 'rj-pill rj-warnpill'; el.title = RJ.incompleteTitle(r); return; }
if (!r || r.pct == null || !isFinite(r.pct)) { el.textContent = r && r.pct == null && !(r.produced > 0) ? RJ.rateText(r) : '—'; el.className = r && r.pct == null ? 'rj-pill' : ''; el.title = ''; return; }
const over = r.pct > t; el.textContent = (over ? 'Above ' : 'Within ') + RJ.pct(t, d === 'Overall' ? 0 : 1); el.className = 'rj-pill ' + (over ? 'rj-bad' : 'rj-ok'); if (over) el.dataset.miss = `${r.pct}|${t}`; else delete el.dataset.miss; });
dash.draw('kpiBullet', (el) => { const r = mtdRow(el.dataset.dept), t = RJ.TARGETS[el.dataset.dept]; el.replaceChildren(); if (!r || r.pct == null || !isFinite(r.pct)) return;
const mx = Math.max(r.pct, t) * 1.35 || 1, f = document.createElement('i'), k = document.createElement('s'); f.style.width = `${(r.pct / mx) * 100}%`; if (r.pct <= t) f.className = 'ok'; else f.dataset.miss = `${r.pct}|${t}`;
k.style.left = `${(t / mx) * 100}%`; el.append(f, k); });
dash.draw('lastPct', (el) => { const s = dash.data('lastday'), r = s.status === 'ok' ? s.data.find((x) => x.dept === el.dataset.dept) : null, after = r && r.incomplete_after ? r.incomplete_after.split(' ') : [];
el.textContent = !r ? '—' : (r.date ? RJ.day(r.date) + ': ' + RJ.pct(r.pct) : 'no day assessed') + (after.length ? ` · ${RJ.range(after)} incomplete` : '') + (r.count_missing ? ` · ${r.count_missing}` : ''); });
dash.draw('warmKpi', (el) => { const s = dash.data('warmup'), r = s.status === 'ok' ? s.data[0] : null; el.textContent = r ? RJ.int(r.warm_up) + ' shots' : '—'; });
dash.draw('warmPill', (el) => { const s = dash.data('warmup'), r = s.status === 'ok' ? s.data[0] : null; if (!r || r.warm_up == null) { el.textContent = '—'; el.className = ''; return; }
const over = r.warm_up > r.target; el.textContent = (over ? 'Above ' : 'Within ') + r.target + ' shots'; el.className = 'rj-pill ' + (over ? 'rj-bad' : 'rj-ok'); if (over) el.dataset.miss = `${r.warm_up}|${r.target}`; else delete el.dataset.miss; });
dash.draw('warmBullet', (el) => { const s = dash.data('warmup'), r = s.status === 'ok' ? s.data[0] : null; el.replaceChildren(); if (!r || r.warm_up == null || !(r.target > 0)) return;
const mx = Math.max(r.warm_up, r.target) * 1.35, f = document.createElement('i'), k = document.createElement('s'); f.style.width = `${(r.warm_up / mx) * 100}%`; if (r.warm_up <= r.target) f.className = 'ok';
k.style.left = `${(r.target / mx) * 100}%`; el.append(f, k); });
dash.draw('warmFoot', (el) => { const s = dash.data('warmup'), r = s.status === 'ok' ? s.data[0] : null;
el.textContent = r ? `${RJ.day(r.date)}: ${RJ.pct(r.warm_pct)} of that day's casting · ${r.over_days} of ${r.cast_days} days over ${r.target}` : '—'; });
dash.draw('crx', (el) => { const s = dash.data('crsplit'); el.textContent = s.status === 'ok' ? RJ.pct(s.data[0].excl_pct) : '—'; });
dash.draw('crxWarm', (el) => { const s = dash.data('crsplit'); if (s.status === 'ok' && s.data[0].excl_pct == null) { el.textContent = '— · GDC production blank on a day'; return; } el.textContent = s.status === 'ok' ? `${RJ.pct(s.data[0].warm_pct)} warm-up · ${RJ.pct(s.data[0].setting_pct)} setting` + (s.data[0].unresolved_days ? ` · ${s.data[0].unresolved_days} day${s.data[0].unresolved_days > 1 ? 's' : ''} unresolved` : '') : '—'; });
dash.draw('drv', (el) => { const s = dash.data('drivers'); if (s.status !== 'ok') { el.textContent = '—'; return; } const v = s.data[0][el.dataset.field];
el.textContent = /share|pct/.test(el.dataset.field) ? RJ.pct(v, 1) : RJ.int(v); });
RJ.dailyLoss = (el, days, target, month) => {
const W = Math.max(260, el.clientWidth), m = { l: 44, r: 12, t: 22, b: 24 }, H1 = 150, gap = 34, H2 = 64, H = m.t + H1 + gap + H2 + m.b;
const dates = []; for (let d = days[0].date.slice(0, 8) + '01'; d <= days[days.length - 1].date; d = RJ.addDays(d, 1)) dates.push(d);
const by = Object.fromEntries(days.map((r) => [r.date, r])), x = d3.scaleBand().domain(dates).range([m.l, W - m.r]).paddingInner(0.25), cx = (d) => x(d) + x.bandwidth() / 2;
const rateOf = (r) => (r && !r.no_gdc && r.overall_pct != null ? r.overall_pct : null), rej = (r) => (r.cr || 0) + (r.mr || 0) + (r.cram || 0);
const top = Math.max(target, month || 0, d3.max(days, (r) => rateOf(r) || 0)) * 1.12, y = d3.scaleLinear().domain([0, top]).range([m.t + H1, m.t]);
const y2top = m.t + H1 + gap, y2 = d3.scaleLinear().domain([0, d3.max(days, rej) || 1]).nice(2).range([y2top + H2, y2top]);
const svg = d3.create('svg').attr('viewBox', `0 0 ${W} ${H}`).attr('height', H).attr('aria-hidden', 'true');
svg.append('g').attr('transform', `translate(${m.l},0)`).call(d3.axisLeft(y).ticks(4).tickFormat((v) => (v * 100).toFixed(top < 0.05 ? 1 : 0) + '%').tickSize(-(W - m.l - m.r)).tickPadding(6))
.call((g) => { g.select('.domain').remove(); g.selectAll('line').style('stroke', 'var(--cds-chart-grid)'); });
const pts = dates.map((d) => ({ d, r: by[d], v: rateOf(by[d]) }));
const clip = `rj-above-${Math.random().toString(36).slice(2, 8)}`;
svg.append('clipPath').attr('id', clip).append('rect').attr('x', 0).attr('y', 0).attr('width', W).attr('height', y(target));
svg.append('path').datum(pts).attr('class', 'rj-lossband').attr('clip-path', `url(#${clip})`).attr('d', d3.area().defined((q) => q.v != null).x((q) => cx(q.d)).y0(y(target)).y1((q) => y(q.v)));
svg.append('line').attr('x1', m.l).attr('x2', W - m.r).attr('y1', y(target)).attr('y2', y(target)).style('stroke', 'var(--color-fg-muted)').style('stroke-width', 1.5).attr('stroke-dasharray', '5 4');
svg.append('text').attr('class', 'rj-ref').attr('x', m.l + 4).attr('y', y(target) + 13).text(`Target ${RJ.pct(target, 0)}`);
if (month != null) { svg.append('line').attr('class', 'rj-monthline').attr('x1', m.l).attr('x2', W - m.r).attr('y1', y(month)).attr('y2', y(month)).style('stroke', 'var(--color-fg)').style('stroke-width', 1).attr('stroke-dasharray', '1 3'); }
svg.append('path').datum(pts).attr('fill', 'none').style('stroke', 'var(--color-fg-muted)').attr('stroke-width', 2)
.attr('d', d3.line().defined((q) => q.v != null).x((q) => cx(q.d)).y((q) => y(q.v)));
const real = pts.filter((q) => q.v != null), over = real.filter((q) => q.v > target), hi = real.length ? d3.greatest(real, (q) => q.v) : null;
for (const q of real) svg.append('circle').attr('class', q === hi ? 'rj-hidot' : null).attr('cx', cx(q.d)).attr('cy', y(q.v)).attr('r', q === hi ? 4 : 2.5).style('fill', q === hi ? 'var(--color-fg)' : 'var(--color-fg-muted)');
const castDays = days.filter((r) => r.gdc_production > 0), med = castDays.length ? d3.median(castDays, (r) => r.gdc_production) : 0;
const low = (r) => r && r.gdc_production > 0 && med > 0 && r.gdc_production < med / 2;
if (hi) svg.append('text').attr('class', 'rj-anno rj-hilabel').attr('x', cx(hi.d)).attr('y', y(hi.v) - 8).attr('text-anchor', cx(hi.d) > W - 90 ? 'end' : cx(hi.d) < m.l + 70 ? 'start' : 'middle')
.text(`${RJ.pct(hi.v, 1)} · ${RJ.day(hi.d)}` + (low(hi.r) ? ` · only ${RJ.int(hi.r.gdc_production)} cast` : ''));
for (const q of pts) if (q.r && q.r.no_gdc) svg.append('path').attr('class', 'rj-nocastmark').attr('d', d3.symbol(d3.symbolDiamond, 46)()).attr('transform', `translate(${cx(q.d)},${y(0) - 6})`).style('fill', 'none').style('stroke', 'var(--color-fg)').style('stroke-width', 1.5);
for (const q of pts) if (q.r && q.r.idle_rejects) svg.append('rect').attr('class', 'rj-idlemark').attr('x', cx(q.d) - 4).attr('y', y(0) - 10).attr('width', 8).attr('height', 8).style('fill', 'none').style('stroke', 'var(--color-fg)').style('stroke-width', 1.5);
svg.append('text').attr('class', 'rj-anno rj-anno-ref rj-paneltitle').attr('x', m.l).attr('y', y2top - 10).text('Rejected wheels by department');
const DEPTS = [['cr', 'CR', 'var(--rj-dept-cr)'], ['mr', 'MR', 'var(--rj-dept-mr)'], ['cram', 'CRAM', 'var(--rj-dept-cram)']];
for (const q of pts) { if (!q.r) continue; let base = 0;
for (const [k, , c] of DEPTS) { const v = q.r[k] || 0; if (v <= 0) continue; const y0 = y2(base), y1 = y2(base + v); base += v;
svg.append('rect').attr('class', 'rj-rejbar').attr('data-dept', k).attr('x', x(q.d)).attr('width', x.bandwidth()).attr('y', y1).attr("height", Math.max(0.5, y0 - y1))
.style('fill', c).style('stroke', 'var(--color-panel)').style('stroke-width', 1); } }
svg.append('g').attr('transform', `translate(${m.l},0)`).call(d3.axisLeft(y2).ticks(2).tickFormat((v) => (v >= 1000 ? (v / 1000) + 'k' : v)).tickSize(0).tickPadding(6)).call((g) => g.select('.domain').remove());
const step = W < 420 ? 7 : 4, ticks = dates.filter((d, i) => i % step === 0);
svg.append('g').attr('transform', `translate(0,${H - m.b})`).call(d3.axisBottom(x).tickValues(ticks).tickFormat((d) => String(+d.slice(8))).tickSize(0).tickPadding(6)).call((g) => g.select('.domain').style('stroke', 'var(--cds-chart-axis)'));
const key = document.createElement('div'); key.className = 'rj-legend rj-deptkey';
for (const [, n, c] of DEPTS) { const s = document.createElement('span'), i = document.createElement('i'); i.style.background = c; s.append(i, n); key.append(s); }
if (month != null) { const s = document.createElement('span'), i = document.createElement('i'); s.className = 'rj-monthkey'; i.className = 'rj-dotline'; s.append(i, `Month ${RJ.pct(month)}`); key.append(s); }
el.replaceChildren(svg.node(), key); const tip = RJ.tip(el);
const parts = (r) => `CR ${r.cr == null ? 'blank' : RJ.int(r.cr)} · MR ${r.mr == null ? 'blank' : RJ.int(r.mr)} · CRAM ${r.cram == null ? 'blank' : RJ.int(r.cram)}` + ([r.cr, r.mr, r.cram].some((v) => v == null) ? '; partial count' : '');
const say = (q) => { const r = q.r, day = RJ.day(q.d); if (!r) return `${day}: no register row`;
if (r.no_gdc) return (r.in_month ? `${day}: No casting · ${RJ.int(rej(r))} rejects included in the month` : `${day}: No casting · ${RJ.int(rej(r))} rejects recorded, not in the month's total (a register input is blank)`) + ` (${parts(r)})`;
if (r.idle_rejects) return `${day}: ${RJ.int(rej(r))} rejects booked · no production · ${r.in_month ? 'included in the month' : "not in the month's total (a register input is blank)"} (${parts(r)})`;
if (r.overall_pct == null) return r.blank ? `${day}: no rate (a register input is blank) · ${parts(r)}` : `${day}: no production`;
return `${day}: ${RJ.pct(r.overall_pct)} overall (${RJ.int(rej(r))} rejected of ${RJ.int(r.gdc_production)} cast${low(r) ? `, a low-volume day: under half the median casting day of ${RJ.int(med)} cast` : ''}: ${parts(r)})${r.overall_pct > target ? ' · above the 5% target' : ''}`; };
for (const q of pts) d3.select(svg.node()).append('rect').attr('x', x(q.d) - x.step() * x.paddingInner() / 2).attr('width', x.step()).attr('y', m.t).attr('height', H - m.t - m.b).style('fill', 'transparent')
.on('pointerenter pointermove', (ev) => tip.show(ev, say(q))).on('pointerleave', () => tip.hide());
el.setAttribute('aria-label', `Daily overall rejection, ${RJ.day(dates[0])} to ${RJ.day(dates[dates.length - 1])}: ${over.length} of ${real.length} days with a rate above the 5% target` + (hi ? `; highest ${RJ.pct(hi.v)} on ${RJ.day(hi.d)}${low(hi.r) ? ` (${RJ.int(hi.r.gdc_production)} cast, under half the median day)` : ''}` : '')
+ (month != null ? `; the month ${RJ.pct(month)}` : '') + `; ${pts.filter((q) => q.r && q.r.no_gdc).length} no-casting days; ${pts.filter((q) => q.r && q.r.idle_rejects).length} days with rejects booked and no production; ${pts.filter((q) => q.r && q.r.overall_pct == null && q.r.blank).length} days with a blank input; ${pts.filter((q) => !q.r).length} dates without a register row. Below: rejected wheels per day by department.`);
const tl = el.querySelector('svg .rj-ref'), hl = el.querySelector('svg .rj-hilabel'), meet = (a, b) => { if (!a || !b || !a.getBBox) return false; const p = a.getBBox(), q = b.getBBox(); return p.x < q.x + q.width && q.x < p.x + p.width && p.y < q.y + q.height && q.y < p.y + p.height; };
if (meet(tl, hl)) { tl.setAttribute('x', W - m.r - 4); tl.setAttribute('text-anchor', 'end'); }
if (meet(tl, hl)) hl.setAttribute('y', +hl.getAttribute('y') + 24); };
dash.draw('ovDailyHead', (el) => { const s = dash.data('days'); if (s.status !== 'ok' || !s.data.length) { el.textContent = '—'; return; }
const cast = s.data.filter((r) => r.gdc_production > 0), real = cast.filter((r) => r.overall_pct != null), part = cast.filter((r) => r.overall_pct == null), T = RJ.OVERALL[0];
const over = real.filter((r) => r.overall_pct > T), hi = real.length ? d3.greatest(real, (r) => r.overall_pct) : null;
const kn = (r) => (r.cr || 0) + (r.mr || 0) + (r.cram || 0), unk = s.data.filter((r) => r.gdc_production == null && (r.blank || kn(r) > 0)), rejBlank = unk.some((r) => [r.cr, r.mr, r.cram].some((v) => v == null)), unkSum = d3.sum(unk, kn);
const allBlank = unk.every((r) => [r.cr, r.mr, r.cram].every((v) => v == null)), which = ['CR', 'MR', 'CRAM'].filter((k) => unk.some((r) => r[k.toLowerCase()] == null));
const unkTxt = unk.length ? `Casting production is missing for ${RJ.range(unk.map((r) => r.date))}; ` + (!rejBlank ? `${RJ.int(unkSum)} rejects were recorded.` : allBlank ? `${unk.length === 1 ? 'its' : 'their'} reject counts are blank too.`
: `${unkSum > 0 ? RJ.int(unkSum) + ' rejects were recorded' : 'no other rejects were recorded'} and the ${which.join(' and ')} count${which.length > 1 ? 's are' : ' is'} blank.`) : '';
if (!cast.length) { el.textContent = unkTxt || 'No casting day yet.'; return; }
const known = (r) => (r.cr || 0) + (r.mr || 0) + (r.cram || 0), lb = (r) => known(r) / r.gdc_production, already = part.filter((r) => lb(r) > T);
const worst = hi && hi.overall_pct > T ? `; the worst, ${RJ.day(hi.date)}, at ${RJ.pct(hi.overall_pct, 1)}` : '';
if (!part.length && unk.length) { el.textContent = `${real.length} confirmed casting day${real.length === 1 ? '' : 's'} (${over.length} above the 5% target, ${real.length - over.length} within). ` + unkTxt; return; }
if (!part.length) { el.textContent = over.length === real.length ? `Every casting day was above the 5% target (${real.length} of ${real.length})${worst}.`
: !over.length ? `Every casting day was within the 5% target (${real.length} of ${real.length}).` : `${over.length} of ${real.length} casting days above the 5% target${worst}.`; return; }
el.textContent = `${real.length} of ${cast.length} casting day${cast.length === 1 ? '' : 's'} ${real.length === 1 ? 'has' : 'have'} a complete rate` + (real.length ? ` (${over.length} of them above the 5% target)` : '') + '. '
+ (already.length === 1 && part.length === 1 ? `The incomplete day, ${RJ.day(already[0].date)}, is already above the 5% target: at least ${RJ.int(known(already[0]))} of ${RJ.int(already[0].gdc_production)} cast rejected.`
: already.length ? `${already.length} of the ${part.length} incomplete days are already above the target from their recorded rejects alone (${RJ.range(already.map((r) => r.date))}).`
: `${part.length === 1 ? 'One day has' : part.length + ' days have'} no complete rate yet (${RJ.range(part.map((r) => r.date))}).`) + (unkTxt ? ' ' + unkTxt : ''); });
dash.draw('ovBookedHead', (el) => { const s = dash.data('booked'); if (s.status !== 'ok' || !s.data.length) { el.textContent = '—'; return; }
const r0 = s.data[0]; if (r0.eligible === 0) { el.textContent = 'Overall unavailable · no complete register dates.'; return; }
const by = ['CR', 'MR', 'CRAM'].map((d) => [d, d3.sum(s.data.filter((r) => r.dept === d), (r) => r.wheels)]).sort((a, b) => b[1] - a[1]), sh = by.map(([d, v]) => `${d} ${RJ.pct(v / r0.total, 0)}`).join(' · ');
const nd = r0.incomplete ? r0.omitted_dates.split(' ').filter(Boolean).length : 0;
el.textContent = r0.incomplete ? `${RJ.int(r0.total)} rejects on complete dates (${sh}) · ${RJ.int(r0.omitted)} more recorded on ${nd === 1 ? 'an incomplete date' : nd + ' incomplete dates'}.`
: `${RJ.int(r0.total)} rejected wheels in the month: ${sh}.`; });
dash.draw('ovDaily', (el) => { const s = dash.data('days'); if (s.status !== 'ok' || !s.data.length) return RJ.empty(el, s); const mt = dash.data('mtd'), ov = mt.status === 'ok' ? mt.data.find((r) => r.dept === 'Overall') : null; RJ.dailyLoss(el, s.data, RJ.OVERALL[0], ov && ov.pct != null ? ov.pct : null); });
dash.draw('ovDailyNote', (el) => { const s = dash.data('days'); if (s.status !== 'ok' || !s.data.length) { el.textContent = ''; return; }
const real = s.data.filter((r) => !r.no_gdc && r.overall_pct != null), over = real.filter((r) => r.overall_pct > RJ.OVERALL[0]), nc = s.data.filter((r) => r.no_gdc && r.in_month), ncOut = s.data.filter((r) => r.no_gdc && !r.in_month), bl = s.data.filter((r) => r.overall_pct == null && r.blank);
const have = new Set(s.data.map((r) => r.date)), miss = []; for (let d = s.data[0].date.slice(0, 8) + '01'; d <= s.data[s.data.length - 1].date; d = RJ.addDays(d, 1)) if (!have.has(d)) miss.push(d);
el.textContent = 'Daily rate = (CR + MR + CRAM) ÷ wheels cast (GDC); shaded red where above the 5% target; the dotted line is the month\'s Overall (in the key). Below: each day\'s rejected wheels by department.' + (nc.length ? ` ◇ No casting · rejects included in month (${RJ.range(nc.map((r) => r.date))}).` : '')
+ (ncOut.length ? ` ◇ No casting, and a register input blank, so its rejects are not in the month's total (${RJ.range(ncOut.map((r) => r.date))}).` : '')
+ (bl.some((r) => !r.no_gdc) ? ` A gap is a day with a blank register input (${RJ.range(bl.filter((r) => !r.no_gdc).map((r) => r.date))}).` : '')
+ (s.data.some((r) => r.idle_rejects && r.in_month) ? ` □ Rejects booked with no production (${RJ.range(s.data.filter((r) => r.idle_rejects && r.in_month).map((r) => r.date))}); included in the month.` : '')
+ (s.data.some((r) => r.idle_rejects && !r.in_month) ? ` □ Rejects booked with no production and a register input blank, so not in the month's total (${RJ.range(s.data.filter((r) => r.idle_rejects && !r.in_month).map((r) => r.date))}).` : '')
+ (miss.length ? ` No register row: ${RJ.range(miss)} (the line breaks there).` : ''); });
dash.draw('ovBooked', (el) => { const s = dash.data('booked'); if (s.status !== 'ok' || !s.data.length) return RJ.empty(el, s);
if (s.data[0].eligible === 0) return RJ.empty(el, { status: 'ok', data: [] }, 'Overall unavailable · no complete register dates');
const sub = { 'Casting defects': 'casting defects', 'Warm-up': 'warm-up', 'Machine setting': 'machine setting', 'CR not reconciled by date': 'split not reconciled' }, r0 = s.data[0], tot = r0.total;
const share = (v) => (v > 0 && v / tot < 0.005 ? '<1%' : RJ.pct(v / tot, 0)), NAME = { CR: 'CR · casting rejection', MR: 'MR · machining', CRAM: 'CRAM · found after casting' };
const COLOR = { CR: 'var(--rj-dept-cr)', MR: 'var(--rj-dept-mr)', CRAM: 'var(--rj-dept-cram)' }, SHADE = ['var(--rj-dept-cr)', 'var(--rj-cr-2)', 'var(--rj-cr-3)'];
const depts = ['CR', 'MR', 'CRAM'].map((d) => ({ d, v: d3.sum(s.data.filter((r) => r.dept === d), (r) => r.wheels) })).filter((x) => x.v > 0).sort((a, b) => b.v - a.v), max = d3.max(depts, (x) => x.v) || 1;
const mk = (tag, cls, text) => { const e = document.createElement(tag); if (cls) e.className = cls; if (text != null) e.textContent = text; return e; };
const box = mk('div', 'rj-bk');
for (const { d, v } of depts) { const row = mk('div', 'rj-bk-row'); row.dataset.dept = d; row.dataset.label = NAME[d];
const head = mk('div', 'rj-bk-head'); head.append(mk('span', 'rj-bk-name', NAME[d]), mk('span', 'rj-bk-val', `${RJ.int(v)} · ${share(v)}`));
const bar = mk('div', 'rj-bk-bar'); bar.style.width = `${(v / max) * 100}%`; bar.title = `${NAME[d]}: ${RJ.int(v)} of ${RJ.int(tot)} rejected wheels`;
row.append(head, bar);
if (d === 'CR') { const parts = s.data.filter((r) => r.dept === 'CR' && r.wheels > 0), list = mk('ul', 'rj-bk-parts');
parts.forEach((r, i) => { const open = r.category === 'CR not reconciled by date', c = open ? '' : SHADE[Math.min(i, SHADE.length - 1)], seg = mk('i', 'rj-bk-seg' + (open ? ' rj-bk-open' : ''));
seg.style.flexGrow = r.wheels; if (c) seg.style.background = c; seg.title = `${sub[r.category] || r.category}: ${RJ.int(r.wheels)} · ${share(r.wheels)} of all rejected wheels`; bar.append(seg);
const li = mk('li'); li.dataset.label = sub[r.category] || r.category; const sw = mk('i', open ? 'rj-bk-open' : ''); if (c) sw.style.background = c;
li.append(sw, mk('span', null, `${sub[r.category] || r.category} `), mk('b', 'rj-bk-val', `${RJ.int(r.wheels)} · ${share(r.wheels)}`)); list.append(li); });
row.append(list); }
else { const seg = mk('i', 'rj-bk-seg'); seg.style.flexGrow = 1; seg.style.background = COLOR[d]; bar.append(seg); }
box.append(row); }
el.replaceChildren(box);
el.setAttribute('aria-label', `Rejected wheels by where they were booked, ${RJ.int(tot)} in all: ` + depts.map(({ d, v }) => `${NAME[d]} ${RJ.int(v)} (${share(v)})`).join(', ')
+ '; CR\'s parts: ' + s.data.filter((r) => r.dept === 'CR' && r.wheels > 0).map((r) => `${sub[r.category] || r.category} ${RJ.int(r.wheels)}`).join(', ') + '.'); });
dash.draw('ovBookedNote', (el) => { const s = dash.data('booked'); if (s.status !== 'ok' || !s.data.length) { el.textContent = ''; return; }
const g = (d) => d3.sum(s.data.filter((r) => r.dept === d), (r) => r.wheels), r0 = s.data[0], tot = r0.total;
const left = r0.incomplete ? ` Not in this total: ${RJ.int(r0.omitted)} rejects recorded on ${RJ.range(r0.omitted_dates.split(' '))}, where a register input is blank.` : '';
if (r0.eligible === 0) { el.textContent = `Overall unavailable · no complete register dates.${r0.incomplete ? ` Recorded rejects on dates with a blank register input: ${RJ.int(r0.omitted)} (${RJ.range(r0.omitted_dates.split(' '))}).` : ''}`; return; }
const open = (r0.open_detail || '').split('\u001e').filter(Boolean).map((x) => { const [d, why] = x.split('|'); return `${RJ.day(d)} (${why})`; });
el.textContent = `The total is the month's Overall figure; machine setting is counted once, under CR.`
+ (open.length ? ` CR is split into casting defects, warm-up and machine setting only on the dates where those parts equal the date's CR; on ${open.length === 1 ? 'one date' : open.length + ' dates'} its ${RJ.int(r0.open)} stay whole (striped): ${open.join('; ')}.` : ' On every date CR equals its parts.')
+ left + ' Sources: casting defects, the GDC stage sheet; the rest, the register.'; });

dash.draw('trend', (el) => { const s = dash.data('days'); if (s.status !== 'ok') return RJ.empty(el, s);
const f = RJ.FIELD[el.dataset.dept]; const pts = s.data.filter((r) => r[f] != null || r.blank).map((r) => ({ date: r.date, v: r[f],
nocast: r.no_gdc && (f === 'overall_pct' || f === 'cr_pct') && r[f] != null, text: r.no_gdc && (f === 'overall_pct' || f === 'cr_pct') && r[f] != null ? `0% (no casting; ${RJ.int(f === 'cr_pct' ? r.cr : (r.cr || 0) + (r.mr || 0) + (r.cram || 0))} rejects counted in the month)` : r[f] == null ? 'no value: a register cell is blank' : undefined }));
const d = el.dataset.dept; const lab = { annotate: true, yLabel: '% rejected' };
RJ.lines(el, [{ name: d, color: RJ.P.neutral, points: pts }], d === 'Overall' ? { refs: RJ.OVERALL, h: 170, ...lab } : { ref: RJ.TARGETS[d], h: 170, ...lab }); });

dash.draw('ovModels', (el) => { const s = dash.data('models'); if (s.status !== 'ok' || !s.data.some((r) => r.cram > 0)) return RJ.empty(el, s);
RJ.hbar(el, [...s.data].sort((a, b) => b.cram - a.cram).slice(0, 6).map((r) => ({ label: r.model, value: r.cram,
text: `${RJ.int(r.cram)} · ${RJ.pct(r.cram_pct)}${r.cram_pct > RJ.TARGETS.CRAM ? ' ▲' : ''}`, color: 'var(--rj-dept-cram)' }))); });
dash.draw('ovModelsNote', (el) => { const s = dash.data('models'); el.textContent = s.status === 'ok' ? `Top ${Math.min(6, s.data.filter((r) => r.cram > 0).length)} of ${s.data.filter((r) => r.cram > 0).length} models with CRAM · parts · CRAM % · ▲ above the ${RJ.pct(RJ.TARGETS.CRAM, 1)} target` : '—'; });
dash.draw('ovStages', (el) => { const s = dash.data('models'); if (s.status !== 'ok') return RJ.empty(el, s); const c = ['var(--rj-st-mc)', 'var(--rj-st-pt)', 'var(--rj-st-fi)'];
const mc = d3.sum(s.data, (r) => r.cram_mc), pt = d3.sum(s.data, (r) => r.cram_pt), fi = d3.sum(s.data, (r) => r.cram_fi), t = mc + pt + fi;
RJ.hbar(el, [{ label: 'Machining', value: mc, text: `${RJ.int(mc)} · ${RJ.pct(mc / t, 0)}`, color: c[0] }, { label: 'PT', value: pt, text: `${RJ.int(pt)} · ${RJ.pct(pt / t, 0)}`, color: c[1] },
{ label: 'Final', value: fi, text: `${RJ.int(fi)} · ${RJ.pct(fi / t, 0)}`, color: c[2] }], { bh: 34 }); });

const modelList = () => { const s = dash.data('models'); return s.status === 'ok' ? s.data : []; };
dash.draw('modelRows', (tb) => { const s = dash.data('models'); tb.replaceChildren(); if (s.status !== 'ok') return RJ.failRow(tb, s, 12);
if (!s.data.length) { const tr = tb.insertRow(), td = tr.insertCell(); td.colSpan = 12; td.className = 'l rj-foot'; td.textContent = 'No data.'; return; }
const k = RJ.state.sort, rows = [...s.data].sort((a, b) => (b[k] ?? -1) - (a[k] ?? -1)); const maxShare = d3.max(rows, (r) => r.cram_share) || 1;
for (const r of rows) {
const bar = document.createElement('span'); bar.className = 'rj-bar-cell'; bar.style.width = Math.round(40 * r.cram_share / maxShare) + 'px'; bar.style.background = 'var(--rj-dept-cram)';
const tr = RJ.row(tb, [{ t: r.model, c: 'l' }, RJ.int(r.cram), { t: RJ.pct(r.cram_pct), c: r.cram_pct > RJ.TARGETS.CRAM ? 'rj-bad' : '', miss: r.cram_pct > RJ.TARGETS.CRAM ? `${r.cram_pct}|${RJ.TARGETS.CRAM}` : null }, { t: RJ.pct(r.cram_share, 1), node: bar },
RJ.int(r.net_mc), RJ.int(r.mr), { t: RJ.pct(r.mr_pct), c: r.mr_pct > RJ.TARGETS.MR ? 'rj-bad' : '', miss: r.mr_pct > RJ.TARGETS.MR ? `${r.mr_pct}|${RJ.TARGETS.MR}` : null },
RJ.int(r.gdc_prod), RJ.int(r.cr), RJ.pct(r.cr_pct), RJ.int(r.warm_up), { t: r.customer, c: 'l' }], 'rj-click' + (r.model === RJ.state.model ? ' rj-sel' : ''));
tr.dataset.key = r.model; tr.tabIndex = r.model === RJ.state.model ? 0 : -1; tr.setAttribute('aria-selected', String(r.model === RJ.state.model));
const pick = () => { RJ.state.model = r.model; const back = document.activeElement === tr; ['modelRows', 'modelPick', 'mk', 'mkf', 'modelDefects', 'modelStages', 'modelTrendHead', 'modelTrend'].forEach((n) => dash.draw(n));
if (back) for (const row of document.querySelectorAll('#models-table tbody tr')) if (row.dataset.key === r.model) row.focus();
const d = document.querySelector('#model-detail'); const calm = window.matchMedia && matchMedia('(prefers-reduced-motion: reduce)').matches;
if (d && d.scrollIntoView && !back) d.scrollIntoView({ behavior: calm ? 'auto' : 'smooth', block: 'nearest' }); };
tr.onclick = pick; tr.onkeydown = (ev) => { if (ev.key === 'Enter' || ev.key === ' ') { ev.preventDefault(); pick(); }
else if (ev.key === 'ArrowDown' || ev.key === 'ArrowUp') { ev.preventDefault(); const to = ev.key === 'ArrowDown' ? tr.nextElementSibling : tr.previousElementSibling; if (to) { tr.tabIndex = -1; to.tabIndex = 0; to.focus(); } } };
} });
dash.draw('modelPick', (sel) => { const rows = [...modelList()].sort((a, b) => b.cram - a.cram || b.cr - a.cr || a.model.localeCompare(b.model));
sel.replaceChildren(...rows.map((r) => new Option(r.model + (r.customer ? ' · ' + r.customer : ''), r.model)));
sel.value = RJ.state.model; sel.onchange = () => { RJ.state.model = sel.value; ['modelRows', 'mk', 'mkf', 'modelDefects', 'modelStages', 'modelTrendHead', 'modelTrend'].forEach((n) => dash.draw(n)); }; });
const curModel = () => modelList().find((r) => r.model === RJ.state.model);
dash.draw('mk', (el) => { const m = curModel(); el.textContent = m ? (el.dataset.k === 'cram_share' ? RJ.pct(m[el.dataset.k], 1) : RJ.pct(m[el.dataset.k])) : '—';
});
dash.draw('mkf', (el) => { const m = curModel(); if (!m) { el.textContent = '—'; return; } const k = el.dataset.k;
el.textContent = k === 'cr' ? (m.gdc_prod > 0 ? `${RJ.int(m.cr)} of ${RJ.int(m.gdc_prod)} cast · ${RJ.int(m.warm_up)} warm-up` : `${RJ.int(m.cr)} casting defects · no GDC production recorded`) : k === 'mr' ? (m.net_mc > 0 ? `${RJ.int(m.mr)} of ${RJ.int(m.net_mc)} machined` : `${RJ.int(m.mr)} · no machining recorded`)
: k === 'cram' ? (m.net_mc > 0 ? `${RJ.int(m.cram)} of ${RJ.int(m.net_mc)} machined` : `${RJ.int(m.cram)} · no machining recorded`) : (m.customer || '—'); });
dash.draw('modelDefects', (el) => { const s = dash.data('model_defect'); if (s.status !== 'ok') return RJ.empty(el, s);
const groups = [['GDC (CR)', ['GDC (CR)']], ['Machining (MR)', ['Machining (MR)']], ['CRAM', RJ.CRAM_STAGES]]; const rows = [];
groups.forEach(([name, stages], gi) => { const by = {}; for (const r of s.data) if (r.model === RJ.state.model && stages.includes(r.stage)) by[r.defect] = (by[r.defect] || 0) + +r.qty;
const col = ['var(--rj-dept-cr)', 'var(--rj-dept-mr)', 'var(--rj-dept-cram)'][gi];
Object.entries(by).sort((a, b) => b[1] - a[1]).slice(0, 4).forEach(([d, q]) => rows.push({ label: name.split(' ')[0] + ' · ' + RJ.defect(d), value: q, text: RJ.int(q), color: col })); });
if (!rows.length) { el.replaceChildren(Object.assign(document.createElement('p'), { className: 'rj-foot', textContent: 'No defects recorded for this model.' })); return; }
RJ.hbar(el, rows); });
dash.draw('modelStages', (el) => { const m = curModel(); if (!m) return RJ.empty(el, dash.data('models')); const t = m.cram || 1, sh = (v) => (v > 0 && v / t < 0.005 ? '<1%' : RJ.pct(v / t, 0));
RJ.hbar(el, [{ label: 'At machining', value: m.cram_mc, text: `${RJ.int(m.cram_mc)} · ${sh(m.cram_mc)}`, color: 'var(--rj-st-mc)' },
{ label: 'At PT', value: m.cram_pt, text: `${RJ.int(m.cram_pt)} · ${sh(m.cram_pt)}`, color: 'var(--rj-st-pt)' },
{ label: 'At final', value: m.cram_fi, text: `${RJ.int(m.cram_fi)} · ${sh(m.cram_fi)}`, color: 'var(--rj-st-fi)' }]); });
dash.draw('modelStagesHead', (el) => { const m = curModel(); if (!m || !m.cram) { el.textContent = 'Where its CRAM was found'; return; }
el.textContent = `Where its CRAM was found: ${RJ.pct(m.cram_mc / m.cram, 0)} at machining · ${RJ.pct(m.cram_fi / m.cram, 0)} only at final`; });
RJ.netDaily = () => { const s = dash.data('model_daily'); return s.status === 'ok' && s.data.some((r) => r.stage === 'Machine setting'); };
dash.draw('modelTrendHead', (el) => { el.textContent = RJ.netDaily() ? 'Daily CRAM % of net machining (received − setting)' : 'Daily CRAM % of pieces received · no target line (the target is on net machining)'; });
dash.draw('modelTrend', (el) => { const s = dash.data('model_daily'); if (s.status !== 'ok') return RJ.empty(el, s); const net = RJ.netDaily();
const by = {}; for (const r of s.data) { if (r.model !== RJ.state.model) continue; const o = (by[r.date] = by[r.date] || { rec: 0, setting: 0, cram: 0 });
if (r.stage === 'Machining (MR)') o.rec += +r.processed; if (r.stage === 'Machine setting') o.setting += +r.rejected; if (r.stage.startsWith('CRAM')) o.cram += +r.rejected; }
const den = (o) => (net ? o.rec - o.setting : o.rec);
const pts = Object.entries(by).filter(([, o]) => den(o) > 0).sort().map(([date, o]) => ({ date, v: o.cram / den(o), text: `${RJ.pct(o.cram / den(o))} (${RJ.int(o.cram)} of ${RJ.int(den(o))}${net ? ' net' : ' received'})` }));
if (!pts.length) { const late = {}; for (const r of s.data) if (r.model === RJ.state.model && r.stage.startsWith('CRAM') && +r.rejected > 0) late[r.stage] = (late[r.stage] || 0) + +r.rejected;
const n = d3.sum(Object.values(late)), at = RJ.CRAM_STAGES.filter((k) => late[k]).map((k) => k.replace('CRAM found at ', '')).join(', ');
return RJ.empty(el, s, n ? `${RJ.int(n)} CRAM reject${n === 1 ? '' : 's'} booked at ${at}; no machining recorded for this model, so no rate.` : 'No machining recorded for this model.'); }
const have = new Set(pts.map((q) => q.date)), all = []; for (let d = pts[0].date.slice(0, 8) + '01'; d <= pts[pts.length - 1].date; d = RJ.addDays(d, 1)) all.push(have.has(d) ? pts.find((q) => q.date === d) : { date: d, v: null, text: 'no machining recorded' });
const mm = curModel(), avg = mm && mm.cram_pct != null ? mm.cram_pct : null, off = Object.entries(by).filter(([, o]) => !(den(o) > 0) && o.cram > 0).sort();
RJ.lines(el, [{ name: 'CRAM', color: RJ.P.neutral, points: all }], { ...(net ? { ref: RJ.TARGETS.CRAM } : {}), h: 150, avg, avgLabel: avg == null ? undefined : `this model's month ${RJ.pct(avg)} (as in the table)`,
keyNote: off.length ? `${RJ.int(d3.sum(off, ([, o]) => o.cram))} CRAM booked on days without machining (${RJ.range(off.map(([d]) => d))}), counted in the month` : undefined }); });

const deptStages = () => RJ.state.dept === 'CRAM' ? RJ.CRAM_STAGES : [RJ.state.dept];
dash.draw('pareto', (el) => { const s = dash.data('model_defect'); if (s.status !== 'ok') return RJ.empty(el, s);
const st = deptStages(), by = {}; for (const r of s.data) if (st.includes(r.stage)) by[r.defect] = (by[r.defect] || 0) + +r.qty;
const all = Object.entries(by).sort((a, b) => b[1] - a[1]), tot = d3.sum(all, (a) => a[1]); let cum = 0;
RJ.hbar(el, all.slice(0, 12).map(([d, q], i) => { cum += q; return { label: RJ.defect(d), value: q, text: `${RJ.int(q)} · ${RJ.pct(q / tot, 1)} · cum. ${RJ.pct(cum / tot, 0)}`, color: { 'GDC (CR)': 'var(--rj-dept-cr)', 'Machining (MR)': 'var(--rj-dept-mr)', CRAM: 'var(--rj-dept-cram)' }[RJ.state.dept] || RJ.P.neutral }; })); });
dash.draw('paretoNote', (el) => { const s = dash.data('model_defect'); if (s.status !== 'ok') { el.textContent = '—'; return; } const st = deptStages();
const n = new Set(s.data.filter((r) => st.includes(r.stage)).map((r) => RJ.defect(r.defect))).size;
el.textContent = `Top ${Math.min(12, n)} of ${n} defects · parts · share · cumulative share`; });
dash.draw('stageNote', (el) => { const s = dash.data('defectStage'); el.textContent = s.status === 'ok' ? `Top ${Math.min(10, s.data.length)} of ${s.data.length} CRAM defects · total = machining + PT + final · found at PT or final = machined before it was caught` : '—'; });
dash.draw('stageDefects', (el) => { const s = dash.data('defectStage'); if (s.status !== 'ok') return RJ.empty(el, s);
RJ.stack(el, s.data.slice(0, 10).map((r) => ({ label: RJ.defect(r.defect), parts: [r.at_machining, r.at_pt, r.at_final] })), ['Machining', 'PT', 'Final'], ['var(--rj-st-mc)', 'var(--rj-st-pt)', 'var(--rj-st-fi)'], RJ.int, { breakdown: true }); });
const heat = () => { const s = dash.data('model_defect'); if (s.status !== 'ok') return null; const st = deptStages();
const rows = s.data.filter((r) => st.includes(r.stage)); const byD = {}, byM = {};
for (const r of rows) { byD[r.defect] = (byD[r.defect] || 0) + +r.qty; byM[r.model] = (byM[r.model] || 0) + +r.qty; }
const defects = Object.entries(byD).sort((a, b) => b[1] - a[1]).slice(0, 8).map((a) => a[0]); const models = Object.entries(byM).sort((a, b) => b[1] - a[1]).slice(0, 8).map((a) => a[0]);
const cell = {}; for (const r of rows) cell[r.model + '|' + r.defect] = (cell[r.model + '|' + r.defect] || 0) + +r.qty; return { defects, models, cell }; };
const heatRange = (h) => { const vals = h.models.flatMap((m) => h.defects.map((d) => h.cell[m + '|' + d] || 0)).filter((v) => v > 0); return { vals, min: d3.min(vals) || 0, top: d3.max(vals) || 1 }; };
dash.draw('heatScale', (el) => { const h = heat(); if (!h) { el.textContent = ''; return; } const r = heatRange(h); el.textContent = r.vals.length ? `Shading from ${RJ.int(r.min)} to ${RJ.int(r.top)} parts` : ''; });
dash.draw('heatHead', (th) => { const h = heat(); th.replaceChildren(); if (!h) return; const tr = th.insertRow();
const a = document.createElement('th'); a.className = 'l'; a.textContent = 'Model'; tr.append(a);
for (const d of h.defects) { const x = document.createElement('th'); x.textContent = RJ.defect(d); x.style.whiteSpace = 'normal'; x.style.minWidth = '72px'; tr.append(x); } });
dash.draw('heatRows', (tb) => { const h = heat(); tb.replaceChildren(); if (!h) return; const max = d3.max(Object.values(h.cell)) || 1;
const { vals, min, top } = heatRange(h), span = top - min || 1, k = Math.min(1, (top - min) / top * 2);
for (const m of h.models) { const tr = tb.insertRow(); const td0 = tr.insertCell(); td0.className = 'l'; td0.textContent = m;
for (const d of h.defects) { const v = h.cell[m + '|' + d] || 0, td = tr.insertCell(); td.textContent = v ? RJ.int(v) : '·';
if (v) { const a = 0.08 + 0.42 * k * ((v - min) / span); td.style.background = `color-mix(in srgb, var(--rj-blue) ${Math.round(a * 100)}%, transparent)`;
if (k > 0.2 && v >= min + span * 0.75) td.style.fontWeight = '600'; } } } });

const study = () => { const s = dash.data('sample_cells'); if (s.status !== 'ok') return null; const [name, model] = RJ.state.study.split('|');
const rows = s.data.filter((r) => r.study === name && r.model === model); const first = rows.filter((r) => r.test !== 'Retest'); const re = rows.filter((r) => r.test === 'Retest');
const agg = (key) => { const by = {}; for (const r of first) { const o = (by[r[key]] = by[r[key]] || { key: r[key], t: 0, f: 0 }); o.t += +r.processed; o.f += +r.rejected; } return Object.values(by).map((o) => ({ ...o, rate: o.t ? o.f / o.t : 0 })); };
const t = d3.sum(first, (r) => +r.processed), f = d3.sum(first, (r) => +r.rejected); return { name, model, first, re, agg, t, f, rate: t ? f / t : 0 }; };
dash.draw('sk', (el) => { const s = study(); if (!s) { el.textContent = '—'; return; } const k = el.dataset.k; const dies = s.agg('die_tool').sort((a, b) => b.rate - a.rate);
if (k === 'tested') el.textContent = RJ.int(s.t); else if (k === 'rate') el.textContent = RJ.pct(s.rate);
else if (k === 'worst') el.textContent = dies[0] ? dies[0].key : '—';
else if (k === 'worstFoot') el.textContent = dies[0] && s.rate > 0 ? `${RJ.pct(dies[0].rate)} · ${(dies[0].rate / s.rate).toFixed(1)}× average` : '—';
else if (k === 'retest') { const rt = d3.sum(s.re, (r) => +r.processed), rf = d3.sum(s.re, (r) => +r.rejected); el.textContent = rt ? `${RJ.pct(rf / rt, 0)}` : 'No retests'; } });
dash.draw('dieChart', (el) => { const s = study(); if (!s) return RJ.empty(el, dash.data('sample_cells'));
const rows = s.agg('die_tool').sort((a, b) => b.rate - a.rate).map((o) => ({ label: o.key, value: o.rate, text: `${RJ.pct(o.rate)} · ${RJ.int(o.f)} of ${RJ.int(o.t)}${o.rate > s.rate * 1.5 ? ' · ▲ over 1.5× the average' : ''}`,
color: RJ.P.neutral }));
RJ.hbar(el, rows, { ref: s.rate }); });
dash.draw('shiftChart', (el) => { const s = study(); if (!s) return RJ.empty(el, dash.data('sample_cells'));
RJ.hbar(el, s.agg('shift').sort((a, b) => a.key.localeCompare(b.key)).map((o) => ({ label: o.key, value: o.rate, text: `${RJ.pct(o.rate)} · ${RJ.int(o.f)} of ${RJ.int(o.t)}`, color: RJ.P.neutral })), { ref: s.rate }); });
dash.draw('machineChart', (el) => { const s = study(); if (!s) return RJ.empty(el, dash.data('sample_cells'));
RJ.hbar(el, s.agg('machine').sort((a, b) => b.rate - a.rate).map((o) => ({ label: o.key, value: o.rate, text: `${RJ.pct(o.rate)} · ${RJ.int(o.t)} tested`, color: RJ.P.neutral })), { ref: s.rate, bh: 22 }); });
dash.draw('cellRows', (tb) => { const s = study(); tb.replaceChildren(); if (!s) return RJ.failRow(tb, dash.data("sample_cells"), 7);
const rows = s.first.filter((r) => +r.processed >= 1000).map((r) => ({ ...r, rate: +r.rejected / +r.processed })).sort((a, b) => b.rate - a.rate).slice(0, 10);
for (const r of rows) RJ.row(tb, [{ t: r.die_tool, c: 'l' }, { t: r.machine, c: 'l' }, { t: r.shift, c: 'l' }, RJ.int(+r.processed), RJ.int(+r.rejected),
RJ.pct(r.rate), s.rate > 0 ? (r.rate / s.rate).toFixed(1) + '×' + (r.rate > s.rate * 1.5 ? ' ▲ over 1.5×' : '') : '—']); });

dash.draw('rwk', (el) => { const k = el.dataset.k;
if (k === 'mins') { const s = dash.data('sample_rework'); const r = s.status === 'ok' ? s.data.find((x) => x.category === 'Runout') : null;
el.textContent = r ? (+r.reported_qty * +r.minutes_per_attempt / +r.recovered).toFixed(1) : '—'; return; }
const s = dash.data('reworkSum'); if (s.status !== 'ok') { el.textContent = '—'; return; } const rows = s.data, total = d3.sum(rows, (r) => r.qty);
const runout = rows.find((r) => r.category === 'Runout') || { qty: 0, pct_of_mc: 0 }, cast = rows.filter((r) => r.category === 'Casting Rework'), other = cast.find((r) => r.subtype === 'Other') || { qty: 0 };
if (k === 'total') el.textContent = RJ.int(total); else if (k === 'runout_share') el.textContent = RJ.pct(runout.qty / total, 1);
else if (k === 'runout_pct') el.textContent = RJ.int(runout.qty) + ' · ' + RJ.pct(runout.pct_of_mc, 2) + ' of machining';
else if (k === 'other_share') el.textContent = RJ.pct(other.qty / d3.sum(cast, (r) => r.qty), 0); });
dash.draw('reworkPareto', (el) => { const s = dash.data('reworkSum'); if (s.status !== 'ok') return RJ.empty(el, s); const c = [RJ.P.rw];
const color = {};
const fade = {};
const cap = (t) => t.charAt(0).toUpperCase() + t.slice(1); const tidy = (t) => cap(t.replace(/^Paint /i, '').replace(/Fuem/i, 'fume').replace(/over flow/i, 'overflow').replace(/non filling/i, 'non-filling'));
RJ.hbar(el, s.data.map((r) => ({ label: r.subtype && r.subtype !== r.category ? r.category.replace(' Rework', '') + ' · ' + tidy(r.subtype) : r.category,
value: r.qty, text: `${RJ.int(r.qty)} · ${RJ.pct(r.pct_of_mc, 1)}`, color: color[r.category] || c[0], fade: !!fade[r.category] }))); });
dash.draw('reworkTrend', (el) => { const rw = dash.data('rework_daily'), dy = dash.data('days'); if (rw.status !== 'ok' || dy.status !== 'ok') return RJ.empty(el, rw.status !== 'ok' ? rw : dy);
const mc = {}; for (const r of dy.data) mc[r.date] = r.mshop_production;
const dd = dy.data.map((r) => r.date).sort(), dates = []; if (dd.length) for (let d = dd[0]; d <= dd[dd.length - 1]; d = RJ.addDays(d, 1)) dates.push(d);
const series = [['Runout', 'PT runout', 'var(--rj-rw)', null], ['Casting Rework', 'Casting rework', 'var(--color-fg)', null], ['Welding', 'PT welding', 'var(--color-fg-muted)', '5 3']].map(([cat, name, color, dash]) => {
const by = {}; for (const r of rw.data) if (r.category === cat) by[r.date] = (by[r.date] || 0) + +r.qty;
return { name, color, dash, points: dates.map((date) => (mc[date] > 0 && by[date] != null ? { date, v: by[date] / mc[date], text: RJ.pct(by[date] / mc[date], 1) } : { date, v: null, text: !dd.includes(date) ? 'no register row' : mc[date] > 0 ? 'none recorded' : 'no machining production' })) }; });
RJ.lines(el, series, { h: 220, endLabels: true, fit: true }); });
dash.draw('recoveryRows', (tb) => { const s = dash.data('sample_rework'); tb.replaceChildren(); if (s.status !== 'ok') return RJ.failRow(tb, s, 10);
for (const r of s.data) { const q = +r.reported_qty, u = +r.unique_wheels, rec = +r.recovered, sc = +r.scrapped;
RJ.row(tb, [{ t: r.stage, c: 'l' }, { t: r.category, c: 'l' }, RJ.int(q), RJ.int(u), (q / u).toFixed(2), RJ.int(rec), RJ.int(sc), RJ.int(u - rec - sc), RJ.pct(rec / u, 1),   /* v37 (Astra): plain counts and an untargeted share, so no red or green */ (q * +r.minutes_per_attempt / rec).toFixed(1)]); } });

dash.draw('ck', (el) => { const s = dash.data('copq'); if (s.status !== 'ok') { el.textContent = '—'; return; } const rows = s.data, tot = d3.sum(rows, (r) => r.total), k = el.dataset.k;
if (k === 'total') el.textContent = RJ.inr(tot); else if (k === 'late_share') el.textContent = RJ.pct(d3.sum(rows, (r) => r.at_pt + r.at_fi) / tot, 0);
else if (k === 'top') el.textContent = rows[0] ? rows[0].model : '—'; else if (k === 'topFoot') el.textContent = rows[0] ? RJ.inr(rows[0].total) + ' · ' + RJ.pct(rows[0].total / tot, 0) + ' of total' : '—'; });
dash.draw('copqChart', (el) => { const s = dash.data('copq'); if (s.status !== 'ok') return RJ.empty(el, s);
RJ.stack(el, s.data.map((r) => ({ label: r.model, parts: [r.at_cast, r.at_mc, r.at_pt, r.at_fi] })), ['Casting', 'Machining', 'PT', 'Final'], ['var(--rj-dept-cr)', 'var(--rj-st-mc)', 'var(--rj-st-pt)', 'var(--rj-st-fi)'], RJ.inr); });

dash.draw('actionKpis', (host) => { const s = dash.data('sample_actions'); host.replaceChildren(); if (s.status !== 'ok') return;
for (const st of ['Open', 'In progress', 'Verifying', 'Closed']) { const n = s.data.filter((r) => r.status === st).length;
const box = document.createElement('div'); box.className = 'rj-kpi sample';
box.append(Object.assign(document.createElement('span'), { className: 'rj-kpi-label', textContent: st }), Object.assign(document.createElement('span'), { className: 'rj-kpi-value', textContent: String(n) }));
host.append(box); } });
dash.draw('actionRows', (tb) => { const s = dash.data('sample_actions'); tb.replaceChildren(); if (s.status !== 'ok') return RJ.failRow(tb, s, 9);
const tone = { 'Open': '', 'In progress': 'rj-warn', 'Verifying': 'rj-warn', 'Closed': 'rj-ok' };
for (const r of s.data) { const pill = Object.assign(document.createElement('span'), { className: 'rj-pill ' + (tone[r.status] || ''), textContent: r.status });
const before = r.rate_before === '' ? '—' : RJ.pct(+r.rate_before), after = r.rate_after === '' ? '—' : RJ.pct(+r.rate_after);
RJ.row(tb, [{ t: r.action_id, c: 'l' }, { t: r.issue, c: 'l wrap' }, { t: r.model, c: 'l' }, { t: r.owner_role, c: 'l' }, { t: RJ.day(r.due), c: 'l' }, { c: 'l', node: pill }, before,
{ t: after, c: r.rate_after !== '' && +r.rate_after < +r.rate_before ? 'rj-ok' : '' }, { t: r.verification, c: 'l wrap' }]); } });

const leakSel = (id) => { const d = dash.data(id); return d.status === 'ok' ? d.data.filter((r) => r.model === RJ.state.leak) : null; };
const leakLast = () => { const c = RJ.leakCov(); return c ? c.last : null; };
const leakP90 = () => { const t = leakSel('leak_tests'); if (!t || !t.length) return null;
const lags = t.map((r) => ({ lag: Math.round((new Date(r.test_date) - new Date(r.mfg_date)) / 864e5), q: +r.qty })).filter((x) => x.lag >= 0 && x.q > 0).sort((a, b) => a.lag - b.lag);
const tot = d3.sum(lags, (x) => x.q); if (!tot) return null; let acc = 0; for (const x of lags) { acc += x.q; if (acc >= 0.9 * tot) return x.lag; } return lags[lags.length - 1].lag; };
const leakCover = () => { const c = RJ.leakCov(); return c ? c.cover : null; };
const leakEarlyCast = () => { const t = leakSel('leak_tests'), m = leakMonth(); const e = t && t.length ? d3.min(t, (r) => r.mfg_date) : null; return e && m && e < m + '-01' ? e : null; };
dash.draw('leakNote', (el) => { const dies = leakSel('leak_die'); if (!dies) { el.textContent = '—'; return; }
const all = d3.sum(leakSel('leak_tests') || [], (r) => +r.qty), nov = d3.sum(leakCohortFailures(), (r) => +r.qty), last = leakLast();
const early = leakEarlyCast();
const m = leakMonth(), prev = m ? RJ.addDays(m + '-01', -1) : null;
el.textContent = `${RJ.state.leak}: ${RJ.int(nov)} leak failures among wheels cast in ${m ? RJ.monthName(m) : 'the month'} (${RJ.int(all)} in the tracker` + (early ? `, incl. wheels cast ${RJ.day(early)}–${RJ.day(prev)}` : '') + `), tested through ${last ? RJ.day(last) : '—'} · tested once · plant tracker`; });
dash.draw('leakDie', (el) => { const dies0 = leakSel('leak_die'); if (!dies0 || !dies0.length) return RJ.empty(el, dash.data('leak_die'));
const byDie = d3.rollup(leakCohortFailures(), (v) => d3.sum(v, (r) => +r.qty), (r) => r.die || ''), mach = Object.fromEntries(dies0.map((r) => [r.die, r.machines]));
const dies = [...new Set([...dies0.map((r) => r.die), ...byDie.keys()])].map((die) => ({ die, n: byDie.get(die) || 0, machines: mach[die] }));
const tot = d3.sum(dies, (r) => r.n) || 1;
RJ.hbar(el, dies.map((r) => ({ label: r.die ? 'Die ' + r.die : 'No die recorded', value: r.n, color: RJ.P.neutral,

text: `${RJ.int(r.n)} · ${RJ.pct(r.n / tot, 0)}`, title: `${r.die ? 'Die ' + r.die : 'No die recorded'}: ${RJ.int(r.n)} failures of wheels cast in ${leakMonth() ? RJ.monthName(leakMonth()) : 'the month'} (${RJ.pct(r.n / tot, 0)} of the model's); GDC machines ${r.machines || '—'}` }))
.sort((a, b) => b.value - a.value), { bh: 22 }); });
dash.draw('leakMfg', (el) => { const rows = leakSel('leak_mfg'), cover = leakCover(); if (!rows) return RJ.empty(el, dash.data('leak_mfg'));
const c0 = RJ.leakCov(); if (!c0) { el.replaceChildren(Object.assign(document.createElement('p'), { className: 'rj-foot', textContent: 'No leak tests recorded for this model yet: no casting-date rates.' })); return; }
if (!cover) { el.replaceChildren(Object.assign(document.createElement('p'), { className: 'rj-foot', textContent: 'No failure records in the tracker for this model, so the casting-to-test lag cannot be measured from the tracker: no casting-date rate yet. Test activity is listed under the grid below.' })); return; }
const c = RJ.leakCov(), m = leakMonth(), mine = rows.filter((r) => r.mfg_date.slice(0, 7) === m && +r.cast > 0 && c.status(r.mfg_date) !== 'awaiting');
const pts = mine.map((r) => c.status(r.mfg_date) === 'covered' ? { date: r.mfg_date, v: +r.rejects / +r.cast, text: `${RJ.pct(+r.rejects / +r.cast)} provisional (${RJ.int(+r.rejects)} failures per ${RJ.int(+r.cast)} wheels cast)` }
: { date: r.mfg_date, v: null, text: 'no rate: no settled test record for its follow-up days' });
if (!pts.some((p) => p.v != null)) return RJ.empty(el, null);
const gaps = []; for (const p of pts) { if (p.v != null) continue; const g = gaps[gaps.length - 1]; if (g && RJ.addDays(g.to, 1) === p.date) g.to = p.date; else gaps.push({ from: p.date, to: p.date, label: 'No settled test record' }); }
RJ.lines(el, [{ name: RJ.state.leak, color: RJ.P.neutral, points: pts }], { h: 160, gaps, keyNote: 'provisional: test activity on record, not every wheel confirmed tested' }); });
dash.draw('leakAwait', (el) => { const rows = leakSel('leak_mfg'), c = RJ.leakCov(); if (!rows || !c) { el.textContent = '—'; return; }
const m = leakMonth(), mine = rows.filter((r) => r.mfg_date.slice(0, 7) === m && +r.cast > 0), gap = mine.filter((r) => c.status(r.mfg_date) === 'gap'), later = mine.filter((r) => c.status(r.mfg_date) === 'awaiting');
el.textContent = [gap.length ? `No rate for wheels cast ${RJ.range(gap.map((r) => r.mfg_date))}: no settled test record for ${RJ.range(c.unknown)}.` : '',
later.length ? `Awaiting tests: cast ${RJ.range(later.map((r) => r.mfg_date))} (${RJ.int(d3.sum(later, (r) => +r.cast))} wheels, within the ${c.p}-day 90% lag of the last test).` : ''].filter(Boolean).join(' '); });
dash.draw('leakLag', (el) => { const rows = leakSel('leak_tests'); if (!rows) return RJ.empty(el, dash.data('leak_tests'));
if (!d3.sum(rows, (r) => +r.qty)) { el.replaceChildren(Object.assign(document.createElement('p'), { className: 'rj-foot', textContent: 'No failures recorded: lag not measured.' })); return; }
const b = [['Same or next day', 0, 1], ['2–3 days', 2, 3], ['4–7 days', 4, 7], ['8–14 days', 8, 14], ['15 days or more', 15, 999]], tot = d3.sum(rows, (r) => +r.qty);
RJ.hbar(el, b.map(([label, lo, hi]) => { const q = d3.sum(rows.filter((r) => { const d = (new Date(r.test_date) - new Date(r.mfg_date)) / 864e5; return d >= lo && d <= hi; }), (r) => +r.qty);
return { label, value: q, text: `${RJ.int(q)} · ${RJ.pct(q / tot, 0)}`, color: RJ.P.neutral }; }), { bh: 22 }); });
dash.draw('leakMachine', (el) => { const rows = leakSel('leak_machine'); if (!rows || !rows.length) return RJ.empty(el, dash.data('leak_machine'));
const none = rows.filter((r) => r.machine === 'not attributed'), top = rows.filter((r) => r.machine !== 'not attributed').sort((a, b) => +b.rejects - +a.rejects).slice(0, 8);
RJ.hbar(el, [...top.map((r) => ({ label: 'GDC ' + r.machine, value: +r.rejects, text: RJ.int(+r.rejects), color: RJ.P.neutral })),
...none.map((r) => ({ label: 'Not attributed', value: +r.rejects, text: `${RJ.int(+r.rejects)} (no machine listed that day)`, color: RJ.P.neutral }))], { bh: 22 }); });

RJ.pubIds = () => ['daily', 'model_stage', 'model_defect', 'model_daily', 'rework_daily'].concat(dash.data('defect_daily').status === 'ok' ? ['defect_daily'] : []);
RJ.revOf = (id) => { const d = dash.data(id); if (d.status !== 'ok') return null; const cols = d.columns || (d.data[0] ? Object.keys(d.data[0]) : []); const c = cols.find((k) => k.startsWith('pub_'));
return c ? c.slice(4) : d.data.length ? (d.data[0].pub || '') : null; };
RJ.PUB_TABLES = () => Object.keys((window.RJUP && window.RJUP.COLS) || {});
RJ.recProblems = (rec) => { const want = RJ.PUB_TABLES(), t = Array.isArray(rec && rec.tables) ? rec.tables : [], out = [];
if (t.length !== new Set(t).size) out.push('a table listed twice'); const miss = want.filter((id) => !t.includes(id)); if (miss.length) out.push(`${miss.join(', ')} not listed`);
if (rec.tables_count !== want.length) out.push('wrong table count'); if (!(rec.files_read_back >= want.length)) out.push(`${Math.max(0, want.length - (+rec.files_read_back || 0))} of ${want.length} files not read back`);
if (rec.records_read_back !== true) out.push('records not read back'); if (rec.title_read_back !== true) out.push('title not confirmed'); if (rec.complete !== true) out.push('marked incomplete'); return out; };
RJ.recOk = (rec) => !!rec && RJ.recProblems(rec).length === 0;
RJ.declaredNow = (rec) => { const tables = [...new Set([...(Array.isArray(rec && rec.tables) ? rec.tables : []), ...RJ.PUB_TABLES()])]; const unavailable = tables.filter((id) => dash.data(id).status !== 'ok');
const otherRev = tables.filter((id) => dash.data(id).status === 'ok' && RJ.revOf(id) !== rec.pub); return { tables, unavailable, otherRev }; };
RJ.pubRecord = async () => { const db = await window.claude.use('db'); if (!db) return undefined; const s = await db.doc('dash/publication').get(); return s && (typeof s.data === 'function' ? s.data() : s) || null; };
dash.draw('pubCheck', (el) => { const ids = RJ.pubIds();
const revs = ids.map((id) => { const d = dash.data(id); if (d.status !== 'ok') return null;
const cols = d.columns || (d.data[0] ? Object.keys(d.data[0]) : []); const c = cols.find((k) => k.startsWith('pub_'));
return c ? c.slice(4) : d.data.length ? (d.data[0].pub || '') : null; }).filter((v) => v !== null);
const say = (mixed, partial, gone) => { el.classList.toggle('on', !!(mixed || partial));
el.textContent = mixed ? 'These tables come from different publications: a publication did not finish, so figures may mix two workbooks. An editor should publish the workbook again.'
: partial === 'gone' ? `Part of this publication is not available now (${gone.join(', ')}): views that use it are empty. An editor should publish the workbook again.`
: partial ? 'This publication was not fully read back after it was saved (Data & KPIs says what). Treat its figures as unverified.' : ''; };
say(new Set(revs).size > 1);
const tok = (RJ.pubTok = (RJ.pubTok || 0) + 1);
(async () => { try { const db = await window.claude.use('db'); if (!db || tok !== RJ.pubTok) return;
const meta = await Promise.all(ids.map(async (id) => { try { const s = await db.doc('datasets/' + id).get(); const d = s && s.data ? s.data() : null; return d && d.updated && d.updated.pub || null; } catch { return null; } }));
const known = meta.filter((v) => v); if (tok === RJ.pubTok && (new Set(revs).size > 1 || new Set(known).size > 1 || (known.length && revs.some((r) => r && !known.includes(r))))) { say(true); return; }
const rec = await RJ.pubRecord(); if (tok !== RJ.pubTok || !rec || !revs[0] || rec.pub !== revs[0]) return;
const now = RJ.declaredNow(rec);
if (now.otherRev.length) say(true); else if (!RJ.recOk(rec)) say(false, true); else if (now.unavailable.length) say(false, 'gone', now.unavailable);
} catch { /* the file check above stands */ } })(); });


const WIP_STAGES = [['Before machining', 'Before shot blasting'], ['Before machining', 'Shot blasting OK'], ['After machining, before paint', 'M/C'], ['After machining, before paint', 'R/W'], ['After machining, before paint', 'R/O'], ['After machining, before paint', 'R/CUT']];
const wipData = () => { const s = dash.data('wip_snapshots'); return s.status === 'ok' && s.data.length ? s.data : null; };
const wipTime = (rows, side, d) => [...new Set(rows.filter((x) => x.date === d && x.side === side).map((x) => x.count_time))];
const wipTable = (host, head, body) => { const t = document.createElement('table'); t.className = 'rj-table rj-wip'; const tr = t.createTHead().insertRow();
head.forEach((x, i) => { const th = document.createElement('th'); th.className = i ? '' : 'l'; if (typeof x === 'string') th.textContent = x; else { th.append(x.t); if (x.s) { const s = document.createElement('small'); s.textContent = x.s; th.append(Object.assign(document.createElement('span'), { className: 'rj-vh', textContent: ' · ' }), document.createElement('br'), s); } } tr.append(th); });
const tb = t.createTBody(); for (const cells of body) RJ.row(tb, cells); host.replaceChildren(t); };
const WIP_NOSIDE = { t: 'Side not counted', c: 'rj-nocount', title: 'this side was not counted on this date' };
const WIP_NOMODEL = { t: 'Model not listed', c: 'rj-nocount', title: 'this model is not in this count of the plant sheet' };
const wipCell = (own, none = WIP_NOSIDE) => {
if (!own.length) return none;
const times = [...new Set(own.map((x) => x.count_time))];
if (times.length > 1) return { t: `${times.length} counts`, c: 'rj-nocount', title: `separate counts at ${times.join(', ')}: see the model table` };
const keys = own.map((x) => x.customer_group + '|' + x.model);
if (new Set(keys).size < keys.length) return { t: 'Counted twice', c: 'rj-nocount', title: 'a model appears twice in this count; the importer refuses this, so the table was not made by it' };
const known = own.filter((x) => x.qty !== '' && x.qty != null), blank = own.length - known.length, sum = d3.sum(known, (x) => +x.qty);
if (!known.length) return { t: own.length > 1 ? 'All models blank' : 'Cell blank', c: 'rj-nocount', title: 'left blank in the plant sheet' };
if (!blank) return { t: RJ.int(sum) };
return { t: `${RJ.int(sum)} counted · ${blank} model${blank > 1 ? 's' : ''} blank`, c: 'rj-partial', title: `the total of the models counted; ${blank} model${blank > 1 ? 's were' : ' was'} left blank` }; };
dash.draw('wipNote', (el) => { const s = dash.data('wip_snapshots'), rows = wipData();
if (!rows) { el.textContent = s.status === 'loading' ? '—' : s.status === 'error' ? 'Stock counts could not be loaded.' : 'No stock counts published.'; return; }
const on = (side) => RJ.range([...new Set(rows.filter((x) => x.side === side).map((x) => x.date))]);
el.textContent = `Plant estimates: before machining ${on('Before machining')}, after machining ${on('After machining, before paint')}. Not used in any rate. R/W, R/O and R/CUT: meanings asked of the plant.`; });
dash.draw('wipFlag', (el) => { el.textContent = wipData() ? 'Separate stock counts at the times shown, not a balance: a wheel can be in more than one count.' : ''; });
dash.draw('wipSummary', (host) => { const rows = wipData(); if (!rows) { host.replaceChildren(); return; } const dates = [...new Set(rows.map((r) => r.date))].sort();
const label = (sd) => (sd === 'Before machining' ? 'HT ' : 'M/C '), head = ['Stage', ...dates.map((d) => ({ t: RJ.day(d), s: ['Before machining', 'After machining, before paint'].map((sd) => wipTime(rows, sd, d).map((t) => label(sd) + t).join(' / ')).filter(Boolean).join(' · ') }))];
wipTable(host, head, WIP_STAGES.filter(([sd, st]) => rows.some((x) => x.side === sd && x.stage === st)).map(([sd, st]) => [{ t: `${sd === 'Before machining' ? 'Before machining' : 'After machining'} · ${st}`, c: 'l' },
...dates.map((d) => wipCell(rows.filter((x) => x.date === d && x.side === sd && x.stage === st)))])); });
const wipMin = (t) => { const m = /(\d{1,2})[:.](\d{2})/.exec(t || ''); return m ? +m[1] * 60 + +m[2] : -1; };
dash.draw('wipPick', (sel) => { const rows = wipData(); sel.disabled = !rows; const box = sel.closest('.rj-controls'); if (box) box.style.display = rows ? '' : 'none'; if (!rows) { sel.replaceChildren(new Option('—', '')); return; }
const opts = WIP_STAGES.filter(([sd, st]) => rows.some((x) => x.side === sd && x.stage === st)); if (!opts.some(([, st]) => st === RJ.state.wipStage)) RJ.state.wipStage = 'Shot blasting OK';
sel.replaceChildren(...opts.map(([sd, st]) => new Option(`${sd === 'Before machining' ? 'Before machining' : 'After machining'} · ${st}`, st))); sel.value = RJ.state.wipStage;
sel.onchange = () => { RJ.state.wipStage = sel.value; dash.draw('wipModels'); }; });
dash.draw('wipModels', (host) => { const rows = wipData(); if (!rows) { host.replaceChildren(); return; } const st = RJ.state.wipStage || 'Shot blasting OK', sd = (WIP_STAGES.find((x) => x[1] === st) || WIP_STAGES[1])[0];
const mine = rows.filter((x) => x.side === sd && x.stage === st);
const cols = [...new Map(mine.map((x) => [x.date + '|' + x.count_time, { d: x.date, t: x.count_time }])).values()].sort((a, b) => (a.d !== b.d ? (a.d < b.d ? -1 : 1) : wipMin(a.t) - wipMin(b.t)));
const models = [...new Map(mine.map((x) => [x.customer_group + '|' + x.model, x])).values()];
if (!models.length) { host.replaceChildren(Object.assign(document.createElement('p'), { className: 'rj-foot', textContent: 'Nothing counted at this stage.' })); return; }
wipTable(host, ['Model', ...cols.map((c) => ({ t: RJ.day(c.d), s: c.t }))],
models.map((m) => [{ t: (m.customer_group ? m.customer_group + ' · ' : '') + m.model, c: 'l' }, ...cols.map((c) => wipCell(mine.filter((x) => x.date === c.d && x.count_time === c.t && x.model === m.model && x.customer_group === m.customer_group), WIP_NOMODEL))])); });

RJ.sha256 = (str) => {
const K = [], H = [], prime = (n) => { for (let d = 2; d * d <= n; d++) if (n % d === 0) return false; return true; };
for (let n = 2, i = 0; i < 64; n++) if (prime(n)) { if (i < 8) H[i] = (Math.sqrt(n) % 1) * 2 ** 32 >>> 0; K[i++] = (Math.cbrt(n) % 1) * 2 ** 32 >>> 0; }
const b = typeof str === 'string' ? new TextEncoder().encode(str) : str, len = ((b.length + 9 + 63) >> 6) << 6, m = new Uint8Array(len); m.set(b); m[b.length] = 0x80;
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
const DIE_REJ_COLS = ['month', 'import_id', 'customer', 'model', 'die', 'production', 'warm_up', 'casting_defects', 'cram', 'casting_reported', 'cram_reported', 'plant_casting_total', 'plant_overall', 'defect_rows', 'table_rows', 'table_production', 'table_rejects', 'defect_qty'];
const DIE_DEF_COLS = ['month', 'import_id', 'model', 'die', 'stage', 'defect', 'qty'], dieDigests = new WeakMap(), dieEnc = new TextEncoder();
const dieLp = (b) => { const h = dieEnc.encode(b.length + ':'), o = new Uint8Array(h.length + b.length); o.set(h); o.set(b, h.length); return o; };
const dieCat = (parts) => { const o = new Uint8Array(parts.reduce((s, q) => s + q.length, 0)); let i = 0; for (const q of parts) { o.set(q, i); i += q.length; } return o; };
const dieCmp = (a, b) => { const n = Math.min(a.length, b.length); for (let i = 0; i < n; i++) if (a[i] !== b[i]) return a[i] - b[i]; return a.length - b.length; };
RJ.tableBytes = (rows, cols) => dieCat(rows.map((r) => dieCat(cols.map((k) => dieLp(dieEnc.encode(r[k] == null ? '' : String(r[k])))))).sort(dieCmp).map(dieLp));
RJ.tableDigest = (rows, cols) => { const bytes = RJ.tableBytes(rows, cols), c = dieDigests.get(rows);
if (c && c.bytes.length === bytes.length && dieCmp(c.bytes, bytes) === 0) return c.digest;
const digest = RJ.sha256(bytes); dieDigests.set(rows, { bytes, digest }); return digest; };
const dieSets = () => { const s = dash.data('die_rejects'); if (s.status !== 'ok' || !s.data.length) return null;
const ids = new Set(s.data.map((r) => r.import_id || '')), months = new Set(s.data.map((r) => r.month));
const mixed = ids.size !== 1 || months.size !== 1 || !s.data[0].import_id;
const n0 = (v) => +v || 0, K = ['table_rows', 'table_production', 'table_rejects', 'defect_qty', 'table_digest', 'defect_digest'];
let broken = null;
if (!mixed) {
const ctl = Object.fromEntries(K.map((k) => [k, new Set(s.data.map((r) => r[k]))]));
const keys = d3.rollup(s.data, (v) => v.length, (r) => `${r.model}|${r.die}`), dup = [...keys].find(([, n]) => n > 1);
if (K.some((k) => ctl[k].size !== 1 || [...ctl[k]][0] === undefined || [...ctl[k]][0] === '')) broken = 'The die-wise table does not carry the import\'s controls (its row count, wheels cast, rejects and content digests), so it is not shown.';
else if (dup) broken = `The die-wise table lists ${dup[0].replace('|', ' ')} ${dup[1]} times, so it is not shown.`;
else if (+s.data[0].table_rows !== s.data.length) broken = `The die-wise table has ${s.data.length} row${s.data.length === 1 ? '' : 's'} but the import wrote ${s.data[0].table_rows}, so it is not shown.`;
else if (d3.sum(s.data, (r) => n0(r.production)) !== +s.data[0].table_production || d3.sum(s.data, (r) => n0(r.warm_up) + n0(r.casting_defects) + n0(r.cram)) !== +s.data[0].table_rejects)
broken = 'The die-wise table\'s wheels cast or rejects do not add up to the import\'s controls, so it is not shown.';
else if (RJ.tableDigest(s.data, DIE_REJ_COLS) !== s.data[0].table_digest)
broken = 'The die-wise table does not match what the import wrote (a die, model or figure was changed after the import, even where the totals still add up), so it is not shown.';
}
return { rows: s.data, id: [...ids][0], month: [...months][0], mixed, broken }; };
const dieData = () => { const d = dieSets(); return d && !d.mixed && !d.broken ? d.rows : null; };
const dieDefs = () => { const d = dieSets(), s = dash.data('die_defects'); if (!d) return { ok: false, why: '' };
if (s.status === 'loading') return { ok: false, why: '—' };
if (s.status === 'error') return { ok: false, why: 'Not loaded', msg: 'The defect list did not load, so "Top defects" is not shown.' };
if (s.status !== 'ok') return { ok: false, why: 'Withheld', msg: 'The defect list is missing from this publication, so "Top defects" is withheld.' };
const ids = new Set(d.rows.map((r) => r.defect_rows)); if (ids.size !== 1) return { ok: false, why: 'Withheld', msg: 'The totals disagree on how many defect rows the import wrote, so "Top defects" is withheld.' };
if (s.data.some((x) => !/^\d+$/.test(String(x.qty)))) return { ok: false, why: 'Withheld', msg: 'The defect list holds a quantity that is not a whole number of wheels, so "Top defects" is withheld.' };
const bad = s.data.find((x) => x.import_id !== d.id || x.month !== d.month);
if (bad) return { ok: false, why: 'Withheld', other: bad.import_id || 'none', otherMonth: bad.import_id === d.id ? bad.month : null };
const want = d.rows[0].defect_rows;
if (want === undefined || want === '') return { ok: false, why: 'Withheld', msg: 'These totals do not say how many defect rows the import wrote, so "Top defects" is withheld.' };
if (+want !== s.data.length) return { ok: false, why: 'Withheld', count: s.data.length, want };
const dk = d3.rollup(s.data, (v) => v.length, (x) => `${x.model}|${x.die}|${x.stage}|${x.defect}`), dd = [...dk].find(([, n]) => n > 1);
if (dd) return { ok: false, why: 'Withheld', msg: `The defect list holds ${dd[0].split('|').join(' ')} ${dd[1]} times, so "Top defects" is withheld.` };
const dies = new Set(d.rows.map((r) => `${r.model}|${r.die}`)), orphan = s.data.find((x) => !dies.has(`${x.model}|${x.die}`));
if (orphan) return { ok: false, why: 'Withheld', msg: `The defect list holds rows for ${orphan.model} ${orphan.die}, which is not in these totals, so "Top defects" is withheld.` };
if (d3.sum(s.data, (x) => +x.qty) !== +d.rows[0].defect_qty) return { ok: false, why: 'Withheld', msg: 'The defect quantities do not add up to the import\'s total, so "Top defects" is withheld.' };
if (RJ.tableDigest(s.data, DIE_DEF_COLS) !== d.rows[0].defect_digest) return { ok: false, why: 'Withheld', msg: 'The defect list does not match what the import wrote (a defect name, die or quantity was changed after the import), so "Top defects" is withheld.' };
const sums = d3.rollup(s.data, (v) => d3.sum(v, (x) => +x.qty), (x) => `${x.model}|${x.die}|${x.stage}`), q = (r, st) => sums.get(`${r.model}|${r.die}|${st}`) || 0;
const off = new Set(d.rows.filter((r) => (r.casting_reported === '1' ? q(r, 'Casting') !== (+r.casting_defects || 0) : q(r, 'Casting') > 0) || (r.cram_reported === '1' ? q(r, 'CRAM') !== (+r.cram || 0) : q(r, 'CRAM') > 0)).map((r) => `${r.model}|${r.die}`));
return { ok: true, rows: s.data, off }; };
const dieNum = (d) => { const m = /(\d+)/.exec(d); return m ? +m[1] : 0; };
const dieCR = (r) => (+r.warm_up || 0) + (+r.casting_defects || 0);
const dieN = { cr: dieCR, cram: (r) => +r.cram || 0, total: (r) => dieCR(r) + (+r.cram || 0) };
const dieRep = { cr: (r) => r.casting_reported === '1', cram: (r) => r.cram_reported === '1', total: (r) => r.casting_reported === '1' && r.cram_reported === '1' };
const dieElig = (r, k) => +r.production > 0 && dieRep[k](r);
const dieDiff = (r) => r.casting_reported === '1' && r.plant_casting_total !== '' && +r.plant_casting_total !== dieCR(r);
const dieModels = (rows) => [...d3.rollup(rows, (v) => ({ model: v[0].model, customer: v[0].customer, prod: d3.sum(v, (r) => +r.production || 0) }), (r) => r.model).values()].sort((a, b) => b.prod - a.prod || a.model.localeCompare(b.model));
const dieRate = (rows, k) => { const e = rows.filter((r) => dieElig(r, k)), n = d3.sum(e, dieN[k]), P = d3.sum(e, (r) => +r.production); return e.length ? { v: n / P, n, P, dies: e.length } : null; };
dash.draw('dieMonth', (el) => { const rows = dieData(); el.textContent = rows ? `${RJ.monthName(rows[0].month)} ${rows[0].month.slice(0, 4)}` : '—'; });
dash.draw('dieNote', (el) => { const s = dash.data('die_rejects'), d = dieSets(), rows = dieData();
if (d && d.mixed) { el.textContent = 'The die-wise table holds more than one import or month, so it is not shown.'; return; }
if (d && d.broken) { el.textContent = d.broken; return; }
if (!rows) { el.textContent = s.status === 'loading' ? '—' : s.status === 'error' ? 'The die-wise summary could not be loaded.' : 'No die-wise summary published.'; return; }
const ms = dieModels(rows), hero = ms.filter((m) => m.customer === 'Hero').length, bajaj = ms.filter((m) => m.customer === 'Bajaj').length, other = ms.length - hero - bajaj;
el.textContent = `Plant summary: ${rows.length} dies with entries, ${ms.length} models (${hero} Hero, ${bajaj} Bajaj${other ? `, ${other} other` : ''}). Every % is per wheel cast on that die: CR includes warm-up; CRAM here is per wheel cast, not the register's CRAM per machined wheel; Total % has no MR part and is not comparable with the plant's overall target. For investigation, not a ranking: each % shows its rejects and wheels cast. Air leakage by casting date. Not reconciled to the daily register.`; });
dash.draw('dieReview', (el) => { const rows = dieData(); el.textContent = rows && rows.some(dieDiff) ? 'Casting total under review' : ''; });
dash.draw('dieFlag', (el) => { const rows = dieData(), df = dieDefs(); if (!rows) { el.textContent = ''; return; } const n = rows.filter(dieDiff).length, parts = [];
if (n) parts.push(`The sheet's casting Total differs from warm-up + defect columns on ${n} of ${rows.filter((r) => r.casting_reported === '1').length} dies (◆, "Sheet casting Total" column). The rates use warm-up + defect columns; the plant is rechecking the Total.`);
if (df.why === 'Withheld' && df.otherMonth) parts.push(`The defect list holds rows for ${RJ.monthName(df.otherMonth)} ${String(df.otherMonth).slice(0, 4)}, but these totals are for ${RJ.monthName(rows[0].month)} ${rows[0].month.slice(0, 4)}, so "Top defects" is withheld.`);
else if (df.why === 'Withheld' && df.other) parts.push(`The defect list is from a different import (${df.other}) than these totals (${rows[0].import_id}), so "Top defects" is withheld.`);
if (df.msg) parts.push(df.msg);
if (df.why === 'Withheld' && df.want !== undefined) parts.push(`The defect list has ${df.count} row${df.count === 1 ? '' : 's'} but the import wrote ${df.want}, so "Top defects" is withheld.`);
if (df.ok && df.off.size) parts.push(`On ${df.off.size} die${df.off.size > 1 ? 's' : ''} the defect detail does not add up to the casting defects or CRAM, so those dies' top defects are withheld.`);
el.textContent = parts.join(' '); });
dash.draw('diePick', (sel) => { const rows = dieData(); sel.disabled = !rows; const box = sel.closest('.rj-controls'); if (box) box.style.display = rows ? '' : 'none';
if (!rows) { sel.replaceChildren(new Option('—', '')); return; } const ms = dieModels(rows);
if (!ms.some((m) => m.model === RJ.state.dieModel)) RJ.state.dieModel = ms[0].model;
sel.replaceChildren(...ms.map((m) => new Option(`${m.model} · ${m.customer}`, m.model))); sel.value = RJ.state.dieModel;
sel.onchange = () => { RJ.state.dieModel = sel.value; ['dieRate', 'dieChartNote', 'dieRows', 'dieFoot', 'dieDefPick', 'dieParetoHead', 'diePareto', 'dieMixHead', 'dieMix'].forEach((n) => dash.draw(n)); }; });
const dieMine = () => { const rows = dieData(); return rows ? rows.filter((r) => r.model === RJ.state.dieModel).sort((a, b) => dieNum(a.die) - dieNum(b.die) || a.die.localeCompare(b.die)) : null; };
const dieTxt = (x) => `${RJ.pct(x.v, 2)} · ${RJ.int(x.n)}/${RJ.int(x.P)}`;
const DIE_LOWVOL = 2000;
const dieLow = (r) => !(+r.production >= DIE_LOWVOL);
const dieRec = (r) => (dieRep.cr(r) ? dieCR(r) : 0) + (dieRep.cram(r) ? +r.cram || 0 : 0);
RJ.state.dieMode = RJ.state.dieMode === 'rate' ? 'rate' : 'count';
for (const b of document.querySelectorAll('#dieMode button')) { b.setAttribute('aria-pressed', String(b.dataset.mode === RJ.state.dieMode));
b.addEventListener('click', () => { RJ.state.dieMode = b.dataset.mode; for (const o of document.querySelectorAll('#dieMode button')) o.setAttribute('aria-pressed', String(o === b)); dash.draw('dieRate'); dash.draw('dieChartNote'); }); }
dash.draw('dieChartNote', (el) => { if (!dieData()) { el.textContent = '—'; return; }
el.textContent = (RJ.state.dieMode === 'rate'
? 'Total rejection rate per die: rejects ÷ wheels cast, highest first, for the dies with production and both stages reported. The dashed line is the model\'s average, a reference rather than a target; ▲ marks a die above it.'
: 'Rejected wheels per die, largest first, split into casting (warm-up included) and CRAM where the die reported that stage; in brackets, the share of the wheels it cast.')
+ ` "Low volume": under ${RJ.int(DIE_LOWVOL)} wheels cast, a proposed threshold not yet approved by RJWL. Not a ranking.`; });
dash.draw('dieRate', (el) => { const base = el.dataset.base || el.getAttribute('aria-label') || ''; el.dataset.base = base; const mine = dieMine();
const empty = (msg) => { el.replaceChildren(Object.assign(document.createElement('p'), { className: 'rj-foot', textContent: msg })); el.setAttribute('aria-label', `${base}: ${msg}`); };
if (!mine) { el.replaceChildren(); el.setAttribute('aria-label', base); return; }
const lowTxt = (r) => (dieLow(r) ? ' · Low volume' : '');
if (RJ.state.dieMode !== 'rate') {
const rows = mine.filter((r) => dieRep.cr(r) || dieRep.cram(r)); if (!rows.length) return empty('No die of this model has a stage reported.');
const cast = (r) => (+r.production > 0 ? `${RJ.int(+r.production)} cast` : r.production === '' ? 'no production recorded' : '0 cast');
const rt = (r) => (+r.production > 0 ? ` (${RJ.pct(dieRec(r) / +r.production, 1)})` : '');
RJ.hbar(el, rows.map((r) => { const c = dieRep.cr(r) ? dieCR(r) : 0, k = dieRep.cram(r) ? +r.cram || 0 : 0;
return { label: r.die, value: dieRec(r), text: `${RJ.int(dieRec(r))}${rt(r)} · ${cast(r)}${lowTxt(r)}`, color: 'var(--rj-dept-cr)', parts: [{ value: c, color: 'var(--rj-dept-cr)' }, { value: k, color: 'var(--rj-dept-cram)' }],
title: `${r.die}: ${RJ.int(dieRec(r))} rejected wheels recorded (casting ${dieRep.cr(r) ? RJ.int(c) : 'not reported'} · CRAM ${dieRep.cram(r) ? RJ.int(k) : 'not reported'}) · ${cast(r)}` }; })
.sort((a, b) => b.value - a.value || dieNum(a.label) - dieNum(b.label)), { bh: 22, maxW: 860 });
const key = document.createElement('div'); key.className = 'rj-legend rj-diekey'; for (const [n, c] of [['Casting (warm-up included)', 'var(--rj-dept-cr)'], ['CRAM', 'var(--rj-dept-cram)']]) { const sp = document.createElement('span'), i = document.createElement('i'); i.style.background = c; sp.append(i, n); key.append(sp); }
el.append(key);
return; }
const ok = mine.filter((r) => dieElig(r, 'total')); if (!ok.length) return empty('No die of this model has production and both stages reported.');
const avg = dieRate(ok, 'total').v;
RJ.hbar(el, ok.map((r) => { const x = { v: dieN.total(r) / +r.production, n: dieN.total(r), P: +r.production };
return { label: r.die, value: x.v, text: `${RJ.pct(x.v, 1)} · ${RJ.int(x.n)}/${RJ.int(x.P)}${x.v > avg ? ' ▲' : ''}${lowTxt(r)}`, color: RJ.P.neutral, title: `${r.die}: ${RJ.int(x.n)} rejected of ${RJ.int(x.P)} cast` }; })
.sort((a, b) => b.value - a.value), { ref: avg, refLabel: `Model average ${RJ.pct(avg, 1)}`, bh: 22, maxW: 860 }); });
const dieDefDies = () => { const mine = dieMine(); return mine ? mine.filter((r) => dieRep.cr(r) || dieRep.cram(r)).sort((a, b) => dieRec(b) - dieRec(a) || dieNum(a.die) - dieNum(b.die)) : null; };
const dieDefSel = () => { const ds = dieDefDies(); if (!ds || !ds.length) return null; const k = RJ.state.dieModel + '|' + ((RJ.state.dieDefBy || {})[RJ.state.dieModel] || ''); return ds.find((r) => `${r.model}|${r.die}` === k) || ds[0]; };
const defRows = (rows) => [...d3.rollup(rows, (v) => d3.sum(v, (x) => +x.qty), (x) => `${x.defect}|${x.stage}`)].map(([k, q]) => { const [defect, stage] = k.split('|'); return { defect, stage, q }; }).sort((a, b) => b.q - a.q || a.defect.localeCompare(b.defect));
dash.draw('dieDefPick', (sel) => { const ds = dieDefDies(), cur = dieDefSel(); const box = sel.closest('.rj-dieparts'); if (box) box.style.display = ds && ds.length ? '' : 'none';
if (!ds || !ds.length) { sel.replaceChildren(new Option('—', '')); return; }
sel.replaceChildren(...ds.map((r) => new Option(`${r.die} · ${RJ.int(dieRec(r))} rejected`, r.die))); sel.value = cur.die;
sel.onchange = () => { (RJ.state.dieDefBy = RJ.state.dieDefBy || {})[RJ.state.dieModel] = sel.value; ['dieParetoHead', 'diePareto', 'dieMixHead', 'dieMix'].forEach((n) => dash.draw(n)); }; });
dash.draw('dieParetoHead', (el) => { const r = dieDefSel(); el.textContent = r ? `${r.die} · its defects (wheels · share of the die's defect rejects` + (dieRep.cr(r) && +r.warm_up ? `; its ${RJ.int(+r.warm_up)} warm-up rejects are not a defect and not shown)` : ')') : '—'; });
const dieMixCover = () => { const ds = dieDefDies() || [], df = dieDefs(); const ok = df.ok ? ds.filter((r) => !df.off.has(`${r.model}|${r.die}`)) : []; return { n: ds.length, ok: ok.length }; };
dash.draw('dieMixHead', (el) => { const r = dieDefSel(), c = dieMixCover(); el.textContent = r ? `${r.model} · the model's defect mix (share of its defects` + (c.ok < c.n ? `; ${c.ok} of ${c.n} dies reconciled` : '') + ')' : '—'; });
const defMsg = (el, msg) => el.replaceChildren(Object.assign(document.createElement('p'), { className: 'rj-foot', textContent: msg }));
dash.draw('diePareto', (el) => { const r = dieDefSel(), df = dieDefs(); if (!r) { el.replaceChildren(); return; }
if (!df.ok) return defMsg(el, df.why === '—' ? '—' : df.why === 'Not loaded' ? 'The defect list did not load.' : 'The defect list is withheld; the note above says why.');
if (df.off.has(`${r.model}|${r.die}`)) return defMsg(el, `Withheld: ${r.die}'s defect detail does not add up to its totals.`);
const rows = defRows(df.rows.filter((x) => x.model === r.model && x.die === r.die)), tot = d3.sum(rows, (x) => x.q); if (!rows.length) return defMsg(el, `No defects recorded for ${r.die}.`);
RJ.hbar(el, rows.slice(0, 10).map((x) => ({ label: `${x.defect}${x.stage === 'CRAM' ? ' (CRAM)' : ''}`, value: x.q, text: `${RJ.int(x.q)} · ${RJ.pct(x.q / tot, 0)}`, color: RJ.P.neutral, title: `${x.defect}, ${x.stage}: ${RJ.int(x.q)} of the die's ${RJ.int(tot)} defect rejects` })), { bh: 20 }); });
dash.draw('dieMix', (el) => { const r = dieDefSel(), df = dieDefs(); if (!r) { el.replaceChildren(); return; }
if (!df.ok) return defMsg(el, df.why === '—' ? '—' : 'Not shown while the defect list is withheld.');
const c = dieMixCover(); if (c.n && !c.ok) return defMsg(el, `Model mix withheld · 0 of ${c.n} dies reconciled.`);
const rows = defRows(df.rows.filter((x) => x.model === r.model && !df.off.has(`${x.model}|${x.die}`))), tot = d3.sum(rows, (x) => x.q);
if (!rows.length) return defMsg(el, c.ok < c.n ? `No defects recorded on the ${c.ok} of ${c.n} dies reconciled.` : 'No defects recorded for this model.');
const who = c.ok < c.n ? `the ${c.ok} reconciled dies'` : "the model's";
RJ.hbar(el, rows.slice(0, 10).map((x) => ({ label: `${x.defect}${x.stage === 'CRAM' ? ' (CRAM)' : ''}`, value: x.q / tot, text: RJ.pct(x.q / tot, 0), color: RJ.P.neutral, title: `${x.defect}, ${x.stage}: ${RJ.int(x.q)} of ${who} ${RJ.int(tot)} defect rejects` })), { bh: 20 }); });
dash.draw('dieRows', (tb) => { tb.replaceChildren(); const mine = dieMine(); const wrap = tb.closest('.rj-tablewrap'); if (wrap) wrap.style.display = mine ? '' : 'none'; if (!mine) return;
const df = dieDefs();
const top = (die) => (!df.ok ? df.why : df.off.has(`${RJ.state.dieModel}|${die}`) ? 'Withheld' : df.rows.filter((x) => x.model === RJ.state.dieModel && x.die === die).sort((a, b) => b.qty - a.qty).slice(0, 3).map((x) => `${x.defect} ${RJ.int(+x.qty)}`).join(' · ') || '—');
const no = (r, k) => (!dieRep[k](r) ? { t: 'Not reported', c: 'rj-nocount' } : r.production === '' ? { t: 'No production', c: 'rj-nocount' } : { t: 'Production 0', c: 'rj-nocount' });
const rate = (r, k) => (dieElig(r, k) ? { t: dieTxt({ v: dieN[k](r) / +r.production, n: dieN[k](r), P: +r.production }) } : no(r, k));
const cnt = (r, k, v) => (dieRep[k](r) ? RJ.int(v) : { t: 'Not reported', c: 'rj-nocount' });
for (const r of mine) RJ.row(tb, [{ t: r.die, c: 'l' }, r.production === '' ? { t: 'Not recorded', c: 'rj-nocount' } : RJ.int(+r.production), cnt(r, 'cr', +r.warm_up), cnt(r, 'cr', +r.casting_defects),
r.plant_casting_total === '' ? '—' : { t: RJ.int(+r.plant_casting_total) + (dieDiff(r) ? ' ◆' : ''), title: dieDiff(r) ? `sheet Total ${RJ.int(+r.plant_casting_total)}; warm-up + defect columns ${RJ.int(dieCR(r))}` : '' },
cnt(r, 'cram', +r.cram), rate(r, 'cr'), rate(r, 'cram'), rate(r, 'total'), { t: top(r.die), c: 'l wrap' }]);
if (mine.length > 1) { const rr = (k) => { const x = dieRate(mine, k); return x ? dieTxt(x) : { t: '—', c: 'rj-nocount' }; };
const agg = (k, has) => { const rs = mine.filter(has), blank = mine.length - rs.length; if (!rs.length) return { t: 'Not reported', c: 'rj-nocount' };
const v = RJ.int(d3.sum(rs, (r) => +r[k] || 0)); if (!blank) return v;
return { t: `${v} counted`, node: Object.assign(document.createElement('small'), { className: 'rj-cellnote', textContent: `${blank} die${blank > 1 ? 's' : ''} blank` }) }; };
const pt = agg('plant_casting_total', (r) => r.plant_casting_total !== '');
RJ.row(tb, [{ t: 'All dies', c: 'l' }, agg('production', (r) => r.production !== ''), agg('warm_up', dieRep.cr), agg('casting_defects', dieRep.cr), pt.t === 'Not reported' ? '—' : pt,
agg('cram', dieRep.cram), rr('cr'), rr('cram'), rr('total'), ''], 'rj-total'); } });
dash.draw('dieFoot', (el) => { const mine = dieMine(); if (!mine || mine.length < 2) { el.textContent = ''; return; }
const s = (n, d) => `${RJ.int(n)} on ${d} die${d > 1 ? 's' : ''}`, out = [];
for (const [k, name] of [['cr', 'CR'], ['cram', 'CRAM'], ['total', 'Total']]) {
const known = (r) => (dieRep.cr(r) ? dieCR(r) : 0) + (dieRep.cram(r) ? +r.cram || 0 : 0);
const noP = mine.filter((r) => (k === 'total' ? dieRep.cr(r) || dieRep.cram(r) : dieRep[k](r)) && !(+r.production > 0)), part = k === 'total' ? mine.filter((r) => +r.production > 0 && !dieRep.total(r) && (dieRep.cr(r) || dieRep.cram(r))) : [];
const bits = []; if (noP.length) bits.push(`${s(d3.sum(noP, k === 'total' ? known : dieN[k]), noP.length)} without production`); if (part.length) bits.push(`${s(d3.sum(part, (r) => (dieRep.cr(r) ? dieCR(r) : 0) + (dieRep.cram(r) ? +r.cram || 0 : 0)), part.length)} with a stage not reported`);
if (bits.length) out.push(`${name} leaves out ${bits.join(' and ')}`); }
el.textContent = `"All dies" counts every recorded value ("counted · dies blank" where some dies have none). Its rates are rejects ÷ wheels cast over the dies with production and the stage reported` + (out.length ? `. Rejects left out of the rates: ${out.join('; ')}.` : '.'); });

dash.draw('pubVerify', (el) => { const rev = RJ.revOf('daily'); el.textContent = rev ? `Publication ${rev}: checking…` : 'These tables carry no publication id.';
const tok = (RJ.verTok = (RJ.verTok || 0) + 1);
(async () => { let rec; try { rec = await RJ.pubRecord(); } catch { rec = undefined; } if (tok !== RJ.verTok) return;
if (rec === undefined) { el.textContent = 'The publication record cannot be read here.'; return; }
if (!rec || !rev || rec.pub !== rev) { el.textContent = (rev ? `Publication ${rev}: ` : '') + 'no read-back on record (published before this check existed, or outside Upload sheets). Publish the workbook with Upload sheets → Replace to record one.'; return; }
const when = new Date(rec.at).toLocaleString('en-GB', { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
const now = RJ.declaredNow(rec), n = rec.tables_count;
el.textContent = `Publication ${rec.pub} · ${rec.period} · ${when}. When published: ` + (RJ.recOk(rec) ? `all ${n} files, their records and the title read back and matched.`
: 'not fully verified (' + RJ.recProblems(rec).join('; ') + ').')
+ ' Now: ' + (now.otherRev.length ? `${now.otherRev.join(', ')} come${now.otherRev.length === 1 ? 's' : ''} from another publication.` : now.unavailable.length ? `${now.unavailable.join(', ')} not available.` : `all ${now.tables.length} tables available.`)
+ (rec.differing && rec.differing.length ? ` Published with ${rec.differing.length} differing check${rec.differing.length > 1 ? 's' : ''}.` : ''); })(); });
dash.draw('reconRows', (tb) => { const s = dash.data('recon'); tb.replaceChildren(); if (s.status !== 'ok') return RJ.failRow(tb, s, 5);
for (const r of s.data) { const none = !r.register && !r.rebuilt && !r.unconfirmed, ok = r.difference === 0, unc = ok && r.unconfirmed > 0;
const pill = Object.assign(document.createElement('span'), { className: 'rj-pill ' + (none ? '' : ok && !unc ? 'rj-ok' : 'rj-warn'), textContent: none ? 'No data' : unc ? 'Unconfirmed' : ok ? 'Matches' : 'Differs' });
const cell = document.createElement('span'); cell.append(pill); if ((!ok || unc) && r.note) { const n = document.createElement('span'); n.className = 'rj-recon-note'; n.textContent = ' ' + r.note; cell.append(n); }
const tr = RJ.row(tb, [{ t: r.check, c: 'l wrap' }, RJ.int(r.register), RJ.int(r.rebuilt), RJ.int(r.difference), { c: 'l wrap', node: cell }]); tr.dataset.key = r.check; } });
dash.draw('kpiRows', (tb) => { const s = dash.data('kpi_register'); tb.replaceChildren(); if (s.status !== 'ok') return RJ.failRow(tb, s, 7);
for (const r of s.data) { const tone = /^agreed/i.test(r.status) ? 'rj-ok' : 'rj-warn';
RJ.row(tb, [{ t: r.kpi, c: 'l' }, { t: r.numerator, c: 'l wrap' }, { t: r.denominator, c: 'l wrap' }, { t: r.source, c: 'l' }, { t: r.exclusions, c: 'l wrap' }, { t: r.owner, c: 'l' },
{ c: 'l', node: Object.assign(document.createElement('span'), { className: 'rj-pill ' + tone, textContent: r.status }) }]); } });
dash.draw('issueRows', (tb) => { const s = dash.data('workbook_issues'); tb.replaceChildren(); if (s.status !== 'ok') return RJ.failRow(tb, s, 4);
for (const r of s.data) RJ.row(tb, [{ t: r.issue, c: 'l wrap' }, { t: r.where, c: 'l' }, { t: r.effect, c: 'l wrap' }, { t: r.ask, c: 'l wrap' }]); });


RJ.range = (dates) => {
const ds = [...new Set(dates)].sort(); if (!ds.length) return '';
const add1 = (d) => { const x = new Date(d + 'T00:00:00Z'); x.setUTCDate(x.getUTCDate() + 1); return x.toISOString().slice(0, 10); };
const runs = []; for (const d of ds) { const r = runs[runs.length - 1]; if (r && add1(r[1]) === d) r[1] = d; else runs.push([d, d]); }
const byMonth = []; for (const [a, b] of runs) { const k = b.slice(0, 7), txt = a === b ? String(+a.slice(8)) : (a.slice(0, 7) === b.slice(0, 7) ? `${+a.slice(8)}–${+b.slice(8)}` : `${RJ.day(a)}–${+b.slice(8)}`);
const g = byMonth[byMonth.length - 1]; if (g && g.k === k) g.t.push(txt); else byMonth.push({ k, t: [txt] }); }
return byMonth.map((g) => g.t.join(', ') + ' ' + d3.utcFormat('%b')(new Date(g.k + '-01T00:00:00Z'))).join('; '); };
RJ.addDays = (d, n) => { const x = new Date(d + 'T00:00:00Z'); x.setUTCDate(x.getUTCDate() + n); return x.toISOString().slice(0, 10); };
RJ.monthName = (k) => new Date(k.slice(0, 7) + '-01T00:00:00Z').toLocaleString('en-GB', { month: 'long', timeZone: 'UTC' });
RJ.goto = (tab, id) => { const t = document.querySelector(`.rj-tab[data-tab="${tab}"]`); if (t) t.click();
requestAnimationFrame(() => { const c = document.getElementById(id); if (c && c.scrollIntoView) c.scrollIntoView({ block: 'start' }); if (c) { c.tabIndex = -1; c.focus({ preventScroll: true }); } }); };
RJ.on(document, 'click', 'goto', (e) => { const a = e.target.closest && e.target.closest('a[data-goto]'); if (!a) return; e.preventDefault(); RJ.goto(a.getAttribute('href').slice(1), a.dataset.goto); });

const CAL = ['Overall', 'CR', 'MR', 'CRAM'];
RJ.calDays = () => { const s = dash.data('calendar'); if (s.status !== 'ok' || !s.data.length) return null; const by = Object.fromEntries(s.data.map((r) => [r.date, r]));
const first = s.data[0].date.slice(0, 8) + '01', last = s.data[s.data.length - 1].date, out = []; for (let d = first; d <= last; d = RJ.addDays(d, 1)) out.push({ date: d, r: by[d] || null }); return out; };
RJ.calCell = (r, dept) => { if (!r) return { state: 'missing', why: 'not in the register' };
if ([r.gdc_production, r.mshop_production, r.cr, r.mr, r.cram].every((x) => x == null)) return { state: 'missing', why: 'register row blank' };
const g = r.gdc_production, m = r.mshop_production, cast = dept === 'Overall' || dept === 'CR';
const parts = dept === 'Overall' ? [['CR', r.cr], ['MR', r.mr], ['CRAM', r.cram]] : [[dept, { CR: r.cr, MR: r.mr, CRAM: r.cram }[dept]]];
const den = cast ? g : m, denName = cast ? 'GDC production' : 'machining production', blankNum = parts.filter(([, v]) => v == null).map(([k]) => k);
const rej = blankNum.length ? null : d3.sum(parts, ([, v]) => v), anyRej = parts.some(([, v]) => (v || 0) > 0);
if (den == null) return { state: 'missing', rej, den, why: `${denName} blank` };
if (den > 0) { if (blankNum.length) return { state: 'missing', rej, den, why: `${blankNum.join(', ')} rejects blank` };
const v = rej / den; return { state: v > RJ.TARGETS[dept] ? 'above' : 'within', v, rej, den }; }
if (cast && (m || 0) > 0) return blankNum.length ? { state: 'missing', rej, den, why: `${blankNum.join(', ')} rejects blank` } : { state: 'nocast', v: 0, rej, den };
if (anyRej) return { state: 'missing', rej, den, why: 'rejects booked without production' };
if (blankNum.length) return { state: 'missing', rej, den, why: `no ${cast ? 'casting' : 'machining'}; ${blankNum.join(', ')} rejects blank` };
return { state: 'rest', rej, den }; };
RJ.calChecks = (r) => !r ? [] : [{ name: 'GDC production', reg: r.gdc_reg, reb: r.gdc_rebuilt, depts: ['Overall', 'CR'] },
{ name: 'CR, setting included', reg: r.cr_reg, reb: r.cr_rebuilt, depts: ['Overall', 'CR'], exact: r.setting_added > 0 && !r.setting_unresolved },
{ name: 'MR rejects', reg: r.mr_reg, reb: r.mr_rebuilt, depts: ['Overall', 'MR'] }, { name: 'CRAM', reg: r.cram_reg, reb: r.cram_rebuilt, depts: ['Overall', 'CRAM'] }].map((c) => ({ ...c, unconfirmed: c.reg == null && c.reb === 0, ok: c.reg != null && c.reg === c.reb }));
RJ.calFlag = (r, dept) => { const cs = RJ.calChecks(r).filter((c) => c.depts.includes(dept) && !c.ok && !c.unconfirmed); return cs.some((c) => !c.exact) ? 'diff' : cs.length ? 'adj' : ''; };
const calSel = () => { const days = RJ.calDays(); if (!days) return null; if (!days.some((d) => d.date === RJ.state.calDay)) {
const prod = days.filter((d) => d.r && (d.r.gdc_production > 0 || d.r.mshop_production > 0)); RJ.state.calDay = (prod[prod.length - 1] || days[days.length - 1]).date; } return days; };
const calWeekMode = (el) => (el ? el.clientWidth : (document.querySelector('[data-draw="calendar"]') || {}).clientWidth || 999) < 600;
const calWindow = (days, week) => { if (!week) return days; const sel = RJ.state.calDay, dow = (new Date(sel + 'T00:00:00Z').getUTCDay() + 6) % 7, mon = RJ.addDays(sel, -dow);
return Array.from({ length: 7 }, (_, i) => { const d = RJ.addDays(mon, i); return days.find((x) => x.date === d) || { date: d, out: true }; }); };
const calPick = (date, focus) => { RJ.state.calDay = date; ['calendar', 'calNav', 'calDetail'].forEach((n) => dash.draw(n));
if (focus) { const b = document.querySelector(`#calendar button[data-date="${date}"]`); if (b) b.focus(); } };
dash.draw('calBars', (el) => { const s = dash.data('mtd'); el.replaceChildren(); if (s.status !== 'ok') return;
for (const dept of CAL) { const r = s.data.find((x) => x.dept === dept); if (!r) continue; const t = RJ.TARGETS[dept], max = Math.max(r.pct || r.partial_pct || 0, t) * 1.25 || 1, over = r.pct > t;
if (r.pct == null) { const box = document.createElement('div'); box.className = 'rj-calbar'; const inc = (r.incomplete_days || '').split(' ').filter(Boolean);
box.textContent = inc.length ? `${dept} — incomplete month (blank input on ${RJ.range(inc)}; ${RJ.matched(r)})` : `${dept} — ${RJ.rateText(r).toLowerCase()}`; el.append(box); continue; }
const box = document.createElement('div'); box.className = 'rj-calbar';
const lab = document.createElement('span'); lab.className = 'rj-calbar-l'; lab.innerHTML = ''; const b = document.createElement('b'); b.textContent = RJ.pct(r.pct); lab.append(dept + ' ', b);
const track = document.createElement('span'); track.className = 'rj-calbar-t'; track.setAttribute('aria-hidden', 'true');
const fill = document.createElement('i'); fill.className = over ? 'above' : 'within'; if (over) fill.dataset.miss = `${r.pct}|${t}`; fill.style.width = (100 * (r.pct || 0) / max).toFixed(1) + '%';
const tick = document.createElement('i'); tick.className = 'tick'; tick.style.left = (100 * t / max).toFixed(1) + '%'; track.append(fill, tick);
const tt = document.createElement('span'); tt.className = 'rj-calbar-x'; tt.textContent = `target ${RJ.pct(t, 1)}`;
box.setAttribute('aria-label', `${dept} ${RJ.pct(r.pct)} month to date, target ${RJ.pct(t, 1)}, ${over ? 'above' : 'within'} target`); box.setAttribute('role', 'img');
box.append(lab, track, tt); el.append(box); } });
dash.draw('calNav', (el) => { const days = calSel(); el.replaceChildren(); if (!days || !calWeekMode()) return;
const win = calWindow(days, true).filter((d) => !d.out), i0 = days.indexOf(win[0]), i1 = days.indexOf(win[win.length - 1]);
const mk = (txt, label, to) => { const b = document.createElement('button'); b.type = 'button'; b.className = 'rj-btn-ghost rj-sm'; b.textContent = txt; b.setAttribute('aria-label', label);
b.disabled = to < 0 || to >= days.length; b.onclick = () => calPick(days[Math.min(days.length - 1, Math.max(0, to))].date); return b; };
const t = document.createElement('span'); t.textContent = `${RJ.day(win[0].date)}–${RJ.day(win[win.length - 1].date)}`;
el.append(mk('‹', 'Previous week', i0 - 1), t, mk('›', 'Next week', i1 + 1)); });
dash.draw('calendar', (el) => { const days = calSel(); if (!days) return RJ.empty(el, dash.data('calendar'));
const week = calWeekMode(el), win = calWindow(days, week), colW = (el.clientWidth - 96) / win.length, showVal = colW >= 34;
const tbl = document.createElement('table'); tbl.className = 'rj-cal' + (week ? ' rj-cal-week' : ''); const cap = tbl.createCaption(); cap.className = 'rj-vh';
cap.textContent = 'Daily rejection rate by department; choose a day for its figures and checks';
const hr = tbl.createTHead().insertRow(); hr.append(Object.assign(document.createElement('th'), { scope: 'col', className: 'rj-cal-corner' }));
for (const d of win) { const th = document.createElement('th'); th.scope = 'col'; if (d.out) { th.className = 'rj-cs out'; hr.append(th); continue; } const b = document.createElement('button'); b.type = 'button'; b.dataset.date = d.date;
const dt = new Date(d.date + 'T00:00:00Z'); b.innerHTML = ''; const wd = document.createElement('small'); wd.textContent = dt.toLocaleString('en-GB', { weekday: week ? 'short' : 'narrow', timeZone: 'UTC' });
const num = Object.assign(document.createElement('span'), { textContent: String(dt.getUTCDate()) }); wd.setAttribute('aria-hidden', 'true'); num.setAttribute('aria-hidden', 'true');
b.title = dt.toLocaleString('en-GB', { weekday: 'long', day: 'numeric', month: 'long', timeZone: 'UTC' }); b.append(wd, num, Object.assign(document.createElement('span'), { className: 'rj-vh', textContent: b.title }));
const on = d.date === RJ.state.calDay; b.setAttribute('aria-pressed', String(on)); b.tabIndex = on ? 0 : -1; if (on) th.className = 'sel'; th.append(b); hr.append(th); }
const tb = tbl.createTBody();
for (const dept of CAL) { const tr = tb.insertRow(); const th = document.createElement('th'); th.scope = 'row'; th.textContent = dept; tr.append(th);
for (const d of win) { if (d.out) { tr.insertCell().className = 'rj-cs out'; continue; } const c = RJ.calCell(d.r, dept), f = d.r ? RJ.calFlag(d.r, dept) : '', td = tr.insertCell(); td.dataset.date = d.date;
td.className = `rj-cs ${c.state}${f ? ' ' + f : ''}${d.date === RJ.state.calDay ? ' sel' : ''}`; if (c.state === 'above') td.dataset.miss = `${c.v}|${RJ.TARGETS[dept]}`;
const words = { above: `${RJ.pct(c.v)}, above target`, within: `${RJ.pct(c.v)}, within target`, nocast: 'no casting, shown as 0', missing: `unknown: ${c.why}`, rest: dept === 'MR' || dept === 'CRAM' ? 'no machining' : 'no production' }[c.state];
const v = document.createElement('span'); v.setAttribute('aria-hidden', 'true'); v.textContent = showVal ? (c.state === 'above' || c.state === 'within' ? (c.v * 100).toFixed(c.v < 0.1 ? 1 : 0) : c.state === 'nocast' ? '0' : c.state === 'missing' ? '?' : '') : (c.state === 'missing' ? '?' : '');
const sr = document.createElement('span'); sr.className = 'rj-vh'; sr.textContent = words + (f === 'diff' ? '; a check differs' : f === 'adj' ? '; setting added by the plant rule' : ''); td.append(v, sr);
td.title = `${RJ.day(d.date)} · ${dept}: ${words}${f === 'diff' ? ' · a check differs' : f === 'adj' ? ' · setting added (exact)' : ''}`; } }
tbl.onclick = (e) => { const t = e.target.closest('[data-date]'); if (t) calPick(t.dataset.date, true); };
tbl.onkeydown = (e) => { const t = e.target.closest('button[data-date]'); if (!t) return; const i = days.findIndex((d) => d.date === t.dataset.date);
const to = { ArrowRight: i + 1, ArrowLeft: i - 1, Home: 0, End: days.length - 1 }[e.key]; if (to == null) return; e.preventDefault(); if (to >= 0 && to < days.length) calPick(days[to].date, true); };
el.replaceChildren(tbl); el.dataset.mode = week ? 'week' : 'month'; });
dash.draw('calDetail', (el) => { const days = calSel(); el.replaceChildren(); if (!days) return; const d = days.find((x) => x.date === RJ.state.calDay); if (!d) return;
const h = document.createElement('h4'); h.className = 'rj-sub rj-ptitle'; const b = document.createElement('b'); b.textContent = new Date(d.date + 'T00:00:00Z').toLocaleString('en-GB', { weekday: 'long', day: 'numeric', month: 'long', timeZone: 'UTC' }); h.append(b); el.append(h);
if (!d.r) { el.append(Object.assign(document.createElement('p'), { className: 'rj-foot', textContent: 'This day is not in the register.' })); return; }
const r = d.r, checks = RJ.calChecks(r);
const wrap = document.createElement('div'); wrap.className = 'rj-tablewrap'; const t = document.createElement('table'); t.className = 'rj-table rj-caltable';
t.createTHead().insertRow().append(...['Measure', 'Rejects', 'Of', 'Rate', 'Target', 'Check'].map((x, i) => Object.assign(document.createElement('th'), { className: i === 0 || i === 5 ? 'l' : '', textContent: x })));
const tb = t.createTBody(), den = { Overall: 'GDC production', CR: 'GDC production', MR: 'net machining', CRAM: 'net machining' };
for (const dept of CAL) { const c = RJ.calCell(r, dept), mine = checks.filter((k) => k.depts.includes(dept)), bad = mine.filter((k) => !k.ok && !k.unconfirmed);
const res = bad.length ? (bad.every((k) => k.exact) ? 'Setting added (exact)' : 'Differs') : mine.some((k) => k.unconfirmed) ? 'Unconfirmed (register blank)' : 'Agrees';
RJ.row(tb, [{ t: dept === 'CR' ? 'CR (plant rule)' : dept, c: 'l' }, c.rej == null ? 'blank' : RJ.int(c.rej), c.den > 0 ? `${RJ.int(c.den)} ${den[dept]}` : c.state === 'nocast' ? 'no casting' : c.den == null && c.state === 'missing' ? 'blank' : '—',
{ t: c.state === 'above' || c.state === 'within' ? RJ.pct(c.v) : c.state === 'nocast' ? '0% (no casting)' : c.state === 'missing' ? `unknown (${c.why})` : '—', c: c.state === 'above' ? 'rj-bad' : '', miss: c.state === 'above' ? `${c.v}|${RJ.TARGETS[dept]}` : null },
RJ.pct(RJ.TARGETS[dept], 1), { t: res, c: 'l ' + (res === 'Agrees' ? '' : 'rj-warn') }]); }
wrap.append(t); el.append(wrap);
const p = document.createElement('p'); p.className = 'rj-foot rj-calnote';
p.textContent = (r.cr_register == null ? 'CR: register cell blank. ' : '') + (r.cr_register != null && r.setting > 0 ? `CR: register ${RJ.int(r.cr_register)} · plant rule ${RJ.int(r.cr)} (${r.setting_added ? `${RJ.int(r.setting_added)} setting added: exact` : r.setting_unresolved ? 'unresolved: register kept' : 'setting already in CR'}). ` : r.cr_register != null ? `CR: register ${RJ.int(r.cr_register)}. ` : '')
+ 'Checks: ' + checks.map((k) => `${k.name} ${k.ok ? '✓' : k.unconfirmed ? 'unconfirmed (register blank, nothing in the stage sheets)' : `${k.reg == null ? 'blank' : RJ.int(k.reg)} vs ${RJ.int(k.reb)} in the stage sheets`}`).join(' · ') + '.';
el.append(p); });
let calMode = null; RJ.on(window, 'resize', 'calMode', () => { const m = calWeekMode(); if (m !== calMode) { calMode = m; ['calNav', 'calendar'].forEach((n) => dash.draw(n)); } });

dash.draw('crDayRows', (tb) => { const s = dash.data('crdays'); tb.replaceChildren(); if (s.status !== 'ok') return RJ.failRow(tb, s, 5);
if (!s.data.length) { const tr = tb.insertRow(), td = tr.insertCell(); td.colSpan = 5; td.className = 'l rj-foot'; td.textContent = 'None: the register\'s CR includes every day\'s setting.'; return; }
for (const r of s.data) { const pill = Object.assign(document.createElement('span'), { className: 'rj-pill rj-warn', textContent: r.status === 'exact' ? `${RJ.int(r.added)} added (exact)` : 'Unresolved: register kept' });
RJ.row(tb, [{ t: RJ.day(r.date), c: 'l' }, RJ.int(r.cr_register), RJ.int(r.setting), RJ.int(r.cr_plant_rule), { c: 'l', node: pill }]); } });

const DD = [['GDC (CR)', 'GDC', 'var(--rj-dept-cr)'], ['Machining (MR)', 'Machining (MR)', 'var(--rj-dept-mr)'], ['CRAM found at machining', 'CRAM at machining', 'var(--rj-st-mc)'], ['CRAM found at PT', 'CRAM at PT', 'var(--rj-st-pt)'], ['CRAM found at final', 'CRAM at final', 'var(--rj-st-fi)']];
const defData = () => { const s = dash.data('defect_daily'); if (s.status !== 'ok' || !s.data.length) return null; const tot = {}; for (const r of s.data) tot[r.defect] = (tot[r.defect] || 0) + +r.qty;
const list = Object.entries(tot).sort((a, b) => b[1] - a[1]); if (!tot[RJ.state.defect]) RJ.state.defect = list[0][0];
return { all: s.data, list, rows: s.data.filter((r) => r.defect === RJ.state.defect) }; };
const defRedraw = () => ['defectPick', 'defectDayNote', 'defectDays', 'defectDayPick', 'defectModelsHead', 'defectModels', 'defectStages'].forEach((n) => dash.draw(n));
const ciBtn = () => { const d = defData(), b = document.getElementById('ci-ring'); if (!b) return; const has = !!(d && d.list.some(([k]) => k === 'C.I. RING UNCLEAN'));
b.disabled = !has; b.setAttribute('aria-pressed', String(has && RJ.state.defect === 'C.I. RING UNCLEAN')); };
document.querySelectorAll('#ci-ring').forEach((b) => b.addEventListener('click', () => { RJ.state.defect = 'C.I. RING UNCLEAN'; RJ.state.defDay = null; defRedraw(); }));
dash.draw('defectPick', (sel) => { const d = defData(); sel.disabled = !d; if (!d) { sel.replaceChildren(new Option('—', '')); ciBtn(); return; }
sel.replaceChildren(...d.list.map(([k, q]) => new Option(`${RJ.defect(k)} · ${RJ.int(q)}`, k))); sel.value = RJ.state.defect;
sel.onchange = () => { RJ.state.defect = sel.value; RJ.state.defDay = null; defRedraw(); }; ciBtn(); });
dash.draw('defectDayNote', (el) => { const s = dash.data('defect_daily'), d = defData(); const card = el.closest('.rj-card'); if (card) card.classList.toggle('rj-nodata', !d);
if (!d) { el.textContent = s.status === 'ok' || s.status === 'loading' ? '—' : 'Appears after the next workbook upload (Upload sheets → Replace adds the defects by day).'; return; }
const md = dash.data('model_defect'), rank = (stages) => { if (md.status !== 'ok') return null; const by = {}; for (const r of md.data) if (stages.includes(r.stage)) by[r.defect] = (by[r.defect] || 0) + +r.qty;
const i = Object.entries(by).sort((a, b) => b[1] - a[1]).findIndex(([k]) => k === RJ.state.defect); return i < 0 ? null : i + 1; };
const ranks = [['CRAM', rank(RJ.CRAM_STAGES)], ['GDC', rank(['GDC (CR)'])], ['MR', rank(['Machining (MR)'])]].filter(([, n]) => n).map(([k, n]) => `#${n} in ${k}`);
const days = new Set(d.rows.filter((r) => +r.qty > 0).map((r) => r.date)).size, models = new Set(d.rows.map((r) => r.model)).size;
el.textContent = `${RJ.defect(RJ.state.defect)}: ${RJ.int(d3.sum(d.rows, (r) => +r.qty))} parts · ${days} days · ${models} model${models === 1 ? '' : 's'}` + (ranks.length ? ' · ' + ranks.join(', ') + ' (month Pareto)' : ''); });
dash.draw('defectKey', (el) => { el.replaceChildren(...DD.map(([, n, c]) => { const s = document.createElement('span'), i = document.createElement('i'); i.style.background = c; s.append(i, n); return s; })); });
dash.draw('defectDays', (el) => { const d = defData(), dy = dash.data('days'); if (!d || dy.status !== 'ok') { el.replaceChildren(); return; }
const by = {}; for (const r of d.rows) { const o = (by[r.date] = by[r.date] || DD.map(() => 0)); const k = DD.findIndex(([s]) => s === r.stage); if (k >= 0) o[k] += +r.qty; }
const days = dy.data.map((r) => ({ date: r.date, parts: by[r.date] || DD.map(() => 0) }));
days.forEach((x) => { x.title = `${RJ.day(x.date)}: ${RJ.int(d3.sum(x.parts))}` + (d3.sum(x.parts) ? ' · ' + DD.map(([, n], i) => x.parts[i] ? `${n} ${RJ.int(x.parts[i])}` : '').filter(Boolean).join(' · ') : ''); });
RJ.vstack(el, days, DD.map((x) => x[1]), DD.map((x) => x[2]), { selected: RJ.state.defDay, onPick: (date) => { RJ.state.defDay = date; ['defectDays', 'defectDayPick'].forEach((n) => dash.draw(n)); } }); });
dash.draw('defectDayPick', (el) => { const d = defData(); if (!d) { el.textContent = ''; return; }
if (!RJ.state.defDay) { el.textContent = 'Choose a day for its models and stages.'; return; }
const rows = d.rows.filter((r) => r.date === RJ.state.defDay), tot = d3.sum(rows, (r) => +r.qty);
if (!tot) { el.textContent = `${RJ.day(RJ.state.defDay)}: none.`; return; }
const sum = (k) => d3.rollups(rows, (v) => d3.sum(v, (r) => +r.qty), (r) => r[k]).sort((a, b) => b[1] - a[1]);
const st = (s) => (DD.find(([x]) => x === s) || [s, s])[1];
el.textContent = `${RJ.day(RJ.state.defDay)}: ${RJ.int(tot)} parts · ` + sum('model').map(([m, q]) => `${m} ${RJ.int(q)}`).join(', ') + ' · found at ' + sum('stage').map(([s, q]) => `${st(s)} ${RJ.int(q)}`).join(', '); });
dash.draw('defectModelsHead', (el) => { const d = defData(); const n = d ? new Set(d.rows.map((r) => r.model)).size : 0; el.textContent = n > 8 ? `Top 8 of ${n} models · parts · share` : 'Models · parts · share'; });
dash.draw('defectModels', (el) => { const d = defData(); if (!d) { el.replaceChildren(); return; } const tot = d3.sum(d.rows, (r) => +r.qty);
RJ.hbar(el, d3.rollups(d.rows, (v) => d3.sum(v, (r) => +r.qty), (r) => r.model).sort((a, b) => b[1] - a[1]).slice(0, 8).map(([m, q]) => ({ label: m, value: q, text: `${RJ.int(q)} · ${RJ.pct(q / tot, 0)}`, color: RJ.P.neutral })), { bh: 22 }); });
dash.draw('defectStages', (el) => { const d = defData(); if (!d) { el.replaceChildren(); return; } const tot = d3.sum(d.rows, (r) => +r.qty);
RJ.hbar(el, DD.map(([s, n, c]) => { const q = d3.sum(d.rows.filter((r) => r.stage === s), (r) => +r.qty); return { label: n, value: q, text: `${RJ.int(q)} · ${RJ.pct(q / tot, 0)}`, color: c }; }).filter((r) => r.value > 0), { bh: 22 }); });

const leakRuns = () => { const d = dash.data('leak_runs'); return d.status === 'ok' ? d.data.filter((r) => r.model === RJ.state.leak) : []; };
const leakCohort = () => { const t = (leakSel('leak_tests') || []).filter((r) => +r.qty > 0), mf = leakSel('leak_mfg') || [];
let pm = null; try { const pd = dash.data('period'); pm = pd.status === 'ok' && pd.data[0] ? pd.data[0].first.slice(0, 7) : null; } catch { pm = null; }
if (pm && (mf.some((r) => r.mfg_date.slice(0, 7) === pm && +r.cast > 0) || t.some((r) => r.mfg_date.slice(0, 7) === pm))) return pm;
return t.length ? d3.greatest(d3.rollups(t, (v) => d3.sum(v, (r) => +r.qty), (r) => r.mfg_date.slice(0, 7)), (x) => x[1])[0] : pm; };
const leakCohortFailures = () => { const m = leakMonth(), t = leakSel('leak_tests') || []; return t.filter((r) => r.mfg_date.slice(0, 7) === m); };
RJ.leakCov = () => { const t = leakSel('leak_tests') || [];
const fail = new Set(t.filter((r) => +r.qty > 0).map((r) => r.test_date)), ran = new Set(), notRun = new Set(), unconf = new Set(), runRows = {};
for (const r of leakRuns()) { const st = String(r.status || '').trim().toLowerCase(); runRows[r.test_date] = r;
if (!st || /not known|unknown|unconfirmed|^\?$/.test(st)) unconf.add(r.test_date); else if (/not run|did not|^no$|^n$/.test(st)) notRun.add(r.test_date);
else if (/^(ran|run|yes|y|tested)$/.test(st) || /^ran\b|^tested\b/.test(st)) ran.add(r.test_date); else unconf.add(r.test_date); }
const conflicts = [...notRun].filter((d) => fail.has(d)).sort(), evid = new Set([...fail, ...ran]), all = [...evid].sort();
if (!all.length) return null; const first = all[0], last = all[all.length - 1], cohort = leakCohort() || last.slice(0, 7), disputedSet = new Set();
const tq = {}; for (const r of t) tq[r.test_date] = (tq[r.test_date] || 0) + +r.qty;
for (const r of leakRuns()) { const st = String(r.status || '').trim().toLowerCase(); if (/^(ran|run|yes|y|tested)$/.test(st) || /^ran\b|^tested\b/.test(st))
if (r.failures !== '' && r.failures != null && +r.failures !== (tq[r.test_date] || 0)) disputedSet.add(r.test_date); }
const p = leakP90(), cover = p == null ? null : RJ.addDays(last, -p);
const unknownDay = (d) => d <= last && ((!evid.has(d) && !notRun.has(d)) || disputedSet.has(d));
const from = [first, cohort + '-01'].sort()[0], unknown = []; for (let d = from; d <= last; d = RJ.addDays(d, 1)) if (unknownDay(d)) unknown.push(d);
const status = (d) => { if (p == null) return 'nolag'; if (d > cover) return 'awaiting'; let any = false;
for (let i = 0; i <= p; i++) { const x = RJ.addDays(d, i); if (x > last) break; if (unknownDay(x)) return 'gap'; if (evid.has(x)) any = true; } return any ? 'covered' : 'gap'; };
const given = (d) => runRows[d] && runRows[d].failures !== '' && runRows[d].failures != null;
const countDiff = [...ran].filter((d) => given(d) && +runRows[d].failures !== (tq[d] || 0)).sort(), disputed = new Set(countDiff);
const clean = [...ran].filter((d) => !fail.has(d) && given(d) && +runRows[d].failures === 0).sort(), noCount = [...ran].filter((d) => !fail.has(d) && !given(d)).sort();
const wheels = d3.sum([...ran], (d) => +(runRows[d] && runRows[d].wheels_tested) || 0);
return { first, last, p, cover, cohort, fail, ran, clean, noCount, wheels, notRun: [...notRun].sort(), unconf: [...unconf].sort(), conflicts, countDiff, unknown, status }; };
const leakMonth = () => { const c = RJ.leakCov(); return c ? c.cohort : leakCohort(); };
dash.draw('leakModelName', (el) => { el.textContent = RJ.state.leak; });
dash.draw('leakDieHead', (el) => { const c = RJ.leakCov(); el.textContent = c ? `Failures by die · wheels cast in ${RJ.monthName(c.cohort)} · tested through ${RJ.day(c.last)}` : 'Failures by die'; });
dash.draw('leakCoverList', (el) => { const c = RJ.leakCov(); el.replaceChildren(); if (!c) { el.append(Object.assign(document.createElement('li'), { textContent: 'No leak tests recorded for this model yet.' })); return; }
const li = (cls, txt) => el.append(Object.assign(document.createElement('li'), { className: cls, textContent: txt }));
if (c.fail.size) li('ok', `Failures recorded: ${RJ.range([...c.fail])}`);
if (c.clean.length) li('ok', `Confirmed runs with no failure: ${RJ.range(c.clean)}` + (c.wheels ? ` · ${RJ.int(c.wheels)} wheels tested on confirmed runs` : ''));
if (c.noCount.length) li('', `Runs confirmed, failure count not given: ${RJ.range(c.noCount)}`);
if (c.countDiff.length) li('gap', `Run confirmed, failures unresolved (plant count differs from the tracker): ${RJ.range(c.countDiff)} · no rate for casting dates these tests serve`);
const noRec = c.unknown.filter((d) => !c.countDiff.includes(d)); if (noRec.length) li('gap', `No test record: ${RJ.range(noRec)} · asked of the plant`);
if (c.notRun.length) li('', `Confirmed not run: ${RJ.range(c.notRun)}`);
if (c.conflicts.length) li('gap', `Failures on a day confirmed not run: ${RJ.range(c.conflicts)} · to resolve`);
li(c.p == null ? 'gap' : '', c.p == null ? 'No failure records in the tracker, so the casting-to-test lag cannot be measured from the tracker: no casting-date rate yet' : `90% of failures found within ${c.p} day${c.p === 1 ? '' : 's'} of casting`);
li('', `Tested through ${RJ.day(c.last)} · cohort: wheels cast in ${RJ.monthName(c.cohort)}`);
const t = leakSel('leak_tests') || [], none = d3.sum(t.filter((r) => !r.die || /^not/i.test(r.die)), (r) => +r.qty); if (none) li('gap', `${RJ.int(none)} failures with no die recorded (shown as their own row)`); });
const leakGrid = () => { const t = leakSel('leak_tests'), c = RJ.leakCov(); if (!t || !t.length || !c) return null;
const mf = leakSel('leak_mfg') || [], lastCast = d3.max(mf.filter((r) => +r.cast > 0 && r.mfg_date.slice(0, 7) === c.cohort), (r) => r.mfg_date);
const dieOf = (r) => (!r.die || /^not/i.test(r.die) ? '' : r.die), dates = []; const lo = d3.min(t, (r) => r.mfg_date), hi = d3.max([d3.max(t, (r) => r.mfg_date), lastCast].filter(Boolean));
for (let d = lo; d <= hi; d = RJ.addDays(d, 1)) dates.push(d);
const dies = [...new Set(t.map(dieOf))].sort((a, b) => (a === '' ? 1 : b === '' ? -1 : (+a.replace(/\D/g, '') || 0) - (+b.replace(/\D/g, '') || 0) || a.localeCompare(b)));
const cell = {}; for (const r of t) { const k = dieOf(r) + '|' + r.mfg_date; (cell[k] = cell[k] || []).push(r); }
const q = (k) => d3.sum(cell[k] || [], (r) => +r.qty); return { t, c, dates, dies, cell, q, month: c.cohort }; };
dash.draw('leakGridNote', (el) => { const g = leakGrid(); if (!g) { el.textContent = '—'; return; }
el.textContent = `${RJ.int(d3.sum(g.t, (r) => +r.qty))} recorded failures · counts, not rates (wheels cast per die and day are not in the tracker) · choose a cell for its tests`; });
dash.draw('leakGridHead', (th) => { const g = leakGrid(); th.replaceChildren(); if (!g) return; const tr = th.insertRow(), tr2 = th.insertRow(); tr2.className = 'rj-coverrow';
tr.append(Object.assign(document.createElement('th'), { className: 'l', textContent: 'Die' })); tr2.append(Object.assign(document.createElement('th'), { className: 'l', textContent: 'Tests' }));
for (const d of g.dates) { const x = document.createElement('th'); x.textContent = String(+d.slice(8)); x.title = RJ.day(d); if (d.slice(0, 7) !== g.month) x.className = 'rj-out'; tr.append(x);
const s = g.c.status(d), y = document.createElement('th'); y.className = 'rj-cov ' + s; y.textContent = { covered: '', gap: '?', awaiting: '…', nolag: '–' }[s];
y.title = `${RJ.day(d)}: ${{ covered: 'tests on record for the follow-up days', gap: 'tests not on record for some follow-up days', awaiting: 'awaiting tests', nolag: 'lag not measured yet' }[s]}`; tr2.append(y); }
tr.append(Object.assign(document.createElement('th'), { textContent: 'Total' })); tr2.append(document.createElement('th')); });
dash.draw('leakGridRows', (tb) => { const g = leakGrid(); tb.replaceChildren(); if (!g) return RJ.failRow(tb, dash.data('leak_tests'), 3);
const max = d3.max(g.dies.flatMap((die) => g.dates.map((d) => g.q(die + '|' + d)))) || 1;
const rowsOf = [...g.dies.map((die) => [die, die === '' ? 'No die recorded' : die]), ['*', 'Total']];
for (const [die, label] of rowsOf) { const tr = tb.insertRow(); if (die === '*') tr.className = 'rj-total'; const h0 = tr.insertCell(); h0.className = 'l'; h0.textContent = label;
for (const d of g.dates) { const v = die === '*' ? d3.sum(g.dies, (x) => g.q(x + '|' + d)) : g.q(die + '|' + d), td = tr.insertCell(), s = g.c.status(d);
td.className = 'rj-cov ' + s + (d.slice(0, 7) !== g.month ? ' rj-out' : ''); td.textContent = v ? String(v) : '';
if (v && die !== '*') { const a = 0.08 + 0.42 * Math.sqrt(v / max); td.style.background = `color-mix(in srgb, var(--rj-blue) ${Math.round(a * 100)}%, transparent)`; td.dataset.k = die + '|' + d; td.tabIndex = -1; }
if (RJ.state.leakCell === die + '|' + d) td.classList.add('sel'); }
const tot = die === '*' ? d3.sum(g.t, (r) => +r.qty) : d3.sum(g.dates, (d) => g.q(die + '|' + d)); const tc = tr.insertCell(); tc.textContent = RJ.int(tot); tc.className = 'rj-tot'; }
const cells = [...tb.querySelectorAll('td[data-k]')]; const cur = cells.find((c) => c.dataset.k === RJ.state.leakCell) || cells[0]; if (cur) cur.tabIndex = 0;
const pick = (td, focus) => { RJ.state.leakCell = td.dataset.k; for (const c of cells) { c.tabIndex = c === td ? 0 : -1; c.classList.toggle('sel', c === td); } dash.draw('leakCell'); if (focus) td.focus(); };
tb.onclick = (e) => { const td = e.target.closest('td[data-k]'); if (td) pick(td); };
tb.onkeydown = (e) => { const td = e.target.closest('td[data-k]'); if (!td) return; const i = cells.indexOf(td);
if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); pick(td); return; }
const to = { ArrowRight: i + 1, ArrowLeft: i - 1, ArrowDown: Math.min(cells.length - 1, i + 1), ArrowUp: Math.max(0, i - 1) }[e.key]; if (to == null || !cells[to]) return; e.preventDefault(); pick(cells[to], true); }; });
dash.draw('leakCell', (el) => { const g = leakGrid(); if (!g || !RJ.state.leakCell) { el.textContent = g ? '' : ''; return; } const [die, d] = RJ.state.leakCell.split('|'), rows = g.cell[RJ.state.leakCell];
if (!rows) { el.textContent = ''; return; } const s = g.c.status(d), by = d3.rollups(rows, (v) => d3.sum(v, (r) => +r.qty), (r) => r.test_date).sort();
el.textContent = `${die ? 'Die ' + die : 'No die recorded'} · cast ${RJ.day(d)}: ${RJ.int(d3.sum(rows, (r) => +r.qty))} failures, tested ${by.map(([t, q]) => `${RJ.day(t)} (${q})`).join(', ')} · `
+ { covered: 'tests on record for its follow-up days', gap: 'some follow-up days have no test record', awaiting: 'more tests may follow', nolag: 'lag not measured yet' }[s] + '.'; });



RJ.on(document, 'click', 'clampTap', (e) => { const n = e.target.closest && e.target.closest('.rj-card .rj-sub, .rj-foot, .rj-section-head p');
if (n && window.matchMedia('(max-width: 520px)').matches) n.classList.toggle('rj-open'); });
};
m.rjFn['rj-5'].call(window);
(m.rjParts = m.rjParts || []).push('rj-5:358602ba');
}
