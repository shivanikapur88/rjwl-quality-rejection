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
      const {choose,finish}=require('./steps138.cjs');
      await choose(page,'machineId');await choose(page,'category','MR');await choose(page,'defect');
      await page.locator('.grid137 button').filter({hasText:'SYN-MODEL-P83'}).first().click();
      await choose(page,'dieId');await page.locator('.days137 button').filter({hasText:/^10$/}).click();
      await page.locator('.shift138 button').filter({hasText:'S1'}).click();
      await finish(page);
      if(!await page.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value))throw Error('Expected automatic detection');
    }));
    // Both tabs now share recovery storage. First prove that two distinct
    // forms do not overwrite each other, then exercise one shared draft.
    const keys=await pages[0].evaluate(()=>Object.keys(localStorage).filter(k=>k.includes('qr.recovery.')));
    assert.equal(keys.length,2);
    const otherKey=keys[0], id=otherKey.split('.').at(-1);
    const draft=await pages[0].evaluate(key=>localStorage.getItem(key),otherKey);
    await pages[1].waitForFunction(async id => (await navigator.locks.query()).held.some(
      l=>l.name.startsWith('register-draft:') && l.name.endsWith(':'+id)), id);
    console.log('PASS original form owns the draft lock');
    for (const page of pages) await button(page,'Keep draft');
    await pages[0].evaluate(key=>localStorage.removeItem(key),keys[1]);
    await Promise.all(pages.map(async page => {
      await page.evaluate(() => {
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
      });
      await button(page, 'Reject');
      await button(page, 'Back');
      await button(page, 'Resume draft');
    }));
    const opened = page => page.locator('#app form').count();
    await Promise.all(pages.map(p=>p.waitForFunction(()=>document.querySelector('#app form') || window.sawBusy)));
    const flags=await Promise.all(pages.map(opened));
    assert.equal(flags[0]+flags[1],1);
    const owner=pages[flags.indexOf(1)], other=pages[flags.indexOf(0)];

    assert.deepEqual(await other.evaluate(()=>window.sentNumbers),[]);
    // Closing a tab may resolve before the browser releases its Web Lock.
    // Keep the busy-tab assertion above, then exercise recovery after release.
    const closeOwner=async()=>{
      await owner.close();
      await other.waitForFunction(async id=>{
        const locks=await navigator.locks.query();
        return !locks.held.some(l=>l.name.startsWith('register-draft:') && l.name.endsWith(':'+id));
      },id);
    };
    if (process.argv.includes('--saved-owner')) {
      // Saving in one simulated shift must prevent the other tab from consuming the copy.
      await owner.locator('.guided137 button.btn.primary:visible').last().click();
      await owner.waitForFunction(()=>window.sentNumbers.length===1);
      await owner.waitForSelector('.guided137 .note.ok');await button(owner,'Back');await owner.waitForSelector('#app .entry');
      if(process.argv.includes('--reset')){
        owner.once('dialog',d=>d.accept());
        await owner.click('#restartDemo');
        await owner.waitForSelector('[name=station]');
      }
      await closeOwner();
      await other.evaluate(([key,data])=>localStorage.setItem(key,data),[otherKey,draft]);
      await button(other,'Resume draft');
      await other.waitForFunction(()=>document.querySelector('#app form') || document.body.innerText.includes('already saved or placed'));
      assert.equal(await opened(other),0,'A completed draft reopened in the second tab');
      assert.deepEqual(await other.evaluate(()=>window.sentNumbers),[]);
      console.log('PASS second tab refuses a draft saved by the first tab');
      return;
    }
    await closeOwner();
    await button(other,'Resume draft');
    await other.locator('.guided137 button.btn.primary:visible').last().click();await other.waitForSelector('.guided137 .note.ok');await button(other,'Back');
    await other.waitForFunction(()=>window.sentNumbers.length===1);
    await other.evaluate(([key,data])=>localStorage.setItem(key,data),[otherKey,draft]);
    await button(other,'Reject'); await button(other,'Back'); await button(other,'Resume draft');
    await other.waitForFunction(()=>document.body.innerText.includes('already saved or placed'));
    assert.equal(await opened(other),0);
    assert.equal(await other.evaluate(()=>window.sentNumbers.length),1);
    console.log('PASS duplicate draft blocked, owner exit recovered, stale replay blocked');
  } finally {
    await browser.close();
  }
})().catch(e => { console.error(e); process.exitCode = 1; });
