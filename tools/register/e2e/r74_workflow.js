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
//   hi_new_messages        the new sentences in Hindi
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const fs = require('node:fs');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H69 } = require('./r69_workflow.js');
const { until } = H;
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
    const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], () => 'abort', () => ({ json: passView() }));
    try {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
      const other = await page.evaluate(() => {
        const k = Object.keys(localStorage).find(x => x.startsWith('qr-reg-outcome-pending:'));
        const r = JSON.parse(localStorage.getItem(k));
        r.press.pid = 'f'.repeat(32);
        const text = JSON.stringify(r);
        localStorage.setItem(k, text);
        return text;
      });
      await checkStored(page, dlg);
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

/** The new sentences in Hindi. */
async function hi_new_messages(browser, base) {
  const { context, page, st } = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), () => empty());
  try {
    const missing = await page.evaluate(list => list.filter(s => !I18N.has(s)), [CHECK_WAIT, RESEND_WITHDRAWN, CLEANUP_FAILED, CLEANUP_OTHER, SELF_RESULT, AMENDER_RESULT, 'Rework result recorded']);
    assert.deepEqual(missing, [], 'every new sentence has Hindi');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h1_lookup_owns_press, m1_later_version_shown, m2_cleanup_said_apart, l1_exact_times, hi_new_messages };
module.exports = async function r74(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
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
      try { await run(browser, base); pass++; console.log(`PASS: r74_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r74_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r74_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
