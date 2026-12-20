// Dashboard regressions with synthetic API replies. All assets come from this checkout.
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const { chromium } = require('playwright');

(async () => {
  const browser = await chromium.launch();
  try {
    const p = await browser.newPage({ serviceWorkers: 'block' });
    const origin = 'http://127.0.0.1:9876', day = '2031-05-01';
    const header = { from: day, to: day, periodFrom: day, periodTo: day, dataThrough: day, revision: '12345678', source: 'Synthetic', notes: [], missing: [] };
    const lossDay = (cr, warmUp, castingDefects, setting, rule, date = day) =>
      ({ date, cr, crRegister: cr, warmUp, castingDefects, setting, rule, warmUpShare: null });
    let loss;
    await p.addInitScript(() => sessionStorage.setItem('qr.dashboard.session', JSON.stringify({ userId: 47, token: 'synthetic', role: 'Supervisor', gen: '0' })));
    await p.route('**/*', async route => {
      const u = new URL(route.request().url()), k = u.pathname;
      if (u.origin !== origin) return route.abort();
      if (k.startsWith('/dashboard/') || k.startsWith('/register/')) return route.fulfill({path: path.join(__dirname, '../../../src/Quality.Api/wwwroot', k.endsWith('/') ? k + 'index.html' : k)});
      if (k.endsWith('/casting-loss')) return route.fulfill({json: loss});
      if (k.endsWith('/wip')) {
        const stock = { model:'SYN', date:day, opening:4, cast:8, transferred:2, adjustments:0, closingReported:null, closingCalculated:10, note:'' };
        return route.fulfill({json:{header, availableModels:['SYN'], stockAvailable:true, stock:[
          stock,
          {...stock, date:'2031-05-02', opening:0, cast:2, closingCalculated:0, closingReported:0, unexplained:0},
          {...stock, date:'2031-05-03', closingReported:0, unexplained:-10, note:'Unexplained difference -10.'},
          ...Array.from({length:28}, (_,i) => ({...stock, date:'2031-05-' + String(i+4).padStart(2,'0'), closingReported:10, unexplained:0}))
        ], stockNote:'', lateAvailable:false}});
      }
      if (k.endsWith('/model-defect')) {
        const row = (model, rejected, denominator) => ({model, defect:'SYN', stage:'GDC', stageLabel:'GDC', rejected, denominator, rate:rejected/denominator, rateNumerator:rejected, shareOfRejects:rejected/11});
        return route.fulfill({json:{header, mode:'rate', totalRejects:11, lowVolumeThreshold:100, rows:[row('A',1,10),row('B',10,1000)], models:[], summaryChecks:[], availableModels:[]}});
      }
      if (k.endsWith('/register/context')) return route.fulfill({json:{calendar:{productionDate:day,currentShift:'A',shifts:[{shiftCode:'A'}]},
        context:{userId:47, displayName:'Synthetic reviewer', registerRole:'PlantQualityManager', synthetic:true, stations:[], shops:[{id:1,code:'GDC',name:'Casting'}], alternates:[],people:[]}}});
      if (k.endsWith('/register/reports/period')) return route.fulfill({json:{from:day,to:day,source:'Synthetic',view:'Approved',rates:[],dies:[],excluded:[],
        wip:[{openingCounts:1,closingCounts:1,expectedClosing:55,figures:{location:'HT',opening:20,receipts:100,returns:5,issues:70,closing:52,adjustment:-3}},
          {openingCounts:2,closingCounts:0,expectedClosing:null,figures:{location:'MC',opening:null,receipts:70,returns:0,issues:5,closing:null,adjustment:null}}]}});
      if (k.startsWith('/api/register/')) return route.fulfill({json:k.endsWith('/me') ? {registerRole:'PlantQualityManager'} : []});
      return route.fulfill({status:503, json:{message:'Synthetic service unavailable'}});
    });
    await p.goto(origin + '/dashboard/#view=wip');
    const stockBars = p.locator('#anaView .col');
    assert.match(await stockBars.first().getAttribute('aria-label'), /calculated 10; physical count missing/);
    assert.equal(await stockBars.first().locator('.col-mark').getAttribute('data-text'), '?');
    assert.equal(await stockBars.first().locator('.col-seg').count(), 0);
    assert.equal(await stockBars.nth(1).locator('.col-mark').getAttribute('data-text'), '0');
    const shortage = stockBars.nth(2);
    assert.equal(await shortage.locator('.col-mark').innerText(), '0 !');
    assert.match(await shortage.getAttribute('aria-label'), /calculated 10; reported closing 0.*difference -10/);
    await shortage.click();
    assert.match(await p.locator('#anaView .col-readout').first().innerText(), /difference -10/);
    await p.setViewportSize({width:360,height:900});
    await p.waitForFunction(() => document.querySelector('#anaView .col:nth-of-type(3) .col-mark')?.textContent === '!');
    assert.match(await p.locator('#anaView .dot-key').first().innerText(), /physical zero with unexplained difference/);
    await p.setViewportSize({width:1280,height:900});
    await p.evaluate(() => { location.hash = 'view=model&mode=rate'; });
    const lead = p.getByText('Most rejected wheels in one row', {exact:true});
    assert.match(await lead.evaluate(n => n.parentElement.textContent), /10B · SYN/);

    async function draw(days, expected) {
      loss = {header, days, missingCountDays:[], missingRejectionDays:[], unresolvedAdjustment:0};
      for (const key of ['cr','warmUp','castingDefects','setting']) loss[key] = days.reduce((sum,d) => sum + (d[key] ?? 0), 0);
      await p.evaluate(date => document.dispatchEvent(new CustomEvent('qr:overview', {detail:{sel:{from:date,to:date},report:null}})),day);
      await p.waitForFunction(value => document.querySelector('#lossEq').textContent === value, expected);
    }
    const mismatch = lossDay(7,2,3,1,'Unresolved');
    await draw([mismatch], 'CR 7 · components total 6 · difference +1');
    const col = p.locator('#lossBody .col').first();
    assert.match(await col.getAttribute('aria-label'), /components total 6 · difference \+1/);
    assert.equal(await col.locator('.col-seg').evaluate(n => n.style.height), '98px'); // 7 on a 0–10 axis, 140px high
    assert.match(await p.locator('#lossBody tbody').textContent(), /components total 6 · difference \+1/);
    await col.evaluate(n => n.click());
    assert.match(await p.locator('#lossBody .drill').textContent(), /CR 7 · components total 6/);
    await draw([lossDay(9,null,null,null,'RegisterTotal')], '9 casting rejects · breakdown unavailable');
    await draw([mismatch, lossDay(5,2,3,1,'Unresolved','2031-05-02')], '12 recorded casting rejects · components differ on 2 days (net difference 0)');
    await draw([lossDay(0,0,0,0,'Matches')], 'Warm-up 0 + casting defects 0 + machine setting 0 = CR 0');
    await p.goto(origin + '/register/#view=period');
    const stockTable = p.locator('section.card').filter({has:p.getByRole('heading',{name:'WIP reconciliation'})}).locator('tbody tr');
    await stockTable.first().waitFor();
    assert.deepEqual(await stockTable.first().locator('td').allTextContents(), ['20','100','5','70','55','52','-3']);
    assert.deepEqual(await stockTable.nth(1).locator('td').allTextContents(), ['Multiple counts','70','0','5','–','Count missing','–']);
    console.log('PASS: register period WIP rows and ambiguous or missing boundary counts.');
    console.log('PASS: casting-loss heading, bar, readout and table; offsetting dates; largest count in rate order; missing and zero physical stock.');
  } finally { await browser.close(); }
})().catch(e => { console.error(e); process.exitCode = 1; });
