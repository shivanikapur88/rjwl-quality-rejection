// Run the extracted page offline in isolated Hindi contexts.
const assert = require('node:assert/strict');
const {chromium} = require('playwright');
const checkGrid = require('./defects.cjs');
(async()=>{
  const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH});
  try {
    for(const [station,kind,count] of [['MC-LINE','MR',19],['MC-LINE','CRAM',30],
      ['GDC-CAST','Casting',25],['PT-INSP','CRAM',30],['GDC-CAST','REWORK',7]]) {
      const page=await browser.newPage();
      const url='http://127.0.0.1:5198/';
      const errors=[];
      page.on('pageerror',e=>errors.push(e.message));
      await page.route('**/*',r=>r.request().url()===url?r.fulfill({path:process.argv[2]+'/01-TRY-IN-BROWSER.html',contentType:'text/html'}):r.abort());
      await page.goto(url);
      await page.context().setOffline(true);
      await page.waitForSelector('html[lang=en] .support');
      page.once('dialog',d=>d.accept());
      await page.click('#lang');
      await page.waitForSelector('html[lang=hi] .support');
      await page.check('[name=station][value="'+station+'"]');
      await page.check('[name=shift][value=S1]');
      await page.click('#app form button[type=submit]');
      await page.getByRole('button',{name:kind==='REWORK'?'रीवर्क':'रिजेक्ट',exact:true}).first().click();
      await require('./previous-form.cjs')(page);
      if(kind==='REWORK') {
        await page.locator('[name=reworkOperation]').first().check();
      } else if(station!=='PT-INSP') await page.check('[name=category][value="'+kind+'"]');
      const inputs=page.locator('.defects input');
      await inputs.first().waitFor();
      assert.equal(await inputs.count(),count);
      if (kind === 'MR') {
        await inputs.first().focus();
        await page.keyboard.press('ArrowRight');
        assert.equal(await inputs.nth(1).evaluate(el=>el.checked && el===document.activeElement),true);
        assert.equal(await inputs.nth(1).evaluate(el=>{
          const style=getComputedStyle(el.closest("label"));
          return el.matches(":focus-visible") && style.outlineStyle==="solid" && parseFloat(style.outlineWidth)>=3;
        }),true);
      }
      await inputs.last().check();
      assert.equal(await inputs.last().isChecked(),true);
      for(const width of [360,390,800,1280]) {
        await page.setViewportSize({width,height:960});
        await checkGrid(page,station+' '+kind+' '+width);
      }
      if (kind === 'MR') {
        await page.getByRole('button',{name:'होल्ड दर्ज करें',exact:true}).click();
        const instruction = await page.innerText('#dlgBody');
        assert.match(instruction,/टैग लगाकर उसे अलग रखें/);
        assert.match(instruction,/सेक्शन इंचार्ज कैविटी की पुष्टि/);
        assert.match(instruction,/बुकिंग न करें/);
      }
      assert.deepEqual(errors,[]);
      await page.close();
    }
  } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
