// Upload sheets acceptance, Astra fifteenth recheck (page version 13): the frozen Replace job, accepted differences after reopening,
// structural header checks, and read-back of the published files' contents.
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const { execFileSync } = require('child_process');
const [,, url, good, dir, srcDir, workDir] = process.argv;
(async () => {
  const b = await chromium.launch(); const out = {}; const errs = [];
  const IDS = ['daily', 'model_stage', 'model_defect', 'model_daily', 'rework_daily'];
  const page = async ({ holdCanEdit = false, corrupt = null } = {}, pageUrl = url) => {
    const p = await b.newPage({ viewport: { width: 1280, height: 900 } }); p.on('pageerror', (e) => errs.push(e.message));
    await p.addInitScript(({ holdCanEdit, corrupt, IDS }) => {
      window.__db = {}; for (const id of IDS) window.__db['datasets/' + id] = { source: { kind: 'file', url: '/_blob/published-' + id, name: id + '.csv', format: 'csv' }, description: 'published ' + id };
      let n = 0; window.__blobs = {};
      // The store serves what was uploaded at /_blob/<id> (optionally a corrupted copy of one table).
      const realFetch = window.fetch.bind(window);
      window.fetch = async (u, o) => { const m = String(u).match(/\/_blob\/(up\d+)$/); if (!m) return realFetch(u, o);
        let t = window.__blobs[m[1]]; if (t == null) return new Response('', { status: 404 }); if (corrupt && t.startsWith(corrupt)) t = t.replace(/\n(.)/, '\n9$1');
        return new Response(t, { status: 200, headers: { 'content-type': 'text/csv' } }); };
      window.__release = null;
      let asks = 0; const canEdit = () => holdCanEdit && ++asks >= 2 ? new Promise((r) => { window.__release = () => r(true); }) : Promise.resolve(true);   // the button's own check answers; Replace's is held
      window.claude = { use: async (name) => name === 'assets' ? { upload: async (blob) => { const id = 'up' + (n++); window.__blobs[id] = await blob.text(); return { id, url: '/_blob/' + id, sizeBytes: blob.size }; } }
        : name === 'db' ? { doc: (path) => ({ get: async () => ({ data: () => JSON.parse(JSON.stringify(window.__db[path] || null)) }), acquire: async () => ({ acquired: true, version: 1 }),
            update: async (d) => { window.__db[path] = Object.assign({}, window.__db[path], JSON.parse(JSON.stringify(d))); } }) }
        : name === 'user' ? { canEdit } : null };
    }, { holdCanEdit, corrupt, IDS });
    await p.goto(pageUrl); await p.waitForTimeout(800); return p;
  };
  const read = async (p, file) => { await p.evaluate(() => { RJUP.phase = 'reading'; }); await p.setInputFiles('#upload-file', file); await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 180000 });
    return p.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error })); };
  // Plant rule of 30 Nov (setting in CR only): the November register differs by its 342 setting rejects, so the editor confirms.
  const readOk = async (p, file) => { const r = await read(p, file); if (r.phase === 'differs') { await p.check('#upload-accept-diff'); r.accepted = true; } return r; };
  const published = (p) => p.evaluate((IDS) => Object.fromEntries(IDS.map((id) => { const d = window.__db['datasets/' + id]; const bid = d.source.url.replace('/_blob/', '');
    return [id, { url: d.source.url, by: d.updated && d.updated.by, description: d.description, csv: window.__blobs[bid] || null }]; })), IDS);
  const b64 = (f) => fs.readFileSync(f).toString('base64');
  // Version 15 adds the publication's revision id as a last column ("pub"); the table itself is compared without it.
  const stripPub = (t) => { if (!t) return t; const L = t.split('\n'); return /,pub(_[^,]*)?$/.test(L[0]) ? L.map((l) => (l ? l.slice(0, l.lastIndexOf(',')) : l)).join('\n') : t; };

  // Z: Replace on A, the edit-permission answer held; B is chosen (the picker and a programmatic read) while it is held; then released.
  let p = await page({ holdCanEdit: true }); await p.click('#upload-sheets'); await readOk(p, good);
  const aCsv = await p.evaluate(() => RJUP.csv(RJUP.result.daily, RJUP.COLS.daily));
  await p.click('#upload-apply'); await p.waitForFunction(() => typeof window.__release === 'function');
  const pickerDisabled = await p.isDisabled('#upload-file'), applyDisabled = await p.isDisabled('#upload-apply');
  const readDuring = await p.evaluate(async (bb) => { const f = new File([Uint8Array.from(atob(bb), (c) => c.charCodeAt(0))], 'B.xlsm'); await RJUP.read(f); return { phase: RJUP.phase, file: RJUP.result && RJUP.result.fileName }; }, b64(dir + '/single-rework-op.xlsm'));
  await p.evaluate(() => window.__release()); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  let pub = await published(p);
  out.Z_selectionDuringReplace = { pickerDisabled, applyDisabled, readDuring, phase: await p.evaluate(() => RJUP.phase),
    namedA: IDS.every((id) => pub[id].by === 'Upload sheets: ' + path.basename(good)), dailyIsA: stripPub(pub.daily.csv) === aCsv, hasBsCessing: (pub.rework_daily.csv || '').includes('Cessing') };
  // Z2: afterwards B is chosen and replaced: both its files and its metadata are B's.
  await readOk(p, dir + '/single-rework-op.xlsm'); await p.evaluate(() => { window.claude.use = ((u) => async (n) => { const x = await u(n); return n === 'user' ? { canEdit: async () => true } : x; })(window.claude.use); });
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  pub = await published(p);
  out.Z2_thenB = { phase: await p.evaluate(() => RJUP.phase), namedB: IDS.every((id) => pub[id].by === 'Upload sheets: single-rework-op.xlsm'), hasBsCessing: (pub.rework_daily.csv || '').includes('Cessing') };
  await p.close();

  // AA: a workbook with two swapped days is published with the editor's confirmation; the dashboard is then REOPENED on the
  // published tables: Data & KPIs still shows the accepted day-level differences, and the descriptions name them.
  p = await page(); await p.click('#upload-sheets'); const aa = await read(p, dir + '/swapped-days.xlsm');
  const previewDiffers = await p.evaluate(() => RJUP.checkResults.filter((c) => !c.ok).map((c) => c.check + ': ' + (c.note || c.difference)));
  await p.check('#upload-accept-diff'); await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  pub = await published(p); const aaPhase = await p.evaluate(() => RJUP.phase); await p.close();
  fs.rmSync(workDir, { recursive: true, force: true }); fs.mkdirSync(workDir, { recursive: true });
  for (const f of fs.readdirSync(srcDir)) if (f.endsWith('.csv') && !IDS.includes(f.slice(0, -4))) fs.copyFileSync(path.join(srcDir, f), path.join(workDir, f));
  for (const id of IDS) fs.writeFileSync(path.join(workDir, id + '.csv'), pub[id].csv);
  fs.copyFileSync(path.join(srcDir, 'index.html'), path.join(workDir, 'index.html'));
  execFileSync('python3', ['-I', path.join(__dirname, 'build.py'), workDir, path.join(__dirname, 'reopen15.html')]);
  p = await page({}, 'file://' + path.join(__dirname, 'reopen15.html')); await p.click('.rj-tab[data-tab="data"]'); await p.waitForTimeout(500);
  const reopened = await p.evaluate(() => [...document.querySelectorAll('#recon tbody tr')].map((t) => t.innerText.replace(/\s+/g, ' ')).filter((t) => /Differs/.test(t)));
  await p.screenshot({ path: path.join(workDir, 'reopened-data-kpis.png'), fullPage: false }); await p.close();
  out.AA_acceptedDifferencesAfterReopen = { read: aa.phase, previewDiffers, phase: aaPhase, description: pub.daily.description.replace(/^.*?Published/, 'Published'), reopenedDiffering: reopened };

  // AB: the Machine shop CRAM columns moved one place: refused as a STRUCTURAL problem (no confirmation offered).
  p = await page(); await p.click('#upload-sheets'); const ab = await read(p, dir + '/shifted-cram-columns.xlsm');
  out.AB_shiftedColumns = { ...ab, confirmationOffered: await p.isVisible('#upload-accept-diff'), applyDisabled: await p.isDisabled('#upload-apply'),
    stillPublished: Object.values(await published(p)).filter((x) => x.url.includes('published')).length }; await p.close();

  // AD: the received column's heading moved onto the defect area ("RECEIVED" in E3): refused, naming the cell.
  p = await page(); await p.click('#upload-sheets'); const ad = await read(p, dir + '/received-as-defect.xlsm');
  out.AD_receivedAsDefect = { ...ad, confirmationOffered: await p.isVisible('#upload-accept-diff') }; await p.close();

  // AC: the store serves a published file that is not this workbook's table: Replace fails and every source is put back.
  p = await page({ corrupt: 'date,stage,model,processed' }); await p.click('#upload-sheets'); await readOk(p, good);
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.AC_publishedFileDiffers = { phase: await p.evaluate(() => RJUP.phase), error: await p.evaluate(() => RJUP.error),
    stillPublished: Object.values(await published(p)).filter((x) => x.url.includes('published')).length }; await p.close();

  out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
