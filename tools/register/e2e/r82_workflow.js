// R82 (Astra's review of R81): the tablet's part. Loopback API answers only (no database); every name, number and figure is
// synthetic. Run alone (node tools/register/e2e/r82_workflow.js [check ...]). With R6X_SHOTS=<dir> the new tablet states are saved
// as r82_*_tablet.jpg (1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its wwwroot), as the
// before/after run against the R81 tablet code does.
// Each check is one of:
//   individual_decisions      An unreadable entry cannot be verified, approved or given a rework result from its card.
//   m1_rejection_casting_date  M1: a chosen rejection is confirmable only when the casting date it carries (in its payload or on the
//                              booking) is a real day written exactly; a rejection with no casting date (no key, or null) stays
//                              confirmable. The card never shows an impossible day as another day: 2031-02-29 is shown as written,
//                              never as "Sat, Mar 1 2031". R81 checked only a leak test's casting date
//   m2_booking_time            M2: a chosen booking whose booking time (createdAt) is not a real time (2031-02-29T07:02:00Z,
//                              2032-02-30T07:02:00Z, 25 o'clock) is not confirmable. R81 read it through Date.parse
//   l1_validity_ownership      Astra R81 answer 2: the tablet's sentence is cleared only on a control the tablet gave it to; a custom
//                              error set by another check stays (and is what the browser says) until that check clears it
//   l1_range_order_wording     Astra R81 answer 3: a range turned round says "To date changed to {0} to match the From date." (and
//                              From), in English and in Hindi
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
  await page.screenshot({ path: path.join(dir, `r82_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: false });
};
const MISSING = /could not be shown in full/;
const choose = async (page, n) => page.getByLabel(new RegExp('Select booking: entry ' + gid(n).slice(0, 8))).check();
/** a synthetic CRAM rejection found at PT, as Astra's reproduction */
const cram = (x = {}) => ({ machineId: 1, modelId: 1, category: 'CRAM', defect: 'Synthetic Defect A', quantity: 1, detectionStage: 'PT', sourceStage: 'GDC', castingShift: 'S1', ...x });

/** One chosen booking (number 2 of 3) built by `two(n)`: is Confirm on, what does the row say, and is anything sent. */
async function chosen(browser, base, two, extra, label, ok, look) {
  const list = () => [1, 2, 3].map(n => n === 2 ? two(n) : rowEntry(n, 'Submitted', 1, { payload: cram({ castingDate: '2032-02-28' }) }));
  const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { extra });
  try {
    await openRow(page);
    await choose(page, 2);
    await until(page, async () => /Selected: 1 of 3/.test(await selStatus(page)), label + ': booking 2 chosen');
    const off = await page.locator('#selConfirm').isDisabled();
    const text = await said(page.locator('#rowDrill'));
    console.log(`  r82 ${label}: Confirm ${off ? 'off' : 'on'}${MISSING.test(text) ? ', said: could not be shown in full' : ''}`);
    const card = page.locator('#rowDrill li.entry').filter({ hasText: gid(2).slice(0, 8) });
    assert.equal(await card.getByRole('button', { name: 'Correct Entry', exact: true }).isEnabled(), ok, label + ': individual decision');
    assert.ok(await card.getByRole('button', { name: 'Wrong Entry', exact: true }).isEnabled(), 'can report an unreadable booking');
    if (look) await look(page, (await page.locator('#rowDrill').innerText()).replace(/\s+/g, ' '));   // the whole row (said() keeps 500 characters)
    if (ok) {
      assert.equal(off, false, label + ': confirmable');
      await page.locator('#selConfirm').click();
      await page.locator('#dlg').getByText('Exactly these 1 bookings are decided', { exact: false }).waitFor({ timeout: 3000 });
      await page.locator('#dlgCancel').click();
    } else {
      assert.equal(off, true, label + ': Confirm stays off');
      assert.match(text, MISSING, label + ': said as not shown in full');
    }
    assert.equal(st.groups.length, 0, label + ': nothing sent');
    assert.deepEqual(st.errors, [], label + ': no page error');
    return !ok === off;
  } finally { await context.close(); }
}

/** M1: a rejection's casting date in the confirmation is a real day written exactly; none at all is still fine. */
async function m1_rejection_casting_date(browser, base) {
  const extra = { category: 'CRAM', defect: 'Synthetic Defect A' };
  const cases = [
    ['payload 2031-02-29', { castingDate: '2031-02-29' }, null, false],
    ['payload 2032-04-31', { castingDate: '2032-04-31' }, null, false],
    ['payload 0000-01-01', { castingDate: '0000-01-01' }, null, false],
    ['payload 2032-01-01junk', { castingDate: '2032-01-01junk' }, null, false],
    ['payload ""', { castingDate: '' }, null, false],
    ['booking 2031-02-29', { castingDate: '2032-02-28' }, '2031-02-29', false],
    ['two different real days', { castingDate: '2032-02-28' }, '2032-02-27', false],
    ['payload 2032-02-29', { castingDate: '2032-02-29' }, null, true],
    ['payload null', { castingDate: null }, null, true],
    ['payload absent', {}, null, true],
  ];
  const wrong = [];
  for (const [label, p, top, ok] of cases) {
    const two = n => rowEntry(n, 'Submitted', 1, { payload: cram(p), castingDate: top });
    const look = async (page, text) => {
      if (label === 'payload 2031-02-29') {
        // the impossible day is shown as written, never rolled over to 1 March
        assert.doesNotMatch(text, /Mar 1 2031|1 Mar 2031|1 मार्च 2031/, 'not shown as 1 March');
        assert.match(text, /Cast on 2031-02-29/, 'shown as written');
        console.log('  r82 M1 the card reads: "Cast on 2031-02-29 · Shift S1"');
        await shot(page, 'm1_rejection_2031_02_29');
      }
      if (label === 'payload 2032-02-29') assert.match(text, /Cast on \S+,? (?:Feb 29|29 Feb) 2032/, 'a real 29 February is shown as itself');
    };
    try { if (!await chosen(browser, base, two, extra, 'M1 rejection ' + label, ok, look)) wrong.push(label); }
    catch (e) { wrong.push(label + ': ' + e.message.split('\n')[0]); }
  }
  await chosen(browser, base, n => rowEntry(n, 'Submitted'), { productionDate: '2031-02-29' }, 'invalid row day', false);
  assert.deepEqual(wrong, [], 'rejection casting dates judged as a real day written exactly');
}

/** M2: the booking time read by the strict server-time reader. */
async function m2_booking_time(browser, base) {
  const cases = [
    ['2031-02-29T07:02:00Z', false], ['2032-02-30T07:02:00Z', false], [`${H.date}T25:00:00Z`, false], [`${H.date}T07:02:00`, true], [`${H.date}T07:02:00.1234567Z`, true],
  ];
  for (const t of ['2032-03-01T00:15:00+05:30', '2032-03-01T23:45:00-03:00']) {
    const two = n => rowEntry(n, 'Submitted', 1, { createdAt: t });
    await chosen(browser, base, two, {}, t, true, async page => {
      const expected = await page.evaluate(value => new Date(value).toLocaleTimeString(undefined, { hour: '2-digit', minute: '2-digit' }), t);
      const card = page.locator('#rowDrill li.entry').filter({ hasText: gid(2).slice(0, 8) });
      assert.ok((await card.innerText()).includes(expected), 'offset converted on card');
      await page.locator('#selConfirm').click();
      await page.locator('#dlgCancel').waitFor({ timeout: 3000 });
      assert.ok((await page.locator('#dlg').innerText()).includes(expected), 'same instant in confirmation');
      await page.locator('#dlgCancel').click();
    });
  }
  const wrong = [];
  for (const [t, ok] of cases) {
    const two = n => rowEntry(n, 'Submitted', 1, { payload: cram({ castingDate: '2032-02-28' }), createdAt: t });
    const look = t === '2031-02-29T07:02:00Z' ? page => shot(page, 'm2_booking_time_2031_02_29') : null;
    try { if (!await chosen(browser, base, two, { category: 'CRAM' }, 'M2 booking time ' + t, ok, look)) wrong.push(t); }
    catch (e) { wrong.push(t + ': ' + e.message.split('\n')[0]); }
  }
  assert.deepEqual(wrong, [], 'booking times judged by the strict reader');
}

/** Astra R81 answer 2: the tablet clears only its own sentence. */
async function l1_validity_ownership(browser, base) {
  const st = { errors: [] };
  const station = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Transfer'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
  const { context, page } = await H.makerPage(browser, base, st, { stations: [station], submit: () => null });
  try {
    const form = page.locator('#app form');
    await page.locator('.actions button').filter({ hasText: 'Transfer / return' }).first().click(); await page.waitForSelector('form h2');
    await form.locator('select[name=toLocation]').selectOption('PT');
    const q = form.locator('input[name=quantity]');
    const save = () => form.locator('button[type=submit]').click();
    const posts = () => st.posts.filter(p => p.path.endsWith('/submissions')).length;
    // another check's error: kept through typing and through the browser's check
    await q.fill('3');
    await q.evaluate(n => n.setCustomValidity('Synthetic other check'));
    await q.fill('4');
    assert.equal(await q.evaluate(n => n.validationMessage), 'Synthetic other check', 'another check\'s error is not cleared by typing');
    await save(); await page.waitForTimeout(300);
    assert.equal(await q.evaluate(n => n.validationMessage), 'Synthetic other check', 'nor replaced by the tablet\'s sentence');
    assert.equal(posts(), 0, 'nothing sent while another check holds an error');
    console.log('  r82 L1 another check\'s error kept through typing and Save: "Synthetic other check"');
    // that check clears it; the tablet's own sentence then comes and goes as before
    await q.evaluate(n => n.setCustomValidity(''));
    await q.fill('1.5'); await save(); await page.waitForTimeout(300);
    assert.equal(await q.evaluate(n => n.validationMessage), 'Enter a whole number.', 'the tablet\'s sentence');
    // Reverse order: a different validator replaces the tablet message on an already tracked field.
    for (const event of ['invalid', 'input', 'change']) {
      const kept = await q.evaluate((n, type) => {
        n.setCustomValidity('');
        n.checkValidity();
        const first = n.validationMessage;
        n.setCustomValidity('Synthetic replacement');
        if (type === 'invalid') n.checkValidity();
        else n.dispatchEvent(new Event(type, { bubbles: true }));
        return [first, n.validationMessage];
      }, event);
      assert.deepEqual(kept, ['Enter a whole number.', 'Synthetic replacement'], event);
    }
    await q.evaluate(n => { n.setCustomValidity(''); n.checkValidity(); });
    await q.fill('2');
    assert.equal(await q.evaluate(n => n.validity.customError), false, 'the tablet\'s own sentence is cleared on change');
    await save();
    await until(page, () => posts() === 1, 'the transfer of 2 is sent');
    console.log('  r82 L1 the tablet\'s own sentence cleared on change; 2 sent');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** Astra R81 answer 3: the turned-round range wording, in English and Hindi. */
async function l1_range_order_wording(browser, base) {
  const want = {
    en: { to: 'To date changed to {0} to match the From date.', from: 'From date changed to {0} to match the To date.' },
    hi: { to: '“तक” की तारीख “से” के बराबर कर दी गई। नई तारीख {0} है।', from: '“से” की तारीख “तक” के बराबर कर दी गई। नई तारीख {0} है।' },
  };
  for (const lang of ['en', 'hi']) {
    const st = { errors: [] };
    const summary = u => ({ status: u.searchParams.get('status') || 'Verified', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], readAt: `${H.date}T09:00:00Z`, watermark: '1000', arrivedBehind: 0 });
    const { context, page } = await H.reviewerPage(browser, base, st, 'PlantQualityManager', 43, { summary });
    const asked = () => st.reads.filter(r => r.includes('/review/summary')).map(r => new URL('http://x' + r).searchParams).map(q => [q.get('from'), q.get('to')]);
    const note = () => page.locator('#app p.note[role=status]').allInnerTexts();
    const long = iso => page.evaluate(([d, l]) => new Date(d + 'T00:00:00').toLocaleDateString(l === 'hi' ? 'hi-IN' : undefined, { day: 'numeric', month: 'long', year: 'numeric' }), [iso, lang]);
    try {
      if (lang === 'hi') { await page.evaluate(() => localStorage.setItem('qr.register.lang', 'hi')); await page.reload(); st.reads.length = 0; }
      await until(page, async () => asked().length >= 1, lang + ': the first summary read');
      const dates = page.locator('#app .filters input[type=date]');
      const set = async (i, v) => { await dates.nth(i).fill(v); await page.waitForTimeout(300); };
      await set(1, '2032-02-20'); await set(0, '2032-02-10');
      // From after To: To moves to From
      await set(0, '2032-03-01');
      const toSaid = want[lang].to.replace('{0}', await long('2032-03-01'));
      await until(page, async () => (await note()).includes(toSaid), lang + ': the To note');
      console.log(`  r82 range ${lang} From 2032-03-01 after To: "${toSaid}"`);
      if (lang === 'hi') await shot(page, 'range_order_hi');
      assert.deepEqual(asked().pop(), ['2032-03-01', '2032-03-01']);
      // To before From: From moves to To
      await set(1, '2032-02-20');
      const fromSaid = want[lang].from.replace('{0}', await long('2032-02-20'));
      await until(page, async () => (await note()).includes(fromSaid), lang + ': the From note');
      console.log(`  r82 range ${lang} To 2032-02-20 before From: "${fromSaid}"`);
      assert.deepEqual(asked().pop(), ['2032-02-20', '2032-02-20']);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

async function individual_decisions(browser, base) {
  for (const [role, status, kind, actions] of [
    ['QualityManager', 'Submitted', 'Rejection', ['Correct Entry']],
    ['PlantQualityManager', 'Verified', 'Rejection', ['Approve']],
    ['QualityManager', 'Submitted', 'Rework', ['Correct Entry', 'Rework PASS', 'Rework FAIL']],
  ]) {
    const payload = kind === 'Rework' ? { reworkStage: 'MC', reworkOperation: 'Welding', operations: 1 } : cram();
    const bad = kind === 'Rejection' && status === 'Submitted'
      ? { payload: cram({ castingDate: '2031-02-29' }) }
      : { payload, createdAt: '2031-02-29T07:02:00Z' };
    const list = () => [rowEntry(1, status, 1, bad), rowEntry(2, status, 1, { payload })];
    const { context, page, st } = await pagedRows(browser, base, role, role === 'QualityManager' ? 42 : 43, list, { extra: { kind } });
    try {
      const sent = [];
      await page.route('**/submissions/*/decision', route => { sent.push(route.request().url()); return route.abort(); });
      await openRow(page);
      for (const name of actions) {
        const buttons = page.locator('#rowDrill li.entry').getByRole('button', { name, exact: true });
        assert.equal(await buttons.count(), 2, name);
        assert.ok(await buttons.first().isDisabled(), name + ' blocked');
        assert.ok(await buttons.last().isEnabled(), name + ' available for valid booking');
        // Exercise the decision guard independently of the disabled button.
        await buttons.first().evaluate(b => { document.getElementById('toast').hidden = true; b.disabled = false; b.click(); });
        await page.locator('#toast').filter({ hasText: 'could not be shown in full' }).waitFor({ timeout: 3000 });
      }
      assert.equal(await page.locator('#dlg[open]').count(), 0);
      assert.deepEqual(sent, []);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

const checks = { individual_decisions, m1_rejection_casting_date, m2_booking_time, l1_validity_ownership, l1_range_order_wording };
module.exports = async function r82(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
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
      try { await run(browser, base); pass++; console.log(`PASS: r82_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r82_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r82_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
