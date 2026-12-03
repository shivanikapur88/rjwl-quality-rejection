// Dashboard v37 (Astra, review of v36): the visit mask covers every OUTCOME, and a Replace's real outcome is never misreported. SYNTHETIC
// workbooks only, against a mock store (as v23replace.js) whose calls can be paused, and an editor service whose answers can be held.
// Usage: node v37upload.js <page.html> <synthetic workbook that checks> <synthetic workbook that fails validation> <second synthetic workbook>
// U14 a workbook that FAILS validation, its read finishing while a reopened visit is still being checked: the dialog shows only "Checking
//     editor…" (no sheet, cell or quantity of the workbook), Replace and the picker are disabled; a confirmed visit then sees the error; a
//     visit that cannot be confirmed sees only the discard message.
// U15 a Replace paused at its first table write, the dialog reopened, the publication finishing before the new visit's check fails: the
//     store holds the complete publication; the dialog never says "Nothing was changed" or "discarded" and points to Data & KPIs; while
//     the check was pending the outcome was masked; a later confirmed visit sees the real outcome ("Updated …").
// U16 a corrected workbook chosen while the reopened visit is being checked: the picker is disabled and the selection is ignored; once the
//     visit is confirmed the first workbook's preview is back, and the corrected workbook can then be chosen and is shown.
const { chromium } = require('playwright'); const path = require('path');
const [,, pageFile, wbOk, wbBad, wbOther] = process.argv;
const ALL = ['daily', 'model_stage', 'model_defect', 'model_daily', 'rework_daily', 'defect_daily'];
(async () => { const b = await chromium.launch(); const out = { errs: [] };
  const newStore = () => { const st = { db: { 'dash/meta': { title: 'Rejection Analysis' } }, blobs: {}, leases: {}, now: Date.now(), n: 0 };
    for (const id of ALL.slice(0, 5)) st.db['datasets/' + id] = { title: id, source: { kind: 'file', url: '/_blob/published-' + id, name: id + '.csv', format: 'csv' }, description: 'published ' + id, updated: { by: 'old' } };
    return st; };
  const context = async (st) => { const ctx = await b.newContext({ viewport: { width: 1280, height: 900 } });
    await ctx.exposeBinding('__store', async (_s, op, a, c, d) => {
      if (st.pauseIf && !st.pausedNow && st.pauseIf(op, a)) { st.pausedNow = true; st.onPaused(); await st.gate; }
      if (op === 'get') return JSON.parse(JSON.stringify(st.db[a] || null));
      if (op === 'update' || op === 'set') { const v = JSON.parse(d); st.db[a] = op === 'set' ? v : Object.assign({}, st.db[a], v); return true; }
      if (op === 'delete') { delete st.db[a]; return true; }
      if (op === 'acquire') { const l = st.leases[a]; if (l && l.holder !== c && l.exp > st.now) return { acquired: false }; st.leases[a] = { holder: c, exp: st.now + (d || 30000) }; return { acquired: true }; }
      if (op === 'upload') { const id = 'up' + (st.n++); st.blobs[id] = a; return { id, url: '/_blob/' + id, sizeBytes: Buffer.byteLength(a) }; }
      if (op === 'fetch') return st.blobs[a] == null ? { status: 404, text: '' } : { status: 200, text: st.blobs[a] }; });
    await ctx.addInitScript(() => { window.__who = { edit: true, id: 'u1' }; const realFetch = window.fetch.bind(window), sleep = (ms) => new Promise((r) => setTimeout(r, ms));
      window.fetch = async (u, o) => { const mm = String(u).match(/\/_blob\/(up\d+)$/); if (!mm) return realFetch(u, o); const r = await window.__store('fetch', mm[1]); return new Response(r.text, { status: r.status }); };
      window.claude = { use: async (name) => name === 'assets' ? { upload: async (blob) => window.__store('upload', await blob.text()) }
        : name === 'db' ? { doc: (p) => ({ get: async () => { const d = await window.__store('get', p); return { exists: !!d, data: () => d }; },
            update: async (d) => window.__store('update', p, 'me', JSON.stringify(d)), set: async (d) => window.__store('set', p, 'me', JSON.stringify(d)), delete: async () => window.__store('delete', p),
            acquire: async (o) => window.__store('acquire', p, o.holder, o.ttlMs) }) }
        : name === 'user' ? { canEdit: async () => { if (window.__who.hold) await new Promise((r) => (window.__holds = window.__holds || []).push(r)); const w = window.__who; if (w.editErr) throw new Error('test: permission service timed out'); return w.edit; },
            id: async () => { const w = window.__who; if (w.idSlow) await sleep(w.idSlow); return w.id; } } : null }; });
    return ctx; };
  const open = async (ctx) => { const p = await ctx.newPage(); p.on('pageerror', (e) => out.errs.push(e.message)); await p.goto('file://' + pageFile); await p.waitForTimeout(800); return p; };
  const look = (p) => p.evaluate(() => { const d = document.getElementById('upload-dialog'); const st = document.querySelector('[data-draw="uploadStatus"]'); return { text: d ? d.textContent : '', status: st ? st.textContent : '', grid: !!(d && d.querySelector('.rj-up-grid')), checks: !!(d && d.querySelector('.rj-up-checks li')),
    phase: RJUP.phase, file: RJUP.fileName, apply: document.getElementById('upload-apply').disabled, picker: document.getElementById('upload-file').disabled }; });
  const release = (p, who) => p.evaluate((w) => { window.__who = w; (window.__holds || []).splice(0).forEach((r) => r()); }, who);
  const accept = async (p) => { if (await p.$('#upload-accept-diff')) await p.check('#upload-accept-diff'); if (await p.$('#upload-accept-month')) await p.check('#upload-accept-month'); };
  const choose = async (p, wb) => { await p.setInputFiles('#upload-file', wb); await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 60000 }); };
  // U14
  { const res = {};
    for (const [k, who] of [['confirmed', { edit: true, id: 'u1' }], ['refused', { edit: false, id: 'u1' }]]) { const ctx = await context(newStore()), p = await open(ctx);
      await p.click('#upload-sheets'); await p.evaluate(() => { window.__who = { edit: true, id: 'u1', idSlow: 700 }; }); await p.setInputFiles('#upload-file', wbBad);
      await p.keyboard.press('Escape'); await p.evaluate(() => { window.__who = { edit: true, id: 'u1', hold: true }; }); await p.click('#upload-sheets'); const at = await p.evaluate(() => RJUP.phase);
      await p.waitForFunction(() => RJUP.phase === 'error', null, { timeout: 60000 }); await p.waitForTimeout(300); const during = await look(p);
      await release(p, who); await p.waitForTimeout(600); const after = await look(p); res[k] = { at, during: { ...during, text: undefined }, after: { ...after, text: undefined }, ok_text: { during: during.text, after: after.text } }; await ctx.close(); }
    const leak = (t) => /AE44|Rej\. Qty|GDC Stage!/.test(t);
    const C = res.confirmed, R = res.refused;
    out.U14 = { ok: C.at === 'reading' && /Checking editor/.test(C.during.status) && !leak(C.ok_text.during) && C.during.apply && C.during.picker
      && leak(C.ok_text.after) && /Not read: The workbook cannot be used/.test(C.after.status)
      && R.at === 'reading' && !leak(R.ok_text.during) && !leak(R.ok_text.after) && /could not be confirmed/.test(R.after.status) };
    for (const k of ['confirmed', 'refused']) { delete res[k].ok_text; out.U14[k] = res[k]; } }
  // U15
  { const st = newStore(); let paused; const onP = new Promise((r) => { paused = r; }); let go; st.gate = new Promise((r) => { go = r; }); st.onPaused = paused;
    const ctx = await context(st), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wbOk); await accept(p);
    st.pauseIf = (op, a) => (op === 'update' || op === 'set') && String(a).startsWith('datasets/'); await p.click('#upload-apply'); await onP;
    await p.keyboard.press('Escape'); await p.evaluate(() => { window.__who = { edit: true, id: 'u1', hold: true }; }); await p.click('#upload-sheets'); go();
    await p.waitForFunction(() => RJUP.phase === 'done' || RJUP.phase === 'superseded' || RJUP.phase === 'partial' || RJUP.phase === 'failed', null, { timeout: 60000 }); await p.waitForTimeout(300);
    const pending = await look(p); await release(p, { edit: true, id: 'u1', editErr: true }); await p.waitForTimeout(600); const failed = await look(p);
    const store = { pointing: ALL.filter((id) => st.db['datasets/' + id] && /\/_blob\/up\d+$/.test(st.db['datasets/' + id].source.url)), complete: !!(st.db['dash/publication'] || {}).complete };
    await p.keyboard.press('Escape'); await p.evaluate(() => { window.__who = { edit: true, id: 'u1' }; }); await p.click('#upload-sheets'); await p.waitForTimeout(600); const later = await look(p); await ctx.close();
    out.U15 = { pending: { phase: pending.phase, status: pending.status }, failed: { phase: failed.phase, status: failed.status }, store, later: { phase: later.phase, status: later.status.slice(0, 300) } };
    out.U15.ok = pending.phase === 'done' && /Checking editor/.test(pending.text) && !/Updated/.test(pending.text) && store.pointing.length === 6 && store.complete
      && !/Nothing was changed|discarded/i.test(failed.text) && /outcome of this Replace is not shown here/.test(failed.text) && /Data & KPIs/.test(failed.text) && failed.phase === 'done'
      && later.phase === 'done' && /(Updated\. The dashboard now shows|The dashboard shows this publication for everyone now)/.test(later.text); }
  // U16
  { const ctx = await context(newStore()), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wbOk); const first = await look(p);
    await p.keyboard.press('Escape'); await p.evaluate(() => { window.__who = { edit: true, id: 'u1', hold: true }; }); await p.click('#upload-sheets'); await p.waitForTimeout(200);
    const during = await look(p); let tried = 'set'; try { await p.setInputFiles('#upload-file', wbOther, { timeout: 2000 }); } catch (e) { tried = 'refused: ' + e.message.split('\n')[0].slice(0, 80); }
    await p.waitForTimeout(1500); await release(p, { edit: true, id: 'u1' }); await p.waitForTimeout(1500); const back = await look(p);
    await choose(p, wbOther); await p.waitForTimeout(300); const second = await look(p); await ctx.close();
    const A = path.basename(wbOk), B = path.basename(wbOther);
    out.U16 = { first: { phase: first.phase, file: first.file }, during: { picker: during.picker, phase: during.phase }, tried, back: { phase: back.phase, file: back.file, grid: back.grid, picker: back.picker }, second: { phase: second.phase, file: second.file, grid: second.grid } };
    out.U16.ok = first.file === A && during.picker && ['checked', 'differs'].includes(back.phase) && back.file === A && back.grid && !back.picker && second.file === B && ['checked', 'differs'].includes(second.phase) && second.grid; }
  out.ok = { U14: out.U14.ok, U15: out.U15.ok, U16: out.U16.ok }; out.all = Object.values(out.ok).every(Boolean) && !out.errs.length;
  console.log(JSON.stringify(out, null, 1)); await b.close(); })();
