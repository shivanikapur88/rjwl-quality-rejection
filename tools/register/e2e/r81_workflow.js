// R81 (Astra's review of R80): the tablet's part. Loopback API answers only (no database); every name, number and figure is
// synthetic. Run alone (node tools/register/e2e/r81_workflow.js [check ...]). With R6X_SHOTS=<dir> the new tablet states are saved
// as r81_*_tablet.jpg (1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its wwwroot), as the
// before/after run against the R80 tablet code does.
// Each check is one of:
//   m1_casting_dates_in_confirmation  M1: a chosen leak test is confirmable only with a casting date written exactly yyyy-mm-dd that
//                                     is a real day: 2032-02-29 (a leap year) is; 2031-02-29, 2032-04-31, 0000-01-01,
//                                     2032-01-01junk, 2032-02-29T00:00:00 and "soon" are not (Confirm off, nothing sent). R80 read the
//                                     first ten characters through Date.parse, which rolled 2031-02-29 over to 1 March and took year 0
//   l1_form_messages                  L1: the browser keeps its own checks on the operator's form (a whole number, the highest number,
//                                     the latest casting date) and says them in the tablet's words, in Hindi when the tablet is in
//                                     Hindi; where the browser does not check, the tablet's own check refuses 1.5 ("Enter a whole
//                                     number."). Nothing is sent. 2 is sent
//   l1_range_notes                    Astra R80 (range note): the note names the date that moved and the date it moved to; a From
//                                     chosen after To (or a To before From) moves the other date and says so too
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H74 } = require('./r74_workflow.js');
const R75 = require('./r75_workflow.js');
const { until } = H;
const { rowEntry, gid, selStatus } = H74;
const { pagedRows, openRow, said } = R75.helpers;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  fs.mkdirSync(dir, { recursive: true });
  await page.screenshot({ path: path.join(dir, `r81_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: false });
};
const MISSING = /could not be shown in full/;
const choose = async (page, n) => page.getByLabel(new RegExp('Select booking: entry ' + gid(n).slice(0, 8))).check();
const leak = (x = {}) => ({ wheelId: 'SYN-W-0001', castingDate: H.date, leakResult: 'Fail', machineId: 1, modelId: 1, ...x });

/** M1: a leak test's casting date in the confirmation of chosen bookings is a real day, written exactly. */
async function m1_casting_dates_in_confirmation(browser, base) {
  const cases = [
    ['2032-02-29', true], ['2031-02-29', false], ['2032-04-31', false], ['0000-01-01', false],
    ['2032-01-01junk', false], ['2032-02-29T00:00:00', false], ['soon', false],
  ];
  const wrong = [];
  for (const [day, ok] of cases) {
    const list = () => [1, 2, 3].map(n => rowEntry(n, 'Submitted', 1, { payload: n === 2 ? leak({ castingDate: day }) : leak(), quantity: 1 }));
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { extra: { kind: 'LeakTest', category: null, unit: 'entries', defect: 'Leak test Fail' } });
    try {
      await openRow(page);
      await choose(page, 2);
      await until(page, async () => /Selected: 1 of 3/.test(await selStatus(page)), 'booking 2 chosen');
      const off = await page.locator('#selConfirm').isDisabled();
      const text = await said(page.locator('#rowDrill'));
      console.log(`  r81 M1 casting date "${day}": Confirm ${off ? 'off' : 'on'}${MISSING.test(text) ? ', said: could not be shown in full' : ''}`);
      if (day === '2031-02-29') await shot(page, 'm1_casting_2031_02_29');
      if (!ok && !off) { wrong.push(day); continue; }
      if (ok) {
        await page.locator('#selConfirm').click();
        await page.locator('#dlg').getByText('Exactly these 1 bookings are decided', { exact: false }).waitFor({ timeout: 3000 });
        await page.locator('#dlgCancel').click();
      } else {
        assert.match(text, MISSING, day + ': said as not shown in full');
      }
      assert.equal(st.groups.length, 0, day + ': nothing sent');
      assert.deepEqual(st.errors, [], day + ': no page error');
    } finally { await context.close(); }
  }
  assert.deepEqual(wrong, [], 'confirmable with a casting date that is not a real day written exactly');
}

/** L1: the browser's own checks stay on and speak the tablet's words; the tablet's own check holds whole numbers too. */
async function l1_form_messages(browser, base) {
  for (const lang of ['en', 'hi']) {
    const st = { errors: [] };
    const station = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Transfer', 'LeakTest'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
    const init = lang === 'hi' ? () => localStorage.setItem('qr.register.lang', 'hi') : undefined;
    const { context, page } = await H.makerPage(browser, base, st, { stations: [station], submit: () => null, init });
    try {
      const form = page.locator('#app form');
      const tr = s => page.evaluate(x => I18N.tr(x), s);
      const open = async label => { const t = await tr(label); await page.locator('.actions button').filter({ hasText: t }).first().click(); await page.waitForSelector('form h2'); };
      const save = () => form.locator('button[type=submit]').click();
      const posts = () => st.posts.filter(p => p.path.endsWith('/submissions')).length;
      const message = name => form.locator(`input[name=${name}]`).evaluate(n => n.validationMessage);
      await open('Transfer / return');
      await form.locator('select[name=toLocation]').selectOption('PT');
      // a fraction: the browser stops it (step 1) and says the tablet's sentence
      await form.locator('input[name=quantity]').fill('1.5');
      await save(); await page.waitForTimeout(300);
      const whole = await tr('Enter a whole number.');
      assert.equal(await message('quantity'), whole, lang + ': the browser says the tablet\'s whole-number sentence');
      console.log(`  r81 L1 ${lang} transfer 1.5, the browser's check says: ${await message('quantity')}`);
      if (lang === 'hi') await shot(page, 'l1_whole_number_hi');
      assert.equal(posts(), 0, lang + ': 1.5 is not sent (browser check)');
      // above the highest number: the tablet's sentence again
      await form.locator('input[name=quantity]').fill('100000');
      assert.equal(await form.locator('input[name=quantity]').evaluate(n => n.validity.customError), false, lang + ': a changed value is judged afresh (the earlier sentence is cleared)');
      await save(); await page.waitForTimeout(300);
      assert.equal(await message('quantity'), await tr('Enter a number of 99999 or less.'), lang + ': the highest number in the tablet\'s words');
      console.log(`  r81 L1 ${lang} transfer 100000, the browser's check says: ${await message('quantity')}`);
      assert.equal(posts(), 0, lang + ': 100000 is not sent');
      // where the browser does not check, the tablet's own check refuses the fraction
      await form.locator('input[name=quantity]').fill('1.5');
      await form.evaluate(f => { f.noValidate = true; });
      await save();
      await form.getByText(whole, { exact: true }).waitFor({ timeout: 3000 });
      console.log(`  r81 L1 ${lang} transfer 1.5 with the browser's check off: the tablet says "${whole}"`);
      await page.waitForTimeout(300);
      assert.equal(posts(), 0, lang + ': 1.5 is not sent (tablet check)');
      await form.evaluate(f => { f.noValidate = false; });
      await form.locator('input[name=quantity]').fill('2');
      await save();
      await until(page, () => posts() === 1, lang + ': the transfer of 2 is sent');
      assert.equal(st.posts.find(p => p.path.endsWith('/submissions')).body.payload.quantity, 2);
      // a leak test's casting date after the production day: the browser stops it and says the latest day in the tablet's words
      await open('Leak test'); await page.waitForSelector('form input[name=castingDate]');
      const max = await form.locator('input[name=castingDate]').getAttribute('max');
      await form.locator('input[name=wheelId]').fill('SYN-W-0002');
      await form.locator('input[name=castingDate]').fill('2099-01-01');
      await save(); await page.waitForTimeout(300);
      const dm = await message('castingDate');
      const long = await page.evaluate(([iso, l]) => new Date(iso + 'T00:00:00').toLocaleDateString(l === 'hi' ? 'hi-IN' : undefined, { day: 'numeric', month: 'long', year: 'numeric' }), [max, lang]);
      assert.equal(dm, (await tr('Choose a date on or before {0}.')).replace('{0}', long), lang + ': the latest casting date in the tablet\'s words');
      console.log(`  r81 L1 ${lang} casting date 2099-01-01 (max ${max}), the browser's check says: ${dm}`);
      assert.equal(posts(), 1, lang + ': the leak test is not sent');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** Astra R80 (range note): the note names the date that moved and its new value; a range turned round says so too. */
async function l1_range_notes(browser, base) {
  const st = { errors: [] };
  const summary = u => ({ status: u.searchParams.get('status') || 'Verified', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], readAt: `${H.date}T09:00:00Z`, watermark: '1000', arrivedBehind: 0 });
  const { context, page } = await H.reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary });
  const asked = () => st.reads.filter(r => r.includes('/review/summary')).map(r => new URL('http://x' + r).searchParams).map(q => [q.get('from'), q.get('to')]);
  const D = /(?:21 February 2032|February 21, 2032)/, D2 = /(?:1 March 2032|March 1, 2032)/, D3 = /(?:20 February 2032|February 20, 2032)/;
  const note = () => page.locator('#app p.note[role=status]').allInnerTexts();
  try {
    await until(page, async () => asked().length >= 1, 'the first summary read');
    const dates = page.locator('#app .filters input[type=date]');
    const set = async (i, v) => { await dates.nth(i).fill(v); await page.waitForTimeout(300); };
    // From 40 days before To: To moves to From + 30 and the note names it
    await set(0, '2032-01-22');
    await until(page, async () => (await note()).some(t => /^The maximum range is 31 days\. To date changed to /.test(t) && D.test(t)), 'the To note');
    console.log(`  r81 range From 2032-01-22: "${(await note()).find(t => /maximum range/.test(t))}"`);
    await shot(page, 'range_to_moved');
    assert.deepEqual(asked().pop(), ['2032-01-22', '2032-02-21']);
    // From after To: To moves to From, said
    await set(0, '2032-03-01');
    await until(page, async () => (await note()).some(t => /^To date changed to .*(, so it is not before the From date| to match the From date)\.$/.test(t) && D2.test(t)), 'the order note (To)');
    console.log(`  r81 range From 2032-03-01 after To: "${(await note()).find(t => /not before|match the From/.test(t))}"`);
    assert.deepEqual(asked().pop(), ['2032-03-01', '2032-03-01']);
    // To before From: From moves to To, said
    await set(1, '2032-02-20');
    await until(page, async () => (await note()).some(t => /^From date changed to .*(, so it is not after the To date| to match the To date)\.$/.test(t) && D3.test(t)), 'the order note (From)');
    console.log(`  r81 range To 2032-02-20 before From: "${(await note()).find(t => /not after|match the To/.test(t))}"`);
    assert.deepEqual(asked().pop(), ['2032-02-20', '2032-02-20']);
    // To 40 days after From: From moves to To − 30
    await set(1, '2032-03-31');
    await until(page, async () => (await note()).some(t => /^The maximum range is 31 days\. From date changed to /.test(t)), 'the From note');
    console.log(`  r81 range To 2032-03-31: "${(await note()).find(t => /maximum range/.test(t))}"`);
    assert.deepEqual(asked().pop(), ['2032-03-01', '2032-03-31']);
    // a range within 31 days in order says nothing
    await set(0, '2032-03-10');
    await page.waitForTimeout(300);
    assert.equal((await note()).filter(t => /date changed to/.test(t)).length, 0, 'no note when nothing moved');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { m1_casting_dates_in_confirmation, l1_form_messages, l1_range_notes };
module.exports = async function r81(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;

/** Run alone: serves the register (this checkout's wwwroot, or R6X_WWW=<dir>) on loopback and prints one PASS/FAIL line per check. */
async function standalone() {
  const http = require('node:http');
  const { chromium } = require('playwright');
  const www = path.resolve(process.env.R6X_WWW || path.resolve(__dirname, '../../../src/Quality.Api/wwwroot'));
  const types = { '.js': 'text/javascript', '.css': 'text/css', '.html': 'text/html', '.png': 'image/png', '.svg': 'image/svg+xml', '.json': 'application/json', '.webmanifest': 'application/manifest+json' };
  const server = http.createServer((req, res) => {
    let f = decodeURIComponent(new URL(req.url, 'http://localhost').pathname);
    if (f.endsWith('/')) f += 'index.html';
    const file = path.join(www, path.normalize(f));
    if (!file.startsWith(www + path.sep) || !fs.existsSync(file) || !fs.statSync(file).isFile()) { res.writeHead(404).end(); return; }
    res.writeHead(200, { 'Content-Type': types[path.extname(file)] || 'application/octet-stream', 'Cache-Control': 'no-store' });
    fs.createReadStream(file).pipe(res);
  });
  await new Promise(r => server.listen(0, '127.0.0.1', r));
  const base = `http://127.0.0.1:${server.address().port}`;
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined });
  let pass = 0, fail = 0;
  const only = process.argv.slice(2);
  try {
    for (const [name, run] of Object.entries(checks)) {
      if (only.length && !only.includes(name)) continue;
      try { await run(browser, base); pass++; console.log(`PASS: r81_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r81_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r81_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
