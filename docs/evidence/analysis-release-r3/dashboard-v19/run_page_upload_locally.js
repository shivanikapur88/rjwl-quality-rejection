// Runs the dashboard page's OWN workbook reader (Upload sheets) on a workbook in a local preview with a capturing store.
// Phase 1 (preview): period, checks and differences. Phase 2 (only with --apply): Replace, capturing the five tables and records.
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path');
const [,, url, workbook, outDir, mode] = process.argv;
const IDS = ['daily', 'model_stage', 'model_defect', 'model_daily', 'rework_daily'];
(async () => {
  const b = await chromium.launch(); const errs = [];
  const st = { db: {}, blobs: {}, n: 0 };
  for (const id of IDS) { st.db['datasets/' + id] = JSON.parse(fs.readFileSync(path.join(outDir, '..', 'live', 'datasets', id + '.json'), 'utf8')); }
  const ctx = await b.newContext({ viewport: { width: 1280, height: 900 } });
  await ctx.exposeBinding('__store', async (_s, op, a, c, d) => {
    if (op === 'get') return JSON.parse(JSON.stringify(st.db[a] || null));
    if (op === 'update') { st.db[a] = Object.assign({}, st.db[a], JSON.parse(d)); (st.updates = st.updates || []).push([a, JSON.parse(d)]); return true; }
    if (op === 'acquire') return { acquired: true, version: 1 };
    if (op === 'upload') { const id = 'up' + (st.n++); st.blobs[id] = a; return { id, url: '/_blob/' + id, sizeBytes: Buffer.byteLength(a) }; }
    if (op === 'fetch') return st.blobs[a] == null ? { status: 404, text: '' } : { status: 200, text: st.blobs[a] };
  });
  await ctx.addInitScript(() => {
    const who = 'local'; const realFetch = window.fetch.bind(window);
    window.fetch = async (u, o) => { const m = String(u).match(/\/_blob\/(up\d+)$/); if (!m) return realFetch(u, o); const r = await window.__store('fetch', m[1]); return new Response(r.text, { status: r.status }); };
    window.claude = { use: async (name) => name === 'assets' ? { upload: async (blob) => window.__store('upload', await blob.text()) }
      : name === 'db' ? { doc: (p) => ({ get: async () => { const d = await window.__store('get', p); return { exists: !!d, data: () => d }; },
          update: async (d) => window.__store('update', p, who, JSON.stringify(d)), acquire: async (o) => window.__store('acquire', p, o.holder, o.ttlMs) }) }
      : name === 'user' ? { canEdit: async () => true } : null };
  });
  const p = await ctx.newPage(); p.on('pageerror', (e) => errs.push(e.message)); await p.goto(url); await p.waitForTimeout(800);
  await p.click('#upload-sheets'); await p.evaluate(() => { RJUP.phase = 'reading'; }); await p.setInputFiles('#upload-file', workbook);
  await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 180000 });
  const pre = await p.evaluate(() => JSON.parse(JSON.stringify({ phase: RJUP.phase, error: RJUP.error, checks: RJUP.checkResults, result: RJUP.result && { period: RJUP.result.period, otherMonth: RJUP.result.otherMonth, days: RJUP.result.days, month: RJUP.result.month, issues: RJUP.result.issues, warnings: RJUP.result.warnings } })));
  const status = await p.evaluate(() => document.querySelector('[data-draw="uploadStatus"]')?.innerText || '');
  fs.writeFileSync(path.join(outDir, 'preview.json'), JSON.stringify({ pre, status, errs }, null, 1));
  if (mode === '--apply' && pre.phase !== 'error') {
    if (pre.phase === 'differs') await p.check('#upload-accept-diff');
    if (await p.$('#upload-accept-month')) await p.check('#upload-accept-month');
    await p.click('#upload-apply');
    await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase), null, { timeout: 180000 });
    const done = await p.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error, period: RJUP.period, verified: RJUP.verified }));
    for (const id of IDS) { const u = st.db['datasets/' + id].source.url.replace('/_blob/', ''); fs.writeFileSync(path.join(outDir, id + '.csv'), st.blobs[u] || ''); }
    fs.writeFileSync(path.join(outDir, 'records.json'), JSON.stringify(Object.fromEntries(IDS.map((id) => [id, st.db['datasets/' + id]])), null, 1));
    fs.writeFileSync(path.join(outDir, 'meta_updates.json'), JSON.stringify((st.updates || []).filter(([a]) => !a.startsWith('datasets/')), null, 1));
    fs.writeFileSync(path.join(outDir, 'apply.json'), JSON.stringify({ done, errs }, null, 1));
  }
  console.log(JSON.stringify({ phase: pre.phase, error: pre.error, errs: errs.length })); await b.close();
})().catch((e) => { console.error(e); process.exit(2); });
