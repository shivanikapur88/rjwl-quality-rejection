{
const m = document.getElementById('rj-parts') || window;
(m.rjFn = m.rjFn || {})['rj-2'] = function () {

window.RJNB = (v) => (v === '' || v == null ? null : +v);
window.RJCRRULE = (daily, md) => { const gdcRej = {}; for (const r of md) if (r.stage === 'GDC (CR)') gdcRej[r.date] = (gdcRej[r.date] || 0) + +r.rejected;
return daily.map((r) => { if (window.RJNB(r.cr) == null) return { ...r, cr_register: null, setting_added: 0, setting_unresolved: (+r.machine_setting || 0) > 0, cr: null };
if (window.RJNB(r.warm_up) == null || window.RJNB(r.machine_setting) == null) { const reg0 = Math.round(+r.cr); return { ...r, cr_register: reg0, setting_added: 0, setting_unresolved: true, cr: reg0 }; }
const base = Math.round((+r.warm_up || 0) + (gdcRej[r.date] || 0)), st = Math.round(+r.machine_setting || 0), reg = Math.round(+r.cr || 0);
const booked = st > 0 && reg === base + st, left = st > 0 && !booked && reg === base, unresolved = st > 0 && !booked && !left, added = left ? st : 0;
return { ...r, cr_register: reg, setting_added: added, setting_unresolved: unresolved, cr: reg + added }; }); };
dash.calc('days', { inputs: ['daily', 'model_daily'], title: 'Daily rates',
description: 'Each day: CR on GDC production, MR and CRAM on net machining production, overall (CR + MR + CRAM) on GDC production, as in the workbook. Plant rules (30 Nov): CR includes every machine-setting reject (the register\'s CR plus any setting it left out that day); on a day with machining but no GDC production (Sunday or holiday working), that day\'s CR and overall rates are shown as 0, and its rejects still count in the month total.',
fn: (daily0, md) => window.RJCRRULE(daily0, md).map((r) => { const nb = window.RJNB, g = nb(r.gdc_production), m = nb(r.mshop_production), cr = nb(r.cr), mr = nb(r.mr), cram = nb(r.cram);
const rate = (a, b) => (a == null || b == null || !(b > 0) ? null : a / b);
const noGdc = g === 0 && m > 0;
const inMonth = [g, cr, mr, cram].every((x) => x != null);
const idle = g === 0 && m === 0 && ((cr || 0) + (mr || 0) + (cram || 0)) > 0;
const blank = [g, m, cr, mr, cram].some((x) => x == null);
return { date: r.date, gdc_production: g, cr, cr_pct: noGdc ? (cr == null ? null : 0) : rate(cr, g), mshop_production: m, mr, mr_pct: rate(mr, m), cram, cram_pct: rate(cram, m),
overall_pct: noGdc ? (inMonth ? 0 : null) : cr == null || mr == null || cram == null ? null : rate(cr + mr + cram, g), no_gdc: noGdc, idle_rejects: idle, in_month: inMonth, blank, warm_up: nb(r.warm_up), warm_pct: rate(nb(r.warm_up), g) }; }) });

dash.calc('warmup', { inputs: ['days'], title: 'Warm-up shots', description: 'Warm-up shots on the last casting day against the 60-shot daily target, as a share of that day\'s GDC production (not the month\'s), and the casting days over 60 this month.',
fn: (days) => { const cast = days.filter((r) => r.gdc_production > 0); if (!cast.length) return []; const last = cast[cast.length - 1];
return [{ date: last.date, warm_up: last.warm_up, warm_pct: last.warm_pct, target: RJ.WARM_TARGET, over_days: cast.filter((r) => r.warm_up > RJ.WARM_TARGET).length, cast_days: cast.length,
month_warm: d3.sum(cast, (r) => r.warm_up) }]; } });

dash.calc('period', { inputs: ['daily'], title: 'Reporting period', description: 'The first and last production day in the register, and their month.',
fn: (daily) => { const d = daily.filter((r) => (+r.gdc_production || 0) + (+r.mshop_production || 0) > 0).map((r) => r.date).sort(); if (!d.length) return [];
const a = new Date(d[0] + 'T00:00:00Z'), b = new Date(d[d.length - 1] + 'T00:00:00Z'), month = a.toLocaleString('en-GB', { month: 'long', timeZone: 'UTC' });
return [{ first: d[0], last: d[d.length - 1], first_day: a.getUTCDate(), last_day: b.getUTCDate(), month, year: a.getUTCFullYear(), days: d.length }]; } });

dash.calc('mtd', { inputs: ['daily', 'model_daily'], title: 'Month to date by department', description: 'Parts rejected and produced over the reporting period, and the rejection rate. CR includes every machine-setting reject (plant rule, 30 Nov).',
fn: (daily0, md) => window.RJMTD(daily0, md) });
window.RJMTD = (daily0, md) => { const ruled = window.RJCRRULE(daily0, md), nb = window.RJNB;
const need = { Overall: ['gdc_production', 'cr', 'mr', 'cram'], CR: ['gdc_production', 'cr'], MR: ['mshop_production', 'mr'], CRAM: ['mshop_production', 'cram'] };
const den = { Overall: 'gdc_production', CR: 'gdc_production', MR: 'mshop_production', CRAM: 'mshop_production' };
return Object.keys(need).map((dept) => { const nums = need[dept].filter((k) => k !== den[dept]);
const ok = ruled.filter((r) => need[dept].every((k) => nb(r[k]) != null)), bad = ruled.filter((r) => !need[dept].every((k) => nb(r[k]) != null));
const rejected = d3.sum(ok, (r) => d3.sum(nums, (k) => nb(r[k]))), produced = d3.sum(ok, (r) => nb(r[den[dept]])), partial = produced > 0 ? rejected / produced : null;
return { dept, rejected, produced, days: ok.length, pct: bad.length ? null : partial, partial_pct: partial, incomplete_days: bad.map((r) => r.date).join(' '),
omitted_rejects: d3.sum(bad, (r) => d3.sum(nums, (k) => nb(r[k]) || 0)), omitted_produced: d3.sum(bad, (r) => nb(r[den[dept]]) || 0) }; }); };

dash.calc('lastday', { inputs: ['days'], title: 'Last day per figure', description: 'For each header figure, the latest day its rate can be assessed: Overall and CR on the latest casting day, MR and CRAM on the latest machining day; a later such day with a blank count is named as incomplete.',
fn: (days) => [['Overall', 'overall_pct', 'gdc_production'], ['CR', 'cr_pct', 'gdc_production'], ['MR', 'mr_pct', 'mshop_production'], ['CRAM', 'cram_pct', 'mshop_production']].map(([dept, f, den]) => {
const ran = days.filter((r) => r[den] > 0), ok = ran.filter((r) => r[f] != null), last = ok[ok.length - 1] || null;
const later = ran.filter((r) => r[f] == null && (!last || r.date > last.date)).map((r) => r.date);
const rej = { Overall: ['cr', 'mr', 'cram'], CR: ['cr'], MR: ['mr'], CRAM: ['cram'] }[dept];
const missing = days.filter((r) => r[den] == null && (!last || r.date > last.date)).map((r) => [r.date, d3.sum(rej, (k) => r[k] || 0)]).filter(([, n]) => n > 0)
.map(([d, n]) => `${RJ.day(d)}: ${RJ.int(n)} ${dept === 'Overall' ? 'rejects' : dept}, ${den === 'gdc_production' ? 'casting' : 'machining'} count missing`);
return { dept, date: last ? last.date : null, pct: last ? last[f] : null, incomplete_after: later.join(' '), count_missing: missing.join('; ') }; }) });

dash.calc('calendar', { inputs: ['daily', 'model_daily'], title: 'Daily quality calendar',
description: 'Each register day: rejects and denominator per department (CR as the plant rule has it: the register\'s CR plus setting it left out, only where that is an exact match), the register\'s own CR, and the four day-by-day checks against the stage sheets (GDC production, CR with setting, MR rejects, CRAM).',
fn: (daily0, md) => { const ruled = window.RJCRRULE(daily0, md), by = (stg, k) => { const o = {}; for (const r of md) if (stg(r.stage)) o[r.date] = (o[r.date] || 0) + +r[k]; return o; };
const gdcP = by((s) => s === 'GDC (CR)', 'processed'), gdcR = by((s) => s === 'GDC (CR)', 'rejected'), mrD = by((s) => s === 'Machining (MR)', 'rejected'), cramD = by((s) => s.startsWith('CRAM'), 'rejected');
return ruled.map((r) => { const d = r.date, st = Math.round(+r.machine_setting || 0), wu = Math.round(+r.warm_up || 0), nb = window.RJNB, rnd = (x) => (x == null ? null : Math.round(x));
return { date: d, gdc_production: nb(r.gdc_production), mshop_production: nb(r.mshop_production), cr: r.cr, cr_register: r.cr_register, setting: st,
setting_added: r.setting_added, setting_unresolved: r.setting_unresolved ? 1 : 0, mr: nb(r.mr), cram: nb(r.cram), warm_up: wu,
gdc_reg: rnd(nb(r.gdc_production)), gdc_rebuilt: Math.round(gdcP[d] || 0), cr_reg: r.cr_register, cr_rebuilt: Math.round(wu + (gdcR[d] || 0) + st),
mr_reg: rnd(nb(r.mr)), mr_rebuilt: Math.round(mrD[d] || 0), cram_reg: rnd(nb(r.cram)), cram_rebuilt: Math.round(cramD[d] || 0) }; }); } });

dash.calc('crdays', { inputs: ['calendar'], title: 'CR by day: register and plant rule',
description: 'Days with machine-setting rejects where the plant-rule CR differs from the register: "exact" when the register left that day\'s setting out (register CR = warm-up + casting defects) and it is added; "unresolved" when the register CR matches neither booking, so it is kept as booked.',
fn: (cal) => cal.filter((r) => r.setting_added > 0 || r.setting_unresolved).map((r) => ({ date: r.date, cr_register: r.cr_register, setting: r.setting, cr_plant_rule: r.cr,
added: r.setting_added, status: r.setting_unresolved ? 'unresolved' : 'exact', stage_sheets: r.cr_rebuilt })) });

dash.calc('crsplit', { inputs: ['daily', 'model_stage', 'model_daily'], title: 'CR split', description: 'CR split into warm-up shots, casting defects and machine-setting rejects (all of them: plant rule, 30 Nov), with the setting the register left out of CR.',
fn: (daily, stage, md) => { const gdc = stage.filter((r) => r.stage === 'GDC (CR)'); const wu = gdc.reduce((t, r) => t + +r.warm_up, 0), cast = gdc.reduce((t, r) => t + +r.rejected, 0);
const prod = daily.reduce((t, r) => t + (+r.gdc_production || 0), 0), reg = daily.reduce((t, r) => t + (+r.cr || 0), 0), gdcBlank = daily.some((r) => window.RJNB(r.gdc_production) == null);
const gdcRej = {}; for (const r of md) if (r.stage === 'GDC (CR)') gdcRej[r.date] = (gdcRej[r.date] || 0) + +r.rejected;
const ruled = window.RJCRRULE(daily, md), setting = daily.reduce((t, r) => t + (+r.machine_setting || 0), 0);
const added = d3.sum(ruled, (r) => r.setting_added), open = ruled.filter((r) => r.setting_unresolved);
return [{ warm_up: wu, casting: cast, setting_in_cr: setting, setting_added: added, unresolved_days: open.length, unresolved_dates: open.map((r) => r.date).join(' '),
cr_register: reg, cr: reg + added, excl_pct: gdcBlank ? null : cast / prod, warm_pct: gdcBlank ? null : wu / prod, setting_pct: gdcBlank ? null : setting / prod }]; } });

dash.calc('booked', { inputs: ['daily', 'model_daily'], title: 'Where the rejected wheels were booked',
description: 'The month\'s rejected wheels by where they were booked, on the dates the month\'s Overall counts (every register input present): CR split into casting defects (GDC stage sheet), warm-up and machine setting (register) on the dates where those parts equal that date\'s CR, CR kept whole on the other dates (named, with the reason), then MR and CRAM (register), each with its share of all rejects. Rejects on dates with a blank register input are reported apart; with no complete date the month\'s figure is unavailable.',
fn: (daily0, md) => { const ruled = window.RJCRRULE(daily0, md), nb = window.RJNB, ov = window.RJMTD(daily0, md).find((r) => r.dept === 'Overall'); if (!ov || !ruled.length) return [];
const full = (r) => ['gdc_production', 'cr', 'mr', 'cram'].every((k) => nb(r[k]) != null), E = ruled.filter(full), castBy = {};
for (const r of md) if (r.stage === 'GDC (CR)') castBy[r.date] = (castBy[r.date] || 0) + (+r.rejected || 0);
const base = { incomplete: ov.incomplete_days ? 1 : 0, omitted: ov.omitted_rejects, omitted_dates: ov.incomplete_days, eligible: E.length };
if (!E.length) return [{ category: 'none', dept: '', wheels: 0, share: null, total: 0, open: 0, open_detail: '', ...base }];
let cast = 0, warm = 0, set = 0, open = 0; const detail = [];
for (const r of E) { const c = castBy[r.date] || 0, w = nb(r.warm_up), st = nb(r.machine_setting), cr = nb(r.cr);
const miss = [w == null ? 'warm-up' : null, st == null ? 'machine setting' : null].filter(Boolean);
if (miss.length) { open += cr; detail.push(`${r.date}|${miss.join(' and ')} blank`); continue; }
if (Math.round(c + w + st) !== Math.round(cr)) { open += cr; detail.push(`${r.date}|register CR ${Math.round(cr)} vs GDC stage defects ${Math.round(c)} + register warm-up ${Math.round(w)} + register setting ${Math.round(st)} = ${Math.round(c + w + st)}`); continue; }
cast += c; warm += w; set += st; }
const cr = d3.sum(E, (r) => nb(r.cr)), mr = d3.sum(E, (r) => nb(r.mr)), cram = d3.sum(E, (r) => nb(r.cram)), total = cr + mr + cram;
const rows = [['Casting defects', cast], ['Warm-up', warm], ['Machine setting', set]].map(([category, wheels]) => ({ category, dept: 'CR', wheels }));
if (open > 0 || detail.length) rows.push({ category: 'CR not reconciled by date', dept: 'CR', wheels: open });
rows.push({ category: 'MR', dept: 'MR', wheels: mr }, { category: 'CRAM', dept: 'CRAM', wheels: cram });
return rows.map((r) => ({ ...r, share: total > 0 ? r.wheels / total : null, total, open, open_detail: detail.join('\u001e'), ...base })); } });

dash.calc('models', { inputs: ['model_stage'], title: 'Rejection by model',
description: 'Per model: CR (casting defects, warm-up separate) on GDC production; MR and CRAM on net machining (received minus machine-setting rejects).',
fn: (stage) => {
const by = {}; const get = (m) => (by[m] = by[m] || { model: m, customer: '', gdc_prod: 0, cr: 0, warm_up: 0, received: 0, setting: 0, mr: 0, cram_mc: 0, cram_pt: 0, cram_fi: 0 });
for (const r of stage) { const o = get(r.model); if (r.customer) o.customer = r.customer;
if (r.stage === 'GDC (CR)') { o.gdc_prod += +r.processed; o.cr += +r.rejected; o.warm_up += +r.warm_up; }
else if (r.stage === 'Machining (MR)') { o.received += +r.processed; o.mr += +r.rejected; }
else if (r.stage === 'Machine setting') o.setting += +r.rejected;
else if (r.stage === 'CRAM found at machining') o.cram_mc += +r.rejected;
else if (r.stage === 'CRAM found at PT') o.cram_pt += +r.rejected;
else if (r.stage === 'CRAM found at final') o.cram_fi += +r.rejected; }
const list = Object.values(by); const allCram = list.reduce((t, o) => t + o.cram_mc + o.cram_pt + o.cram_fi, 0);
return list.map((o) => { const net = o.received - o.setting, cram = o.cram_mc + o.cram_pt + o.cram_fi;
return { model: o.model, customer: o.customer, gdc_prod: o.gdc_prod, cr: o.cr, cr_pct: o.gdc_prod > 0 ? o.cr / o.gdc_prod : null, warm_up: o.warm_up,
net_mc: net, mr: o.mr, mr_pct: net > 0 ? o.mr / net : null, cram, cram_mc: o.cram_mc, cram_pt: o.cram_pt, cram_fi: o.cram_fi,
cram_pct: net > 0 ? cram / net : null, cram_share: allCram ? cram / allCram : 0 }; })
.filter((o) => o.gdc_prod || o.net_mc || o.cram || o.cr || o.warm_up); } });

dash.calc('drivers', { inputs: ['models', 'model_defect'], title: 'Loss drivers', description: 'The four headline shares on the Overview.',
fn: (models, defects) => { const cramAll = models.reduce((t, o) => t + o.cram, 0), mrAll = models.reduce((t, o) => t + o.mr, 0);
const spl = models.filter((o) => o.model === 'SPL FR LW' || o.model === 'SPL RR LW');
const cramDefects = defects.filter((r) => r.stage.startsWith('CRAM'));
const air = cramDefects.filter((r) => r.defect === 'AIR LEAKAGE'), airAll = air.reduce((t, r) => t + +r.qty, 0);
const airSpl = air.filter((r) => r.model === 'SPL FR LW' || r.model === 'SPL RR LW').reduce((t, r) => t + +r.qty, 0);
const bb = defects.filter((r) => r.stage === 'Machining (MR)' && r.defect === 'BEARING BORE O/S').reduce((t, r) => t + +r.qty, 0);
const late = models.reduce((t, o) => t + o.cram_pt + o.cram_fi, 0); const rr = models.find((o) => o.model === 'SPL RR LW');
return [{ spl_share: spl.reduce((t, o) => t + o.cram, 0) / cramAll, spl_rr_pct: rr ? rr.cram_pct : null, air: airAll, air_share: airAll / cramAll, air_spl: airSpl,
bb, bb_share: bb / mrAll, late, late_share: late / cramAll }]; } });

dash.calc('defectStage', { inputs: ['model_defect'], title: 'CRAM defects by detection stage', description: 'Each CRAM defect split by the stage that found it.',
fn: (defects) => { const by = {};
for (const r of defects) { if (!r.stage.startsWith('CRAM')) continue; const o = (by[r.defect] = by[r.defect] || { defect: r.defect, at_machining: 0, at_pt: 0, at_final: 0, total: 0 });
const q = +r.qty; o.total += q; if (r.stage === 'CRAM found at machining') o.at_machining += q; else if (r.stage === 'CRAM found at PT') o.at_pt += q; else o.at_final += q; }
return Object.values(by).sort((a, b) => b.total - a.total); } });

dash.calc('reworkSum', { inputs: ['rework_daily', 'daily'], title: 'Rework by category and cause', description: 'Reported rework quantity over the reporting period, and its share of machining production.',
fn: (rw, daily) => { const mc = daily.reduce((t, r) => t + +r.mshop_production, 0); const by = {};
for (const r of rw) { const key = r.category + '|' + r.subtype; const o = (by[key] = by[key] || { key, stage: r.stage, category: r.category, subtype: r.subtype, qty: 0 }); o.qty += +r.qty; }
const rows = Object.values(by); const total = rows.reduce((t, r) => t + r.qty, 0);
return rows.map((r) => ({ ...r, share: r.qty / total, pct_of_mc: r.qty / mc })).sort((a, b) => b.qty - a.qty); } });

dash.calc('copq', { inputs: ['models', 'sample_cost'], title: 'Estimated cost of rejects (SAMPLE costs)',
description: 'Real reject counts priced at the stage each part reached, using placeholder costs per piece minus a placeholder scrap credit.',
fn: (models, cost) => cost.map((c) => { const m = models.find((o) => o.model === c.model); if (!m) return null;
const cast = +c.cast_cost, mc = cast + +c.machining_add, pt = mc + +c.pt_add, fi = pt + +c.final_add, credit = +c.scrap_credit;
const at_cast = m.cr * Math.max(0, cast - credit), at_mc = (m.mr + m.cram_mc) * Math.max(0, mc - credit), at_pt = m.cram_pt * Math.max(0, pt - credit), at_fi = m.cram_fi * Math.max(0, fi - credit);
return { model: c.model, customer: c.customer, at_cast, at_mc, at_pt, at_fi, total: at_cast + at_mc + at_pt + at_fi }; }).filter(Boolean).sort((a, b) => b.total - a.total) });

window.RJRECON = (daily, stage, defects, md) => { const label = (d) => d3.utcFormat('%-d %b')(new Date(d + 'T00:00:00Z'));
const s = (k) => daily.reduce((t, r) => t + (+r[k] || 0), 0); const st = (name, k) => stage.filter((r) => r.stage === name).reduce((t, r) => t + +r[k], 0);
const gdcRej = {}; for (const r of md) if (r.stage === 'GDC (CR)') gdcRej[r.date] = (gdcRej[r.date] || 0) + +r.rejected;
const ruledCr = window.RJCRRULE(daily, md), leftOut = d3.sum(ruledCr, (r) => r.setting_added), openDays = ruledCr.filter((r) => r.setting_unresolved);
const WHAT = { gdc_production: 'casting', mshop_production: 'machining', cr: 'CR', mr: 'MR', cram: 'CRAM', warm_up: 'warm-up', machine_setting: 'machine-setting' };
const row = (check, register, rebuilt, note = null, days = null, fields = []) => {
const gaps = fields.map((k) => [k, daily.filter((r) => window.RJNB(r[k]) == null).map((r) => r.date)]).filter(([, d]) => d.length), nGap = new Set(gaps.flatMap(([, d]) => d)).size;
const gapText = gaps.map(([k, d]) => `${RJ.range(d)} ${WHAT[k]} count unconfirmed`).join('; '), same = rebuilt === register;
return { check, register, rebuilt, difference: rebuilt - register, days, unconfirmed: nGap,
note: nGap ? (same ? `recorded quantities match; ${gapText}` : [note, gapText].filter(Boolean).join('; ')) : note }; };
const by = (stg, k) => { const m = {}; for (const r of md) if (stg(r.stage)) m[r.date] = (m[r.date] || 0) + +r[k]; return m; };
const gdcP = by((x) => x === 'GDC (CR)', 'processed'), mrD = by((x) => x === 'Machining (MR)', 'rejected'), cramD = by((x) => x.startsWith('CRAM'), 'rejected');
const day = (check, reg, reb) => { const st = (r) => { const v = window.RJNB(reg(r)), x = Math.round(reb(r) || 0); return v == null ? (x === 0 ? 'unc' : 'bad') : Math.round(v) === x ? 'ok' : 'bad'; };
const bad = daily.filter((r) => st(r) === 'bad').map((r) => r.date), unc = daily.filter((r) => st(r) === 'unc').map((r) => r.date), list = (d) => d.slice(0, 8).map(label).join(', ') + (d.length > 8 ? ', …' : '');
const note = [bad.length ? `${bad.length} day${bad.length > 1 ? 's differ' : ' differs'}: ${list(bad)}` : '', unc.length ? `${unc.length} day${unc.length > 1 ? 's' : ''} unconfirmed (register blank): ${list(unc)}` : ''].filter(Boolean).join('; ') || null;
return { ...row(check, daily.length - unc.length, daily.length - unc.length - bad.length, note, bad), unconfirmed: unc.length }; };
return [
row('GDC production', s('gdc_production'), st('GDC (CR)', 'processed'), null, null, ['gdc_production']),
row('CR = warm-up + casting defects + all machine setting (plant rule)', s('cr'), st('GDC (CR)', 'warm_up') + st('GDC (CR)', 'rejected') + st('Machine setting', 'rejected'),
[leftOut ? `the register left ${leftOut} setting rejects out of CR` : '', openDays.length ? `${openDays.length} day${openDays.length > 1 ? 's match' : ' matches'} neither booking (${openDays.slice(0, 6).map((r) => label(r.date)).join(', ')}${openDays.length > 6 ? ', …' : ''})` : ''].filter(Boolean).join('; ') || null, null, ['cr']),
row('MR rejects', s('mr'), st('Machining (MR)', 'rejected'), null, null, ['mr']),
row('Net machining = received - setting', s('mshop_production'), st('Machining (MR)', 'processed') - st('Machine setting', 'rejected'), null, null, ['mshop_production']),
row('CRAM = machining + PT + final', s('cram'), RJ.CRAM_STAGES.reduce((t, n) => t + st(n, 'rejected'), 0), null, null, ['cram']),
row('CRAM defects add up to CRAM', s('cram'), defects.filter((r) => r.stage.startsWith('CRAM')).reduce((t, r) => t + +r.qty, 0), null, null, ['cram']),
row('MR defects add up to MR rejects', st('Machining (MR)', 'rejected'), defects.filter((r) => r.stage === 'Machining (MR)').reduce((t, r) => t + +r.qty, 0)),
row('Machine-setting rejects', s('machine_setting'), st('Machine setting', 'rejected'), null, null, ['machine_setting']),
row('Warm-up shots', s('warm_up'), st('GDC (CR)', 'warm_up'), null, null, ['warm_up']),
day('Day by day: GDC production', (r) => r.gdc_production, (r) => gdcP[r.date]),
day('Day by day: CR (setting included)', (r) => r.cr, (r) => (+r.warm_up || 0) + (gdcRej[r.date] || 0) + (+r.machine_setting || 0)),
day('Day by day: MR rejects', (r) => r.mr, (r) => mrD[r.date]),
day('Day by day: CRAM', (r) => r.cram, (r) => cramD[r.date]),
]; };
dash.calc('recon', { inputs: ['daily', 'model_stage', 'model_defect', 'rework_daily', 'model_daily'], title: 'Reconciliation checks',
description: 'Totals in the register (Rej. Trends) against the same totals rebuilt from the stage sheets, for the month and day by day (day rows count production days that agree), and the MR defect breakdown against the MR reject total.',
fn: (daily, stage, defects, rw, md) => window.RJRECON(daily, stage, defects, md).map(({ days, ...r }) => r) });
};
m.rjFn['rj-2'].call(window);
(m.rjParts = m.rjParts || []).push('rj-2:1a6e8964');
}
