// R128 (D3): one exercise through the practice page as a reader does it, from file://, with the tablet's own screens: the maker books, the Section
// Incharge verifies or returns, the HOD approves, a second HOD approves an amendment and a reversal. The reports change only at approval, a HOLD closes
// by itself, Reset clears everything, nothing leaves the page. English and Hindi.
// PRACTICE_MODEL and PRACTICE_CAVITY name another model of the page (its first cavity).
// node r128-practice.cjs KIT-FOLDER [FOLDER FOR SCREENSHOTS] [all]      all: both languages at 390, 800 and 1280 px
const { chromium } = require('playwright'), assert = require('node:assert/strict'), path = require('node:path'), fs = require('node:fs');
// Explicit test transport for hosts that prohibit file navigation. Never claim file-mode coverage here.
const loop = process.env.R131_TEST_TRANSPORT==='fixture' ? 'http://127.0.0.1:51787/' : null;
console.log(loop?'IN-MEMORY synthetic page, no file navigation':'DIRECT file navigation');
const kit = path.resolve(process.argv[2]), shots = process.argv[3]; if (shots) fs.mkdirSync(shots, { recursive: true });
const model0 = process.env.PRACTICE_MODEL || 'SYN-MODEL-P83', cavity0 = process.env.PRACTICE_CAVITY || '1';
const T = {
  en: { count: 'Production count', reject: 'Reject', hold: 'Record HOLD', view: 'View HOLD', done: 'Done', preview: 'Preview handover', alerts: 'Quality Alerts', resolve: 'Mark resolved', morning: 'Morning', posted: 'Posted', verify: 'To verify', approve: 'To approve', open: 'Open', right: 'Correct Entry', wrong: 'Wrong Entry', ok: 'Approve', amend: 'Amend', reverse: 'Reverse', practice: 'Practice as', back: 'Back to Shift' },
  hi: { count: 'प्रोडक्शन गिनती', reject: 'रिजेक्ट', preview: 'हैंडओवर का पूर्वावलोकन', practice: 'अभ्यास की भूमिका' },
};
(async () => {
  const browser = await chromium.launch({ executablePath: process.env.CHROMIUM_PATH });
  try {
    const pass = async (lang, width) => {
      let steps = 0;
      const context = await browser.newContext({ viewport: { width, height: 1100 }, timezoneId: 'Asia/Kolkata' }), outside = [], errors = [];
      await context.addInitScript(l => ['s87', 'private104'].forEach(k => localStorage.setItem(k + '.qr.register.lang', l)), lang);
      if (process.env.PRACTICE_AXE) await context.addInitScript({ path: process.env.PRACTICE_AXE });
      const page = await context.newPage(); page.setDefaultTimeout(loop?30000:9000);
      page.on('request', r => { if (r.url()!==loop && !/^(file|data|blob):/.test(r.url())) outside.push(r.url()); }); page.on('pageerror', e => errors.push(e.message));
      page.on('dialog', d => d.accept());
      if(loop)await page.route('**/*',r=>r.request().url()===loop?r.fulfill({path:kit+'/01-TRY-IN-BROWSER.html',contentType:'text/html'}):r.abort());
      await page.goto(loop || 'file://' + kit + '/01-TRY-IN-BROWSER.html');
      const tr = s => page.evaluate(x => I18N.tr(x), s), named = async s => new RegExp('^' + (await tr(s)).replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '$', 'i'), app = page.locator('#app'), t = T[lang];
      const button = async (name, at = app) => { await at.getByRole('button', { name: await named(name) }).first().click(); await page.waitForTimeout(250); };
      const answer = async () => { await page.click('#dlgOk'); await page.waitForTimeout(400); };
      const pick = (name, value) => page.locator(`#app [name=${name}]${value ? `[value="${value}"]` : ''}`).first().check();
      const send = async () => { await page.locator('#app form button[type=submit]').first().click(); await page.waitForTimeout(500); };
      const shot = async name => { if (shots) await require('./picture.cjs')(page, `${shots}/${lang}-${width}-${String(++steps).padStart(2, '0')}-${name}.jpg`, null, '#roleBar'); };
      const as = async id => {
        await page.click(`#roles [data-role="${id}"]`); await page.waitForFunction(i => document.querySelector(`#roles [data-role="${i}"]`)?.getAttribute('aria-pressed') === 'true' && document.querySelector('#app').innerText.length > 40, id); await page.waitForTimeout(400);
        assert.equal(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth + 1), true, 'a page wider than the screen as ' + id);
        assert.equal(await page.locator('#roles').getAttribute('aria-hidden'), null);
      };
      const entries = () => page.evaluate(async () => (await (await fetch('/api/register/submissions')).json()).length);
      const books = async (kind, fill) => {   // one saved booking, by the form
        const before = await entries(); await button(kind); if(kind==='Reject') await require('./previous-form.cjs')(page); await fill(); await send();
        if (await page.locator('#dlgOk').isVisible()) await answer();
        assert.equal(await entries(), before + 1, kind + ' was not saved: ' + (await app.innerText()).slice(-600));
      };
      const model = () => page.selectOption('#app [name=modelId]', { label: model0 });
      const cell = async () => { const c = page.locator('#app select[name=castingCell]'); if (await c.count()) await c.selectOption({ index: 1 }); };
      const cast = async () => { await page.fill('#app [name=castingDate]', '2026-12-10'); await pick('castingShift', 'S1'); };
      const start = async station => { await pick('station', station); await pick('shift', 'S1'); await send(); };
      const morning = async () => { await button('Morning'); await page.waitForTimeout(400); return page.evaluate(async () => (await (await fetch('/api/register/reports/morning?date=2026-12-14')).json())); };
      const shown = async n => { assert.ok((await app.locator('.kpi .v, .big, .v').allInnerTexts()).some(x => x.trim() === String(n)) || (await app.innerText()).split('\n').some(x => x.trim() === String(n)), `the Morning screen does not show ${n}`); };

      // the maker
      assert.equal(await page.innerText('#roleTitle'), t.practice); assert.equal(await page.locator('#roles button').count(), 4);
      await start('GDC-CAST');
      await books('Production count', async () => { await cell(); await pick('machineId'); await model(); await pick('dieId'); await page.fill('#app [name=produced]', '100'); });
      await books('Reject', async () => { await pick('category', 'Casting'); await cell(); await pick('machineId'); await pick('defect'); await model(); await pick('dieId'); await cast(); });
      await button('Change station'); await page.waitForTimeout(400); if (await page.locator('#dlgOk').isVisible()) await answer();
      await start('MC-LINE'); await shot('maker');
      await books('Production count', async () => { await pick('machineId'); await model(); await page.fill('#app [name=produced]', '60'); });
      await books('Reject', async () => { await pick('category', 'MR'); await pick('machineId'); await pick('defect'); await model(); await pick('dieId'); await cast(); });
      assert.match(await page.innerText('#app'), new RegExp(t.preview));
      // a wheel on HOLD
      await button('Reject'); await require('./previous-form.cjs')(page); await pick('category', 'MR'); await pick('machineId'); await model(); await button('Record HOLD'); await page.fill('#holdTag', 'SYN-TAG-7'); await answer();
      assert.match(await app.locator('h2').first().textContent(), await named('Wheel placed on HOLD')); await shot('hold');

      // the Section Incharge confirms the cavity; nothing is approved yet
      await as(8); await shot('incharge');
      let m = await morning(); assert.deepEqual([m.figures.rejectedApproved, m.figures.awaitingVerification], [0, 4]); await shown(0); assert.equal(m.rates[2].production, null); await shot('morning-before');
      await button('Quality alerts'); await page.locator('#dlg').getByRole('button', { name: await named('Mark resolved') }).first().click(); await page.waitForTimeout(300); await shot('confirm-cavity');
      await page.fill('#confirmedDie', cavity0); await answer(); await answer();
      const holds = () => page.evaluate(async () => (await (await fetch('/api/register/issues')).json()).filter(x => x.issue === 8)[0]);
      const h = await holds(); assert.ok(h.resolved && h.cavity && !h.finishedAt);

      // the maker books that wheel under its tag
      await as(7); await books('Reject', async () => { await pick('category', 'MR'); await pick('machineId'); await pick('defect'); await model(); await page.locator('#app [name=dieId]').nth(0).check(); await cast(); await page.fill('#app [name=holdTag]', 'SYN-TAG-7'); await page.locator('#app [name=holdTag]').blur(); await page.waitForTimeout(400);
        const use = page.locator('#app').getByRole('button', { name: await named('Use HOLD confirmation') }); if (await use.count()) await use.click(); });

      const state = () => page.evaluate(async () => Object.fromEntries((await (await fetch('/api/register/submissions')).json()).map(x => [x.submission.submissionId, x.submission.status])));
      // every waiting booking, shop by shop: open the row, tick its bookings, confirm them together
      const together = async (tab, label) => {
        await button(tab); const shops = await page.locator('#app .filters select, #app select').first().locator('option').evaluateAll(o => o.map(x => x.value));
        for (const shop of shops.slice(0, 2)) {
          await page.locator('#app .filters select, #app select').first().selectOption(shop); await page.waitForTimeout(500);
          for (let n = await app.locator('tbody tr').count(); n > 0; n--) {
            const open = app.locator('tbody tr').nth(n - 1).getByRole('button').last(); if (await open.getAttribute('aria-expanded') !== 'true') await open.click(); await page.waitForTimeout(400);
            const boxes = page.locator('#app input[type=checkbox]:enabled'), ticks = await boxes.count(); if (!ticks) continue;
            for (let i = 0; i < ticks; i++) await boxes.nth(i).check();
            await app.getByRole('button', { name: (await tr(label)).replace('{0}', String(ticks)), exact: true }).first().click(); await page.waitForTimeout(400); await answer(); await page.waitForTimeout(400);
            n = await app.locator('tbody tr').count() + 1; if (tab === 'To verify' ? !Object.values(await state()).includes('Submitted') : !Object.values(await state()).includes('Verified')) return;
          }
        }
      };
      // verify all but one, return that one with a reason
      const decide = async (id, body) => page.evaluate(([i, b]) => fetch(`/api/register/submissions/${i}/decision`, { method: 'POST', body: JSON.stringify(b) }).then(r => r.status), [id, body]);
      await as(8); await shot('to-verify');
      const row = async text => { const r = app.locator('tbody tr').filter({ hasText: text }).first(); await r.getByRole('button').last().click(); await page.waitForTimeout(400); };
      const all = await page.evaluate(async () => (await (await fetch('/api/register/submissions?order=oldest')).json()).map(x => ({ id: x.submission.submissionId, kind: x.submission.kind, station: x.submission.stationCode, tag: x.submission.current.holdTag || null })));
      assert.equal(all.length, 5); const plainMr = all.find(x => x.station === 'MC-LINE' && x.kind === 'Rejection' && !x.tag), held = all.find(x => x.tag);
      await row(model0); await shot('open-row');
      await app.getByRole('button', { name: await named('Wrong Entry') }).first().click(); await page.waitForTimeout(300); await answer(); assert.ok(await page.locator('#dlg').isVisible(), 'a return without a reason was accepted');
      await page.locator('#dlg select, #dlg [type=radio]').first().waitFor(); if (await page.locator('#dlg select').count()) await page.locator('#dlg select').first().selectOption({ index: 1 }); else await page.locator('#dlg [type=radio]').first().check(); await shot('return'); await answer();
      const back = Object.entries(await state()).find(([, s]) => s === 'Returned')[0]; assert.ok(back);
      // the maker corrects it
      await as(7); await shot('maker-returned');
      const was = (await page.evaluate(async i => (await (await fetch('/api/register/submissions/' + i)).json()).submission, back));
      assert.equal(await page.evaluate(async ([i, s]) => { const p = { ...s.current, remarks: 'SYN corrected' }; return (await fetch(`/api/register/submissions/${i}/versions`, { method: 'POST', body: JSON.stringify({ expectedVersion: 1, payload: p }) })).status; }, [back, was]), 200);
      await as(8);
      await together('To verify', 'Correct Entry for the selected ({0})…');
      assert.deepEqual([...new Set(Object.values(await state()))], ['Verified']); m = await morning(); assert.equal(m.figures.rejectedApproved, 0); assert.equal(m.figures.awaitingApproval, 5);

      // the HOD approves: only now do the reports change, and the HOLD closes by itself
      await as(9); await shot('to-approve');
      await together('To approve', 'Approve the selected ({0})…');
      assert.deepEqual([...new Set(Object.values(await state()))], ['Approved']);
      m = await morning(); assert.deepEqual(m.rates.map(r => [r.name, r.rejects, r.production, r.rate]), [['Overall', 3, 100, 3], ['CR', 1, 100, 1], ['MR', 2, 60, 3.33], ['CRAM', 0, 60, 0]]); await shown(3); await shot('morning-after');
      const closed = await holds(); assert.equal(closed.bookingId, held.id); assert.ok(closed.finishedAt); await button('Quality alerts'); await page.locator('#dlg').getByText(held.id, { exact: false }).first().waitFor(); await shot('hold-closed'); await answer();

      // amend and reverse under Posted; the same HOD cannot approve his own change
      // the list is drawn again when the filter's answer arrives: act only once it has stood still for half a second
      const settled = async () => { for (let was = null, same = 0; same < 5;) { await page.waitForTimeout(100); const is = await app.innerText(); same = is === was ? same + 1 : 0; was = is; } };
      const posted = async (station, text, what) => { await button('Posted'); await settled(); await page.locator('#app .filters select').first().selectOption(await page.evaluate(async s => String((await (await fetch('/api/register/context')).json()).context.stations.find(x => x.code === s).shopId), station)); await settled(); const card = app.locator('li, article').filter({ hasText: text }).filter({ has: page.getByRole('button', { name: await named(what) }) }).last(); await card.getByRole('button', { name: await named(what) }).first().click(); await page.waitForTimeout(400); };
      await posted('MC-LINE', /: 60(?!\d)/, 'Amend'); await page.fill('#app [name=produced]', '50'); await page.locator('#app [name=reason], #app textarea').last().fill('SYN recount'); await shot('amend'); await send(); if (await page.locator('#dlgOk').isVisible()) await answer();
      const waiting = () => page.evaluate(async () => (await (await fetch('/api/register/submissions?status=Submitted&amendments=true')).json()).map(x => x.submission.submissionId)[0]);
      let change = await waiting(); assert.ok(change); m = await morning(); assert.equal(m.rates[2].production, 60, 'an amendment changed the report before its approval'); assert.equal(await decide(change, { version: 1, decision: 'Approve' }), 403);
      const approveChange = async () => { await button('To approve'); await app.locator('section[aria-labelledby=amTitle]').getByRole('button', { name: await named('Ratify & approve') }).first().click(); await page.waitForTimeout(500); if (await page.locator('#dlgOk').isVisible()) await answer(); };
      await as(10); await button('To approve'); await shot('amendment'); await approveChange(); m = await morning(); assert.deepEqual([m.rates[2].production, m.rates[2].rate], [50, 4]);
      await posted('MC-LINE', 'SYN-TAG-7', 'Reverse').catch(() => posted('MC-LINE', 'MR', 'Reverse')); await page.locator('#app [name=reason], #app textarea').last().fill('SYN wrong wheel'); await send(); if (await page.locator('#dlgOk').isVisible()) await answer();
      assert.ok(await waiting()); m = await morning(); assert.equal(m.rates[2].rejects, 2); await as(9); await approveChange(); m = await morning(); assert.deepEqual([m.rates[2].rejects, m.rates[2].rate, m.figures.rejectedApproved], [1, 2, 2]); await shown(2);
      await button('Period'); await page.waitForTimeout(500); assert.match(await app.innerText(), /2\.00\s?%/); await shot('period');
      await button('Handover & close'); await page.waitForTimeout(400); await shot('handover');
      assert.equal(await app.locator('nav.tabs button').count(), 6, 'a tab without a practice answer is offered');
      if (process.env.PRACTICE_AXE) for (const id of [9, 8, 7]) { if (id !== 9) await as(id); const found = await page.evaluate(async () => (await axe.run(document, { runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa'] } })).violations.map(v => v.id + ' ' + v.nodes[0].target)); assert.deepEqual(found, []); }
      if (lang === 'hi') { const bar = await page.innerText('#roleBar') + await page.innerText('.trybar'); assert.doesNotMatch(bar.replace(/HOD|R140/g, ''), /[A-Za-z]{3}/, 'English in the Hindi role bar'); }

      // Reset, and a plain reload, start again as the maker with nothing kept
      await page.click('#restartDemo'); await page.waitForFunction(() => document.querySelector('#roles [data-role="7"]')?.getAttribute('aria-pressed') === 'true'); await page.waitForTimeout(500);
      assert.equal(await entries(), 0); assert.equal(await page.evaluate(async () => (await (await fetch('/api/register/issues')).json()).length), 0); assert.equal(await page.evaluate(() => sessionStorage.getItem('practice.role')), null);
      assert.deepEqual(outside, []); assert.deepEqual(errors, []); await context.close();
      console.log(`PASS ${lang} ${width}: book, verify, return, correct, approve, amend, reverse; reports only after approval; HOLD closed by approval; 0 outside requests`);
    };
    const runs = process.argv[4] === 'all' ? [['en', 800], ['hi', 390], ['en', 390], ['hi', 800], ['en', 1280], ['hi', 1280]] : [['en', 800], ['hi', 390], ['en', 1280], ['hi', 800]];
    while (runs.length) await Promise.all(runs.splice(0, loop?1:2).map(([l, w]) => pass(l, w)));
  } finally { await browser.close(); }
})().catch(e => { console.error(e); process.exit(1); });
