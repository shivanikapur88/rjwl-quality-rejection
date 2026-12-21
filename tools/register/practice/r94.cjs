// Usage: node r94.cjs <synthetic kit folder>. Optional PRACTICE_AXE points to local axe-core.
const {chromium} = require('playwright');
const assert = require('node:assert/strict');
const path = require('node:path');
(async()=>{
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try {
    for (const lang of ['en','hi']) {
      const page=await browser.newPage({viewport:{width:800,height:1280}});
      const url='http://127.0.0.1:5198/';
      const errors=[];
      page.on('pageerror',e=>errors.push(e.message));
      page.on('dialog',d=>d.accept());
      await page.route('**/*',r=>r.request().url()===url ? r.fulfill({path:path.resolve(process.argv[2],
        '01-TRY-IN-BROWSER.html'),contentType:'text/html'}) : (errors.push('external request'),r.abort()));
      if(process.env.PRACTICE_AXE) await page.addInitScript({path:process.env.PRACTICE_AXE});
      await page.goto(url);
      if(lang==='hi') {await page.click('#lang');await page.waitForLoadState('load');}
      await page.context().setOffline(true);
      await page.click('#reportDemo > summary');
      const panel=page.locator('#reportDemo .mgPanel');
      const sections=panel.locator('details:visible');
      assert.equal(await sections.count(),18);
      const nav=panel.locator('.mgNav button');
      await nav.first().click();
      assert.equal(await sections.count(),5);
      await nav.nth(1).click();
      assert.equal(await sections.count(),12);
      await panel.locator('input[type=search]').fill(lang==='hi'?'परेटो':'pareto');
      assert.equal(await sections.count(),1);
      await sections.locator('summary').click();
      const flags=await sections.locator("tbody tr td:nth-child(5)").allTextContents();
      assert.equal(flags.length,5);
      assert.equal(new Set(flags.slice(0,4)).size,1);
      assert.notEqual(flags[0],flags[4]);
      if(lang==="en") assert.deepEqual(flags,["Yes","Yes","Yes","Yes","No"]);
      const defect=panel.locator('.mgDrill').first();
      assert.equal(await defect.innerText(),'CHATTERING');
      await defect.press('Enter');
      assert.equal(await sections.count(),1);
      assert.equal(await panel.locator('tr[data-defect]:visible').count(),2);
      assert.equal(await panel.locator('tr[data-defect]:visible:not([data-defect=CHATTERING])').count(),0);
      await page.evaluate(()=>window.print=()=>{window.audit=[
        document.querySelectorAll('.mgPrint details[open]:not([hidden])').length,
        document.querySelectorAll('.mgPrint tr[hidden]').length]});
      await panel.locator(':scope > button').first().click();
      assert.deepEqual(await page.evaluate(()=>window.audit),[18,0]);
      await panel.locator(':scope > button').last().click();
      assert.equal(await defect.evaluate(b=>document.activeElement===b),true);
      await nav.last().click();
      await nav.first().evaluate(async el=>{await Promise.all(el.getAnimations().map(a=>a.finished));});
      assert.equal(await sections.count(),18);
      await sections.evaluateAll(items=>items.forEach(n=>n.open=true));
      assert.doesNotMatch(await panel.innerText(),/NaN|Infinity|undefined/);
      for (const width of [360,800,1280]) {
        await page.setViewportSize({width,height:1000});
        assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
        if(process.env.PRACTICE_AXE) {
          const violations=await page.evaluate(async()=>(await axe.run(document.querySelector('.mgPanel'),{
            runOnly:{type:'tag',values:['wcag2a','wcag2aa','wcag21a','wcag21aa']}})).violations.map(v=>[v.id,v.nodes[0].target]));
          assert.deepEqual(violations,[]);
        }
      }
      assert.deepEqual(errors,[]);
      console.log('PASS',lang,'18 sections, combined views, search, drill-down, print, focus, reset and three widths');
      await page.close();
    }
  } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
