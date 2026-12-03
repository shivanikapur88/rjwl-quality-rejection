// Dashboard v31 (Astra, review of v30, H4): the upload state belongs to one mount and one editor. SYNTHETIC tables and workbook.
// Usage: node v31upload.js <page.html> <synthetic workbook .xlsx>
// The local preview re-mounts the page in the same window (as the dashboard does when its files change: the page emptied, its HTML put
// back, its scripts run again). window.claude is a stand-in whose user is set per test (window.__who: may edit, id, answer delay).
// U1 an editor's permission answer that arrives late, after a re-mount for a viewer who may not edit: "Upload sheets" stays hidden.
// U2 a workbook chosen and its differences accepted, then a re-mount (same editor): the new mount has no workbook, no preview, nothing
//    ticked, and Replace is disabled; its dialog shows none of the earlier figures.
// U3 the editor changes between the check and Replace (another id, same window): Replace is refused, nothing is uploaded, the
//    confirmations are cleared, and (v32, Astra) NOTHING of the workbook stays on screen: no file name, figures or checks; state cleared.
// v32 (Astra, review of v31):
// U4 the editor changes WHILE the workbook is read (the id read before and after differ): it is discarded, nothing of it is shown.
// U5 the editor's id cannot be read: the workbook is not read at all, and nothing of it is shown.
// U6 the editor changes after a workbook was checked, and the dialog is opened again: the workbook is discarded, nothing of it is shown.
// v33 (Astra, review of v32):
// U7 the dialog reopened while the editor's id is still being answered (held 1.5 s): only "Checking editor…" is shown, no file name,
//    figures, checks or ticked confirmation; once the SAME editor is confirmed the workbook comes back.
// U8 edit permission withdrawn before Replace (same editor): the workbook is discarded, nothing of it stays visible, nothing is uploaded.
// U9 edit permission withdrawn before the dialog is reopened (same editor): the workbook is discarded, nothing of it is shown.
// v35 (Astra, review of v33): U10 a second opening is never restored by the first opening's late identity answer; U11 Replace's
//    authorization masks the workbook, and a permission service failure discards it.
const { chromium } = require('playwright'); const [,, page, wbk] = process.argv;
const remount = (p) => p.evaluate(() => { const root = document.getElementById('dash-root'); root.replaceChildren(); const frag = document.getElementById('page').content.cloneNode(true);
  for (const l of frag.querySelectorAll('link[rel="stylesheet"]')) { const css = PARTS[l.getAttribute('href')]; if (css !== undefined) { const st = document.createElement('style'); st.textContent = css; l.replaceWith(st); } else l.remove(); }
  const codes = [...frag.querySelectorAll('script')].map((s) => { const n = s.getAttribute('src'); const t = n ? PARTS[n] : s.textContent; s.remove(); return t; }).filter((t) => t !== undefined);
  root.append(frag); for (const code of codes) { const s = document.createElement('script'); s.textContent = '{\n' + code + '\n}'; document.body.append(s); } runAll(); });
const stub = () => { window.__uploads = 0; window.__idCalls = 0; window.__editCalls = 0;
  window.claude = { use: async (n) => (n === 'user' ? { canEdit: async () => { window.__editCalls++; const who = window.__who; if (who.hold) await new Promise((r) => { (window.__holds = window.__holds || []).push(r); }); if (who.slow) await new Promise((r) => setTimeout(r, who.slow)); if (who.editErr) throw new Error('test: permission service unavailable'); return who.edit; },
      id: async () => { window.__idCalls++; const w = window.__who; if (w.idSlow) await new Promise((r) => setTimeout(r, w.idSlow)); if (w.ids) return w.ids.length > 1 ? w.ids.shift() : w.ids[0]; return w.id; } }
    : n === 'assets' ? { upload: async () => { window.__uploads++; throw new Error('test: no uploads'); } } : n === 'db' ? {} : null) }; };
(async () => { const b = await chromium.launch(); const out = { errs: [] };
  const open = async (who) => { const p = await b.newPage({ viewport: { width: 1366, height: 900 } }); p.on('pageerror', (e) => out.errs.push(e.message));
    await p.addInitScript((w) => { window.__who = w; }, who); await p.addInitScript(stub); await p.goto('file://' + page); await p.waitForTimeout(900); return p; };
  const btn = (p) => p.evaluate(() => [...document.querySelectorAll('#upload-sheets')].map((x) => !x.hidden));
  // what of a workbook is on screen in the dialog: its file name, the figures grid, the check list, a ticked confirmation
  const visible = (p, f) => p.evaluate((f) => { const d = document.getElementById('upload-dialog'); return { name: !!(f && d && d.textContent.includes(f)), grid: !!(d && d.querySelector('.rj-up-grid')),
    checks: !!(d && d.querySelector('.rj-up-checks li')), ticked: !!(document.getElementById('upload-accept-diff') || {}).checked, phase: window.RJUP.phase, result: !!window.RJUP.result, job: !!window.RJUP.job,
    msg: (d && d.querySelector('.rj-up-msg') || {}).textContent || '' }; }, f);
  const nothing = (v) => !v.name && !v.grid && !v.checks && !v.ticked && !v.result && !v.job;
  const choose = async (p) => { await p.setInputFiles('#upload-file', wbk); await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(window.RJUP.phase), null, { timeout: 60000 });
    const ph = await p.evaluate(() => window.RJUP.phase); if (ph === 'differs') { await p.evaluate(() => { const c = document.getElementById('upload-accept-diff'); c.checked = true; c.dispatchEvent(new Event('change', { bubbles: true })); }); }
    return p.evaluate(() => ({ phase: window.RJUP.phase, accept: !!window.RJUP.acceptDiff, file: window.RJUP.fileName })); };
  // U1
  { const p = await open({ edit: true, id: 'u-editor', slow: 1500 }); const before = await btn(p);
    await p.evaluate(() => { window.__who = { edit: false, id: 'u-viewer' }; }); await remount(p); await p.waitForTimeout(2600);
    out.U1 = { before, after: await btn(p) }; await p.close();
    out.U1.ok = out.U1.before.every((v) => !v) && out.U1.after.length > 0 && out.U1.after.every((v) => !v); }
  // U2
  { const p = await open({ edit: true, id: 'u-editor' }); const shown = await btn(p); await p.click('#upload-sheets'); const c = await choose(p);
    await remount(p); await p.waitForTimeout(1200); const shown2 = await btn(p); await p.click('#upload-sheets'); await p.waitForTimeout(300);
    const after = await p.evaluate((f) => { const dlg = document.getElementById('upload-dialog'), acc = document.getElementById('upload-accept-diff'), ap = document.getElementById('upload-apply');
      return { phase: window.RJUP.phase, result: !!window.RJUP.result, accept: !!window.RJUP.acceptDiff, ticked: !!(acc && acc.checked), applyDisabled: !ap || ap.disabled, mentions: !!(dlg && f && dlg.textContent.includes(f)) }; }, c.file);
    out.U2 = { shown, chosen: c, shown2, after }; await p.close();
    out.U2.ok = shown.every(Boolean) && ['checked', 'differs'].includes(c.phase) && shown2.every(Boolean) && after.phase === 'idle' && !after.result && !after.accept && !after.ticked && after.applyDisabled && !after.mentions; }
  // U3
  { const p = await open({ edit: true, id: 'u1' }); await p.click('#upload-sheets'); const c = await choose(p);
    await p.evaluate(() => { window.__who = { edit: true, id: 'u2' }; }); await p.click('#upload-apply');
    await p.waitForFunction(() => window.RJUP.phase === 'error' || window.RJUP.phase === 'failed' || window.__uploads > 0, null, { timeout: 30000 }).catch(() => {});
    const r = await p.evaluate(() => ({ phase: window.RJUP.phase, error: window.RJUP.error, uploads: window.__uploads, accept: !!window.RJUP.acceptDiff })); const v = await visible(p, c.file); out.U3 = { chosen: c, r, v }; await p.close();
    out.U3.ok = ['checked', 'differs'].includes(c.phase) && /The editor changed since this workbook was checked/.test(r.error || '') && r.uploads === 0 && !r.accept && nothing(v) && /nothing was published/.test(v.msg); }
  // U4
  // v39: the id sequence starts when the workbook is chosen (the page's own calls at mount and at opening no longer consume it)
  { const p = await open({ edit: true, id: 'u1' }); await p.click('#upload-sheets'); await p.waitForTimeout(300); await p.evaluate(() => { window.__who = { edit: true, ids: ['u1', 'u2'] }; }); await p.setInputFiles('#upload-file', wbk);
    await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(window.RJUP.phase), null, { timeout: 60000 }); const v = await visible(p, require('path').basename(wbk)); out.U4 = v; await p.close();
    out.U4.ok = v.phase === 'error' && /changed while the workbook was read/.test(v.msg) && nothing(v); }
  // U5
  { const p = await open({ edit: true, id: null }); await p.click('#upload-sheets'); await p.setInputFiles('#upload-file', wbk);
    await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(window.RJUP.phase), null, { timeout: 60000 }); const v = await visible(p, require('path').basename(wbk)); out.U5 = v; await p.close();
    out.U5.ok = v.phase === 'error' && /identity could not be confirmed/.test(v.msg) && nothing(v); }
  // U6
  { const p = await open({ edit: true, id: 'u1' }); await p.click('#upload-sheets'); const c = await choose(p);
    await p.evaluate(() => { document.getElementById('upload-dialog').close?.(); window.__who = { edit: true, id: 'u2' }; }); await p.click('#upload-sheets'); await p.waitForTimeout(600);
    const v = await visible(p, c.file); out.U6 = { chosen: c, v }; await p.close();
    out.U6.ok = ['checked', 'differs'].includes(c.phase) && v.phase === 'error' && /editor changed since this workbook was checked/.test(v.msg) && nothing(v); }
  // U7
  { const p = await open({ edit: true, id: 'u1' }); await p.click('#upload-sheets'); const c = await choose(p);
    await p.evaluate(() => { document.getElementById('upload-dialog').close?.(); window.__who = { edit: true, id: 'u1', idSlow: 1500 }; }); await p.click('#upload-sheets'); await p.waitForTimeout(300);
    const during = await visible(p, c.file); await p.waitForTimeout(2200); const after = await visible(p, c.file); out.U7 = { chosen: c, during, after }; await p.close();
    out.U7.ok = ['checked', 'differs'].includes(c.phase) && during.phase === 'verifying' && /Checking editor/.test(during.msg) && !during.name && !during.grid && !during.checks && !during.ticked
      && after.phase === c.phase && after.name && after.grid; }
  // U8
  { const p = await open({ edit: true, id: 'u1' }); await p.click('#upload-sheets'); const c = await choose(p);
    await p.evaluate(() => { window.__who = { edit: false, id: 'u1' }; }); await p.click('#upload-apply');
    await p.waitForFunction(() => ['error', 'failed', 'partial'].includes(window.RJUP.phase) || window.__uploads > 0, null, { timeout: 30000 }).catch(() => {});
    const v = await visible(p, c.file), up = await p.evaluate(() => window.__uploads); out.U8 = { chosen: c, v, up }; await p.close();
    out.U8.ok = ['checked', 'differs'].includes(c.phase) && v.phase === 'error' && /Only editors/.test(v.msg) && up === 0 && nothing(v); }
  // U9
  { const p = await open({ edit: true, id: 'u1' }); await p.click('#upload-sheets'); const c = await choose(p);
    await p.evaluate(() => { document.getElementById('upload-dialog').close?.(); window.__who = { edit: false, id: 'u1' }; }); await p.click('#upload-sheets'); await p.waitForTimeout(600); const v = await visible(p, c.file); out.U9 = { chosen: c, v }; await p.close();
    out.U9.ok = ['checked', 'differs'].includes(c.phase) && v.phase === 'error' && /edit permission could not be confirmed/.test(v.msg) && nothing(v); }
  // U10 (v35, Astra review of v33) the dialog reopened with the identity answer held, closed, and opened again: the FIRST visit's late answer
  // must not restore the second visit; the second visit makes its own identity request and only its answer restores the workbook
  { const p = await open({ edit: true, id: 'u1' }); await p.click('#upload-sheets'); const c = await choose(p);
    await p.evaluate(() => { document.getElementById('upload-dialog').close?.(); window.__who = { edit: true, id: 'u1', idSlow: 1200 }; }); const calls0 = await p.evaluate(() => window.__idCalls);
    await p.click('#upload-sheets'); await p.waitForTimeout(200);
    await p.evaluate(() => { document.getElementById('upload-dialog').close?.(); window.__who = { edit: true, id: 'u1', idSlow: 3500 }; }); await p.click('#upload-sheets');
    await p.waitForTimeout(1600); const during = await visible(p, c.file); const calls = (await p.evaluate(() => window.__idCalls)) - calls0;
    await p.waitForTimeout(2600); const after = await visible(p, c.file); out.U10 = { chosen: c, during, after, calls }; await p.close();
    out.U10.ok = ['checked', 'differs'].includes(c.phase) && during.phase === 'verifying' && !during.name && !during.grid && !during.checks && !during.ticked && calls === 2 && after.phase === c.phase && after.name && after.grid; }
  // U11 (v35, Astra) Replace authorization: while the permission check is answered (held 1.5 s) nothing of the workbook is shown; when the
  // permission service fails, the workbook is discarded, nothing of it stays visible and nothing is uploaded
  { const p = await open({ edit: true, id: 'u1' }); await p.click('#upload-sheets'); const c = await choose(p);
    await p.evaluate(() => { window.__who = { edit: true, id: 'u1', slow: 1500 }; }); await p.click('#upload-apply'); await p.waitForTimeout(300); const masked = await visible(p, c.file); await p.close();
    const q = await open({ edit: true, id: 'u1' }); await q.click('#upload-sheets'); const c2 = await choose(q);
    await q.evaluate(() => { window.__who = { edit: true, id: 'u1', editErr: true }; }); await q.click('#upload-apply');
    await q.waitForFunction(() => ['error', 'failed', 'partial'].includes(window.RJUP.phase) || window.__uploads > 0, null, { timeout: 30000 }).catch(() => {});
    const v = await visible(q, c2.file), up = await q.evaluate(() => window.__uploads); out.U11 = { masked, v, up }; await q.close();
    out.U11.ok = masked.phase === 'authorizing' && /Checking editor and permission/.test(masked.msg) && !masked.name && !masked.grid && !masked.checks && !masked.ticked
      && v.phase === 'error' && /permission could not be confirmed/.test(v.msg) && up === 0 && nothing(v); }
  // U12 (v36, Astra review of v35) every opening is checked, also during work in progress:
  //  a) closed with Escape and reopened while the workbook is read (the new visit's answer held): nothing of it is shown, a fresh permission check ran;
  //  b) reopened while Replace is being authorized: masked, and a fresh check ran for the new visit;
  //  c) re-mounted while an earlier mount's check is pending: the earlier answer never enables the new mount's Replace
  { const p = await open({ edit: true, id: 'u1' }); await p.click('#upload-sheets'); const e0 = await p.evaluate(() => window.__editCalls);
    await p.setInputFiles('#upload-file', wbk); await p.keyboard.press('Escape'); await p.evaluate(() => { window.__who = { edit: true, id: 'u1', hold: true }; }); await p.click('#upload-sheets');   // the new visit's permission answer is held until released; the read itself is not slowed
    // the read may finish before or after the reopening (the reopening then holds the dialog in 'verifying'); either way nothing may show yet
    await p.waitForFunction(() => !!window.RJUP.result || window.RJUP.phase === 'error', null, { timeout: 60000 }); await p.waitForTimeout(300); const a1 = await visible(p, require('path').basename(wbk));
    const e1 = await p.evaluate(() => window.__editCalls), ap1 = await p.evaluate(() => document.getElementById('upload-apply').disabled);
    await p.evaluate(() => { window.__who = { edit: true, id: 'u1' }; (window.__holds || []).splice(0).forEach((r) => r()); }); await p.waitForTimeout(800); const a2 = await visible(p, require('path').basename(wbk)); await p.close();
    const q = await open({ edit: true, id: 'u1' }); await q.click('#upload-sheets'); const c = await choose(q);
    await q.evaluate(() => { window.__who = { edit: true, id: 'u1', slow: 2000 }; }); await q.click('#upload-apply'); await q.waitForTimeout(200);
    const e2 = await q.evaluate(() => window.__editCalls); await q.keyboard.press('Escape'); await q.evaluate(() => { window.__who = { edit: true, id: 'u1', slow: 2000, idSlow: 3000 }; }); await q.click('#upload-sheets'); await q.waitForTimeout(2300);
    const b1 = await visible(q, c.file), e3 = await q.evaluate(() => window.__editCalls), ap2 = await q.evaluate(() => document.getElementById('upload-apply').disabled); await q.close();
    const r = await open({ edit: true, id: 'u1' }); await r.click('#upload-sheets'); await choose(r); await r.evaluate(() => { document.getElementById('upload-dialog').close?.(); window.__who = { edit: true, id: 'u1', idSlow: 1500 }; });
    await r.click('#upload-sheets'); await r.waitForTimeout(100); await remount(r); await r.waitForTimeout(2500);
    const c1 = await r.evaluate(() => ({ disabled: document.getElementById('upload-apply').disabled, phase: window.RJUP.phase })); await r.close();
    out.U12 = { a1, a2, e0, e1, ap1, b1, e2, e3, ap2, c1 };
    out.U12.ok = !a1.name && !a1.grid && !a1.checks && /Checking editor/.test(a1.msg) && e1 > e0 && ap1 && a2.grid && a2.name
      && b1.phase !== 'checked' && !b1.name && !b1.grid && !b1.checks && e3 > e2 && ap2 && c1.disabled && c1.phase === 'idle'; }
  // U13 (v36, Astra) a Replace that left the publication partial, retried while the permission service is unavailable: the workbook is cleared
  // (no figures, checks or enabled Replace) and a separate notice says the earlier publication was partial; nothing more is uploaded
  { const p = await open({ edit: true, id: 'u1' }); await p.click('#upload-sheets'); const c = await choose(p); await p.click('#upload-apply');
    await p.waitForFunction(() => ['failed', 'partial', 'error'].includes(window.RJUP.phase), null, { timeout: 30000 }).catch(() => {});
    await p.evaluate(() => { const U = window.RJUP; if (U.job) { U.job.written.push('daily'); } U.set({ phase: 'partial' }); window.__who = { edit: true, id: 'u1', editErr: true }; window.__uploads0 = window.__uploads; });
    await p.click('#upload-apply'); await p.waitForFunction(() => window.RJUP.phase === 'error', null, { timeout: 30000 }).catch(() => {});
    const v = await visible(p, c.file), more = await p.evaluate(() => window.__uploads - window.__uploads0), ap = await p.evaluate(() => document.getElementById('upload-apply').disabled),
      notes = await p.evaluate(() => [...document.querySelectorAll('#upload-dialog .rj-up-msg')].map((m) => m.textContent)); await p.close();
    out.U13 = { v, more, ap, notes }; out.U13.ok = v.phase === 'error' && nothing(v) && ap && more === 0 && notes.some((t) => /permission could not be confirmed/.test(t)) && notes.some((t) => /left this publication partial \(1 of \d+ tables written\)/.test(t)); }
  out.ok = { U1: out.U1.ok, U2: out.U2.ok, U3: out.U3.ok, U4: out.U4.ok, U5: out.U5.ok, U6: out.U6.ok, U7: out.U7.ok, U8: out.U8.ok, U9: out.U9.ok, U10: out.U10.ok, U11: out.U11.ok, U12: out.U12.ok, U13: out.U13.ok }; out.all = Object.values(out.ok).every(Boolean) && !out.errs.length;
  console.log(JSON.stringify(out, null, 1)); await b.close(); })();
