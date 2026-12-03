// Upload sheets acceptance, Astra sixteenth recheck (page version 15): one editor publishes at a time (lease), a lost lease never rolls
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
  const context = async (st) => {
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
    await ctx.addInitScript(() => {
      const who = Math.random().toString(36).slice(2); window.__who = who;
      const realFetch = window.fetch.bind(window);
      window.fetch = async (u, o) => { const m = String(u).match(/\/_blob\/(up\d+)$/); if (!m) return realFetch(u, o); const r = await window.__store('fetch', m[1]);
        if (r.throw) throw new TypeError('blocked'); return new Response(r.text, { status: r.status }); };
      window.claude = { use: async (name) => name === 'assets' ? { upload: async (blob) => window.__store('upload', await blob.text()) }
        : name === 'db' ? { doc: (path) => ({ get: async () => { const d = await window.__store('get', path); return { exists: !!d, data: () => d }; },
            update: async (d) => window.__store('update', path, who, JSON.stringify(d)),
            acquire: async (o) => window.__store('acquire', path, o.holder, o.ttlMs) }) }
        : name === 'user' ? { canEdit: async () => true } : null };
    });
    return ctx;
  };
  const open = async (ctx, pageUrl = url) => { const p = await ctx.newPage(); p.on('pageerror', (e) => errs.push(e.message)); await p.goto(pageUrl); await p.waitForTimeout(800); return p; };
  const read = async (p, file) => { await p.evaluate(() => { RJUP.phase = 'reading'; }); await p.setInputFiles('#upload-file', file); await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 180000 });
    const r = await p.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error })); if (r.phase === 'differs') await p.check('#upload-accept-diff'); return r; };
  const settle = (p) => p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase), null, { timeout: 60000 });
  const revs = (st) => IDS.map((id) => { const u = st.db['datasets/' + id].source.url.replace('/_blob/', ''); const t = st.blobs[u]; if (!t) return u;
    const [h] = t.split('\n'); const c = h.split(',').find((x) => x.startsWith('pub_')); return c ? c.slice(4) : 'none'; });
  const byOf = (st) => IDS.map((id) => (st.db['datasets/' + id].updated || {}).by || 'old');

  // AE: editor A holds the publication (paused before its 3rd switch); editor B presses Replace: refused, nothing of B switched.
  let st = newStore(); let ctx = await context(st);
  let A = await open(ctx), B = await open(ctx);
  for (const p of [A, B]) await p.click('#upload-sheets');
  await read(A, good); await read(B, dir + '/single-rework-op.xlsm');
  let release; st.holds['datasets/model_defect'] = { who: await A.evaluate(() => window.__who), wait: new Promise((r) => { release = r; }) };
  await A.click('#upload-apply'); await A.waitForFunction(() => RJUP.step === 5 || RJUP.phase !== 'uploading'); await A.waitForTimeout(500);
  await B.click('#upload-apply'); await settle(B);
  const bResult = await B.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error }));
  release(); await settle(A);
  out.AE_twoEditors = { B: bResult, A: await A.evaluate(() => RJUP.phase), oneRevision: new Set(revs(st)).size === 1, by: [...new Set(byOf(st))] };
  await ctx.close();

  // AF: A's lease expires while it is paused; B publishes all five; A resumes, finds the lease gone, stops, and rolls nothing back.
  st = newStore(); ctx = await context(st); A = await open(ctx); B = await open(ctx);
  for (const p of [A, B]) await p.click('#upload-sheets');
  await read(A, good); await read(B, dir + '/single-rework-op.xlsm');
  st.holds['datasets/model_defect'] = { who: await A.evaluate(() => window.__who), wait: new Promise((r) => { release = r; }) };
  await A.click('#upload-apply'); await A.waitForTimeout(1500);
  st.now += 10 * 60 * 1000;                                                                   // A's lease has expired
  await B.click('#upload-apply'); await settle(B);
  const bDone = await B.evaluate(() => RJUP.phase);
  release(); await settle(A);
  out.AF_lostLease = { B: bDone, A: await A.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error })), oneRevision: new Set(revs(st)).size === 1, by: [...new Set(byOf(st))] };
  await ctx.close();

  // AI: the store reports the published files as missing (404): failed, every source put back.
  st = newStore(); st.fetchMode = '404'; ctx = await context(st); A = await open(ctx); await A.click('#upload-sheets'); await read(A, good);
  await A.click('#upload-apply'); await settle(A);
  out.AI_missingFile = { ...(await A.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error }))), stillPublished: IDS.filter((id) => st.db['datasets/' + id].source.url.includes('published')).length };
  await ctx.close();

  // AJ: the page cannot read the files back at all: done, and the message says the contents were not compared.
  st = newStore(); st.fetchMode = 'throw'; ctx = await context(st); A = await open(ctx); await A.click('#upload-sheets'); await read(A, good);
  await A.click('#upload-apply'); await settle(A);
  out.AJ_unverifiable = await A.evaluate(() => ({ phase: RJUP.phase, verified: RJUP.verified, message: document.querySelector('.rj-up-msg.ok')?.textContent }));
  st.fetchMode = 'ok'; ctx && await ctx.close();

  // AK: a workbook for another month than the dashboard shows: Replace stays off until that is confirmed too.
  st = newStore(); ctx = await context(st); A = await open(ctx); await A.click('#upload-sheets');
  await A.evaluate(() => { const orig = dash.data; dash.data = (id) => (id === 'period' ? { status: 'ok', data: [{ first: '2026-10-01' }] } : orig(id)); });
  await read(A, good);
  const before = await A.isEnabled('#upload-apply'); await A.check('#upload-accept-month'); const after = await A.isEnabled('#upload-apply');
  out.AK_otherMonth = { otherMonth: await A.evaluate(() => RJUP.result.otherMonth), enabledBefore: before, enabledAfterTick: after, text: await A.evaluate(() => [...document.querySelectorAll('.rj-up-msg.bad')].map((e) => e.textContent).find((t) => /This workbook is for/.test(t))) };
  await ctx.close();

  // AL: a populated MR column without a heading: refused, naming a cell (all twelve checks would otherwise pass).
  st = newStore(); ctx = await context(st); A = await open(ctx); await A.click('#upload-sheets');
  out.AL_blankHeading = await read(A, dir + '/blank-mr-heading.xlsm'); await ctx.close();

  // AG: the setting rule classifies exact matches only (synthetic days).
  ctx = await context(newStore()); A = await open(ctx);
  out.AG_settingRule = await A.evaluate(() => { const md = [{ date: '2026-11-01', stage: 'GDC (CR)', rejected: 2 }, { date: '2026-11-02', stage: 'GDC (CR)', rejected: 2 }, { date: '2026-11-03', stage: 'GDC (CR)', rejected: 2 }, { date: '2026-11-04', stage: 'GDC (CR)', rejected: 2 }];
    const d = (date, cr) => ({ date, warm_up: 0, machine_setting: 4, cr });
    return window.RJCRRULE([d('2026-11-01', 6), d('2026-11-02', 2), d('2026-11-03', 4), d('2026-11-04', 5)], md).map((r) => ({ date: r.date, register: r.cr_register, cr: r.cr, added: r.setting_added, unresolved: r.setting_unresolved })); });
  await ctx.close();

  // AH: readers: tables from two publications are flagged; one publication is not.
  for (const [k, mixed] of [['AH_mixedFlagged', true], ['AH_oneNotFlagged', false]]) {
    fs.rmSync(workDir, { recursive: true, force: true }); fs.mkdirSync(workDir, { recursive: true });
    for (const f of fs.readdirSync(srcDir)) if (f.endsWith('.csv')) fs.copyFileSync(path.join(srcDir, f), path.join(workDir, f));
    for (const [i, id] of IDS.entries()) { const t = fs.readFileSync(path.join(srcDir, id + '.csv'), 'utf8').replace(/\r/g, '').trim().split('\n');
      fs.writeFileSync(path.join(workDir, id + '.csv'), [t[0] + ',pub_' + (mixed && i < 2 ? 'revB' : 'revA'), ...t.slice(1).map((l) => l + ',' + (mixed && i < 2 ? 'revB' : 'revA'))].join('\n') + '\n'); }
    fs.copyFileSync(path.join(srcDir, 'index.html'), path.join(workDir, 'index.html'));
    execFileSync('python3', ['-I', path.join(__dirname, 'build.py'), workDir, path.join(__dirname, 'reopen16.html')]);
    ctx = await context(newStore()); A = await open(ctx, 'file://' + path.join(__dirname, 'reopen16.html'));
    out[k] = await A.evaluate(() => { const w = document.querySelector('.rj-pubwarn'); return { shown: w.classList.contains('on') && getComputedStyle(w).display !== 'none', text: w.textContent }; });
    if (mixed) await A.screenshot({ path: path.join(workDir, 'mixed-publication.png') });
    await ctx.close();
  }
  out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
