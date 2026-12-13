// R75 (Astra's review of R74): the tablet's part. Loopback API answers only (no database); every name, number and figure is synthetic.
// Run alone (node tools/register/e2e/r75_workflow.js [check ...]). With R6X_SHOTS=<dir> the new tablet states are saved as
// r75_*_tablet.jpg (800x1280 or the width named, 1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its
// wwwroot), as the before/after run against the R74 tablet code does.
// Each check is one of:
//   h3_old_tab_cannot_use_press   H3 (Astra's mixed build): this tab presses PASS, its reply lost, and checks it (its lookup held); a tab
//                                 running R73's (or R74's) register.js opens on the same browser. The kept press is { oc: 4 }: the old
//                                 tab lists it as a kept record it cannot read, offers no check and sends nothing (R74: { oc: 3 },
//                                 which R73 checks without the lookup lock). One POST, one lookup in all
//   h3_upgrade_takes_over_check   H3 (a check under way at the upgrade): an R74 tab presses PASS (lost) and checks it, its lookup held;
//                                 this build opens beside it: the press is rewritten as { oc: 4 } with the R74 check's marker kept and
//                                 marked `upg` ("a check ... of the previous register version"); the R74 tab's empty answer can no
//                                 longer offer "Send the same result again"; this tab's check waits for the R74 lookup, then takes
//                                 over its marker and answers. Presses kept by R73/R74 with no check are rewritten as { oc: 4 }; an
//                                 R67/R68 press (no identity) is left exactly as it is
//   m1_signout_releases_lookup    M1 (Astra's case): a check's GET is held; the signer signs out in that tab (the tab stays open); the
//                                 lookup lock is released at once (R74: held until the tab closed); signed in again in another tab,
//                                 the same signer checks without waiting; the late answer draws nothing in either tab
//   m3_same_minute_welds          M3 (Astra's case): two welds whose numbers start abcd1234, punched one second apart in the same
//                                 minute: each card shows its own reference (abcd1234…0001, abcd1234…0002) and time to the second, with
//                                 no "punch 1 of 2 on this page"; the PASS/FAIL confirmation names the same reference and time
//   l1_moved_member_named         L1 (Astra's case): two bookings chosen; one is corrected into another row; after Refresh the changed
//                                 booking is named by its frozen reference and version beside its own "Take out"
//   h2_row_pages                  H2 (the screen): a row of 7 bookings sent 3 at a time: the counts are the row's (7), "Show the next
//                                 bookings of this row" reads the rest by its cursor, focus lands on the first new card; a booking chosen
//                                 on the second page stays chosen and shown after Refresh; range_too_large is said with its numbers
//   m2_direct_hod_said            M2 (the screen): a row with one direct HOD approval: Verified 1 = Approved 1 + 0, and the direct HOD
//                                 approval is said apart, in Hindi too
//   l2_exact_times                L2 (Astra's cases): 0099-12-11 against 1999-12-11 and +14:30 are not a match (the press kept); the
//                                 same instant at +14:00 and Z is (control)
//   layout_controls_focusable     the open row at phone and tablet widths, English and Hindi: every expected control (checkboxes, the
//                                 selection buttons, "Take out", "Show the next bookings") has a positive width, lies on screen and takes
//                                 the focus
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { execFileSync } = require('node:child_process');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H60 } = require('./r60_workflow.js');
const { helpers: H62 } = require('./r62_workflow.js');
const { helpers: H69 } = require('./r69_workflow.js');
const { helpers: H74 } = require('./r74_workflow.js');
const { until } = H;
const { siPage, storedView, rawOf, plainRow, plainPass, PLAIN, OWN, kept, keyOf, wrap, press, checkStored, deferred, tablet, NOT_VISIBLE, STILL, RECORDED, unwrap } = H69;
const { rowEntry, gid, headers, cells, selStatus, activeId, noSideScroll } = H74;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  await page.screenshot({ path: path.join(dir, `r75_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: true });
};
const OC = 'qr-reg-outcome-pending:';
const CHECK_BTN = 'Check the stored decision';
const SEND_AGAIN_BTN = 'Send the same result again';
const UNREADABLE = 'A rework result kept on this tablet cannot be read, so it cannot be checked here. Ask the HOD to check the review list; its text stays on this tablet.';
// R76 (Astra R75 H1): the press is kept as { oc: 5 }, and a check carried over from an earlier build makes it lookup-only for good
const FMT = 5;
const UPGRADED = 'A check of this result was under way, or could not save its answer, in a tab of an earlier register version when this tablet was updated. That check may have kept it for the HOD, so this tablet only checks it and never sends it again. Press Check the stored decision.';
const LOOKUP_ONLY = 'This result was being checked in an earlier register version when this tablet was updated, and that check may have kept it for the HOD. It can only be checked, never sent again. If nothing is recorded on it, the HOD reconciles it.';
const CHECK_WAIT = 'Another check of this result is under way on this tablet. This check follows it.';
const empty = () => ({ json: storedView(plainRow, { outcomes: [] }) });
const said = async loc => (await loc.innerText()).replace(/\s+/g, ' ').slice(0, 500);
const heldChecks = page => page.evaluate(async () => ((await navigator.locks.query()).held || []).map(l => l.name).filter(n => n.startsWith('rjwl-oc-check-')).length);
const texts = o => Object.values(o).map(t => JSON.parse(t));

/** The tablet code of an earlier round (the build an open page may still run during the upgrade). */
const OLD = { R73: { ref: 'ec58e41', env: 'R6X_R73_REGISTER', not: 'ocPressLock' }, R74: { ref: '8b34fd9', env: 'R6X_R74_REGISTER', not: 'ocMigrate' },
  R75: { ref: '3bbc1a0', env: 'R6X_R75_REGISTER', not: 'ocSlotHeld' } };   // R76: an R75 tab beside this build
const oldJs = {};
function oldRegister(name) {
  if (oldJs[name]) return oldJs[name];
  const o = OLD[name];
  if (process.env[o.env]) return (oldJs[name] = fs.readFileSync(process.env[o.env], 'utf8'));
  try {
    oldJs[name] = execFileSync('git', ['show', `${o.ref}:src/Quality.Api/wwwroot/register/b14/register.js`], { cwd: path.resolve(__dirname, '../../..'), encoding: 'utf8', maxBuffer: 16 << 20 });
  } catch { assert.fail(`the mixed-build checks need ${name}'s register.js: run them in a git checkout, or set ${o.env}=<file>`); }
  return oldJs[name];
}
/** Serves `name`'s register.js to the NEXT page of `context` that loads it (only that one). */
async function serveOld(context, name) {
  const js = oldRegister(name);
  assert.ok(!js.includes(`function ${OLD[name].not}(`) && !js.includes(`const ${OLD[name].not} =`), `${name}'s code has no ${OLD[name].not}`);
  let served = false;
  const handler = route => { if (served) return route.fallback(); served = true; return route.fulfill({ status: 200, body: js, contentType: 'text/javascript', headers: { 'Cache-Control': 'no-store' } }); };
  await context.route('**/register/b14/register.js', handler);
  return async () => { await context.unroute('**/register/b14/register.js', handler); assert.equal(served, true, `the tab runs ${name}'s code`); };
}

/** H3, Astra's mixed build: a tab of R73 (or R74) cannot check, settle or send a press this build keeps while its lookup is under way. */
async function h3_old_tab_cannot_use_press(browser, base) {
  for (const name of Object.keys(OLD)) {
    const aLook = deferred();
    const NOT_FOUND = { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.' } };
    const A = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => n === 1 ? aLook.p : NOT_FOUND);
    try {
      await press(A.page, A.row(PLAIN), 'Rework PASS');                           // the reply is lost
      await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      await A.dlg.getByRole('button', { name: CHECK_BTN }).first().click();       // A's lookup is held
      await until(A.page, () => A.st.gets.length === 1, 'A looked up');
      const k = await kept(A.page);
      assert.deepEqual(texts(k).map(t => t.oc), [FMT], name + ': kept as { oc: 5, press } (R75: 4)');
      const done = await serveOld(A.context, name);
      const B = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => n === 1 ? aLook.p : NOT_FOUND, { context: A.context, st: A.st });
      await done();
      await B.banner.locator('section').first().waitFor({ timeout: 4000 });
      assert.match(await said(B.banner), new RegExp(UNREADABLE.slice(0, 60).replace(/[.*+?^${}()|[\]\\]/g, '\\$&')), name + ': the old tab lists it as a kept record it cannot read');
      assert.equal(await B.page.getByRole('button', { name: CHECK_BTN }).count(), 0, name + ': the old tab offers no check');
      await shot(B.page, `h3_${name.toLowerCase()}_tab_unreadable`);
      // the old tab presses the same booking version: refused on this tablet, nothing sent
      if (await B.row(PLAIN).getByRole('button', { name: 'Rework PASS' }).isEnabled()) {
        await B.row(PLAIN).getByRole('button', { name: 'Rework PASS' }).click();
        if (await B.page.locator('#dlgOk').isVisible()) await B.page.locator('#dlgOk').click();
      }
      assert.deepEqual(await kept(B.page), k, name + ': the press is left exactly as it is');
      // A's lookup answers: nothing stored yet -> A alone decides; one POST and one lookup in all
      aLook.release(empty());
      await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 6000 }).catch(async () => assert.fail(`${name}: ${await said(A.dlg)}`));
      assert.equal(A.st.decided.length, 1, name + ': one POST');
      assert.equal(A.st.gets.length, 1, name + ': one lookup (the old tab looked nothing up)');
      assert.deepEqual(A.st.errors, []);
    } finally { await A.context.close(); }
  }
}

/** H3: a check of R74 under way when this build opens beside it; presses of R73/R74 rewritten; an R67/R68 press left as it is. */
async function h3_upgrade_takes_over_check(browser, base) {
  const context = await browser.newContext(tablet());
  try {
    const aLook = deferred();
    const done = await serveOld(context, 'R74');
    const A = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => n === 1 ? aLook.p : empty(), { context });
    await done();
    await press(A.page, A.row(PLAIN), 'Rework PASS');                             // R74: the reply is lost
    await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    const mine = keyOf(42, 1952, 1);
    const lost = JSON.parse((await kept(A.page))[mine]);
    assert.equal(lost.oc, 3, 'R74 keeps { oc: 3 }');
    // a press R73/R74 kept with no check (another version of the booking), and one kept by R67/R68 (no press id, no note)
    const other = { ...lost.press, version: 7, decision: 'ReworkFail', pid: 'a'.repeat(32) };
    const legacy = { uid: 42, submissionId: OWN, version: 8, decision: 'ReworkPass', effectiveId: null, effectiveVersion: null, what: PLAIN, at: `${H.date}T07:31:00Z` };
    await A.page.evaluate(([a, ta, b, tb]) => { localStorage.setItem(a, ta); localStorage.setItem(b, tb); }, [keyOf(42, 1952, 7), wrap(other), keyOf(42, 1952, 8), JSON.stringify(legacy)]);
    await A.dlg.getByRole('button', { name: CHECK_BTN }).first().click();         // R74's check: its marker written, its lookup held
    await until(A.page, () => A.st.gets.length === 1, 'the R74 tab looked up');
    const before = await kept(A.page);
    assert.match(String(JSON.parse(before[mine]).press.check), /^[0-9a-f]{32}$/, 'R74 marks its check in the press');
    // this build opens beside it
    const B = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => n === 1 ? aLook.p : empty(), { context, st: A.st });
    await until(B.page, async () => Object.values(await kept(B.page)).filter(t => JSON.parse(t).oc === FMT).length === 2, 'the presses of R73/R74 are rewritten in this build\'s format');
    const after = await kept(B.page);
    const p1 = unwrap(after[mine]);
    assert.equal(p1.check, JSON.parse(before[mine]).press.check, 'the R74 check\'s marker is kept');
    assert.equal(p1.upg, true, 'marked as a check under way at the upgrade');
    assert.equal(p1.lo, true, 'R76: and lookup-only for good');
    assert.equal(after[keyOf(42, 1952, 8)], JSON.stringify(legacy), 'the R67/R68 press is left exactly as it is');
    assert.deepEqual(unwrap(after[keyOf(42, 1952, 7)]), other, 'the R73/R74 press with no check keeps every field, and gets no marker');
    await B.banner.getByText(UPGRADED).first().waitFor({ timeout: 4000 });
    await shot(B.page, 'h3_upgraded_check_said');
    // this tab checks: it waits for the R74 lookup (its lock)
    await B.banner.locator('section', { hasText: 'on version 1 of' }).getByRole('button', { name: CHECK_BTN }).click();
    await B.page.locator('#toast', { hasText: CHECK_WAIT }).waitFor({ timeout: 4000 });
    assert.equal(A.st.gets.length, 1, 'no second lookup while the R74 lookup holds the press');
    // the R74 lookup answers empty: it cannot offer a second send (the press is { oc: 4 }); this tab's check then answers
    aLook.release(empty());
    await until(B.page, () => A.st.gets.length === 2, 'this tab looked up after the R74 lookup');
    await A.page.waitForTimeout(300);
    assert.equal(await A.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, 'the R74 tab offers no "Send the same result again": ' + await said(A.dlg));
    await B.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 6000 });
    // R76 (Astra R75 H1): an empty answer no longer makes the press sendable: R75 offered "Send the same result again" here
    await B.dlg.getByText(LOOKUP_ONLY).waitFor({ timeout: 2000 }).catch(async () => assert.fail('this tab took over the check: ' + await said(B.dlg)));
    assert.equal(await B.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, 'no "Send the same result again" after an empty answer');
    const now = unwrap((await kept(B.page))[mine]);
    assert.equal(now.check, undefined, 'the marker is cleared by this tab\'s check');
    assert.equal(now.upg, undefined);
    assert.equal(now.lo, true, 'still lookup-only');
    assert.equal(A.st.decided.length, 1, 'one POST in all');
    await shot(B.page, 'h3_upgraded_check_taken_over');
    assert.deepEqual(A.st.errors, []);
  } finally { await context.close(); }
}

/** M1, Astra's case: signing out while a check's GET is held releases the lookup lock in the owning tab, still open. */
async function m1_signout_releases_lookup(browser, base) {
  const held = deferred();
  const A = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => n === 1 ? held.p : empty());
  try {
    await press(A.page, A.row(PLAIN), 'Rework PASS');
    await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await A.dlg.getByRole('button', { name: CHECK_BTN }).first().click();
    await until(A.page, () => A.st.gets.length === 1, 'the check looked up');
    assert.equal(await heldChecks(A.page), 1, 'the check holds the press\'s lookup lock');
    const B = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => n === 1 ? held.p : empty(), { context: A.context, st: A.st });
    await H62.signOut(A.page);                                                    // the owning tab stays open
    await until(A.page, async () => (await heldChecks(A.page)) === 0, 'the lookup lock is released on sign-out (the tab still open)');
    // signed in again (the other tab), the same signer checks: it does not wait
    // the other tab is signed out too (one sign-in per browser): the same signer signs in again there
    if (await B.page.locator('#login').waitFor({ state: 'visible', timeout: 3000 }).then(() => true, () => false)) await H62.signIn(B.page, 'si.a', 'Demo SI');
    await B.banner.getByRole('button', { name: CHECK_BTN }).first().click();
    await until(B.page, () => A.st.gets.length === 2, 'the check after signing in again looked up at once');
    assert.equal(await B.page.locator('#toast', { hasText: CHECK_WAIT }).count(), 0, 'it did not wait');
    await B.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 6000 });
    await shot(B.page, 'm1_checked_after_signout');
    await B.page.locator('#dlgOk').click();
    // the late answer of the first lookup draws nothing, in either tab
    held.release(empty());
    await A.page.waitForTimeout(400);
    assert.equal(await A.page.locator('#dlg[open]').count(), 0, 'nothing is drawn in the signed-out tab');
    assert.equal(await B.page.locator('#dlg[open]').count(), 0, 'nothing is drawn for the next person');
    assert.equal(A.st.decided.length, 1, 'one POST');
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** M3, Astra's case: two welds whose numbers start alike, one second apart in the same minute. */
async function m3_same_minute_welds(browser, base) {
  const idA = 'abcd1234-0000-4000-8000-000000000001', idB = 'abcd1234-0000-4000-8000-000000000002';
  const weld = (id, at) => {
    const r = plainRow();
    const versions = r.submission.versions.map(v => ({ ...v, payload: { modelId: v.payload.modelId, reworkStage: 'MC', reworkOperation: 'Welding', operations: 1, defect: 'Synthetic weld fault' } }));
    return { ...r, submission: { ...r.submission, submissionId: id, createdAt: at, versions } };
  };
  const rows = () => [weld(idA, `${H.date}T12:00:00Z`), weld(idB, `${H.date}T12:00:01Z`)];
  const { st, context, page, dlg } = await siPage(browser, base, rows, () => ({ json: {} }), () => empty());
  try {
    const cards = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) }).locator('li.entry');
    await until(page, async () => (await cards.count()) === 2, 'two welds listed');
    const refs = await cards.locator('p.ref').allInnerTexts();
    assert.equal(refs.length, 2);
    assert.match(refs[0], /abcd1234…0001/); assert.match(refs[1], /abcd1234…0002/);
    const times = refs.map(t => (t.match(/\d{1,2}:\d{2}:\d{2}/) || [])[0]);
    assert.ok(times[0] && times[1] && times[0] !== times[1], 'the punch times differ to the second: ' + times.join(' / '));
    const all = await said(page.locator('#app'));
    assert.ok(!/ of 2 on this page/.test(all), 'no position on the page');
    await page.getByText('Another welding punch with the same operation and phenomenon', { exact: false }).first().waitFor({ timeout: 2000 });
    await shot(page, 'm3_same_minute_welds');
    // the PASS confirmation names the same reference and time
    await cards.nth(1).getByRole('button', { name: 'Rework PASS' }).click();
    await dlg.getByRole('heading', { name: 'Record rework PASS' }).waitFor({ timeout: 4000 });
    const conf = await said(dlg);
    assert.match(conf, /Booking abcd1234…0002 · punched at/, 'the confirmation names the reference');
    assert.ok(conf.includes(times[1]), 'and the time to the second');
    await shot(page, 'm3_confirmation_names_weld');
    await page.locator('#dlgCancel').click().catch(() => page.keyboard.press('Escape'));
    assert.equal(st.decided.length, 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

// ---- the review rows (mocked GET review/rows with rowKey/after paging, `per` bookings a page)
function rowOf(entries, extra = {}) {
  const c = s => entries.filter(e => e.status === s).length;
  return { key: 'SYN|MC|S1|MR', shopId: 2, stationCode: H.mc.code, productionDate: H.date, shiftCode: 'S1', kind: 'Rejection', modelId: 1, defect: 'Synthetic Defect A', category: 'MR', bookingPoint: '3B',
    unit: 'wheels', quantity: entries.length, total: entries.length, pendingVerification: c('Submitted'), verified: c('Verified') + c('Approved'), approved: c('Approved'), awaitingApproval: c('Verified'),
    returned: c('Returned'), otherRoute: 0, approvedUnverified: 0, approvedDirectHod: 0, ...extra };
}
async function pagedRows(browser, base, role, userId, list, { per = 1000, extra = {}, viewport, lang, refuse, resolve, noRow, through = true, digest: digestOf, row: rowOver } = {}) {
  const st = { errors: [], groups: [], reads: [] };
  const context = await browser.newContext({ ...H.ctxOpts(), ...(viewport ? { viewport } : { viewport: { width: 800, height: 1280 } }), deviceScaleFactor: 1 });
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  await page.addInitScript(([id, l]) => { sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: id, token: 'synthetic', role: 'Supervisor', gen: '0' })); if (l) localStorage.setItem('qr.register.lang', l); }, [userId, lang || null]);
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname;
    if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: H.date, currentShift: 'S1', shifts: [{ shiftCode: 'S1', startTime: '06:00:00' }, { shiftCode: 'S2', startTime: '18:00:00' }] }, context: {
      userId, displayName: 'Synthetic ' + role, registerRole: role, synthetic: true, stations: [], openShift: null, shops: [{ id: 2, code: 'MC', name: 'Machine Shop (synthetic)' }], alternates: [], shopMachines: [],
      people: [{ id: 42, displayName: 'Demo SI' }, { id: 43, displayName: 'Demo HOD' }, { id: 7, displayName: 'Demo PE-1' }, { id: 8, displayName: 'Demo SI-2' }], approvalLevels: 2, selectedReview: true } } });
    if (p.endsWith('/models')) return route.fulfill({ json: [{ id: 1, modelName: 'SYN-MODEL-A', isActive: true, dies: [] }] });
    if (p.endsWith('/review/rows/resolve')) {   // R76 (Astra R75 M3): the chosen bookings, by number, as the range holds them now
      const want = new Set((JSON.parse(route.request().postData() || '{}').selected || []).map(x => String(x).toLowerCase()));
      st.resolves = (st.resolves || 0) + 1;
      // R77: `resolve(found, want)` may answer otherwise (a booking left out, a failure: { status, json })
      const found = list().filter(e => want.has(e.submissionId.toLowerCase()));
      const own = typeof resolve === 'function' ? resolve(found, want) : null;
      if (own && own.status) return route.fulfill(own);
      return route.fulfill({ json: { entries: (own || found).map(e => ({ rowKey: rowOf([]).key, entry: e })), readAt: `${H.date}T08:00:00Z` } });
    }
    if (p.endsWith('/review/rows')) {
      st.reads.push(url.search);
      const no = typeof refuse === 'function' ? refuse(url) : refuse;   // R76: a refusal that depends on the range asked
      if (no) return route.fulfill({ status: 400, json: no });
      const all = list(), after = url.searchParams.get('after'), from = after ? Number(after.split(':')[1]) : 0;
      // R79 (Astra R78 M2): `through` (a server that knows it) answers the row from its first booking up to and including that one
      const upTo = through ? url.searchParams.get('through') : null, at = upTo ? all.findIndex(e => e.submissionId === upTo) : -1;
      const end = upTo ? Math.min(at >= 0 ? at + 1 : all.length, per * 51) : from + per;
      const shown = all.slice(upTo ? 0 : from, end), more = end < all.length;
      // R76 (Astra R75 H2): the row's digest, as the server sends it on every page; R77 (Astra R76 M2): of everything each card shows
      // R82 (Astra's seventh review): `digestOf(all)` may answer another digest (a server whose digest misses a change of the row)
      const digest = typeof digestOf === 'function' ? digestOf(all) : all.map(e => JSON.stringify(e)).join(';');
      // R82 (Astra's eighth review): `rowOver(all)` may change the row's own fields (a total that disagrees with the bookings sent)
      const row = { ...rowOf(all, extra), entries: shown, more, nextAfter: more ? `c:${end}` : null, digest, ...(typeof rowOver === 'function' ? rowOver(all) : {}) };
      // R79 (Astra R78 L1): noRow() true: the open row is no longer in the range (none of its bookings is left in it)
      return route.fulfill({ json: { twoLevel: true, rows: noRow && noRow() ? [] : [row], bookings: all.length, partial: false, inRange: all.length, readAt: `${H.date}T08:00:00Z`, watermark: '9000' } });
    }
    if (p.endsWith('/decisions/group')) { const body = JSON.parse(route.request().postData() || '{}'); st.groups.push(body); return route.fulfill({ json: H60.receiptFor(body, false, userId) }); }
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  await page.locator(refuse && typeof refuse !== 'function' ? '#app' : 'table.summary.rows').waitFor({ timeout: 8000 });
  return { context, page, st };
}
const openRow = async page => { await page.getByRole('button', { name: /^Open the bookings of|खोलें/ }).first().click(); await page.locator('#selStatus').waitFor({ timeout: 4000 }); };
const refresh = async (page, st) => { const n = st.reads.length; await page.getByRole('button', { name: 'Refresh', exact: true }).click(); await until(page, () => st.reads.length > n, 'read again'); };
const ref = n => { const h = gid(n).replace(/-/g, ''); return `${h.slice(0, 8)}…${h.slice(-4)}`; };

/** L1, Astra's case: a chosen booking corrected into another row is named by its frozen reference and version beside its removal. */
async function l1_moved_member_named(browser, base) {
  let list = [rowEntry(1, 'Submitted'), rowEntry(2, 'Submitted'), rowEntry(3, 'Submitted')];
  const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => list);
  try {
    await openRow(page);
    await page.getByLabel(new RegExp('Select booking: entry ' + gid(1).slice(0, 8))).check();
    await page.getByLabel(new RegExp('Select booking: entry ' + gid(2).slice(0, 8))).check();
    await until(page, async () => /Selected: 2 of 3/.test(await selStatus(page)), 'two chosen');
    list = [rowEntry(1, 'Submitted'), rowEntry(3, 'Submitted')];                   // booking 2 corrected into another row
    await refresh(page, st);
    await until(page, async () => /Selected: 2 of 2/.test(await selStatus(page)), 'still two chosen');
    const warn = page.locator('.note.warn[role=alert]');
    const item = warn.locator('ul.stale li');
    assert.equal(await item.count(), 1, 'the changed booking is listed');
    const t = await item.innerText();
    assert.ok(t.includes(`Booking ${ref(2)}, version 1`), 'named by its frozen reference and version: ' + t);
    assert.match(t, /no longer in this row/);
    assert.equal(await page.locator('#selConfirm').isDisabled(), true, 'nothing is confirmed meanwhile');
    await shot(page, 'l1_moved_member_named');
    await item.getByRole('button', { name: `Take booking ${ref(2)} out of the selection` }).click();
    await until(page, async () => /Selected: 1 of 2/.test(await selStatus(page)), 'taken out');
    assert.equal(await activeId(page), 'selStatus');
    assert.equal(await page.locator('ul.stale').count(), 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H2, the screen: a row's bookings a page at a time; its counts are the whole row's. */
async function h2_row_pages(browser, base) {
  const list = () => Array.from({ length: 7 }, (_, i) => rowEntry(i + 1, 'Submitted'));
  const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { per: 3 });
  try {
    assert.deepEqual((await cells(page)).slice(5, 9), ['7', '0', '0', '7'], 'the row counts all 7 bookings');
    await openRow(page);
    const cards = page.locator('#rowDrill li.entry');
    assert.equal(await cards.count(), 3, 'the first 3');
    assert.match(await selStatus(page), /Selected: 0 of 3 bookings you can verify among the 3 shown of this row/);
    const more = page.locator('#rowMore');
    assert.match(await more.innerText(), /Show the next bookings of this row \(4 not shown yet\)/);
    await shot(page, 'h2_row_first_page');
    await more.click();
    await until(page, async () => (await cards.count()) === 6, 'the next 3');
    assert.equal(await activeId(page), 'card-' + gid(4), 'focus lands on the first new booking');
    assert.ok(st.reads.some(s => /rowKey=/.test(s) && /after=c%3A3/.test(s)), 'read by the row\'s cursor');
    await page.getByLabel(new RegExp('Select booking: entry ' + gid(5).slice(0, 8))).check();
    await until(page, async () => /Selected: 1 of 6/.test(await selStatus(page)), 'one chosen on the second page');
    await refresh(page, st);
    await until(page, async () => (await cards.count()) === 6 && /Selected: 1 of 6/.test(await selStatus(page)), 'after Refresh the row is read as far as it was shown: the chosen booking is still on screen');
    assert.equal(await page.locator('ul.stale').count(), 0, 'nothing is said changed');
    await page.locator('#rowMore').click();
    await until(page, async () => (await cards.count()) === 7, 'the last one');
    assert.equal(await page.locator('#rowMore').count(), 0, 'nothing more to show');
    assert.match(await selStatus(page), /Selected: 1 of 7 bookings you can verify in this row/);
    await shot(page, 'h2_row_all_pages');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
  // the range is larger than one screen counts: said with its numbers, nothing shown as totals
  const r = await pagedRows(browser, base, 'QualityManager', 42, () => [], { refuse: { code: 'range_too_large', title: 'Synthetic.', args: ['20500', '20000'] } });
  try {
    await r.page.getByText('This range holds 20,500 bookings, more than the 20,000 one screen counts. Choose fewer days, one shift or one review group.').waitFor({ timeout: 4000 })
      .catch(async () => assert.fail('range_too_large: ' + await said(r.page.locator('#app'))));
    assert.equal(await r.page.locator('table.summary.rows').count(), 0);
    await shot(r.page, 'h2_range_too_large');
  } finally { await r.context.close(); }
}

/** M2, the screen: a direct HOD approval is said apart; Verified = Approved + Pending approval. */
async function m2_direct_hod_said(browser, base) {
  const list = () => [rowEntry(1, 'Approved'), { ...rowEntry(2, 'Approved'), verifierName: null, approvalRoute: 'hod_direct' }];
  for (const lang of [null, 'hi']) {
    const { context, page, st } = await pagedRows(browser, base, 'PlantQualityManager', 43, () => list(), { lang,
      extra: { verified: 1, approved: 1, awaitingApproval: 0, approvedDirectHod: 1 } });
    try {
      if (!lang) {
        assert.deepEqual((await headers(page)).map(s => s.trim()), ['Date', 'Shift', 'Point', 'Model', 'Defect', 'Total', 'Verified', 'Approved', 'Pending approval', 'Returned', '']);
        assert.deepEqual((await cells(page)).slice(5, 10), ['2', '1', '1', '0', '0'], 'Verified 1 = Approved 1 + Pending approval 0');
      }
      await openRow(page);
      const note = lang ? 'सीधे मंज़ूर की' : '1 booking was corrected by an HOD after month-end and approved directly by another HOD (no Section Incharge verification); it is not in these columns.';
      await page.getByText(note, { exact: false }).waitFor({ timeout: 3000 }).catch(async () => assert.fail(`${lang || 'en'}: ${await said(page.locator('#rowDrill'))}`));
      assert.ok(!/one-level workflow/.test(await said(page.locator('#rowDrill'))), 'not called a one-level approval');
      await shot(page, 'm2_direct_hod' + (lang ? '_hi' : ''));
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** L2, Astra's cases: a year 0–99 is not the year 1900–1999, and +14:30 is no offset. */
async function l2_exact_times(browser, base) {
  const at = t => ({ decidedAt: t });
  const cases = [
    ['0099-12-11 against 1999-12-11', '0099-12-11T00:00:00Z', '1999-12-11T00:00:00Z', false],
    ['+14:30 against the instant it would name', '2026-03-02T14:30:00+14:30', '2026-03-02T00:00:00Z', false],
    ['the same instant at +14:00 and Z (control)', '2026-03-02T14:00:00+14:00', '2026-03-02T00:00:00Z', true],
    ['the year 0099 written twice (control)', '0099-12-11T00:00:00Z', '0099-12-11T00:00:00.000Z', true],
  ];
  for (const [what, entry, row, match] of cases) {
    const view = () => { const p = plainPass(); return { json: storedView(plainRow, { outcomes: [{ ...p, ...at(entry), note: null }], raws: [{ ...rawOf(p), ...at(row), note: null }], outcome: { ...p, ...at(entry), note: null } }) }; };
    const { st, context, page, row: rowOf2, dlg } = await siPage(browser, base, () => [plainRow()], () => view(), () => view());
    try {
      await page.evaluate(() => { document.getElementById('toast').textContent = ''; });
      await press(page, rowOf2(PLAIN), 'Rework PASS');
      if (match) {
        await page.locator('#toast', { hasText: 'Rework PASS recorded.' }).waitFor({ timeout: 6000 }).catch(async () => assert.fail(`${what}: ${await said(dlg)}`));
        assert.deepEqual(await kept(page), {}, what + ': confirmed and cleared');
      } else {
        await dlg.getByRole('heading', { name: 'Result not confirmed' }).or(page.locator('#toast', { hasText: 'Rework PASS recorded.' })).waitFor({ timeout: 6000 });
        assert.equal(await page.locator('#toast', { hasText: 'Rework PASS recorded.' }).count(), 0, what + ': said "Rework PASS recorded."');
        await page.locator('#dlgOk').click();
        await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
        assert.equal(await dlg.getByText(RECORDED).count(), 0, what + ': the check does not say recorded');
        await dlg.getByText(STILL).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`${what}: ${await said(dlg)}`));
        assert.equal(Object.keys(await kept(page)).length, 1, what + ': kept');
      }
      assert.equal(st.decided.length, 1, what + ': one POST');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** The open row's controls: positive width, on screen, focusable (Astra's layout note), at phone and tablet widths, English and Hindi. */
async function layout_controls_focusable(browser, base) {
  for (const [name, vp] of [['phone', { width: 390, height: 844 }], ['tablet', { width: 820, height: 1180 }]]) for (const lang of [null, 'hi']) {
    let list = Array.from({ length: 5 }, (_, i) => rowEntry(i + 1, 'Submitted'));
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => list, { per: 3, viewport: vp, lang });
    try {
      await openRow(page);
      await page.locator('#sel-' + gid(1)).check();
      await page.locator('#sel-' + gid(2)).check();
      list = [rowEntry(1, 'Submitted'), ...list.slice(2)];                          // booking 2 leaves the row: a "Take out" is shown
      const n = st.reads.length;
      await page.locator('#rowsRefresh').click();
      await until(page, () => st.reads.length > n, 'read again');
      await page.locator('ul.stale li').first().waitFor({ timeout: 4000 });
      const bad = await page.evaluate(() => {
        const drill = document.querySelector('#rowDrill'), w = document.documentElement.clientWidth, out = [];
        const want = [...drill.querySelectorAll('.selpick input[type=checkbox], .groupbar .btn, ul.stale .btn, .note.warn .btn, #rowMore')];
        if (!want.length) return ['no controls found'];
        for (const n of want) {
          const r = n.getBoundingClientRect(), label = (n.id || n.textContent || n.getAttribute('aria-label') || n.tagName).trim().slice(0, 40);
          if (!(r.width > 0 && r.height > 0)) { out.push(label + ': no size'); continue; }
          if (r.left < -0.5 || r.right > w + 0.5) out.push(label + ': off screen');
          if (n.disabled) { if (n.id !== 'selConfirm') out.push(label + ': disabled'); continue; }   // Confirm stays off while a changed booking is chosen
          n.focus();
          if (document.activeElement !== n) out.push(label + ': cannot take the focus');
        }
        if (!want.some(n => n.id === 'selConfirm' && n.disabled)) out.push('Confirm is not held off while a changed booking is chosen');
        return out;
      });
      assert.deepEqual(bad, [], `${name}${lang ? ' (Hindi)' : ''}: every control has a size, lies on screen and takes the focus`);
      assert.ok(await noSideScroll(page), `${name}: no sideways page scroll`);
      await shot(page, `layout_${name}${lang ? '_hi' : ''}`);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

const checks = { h3_old_tab_cannot_use_press, h3_upgrade_takes_over_check, m1_signout_releases_lookup, m3_same_minute_welds, l1_moved_member_named, h2_row_pages, m2_direct_hod_said, l2_exact_times, layout_controls_focusable };
module.exports = async function r75(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
module.exports.helpers = { OLD, serveOld, pagedRows, rowOf, openRow, refresh, ref, FMT, UPGRADED, LOOKUP_ONLY, CHECK_BTN, SEND_AGAIN_BTN, CHECK_WAIT, empty, said, heldChecks, texts };   // R76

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
      try { await run(browser, base); pass++; console.log(`PASS: r75_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r75_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r75_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
