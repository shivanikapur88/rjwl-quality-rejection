// Dashboard v21: Upload sheets → Replace against a mock store, on a SYNTHETIC workbook only.
// R0 the reader rebuilds the synthetic tables exactly (six tables, defect_daily included) and its checks name the built-in differences.
// R1 a normal publication: six tables switched, defect_daily created with its title, records and title read back, the read-back recorded
//    (dash/publication complete), readers see "read back and match".
// R2 the store drops updated.pub; R3 it truncates the accepted-difference text; R3b it drops the revision AND the text:
//    Replace is NOT verified, every table is put back, and the table it created (defect_daily) is removed again.
// R4 the title write is lost: published but not verified; the record says so and readers see the banner.
// R5 the published files cannot be fetched: not verified (files), recorded; readers see the banner.
// R6 no lease in the store: refused, nothing changes.
// R7 readers with no record: "no read-back on record".
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const { execFileSync } = require('child_process');
const [,, pageUrl, workbook, synDir] = process.argv;
const OLD = ['daily', 'model_stage', 'model_defect', 'model_daily', 'rework_daily'];
const ALL = [...OLD, 'defect_daily'];
(async () => {
  const b = await chromium.launch(); const out = {}; const errs = [];
  const newStore = () => { const st = { db: { 'dash/meta': { title: 'Rejection Analysis' } }, blobs: {}, leases: {}, now: Date.now(), n: 0, mode: {} };
    for (const id of OLD) st.db['datasets/' + id] = { title: id, source: { kind: 'file', url: '/_blob/published-' + id, name: id + '.csv', format: 'csv' }, description: 'published ' + id, updated: { by: 'old' } };
    return st; };
  const context = async (st, { noLease = false } = {}) => {
    const ctx = await b.newContext({ viewport: { width: 1280, height: 900 } });
    await ctx.exposeBinding('__store', async (_src, op, a, c, d) => {
      const m = st.mode;
      if (op === 'get') return JSON.parse(JSON.stringify(st.db[a] || null));
      if (op === 'update' || op === 'set') { let v = JSON.parse(d);
        if (a.startsWith('datasets/')) { if (m.dropPub && v.updated) { v = { ...v, updated: { ...v.updated } }; delete v.updated.pub; }
          if (m.cutText && v.description) v = { ...v, description: v.description.split(' Published with')[0] }; }
        if (a === 'dash/meta' && m.loseTitle) return true;
        st.db[a] = op === 'set' ? v : Object.assign({}, st.db[a], v); return true; }
      if (op === 'delete') { delete st.db[a]; return true; }
      if (op === 'acquire') { const l = st.leases[a]; if (l && l.holder !== c && l.exp > st.now) return { acquired: false }; st.leases[a] = { holder: c, exp: st.now + (d || 30000) }; return { acquired: true }; }
      if (op === 'upload') { const id = 'up' + (st.n++); st.blobs[id] = a; return { id, url: '/_blob/' + id, sizeBytes: Buffer.byteLength(a) }; }
      if (op === 'fetch') { if (m.fetchThrow) return { throw: true }; return st.blobs[a] == null ? { status: 404, text: '' } : { status: 200, text: st.blobs[a] }; }
    });
    await ctx.addInitScript((noLease) => {
      const realFetch = window.fetch.bind(window);
      window.fetch = async (u, o) => { const mm = String(u).match(/\/_blob\/(up\d+)$/); if (!mm) return realFetch(u, o); const r = await window.__store('fetch', mm[1]);
        if (r.throw) throw new TypeError('blocked'); return new Response(r.text, { status: r.status }); };
      window.claude = { use: async (name) => name === 'assets' ? { upload: async (blob) => window.__store('upload', await blob.text()) }
        : name === 'db' ? { doc: (p) => ({ get: async () => { const d = await window.__store('get', p); return { exists: !!d, data: () => d }; },
            update: async (d) => window.__store('update', p, 'me', JSON.stringify(d)), set: async (d) => window.__store('set', p, 'me', JSON.stringify(d)), delete: async () => window.__store('delete', p),
            ...(noLease ? {} : { acquire: async (o) => window.__store('acquire', p, o.holder, o.ttlMs) }) }) }
        : name === 'user' ? { canEdit: async () => true } : null };
    }, noLease);
    return ctx; };
  const open = async (ctx) => { const p = await ctx.newPage(); p.on('pageerror', (e) => errs.push(e.message)); await p.goto(pageUrl); await p.waitForTimeout(700); return p; };
  const read = async (p) => { await p.click('#upload-sheets'); await p.setInputFiles('#upload-file', workbook);
    await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 60000 });
    const r = await p.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error, checks: (RJUP.checkResults || []).map((c) => ({ check: c.check, ok: c.ok, note: c.note })) }));
    if (r.phase === 'differs') await p.check('#upload-accept-diff'); if (await p.$('#upload-accept-month')) await p.check('#upload-accept-month'); return r; };
  const replace = async (p) => { await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase), null, { timeout: 60000 });
    return p.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error, verified: RJUP.verified, check: RJUP.check, message: (document.querySelector('[data-draw="uploadStatus"]') || {}).textContent.slice(-260) })); };
  const pointing = (st) => ALL.filter((id) => st.db['datasets/' + id] && /\/_blob\/up\d+$/.test(st.db['datasets/' + id].source.url));

  // R0: the reader on the synthetic workbook equals the synthetic tables
  let st = newStore(); let ctx = await context(st); let A = await open(ctx); const r0 = await read(A);
  const tables = await A.evaluate(() => Object.fromEntries(Object.keys(RJUP.COLS).map((id) => [id, RJUP.csv(RJUP.result[id], RJUP.COLS[id])])));
  const norm = (t) => t.replace(/\r/g, '').trim().split('\n').map((l) => l.split(',').map((v) => (/^\d+(\.0+)?$/.test(v) ? String(+v) : v)).join(',')).sort().join('\n');
  out.R0_reader = { phase: r0.phase, error: r0.error, tablesEqual: Object.fromEntries(Object.keys(tables).filter((id) => id !== 'model_stage').map((id) => [id, norm(tables[id]) === norm(fs.readFileSync(path.join(synDir, id + '.csv'), 'utf8'))])),
    checks: r0.checks.filter((c) => !c.ok).map((c) => c.check + ' — ' + c.note) };
  // R1: normal publication
  const r1 = await replace(A);
  const pub = st.db['dash/publication'] || null, dd = st.db['datasets/defect_daily'] || null;
  out.R1_publish = { ...r1, switched: pointing(st), defectDailyTitle: dd && dd.title, oneRevision: new Set(ALL.map((id) => (st.db['datasets/' + id].updated || {}).pub)).size === 1,
    record: pub && { complete: pub.complete, files: pub.files_read_back, of: pub.tables_count, title: pub.title_read_back, differing: pub.differing } };
  await ctx.close();
  // R2 / R3 / R3b: incomplete metadata is never "verified"; every table is put back; the created table is removed
  for (const [k, mode] of [['R2_dropRevision', { dropPub: true }], ['R3_cutDifferenceText', { cutText: true }], ['R3b_dropBoth', { dropPub: true, cutText: true }]]) {
    st = newStore(); st.mode = mode; ctx = await context(st); A = await open(ctx); await read(A); const r = await replace(A);
    out[k] = { phase: r.phase, verified: r.verified, error: r.error, switchedAfter: pointing(st), defectDailyLeft: !!st.db['datasets/defect_daily'], record: !!st.db['dash/publication'] }; await ctx.close(); }
  // R4 / R5: published, not verified, recorded; the banner shows for readers
  for (const [k, mode] of [['R4_titleLost', { loseTitle: true }], ['R5_filesUnreadable', { fetchThrow: true }]]) {
    st = newStore(); st.mode = mode; st.db['dash/meta'].title = 'Quality dashboard'; ctx = await context(st); A = await open(ctx); await read(A); const r = await replace(A); const rec = st.db['dash/publication'];
    out[k] = { phase: r.phase, verified: r.verified, check: r.check, message: r.message, record: rec && { complete: rec.complete, files: rec.files_read_back, title: rec.title_read_back } }; await ctx.close(); }
  // R6: no lease
  st = newStore(); ctx = await context(st, { noLease: true }); A = await open(ctx); await read(A); const r6 = await replace(A);
  out.R6_noLease = { phase: r6.phase, error: r6.error, switched: pointing(st) }; await ctx.close();
  // R7: readers. Tables carrying publication "revX" (column pub_revX), with a recorded read-back that is incomplete / complete / absent.
  const work = path.join(__dirname, 'v21_pubwork'); fs.mkdirSync(work, { recursive: true });
  for (const f of fs.readdirSync(synDir)) if (f.endsWith('.csv') || f === 'index.html') fs.copyFileSync(path.join(synDir, f), path.join(work, f));
  for (const id of ALL) { const t = fs.readFileSync(path.join(synDir, id + '.csv'), 'utf8').replace(/\r/g, '').trim().split('\n');
    fs.writeFileSync(path.join(work, id + '.csv'), [t[0] + ',pub_revX', ...t.slice(1).map((l) => l + ',revX')].join('\n') + '\n'); }
  execFileSync('python3', ['-I', path.join(__dirname, 'build.py'), work, path.join(__dirname, 'v21_pub.html')]);
  for (const [k, rec] of [['R7a_recordIncomplete', { pub: 'revX', at: '2026-10-01T06:00:00Z', period: '1–30 September 2026', tables_count: 6, files_read_back: 2, title_read_back: true, complete: false, differing: [] }],
    ['R7b_noRecord', null], ['R7c_recordComplete', { pub: 'revX', at: '2026-10-01T06:00:00Z', period: '1–30 September 2026', tables_count: 6, files_read_back: 6, title_read_back: true, complete: true, differing: ['MR rejects'] }],
    ['R7d_recordForAnotherPublication', { pub: 'revY', at: '2026-10-01T06:00:00Z', period: '1–30 September 2026', tables_count: 6, files_read_back: 6, title_read_back: true, complete: true, differing: [] }]]) {
    st = newStore(); if (rec) st.db['dash/publication'] = rec; for (const id of ALL) st.db['datasets/' + id] = { source: { url: '/_blob/x' }, updated: { pub: 'revX' } };
    ctx = await context(st); const p = await ctx.newPage(); p.on('pageerror', (e) => errs.push(e.message)); await p.goto('file://' + path.join(__dirname, 'v21_pub.html')); await p.waitForTimeout(700);
    const banner = await p.evaluate(() => { const w = document.querySelector('.rj-pubwarn'); return w.classList.contains('on') ? w.textContent : ''; });
    await p.click('.rj-tab[data-tab="data"]'); await p.waitForTimeout(500);
    out[k] = { banner, dataTab: await p.evaluate(() => document.querySelector('[data-draw="pubVerify"]').textContent) }; await ctx.close(); }
  out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
