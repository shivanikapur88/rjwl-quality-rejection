// Dashboard v30 Overview (the owner's morning-meeting redesign), on a page built from SYNTHETIC tables.
// Usage: node v30overview.js <page.html> <tables dir>
// O1 "Where the month's rejected wheels were booked": casting defects = the stage sheets' GDC rejects, warm-up = their warm-up, machine
//    setting = the register's setting, MR and CRAM = the register's (complete days), each computed here from the CSVs; a row for any CR the
//    stage sheets do not split equals the plant-rule CR minus those three; the rows add up to the total; each share = wheels / total.
// O2 the bars: CR's total, then one per non-zero CR part, then MR and CRAM (v32: grouped), "N · x%" ("<1%" under half a percent), all one
//    neutral colour.
// O3 the daily chart against the page's daily values: a red dot exactly on the days above the 5% target, a neutral dot on the others with a
//    rate, a hollow diamond on each no-casting day, a wheels-cast bar on each day with casting; the target line is labelled "Target 5%".
// O4 tooltips: a no-casting day says "No casting · N rejects included in the month"; a day above target says "above the 5% target".
// O5 the hero line gives the month's rejected wheels and wheels cast, equal to the Overall month figures and to the booked total.
// O6 layout: side by side at 1366, stacked at 390 (the breakdown below the daily chart), no sideways scroll at 360.
// v31 (Astra, review of v30): O1 is computed on the dates the month's Overall counts (all four register inputs present), from the CSVs
// (casting defects from model_daily's GDC rows, warm-up and setting from the register; CR per day as the page's calendar applies the plant
// rule), and the total must equal the Overall figure. On variant tables:
// O7 MR blanked on a no-casting day: the breakdown, the hero line and Overall give ONE total; the caption names the rejects left out and
//    the date; that day's tooltip and the note say its rejects are not in the month's total.
// v32 (Astra, review of v31): CR's split is reconciled date by date (O1 and O8 follow that rule).
// O10 warm-up blanked on one date: Overall unchanged, that date's CR whole and named "warm-up blank".
// O11 two opposite daily differences that cancel in the month: both dates whole and named.
// O12 MR blank on every date: "Overall unavailable · no complete register dates", the hero "—", the recorded rejects said apart.
// v34 (owner's design): O16 the header's target bars. v33 (Astra, review of v32): O13 coverage-first headlines; O14 the worst-day and target labels never overlap; O15 rejects booked with no
// production have their own mark, tooltip, summary count and note.
// O8 (v31; per date since v32) the GDC stage sheet's casting raised by 100 on one day (its parts now exceed the register's CR): CR's split is withheld, CR shown
//    whole; the bars still add up to the total and the shares to 100%; the caption gives both figures and the difference.
// O9 a register row removed (rates on both neighbouring days): the line breaks there (no segment spans more than one day), the note
//    names the date, the chart's accessible summary counts it.
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path');
const [,, page, tables] = process.argv;
const csv = (f) => { const [h, ...ls] = fs.readFileSync(path.join(tables, f), 'utf8').trim().split('\n'); const k = h.split(','); return ls.map((l) => { const v = l.split(','); return Object.fromEntries(k.map((x, i) => [x, v[i] ?? ''])); }); };
const daily = csv('daily.csv'), stage = csv('model_stage.csv'), num = (v) => (v === '' || v == null ? null : +v), int = (v) => Math.round(v).toLocaleString('en-US');
(async () => { const b = await chromium.launch(); const out = { errs: [] }; const p = await b.newPage({ viewport: { width: 1366, height: 900 } }); p.on('pageerror', (e) => out.errs.push(e.message));
  await p.goto('file://' + page); await p.waitForTimeout(1500);
  const pg = await p.evaluate(() => ({ booked: dash.data('booked').data, mtd: dash.data('mtd').data, days: dash.data('days').data, cal: dash.data('calendar').data,
    // v34 (design): one row per department, largest first; CR's parts beneath its bar, in order
    bars: [...document.querySelectorAll('[data-draw="ovBooked"] .rj-bk-row')].map((r) => ({ dept: r.dataset.dept, name: r.querySelector('.rj-bk-name').textContent, val: r.querySelector('.rj-bk-head .rj-bk-val').textContent,
      w: parseFloat(r.querySelector('.rj-bk-bar').style.width), segs: [...r.querySelectorAll('.rj-bk-seg')].map((x) => +x.style.flexGrow), parts: [...r.querySelectorAll('.rj-bk-parts li')].map((li) => [li.dataset.label, li.querySelector('.rj-bk-val').textContent]) })),
    deptBars: Object.fromEntries(['cr', 'mr', 'cram'].map((k) => [k, [...document.querySelectorAll(`[data-draw="ovDaily"] svg .rj-rejbar[data-dept="${k}"]`)].map((r) => +r.getAttribute('x'))])),
    hidot: document.querySelectorAll('[data-draw="ovDaily"] svg .rj-hidot').length,
    neutral: (() => { const s = document.createElement('span'); s.style.color = RJ.P.neutral; document.querySelector('.rj').append(s); const c = getComputedStyle(s).color; s.remove(); return c; })(),
    bad: (() => { const s = document.createElement('span'); s.style.color = 'var(--color-bad)'; document.querySelector('.rj').append(s); const c = getComputedStyle(s).color; s.remove(); return c; })(),
    dots: [...document.querySelectorAll('[data-draw="ovDaily"] svg circle')].map((c) => [+c.getAttribute('cx'), getComputedStyle(c).fill]),
    fg: (() => { const s = document.createElement('span'); s.style.color = 'var(--color-fg)'; document.querySelector('.rj').append(s); const c = getComputedStyle(s).color; s.remove(); return c; })(),
    monthKey: (document.querySelector('[data-draw="ovDaily"] .rj-monthkey') || {}).textContent || '',
    heroPct: (document.querySelector('.rj-bignum [data-draw="kpi"]') || {}).textContent || '',
    diamonds: document.querySelectorAll('[data-draw="ovDaily"] svg .rj-nocastmark').length,
    prodBars: [...document.querySelectorAll('[data-draw="ovDaily"] svg rect')].filter((r) => r.style.fill && r.style.fill !== 'transparent' && !r.classList.contains('rj-idlemark')).length,
    target: (document.querySelector('[data-draw="ovDaily"] .rj-ref') || {}).textContent,
    hero: [...document.querySelectorAll('[data-draw="mtdQty"]')].map((e) => e.textContent) }));
  // O1
  // v32 (Astra, review of v31): CR's split reconciled DATE BY DATE: on a complete date whose warm-up and setting are present and whose
  // stage casting defects + warm-up + setting equal the date's CR (the calendar's plant-rule CR), the parts count; any other date's CR
  // stays whole (open), named with the reason
  const want1 = (dly, mdl, cal) => { const E = dly.filter((r) => ['gdc_production', 'cr', 'mr', 'cram'].every((k) => num(r[k]) != null)), crOf = Object.fromEntries(cal.map((r) => [r.date, r.cr])), castBy = {};
    for (const r of mdl) if (r.stage === 'GDC (CR)') castBy[r.date] = (castBy[r.date] || 0) + +r.rejected;
    let casting = 0, warm = 0, setting = 0, open = 0; const openWhy = {};
    for (const r of E) { const c = castBy[r.date] || 0, w = num(r.warm_up), s = num(r.machine_setting), cr = crOf[r.date];
      if (w == null || s == null) { open += cr; openWhy[r.date] = [w == null ? 'warm-up' : null, s == null ? 'machine setting' : null].filter(Boolean).join(' and ') + ' blank'; continue; }
      if (Math.round(c + w + s) !== Math.round(cr)) { open += cr; openWhy[r.date] = `register CR ${Math.round(cr)} vs GDC stage defects ${Math.round(c)} + register warm-up ${Math.round(w)} + register setting ${Math.round(s)} = ${Math.round(c + w + s)}`; continue; }
      casting += c; warm += w; setting += s; }
    const cr = E.reduce((s, r) => s + crOf[r.date], 0), mr = E.reduce((s, r) => s + +r.mr, 0), cram = E.reduce((s, r) => s + +r.cram, 0);
    return { casting, warm, setting, open, openWhy, cr, mr, cram, total: cr + mr + cram, E }; };
  const rowsOf = (w) => [['Casting defects', w.casting], ['Warm-up', w.warm], ['Machine setting', w.setting], ...(Object.keys(w.openWhy).length ? [['CR not reconciled by date', w.open]] : []), ['MR', w.mr], ['CRAM', w.cram]];
  const md = csv('model_daily.csv'), w1 = want1(daily, md, pg.cal);
  const { total } = w1, want = rowsOf(w1);
  out.O1 = { want, got: pg.booked.map((r) => [r.category, r.wheels]) };
  const o1 = JSON.stringify(out.O1.got) === JSON.stringify(want) && pg.booked.every((r) => r.total === total && Math.abs(r.share - r.wheels / total) < 1e-12) && want.reduce((s, x) => s + x[1], 0) === total
    && total === pg.mtd.find((r) => r.dept === 'Overall').rejected;
  // O2
  // v32 (design): grouped by department: CR's total first, its non-zero parts beneath it, then MR and CRAM
  const name = { 'Casting defects': 'casting defects', 'Warm-up': 'warm-up', 'Machine setting': 'machine setting', 'CR not reconciled by date': 'split not reconciled', MR: 'MR · machining', CRAM: 'CRAM · found after casting' };
  const shareTxt = (v) => (v > 0 && v / total < 0.005 ? '<1%' : Math.round(v / total * 100) + '%'), crTotal = want.filter((x) => !['MR', 'CRAM'].includes(x[0])).reduce((s, x) => s + x[1], 0);
  // v34 (design, owner): one bar per department, largest first (the headline's order); CR's bar divided into its non-zero parts, which are
  // named beneath it in order with "N · x%"; the bars' lengths are proportional to the departments' wheels
  const deptV = { CR: crTotal, MR: want.find((x) => x[0] === 'MR')[1], CRAM: want.find((x) => x[0] === 'CRAM')[1] }, NAME = { CR: 'CR · casting rejection', MR: name.MR, CRAM: name.CRAM };
  const order = Object.keys(deptV).filter((d) => deptV[d] > 0).sort((a, b) => deptV[b] - deptV[a]), mx = Math.max(...Object.values(deptV));
  const wantBars = order.map((d) => [NAME[d], `${int(deptV[d])} · ${shareTxt(deptV[d])}`]), crParts = want.filter((x) => !['MR', 'CRAM'].includes(x[0]) && x[1] > 0).map(([c, v]) => [name[c], `${int(v)} · ${shareTxt(v)}`]);
  const crRow = pg.bars.find((b) => b.dept === 'CR') || { parts: [], segs: [] };
  out.O2 = { got: pg.bars.map((x) => [x.name, x.val]), want: wantBars, parts: crRow.parts, wantParts: crParts, segs: crRow.segs, widths: pg.bars.map((x) => x.w) };
  const o2 = JSON.stringify(out.O2.got) === JSON.stringify(wantBars) && JSON.stringify(crRow.parts) === JSON.stringify(crParts) && JSON.stringify(crRow.segs) === JSON.stringify(want.filter((x) => !['MR', 'CRAM'].includes(x[0]) && x[1] > 0).map((x) => x[1]))
    && pg.bars.every((b) => Math.abs(b.w - deptV[b.dept] / mx * 100) < 0.01);
  // O3
  const withRate = pg.days.filter((r) => !r.no_gdc && r.overall_pct != null), above = withRate.filter((r) => r.overall_pct > 0.05), ov0 = pg.mtd.find((r) => r.dept === 'Overall');
  // v34 (design, owner): every rate has a neutral dot and none is red (the band marks the loss above target); the worst day's dot alone is
  // emphasised; the lower panel has one CR, MR and CRAM part for each day with that department's rejects; the month's Overall is in the key
  const redDots = pg.dots.filter((d) => d[1] === pg.bad).length, greyDots = pg.dots.filter((d) => d[1] === pg.neutral).length, fgDots = pg.dots.filter((d) => d[1] === pg.fg).length;
  const deptDays = Object.fromEntries(['cr', 'mr', 'cram'].map((k) => [k, pg.days.filter((r) => (r[k] || 0) > 0).length])), got3 = Object.fromEntries(Object.entries(pg.deptBars).map(([k, v]) => [k, v.length]));
  out.O3 = { redDots, greyDots, fgDots, rates: withRate.length, hidot: pg.hidot, diamonds: pg.diamonds, noCast: pg.days.filter((r) => r.no_gdc).length, deptDays, got3, target: pg.target, monthKey: pg.monthKey, month: ov0.pct };
  const o3 = redDots === 0 && greyDots + fgDots === withRate.length && fgDots === 1 && pg.hidot === 1 && pg.diamonds === out.O3.noCast && out.O3.noCast > 0 && JSON.stringify(got3) === JSON.stringify(deptDays)
    && pg.target === 'Target 5%' && above.length > 0 && pg.monthKey === `Month ${(ov0.pct * 100).toFixed(2)}%` && pg.monthKey.slice(6) === pg.heroPct;
  // O4 tooltips (hover the day's band)
  // the tooltip is read in the same task as the pointer event: the preview re-runs every drawing when a "hidden" attribute changes (as the
  // tooltip's does), so the chart is redrawn right after
  const hover = (date) => p.evaluate((date) => { const el = document.querySelector('[data-draw="ovDaily"]'), rects = [...el.querySelectorAll('svg rect')].filter((r) => r.style.fill === 'transparent');
      const dates = []; const d0 = dash.data('days').data; for (let d = d0[0].date.slice(0, 8) + '01'; d <= d0[d0.length - 1].date; d = RJ.addDays(d, 1)) dates.push(d);
      const r = rects[dates.indexOf(date)], bb = r.getBoundingClientRect();
      r.dispatchEvent(new PointerEvent('pointerenter', { clientX: bb.left + 2, clientY: bb.top + 20, pointerType: 'mouse' })); return (el.querySelector('.rj-tip') || {}).textContent; }, date);
  const nc = pg.days.find((r) => r.no_gdc), hi = above[0];
  const tNc = await hover(nc.date), tHi = await hover(hi.date); out.O4 = { tNc, tHi };
  const o4 = /No casting · [\d,]+ rejects included in the month \(CR [\d,]+ · MR [\d,]+ · CRAM [\d,]+\)$/.test(tNc) && new RegExp(`${int((nc.cr || 0) + (nc.mr || 0) + (nc.cram || 0))} rejects`).test(tNc)
    && tNc.endsWith(`(CR ${int(nc.cr || 0)} · MR ${int(nc.mr || 0)} · CRAM ${int(nc.cram || 0)})`) && /above the 5% target$/.test(tHi);
  // O5
  const ov = pg.mtd.find((r) => r.dept === 'Overall'); out.O5 = { hero: pg.hero, ov: [ov.rejected, ov.produced], total };
  const o5 = pg.hero[0] === int(ov.rejected) && pg.hero[1] === int(ov.produced) && ov.rejected === total;
  // O6 layout
  const lay = async (w) => { const q = await b.newPage({ viewport: { width: w, height: 900 } }); await q.goto('file://' + page); await q.waitForTimeout(1200);
    const r = await q.evaluate(() => { const a = document.getElementById('ov-daily').getBoundingClientRect(), c = document.getElementById('ov-booked').getBoundingClientRect(); return { aTop: a.top, cTop: c.top, aBottom: a.bottom, sw: document.documentElement.scrollWidth }; }); await q.close(); return r; };
  const l1366 = await lay(1366), l390 = await lay(390), l360 = await lay(360); out.O6 = { l1366, l390, l360 };
  const o6 = Math.abs(l1366.aTop - l1366.cTop) < 2 && l390.cTop >= l390.aBottom - 1 && l360.sw <= 360;
  // ---- O7-O9 (v31): variant tables, each built beside the harness (the page loads d3 by a relative path) ----
  const H = path.dirname(__filename), os = require('os'), { execFileSync } = require('child_process');
  const toCsv = (rows) => { const k = Object.keys(rows[0]); return [k.join(','), ...rows.map((r) => k.map((x) => r[x] ?? '').join(','))].join('\n') + '\n'; };
  const variant = (tag, edit, extra) => { const d = fs.mkdtempSync(path.join(os.tmpdir(), 'ov31-')); for (const f of fs.readdirSync(tables)) fs.copyFileSync(path.join(tables, f), path.join(d, f));
    const t = { daily: csv('daily.csv'), model_daily: csv('model_daily.csv') }; edit(t); fs.writeFileSync(path.join(d, 'daily.csv'), toCsv(t.daily)); fs.writeFileSync(path.join(d, 'model_daily.csv'), toCsv(t.model_daily)); if (extra) extra(d);
    const html = path.join(H, `ov31_${tag}.html`); execFileSync('python3', ['-I', path.join(H, process.env.BUILD_PY || 'build.py'), d, html]); return { html, t }; };
  const look = async (html, hoverDate) => { const q = await b.newPage({ viewport: { width: 1366, height: 900 } }); q.on('pageerror', (e) => out.errs.push(e.message)); await q.goto('file://' + html); await q.waitForTimeout(1500);
    const r = await q.evaluate((hd) => { const el = document.querySelector('[data-draw="ovDaily"]'), rects = [...el.querySelectorAll('svg rect')].filter((x) => x.style.fill === 'transparent');
      const d0 = dash.data('days').data, dates = []; for (let d = d0[0].date.slice(0, 8) + '01'; d <= d0[d0.length - 1].date; d = RJ.addDays(d, 1)) dates.push(d);
      let tip = null; if (hd) { const x = rects[dates.indexOf(hd)], bb = x.getBoundingClientRect(); x.dispatchEvent(new PointerEvent('pointerenter', { clientX: bb.left + 2, clientY: bb.top + 20, pointerType: 'mouse' })); tip = (el.querySelector('.rj-tip') || {}).textContent; }
      const line = [...el.querySelectorAll('svg path')].find((x) => x.getAttribute('fill') === 'none' && x.getAttribute('stroke-width') === '2');
      return { tip, step: rects[0] ? rects[0].getBoundingClientRect().width : 0, scale: el.querySelector('svg').getBoundingClientRect().width / +el.querySelector('svg').getAttribute('viewBox').split(' ')[2], d: line ? line.getAttribute('d') : '',
        note: document.querySelector('[data-draw="ovDailyNote"]').textContent, aria: el.getAttribute('aria-label'), booked: dash.data('booked').data, mtd: dash.data('mtd').data, cal: dash.data('calendar').data,
        bookedNote: document.querySelector('[data-draw="ovBookedNote"]').textContent, hero: [...document.querySelectorAll('[data-draw="mtdQty"]')].map((e) => e.textContent),
        bars: [...document.querySelectorAll('[data-draw="ovBooked"] svg g g')].map((g) => g.querySelector('rect') && [g.querySelector('.rj-label').textContent, +g.querySelector('rect').getAttribute('width')]).filter(Boolean) }; }, hoverDate);
    await q.close(); return r; };
  const RJAdd = (d, n) => { const x = new Date(d + 'T00:00:00Z'); x.setUTCDate(x.getUTCDate() + n); return x.toISOString().slice(0, 10); };
  const day = (d) => `${+d.slice(8)} ${['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'][+d.slice(5, 7) - 1]}`;   // the page's own month names (ICU's en-GB gives "Sept")
  // O7
  { const nc = daily.find((r) => num(r.gdc_production) === 0 && num(r.mshop_production) > 0 && num(r.mr) != null && num(r.cram) != null);
    const v = variant('o7', (t) => { t.daily.find((r) => r.date === nc.date).mr = ''; }), g = await look(v.html, nc.date), w = want1(v.t.daily, v.t.model_daily, g.cal);
    const ov = g.mtd.find((r) => r.dept === 'Overall'), left = (+nc.cr || 0) + (+nc.cram || 0), tot = g.booked[0].total;
    out.O7 = { date: nc.date, tot, overall: ov.rejected, want: w.total, hero: g.hero, tip: g.tip, caption: g.bookedNote, note: g.note };
    out.O7.checks = [tot === ov.rejected, tot === w.total, g.hero[0] === int(tot), g.booked.reduce((s, r) => s + r.wheels, 0) === tot, !w.E.some((r) => r.date === nc.date),
      g.bookedNote.includes(`Not in this total: ${int(left)} rejects recorded on ${day(nc.date)}`), /not in the month's total \(a register input is blank\) \(CR [\d,]+ · MR blank · CRAM [\d,]+; partial count\)$/.test(g.tip || ''), g.note.includes(`so its rejects are not in the month's total (${day(nc.date)})`), !/blank register input\.( |$)/.test(g.note)];
    var o7 = !/blank register input\.( |$)/.test(g.note) && tot === ov.rejected && tot === w.total && g.hero[0] === int(tot) && g.booked.reduce((s, r) => s + r.wheels, 0) === tot && !w.E.some((r) => r.date === nc.date)
      && g.bookedNote.includes(`Not in this total: ${int(left)} rejects recorded on ${day(nc.date)}`) && /not in the month's total \(a register input is blank\) \(CR [\d,]+ · MR blank · CRAM [\d,]+; partial count\)$/.test(g.tip || '')
      && g.note.includes(`so its rejects are not in the month's total (${day(nc.date)})`); }
  // O8 (v32: per date) the stage sheet's casting raised by 100 on one complete date: that date's CR stays whole, named with both figures
  { const wE = want1(daily, md, pg.cal), d8 = wE.E.find((r) => num(r.gdc_production) > 0 && !wE.openWhy[r.date]).date;
    const v = variant('o8', (t) => { const r = t.model_daily.find((x) => x.date === d8 && x.stage === 'GDC (CR)'); r.rejected = String(+r.rejected + 100); }), g = await look(v.html), w = want1(v.t.daily, v.t.model_daily, g.cal);
    const tot = g.booked[0].total, sum = g.booked.reduce((s, r) => s + r.wheels, 0), shares = g.booked.reduce((s, r) => s + r.share, 0);
    out.O8 = { date: d8, got: g.booked.map((r) => [r.category, r.wheels]), want: rowsOf(w), why: w.openWhy[d8], caption: g.bookedNote };
    out.O8.clean = !/NaN|undefined/.test(g.bookedNote);
    var o8 = !/NaN|undefined/.test(g.bookedNote) && JSON.stringify(out.O8.got) === JSON.stringify(rowsOf(w)) && /^register CR \d+ vs GDC stage defects \d+ \+ register warm-up \d+ \+ register setting \d+ = \d+$/.test(w.openWhy[d8] || '') && sum === tot && Math.abs(shares - 1) < 1e-12
      && tot === g.mtd.find((r) => r.dept === 'Overall').rejected && g.bookedNote.includes(`${day(d8)} (${w.openWhy[d8]})`); }
  // O10 (v32, Astra) warm-up blanked on one complete casting date: Overall unchanged; that date's CR stays whole, the caption says
  // "warm-up blank" for that date, and the warm-up bar counts only the dates whose split reconciles
  { const wE = want1(daily, md, pg.cal), d10 = wE.E.find((r) => num(r.gdc_production) > 0 && !wE.openWhy[r.date] && +r.warm_up > 0).date;
    const v = variant('o10', (t) => { t.daily.find((x) => x.date === d10).warm_up = ''; }), g = await look(v.html), w = want1(v.t.daily, v.t.model_daily, g.cal);
    out.O10 = { date: d10, got: g.booked.map((r) => [r.category, r.wheels]), want: rowsOf(w), overall: g.mtd.find((r) => r.dept === 'Overall').rejected, caption: g.bookedNote };
    var o10 = out.O10.overall === total && JSON.stringify(out.O10.got) === JSON.stringify(rowsOf(w)) && w.openWhy[d10] === 'warm-up blank' && g.bookedNote.includes(`${day(d10)} (warm-up blank)`)
      && !g.bookedNote.includes('every date'); }
  // O11 (v32, Astra) two opposite daily differences that cancel in the month (stage casting +5 on one date, -5 on another): both dates
  // stay whole and are named; the month never looks reconciled
  { const wE = want1(daily, md, pg.cal), ok = wE.E.filter((r) => !wE.openWhy[r.date]), castOf = (d) => md.filter((x) => x.date === d && x.stage === 'GDC (CR)');
    const dA = ok.find((r) => castOf(r.date).length).date, dB = ok.find((r) => r.date !== dA && castOf(r.date).some((x) => +x.rejected >= 5)).date;
    const v = variant('o11', (t) => { const a = t.model_daily.find((x) => x.date === dA && x.stage === 'GDC (CR)'), b = t.model_daily.find((x) => x.date === dB && x.stage === 'GDC (CR)' && +x.rejected >= 5);
      a.rejected = String(+a.rejected + 5); b.rejected = String(+b.rejected - 5); }), g = await look(v.html), w = want1(v.t.daily, v.t.model_daily, g.cal);
    out.O11 = { dates: [dA, dB], got: g.booked.map((r) => [r.category, r.wheels]), want: rowsOf(w), caption: g.bookedNote };
    var o11 = JSON.stringify(out.O11.got) === JSON.stringify(rowsOf(w)) && !!w.openWhy[dA] && !!w.openWhy[dB] && g.bookedNote.includes(`${day(dA)} (${w.openWhy[dA]})`) && g.bookedNote.includes(`${day(dB)} (${w.openWhy[dB]})`); }
  // O12 (v32, Astra) MR blank on every date: no complete date, so no Overall figure: the hero line reads "—", the breakdown says
  // "Overall unavailable · no complete register dates" and gives the recorded rejects apart, never "0 rejected wheels"
  { const v = variant('o12', (t) => { for (const r of t.daily) r.mr = ''; }), g = await look(v.html), rec = g.cal.reduce((s, r) => s + (r.cr || 0) + (r.cram || 0), 0);   // plant-rule CR (the calendar) + CRAM; MR is blank
    const chart = await (async () => { const q = await b.newPage({ viewport: { width: 1366, height: 900 } }); await q.goto('file://' + v.html); await q.waitForTimeout(1200); const x = await q.evaluate(() => document.querySelector('[data-draw="ovBooked"]').textContent); await q.close(); return x; })();
    out.O12 = { hero: g.hero, chart, caption: g.bookedNote, rec };
    var o12 = g.hero[0] === '—' && g.hero[1] === '—' && chart.trim() === 'Overall unavailable · no complete register dates' && g.bookedNote.startsWith('Overall unavailable · no complete register dates.')
      && g.bookedNote.includes(`Recorded rejects on dates with a blank register input: ${int(rec)}`) && !/\b0 rejected wheels/.test(g.bookedNote); }
  // O9
  { const ds = pg.days, mid = ds.findIndex((r, i) => i > 0 && i < ds.length - 1 && [ds[i - 1], r, ds[i + 1]].every((x) => !x.no_gdc && x.overall_pct != null));
    const gone = ds[mid].date, v = variant('o9', (t) => { t.daily = t.daily.filter((r) => r.date !== gone); t.model_daily = t.model_daily.filter((r) => r.date !== gone); }), g = await look(v.html);
    const xs = g.d.split('M').filter(Boolean).map((seg) => seg.split('L').map((pt) => +pt.split(',')[0])), stepV = g.step / g.scale;
    const span = Math.max(...xs.flatMap((s) => s.slice(1).map((x, i) => x - s[i])));
    out.O9 = { gone, span, step: stepV, note: g.note, aria: g.aria };
    out.O9.checks = [xs.length > 1, span < stepV * 1.5, g.note.includes(`No register row: ${day(gone)}`), /; 1 dates without a register row\. Below: rejected wheels per day by department\.$/.test(g.aria)]; out.O9.xs = xs.map((s) => s.length);
    var o9 = xs.length > 1 && span < stepV * 1.5 && g.note.includes(`No register row: ${day(gone)}`) && /; 1 dates without a register row\. Below: rejected wheels per day by department\.$/.test(g.aria); }
  // ---- v33 (Astra, review of v32) ----
  // O13 one casting day made incomplete (MR blank) whose recorded rejects alone exceed the target: the daily headline gives the coverage
  // ("n of m casting days have a complete rate") and names that day with its lower bound; the breakdown headline says "rejects on complete
  // dates" and the rejects recorded on the incomplete date; neither says "every casting day" or "in the month"
  { const castDays = daily.filter((r) => num(r.gdc_production) > 0 && num(r.mr) != null), dI = castDays[2].date;
    const v = variant('o13', (t) => { const r = t.daily.find((x) => x.date === dI); r.mr = ''; r.cr = String(Math.round(+r.gdc_production * 0.19)); }), q = await b.newPage({ viewport: { width: 1366, height: 900 } });
    await q.goto('file://' + v.html); await q.waitForTimeout(1200);
    const h = await q.evaluate(() => ({ daily: document.querySelector('[data-draw="ovDailyHead"]').textContent, booked: document.querySelector('[data-draw="ovBookedHead"]').textContent, b0: dash.data('booked').data[0] })); await q.close();
    const r = v.t.daily.find((x) => x.date === dI), lbv = ((+r.cr || 0) + (+r.cram || 0)) / +r.gdc_production, nCast = v.t.daily.filter((x) => num(x.gdc_production) > 0).length;
    out.O13 = { date: dI, h: { daily: h.daily, booked: h.booked } };
    var o13 = h.daily.startsWith(`${nCast - 1} of ${nCast} casting days have a complete rate`) && h.daily.includes(`The incomplete day, ${day(dI)}, is already above the 5% target: at least ${int((+r.cr || 0) + (+r.cram || 0))} of ${int(+r.gdc_production)} cast rejected.`) && lbv > 0.05 && !/Every casting day/.test(h.daily)
      && h.booked.startsWith(`${int(h.b0.total)} rejects on complete dates`) && h.booked.endsWith(`${int(h.b0.omitted)} more recorded on an incomplete date.`) && !/in the month/.test(h.booked); }
  // O14 the worst day below the target, on the first date (4.3% there, 4.0% elsewhere): at 360/390/768/1024/1366 px the worst-day label
  // and "Target 5%" never overlap
  { const v = variant('o14', (t) => { t.daily.forEach((r, i) => Object.assign(r, { gdc_production: '1000', mshop_production: '1000', cr: i === 0 ? '43' : '40', mr: '0', cram: '0', warm_up: '0', machine_setting: '0' })); }), res = {};
    for (const w of [360, 390, 768, 1024, 1366]) { const q = await b.newPage({ viewport: { width: w, height: 900 } }); await q.goto('file://' + v.html); await q.waitForTimeout(1000);
      res[w] = await q.evaluate(() => { const a = document.querySelector('[data-draw="ovDaily"] .rj-ref'), c = document.querySelector('[data-draw="ovDaily"] .rj-hilabel'); if (!a || !c) return { missing: true };
        const p = a.getBoundingClientRect(), r = c.getBoundingClientRect(); return { hi: c.textContent, overlap: p.left < r.right && r.left < p.right && p.top < r.bottom && r.top < p.bottom }; }); await q.close(); }
    out.O14 = res; var o14 = Object.values(res).every((x) => !x.missing && !x.overlap && /^4\.3% · /.test(x.hi)); }
  // O15 a day with no casting and no machining but rejects booked (10 CRAM): its own square mark in the wheels-cast strip, a tooltip
  // "10 rejects booked · no production · included in the month", counted in the chart's summary and named in the note; the month includes them
  { const ds = pg.days, k = ds.findIndex((r, i) => i > 0 && !r.no_gdc && r.gdc_production > 0), dS = ds[k].date;
    const v = variant('o15', (t) => { Object.assign(t.daily.find((x) => x.date === dS), { gdc_production: '0', mshop_production: '0', cr: '0', mr: '0', cram: '10', warm_up: '0', machine_setting: '0' }); t.model_daily = t.model_daily.filter((x) => x.date !== dS); });
    const g = await look(v.html, dS), q = await b.newPage({ viewport: { width: 1366, height: 900 } }); await q.goto('file://' + v.html); await q.waitForTimeout(1000);
    const marks = await q.evaluate(() => document.querySelectorAll('[data-draw="ovDaily"] .rj-idlemark').length); await q.close();
    out.O15 = { date: dS, tip: g.tip, marks, aria: g.aria, note: g.note };
    var o15 = g.tip === `${day(dS)}: 10 rejects booked · no production · included in the month (CR 0 · MR 0 · CRAM 10)` && marks >= 1 && /\b[1-9]\d* days with rejects booked and no production/.test(g.aria)
      && ((/□ Rejects booked with no production \(([^)]*)\)/.exec(g.note) || [])[1] || '').split(/[,–\s]+/).includes(String(+dS.slice(8))) && !/NaN|undefined/.test(g.note); }
  // O16 (v34, owner's header design): each header bar shows its department's month-to-date rate against its own target: the fill is the
  // rate and the tick the target, on a scale ending 35% beyond the larger; green within the target, pink above; the large Overall figure
  // equals the month's Overall
  { const T = { Overall: 0.05, CR: 0.02, MR: 0.003, CRAM: 0.027 };
    const hb = await p.evaluate(() => ({ bars: [...document.querySelectorAll('[data-draw="kpiBullet"]')].map((e) => { const i = e.querySelector('i'), k = e.querySelector('s');
      return { d: e.dataset.dept, w: i ? parseFloat(i.style.width) : null, t: k ? parseFloat(k.style.left) : null, ok: i ? i.className : null }; }), big: (document.querySelector('.rj-bignum [data-draw="kpi"]') || {}).textContent,
      warm: (() => { const e = document.querySelector('[data-draw="warmBullet"]'), i = e && e.querySelector('i'), k = e && e.querySelector('s'), r = dash.data('warmup').data[0]; return { w: i ? parseFloat(i.style.width) : null, t: k ? parseFloat(k.style.left) : null, ok: i ? i.className : null, shots: r.warm_up, target: r.target }; })() }));
    const chk = hb.bars.map((x) => { const r = pg.mtd.find((m) => m.dept === x.d), mx = Math.max(r.pct, T[x.d]) * 1.35;
      return { ...x, want: [r.pct / mx * 100, T[x.d] / mx * 100, r.pct <= T[x.d] ? 'ok' : ''], ok2: Math.abs(x.w - r.pct / mx * 100) < 0.01 && Math.abs(x.t - T[x.d] / mx * 100) < 0.01 && x.ok === (r.pct <= T[x.d] ? 'ok' : '') }; });
    const W = hb.warm, wmx = Math.max(W.shots, W.target) * 1.35;   // v36 (Astra): the warm-up tile's bar against the daily 60-shot reference
    out.O16 = { bars: chk, big: hb.big, overall: ov0.pct, warm: W };
    var o16 = chk.length === 4 && chk.every((x) => x.ok2) && JSON.stringify(chk.map((x) => x.d)) === '["Overall","CR","MR","CRAM"]' && hb.big === (ov0.pct * 100).toFixed(2) + '%'
      && W.target === 60 && Math.abs(W.w - W.shots / wmx * 100) < 0.01 && Math.abs(W.t - W.target / wmx * 100) < 0.01 && W.ok === (W.shots <= W.target ? 'ok' : ''); }
  // O17 (v34, found by the dashboard's own check of the live page): every drawn element of the page starts empty, with "—", or with child
  // markup; the dashboard flags a drawing whose element already holds text ("not_empty")
  { const bad = await p.evaluate(() => { const t = document.getElementById('page'); const root = t ? t.content : document; return [...root.querySelectorAll('[data-draw]')]
      .filter((e) => !e.children.length && !['', '—'].includes(e.textContent.trim())).map((e) => `${e.dataset.draw}: ${e.textContent.trim().slice(0, 30)}`); });
    out.O17 = bad; var o17 = Array.isArray(bad) && !bad.length; }
  // ---- v35 (Astra, review of v33) ----
  const heads = async (html, dates) => { const q = await b.newPage({ viewport: { width: 1366, height: 900 } }); q.on('pageerror', (e) => out.errs.push(e.message)); await q.goto('file://' + html); await q.waitForTimeout(1200);
    const r = await q.evaluate((ds) => ({ daily: document.querySelector('[data-draw="ovDailyHead"]').textContent, note: document.querySelector('[data-draw="ovDailyNote"]').textContent,
      rows: Object.fromEntries(dash.data('days').data.filter((x) => ds.includes(x.date)).map((x) => [x.date, x])), marks: [...document.querySelectorAll('[data-draw="ovDaily"] .rj-idlemark')].length }), dates); await q.close(); return r; };
  // O18 a day with rejects recorded and its casting production blank: never an all-clear; the day and its rejects are named; with every
  // casting count blank the headline says production is missing (not "No casting day yet")
  { const cd = daily.filter((r) => num(r.gdc_production) > 0 && num(r.mr) != null && num(r.cram) != null), dU = cd[3].date;
    const v = variant('o18', (t) => { t.daily.find((x) => x.date === dU).gdc_production = ''; }), h = await heads(v.html, [dU]), r = h.rows[dU], rej = (r.cr || 0) + (r.mr || 0) + (r.cram || 0);
    const v2 = variant('o18b', (t) => { t.daily.forEach((x) => { x.gdc_production = ''; }); }), h2 = await heads(v2.html, []);
    out.O18 = { date: dU, daily: h.daily, all: h2.daily };
    var o18 = h.daily.includes(`Casting production is missing for ${day(dU)}; ${int(rej)} rejects were recorded.`) && !/Every casting day|casting days above|casting day above/.test(h.daily)
      && /^\d+ confirmed casting days? \(\d+ above the 5% target, \d+ within\)\. /.test(h.daily) && h2.daily.startsWith('Casting production is missing for ') && !/No casting day yet/.test(h2.daily); }
  // O19 the stopped-day mark needs both production counts explicitly 0; the note follows the monthly-inclusion flag:
  // A: GDC 0, machining blank, 10 CRAM: no mark, not named as a stopped day; B: both 0, MR blank, 10 CRAM: marked, and the tooltip and the
  // note both say it is not in the month's total
  { const k = pg.days.findIndex((x, i) => i > 2 && !x.no_gdc && x.gdc_production > 0), dA = pg.days[k].date, dB = pg.days[k + 2].date;
    const v = variant('o19', (t) => { Object.assign(t.daily.find((x) => x.date === dA), { gdc_production: '0', mshop_production: '', cr: '0', mr: '0', cram: '10', warm_up: '0', machine_setting: '0' });
      Object.assign(t.daily.find((x) => x.date === dB), { gdc_production: '0', mshop_production: '0', cr: '0', mr: '', cram: '10', warm_up: '0', machine_setting: '0' });
      t.model_daily = t.model_daily.filter((x) => x.date !== dA && x.date !== dB); });
    const h = await heads(v.html, [dA, dB]), gB = await look(v.html, dB);
    const sentIn = (/□ Rejects booked with no production \(([^)]*)\); included/.exec(h.note) || [])[1] || '', sentOut = (/so not in the month's total \(([^)]*)\)/.exec(h.note) || [])[1] || '';
    const has = (sent, d) => sent.split(/[,–\s]+/).includes(String(+d.slice(8)));
    out.O19 = { dA, dB, rowA: { idle: h.rows[dA].idle_rejects }, rowB: { idle: h.rows[dB].idle_rejects, in_month: h.rows[dB].in_month }, tipB: gB.tip, note: h.note };
    var o19 = h.rows[dA].idle_rejects === false && !has(sentIn, dA) && !has(sentOut, dA) && h.rows[dB].idle_rejects === true && h.rows[dB].in_month === false
      && /not in the month's total \(a register input is blank\)/.test(gB.tip || '') && has(sentOut, dB) && !has(sentIn, dB); }
  // O20 a lower bound is stated in counts and compared unrounded: 52 of 1,001 (5.19%, once shown as "at least 5.2%") and 501 of 10,000
  // (5.01%, once shown as "at least 5.0%") are both "already above the 5% target"
  { const cd = daily.filter((r) => num(r.gdc_production) > 0 && num(r.mr) != null && num(r.cram) != null), res = [];
    for (const [g, c, k] of [[1001, 30, 22], [10000, 300, 201]]) { const dR = cd[5].date;
      const v = variant('o20_' + g, (t) => { Object.assign(t.daily.find((x) => x.date === dR), { gdc_production: String(g), cr: String(c), cram: String(k), mr: '' }); }), h = await heads(v.html, [dR]), r = h.rows[dR], kn = (r.cr || 0) + (r.cram || 0);
      res.push({ g, kn, daily: h.daily, ok: kn / r.gdc_production > 0.05 && h.daily.includes(`The incomplete day, ${day(dR)}, is already above the 5% target: at least ${int(kn)} of ${int(r.gdc_production)} cast rejected.`) && !/at least [\d.]+%/.test(h.daily) }); }
    out.O20 = res; var o20 = res.every((x) => x.ok); }
  // ---- v36 (Astra, review of v35) ----
  const read = async (html, fn, tab, w, arg) => { const q = await b.newPage({ viewport: { width: w || 1366, height: 900 } }); q.on('pageerror', (e) => out.errs.push(e.message)); await q.goto('file://' + html); await q.waitForTimeout(1200);
    if (tab) { await q.click(`.rj-tab[data-tab="${tab}"]`); await q.waitForTimeout(500); } const r = await q.evaluate(fn, arg); await q.close(); return r; };
  // O21 a period with no production at all (both counts explicitly 0 every day) and 10 CRAM rejects booked: no rate, and no target verdict
  { const v = variant('o21', (t) => { t.daily.forEach((x, i) => Object.assign(x, { gdc_production: '0', mshop_production: '0', cr: '0', mr: '0', cram: i === 3 ? '10' : '0', warm_up: '0', machine_setting: '0' })); });
    const r = await read(v.html, () => ({ pills: [...document.querySelectorAll('[data-draw="pill"]')].map((e) => [e.dataset.dept, e.textContent]), big: document.querySelector('.rj-bignum [data-draw="kpi"]').textContent }));
    out.O21 = r; var o21 = r.pills.length >= 4 && r.pills.every(([, t]) => !/Within|Above/.test(t)) && r.pills.some(([d, t]) => d === 'Overall' && t === 'No production · target not assessed') && r.big === '—'; }
  // O22 a casting count blank on a day with machining and blank reject counts: named, never an all-clear (Astra's two-day case and the one-day case)
  { const mk = (only2) => variant('o22' + (only2 ? 'b' : ''), (t) => { const d1 = t.daily[0], d2 = t.daily[1]; Object.assign(d1, { gdc_production: '100', mshop_production: '100', cr: '2', mr: '0', cram: '0', warm_up: '0', machine_setting: '0' });
      Object.assign(d2, { gdc_production: '', mshop_production: '100', cr: '', mr: '', cram: '', warm_up: '', machine_setting: '' }); t.daily = only2 ? [d2] : [d1, d2]; const keep = new Set(t.daily.map((x) => x.date)); t.model_daily = t.model_daily.filter((x) => keep.has(x.date)); });
    const h1 = await heads(mk(false).html, []), h2 = await heads(mk(true).html, []), d2 = csv('daily.csv')[1].date;
    out.O22 = { two: h1.daily, one: h2.daily };
    var o22 = h1.daily.includes(`Casting production is missing for ${day(d2)}; its reject counts are blank too.`) && /^1 confirmed casting day \(0 above the 5% target, 1 within\)\. /.test(h1.daily) && !/Every casting day/.test(h1.daily)
      && h2.daily === `Casting production is missing for ${day(d2)}; its reject counts are blank too.`; }
  // O23 the model chart's month reference is the model table's own period figure, and CRAM booked on a day without machining is named
  { const md = csv('model_daily.csv'), M = 'SPL RR LW', dZ = [...new Set(md.filter((r) => r.model === M && r.stage === 'Machining (MR)' && +r.processed > 0).map((r) => r.date))].sort()[4];
    const camZ = md.filter((r) => r.model === M && r.date === dZ && r.stage.startsWith('CRAM')).reduce((a, r) => a + +r.rejected, 0);
    const v = variant('o23', (t) => { t.model_daily = t.model_daily.filter((r) => !(r.model === M && r.date === dZ && (r.stage === 'Machining (MR)' || r.stage === 'Machine setting'))); });
    const r = await read(v.html, () => { const m = window.RJ && RJ.state.model; const k = document.querySelector('[data-draw="modelTrend"] .rj-legend'); const row = dash.data('models').data.find((x) => x.model === m);
      return { m, key: k ? k.textContent : '', pct: row ? row.cram_pct : null }; }, 'models');
    const md2 = v.t.model_daily.filter((x) => x.model === M), offD = [...new Set(md2.filter((x) => x.stage.startsWith('CRAM') && +x.rejected > 0).map((x) => x.date))].filter((d) => !md2.some((x) => x.date === d && x.stage === 'Machining (MR)' && +x.processed > 0)).sort();
    const offN = md2.filter((x) => offD.includes(x.date) && x.stage.startsWith('CRAM')).reduce((a, x) => a + +x.rejected, 0);
    out.O23 = { dZ, camZ, offD, offN, ...r };
    var o23 = r.m === M && r.pct != null && r.key.includes(`this model's month ${(r.pct * 100).toFixed(2)}% (as in the table)`) && camZ > 0 && offD.includes(dZ) && r.key.includes(`${int(offN)} CRAM booked on days without machining (`) && offD.every((d) => r.key.includes(String(+d.slice(8)))); }
  // O24 the tooltip says a blank department, never 0, and calls the stack a partial count
  { const cd = daily.filter((r) => num(r.gdc_production) > 0), dT = cd[6].date;
    const v = variant('o24', (t) => { Object.assign(t.daily.find((x) => x.date === dT), { cr: '', mr: '1', cram: '2' }); }), g = await look(v.html, dT);
    out.O24 = g.tip; var o24 = /CR blank · MR 1 · CRAM 2; partial count/.test(g.tip || '') && !/CR 0 ·/.test(g.tip || ''); }
  // O25 the rework lines break at a date without a register row, and their end labels never overlap (at 390 and 1366 px)
  { const rw = csv('rework_daily.csv'), runDates = [...new Set(rw.filter((r) => r.category === 'Runout').map((r) => r.date))].sort();
    const mid = runDates.find((d, i) => i > 0 && i < runDates.length - 1 && runDates.includes(RJAdd(d, -1)) && runDates.includes(RJAdd(d, 1)));
    const segs = async (html, w) => read(html, () => { const p = [...document.querySelectorAll('#rework-trend svg path')].find((x) => x.getAttribute('fill') === 'none' && x.getAttribute('stroke-width') === '2');
      const ls = [...document.querySelectorAll('#rework-trend svg text.rj-endlabel')].map((t) => t.getBoundingClientRect()); let ov = false;
      for (let i = 0; i < ls.length; i++) for (let j = i + 1; j < ls.length; j++) { const a = ls[i], c = ls[j]; if (Math.min(a.right, c.right) - Math.max(a.left, c.left) > 1 && Math.min(a.bottom, c.bottom) - Math.max(a.top, c.top) > 1) ov = true; }
      return { m: p ? (p.getAttribute('d').match(/M/g) || []).length : 0, labels: ls.length, ov }; }, 'rework', w);
    const base = await segs(page), v = variant('o25', (t) => { t.daily = t.daily.filter((x) => x.date !== mid); }), gone = await segs(v.html), narrow = await segs(page, 390);
    out.O25 = { mid, base, gone, narrow }; var o25 = !!mid && gone.m === base.m + 1 && base.labels === 3 && !base.ov && !narrow.ov; }
  // O26 red only for a missed approved target (v37, Astra review of v36: every red paint is checked, text, strokes, pills, borders and mixed
  // backgrounds included, and each must carry its own value and target with the value above the target; a legend swatch says "key";
  // the loss band is the one area allowed)
  { const r = await read(page, async () => {
      const cv = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
      const rgba = (c) => { if (!c || c === 'none' || c === 'transparent') return null; cv.clearRect(0, 0, 1, 1); cv.fillStyle = '#000'; cv.fillStyle = c; cv.fillRect(0, 0, 1, 1); const d = cv.getImageData(0, 0, 1, 1).data; return d[3] < 20 ? null : [d[0], d[1], d[2]]; };
      const isRed = (c) => { const v = rgba(c); if (!v) return false; const [r, g, bb] = v.map((x) => x / 255), mx = Math.max(r, g, bb), mn = Math.min(r, g, bb), l = (mx + mn) / 2, sat = mx === mn ? 0 : (mx - mn) / (1 - Math.abs(2 * l - 1));
        if (sat < 0.35 || mx !== r) return false; let h = 60 * (((g - bb) / (mx - mn)) % 6); if (h < 0) h += 360; return h <= 18 || h >= 340; };
      const bad = [], seen = { allowed: 0 };
      // v38: the approved targets, and the figure a header or calendar mark stands for (recomputed from the page's own month and day rows)
      const APPROVED = [...Object.values(RJ.TARGETS), ...RJ.OVERALL, RJ.WARM_TARGET];
      const near = (a, b) => Math.abs(a - b) < 1e-9, mtd = (d) => (dash.data('mtd').data || []).find((x) => x.dept === d);
      const figure = (m, v, tt) => { const k = m.closest('[data-draw="pill"],[data-draw="kpiBullet"]');
        if (k && k.dataset.dept) { const r = mtd(k.dataset.dept); return r && near(r.pct, v) && near(RJ.TARGETS[k.dataset.dept], tt) ? '' : `header value ${v}|${tt} is not the month figure`; }
        if (m.closest('[data-draw="calendar"]') && m.dataset.date) { const dept = m.parentElement.cells[0].textContent, row = (dash.data('calendar').data || []).find((x) => x.date === m.dataset.date), c = row ? RJ.calCell(row, dept) : null;
          return c && c.state === 'above' && near(c.v, v) && near(RJ.TARGETS[dept], tt) ? '' : `calendar value ${v}|${tt} is not the day's figure`; }
        return ''; };
      for (const t of [...document.querySelectorAll('.rj-tab[data-tab]')]) { t.click(); await new Promise((z) => setTimeout(z, 400));
        for (const el of document.querySelectorAll('.rj *')) { if (!el.getClientRects().length || el.closest('[hidden]')) continue; const cs = getComputedStyle(el), svg = el instanceof SVGElement, tag = el.tagName;
          const own = [...el.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim()); const hits = [];
          if (svg && !['svg', 'g', 'text'].includes(tag) && isRed(cs.fill)) hits.push('fill'); if (svg && !['svg', 'g'].includes(tag) && parseFloat(cs.strokeWidth) > 0 && isRed(cs.stroke)) hits.push('stroke');
          if (tag === 'text' && isRed(cs.fill)) hits.push('text'); if (!svg && own && isRed(cs.color)) hits.push('text'); if (!svg && isRed(cs.backgroundColor)) hits.push('background');
          if (!svg && /gradient/.test(cs.backgroundImage || '') && [...cs.backgroundImage.matchAll(/(rgba?\([^)]*\)|color\([^)]*\))/g)].some((m) => isRed(m[1]))) hits.push('gradient');
          if (!svg && ['Left', 'Top', 'Right', 'Bottom'].some((k) => parseFloat(cs['border' + k + 'Width']) > 0 && isRed(cs['border' + k + 'Color']))) hits.push('border');
          if (!hits.length) continue; if (el.classList.contains('rj-lossband')) { seen.allowed++; continue; }
          // v38 (Astra, review of v37): the mark must carry its OWN value and target. An ancestor's is accepted only for text whose red is inherited
          // from that marked ancestor (same colour); the target must be an approved one, and a header or calendar mark's value must be the figure shown
          let m = el.dataset && el.dataset.miss ? el : null;
          if (!m && hits.every((h) => h === 'text')) { const a = el.parentElement && el.parentElement.closest('[data-miss]'); if (a && getComputedStyle(a).color === cs.color) m = a; }
          const mv = m ? m.dataset.miss : null, [v, tt] = mv && mv !== 'key' ? mv.split('|').map(Number) : [];
          const why = mv === 'key' ? '' : !(isFinite(v) && isFinite(tt)) ? 'no own value and target' : !(v > tt) ? 'not above its target' : !APPROVED.some((x) => Math.abs(x - tt) < 1e-12) ? 'target ' + tt + ' is not an approved target' : figure(m, v, tt);
          if (!why) { seen.allowed++; continue; }
          bad.push(`${t.dataset.tab}:${(el.closest('[data-draw]') || { dataset: {} }).dataset.draw || '?'}:${tag}:${hits.join('+')}:${(el.textContent || '').trim().slice(0, 20)}${mv ? ' miss=' + mv : ''}: ${why}`); } }
      return { bad: [...new Set(bad)], allowed: seen.allowed }; });
    out.O26 = r; var o26 = !!r && Array.isArray(r.bad) && !r.bad.length && r.allowed > 0; }
  // O27 the Model × defect scale comes from the cells shown, is printed, and stays modest for close counts: 8 models × 8 defects at 100/101 and a
  // hidden ninth model with one cell of 700
  { const v = variant('o27', () => {}, (d) => { const rows = ['stage,model,defect,qty']; for (let m = 1; m <= 8; m++) for (let k = 1; k <= 8; k++) rows.push(`CRAM found at PT,MODEL ${m},DEFECT ${k},${(m + k) % 2 ? 101 : 100}`);
      rows.push('CRAM found at PT,MODEL 9,DEFECT 1,700'); fs.writeFileSync(path.join(d, 'model_defect.csv'), rows.join('\n') + '\n'); });
    const r = await read(v.html, () => ({ cap: (document.querySelector('[data-draw="heatScale"]') || {}).textContent, bg: [...document.querySelectorAll('#heatmap table.rj-heat tbody td:not(.l)')].map((td) => td.style.background), models: [...document.querySelectorAll('#heatmap table.rj-heat tbody td.l')].map((td) => td.textContent) }), 'defects');
    const alphas = r.bg.map((x) => +((/(\d+)%/.exec(x) || [])[1] || 0)); out.O27 = { cap: r.cap, models: r.models, alphas: [...new Set(alphas)] };
    var o27 = r.cap === 'Shading from 100 to 101 parts' && !r.models.includes('MODEL 9') && Math.max(...alphas) - Math.min(...alphas) <= 1; }
  // O28 each stacked row gives its parts beside its total, in the legend's order (CRAM defects by stage): "609 = 216 + 201 + 192"
  { const r = await read(page, async () => { await new Promise((z) => setTimeout(z, 400)); const s = dash.data('defectStage');
      const rows = [...document.querySelectorAll('[data-draw="stageDefects"] svg g g')].filter((g) => g.querySelector('.rj-val')).map((g) => [g.querySelector('.rj-label').textContent, g.querySelector('.rj-val').textContent]);
      return { rows, data: s.status === 'ok' ? s.data.slice(0, 10).map((x) => [x.defect, +x.at_machining, +x.at_pt, +x.at_final]) : [] }; }, 'defects');
    const want = r.data.map(([, a, p, f]) => `${int(a + p + f)} = ${int(a)} + ${int(p)} + ${int(f)}`);
    out.O28 = r; var o28 = r.rows.length > 0 && r.rows.length === want.length && r.rows.every(([, v], i) => v === want[i]); }
  // O29 a low-volume worst day: its tooltip gives the median casting day it was compared with
  { const cd = daily.filter((r) => num(r.gdc_production) > 0), dL = cd[cd.length - 2].date;
    const v = variant('o29', (t) => { const x = t.daily.find((y) => y.date === dL); x.gdc_production = String(Math.round(+x.gdc_production * 0.25)); }), g = await look(v.html, dL);
    const gs = v.t.daily.filter((x) => +x.gdc_production > 0 && !(+x.gdc_production === 0)).map((x) => +x.gdc_production).sort((a, b) => a - b), med = gs.length % 2 ? gs[(gs.length - 1) / 2] : (gs[gs.length / 2 - 1] + gs[gs.length / 2]) / 2;
    out.O29 = { tip: g.tip, med }; var o29 = (g.tip || '').includes(`a low-volume day: under half the median casting day of ${int(med)} cast`); }
  // O30 (v36, found by the dashboard's own check of the live page): every drawn element of the page has a registered drawing function
  { const r = await read(page, () => { const t = document.getElementById('page'); const root = t ? t.content : document; const have = new Set(window.__drawNames());
      return [...new Set([...root.querySelectorAll('[data-draw]')].map((e) => e.dataset.draw))].filter((n) => !have.has(n)); });
    out.O30 = r; var o30 = Array.isArray(r) && !r.length; }
  // ---- v37 (Astra, review of v36) ----
  const calState = (html, dates, extra) => read(html, (a) => { const [ds] = a; const rows = [...document.querySelectorAll('[data-draw="calendar"] tbody tr')];
      const st = (td) => ['above', 'within', 'nocast', 'missing', 'rest'].find((c) => td.classList.contains(c)) || '';
      const cells = Object.fromEntries(ds.map((d) => [d, rows.map((tr) => { const td = tr.querySelector(`td[data-date="${d}"]`); return td ? st(td) : null; })]));
      const days = dash.data('days').data, all = Object.fromEntries(days.map((r) => { const td = rows[0] && rows[0].querySelector(`td[data-date="${r.date}"]`); return [r.date, { s: td ? st(td) : null, pct: r.overall_pct }]; }));
      return { cells, all, bars: [...document.querySelectorAll('[data-draw="calBars"] .rj-calbar')].map((e) => e.textContent) }; }, null, null, [dates]);
  // the same agreement everywhere: a calendar Overall cell gives a rate or "no casting" exactly on the days the month's Overall has a rate
  const agree = (all) => Object.values(all).every((x) => x.s == null || (['above', 'within', 'nocast'].includes(x.s) === (x.pct != null)));
  // O31 a blank casting count with explicit zeros elsewhere (Astra: 2 of 100 cast on day 1; day 2 casting and CR blank, machining, MR and CRAM 0):
  // no all-clear; the day is named, with its blank CR; the calendar marks it unknown, never a rest day
  { const d1 = daily[0].date, d2 = daily[1].date;
    const v = variant('o31', (t) => { Object.assign(t.daily[0], { gdc_production: '100', mshop_production: '100', cr: '2', mr: '0', cram: '0', warm_up: '0', machine_setting: '0' });
      Object.assign(t.daily[1], { gdc_production: '', mshop_production: '0', cr: '', mr: '0', cram: '0', warm_up: '', machine_setting: '' }); t.daily = t.daily.slice(0, 2); const keep = new Set([d1, d2]); t.model_daily = t.model_daily.filter((x) => keep.has(x.date)); });
    const h = await heads(v.html, []), c = await calState(v.html, [d2]);
    out.O31 = { daily: h.daily, cal: c.cells[d2] };
    var o31 = h.daily === `1 confirmed casting day (0 above the 5% target, 1 within). Casting production is missing for ${day(d2)}; no other rejects were recorded and the CR count is blank.`
      && !/Every casting day/.test(h.daily) && c.cells[d2][0] === 'missing' && c.cells[d2][1] === 'missing'; }
  // O32 the calendar and the month agree on an undefined rate: (a) no casting, 100 machined, MR blank, 10 CRAM: no "0% (no casting)"; on that
  // variant and on the standard tables every calendar Overall cell has a rate exactly when the day's Overall has one; (b) a fully reported
  // month without production: each month bar says "no production · target not assessed", never "blank input on )"
  { const dN = daily.filter((r) => num(r.gdc_production) > 0)[4].date;
    const v = variant('o32', (t) => { Object.assign(t.daily.find((x) => x.date === dN), { gdc_production: '0', mshop_production: '100', cr: '0', mr: '', cram: '10', warm_up: '0', machine_setting: '0' }); });
    const a = await calState(v.html, [dN]), base = await calState(page, []);
    const z = variant('o32b', (t) => { t.daily.forEach((x) => Object.assign(x, { gdc_production: '0', mshop_production: '0', cr: '0', mr: '0', cram: '0', warm_up: '0', machine_setting: '0' })); }), zb = await calState(z.html, []);
    out.O32 = { cell: a.cells[dN], pct: a.all[dN], agreeVariant: agree(a.all), agreeBase: agree(base.all), bars: zb.bars };
    var o32 = a.cells[dN][0] === 'missing' && a.all[dN].pct == null && agree(a.all) && agree(base.all) && Object.keys(base.all).length > 20
      && zb.bars.length === 4 && zb.bars.every((t) => / — no production · target not assessed$/.test(t)) && !zb.bars.some((t) => /blank input on \)/.test(t)); }
  // O33 the heat map's printed scale follows the department: after each department button, the caption equals the smallest and largest
  // count in the visible cells
  { const r = await read(page, async () => { const res = []; for (const k of ['GDC (CR)', 'Machining (MR)', 'CRAM']) { document.querySelector(`#deptSeg button[data-dept="${k}"]`).click(); await new Promise((z) => setTimeout(z, 300));
        const vals = [...document.querySelectorAll('#heatmap table.rj-heat tbody td:not(.l)')].map((td) => td.textContent.replace(/,/g, '')).filter((t) => /^\d+$/.test(t)).map(Number);
        res.push({ k, cap: (document.querySelector('[data-draw="heatScale"]') || {}).textContent, min: Math.min(...vals), max: Math.max(...vals) }); } return res; }, 'defects');
    out.O33 = r; var o33 = r.length === 3 && r.every((x) => x.cap === `Shading from ${int(x.min)} to ${int(x.max)} parts`) && new Set(r.map((x) => x.cap)).size > 1; }
  // O34 a model whose only rejects are late (8 at PT, no machining), chosen after a model with a trend: the chart counts them, and its
  // accessible summary is the current result, not the earlier model's
  { const md = csv('model_daily.csv'), withMc = [...new Set(md.filter((r) => r.stage === 'Machining (MR)' && +r.processed > 0).map((r) => r.model))], M2 = withMc.find((m) => m !== 'SPL RR LW');
    const v = variant('o34', (t) => { const d0 = t.model_daily.find((x) => x.model === M2).date; t.model_daily = t.model_daily.filter((x) => x.model !== M2 || !(x.stage === 'Machining (MR)' || x.stage === 'Machine setting' || x.stage.startsWith('CRAM')));
      t.model_daily.push({ ...t.model_daily.find((x) => x.model === M2) || { date: d0, model: M2 }, date: d0, model: M2, stage: 'CRAM found at PT', processed: '0', rejected: '8' }); });
    const r = await read(v.html, async (m2) => { const el = document.querySelector('[data-draw="modelTrend"]'), before = el.getAttribute('aria-label');
      const tr = [...document.querySelectorAll('[data-draw="modelRows"] tr')].find((x) => x.cells[0] && x.cells[0].textContent === m2); if (tr) tr.click(); await new Promise((z) => setTimeout(z, 300));
      return { found: !!tr, before, text: el.textContent, aria: el.getAttribute('aria-label') }; }, 'models', null, M2);
    out.O34 = { model: M2, ...r }; const want = '8 CRAM rejects booked at PT; no machining recorded for this model, so no rate.';
    var o34 = r.found && /highest/.test(r.before || '') && r.text === want && r.aria === `Daily CRAM rate of the selected model: ${want}`; }
  // ---- v38 (Astra, review of v37) ----
  // O35 each header figure has its own last day: the final day casts 100 with 9 rejected and machining blank (and, second case, an explicit 0
  // machining): Overall and CR give that day and its rate (as the daily chart), MR and CRAM their own last machining day
  { const dL = daily[daily.length - 1].date, res = [];
    for (const [k, m] of [['blank', ''], ['zero', '0']]) {
      const v = variant('o35' + k, (t) => { Object.assign(t.daily.find((x) => x.date === dL), { gdc_production: '100', cr: '9', mshop_production: m, mr: '0', cram: '0', warm_up: '0', machine_setting: '0' });
        t.model_daily = t.model_daily.filter((x) => x.date !== dL); });
      const r = await read(v.html, () => { const days = dash.data('days').data, last = (f, den) => days.filter((x) => x[den] > 0 && x[f] != null).slice(-1)[0];
        const want = { Overall: last('overall_pct', 'gdc_production'), CR: last('cr_pct', 'gdc_production'), MR: last('mr_pct', 'mshop_production'), CRAM: last('cram_pct', 'mshop_production') };
        return Object.fromEntries(['Overall', 'CR', 'MR', 'CRAM'].map((d) => [d, { text: (document.querySelector(`[data-draw="lastPct"][data-dept="${d}"]`) || {}).textContent, want: want[d] ? RJ.day(want[d].date) + ': ' + RJ.pct(want[d][RJ.FIELD[d]]) : null, wdate: want[d] && want[d].date }])); });
      res.push({ k, r, ok: r.Overall.wdate === dL && r.CR.wdate === dL && ['Overall', 'CR', 'MR', 'CRAM'].every((d) => r[d].want && (r[d].text || '').startsWith(r[d].want)) && r.Overall.text.startsWith(day(dL) + ': 9.00%') }); }
    out.O35 = res; var o35 = res.length === 2 && res.every((x) => x.ok); }
  // O36 a stopped day (both production counts 0) with CR blank, MR and CRAM 0 and nothing in the stage sheets: never "rest" and never "Agrees";
  // the calendar marks Overall and CR unknown, the day's checks say "Unconfirmed (register blank)", and Data & KPIs' day-by-day CR row names the
  // day as unconfirmed (never "Matches")
  { const dS = daily[daily.length - 1].date;
    const v = variant('o36', (t) => { Object.assign(t.daily.find((x) => x.date === dS), { gdc_production: '0', mshop_production: '0', cr: '', mr: '0', cram: '0', warm_up: '0', machine_setting: '0' });
      t.model_daily = t.model_daily.filter((x) => x.date !== dS); });
    const c = await calState(v.html, [dS]);
    const det = await read(v.html, async (d) => { document.querySelector(`#calendar button[data-date="${d}"]`).click(); await new Promise((z) => setTimeout(z, 300));
      return [...document.querySelectorAll('[data-draw="calDetail"] tbody tr')].map((tr) => [tr.cells[0].textContent, tr.cells[tr.cells.length - 1].textContent]); }, null, null, dS);
    const rec = await read(v.html, () => [...document.querySelectorAll('[data-draw="reconRows"] tr')].filter((tr) => tr.cells[0] && tr.cells[0].textContent.startsWith('Day by day: CR (')).map((tr) => tr.cells[tr.cells.length - 1].textContent), 'data');
    out.O36 = { cal: c.cells[dS], det, rec };
    var o36 = c.cells[dS][0] === 'missing' && c.cells[dS][1] === 'missing' && det.length === 4 && det.filter(([d]) => /^(Overall|CR \(plant rule\))$/.test(d)).length === 2 && det.filter(([d]) => /^(Overall|CR \(plant rule\))$/.test(d)).every(([, x]) => x === 'Unconfirmed (register blank)') && rec.length === 1 && rec[0].includes(`1 day unconfirmed (register blank): ${day(dS)}`) && !/^Matches/.test(rec[0]); }
  // O37 one wording for an undefined month rate: zero casting all month with machining recorded, and one blank CRAM count: the month bars never
  // print 0.00% for a zero denominator; Overall reads "matched days" only with production on those days
  { const v = variant('o37', (t) => { t.daily.forEach((x, i) => Object.assign(x, { gdc_production: '0', cr: '0', warm_up: '0', machine_setting: '0', cram: i === 4 ? '' : x.cram })); });
    const r = await read(v.html, () => ({ bars: [...document.querySelectorAll('[data-draw="calBars"] .rj-calbar')].map((e) => e.textContent), pills: [...document.querySelectorAll('[data-draw="pill"]')].map((e) => [e.dataset.dept, e.textContent]) }));
    out.O37 = r; const all = [...r.bars, ...r.pills.map((x) => x[1])].join(' | ');
    var o37 = !/0\.00%/.test(all) && r.bars.some((t) => /^Overall — incomplete month \(blank input on 5 \w+; no production on the complete days\)$/.test(t)) && r.bars.some((t) => /^CR — no production · target not assessed$/.test(t)); }
  // O38 (preview harness) a REQUIRED table that is absent makes the calculations that read it an error, never "ok" on an empty array
  { const v = variant('o38', () => {}, (d) => { fs.rmSync(path.join(d, 'model_daily.csv')); });
    const r = await read(v.html, () => Object.fromEntries(['model_daily', 'days', 'mtd', 'calendar', 'models'].map((k) => [k, dash.data(k).status])));
    out.O38 = r; var o38 = r.model_daily === 'missing' && r.days === 'error' && r.mtd === 'error' && r.calendar === 'error' && r.models === 'ok'; }
  for (const f of fs.readdirSync(H)) if (/^ov31_.*\.html$/.test(f)) fs.rmSync(path.join(H, f));
  out.ok = { O1: o1, O2: o2, O3: o3, O4: o4, O5: o5, O6: o6, O7: o7, O8: o8, O9: o9, O10: o10, O11: o11, O12: o12, O13: o13, O14: o14, O15: o15, O16: o16, O17: o17, O18: o18, O19: o19, O20: o20, O21: o21, O22: o22, O23: o23, O24: o24, O25: o25, O26: o26, O27: o27, O28: o28, O29: o29, O30: o30, O31: o31, O32: o32, O33: o33, O34: o34, O35: o35, O36: o36, O37: o37, O38: o38 }; out.all = Object.values(out.ok).every(Boolean) && !out.errs.length;
  console.log(JSON.stringify(out, null, 1)); await b.close(); })();
