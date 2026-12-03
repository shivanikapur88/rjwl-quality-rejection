// Dashboard v22 (Astra's v21 review), reader and calendar on SYNTHETIC workbooks:
// W1 the base synthetic workbook reads as before (same differing checks).
// W2 the Rej. Trends row of 2 Sep removed, stage sheets kept: the workbook is REFUSED, naming 2 Sep and the sheets.
// W3 a blank GDC production cell on a machining day (5 Sep) and a blank CRAM cell on a machining day (8 Sep): the reader keeps the
//    cells blank; published as tables, the calendar shows both as UNKNOWN (naming the blank input), never "0% (no casting)" or
//    "within target", and the trend has no value on those days.
const { chromium } = require('playwright'); const fs = require('fs'); const path = require('path'); const { execFileSync } = require('child_process');
const [,, pageUrl, base, drop2, blank, synDir, work] = process.argv;
(async () => {
  const b = await chromium.launch(); const errs = []; const out = {};
  const open = async (url) => { const p = await b.newPage({ viewport: { width: 1366, height: 900 } }); p.on('pageerror', (e) => errs.push(e.message));
    await p.addInitScript(() => { window.claude = { use: async (n) => (n === 'user' ? { canEdit: async () => true } : n === 'assets' ? {} : null) }; });
    await p.goto(url); await p.waitForTimeout(500); return p; };
  const read = async (p, file) => { await p.evaluate(() => { document.querySelector('#upload-sheets').hidden = false; }); await p.click('#upload-sheets'); await p.setInputFiles('#upload-file', file);
    await p.waitForFunction(() => ['checked', 'differs', 'error'].includes(RJUP.phase), null, { timeout: 60000 });
    return p.evaluate(() => ({ phase: RJUP.phase, error: RJUP.error, differing: (RJUP.checkResults || []).filter((c) => !c.ok).map((c) => c.check) })); };
  let p = await open(pageUrl); out.W1_base = await read(p, base); await p.close();
  p = await open(pageUrl); out.W2_missingRegisterDay = await read(p, drop2); await p.close();
  p = await open(pageUrl); out.W3_blankCells = await read(p, blank);
  const daily = await p.evaluate(() => ({ csv: RJUP.csv(RJUP.result.daily, RJUP.COLS.daily), d5: RJUP.result.daily.find((r) => r.date === '2026-09-05'), d8: RJUP.result.daily.find((r) => r.date === '2026-09-08') }));
  out.W3_blankCells.readerKeepsBlank = daily.d5.gdc_production === null && daily.d8.cram === null; await p.close();
  fs.mkdirSync(work, { recursive: true }); for (const f of fs.readdirSync(synDir)) if (f.endsWith('.csv') || f === 'index.html') fs.copyFileSync(path.join(synDir, f), path.join(work, f));
  fs.writeFileSync(path.join(work, 'daily.csv'), daily.csv);
  const html = path.join(path.dirname(pageUrl.replace('file://', '')), 'v22_blank.html'); execFileSync('python3', ['-I', path.join(__dirname, 'build.py'), work, html]);
  p = await open('file://' + html);
  out.W3_calendar = await p.evaluate(() => { const days = RJ.calDays(), r5 = days.find((d) => d.date === '2026-09-05').r, r8 = days.find((d) => d.date === '2026-09-08').r;
    const cell = (r, d) => { const c = RJ.calCell(r, d); return c.state + (c.why ? ' (' + c.why + ')' : ''); };
    const dd = dash.data('days').data, t5 = dd.find((r) => r.date === '2026-09-05'), t8 = dd.find((r) => r.date === '2026-09-08');
    RJ.state.calDay = '2026-09-05'; dash.draw('calDetail'); const det = document.querySelector('[data-draw="calDetail"]').textContent;
    return { sep5_overall: cell(r5, 'Overall'), sep5_cr: cell(r5, 'CR'), sep5_mr: cell(r5, 'MR'), sep8_cram: cell(r8, 'CRAM'), sep8_overall: cell(r8, 'Overall'), sep8_mr: cell(r8, 'MR'),
      trend_sep5_overall: t5.overall_pct, trend_sep5_cr: t5.cr_pct, trend_sep8_cram: t8.cram_pct, detailNamesBlank: /GDC production blank/.test(det) }; });
  await p.close();
  const c = out.W3_calendar;
  out.ok = out.W1_base.phase === 'differs' && out.W1_base.differing.length === 4
    && out.W2_missingRegisterDay.phase === 'error' && /2 Sep/.test(out.W2_missingRegisterDay.error) && /Rej\. Trends has no row/.test(out.W2_missingRegisterDay.error)
    && out.W3_blankCells.readerKeepsBlank && /^missing \(GDC production blank\)/.test(c.sep5_overall) && /^missing \(GDC production blank\)/.test(c.sep5_cr)
    && /^missing \(CRAM rejects blank\)/.test(c.sep8_cram) && /^missing \(CRAM rejects blank\)/.test(c.sep8_overall) && /^(above|within)/.test(c.sep5_mr) && /^(above|within)/.test(c.sep8_mr)
    && c.trend_sep5_overall === null && c.trend_sep5_cr === null && c.trend_sep8_cram === null && c.detailNamesBlank;
  out.pageErrors = errs; console.log(JSON.stringify(out, null, 1)); await b.close();
})();
