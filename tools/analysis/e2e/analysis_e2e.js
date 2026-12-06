// Analysis release: end-to-end acceptance on a FRESH test database with SYNTHETIC data only (tools/analysis/e2e/run.sh).
// Seeds through the API, then drives the supervisor dashboard in Chromium and checks the six outcomes of the brief:
//   1 one casting figure throughout (Overview → GDC → SETTING → Back)      4 a new casting date can await testing
//   2 a late reject still reaches the month (no-casting day)               5 a supervisor can explain a difference; inspectors cannot read analysis
//   3 a tracker can balance and still be wrong                             6 a partial dataset remains honest
// Expected values come from the fixture generator's own arithmetic (expected.json), never from the application.
// Usage: node analysis_e2e.js <baseUrl> <fixtureDir> <outDir>
'use strict';
const fs = require('fs'); const path = require('path');
const { chromium } = require('playwright');
const { seed, call, login, PW } = require('./seed');
const [, , BASE = 'http://127.0.0.1:5090', FIX, OUT] = process.argv;
const expected = JSON.parse(fs.readFileSync(path.join(FIX, 'expected.json'), 'utf8'));
const bundle0 = () => JSON.parse(fs.readFileSync(path.join(FIX, 'synthetic-bundle.json'), 'utf8'));
const results = []; let failures = 0;
function check(name, cond, detail) { results.push({ name, pass: !!cond, detail }); if (!cond) failures++; console.log((cond ? 'PASS ' : 'FAIL ') + name + (detail !== undefined ? ' :: ' + JSON.stringify(detail) : '')); }
const fmt = n => new Intl.NumberFormat('en-US').format(n);

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  const s = await seed(path.join(FIX, 'synthetic-bundle.json'));
  const b = await chromium.launch();
  const page = async (vp) => {
    const p = await b.newPage({ viewport: vp, locale: 'en-US', timezoneId: 'Asia/Kolkata' }); const errs = [];
    p.on('pageerror', e => errs.push(e.message)); p.on('console', m => { if (m.type() === 'error' && !/status of 40[34]/.test(m.text())) errs.push(m.text()); });
    p.errs = errs;
    await p.goto(BASE + '/dashboard/'); await p.fill('#user', 'sup1'); await p.fill('#pass', PW); await p.click('#loginForm button[type=submit]');
    await p.waitForSelector('#tabs:not([hidden])'); await p.waitForFunction(() => document.querySelector('#tParts').textContent !== '–'); await p.waitForTimeout(500);
    return p;
  };
  const settle = async p => { await p.waitForFunction(() => !document.body.classList.contains('busy')); await p.waitForTimeout(400); };
  const shopRow = (p, name) => p.evaluate(n => { const r = [...document.querySelectorAll('#shops tbody tr')].find(tr => tr.querySelector('th').textContent.startsWith(n)); return r ? [...r.children].map(c => c.textContent.trim()) : null; }, name);
  const rateTile = p => p.evaluate(() => ({ value: document.querySelector('#tRate').textContent, note: document.querySelector('#dRate').textContent, parts: document.querySelector('#tParts').textContent }));
  const view = async (p, hash) => { await p.evaluate(h => { location.hash = h; }, hash); await p.waitForFunction(() => !document.querySelector('#anaView').textContent.startsWith('Loading')); await p.waitForTimeout(300); };

  // ---------------- 1. One casting figure throughout ----------------
  let p = await page({ width: 1366, height: 900 });
  const all = { gdc: await shopRow(p, 'GDC Shop'), cnc: await shopRow(p, 'CNC Shop'), tile: await rateTile(p),
    cncMachine: await p.evaluate(() => { const r = [...document.querySelectorAll('#machines tbody tr')].find(tr => tr.textContent.includes('CNC-E1')); return r && r.children[3].textContent; }) };
  check('1a all shops: GDC row 8 parts, 8 ÷ 100 = 8.00%', all.gdc && all.gdc[1] === '8' && all.gdc[3] === '8 ÷ 100' && all.gdc[4] === '8.00%', all.gdc);
  check('1b all shops: CNC row 2 ÷ 200 = 1.00%', all.cnc && all.cnc[1] === '2' && all.cnc[3] === '2 ÷ 200' && all.cnc[4] === '1.00%', all.cnc);
  check('1c machine CNC-E1 keeps its 5 booked rejects; grand total 10', all.cncMachine === '5' && all.tile.parts === '10', all);
  await p.screenshot({ path: path.join(OUT, 'e2e-1a-overview-all-shops.png'), fullPage: true });
  await p.click('#shops tbody tr:has-text("GDC Shop") .rowbtn'); await settle(p);
  const gdcView = { gdc: await shopRow(p, 'GDC Shop'), tile: await rateTile(p), note: await p.evaluate(() => document.querySelector('#shops p.muted')?.textContent || '') };
  check('1d GDC drill-down: same 8 ÷ 100 = 8.00% (setting from CNC counted in CR)', gdcView.gdc && gdcView.gdc[1] === '8' && gdcView.gdc[3] === '8 ÷ 100' && gdcView.gdc[4] === '8.00%' && gdcView.tile.value === '8.00%', gdcView);
  check('1e GDC drill-down names the transferred setting and its source shop', /3 rejected parts booked in CNC count in CR/.test(gdcView.note), gdcView.note);
  const gdcEntries = await p.evaluate(() => [...document.querySelectorAll('#entries tbody tr')].map(r => [...r.children].map(c => c.textContent.trim())));
  check('A6 the entries behind the GDC view explain all 8 rejects, incl. the setting entry booked in CNC', gdcEntries.length === 2 && gdcEntries.some(r => r.includes('CNC') && r.includes('SETTING') && r.includes('3')), gdcEntries);
  await p.screenshot({ path: path.join(OUT, 'e2e-1b-overview-gdc.png'), fullPage: true });
  await p.click('.prow:has-text("SETTING")'); await settle(p);
  const setView = { gdc: await shopRow(p, 'GDC Shop'), tile: await rateTile(p) };
  check('1f SETTING filter: 3 ÷ 100 casting production = 3.00%, all 3 in the rate', setView.gdc && setView.gdc[1] === '3' && setView.gdc[3] === '3 ÷ 100' && setView.gdc[4] === '3.00%' && /based on 100%/.test(setView.tile.note), setView);
  await p.screenshot({ path: path.join(OUT, 'e2e-1c-overview-gdc-setting.png'), fullPage: true });
  await p.goBack(); await settle(p);
  const back1 = await shopRow(p, 'GDC Shop');
  await p.goBack(); await settle(p);
  const back2 = { gdc: await shopRow(p, 'GDC Shop'), cnc: await shopRow(p, 'CNC Shop') };
  check('1g Back returns to GDC (8 ÷ 100) then all shops (8 ÷ 100, CNC 2 ÷ 200)', back1 && back1[3] === '8 ÷ 100' && back2.gdc[3] === '8 ÷ 100' && back2.cnc && back2.cnc[3] === '2 ÷ 200', { back1, back2 });
  const loss = await p.evaluate(() => {
    const heading = document.querySelector('#lossEq').textContent;
    const amounts = [...document.querySelectorAll('#lossBody details tbody tr')].filter(row => row.cells.length === 9)
      .map(row => row.cells[6].textContent.trim()).filter(value => /^[\d,]+$/.test(value));
    return { heading, counts: amounts.length, total: amounts.reduce((sum, v) => sum + Number(v.replace(/,/g, '')), 0) };
  });
  const headlineCr = /(?:^|= )CR ([\d,]+)|^([\d,]+) (?:recorded )?casting rejects/.exec(loss.heading);
  check('1h Overview headline CR equals the recorded daily table, or explicitly has no count',
    loss.counts ? Number((headlineCr?.[1] || headlineCr?.[2] || '').replace(/,/g, '')) === loss.total && !!headlineCr
      : loss.heading === 'Casting rejects not recorded', loss);

  // ---------------- 2. A late reject still reaches the month ----------------
  await view(p, '#view=recon&date=2026-11-10');
  const d10 = await p.evaluate(() => ({ head: document.querySelector('#anaView .day-NoCasting h2')?.textContent, overall: [...document.querySelectorAll('#anaView table.recon tbody tr')].find(r => r.textContent.startsWith('Overall'))?.innerText,
    col10: (() => { const c = [...document.querySelectorAll('.cols .col')].find(x => x.querySelector('.col-label').textContent === '10'); return c && { mark: c.querySelector('.col-mark')?.textContent, tone: c.querySelector('.col-stack').className, label: c.querySelector('.sr-only')?.textContent }; })(),
    col29: (() => { const c = [...document.querySelectorAll('.cols .col')].find(x => x.querySelector('.col-label').textContent === '29'); return c && { mark: c.querySelector('.col-mark')?.textContent, tone: c.querySelector('.col-stack').className }; })(),
    tiles: [...document.querySelectorAll('#anaView .ana-tiles .tile')].map(t => t.innerText) }));
  check('2a 10 Nov shows "No casting" with the plant display 0% (not a target-met day)', /No casting/.test(d10.head || '') && /0\.00%/.test(d10.overall || '') && /No casting/.test(d10.overall || ''), d10);
  check('2b the 10 Nov column is neutral, marked 0%, and says its rejects count in the month', d10.col10 && d10.col10.mark === '0%' && /t-neutral/.test(d10.col10.tone) && /count in the month/.test(d10.col10.label), d10.col10);
  check('2c a missing upload (29 Nov) is shown differently from a no-casting day', d10.col29 && d10.col29.mark === '…' && /t-missing/.test(d10.col29.tone), d10.col29);
  const ep = expected.period;
  check('2e no-casting headline counts days and its note counts rejected wheels',
    d10.tiles[1].split('\n')[1] === '3' && d10.tiles[1].includes(fmt(ep.noCastingRejects) + ' rejected wheels'), d10.tiles[1]);
  check('2d period rate = Σ(CR+MR+CRAM) ÷ ΣGDC incl. no-casting rejects', d10.tiles[0].includes((ep.overall * 100).toFixed(2) + '%') && d10.tiles[0].includes(fmt(ep.denominator)) && d10.tiles[1].includes(fmt(ep.noCastingRejects)), { tiles: d10.tiles, expected: ep });
  await p.screenshot({ path: path.join(OUT, 'e2e-2-recon-no-casting-day.png'), fullPage: true });

  // ---------------- 5. A supervisor can explain a difference ----------------
  await view(p, '#view=recon&date=2026-11-27');
  const mrRow = await p.evaluate(() => [...document.querySelectorAll('#anaView table.recon tbody tr')].find(r => r.textContent.startsWith('MR'))?.innerText);
  const e27 = expected.day27;
  const cmRow = await p.evaluate(() => [...document.querySelectorAll('#anaView table.recon tbody tr')].find(r => r.textContent.startsWith('CRAM found at machining'))?.innerText);
  check('A1 CRAM found at machining is reconciled (register vs Machine shop CRAM sheet)', cmRow && cmRow.includes(String(e27.mcram)) && /Matched/.test(cmRow), cmRow);
  check('5a 27 Nov MR: register 26, calculated 28, +2 Differs', mrRow && mrRow.includes(String(e27.mr_reg)) && mrRow.includes(String(e27.mr_calc)) && mrRow.includes('+2') && mrRow.includes('Differs'), mrRow);
  await p.click('#anaView table.recon tr:has-text("MR (machining") .rowsbtn'); await p.waitForSelector('#anaView .drill'); await p.waitForTimeout(300);
  const drill = await p.evaluate(() => ({ hash: location.hash, title: document.querySelector('#anaView section.drill h2').textContent, total: [...document.querySelectorAll('#anaView section.drill p')].map(x => x.textContent).find(t => t.startsWith('Total')),
    sheets: [...new Set([...document.querySelectorAll('#anaView section.drill tbody tr')].map(r => r.children[0].textContent))], focus: document.activeElement.textContent }));
  check('5b opening MR lists its rows (sheet, date, model) totalling the calculated value', /open=mr/.test(drill.hash) && drill.total === `Total ${e27.mr_calc}.` && drill.sheets.join() === 'Machining Stage' && /^Rows behind/.test(drill.focus), drill);
  await p.screenshot({ path: path.join(OUT, 'e2e-5-recon-drill-mr.png'), fullPage: true });
  await p.click('text=Back to all measures'); await p.waitForTimeout(600);
  const after = await p.evaluate(() => ({ hash: location.hash, drill: !!document.querySelector('#anaView section.drill'), date: document.querySelector('#anaView input[name=date]').value }));
  const focusAfter = await p.evaluate(() => document.activeElement?.dataset?.key);
  const inView = await p.evaluate(() => { const r = document.activeElement.getBoundingClientRect(); return r.top >= 0 && r.bottom <= innerHeight; });
  check('N1 after Back the focused "View rows" button is on screen (scroll restored)', inView, null);
  check('5c Back returns to the same selection (27 Nov, no drill), focus on the MR rows button', after.hash === '#view=recon&date=2026-11-27' && !after.drill && after.date === '2026-11-27' && focusAfter === 'rows:mr', { after, focusAfter });
  await view(p, '#view=recon&date=2026-11-01');
  check('M4 Previous day is disabled on the first day of the period', await p.evaluate(() => [...document.querySelectorAll('#anaView .daynav button')].find(b => /Previous/.test(b.textContent))?.disabled === true), null);
  const inspector = await call(s.insp, 'GET', '/api/analysis/reconciliation?date=2026-11-27');
  const insp2 = await call(s.insp, 'GET', '/api/analysis/model-defect');
  const supGdc = await call(await login('supgdc', PW), 'GET', '/api/analysis/reconciliation?date=2026-11-27');
  check('5d an inspector gets 403 from the analysis API by direct call', inspector.status === 403 && insp2.status === 403, [inspector.status, insp2.status]);
  check('5e a supervisor not assigned to every dataset shop gets 403', supGdc.status === 403, supGdc.body && supGdc.body.title);

  // ---------------- 3 + 4. Air leakage ----------------
  await view(p, '#view=leak&model=SPL+FR+LW');
  const leak = await p.evaluate(() => ({ warn: document.querySelector('#anaView p.warning')?.textContent, tiles: [...document.querySelectorAll('#anaView .ana-tiles .tile')].map(t => t.innerText),
    mism: [...document.querySelectorAll('#anaView table')].find(t => /consolidate/i.test(t.innerText) && /daily sheets/i.test(t.innerText))?.innerText,
    s3: [...document.querySelectorAll('#anaView .hbar')].find(x => x.textContent.startsWith('Die S3'))?.textContent,
    machines: [...document.querySelectorAll('#anaView .hbar')].filter(x => /dies /.test(x.textContent)).map(x => x.textContent),
    nov24: [...document.querySelectorAll('#anaView table tbody tr')].find(r => r.children[0].textContent === 'Nov 24')?.innerText,
    t11: [...document.querySelectorAll('.cols .col')].map(c => c.querySelector('.sr-only')?.textContent).find(l => /Wed, Nov 11, 2026: Test run/.test(l || '')),
    t16: [...document.querySelectorAll('.cols .col')].map(c => c.querySelector('.sr-only')?.textContent).find(l => /Mon, Nov 16, 2026: No record/.test(l || '')) }));
  const lf = expected.leakFR;
  check('3a the tracker check names the disagreement although die S3 totals balance', /disagree on 2/.test(leak.warn || '') && /S3/.test(leak.mism || '') && /Nov 6/.test(leak.mism || '') && /Nov 13/.test(leak.mism || ''), { warn: leak.warn, mism: leak.mism });
  check('3b die S3 machine attribution is withheld; no machine bar includes S3', /machine withheld/.test(leak.s3 || '') && leak.machines.filter(m => !/^Attribution suppressed/.test(m)).every(m => !/S3/.test(m)) && leak.machines.some(m => /^Attribution suppressed/.test(m)), leak.machines);
  check('4a cohort measure: November-cast failures only; test-period failures include October-cast wheels', leak.tiles[0].includes(`${lf.cohortFailures} ÷ `) && leak.tiles[1].includes(String(lf.testPeriodFailures)) && leak.tiles[1].includes(`incl. ${lf.octoberCast}`), leak.tiles.slice(0, 2));
  check('4b a casting date after the last test awaits tests (no rate)', /Awaiting tests/.test(leak.nov24 || '') && /–\s*$/.test(leak.nov24 || ''), leak.nov24);
  check('4c a test run with no failures, and a day with no record, are distinct', !!leak.t11 && !!leak.t16, [leak.t11, leak.t16]);
  await p.screenshot({ path: path.join(OUT, 'e2e-3-air-leakage.png'), fullPage: true });
  // Fable check: die drill-down, column values by keyboard, Back keeps the place.
  await p.click('#anaView .hbar:has-text("Die S3")'); await p.waitForTimeout(900);
  const dieView = await p.evaluate(() => ({ hash: location.hash, heads: [...document.querySelectorAll('#anaView h2')].map(h => h.textContent), chip: document.querySelector('#anaView .chip')?.textContent }));
  check('H2 a die opens its casting dates and machines (filter kept in the address)', /die=S3/.test(dieView.hash) && dieView.heads.some(h => /Casting dates · die S3/.test(h)) && /Die: S3/.test(dieView.chip || ''), dieView);
  await p.mouse.move(0, 0); await p.focus('#anaView .cols .col[data-key="col:2026-11-06"]');
  const readout = await p.evaluate(() => document.querySelector('#anaView .col-readout')?.textContent);
  check('H1 focusing a column shows its value in the readout', /Fri, Nov 6, 2026/.test(readout || '') && /known failures/.test(readout || ''), readout);
  await p.goBack(); await p.waitForTimeout(900);
  const backDie = await p.evaluate(() => ({ hash: location.hash, focus: document.activeElement?.dataset?.key }));
  check('M5 Back returns to all dies with focus on the die that was opened', !/die=/.test(backDie.hash) && backDie.focus === 'bar:die:S3', backDie);

  // ---------------- Astra H3: a check that finishes after another file was chosen is never published ----------------
  {
    const a = await b.newPage({ viewport: { width: 1366, height: 900 } });
    await a.goto(BASE + '/dashboard/'); await a.fill('#user', 'admin'); await a.fill('#pass', 'Synthetic-Admin-2026!'); await a.click('#loginForm button[type=submit]');
    await a.waitForSelector('#anaCard:not([hidden])'); await a.waitForTimeout(800);
    const bundleA = { ...bundle0(), source: 'SYNTHETIC file A' }, bundleB = { ...bundle0(), source: 'SYNTHETIC file B' };
    fs.writeFileSync(path.join(OUT, 'A.json'), JSON.stringify(bundleA)); fs.writeFileSync(path.join(OUT, 'B.json'), JSON.stringify(bundleB));
    let release; const held = new Promise(r => { release = r; }); let first = true; const sent = [];
    await a.route('**/api/admin/analysis-datasets', async route => {
      const body = JSON.parse(route.request().postData()); sent.push({ dry: body.dryRun, source: body.bundle.source });
      if (body.dryRun && first) { first = false; await held; return route.continue(); }
      if (!body.dryRun) return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ published: true, revision: '00000000-0000-0000-0000-000000000000', tableRows: {}, problems: [] }) });
      return route.continue();
    });
    await a.setInputFiles('#anaFile', path.join(OUT, 'A.json')); await a.click('#anaCheck'); await a.waitForTimeout(400);
    await a.setInputFiles('#anaFile', path.join(OUT, 'B.json')); release(); await a.waitForTimeout(1200);
    const afterStale = await a.evaluate(() => ({ disabled: document.querySelector('#anaApply').disabled, label: document.querySelector('#anaApply').textContent }));
    await a.click('#anaCheck'); await a.waitForFunction(() => !document.querySelector('#anaApply').disabled, null, { timeout: 30000 });
    const label = await a.evaluate(() => document.querySelector('#anaApply').textContent);
    await a.click('#anaApply'); await a.waitForTimeout(800);
    const published = sent.filter(x => !x.dry);
    check('H3 a stale check never enables Publish; the button names the checked file and publishes it', afterStale.disabled && label === 'Publish B.json' && published.length === 1 && published[0].source === 'SYNTHETIC file B', { afterStale, label, published });
    await a.close();
  }

  // ---------------- Astra, PR #14 M8: a late Publish answer for A keeps B's successful check ----------------
  {
    const a = await b.newPage({ viewport: { width: 1366, height: 900 } });
    await a.goto(BASE + '/dashboard/'); await a.fill('#user', 'admin'); await a.fill('#pass', 'Synthetic-Admin-2026!'); await a.click('#loginForm button[type=submit]');
    await a.waitForSelector('#anaCard:not([hidden])'); await a.waitForTimeout(800);
    let release; const held = new Promise(r => { release = r; }); const sent = [];
    await a.route('**/api/admin/analysis-datasets', async route => {
      const body = JSON.parse(route.request().postData()); sent.push({ dry: body.dryRun, source: body.bundle.source });
      if (!body.dryRun) { if (body.bundle.source === 'SYNTHETIC file A') await held;
        return route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify({ published: true, revision: '11111111-0000-0000-0000-000000000000', tableRows: {}, problems: [] }) }); }
      return route.continue();
    });
    await a.setInputFiles('#anaFile', path.join(OUT, 'A.json')); await a.click('#anaCheck');
    await a.waitForFunction(() => !document.querySelector('#anaApply').disabled, null, { timeout: 30000 });
    await a.click('#anaApply'); await a.waitForTimeout(300);                                   // A's publish is held
    await a.setInputFiles('#anaFile', path.join(OUT, 'B.json')); await a.click('#anaCheck');
    await a.waitForFunction(() => document.querySelector('#anaApply').textContent === 'Publish B.json' && !document.querySelector('#anaApply').disabled, null, { timeout: 30000 });
    release(); await a.waitForTimeout(1200);                                                     // A's answer arrives late
    const after = await a.evaluate(() => ({ label: document.querySelector('#anaApply').textContent, disabled: document.querySelector('#anaApply').disabled, out: document.querySelector('#anaResult').innerText }));
    await a.click('#anaApply'); await a.waitForTimeout(800);
    const pubs = sent.filter(x => !x.dry).map(x => x.source);
    check('M8 a late Publish answer for A keeps B checked; Publish then sends B', !after.disabled && after.label === 'Publish B.json' && /Published A\.json/.test(after.out) && pubs.join() === 'SYNTHETIC file A,SYNTHETIC file B', { after, pubs });
    await a.close();
  }

  // ---------------- Astra, PR #14 M9 + L10: one active column; labels and marks never collide; empty range ----------------
  {
    const q = await page({ width: 390, height: 844 });
    await view(q, '#view=recon&date=2026-11-14');
    await q.focus('#anaView .cols .col[data-key="col:2026-11-05"]');
    const ro = await q.evaluate(() => document.querySelector('#anaView .col-readout')?.textContent);
    await q.evaluate(() => { const o = document.querySelector('#anaView .col-step .open'); o.focus(); o.click(); }); await q.waitForTimeout(900);
    const hash = await q.evaluate(() => location.hash);
    check('M9 focusing 5 Nov then Open opens 5 Nov (readout and Open refer to one active day)', /Nov 5, 2026/.test(ro || '') && /date=2026-11-05/.test(hash), { ro, hash });
    const collisions = async () => q.evaluate(() => {
      const hit = [];
      for (const host of document.querySelectorAll('#anaView .cols')) {
        for (const sel of ['.col-label:not(.thin)', '.col-mark:not(.dot)']) {
          const boxes = [...host.querySelectorAll(sel)].filter(e => e.textContent.trim()).map(e => { const r = e.getBoundingClientRect(); return { t: e.textContent, l: r.left, r: r.right, y: r.top, b: r.bottom }; })
            .filter(x => x.r > x.l).sort((x, y) => x.l - y.l);
          for (let i = 1; i < boxes.length; i++) { const A = boxes[i - 1], B = boxes[i]; if (B.l < A.r - 0.5 && B.y < A.b && A.y < B.b) hit.push(`${A.t}|${B.t}`); }
        }
      }
      return hit;
    });
    await q.setViewportSize({ width: 360, height: 800 });
    await view(q, '#view=recon&date=2026-11-27'); await q.waitForTimeout(300);
    const c1 = await collisions();
    await view(q, '#view=leak&model=SPL+FR+LW'); await q.waitForTimeout(300);
    const c2 = await collisions();
    check('L10 no overlapping day labels or marks at 360 px (reconciliation 27 Nov, air leakage)', c1.length === 0 && c2.length === 0, { recon: c1, leak: c2 });
    await view(q, '#view=rework&from=2026-11-28&to=2026-11-30');
    const empty = await q.evaluate(() => ({ steppers: [...document.querySelectorAll('#anaView .cols-wrap')].filter(w => !w.querySelector('.col') && w.querySelector('.col-step')).length, text: document.querySelector('#anaView').innerText }));
    check('M9b a range with no days has no stepper and no error', empty.steppers === 0 && q.errs.length === 0, { steppers: empty.steppers, errs: q.errs });
    await q.close();
  }

  // ---------------- 6. A partial dataset remains honest ----------------
  const bundle = JSON.parse(fs.readFileSync(path.join(FIX, 'synthetic-bundle.json'), 'utf8'));
  const partial = { ...bundle, wip: [], leak: { ...bundle.leak, dieMachine: [] }, stageDefects: bundle.stageDefects.map((r, i) => i % 9 === 0 && r.defectClass === 'CastingDefect' ? { ...r, model: null } : r) };
  const bad = { ...bundle, register: [{ ...bundle.register[0], gdcProduction: -5 }, ...bundle.register.slice(1)] };
  const refused = await call(s.admin, 'POST', '/api/admin/analysis-datasets', { bundle: bad, dryRun: false, basedOnRevision: s.revision });
  const still = await call(s.admin, 'GET', '/api/analysis/dataset');
  check('6a a refused dataset changes nothing (last complete version stays)', refused.status === 200 && refused.body.published === false && refused.body.problems.length > 0 && still.body.revision === s.revision, { problems: refused.body.problems && refused.body.problems.slice(0, 2), revision: still.body.revision });
  const pub = await call(s.admin, 'POST', '/api/admin/analysis-datasets', { bundle: partial, dryRun: false, basedOnRevision: s.revision });
  const stale = await call(s.admin, 'POST', '/api/admin/analysis-datasets', { bundle, dryRun: false, basedOnRevision: s.revision });
  check('6b a stale publisher (based on an older revision) is refused', pub.status === 200 && stale.status === 409, [pub.status, stale.status, stale.body && stale.body.title]);
  const info = (await call(s.admin, 'GET', '/api/analysis/dataset')).body;
  check('6c zero-row tables keep revision and period metadata', info.tableRows.wip === 0 && info.tableRows['leak.dieMachine'] === 0 && info.periodFrom === '2026-11-01' && info.revision === pub.body.revision, info);
  await view(p, '#view=wip');
  const wip = await p.evaluate(() => document.querySelector('#anaView').innerText);
  check('6d WIP missing: stock view names the record that unlocks it; late detection still works', /Upload the Casting WIP sheet/.test(wip) && /Late detection \(table\)/.test(wip) && /Not linked: no lot, heat or wheel identifier/.test(wip), wip.slice(0, 300));
  await p.screenshot({ path: path.join(OUT, 'e2e-6a-wip-partial.png'), fullPage: true });
  await view(p, '#view=leak&model=SPL+FR+LW');
  const leakP = await p.evaluate(() => ({ tiles: [...document.querySelectorAll('#anaView .ana-tiles .tile')].map(t => t.innerText), missing: document.querySelector('#anaView details.missing')?.innerText, unknown: [...document.querySelectorAll('#anaView .hbar')].find(x => x.textContent.startsWith('Unknown machine'))?.textContent }));
  check('6e machine assignment missing: Unknown machine visible, coverage low, rates still shown', /Unknown machine/.test(leakP.unknown || '') && /Machine for the die/.test(leakP.missing || '') && /0\.\d\d/.test(leakP.tiles[0]), leakP);
  await view(p, '#view=model');
  const md = await p.evaluate(() => document.querySelector('#anaView').innerText);
  check('6f model missing on some rows: shown as "Model not recorded" with no rate, and named', /Model not recorded/.test(md) && /Model not recorded for/.test(md), md.slice(0, 200));
  // Restore the complete dataset for the screenshots.
  const restored = await call(s.admin, 'POST', '/api/admin/analysis-datasets', { bundle, dryRun: false, basedOnRevision: pub.body.revision });
  check('6g the complete dataset is published again', restored.status === 200 && restored.body.published, restored.status);

  // ---------------- Model & Defect drill-down keeps filters; Back restores ----------------
  await view(p, '#view=model&mode=rate&stage=GDC');
  const first = await p.evaluate(() => document.querySelector('#anaView .hbar')?.textContent);
  check('M1 rate ranking shows numerator and denominator beside the rate; low volume first row visible', /CQ-7/.test(first || '') && /50\.00% \(1 ÷ 2\)/.test(first || ''), first);
  await p.click('#anaView .hbar:has-text("AX-14")'); await p.waitForTimeout(800);
  const drilled = await p.evaluate(() => ({ hash: location.hash, chips: [...document.querySelectorAll('#anaView .chip')].map(c => c.textContent) }));
  check('M2 selecting a model keeps dates, stage and mode', /model=AX-14/.test(drilled.hash) && /stage=GDC/.test(drilled.hash) && /mode=rate/.test(drilled.hash), drilled);
  await p.goBack(); await p.waitForTimeout(800);
  check('M3 Back restores the previous filters', await p.evaluate(() => location.hash === '#view=model&mode=rate&stage=GDC' || (location.hash.includes('stage=GDC') && !location.hash.includes('model='))), await p.evaluate(() => location.hash));
  check('P1 no page errors (desktop)', p.errs.length === 0, p.errs);
  await p.close();

  // ---------------- screenshots: desktop and phone; phone pages never scroll sideways ----------------
  for (const [tag, vp] of [['desktop', { width: 1366, height: 900 }], ['phone', { width: 390, height: 844 }]]) {
    const q = await page(vp);
    await q.screenshot({ path: path.join(OUT, `${tag}-overview.png`), fullPage: true });
    for (const [name, hash] of [['model-defect', '#view=model'], ['air-leakage', '#view=leak'], ['daily-reconciliation', '#view=recon&date=2026-11-27'], ['rework', '#view=rework'], ['casting-wip', '#view=wip']]) {
      await view(q, hash);
      const w = await q.evaluate(() => document.documentElement.scrollWidth);
      check(`R ${tag} ${name}: no sideways page scroll`, w <= vp.width + 1, w);
      await q.screenshot({ path: path.join(OUT, `${tag}-${name}.png`), fullPage: true });
    }
    check(`P2 no page errors (${tag})`, q.errs.length === 0, q.errs);
    await q.close();
  }
  fs.writeFileSync(path.join(OUT, 'e2e_results.json'), JSON.stringify({ base: 'fresh synthetic test database', passed: results.length - failures, failed: failures, results }, null, 1));
  console.log(`\n${results.length - failures} passed, ${failures} failed`);
  await b.close(); process.exit(failures ? 1 : 0);
})().catch(e => { console.error(e); process.exit(2); });
