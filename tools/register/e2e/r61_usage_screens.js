// R61: the machine-setting usage figure on the old Quality dashboard (plant rule of 7 Dec 2026), on synthetic rows only.
// Run against a synthetic API whose CNC entries database holds setting-usage rows on both sides of the rule date (see the R61
// evidence README for the rows). Usage: node r61_usage_screens.js <base url> <screenshot dir>
// Shots: the tiles with the usage figure beside the rejection figures (desktop and phone), and the usage list opened from the tile.
'use strict';
const path = require('node:path');
const assert = require('node:assert/strict');
const { chromium, devices } = require('playwright');

const [BASE, OUT] = process.argv.slice(2);
if (!BASE || !OUT) { console.error('usage: node r61_usage_screens.js <base url> <screenshot dir>'); process.exit(2); }
const USER = 'admin', PASS = 'Synthetic-Admin-2026!';

async function signedIn(context) {
  const page = await context.newPage();
  const errors = [];
  page.on('pageerror', e => errors.push(String(e)));
  await page.goto(BASE + '/dashboard/');
  await page.waitForSelector('#loginForm');
  await page.fill('#user', USER); await page.fill('#pass', PASS);
  await page.click('#loginForm button[type=submit]');
  await page.waitForSelector('#dash:not([hidden])');
  // a range across the rule date: 6 Dec (setting still a rejection) to 8 Dec (usage, not a rejection)
  await page.fill('#from', '2026-12-06'); await page.fill('#to', '2026-12-08');
  await page.click('#filters button[type=submit]');
  await page.waitForSelector('#usageTile:not([hidden])', { timeout: 15000 });
  await page.waitForFunction(() => document.querySelector('#entriesNote') && !/Loading/.test(document.querySelector('#entriesNote').textContent));
  await page.evaluate(() => document.fonts && document.fonts.ready);
  return { page, errors };
}

(async () => {
  const browser = await chromium.launch();
  try {
    const desk = await browser.newContext({ viewport: { width: 1366, height: 900 }, deviceScaleFactor: 2 });
    const { page, errors } = await signedIn(desk);
    const tiles = page.locator('.tiles');
    assert.equal(await page.locator('#tUsage').innerText(), '5', 'usage on and after 7 Dec: 2 + 1 + 2 wheels');
    const delta = await page.locator('#dUsage').innerText();
    assert.match(delta, /^3 entries in CNC · not counted as rejected from /);
    await tiles.screenshot({ path: path.join(OUT, '90_r61_dashboard_usage_tile_desktop.jpg'), quality: 85 });
    await page.click('#usageShow');
    await page.waitForFunction(() => document.querySelector('#entriesTitle').textContent === 'Machine setting usage in this selection');
    await page.waitForFunction(() => !/Loading/.test(document.querySelector('#entriesNote').textContent));
    const card = page.locator('section.card', { has: page.locator('#entriesTitle') });
    await card.screenshot({ path: path.join(OUT, '91_r61_dashboard_usage_list_desktop.jpg'), quality: 85 });
    await page.click('#usageBack');
    await page.waitForFunction(() => document.querySelector('#entriesTitle').textContent === 'Entries in this selection');
    assert.deepEqual(errors, []);
    await desk.close();

    const phone = await browser.newContext({ ...devices['Pixel 7'] });
    const p2 = await signedIn(phone);
    await p2.page.locator('#usageTile').scrollIntoViewIfNeeded();
    await p2.page.locator('.tiles').screenshot({ path: path.join(OUT, '90_r61_dashboard_usage_tile_phone.jpg'), quality: 85 });
    const width = await p2.page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
    assert.ok(width <= 0, 'no horizontal scroll on the phone');
    assert.deepEqual(p2.errors, []);
    await phone.close();
    console.log('R61 usage screens: OK');
  } finally { await browser.close(); }
})().catch(e => { console.error(e); process.exit(1); });
