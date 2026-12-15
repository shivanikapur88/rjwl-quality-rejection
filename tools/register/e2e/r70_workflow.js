// R70 (Astra's review of R69): a rework PASS/FAIL sent before (its first send got no definitive answer) is never cleared by the
// register's refusal of a later send: the stored decision of the version pressed is checked and decides (recorded as pressed,
// recorded otherwise, the booking corrected since with nothing on that version), and a check the server refuses because the signer
// no longer reviews the booking keeps the press for the HOD; a reply is confirmed from the `outcomes` entry of the version PRESSED
// (a replay answered with the booking at a later version); the note of the press must be the stored note (trimmed, empty = none);
// a press kept by R67/R68 (no note kept) is checked only, never sent again; one lock per signer for the group slot and the rework
// presses, so a group reserved in another tab goes first (new press and "Send the same result again"); a group's late answer is
// never said to the next person signed in. Loopback API answers only (no database); every name, number and figure is synthetic.
// Run alone (node tools/register/e2e/r70_workflow.js) or from b14_recovery.js. With R6X_SHOTS=<dir> the new tablet states are saved
// as r70_*_tablet.jpg (800x1280, 1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its wwwroot),
// as the before/after run against the R69 tablet code does.
// Each check is one of:
//   h1_retry_stale_original_stored     H1: the original press stored (its reply lost), "Send the same result again" refused
//                                      stale_version (the booking corrected to v2 since): the check finds v1 PASS as pressed, says it
//                                      is recorded and clears it (never "Rework result not recorded"); with nothing on v1 the press is
//                                      cleared with the existing "corrected since" wording
//   h1_retry_not_reviewer_kept         H1: the second send refused not_reviewer: nothing visible yet on the version pressed, then the
//                                      check itself refused not_reviewer: the press is kept for the HOD ("You no longer review ...");
//                                      another tab cannot press FAIL on that version
//   h1_retry_not_found_kept           H1: a Section Incharge who lost the shop: the second send and the check answered 404 not_found
//                                      (as the server does): the press is kept for the HOD; another tab cannot press FAIL on it
//   h1_retry_200_later_version         H1: the second send answered 200 with the booking at v2 (a replay of v1): confirmed from the
//                                      `outcomes` entry of v1
//   h1_first_send_refusal_settles      H1: a press never sent before still settles on the register's refusal (stale_version,
//                                      not_reviewer); the register's switch (register_off, not_participant) keeps a sent press pending
//   m1_note_mismatch_not_confirmed     M1: a reply holding the result with another note is not "recorded" (said, with both notes, and
//                                      settled); the check says the same; the decision row's note is read when `outcomes` has none,
//                                      trimmed; the register's 409 outcome_recorded offers the check, which says the note differs
//   m2_legacy_record_lookup_only       M2: a press kept by R68 (no pressId, no note) is checked only: no "Send the same result again",
//                                      kept while nothing is visible or the check fails, settled by a check that finds it
//   m3_group_first_under_one_lock      M3: a group reserved in another tab while this tab's press waits for the signer's lock goes
//                                      first (nothing of the press reserved or sent); the same on "Send the same result again"; a press
//                                      afterwards is recorded (no lock is taken twice)
//   m4_late_group_receipt_next_signer  M4: signer A's receipt arrives while another tab holds A's slot lock; B signs in; the lock is
//                                      released: B is told nothing, and A's slot is cleared
//   hi_new_messages                    the new sentences in Hindi (a press kept by an earlier app; every new sentence has Hindi)
'use strict';
const assert = require('node:assert/strict');
const path = require('node:path');
const { helpers: H } = require('./r58_workflow.js');
const { helpers: H60 } = require('./r60_workflow.js');
const { helpers: H62 } = require('./r62_workflow.js');
const { helpers: H65 } = require('./r65_workflow.js');
const { helpers: H69 } = require('./r69_workflow.js');
const { uuid, date, until, summaryEntry, rej } = H;
const { receiptFor } = H60;
const { regPage, newState, twoRows, approveRow, signIn, signOut, slots, SLOT } = H62;
const { confirmed, toastAfter } = H65;
const { siPage, storedView, outc, rawOf, plainRow, plainPass, PLAIN, OWN, kept, keyOf, press, pressLost, checkStored, deferred, tablet,
  NO_REPLY, SERVER, NOT_VISIBLE, SEND_AGAIN, WAITING, STILL, CLEARED, RECORDED, NOT_EXACTLY, OC, unwrap, wrap } = H69;

const shot = async (page, name) => {
  const dir = process.env.R6X_SHOTS; if (!dir) return;
  await page.screenshot({ path: path.join(dir, `r70_${name}_tablet.jpg`), type: 'jpeg', quality: 80, fullPage: true });
};
const RETRY_REFUSED = 'The register refused this second send, but the result you pressed before may already be recorded, so this tablet checked what is stored for the version you pressed.';
const NOT_REVIEWER = 'You no longer review this booking\'s shop and shift. The result you pressed is kept on this tablet for the HOD to reconcile.';
const GONE = 'This booking cannot be read from the server now: you may no longer review its shop and shift. The result you pressed is kept on this tablet for the HOD to reconcile.';
const NOT_FOUND = { status: 404, json: { code: 'not_found', title: 'Synthetic: not found.' } };
const LEGACY = 'This result was pressed on an earlier version of the register app, which did not keep its note, so it can only be checked, not sent again.';
const LEGACY_NOTE = 'Its note was not kept on this tablet (an earlier version of the register app), so the note was not compared.';
const NOTE_DIFFERS = 'A result is already stored for this version with a different note. The register keeps one result per version and does not change its note, so the note you pressed was not recorded. Show it to the HOD if the note matters.';
const STALE = { status: 409, json: { code: 'stale_version', title: 'Synthetic stale version.', args: ['1', '2'] } };
const NOT_REV = { status: 403, json: { code: 'not_reviewer', title: 'You do not review this shop and shift.' } };
/** the empty check of a press whose reply was lost, leaving the dialog with "Send the same result again" open */
async function lostThenEmpty(page, dlg, row, name = 'Rework PASS', note) {
  await row(PLAIN).getByRole('button', { name }).click();
  if (note !== undefined) await page.locator('#dlg textarea').fill(note);
  await page.locator('#dlgOk').click();
  await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
  await dlg.getByText(NO_REPLY).waitFor({ timeout: 2000 });
  await checkStored(page, dlg);
  await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
}
/** After the second send is refused: the stored decision is checked (R70), never "Rework result not recorded" with the press cleared. */
async function settledOrChecked(page, dlg, st, n) {
  await until(page, () => st.decided.length === n, 'sent again');
  await dlg.getByRole('heading', { name: 'Stored rework result' }).or(dlg.getByRole('heading', { name: 'Rework result not recorded' })).waitFor({ timeout: 4000 });
  assert.equal(await dlg.getByRole('heading', { name: 'Rework result not recorded' }).count(), 0,
    `the refused second send was taken as the press's answer: "Rework result not recorded", the press ${Object.keys(await kept(page)).length ? 'kept' : 'cleared'}`);
  await until(page, () => st.gets.length === n, 'checked');
}
const lockName = (base, uid, kind = 'gp') => `rjwl-${kind}-${new URL(base).host}-${uid}`;
/** Another tab of the browser of `page`, holding the signer's lock(s) until window.__release() */
async function holdLocks(context, base, names) {
  const other = await context.newPage();
  await other.goto(base + '/register/manifest.webmanifest');
  await other.evaluate(ns => Promise.all(ns.map(n => new Promise(ok => { navigator.locks.request(n, () => { ok(); return new Promise(r => { (window.__rel = window.__rel || []).push(r); }); }); }))), names);
  return { other, release: () => other.evaluate(() => (window.__rel || []).forEach(r => r())) };
}
const pendingLock = (page, name) => page.evaluate(n => navigator.locks.query().then(q => (q.pending || []).some(l => l.name === n)), name);
/** a `outcomes` entry with its note, and its decision row with the note */
const withNote = (o, note) => ({ ...o, note });
/** R71 (Astra R70 H1, M3): the kept presses `o` as they read once the press records `marks` about itself (resent, hold) */
const marked = (o, marks) => Object.fromEntries(Object.entries(o).map(([k, v]) => [k, JSON.stringify({ oc: 5, press: { ...unwrap(v), ...marks } })]));   // R75: kept as { oc: 4 } (Astra R74 H3); R76: { oc: 5 } (Astra R75 H1)
const rowNote = (o, note) => ({ ...rawOf(o), note });

/** H1: the original v1 PASS is stored; the second send is refused stale_version: the check decides (recorded), never "not recorded". */
async function h1_retry_stale_original_stored(browser, base) {
  const gets = [
    () => storedView(plainRow, { outcomes: [] }),
    () => storedView(plainRow, { current: 2, outcomes: [plainPass()] }),   // the original was recorded, then the booking corrected
    () => storedView(plainRow, { outcomes: [] }),
    () => storedView(plainRow, { current: 2, outcomes: [] }),               // nothing on v1, the booking corrected since
  ];
  const posts = ['abort', STALE, 'abort', STALE];
  const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1], (id, n) => ({ json: gets[n - 1]() }));
  try {
    await lostThenEmpty(page, dlg, row);
    const before = await kept(page);
    await dlg.getByRole('button', { name: 'Send the same result again' }).click();
    await settledOrChecked(page, dlg, st, 2);
    await dlg.getByText(RETRY_REFUSED).waitFor({ timeout: 4000 });
    await dlg.getByText('You reviewed version 1; the entry is now at version 2. Review the new version.').waitFor({ timeout: 2000 });
    await dlg.getByText(RECORDED).waitFor({ timeout: 2000 });
    await dlg.getByText('PASS was recorded on v1. Version 2 is awaiting a result.').waitFor({ timeout: 2000 });
    await dlg.getByText(CLEARED).waitFor({ timeout: 2000 });
    assert.equal(await page.getByRole('heading', { name: 'Rework result not recorded' }).count(), 0, 'never "not recorded"');
    assert.deepEqual(Object.keys(before), [keyOf(42, 1952)]);
    assert.deepEqual(await kept(page), {}, 'settled by the check');
    await shot(page, 'h1_retry_stale_original_stored');
    await page.locator('#dlgOk').click();
    // nothing on v1 and the booking at v2: cleared with the existing wording
    await lostThenEmpty(page, dlg, row);
    await dlg.getByRole('button', { name: 'Send the same result again' }).click();
    await dlg.getByText('Nothing was recorded on version 1. The booking was corrected since: version 2 is awaiting a result.').waitFor({ timeout: 4000 });
    await dlg.getByText(RETRY_REFUSED).waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(page), {});
    assert.equal(await page.getByRole('heading', { name: 'Rework result not recorded' }).count(), 0);
    await page.locator('#dlgOk').click();
    assert.equal(await banner.locator('section').count(), 0);
    assert.equal(st.decided.length, 4);
    assert.deepEqual(st.decided[1].body, st.decided[0].body, 'the identical request');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1: the second send refused not_reviewer: kept for the HOD (also when the check itself is refused); FAIL cannot be pressed over it. */
async function h1_retry_not_reviewer_kept(browser, base) {
  const gets = [() => ({ json: storedView(plainRow, { outcomes: [] }) }), () => ({ json: storedView(plainRow, { outcomes: [] }) }), () => NOT_REV, () => ({ status: 404, json: { code: 'not_found', title: 'Synthetic: not found.' } })];
  const posts = ['abort', NOT_REV];
  const A = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1], (id, n) => gets[n - 1]());
  try {
    await lostThenEmpty(A.page, A.dlg, A.row);
    const before = await kept(A.page);
    await A.dlg.getByRole('button', { name: 'Send the same result again' }).click();
    await settledOrChecked(A.page, A.dlg, A.st, 2);
    await A.dlg.getByText(RETRY_REFUSED).waitFor({ timeout: 4000 });
    await A.dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 2000 });
    await A.dlg.getByText(NOT_REVIEWER).waitFor({ timeout: 2000 });
    await A.dlg.getByText(STILL).waitFor({ timeout: 2000 });
    assert.equal(await A.dlg.getByRole('button', { name: 'Send the same result again' }).count(), 0, 'not offered: it would be refused the same way');
    // R71 (Astra R70 H1, M3): kept, marked resent (before the second send) and held for the HOD (after its refusal)
    const held = marked(before, { resent: true, sending: true, hold: 'not_reviewer' });
    assert.deepEqual(await kept(A.page), held, 'kept, resent and held');
    await shot(A.page, 'h1_retry_not_reviewer_kept');
    // the check itself refused (403 not_reviewer, then 404): kept for the HOD
    await A.dlg.getByRole('button', { name: 'Check again' }).click();
    await until(A.page, () => A.st.gets.length === 3, 'checked again');
    await A.dlg.getByText(/^The stored decision could not be read: You do not review this shop and shift\./).waitFor({ timeout: 4000 });
    await A.dlg.getByText(NOT_REVIEWER).waitFor({ timeout: 2000 });
    await A.dlg.getByText(STILL).waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(A.page), held);
    await A.page.locator('#dlgOk').click();
    await A.banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await checkStored(A.page, A.dlg, A.banner);
    await A.dlg.getByText(GONE).waitFor({ timeout: 4000 });
    assert.deepEqual(await kept(A.page), held);
    await A.page.locator('#dlgOk').click();
    // another tab of this browser: FAIL on that version is not reserved or sent
    const B = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), null, { context: A.context, st: A.st });
    await B.row(PLAIN).getByRole('button', { name: 'Rework FAIL' }).click();
    await B.dlg.getByRole('heading', { name: 'A result is already waiting' }).waitFor({ timeout: 4000 });
    await B.dlg.getByText(WAITING).waitFor({ timeout: 2000 });
    assert.equal(A.st.decided.length, 2, 'nothing sent from the other tab');
    assert.deepEqual(await kept(B.page), held, 'the press stays, exactly');
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** H1: a Section Incharge who lost the shop: the second send AND the check answered 404 not_found (as the server does): kept for the
 *  HOD; another tab cannot press FAIL on that version. */
async function h1_retry_not_found_kept(browser, base) {
  const gets = [() => ({ json: storedView(plainRow, { outcomes: [] }) }), () => NOT_FOUND, () => NOT_FOUND];
  const posts = ['abort', NOT_FOUND];
  const A = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1], (id, n) => gets[n - 1]());
  try {
    await lostThenEmpty(A.page, A.dlg, A.row);
    const before = await kept(A.page);
    await A.dlg.getByRole('button', { name: 'Send the same result again' }).click();
    await settledOrChecked(A.page, A.dlg, A.st, 2);
    await A.dlg.getByText(RETRY_REFUSED).waitFor({ timeout: 4000 });
    await A.dlg.getByText(/^The stored decision could not be read: Synthetic: not found\./).waitFor({ timeout: 2000 });
    await A.dlg.getByText(GONE).waitFor({ timeout: 2000 });
    await A.dlg.getByText(STILL).waitFor({ timeout: 2000 });
    // R71 (Astra R70 H1): kept, marked resent before the second send
    // R72 (Astra R71 M2): the register's own not_found to the check also keeps it for the HOD, saved with the press
    const resent = marked(before, { resent: true, sending: true, hold: 'not_found' });
    assert.deepEqual(await kept(A.page), resent, 'kept, resent');
    await shot(A.page, 'h1_retry_not_found_kept');
    await A.page.locator('#dlgOk').click();
    await checkStored(A.page, A.dlg, A.banner);
    await A.dlg.getByText(GONE).waitFor({ timeout: 4000 });
    assert.deepEqual(await kept(A.page), resent);
    await A.page.locator('#dlgOk').click();
    const B = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), null, { context: A.context, st: A.st });
    await B.row(PLAIN).getByRole('button', { name: 'Rework FAIL' }).click();
    await B.dlg.getByRole('heading', { name: 'A result is already waiting' }).waitFor({ timeout: 4000 });
    assert.equal(A.st.decided.length, 2, 'nothing sent from the other tab');
    assert.deepEqual(await kept(B.page), resent);
    assert.deepEqual(A.st.errors, []);
  } finally { await A.context.close(); }
}

/** H1: a 200 to the second send with the booking at v2 (the replay of v1): confirmed from the `outcomes` entry of v1. */
async function h1_retry_200_later_version(browser, base) {
  const posts = ['abort', { json: storedView(plainRow, { current: 2, outcomes: [withNote(plainPass(), null)] }) }];
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1], () => ({ json: storedView(plainRow, { outcomes: [] }) }));
  try {
    await lostThenEmpty(page, dlg, row);
    // R72 (Astra R71): the booking is at v2 now: the reply is the v1 result stored before, said as such
    await toastAfter(page, () => dlg.getByRole('button', { name: 'Send the same result again' }).click(), 'Rework PASS was already recorded on version 1.', 'confirmed from outcomes v1');
    assert.deepEqual(await kept(page), {});
    assert.equal(await dlg.getByRole('heading', { name: 'Result not confirmed' }).count(), 0);
    await shot(page, 'h1_retry_200_later_version');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** H1: a first send still settles on the register's refusal; the register's switch keeps a sent press pending. */
async function h1_first_send_refusal_settles(browser, base) {
  const posts = [STALE, NOT_REV, { status: 403, json: { code: 'register_off', title: 'Synthetic: the register is switched off.' } },
    { status: 403, json: { code: 'not_participant', title: 'Synthetic: not in the trial.' } }];
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1], () => ({ json: storedView(plainRow, { outcomes: [] }) }));
  try {
    for (let n = 1; n <= 2; n++) {
      await press(page, row(PLAIN), 'Rework PASS');
      await dlg.getByRole('heading', { name: 'Rework result not recorded' }).waitFor({ timeout: 4000 });
      assert.deepEqual(await kept(page), {}, posts[n - 1].json.code + ': a first send settles');
      await page.locator('#dlgOk').click();
    }
    await press(page, row(PLAIN), 'Rework PASS');
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await dlg.getByText(SERVER('403')).waitFor({ timeout: 2000 });
    const k = await kept(page);
    assert.deepEqual(Object.keys(k), [keyOf(42, 1952)], 'register_off: kept');
    await checkStored(page, dlg);
    await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 4000 });
    await dlg.getByRole('button', { name: 'Send the same result again' }).click();
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    assert.deepEqual(await kept(page), marked(k, { resent: true, sending: true }), 'not_participant on the second send: kept (R71: marked resent; R73: and sending)');
    assert.equal(st.decided.length, 4);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M1: another note is not a confirmation. */
async function m1_note_mismatch_not_confirmed(browser, base) {
  const A = 'Synthetic note A', B = 'Synthetic note B';
  const storedA = () => storedView(plainRow, { outcomes: [withNote(plainPass(), A)], raws: [rowNote(plainPass(), A)] });
  const posts = [
    { json: storedA() },                                                     // (a) an older server's replay with note A
    'abort',                                                                 // (b) lost; the check finds note A
    'abort',                                                                 // (c) lost; `outcomes` without a note, the row's note
    { status: 409, json: { code: 'outcome_recorded', title: 'The rework result of version 1 is already recorded: PASS, by you, against the same booking, but with a different note. One result is kept per version and its note is not changed. Nothing was recorded now.', args: ['PASS', '', '', 'note'] } },   // (d) the 4th value: the note differs
  ];
  const gets = [storedA, () => storedView(plainRow, { outcomes: [plainPass()], raws: [rowNote(plainPass(), '  ' + A + ' ')] }), storedA];
  const { st, context, page, row, dlg } = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1], (id, n) => ({ json: gets[n - 1]() }));
  const pressWith = async note => {
    await row(PLAIN).getByRole('button', { name: 'Rework PASS' }).click();
    await page.locator('#dlg textarea').fill(note);
    await page.locator('#dlgOk').click();
  };
  try {
    // (a)
    await page.evaluate(() => { document.getElementById('toast').textContent = ''; });
    await pressWith(B);
    await dlg.getByRole('heading', { name: 'A rework result is already stored' }).waitFor({ timeout: 4000 });
    await dlg.getByText(NOTE_DIFFERS).waitFor({ timeout: 2000 });
    await dlg.getByText('Stored note: ' + A).waitFor({ timeout: 2000 });
    await dlg.getByText('Your note: ' + B).waitFor({ timeout: 2000 });
    assert.equal(await page.locator('#toast').innerText().catch(() => ''), '', 'never "Rework PASS recorded."');
    assert.deepEqual(await kept(page), {}, '(a) settled');
    await shot(page, 'm1_note_differs_reply');
    await page.locator('#dlgOk').click();
    // (b)
    // (b) a press with no note, its reply lost; the check finds note A stored
    await pressLost(page, dlg, row(PLAIN), 'Rework PASS', NO_REPLY);
    await page.locator('#dlgCancel').click();
    await checkStored(page, dlg, page.locator('#ocBanner'));
    await dlg.getByText(NOTE_DIFFERS).waitFor({ timeout: 4000 });
    await dlg.getByText('Stored note: ' + A).waitFor({ timeout: 2000 });
    await dlg.getByText('You pressed it with no note.').waitFor({ timeout: 2000 });
    await dlg.getByText(CLEARED).waitFor({ timeout: 2000 });
    assert.equal(await dlg.getByText(RECORDED).count(), 0, '(b) not "recorded as pressed"');
    assert.equal(await dlg.getByText(NOT_EXACTLY).count(), 0);
    assert.deepEqual(await kept(page), {}, '(b) settled');
    await shot(page, 'm1_note_differs_lookup');
    await page.locator('#dlgOk').click();
    // (c) the note pressed with spaces round it; `outcomes` without a note, the decision row's note with spaces: the same note
    await pressWith('   ' + A + '  ');
    await dlg.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 6000 });
    await checkStored(page, dlg);
    await dlg.getByText(RECORDED).waitFor({ timeout: 4000 });
    assert.deepEqual(await kept(page), {});
    await page.locator('#dlgOk').click();
    // (d) the server's 409 outcome_recorded (a result stored with another note): settled, the check says the note differs
    await pressWith(B);
    await dlg.getByRole('heading', { name: 'A rework result is already stored' }).waitFor({ timeout: 4000 });
    assert.deepEqual(await kept(page), {});
    // the refusal itself says the note differs (never "a different result needs a correction")
    await dlg.getByText('The rework result is already recorded: PASS, against the booking as booked, by you, but with a different note.', { exact: false }).waitFor({ timeout: 2000 });
    assert.equal(await dlg.getByText('A different result needs a correction of the booking first.', { exact: false }).count(), 0, '(d) not the ordinary wording');
    await dlg.getByRole('button', { name: 'Check the stored decision' }).click();
    await dlg.getByRole('heading', { name: 'Stored rework result' }).waitFor({ timeout: 4000 });
    await dlg.getByText(NOTE_DIFFERS).waitFor({ timeout: 2000 });
    await dlg.getByText('Your note: ' + B).waitFor({ timeout: 2000 });
    assert.equal(st.decided.length, 4);
    assert.equal(st.decided[0].body.note, B, 'the note pressed is sent');
    assert.equal(st.decided[2].body.note, A, 'trimmed');
    assert.ok(st.decided.every(d => d.body.pressId === undefined && d.body.pid === undefined), 'the press identity is never sent');   // R72: pid
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M2: a press kept by R68 (no pressId, no note) is checked only. */
async function m2_legacy_record_lookup_only(browser, base) {
  const legacy = JSON.stringify({ uid: 42, submissionId: OWN, version: 1, decision: 'ReworkPass', effectiveId: null, effectiveVersion: null, what: 'Synthetic legacy press', at: `${date}T09:30:00Z` });
  const gets = [() => ({ json: storedView(plainRow, { outcomes: [] }) }), () => ({ status: 503, json: { title: 'Synthetic gateway failure' } }),
    () => ({ json: storedView(plainRow, { outcomes: [withNote(plainPass(), 'Synthetic inspector note')], raws: [rowNote(plainPass(), 'Synthetic inspector note')] }) })];
  const seed = `(${([k, v]) => { if (!sessionStorage.getItem('r70.seed')) { sessionStorage.setItem('r70.seed', '1'); localStorage.setItem(k, v); } }})(${JSON.stringify([keyOf(42, 1952), legacy])})`;
  const { st, context, page, dlg, banner } = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), (id, n) => gets[n - 1](), { init: [{ content: seed }] });
  try {
    await banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await checkStored(page, dlg, banner);
    await dlg.getByText(NOT_VISIBLE).waitFor({ timeout: 2000 });
    await dlg.getByRole('button', { name: 'Check again' }).waitFor({ timeout: 2000 });
    assert.equal(await dlg.getByRole('button', { name: 'Send the same result again' }).count(), 0, 'never sent again ("Send the same result again" offered: it would send note null)');
    await dlg.getByText(LEGACY).waitFor({ timeout: 2000 });
    await banner.getByText(LEGACY).waitFor({ timeout: 2000 });
    assert.equal(await dlg.getByText(SEND_AGAIN).count(), 0);
    assert.deepEqual(await kept(page), { [keyOf(42, 1952)]: legacy }, 'kept');
    await shot(page, 'm2_legacy_lookup_only');
    await dlg.getByRole('button', { name: 'Check again' }).click();
    await dlg.getByText(/^The stored decision could not be read: /).waitFor({ timeout: 4000 });
    await dlg.getByText(STILL).waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(page), { [keyOf(42, 1952)]: legacy }, 'a check that fails keeps it');
    await page.locator('#dlgOk').click();
    await checkStored(page, dlg, banner);
    await dlg.getByText(RECORDED).waitFor({ timeout: 4000 });
    await dlg.getByText(LEGACY_NOTE).waitFor({ timeout: 2000 });
    await dlg.getByText(CLEARED).waitFor({ timeout: 2000 });
    assert.deepEqual(await kept(page), {});
    assert.equal(st.decided.length, 0, 'nothing was ever sent');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M3: a group reserved in another tab while this tab's press waits for the signer's lock goes first; the same on a second send. */
async function m3_group_first_under_one_lock(browser, base) {
  const posts = [c => ({ json: confirmed(c) }), () => 'abort', c => ({ json: confirmed(c) })];
  const { st, context, page, row, dlg, banner } = await siPage(browser, base, () => [plainRow()], (c, n) => posts[n - 1](c), () => ({ json: storedView(plainRow, { outcomes: [] }) }));
  st.answer = c => ({ json: receiptFor(c.body, false, 42) });
  const items = [{ submissionId: uuid(2001), version: 1 }, { submissionId: uuid(2002), version: 1 }];
  const group = n => JSON.stringify({ groupId: uuid(882000 + n), decision: 'Approve', items, at: `${date}T09:00:00Z`, uid: 42 });
  try {
    // Astra R82 tenth review: the diagnostic records what the press saw AT its locked decision point: every read of the group slot made
    // by gpSlotBusy (the check under the signer's lock) with its time and whether a record was there, and the order of the requests
    const order = [];
    page.on('request', r => { if (r.method() === 'POST' && r.url().includes('/api/register/')) order.push(`${Date.now()} ${new URL(r.url()).pathname.replace(/^\/api\/register\//, '')}`); });
    await page.evaluate(prefix => {
      const get = Storage.prototype.getItem;
      window.__slotReads = [];
      Storage.prototype.getItem = function (k) {
        const v = get.call(this, k);
        if (typeof k === 'string' && k.startsWith(prefix) && /gpSlotBusy/.test(new Error().stack || '')) window.__slotReads.push({ at: Date.now(), record: v !== null });
        return v;
      };
    }, SLOT);
    // Astra R82 (eleventh review): the diagnostic is collected on EVERY failure of this sequence (a timeout waiting for the lock, for
    // the group or the press, a missing group request, an unexpected individual press, or the checks after them), not only on the
    // individual-press assertion. It says what was sent, whether this tab sees the group record now, every read of the group slot at
    // the locked decision point (relative to the other tab's write and release) and the requests in order
    let wroteAt = null, releasedAt = null, h = null;
    const diagnostic = async () => {
      const seen = await page.evaluate(k => localStorage.getItem(k) !== null, SLOT + '42').catch(() => 'unreadable');
      const reads = await page.evaluate(() => window.__slotReads || []).catch(() => 'unreadable');
      const t0 = wroteAt || (order.length ? Number(order[0].split(' ')[0]) : Date.now());
      const rel = x => wroteAt ? `${x.at - wroteAt} ms after the write (${releasedAt ? (x.at - releasedAt) + ' ms after the release' : 'lock not released yet'}): ${x.record ? 'record there' : 'NO record'}` : `${x.record ? 'record there' : 'NO record'} (before the other tab wrote)`;
      // twelfth review L3: also what the tablet says now and what is left in the group slots (for the confirmation and settle waits)
      const said = await page.evaluate(() => { const t = document.getElementById('toast'); return t && !t.hidden ? t.textContent : 'no message shown'; }).catch(() => 'unreadable');
      const left = await slots(page).then(o => Object.keys(o).length + ' group slot(s) left').catch(() => 'group slots unreadable');
      return `sent ${st.decided.length} press(es) and ${st.groups.length} group(s); other tab wrote the group: ${wroteAt ? 'yes' : 'no'}, released the lock: ${releasedAt ? 'yes' : 'no'}; group record visible in this tab now: ${seen}; message now: ${said}; ${left}; `
        + `reads at the locked decision point: ${Array.isArray(reads) ? (reads.map(rel).join('; ') || 'none') : reads}; requests in order: ${order.map(o => (Number(o.split(' ')[0]) - t0) + ' ms ' + o.split(' ')[1]).join(', ') || 'none'}`;
    };
    try {
      // another tab holds the signer's lock (the group's; and the R69 press lock, which R70 no longer uses)
      h = await holdLocks(context, base, [lockName(base, 42), lockName(base, 42, 'oc')]);
      await press(page, row(PLAIN), 'Rework PASS');
      await until(page, async () => await pendingLock(page, lockName(base, 42)) || await pendingLock(page, lockName(base, 42, 'oc')), 'the press waits for the lock');
      // that tab reserves a group, then releases the lock
      await h.other.evaluate(([k, v]) => localStorage.setItem(k, v), [SLOT + '42', group(1)]);
      wroteAt = Date.now();
      await h.release();
      releasedAt = Date.now();
      await until(page, () => st.groups.length === 1 || st.decided.length > 0, 'the group, or the press');
      await page.waitForTimeout(300);
      if (st.decided.length) assert.fail('the press was not sent');
      assert.equal(st.groups.length, 1, 'the group went first');
      // the diagnostic itself is checked: the press's decision under the lock read the slot and found the group record
      const seenAt = await page.evaluate(() => window.__slotReads || []);
      assert.ok(seenAt.some(x => x.record), "the press's locked decision read the group record");
      assert.deepEqual(await kept(page), {}, 'nothing of the press reserved');
      // Astra R82 (twelfth review) L3: the two waits that end the sequence (the group's confirmation, and its slot clearing) are
      // inside the diagnostic too
      await page.getByText('2 bookings approved and signed.').waitFor({ timeout: 4000 });
      await until(page, async () => Object.keys(await slots(page)).length === 0, 'the group settled');
    } catch (e) {
      const d = await diagnostic().catch(x => 'diagnostic unavailable: ' + x);
      throw new Error(`${(e && e.message) || e} (${d})`);
    }
    await shot(page, 'm3_group_first');
    await h.other.close();
    // a press afterwards goes through (the lock is never taken twice)
    await toastAfter(page, () => press(page, row(PLAIN), 'Rework PASS'), 'Rework PASS recorded.', 'a press afterwards');
    // "Send the same result again" with a group reserved meanwhile: the group first, the press stays
    await lostThenEmpty(page, dlg, row);
    const k = await kept(page);
    await page.evaluate(([key, v]) => localStorage.setItem(key, v), [SLOT + '42', group(2)]);
    await dlg.getByRole('button', { name: 'Send the same result again' }).click();
    await until(page, () => st.groups.length === 2 || st.decided.length > 2, 'the group, or the press');
    await page.waitForTimeout(300);
    assert.equal(st.decided.length, 2, 'not sent again');
    assert.equal(st.groups.length, 2, 'the group went first');
    assert.deepEqual(await kept(page), k, 'the press stays, exactly');
    await until(page, async () => Object.keys(await slots(page)).length === 0, 'the group settled');
    await banner.getByRole('heading', { name: 'Result not confirmed' }).waitFor({ timeout: 4000 });
    await checkStored(page, dlg, banner);
    await toastAfter(page, () => dlg.getByRole('button', { name: 'Send the same result again' }).click(), 'Rework PASS recorded.', 'then sent again');
    assert.deepEqual(await kept(page), {});
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** M4: a group's late receipt is never said to the next person; the signer's slot is still settled. */
async function m4_late_group_receipt_next_signer(browser, base) {
  const a = [summaryEntry(2011, rej('Synthetic Defect A')), summaryEntry(2012, rej('Synthetic Defect A'))];
  const b = [summaryEntry(2013, rej('Synthetic Defect B')), summaryEntry(2014, rej('Synthetic Defect B'))];
  const hold = deferred();
  const st = newState({ summary: () => twoRows(a, b), logins: { 'hod.a': 43, 'hod.b': 44 }, answer: () => hold.p });
  const context = await browser.newContext(tablet());
  const { page } = await regPage(browser, base, st, { user: 43, context });
  try {
    await approveRow(page, 'Synthetic Defect A', 2);
    await until(page, () => st.groups.length === 1, "A's group sent");
    const h = await holdLocks(context, base, [lockName(base, 43)]);
    hold.release({ json: receiptFor(st.groups[0].body) });
    await until(page, () => pendingLock(page, lockName(base, 43)), "A's receipt waits for the slot lock");
    await signOut(page);
    await signIn(page, 'hod.b', 'Demo HOD-2');
    await page.evaluate(() => { document.getElementById('toast').textContent = ''; });
    await h.release();
    await until(page, async () => !Object.keys(await slots(page)).some(k => k === SLOT + '43'), "A's slot cleared");
    await page.waitForTimeout(400);
    assert.equal(await page.getByText('2 bookings approved and signed.').count(), 0, 'B is told nothing of A\'s group');
    assert.equal(await page.locator('#toast').innerText().catch(() => ''), '');
    assert.deepEqual(await slots(page), {});
    await shot(page, 'm4_b_told_nothing');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** The new sentences in Hindi. */
async function hi_new_messages(browser, base) {
  const legacy = JSON.stringify({ uid: 42, submissionId: OWN, version: 1, decision: 'ReworkPass', effectiveId: null, effectiveVersion: null, what: 'Synthetic legacy press', at: `${date}T09:30:00Z` });
  const seed = `(${([k, v]) => { if (!sessionStorage.getItem('r70.hi')) { sessionStorage.setItem('r70.hi', '1'); localStorage.setItem('qr.register.lang', 'hi'); localStorage.setItem(k, v); } }})(${JSON.stringify([keyOf(42, 1952), legacy])})`;
  const { context, page, dlg, banner, st } = await siPage(browser, base, () => [plainRow()], () => ({ json: {} }), () => ({ json: storedView(plainRow, { outcomes: [] }) }),
    { heading: /^PASS\/FAIL के लिए बाकी रीवर्क/, init: [{ content: seed }] });
  try {
    const hi = await page.evaluate(() => I18N.tr('This result was pressed on an earlier version of the register app, which did not keep its note, so it can only be checked, not sent again.'));
    assert.notEqual(hi, LEGACY);
    await banner.getByText(hi).waitFor({ timeout: 4000 });
    await banner.getByRole('button', { name: 'दर्ज फ़ैसला जाँचें' }).click();
    await dlg.getByText('अभी कोई नतीजा नहीं दिख रहा। फिर से जाँचें।').waitFor({ timeout: 4000 });
    await dlg.getByText(hi).waitFor({ timeout: 2000 });
    assert.equal(await dlg.getByRole('button', { name: 'वही नतीजा फिर से भेजें' }).count(), 0);
    await shot(page, 'hi_legacy_lookup_only');
    const missing = await page.evaluate(list => list.filter(s => !I18N.has(s)), [RETRY_REFUSED, NOT_REVIEWER, GONE, LEGACY, LEGACY_NOTE, NOTE_DIFFERS,
      'Stored with no note.', 'Stored note: {0}', 'You pressed it with no note.', 'Your note: {0}']);
    assert.deepEqual(missing, [], 'every new sentence has Hindi');
    assert.equal(st.decided.length, 0);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

const checks = { h1_retry_stale_original_stored, h1_retry_not_reviewer_kept, h1_retry_not_found_kept, h1_retry_200_later_version, h1_first_send_refusal_settles,
  m1_note_mismatch_not_confirmed, m2_legacy_record_lookup_only, m3_group_first_under_one_lock, m4_late_group_receipt_next_signer, hi_new_messages };
module.exports = async function r70(browser, base) { for (const f of Object.values(checks)) await f(browser, base); };
module.exports.checks = checks;

/** Run alone: serves the register (this checkout's wwwroot, or R6X_WWW=<dir>) on loopback and prints one PASS/FAIL line per check. */
async function standalone() {
  const http = require('node:http'), fs = require('node:fs');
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
      try { await run(browser, base); pass++; console.log(`PASS: r70_workflow ${name}`); }
      catch (e) { fail++; console.log(`FAIL: r70_workflow ${name}\n${(e && e.stack) || e}`); }
    }
  } finally { await browser.close(); await new Promise(r => server.close(r)); }
  console.log(`r70_workflow: ${pass} of ${pass + fail} checks pass`);
  if (fail) process.exitCode = 1;
}
if (require.main === module) standalone().catch(e => { console.error(e); process.exitCode = 1; });
