// R124: the practice page in English and Hindi at phone, tablet and desktop sizes, at 200% zoom and with reduced motion. Each screen is checked for
// sideways scrolling, WCAG 2.2 A and AA (axe), touch targets, clipped button text and a visible keyboard focus. Synthetic; nothing leaves the page.
// Usage: PRACTICE_AXE=axe.min.js node r124-widths.cjs KIT_DIR [SCREENSHOT_DIR]
const { chromium } = require('playwright'), fs = require('node:fs'), path = require('node:path');
const kit = path.join(process.argv[2], '01-TRY-IN-BROWSER.html'), out = process.argv[3], axe = fs.readFileSync(process.env.PRACTICE_AXE, 'utf8');
if (out) fs.mkdirSync(out, { recursive: true });
// a page zoomed to 200% has half the CSS pixels: a 1280 by 900 window becomes 640 by 450
const SIZES = [['phone 360', 360, 780, 1], ['phone 390', 390, 844, 1], ['tablet portrait', 800, 1280, 1], ['tablet landscape', 1280, 800, 1], ['desktop', 1280, 900, 1], ['desktop at 200%', 640, 450, 2]];
let checked = 0; const bad = [];
async function audit(p, tag) {
  const r = await p.evaluate(() => {
    const shown = e => { const s = getComputedStyle(e), b = e.getBoundingClientRect(); return s.visibility !== 'hidden' && s.display !== 'none' && b.width > 0 && b.height > 0; };
    const name = e => (e.id || e.name || e.textContent || e.tagName).trim().slice(0, 40);
    const controls = [...document.querySelectorAll('button,a[href],input:not([type=hidden]),select,textarea,summary,[role=button]')].filter(shown);
    return { sideways: document.documentElement.scrollWidth - document.documentElement.clientWidth,
      small: controls.filter(e => !['radio', 'checkbox'].includes(e.type)).filter(e => { const b = e.getBoundingClientRect(); return b.width < 24 || b.height < 24; }).map(name),
      clipped: controls.filter(e => e.tagName === 'BUTTON' && (e.scrollWidth > e.clientWidth + 1 || e.scrollHeight > e.clientHeight + 1)).map(name) };
  });
  if (!await p.evaluate(() => typeof axe !== 'undefined')) await p.addScriptTag({ content: axe });
  const rules = await p.evaluate(async () => (await axe.run(document, { runOnly: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'] })).violations.map(v => v.id + ' ' + v.nodes[0].target.join(' ')));
  await p.mouse.click(1, 1); let unseen = 0, tabbed = 0;
  for (let i = 0; i < 15; i++) {
    await p.keyboard.press('Tab');
    const f = await p.evaluate(() => { const e = document.activeElement; if (!e || e === document.body) return null; const at = x => { const s = getComputedStyle(x); return (s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0) || s.boxShadow !== 'none'; }; return at(e) || (e.closest('label') && at(e.closest('label'))); });
    if (f === null) break; tabbed++; if (!f) unseen++;
  }
  checked++;
  if (r.sideways > 0) bad.push(`${tag}: scrolls sideways by ${r.sideways}`);
  if (r.small.length) bad.push(`${tag}: small targets ${r.small}`);
  if (r.clipped.length) bad.push(`${tag}: clipped text ${r.clipped}`);
  if (rules.length) bad.push(`${tag}: ${rules}`);
  if (!tabbed || unseen) bad.push(`${tag}: focus not visible on ${unseen} of ${tabbed}`);
  if (out) await p.screenshot({ path: path.join(out, tag.replace(/[^\w%]+/g, '-') + '.png') });
}
(async () => {
  const b = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined }), url = 'http://127.0.0.1:5199/';
  for (const hi of [false, true]) for (const [size, width, height, scale] of SIZES) {
    const ctx = await b.newContext({ viewport: { width, height }, deviceScaleFactor: scale, timezoneId: 'Asia/Kolkata', reducedMotion: hi ? 'reduce' : 'no-preference' });
    const p = await ctx.newPage(); p.setDefaultTimeout(20000); const tag = `${hi ? 'hi' : 'en'} ${size}`;
    if(process.env.R140_SLOW==='1'){
      const cpu=await ctx.newCDPSession(p);
      await cpu.send('Emulation.setCPUThrottlingRate',{rate:6});
    }
    p.on('pageerror', e => bad.push(`${tag}: page error ${e.message}`)); p.on('dialog', d => d.accept());
    await p.route('**/*', r => r.request().url() === url ? r.fulfill({ path: kit, contentType: 'text/html' }) : r.abort());
    await p.goto(url); await p.waitForSelector('#app form');
    if (hi) { await Promise.all([p.waitForNavigation(), p.click('#lang')]); await p.waitForSelector('#app form'); }
    await audit(p, tag + ' start');
    const pick = (k, v) => p.locator(`[name=${k}][value="${v}"]`).first().check();
    await pick('station', 'GDC-CAST'); await pick('shift', 'S1'); await p.locator('#app form button[type=submit]').first().click();
    const reject = p.getByRole('button', { name: hi ? 'रिजेक्ट' : 'Reject', exact: true }).first(); await reject.waitFor(); await audit(p, tag + ' board');
    await reject.click(); await require('./previous-form.cjs')(p); await p.waitForSelector('#app form'); await audit(p, tag + ' reject form');
    // Save with nothing chosen: the error is announced, focused and readable at this size
    await p.locator('#app form button[type=submit]').first().click(); await p.waitForTimeout(150); await audit(p, tag + ' form with errors');
    await ctx.close();
  }
  await b.close();
  bad.forEach(x => console.log('FAIL ' + x)); console.log(`${checked - new Set(bad.map(x => x.split(': ')[0])).size} of ${checked} screens in order`); process.exit(bad.length ? 1 : 0);
})().catch(e => { console.error(e); process.exit(1); });
