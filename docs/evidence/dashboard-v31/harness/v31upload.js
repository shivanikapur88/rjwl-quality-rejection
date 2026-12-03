// Dashboard v31 (Astra, review of v30, H4): the upload state belongs to one mount and one editor. SYNTHETIC tables and workbook.
// Usage: node v31upload.js <page.html> <synthetic workbook .xlsx>
// The local preview re-mounts the page in the same window (as the dashboard does when its files change: the page emptied, its HTML put
// back, its scripts run again). window.claude is a stand-in whose user is set per test (window.__who: may edit, id, answer delay).
// U1 an editor's permission answer that arrives late, after a re-mount for a viewer who may not edit: "Upload sheets" stays hidden.
// U2 a workbook chosen and its differences accepted, then a re-mount (same editor): the new mount has no workbook, no preview, nothing
//    ticked, and Replace is disabled; its dialog shows none of the earlier figures.
// U3 the editor changes between the check and Replace (another id, same window): Replace is refused, nothing is uploaded, and the
//    confirmations are cleared.
const { chromium } = require('playwright'); const [,, page, wbk] = process.argv;
const remount = (p) => p.evaluate(() => { const root = document.getElementById('dash-root'); root.replaceChildren(); const frag = document.getElementById('page').content.cloneNode(true);
  for (const l of frag.querySelectorAll('link[rel="stylesheet"]')) { const css = PARTS[l.getAttribute('href')]; if (css !== undefined) { const st = document.createElement('style'); st.textContent = css; l.replaceWith(st); } else l.remove(); }
  const codes = [...frag.querySelectorAll('script')].map((s) => { const n = s.getAttribute('src'); const t = n ? PARTS[n] : s.textContent; s.remove(); return t; }).filter((t) => t !== undefined);
  root.append(frag); for (const code of codes) { const s = document.createElement('script'); s.textContent = '{\n' + code + '\n}'; document.body.append(s); } runAll(); });
const stub = () => { window.__uploads = 0;
  window.claude = { use: async (n) => (n === 'user' ? { canEdit: async () => { const who = window.__who; if (who.slow) await new Promise((r) => setTimeout(r, who.slow)); return who.edit; }, id: async () => window.__who.id }
    : n === 'assets' ? { upload: async () => { window.__uploads++; throw new Error('test: no uploads'); } } : n === 'db' ? {} : null) }; };
(async () => { const b = await chromium.launch(); const out = { errs: [] };
  const open = async (who) => { const p = await b.newPage({ viewport: { width: 1366, height: 900 } }); p.on('pageerror', (e) => out.errs.push(e.message));
    await p.addInitScript((w) => { window.__who = w; }, who); await p.addInitScript(stub); await p.goto('file://' + page); await p.waitForTimeout(900); return p; };
  const btn = (p) => p.evaluate(() => [...document.querySelectorAll('#upload-sheets')].map((x) => !x.hidden));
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
    const r = await p.evaluate(() => ({ phase: window.RJUP.phase, error: window.RJUP.error, uploads: window.__uploads, accept: !!window.RJUP.acceptDiff })); out.U3 = { chosen: c, r }; await p.close();
    out.U3.ok = ['checked', 'differs'].includes(c.phase) && /The editor changed since this workbook was checked/.test(r.error || '') && r.uploads === 0 && !r.accept; }
  out.ok = { U1: out.U1.ok, U2: out.U2.ok, U3: out.U3.ok }; out.all = Object.values(out.ok).every(Boolean) && !out.errs.length;
  console.log(JSON.stringify(out, null, 1)); await b.close(); })();
