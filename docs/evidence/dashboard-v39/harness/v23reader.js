// Dashboard v23 (Astra's review of v22), reader, month rule and calendar on SYNTHETIC workbooks (tools/make_synthetic_workbook.py):
// W1 base reads as before. W2 a register day removed → refused. W3 blank GDC production (5 Sep) / CRAM (8 Sep) → unknown in the calendar.
// W4a register day 2 removed, stage day cleared, a PT row WITHOUT a model carrying quantities → refused, the cell named.
// W4b … a named GDC row with ONLY its Rej. Qty → refused. W4c … a model row with only a NOTE in PT column AC → not stage activity.
// W4d a register day row whose Rej. Qty is filled but its defects are not → refused (total is not its defects + warm-up).
// W5 blank warm-up on 16 Sep (setting left out that day) → CR unresolved, never "exact"; an all-blank register row (21 Sep) → unknown.
// W6 month rule: with blank inputs the official month rate is withheld (pct null) and the matched-days rate and omitted quantities are
//    given; departments without blanks keep their rate; the KPI pill and the upload preview say "incomplete".
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const { execFileSync } = require('child_process');
const [,, pageUrl, wbDir, synDir, work] = process.argv;
const W = (n) => path.join(wbDir, n + '.xlsx');
(async () => {
  const b = await chromium.launch(); const errs = []; const out = {};
  const open = async (url) => { const p = await b.newPage({ viewport: { width: 1366, height: 900 } }); p.on('pageerror', (e) => errs.push(e.message));
    await p.addInitScript(() => { window.claude = { use: async (n) => (n === 'user' ? { canEdit: async () => true, id: async () => 'u-test-editor' } : n === 'assets' ? {} : null) }; });
    await p.goto(url); await p.waitForTimeout(400); return p; };
  const read = async (p, file) => { await p.evaluate(() => { document.querySelector('#upload-sheets').hidden = false; }); await p.click('#upload-sheets'); await p.setInputFiles('#upload-file', file);
    await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 60000 });
    return p.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error, differing: (RJUP.checkResults || []).filter((c) => !c.ok).map((c) => c.check),
      preview: (document.querySelector('[data-draw="uploadStatus"]') || {}).textContent || '' })); };
  const readOnly = async (name) => { const p = await open(pageUrl); const r = await read(p, W(name)); await p.close(); return r; };
  // a page built from the synthetic tables with the daily table the reader made from a workbook (as Replace would publish it)
  const publishDaily = async (name, tag) => { const p = await open(pageUrl); const r = await read(p, W(name)); const csv = await p.evaluate(() => RJUP.csv(RJUP.result.daily, RJUP.COLS.daily)); await p.close();
    const dir = path.join(work, tag); fs.mkdirSync(dir, { recursive: true }); for (const f of fs.readdirSync(synDir)) if (f.endsWith('.csv') || f === 'index.html' || /\.(js|css)$/.test(f)) fs.copyFileSync(path.join(synDir, f), path.join(dir, f));
    fs.writeFileSync(path.join(dir, 'daily.csv'), csv); const html = path.join(path.dirname(pageUrl.replace('file://', '')), `v23_${tag}.html`);
    execFileSync('python3', ['-I', path.join(__dirname, 'build.py'), dir, html]); return { read: r, url: 'file://' + html }; };

  out.W1_base = await readOnly('base');
  out.W2_missingRegisterDay = await readOnly('drop2');
  out.W4a_noModelQuantities = await readOnly('scanA');
  out.W4b_totalOnlyOnMissingDay = await readOnly('scanB');
  out.W4c_noteOutsideQuantityColumns = await readOnly('scanC');
  out.W4d_totalOnlyOnRegisterDay = await readOnly('totalOnly');
  for (const k of Object.keys(out)) delete out[k].preview;

  let pub = await publishDaily('blank', 'blank'); let p = await open(pub.url);
  out.W3_W6_blank = { preview: pub.read.preview.match(/(CR|MR|CRAM|Overall)(?:Incomplete: [\d, ]+ \w+ blank · (?:matched days [\d.]+%|no production on the complete days)|[^A-Z]{0,60})/g), ...(await p.evaluate(() => {
    const days = RJ.calDays(), cell = (d, k) => { const c = RJ.calCell(days.find((x) => x.date === d).r, k); return c.state + (c.why ? ' (' + c.why + ')' : ''); };
    const mtd = Object.fromEntries(dash.data('mtd').data.map((r) => [r.dept, r]));
    return { sep5_overall: cell('2026-09-05', 'Overall'), sep8_cram: cell('2026-09-08', 'CRAM'), mtd: Object.fromEntries(Object.entries(mtd).map(([k, r]) => [k, { pct: r.pct, partial: r.partial_pct, incomplete: r.incomplete_days, omittedRejects: r.omitted_rejects, omittedProduced: r.omitted_produced }])),
      pillOverall: document.querySelector('[data-draw="pill"][data-dept="Overall"]').textContent, pillMR: document.querySelector('[data-draw="pill"][data-dept="MR"]').textContent,
      kpiOverall: document.querySelector('#kpis [data-draw="kpi"][data-dept="Overall"]').textContent }; })) };
  await p.close();
  pub = await publishDaily('blank2', 'blank2'); p = await open(pub.url);
  out.W5_blankWarmUpAndRow = await p.evaluate(() => { const days = RJ.calDays(), r16 = days.find((x) => x.date === '2026-09-16').r, r21 = days.find((x) => x.date === '2026-09-21').r;
    const cd = dash.data('crdays').data.find((r) => r.date === '2026-09-16'); const c21 = RJ.calCell(r21, 'Overall');
    return { sep16_cr: cd ? cd.status : 'not listed', sep16_added: r16.setting_added, sep21_overall: c21.state + (c21.why ? ' (' + c21.why + ')' : ''), mtdOverallPct: dash.data('mtd').data.find((r) => r.dept === 'Overall').pct }; });
  await p.close();

  // W5b (Astra's exact case): 16 Sep warm-up blank and the register CR equal to the casting defects only; that day has setting. Read with
  // warm-up as 0, the register would look like "setting left out" and 3 setting rejects would be added: it must stay UNRESOLVED.
  pub = await publishDaily('blank3', 'blank3'); p = await open(pub.url);
  out.W5b_exactOnAssumedZero = await p.evaluate(() => { const cd = dash.data('crdays').data.find((r) => r.date === '2026-09-16'); const r16 = dash.data('calendar').data.find((r) => r.date === '2026-09-16');
    return { status: cd ? cd.status : 'not listed', added: r16.setting_added, setting: r16.setting, crRegister: r16.cr_register, crPlantRule: r16.cr }; });
  await p.close();
  const o = out, m = o.W3_W6_blank.mtd;
  o.ok = o.W1_base.phase === 'differs' && o.W1_base.differing.length === 4
    && o.W2_missingRegisterDay.phase === 'error' && /2 Sep but Rej\. Trends has no row/.test(o.W2_missingRegisterDay.error)
    && o.W4a_noModelQuantities.phase === 'error' && /PT has entries on 2 Sep/.test(o.W4a_noModelQuantities.error) && /quantities with no model: PT!E44/.test(o.W4a_noModelQuantities.error)
    && o.W4b_totalOnlyOnMissingDay.phase === 'error' && /GDC Stage has entries on 2 Sep/.test(o.W4b_totalOnlyOnMissingDay.error)
    // v39: the note is still not stage activity (PT is never named); the workbook is refused only for its 2 Sep rework with no register row
    && (o.W4c_noteOutsideQuantityColumns.phase !== 'error' || (!/PT/.test(o.W4c_noteOutsideQuantityColumns.error) && /^The workbook cannot be used as it is: Detailed Rework Data has rework on 2 Sep but Rej\. Trends has no row for that day\.$/.test(o.W4c_noteOutsideQuantityColumns.error)))
    && o.W4d_totalOnlyOnRegisterDay.phase === 'error' && /GDC Stage!AE44: Rej\. Qty 7 is not its defects \+ warm-up \(0\)/.test(o.W4d_totalOnlyOnRegisterDay.error)
    && /^missing \(GDC production blank\)/.test(o.W3_W6_blank.sep5_overall) && /^missing \(CRAM rejects blank\)/.test(o.W3_W6_blank.sep8_cram)
    && m.Overall.pct === null && m.Overall.partial > 0 && m.Overall.incomplete === '2026-09-05 2026-09-08' && m.CR.pct === null && m.CR.incomplete === '2026-09-05'
    && m.CRAM.pct === null && m.CRAM.incomplete === '2026-09-08' && m.MR.pct !== null && m.Overall.omittedRejects > 0
    && /^Incomplete: 5, 8 Sep blank · matched days/.test(o.W3_W6_blank.pillOverall) && !/Incomplete/.test(o.W3_W6_blank.pillMR) && o.W3_W6_blank.kpiOverall === '—'
    && o.W3_W6_blank.preview.some((t) => /^CRIncomplete: 5 Sep blank · matched days \d/.test(t))   /* v38: the dashboard's own wording (Astra, review of v37) */ && o.W3_W6_blank.preview.some((t) => /^MR\d/.test(t))
    && o.W5_blankWarmUpAndRow.sep16_cr === 'unresolved' && o.W5_blankWarmUpAndRow.sep16_added === 0 && /^missing \(register row blank\)/.test(o.W5_blankWarmUpAndRow.sep21_overall) && o.W5_blankWarmUpAndRow.mtdOverallPct === null
    && o.W5b_exactOnAssumedZero.status === 'unresolved' && o.W5b_exactOnAssumedZero.added === 0 && o.W5b_exactOnAssumedZero.setting > 0 && o.W5b_exactOnAssumedZero.crPlantRule === o.W5b_exactOnAssumedZero.crRegister;
  out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
