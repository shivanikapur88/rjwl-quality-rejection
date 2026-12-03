// Dashboard v39 (Astra, review of v38), overview items, on SYNTHETIC tables (variants of the synthetic month, invented numbers).
// Usage: node v39overview.js <tables dir>      (BUILD_PY=build.v38.py for the negative control on the v38 page)
// O39 (6) the last day has CRAM rejects recorded and its machining count blank: the CRAM tile keeps the last assessed day's rate and adds
//     "30 Sep: 8 CRAM, machining count missing" (Overall likewise names its own rejects), never silently stopping at 29 Sep.
// O40 (5) the machining count is blank on 2 Sep while every recorded quantity agrees: Data & KPIs (Reconciliation checks) reads
//     "Unconfirmed: recorded quantities match; 2 Sep machining count unconfirmed" for Net machining, never "agrees" or "Matches".
const { chromium } = require('playwright'); const fs = require('fs'), path = require('path'), os = require('os'), { execFileSync } = require('child_process');
const tables = process.argv[2], H = __dirname;
const csv = (f) => { const [h, ...rows] = fs.readFileSync(path.join(tables, f), 'utf8').trim().split(/\r?\n/); const k = h.split(','); return rows.map((l) => Object.fromEntries(l.split(',').map((v, i) => [k[i], v]))); };
const toCsv = (rows) => { const k = Object.keys(rows[0]); return [k.join(','), ...rows.map((r) => k.map((x) => r[x] ?? '').join(','))].join('\n') + '\n'; };
const variant = (tag, edit) => { const d = fs.mkdtempSync(path.join(os.tmpdir(), 'ov39-')); for (const f of fs.readdirSync(tables)) fs.copyFileSync(path.join(tables, f), path.join(d, f));
  const t = { daily: csv('daily.csv'), model_stage: csv('model_stage.csv') }; edit(t); fs.writeFileSync(path.join(d, 'daily.csv'), toCsv(t.daily)); fs.writeFileSync(path.join(d, 'model_stage.csv'), toCsv(t.model_stage));
  const html = path.join(H, `ov39_${tag}.html`); execFileSync('python3', ['-I', path.join(H, process.env.BUILD_PY || 'build.py'), d, html]); return html; };
(async () => { const b = await chromium.launch(), out = { errs: [] };
  const read = async (html, fn) => { const q = await b.newPage({ viewport: { width: 1366, height: 900 } }); q.on('pageerror', (e) => out.errs.push(e.message)); await q.goto('file://' + html); await q.waitForTimeout(1500); const r = await q.evaluate(fn); await q.close(); return r; };
  // O39
  { const html = variant('o39', (t) => { Object.assign(t.daily.find((x) => x.date === '2026-09-30'), { gdc_production: '0', cr: '0', mshop_production: '', mr: '0', cram: '8', warm_up: '0', machine_setting: '0' }); });
    const r = await read(html, () => Object.fromEntries(['Overall', 'CR', 'MR', 'CRAM'].map((d) => [d, (document.querySelector(`[data-draw="lastPct"][data-dept="${d}"]`) || {}).textContent])));
    out.O39 = r; out.O39.ok = /^29 Sep: \d+\.\d\d% · 30 Sep: 8 CRAM, machining count missing$/.test(r.CRAM || '') && !/count missing/.test(r.Overall || '')   // 30 Sep casting is a confirmed 0: no casting count is missing
      && !/count missing/.test(r.MR || '') && !/count missing/.test(r.CR || ''); }
  // O40
  // the register's machining count is blank on 2 Sep and the stage sheets record no machining that day either (one model's month total is
  // lowered by that day's count), so the recorded quantities agree and only 2 Sep is unconfirmed
  { const html = variant('o40', (t) => { const r = t.daily.find((x) => x.date === '2026-09-02'), n = +r.mshop_production; r.mshop_production = '';
      const m = t.model_stage.find((x) => x.stage === 'Machining (MR)' && +x.processed > n); m.processed = String(+m.processed - n); });
    const r = await read(html, async () => { const tab = [...document.querySelectorAll('[role=tab]')].find((x) => x.textContent.trim() === 'Data & KPIs'); if (tab) tab.click(); await new Promise((z) => setTimeout(z, 800));
      return [...document.querySelectorAll('[data-draw="reconRows"] tr')].map((tr) => tr.textContent).filter((x) => /machining/i.test(x)); });
    out.O40 = { rows: r }; out.O40.ok = r.some((x) => /^Net machining/.test(x) && /Unconfirmed/.test(x) && /recorded quantities match; 2 Sep machining count unconfirmed/.test(x)) && !r.some((x) => /^Net machining/.test(x) && /agrees|Matches/.test(x)); }
  out.ok = { O39: !!out.O39.ok, O40: !!out.O40.ok }; out.all = Object.values(out.ok).every(Boolean) && !out.errs.length;
  console.log(JSON.stringify(out, null, 1)); await b.close(); })();
