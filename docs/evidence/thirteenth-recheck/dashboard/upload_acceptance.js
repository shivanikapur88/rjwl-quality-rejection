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
      window.claude = { use: async (name) => name === 'assets' ? (editor ? { upload: async () => ({ id: 'up' + (n++), url: '/_blob/x' }) } : null)
        : name === 'db' ? { doc: (path) => ({ get: async () => ({ data: () => JSON.parse(JSON.stringify(window.__db[path] || null)) }),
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

  // A: a sound workbook is applied: every source switches; 1 Dec is not part of November.
  let p = await page(); out.buttonForEditor = await p.isVisible('#upload-sheets'); await p.click('#upload-sheets');
  out.A_read = await read(p, good);
  out.A_dates = await p.evaluate(() => { const x = RJUP.result; const all = [...x.daily, ...x.model_daily, ...x.rework_daily].map((r) => r.date); return { first: x.daily[0].date, last: x.daily.at(-1).date, outsideNov: all.filter((d) => !d.startsWith('2026-11')).length }; });
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.A_apply = { phase: await p.evaluate(() => RJUP.phase), error: await p.evaluate(() => RJUP.error), switched: (await sources(p)).filter((u) => !u.includes('published')).length };
  await p.close();

  // B: the third switch fails: the first two are put back, nothing mixes, "Replace" can be pressed again.
  p = await page({ failAt: 'datasets/model_defect' }); await p.click('#upload-sheets'); await read(p, good);
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.B_failedWrite = { phase: await p.evaluate(() => RJUP.phase), stillPublished: (await sources(p)).filter((u) => u.includes('published')).length, applyEnabled: await p.isEnabled('#upload-apply') };
  await p.evaluate(() => { window.claude.__ok = true; }); await p.evaluate(() => { const use = window.claude.use; window.claude.use = async (n) => { const x = await use(n); if (n !== 'db') return x; return { doc: (path) => { const d = x.doc(path); return { get: d.get, update: async (v) => { window.__db[path] = Object.assign({}, window.__db[path], JSON.parse(JSON.stringify(v))); } }; } }; }; });
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.B_retry = { phase: await p.evaluate(() => RJUP.phase), switched: (await sources(p)).filter((u) => !u.includes('published')).length };
  await p.close();

  // B2: the third switch COMMITS and its reply is lost: the reader reads back, puts back what changed and reports only a verified state.
  p = await page({ commitThenFail: 'datasets/model_defect' }); await p.click('#upload-sheets'); await read(p, good);
  await p.click('#upload-apply'); await p.waitForFunction(() => ['done', 'partial', 'failed'].includes(RJUP.phase));
  out.B2_lostReply = { phase: await p.evaluate(() => RJUP.phase), stillPublished: (await sources(p)).filter((u) => u.includes('published')).length };
  await p.close();

  // I: two workbooks read one after the other on the same open page.
  p = await page(); await p.click('#upload-sheets'); const first = await read(p, good); const second = await read(p, good);
  out.I_twoReads = { first: first.phase, second: second.phase, error: second.error }; await p.close();

  // J: rejects booked on 30 Nov with no production are kept; the checks then differ (the stage sheets lack them), so replace is blocked.
  p = await page(); await p.click('#upload-sheets'); const mr = await read(p, dir + '/month-end-rejects.xlsm');
  out.J_monthEnd = { ...mr, last: await p.evaluate(() => RJUP.result && RJUP.result.daily.at(-1)), stillPublished: (await sources(p)).filter((u) => u.includes('published')).length };
  await p.close();

  // K: one rework operation in a cause column is kept.
  p = await page(); await p.click('#upload-sheets'); const so = await read(p, dir + '/single-rework-op.xlsm');
  out.K_singleRework = { phase: so.phase, rows: await p.evaluate(() => RJUP.result && RJUP.result.rework_daily.filter((r) => r.subtype === 'Cessing')) }; await p.close();

  // C–F and L–P: refused workbooks never change anything and cannot be applied.
  for (const [k, f] of [['C_damagedSheet', 'damaged-sheet.xlsm'], ['D_zipBomb', 'zip-bomb.xlsm'], ['E_textCount', 'text-count.xlsm'], ['F_tooLarge', 'too-large.xlsm'],
    ['L_textDefectCount', 'text-defect-count.xlsm'], ['M_formulaWithoutValue', 'formula-no-value.xlsm'], ['N_fractionalCount', 'fractional-count.xlsm'],
    ['O_badTextReference', 'bad-text-reference.xlsm'], ['P_duplicateCell', 'duplicate-cell.xlsm']]) {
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
