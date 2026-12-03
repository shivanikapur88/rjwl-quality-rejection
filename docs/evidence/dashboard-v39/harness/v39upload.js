// Dashboard v39 (Astra, review of v38): seven corrections, each through the upload dialog against the mock store of v37/v38upload.js.
// SYNTHETIC workbooks only (make_synthetic_workbook.py + v39/tools/patch_workbook.py; invented numbers).
// Usage: node v39upload.js <page.html> <synthetic_month.xlsx> <norow30.xlsx> <runout0.xlsx> <swap.xlsx> <partial_mc.xlsx> <prefilled.xlsx>
// U23 (1) a receipt read while another publication switches tables under the reader: never "shows this publication for everyone now";
//     a re-read that fails clears the earlier answer at once (no cached "for everyone now" while it runs) and names what could not be read.
// U24 (2) rework on 30 Sep with no Rej. Trends row for 30 Sep: the workbook is refused and the day is named.
// U25 (3) Runout month total 0 against daily rows that add up to 464: refused, naming Detailed Rework Data!C37 (Runout), 464 and 0.
// U26 (4) Rej. Trends rows for 1 and 30 Sep swapped: preview, the stored daily table and the receipt all read 1–30 Sep in date order.
// U27 (5) machining count blank on 2 Sep with every recorded quantity agreeing: "Unconfirmed: recorded quantities match; 2 Sep machining
//     count unconfirmed", never "agrees".
// U28 (also) Rej. Trends rows 21–30 Sep (and 10 Sep) pre-filled with formula results of 0: the period ends 20 Sep, the pre-filled rows
//     are named and certify nothing; the mid-month row is kept as a confirmed zero; "reported through", "dated through" and "last activity"
//     are shown separately.
// U29 (7) the owner's last Replace survives a reload: completed, superseded, closed-dialog; hidden (not deleted) while the permission
//     service is unavailable and during a handover to another editor.
const { chromium } = require('playwright');
const [,, pageFile, wbOk, wbNoRow, wbRunout, wbSwap, wbPartial, wbPre] = process.argv;
const ALL = ['daily', 'model_stage', 'model_defect', 'model_daily', 'rework_daily', 'defect_daily'];
(async () => { const b = await chromium.launch(); const out = { errs: [] };
  const newStore = () => { const st = { db: { 'dash/meta': { title: 'Rejection Analysis' } }, blobs: {}, leases: {}, now: Date.now(), n: 0, dsWrites: 0 };
    for (const id of ALL.slice(0, 5)) st.db['datasets/' + id] = { title: id, source: { kind: 'file', url: '/_blob/published-' + id, name: id + '.csv', format: 'csv' }, description: 'published ' + id, updated: { by: 'old' } };
    return st; };
  const context = async (st) => { const ctx = await b.newContext({ viewport: { width: 1280, height: 900 } });
    await ctx.exposeBinding('__store', async (_s, op, a, c, d) => {
      if (st.pauseIf && !st.pausedNow && st.pauseIf(op, a)) { st.pausedNow = true; st.onPaused(); await st.gate; }
      if (op === 'get') { if (st.onGet) st.onGet(a); if (st.failGet && st.failGet(a)) throw new Error('test: store read failed'); return JSON.parse(JSON.stringify(st.db[a] || null)); }
      if (op === 'update' || op === 'set') { const v = JSON.parse(d); if (String(a).startsWith('datasets/')) st.dsWrites++; st.db[a] = op === 'set' ? v : Object.assign({}, st.db[a], v); return true; }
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
        : name === 'user' ? { canEdit: async () => { const w = window.__who; if (w.editErr) throw new Error('test: permission service timed out'); return w.edit; },
            id: async () => { const w = window.__who; if (w.idSlow) await sleep(w.idSlow); return w.id; } } : null }; });
    return ctx; };
  const open = async (ctx) => { const p = await ctx.newPage(); p.on('pageerror', (e) => out.errs.push(e.message)); await p.goto('file://' + pageFile); await p.waitForTimeout(800); return p; };
  const look = (p) => p.evaluate(() => { const d = document.getElementById('upload-dialog'), st = document.querySelector('[data-draw="uploadStatus"]');
    return { text: d ? d.textContent : '', status: st ? st.textContent : '', phase: RJUP.phase, checks: [...document.querySelectorAll('.rj-up-checks li')].map((l) => l.textContent) }; });
  const accept = async (p) => { if (await p.$('#upload-accept-diff')) await p.check('#upload-accept-diff'); if (await p.$('#upload-accept-month')) await p.check('#upload-accept-month'); };
  const choose = async (p, wb) => { await p.setInputFiles('#upload-file', wb); await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 60000 }); await p.waitForTimeout(300); };
  const gate = (st, pauseIf) => { let paused, go; const onP = new Promise((r) => { paused = r; }); st.gate = new Promise((r) => { go = r; }); st.onPaused = paused; st.pausedNow = false; st.pauseIf = pauseIf; return { onP, go: () => { st.pauseIf = null; go(); } }; };
  const ended = (p) => p.waitForFunction(() => ['done', 'superseded', 'partial', 'failed'].includes(RJUP.phase), null, { timeout: 60000 }).then(() => p.waitForTimeout(400));
  const settled = (p) => p.waitForFunction(() => !RJUP.receiptNow || RJUP.receiptNow.state !== 'checking', null, { timeout: 30000 }).catch(() => null).then(() => p.waitForTimeout(200));
  const publishClosed = async (st) => { const ctx = await context(st), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wbOk); await accept(p);
    const g = gate(st, (op, a) => (op === 'update' || op === 'set') && String(a).startsWith('datasets/')); await p.click('#upload-apply'); await g.onP;
    await p.keyboard.press('Escape'); g.go(); await ended(p); await settled(p); return { ctx, p, phase: await p.evaluate(() => RJUP.phase) }; };
  const publishOpen = async (st, p, wb) => { await p.click('#upload-sheets'); await choose(p, wb || wbOk); await accept(p); await p.click('#upload-apply'); await ended(p); await settled(p); };
  const reopen = async (p, who, keep) => { if (who) await p.evaluate((w) => { window.__who = w; }, who); await p.click('#upload-sheets'); await p.waitForTimeout(900); await settled(p); const r = await look(p);
    if (!keep) { await p.keyboard.press('Escape'); await p.waitForTimeout(200); } return r; };
  const EVERYONE = /shows this publication for everyone now/;
  // U23 (1)
  { const st = newStore(), { ctx, p, phase } = await publishClosed(st), mine = (st.db['dash/publication'] || {}).pub;
    // a: another session switches the first table the reader read, after the reader read it
    const seen = []; st.onGet = (a) => { if (!String(a).startsWith('datasets/')) return; seen.push(a); if (seen.length === 2) { const t = seen[0]; st.db[t] = { ...st.db[t], updated: { by: 'Upload sheets: october.xlsx', pub: 'octrev', at: new Date().toISOString() } }; } };
    const a = await reopen(p, { edit: true, id: 'u1' }); st.onGet = null;
    await ctx.close();
    // b: a page whose receipt read "current" (dialog closed at the end), reopened while the re-read is held and then fails
    const st2 = newStore(), { ctx: ctx2, p: q } = await publishClosed(st2);
    const before = await q.evaluate(() => RJUP.receiptNow && RJUP.receiptNow.state);
    const g = gate(st2, (op, x) => op === 'get' && String(x).startsWith('datasets/')); st2.failGet = (x) => x === 'datasets/model_stage';
    await q.click('#upload-sheets'); await g.onP; await q.waitForTimeout(300); const held = await look(q); g.go(); await q.waitForTimeout(600); await settled(q); const after = await look(q); st2.failGet = null;
    await ctx2.close();
    out.U23 = { phase, switch: a.status.slice(0, 400), before, held: held.status.slice(0, 300), after: after.status.slice(0, 400) };
    out.U23.ok = phase === 'done' && /changed while they were being read/.test(a.status) && !EVERYONE.test(a.status) && before === 'current'
      && !EVERYONE.test(held.status) && /Checking what the dashboard shows now/.test(held.status) && /could not be read \(model_stage not readable\)/.test(after.status) && !EVERYONE.test(after.status); }
  // U24 (2), U25 (3): refused through the dialog
  for (const [k, wb, re] of [['U24', wbNoRow, /Detailed Rework Data has rework on 30 Sep but Rej\. Trends has no row for that day/],
    ['U25', wbRunout, /Detailed Rework Data!C37 \(Runout\): the daily rows add up to 464 operations but the month total is 0/]]) {
    const ctx = await context(newStore()), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wb); const r = await look(p);
    const apply = await p.evaluate(() => document.getElementById('upload-apply').disabled); await ctx.close();
    out[k] = { phase: r.phase, apply, status: r.status.slice(0, 500) }; out[k].ok = r.phase === 'error' && apply && re.test(r.status); }
  // U26 (4)
  { const st = newStore(), ctx = await context(st), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wbSwap);
    const pre = await p.evaluate(() => { const x = RJUP.result; return x ? { phase: RJUP.phase, dates: x.daily.map((r) => r.date) } : { phase: RJUP.phase, error: String(RJUP.error).slice(0, 200) }; });
    await p.keyboard.press('Escape'); await p.waitForTimeout(200); await publishOpen(st, p, wbSwap); const r = await look(p);
    const url = ((st.db['datasets/daily'] || {}).source || {}).url || '', blob = st.blobs[(url.match(/up\d+$/) || [])[0]] || '', lines = blob.trim().split(/\r?\n/), h = lines[0].split(','), di = h.indexOf('date');
    const stored = lines.slice(1).map((l) => l.split(',')[di]); await ctx.close();
    const sorted = (a) => a.length === 30 && a[0] === '2026-09-01' && a[29] === '2026-09-30' && a.every((d, i) => !i || a[i - 1] < d);
    out.U26 = { preview: pre.phase, previewFirstLast: pre.dates ? [pre.dates[0], pre.dates[pre.dates.length - 1]] : pre.error, phase: r.phase, storedFirstLast: [stored[0], stored[stored.length - 1]], storedRows: stored.length, receipt: r.status.slice(0, 200) };
    out.U26.ok = !!pre.dates && sorted(pre.dates) && r.phase === 'done' && sorted(stored) && /^Published 1–30 September 2026 from /.test(r.status) && (st.db['dash/publication'] || {}).period === '1–30 September 2026'; }
  // U27 (5)
  { const ctx = await context(newStore()), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wbPartial); const r = await look(p); await ctx.close();
    const mc = r.checks.filter((c) => /machining|Net machining/i.test(c));
    out.U27 = { phase: r.phase, machining: mc.map((c) => c.slice(0, 200)) };
    out.U27.ok = ['checked', 'differs'].includes(r.phase) && r.checks.some((c) => /Unconfirmed: recorded quantities match; 2 Sep machining count unconfirmed/.test(c)) && !mc.some((c) => /agrees/.test(c) && /2 Sep/.test(c)); }
  // U28 (also)
  { const ctx = await context(newStore()), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wbPre); const r = await look(p);
    const x = await p.evaluate(() => { const x = RJUP.result; if (!x) return null; const o = window.RJMTD(x.daily, x.model_daily).find((r) => r.dept === 'Overall'), d10 = x.daily.find((r) => r.date === '2026-09-10');
      return { first: x.daily[0].date, last: x.daily[x.daily.length - 1].date, rows: x.daily.length, pct: o.pct, inc: o.incomplete_days || '', d10: d10 ? { gdc: d10.gdc_production } : null }; }); await ctx.close();
    out.U28 = { phase: r.phase, x, status: r.status.slice(0, 900) };
    out.U28.ok = !!x && x.first === '2026-09-01' && x.last === '2026-09-20' && x.rows === 20 && x.pct != null && !x.inc && !!x.d10 && x.d10.gdc === 0
      && /Reported through 20 Sep · Rej\. Trends dated through 30 Sep · last activity 19 Sep\./.test(r.status) && /21–30 Sep hold only formula results of 0 \(pre-filled, not yet reported\); they are not included and certify nothing\./.test(r.status); }
  // U29 (7)
  { const res = {}, outc = (st) => st.db['data/users/u1/upload_outcome'] || null;
    // completed, dialog open; then a reload
    { const st = newStore(), ctx = await context(st), p = await open(ctx); await publishOpen(st, p); const pub = (st.db['dash/publication'] || {}).pub; await p.keyboard.press('Escape'); await p.close();
      const q = await open(ctx); const r = await reopen(q, null); await ctx.close();
      res.completed = { stored: outc(st) && outc(st).disposition, pub, status: r.status.slice(0, 400) };
      res.completed.ok = outc(st) && outc(st).disposition === 'published' && outc(st).attempt === pub && r.status.includes(`Your last Replace: published 1–30 September 2026 from `) && r.status.includes(`(publication ${pub})`) && EVERYONE.test(r.status); }
    // closed dialog; reload; permission service unavailable (hidden, kept); handover to u2 (hidden, kept); the owner again (shown)
    { const st = newStore(), { ctx, p } = await publishClosed(st); const pub = (st.db['dash/publication'] || {}).pub; await p.close();
      const q = await open(ctx); const down = await reopen(q, { edit: true, id: 'u1', editErr: true }); const keptDown = !!outc(st);
      const hand = await reopen(q, { edit: true, id: 'u2' }); const keptHand = !!outc(st);
      const fresh2 = await open(ctx); await fresh2.evaluate(() => { window.__who = { edit: true, id: 'u2' }; }); await fresh2.reload(); await fresh2.waitForTimeout(800);
      await fresh2.evaluate(() => { window.__who = { edit: true, id: 'u2' }; }); const u2 = await reopen(fresh2, null); await fresh2.close();
      const back = await reopen(q, { edit: true, id: 'u1' }); await ctx.close();
      res.closed = { pub, down: down.status.slice(0, 300), hand: hand.status.slice(0, 300), u2: u2.status.slice(0, 300), back: back.status.slice(0, 400), keptDown, keptHand };
      res.closed.ok = !/Your last Replace/.test(down.status) && !/Your last Replace/.test(hand.status) && !/Your last Replace/.test(u2.status) && !/Nothing was (published|changed)/.test(down.text + hand.text)
        && keptDown && keptHand && back.status.includes(`(publication ${pub})`) && /Your last Replace: published/.test(back.status) && EVERYONE.test(back.status); }
    // superseded: another session switches a table while this page records its check; then a reload
    { const st = newStore(), ctx = await context(st), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wbOk); await accept(p);
      const g = gate(st, (op, a) => op === 'get' && a === 'dash/publication' && st.dsWrites >= 6); await p.click('#upload-apply'); await g.onP;
      st.db['datasets/daily'] = { ...st.db['datasets/daily'], source: { kind: 'file', url: '/_blob/oct-daily', name: 'daily.csv', format: 'csv' }, updated: { by: 'Upload sheets: october.xlsx', pub: 'octrev', at: new Date().toISOString() } };
      g.go(); await ended(p); const phase = await p.evaluate(() => RJUP.phase); await p.keyboard.press('Escape'); await p.close();
      const q = await open(ctx); const r = await reopen(q, null); await ctx.close();
      res.superseded = { phase, stored: outc(st) && outc(st).disposition, status: r.status.slice(0, 400) };
      res.superseded.ok = phase === 'superseded' && outc(st) && outc(st).disposition === 'superseded' && /Your last Replace stopped at .*overtaken by another publication before its check was recorded, so it is not verified/.test(r.status) && !EVERYONE.test(r.status); }
    out.U29 = res; out.U29.ok = ['completed', 'closed', 'superseded'].every((k) => res[k] && res[k].ok); }
  out.ok = Object.fromEntries(['U23', 'U24', 'U25', 'U26', 'U27', 'U28', 'U29'].map((k) => [k, !!(out[k] && out[k].ok)])); out.all = Object.values(out.ok).every(Boolean) && !out.errs.length;
  console.log(JSON.stringify(out, null, 1)); await b.close(); })();
