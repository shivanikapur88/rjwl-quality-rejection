// A copied draft represents one physical entry, including after a tab closes.
const { chromium } = require('playwright');
const assert = require('node:assert/strict');
const path = require('node:path');

(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    const context = await browser.newContext();
    const url = 'http://127.0.0.1:5198/';
    await context.route('**/*', r => r.request().url() === url
      ? r.fulfill({ path: path.resolve(process.argv[2], '01-TRY-IN-BROWSER.html'), contentType: 'text/html' })
      : r.abort());
    const pages = await Promise.all([context.newPage(), context.newPage()]);
    const button = (page, name) => page.getByRole('button', { name, exact: true }).first().click();
    await Promise.all(pages.map(async page => {
      page.setDefaultTimeout(12000);
      await page.goto(url);
      await page.check('[name=station][value=MC-LINE]');
      await page.check('[name=shift][value=S1]');
      await page.click('#app form button[type=submit]');
      await button(page, 'Reject');
      await page.check('[name=category][value=MR]');
      await page.locator('[name=machineId]').first().check();
      await page.locator('[name=defect]').first().check();
      await page.selectOption('[name=modelId]', { label: 'SYN-MODEL-P83' });
      await page.locator('[name=dieId]').first().check();
      await page.fill('[name=castingDate]', '2026-12-10');
      await page.check('[name=castingShift][value=S1]');
      if(!await page.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');
    }));
    const draft = await pages[0].evaluate(() => sessionStorage.getItem(Object.keys(sessionStorage).find(k=>k.includes('qr.draft.'))));
    assert.equal(Object.keys(JSON.parse(draft)).length, 1);
    const id = Object.keys(JSON.parse(draft))[0];
    await pages[1].waitForFunction(async id => (await navigator.locks.query()).held.some(
      l=>l.name.startsWith('register-draft:') && l.name.endsWith(':'+id)), id);
    console.log('PASS original form owns the draft lock');
    // Practice uses a separate simulated shift per tab. Copy only the draft map
    // into the destination stint and redraw the shift before pressing Resume.
    await Promise.all(pages.map(async page => {
      await button(page, 'Keep draft');
      await page.getByRole('button',{name:'Resume draft'}).waitFor();
      await page.evaluate(data => {
        sessionStorage.setItem(Object.keys(sessionStorage).find(k=>k.includes('qr.draft.')), data);
        const fetch = window.fetch;
        window.sentNumbers = [];
        const toast = document.querySelector('#toast');
        new MutationObserver(()=>{
          if (!toast.hidden && toast.innerText.includes('already open in another tab')) window.sawBusy = true;
        }).observe(toast,{childList:true,subtree:true,attributes:true});
        window.fetch = (address, options) => {
          if (options?.method === 'POST' && String(address).endsWith('/submissions'))
            window.sentNumbers.push(JSON.parse(options.body).submissionId);
          return fetch(address, options);
        };
      }, draft);
      await button(page, 'Reject');
      await button(page, 'Back');
      await button(page, 'Resume draft');
    }));
    const opened = page => page.locator('#app form').count();
    await Promise.all(pages.map(p=>p.waitForFunction(()=>document.querySelector('#app form') || window.sawBusy)));
    const flags=await Promise.all(pages.map(opened));
    assert.equal(flags[0]+flags[1],1);
    const owner=pages[flags.indexOf(1)], other=pages[flags.indexOf(0)];
    const otherKey=await other.evaluate(()=>Object.keys(sessionStorage).find(k=>k.includes("qr.draft.")));
    assert.deepEqual(await other.evaluate(()=>window.sentNumbers),[]);
    await owner.close();
    await button(other,'Resume draft');
    await other.click('#app form button[type=submit]');
    await other.waitForFunction(()=>window.sentNumbers.length===1);
    await other.evaluate(([key,data])=>sessionStorage.setItem(key,data),[otherKey,draft]);
    await button(other,'Reject'); await button(other,'Back'); await button(other,'Resume draft');
    await other.waitForFunction(()=>document.body.innerText.includes('already saved or placed'));
    assert.equal(await opened(other),0);
    assert.equal(await other.evaluate(()=>window.sentNumbers.length),1);
    console.log('PASS duplicate draft blocked, owner exit recovered, stale replay blocked');
  } finally {
    await browser.close();
  }
})().catch(e => { console.error(e); process.exitCode = 1; });
