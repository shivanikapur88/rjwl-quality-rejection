// Synthetic R93 practice checks. No network or production data.
const {chromium} = require('playwright');
const assert = require('node:assert/strict');
const path = require('node:path');
(async () => {
  const browser = await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try {
    const page = await browser.newPage({viewport:{width:390,height:844}});
    const errors=[];
    page.on('pageerror',e=>errors.push(e.message));
    page.setDefaultTimeout(18000);
    const url='http://127.0.0.1:5198/';
    await page.route('**/*',r=>r.request().url()===url?r.fulfill({
      path:path.resolve(process.argv[2],'01-TRY-IN-BROWSER.html'),contentType:'text/html'}):r.abort());
    await page.goto(url);
    await page.context().setOffline(true);
    const click=name=>page.getByRole('button',{name,exact:true}).first().click();
    const radio=(name,v)=>page.locator('[name='+name+']'+(v?'[value="'+v+'"]':'')).first().check();
    const submit=()=>page.locator('#app form button[type=submit]').first().click();
    await radio('station','MC-LINE'); await radio('shift','S1'); await submit();
    await click('Reject'); await require('./previous-form.cjs')(page); await radio('category','MR'); await radio('machineId');
    await page.selectOption('[name=modelId]',{label:'SYN-MODEL-P83'});
    await radio('defect'); await radio('dieId');
    const defect=await page.locator('[name=defect]:checked').inputValue();
    await page.fill('[name=castingDate]','2026-12-10'); await radio('castingShift','S1');
    await submit();
    const saved=await page.getByText(/Last saved on this tablet/).first().innerText();
    for (const value of [defect,'SYN-M1','SYN-MODEL-P83','die 1','08:45','S1'])
      assert.ok(saved.includes(value),value+' missing from '+saved);
    console.log('PASS rejection confirmation identifies the wheel details and detection time');
    await click('Correct');
    await radio('defect','CHATTERING');
    await page.fill('[name=note]','Synthetic correction');
    await submit();
    await page.locator('#app .entry').filter({hasText:'CHATTERING'}).waitFor();
    assert.equal(await page.getByRole('button',{name:'Repeat last entry'}).count(),0);
    assert.equal(await page.getByText(/Last saved on this tablet/).count(),0);
    console.log('PASS corrected entry retires the earlier summary and Repeat');
    await page.evaluate(()=>{
      const original=window.fetch;
      window.fetch=(input,opts)=>{
        if (!String(input).endsWith('/issues') || opts?.method==='POST') return original(input,opts);
        const now=Date.now();
        const hold=(id,minutes,more)=>({id,issue:8,station:'MC-LINE',ref:'SYN-'+id,created:new Date(now-minutes*60000).toISOString(),...more});
        const resolved=new Date(now-10000).toISOString();
        return Promise.resolve(Response.json([hold('B',1500),hold('A',810,{resolved:new Date(now-790*60000).toISOString(),cavity:'1'}),
          hold('C',200,{resolved,finishedAt:resolved,requiresReconciliation:true,bookingId:'SYN-LINK'}),
          hold('D',300,{resolved,finishedAt:resolved})]));
      };
    });
    await click('QM preview'); await click('HOLD register');
    const ids=()=>page.locator('.issueRow:visible').evaluateAll(rows=>rows.map(r=>r.id));
    await page.waitForSelector('#holdSearch');
    assert.deepEqual(await ids(),['report-B','report-A','report-D','report-C']);
    assert.match(await page.locator('#report-A .age').innerText(),/13 h 30 min/);
    await page.fill('#holdSearch','syn-a'); await page.press('#holdSearch','Enter');
    assert.deepEqual(await ids(),['report-A']);
    await page.selectOption('#holdStage','cavity');
    assert.deepEqual(await ids(),[]);
    assert.match(await page.locator('#holdMatches').innerText(),/0 of 4/);
    await page.fill('#holdSearch','');
    for (const [filter,id] of [['booking','A'],['cavity','B'],['closed','D'],['review','C']]) {
      await page.selectOption('#holdStage',filter);
      assert.deepEqual(await ids(),['report-'+id]);
    }
    await page.selectOption('#holdStage','age');
    assert.deepEqual(await ids(),['report-B']);
    assert.match(await page.locator('#report-B').innerText(),/Do not book twice/);
    await page.selectOption('#holdStage','prior');
    assert.deepEqual(await ids(),['report-A']);
    assert.match(await page.locator('#report-A').innerText(),/Confirmed in an earlier shift/);
    await page.selectOption('#holdStage','review');
    await page.fill('#holdSearch','syn-link');
    assert.deepEqual(await ids(),['report-C']);
    assert.ok(await page.locator('#dlg').evaluate(n=>n.scrollWidth<=n.clientWidth+1));
    assert.deepEqual(errors,[]);
    console.log('PASS oldest open HOLD first, age, closure, reconciliation, combined filters and narrow dialog');
  } finally { await browser.close(); }
})().catch(e=>{console.error(e);process.exitCode=1});
