// Standalone synthetic regression checks. Serves the pinned static app on loopback only.
'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs');
const http = require('node:http');
const os = require('node:os');
const path = require('node:path');
const crypto = require('node:crypto');
const { spawnSync } = require('node:child_process');
const { chromium } = require('playwright');

const www = path.resolve(__dirname, '../../../src/Quality.Api/wwwroot');
const bundleTool = path.join(__dirname, '../bundle.js');
const assets = ['index.html', 'register.css', 'stale.js', 'manifest.webmanifest', 'sw.js',
  'b14/i18n.js', 'b14/outbox.js', 'b14/register.js'];
const guards = ['i18n.js', 'outbox.js', 'register.js'];
const icons = ['icon-192.png', 'icon-512.png', 'maskable-512.png', 'favicon-32.png'];

function stagedVerifier() {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'register-stage-'));
  try {
    for (const file of [...assets.map(f => 'register/' + f), ...icons.map(f => 'dashboard/icons/' + f)]) {
      fs.mkdirSync(path.dirname(path.join(root, file)), { recursive: true });
      fs.copyFileSync(path.join(www, file), path.join(root, file));
    }
    const check = () => spawnSync(process.execPath, [bundleTool, '--check', '--wwwroot', root], { encoding: 'utf8' });
    assert.equal(check().status, 0);
    const sw = path.join(root, 'register/sw.js');
    fs.appendFileSync(sw, '\n// different worker implementation');
    assert.match(check().stderr, /staged register\/sw\.js differs/);
    fs.copyFileSync(path.join(www, 'register/sw.js'), sw);
    fs.appendFileSync(path.join(root, 'register/b14/register.js'), '\n// changed synthetic release');
    const changed = check();
    assert.equal(changed.status, 1);
    assert.match(changed.stderr, /Mismatch: b14\/register\.js/);
    fs.unlinkSync(path.join(root, 'register/b14/outbox.js'));
    const missing = check();
    assert.notEqual(missing.status, 0);
    assert.match(missing.stderr, /outbox\.js/);
  } finally {
    fs.rmSync(root, { recursive: true, force: true });
  }
}

async function browserChecks() {
  let brokenUpdate = false, alternateHome = false, disconnected = false, badScreenMime = true, newBundle = false;
  // R52: a newer synthetic release: one changed screen file and a worker that holds its hash (a new bundle id)
  const newer = Buffer.concat([fs.readFileSync(path.join(www, 'register/b14/i18n.js')), Buffer.from('\n// newer synthetic release')]);
  const server = http.createServer((req, res) => {
    if (disconnected) { req.socket.destroy(); return; }
    const url = new URL(req.url, 'http://localhost');
    if (url.pathname === '/blank') { res.setHeader('Content-Type', 'text/html'); res.end('<title>test</title>'); return; }
    if (url.pathname === '/register/' && alternateHome) { res.end('alternate proxy home'); return; }
    let f = url.pathname.slice(1);
    if (f === 'register/') f += 'index.html';
    if (guards.some(g => f === 'register/' + g)) f = 'register/stale.js';
    if (!assets.some(a => f === 'register/' + a) && !icons.some(i => f === 'dashboard/icons/' + i)) {
      res.writeHead(404).end(); return;
    }
    const types = { js: 'text/javascript', css: 'text/css', html: 'text/html', png: 'image/png', webmanifest: 'application/manifest+json' };
    res.setHeader('Cache-Control', 'no-store');
    // The checked screen bytes come with a bad proxy media type.
    res.setHeader('Content-Type', badScreenMime && f === 'register/b14/register.js' ? 'text/html' : types[f.split('.').pop()]);
    res.setHeader('X-Content-Type-Options', 'nosniff');
    let bytes = fs.readFileSync(path.join(www, f));
    if (brokenUpdate && f === 'register/sw.js') bytes = Buffer.concat([bytes, Buffer.from('\n// worker-only update')]);
    if (brokenUpdate && f === 'register/b14/outbox.js') bytes = Buffer.alloc(0);
    if (newBundle && f === 'register/b14/i18n.js') bytes = newer;
    if (newBundle && f === 'register/sw.js') {
      const sw = bytes.toString('utf8'), old = crypto.createHash('sha256').update(fs.readFileSync(path.join(www, 'register/b14/i18n.js'))).digest('hex');
      assert.ok(sw.includes(old));
      bytes = Buffer.from(sw.replace(old, crypto.createHash('sha256').update(newer).digest('hex')).replace(/const BUNDLE_ID = '[0-9a-f]+'/, "const BUNDLE_ID = 'feedfacefeedface'"));
    }
    res.end(bytes);
  });
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  let browser;
  try {
    const base = 'http://127.0.0.1:' + server.address().port;
    browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH || undefined });
    const ctx = await browser.newContext();
    const page = await ctx.newPage();
    await page.goto(base + '/blank');
    await page.evaluate(async () => {
      const reg = await navigator.serviceWorker.register('/register/sw.js');
      const worker = reg.installing || reg.active;
      if (worker.state !== 'activated') await new Promise((ok, fail) => worker.addEventListener('statechange', () => {
        if (worker.state === 'activated') ok();
        if (worker.state === 'redundant') fail(Error('unexpected install failure'));
      }));
    });
    await page.goto(base + '/register/');
    await page.locator('#loginForm').waitFor();
    const name = await page.evaluate(async () => (await caches.keys()).find(k => k.startsWith('qr-register-')));
    await page.evaluate(async n => (await caches.open(n)).put('/register/b14/register.js', new Response('truncated')), name);
    disconnected = true;
    await ctx.setOffline(true);
    await page.reload();
    await page.locator('#booting a').waitFor();
    assert.equal(await page.locator('#loginForm').isVisible(), false);
    disconnected = false;
    await ctx.setOffline(false);
    await page.locator('#booting a').click();
    await page.locator('#loginForm').waitFor();
    await page.evaluate(async n => (await caches.open(n)).delete('/register/index.html'), name);
    alternateHome = true;
    await page.reload();
    await page.locator('#loginForm').waitFor();
    brokenUpdate = true;
    await page.evaluate(async () => {
      const reg = await navigator.serviceWorker.getRegistration();
      await reg.update();
    });
    await page.waitForFunction(async () => {
      const r = await (await caches.open('qr-status')).match('/register/__install-status');
      return r && (await r.json()).code === 'empty';
    });
    disconnected = true;
    await ctx.setOffline(true);
    await page.reload();
    await page.locator('#loginForm').waitFor();
    await page.locator('#about').click();
    await page.getByText(/all 14 files checked/).waitFor();

    // R52: "Repair the offline app" after a NEWER bundle's install failed: the newer worker installs and its own refused file is
    // named (B14 asked the old worker, which checked its old hashes against the newer files: "it is not the file of this version")
    disconnected = false;
    await ctx.setOffline(false);
    newBundle = true;
    const repair = async () => {
      await page.locator('#repairOffline').click();
      const msg = page.locator('dialog[open] p[role=status]').filter({ hasText: /repaired|saved|complete again|did not answer/ });
      await msg.waitFor({ timeout: 60000 });
      return msg.innerText();
    };
    const refused = await repair();
    assert.match(refused, /could not be repaired: b14\/outbox\.js \(it arrived empty\)/);
    brokenUpdate = false;
    assert.match(await repair(), /The offline app is saved: version B14, 14 files checked/);
    assert.equal(await page.evaluate(async () => (await caches.keys()).includes('qr-register-v15-feedfacefeedface')), true);
    newBundle = false;

    // The req.onblocked event goes to the first upgrader, never to the request queued behind it.
    disconnected = false;
    const chain = await browser.newContext({ serviceWorkers: 'block' });
    const first = await chain.newPage();
    await first.goto(base + '/blank');
    await first.evaluate(() => new Promise(resolve => {
      const r = indexedDB.open('qr-register', 5);
      r.onsuccess = () => { window.held = r.result; resolve(); };
    }));
    const second = await chain.newPage();
    await second.goto(base + '/blank');
    await second.evaluate(() => new Promise(resolve => {
      const r = indexedDB.open('qr-register', 6);
      r.onblocked = () => resolve();
      r.onsuccess = () => r.result.close();
    }));
    // Load just the real outbox in an isolated page so the proxy's broken
    // screen MIME and register worker have no bearing on this database case.
    brokenUpdate = false;
    const third = await chain.newPage();
    await third.goto(base + '/blank');
    await third.addScriptTag({ url: base + '/register/b14/outbox.js' });
    await third.evaluate(async () => {
      Outbox.attach('B14');
      window.events = [];
      Outbox.onBlocked((waiting, opened, otherWindow) => window.events.push([waiting, opened, otherWindow]));
      window.result = Outbox.durable();
    });
    await third.waitForFunction(() => Outbox.isBlocked(), null, { timeout: 9000 });
    assert.equal(await third.evaluate(() => window.result), false);
    assert.equal(await third.evaluate(() => Outbox.dbVersion()), null);
    await first.evaluate(() => window.held.close());
    await third.waitForFunction(() => !Outbox.isBlocked());
    assert.deepEqual(await third.evaluate(() => window.events), [[true, false, false], [false, true, false]]);
    assert.equal(await third.evaluate(() => Outbox.dbVersion()), 7);

    // Keep a single window's real upgrade transaction active until the UI has rendered the timeout.
    badScreenMime = false;
    alternateHome = false;
    const slow = await browser.newContext({ serviceWorkers: 'block' });
    const single = await slow.newPage();
    await single.addInitScript(() => {
      const open = IDBFactory.prototype.open;
      window.queueOpens = 0;
      IDBFactory.prototype.open = function (...args) {
        const request = open.apply(this, args);
        if (args[0] === 'qr-register' && args[1] === 7) {
          window.queueOpens++;
          request.addEventListener('upgradeneeded', () => {
            const store = request.result.createObjectStore('synthetic-delay');
            function keepBusy() {
              if (!window.finishUpgrade) store.get(1).onsuccess = keepBusy;
            }
            keepBusy();
          });
        }
        return request;
      };
    });
    await single.goto(base + '/register/');
    const note = single.locator('#dbBlocked');
    await note.waitFor({ timeout: 10000 });
    assert.equal(await note.innerText(), 'Opening saved entries. Keep the data on this tablet.');
    await single.evaluate(() => { window.finishUpgrade = true; });
    await note.waitFor({ state: 'detached' });
    assert.equal(await single.evaluate(() => Outbox.dbVersion()), 7);
    assert.equal(await single.evaluate(() => window.queueOpens), 1);
    await slow.close();

    // A direct connection blocker does warrant the other-window instructions.
    const blocked = await browser.newContext({ serviceWorkers: 'block' });
    const holder = await blocked.newPage();
    await holder.goto(base + '/blank');
    await holder.evaluate(() => new Promise(resolve => {
      const r = indexedDB.open('qr-register', 6);
      r.onupgradeneeded = () => r.result.createObjectStore('outbox', { keyPath: 'id' });
      r.onsuccess = () => { window.held = r.result; resolve(); };
    }));
    const opener = await blocked.newPage();
    await opener.goto(base + '/register/');
    const instructions = opener.locator('#dbBlocked');
    await instructions.waitFor({ timeout: 10000 });
    assert.match(await instructions.innerText(), /Close every other tab or window/);
    await holder.evaluate(() => window.held.close());
    await instructions.waitFor({ state: 'detached' });
    assert.equal(await opener.evaluate(() => Outbox.dbVersion()), 7);
    await blocked.close();
    await require('./shop_handover')(browser, base);
    await require('./reviewer_cover')(browser, base);
    await require('./r53_regressions')(browser, base);
    await require('./r54_regressions')(browser, base);
    await require('./r55_workflow')(browser, base);
    await require('./r56_workflow')(browser, base);
    await require('./r57_workflow')(browser, base);
    await require('./r58_workflow')(browser, base);
    await require('./r59_workflow')(browser, base);
    // R61 (Astra R60 L2): R60's group decision checks and R61's (receipt, tabs, storage, pages, region), each printed with its result
    // R62: and R62's (marked refusals, session binding, damaged record, dashboard race, HOD return, earlier contributor, 101 rows)
    // R63: and R63's (complete receipts, another signer's record, read-only lookup, historical and reconcile answers, bad numbers in
    // the slot, the HODs' returns on the maker's screen, the HOD return's note)
    // R64: and R64's (earlier decisions under a group number kept, contradictory receipts kept, another signer's quoted number, the
    // empty number, a rework shown and decided as amended)
    // R65: and R65's (this group's receipt only, reconciliation completed, complete tokens and per-state fields, the historical
    // basis, the shift table retried, the amendment's author and a booking with no operation, the amendment's version, refusals)
    // R66: and R66's (a rework result said as recorded only on a confirming reply, the stored decision checked, binding unknown,
    // the binding on the review list, receipts matching the saved request exactly, records that contradict themselves, archives
    // that never overwrite one another)
    // R67: and R67's (a rework result whose reply was lost kept for its signer with its check, the stored decision read per version
    // and cross-checked, the binding as the server established it, the reason of an unknown binding, members read from items and
    // members, receipts signed with the request's digest, the tablet's SHA-256, confirmations bound to the exact text reviewed)
    // R69: and R69's (a press with no result visible yet kept, checked again or sent again exactly; a press written and read back before
    // it is sent; one press per booking version between the tabs, cleared only as exactly that press; no Web Locks, no rework result;
    // only the register's own refusals settle a press; the stored binding agreeing with the established one; group slots cleared only
    // as the exact text sent; a not_recorded answer naming a signer is incomplete)
    // R70: and R70's (a refused second send never clears a press sent before: the stored decision of the version pressed decides, and a
    // signer who no longer reviews the booking keeps it for the HOD; a replay confirmed from the version pressed; the note compared; a
    // press kept by an earlier app checked only; one lock per signer for groups and presses; a late group answer never said to the
    // next person)
    // R71: and R71's (a press marked resent before its second send, so a late refusal of its first send never clears it; cleared once
    // established whatever it records; disagreeing copies of the stored note never confirm; the HOD hold kept with the press; the note
    // trimmed as the server trims)
    // R72: and R72's (a press kept as pid, so an R70 page still open never sends it again; a press of an R70 page sent again here is
    // not cleared by its late refusal; every present copy of the note, and the unknown binding's reason, agreeing; the register's
    // own not_found to a check holding the press for the HOD; a hold the tablet cannot save leaving the press lookup-only after a
    // reload; a replay to a booking corrected or returned since said as recorded before)
    // R73: and R73's; R74: and R74's (one lookup of a press at a time on the tablet, an open answer withdrawing its second send, a
    // later version believed only from its own history, the server result and the tablet cleanup said apart, exact decision times)
    // R75: and R75's (a press R73/R74 cannot read, the upgrade taking over a check under way, sign-out releasing the lookup, same-minute
    // welds told apart, a moved member named, row paging, direct HOD approvals, exact years and offsets, every control focusable)
    // R77: and R77's (a capped R75 press staying lookup-only, the page-52 confirmation total, the lookup's answer before a card,
    // the press slot compared before every marker return, no AbortController stopping at once, the lock wait at its real 75 s)
    // R80: and R80's (the quantity bounds in the confirmation and the forms, a range of up to 31 days counting both ends)
    // R81: and R81's (casting dates written exactly and real, the browser's checks in the tablet's words, range notes naming the date)
    // R82: and R82's (every casting date and booking time in the confirmation a real day, the tablet's sentence cleared only where it set it, plain range wording)
    for (const name of ['r60_workflow', 'r61_workflow', 'r62_workflow', 'r63_workflow', 'r64_workflow', 'r65_workflow', 'r66_workflow', 'r67_workflow', 'r69_workflow', 'r70_workflow', 'r71_workflow', 'r72_workflow', 'r73_workflow', 'r74_workflow', 'r75_workflow', 'r76_workflow', 'r77_workflow', 'r78_workflow', 'r79_workflow', 'r80_workflow', 'r81_workflow', 'r82_workflow', 'r123_workflow']) {
      for (const [check, run] of Object.entries(require('./' + name).checks)) {
        // this server serves the register only; the dashboard checks run in r62_workflow's and r63_workflow's own runs
        if (check.startsWith('m1_dashboard') || check.startsWith('m2_dashboard')) continue;
        try { await run(browser, base); } catch (e) { console.log(`FAIL: ${name} ${check}`); throw e; }
        console.log(`PASS: ${name} ${check}`);
      }
    }
  } finally {
    if (browser) await browser.close();
    await new Promise(resolve => server.close(resolve));
  }
}

(async () => {
  stagedVerifier();
  await browserChecks();
  console.log('PASS: staged release, verified recovery, worker-only update, repair to a newer bundle, MIME, queued and single-window slow upgrades, shop-scoped handovers, R53 stale Start calendar, late Close answer, ended stint, Repair confirmation, storage recovery, failed server list, R54 stint of a form, reconnect keeps the form, Close retires the kept shift, calendar check with no answer, list read again failing, Repair re-checked, Close note kept, R60 group decision, R61 group receipt and pending slot, R62 pending group by session and marker, R63 complete group answers, read-only lookup and another signer\'s record, R64 group reconcile kept, contradictory receipts kept, quoted signer, empty number and amended rework, R65 this group\'s receipt, reconciliation completed, complete tokens, historical basis, shift table retried, amendment author and operation, amendment version and refusals, R66 rework result confirmed by the reply, stored decision checked, binding unknown and shown, receipt matching the saved request, self-contradicting group records, archives never overwritten, R67 lost rework reply kept for its signer, stored decision per version, server binding in History, binding reason, members and items, signed receipt digest, SHA-256, exact-text confirmations, R69 rework press kept until established and sent again exactly, written before it is sent, one press per version between tabs, register refusals only, stored binding agreeing, group slot cleared as the exact text sent, not_recorded without a signer, R70 refused second send checked against the stored decision, press kept for the HOD, replay confirmed from the version pressed, note compared, earlier press checked only, one signer lock for groups and presses, late group answer not said to the next person, R71 late first refusal after a second send keeps the press, settled as the same press, every copy of the note agreeing, HOD hold kept with the press, note trimmed as the server trims, R72 press never sent again by an R70 page, R70 press sent again here kept, every present note copy and binding reason agreeing, register refusal of a check held for the HOD, unsaved hold lookup-only after a reload, replay said as recorded before, R73 press unreadable to R70–R72 tabs, check marker shared by every tab, no third send, note established by the signed row, refusals with the register echo, malformed decision time, R74 one lookup of a press at a time across tabs, open answer withdrawing its second send, later version believed only from its history, cleanup said apart from the server result, another eligible Section Incharge named, impossible dates and sub-millisecond times never matching, R76 migrated press lookup-only after an empty read, lookup wait cancelled by sign-out and bounded, check stopped before the GET when another press holds the slot, row read again when it changes, filters kept on a refused range, chosen bookings resolved by number, R77 capped old press kept lookup-only, page-52 confirmation from resolved entries, lookup answer before the card, slot identity before marker returns, no AbortController stopped at once, lock wait at its real bound, R80 quantity bounds in the confirmation and forms, ranges of up to 31 days, R81 real casting dates, form checks in the tablet wording, range notes naming the date, R82 every confirmed casting date and booking time a real day');
})().catch(e => { console.error(e); process.exitCode = 1; });
