// R124: the practice page with the network off: three downloads, nothing else requested, the language switch, and Reset practice keeping what is not its own.
// Synthetic. Usage: node r124-offline.cjs KIT_DIR
const { chromium } = require('playwright'), fs = require('node:fs'), os = require('node:os'), path = require('node:path'), assert = require('node:assert/strict');
(async () => {
  const kit = path.join(process.argv[2], '01-TRY-IN-BROWSER.html'), down = fs.mkdtempSync(path.join(os.tmpdir(), 'r124-'));
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined });
  try {
    const ctx = await browser.newContext({ viewport: { width: 360, height: 800 } }), url = 'http://127.0.0.1:5198/', other = [];
    await ctx.route('**/*', r => { if (r.request().url() === url) return r.fulfill({ path: kit, contentType: 'text/html' }); other.push(r.request().url()); return r.abort(); });
    const page = await ctx.newPage(); page.on('dialog', d => d.accept());
    await page.goto(url); await page.waitForSelector('#app form'); await ctx.setOffline(true);
    for (const id of ['overview', 'example', 'blank']) {
      const link = page.locator('#' + id); await link.evaluate(e => { e.closest('details').open = true; });
      const wait = page.waitForEvent('download'); await link.click(); const file = await wait;
      assert.match(file.suggestedFilename(), /^[\w-]+\.xlsx$/); await file.saveAs(path.join(down, file.suggestedFilename()));
      assert.equal(fs.readFileSync(path.join(down, file.suggestedFilename())).subarray(0, 2).toString(), 'PK');
    }
    assert.deepEqual(other, []);
    await ctx.setOffline(false);   // the page is reloaded from the same local copy
    const draft = await page.evaluate(() => {
      const k = 'qr.recovery.' + location.origin + '|97.{"station":"SYN-OTHER"}.unrelated.abc';
      localStorage[k] = JSON.stringify({ kind: 'Rejection', payload: { remarks: 'SYN-unrelated' }, at: new Date().toISOString() });
      localStorage['qr.quarantine.' + location.origin + '|97.abc'] = 'SYN-archived'; localStorage['synthetic-control'] = 'SYN-control'; return k;
    });
    await Promise.all([page.waitForNavigation(), page.click('#restartDemo')]);
    assert.deepEqual(await page.evaluate(k => [k, 'qr.quarantine.' + location.origin + '|97.abc', 'synthetic-control'].map(x => localStorage[x] != null), draft), [true, true, true]);
    await page.waitForSelector('#app form');
    const label = () => page.locator('.trybar b').innerText(), first = await label();
    await Promise.all([page.waitForNavigation(), page.click('#lang')]); await page.waitForSelector('#app form');
    assert.notEqual(await label(), first); assert.equal(await page.evaluate(() => document.documentElement.lang), 'hi');
    assert.deepEqual(other, []);
    console.log('PASS: downloads, offline, reset and language');
  } finally { await browser.close(); fs.rmSync(down, { recursive: true }); }
})().catch(e => { console.error(e); process.exit(1); });
