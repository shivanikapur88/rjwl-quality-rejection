// R128: the Morning, Period and Management screens and two dashboard cards, with synthetic answers. Every asset comes from this checkout.
//   node r128-reports.cjs REPORT.json      REPORT.json: the monthly management report of the synthetic examples
// D2 a part of the plant is never held against the plant's 5% target · D7 a missing casting count is not zero · D8 counted rejects are not "left out"
// L15, L16 the dashboard names its basis · L18 the short print holds no booking numbers · L19 a cut table says so · W10 C long lists on demand
const fs = require('node:fs'), path = require('node:path'), assert = require('node:assert/strict'), { chromium } = require('playwright');
const root = path.resolve(__dirname, '../../../src/Quality.Api/wwwroot'), origin = 'http://127.0.0.1:5196', day = '2036-09-29';
const full = JSON.parse(fs.readFileSync(process.argv[2], 'utf8')); full.stamp = 'a';
const LONG = 'Bookings behind cavity rejection', kept = t => t.rows.length <= 300 || t.name === 'MR detail';
const rowsOf = name => full.tables.flatMap(t => [t, ...t.breakdown]).find(t => t.name === name).rows.length;
assert(rowsOf(LONG) > 300);
const onDemand = r => ({ ...r, tables: r.tables.map(t => ({ ...t, breakdown: t.breakdown.map(b => kept(b) ? b : { ...b, rows: [], omittedRows: b.rows.length }) })) });
const rate = (name, rejects, production) => ({ name, rejects, production, rate: Math.round(rejects / production * 10000) / 100, basis: 'synthetic basis', exclusions: ['1 missing count: 2 rejects on a day without a count.'] });
(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    const page = await browser.newPage({ serviceWorkers: 'block', viewport: { width: 1200, height: 900 } }), errors = [], asked = [];
    page.on('pageerror', e => errors.push(e.message));
    let role = 'PlantQualityManager', part = false, cncOnly = false, confirmed = true, next = full, loss, calculation = 'stage-wise-1', hold = null, run = null;
    const scope = () => ({ wholePlant: !part, shops: part ? [cncOnly ? 'Machining' : 'Casting'] : [], castingInScope: !cncOnly, machiningInScope: !part || cncOnly, rejectsCounted: true });
    const some = () => cncOnly ? [{ ...rate('Overall', 5, 1), production: null, rate: null }, { ...rate('CR', 0, 1), production: null, rate: null }, { ...rate('MR', 5, 1), production: null, rate: null }] : [rate('CR', 7, 200), rate('Overall', 9, 200), ...(part ? [{ ...rate('MR', 0, 1), production: null, rate: null }] : [])];
    await page.addInitScript(() => { if (location.protocol === 'http:') sessionStorage.setItem('qr.dashboard.session', JSON.stringify({ userId: 47, token: 'synthetic', role: 'Supervisor', gen: '0' })); });
    await page.route('**/*', async r => {
      const u = new URL(r.request().url()), k = u.pathname, json = j => r.fulfill({ json: j });
      if (u.origin !== origin) return r.abort();
      if (/^\/(dashboard|register)\//.test(k)) return r.fulfill({ path: path.join(root, k.endsWith('/') ? k + 'index.html' : k) });
      if (k.endsWith('/register/context')) return json({ calendar: { productionDate: day, currentShift: 'S1', shifts: [{ shiftCode: 'S1' }, { shiftCode: 'S2' }] },
        context: { userId: 47, displayName: 'Synthetic reviewer', registerRole: role, synthetic: true, confirmedRules: true, stations: [], shops: [{ id: 1, code: 'GDC', name: 'Casting' }], alternates: [], people: [] } });
      if (k.endsWith('/reports/management')) {
        const lists = u.searchParams.get('lists'); asked.push(lists || 'complete'); if (!lists && hold) await hold;
        return next ? json(lists === 'on-demand' ? onDemand(next) : next) : r.fulfill({ status: 503, json: { message: 'Synthetic service unavailable' } });
      }
      if (k.endsWith('/reports/morning')) return json({ date: day, source: 'Synthetic', provisional: false, rates: some(), openShifts: [], topDefects: [], leakage: [], reworkOperations: {}, awaitingApproval: 0, returned: 0, ...scope() });
      if (k.endsWith('/reports/period')) return json({ from: day, to: day, source: 'Synthetic', view: 'Approved', wip: [], rates: some(), excluded: ['1 missing count: 2 rejects on a day without a count.'], ...scope(),
        dies: [['SYN 1', 2500, 25, 1, false], ['SYN 2', null, 4, null, true], ['SYN 3', 0, 1, null, true], ['SYN 4', 90, 1, 1.11, true]].map(([die, wheelsCast, castingOriginRejects, rate, provisional]) => ({ die, wheelsCast, castingOriginRejects, rate, provisional })) });
      if (k.endsWith('/reports/shift-map')) return json({ byReported: [], notes: [], balanced: true });
      if (k.endsWith('/casting-loss')) return json(loss);
      if (k.endsWith('/reconciliation')) return json({ header: { ...header, calculation }, date: day, shift: null, shiftNote: '', dayStatus: 'Normal', dayLabel: 'Synthetic', rows: [], period: { from: day, to: day, castingRejects: 6, machiningRejects: 2, cram: 1, gdcProduction: 200, overallRate: .045,
        daysWithRegister: 1, noCastingDays: 0, noCastingRejects: 0, awaitingRegister: [], days: [], unresolvedCrDays: 0, missingCountRejects: 0, missingCountDays: [], missingRejectionDays: [], missingRejectionDaysGdc: 0 } });
      if (/\/register\/reconciliations/.test(k) && run) return json(/reconciliations\/[0-9a-f-]+$/.test(k) ? run : [run]);
      if (k.startsWith('/api/register/')) return json(k.endsWith('/me') ? { registerRole: role } : []);
      return r.fulfill({ status: 503, json: { message: 'Synthetic service unavailable' } });
    });
    const header = { from: day, to: day, periodFrom: day, periodTo: day, dataThrough: day, revision: '12345678', source: 'Synthetic', notes: [], missing: [] };
    const open = async view => { await page.goto('about:blank'); await page.goto(`${origin}/register/#view=${view}`); };
    const card = async title => { const c = page.locator('section.card').filter({ has: page.getByRole('heading', { name: title }) }); await c.first().waitFor({ timeout: 8000 }).catch(async e => { throw new Error(`${title}: ${(await page.locator('body').innerText()).slice(0, 700)} ${errors}`, { cause: e }); }); return c.first().innerText(); };

    for (const [view, title] of [['morning', /Rates, with the working/i], ['period', /^Rates \(/]]) {
      part = true; await open(view); let text = await card(title);
      assert.match(text, /Overall, your shops only/i); assert.match(text, /Rejects booked in Casting\. This is not the plant figure, so the 5% target does not apply\./); assert.doesNotMatch(text, /the 5% target$|Within|Above/m); assert.match(text, /4\.50%/);
      part = false; await open(view); text = await card(title);
      assert.match(text, /Within the 5% target/); assert.doesNotMatch(text, /your shops only/i);
      const all = await page.locator('#app').innerText(); assert.match(all, /Counts missing\. The rejects are in the rates\./i); assert.doesNotMatch(all, /Left out of the rates/i);
    }
    // R129: without a casting shop no casting count is missing; a count of their own shop still is
    part = cncOnly = true; await open('period'); let own = await card(/^Rates \(/); assert.equal((own.match(/Casting is not in your shops/gi) || []).length, 2, own); assert.equal((own.match(/Count missing/gi) || []).length, 1, own); part = cncOnly = false; await open('period'); await card(/^Rates \(/);
    // nor are there "0 rejects" of a stage that is not theirs, in either direction, and a die without a casting count says why
    for (const [cnc, no, yes] of [[true, 'Casting is not in your shops', 1], [false, 'Machining is not in your shops', 0]]) { part = true; cncOnly = cnc; await open('period'); own = await card(/^Rates \(/); assert.doesNotMatch(own, /\b0 rejects/, own); assert.match(own, new RegExp(no, 'i')); assert.equal((own.match(/Count missing/gi) || []).length, yes, own);
      const die = await page.locator('table').filter({ hasText: 'SYN 2' }).locator('tbody tr').nth(1).innerText(); assert.match(die, cnc ? /Casting is not in your shops/ : /Count missing/); }
    part = cncOnly = false; await open('period'); await card(/^Rates \(/);
    const dies = await page.locator('table').filter({ hasText: 'SYN 2' }).locator('tbody tr').evaluateAll(rows => rows.map(r => [...r.cells].map(c => c.textContent)));
    assert.deepEqual(dies.map(d => [d[1], d[4]]), [['2,500', 'Enough exposure'], ['–', 'Count missing'], ['0', 'No wheels cast'], ['90', 'Provisional (under 2,000)']]);
    console.log('PASS Morning and Period: a part of the plant has no plant verdict, counted rejects are not "left out", a missing casting count is not zero');

    role = 'Management';
    const panel = page.locator('.mgPanel').first(), section = panel.locator('[data-section="Die-wise rejection"]'), more = section.locator('button.mgRows').last();
    const table = section.locator(`table[aria-label="${LONG}"] tbody tr`);
    const manage = async () => { asked.length = 0; await open('management'); await panel.waitFor(); await section.locator('summary').click(); };
    await manage(); assert.deepEqual(asked, ['on-demand']); assert.equal(await more.innerText(), `Show ${rowsOf(LONG)} rows`); assert.equal(await table.count(), 0);
    await page.evaluate(() => { window.printed = []; window.print = () => { const c = document.querySelector('.mgPrint'); window.printed.push({ text: c.textContent, ids: /[0-9a-f]{8}-[0-9a-f]{4}-/.test(c.textContent), hint: !!c.querySelector('.scroll-hint'), rows: Object.fromEntries([...c.querySelectorAll('table')].map(t => [t.getAttribute('aria-label'), t.tBodies[0].rows.length])) }); }; });
    await panel.getByRole('button', { name: 'Print summary' }).click();
    const brief = await page.evaluate(() => window.printed.pop()); assert.equal(brief.ids, false); assert(brief.text.includes(`${rowsOf(LONG)} rows. See the Excel report.`)); assert(brief.text.includes(`${rowsOf('Rejects on days without a count')} rows. See the Excel report.`)); assert.deepEqual(asked, ['on-demand']);
    let release; hold = new Promise(done => release = done);
    await more.click(); const print = panel.getByRole('button', { name: 'Print or save PDF' }); await print.click(); await print.click(); release(); hold = null;   // the list and the print wait for one read, and a second press prints nothing more
    await page.waitForFunction(() => window.printed.length > 0); await page.waitForTimeout(300); assert.equal(await page.evaluate(() => window.printed.length), 1, 'printed once'); const complete = await page.evaluate(() => window.printed.pop());
    assert.deepEqual(asked, ['on-demand', 'complete']); assert.equal(await table.count(), rowsOf(LONG));
    for (const t of full.tables.flatMap(t => [t, ...t.breakdown])) if (t.rows.length) assert.equal(complete.rows[t.name], t.rows.length, t.name);
    // a table that is cut at the edge says so, also in a section opened later; paper has no such line
    await page.setViewportSize({ width: 420, height: 900 }); await panel.locator('[data-section="Stage-wise calculation"] summary').click();
    await panel.locator('[data-section="Stage-wise calculation"] .scroll-hint').first().waitFor(); assert.equal(complete.hint, false);
    await panel.getByRole('button', { name: 'Print summary' }).click(); assert.equal(await page.evaluate(() => window.printed.pop().hint), false); await page.setViewportSize({ width: 1200, height: 900 });
    // a booking changed in between: the whole report is read again and says so; no list of another moment is shown
    next = full; await manage(); next = { ...full, stamp: 'b' }; await more.click(); await panel.getByText('Bookings changed after this report was opened.').waitFor(); await section.locator('summary').click(); assert.equal(await table.count(), 0);
    await more.click(); await table.first().waitFor(); assert.equal(await table.count(), rowsOf(LONG)); assert.equal(await panel.locator('.mgSay').innerText(), '', 'done as it asked');
    // the service is away: the reason stands on the screen, nothing is printed, and the list can be asked for again
    next = full; await manage(); next = null; await page.evaluate(() => { window.printed = []; window.print = () => window.printed.push(1); }); await panel.getByRole('button', { name: 'Print or save PDF' }).click();
    await panel.locator('.mgSay').filter({ hasText: /\S/ }).waitFor(); assert.equal(await page.evaluate(() => window.printed.length), 0); next = full; await more.click(); await table.first().waitFor();
    // R129: a list that cannot be read says so where it was asked for too; no "null" beside the buttons, also without the short print; no heading without its chart on paper
    await manage(); next = null; await more.click(); await page.locator('#toast').filter({ hasText: /\S/ }).waitFor({ timeout: 5000 }); assert.equal(await page.locator('#toast').innerText(), await panel.locator('.mgSay').innerText()); next = full;
    for (const c of [true, false]) { next = { ...full, confirmedRules: c }; await manage(); assert.doesNotMatch(await panel.evaluate(p => [...p.childNodes].filter(n => n.nodeType === 3).map(n => n.textContent).join('')), /\S/, 'stray text, confirmedRules ' + c); }
    next = full; await manage(); if (await panel.locator('.mgTrendHead').count()) { await page.emulateMedia({ media: 'print' }); assert.equal(await panel.evaluate(p => { const c = p.cloneNode(true), w = document.createElement('div'); w.className = 'mgPrint'; w.append(c); document.body.append(w); const h = getComputedStyle(c.querySelector('.mgTrendHead')).display; w.remove(); return h; }), 'none'); await page.emulateMedia({ media: null }); }
    else throw new Error('the example has no trend chart');
    // R129: the coverage tile and a wheel without a model or machine are said in Hindi like the rest
    const bare = structuredClone(full), at = bare.tables[0].columns.indexOf('Coverage'), heat = bare.tables.find(t => t.name === 'Machine defect heatmap'); assert(at > 0); bare.tables[0].rows[0][at] = 'Missing production'; heat.rows[0][0] = 'Unassigned'; next = bare;
    await page.evaluate(() => localStorage.setItem('qr.register.lang', 'hi')); await manage(); assert.match(await panel.locator('.mgStats').last().innerText(), /उत्पादन दर्ज नहीं है/); const cells = await panel.locator('[data-section="Machine defect heatmap"] tbody').first().evaluate(b => b.textContent); assert(cells.includes('दर्ज नहीं') && !cells.includes('Unassigned'));
    await page.evaluate(() => localStorage.setItem('qr.register.lang', 'en')); next = full;
    console.log(`PASS Management: ${(JSON.stringify(onDemand(full)).length / 1024).toFixed(0)} kB opens the screen instead of ${(JSON.stringify(full).length / 1024).toFixed(0)}, lists and the complete print come from one more read, the short print has no booking numbers`);

    // R129: a reconciliation stored before R128 says nothing about its workbook, so nothing is said about it; a new one that is not clear says so. "No figures" has its Hindi
    role = 'PlantQualityManager';
    const stored = extra => ({ id: '11111111-1111-1111-1111-111111111111', month: '2036-09', runBy: 6, runAt: '2036-09-29T05:00:00Z', fileName: 'SYN_DPR.xlsx', fileSha256: 'a'.repeat(64), agree: 40, differs: 0, registerOnly: 0, sheetOnly: 0, controls: 0, monthComplete: true, verdict: 'synthetic',
      detail: { lines: [], notes: [], coverage: [{ date: day, coverage: 'Compared' }], controls: [], daysCompared: [day], daysWithDifferences: [], periodComplete: true, allAgree: true, ...extra } });
    for (const [extra, said, hindi] of [[{}, false], [{ outcome: 'review', clean: false, checks: { formulas: 0, verified: 0, open: [] } }, true], [{ allAgree: false, outcome: 'nothing', clean: false, checks: { formulas: 0, verified: 0, open: [] } }, false, true]]) {
      run = { ...stored(extra), ...(hindi ? { agree: 0 } : {}) }; await page.goto(origin + '/register/'); await page.evaluate(h => localStorage.setItem('qr.register.lang', h ? 'hi' : 'en'), !!hindi); await open('sheets');
      await page.locator('button[aria-label*="SYN_DPR.xlsx"]').first().click({ timeout: 8000 }); await page.locator('#app').getByText(hindi ? 'महीने का मिलान पूरा: मिलाने के लिए कोई आँकड़े नहीं हैं।' : 'Monthly reconciliation complete: the register and the sheets agree.').waitFor({ timeout: 8000 });
      assert.equal(/The workbook itself is not clear/.test(await page.locator('#app').innerText()), said, JSON.stringify(extra));
    }
    await page.evaluate(() => localStorage.setItem('qr.register.lang', 'en'));
    console.log('PASS Sheets: a run stored before R128 is not said to have an unclear workbook, an unclear one is, and no figures is said in Hindi');

    await page.goto(`${origin}/dashboard/#view=recon&date=${day}`); const tile = page.locator('#anaView').getByText(/^(On days with recorded production|Overall), /); await tile.waitFor();
    assert.match(await tile.innerText(), /^On days with recorded production/i);
    calculation = undefined; await page.goto('about:blank'); await page.goto(`${origin}/dashboard/#view=recon&date=${day}`); await tile.waitFor(); assert.match(await tile.innerText(), /^Overall/i);
    loss = { header: { ...header, calculation: 'stage-wise-1' }, days: [], cr: 0, crRegister: 0, warmUp: 0, castingDefects: 0, setting: 0, plantRejects: 0, plantProduction: 0, plantRate: null, plantCrRate: null, overallRate: null, overallRejectsInRate: 0, overallGdcInRate: 0, crRate: null, crInRate: 0, crGdcInRate: 0, daysOverWarmUpTarget: 0, warmUpTarget: 60, unresolvedAdjustment: 0, missingCountDays: [], missingRejectionDays: [], postOps: 0 };
    await page.evaluate(date => document.dispatchEvent(new CustomEvent('qr:overview', { detail: { sel: { from: date, to: date }, report: null } })), day);
    await page.waitForFunction(() => document.querySelector('#lossEq').textContent === 'No register days in this range');
    const body = await page.locator('#lossBody').textContent(); assert.match(body, /The register has no day in this range/); assert.doesNotMatch(body, /Every day has a casting count|not complete|÷/);
    assert.doesNotMatch(fs.readFileSync(path.join(root, 'dashboard/index.html'), 'utf8'), /shift A\/B\/C/);   // R129: the shift codes come from the plant's calendar
    assert.deepEqual(errors, []);
    console.log('PASS dashboard: the reconciliation tile names its basis, a range without register days makes no claim');
  } finally { await browser.close(); }
})().catch(e => { console.error('FAIL', e); process.exitCode = 1; });
