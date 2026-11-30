// Upload sheets acceptance run (Astra twelfth recheck): known published figures stay intact unless a sound workbook is applied.
const { chromium } = require('playwright'); const fs = require('fs');
const [,, url, good, dir] = process.argv;
(async () => {
  const b = await chromium.launch(); const out = {}; const errs = [];
  const IDS = ['daily', 'model_stage', 'model_defect', 'model_daily', 'rework_daily'];
  const page = async ({ editor = true, failAt = null, commitThenFail = null } = {}) => {
    const p = await b.newPage({ viewport: { width: 1280, height: 900 } }); p.on('pageerror', (e) => errs.push(e.message));
    await p.addInitScript(({ editor, failAt, commitThenFail, IDS }) => {
      window.__db = {}; for (const id of IDS) window.__db['datasets/' + id] = { source: { kind: 'file', url: '/_blob/published-' + id, name: id + '.csv', format: 'csv' }, description: 'published ' + id };
      let n = 0;
      window.__blobs = {};
      window.claude = { use: async (name) => name === 'assets' ? (editor ? { upload: async (blob) => { const id = 'up' + (n++); window.__blobs[id] = await blob.text(); return { id, url: '/_blob/x', sizeBytes: blob.size }; } } : null)
        : name === 'db' ? { doc: (path) => ({ get: async () => ({ data: () => JSON.parse(JSON.stringify(window.__db[path] || null)) }), acquire: async () => ({ acquired: true, version: 1 }),
            update: async (d) => { if (failAt && path === failAt) throw Object.assign(new Error('store_unavailable'), { code: 'store_unavailable' });
              window.__db[path] = Object.assign({}, window.__db[path], JSON.parse(JSON.stringify(d)));
              // Astra thirteenth recheck: the write COMMITS, then its reply is lost (once).
              if (commitThenFail && path === commitThenFail && !window.__lost) { window.__lost = 1; throw Object.assign(new Error('reply lost'), { code: 'network' }); } } }) }
        : name === 'user' ? { canEdit: async () => editor } : null };
    }, { editor, failAt, commitThenFail, IDS });
    await p.goto(url); await p.waitForTimeout(800); return p;
  };
  const sources = (p) => p.evaluate((IDS) => IDS.map((id) => window.__db['datasets/' + id]?.source?.url), IDS);
  const read = async (p, file) => { await p.evaluate(() => { RJUP.phase = 'reading'; }); await p.setInputFiles('#upload-file', file); await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 180000 });
    return p.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error, applyDisabled: document.querySelector('#upload-apply').disabled })); };
  // Plant rule of 30 Nov (setting in CR only): the November register differs by its 342 setting rejects, so the editor confirms.
  const readOk = async (p, file) => { const r = await read(p, file); if (r.phase === 'differs') { await p.check('#upload-accept-diff'); r.accepted = true; } return r; };

  // A: a sound workbook is applied: every source switches; 1 Dec is not part of November.
  let p = await page(); out.buttonForEditor = await p.isVisible('#upload-sheets'); await p.click('#upload-sheets');
  out.A_read = await readOk(p, good);
  out.A_dates = await p.evaluate(() => { const x = RJUP.result; const all = [...x.daily, ...x.model_daily, ...x.rework_daily].map((r) => r.date); return { first: x.daily[0].date, last: x.daily.at(-1).date, outsideNov: all.filter((d) => !d.startsWith('2026-11')).length }; });
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.A_apply = { phase: await p.evaluate(() => RJUP.phase), error: await p.evaluate(() => RJUP.error), switched: (await sources(p)).filter((u) => !u.includes('published')).length };
  await p.close();

  // B: the third switch fails: the first two are put back, nothing mixes, "Replace" can be pressed again.
  p = await page({ failAt: 'datasets/model_defect' }); await p.click('#upload-sheets'); await readOk(p, good);
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.B_failedWrite = { phase: await p.evaluate(() => RJUP.phase), stillPublished: (await sources(p)).filter((u) => u.includes('published')).length, applyEnabled: await p.isEnabled('#upload-apply') };
  await p.evaluate(() => { window.claude.__ok = true; }); await p.evaluate(() => { const use = window.claude.use; window.claude.use = async (n) => { const x = await use(n); if (n !== 'db') return x; return { doc: (path) => { const d = x.doc(path); return { get: d.get, acquire: d.acquire, update: async (v) => { window.__db[path] = Object.assign({}, window.__db[path], JSON.parse(JSON.stringify(v))); } }; } }; }; });
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.B_retry = { phase: await p.evaluate(() => RJUP.phase), switched: (await sources(p)).filter((u) => !u.includes('published')).length };
  await p.close();

  // B2: the third switch COMMITS and its reply is lost: the reader reads back, puts back what changed and reports only a verified state.
  p = await page({ commitThenFail: 'datasets/model_defect' }); await p.click('#upload-sheets'); await readOk(p, good);
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.B2_lostReply = { phase: await p.evaluate(() => RJUP.phase), stillPublished: (await sources(p)).filter((u) => u.includes('published')).length };
  await p.close();

  // I: two workbooks read one after the other on the same open page.
  p = await page(); await p.click('#upload-sheets'); const first = await readOk(p, good); const second = await readOk(p, good);
  out.I_twoReads = { first: first.phase, second: second.phase, error: second.error }; await p.close();

  // J: rejects booked on 30 Nov with no production are kept; the checks then differ (the stage sheets lack them), so replace is blocked.
  p = await page(); await p.click('#upload-sheets'); const mr = await read(p, dir + '/month-end-rejects.xlsm');
  out.J_monthEnd = { ...mr, last: await p.evaluate(() => RJUP.result && RJUP.result.daily.at(-1)), stillPublished: (await sources(p)).filter((u) => u.includes('published')).length };
  await p.close();

  // K: one rework operation in a cause column is kept.
  p = await page(); await p.click('#upload-sheets'); const so = await read(p, dir + '/single-rework-op.xlsm');
  out.K_singleRework = { phase: so.phase, rows: await p.evaluate(() => RJUP.result && RJUP.result.rework_daily.filter((r) => r.subtype === 'Cessing')) }; await p.close();

  // Q: A's third switch commits and loses its reply (rolled back); then B (a different, balanced workbook) is chosen and replaced.
  //    Everything published must be B's: its file name, and its own CSV contents (B has one "Cessing" rework operation; A has none).
  p = await page({ commitThenFail: 'datasets/model_defect' }); await p.click('#upload-sheets'); await readOk(p, good);
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  const qFirst = await p.evaluate(() => RJUP.phase);
  await readOk(p, dir + '/single-rework-op.xlsm'); await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.Q_retryWithAnotherWorkbook = await p.evaluate(() => { const url = window.__db['datasets/rework_daily'].source.url, id = url.replace('/_blob/', '');
    return { phase: RJUP.phase, nameInDescription: /Upload sheets: single-rework-op\.xlsm/.test(JSON.stringify(window.__db['datasets/rework_daily'].updated)),
      publishedHasBsCessing: (window.__blobs[id] || '').includes('Cessing'), allFiveNew: Object.entries(window.__db).filter(([k]) => k.startsWith('datasets/')).every(([, d]) => !d.source.url.includes('published')) }; });
  out.Q_retryWithAnotherWorkbook.firstAttempt = qFirst; await p.close();

  // R: overlapping reads: A's read is slowed and finishes AFTER B's; the page must keep B (name and contents).
  p = await page(); await p.click('#upload-sheets');
  out.R_overlappingReads = await p.evaluate(async ([a, b]) => { const mk = (b64, name) => new File([Uint8Array.from(atob(b64), (c) => c.charCodeAt(0))], name);
    const fa = mk(a, 'A.xlsm'), fb = mk(b, 'B.xlsm'); const orig = RJUP.readWorkbook;
    RJUP.readWorkbook = async (buf) => { if (buf.byteLength === fa.size) await new Promise((r) => setTimeout(r, 2500)); return orig(buf); };
    const ra = RJUP.read(fa); await new Promise((r) => setTimeout(r, 50)); const rb = RJUP.read(fb); await Promise.all([ra, rb]);
    return { phase: RJUP.phase, fileName: RJUP.fileName, resultFile: RJUP.result && RJUP.result.fileName, hasCessing: !!(RJUP.result && RJUP.result.rework_daily.some((r) => r.subtype === 'Cessing')) }; },
    [fs.readFileSync(good).toString('base64'), fs.readFileSync(dir + '/single-rework-op.xlsm').toString('base64')]);
  await p.close();

  // S: rows out of order in the rework sheet (a later row placed before the month-total row): the one operation is still found.
  p = await page(); await p.click('#upload-sheets'); const so2 = await read(p, dir + '/rows-out-of-order.xlsm');
  out.S_rowsOutOfOrder = { phase: so2.phase, cessing: await p.evaluate(() => RJUP.result ? RJUP.result.rework_daily.filter((r) => r.subtype === 'Cessing').length : null) }; await p.close();

  // X: a defect quantity swapped between 1 and 2 Nov (month totals unchanged): the day-by-day check catches it.
  p = await page(); await p.click('#upload-sheets'); const sw = await read(p, dir + '/swapped-days.xlsm');
  out.X_swappedDays = { phase: sw.phase, failing: await p.evaluate(() => (RJUP.checkResults || []).filter((c) => !c.ok).map((c) => c.check + ': ' + (c.note || ''))) }; await p.close();

  // Y: owner instruction: a workbook whose checks differ is published only after the editor ticks the confirmation.
  p = await page(); await p.click('#upload-sheets'); await read(p, dir + '/month-end-rejects.xlsm');
  const yBefore = await p.isEnabled('#upload-apply');
  await p.check('#upload-accept-diff'); const yAfter = await p.isEnabled('#upload-apply');
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.Y_publishWithDifferences = { enabledBeforeTick: yBefore, enabledAfterTick: yAfter, phase: await p.evaluate(() => RJUP.phase),
    description: await p.evaluate(() => window.__db['datasets/daily'].description.slice(-70)), last: await p.evaluate(() => { const id = window.__db['datasets/daily'].source.url.replace('/_blob/', ''); return (window.__blobs[id] || '').trim().split('\n').at(-1); }) };
  await p.close();

  // C–F, L–P and T–W: refused workbooks never change anything and cannot be applied.
  for (const [k, f] of [['C_damagedSheet', 'damaged-sheet.xlsm'], ['D_zipBomb', 'zip-bomb.xlsm'], ['E_textCount', 'text-count.xlsm'], ['F_tooLarge', 'too-large.xlsm'],
    ['L_textDefectCount', 'text-defect-count.xlsm'], ['M_formulaWithoutValue', 'formula-no-value.xlsm'], ['N_fractionalCount', 'fractional-count.xlsm'],
    ['O_badTextReference', 'bad-text-reference.xlsm'], ['P_duplicateCell', 'duplicate-cell.xlsm'],
    ['T_reworkTotalWithoutValue', 'rework-total-no-value.xlsm'], ['U_mergedDefectCells', 'merged-defect-cells.xlsm'], ['V_headingRowMidMonth', 'heading-row-mid-month.xlsm'], ['W_secondNovemberBlock', 'second-november-block.xlsm']]) {
    p = await page(); await p.click('#upload-sheets'); const t0 = Date.now(); const r = await read(p, dir + '/' + f);
    out[k] = { ...r, seconds: Math.round((Date.now() - t0) / 1000), stillPublished: (await sources(p)).filter((u) => u.includes('published')).length };
    await p.close();
  }

  // G: 1904 date system: Rej. Trends dates read the same as in the 1900 original.
  p = await page();
  out.G_date1904 = await p.evaluate(async ([a, c]) => { const rd = async (u) => { const buf = Uint8Array.from(atob(u), (ch) => ch.charCodeAt(0)).buffer; const wb = await RJUP.readWorkbook(buf); const g = await wb.grid('Rej. Trends', 120, 20);
      return g.slice(40, 100).filter((r) => typeof r[0] === 'number' && r[0] > 30000).map((r) => wb.isoOf(r[0])); };
    const x = await rd(a), y = await rd(c); return { rows: x.length, same: JSON.stringify(x) === JSON.stringify(y), first: y[0] }; }, [fs.readFileSync(good).toString('base64'), fs.readFileSync(dir + '/date1904-trends-only.xlsm').toString('base64')]).catch((e) => ({ error: String(e) }));
  await p.close();

  // H: a non-editor: no button, and the apply path refuses.
  p = await page({ editor: false }); out.H_nonEditor = { buttonVisible: await p.isVisible('#upload-sheets') };
  out.H_nonEditor.apply = await p.evaluate(async () => { RJUP.result = { daily: [{ date: '2026-11-01' }] }; RJUP.checkResults = []; await RJUP.apply(); return { phase: RJUP.phase, error: RJUP.error }; });
  out.H_nonEditor.stillPublished = (await sources(p)).filter((u) => u.includes('published')).length; await p.close();

  out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
