// R74 (Astra's review of R73): ONE lookup of a kept rework press at a time on a tablet (every tab of the browser): a check holds a
// Web Lock of its own (signer, booking, version) across the network wait, so another tab's check of the same press waits and then
// reads the slot as the first left it; an open answer withdraws "Send the same result again" once another tab's check or send changed
// the kept press; a booking said to be at a later version is believed only when its own history shows the pressed and the current
// version, the current one the latest; the server's confirmation and the tablet's cleanup of its reminder are said apart; who records
// a refused result instead is named; an impossible date or a time differing beyond milliseconds is never a match. Loopback API answers
// only (no database); every name, number and figure is synthetic.
// Run alone (node tools/register/e2e/r74_workflow.js [check ...]) or from b14_recovery.js. With R6X_SHOTS=<dir> the new tablet states
// are saved as r74_*_tablet.jpg (800x1280, 1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its
// wwwroot), as the before/after run against the R73 tablet code does.
// Each check is one of:
//   h1_lookup_owns_press   H1 (Astra's ordering): tab A presses PASS on v1, its reply lost; A checks, writes its marker, its readable
//                          EMPTY answer held; tab B checks the same press: B WAITS for A's check (R73: B read at once); A's empty
//                          answer is released; B's own lookup is refused 404 by the register and storage refuses B's hold; access is
//                          then restored. A's open answer loses "Send the same result again", neither tab nor a reload of either
//                          offers it: ONE POST in all (two, no third, when a second send had lost its reply first). The GET count,
//                          the exact text kept and the stored decision count are recorded apart
//   m1_later_version_shown M1 (Astra's case): the reply lost; the lookup says currentVersion 2 with only v1 in its history and no
//                          result: "Still not confirmed", the press kept (R73: "corrected since", cleared). Also a history without the
//                          pressed version and one whose latest is not the current version. Controls: a genuine v1+v2 with no v1
//                          result (corrected since, cleared); a stored v1 PASS after the correction to v2 (recorded, cleared)
//   m2_cleanup_said_apart  M2 (Astra's case): the server's PASS confirmed (by the reply, and by a check) while removing the reminder
//                          fails: "recorded" AND "could not clear its reminder", never "no longer listed"; a later check clears it
//                          without a POST; a different press in the slot is left exactly; self_approval and outcome_amender name
//                          another eligible Section Incharge; a second send refused still leaves the first for the HOD (no third)
//   l1_exact_times         L1 (Astra's case): 2026-02-30T10:00:00Z against 2026-03-02T10:00:00Z, .1230001Z against .1239999Z: not a
//                          match, the press kept. Controls: trailing zeros (.120Z / .12Z / .1230000Z / .123Z) and the same instant at
//                          another UTC offset: recorded
//   p2_weld_form           part 2 (per-weld booking), the maker's form with the one-weld rule: a welding punch asks no number and
//                          says each further weld is a new punch (Paint keeps its number); an entry of two welds an earlier screen saved
//                          and the register refused is said as such before it is sent as one weld on Save (never silently); a returned
//                          booking of three welds in one booking keeps 3 or is corrected to 1
//   hi_new_messages        the new sentences in Hindi
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H69 } = require('./r69_workflow.js');
const { until } = H;   // H: the R58 maker page and fixtures (R74 part 2 uses makerPage)
const { siPage, storedView, rawOf, plainRow, plainPass, PLAIN, kept, press, checkStored, deferred, NOT_VISIBLE, STILL, RECORDED, unwrap } = H69;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  await page.screenshot({ path: path.join(dir, `r74_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: true });
};
const GONE = 'This booking cannot be read from the server now: you may no longer review its shop and shift. The result you pressed is kept on this tablet for the HOD to reconcile.';
const DISAGREE = 'Still not confirmed: the stored records of this booking disagree, so this tablet cannot say what was recorded. Ask the HOD before recording anything.';
const HOLD_REASON_NOT_SAVED = 'This tablet could not save why this result is kept for the HOD, but it did save that it can only be checked: no tab on this tablet will send it again. Show it to the HOD.';
const SENDING = 'This result was already sent a second time, and that send did not settle what is stored, so it can only be checked now, not sent again. If nothing is recorded on it, the HOD reconciles it.';
const CHECKING = 'Another check of this result on this tablet is under way, or did not finish and could not save its answer, so it can only be checked here, not sent again. If nothing is recorded on it, the HOD reconciles it.';
const CLEARED = 'This check found what is stored for the version you pressed, so it is no longer listed as not confirmed on this tablet.';
const RETRY_REFUSED = 'The register refused this second send, but the result you pressed before may already be recorded, so this tablet checked what is stored for the version you pressed.';
// R74
const CHECK_WAIT = 'Another check of this result is under way on this tablet. This check follows it.';
const RESEND_WITHDRAWN = 'Another check or send of this result on this tablet changed what is kept, so it can no longer be sent again from here. Check it again.';
const CLEANUP_FAILED = 'The server\'s result is confirmed above, but this tablet could not clear its reminder, so it is still listed here. Check it again later to clear it: nothing more will be sent.';
const CLEANUP_OTHER = 'This check found what is stored for the version you pressed. Another result kept on this tablet for the same booking version was left exactly as it is: check it on its own.';
const SELF_RESULT = 'You made this booking, so another eligible Section Incharge records its rework result. Nothing was recorded.';
const AMENDER_RESULT = 'You made the amendment in force for this rework booking, so another eligible Section Incharge records its result. Nothing was recorded.';
const NOT_FOUND = { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.' } };
const SEND_AGAIN_BTN = 'Send the same result again';
const CHECK_BTN = 'Check the stored decision';
const empty = () => ({ json: storedView(plainRow, { outcomes: [] }) });
const one = o => { const v = Object.values(o); assert.equal(v.length, 1, 'one press kept'); return unwrap(v[0]); };
const noResend = async (dlg, what) => assert.equal(await dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count(), 0, what + ': "Send the same result again" is not offered');
const said = async dlg => (await dlg.innerText()).replace(/\s+/g, ' ').slice(0, 500);
/** every copy of the stored PASS on v1 saying "no note" (null), so a press with no note is "recorded" */
const passView = (over = {}) => {
  const p = { ...plainPass(), ...over };
  return storedView(plainRow, { outcomes: [{ ...p, note: null }], raws: [{ ...rawOf(p), note: null }], outcome: { ...p, note: null } });
};
const toastNow = page => page.locator('#toast').innerText().catch(() => '');

/** H1, Astra's ordering: one tab's older empty answer cannot re-enable sending after another tab's lookup established the HOD hold. */
async function h1_lookup_owns_press(browser, base) {
  // this browser's storage refuses any write that records a hold (Synthetic: a full or failing storage)
  const refuseHold = () => {
    const set = Storage.prototype.setItem;
    Storage.prototype.setItem = function (k, v) { if (String(v).includes('"hold"')) throw new DOMException('Synthetic: storage refused', 'QuotaExceededError'); return set.call(this, k, v); };
  };
  for (const variant of ['before any second send', 'after a second send lost its reply']) {
    const second = variant.startsWith('after');
    // GET n answers lookups[n - 1] (afterwards: readable, nothing stored)
    let lookups = [];
    const A = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => (lookups[n - 1] || empty)(), { init: [refuseHold] });
    try {
      const B = await siPage(browser, base, () => [plainRow()], () => 'abort', (id, n) => (lookups[n - 1] || empty)(), { context: A.context, st: A.st });
      await press(A.page, A.row(PLAIN), 'Rework PASS');                          // the first reply is lost
      await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      let g0 = 0;
      if (second) {
        lookups = [empty];
        await checkStored(A.page, A.dlg);
        await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
        await A.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();      // the second reply is lost too
        await until(A.page, () => A.st.decided.length === 2, 'sent again');
        await A.dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
        g0 = 1;
      }
      // 1. A checks: its marker is written, its readable EMPTY answer is held
      const aEmpty = deferred();
      lookups[g0] = () => aEmpty.p;
      lookups[g0 + 1] = () => NOT_FOUND;                                        // the next lookup (B's) is refused 404 by the register
      await A.dlg.getByRole('button', { name: CHECK_BTN }).first().click();
      await until(A.page, () => A.st.gets.length === g0 + 1, 'A looked up');
      const marked = one(await kept(A.page));
      if (!second) assert.match(String(marked.check), /^[0-9a-f]{32}$/, variant + ': A\'s check wrote its marker before the lookup');
      else assert.equal(marked.sending, true, variant + ': marked sending (the shared protection after a second send)');
      // 2. B checks the same press: pressed in B, it is offered as the press already waiting, and B checks it
      await B.page.evaluate(() => { document.getElementById('toast').textContent = ''; });
      await B.row(PLAIN).getByRole('button', { name: 'Rework PASS' }).click();
      // (the press already waiting is offered at once: "A result is already waiting", whose OK is "Check the stored decision")
      await B.dlg.getByRole('heading', { name: 'A result is already waiting' }).waitFor({ timeout: 4000 })
        .catch(async () => assert.fail(`${variant}, tab B pressed: ${await said(B.dlg)} | toast: ${await toastNow(B.page)}`));
      await B.page.locator('#dlgOk').click();
      assert.equal(A.st.decided.length, g0 + 1, variant + ': B\'s press sent nothing');
      const bRead = await until(B.page, () => A.st.gets.length === g0 + 2, 'B looked up', 1500).then(() => true, () => false);
      if (bRead) {
        // the build before R74: B reads at once; its 404 cannot save the hold; A's older empty answer is released afterwards
        await B.dlg.getByText(GONE).waitFor({ timeout: 4000 }).catch(() => { });
        const bSaid = await said(B.dlg);
        aEmpty.release(empty());
        await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 }).catch(() => { });
        lookups = [];
        const offered = await A.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).count() > 0;
        const before = A.st.decided.length;
        if (offered) { await A.dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click(); await until(A.page, () => A.st.decided.length > before, 'A sent').catch(() => { }); }
        assert.fail(`${variant}: tab B looked up while A's check was still waiting (${A.st.gets.length} GETs) and said "${bSaid.slice(0, 200)}…"; A's older empty answer then ${offered
          ? `offered "Send the same result again" and sent it: ${A.st.decided.length} POSTs in all` : `offered no second send: ${A.st.decided.length} POST(s)`}, 0 decisions stored`);
      }
      // R74: B waits for A's check (the rest of B's screen stays usable)
      await B.page.locator('#toast', { hasText: CHECK_WAIT }).waitFor({ timeout: 2000 });
      assert.equal(A.st.gets.length, g0 + 1, variant + ': B has not looked up while A\'s check waits');
      assert.equal(await B.dlg.isVisible(), false, variant + ': B shows no answer yet');
      if (!second) await shot(B.page, 'h1_other_tab_waits');
      // 3. A's empty answer is released: A answers first, then B looks up (its own 404; the hold cannot be saved)
      aEmpty.release(empty());
      await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
      await until(A.page, () => A.st.gets.length === g0 + 2, 'B looked up after A');
      await B.dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
      await B.dlg.getByText(GONE).waitFor({ timeout: 4000 });
      await B.dlg.getByText(HOLD_REASON_NOT_SAVED).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`${variant}, tab B (${A.st.gets.length} GETs): ${(await B.dlg.innerText()).replace(/\s+/g, ' ')}`));
      await noResend(B.dlg, variant + ', tab B after its 404');
      // A's open answer: its "Send the same result again" (offered on the empty answer before any second send) is withdrawn
      if (!second) await A.dlg.getByText(RESEND_WITHDRAWN).waitFor({ timeout: 4000 }).catch(async () => assert.fail(`${variant}, tab A's open answer: ${await said(A.dlg)}`));
      else await A.dlg.getByText(SENDING).waitFor({ timeout: 2000 });
      await noResend(A.dlg, variant + ', tab A\'s open answer');
      if (!second) await shot(A.page, 'h1_open_answer_withdrawn');
      const k = one(await kept(A.page));
      assert.equal(k.hold, undefined, variant + ': no hold saved');
      if (!second) {
        assert.match(String(k.check), /^[0-9a-f]{32}$/, variant + ': B\'s marker stays as the shared protection');
        assert.notEqual(k.check, marked.check, variant + ': it is B\'s own marker (A\'s was cleared when A answered)');
      }
      if (second) assert.equal(k.sending, true, variant + ': still marked sending');
      const text = Object.values(await kept(A.page))[0];
      await A.page.locator('#dlgOk').click();
      await B.page.locator('#dlgOk').click();
      // 4. access restored: every lookup reads the booking, nothing stored on it; both tabs, and both reloaded, check only
      lookups = [];
      for (const [name, T] of [['tab A', A], ['tab B', B]]) {
        await checkStored(T.page, T.dlg, T.banner);
        await T.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
        // tab A: the marker B left (or `sending`); tab B also remembers the hold it could not save (this page's memory)
        const why = (await T.dlg.innerText()).replace(/\s+/g, ' ');
        assert.ok(why.includes(second ? SENDING : CHECKING) || (name === 'tab B' && why.includes(HOLD_REASON_NOT_SAVED)), `${variant}, ${name}: ${why}`);
        await noResend(T.dlg, `${variant}, ${name}, access restored`);
        await T.page.locator('#dlgOk').click();
      }
      for (const [name, T] of [['tab A', A], ['tab B', B]]) {
        await T.page.reload();
        await checkStored(T.page, T.dlg, T.banner);
        await T.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
        await noResend(T.dlg, `${variant}, ${name} after a reload`);
        await T.dlg.getByRole('button', { name: 'Check again' }).click();
        await T.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
        await noResend(T.dlg, `${variant}, ${name} after a reload, Check again`);
        await T.page.locator('#dlgOk').click();
      }
      const posts = second ? 2 : 1;
      assert.equal(A.st.decided.length, posts, `${variant}: ${posts} POST${posts > 1 ? 's' : ''} in all`);
      assert.equal(Object.values(await kept(A.page))[0], text, variant + ': the exact text kept is unchanged by every later check');
      console.log(`  r74 H1 ${variant}: POSTs ${A.st.decided.length}; GETs ${A.st.gets.length}; decisions stored 0 (every reply was lost); text kept ${text.length} chars, marker ${k.check ? k.check.slice(0, 8) + '…' : 'none'}, hold ${k.hold === undefined ? 'not saved' : k.hold}${second ? ', sending' : ''}`);
      assert.deepEqual(A.st.errors, []);
    } finally { await A.context.close(); }
  }
}

/** M1, Astra's case: "corrected since" only when the booking's own history shows the pressed and the current version. */
async function m1_later_version_shown(browser, base) {
  const claimed = mut => () => { const v = storedView(plainRow, { outcomes: [] }); mut(v.submission); return { json: v }; };
  const cases = [
    ['currentVersion 2, only v1 in the history, no result', claimed(s => { s.currentVersion = 2; }), 'kept'],
    ['currentVersion 2, only v2 in the history', claimed(s => { s.currentVersion = 2; s.versions = [{ ...s.versions[0], versionNo: 2 }]; }), 'kept'],
    ['currentVersion 2, the history v1, v2 and v3', claimed(s => { s.currentVersion = 2; s.versions = [1, 2, 3].map(n => ({ ...s.versions[0], versionNo: n })); }), 'kept'],
    ['currentVersion 2, v1 listed twice', claimed(s => { s.currentVersion = 2; s.versions = [s.versions[0], s.versions[0]]; }), 'kept'],
    ['genuine v1 and v2, no result on v1 (control)', () => ({ json: storedView(plainRow, { current: 2, outcomes: [] }) }), 'corrected'],
    ['the stored v1 PASS after the correction to v2 (control)', () => {
      const p = plainPass();
      return { json: storedView(plainRow, { current: 2, outcomes: [{ ...p, note: null }], raws: [{ ...rawOf(p), note: null }], outcome: null }) };
    }, 'recorded'],
  ];
  for (const [what, view, expect] of cases) {
    const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', () => view());
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      await checkStored(page, dlg);
      const text = await said(dlg);
      if (expect === 'kept') {
        assert.ok(text.includes(DISAGREE) && text.includes(STILL), `${what}: ${text}`);
        assert.equal(Object.keys(await kept(page)).length, 1, what + ': the press is kept');
        if (what.startsWith('currentVersion 2, only v1')) await shot(page, 'm1_later_version_not_shown');
      } else {
        assert.ok(text.includes(expect === 'recorded' ? RECORDED : 'The booking was corrected since: version 2 is awaiting a result.'), `${what}: ${text}`);
        assert.ok(text.includes(CLEARED), `${what}: ${text}`);
        assert.deepEqual(await kept(page), {}, what + ': settled');
      }
      assert.equal(st.decided.length, 1, what + ': one POST');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** M2, Astra's case: the server's confirmation and the tablet's cleanup are said apart; refusals name who records instead. */
async function m2_cleanup_said_apart(browser, base) {
  // removing a kept press fails while window.__noRemove is set (Synthetic: a failing storage)
  const failRemove = () => {
    const rm = Storage.prototype.removeItem;
    Storage.prototype.removeItem = function (k) { if (window.__noRemove && String(k).startsWith('qr-reg-outcome-pending:')) throw new DOMException('Synthetic: storage refused', 'SecurityError'); return rm.call(this, k); };
  };
  for (const via of ['the reply', 'a check']) {
    const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [plainRow()], () => via === 'the reply' ? { json: passView() } : 'abort', () => ({ json: passView() }), { init: [failRemove] });
    try {
      await page.evaluate(() => { window.__noRemove = true; document.getElementById('toast').textContent = ''; });
      await press(page, row(PLAIN), 'Rework PASS');
      if (via === 'the reply') {
        await dlg.getByRole('heading', { name: 'Rework result recorded' }).waitFor({ timeout: 6000 }).catch(async () => assert.fail(`${via}: ${await said(dlg)} | toast: ${await toastNow(page)}`));
        await dlg.getByText('Rework PASS recorded.').waitFor({ timeout: 2000 });
      } else {
        await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
        await checkStored(page, dlg);
        await dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
      }
      await dlg.getByText(CLEANUP_FAILED).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`${via}, the reminder not removed: ${await said(dlg)}`));
      assert.equal(await dlg.getByText(CLEARED).count(), 0, via + ': never "no longer listed"');
      assert.equal(Object.keys(await kept(page)).length, 1, via + ': the reminder is still there');
      if (via === 'the reply') await shot(page, 'm2_cleanup_failed');
      await page.locator('#dlgOk').click();
      // a later check, the storage working again: cleared, nothing sent
      await page.evaluate(() => { window.__noRemove = false; });
      const posts = st.decided.length;
      await checkStored(page, dlg, banner);
      await dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
      await dlg.getByText(CLEARED).waitFor({ timeout: 2000 });
      assert.deepEqual(await kept(page), {}, via + ': cleared by the later check');
      assert.equal(st.decided.length, posts, via + ': the later check sent nothing');
      assert.equal(st.decided.length, 1, via + ': one POST in all');
      console.log(`  r74 M2 confirmed by ${via}, reminder not removed: POSTs ${st.decided.length}, GETs ${st.gets.length}, then cleared by a check`);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    // another press of the same booking version occupies the slot when the check settles this one: kept exactly
    // R76 (Astra R75 L1): the other press takes the slot WHILE the check reads (a slot already rewritten before the check stops it
    // before the GET: r76_workflow.js l1_old_dialog_get)
    const hold = deferred();
    const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', () => hold.p.then(() => ({ json: passView() })));
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      await dlg.getByRole('button', { name: 'Check the stored decision' }).first().click();
      for (let i = 0; i < 100 && st.gets.length < 1; i++) await page.waitForTimeout(50);
      assert.equal(st.gets.length, 1, 'the check reads');
      const other = await page.evaluate(() => {
        const k = Object.keys(localStorage).find(x => x.startsWith('qr-reg-outcome-pending:'));
        const r = JSON.parse(localStorage.getItem(k));
        r.press.pid = 'f'.repeat(32);
        const text = JSON.stringify(r);
        localStorage.setItem(k, text);
        return text;
      });
      hold.release();
      await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
      await dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
      await dlg.getByText(CLEANUP_OTHER).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`another press in the slot: ${await said(dlg)}`));
      assert.equal(Object.values(await kept(page))[0], other, 'the other press is kept exactly');
      assert.equal(st.decided.length, 1);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  // who records the result instead
  for (const [code, text] of [['self_approval', SELF_RESULT], ['outcome_amender', AMENDER_RESULT]]) {
    const refusal = { status: 403, json: { code, title: 'Synthetic: refused.' } };
    const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => refusal, () => empty());
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Rework result not recorded' }).waitFor({ timeout: 6000 });
      await dlg.getByText(text).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`${code}: ${await said(dlg)}`));
      if (code === 'self_approval') await shot(page, 'm2_self_approval');
      assert.equal(st.decided.length, 1);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
  {
    // a second send (after an uncertain first one) refused self_approval: the first attempt still stays for the HOD, no third send
    const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [plainRow()], (c, n) => n === 1 ? 'abort' : { status: 403, json: { code: 'self_approval', title: 'Synthetic: refused.' } }, () => empty());
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      await checkStored(page, dlg);
      await dlg.getByRole('button', { name: SEND_AGAIN_BTN }).click();
      await until(page, () => st.decided.length === 2, 'sent again');
      await dlg.getByText(RETRY_REFUSED).waitFor({ timeout: 6000 }).catch(async () => assert.fail(`the second send refused: ${await said(dlg)}`));
      await dlg.getByText(SELF_RESULT).waitFor({ timeout: 2000 });
      await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 2000 });
      await noResend(dlg, 'the second send refused');
      const k = one(await kept(page));
      assert.equal(k.sending, true, 'kept, marked sending: checked only');
      await page.locator('#dlgOk').click();
      await checkStored(page, dlg, banner);
      await dlg.getByText(SENDING).waitFor({ timeout: 2000 });
      await noResend(dlg, 'checked again');
      assert.equal(st.decided.length, 2, 'two POSTs, no third');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** L1, Astra's case: the calendar is checked before conversion; the stored precision (datetime2(3) and beyond) is compared in full. */
async function l1_exact_times(browser, base) {
  const at = t => ({ decidedAt: t });
  const cases = [
    ['an impossible date: 2026-02-30T10:00:00Z against 2026-03-02T10:00:00Z', '2026-02-30T10:00:00Z', '2026-03-02T10:00:00Z', false],
    ['the impossible date in every copy', '2026-02-30T10:00:00Z', '2026-02-30T10:00:00Z', false],
    ['hour 24', '2026-03-02T24:00:00Z', '2026-03-03T00:00:00Z', false],
    ['.1230001Z against .1239999Z', '2026-03-02T10:00:00.1230001Z', '2026-03-02T10:00:00.1239999Z', false],
    ['.123Z against .1231Z', '2026-03-02T10:00:00.123Z', '2026-03-02T10:00:00.1231Z', false],
    ['trailing zeros: .120Z and .12Z (control)', '2026-03-02T10:00:00.120Z', '2026-03-02T10:00:00.12Z', true],
    ['trailing zeros: .1230000Z and .123Z (control)', '2026-03-02T10:00:00.1230000Z', '2026-03-02T10:00:00.123Z', true],
    ['the same instant at +05:30 and Z (control)', '2026-03-02T15:30:00+05:30', '2026-03-02T10:00:00Z', true],
    ['the same instant at -00:30 and Z (control)', '2026-03-02T09:30:00.5-00:30', '2026-03-02T10:00:00.500Z', true],
  ];
  for (const [what, entry, row, match] of cases) {
    const view = () => {
      const p = plainPass();
      return { json: storedView(plainRow, { outcomes: [{ ...p, ...at(entry), note: null }], raws: [{ ...rawOf(p), ...at(row), note: null }], outcome: { ...p, ...at(entry), note: null } }) };
    };
    const { st, context, page, row: rowOf, dlg } = await siPage(browser, base, () => [plainRow()], () => view(), () => view());
    try {
      await page.evaluate(() => { document.getElementById('toast').textContent = ''; });
      await press(page, rowOf(PLAIN), 'Rework PASS');
      if (match) {
        await page.locator('#toast', { hasText: 'Rework PASS recorded.' }).waitFor({ timeout: 6000 }).catch(async () => assert.fail(`${what}: ${await said(dlg)}`));
        assert.deepEqual(await kept(page), {}, what + ': confirmed and cleared');
      } else {
        await dlg.getByRole('heading', { name: 'Result not confirmed' }).or(page.locator('#toast', { hasText: 'Rework PASS recorded.' })).waitFor({ timeout: 6000 });
        assert.equal(await toastNow(page), '', what + ': said "Rework PASS recorded."');
        await page.locator('#dlgOk').click();
        await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
        assert.equal(await dlg.getByText(RECORDED).count(), 0, what + ': the check does not say recorded');
        await dlg.getByText(STILL).waitFor({ timeout: 2000 }).catch(async () => assert.fail(`${what}: ${await said(dlg)}`));
        assert.equal(Object.keys(await kept(page)).length, 1, what + ': kept');
        if (what.startsWith('an impossible date')) await shot(page, 'l1_impossible_date');
      }
      assert.equal(st.decided.length, 1, what + ': one POST');
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** Part 2 (per-weld booking), the maker's form with the server's one-weld rule on: a welding punch asks no number and says each further
 *  weld is a new punch (other rework keeps its number); an entry of two welds an earlier screen saved and the register refused
 *  (weld_one_operation) is said as such ("This entry said 2 welding operations"), never turned into one silently, and is sent as one
 *  weld only after the person presses Save; a returned booking of three welds in one booking (before the rule) keeps its number or is
 *  corrected to 1. Mocked server answers; the legacy welding operation of the synthetic catalogue. */
async function p2_weld_form(browser, base) {
  const st = { errors: [] };
  let rule = false;
  const weldOps = [{ category: 'ReworkOperation', stage: 'PT', operation: 'Welding', name: 'Welding' }, { category: 'ReworkOperation', stage: 'PT', operation: 'Paint', name: 'Paint' }];
  const cat = { [H.mc.code]: [{ category: 'MR', name: 'Synthetic Defect A', stage: 'MC', sourceSheet: 'SYN-MC' }, ...weldOps], [H.pt.code]: [], [H.gdc.code]: [] };
  const agg = H.returnedView(741, H.mc, H.date, 'S1', { reworkStage: 'PT', reworkOperation: 'Welding', operations: 3, remarks: 'SYN-R74-AGG' }, 'WrongQuantity');
  agg.submission.kind = 'Rework';
  const refuse = { status: 400, json: { code: 'weld_one_operation', title: 'Each welding operation is its own booking: this entry says 2 welding operations. Book one weld here, then punch each further weld of the wheel as a new booking, so each gets its own PASS or FAIL. Nothing was saved.', args: ['2'], status: 400 } };
  const { context, page } = await H.makerPage(browser, base, st, { ctxExtra: () => ({ oneWeldPerBooking: rule, weldingOperations: ['WELD'] }), cat, returned: [agg], shiftList: [agg],
    submit: (body, n) => n === 0 ? refuse : null });
  const form = page.locator('#app form');
  const openRework = async () => { await page.getByRole('button', { name: 'Rework', exact: true }).first().click(); await form.waitFor(); };
  try {
    // an earlier screen (the rule not yet on): two welds in one entry; the register refuses it
    await page.waitForSelector('#app');
    await openRework();
    await form.getByLabel('Welding', { exact: true }).check();
    assert.equal(await form.locator('input[name="operations"]').count(), 1, 'before the rule the number is asked');
    await form.locator('input[name="operations"]').fill('2');
    if (await form.locator('[name="remarks"]').count()) await form.locator('[name="remarks"]').fill('SYN-R74-TWO');
    await form.locator('button[type=submit]').click();
    await until(page, () => st.posts.length === 1, 'the two-weld entry sent');
    assert.equal(st.posts[0].body.payload.operations, 2);
    // A POST alone does not prove the refusal is in the tablet queue. Reload only
    // after the saved refusal is displayed, then require it again under the new rule.
    const card = page.locator('li.entry', { hasText: 'Each welding operation is now its own booking' });
    await card.waitFor({ timeout: 8000 });
    // the rule is on (the server was updated): the refused entry says why and offers its correction
    rule = true;
    await page.reload(); await page.waitForSelector('#app');
    await card.waitFor({ timeout: 8000 });
    await shot(page, 'p2_refused_two_welds');
    await card.getByRole('button', { name: 'Correct and send again' }).click();
    await form.waitFor();
    const was = await form.locator('#weldWasMany').innerText();
    assert.match(was, /This entry said 2 welding operations/, 'the earlier count is said, not dropped silently');
    assert.equal(await form.locator('input[name="operations"]').count(), 0, 'a welding punch asks no number');
    assert.match(await form.locator('#oneWeld').innerText(), /One welding operation per booking/);
    await shot(page, 'p2_queued_two_welds_corrected');
    assert.equal(st.posts.length, 1, 'nothing is sent before Save');
    await form.locator('button[type=submit]').click();
    await until(page, () => st.posts.length === 2, 'the corrected entry sent');
    assert.equal(st.posts[1].body.payload.operations, 1, 'sent as one weld');
    assert.equal(st.posts[1].body.payload.reworkOperation, 'Welding');
    // a new welding punch: no number; Paint keeps its number
    await openRework();
    await form.getByLabel('Welding', { exact: true }).check();
    assert.equal(await form.locator('input[name="operations"]').count(), 0);
    await form.locator('#oneWeld').waitFor();
    await shot(page, 'p2_one_weld_form');
    await form.getByLabel('Paint', { exact: true }).check();
    assert.equal(await form.locator('input[name="operations"]').count(), 1, 'other rework keeps its number');
    await page.getByRole('button', { name: 'Cancel' }).click();
    await page.getByRole('button', { name: 'Discard changes', exact: true }).click();
    // a returned booking of three welds in one booking: kept at 3 or corrected to 1, said as an earlier booking
    await page.getByRole('button', { name: /Correct/ }).first().click();
    await form.waitFor();
    assert.match(await form.locator('#weldAggregate').innerText(), /An earlier booking of 3 welding operations in one booking, kept as booked/);
    assert.equal(await form.locator('input[name="operations"]').inputValue(), '3');
    await shot(page, 'p2_returned_aggregate_keeps_count');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The new sentences in Hindi (part 1 and part 2). */
async function hi_new_messages(browser, base) {
  const { context, page, st } = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), () => empty());
  try {
    const missing = await page.evaluate(list => list.filter(s => !I18N.has(s)), [CHECK_WAIT, RESEND_WITHDRAWN, CLEANUP_FAILED, CLEANUP_OTHER, SELF_RESULT, AMENDER_RESULT, 'Rework result recorded',
      // part 2: per-weld booking
      'One welding operation per booking. Punch again for each further weld of the wheel: a wheel welded twice is two punches, each with its own PASS or FAIL.',
      'This entry said {0} welding operations. Each weld is now its own booking: this one is saved as one weld. Punch each other weld as a new booking.',
      'An earlier booking of {0} welding operations in one booking, kept as booked. Keep {0}, or correct it to 1 if only one weld was done; book any other weld as a new punch.',
      'Welding punch {0} of {1} on this page with the same operation and phenomenon at this station and shift. Each is one weld with its own result: tell them apart by the punch time and entry number.',
      'Earlier booking of {0} welding operations in one booking (before per-weld booking): kept as booked, with one result for all of them.',
      'Each welding operation is now its own booking. Correct this entry to one weld and send it, then punch each other weld as a new booking.',
      'Entry {0} · punched at {1}']);
    assert.deepEqual(missing, [], 'every new sentence has Hindi');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

// ---------- part 3: selected verification and approval (controlled mock: synthetic rows and answers) ----------
const { helpers: H60 } = require('./r60_workflow.js');
const gid = n => `${n.toString(16).padStart(8, '0')}-0000-4000-8000-0000000000${String(n % 100).padStart(2, '0')}`;
/** a summary-row entry (ReviewEntry) of booking n, at `version`, with `status` */
const rowEntry = (n, status, version = 1, extra = {}) => ({ submissionId: gid(n), version, status, statusText: status, createdAt: `${H.date}T07:${String(n).padStart(2, '0')}:00Z`, createdBy: 7,
  makerName: 'Demo PE-1', stationCode: H.mc.code, machineId: 1, quantity: 1, castingDate: null, verifiedBy: ['Verified', 'Approved'].includes(status) ? 8 : null,
  verifierName: ['Verified', 'Approved'].includes(status) ? 'Demo SI-2' : null, returnReason: status === 'Returned' ? 'WrongQuantity' : null, returnNote: null, versions: version,
  payload: H.rej('Synthetic Defect A'), awaiting: status === 'Submitted' ? 'verification' : status === 'Verified' ? 'approval' : null, ...extra });
/** a summary row (ReviewRow) holding `entries`, its counts taken from them */
function reviewRow(entries) {
  const c = s => entries.filter(e => e.status === s).length;
  return { key: 'SYN|MC|S1|MR', shopId: 2, stationCode: H.mc.code, productionDate: H.date, shiftCode: 'S1', kind: 'Rejection', modelId: 1, defect: 'Synthetic Defect A', category: 'MR', bookingPoint: '3B',
    unit: 'wheels', quantity: entries.length, total: entries.length, pendingVerification: c('Submitted'), verified: c('Verified') + c('Approved'), approved: c('Approved'), awaitingApproval: c('Verified'),
    returned: c('Returned'), otherRoute: 0, approvedUnverified: 0, entries };
}
/** the reviewer's screen with selected review on (selectedReview); `rows()` answers /review/rows; `group(body, n)` the group send */
async function rowsPage(browser, base, role, userId, rows, group, viewport) {
  const st = { errors: [], groups: [], reads: 0 };
  const context = await browser.newContext({ ...H.ctxOpts(), ...(viewport ? { viewport } : {}) });
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  await page.addInitScript(id => sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: id, token: 'synthetic', role: 'Supervisor', gen: '0' })), userId);
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname;
    if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: H.date, currentShift: 'S1', shifts: [{ shiftCode: 'S1', startTime: '06:00:00' }, { shiftCode: 'S2', startTime: '18:00:00' }] }, context: {
      userId, displayName: 'Synthetic ' + role, registerRole: role, synthetic: true, stations: [], openShift: null, shops: [{ id: 2, code: 'MC', name: 'Machine Shop (synthetic)' }], alternates: [], shopMachines: [],
      people: [{ id: 42, displayName: 'Demo SI' }, { id: 43, displayName: 'Demo HOD' }, { id: 7, displayName: 'Demo PE-1' }, { id: 8, displayName: 'Demo SI-2' }], approvalLevels: 2, selectedReview: true } } });
    if (p.endsWith('/models')) return route.fulfill({ json: [{ id: 1, modelName: 'SYN-MODEL-A', isActive: true, dies: [] }] });
    // R77 (Astra R76 M1): the lookup of the chosen bookings (R76's endpoint) answers as the range holds them now; a lookup that
    // cannot be read is "Press Refresh", never judged by the card still on screen
    if (p.endsWith('/review/rows/resolve')) {
      const want = new Set((JSON.parse(route.request().postData() || '{}').selected || []).map(x => String(x).toLowerCase()));
      const entries = rows().flatMap(r => { const k = reviewRow(r).key; return r.filter(e => want.has(e.submissionId.toLowerCase())).map(e => ({ rowKey: k, entry: e })); });
      return route.fulfill({ json: { entries, readAt: `${H.date}T08:00:00Z` } });
    }
    if (p.endsWith('/review/rows')) { st.reads++; return route.fulfill({ json: { twoLevel: true, rows: rows().map(reviewRow), bookings: rows().flat().length, partial: false, inRange: rows().flat().length, readAt: `${H.date}T08:00:00Z`, watermark: '9000' } }); }
    if (p.endsWith('/decisions/group')) { const body = JSON.parse(route.request().postData() || '{}'); st.groups.push(body); const a = await group(body, st.groups.length); return route.fulfill({ status: a.status || 200, json: a.json ?? {} }); }
    return route.fulfill({ json: [] });
  });
  await page.goto(base + '/register/');
  await page.locator('table.summary.rows').waitFor({ timeout: 8000 });
  return { context, page, st };
}
const headers = page => page.locator('table.summary.rows thead th').allTextContents();
const cells = page => page.locator('table.summary.rows tbody tr').first().locator('td').allTextContents();
const selStatus = page => page.locator('#selStatus').textContent();
const activeId = page => page.evaluate(() => document.activeElement && document.activeElement.id);
const noSideScroll = page => page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth + 1);

/** Part 3: the Section Incharge's row (Total entries, Verified OK, Returned NG, Pending) opened by keyboard; bookings chosen one by
 *  one; a refresh that brings a newer version of a chosen booking and a new booking adds neither (the changed one is named and must
 *  be taken out); the confirmation lists exactly the frozen members and the group sends exactly them; focus lands on the result. */
async function p3_si_selects_and_confirms(browser, base) {
  let list = [rowEntry(1, 'Submitted'), rowEntry(2, 'Submitted'), rowEntry(3, 'Submitted'), rowEntry(4, 'Submitted'), rowEntry(5, 'Returned'), rowEntry(6, 'Verified'), rowEntry(7, 'Verified'), rowEntry(8, 'Approved')];
  const { context, page, st } = await rowsPage(browser, base, 'QualityManager', 42, () => [list], b => ({ json: H60.receiptFor(b, false, 42) }));
  try {
    assert.deepEqual((await headers(page)).map(s => s.trim()), ['Date', 'Shift', 'Point', 'Model', 'Defect', 'Total entries', 'Verified OK', 'Returned NG', 'Pending', '']);
    assert.deepEqual((await cells(page)).slice(5, 9), ['8', '3', '1', '4'], 'booking counts: 8 = 3 verified OK + 1 returned NG + 4 pending');
    const open = page.getByRole('button', { name: /Open the bookings of SYN-MODEL-A, Synthetic Defect A/ });
    await open.focus(); await page.keyboard.press('Enter');
    await until(page, async () => /Selected: 0 of 4 bookings you can verify/.test(await selStatus(page)), 'the row opens with nothing selected');
    assert.equal(await page.locator('.selpick input[type=checkbox]').count(), 4, 'a checkbox for each booking this person may verify, none for the others');
    await page.getByText('3 verified OK, 1 returned NG, 4 pending', { exact: false }).waitFor({ timeout: 2000 });
    // keyboard: Space ticks the focused booking; the redraw keeps the focus on it
    const cb1 = page.getByLabel(new RegExp('Select booking: entry ' + gid(1).slice(0, 8)));
    await cb1.focus(); await page.keyboard.press('Space');
    await until(page, async () => /Selected: 1 of 4/.test(await selStatus(page)), 'one selected');
    assert.equal(await activeId(page), 'sel-' + gid(1), 'focus stays on the booking just ticked');
    await page.keyboard.press('Tab');
    const next = await page.evaluate(() => { const a = document.activeElement; return a ? a.tagName + '#' + a.id + ':' + (a.textContent || '').trim() : ''; });
    assert.ok(next && next !== 'INPUT#sel-' + gid(1) + ':' && next !== 'BODY#:', 'Tab moves on from the checkbox to the next control: ' + next);
    await page.getByLabel(new RegExp('Select booking: entry ' + gid(2).slice(0, 8))).check();
    await until(page, async () => /Selected: 2 of 4/.test(await selStatus(page)), 'two selected');
    await shot(page, 'p3_si_row_two_selected');
    // refresh: booking 2 is now at version 2 and booking 9 has arrived -> neither is added, booking 2 stays at version 1 and is named
    list = [rowEntry(1, 'Submitted'), rowEntry(2, 'Submitted', 2), rowEntry(3, 'Submitted'), rowEntry(4, 'Submitted'), rowEntry(5, 'Returned'), rowEntry(6, 'Verified'), rowEntry(7, 'Verified'), rowEntry(8, 'Approved'), rowEntry(9, 'Submitted')];
    const reads = st.reads;
    await page.getByRole('button', { name: 'Refresh', exact: true }).click();
    await until(page, async () => st.reads > reads && /Selected: 2 of 5/.test(await selStatus(page)), 'refreshed: still 2 selected, 5 eligible');
    assert.equal(await activeId(page), 'rowsRefresh', 'focus stays on Refresh');
    // a filter (shift) read again keeps the open row and the selection too
    await page.locator('select').filter({ has: page.locator('option', { hasText: 'All shifts' }) }).selectOption('S1');
    await until(page, async () => st.reads > reads + 1 && /Selected: 2 of 5/.test(await selStatus(page)), 'filtered: still 2 selected');
    assert.equal(await page.getByLabel(new RegExp('Select booking: entry ' + gid(9).slice(0, 8))).isChecked(), false, 'the booking that arrived is not selected');
    await page.getByText('1 booking you chose has changed', { exact: false }).waitFor({ timeout: 2000 });
    assert.equal(await page.locator('#selConfirm').isDisabled(), true, 'nothing is confirmed while a chosen booking changed');
    await shot(page, 'p3_si_changed_booking_named');
    await page.getByRole('button', { name: 'Take the changed bookings out' }).click();
    await until(page, async () => /Selected: 1 of 5/.test(await selStatus(page)), 'the changed booking is taken out');
    assert.equal(await activeId(page), 'selStatus');
    // confirm: the dialog lists exactly the frozen member; the group sends exactly it
    await page.locator('#selConfirm').click();
    const dlg = page.locator('#dlg');
    await dlg.getByText('Exactly this 1 booking is decided', { exact: false }).waitFor({ timeout: 3000 });
    assert.equal(await dlg.locator('ol.members li').count(), 1);
    assert.match(await dlg.locator('ol.members li').first().textContent(), new RegExp('Entry ' + gid(1).slice(0, 8) + '(…[0-9a-f]{4})? · version 1'));
    await shot(page, 'p3_si_confirmation_frozen', false);
    await page.locator('#dlgOk').click();
    await until(page, async () => (await page.locator('#selResult').count()) === 1, 'the result is shown on the row');
    assert.deepEqual(st.groups.map(g => [g.decision, g.items]), [['Verify', [{ submissionId: gid(1), version: 1 }]]], 'exactly the frozen member, at its version');
    assert.match(await page.locator('#selResult').textContent(), /1 bookings verified as correct entries/);
    await until(page, async () => (await activeId(page)) === 'selResult', 'focus lands on the result');
    assert.match(await selStatus(page), /Selected: 0 of/);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** Part 3: a refused group (a member decided meanwhile) decides nothing; its reason is shown and focused and the selection is
 *  cleared for a fresh one; Hindi; phone and tablet widths without sideways scrolling of the page. */
async function p3_refusal_hindi_widths(browser, base) {
  const list = [rowEntry(1, 'Submitted'), rowEntry(2, 'Submitted'), rowEntry(3, 'Returned')];
  const refuse = b => ({ status: 409, json: { code: 'decided_meanwhile', title: 'Nothing was decided: entry 2 of 2 was decided or changed meanwhile.', args: [gid(2), 'group:' + b.groupId] } });
  const { context, page, st } = await rowsPage(browser, base, 'QualityManager', 42, () => [list], refuse);
  try {
    await page.getByRole('button', { name: /Open the bookings of/ }).click();
    await page.getByRole('button', { name: 'Select all 2 you can decide' }).click();
    await until(page, async () => /Selected: 2 of 2/.test(await selStatus(page)), 'two selected');
    await page.locator('#selConfirm').click();
    await page.locator('#dlgOk').click();
    await until(page, async () => (await page.locator('#selResult').count()) === 1, 'the refusal is shown on the row');
    assert.match(await page.locator('#selResult').textContent(), /Nothing was decided/);
    await until(page, async () => (await activeId(page)) === 'selResult', 'focus lands on the refusal');
    assert.match(await selStatus(page), /Selected: 0 of 2/, 'a fresh selection');
    assert.equal(st.groups.length, 1);
    assert.equal(await page.evaluate(() => Object.keys(localStorage).filter(k => k.startsWith('qr-reg-group-pending:')).length), 0, 'a refused group is not kept as pending');
    await shot(page, 'p3_si_refused_fresh_selection');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
  // the HOD's columns, in Hindi, at phone and tablet widths
  const hodList = [...Array.from({ length: 15 }, (_, i) => rowEntry(10 + i, 'Approved')), rowEntry(30, 'Verified'), rowEntry(31, 'Verified'), rowEntry(32, 'Verified'), rowEntry(33, 'Returned'), rowEntry(34, 'Submitted')];
  for (const [name, vp] of [['phone', { width: 390, height: 844 }], ['tablet', { width: 820, height: 1180 }]]) {
    const h = await rowsPage(browser, base, 'PlantQualityManager', 43, () => [hodList], b => ({ json: H60.receiptFor(b, false, 43) }), vp);
    try {
      assert.deepEqual((await headers(h.page)).map(s => s.trim()), ['Date', 'Shift', 'Point', 'Model', 'Defect', 'Total', 'Verified', 'Approved', 'Pending approval', 'Returned', '']);
      assert.deepEqual((await cells(h.page)).slice(5, 10), ['20', '18', '15', '3', '1'], '20 bookings: 18 verified = 15 approved + 3 awaiting; 1 returned');
      await h.page.getByRole('button', { name: /Open the bookings of/ }).click();
      await h.page.getByText('20 bookings: 18 verified (15 approved, 3 awaiting approval), 1 returned, 1 not verified yet.').waitFor({ timeout: 3000 });
      assert.equal(await h.page.locator('.selpick input[type=checkbox]').count(), 3, 'only the 3 verified bookings awaiting approval can be chosen');
      assert.ok(await noSideScroll(h.page), `no sideways page scroll at ${name} width`);
      assert.equal(await drillOnScreen(h.page), null, `every booking card and checkbox of the open row is on screen at ${name} width`);
      await shot(h.page, `p3_hod_row_${name}`);
      await h.page.evaluate(() => localStorage.setItem('qr.register.lang', 'hi'));
      await h.page.reload();
      await h.page.locator('table.summary.rows').waitFor({ timeout: 8000 });
      const hi = (await headers(h.page)).map(s => s.trim());
      assert.ok(!hi.includes('Pending approval') && !hi.includes('Approved'), 'the HOD columns are in Hindi');
      await h.page.getByRole('button', { name: /खोलें|Open/ }).first().click();
      const said = await selStatus(h.page);
      assert.ok(said && !/Selected/.test(said), 'the selected count is in Hindi: ' + said);
      assert.ok(await noSideScroll(h.page), `no sideways page scroll in Hindi at ${name} width`);
      assert.equal(await drillOnScreen(h.page), null, `every booking card and checkbox of the open row is on screen at ${name} width`);
      await shot(h.page, `p3_hod_row_${name}_hi`);
      assert.deepEqual(h.st.errors, []);
    } finally { await h.context.close(); }
  }
}

// R74: the open row's bookings must be wholly on screen (not clipped inside the table's sideways-scrolling box)
async function drillOnScreen(page) {
  return page.evaluate(() => {
    const drill = document.querySelector('.rowdrill');
    if (!drill || drill.closest('.scroll')) return 'the open row is inside the table scroll box';
    const w = document.documentElement.clientWidth;
    const bad = [...drill.querySelectorAll('li.entry, .selpick input, .groupbar .btn')].filter(n => { const r = n.getBoundingClientRect(); return r.width > 0 && (r.left < -0.5 || r.right > w + 0.5); });
    return bad.length ? bad.length + ' cards, checkboxes or buttons outside 0..' + w : null;
  });
}

const checks = { h1_lookup_owns_press, m1_later_version_shown, m2_cleanup_said_apart, l1_exact_times, p2_weld_form, p3_si_selects_and_confirms, p3_refusal_hindi_widths, hi_new_messages };
module.exports = async function r74(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;
module.exports.helpers = { rowsPage, rowEntry, reviewRow, gid, drillOnScreen, headers, cells, selStatus, activeId, noSideScroll };   // R75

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
      try { await run(browser, base); pass++; console.log(`PASS: r74_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r74_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r74_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
