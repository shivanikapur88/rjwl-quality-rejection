// Upload sheets acceptance, Astra seventeenth recheck (page version 16): revision in the column name (empty tables), lease required,
// month re-read under the lease. Built on upaccept16's shared store.
// (was: Astra sixteenth recheck (page version 15): one editor publishes at a time (lease), a lost lease never rolls
// back another editor's publication, readers flag mixed publications, a missing published file fails, an unverifiable one is named,
// another month needs its own confirmation, a populated column without a heading is refused, and the setting rule's exact-match days.
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const { execFileSync } = require('child_process');
const [,, url, good, dir, srcDir, workDir] = process.argv;
const IDS = ['daily', 'model_stage', 'model_defect', 'model_daily', 'rework_daily'];
(async () => {
  const b = await chromium.launch(); const out = {}; const errs = [];
  // ---- one store shared by every page of a context (node side) ----
  const newStore = () => { const st = { db: {}, blobs: {}, leases: {}, now: Date.now(), holds: {}, fetchMode: 'ok', n: 0 };
    for (const id of IDS) st.db['datasets/' + id] = { source: { kind: 'file', url: '/_blob/published-' + id, name: id + '.csv', format: 'csv' }, description: 'published ' + id };
    return st; };
  const context = async (st, { noLease = false } = {}) => {
    const ctx = await b.newContext({ viewport: { width: 1280, height: 900 } });
    await ctx.exposeBinding('__store', async (_src, op, a, c, d) => {
      if (op === 'get') return JSON.parse(JSON.stringify(st.db[a] || null));
      if (op === 'update') { const h = st.holds[a]; if (h && h.who === c) { delete st.holds[a]; await h.wait; } st.db[a] = Object.assign({}, st.db[a], JSON.parse(d)); return true; }
      if (op === 'acquire') { const l = st.leases[a]; if (l && l.holder !== c && l.exp > st.now) return { acquired: false, expiresAt: new Date(l.exp).toISOString() };
        st.leases[a] = { holder: c, exp: st.now + (d || 30000) }; return { acquired: true, version: 1 }; }
      if (op === 'upload') { const id = 'up' + (st.n++); st.blobs[id] = a; return { id, url: '/_blob/' + id, sizeBytes: Buffer.byteLength(a) }; }
      if (op === 'fetch') { if (st.fetchMode === 'throw') return { throw: true }; if (st.fetchMode === '404') return { status: 404, text: '' };
        return st.blobs[a] == null ? { status: 404, text: '' } : { status: 200, text: st.blobs[a] }; }
    });
    await ctx.addInitScript((noLease) => {
      const who = Math.random().toString(36).slice(2); window.__who = who;
      const realFetch = window.fetch.bind(window);
      window.fetch = async (u, o) => { const m = String(u).match(/\/_blob\/(up\d+)$/); if (!m) return realFetch(u, o); const r = await window.__store('fetch', m[1]);
        if (r.throw) throw new TypeError('blocked'); return new Response(r.text, { status: r.status }); };
      window.claude = { use: async (name) => name === 'assets' ? { upload: async (blob) => window.__store('upload', await blob.text()) }
        : name === 'db' ? { doc: (path) => ({ get: async () => { const d = await window.__store('get', path); return { exists: !!d, data: () => d }; },
            update: async (d) => window.__store('update', path, who, JSON.stringify(d)),
            ...(noLease ? {} : { acquire: async (o) => window.__store('acquire', path, o.holder, o.ttlMs) }) }) }
        : name === 'user' ? { canEdit: async () => true } : null };
    }, noLease);
    return ctx;
  };
  const open = async (ctx, pageUrl = url) => { const p = await ctx.newPage(); p.on('pageerror', (e) => errs.push(e.message)); await p.goto(pageUrl); await p.waitForTimeout(800); return p; };
  const read = async (p, file) => { await p.evaluate(() => { RJUP.phase = 'reading'; }); await p.setInputFiles('#upload-file', file); await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 180000 });
    const r = await p.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error })); if (r.phase === 'differs') await p.check('#upload-accept-diff'); return r; };
  const settle = (p) => p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase), null, { timeout: 60000 });
  const revs = (st) => IDS.map((id) => { const u = st.db['datasets/' + id].source.url.replace('/_blob/', ''); const t = st.blobs[u]; if (!t) return u;
    const [h] = t.split('\n'); const c = h.split(',').find((x) => x.startsWith('pub_')); return c ? c.slice(4) : 'none'; });
  const byOf = (st) => IDS.map((id) => (st.db['datasets/' + id].updated || {}).by || 'old');


  const switched = (st) => IDS.filter((id) => !st.db['datasets/' + id].source.url.includes('published')).length;
  const state = (p) => p.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error, monthBox: !!document.querySelector('#upload-accept-month'), otherMonth: RJUP.result && RJUP.result.otherMonth }));
  const setPeriod = (p, mode) => p.evaluate((mode) => { window.__per = window.__per || dash.data; const o = window.__per;
    dash.data = (id) => id !== 'period' || mode === 'real' ? o(id) : mode === 'error' ? { status: 'error', data: [] } : { status: 'ok', data: [{ first: mode + '-01', last: mode + '-28' }] }; }, mode);

  // AN: the store offers no lease: Replace refuses and nothing switches.
  let st = newStore(); let ctx = await context(st, { noLease: true }); let A = await open(ctx);
  await A.click('#upload-sheets'); await read(A, good); await A.click('#upload-apply'); await settle(A);
  out.AN_noLease = { ...(await state(A)), switched: switched(st) }; await ctx.close();

  // AO: the dashboard's month changes between the preview and Replace (read under the lease): refused, confirmation shown; ticked: published.
  st = newStore(); ctx = await context(st); A = await open(ctx); await A.click('#upload-sheets'); await read(A, good);
  const pre = await state(A); await setPeriod(A, '2026-10'); await A.click('#upload-apply'); await settle(A);
  const first = { ...(await state(A)), switched: switched(st) };
  await A.check('#upload-accept-month'); await A.click('#upload-apply'); await settle(A);
  out.AO_monthChanged = { preview: pre, first, afterConfirm: { ...(await state(A)), switched: switched(st) } }; await ctx.close();

  // AO2: the month cannot be read when Replace runs: refused until confirmed. AO3: unreadable at the preview: confirmation needed there.
  st = newStore(); ctx = await context(st); A = await open(ctx); await A.click('#upload-sheets'); await read(A, good);
  await setPeriod(A, 'error'); await A.click('#upload-apply'); await settle(A); const f2 = { ...(await state(A)), switched: switched(st) };
  await A.check('#upload-accept-month'); await A.click('#upload-apply'); await settle(A);
  out.AO2_monthUnreadableAtReplace = { first: f2, afterConfirm: { ...(await state(A)), switched: switched(st) } }; await ctx.close();
  st = newStore(); ctx = await context(st); A = await open(ctx); await setPeriod(A, 'error'); await A.click('#upload-sheets'); await read(A, good);
  out.AO3_monthUnreadableAtPreview = { ...(await state(A)), applyDisabled: await A.isDisabled('#upload-apply') };
  await A.check('#upload-accept-month'); out.AO3_monthUnreadableAtPreview.applyDisabledAfterTick = await A.isDisabled('#upload-apply'); await ctx.close();

  // AP: the published revision travels in the column NAME and in the source record (updated.pub); a published table has the column.
  st = newStore(); ctx = await context(st); A = await open(ctx); await A.click('#upload-sheets'); await read(A, good); await A.click('#upload-apply'); await settle(A);
  out.AP_revision = { phase: await A.evaluate(() => RJUP.phase), fileRevs: [...new Set(revs(st))], metaRevs: [...new Set(IDS.map((id) => (st.db['datasets/' + id].updated || {}).pub))] };
  out.AP_revision.same = out.AP_revision.fileRevs.length === 1 && out.AP_revision.fileRevs[0] === out.AP_revision.metaRevs[0]; await ctx.close();

  // AM: readers with an EMPTY table: the revision is in its header, so a mixed publication is still flagged; one publication is not.
  // AM3: the runtime gives no column names for the empty table, but the source records disagree: flagged from updated.pub.
  const build = (revOf, emptyId) => { fs.rmSync(workDir, { recursive: true, force: true }); fs.mkdirSync(workDir, { recursive: true });
    for (const f of fs.readdirSync(srcDir)) if (f.endsWith('.csv')) fs.copyFileSync(path.join(srcDir, f), path.join(workDir, f));
    for (const [i, id] of IDS.entries()) { const t = fs.readFileSync(path.join(srcDir, id + '.csv'), 'utf8').replace(/\r/g, '').trim().split('\n'); const r = revOf(i);
      const rows = id === emptyId ? [] : t.slice(1).map((l) => l + ',' + r); fs.writeFileSync(path.join(workDir, id + '.csv'), [t[0] + ',pub_' + r, ...rows].join('\n') + '\n'); }
    fs.copyFileSync(path.join(srcDir, 'index.html'), path.join(workDir, 'index.html'));
    execFileSync('python3', ['-I', path.join(__dirname, 'build.py'), workDir, path.join(__dirname, 'reopen17.html')]); };
  const banner = (p) => p.evaluate(() => { const w = document.querySelector('.rj-pubwarn'); return { shown: w.classList.contains('on') && getComputedStyle(w).display !== 'none', text: w.textContent }; });
  for (const [k, revOf, meta, noCols] of [['AM_emptyMixedFlagged', (i) => (i === 4 ? 'revB' : 'revA'), null, false], ['AM2_emptyOneNotFlagged', () => 'revA', null, false],
    ['AM3_noColumnsMetaMixedFlagged', () => 'revA', (i) => (i === 4 ? 'revB' : 'revA'), true], ['AM4_noColumnsMetaSameNotFlagged', () => 'revA', () => 'revA', true]]) {
    build(revOf, 'rework_daily'); st = newStore(); if (meta) IDS.forEach((id, i) => { st.db['datasets/' + id].updated = { pub: meta(i) }; });
    ctx = await context(st); A = await open(ctx, 'file://' + path.join(__dirname, 'reopen17.html'));
    if (noCols) { await A.evaluate(() => { const o = dash.data; dash.data = (id) => { const d = o(id); if (id === 'rework_daily') { const c = { ...d }; delete c.columns; return c; } return d; }; dash.refresh ? dash.refresh() : null; });
      await A.evaluate(() => { const el = document.querySelector('.rj-pubwarn'); const f = window.__drawers && window.__drawers.pubCheck; if (f) f(el); }); }
    await A.waitForTimeout(400); out[k] = await banner(A);
    if (k === 'AM_emptyMixedFlagged') await A.screenshot({ path: path.join(workDir, 'empty-table-mixed.png') });
    await ctx.close();
  }
  out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
