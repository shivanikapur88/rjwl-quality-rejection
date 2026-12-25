// Stage B3 (link to the morning dashboard): a register DPR export goes through the dashboard's OWN "Upload sheets" unchanged.
// SYNTHETIC only: the workbook is the register's export of synthetic entries; the dashboard page is the v39 synthetic build; the
// claude.ai store is a mock in this browser (nothing is published anywhere).
// Usage: node dashboard_upload.js <dashboard page.html> <register export.xlsx> <expected.json> [--expect-refusal] > result.json
// expected.json: { "days": { "2031-05-01": { "gdc": 160, "cr": 9, ... } } } — the register's own figures for the exported days.
// Checks: the workbook is read without an error; the dashboard's reconciliation does not report a difference; the daily table carries
// the register's figures; the publish through the dialog completes and every table is written.
const { chromium } = require('playwright');
const fs = require('fs');
const [,, pageFile, wb, expFile, mode] = process.argv;
// R128 (WS5): a layout the dashboard does not read is refused here, before its page is opened. With --expect-refusal the page is asked
// as well, to show that it does not take the file either; nothing is published in that mode.
const { layout, why } = require('./dpr_layout.js').layoutOf(fs.readFileSync(wb)), asked = mode === '--expect-refusal';
if (layout !== 'earlier' && !asked) { console.log(JSON.stringify({ all: false, refused: true, layout, why, error: 'Not for the morning dashboard: it reads the earlier layout only. Nothing was uploaded.' }, null, 1)); process.exit(1); }
const expected = JSON.parse(fs.readFileSync(expFile, 'utf8'));
const ALL = ['daily', 'model_stage', 'model_defect', 'model_daily', 'rework_daily', 'defect_daily'];
(async () => {
  const b = await chromium.launch(); const out = { errs: [], ok: {} };
  const st = { db: { 'dash/meta': { title: 'Rejection Analysis' } }, blobs: {}, leases: {}, now: Date.now(), n: 0 };
  const ctx = await b.newContext({ viewport: { width: 1280, height: 900 } });
  await ctx.exposeBinding('__store', async (_s, op, a, c, d) => {
    if (op === 'get') return JSON.parse(JSON.stringify(st.db[a] || null));
    if (op === 'update' || op === 'set') { const v = JSON.parse(d); st.db[a] = op === 'set' ? v : Object.assign({}, st.db[a], v); return true; }
    if (op === 'delete') { delete st.db[a]; return true; }
    if (op === 'acquire') { const l = st.leases[a]; if (l && l.holder !== c && l.exp > st.now) return { acquired: false }; st.leases[a] = { holder: c, exp: st.now + (d || 30000) }; return { acquired: true }; }
    if (op === 'upload') { const id = 'up' + (st.n++); st.blobs[id] = a; return { id, url: '/_blob/' + id, sizeBytes: Buffer.byteLength(a) }; }
    if (op === 'fetch') return st.blobs[a] == null ? { status: 404, text: '' } : { status: 200, text: st.blobs[a] };
  });
  await ctx.addInitScript(() => {
    window.__who = { edit: true, id: 'u1' }; const realFetch = window.fetch.bind(window);
    window.fetch = async (u, o) => { const mm = String(u).match(/\/_blob\/(up\d+)$/); if (!mm) return realFetch(u, o); const r = await window.__store('fetch', mm[1]); return new Response(r.text, { status: r.status }); };
    window.claude = { use: async (name) => name === 'assets' ? { upload: async (blob) => window.__store('upload', await blob.text()) }
      : name === 'db' ? { doc: (p) => ({ get: async () => { const d = await window.__store('get', p); return { exists: !!d, data: () => d }; },
          update: async (d) => window.__store('update', p, 'me', JSON.stringify(d)), set: async (d) => window.__store('set', p, 'me', JSON.stringify(d)), delete: async () => window.__store('delete', p),
          acquire: async (o) => window.__store('acquire', p, o.holder, o.ttlMs) }) }
      : name === 'user' ? { canEdit: async () => true, id: async () => 'u1' } : null };
  });
  const p = await ctx.newPage(); p.on('pageerror', (e) => out.errs.push(e.message));
  await p.goto(require('node:url').pathToFileURL(require('node:path').resolve(pageFile)).href); await p.waitForTimeout(800);
  await p.click('#upload-sheets');
  await p.setInputFiles('#upload-file', wb);
  await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 60000 }); await p.waitForTimeout(300);
  const read = await p.evaluate(() => {
    const st = document.querySelector('[data-draw="uploadStatus"]'), r = RJUP.result;
    return { phase: RJUP.phase, error: RJUP.error ? String(RJUP.error) : null, status: st ? st.textContent.replace(/\s+/g, ' ').trim() : '',
      checks: [...document.querySelectorAll('.rj-up-checks li')].map((l) => l.textContent.replace(/\s+/g, ' ').trim()),
      tables: r ? Object.fromEntries(Object.entries(r).filter(([, v]) => Array.isArray(v)).map(([k, v]) => [k, v.length])) : null,
      overall: [...document.querySelectorAll('.rj-up-grid div')].find(d => d.querySelector('span')?.textContent === 'Overall')?.querySelector('b')?.textContent,
      defects: r?.model_defect, rework: r?.rework_daily, daily: r?.daily };
  });
  out.read = { phase: read.phase, error: read.error, status: read.status.slice(0, 800), checks: read.checks, tables: read.tables };
  if (asked) { out.layout = layout; out.ok = { refused_by_the_dashboard: read.phase === 'error' && layout !== 'earlier', nothing_written: Object.keys(st.db).every(k => !k.startsWith('datasets/')) && st.n === 0 };
    out.all = Object.values(out.ok).every(Boolean); console.log(JSON.stringify(out, null, 1)); await b.close(); process.exit(out.all ? 0 : 1); }
  out.ok.read_without_error = read.phase === 'checked';
  // the daily table carries the register's figures for every exported day
  const mism = [];
  for (const [date, fig] of Object.entries(expected.days)) {
    const row = (read.daily || []).find((r) => String(r.date).slice(0, 10) === date);
    if (!row) { mism.push(date + ': no daily row'); continue; }
    for (const [k, v] of Object.entries(fig)) if (row[k] == null || row[k] === '' || Number(row[k]) !== v) mism.push(`${date} ${k}: dashboard ${row[k]} vs register ${v}`);
  }
  out.daily_rows = (read.daily || []).length; out.daily_sample = (read.daily || []).slice(0, 2); out.mismatches = mism;
  out.ok.daily_figures_match_register = mism.length === 0 && (read.daily || []).length > 0;
  if (expected.wheel) {
    const rows = (read.defects || []).filter(r => Number(r.qty) > 0);
    const welds = (read.rework || []).filter(r => Number(r.qty) > 0);
    const stage = expected.wheel.stage;
    out.wheel = { overall: read.overall, positiveDefects: rows, positiveRework: welds };
    out.ok.wheel_defect = stage ? rows.length === 1 && rows[0].stage === stage && rows[0].model === 'SYN-MODEL-A'
      && rows[0].defect === 'SYN-CRAM-A' && Number(rows[0].qty) === 1 : rows.length === 0;
    out.ok.two_operations = welds.length === 1 && welds[0].date === '2031-05-01' && welds[0].stage === 'PT'
      && /welding/i.test(welds[0].category) && Number(welds[0].qty) === 2;
    out.ok.wheel_overall = read.overall === expected.wheel.overall;
  }
  // publish through the dialog (to the mock store) and confirm every table was written
  if (read.phase === 'checked') {
    const ap = await p.$('#upload-accept-month'); if (ap) await p.check('#upload-accept-month');
    await p.click('#upload-apply');
    await p.waitForFunction(() => ['done', 'superseded', 'partial', 'failed'].includes(RJUP.phase), null, { timeout: 60000 }); await p.waitForTimeout(400);
    out.publish = await p.evaluate(() => ({ phase: RJUP.phase }));
    out.datasets = Object.keys(st.db).filter((k) => k.startsWith('datasets/')).sort();
    if (expected.wheel) {
      const source = st.db['datasets/defect_daily']?.source?.url;
      const csv = source && st.blobs[source.split('/').pop()];
      if (typeof csv !== 'string') throw Error('Published defect_daily file missing');
      const rows = await p.evaluate(text => window.d3.csvParse(text).map(({ date, stage, model, defect, qty }) =>
        ({ date, stage, model, defect, qty: Number(qty) })), csv);
      const expectedRows = expected.wheel.stage ? [{ date: expected.wheel.date, stage: expected.wheel.stage,
        model: 'SYN-MODEL-A', defect: 'SYN-CRAM-A', qty: 1 }] : [];
      out.wheel.publishedDefects = rows.filter(row => row.qty > 0);
      out.ok.published_defect_date = rows.every(row => Number.isInteger(row.qty) && row.qty >= 0)
        && JSON.stringify(out.wheel.publishedDefects) === JSON.stringify(expectedRows);
    }
    out.ok.publish_completes = out.publish.phase === 'done' && ALL.every((t) => out.datasets.includes('datasets/' + t));
  } else out.ok.publish_completes = false;
  out.ok.no_page_errors = out.errs.length === 0;
  out.all = Object.values(out.ok).every(Boolean);
  console.log(JSON.stringify(out, null, 1));
  if (!out.all) process.exitCode = 1;
  await b.close();
})();
