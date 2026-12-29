// F1: run on r132-assisted.sh's disposable loopback API before its cleanup.
// Both cases use the server under test. For the upgrade case the actual R134
// tablet writes its pending request, then the current tablet opens that storage.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { createHash, randomUUID } = require('node:crypto');
const { execFileSync } = require('node:child_process');
const { chromium } = require('playwright');
const { login, call, PW } = require('./seed.js');
const [,, base, seedFile] = process.argv;
assert.match(base, /^http:\/\/127\.0\.0\.1:\d+$/);
const seed = JSON.parse(fs.readFileSync(seedFile));
const r134 = new Map();
for (const [name, hash] of Object.entries({
  'register.js': '79a537479fd1ca87ab423a39ebf607c74fa5237a82a1e99e19241fd4f7588d18',
  'outbox.js': 'f7be2a5ab34a20595cec772786afc36002c43128b3eac14970fd21b3a767fa3b',
  'i18n.js': '1fc46723f02f5540bd9444b4b6385f5829e962c4695a4447cee5af568db52954'
})) {
  const body = process.env.R134_TABLET_JS ? fs.readFileSync(path.join(path.dirname(process.env.R134_TABLET_JS), name))
    : execFileSync('git', ['show', '2af7460ad7e8816ca5f1fec0f3ff680547cfeddf:src/Quality.Api/wwwroot/register/b14/' + name],
        { maxBuffer: 4 * 1024 * 1024 });
  assert.equal(createHash('sha256').update(body).digest('hex'), hash);
  r134.set(name, body);
}
const shift = { productionDate: seed.day, shiftCode: seed.shift, stationCode: 'MC-LINE', app: 14 };
async function api(token, path, body) {
  const response = await call(token, body ? 'POST' : 'GET', '/api/register/' + path, body);
  assert.ok(response.status >= 200 && response.status < 300, path + ' ' + response.status + ' ' + response.body?.code);
  return response.body;
}
async function posted(context, shopId, old) {
  const page = await context.newPage();
  page.setDefaultTimeout(8000);
  let served = 0;
  if (old) for (const [name, body] of r134) await page.route('**/b14/' + name, route => {
    served++;
    return route.fulfill({ contentType: 'application/javascript', body });
  });
  await page.goto(base + '/register/');
  await page.fill('#user', 'qm.a');
  await page.fill('#pass', PW);
  await Promise.all([page.waitForResponse(r=>r.url().endsWith('/context')), page.click('#loginForm button[type=submit]')]);
  await page.locator('nav.tabs button', { hasText: /^Posted/ }).click();
  assert.equal(served, old ? r134.size : 0);
  const filters = page.locator('#app .filters');
  const shop = filters.locator('select').first();
  if (await shop.inputValue() !== String(shopId)) await shop.selectOption(String(shopId));
  assert.equal(await filters.locator('input[type=date]').inputValue(), seed.day);
  assert.equal(await filters.locator('select').last().inputValue(), seed.shift);
  await page.getByRole('heading', { name: /^Posted entries/i }).waitFor();
  return page;
}
async function run(browser, maker, reviewer, hod, attendanceId, old) {
  const machineId = seed.machines[old ? 'SYN-M2' : 'SYN-M1'];
  const produced = old ? 702 : 701;
  const payload = { machineId, modelId: 1, produced, grossMachining: true };
  const root = randomUUID();
  const entry = { ...shift, kind: 'Production' };
  const created = await api(maker, 'submissions', { ...entry, submissionId: root, attendanceId, payload });
  const decide = (actor, id, decision) => api(actor, 'submissions/' + id + '/decision', { version: 1, decision });
  await decide(reviewer, root, 'Verify');
  await decide(hod, root, 'Approve');
  const ctx = await browser.newContext({ timezoneId: 'Asia/Kolkata', viewport: { width: 900, height: 1100 }, serviceWorkers: 'block' });
  try {
    const shopId = created.submission.shopId;
    const page = await posted(ctx, shopId, old);
    const card = page.locator('li.entry').filter({ has: page.locator('h3', { hasText: String(produced) }) });
    await card.getByRole('button', { name: 'Reverse', exact: true }).click();
    await page.fill('#app form [name=reason]', 'Synthetic reversal');
    // Reviewer A is already looking at the old figure. Reviewer B's change
    // reaches final approval before A sends the cancellation.
    const amended = randomUUID();
    await api(reviewer, 'submissions', { ...entry, submissionId: amended, amendsSubmissionId: root,
      payload: { ...payload, produced: produced + 10 }, reason: 'Synthetic recount' });
    await decide(hod, amended, 'Approve');
    let writes = 0;
    ctx.on('request', r => { if (r.method() === 'POST' && r.url().endsWith('/api/register/submissions')) writes++; });
    let outgoing, result;
    await page.route('**/api/register/submissions', async route => {
      if (route.request().method() !== 'POST') return route.continue();
      outgoing = route.request().postDataJSON();
      result = await route.fetch();
      await route.abort('connectionreset');
    });
    await page.locator('#app form button[type=submit]').click();
    await page.getByText(/No answer from the register:/).first().waitFor();
    assert.equal(result.status(), 201);
    assert.equal(outgoing.amendsSubmissionId, root);
    assert.equal(outgoing.isReversal, true);
    assert.equal(outgoing.payload.produced, produced);
    const id = outgoing.submissionId;
    const stored = (await api(hod, 'submissions/' + id)).submission;
    assert.equal(stored.current.produced, produced + 10);
    assert.equal(stored.status, 'Submitted');
    const pending = await page.evaluate(id => Object.entries(localStorage)
      .find(([key]) => key.startsWith('rjwl.register.am1.') && key.endsWith('.' + id)), id);
    assert.ok(pending);
    assert.deepEqual(JSON.parse(pending[1]).body, outgoing);
    await page.close();
    const reopened = await posted(ctx, shopId, false);
    const kept = reopened.locator('[data-am="' + id + '"]');
    await kept.waitFor();
    const [answer] = await Promise.all([
      reopened.waitForResponse(r => r.url().endsWith('/submissions/reversal-receipt') && r.request().method() === 'POST'),
      kept.getByRole('button', { name: 'Check now' }).click()
    ]);
    assert.equal(answer.status(), 200);
    assert.equal((await answer.json()).matches, true);
    await kept.waitFor({ state: 'detached' });
    assert.equal(await reopened.evaluate(key => localStorage.getItem(key), pending[0]), null);
    assert.equal(writes, 1);
    assert.equal((await api(hod, 'submissions/' + id)).submission.status, 'Submitted');
    console.log('PASS F1', old ? 'R134 tablet storage to current tablet' : 'current tablet',
      'lost reply after approval, original receipt settled without resubmission');
  } finally { await ctx.close(); }
}
(async () => {
  const maker = await login('op.mc'), reviewer = await login('qm.b'), hod = await login('pqm');
  const stint = await api(maker, 'shift/start', { ...shift, machineIds: [] });
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    await run(browser, maker, reviewer, hod, stint.id, false);
    await run(browser, maker, reviewer, hod, stint.id, true);
  } finally { await browser.close(); }
})().catch(e => { console.error(e.message); process.exitCode = 1; });
