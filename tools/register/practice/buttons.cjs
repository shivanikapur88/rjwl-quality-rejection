// Check the extracted HTML, including the bytes delivered by the Excel links.
const { chromium } = require('playwright');
const fs = require('node:fs'), assert = require('node:assert/strict');
const dir = process.argv[2];
(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    const p = await browser.newPage({ acceptDownloads: true });
    p.setDefaultTimeout(12000);
    const url = 'http://127.0.0.1:5198/';
    const errors = [];
    p.on('pageerror', e => errors.push(e.message));
    await p.route('**/*', route => {
      if (route.request().url() === url) return route.fulfill({ path: dir + '/01-TRY-IN-BROWSER.html', contentType: 'text/html' });
      errors.push('Unexpected network request'); return route.abort();
    });
    await p.goto(url);
    await p.context().setOffline(true);
    await p.waitForSelector('.support');
    assert.match(await p.locator('.trybar b').innerText(), /^R140 · /);
    await p.locator('#help summary').click();
    for (const [link, file] of [['overview','Management-review.xlsx'],['example','Worked-shift.xlsx'],['blank','Machine-master-blank.xlsx']]) {
      const [d] = await Promise.all([p.waitForEvent('download'),p.click('#'+link)]);
      assert.equal(d.suggestedFilename(), file);
      assert.ok(fs.readFileSync(await d.path()).equals(fs.readFileSync(dir + '/' + file)));
      console.log('PASS download', file);
    }
    await p.click('#help summary');
    const press = name => p.getByRole('button',{ name, exact:true }).first().click();
    async function layout(state) {
      for (const width of [360,390,800,1280]) {
        await p.setViewportSize({width,height:920});
        const result = await p.evaluate(() => {
          const issues = [];
          const boxes = [];
          const light = c => c.match(/\d+/g).slice(0,3).map(n=>Number(n)/255)
            .map(v=>v<=0.04045?v/12.92:Math.pow((v+0.055)/1.055,2.4)).reduce((sum,v,i)=>sum+v*[.2126,.7152,.0722][i],0);
          for (const el of document.querySelectorAll('.support button, #dlg button, #restartDemo')) {
            const b=el.getBoundingClientRect(), s=getComputedStyle(el);
            if(!b.width || !b.height) continue;
            const a=light(s.color), z=light(s.backgroundColor);
            const ratio=(Math.max(a,z)+.05)/(Math.min(a,z)+.05);
            if (ratio<4.5 || b.height<48 || b.width<48 || el.scrollWidth>el.clientWidth+1 ||
                el.scrollHeight>el.clientHeight+1 || b.left<0 || b.right>innerWidth || parseFloat(s.fontSize)<16)
              issues.push([el.textContent,b.width,b.height,ratio,s.fontSize]);
            if(!el.closest('.support')) continue;
            for(const r of boxes) if(b.left<r.right && b.right>r.left && b.top<r.bottom && b.bottom>r.top) issues.push('Overlap');
            boxes.push(b);
          }
          if(document.documentElement.scrollWidth>innerWidth) issues.push('Page overflow');
          return issues;
        });
        console.log(state,width,JSON.stringify(result));assert.deepEqual(result,[]);
      }
    }
    await layout('Start');
    p.once("dialog", d => d.accept());
    await p.click('#lang');
    await press('समस्या बताएँ');
    await layout('Hindi report');
    await p.click('#dlgCancel');
    p.once("dialog", d => d.accept());
    await p.click('#lang');
    await p.check('input[name=station][value=MC-LINE]');
    await p.check('input[name=shift][value=S1]');
    await p.click('#app form button[type=submit]');
    await press('Reject');
    await layout('Form');
    await p.locator('.support button').first().focus();
    await p.keyboard.press('Tab');
    assert.equal(await p.evaluate(()=>document.activeElement.matches('.support button:focus-visible') && getComputedStyle(document.activeElement).outlineWidth==='3px'),true);
    await press('Back');
    await press('Reject');
    p.once("dialog", d => d.accept());
    await p.click('#lang');
    await p.waitForSelector('html[lang=hi] .support');
    assert.match(await p.locator('.trybar b').innerText(), /^R140 · /);
    await p.check('input[name=station][value=MC-LINE]');
    await p.check('input[name=shift][value=S1]');
    await p.click('#app form button[type=submit]');
    await press('रिजेक्ट'); await require('./previous-form.cjs')(p);
    await p.waitForSelector('input[name=category]');
    await layout('Hindi form');
    await p.check('[name=category][value=MR]');
    await p.locator('.defects input').first().check();
    for(const width of [360,390,800,1280]) {
      await p.setViewportSize({width,height:1024});
      await require('./defects.cjs')(p,'Hindi MR '+width);
    }
    assert.deepEqual(errors,[]);
    console.log('PASS touch targets, alignment, font, contrast, keyboard focus and Back');
  } finally { await browser.close(); }
})().catch(e=>{ console.error(e);process.exitCode=1; });
