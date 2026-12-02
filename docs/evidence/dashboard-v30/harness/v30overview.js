// Dashboard v30 Overview (the owner's morning-meeting redesign), on a page built from SYNTHETIC tables.
// Usage: node v30overview.js <page.html> <tables dir>
// O1 "Where the month's rejected wheels were booked": casting defects = the stage sheets' GDC rejects, warm-up = their warm-up, machine
//    setting = the register's setting, MR and CRAM = the register's (complete days), each computed here from the CSVs; a row for any CR the
//    stage sheets do not split equals the plant-rule CR minus those three; the rows add up to the total; each share = wheels / total.
// O2 the bars: one per non-zero row, in order (CR parts, MR, CRAM), "N · x%" ("<1%" under half a percent), all one neutral colour.
// O3 the daily chart against the page's daily values: a red dot exactly on the days above the 5% target, a neutral dot on the others with a
//    rate, a hollow diamond on each no-casting day, a wheels-cast bar on each day with casting; the target line is labelled "Target 5%".
// O4 tooltips: a no-casting day says "No casting · N rejects included in the month"; a day above target says "above the 5% target".
// O5 the hero line gives the month's rejected wheels and wheels cast, equal to the Overall month figures and to the booked total.
// O6 layout: side by side at 1366, stacked at 390 (the breakdown below the daily chart), no sideways scroll at 360.
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path');
const [,, page, tables] = process.argv;
const csv = (f) => { const [h, ...ls] = fs.readFileSync(path.join(tables, f), 'utf8').trim().split('\n'); const k = h.split(','); return ls.map((l) => { const v = l.split(','); return Object.fromEntries(k.map((x, i) => [x, v[i] ?? ''])); }); };
const daily = csv('daily.csv'), stage = csv('model_stage.csv'), num = (v) => (v === '' || v == null ? null : +v), int = (v) => Math.round(v).toLocaleString('en-US');
(async () => { const b = await chromium.launch(); const out = { errs: [] }; const p = await b.newPage({ viewport: { width: 1366, height: 900 } }); p.on('pageerror', (e) => out.errs.push(e.message));
  await p.goto('file://' + page); await p.waitForTimeout(1500);
  const pg = await p.evaluate(() => ({ booked: dash.data('booked').data, mtd: dash.data('mtd').data, days: dash.data('days').data,
    bars: [...document.querySelectorAll('[data-draw="ovBooked"] svg g g')].map((g) => g.querySelector('rect') && [g.querySelector('.rj-label').textContent, [...g.querySelectorAll('text')].slice(1).map((x) => x.textContent).join(' '), getComputedStyle(g.querySelector('rect')).fill]).filter(Boolean),
    neutral: (() => { const s = document.createElement('span'); s.style.color = RJ.P.neutral; document.querySelector('.rj').append(s); const c = getComputedStyle(s).color; s.remove(); return c; })(),
    bad: (() => { const s = document.createElement('span'); s.style.color = 'var(--color-bad)'; document.querySelector('.rj').append(s); const c = getComputedStyle(s).color; s.remove(); return c; })(),
    dots: [...document.querySelectorAll('[data-draw="ovDaily"] svg circle')].map((c) => [+c.getAttribute('cx'), getComputedStyle(c).fill]),
    diamonds: document.querySelectorAll('[data-draw="ovDaily"] svg .rj-nocastmark').length,
    prodBars: [...document.querySelectorAll('[data-draw="ovDaily"] svg rect')].filter((r) => r.style.fill && r.style.fill !== 'transparent').length,
    target: (document.querySelector('[data-draw="ovDaily"] .rj-ref') || {}).textContent,
    hero: [...document.querySelectorAll('[data-draw="mtdQty"]')].map((e) => e.textContent) }));
  // O1
  const gdc = stage.filter((r) => r.stage === 'GDC (CR)'), casting = gdc.reduce((s, r) => s + +r.rejected, 0), warm = gdc.reduce((s, r) => s + +r.warm_up, 0);
  const setting = daily.reduce((s, r) => s + (+r.machine_setting || 0), 0);
  const okM = daily.filter((r) => num(r.mshop_production) != null && num(r.mr) != null), okC = daily.filter((r) => num(r.mshop_production) != null && num(r.cram) != null);
  const mr = okM.reduce((s, r) => s + +r.mr, 0), cram = okC.reduce((s, r) => s + +r.cram, 0);
  const crPlant = pg.mtd.find((r) => r.dept === 'CR').rejected, total = crPlant + mr + cram, resid = crPlant - casting - warm - setting;
  const want = [['Casting defects', casting], ['Warm-up', warm], ['Machine setting', setting], ...(resid ? [['CR not split by the stage sheets', resid]] : []), ['MR', mr], ['CRAM', cram]];
  out.O1 = { want, got: pg.booked.map((r) => [r.category, r.wheels]) };
  const o1 = JSON.stringify(out.O1.got) === JSON.stringify(want) && pg.booked.every((r) => r.total === total && Math.abs(r.share - r.wheels / total) < 1e-12) && want.reduce((s, x) => s + x[1], 0) === total;
  // O2
  const name = { 'Casting defects': 'CR · casting defects', 'Warm-up': 'CR · warm-up', 'Machine setting': 'CR · machine setting', 'CR not split by the stage sheets': 'CR · not split by the stage sheets', MR: 'MR · machining', CRAM: 'CRAM · found after casting' };
  const shareTxt = (v) => (v > 0 && v / total < 0.005 ? '<1%' : Math.round(v / total * 100) + '%');
  const wantBars = want.filter((x) => x[1] > 0).map(([c, v]) => [name[c], `${int(v)} · ${shareTxt(v)}`]);
  out.O2 = { got: pg.bars.map((x) => [x[0], x[1]]), want: wantBars };
  const o2 = JSON.stringify(out.O2.got) === JSON.stringify(wantBars) && pg.bars.every((x) => x[2] === pg.neutral);
  // O3
  const withRate = pg.days.filter((r) => !r.no_gdc && r.overall_pct != null), above = withRate.filter((r) => r.overall_pct > 0.05);
  const redDots = pg.dots.filter((d) => d[1] === pg.bad).length, greyDots = pg.dots.filter((d) => d[1] === pg.neutral).length;
  out.O3 = { redDots, above: above.length, greyDots, within: withRate.length - above.length, diamonds: pg.diamonds, noCast: pg.days.filter((r) => r.no_gdc).length, prodBars: pg.prodBars, cast: pg.days.filter((r) => r.gdc_production > 0).length, target: pg.target };
  const o3 = redDots === above.length && greyDots === withRate.length - above.length && pg.diamonds === out.O3.noCast && out.O3.noCast > 0 && pg.prodBars === out.O3.cast && pg.target === 'Target 5%' && above.length > 0;
  // O4 tooltips (hover the day's band)
  // the tooltip is read in the same task as the pointer event: the preview re-runs every drawing when a "hidden" attribute changes (as the
  // tooltip's does), so the chart is redrawn right after
  const hover = (date) => p.evaluate((date) => { const el = document.querySelector('[data-draw="ovDaily"]'), rects = [...el.querySelectorAll('svg rect')].filter((r) => r.style.fill === 'transparent');
      const dates = []; const d0 = dash.data('days').data; for (let d = d0[0].date.slice(0, 8) + '01'; d <= d0[d0.length - 1].date; d = RJ.addDays(d, 1)) dates.push(d);
      const r = rects[dates.indexOf(date)], bb = r.getBoundingClientRect();
      r.dispatchEvent(new PointerEvent('pointerenter', { clientX: bb.left + 2, clientY: bb.top + 20, pointerType: 'mouse' })); return (el.querySelector('.rj-tip') || {}).textContent; }, date);
  const nc = pg.days.find((r) => r.no_gdc), hi = above[0];
  const tNc = await hover(nc.date), tHi = await hover(hi.date); out.O4 = { tNc, tHi };
  const o4 = /No casting · [\d,]+ rejects included in the month$/.test(tNc) && new RegExp(`${int((nc.cr || 0) + (nc.mr || 0) + (nc.cram || 0))} rejects`).test(tNc) && /above the 5% target$/.test(tHi);
  // O5
  const ov = pg.mtd.find((r) => r.dept === 'Overall'); out.O5 = { hero: pg.hero, ov: [ov.rejected, ov.produced], total };
  const o5 = pg.hero[0] === int(ov.rejected) && pg.hero[1] === int(ov.produced) && ov.rejected === total;
  // O6 layout
  const lay = async (w) => { const q = await b.newPage({ viewport: { width: w, height: 900 } }); await q.goto('file://' + page); await q.waitForTimeout(1200);
    const r = await q.evaluate(() => { const a = document.getElementById('ov-daily').getBoundingClientRect(), c = document.getElementById('ov-booked').getBoundingClientRect(); return { aTop: a.top, cTop: c.top, aBottom: a.bottom, sw: document.documentElement.scrollWidth }; }); await q.close(); return r; };
  const l1366 = await lay(1366), l390 = await lay(390), l360 = await lay(360); out.O6 = { l1366, l390, l360 };
  const o6 = Math.abs(l1366.aTop - l1366.cTop) < 2 && l390.cTop >= l390.aBottom - 1 && l360.sw <= 360;
  out.ok = { O1: o1, O2: o2, O3: o3, O4: o4, O5: o5, O6: o6 }; out.all = Object.values(out.ok).every(Boolean) && !out.errs.length;
  console.log(JSON.stringify(out, null, 1)); await b.close(); })();
