// Dashboard v38 (Astra, review of v37): the receipt of a Replace, the picker after an empty visit, the dialog's colours, the register's
// first and last dated rows, and the preview's rate wording. SYNTHETIC workbooks only, against the mock store of v37upload.js.
// Usage: node v38upload.js <page.html> <synthetic workbook that differs> <end30.xlsx> <start01.xlsx> <interim30.xlsx> <nogdc.xlsx>
// U17 a Replace that FINISHES while the dialog is closed, then the dialog reopened while the permission service is unavailable: the outcome is
//     masked and pointed to Data & KPIs, never "Nothing was published / changed"; a later healthy visit sees the receipt (publication id,
//     period, time) and "The dashboard shows this publication for everyone now".
// U18 that September receipt after another session published October: the receipt is historical and names the later publication; it never
//     says the dashboard now shows September.
// U19 open, Escape, reopen, Escape, reopen with one authorised editor: the picker is enabled at every opening and a workbook can be chosen.
// U20 a populated preview with differing checks: no red paint anywhere in the dialog; each difference reads "Differs: …" in amber.
// U21 the register's dated rows at the start and end of the month: casting and CR blank, machining, MR and CRAM 0, stage sheets empty,
//     rework on the day (end): the row is kept and named incomplete; a trailing row with nothing entered is left out and the preview says
//     how far the register is dated.
// U22 zero casting all month with machining recorded and one blank CRAM count: the preview never prints 0.00% for an undefined rate.
const { chromium } = require('playwright'); const path = require('path');
const [,, pageFile, wbOk, wbEnd, wbStart, wbInterim, wbNoGdc] = process.argv;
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
  const publishClosed = async (st) => { let paused; const onP = new Promise((r) => { paused = r; }); let go; st.gate = new Promise((r) => { go = r; }); st.onPaused = paused;
    const ctx = await context(st), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wbOk); await accept(p);
    st.pauseIf = (op, a) => (op === 'update' || op === 'set') && String(a).startsWith('datasets/'); await p.click('#upload-apply'); await onP;
    await p.keyboard.press('Escape'); go();
    await p.waitForFunction(() => ['done', 'superseded', 'partial', 'failed'].includes(RJUP.phase), null, { timeout: 60000 }); await p.waitForTimeout(300);
    return { ctx, p, phase: await p.evaluate(() => RJUP.phase) }; };
  const reopen = async (p, who) => { await p.evaluate((w) => { window.__who = w; }, who); await p.click('#upload-sheets'); await p.waitForTimeout(900); const r = await look(p); await p.keyboard.press('Escape'); await p.waitForTimeout(200); return r; };
  // U17
  { const st = newStore(), { ctx, p, phase } = await publishClosed(st);
    const store = { pointing: ALL.filter((id) => st.db['datasets/' + id] && /\/_blob\/up\d+$/.test(st.db['datasets/' + id].source.url)), complete: !!(st.db['dash/publication'] || {}).complete, pub: (st.db['dash/publication'] || {}).pub };
    const failed = await reopen(p, { edit: true, id: 'u1', editErr: true }), later = await reopen(p, { edit: true, id: 'u1' }); await ctx.close();
    out.U17 = { phase, store, failed: { phase: failed.phase, status: failed.status }, later: { phase: later.phase, status: later.status.slice(0, 400) } };
    out.U17.ok = phase === 'done' && store.pointing.length === 6 && store.complete && !/Nothing was (published|changed)|discarded/i.test(failed.text) && /outcome of this Replace is not shown here/.test(failed.text) && /Data & KPIs/.test(failed.text)
      && later.phase === 'done' && later.text.includes(`(publication ${store.pub})`) && /^Published \S+ \w+ 2026 from /.test(later.status) && /The dashboard shows this publication for everyone now\./.test(later.text); }
  // U18
  { const st = newStore(), { ctx, p, phase } = await publishClosed(st), sept = (st.db['dash/publication'] || {}).period;
    for (const id of ALL) st.db['datasets/' + id] = { title: id, source: { kind: 'file', url: '/_blob/oct-' + id, name: id + '.csv', format: 'csv' }, description: 'October ' + id, updated: { by: 'Upload sheets: october.xlsx', pub: 'octrev', at: new Date().toISOString() } };
    st.db['dash/publication'] = { pub: 'octrev', period: '1–31 October 2026', at: new Date().toISOString(), complete: true, tables: ALL };
    const r = await reopen(p, { edit: true, id: 'u1' }); await ctx.close();
    out.U18 = { phase, sept, status: r.status.slice(0, 500) };
    out.U18.ok = phase === 'done' && !!sept && r.text.includes(`Published ${sept} from `) && /A later publication has replaced it: the dashboard now shows 1–31 October 2026/.test(r.text)
      && !/shows this publication for everyone now/.test(r.text) && !new RegExp('now shows ' + sept).test(r.text); }
  // U19
  { const ctx = await context(newStore()), p = await open(ctx), seen = [];
    for (let k = 0; k < 3; k++) { await p.click('#upload-sheets'); await p.waitForTimeout(400); seen.push(await p.evaluate(() => document.getElementById('upload-file').disabled)); if (k < 2) { await p.keyboard.press('Escape'); await p.waitForTimeout(200); } }
    let phase = null; try { await choose(p, wbOk); phase = await p.evaluate(() => RJUP.phase); } catch (e) { phase = 'not read: ' + e.message.split('\n')[0].slice(0, 80); } await ctx.close();
    out.U19 = { disabled: seen, phase }; out.U19.ok = seen.length === 3 && seen.every((x) => x === false) && ['checked', 'differs'].includes(phase); }
  // U20
  { const ctx = await context(newStore()), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wbOk); await p.waitForTimeout(300);
    const r = await p.evaluate(() => { const cv = document.createElement('canvas').getContext('2d', { willReadFrequently: true });
      const rgba = (c) => { if (!c || c === 'none' || c === 'transparent') return null; cv.clearRect(0, 0, 1, 1); cv.fillStyle = '#000'; cv.fillStyle = c; cv.fillRect(0, 0, 1, 1); const d = cv.getImageData(0, 0, 1, 1).data; return d[3] < 20 ? null : [d[0], d[1], d[2]]; };
      const isRed = (c) => { const v = rgba(c); if (!v) return false; const [r, g, bb] = v.map((x) => x / 255), mx = Math.max(r, g, bb), mn = Math.min(r, g, bb), l = (mx + mn) / 2, sat = mx === mn ? 0 : (mx - mn) / (1 - Math.abs(2 * l - 1));
        if (sat < 0.35 || mx !== r) return false; let h = 60 * (((g - bb) / (mx - mn)) % 6); if (h < 0) h += 360; return h <= 18 || h >= 340; };
      const reds = []; for (const el of document.querySelectorAll('#upload-dialog *')) { if (!el.getClientRects().length) continue; const cs = getComputedStyle(el), own = [...el.childNodes].some((n) => n.nodeType === 3 && n.textContent.trim());
        if ((own && isRed(cs.color)) || isRed(cs.backgroundColor) || ['Left', 'Top', 'Right', 'Bottom'].some((k) => parseFloat(cs['border' + k + 'Width']) > 0 && isRed(cs['border' + k + 'Color']))) reds.push(el.tagName + '.' + el.className + ':' + el.textContent.trim().slice(0, 40)); }
      const diffs = [...document.querySelectorAll('.rj-up-checks li span:last-child')].filter((e) => !/agrees/.test(e.textContent)).map((e) => [e.textContent.slice(0, 60), getComputedStyle(e).color]);
      return { phase: RJUP.phase, reds, diffs, warn: getComputedStyle(document.documentElement).getPropertyValue('--color-warn').trim() }; });
    await ctx.close(); out.U20 = r;
    const amber = (c) => /rgb\(180, 83, 9\)/.test(c); out.U20.ok = r.phase === 'differs' && !r.reds.length && r.diffs.length > 0 && r.diffs.every(([t, c]) => /^(Differs|Unconfirmed): /.test(t) && amber(c)); }
  // U21
  { const res = {};
    for (const [k, wb] of [['end', wbEnd], ['start', wbStart], ['interim', wbInterim]]) { const ctx = await context(newStore()), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wb); await p.waitForTimeout(300);
      res[k] = await p.evaluate(() => { const x = RJUP.result; if (!x) return { phase: RJUP.phase, error: String(RJUP.error).slice(0, 200) }; const o = window.RJMTD(x.daily, x.model_daily).find((r) => r.dept === 'Overall');
        return { phase: RJUP.phase, first: x.daily[0].date, last: x.daily[x.daily.length - 1].date, pct: o.pct, inc: o.incomplete_days, status: document.querySelector('[data-draw="uploadStatus"]').textContent.slice(0, 700) }; });
      await ctx.close(); }
    out.U21 = res; const E = res.end, S0 = res.start, I = res.interim;
    out.U21.ok = !!(E && E.last === '2026-09-30' && E.pct == null && /2026-09-30/.test(E.inc) && /Incomplete: 30 Sep blank/.test(E.status)
      && S0 && S0.first === '2026-09-01' && S0.pct == null && /2026-09-01/.test(S0.inc) && /Incomplete: 1 Sep blank/.test(S0.status)
      && I && I.last === '2026-09-29' && /Rej\. Trends is dated through 30 Sep; its rows after 29 Sep have nothing entered and are not included\./.test(I.status)); }
  // U22
  { const ctx = await context(newStore()), p = await open(ctx); await p.click('#upload-sheets'); await choose(p, wbNoGdc); await p.waitForTimeout(300);
    const r = await p.evaluate(() => ({ phase: RJUP.phase, grid: Object.fromEntries([...document.querySelectorAll('.rj-up-grid div')].map((d) => [d.querySelector('span').textContent, d.querySelector('b').textContent])) })); await ctx.close();
    out.U22 = r; out.U22.ok = ['checked', 'differs'].includes(r.phase) && !/0\.00%/.test(JSON.stringify(r.grid)) && r.grid.CR === 'No production · target not assessed' && /^Incomplete: 5 Sep blank · no production on the complete days$/.test(r.grid.Overall || ''); }
  out.ok = Object.fromEntries(['U17', 'U18', 'U19', 'U20', 'U21', 'U22'].map((k) => [k, !!out[k].ok])); out.all = Object.values(out.ok).every(Boolean) && !out.errs.length;
  console.log(JSON.stringify(out, null, 1)); await b.close(); })();
