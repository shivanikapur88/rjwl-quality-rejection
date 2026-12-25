// R82 (Astra's review of R81): the tablet's part. Loopback API answers only (no database); every name, number and figure is
// synthetic. Run alone (node tools/register/e2e/r82_workflow.js [check ...]). With R6X_SHOTS=<dir> the new tablet states are saved
// as r82_*_tablet.jpg (1x, synthetic, mocked server). R6X_WWW=<dir> serves another copy of the register (its wwwroot), as the
// before/after run against the R81 tablet code does.
// Each check is one of:
//   current_versions          A missing or ambiguous version cannot stand in for the current one. Other cards stay usable.
//   duplicate_decisions       Void needs a readable pair and an explicit original. Return needs a reliable ID and version.
//   repeated_ids              Fable R82 M1: one booking ID on two cards of a list cannot be decided from either; other cards can.
//   repeated_across_rows      Astra R82 M1: one booking ID under two defects of one summary answer: no decision and no group holds it.
//   repeated_across_pages     Astra R82 M1 (paging): one ID and version on two pages of a row: both copies held, nothing sent.
//   repeated_after_refresh    Astra R82 M1 (refresh): a repeated ID shown last, then Refresh: read again as far as shown, both
//                             copies still held, nothing sent (pages [A][A][B] and [A,B][A]; a server with and without `through`).
//   l1_programmatic_value     Astra R82 L1: a quantity put right without an input event is sent at Save and Save and book the next.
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
//   queue_boundary            Astra R82 fifth review M1: booking 101 of the HOD and rework queues repeating booking 1: booking 1 is
//                             held (Refresh only), nothing is sent; the page of 100 is cut only after the whole answer is checked
//   capped_refresh            M2: a 53-page row whose page 52 repeats page 1, then a Refresh capped at 51 pages: booking 1 stays held
//                             (server with and without `through`); a row read whole again without the copy is decidable again
//   operator_summaries        M3: the operator's board and summary count no repeated or unreadable booking and say how many are
//                             left out (2, not 12); no blank screen; "Show more returned bookings" keeps a repeat, held both times
//   m4_text_at_save           M4: a wheel number, casting date and remarks set without an input event are sent as shown at Save
//   hindi_composed_labels     Hindi: the booking-point sentences name the stage and category in the tablet's Hindi labels
//   form_at_save              Astra R82 follow-up M1: every control is read as shown at Save before any redraw (leak result both
//                             ways, transfer destination, a count put to 0 with its remarks, a ticked box); a choice others depend on
//                             changed without its event is held (nothing sent) and sent as shown at the next Save
//   hidden_repeat_member      M2: chosen on page 52 with its copy on page 53, then a Refresh capped at 51 pages: still held, Confirm
//                             off, a forced Confirm sends no group (server with and without `through`)
//   one_level_status          M3: the one-level list marks repeats before filtering by status (Submitted and Returned copies of one ID)
//   outbox_ambiguous          M3: two server copies of a tablet entry's ID keep the tablet copy in either order; one matching copy
//                             removes it
//   operator_numbers          M4: a text quantity ("9") is left out of the operator's figures (2, never 92), said as 1 entry
//   shifted_repeat            Astra R82 seventh review M1: [A,B,C,A,E] shown to 4, the row becomes [A,B,C,D,A,E] (same digest)
//                             and Refresh reads 4: A stays held (with and without `through`); only the whole row read releases it
//   outbox_history            M2: one submission with two version-1 records (3, 8 and 8, 3) keeps the tablet entry (3) either way
//   returned_case             M3: one returned ID in lower and upper case (1 and 9), the lower copy also in the shift list: all held
//   machine_board_confirm     M4: no "Ran, no rejects (confirmed)" beside a machining reject without a machine (left out), nor
//                             from noRejectsConfirmed "false"
//   receipt_ambiguous         Astra R82 eighth review M1: a receipt and look-up listing two version-1 records (3, 8) keep the count
//                             awaiting under its own number: no Correct, no Discard, every send under the original number; a copy
//                             an earlier build left refused as "a different entry" goes back to awaiting
//   amended_history           M2: one version 2 (an amendment) removes the tablet copy; two version-2 records keep it
//   row_total                 M3: a last page [A,B,C,D] of a row that counts 6 keeps A held and asks for Refresh (with and without
//                             `through`); 4 of 4 releases it
//   board_capped              M4: 1,000 of 1,001 entries listed: no "Ran, no rejects (confirmed)" and no "Confirmed zero production"
//   zero_unreadable           M4: a count of 0 beside an unreadable count of the same machine: no "Confirmed zero production"
//   later_booking             Astra R82 ninth review M1: A (3) with an ambiguous receipt, then B (5) saved a second later: A stays
//                             awaiting under its own number and B is still sent and cleared (R82 stopped the batch at A: [A, A])
//   visible_hold              M2: the ambiguous A also in the shift list: one tablet card with its entry number, the explanation
//                             and the Quality Manager instruction; no generic unreadable card beside it; counted in no figure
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
      await page.locator('#dlg').getByText('Exactly this 1 booking is decided', { exact: false }).waitFor({ timeout: 3000 });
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

const Q = require('./r62_workflow.js').helpers;

async function current_versions(browser, base) {
  const queue = Array.from({ length: 7 }, (_, i) => Q.hodFixed(8201 + i));
  const [missing, duplicate, empty, absent, badId, badTime] = queue.map(v => v.submission);
  missing.versions.pop();
  duplicate.versions.push({ ...duplicate.versions[1], payload: H.rej('Conflicting copy') });
  empty.versions = [];
  delete absent.versions;
  badId.submissionId = '';
  badTime.versions[1].submittedAt = '2031-02-29T11:00:00Z';
  const st = Q.newState({ summary: () => Q.twoRows([], []), list: Q.hodQueue(queue) });
  const { context, page } = await Q.regPage(browser, base, st, { user: 44 });
  try {
    const cards = Q.hodSection(page).locator('li.entry');
    await cards.last().waitFor({ timeout: 5000 });
    assert.equal(await cards.count(), queue.length);
    for (let i = 0; i < 5; i++) {
      const text = await cards.nth(i).innerText();
      assert.match(text, MISSING);
      assert.doesNotMatch(text, /Synthetic Defect|Conflicting copy/);
      // Fable R82 M2: the only button left is Refresh (no decision without one matching version and ID)
      assert.deepEqual(await cards.nth(i).getByRole('button').allInnerTexts(), ['Refresh'], 'no decision without one matching version and ID');
    }
    const btn = cards.nth(5).getByRole('button', { name: 'Approve', exact: true });
    assert.ok(await btn.isDisabled());
    await btn.evaluate(b => { b.disabled = false; b.click(); });
    await page.locator('#toast').filter({ hasText: MISSING }).waitFor({ timeout: 3000 });
    assert.equal(await page.locator('#dlg[open]').count(), 0);
    assert.ok(await cards.nth(5).getByRole('button', { name: /Return/ }).isEnabled());
    await cards.last().getByRole('button', { name: 'Approve', exact: true }).click();
    await page.locator('#dlgCancel').waitFor({ timeout: 3000 });
    assert.match(await page.locator('#dlg').innerText(), /Approve Version 2\?[\s\S]*Synthetic Defect B/);
    await page.locator('#dlgCancel').click();
    assert.deepEqual(st.singles, []);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

async function duplicate_decisions(browser, base) {
  const make = n => {
    const row = Q.hodFixed(n);
    row.submission.amendsSubmissionId = H.uuid(n + 100);
    return row;
  };
  const source = make(8210), unreadable = make(8211), original = make(8212);
  unreadable.submission.createdAt = '2031-02-29T07:02:00Z';
  const wrongShift = make(8213), missing = make(8214), repeated = make(8215);
  wrongShift.submission.shiftCode = 'S2';
  missing.submission.versions = [];
  const list = [source, unreadable, original, wrongShift, missing, repeated, repeated];
  const st = Q.newState({ summary: () => Q.twoRows([], []), counts: () => [{ count: 2 }],
    list: u => u.searchParams.has('hodRoute') ? [] : u.searchParams.has('amendments') ? [unreadable, source] : list });
  const { context, page } = await Q.regPage(browser, base, st, { user: 44 });
  try {
    const cards = page.locator('section[aria-labelledby=amTitle] li.entry');
    await cards.last().waitFor({ timeout: 5000 });
    const voidButton = card => card.getByRole('button', { name: 'Void as duplicate' });
    assert.ok(await cards.first().getByRole('button', { name: 'Ratify & approve' }).isDisabled());
    const blocked = voidButton(cards.first());
    assert.ok(await blocked.isDisabled());
    await blocked.evaluate(b => { b.disabled = false; b.click(); });
    await page.locator('#toast').filter({ hasText: MISSING }).waitFor({ timeout: 3000 });
    assert.equal(await page.locator('#dlg[open]').count(), 0);
    await cards.first().getByRole('button', { name: 'Return', exact: true }).click();
    await page.locator('#dlg textarea').fill('Synthetic correction');
    await page.locator('#dlgOk').click();
    await until(page, () => st.singles.length === 1, 'return with a reliable version');
    assert.equal(st.singles[0].body.decision, 'Return');
    await voidButton(cards.last()).click();
    const options = page.locator('#dlg select[name=dup]');
    await options.waitFor({ timeout: 5000 });
    assert.equal(await options.inputValue(), '');
    assert.deepEqual(await options.locator('option').evaluateAll(ns => ns.map(n => n.value)), ['', original.submission.submissionId]);
    const label = await options.locator('option').last().innerText();
    assert.match(label, /Booking 00000000…8212, version 2/);
    assert.ok(label.includes(original.submission.stationCode));
    assert.match(label, /Booked by .+ at \d+:\d\d:\d\d/);
    assert.match(label, /Quantity 1/);
    await page.locator('#dlg textarea').fill('Synthetic duplicate');
    await page.locator('#dlgOk').click();
    await page.locator('#dlg .error').filter({ hasText: 'Choose the original booking.' }).waitFor({ timeout: 3000 });
    assert.equal(st.singles.length, 1);
    // Fable R82 L4: the list that needs a choice is marked and given the focus
    assert.equal(await options.getAttribute('aria-invalid'), 'true');
    assert.ok(await options.evaluate(n => n === document.activeElement));
    await options.selectOption(original.submission.submissionId);
    // Fable R82 L3: both lines say which booking they are
    assert.match(await page.locator('#dlgBody').innerText(), /^Booking to void: Booking 00000000…8210, version 2/);
    assert.equal(await page.locator('#dlgBody [role=status]').filter({ hasText: /^Original: / }).innerText(), 'Original: ' + label);
    assert.equal(await options.getAttribute('aria-invalid'), null);
    assert.equal(await page.locator('#dlg .error').count(), 0, 'the request to choose goes once an original is chosen');
    await shot(page, 'void_original');
    await page.locator('#dlgOk').click();
    await until(page, () => st.singles.length === 2, 'only the chosen original is sent');
    assert.deepEqual(st.singles[1].body, { version: 2, decision: 'Void', note: 'Synthetic duplicate', duplicateOf: original.submission.submissionId });
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** Fable R82 M1: one booking ID on two cards of a list (the same entry twice, or in another letter case) is not one booking anyone
 *  can decide from either card: both say so, with Refresh, and their held buttons point to that note. Other cards stay usable. */
async function repeated_ids(browser, base) {
  const one = Q.hodFixed(8220), again = JSON.parse(JSON.stringify(one));
  again.submission.submissionId = again.submission.submissionId.toUpperCase();
  const st = Q.newState({ summary: () => Q.twoRows([], []), list: Q.hodQueue([one, again, Q.hodFixed(8221)]) });
  const { context, page } = await Q.regPage(browser, base, st, { user: 44 });
  try {
    const cards = Q.hodSection(page).locator('li.entry');
    await cards.last().waitFor({ timeout: 5000 });
    for (let i = 0; i < 2; i++) {
      assert.match(await cards.nth(i).innerText(), MISSING);
      assert.deepEqual(await cards.nth(i).getByRole('button').allInnerTexts(), ['Refresh']);
    }
    await cards.first().evaluate(n => n.closest('section').scrollIntoView({ block: 'start' }));
    await shot(page, 'repeated_id_hod_queue');
    await cards.last().getByRole('button', { name: 'Approve', exact: true }).click();
    await page.locator('#dlgCancel').waitFor({ timeout: 3000 });
    await page.locator('#dlgCancel').click();
    assert.deepEqual(st.singles, []);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
  const list = () => [rowEntry(1, 'Submitted', 1, { payload: cram() }), rowEntry(1, 'Submitted', 1, { payload: cram() }), rowEntry(2, 'Submitted', 1, { payload: cram() })];
  const { context: c2, page: p2, st: s2 } = await pagedRows(browser, base, 'QualityManager', 42, list, { extra: { kind: 'Rejection' } });
  try {
    const sent = [];
    await p2.route('**/submissions/*/decision', route => { sent.push(route.request().url()); return route.abort(); });
    await openRow(p2);
    const entries = p2.locator('#rowDrill li.entry');
    for (const name of ['Correct Entry']) {
      const buttons = entries.getByRole('button', { name, exact: true });
      assert.equal(await buttons.count(), 3, name);
      for (let i = 0; i < 2; i++) {
        const b = buttons.nth(i);
        assert.ok(await b.isDisabled(), name + ' held on a repeated ID');
        const note = await b.evaluate(n => document.getElementById(n.getAttribute('aria-describedby'))?.textContent || '');
        assert.match(note, MISSING);
      }
      assert.ok(await buttons.last().isEnabled(), name + ' available for the other booking');
      await buttons.first().evaluate(b => { document.getElementById('toast').hidden = true; b.disabled = false; b.click(); });
      await p2.locator('#toast').filter({ hasText: MISSING }).waitFor({ timeout: 3000 });
    }
    assert.equal(await entries.first().getByRole('button', { name: 'Refresh' }).count(), 1);
    assert.equal(await p2.locator('#dlg[open]').count(), 0);
    assert.deepEqual(sent, []);
    assert.deepEqual(s2.errors, []);
  } finally { await c2.close(); }
}

/** Astra R82 M1: one booking ID under two defects of one summary answer is repeated in both rows: neither card decides it, the row's
 *  group leaves it out (and says so), and nothing about it is sent. The other bookings of each row are decided as before. */
async function repeated_across_rows(browser, base) {
  const S0 = require('./r58_workflow.js').helpers;
  const a = [S0.summaryEntry(8230, S0.rej('Synthetic Defect A')), S0.summaryEntry(8231, S0.rej('Synthetic Defect A'))];
  const b = [S0.summaryEntry(8230, S0.rej('Synthetic Defect B')), S0.summaryEntry(8232, S0.rej('Synthetic Defect B'))];
  b[0].submissionId = b[0].submissionId.toUpperCase();
  const st = Q.newState({ summary: () => Q.twoRows(a, b) });
  const { context, page } = await Q.regPage(browser, base, st, { user: 43 });
  try {
    for (const [defect, other] of [['Synthetic Defect A', '8231'], ['Synthetic Defect B', '8232']]) {
      await Q.rowOpen(page, defect).click();
      const cards = page.locator('tr.drill li.entry');
      await cards.nth(1).waitFor({ timeout: 5000 });
      assert.equal(await cards.count(), 2, defect);
      assert.match(await cards.first().innerText(), MISSING, defect + ': the repeated booking says so');
      const live = await cards.first().getByRole('button').evaluateAll(bs => bs.filter(x => !x.disabled).map(x => x.textContent.trim()));
      assert.ok(live.every(t => ['Refresh', 'History'].includes(t)), defect + ': no decision on the repeated booking (' + live.join(', ') + ')');
      await page.locator('tr.drill .groupbar').filter({ hasText: /1 booking in this row could not be shown in full and is not included/ }).waitFor({ timeout: 3000 });
      if (defect.endsWith('A')) { await page.locator('tr.drill').evaluate(n => n.scrollIntoView({ block: 'start' })); await shot(page, 'repeated_across_rows'); }
      // the row's group holds only the other booking
      await page.getByRole('button', { name: 'Approve this booking', exact: true }).click();
      await page.locator('#dlgCancel').waitFor({ timeout: 3000 });
      const dlg = await page.locator('#dlg').innerText();
      assert.ok(dlg.includes('…' + other) && !dlg.includes('…8230'), defect + ': the group holds only ' + other);
      await page.locator('#dlgCancel').click();
      // a forced press of the repeated booking's own Approve is refused
      const own = cards.first().getByRole('button', { name: 'Approve', exact: true });
      if (await own.count()) {
        await own.evaluate(x => { document.getElementById('toast').hidden = true; x.disabled = false; x.click(); });
        await page.locator('#toast').filter({ hasText: MISSING }).waitFor({ timeout: 3000 });
      }
      console.log(`  r82 M1 ${defect}: booking …8230 repeated across rows: no decision, group holds only …${other}`);
      await Q.rowOpen(page, defect).count() && await page.getByRole('row', { name: new RegExp(defect) }).getByRole('button', { name: 'Close' }).click();
    }
    assert.equal(await page.locator('#dlg[open]').count(), 0);
    assert.deepEqual(st.groups, []);
    assert.deepEqual(st.singles, []);
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** Astra R82 L1: a quantity put right without an input event (a script or an assistive tool sets the value) is judged afresh at Save
 *  and at Save and book the next; another check's custom error is still kept. */
async function l1_programmatic_value(browser, base) {
  const st = { errors: [] };
  const station = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Transfer'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
  const { context, page } = await H.makerPage(browser, base, st, { stations: [station], submit: () => null });
  try {
    const form = page.locator('#app form');
    const posts = () => st.posts.filter(p => p.path.endsWith('/submissions')).length;
    await page.locator('.actions button').filter({ hasText: 'Transfer / return' }).first().click(); await page.waitForSelector('form h2');
    let sent = 0;
    for (const how of ['Save and book the next', 'Save']) {
      await form.locator('select[name=toLocation]').selectOption('PT');
      const q = form.locator('input[name=quantity]');
      const press = () => how === 'Save' ? form.locator('button[type=submit]').click() : form.getByRole('button', { name: how, exact: true }).click();
      await q.fill('1.5'); await press(); await page.waitForTimeout(300);
      assert.equal(await q.evaluate(n => n.validationMessage), 'Enter a whole number.', how + ': the tablet\'s sentence');
      assert.equal(posts(), sent, how + ': nothing sent for 1.5');
      await q.evaluate(n => { n.value = '3'; });   // no input or change event
      await press();
      await until(page, () => posts() === sent + 1, how + ': 3 is sent after a value set without an input event');
      sent++;
      console.log(`  r82 L1 ${how}: 1.5 refused, then 3 set without an input event is sent`);
      if (how !== 'Save') await page.waitForSelector('form h2');
    }
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** Astra R82 M1 (paging): one booking ID and version on two pages of one row (quantity 1 on the first page, 9 on the second). The
 *  later copy is kept, so both are repeated: the copy chosen on the first page cannot be confirmed once the second page shows the
 *  other, neither copy can be chosen or decided, and nothing is sent. The row's other booking is decided as before. */
async function repeated_across_pages(browser, base) {
  const one = rowEntry(1, 'Submitted', 1, { payload: cram({ quantity: 1 }), quantity: 1 });
  const nine = rowEntry(1, 'Submitted', 1, { payload: cram({ quantity: 9 }), quantity: 9 });
  const list = () => [one, nine, rowEntry(2, 'Submitted', 1, { payload: cram() })];
  const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, list, { per: 1, extra: { kind: 'Rejection' } });
  try {
    const sent = [];
    await page.route('**/submissions/*/decision', route => { sent.push(route.request().url()); return route.abort(); });
    await openRow(page);
    const id = one.submissionId;
    // the first copy alone: chosen, as Astra did
    await page.locator(`[id="sel-${id}"]`).check();
    await page.locator('#selConfirm').waitFor({ timeout: 3000 });
    for (let n = 0; n < 2; n++) { await page.locator('#rowMore').click(); await page.locator('#rowDrill li.entry').nth(n + 1).waitFor({ timeout: 5000 }); }
    const cards = page.locator('#rowDrill li.entry');
    assert.equal(await cards.count(), 3, 'the later copy is kept on screen');
    for (let i = 0; i < 2; i++) {
      assert.match(await cards.nth(i).innerText(), MISSING, 'copy ' + (i + 1) + ' says it could not be shown in full');
      assert.ok(await cards.nth(i).getByRole('button', { name: 'Correct Entry', exact: true }).isDisabled(), 'copy ' + (i + 1) + ': no Correct Entry');
    }
    assert.equal(await page.locator(`[id="sel-${id}"]`).count(), 1, 'only the copy already chosen keeps its box (to take it out)');
    const confirm = page.locator('#selConfirm');
    assert.ok(await confirm.isDisabled(), 'the chosen copy cannot be confirmed');
    // R82 follow-up M2: said by its reason, beside its own Take out (R82 said it as "could not be shown in full")
    await page.locator('#rowDrill ul.stale').getByText(/listed more than once in this row, so it cannot be decided until the whole row is read again/).waitFor({ timeout: 3000 });
    await confirm.evaluate(b => { b.disabled = false; b.click(); });
    await page.waitForTimeout(500);
    assert.equal(st.groups.length, 0, 'no group is sent for the repeated booking');
    // the other booking of the row is still chosen and decided as before
    await page.locator(`[id="sel-${id}"]`).click();
    await until(page, async () => await page.locator(`[id="sel-${id}"]`).count() === 0, 'taken out, the repeated booking has no box');
    await page.getByRole('button', { name: /^Select all 1 you can decide$/ }).click();
    assert.ok(await page.locator('#selConfirm').isEnabled(), 'the other booking can be confirmed');
    assert.deepEqual(sent, []);
    assert.deepEqual(st.errors, []);
    console.log('  r82 M1 paging: booking …0001 v1 on pages 1 (quantity 1) and 2 (quantity 9): both held, nothing sent; …0002 selectable');
  } finally { await context.close(); }
}

/** Astra R82 M1 (refresh): a repeated booking ID is the last one shown, then Refresh. R76-7cb0375 kept the ID of the last booking
 *  shown as how far to read again; page 1 already holds that ID, so only page 1 was read again, the later copy was gone, nothing
 *  was marked and Correct Entry sent Verify for the first copy. bba52a9 counted the bookings shown, but took a `through` answer
 *  that merely CONTAINED the ID as the whole re-read: a server that ignores `through` answers page 1, so with pages [A, B] and [A]
 *  the second A was lost again (Astra's fourth R82 finding). Now only an answer longer than page 1 counts as the server knowing
 *  `through`. Two layouts, each on a server that knows `through` (it answers up to the FIRST booking with that ID) and on one that
 *  ignores it (it answers page 1):
 *    one per page: pages [A] [A] [B], two shown (A, A);
 *    two per page: pages [A, B] [A], three shown (A, B, A); B stays decidable. */
async function repeated_after_refresh(browser, base) {
  const one = rowEntry(1, 'Submitted', 1, { payload: cram({ quantity: 1 }), quantity: 1 });
  const nine = rowEntry(1, 'Submitted', 1, { payload: cram({ quantity: 9 }), quantity: 9 });
  const other = rowEntry(2, 'Submitted', 1, { payload: cram() });
  const layouts = [
    { name: 'one per page, pages [A] [A] [B]', per: 1, list: [one, nine, other], shown: 2, held: [0, 1], free: [] },
    { name: 'two per page, pages [A, B] [A]', per: 2, list: [one, other, nine], shown: 3, held: [0, 2], free: [1] },
  ];
  for (const lay of layouts) for (const through of [true, false]) {
    const how = `${lay.name}, server ${through ? 'with' : 'without'} through`;
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => lay.list, { per: lay.per, extra: { kind: 'Rejection' }, through });
    try {
      const sent = [];
      await page.route('**/submissions/*/decision', route => { sent.push(route.request().url()); return route.abort(); });
      await openRow(page);
      const id = one.submissionId, cards = page.locator('#rowDrill li.entry');
      await page.locator('#rowMore').click();
      await cards.nth(lay.shown - 1).waitFor({ timeout: 5000 });
      const held = async when => {
        assert.equal(await cards.count(), lay.shown, how + ', ' + when + ': every booking shown, the repeated one last');
        for (const i of lay.held) {
          assert.match(await cards.nth(i).innerText(), MISSING, how + ', ' + when + ': card ' + (i + 1) + ' (a copy) says it could not be shown in full');
          assert.ok(await cards.nth(i).getByRole('button', { name: 'Correct Entry', exact: true }).isDisabled(), how + ', ' + when + ': card ' + (i + 1) + ': no Correct Entry');
        }
        for (const i of lay.free) {
          assert.doesNotMatch(await cards.nth(i).innerText(), MISSING, how + ', ' + when + ': card ' + (i + 1) + ' (another booking) is shown in full');
          assert.ok(await cards.nth(i).getByRole('button', { name: 'Correct Entry', exact: true }).isEnabled(), how + ', ' + when + ': card ' + (i + 1) + ' can still be decided');
        }
        assert.equal(await page.locator(`[id="sel-${id}"]`).count(), 0, how + ', ' + when + ': no box for the repeated booking');
      };
      await held('before Refresh');
      // the screen's Refresh (each held card has its own Refresh beside its note, too)
      const n0 = st.reads.length;
      await page.locator('button:not(#rowDrill button)', { hasText: /^Refresh$/ }).click();
      await until(page, () => st.reads.length > n0, how + ': read again');
      const last = lay.held[lay.held.length - 1];
      await until(page, async () => (await cards.count()) === lay.shown && MISSING.test(await cards.nth(last).innerText()), how + ': read again as far as it was shown');
      await page.waitForTimeout(300);
      await held('after Refresh');
      // forced, the held button still decides nothing
      await cards.nth(lay.held[0]).getByRole('button', { name: 'Correct Entry', exact: true }).evaluate(b => { b.disabled = false; b.click(); });
      await page.waitForTimeout(500);
      assert.deepEqual(sent, [], how + ': no decision is sent for the repeated booking');
      assert.equal(st.groups.length, 0, how + ': no group is sent');
      assert.deepEqual(st.errors, []);
      const reads = st.reads.slice(n0).filter(s => s.includes('rowKey='));
      console.log(`  r82 M1 refresh (${how}): Refresh read the row again as far as shown (${reads.filter(s => s.includes('through=')).length} through, ${reads.filter(s => s.includes('after=')).length} page by page); both copies held, nothing sent`);
    } finally { await context.close(); }
  }
}

/** Astra R82 M1 (queue boundary): the HOD queue and the rework queue ask for one booking more than a page (101) to know whether more
 *  are waiting. Booking 101 repeats booking 1 (another quantity): R82 cut the page to 100 BEFORE looking for repeats, so booking 1
 *  looked single and Approve / Rework PASS were sent. Now the whole answer is checked first: card 1 has only Refresh, nothing is
 *  sent, and another card keeps its decision. */
async function queue_boundary(browser, base) {
  {
    const queue = Array.from({ length: 100 }, (_, i) => Q.hodFixed(8300 + i));
    const again = JSON.parse(JSON.stringify(queue[0]));
    again.submission.versions[1].payload = { ...again.submission.versions[1].payload, quantity: 9 };
    queue.push(again);
    const st = Q.newState({ summary: () => Q.twoRows([], []), list: Q.hodQueue(queue) });
    const { context, page } = await Q.regPage(browser, base, st, { user: 44 });
    try {
      const cards = Q.hodSection(page).locator('li.entry');
      await cards.nth(99).waitFor({ timeout: 8000 });
      assert.equal(await cards.count(), 100, 'HOD queue: one page of 100 cards');
      assert.match(await cards.first().innerText(), MISSING, 'HOD queue: booking 1, repeated as booking 101, says it could not be shown in full');
      assert.deepEqual(await cards.first().getByRole('button').allInnerTexts(), ['Refresh'], 'HOD queue: no decision on booking 1');
      const read = st.reads.filter(r => r.includes('hodRoute=true')).pop();
      assert.equal(new URL('http://x' + read).searchParams.get('limit'), '101', 'HOD queue: one booking more than a page is asked for');
      await cards.nth(1).getByRole('button', { name: 'Approve', exact: true }).click();
      await page.locator('#dlgCancel').waitFor({ timeout: 3000 });
      await page.locator('#dlgCancel').click();
      assert.deepEqual(st.singles, [], 'HOD queue: nothing sent');
      assert.deepEqual(st.errors, []);
      console.log('  r82 M1 queue: HOD queue, booking 101 repeats booking 1: booking 1 held (Refresh only), booking 2 keeps Approve, nothing sent');
    } finally { await context.close(); }
  }
  {
    const at = i => new Date(Date.UTC(2032, 2, 2, 6, 0, 0) + i * 60000).toISOString();
    const sub = (i, ops = 1) => ({ submission: { submissionId: H.uuid(13300 + i), createdBy: 7, kind: 'Rework', stationCode: H.mc.code, shopId: 2, productionDate: H.date, shiftCode: 'S1', status: 'Approved', currentVersion: 1,
      createdAt: at(i), amendsSubmissionId: null, isReversal: false,
      versions: [{ versionNo: 1, payload: { modelId: 1, operations: ops, reworkStage: 'G3B4', bookingPoint: '3B', reworkOperation: 'WELD', defect: 'Synthetic weld fault ' + i }, submittedBy: 7, submittedAt: at(i) }],
      decisions: [{ decision: 'Verify', decidedBy: 44, decidedAt: at(i), versionNo: 1 }, { decision: 'Approve', decidedBy: 43, decidedAt: at(i), versionNo: 1 }] }, statusText: 'Approved', changesFromPrevious: [] });
    const all = Array.from({ length: 100 }, (_, i) => sub(i));
    const again = sub(0, 3); again.submission.createdAt = at(200);
    all.push(again);
    const st = Q.newState({ users: { 42: { role: 'QualityManager', name: 'Demo SI' } },
      summary: () => ({ status: 'Submitted', twoLevel: true, entries: 0, truncated: false, total: 0, before: 0, groups: [], watermark: '3000', arrivedBehind: 0 }),
      list: u => u.searchParams.get('awaitingOutcome') === 'true' ? all.slice(0, Number(u.searchParams.get('limit')) || 100) : [] });
    const { context, page } = await Q.regPage(browser, base, st, { user: 42 });
    try {
      const sec = page.locator('section', { has: page.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) });
      await sec.waitFor({ timeout: 6000 });
      const cards = sec.locator('li.entry');
      await cards.nth(99).waitFor({ timeout: 8000 });
      assert.equal(await cards.count(), 100, 'rework queue: one page of 100 cards');
      assert.match(await cards.first().innerText(), MISSING, 'rework queue: booking 1, repeated as booking 101, says it could not be shown in full');
      assert.equal(await cards.first().getByRole('button', { name: /Rework PASS|Rework FAIL/ }).count(), 0, 'rework queue: no result on booking 1');
      const read = st.reads.filter(r => r.includes('awaitingOutcome=true')).pop();
      assert.equal(new URL('http://x' + read).searchParams.get('limit'), '101', 'rework queue: one booking more than a page is asked for');
      await shot(page, 'queue_boundary_rework');
      await cards.nth(1).getByRole('button', { name: 'Rework PASS', exact: true }).click();
      await page.locator('#dlgCancel').waitFor({ timeout: 3000 });
      await page.locator('#dlgCancel').click();
      assert.deepEqual(st.singles, [], 'rework queue: nothing sent');
      assert.deepEqual(st.errors, []);
      console.log('  r82 M1 queue: rework queue, booking 101 repeats booking 1: no PASS/FAIL on booking 1, booking 2 keeps them, nothing sent');
    } finally { await context.close(); }
  }
}

/** Astra R82 M2 (capped Refresh): a row of 53 bookings, one per page; the booking on page 1 is repeated on page 52. Shown as far as
 *  page 52, both copies are held. Refresh reads again only 51 pages (the bound): R82 then forgot the repeat and let Correct Entry
 *  send Verify for booking 1. The repeat found is kept until a read that covers it again; the 51-page bound and its note stay.
 *  On a server with and without `through`. */
async function capped_refresh(browser, base) {
  const first = rowEntry(1, 'Submitted', 1, { payload: cram({ quantity: 1 }), quantity: 1 });
  const again = rowEntry(1, 'Submitted', 1, { payload: cram({ quantity: 9 }), quantity: 9 });
  const list = [first, ...Array.from({ length: 50 }, (_, i) => rowEntry(2 + i, 'Submitted', 1, { payload: cram() })), again, rowEntry(53, 'Submitted', 1, { payload: cram() })];
  assert.equal(list.length, 53); assert.equal(list[51], again);
  for (const through of [true, false]) {
    const how = `server ${through ? 'with' : 'without'} through`;
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => list, { per: 1, extra: { kind: 'Rejection' }, through });
    try {
      const sent = [];
      await page.route('**/submissions/*/decision', route => { sent.push(route.request().url()); return route.abort(); });
      await openRow(page);
      const cards = page.locator('#rowDrill li.entry');
      for (let n = 1; n < 52; n++) { await page.locator('#rowMore').click(); await cards.nth(n).waitFor({ timeout: 5000 }); }
      assert.equal(await cards.count(), 52, how + ': shown as far as page 52');
      const correct = i => cards.nth(i).getByRole('button', { name: 'Correct Entry', exact: true });
      assert.match(await cards.first().innerText(), MISSING, how + ': before Refresh, booking 1 is held');
      assert.ok(await correct(0).isDisabled(), how + ': before Refresh, no Correct Entry on booking 1');
      const n0 = st.reads.length;
      await page.locator('button:not(#rowDrill button)', { hasText: /^Refresh$/ }).click();
      await until(page, () => st.reads.length > n0, how + ': read again');
      await page.locator('#rowDrill p.note[role=status]').filter({ hasText: /Before Refresh this row was shown further than the 51 bookings read again now/ }).waitFor({ timeout: 8000 });
      await until(page, async () => (await cards.count()) === 51, how + ': 51 pages read again (the bound)');
      assert.match(await cards.first().innerText(), MISSING, how + ': after the capped Refresh, booking 1 is still held');
      assert.ok(await correct(0).isDisabled(), how + ': after the capped Refresh, no Correct Entry on booking 1');
      assert.equal(await page.locator(`[id="sel-${first.submissionId}"]`).count(), 0, how + ': no box for booking 1');
      assert.ok(await correct(1).isEnabled(), how + ': booking 2 can still be decided');
      if (through) { await cards.first().evaluate(n => n.scrollIntoView({ block: 'center' })); await shot(page, 'capped_refresh_held'); }
      await correct(0).evaluate(b => { b.disabled = false; b.click(); });
      await page.waitForTimeout(500);
      assert.deepEqual(sent, [], how + ': no Verify is sent for booking 1');
      assert.equal(st.groups.length, 0, how + ': no group is sent');
      // shown on to page 52 again, the repeat is seen afresh; still held
      await page.locator('#rowMore').click(); await cards.nth(51).waitFor({ timeout: 5000 });
      assert.match(await cards.nth(51).innerText(), MISSING, how + ': page 52 shown again, its copy is held');
      assert.match(await cards.first().innerText(), MISSING, how + ': page 52 shown again, booking 1 is held');
      assert.deepEqual(st.errors, []);
      console.log(`  r82 M2 capped Refresh (${how}): 52 pages shown, Refresh read 51; booking 1 still held, nothing sent; booking 2 decidable`);
    } finally { await context.close(); }
  }
  // a row read whole again (no further page) clears a repeat it no longer holds
  let rows = [first, rowEntry(2, 'Submitted', 1, { payload: cram() }), again];
  const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => rows, { per: 1, extra: { kind: 'Rejection' } });
  try {
    await openRow(page);
    const cards = page.locator('#rowDrill li.entry');
    for (let n = 1; n < 3; n++) { await page.locator('#rowMore').click(); await cards.nth(n).waitFor({ timeout: 5000 }); }
    assert.match(await cards.first().innerText(), MISSING, 'whole row: booking 1 held while repeated');
    rows = [first, rowEntry(2, 'Submitted', 1, { payload: cram() })];   // the server no longer repeats it
    const n0 = st.reads.length;
    await page.locator('button:not(#rowDrill button)', { hasText: /^Refresh$/ }).click();
    await until(page, () => st.reads.length > n0, 'whole row: read again');
    await until(page, async () => (await cards.count()) === 2 && !MISSING.test(await cards.first().innerText()), 'whole row read again: booking 1 shown in full');
    assert.ok(await cards.first().getByRole('button', { name: 'Correct Entry', exact: true }).isEnabled(), 'whole row read again: booking 1 can be decided');
    assert.deepEqual(st.errors, []);
    console.log('  r82 M2 whole row read again without the copy: booking 1 is decidable again');
  } finally { await context.close(); }
}

/** Astra R82 M3 (operator): the operator's own screens. (a) Booking A listed twice (quantity 1 and 9) beside a valid booking of 2:
 *  the machine board counts 2, not 12, and the board and the summary say the two copies are left out. (b) A booking with no current-
 *  version record leaves the screen drawn (R82 threw on machineId: a blank screen). (c) "Show more returned bookings" bringing a
 *  booking the first page showed keeps both copies, and neither can be corrected. */
async function operator_summaries(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const booked = (n, payload, x = {}) => ({ submission: { submissionId: H0.uuid(n), createdBy: 7, kind: 'Rejection', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1',
    status: 'Submitted', currentVersion: 1, createdAt: `${H0.date}T07:${String(10 + (n % 40)).padStart(2, '0')}:00Z`, versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${H0.date}T07:10:00Z` }], decisions: [], ...x },
    statusText: 'Pending For Verification', changesFromPrevious: [] });
  const count = { submission: { ...booked(8340, { machineId: 1, modelId: 1, produced: 50, noRejectsConfirmed: false }).submission, kind: 'Production' }, statusText: 'Pending For Verification', changesFromPrevious: [] };
  const a1 = booked(8341, { ...H0.mcReject, quantity: 1 }), a9 = booked(8341, { ...H0.mcReject, quantity: 9 }), b2 = booked(8342, { ...H0.mcReject, quantity: 2 });
  const machineRejects = async page => (await page.locator('section[aria-labelledby=boardTitle] tbody tr').first().locator('td').nth(1).innerText()).trim();
  {
    const st = { errors: [] };
    const { context, page } = await H0.makerPage(browser, base, st, { shiftList: [count, a1, a9, b2] });
    try {
      const board = page.locator('section[aria-labelledby=boardTitle]');
      await board.waitFor({ timeout: 6000 });
      await until(page, async () => /2 entries could not be shown in full/.test(await board.innerText()), 'the board says both copies are left out');
      assert.equal(await machineRejects(page), '2', 'the machine board counts only the valid booking (2), not 12');
      const summary = page.locator('section[aria-labelledby=msTitle]');
      assert.match(await summary.innerText(), /2 entries could not be shown in full and are not counted\./);
      assert.doesNotMatch(await summary.innerText(), /\b1[02]\b/, 'the summary has no 10 or 12 from the repeated booking');
      const held = page.locator('li.entry').filter({ hasText: MISSING });
      assert.equal(await held.count(), 2, 'both copies are listed as not shown in full');
      assert.equal(await held.getByRole('button', { name: /Correct|Amend|Send/ }).count(), 0, 'no action on either copy');
      await shot(page, 'operator_repeated');
      assert.deepEqual(st.errors, []);
      console.log('  r82 M3 operator: booking listed twice (1 and 9) beside 2: board and summary count 2, both copies said left out, no action on either copy');
    } finally { await context.close(); }
  }
  {
    const st = { errors: [] };
    const broken = booked(8343, { ...H0.mcReject, quantity: 5 }); broken.submission.currentVersion = 2;   // no record of version 2
    const { context, page } = await H0.makerPage(browser, base, st, { shiftList: [count, broken, b2] });
    try {
      const board = page.locator('section[aria-labelledby=boardTitle]');
      await board.waitFor({ timeout: 6000 });
      await until(page, async () => /1 entry could not be shown in full/.test(await board.innerText()), 'the board says one booking is left out');
      assert.equal(await machineRejects(page), '2', 'the board counts the readable booking only');
      await page.locator('li.entry').filter({ hasText: MISSING }).first().waitFor({ timeout: 3000 });
      assert.ok((await page.locator('#app').innerText()).trim().length > 0, 'the screen is drawn');
      assert.deepEqual(st.errors, [], 'no page error (R82 threw on machineId)');
      console.log('  r82 M3 operator: booking with no current-version record: screen drawn, said not shown in full, not counted');
    } finally { await context.close(); }
  }
  {
    const st = { errors: [] };
    const ret = (n, q) => H0.returnedView(n, H0.mc, H0.earlier, 'S2', { ...H0.mcReject, quantity: q }, 'WrongQuantity');
    const many = Array.from({ length: 200 }, (_, i) => ret(8400 + i, 4));
    const later = ret(8400, 9); later.submission.createdAt = `${H0.earlier}T09:10:00Z`;   // booking 1 of page 1, again on page 2
    const { context, page } = await H0.makerPage(browser, base, st, { open: null, returned: u => u.searchParams.get('afterId') ? [later] : many });
    try {
      await page.getByRole('heading', { name: 'Returned to me (200+)' }).waitFor({ timeout: process.env.QR_SLOW_BATCH === '1' ? 20000 : 8000 });
      const sec = page.locator('section[aria-labelledby=retTitle]');
      assert.equal(await sec.locator('li.entry').filter({ hasText: MISSING }).count(), 0, 'page 1 alone: nothing repeated');
      await page.getByRole('button', { name: 'Show more returned bookings' }).click();
      await page.getByRole('heading', { name: 'Returned to me (201)' }).waitFor({ timeout: process.env.QR_SLOW_BATCH === '1' ? 20000 : 5000 });
      const held = sec.locator('li.entry').filter({ hasText: MISSING });
      assert.equal(await held.count(), 2, 'both copies are kept and said as not shown in full');
      assert.equal(await held.getByRole('button').count(), 0, 'neither copy can be corrected');
      assert.deepEqual(st.errors, []);
      console.log('  r82 M3 operator: "Show more returned bookings" repeating a booking: both copies kept (201), neither can be corrected');
    } finally { await context.close(); }
  }
}

/** Astra R82 M4: the text fields are sent as they are on screen at Save. A wheel number (and the casting date and remarks) put in
 *  without an input event (a script, an assistive tool, autofill) was sent stale: SYN-W-0002 shown, SYN-W-0001 sent. */
async function m4_text_at_save(browser, base) {
  const st = { errors: [] };
  const station = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['LeakTest'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
  const { context, page } = await H.makerPage(browser, base, st, { stations: [station], submit: () => null });
  try {
    const form = page.locator('#app form');
    await page.locator('.actions button').filter({ hasText: 'Leak test' }).first().click(); await page.waitForSelector('form input[name=wheelId]');
    await form.locator('input[name=machineId]').first().check();
    await form.locator('input[name=wheelId]').fill('SYN-W-0001');
    await form.locator('input[name=castingDate]').fill(H.earlier);
    await form.getByLabel('Fail', { exact: true }).check();
    // put right without an input or change event
    await form.locator('input[name=wheelId]').evaluate(n => { n.value = 'SYN-W-0002'; });
    await form.locator('input[name=castingDate]').evaluate(n => { n.value = '2032-02-28'; });
    const hasRemarks = await form.locator('[name=remarks]').count();
    if (hasRemarks) await form.locator('[name=remarks]').evaluate(n => { n.value = 'SYN remark set without an event'; });
    assert.equal(await form.locator('input[name=wheelId]').inputValue(), 'SYN-W-0002', 'the screen shows SYN-W-0002');
    await form.locator('button[type=submit]').click();
    await until(page, () => st.posts.some(p => p.path.endsWith('/submissions')), 'the leak test is sent');
    const body = st.posts.find(p => p.path.endsWith('/submissions')).body;
    assert.equal(body.payload.wheelId, 'SYN-W-0002', 'the wheel number on screen is the one sent');
    assert.equal(body.payload.castingDate, '2032-02-28', 'the casting date on screen is the one sent');
    if (hasRemarks) assert.equal(body.payload.remarks, 'SYN remark set without an event', 'the remarks on screen are sent');
    assert.deepEqual(st.errors, []);
    console.log(`  r82 M4: shown SYN-W-0002 (set without an input event), sent ${body.payload.wheelId}; casting date ${body.payload.castingDate}`);
  } finally { await context.close(); }
}

/** Astra R82 (Hindi): the server's booking-point sentences name the stage and category in the tablet's Hindi labels, never the
 *  English codes ("PO पर 8 Dec को मिला Casting रिजेक्ट" left both in English). */
async function hindi_composed_labels(browser, base) {
  const context = await browser.newContext(H.ctxOpts());
  try {
    const page = await context.newPage();
    await page.addInitScript(() => localStorage.setItem('qr.register.lang', 'hi'));
    await page.goto(base + '/register/');
    await page.waitForFunction(() => typeof I18N === 'object' && I18N.locale && I18N.locale() === 'hi', null, { timeout: 8000 }).catch(() => {});
    const cases = [
      ['A Casting reject found at PO on 8 Dec (1 wheels) has no booking point in the configured table.', ['पोस्ट ऑपरेशंस', 'कास्टिंग डिफ़ेक्ट'], /\bPO\b|\bCasting\b/],
      ['A CRAM reject at PT is booked at booking point 3B, not 3A.', ['प्री-ट्रीटमेंट', '(CRAM)'], /\bPT\b|^CRAM|\sCRAM\s/],
      ['Choose the defect from the MC MR list.', ['मशीनिंग'], /\bMC\b/],
      ['Setting is not booked at PO.', ['मशीन सेटिंग', 'पोस्ट ऑपरेशंस'], /\bSetting\b|\bPO\b/],
      ['At this station rejects are found at PT; choose a PT defect.', ['प्री-ट्रीटमेंट'], /\bPT\b/],
    ];
    for (const [en, want, codes] of cases) {
      const text = await page.evaluate(x => I18N.tr(x), en);
      for (const w of want) assert.ok(text.includes(w), `${en} → ${text}: has ${w}`);
      assert.doesNotMatch(text, codes, `${en} → ${text}: no English stage or category code`);
      console.log(`  r82 Hindi: ${text}`);
    }
  } finally { await context.close(); }
}

/** Astra R82 follow-up M1: Save sends what the form shows, read from every control before anything is redrawn. Each value below is
 *  changed WITHOUT its input or change event (a script, an assistive tool): a leak-test result both ways, a transfer destination, a
 *  production count put to 0 with its remarks, a ticked box, and a model (a choice others depend on: held, nothing sent, Save again). */
async function form_at_save(browser, base) {
  const station = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Production', 'LeakTest', 'Transfer'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
  const open = async (label, run) => {
    const st = { errors: [] };
    const { context, page } = await H.makerPage(browser, base, st, { stations: [station], submit: () => null });
    try {
      const form = page.locator('#app form');
      await page.locator('.actions button').filter({ hasText: label }).first().click();
      await form.locator('button[type=submit]').waitFor({ timeout: 6000 });
      const sent = () => st.posts.filter(p => p.path.endsWith('/submissions')).map(p => p.body);
      await run(page, form, sent);
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  };
  const silently = (loc, fn, arg) => loc.evaluate(fn, arg);
  for (const [shown, chosen] of [['Pass', 'Fail'], ['Fail', 'Pass']]) {
    await open('Leak test', async (page, form, sent) => {
      await form.locator('input[name=machineId]').first().check();
      await form.locator('input[name=wheelId]').fill('SYN-W-0003');
      await form.locator('input[name=castingDate]').fill(H.earlier);
      await form.getByLabel(chosen, { exact: true }).check();
      await silently(form.locator(`input[name=leakResult][value=${shown}]`), n => { n.checked = true; });
      assert.ok(await form.locator(`input[name=leakResult][value=${shown}]`).isChecked(), `the screen shows ${shown}`);
      await form.locator('button[type=submit]').click();
      await until(page, () => sent().length === 1, 'the leak test is sent');
      assert.equal(sent()[0].payload.leakResult, shown, `shown ${shown} (chosen ${chosen} with its event): ${shown} is sent`);
      console.log(`  r82 follow-up M1: leak-test result chosen ${chosen}, shown ${shown} (set without an event): sent ${sent()[0].payload.leakResult}`);
    });
  }
  await open('Transfer / return', async (page, form, sent) => {
    await form.locator('select[name=toLocation]').selectOption('PT');
    await form.locator('input[name=quantity]').fill('3');
    await silently(form.locator('select[name=toLocation]'), n => { n.value = 'FI'; });
    await form.locator('button[type=submit]').click();
    await until(page, () => sent().length === 1, 'the transfer is sent');
    assert.equal(sent()[0].payload.toLocation, 'FI', 'the destination shown (FI) is sent, not PT');
    console.log(`  r82 follow-up M1: transfer destination chosen PT, shown FI (set without an event): sent ${sent()[0].payload.toLocation}`);
  });
  await open('Production count', async (page, form, sent) => {
    await form.locator('input[name=machineId]').first().check();
    await form.locator('input[name=produced]').fill('50');
    await form.locator('select[name=modelId]').selectOption({ label: 'SYN-MODEL-A' });
    await form.locator('textarea[name=remarks]').fill('SYN original');
    await silently(form.locator('input[name=produced]'), n => { n.value = '0'; });
    await silently(form.locator('textarea[name=remarks]'), n => { n.value = 'SYN visible'; });
    await form.locator('button[type=submit]').click();
    await until(page, () => sent().length === 1, 'the count is sent');
    assert.equal(sent()[0].payload.produced, 0, 'the count shown (0) is sent');
    assert.equal(sent()[0].payload.remarks, 'SYN visible', 'the remarks shown are sent, not those of the last input event');
    console.log(`  r82 follow-up M1: count 50 → 0 and remarks set without events: sent produced ${sent()[0].payload.produced}, remarks "${sent()[0].payload.remarks}"`);
  });
  await open('Production count', async (page, form, sent) => {
    await form.locator('input[name=machineId]').first().check();
    await form.locator('input[name=produced]').fill('40');
    await form.locator('select[name=modelId]').selectOption({ label: 'SYN-MODEL-A' });
    await silently(form.locator('input[name=noRejects]'), n => { n.checked = true; });
    await form.locator('button[type=submit]').click();
    await until(page, () => sent().length === 1, 'the count is sent');
    assert.equal(sent()[0].payload.noRejectsConfirmed, true, 'the ticked box shown is sent');
    console.log('  r82 follow-up M1: "No rejects" ticked without an event: sent noRejectsConfirmed true');
  });
  await open('Production count', async (page, form, sent) => {
    await form.locator('input[name=machineId]').first().check();
    await form.locator('input[name=produced]').fill('40');
    await form.locator('select[name=modelId]').selectOption({ label: 'SYN-MODEL-A' });
    await silently(form.locator('select[name=modelId]'), n => { n.value = '2'; });
    await form.locator('button[type=submit]').click();
    await form.locator('p.error').filter({ hasText: /A choice on this form changed without being recorded, so nothing was saved/ }).waitFor({ timeout: 4000 });
    await page.waitForTimeout(300);
    assert.equal(sent().length, 0, 'nothing is sent while a choice others depend on changed without its event');
    assert.equal(await form.locator('select[name=modelId]').inputValue(), '2', 'the form shows the model that was on screen');
    assert.equal(await form.locator('input[name=produced]').inputValue(), '40', 'the other values are kept');
    await shot(page, 'form_choice_moved');
    await form.locator('button[type=submit]').click();
    await until(page, () => sent().length === 1, 'sent at the second Save');
    assert.equal(sent()[0].payload.modelId, 2, 'the model shown is sent at the second Save');
    console.log('  r82 follow-up M1: model changed without an event: held with a note, nothing sent; second Save sends model 2');
  });
}

/** Astra R82 follow-up M2: the chosen booking is on page 52 and its copy on page 53. Confirm is off. A Refresh capped at 51 pages
 *  leaves both copies beyond the cards shown: the choice is still held (judged by the remembered repeat, not by the lookup), Confirm
 *  stays off, and a forced Confirm sends no group. Run on a server with and without `through`. */
async function hidden_repeat_member(browser, base) {
  const x = rowEntry(52, 'Submitted', 1, { payload: cram({ quantity: 1 }), quantity: 1 });
  const copy = rowEntry(52, 'Submitted', 1, { payload: cram({ quantity: 9 }), quantity: 9 });
  const list = [...Array.from({ length: 51 }, (_, i) => rowEntry(1 + i, 'Submitted', 1, { payload: cram() })), x, copy];
  assert.equal(list.length, 53);
  for (const through of [true, false]) {
    const how = `server ${through ? 'with' : 'without'} through`;
    // the lookup answers the chosen ID once (as a server keyed by ID does), so the choice is judged by it alone after the Refresh
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => list, { per: 1, extra: { kind: 'Rejection' }, through, resolve: found => found.slice(0, 1) });
    try {
      await openRow(page);
      const cards = page.locator('#rowDrill li.entry');
      for (let n = 1; n < 52; n++) { await page.locator('#rowMore').click(); await cards.nth(n).waitFor({ timeout: 5000 }); }
      await choose(page, 52);
      const confirm = page.locator('#selConfirm');
      await confirm.waitFor({ timeout: 4000 });
      assert.ok(await confirm.isEnabled(), how + ': chosen on page 52 (its copy not yet shown): Confirm is on');
      await page.locator('#rowMore').click(); await cards.nth(52).waitFor({ timeout: 5000 });
      assert.match(await cards.nth(52).innerText(), MISSING, how + ': page 53 shows the copy, held');
      assert.ok(await confirm.isDisabled(), how + ': with the copy shown, Confirm is off');
      const n0 = st.reads.length;
      await page.locator('button:not(#rowDrill button)', { hasText: /^Refresh$/ }).click();
      await until(page, () => st.reads.length > n0, how + ': read again');
      await until(page, async () => (await cards.count()) === 51, how + ': 51 pages read again (the bound)');
      await page.waitForTimeout(1000);   // the chosen booking's lookup is answered
      assert.ok(await confirm.isDisabled(), how + ': after the capped Refresh (both copies beyond the cards shown), Confirm stays off');
      await page.locator('#rowDrill').getByText(/listed more than once in this row, so it cannot be decided until the whole row is read again/).waitFor({ timeout: 6000 });
      if (through) { await page.locator('#selStatus').evaluate(n => n.scrollIntoView({ block: 'start' })); await shot(page, 'hidden_repeat_member'); }
      await confirm.evaluate(b => { b.disabled = false; b.click(); });
      await page.locator('#selResult').filter({ hasText: /Nothing was sent: a booking you chose is listed more than once in this row/ }).waitFor({ timeout: 4000 });
      assert.equal(await page.locator('#dlg[open]').count(), 0, how + ': no confirmation is asked');
      assert.equal(st.groups.length, 0, how + ': no group is sent');
      assert.deepEqual(st.errors, []);
      console.log(`  r82 follow-up M2 (${how}): chosen on page 52, copy on page 53, capped Refresh: held, Confirm off, forced Confirm sends nothing`);
    } finally { await context.close(); }
  }
}

/** Astra R82 follow-up M3 (one level): the one-level list is marked before it is filtered by status. One ID answered as Submitted and
 *  as Returned beside another booking: the Submitted copy is held (no Ratify & approve), the other booking is approved as before. */
async function one_level_status(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const sub = (n, status, x = {}) => ({ submission: { submissionId: H0.uuid(n), createdBy: 7, kind: 'Rejection', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status, currentVersion: 1,
    createdAt: `${H0.date}T07:${String(10 + (n % 40)).padStart(2, '0')}:00Z`, versions: [{ versionNo: 1, payload: { ...H0.mcReject }, submittedBy: 7, submittedAt: `${H0.date}T07:10:00Z` }], decisions: [], ...x },
    statusText: status, changesFromPrevious: [] });
  const answer = [sub(8501, 'Submitted'), sub(8501, 'Returned', { decisions: [{ decision: 'Return', decidedBy: 8, decidedAt: `${H0.date}T07:40:00Z`, versionNo: 1, reasonCode: 'WrongQuantity', note: null }] }), sub(8502, 'Submitted')];
  const st = { errors: [] }, decided = [];
  const context = await browser.newContext(H0.ctxOpts());
  const page = await context.newPage();
  page.on('pageerror', e => st.errors.push(String(e)));
  await page.addInitScript(() => sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: 42, token: 'synthetic', role: 'Supervisor', gen: '0' })));
  await page.route('**/api/register/**', async route => {
    const url = new URL(route.request().url()), p = url.pathname, method = route.request().method();
    if (p.endsWith('/context')) return route.fulfill({ json: { calendar: { productionDate: H0.date, currentShift: 'S1', shifts: [{ shiftCode: 'S1', startTime: '06:00:00' }, { shiftCode: 'S2', startTime: '18:00:00' }] }, context: {
      userId: 42, displayName: 'Synthetic QualityManager', registerRole: 'QualityManager', synthetic: true, stations: [], openShift: null, shops: [{ id: 2, code: 'MC', name: 'Machine Shop (synthetic)' }], alternates: [],
      shopMachines: [{ id: 1, shopId: 2, code: 'SYN-M1', name: 'Synthetic machine 1', stationCode: H0.mc.code, isActive: true }], people: [{ id: 42, displayName: 'Demo SI' }, { id: 7, displayName: 'Demo PE-1' }, { id: 8, displayName: 'Demo SI-2' }], approvalLevels: 1 } } });
    if (p.endsWith('/models')) return route.fulfill({ json: [{ id: 1, modelName: 'SYN-MODEL-A', isActive: true, dies: [] }] });
    if (p.endsWith('/submissions/counts')) return route.fulfill({ json: [{ shiftCode: 'S1', status: 'Submitted', count: 2 }, { shiftCode: 'S1', status: 'Returned', count: 1 }] });
    if (p.endsWith('/submissions') && method === 'GET') return route.fulfill({ json: answer });   // the same answer for each status asked
    if (p.endsWith('/decision') && method === 'POST') { decided.push({ id: p.split('/').slice(-2)[0], body: route.request().postDataJSON() }); return route.fulfill({ json: { ...answer[2].submission, status: 'Approved' } }); }
    return route.fulfill({ json: [] });
  });
  try {
    await page.goto(base + '/register/');
    const cards = page.locator('ul.list li.entry');
    await until(page, async () => (await cards.count()) >= 2, 'the review list');
    const held = cards.filter({ hasText: MISSING });
    assert.equal(await held.count(), 1, 'the Submitted copy of the repeated ID is held');
    assert.equal(await held.getByRole('button', { name: 'Ratify & approve' }).count(), 0, 'no Ratify & approve on the repeated ID');
    const ratify = page.getByRole('button', { name: 'Ratify & approve' });
    assert.equal(await ratify.count(), 1, 'the other booking keeps Ratify & approve');
    await shot(page, 'one_level_status');
    await ratify.click();
    await page.locator('#dlgOk').click();
    await until(page, () => decided.length === 1, 'the other booking is approved');
    assert.equal(decided[0].id, H0.uuid(8502), 'only the other booking is decided');
    assert.deepEqual(st.errors, []);
    console.log('  r82 follow-up M3 (one level): one ID as Submitted and Returned: held, no Ratify; the other booking approved');
  } finally { await context.close(); }
}

/** Astra R82 follow-up M3 (outbox): a booking kept on this tablet and two server copies of its ID (one matching it, one not). In
 *  either order of the answer the tablet copy is kept for reconciliation; R82 removed it when the matching copy came first. One
 *  server copy that matches still removes it, as before. */
async function outbox_ambiguous(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const id = H0.uuid(8601), payload = { ...H0.mcReject, quantity: 3 };
  const copy = (q, at) => ({ submission: { submissionId: id, createdBy: 7, kind: 'Rejection', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:${at}:00Z`, versions: [{ versionNo: 1, payload: { ...payload, quantity: q }, submittedBy: 7, submittedAt: `${H0.date}T07:${at}:00Z` }], decisions: [] }, statusText: 'Pending For Verification', changesFromPrevious: [] });
  const match = copy(3, '20'), other = copy(8, '21');
  for (const [name, shiftList, keep] of [['matching copy first', [match, other], 1], ['conflicting copy first', [other, match], 1], ['one matching copy', [match], 0]]) {
    const st = { errors: [] };
    let list = [];
    const { context, page } = await H0.makerPage(browser, base, st, { shiftList: () => list });
    try {
      await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
      await page.evaluate(([id, payload, mc, date]) => Outbox.put({ id, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, kind: 'Rejection', stationCode: mc, productionDate: date, shiftCode: 'S1',
        payload, savedAt: new Date().toISOString(), state: 'refused', attempts: 1, lastError: 'Synthetic: kept for reconciliation.' }), [id, payload, H0.mc.code, H0.date]);
      list = shiftList;
      await page.reload();
      await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
      await page.waitForTimeout(700);
      const left = await page.evaluate(() => Outbox.forOwner(Outbox.ownerKey(7)).then(x => x.length));
      assert.equal(left, keep, `${name}: ${keep} tablet record(s) left`);
      assert.deepEqual(st.errors, []);
      console.log(`  r82 follow-up M3 (outbox): ${name}: ${left} tablet record left`);
    } finally { await context.close(); }
  }
}

/** Astra R82 follow-up M4: a rejection quantity sent as the text "9" beside a valid 2: the operator's board and summary count 2 (never
 *  92) and say "1 entry could not be shown in full and is not counted." */
async function operator_numbers(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const booked = (n, payload, kind = 'Rejection') => ({ submission: { submissionId: H0.uuid(n), createdBy: 7, kind, stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1',
    status: 'Submitted', currentVersion: 1, createdAt: `${H0.date}T07:${String(10 + (n % 40)).padStart(2, '0')}:00Z`, versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${H0.date}T07:10:00Z` }], decisions: [] },
    statusText: 'Pending For Verification', changesFromPrevious: [] });
  const count = booked(8700, { machineId: 1, modelId: 1, produced: 50, noRejectsConfirmed: false }, 'Production');
  const text9 = booked(8701, { ...H0.mcReject, quantity: '9' }), b2 = booked(8702, { ...H0.mcReject, quantity: 2 });
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { shiftList: [count, text9, b2] });
  try {
    const board = page.locator('section[aria-labelledby=boardTitle]');
    await board.locator('tbody tr').first().waitFor({ timeout: 6000 });
    await page.waitForTimeout(500);
    const rejects = (await board.locator('tbody tr').first().locator('td').nth(1).innerText()).trim();
    assert.equal(rejects, '2', `the machine board counts 2, never 92 (shown: ${rejects})`);
    await until(page, async () => /1 entry could not be shown in full and is not counted\./.test(await board.innerText()), 'the board says one entry is left out');
    const summary = page.locator('section[aria-labelledby=msTitle]');
    assert.match(await summary.innerText(), /1 entry could not be shown in full and is not counted\./);
    assert.doesNotMatch(await summary.innerText(), /\b92\b|\b29\b|\b11\b/, 'no joined or added text quantity in the summary');
    assert.equal(await page.locator('li.entry').filter({ hasText: MISSING }).count(), 1, 'the entry with the text quantity is shown as not in full');
    assert.deepEqual(st.errors, []);
    console.log(`  r82 follow-up M4: quantity "9" (text) beside 2: board ${rejects}, said "1 entry could not be shown in full and is not counted."`);
  } finally { await context.close(); }
}

/** Astra R82 seventh review M1: a row [A, B, C, A, E] shown to 4 bookings holds A. The row then becomes [A, B, C, D, A, E] (its digest,
 *  as an inconsistent server sends it, unchanged) and Refresh reads 4 bookings again: A once in them, its copy on the next page. A stays
 *  held and a forced Correct Entry sends nothing (R82 took reaching the count as proof and released A). Server with and without
 *  `through`. Only the whole row read again (no further page) without the copy releases it. */
async function shifted_repeat(browser, base) {
  const e = (n, q = 1) => rowEntry(n, 'Submitted', 1, { payload: cram({ quantity: q }), quantity: q });
  const A = e(1, 1), A2 = e(1, 9), B = e(2), C = e(3), D = e(4), E = e(5);
  for (const through of [true, false]) {
    const how = `server ${through ? 'with' : 'without'} through`;
    let rows = [A, B, C, A2, E];
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => rows, { per: 1, extra: { kind: 'Rejection' }, through, digest: () => 'synthetic-digest' });
    try {
      const sent = [];
      await page.route('**/submissions/*/decision', route => { sent.push(route.request().url()); return route.abort(); });
      await openRow(page);
      const cards = page.locator('#rowDrill li.entry');
      for (let n = 1; n < 4; n++) { await page.locator('#rowMore').click(); await cards.nth(n).waitFor({ timeout: 5000 }); }
      assert.match(await cards.first().innerText(), MISSING, how + ': [A, B, C, A] shown: A held');
      rows = [A, B, C, D, A2, E];
      const n0 = st.reads.length;
      await page.locator('button:not(#rowDrill button)', { hasText: /^Refresh$/ }).click();
      await until(page, () => st.reads.length > n0, how + ': read again');
      await until(page, async () => (await cards.count()) === 4, how + ': 4 bookings read again');
      await page.waitForTimeout(600);
      const correct = cards.first().getByRole('button', { name: 'Correct Entry', exact: true });
      assert.ok(await correct.isDisabled(), how + ': after Refresh read [A, B, C, D] (copy of A on the next page), A has no Correct Entry');
      assert.match(await cards.first().innerText(), MISSING, how + ': A still held');
      if (through) { await cards.first().evaluate(n => n.scrollIntoView({ block: 'center' })); await shot(page, 'shifted_repeat'); }
      await correct.evaluate(b => { b.disabled = false; b.click(); });
      await page.waitForTimeout(500);
      assert.deepEqual(sent, [], how + ': no Verify is sent for A');
      assert.equal(st.groups.length, 0, how + ': no group is sent');
      assert.ok(await cards.nth(1).getByRole('button', { name: 'Correct Entry', exact: true }).isEnabled(), how + ': B can still be decided');
      // the whole row read again (no further page) without the copy releases A. Since the eighth review (M3) the bookings read must
      // also add up to the row's count: the row is read again by Refresh (it now counts 5), then to its end
      rows = [A, B, C, D, E];
      const n2 = st.reads.length;
      await page.locator('button:not(#rowDrill button)', { hasText: /^Refresh$/ }).click();
      await until(page, () => st.reads.length > n2, how + ': read again (row of 5)');
      await until(page, async () => (await cards.count()) === 4, how + ': 4 bookings read again (row of 5)');
      for (let n = 4; n < 5; n++) { await page.locator('#rowMore').click(); await cards.nth(n).waitFor({ timeout: 5000 }); }
      await until(page, async () => !MISSING.test(await cards.first().innerText()), how + ': whole row read without the copy: A shown in full');
      assert.ok(await cards.first().getByRole('button', { name: 'Correct Entry', exact: true }).isEnabled(), how + ': whole row read: A can be decided');
      assert.deepEqual(st.errors, []);
      console.log(`  r82 seventh M1 (${how}): [A,B,C,A,E] shown to 4, row becomes [A,B,C,D,A,E], Refresh reads 4: A still held, nothing sent; whole row read without the copy releases it`);
    } finally { await context.close(); }
  }
}

/** Astra R82 seventh review M2: ONE server submission with two version-1 records (quantities 3 and 8, in both orders) beside a tablet
 *  entry of quantity 3: the tablet entry is kept for reconciliation either way (R82 compared the first listed: 0 left with 3, 8). */
async function outbox_history(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const id = H0.uuid(8611), payload = { ...H0.mcReject, quantity: 3 };
  const sub = versions => ({ submission: { submissionId: id, createdBy: 7, kind: 'Rejection', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:20:00Z`, versions: versions.map(q => ({ versionNo: 1, payload: { ...payload, quantity: q }, submittedBy: 7, submittedAt: `${H0.date}T07:20:00Z` })), decisions: [] }, statusText: 'Pending For Verification', changesFromPrevious: [] });
  for (const [name, qs, keep] of [['version-1 records 3, 8', [3, 8], 1], ['version-1 records 8, 3', [8, 3], 1], ['one version-1 record 3', [3], 0]]) {
    const st = { errors: [] };
    let list = [];
    const { context, page } = await H0.makerPage(browser, base, st, { shiftList: () => list });
    try {
      await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
      await page.evaluate(([id, payload, mc, date]) => Outbox.put({ id, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, kind: 'Rejection', stationCode: mc, productionDate: date, shiftCode: 'S1',
        payload, savedAt: new Date().toISOString(), state: 'refused', attempts: 1, lastError: 'Synthetic: kept for reconciliation.' }), [id, payload, H0.mc.code, H0.date]);
      list = [sub(qs)];
      await page.reload();
      await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
      await page.waitForTimeout(700);
      const left = await page.evaluate(() => Outbox.forOwner(Outbox.ownerKey(7)).then(x => x.length));
      assert.equal(left, keep, `${name}: ${keep} tablet record(s) left`);
      assert.deepEqual(st.errors, []);
      console.log(`  r82 seventh M2 (outbox): ${name}: ${left} tablet record left`);
    } finally { await context.close(); }
  }
}

/** Astra R82 seventh review M3: one returned booking whose ID the returned answer lists in lower and in upper case (quantities 1 and
 *  9), its lower-case copy also in the shift list: every copy is held and no Correct is offered anywhere (R82 left the shown ID out
 *  before marking repeats, by its exact spelling: both Correct actions stayed). */
async function returned_case(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const lower = H0.returnedView(8621, H0.mc, H0.date, 'S1', { ...H0.mcReject, quantity: 1 }, 'WrongQuantity');
  const upper = H0.returnedView(8621, H0.mc, H0.date, 'S1', { ...H0.mcReject, quantity: 9 }, 'WrongQuantity');
  // a GUID of digits only reads the same in both cases: the ID is given letters
  const id = H0.uuid(8621).replace(/^00000000/, 'abcdef00');
  lower.submission.submissionId = id; upper.submission.submissionId = id.toUpperCase();
  assert.notEqual(upper.submission.submissionId, lower.submission.submissionId);
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { returned: [lower, upper], shiftList: [lower] });
  try {
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    await page.locator('section[aria-labelledby=retTitle]').waitFor({ timeout: 6000 });
    await page.waitForTimeout(800);
    const correct = page.getByRole('button', { name: 'Correct', exact: true });
    assert.equal(await correct.count(), 0, 'no Correct on any copy of the repeated returned ID');
    const held = await page.locator('li.entry').filter({ hasText: MISSING }).count();
    assert.ok(held >= 2, `both copies are held (held cards: ${held})`);
    await page.locator('section[aria-labelledby=retTitle]').evaluate(n => n.scrollIntoView({ block: 'start' }));
    await shot(page, 'returned_case');
    assert.deepEqual(st.errors, []);
    console.log(`  r82 seventh M3: returned ID in lower and upper case (1 and 9), lower copy in the shift list: ${held} cards held, no Correct`);
  } finally { await context.close(); }
}

/** Astra R82 seventh review M4: (a) a count of 50 with "no rejects" confirmed beside a machining reject of 3 that names no machine:
 *  the reject is left out (the server requires a machine there) and the board never says "Ran, no rejects (confirmed)" while an entry is
 *  left out; (b) noRejectsConfirmed sent as the string "false" is no confirmation: that count is left out too. */
async function machine_board_confirm(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const booked = (n, payload, kind = 'Rejection') => ({ submission: { submissionId: H0.uuid(n), createdBy: 7, kind, stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1',
    status: 'Submitted', currentVersion: 1, createdAt: `${H0.date}T07:${String(10 + (n % 40)).padStart(2, '0')}:00Z`, versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${H0.date}T07:10:00Z` }], decisions: [] },
    statusText: 'Pending For Verification', changesFromPrevious: [] });
  const { machineId, ...noMachine } = H0.mcReject;
  const cases = [
    ['count 50 confirmed + machining reject of 3 without a machine', [booked(8631, { machineId: 1, modelId: 1, produced: 50, noRejectsConfirmed: true }, 'Production'), booked(8632, { ...noMachine, quantity: 3 })]],
    ['count 50 with noRejectsConfirmed "false" (text)', [booked(8633, { machineId: 1, modelId: 1, produced: 50, noRejectsConfirmed: 'false' }, 'Production')]],
  ];
  for (const [name, list] of cases) {
    const st = { errors: [] };
    const { context, page } = await H0.makerPage(browser, base, st, { shiftList: list });
    try {
      const board = page.locator('section[aria-labelledby=boardTitle]');
      await board.locator('tbody tr').first().waitFor({ timeout: 6000 });
      await page.waitForTimeout(500);
      const row = (await board.locator('tbody tr').first().innerText()).replace(/\s+/g, ' ');
      assert.doesNotMatch(row, /Ran, no rejects \(confirmed\)/, `${name}: the board never confirms no rejects (row: ${row})`);
      await until(page, async () => /1 entry could not be shown in full and is not counted\./.test(await board.innerText()), name + ': the board says one entry is left out');
      const summary = page.locator('section[aria-labelledby=msTitle]');
      assert.match(await summary.innerText(), /1 entry could not be shown in full and is not counted\./, name + ': the summary leaves it out too');
      if (name.startsWith('count 50 confirmed')) { await board.evaluate(n => n.scrollIntoView({ block: 'start' })); await shot(page, 'machine_board_confirm'); }
      assert.deepEqual(st.errors, []);
      console.log(`  r82 seventh M4: ${name}: board row "${row.trim()}", 1 entry said left out`);
    } finally { await context.close(); }
  }
}

/** Astra R82 eighth review M1: a production count of 3 whose POST receipt and look-up both list two version-1 records (3 and 8). The
 *  history is ambiguous: the entry stays awaiting under its own number, with no "Correct and send again" and no Discard, and every
 *  send carries the original number (R82 recorded receipt_mismatch, offered Correct and sent the count again under a new number:
 *  2 POSTs, 2 IDs). (b) a copy an earlier build left refused as receipt_mismatch goes back to awaiting under its own number. */
async function receipt_ambiguous(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const id = H0.uuid(8801), payload = { machineId: 1, modelId: 1, produced: 3 };
  const stored = { submissionId: id, createdBy: 7, kind: 'Production', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:30:00Z`, versions: [3, 8].map(q => ({ versionNo: 1, payload: { ...payload, produced: q }, submittedBy: 7, submittedAt: `${H0.date}T07:30:00Z` })), decisions: [] };
  for (const [name, state] of [['new count, ambiguous receipt and look-up', 'saved'], ['copy left refused as "a different entry" by an earlier build', 'refused']]) {
    const st = { errors: [] };
    const { context, page } = await H0.makerPage(browser, base, st, { submit: () => ({ status: 201, json: { submission: stored, statusText: 'Pending For Verification' } }), one: () => ({ json: { submission: stored } }) });
    try {
      await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
      await page.evaluate(([id, payload, mc, date, state]) => Outbox.put({ id, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, kind: 'Production', stationCode: mc, productionDate: date, shiftCode: 'S1',
        payload, savedAt: new Date().toISOString(), rev: Outbox.newId(), state, attempts: state === 'saved' ? 0 : 1, lastError: state === 'saved' ? null : 'The server holds a different entry under this number. This entry is kept on the tablet: show it to the Quality Manager.',
        ...(state === 'refused' ? { code: 'receipt_mismatch', uncertain: false } : {}) }), [id, payload, H0.mc.code, H0.date, state]);
      await page.reload();
      await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
      await until(page, () => st.posts.length >= 1, name + ': sent under its own number');
      await page.waitForTimeout(1200);
      const card = page.locator('li.entry').filter({ has: page.locator(`code[data-id="${id}"]`) });
      await card.first().waitFor({ timeout: 5000 });
      const rec = await page.evaluate(id => Outbox.get(id), id);
      assert.ok(rec, name + ': the tablet copy is kept');
      assert.notEqual(rec.state, 'refused', `${name}: not refused as "a different entry" (state ${rec.state}, code ${rec.code})`);
      assert.equal(await page.getByRole('button', { name: 'Correct and send again', exact: true }).count(), 0, name + ': no Correct and send again');
      assert.equal(await page.getByRole('button', { name: 'Discard', exact: true }).count(), 0, name + ': no Discard');
      assert.match(await card.first().innerText(), /version history is unclear/, name + ': the card says why it cannot be confirmed');
      if (state === 'saved') { await card.first().evaluate(n => n.scrollIntoView({ block: 'center' })); await shot(page, 'receipt_ambiguous'); }
      const ids = [...new Set(st.posts.map(x => x.body.submissionId))];
      assert.deepEqual(ids, [id], `${name}: every send carries the original number (${ids.join(', ')})`);
      assert.deepEqual(st.errors, []);
      console.log(`  r82 eighth M1: ${name}: state ${rec.state}, ${st.posts.length} send(s), all under the original number, no Correct or Discard`);
    } finally { await context.close(); }
  }
}

/** Astra R82 eighth review M2: a tablet copy (quantity 3) beside the server's entry amended to version 2. One version 2 (5): a real
 *  amendment, the copy is removed. Two version-2 records (5 and 7): the current version is ambiguous, the copy is kept (R82 compared
 *  only version 1 and removed it). */
async function amended_history(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const id = H0.uuid(8811), payload = { ...H0.mcReject, quantity: 3 };
  const sub = v2 => ({ submission: { submissionId: id, createdBy: 7, kind: 'Rejection', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 2,
    createdAt: `${H0.date}T07:20:00Z`, versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${H0.date}T07:20:00Z` }, ...v2.map(q => ({ versionNo: 2, payload: { ...payload, quantity: q }, submittedBy: 7, submittedAt: `${H0.date}T07:40:00Z` }))],
    decisions: [] }, statusText: 'Pending For Verification', changesFromPrevious: [] });
  for (const [name, v2, keep] of [['version 1 (3) and one version 2 (5)', [5], 0], ['version 1 (3) and two version-2 records (5, 7)', [5, 7], 1]]) {
    const st = { errors: [] };
    let list = [];
    const { context, page } = await H0.makerPage(browser, base, st, { shiftList: () => list });
    try {
      await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
      await page.evaluate(([id, payload, mc, date]) => Outbox.put({ id, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, kind: 'Rejection', stationCode: mc, productionDate: date, shiftCode: 'S1',
        payload, savedAt: new Date().toISOString(), state: 'refused', attempts: 1, lastError: 'Synthetic: kept for reconciliation.' }), [id, payload, H0.mc.code, H0.date]);
      list = [sub(v2)];
      await page.reload();
      await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
      await page.waitForTimeout(700);
      const left = await page.evaluate(() => Outbox.forOwner(Outbox.ownerKey(7)).then(x => x.length));
      assert.equal(left, keep, `${name}: ${keep} tablet record(s) left`);
      assert.deepEqual(st.errors, []);
      console.log(`  r82 eighth M2 (outbox): ${name}: ${left} tablet record left`);
    } finally { await context.close(); }
  }
}

/** Astra R82 eighth review M3: [A, B, C, A, E] shown to 4 holds A. The server then sends [A, B, C, D] as the whole row (no further
 *  page) while the row still counts 6 bookings: the answer contradicts itself, so A stays held and Refresh is asked for (R82 released
 *  A). Server with and without `through`. A whole row whose count agrees (4 of 4) releases it. */
async function row_total(browser, base) {
  const e = (n, q = 1) => rowEntry(n, 'Submitted', 1, { payload: cram({ quantity: q }), quantity: q });
  const A = e(1, 1), A2 = e(1, 9), B = e(2), C = e(3), D = e(4), E = e(5);
  for (const through of [true, false]) {
    const how = `server ${through ? 'with' : 'without'} through`;
    let rows = [A, B, C, A2, E], total = null;
    const { context, page, st } = await pagedRows(browser, base, 'QualityManager', 42, () => rows, { per: 1, extra: { kind: 'Rejection' }, through, digest: () => 'synthetic-digest', row: () => total === null ? {} : { total } });
    try {
      const sent = [];
      await page.route('**/submissions/*/decision', route => { sent.push(route.request().url()); return route.abort(); });
      await openRow(page);
      const cards = page.locator('#rowDrill li.entry');
      for (let n = 1; n < 4; n++) { await page.locator('#rowMore').click(); await cards.nth(n).waitFor({ timeout: 5000 }); }
      assert.match(await cards.first().innerText(), MISSING, how + ': [A, B, C, A] shown: A held');
      rows = [A, B, C, D]; total = 6;
      const n0 = st.reads.length;
      await page.locator('button:not(#rowDrill button)', { hasText: /^Refresh$/ }).click();
      await until(page, () => st.reads.length > n0, how + ': read again');
      await until(page, async () => (await cards.count()) === 4, how + ': 4 bookings read again');
      await page.waitForTimeout(600);
      assert.equal(await page.locator('#rowMore').count(), 0, how + ': the server says there is no further page');
      const correct = cards.first().getByRole('button', { name: 'Correct Entry', exact: true });
      assert.ok(await correct.isDisabled(), how + ': the row counts 6 but 4 were read: A has no Correct Entry');
      assert.match(await cards.first().innerText(), MISSING, how + ': A still held');
      assert.match(await page.locator('#rowDrill').innerText(), /This row counts 6 bookings, but 4 were read\..*press Refresh/s, how + ': Refresh is asked for');
      if (through) { await page.locator('#rowShort').evaluate(n => n.scrollIntoView({ block: 'center' })); await shot(page, 'row_total'); }
      await correct.evaluate(b => { b.disabled = false; b.click(); });
      await page.waitForTimeout(500);
      assert.deepEqual(sent, [], how + ': no Verify is sent for A');
      assert.equal(st.groups.length, 0, how + ': no group is sent');
      // the whole row whose count agrees releases A
      total = 4;
      const n1 = st.reads.length;
      await page.locator('button:not(#rowDrill button)', { hasText: /^Refresh$/ }).click();
      await until(page, () => st.reads.length > n1, how + ': read again (count agrees)');
      await until(page, async () => !MISSING.test(await cards.first().innerText()), how + ': 4 of 4 read: A shown in full');
      assert.ok(await cards.first().getByRole('button', { name: 'Correct Entry', exact: true }).isEnabled(), how + ': 4 of 4 read: A can be decided');
      assert.deepEqual(st.errors, []);
      console.log(`  r82 eighth M3 (${how}): row says 6, last page brings [A,B,C,D]: A still held, Refresh asked for, nothing sent; 4 of 4 releases it`);
    } finally { await context.close(); }
  }
}

/** Astra R82 eighth review M4 (capped): the shift list cut at 1,000 of 1,001 entries. (a) a count of 50 with "no rejects" ticked:
 *  never "Ran, no rejects (confirmed)"; (b) a count of 0: never "Confirmed zero production". The readable count is shown, the board
 *  says why. */
async function board_capped(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const booked = (n, payload, kind) => ({ submission: { submissionId: H0.uuid(n), createdBy: 7, kind, stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1',
    status: 'Submitted', currentVersion: 1, createdAt: `${H0.date}T07:10:00Z`, versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${H0.date}T07:10:00Z` }], decisions: [] },
    statusText: 'Pending For Verification', changesFromPrevious: [] });
  const weld = { modelId: 1, operations: 1, reworkStage: 'G3B4', bookingPoint: '3B', reworkOperation: 'WELD', defect: 'Synthetic weld fault' };
  const fill = Array.from({ length: 999 }, (_, i) => booked(9000 + i, weld, 'Rework'));
  for (const [name, count, wrong, want] of [['1,000 of 1,001 listed, count 50 with no rejects ticked', { machineId: 1, modelId: 1, produced: 50, noRejectsConfirmed: true }, /Ran, no rejects \(confirmed\)/, /Ran; cannot be confirmed while not every entry of the shift is listed/],
    ['1,000 of 1,001 listed, count 0', { machineId: 1, modelId: 1, produced: 0 }, /Confirmed zero production/, /Count 0; cannot be confirmed while not every entry of the shift is listed/]]) {
    const st = { errors: [] };
    const { context, page } = await H0.makerPage(browser, base, st, { shiftList: [booked(8821, count, 'Production'), ...fill] });
    try {
      await page.route('**/api/register/submissions/counts**', route => route.fulfill({ json: [{ status: 'Submitted', count: 1001 }] }));
      await page.reload();
      const board = page.locator('section[aria-labelledby=boardTitle]');
      await board.locator('tbody tr').first().waitFor({ timeout: 15000 });
      await until(page, async () => /Showing the latest 1,000 of 1,001 entries\./.test(await page.locator('#app').innerText()), name + ': the list says it is cut');
      const row = (await board.locator('tbody tr').first().innerText()).replace(/\s+/g, ' ');
      assert.doesNotMatch(row, wrong, `${name}: no confirmation (row: ${row})`);
      assert.match(row, want, `${name}: said why (row: ${row})`);
      assert.match(await board.innerText(), /Only the latest 1,000 entries of this shift are listed/, name + ': the board says why');
      if (count.produced === 0) { await board.evaluate(n => n.scrollIntoView({ block: 'start' })); await shot(page, 'board_capped'); }
      assert.deepEqual(st.errors, []);
      console.log(`  r82 eighth M4 (capped): ${name}: board row "${row.trim()}"`);
    } finally { await context.close(); }
  }
}

/** Astra R82 eighth review M4 (zero): a valid count of 0 beside an unreadable count (produced "5", text) of the same machine: never
 *  "Confirmed zero production"; the board says one entry is left out. */
async function zero_unreadable(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const booked = (n, payload) => ({ submission: { submissionId: H0.uuid(n), createdBy: 7, kind: 'Production', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1',
    status: 'Submitted', currentVersion: 1, createdAt: `${H0.date}T07:${String(10 + (n % 40)).padStart(2, '0')}:00Z`, versions: [{ versionNo: 1, payload, submittedBy: 7, submittedAt: `${H0.date}T07:10:00Z` }], decisions: [] },
    statusText: 'Pending For Verification', changesFromPrevious: [] });
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { shiftList: [booked(8831, { machineId: 1, modelId: 1, produced: 0 }), booked(8832, { machineId: 1, modelId: 1, produced: '5' })] });
  try {
    const board = page.locator('section[aria-labelledby=boardTitle]');
    await board.locator('tbody tr').first().waitFor({ timeout: 6000 });
    await until(page, async () => /1 entry could not be shown in full and is not counted\./.test(await board.innerText()), 'the board says one entry is left out');
    const row = (await board.locator('tbody tr').first().innerText()).replace(/\s+/g, ' ');
    assert.doesNotMatch(row, /Confirmed zero production/, `no confirmed zero production beside an unreadable count (row: ${row})`);
    assert.match(row, /Count 0; cannot be confirmed while an entry is not shown in full/, `said why (row: ${row})`);
    assert.deepEqual(st.errors, []);
    console.log(`  r82 eighth M4 (zero): count 0 beside an unreadable count: board row "${row.trim()}"`);
  } finally { await context.close(); }
}

/** Astra R82 ninth review M1: two independent production counts saved one second apart, A (3) whose receipt and look-up list two
 *  version-1 records (3 and 8), and B (5) that receives an ordinary receipt. A stays awaiting under its own number; B is still sent
 *  and cleared. R82 at 2a88bb0 stopped the whole batch at A: sends [A, A], B never left the tablet. */
async function later_booking(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const a = H0.uuid(8821), b = H0.uuid(8822), pa = { machineId: 1, modelId: 1, produced: 3 }, pb = { machineId: 1, modelId: 1, produced: 5 };
  const stored = { submissionId: a, createdBy: 7, kind: 'Production', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:30:00Z`, versions: [3, 8].map(q => ({ versionNo: 1, payload: { ...pa, produced: q }, submittedBy: 7, submittedAt: `${H0.date}T07:30:00Z` })), decisions: [] };
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, {
    // B: an ordinary, complete receipt of what was sent (a production count)
    submit: body => body.submissionId === a ? { status: 201, json: { submission: stored, statusText: 'Pending For Verification' } }
      : { status: 201, json: { submission: { submissionId: body.submissionId, createdBy: 7, kind: body.kind, stationCode: body.stationCode, shopId: 2, productionDate: body.productionDate, shiftCode: body.shiftCode,
        status: 'Submitted', currentVersion: 1, createdAt: `${H0.date}T07:31:00Z`, versions: [{ versionNo: 1, payload: body.payload, submittedBy: 7, submittedAt: `${H0.date}T07:31:00Z` }], decisions: [] }, statusText: 'Pending For Verification' } },
    one: id => id === a ? { json: { submission: stored } } : null });
  try {
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    await page.evaluate(([a, b, pa, pb, mc, date]) => {
      const t = Date.now(), rec = (id, payload, at) => ({ id, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, kind: 'Production', stationCode: mc, productionDate: date, shiftCode: 'S1',
        payload, savedAt: new Date(at).toISOString(), rev: Outbox.newId(), state: 'saved', attempts: 0, lastError: null });
      return Promise.all([Outbox.put(rec(a, pa, t - 1000)), Outbox.put(rec(b, pb, t))]);
    }, [a, b, pa, pb, H0.mc.code, H0.date]);
    await page.reload();
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    await until(page, () => st.posts.some(x => x.body.submissionId === b), 'B is sent although A is unresolved', 15000);
    await until(page, async () => !(await page.evaluate(b => Outbox.get(b), b)), 'B is cleared from the tablet');
    const ra = await page.evaluate(a => Outbox.get(a), a);
    assert.ok(ra, 'A is kept on the tablet');
    assert.equal(ra.state, 'awaiting', 'A awaits under its own number');
    assert.equal(ra.ambiguous, true, 'A is marked as an ambiguous history');
    const seq = st.posts.map(x => x.body.submissionId === a ? 'A' : x.body.submissionId === b ? 'B' : '?');
    assert.ok(seq[0] === 'A' && seq.includes('B') && !seq.includes('?'), 'sends in order, A then B: ' + seq.join(','));
    assert.deepEqual(st.errors, []);
    console.log(`  r82 ninth M1: sends ${seq.join(', ')}; A awaiting (ambiguous), B sent and cleared`);
  } finally { await context.close(); }
}

/** Astra R82 ninth review M2: the ambiguous booking A (3) is in its receipt, its look-up AND the operator's shift list. It is shown
 *  once, as the tablet's card with its entry number, the explanation and the way to the Quality Manager; the server's copy is not
 *  shown beside it, and the count is in no figure (not 3, not 6). R82 at 2a88bb0 hid the tablet card behind a generic unreadable
 *  server card. */
async function visible_hold(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const a = H0.uuid(8831), pa = { machineId: 1, modelId: 1, produced: 3 };
  const stored = { submissionId: a, createdBy: 7, kind: 'Production', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:30:00Z`, versions: [3, 8].map(q => ({ versionNo: 1, payload: { ...pa, produced: q }, submittedBy: 7, submittedAt: `${H0.date}T07:30:00Z` })), decisions: [] };
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, {
    submit: () => ({ status: 201, json: { submission: stored, statusText: 'Pending For Verification' } }), one: () => ({ json: { submission: stored } }),
    shiftList: [{ submission: stored, statusText: 'Pending For Verification', changesFromPrevious: [] }] });
  try {
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    await page.evaluate(([a, pa, mc, date]) => Outbox.put({ id: a, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, kind: 'Production', stationCode: mc, productionDate: date, shiftCode: 'S1',
      payload: pa, savedAt: new Date().toISOString(), rev: Outbox.newId(), state: 'saved', attempts: 0, lastError: null }), [a, pa, H0.mc.code, H0.date]);
    await page.reload();
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    // the send was answered and judged (awaiting, with its reason), in this build and an earlier one alike
    await until(page, async () => st.posts.length >= 1 && (r => !!r && r.state === 'awaiting' && !!r.lastError)(await page.evaluate(a => Outbox.get(a), a)), 'A was sent and kept awaiting');
    await page.waitForTimeout(800);
    const list = page.locator('section[aria-labelledby=listTitle]');
    const card = list.locator('li.entry').filter({ has: page.locator(`code[data-id="${a}"]`) });
    await until(page, async () => await card.count() === 1, 'one card for A, with its entry number');
    const text = await card.innerText();
    assert.match(text, /version history is unclear/, 'the card says why it cannot be confirmed');
    assert.match(text, /Show this entry number to the Section Incharge/, 'the card says what to do');
    assert.equal(await list.locator('li').filter({ hasText: MISSING }).count(), 0, 'no generic unreadable server card beside it');
    assert.equal(await list.locator('li.entry').count(), 1, 'A is listed once');
    assert.equal(await page.getByRole('button', { name: 'Correct and send again', exact: true }).count(), 0, 'no Correct and send again');
    assert.equal(await page.getByRole('button', { name: 'Discard', exact: true }).count(), 0, 'no Discard');
    const countCell = (await page.locator('section[aria-labelledby=boardTitle] tbody tr').first().locator('td').first().innerText()).trim();
    assert.ok(!/\b[36]\b/.test(countCell), 'the count is in no figure (board count ' + countCell + ')');
    assert.doesNotMatch(await page.locator('section[aria-labelledby=boardTitle] tbody tr').first().innerText(), /confirmed\)|Confirmed zero/, 'nothing confirmed beside it');
    // it is shown, so the board and the summary say it awaits a check of its history (not that it could not be shown)
    for (const sec of ['boardTitle', 'msTitle']) {
      const t = await page.locator(`section[aria-labelledby=${sec}]`).innerText();
      assert.match(t, /1 entry awaits a check of its version history and is not counted\./, sec + ': says the entry awaits a check');
      assert.doesNotMatch(t, MISSING, sec + ': not said to be "not shown in full"');
    }
    assert.equal((text.match(/Section Incharge/g) || []).length, 1, 'the Section Incharge instruction once on the card');
    assert.equal((await page.evaluate(a => Outbox.get(a), a)).ambiguous, true, 'A is kept as an ambiguous history');
    await card.evaluate(n => n.scrollIntoView({ block: 'center' })); await shot(page, 'visible_hold');
    assert.deepEqual(st.errors, []);
    console.log(`  r82 ninth M2: one tablet card for A with its number and the Quality Manager instruction; board count "${countCell}"`);
  } finally { await context.close(); }
}

// ---------------------------------------------------------------- Astra R82 tenth review (443a062)
/** A production booking A whose stored history is ambiguous (two version-1 records, `counts`), kept on the tablet under its own
 *  number. `returned` and `shiftList` answer the server's lists. Returns once A is awaiting and marked ambiguous. */
async function ambiguousTablet(browser, base, st, { id, payload, returned = [], shiftList = [], ctx, init, counts = [3, 8] }) {
  const H0 = require('./r58_workflow.js').helpers;
  const stored = { submissionId: id, createdBy: 7, kind: 'Production', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:30:00Z`, versions: counts.map(q => ({ versionNo: 1, payload: { ...payload, produced: q }, submittedBy: 7, submittedAt: `${H0.date}T07:30:00Z` })), decisions: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { ctx, init, returned, shiftList,
    submit: () => ({ status: 201, json: { submission: stored, statusText: 'Pending For Verification' } }),
    one: x => x.toLowerCase() === id.toLowerCase() ? { json: { submission: stored } } : null });
  await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
  await page.evaluate(([a, pa, mc, date]) => Outbox.put({ id: a, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, kind: 'Production', stationCode: mc, productionDate: date, shiftCode: 'S1',
    payload: pa, savedAt: new Date().toISOString(), rev: Outbox.newId(), state: 'saved', attempts: 0, lastError: null }), [id, payload, H0.mc.code, H0.date]);
  await page.reload();
  await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
  await until(page, async () => (r => !!r && r.state === 'awaiting' && r.ambiguous === true)(await page.evaluate(a => Outbox.get(a), id)), 'A awaiting, marked ambiguous');
  await page.waitForTimeout(600);
  return { context, page, stored };
}
/** A returned, readable copy of production booking `id` (one version, count `produced`). */
const returnedProduction = (id, produced, payload) => {
  const H0 = require('./r58_workflow.js').helpers;
  return { submission: { submissionId: id, createdBy: 7, kind: 'Production', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Returned', currentVersion: 1,
    createdAt: `${H0.date}T07:30:00Z`, versions: [{ versionNo: 1, payload: { ...payload, produced }, submittedBy: 7, submittedAt: `${H0.date}T07:30:00Z` }],
    decisions: [{ decision: 'Return', decidedBy: 42, decidedAt: `${H0.date}T08:05:00Z`, versionNo: 1, reasonCode: 'WrongQuantity', note: null }] }, statusText: 'Returned', changesFromPrevious: [] };
};
const lettered = n => require('./r58_workflow.js').helpers.uuid(n).replace(/^00000000/, 'abcdef00');

/** Astra R82 tenth review M1: A is ambiguous on the tablet and the returned list holds a readable copy of A. Neither the shift screen
 *  nor the start screen ("Change station or machines") offers Correct or a rebook for it, and nothing is sent to A's versions. R82 at
 *  443a062 hid the copy on the shift screen only: the start screen offered Correct, and a correction reached POST .../versions. */
async function change_station(browser, base) {
  const a = lettered(8841), pa = { machineId: 1, modelId: 1, produced: 3 };
  const st = { errors: [] };
  const { context, page } = await ambiguousTablet(browser, base, st, { id: a, payload: pa, returned: [returnedProduction(a, 3, pa)] });
  try {
    const noAction = async where => {
      assert.equal(await page.getByRole('button', { name: 'Correct', exact: true }).count(), 0, where + ': no Correct for A');
      assert.equal(await page.getByRole('button', { name: 'Wrong station, day or shift?', exact: true }).count(), 0, where + ': no rebook for A');
    };
    await noAction('shift screen');
    await page.getByRole('button', { name: 'Change station or machines' }).click();
    await page.locator('select[name=date], input[name=date]').first().waitFor({ timeout: 6000 }).catch(() => { });
    await page.waitForTimeout(600);
    await noAction('start screen');
    const ret = page.locator('section[aria-labelledby=retTitle]');
    assert.ok(!(await ret.count()) || !/Returned to Me \(1\)|Returned to me \(1\)/.test(await ret.innerText()), 'the start screen does not list A as returned');
    assert.equal(st.posts.filter(x => /\/versions$/.test(x.path)).length, 0, 'nothing sent to A\'s versions');
    assert.deepEqual(st.errors, []);
    console.log('  r82 tenth M1: A ambiguous, its returned copy offers no Correct or rebook on the shift and the start screen; no POST to versions');
  } finally { await context.close(); }
}

/** Astra R82 tenth review M1 (second part): a correction opened BEFORE the entry was marked ambiguous (another tab marks it while the
 *  form is open) is checked again at Save: nothing is sent, and the form says why. */
async function correct_recheck(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const r = H0.returnedView(8851, H0.mc, H0.date, 'S1', { ...H0.mcReject, quantity: 2 }, 'WrongQuantity');
  const id = r.submission.submissionId;
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { returned: [r], shiftList: [r], submit: () => 'abort' });
  try {
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    await page.getByRole('button', { name: 'Correct', exact: true }).first().click();
    await page.locator('#app form input[name=quantity]').waitFor({ timeout: 6000 });
    // meanwhile this tablet holds the same entry with an ambiguous history (written as another tab would)
    await page.evaluate(([a, p, mc, date]) => Outbox.put({ id: a, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, kind: 'Rejection', stationCode: mc, productionDate: date, shiftCode: 'S1',
      payload: p, savedAt: new Date().toISOString(), rev: Outbox.newId(), state: 'awaiting', attempts: 1, ambiguous: true,
      lastError: 'This entry cannot be confirmed because its version history is unclear. It is saved on this tablet and will be checked again. Do not enter it again. Show this entry number to the Quality Manager.' }),
      [id, { ...H0.mcReject, quantity: 2 }, H0.mc.code, H0.date]);
    await page.locator('#app form input[name=quantity]').fill('1');
    const note = page.locator('#app form input[name=note]'); if (await note.count()) await note.fill('Recounted');
    await page.locator('#app form button[type=submit]').click();
    await until(page, async () => /version history is unclear/.test(await page.locator('#app form').innerText().catch(() => '')) || st.posts.some(x => /\/versions$/.test(x.path)), 'the form refuses, or a correction is sent');
    assert.equal(st.posts.filter(x => /\/versions$/.test(x.path)).length, 0, 'no correction sent for the ambiguous entry');
    assert.match(await page.locator('#app form').innerText(), /version history is unclear/, 'the form says why');
    assert.deepEqual(st.errors, []);
    console.log('  r82 tenth M1: a correction opened before the entry was marked ambiguous is refused at Save; nothing sent');
  } finally { await context.close(); }
}

/** Astra R82 tenth review M2: A's returned copy is listed twice (lower and upper case). The tablet card is A's one card: no
 *  "Returned to me (2)", no held copies of A, on the shift screen and on the start screen. */
async function returned_twice(browser, base) {
  const a = lettered(8861), pa = { machineId: 1, modelId: 1, produced: 3 };
  const lower = returnedProduction(a, 3, pa), upper = returnedProduction(a.toUpperCase(), 3, pa);
  const st = { errors: [] };
  const { context, page } = await ambiguousTablet(browser, base, st, { id: a, payload: pa, returned: [lower, upper] });
  try {
    const none = async where => {
      const ret = page.locator('section[aria-labelledby=retTitle]');
      const t = (await ret.count()) ? await ret.innerText() : '';
      assert.doesNotMatch(t, /Returned to me \(\d+\)/i, where + ': A is not listed as returned (' + t.slice(0, 80) + ')');
      assert.equal(await page.locator('li.entry').filter({ hasText: MISSING }).count(), 0, where + ': no held copy of A');
    };
    const card = page.locator('section[aria-labelledby=listTitle] li.entry').filter({ has: page.locator(`code[data-id="${a}"]`) });
    assert.equal(await card.count(), 1, 'the tablet card is shown once');
    await none('shift screen');
    await page.getByRole('button', { name: 'Change station or machines' }).click();
    await page.waitForTimeout(800);
    await none('start screen');
    assert.deepEqual(st.errors, []);
    console.log('  r82 tenth M2: A returned twice (lower and upper case): one tablet card, no "Returned to me" copies');
  } finally { await context.close(); }
}

/** Astra R82 tenth review M3: A was saved with "No rejects" ticked. While its history is ambiguous its card does not say no rejects
 *  are confirmed; it says the choice was made and confirmation is pending. */
async function held_confirmation(browser, base) {
  const a = lettered(8871), pa = { machineId: 1, modelId: 1, produced: 3, noRejectsConfirmed: true };
  const st = { errors: [] };
  const { context, page } = await ambiguousTablet(browser, base, st, { id: a, payload: pa });
  try {
    const card = page.locator('section[aria-labelledby=listTitle] li.entry').filter({ has: page.locator(`code[data-id="${a}"]`) });
    await until(page, async () => await card.count() === 1, 'the tablet card for A');
    const t = await card.innerText();
    assert.doesNotMatch(t, /\(confirmed\)/, 'no "(confirmed)" on the waiting card');
    assert.match(t, /"No rejects" was selected when this entry was saved\. Confirmation is pending\./, 'the saved choice, said neutrally');
    await card.evaluate(n => n.scrollIntoView({ block: 'center' })); await shot(page, 'held_confirmation');
    assert.deepEqual(st.errors, []);
    console.log('  r82 tenth M3: the waiting card says "\"No rejects\" was selected when this entry was saved. Confirmation is pending."');
  } finally { await context.close(); }
}

/** Astra R82 tenth review, answer 2: the waiting chips with a count present, in English and Hindi, on the 800 × 1280 tablet: a
 *  machine with production 50 ("No rejects" ticked) or 0 beside the ambiguous A shows the pending chip, and the page does not scroll
 *  sideways. */
async function waiting_chips(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const results = [];
  for (const [lang, produced, want] of [['en', 50, 'Ran — confirmation pending'], ['en', 0, 'Count 0 — confirmation pending'], ['hi', 50, 'चली — पुष्टि बाकी है'], ['hi', 0, 'गिनती 0 — पुष्टि बाकी है']]) {
    const a = lettered(8880 + results.length), b = H0.uuid(8890 + results.length), pa = { machineId: 1, modelId: 1, produced: 3 };
    const other = { submission: { submissionId: b, createdBy: 7, kind: 'Production', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
      createdAt: `${H0.date}T07:00:00Z`, versions: [{ versionNo: 1, payload: { machineId: 1, modelId: 1, produced, noRejectsConfirmed: produced > 0 }, submittedBy: 7, submittedAt: `${H0.date}T07:00:00Z` }], decisions: [] },
      statusText: 'Pending For Verification', changesFromPrevious: [] };
    const st = { errors: [] };
    const ctx = await browser.newContext({ ...H.ctxOpts(), viewport: { width: 800, height: 1280 } });
    const init = lang === 'hi' ? () => localStorage.setItem('qr.register.lang', 'hi') : undefined;
    const { context, page } = await ambiguousTablet(browser, base, st, { id: a, payload: pa, shiftList: [other], ctx, init });
    try {
      const row = page.locator('section[aria-labelledby=boardTitle] tbody tr').first();
      await until(page, async () => (await row.innerText()).includes(want), `${lang} ${produced}: the chip "${want}"`);
      const wide = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
      assert.ok(wide <= 0, `${lang} ${produced}: no sideways scrolling (${wide} px)`);
      if (lang === 'en' && produced === 50) { await row.evaluate(n => n.scrollIntoView({ block: 'center' })); await shot(page, 'waiting_chip'); }
      assert.deepEqual(st.errors, []);
      results.push(`${lang} ${produced}: ${want}`);
    } finally { await context.close(); }
  }
  console.log('  r82 tenth chips: ' + results.join('; '));
}

// ---------------------------------------------------------------- Astra R82 eleventh review (e525311)
const AMBIG = 'This entry cannot be confirmed because its version history is unclear. It is saved on this tablet and will be checked again. Do not enter it again. Show this entry number to the Quality Manager.';
const CANNOT = 'This tablet could not check the saved entry. Nothing was sent. Try again or ask the Section Incharge.';
/** Marks the returned rejection `id` as this tablet's own entry with an ambiguous history (as another tab would). */
const markAmbiguous = (page, id, payload) => {
  const H0 = require('./r58_workflow.js').helpers;
  return page.evaluate(([a, p, mc, date, m]) => Outbox.put({ id: a, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, kind: 'Rejection', stationCode: mc, productionDate: date, shiftCode: 'S1',
    payload: p, savedAt: new Date().toISOString(), rev: Outbox.newId(), state: 'awaiting', attempts: 1, ambiguous: true, lastError: m }), [id, payload, H0.mc.code, H0.date, AMBIG]);
};
/** Every later read of this tablet's saved entries fails (a storage failure after the form opened). */
const breakReads = page => page.evaluate(() => { window.__forOwner = Outbox.forOwner; Outbox.forOwner = () => Promise.reject(new DOMException('synthetic read failure', 'UnknownError')); });
const mendReads = page => page.evaluate(() => { if (window.__forOwner) Outbox.forOwner = window.__forOwner; });
/** Opens the rebook of the first returned booking for shift S2 and returns the form. */
async function openRebook(page) {
  const dlg = page.locator('#dlg'), form = page.locator('#app form');
  await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
  await page.getByRole('button', { name: 'Wrong station, day or shift?' }).first().click();
  await dlg.getByLabel('Shift').selectOption('S2');
  await dlg.getByRole('button', { name: 'Next' }).click();
  await form.getByRole('button', { name: 'Book again' }).waitFor({ timeout: 6000 });
  return form;
}

/** Astra R82 eleventh review M1: Book is pressed while another tab holds the rebook lock; while the request waits for the lock the
 *  original booking is marked ambiguous; the lock is released. Nothing is sent to /rebook; the form says why; the kept request keeps its
 *  number, and once the booking is clear again the same request (same number) is what is sent. At e525311 the POST was sent. */
async function during_lock(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const r = H0.returnedView(8911, H0.mc, H0.date, 'S1', H0.mcReject, 'WrongDateShift');
  const id = r.submission.submissionId;
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { returned: [r], shiftList: [r] });
  try {
    const form = await openRebook(page);
    const lock = await page.evaluate(() => `rjwl-rb2-${location.host}-7`);
    // another tab holds the rebook lock
    await page.evaluate(n => { window.__held = new Promise(ok => navigator.locks.request(n, () => new Promise(rel => { window.__release = rel; ok(); }))); return window.__held; }, lock);
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, async () => (await page.evaluate(async n => (await navigator.locks.query()).pending.some(x => x.name === n), lock)), 'the request waits for the lock');
    await markAmbiguous(page, id, H0.mcReject);
    await page.evaluate(() => window.__release());
    await until(page, async () => new RegExp('version history is unclear').test(await form.innerText().catch(() => '')) || st.posts.some(x => /\/rebook$/.test(x.path)), 'the form refuses, or the request is sent');
    await page.waitForTimeout(400);
    assert.equal(st.posts.filter(x => /\/rebook$/.test(x.path)).length, 0, 'nothing sent to /rebook after the booking became ambiguous');
    assert.match(await form.innerText(), /version history is unclear/, 'the form says why');
    const k = await H0.kept(page);
    assert.ok(k[id] && typeof k[id].id === 'string', 'the request is kept on this tablet, with its number');
    const number = k[id].id;
    await shot(page, 'rebook_during_lock');
    // the booking is clear again (the server settled the entry): Book again sends the SAME request
    await page.evaluate(a => Outbox.del(a), id);
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => st.posts.some(x => /\/rebook$/.test(x.path)), 'the kept request is sent');
    assert.equal(st.posts.find(x => /\/rebook$/.test(x.path)).body.submissionId, number, 'the same request number');
    assert.deepEqual(st.errors, []);
    console.log('  r82 eleventh M1: ambiguous while the rebook waited for the lock: nothing sent; the request kept its number ' + number.slice(0, 8) + ' and was sent once clear');
  } finally { await context.close(); }
}

/** Astra R82 eleventh review M2 (correction): the form is open; the booking becomes ambiguous and every fresh read of the tablet's
 *  saved entries fails. Save sends nothing to /versions and says the tablet could not check; the values stay. A Correct pressed while
 *  reads fail opens nothing. At e525311 the correction was sent. */
async function read_error_correct(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const r = H0.returnedView(8921, H0.mc, H0.date, 'S1', { ...H0.mcReject, quantity: 2 }, 'WrongQuantity');
  const id = r.submission.submissionId;
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { returned: [r], shiftList: [r] });
  try {
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    await page.getByRole('button', { name: 'Correct', exact: true }).first().click();
    const form = page.locator('#app form');
    await form.locator('input[name=quantity]').waitFor({ timeout: 6000 });
    await markAmbiguous(page, id, { ...H0.mcReject, quantity: 2 });
    await breakReads(page);
    await form.locator('input[name=quantity]').fill('1');
    const note = form.locator('input[name=note]'); if (await note.count()) await note.fill('Recounted');
    await form.locator('button[type=submit]').click();
    await until(page, async () => (await form.innerText().catch(() => '')).includes(CANNOT) || st.posts.some(x => /\/versions$/.test(x.path)), 'the form refuses, or a correction is sent');
    assert.equal(st.posts.filter(x => /\/versions$/.test(x.path)).length, 0, 'no correction sent while the tablet could not check');
    assert.ok((await form.innerText()).includes(CANNOT), 'the form says the tablet could not check');
    assert.equal(await form.locator('input[name=quantity]').inputValue(), '1', 'the values stay on the form');
    await shot(page, 'read_error_correct');
    // a fresh read succeeds again: the booking is now known to be ambiguous, so Save still sends nothing (and says why)
    await mendReads(page);
    await form.locator('button[type=submit]').click();
    await until(page, async () => /version history is unclear/.test(await form.innerText().catch(() => '')), 'the ambiguous explanation');
    assert.equal(st.posts.filter(x => /\/versions$/.test(x.path)).length, 0, 'still nothing sent');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
  // open time: a Correct pressed while reads fail opens nothing
  const st2 = { errors: [] };
  const two = await H0.makerPage(browser, base, st2, { returned: [r], shiftList: [r] });
  try {
    const p2 = two.page;
    await p2.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    await breakReads(p2);
    await p2.getByRole('button', { name: 'Correct', exact: true }).first().click();
    await until(p2, async () => (await p2.locator('#toast').innerText().catch(() => '')).includes(CANNOT), 'the tablet says it could not check');
    assert.equal(await p2.locator('#app form input[name=quantity]').count(), 0, 'no correction form opened');
    assert.equal(st2.posts.filter(x => /\/versions$/.test(x.path)).length, 0, 'nothing sent');
    assert.deepEqual(st2.errors, []);
    console.log('  r82 eleventh M2: correction with a failed fresh read: nothing sent, form kept; Correct opens nothing while reads fail');
  } finally { await two.context.close(); }
}

/** Astra R82 eleventh review M2 (rebook): the rebook form is open; the booking becomes ambiguous and fresh reads fail. Book again
 *  sends nothing to /rebook and says the tablet could not check. At e525311 the rebook was sent. */
async function read_error_rebook(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const r = H0.returnedView(8931, H0.mc, H0.date, 'S1', H0.mcReject, 'WrongDateShift');
  const id = r.submission.submissionId;
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { returned: [r], shiftList: [r] });
  try {
    const form = await openRebook(page);
    await markAmbiguous(page, id, H0.mcReject);
    await breakReads(page);
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, async () => (await form.innerText().catch(() => '')).includes(CANNOT) || st.posts.some(x => /\/rebook$/.test(x.path)), 'the form refuses, or the request is sent');
    await page.waitForTimeout(300);
    assert.equal(st.posts.filter(x => /\/rebook$/.test(x.path)).length, 0, 'nothing sent to /rebook while the tablet could not check');
    assert.ok((await form.innerText()).includes(CANNOT), 'the form says the tablet could not check');
    assert.deepEqual(await H0.kept(page), {}, 'no request kept (refused before it was kept)');
    await shot(page, 'read_error_rebook');
    assert.deepEqual(st.errors, []);
    console.log('  r82 eleventh M2: rebook with a failed fresh read: nothing sent, the form says the tablet could not check');
  } finally { await context.close(); }
}

/** Astra R82 eleventh review L1: a fresh page load with no open shift, A saved on the tablet with an ambiguous history and a readable
 *  returned copy of A (and of another booking B). The first Start screen offers Correct and rebook for B only. At e525311 it also
 *  offered them for A until one was pressed. */
async function fresh_start(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const a = lettered(8941), pa = { machineId: 1, modelId: 1, produced: 3 };
  const b = H0.returnedView(8942, H0.mc, H0.date, 'S1', H0.mcReject, 'WrongQuantity');
  const stored = { submissionId: a, createdBy: 7, kind: 'Production', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:30:00Z`, versions: [3, 8].map(q => ({ versionNo: 1, payload: { ...pa, produced: q }, submittedBy: 7, submittedAt: `${H0.date}T07:30:00Z` })), decisions: [] };
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { open: null, returned: [returnedProduction(a, 3, pa), b],
    one: x => x.toLowerCase() === a.toLowerCase() ? { json: { submission: stored } } : null });
  try {
    await page.getByRole('heading', { name: 'Start your shift' }).waitFor({ timeout: 8000 });
    await page.evaluate(([id, p, mc, date, m]) => Outbox.put({ id, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, kind: 'Production', stationCode: mc, productionDate: date, shiftCode: 'S1',
      payload: p, savedAt: new Date().toISOString(), rev: Outbox.newId(), state: 'awaiting', attempts: 1, ambiguous: true, lastError: m }), [a, pa, H0.mc.code, H0.date, AMBIG]);
    // a fresh page load: the first Start screen drawn
    await page.reload();
    await page.getByRole('heading', { name: 'Start your shift' }).waitFor({ timeout: 8000 });
    const ret = page.locator('section[aria-labelledby=retTitle]');
    await ret.waitFor({ timeout: 8000 });
    assert.equal(await ret.getByRole('button', { name: 'Correct', exact: true }).count(), 1, 'Correct for B only');
    assert.equal(await ret.getByRole('button', { name: 'Wrong station, day or shift?', exact: true }).count(), 1, 'rebook for B only');
    assert.ok(!/abcdef00/.test(await ret.innerText()), 'A is not listed as returned');
    assert.equal(st.posts.filter(x => /\/versions$|\/rebook$/.test(x.path)).length, 0, 'nothing sent');
    await shot(page, 'fresh_start');
    assert.deepEqual(st.errors, []);
    console.log('  r82 eleventh L1: the first Start screen after a fresh load offers Correct and rebook for B only, none for ambiguous A');
  } finally { await context.close(); }
}

/** Astra R82 eleventh review M3: a leak-test booking with a lower-case, hyphenated wheel number. The heading is in Title Case, the
 *  wheel number exactly as stored: "Leak Test · Wheel syn-abc-007 · Fail". At e525311 it read "Wheel Syn-Abc-007". Also a
 *  letters-only wheel number, which no pattern could tell from a word. */
async function heading(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const leak = (n, wheelId) => ({ submission: { submissionId: H0.uuid(n), createdBy: 7, kind: 'LeakTest', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:30:00Z`, versions: [{ versionNo: 1, payload: { machineId: 1, wheelId, leakResult: 'Fail', castingDate: H0.date }, submittedBy: 7, submittedAt: `${H0.date}T07:30:00Z` }], decisions: [] },
    statusText: 'Pending For Verification', changesFromPrevious: [] });
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { shiftList: [leak(8951, 'syn-abc-007'), leak(8952, 'syn-wheel')] });
  try {
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    const heads = await page.locator('li.entry h3').allInnerTexts();
    assert.ok(heads.includes('Leak Test · Wheel syn-abc-007 · Fail'), 'the wheel number exactly as stored: ' + JSON.stringify(heads));
    assert.ok(heads.includes('Leak Test · Wheel syn-wheel · Fail'), 'a letters-only wheel number as stored: ' + JSON.stringify(heads));
    await shot(page, 'heading_wheel_number');
    assert.deepEqual(st.errors, []);
    console.log('  r82 eleventh M3: ' + heads.filter(h => /Leak/.test(h)).join(' | '));
  } finally { await context.close(); }
}

/** Astra R82 eleventh review L2: the walkthrough's approval helpers with a short deadline and a slow approval dialog (it opens after
 *  the deadline). The helper returns unproven, waits for its own steps to stop, and no dialog OK is clicked afterwards. A synthetic
 *  page; nothing is approved. At e525311 the dialog's OK was clicked after the helper had returned. */
async function approval_deadline(browser) {
  const W = require('./walkthrough.js');
  const page = await browser.newPage();
  try {
    await page.setContent(`<ul><li class="entry"><button type="button" id="ratify">Ratify &amp; approve</button></li></ul>
      <dialog id="dlg"><form method="dialog"><h2 id="dlgTitle">Ratify</h2><button id="dlgCancel" value="cancel">Cancel</button><button id="dlgOk" type="button">OK</button></form></dialog>`);
    await page.evaluate(() => {
      window.__ok = 0;
      document.getElementById('ratify').onclick = () => setTimeout(() => document.getElementById('dlg').show(), 2500);   // a slow dialog
      document.getElementById('dlgOk').onclick = () => { window.__ok++; document.getElementById('dlg').close(); };
    });
    const t0 = Date.now();
    const q = await W.approveQueue(page, null, { shop: 1, date: '2032-03-02', shift: 'S1' }, 1500, async () => [{ submission: { status: 'Submitted' } }]);
    const took = Date.now() - t0;
    assert.equal(q.ok, false, 'not proven empty');
    assert.equal(q.left, null, 'the queue is unproven when the time ran out');
    await page.waitForTimeout(3500);   // the slow dialog has opened by now
    assert.equal(await page.evaluate(() => window.__ok), 0, 'no approval OK clicked after the helper returned');
    // a dialog that is open before the deadline but reached after it is cancelled, not approved
    const ok = await W.dialogOk(page, null, Date.now() - 1);
    assert.equal(ok, false, 'past the deadline the dialog is cancelled');
    assert.equal(await page.evaluate(() => window.__ok), 0, 'nothing approved');
    console.log(`  r82 eleventh L2: deadline 1.5 s, helper returned after ${(took / 1000).toFixed(1)} s with the queue unproven; no OK clicked afterwards`);
  } finally { await page.close(); }
}

// ---------------------------------------------------------------------------------------------- Astra R82 twelfth review
const CANCELLED_KEPT = 'Cancelled. Nothing was sent. The request is kept on this tablet under "Pending rebooks".';

/** Astra R82 twelfth review M1 (rebook), with the Fable check's finding 1:
 *  A. Book again waits for another tab's rebook lock; Cancel is pressed; the lock is released. Nothing is sent to /rebook and nothing
 *     new is kept (the write, inside the lock, sees the Cancel). At 17d87b4 one POST /rebook was sent after the form had gone.
 *  B. Book again has kept its request and is checking the booking again (the read is held); Cancel is pressed; the read completes.
 *     Nothing is sent; the request keeps its number under "Pending rebooks", and the tablet says so. */
async function cancel_during_lock(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const r = H0.returnedView(8961, H0.mc, H0.date, 'S1', H0.mcReject, 'WrongDateShift');
  const id = r.submission.submissionId;
  const st = { errors: [] };
  // the server answers for the booking (still returned at version 1), so "Pending rebooks" shows the ordinary not-yet-booked state
  const { context, page } = await H0.makerPage(browser, base, st, { returned: [r], shiftList: [r], one: x => x === id ? { json: r } : null });
  try {
    // A: Cancel while the request waits for the lock
    let form = await openRebook(page);
    const lock = await page.evaluate(() => `rjwl-rb2-${location.host}-7`);
    await page.evaluate(n => { window.__held = new Promise(ok => navigator.locks.request(n, () => new Promise(rel => { window.__release = rel; ok(); }))); return window.__held; }, lock);
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, async () => (await page.evaluate(async n => (await navigator.locks.query()).pending.some(x => x.name === n), lock)), 'the request waits for the lock');
    await form.getByRole('button', { name: 'Cancel', exact: true }).click();
    await until(page, async () => !(await page.locator('#app form').count()), 'the form has gone');
    await page.evaluate(() => window.__release());
    await until(page, async () => !(await page.evaluate(async n => (await navigator.locks.query()).pending.some(x => x.name === n), lock)), 'the waiting write has run');
    await page.waitForTimeout(600);
    assert.equal(st.posts.filter(x => /\/rebook$/.test(x.path)).length, 0, 'A: nothing sent to /rebook after Cancel');
    assert.deepEqual(await H0.kept(page), {}, 'A: nothing new kept for a send cancelled while it waited for the lock');
    assert.ok(!(await page.locator('#toast').innerText().catch(() => '')).includes(CANCELLED_KEPT), 'A: no "kept" message (nothing was kept)');
    // B: Cancel while the request, already kept, is checked again (the second read of the saved entries is held)
    await page.evaluate(() => {
      const orig = Outbox.forOwner; window.__gated = 0; window.__resumed = false;
      const gate = new Promise(r => { window.__open = r; });
      Outbox.forOwner = function (...a) {
        if (/ambiguityNow/.test(new Error().stack || '') && Object.keys(localStorage).some(k => k.startsWith('rjwl.register.rb2.')) && !window.__gated++)   // the check after the request is kept
          return gate.then(() => orig.apply(this, a)).finally(() => { window.__resumed = true; });
        return orig.apply(this, a);
      };
    });
    form = await openRebook(page);
    await form.getByRole('button', { name: 'Book again' }).click();
    await until(page, () => page.evaluate(() => window.__gated > 0), 'the kept request is being checked again');
    const k = await H0.kept(page);
    assert.ok(k[id] && typeof k[id].id === 'string', 'B: the request is kept before the second check');
    await form.getByRole('button', { name: 'Cancel', exact: true }).click();
    await until(page, async () => !(await page.locator('#app form').count()), 'the form has gone');
    await page.evaluate(() => window.__open());
    await until(page, () => page.evaluate(() => window.__resumed), 'the held read has completed');
    await until(page, async () => (await page.locator('#toast').innerText().catch(() => '')).includes(CANCELLED_KEPT) || st.posts.some(x => /\/rebook$/.test(x.path)), 'the tablet says the request is kept, or it is sent');
    await page.waitForTimeout(600);
    assert.equal(st.posts.filter(x => /\/rebook$/.test(x.path)).length, 0, 'B: nothing sent to /rebook after Cancel');
    assert.equal((await H0.kept(page))[id].id, k[id].id, 'B: the kept request keeps its number');
    await until(page, async () => /Pending rebooks \(1\)/i.test(await page.locator('#app').innerText().catch(() => '')), 'listed under "Pending rebooks"');
    await shot(page, 'cancel_during_lock');
    assert.deepEqual(st.errors, []);
    console.log('  r82 twelfth M1: Cancel while waiting for the lock: nothing kept, nothing sent; Cancel after the request was kept: nothing sent, request ' + k[id].id.slice(0, 8) + ' kept under "Pending rebooks"');
  } finally { await context.close(); }
}

/** Astra R82 twelfth review M1 (correction): Save waits for this tablet's read of its saved entries; Cancel is pressed; the read then
 *  completes. Nothing is sent to /versions. At 17d87b4 one POST /versions was sent after the form had gone. */
async function cancel_during_read(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const r = H0.returnedView(8971, H0.mc, H0.date, 'S1', { ...H0.mcReject, quantity: 2 }, 'WrongQuantity');
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { returned: [r], shiftList: [r] });
  try {
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    await page.getByRole('button', { name: 'Correct', exact: true }).first().click();
    const form = page.locator('#app form');
    await form.locator('input[name=quantity]').waitFor({ timeout: 6000 });
    await form.locator('input[name=quantity]').fill('1');
    const note = form.locator('input[name=note]'); if (await note.count()) await note.fill('Recounted');
    // the check made at Save (ambiguityNow) is held until released; every other read goes through
    await page.evaluate(() => {
      const orig = Outbox.forOwner; window.__gated = 0; window.__resumed = false;
      const gate = new Promise(r => { window.__open = r; });
      Outbox.forOwner = function (...a) { if (/ambiguityNow/.test(new Error().stack || '') && !window.__gated++) return gate.then(() => orig.apply(this, a)).finally(() => { window.__resumed = true; }); return orig.apply(this, a); };
    });
    await form.locator('button[type=submit]').click();
    await until(page, () => page.evaluate(() => window.__gated > 0), 'Save waits for the read');
    await form.getByRole('button', { name: 'Cancel', exact: true }).click();
    await until(page, async () => !(await page.locator('#app form').count()), 'the form has gone');
    await page.evaluate(() => window.__open());
    await until(page, () => page.evaluate(() => window.__resumed), 'the held read has completed');   // Fable check finding 7
    await page.waitForTimeout(800);
    assert.equal(st.posts.filter(x => /\/versions$/.test(x.path)).length, 0, 'no correction sent after Cancel');
    await shot(page, 'cancel_during_read');
    assert.deepEqual(st.errors, []);
    console.log('  r82 twelfth M1: Cancel while the correction waited for the read: nothing sent');
  } finally { await context.close(); }
}

/** Astra R82 twelfth review L2: a wheel number that is also an interface word ("wheel"). Only the inserted value is kept as supplied;
 *  the label before it is in Title Case: "Leak Test · Wheel wheel · Fail". At 17d87b4 it read "Leak Test · wheel wheel · Fail". */
async function heading_label(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const leak = (n, wheelId) => ({ submission: { submissionId: H0.uuid(n), createdBy: 7, kind: 'LeakTest', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:30:00Z`, versions: [{ versionNo: 1, payload: { machineId: 1, wheelId, leakResult: 'Fail', castingDate: H0.date }, submittedBy: 7, submittedAt: `${H0.date}T07:30:00Z` }], decisions: [] },
    statusText: 'Pending For Verification', changesFromPrevious: [] });
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { shiftList: [leak(8981, 'wheel'), leak(8982, 'fail')] });
  try {
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    const heads = await page.locator('li.entry h3').allInnerTexts();
    assert.ok(heads.includes('Leak Test · Wheel wheel · Fail'), 'the label in Title Case, the wheel number as supplied: ' + JSON.stringify(heads));
    assert.ok(heads.includes('Leak Test · Wheel fail · Fail'), 'a wheel number equal to a later word: ' + JSON.stringify(heads));
    await shot(page, 'heading_label');
    assert.deepEqual(st.errors, []);
    console.log('  r82 twelfth L2: ' + heads.filter(h => /Leak/.test(h)).join(' | '));
  } finally { await context.close(); }
}

/** Astra R82 twelfth review L1: the approval dialog is open at once, but its OK stays disabled for 1.8 s; the deadline is 1 s. The
 *  helper returns soon after the deadline, the dialog is cancelled and no OK is clicked later. The server read and the filter are
 *  bounded by the deadline too. A synthetic page; nothing is approved. At 17d87b4 the OK was clicked 1,059 ms after the deadline. */
async function approval_actionable(browser) {
  const W = require('./walkthrough.js');
  const http = require('node:http');
  const page = await browser.newPage();
  const hang = http.createServer(() => { });   // a server that never answers
  try {
    await page.setContent(`<ul><li class="entry"><button type="button" id="ratify">Ratify &amp; approve</button></li></ul>
      <dialog id="dlg"><form method="dialog"><h2 id="dlgTitle">Ratify</h2><button id="dlgCancel" value="cancel">Cancel</button><button id="dlgOk" type="button" disabled>OK</button></form></dialog>`);
    await page.evaluate(() => {
      window.__ok = [];
      document.getElementById('ratify').onclick = () => { document.getElementById('dlg').show(); setTimeout(() => { document.getElementById('dlgOk').disabled = false; }, 1800); };
      document.getElementById('dlgOk').onclick = () => { window.__ok.push(Date.now()); document.getElementById('dlg').close(); };
    });
    const t0 = Date.now(), end = t0 + 1000;
    const q = await W.approveQueue(page, null, { shop: 1, date: '2032-03-02', shift: 'S1' }, 1000, async () => [{ submission: { status: 'Submitted' } }]);
    const back = Date.now();
    assert.equal(q.ok, false, 'not proven empty');
    assert.equal(q.left, null, 'the queue is unproven when the time ran out');
    assert.ok(back - end < 1500, `the helper returned ${back - end} ms after the deadline`);   // the real proof is that no OK is clicked
    assert.equal(await page.evaluate(() => document.getElementById('dlg').open), false, 'the dialog was cancelled');
    await page.waitForTimeout(2000);   // OK became usable at 1.8 s
    assert.deepEqual(await page.evaluate(() => window.__ok), [], 'no approval OK clicked');
    // the server read: cut off at its deadline
    await new Promise(r => hang.listen(0, '127.0.0.1', r));
    const r0 = Date.now();
    const l = await W.listBy('synthetic', { shopId: 1 }, r0 + 800, `http://127.0.0.1:${hang.address().port}`);
    const rt = Date.now() - r0;
    assert.equal(l, null, 'a read that does not answer in time leaves the queue unproven');
    assert.ok(rt < 2300, `the read stopped ${rt} ms after it began (deadline 800 ms)`);
    // the filter: every action bounded (this page has no tabs, so the first click can never be made)
    const f0 = Date.now();
    const fe = await W.qmFilter(page, 'review', { shop: 1 }, f0 + 700).then(() => null, e => e);
    const ft = Date.now() - f0;
    assert.ok(fe, 'the filter stops at its deadline');
    assert.ok(ft < 2200, `the filter stopped ${ft} ms after it began (deadline 700 ms)`);
    console.log(`  r82 twelfth L1: OK usable only after the deadline: helper back ${back - end} ms after it, dialog cancelled, no OK clicked; read stopped at ${rt} ms (deadline 800), filter at ${ft} ms (deadline 700)`);
  } finally { await page.close(); hang.close(); }
}

/** Astra R82 thirteenth review M1: an ordinary production entry of 47; Save, then Cancel while the tablet stores it. (a) The store
 *  succeeds: the entry is kept, sent once, and the shift screen stays. (b) The store fails: the form is gone, so the person is told
 *  the entry was not saved or sent and is asked to enter it again (never "your values are still here"), and a note stays on the
 *  shift screen until they press "I have entered it again". At dd113c8 (b) showed "Your values are still here. Try Save again". */
async function save_failed_after_cancel(browser, base) {
  const station = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Production'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
  for (const stored of [true, false]) {
    const st = { errors: [] };
    const { context, page } = await H.makerPage(browser, base, st, { stations: [station], submit: () => null });
    try {
      const form = page.locator('#app form');
      const sent = () => st.posts.filter(p => p.path.endsWith('/submissions'));
      await page.locator('.actions button').filter({ hasText: 'Production count' }).first().click();
      await form.locator('button[type=submit]').waitFor({ timeout: 6000 });
      await form.locator('input[name=machineId]').first().check();
      await form.locator('input[name=produced]').fill('47');
      await form.locator('select[name=modelId]').selectOption({ label: 'SYN-MODEL-A' });
      // the tablet's store waits until released; released with false, it fails as a storage failure does
      await page.evaluate(() => {
        const orig = Outbox.save; window.__saves = 0;
        const gate = new Promise(r => { window.__release = r; });
        Outbox.save = function (...a) { window.__saves++; return gate.then(ok => ok ? orig.apply(this, a) : Promise.reject(new Error('synthetic storage failure'))); };
      });
      await form.locator('button[type=submit]').click();
      await until(page, () => page.evaluate(() => window.__saves > 0), 'Save waits for the store');
      await form.getByRole('button', { name: 'Cancel', exact: true }).click();
      await until(page, async () => !(await page.locator('#app form').count()), 'the form has gone');
      await page.evaluate(ok => window.__release(ok), stored);
      const card = page.locator('section[aria-labelledby=notSavedTitle]');
      if (stored) {
        await until(page, () => sent().length === 1, 'the saved entry is sent');
        assert.equal(sent()[0].body.payload.produced, 47, 'the entry of 47 is sent');
        await page.waitForTimeout(500);
        assert.equal(sent().length, 1, 'sent once');
        assert.equal(await page.locator('#app form').count(), 0, 'no next form opened over the screen');
        assert.ok(await page.locator('#actTitle').isVisible(), 'the shift screen stays');
        assert.equal(await card.count(), 0, 'no "not saved" note');
        console.log('  r82 thirteenth M1 (a): store succeeded after Cancel: entry kept, sent once, shift screen kept');
      } else {
        await card.waitFor({ timeout: 6000 });
        const text = await card.innerText();
        assert.match(text, /An Entry Was Not Saved/i, 'the note says an entry was not saved');
        assert.match(text, /This entry was not saved or sent\. Enter it again only in the shift shown here\. If that shift has ended, or the problem continues, write it on the paper slip and inform the Section Incharge\./);
        assert.match(text, /Production · SYN-M1: 47\n[^]*Machining · .+ · shift S1\n+Save pressed at /, 'the note names the entry (machine and count), its station, day and shift, and the press time: ' + JSON.stringify(text));
        const toast = await page.locator('#toast').innerText();
        assert.match(toast, /This entry was not saved or sent\. Enter it again only in the shift shown here/, 'the message on screen asks for the entry again');
        assert.doesNotMatch(await page.locator('#app').innerText() + toast, /Your values are still here|Try Save again/, 'never "your values are still here" once the form is gone');
        await page.waitForTimeout(500);
        assert.equal(sent().length, 0, 'nothing sent');
        assert.doesNotMatch(await page.locator('section[aria-labelledby=listTitle]').innerText(), /: 47/, 'nothing of it kept on the tablet');
        await shot(page, 'save_failed_after_cancel');
        // the note stays when the shift screen is drawn again, and goes when the person says it was entered again
        await page.locator('.actions button').filter({ hasText: 'Production count' }).first().click();
        await form.getByRole('button', { name: 'Cancel', exact: true }).click();
        await page.locator('#actTitle').waitFor({ timeout: 6000 });
        assert.equal(await card.count(), 1, 'the note stays when the shift screen is drawn again');
        await card.getByRole('button', { name: 'I have entered it again' }).click();
        assert.equal(await card.count(), 0, 'the note goes once the person has entered it again');
        console.log('  r82 thirteenth M1 (b): store failed after Cancel: "' + text.split('\n').find(l => /not saved or sent/.test(l)) + '" (kept on the shift screen until confirmed), nothing sent or kept');
      }
      assert.deepEqual(st.errors, []);
    } finally { await context.close(); }
  }
}

/** Astra R82 thirteenth review L1: a grouped rework whose operation the catalogue no longer lists is shown by its code as stored
 *  ("bore"); a name the catalogue gives is a label in Title Case. At dd113c8: "Rework · Bore × 1 Operation". */
async function operation_fallback(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const rework = (n, reworkOperation, operations) => ({ submission: { submissionId: H0.uuid(n), createdBy: 7, kind: 'Rework', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:30:00Z`, versions: [{ versionNo: 1, payload: { reworkStage: 'G12', reworkOperation, operations, bookingPoint: 'G12' }, submittedBy: 7, submittedAt: `${H0.date}T07:30:00Z` }], decisions: [] },
    statusText: 'Pending For Verification', changesFromPrevious: [] });
  const cat = { ...H0.catalogue, [H0.mc.code]: [...H0.catalogue[H0.mc.code], { category: 'ReworkOperation', stage: 'G12', operation: 'GRP', name: 'grind and polish' }] };
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { cat, shiftList: [rework(8991, 'bore', 1), rework(8992, 'GRP', 2)] });
  try {
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    const heads = await page.locator('li.entry h3').allInnerTexts();
    assert.ok(heads.includes('Rework · bore × 1 Operation'), 'an operation the catalogue does not list: its code as stored: ' + JSON.stringify(heads));
    assert.ok(heads.includes('Rework · Grind and Polish × 2 Operations'), 'a catalogue name: a label in Title Case: ' + JSON.stringify(heads));
    await shot(page, 'operation_fallback');
    assert.deepEqual(st.errors, []);
    console.log('  r82 thirteenth L1: ' + heads.filter(h => /Rework/.test(h)).join(' | '));
  } finally { await context.close(); }
}

/** Astra R82 thirteenth review L2: a wheel number and remarks holding the characters U+E000 and U+E001 (which R82 used as marks)
 *  are shown exactly as stored, in the heading and in the remarks line. At dd113c8 both characters disappeared. */
async function marker_data(browser, base) {
  const H0 = require('./r58_workflow.js').helpers;
  const leak = (n, wheelId, remarks) => ({ submission: { submissionId: H0.uuid(n), createdBy: 7, kind: 'LeakTest', stationCode: H0.mc.code, shopId: 2, productionDate: H0.date, shiftCode: 'S1', status: 'Submitted', currentVersion: 1,
    createdAt: `${H0.date}T07:30:00Z`, versions: [{ versionNo: 1, payload: { machineId: 1, wheelId, leakResult: 'Fail', castingDate: H0.date, remarks }, submittedBy: 7, submittedAt: `${H0.date}T07:30:00Z` }], decisions: [] },
    statusText: 'Pending For Verification', changesFromPrevious: [] });
  const cases = [['SYNW-7', 'note a'], ['SYNW-8', 'note b'], ['syn', 'x y z']];
  const st = { errors: [] };
  const { context, page } = await H0.makerPage(browser, base, st, { shiftList: cases.map(([w, r], i) => leak(8995 + i, w, r)) });
  try {
    await page.locator('section[aria-labelledby=boardTitle]').waitFor({ timeout: 8000 });
    const heads = await page.locator('li.entry h3').allInnerTexts();
    const texts = await page.locator('li.entry').allInnerTexts();
    const esc = x => JSON.stringify(x);
    for (const [w, r] of cases) {
      assert.ok(heads.includes(`Leak Test · Wheel ${w} · Fail`), 'wheel number as stored: ' + esc(w) + ' in ' + esc(heads));
      assert.ok(texts.some(t => t.includes(`Remarks: ${r}`)), 'remarks as stored: ' + esc(r));
    }
    assert.deepEqual(st.errors, []);
    console.log('  r82 thirteenth L2: wheel numbers ' + cases.map(c => esc(c[0])).join(', ') + ' and their remarks shown as stored');
  } finally { await context.close(); }
}

/** Astra R82 fourteenth review: a production entry of 47 at SYN-M1 (Machining, shift S1) whose store is held after Save and then
 *  fails after Cancel. `before` runs in the page before Save (a clock that can be moved on, say). Returns the page with its card. */
const NS_STATION = { code: 'MC-SYN', name: 'Machining', shopId: 2, stage: 'MC', kinds: ['Production'], machines: [{ id: 1, code: 'SYN-M1', name: 'Synthetic machine 1' }] };
const nsCard = page => page.locator('section[aria-labelledby=notSavedTitle]');
async function failAfterCancel(page, { skewMs = 0 } = {}) {
  const form = page.locator('#app form');
  await page.locator('.actions button').filter({ hasText: 'Production count' }).first().click();
  await form.locator('button[type=submit]').waitFor({ timeout: 6000 });
  await form.locator('input[name=machineId]').first().check();
  await form.locator('input[name=produced]').fill('47');
  await form.locator('select[name=modelId]').selectOption({ label: 'SYN-MODEL-A' });
  await page.evaluate(() => {
    const orig = Outbox.save; window.__saves = 0;
    const gate = new Promise(r => { window.__release = r; });
    Outbox.save = function (...a) { window.__saves++; return gate.then(ok => ok ? orig.apply(this, a) : Promise.reject(new Error('synthetic storage failure'))); };
    // a clock that can be moved on while the store waits (the browser's own Date, shifted)
    if (!window.__D) { const D = window.__D = Date; window.__skew = 0; window.Date = class extends D { constructor(...a) { if (a.length) super(...a); else super(D.now() + window.__skew); } static now() { return D.now() + window.__skew; } }; }
  });
  const hm = () => page.evaluate(() => new Date().toLocaleTimeString(I18N.locale(), { hour: '2-digit', minute: '2-digit' }));
  const pressed = [await hm()];
  await form.locator('button[type=submit]').click();
  pressed.push(await hm());
  await until(page, () => page.evaluate(() => window.__saves > 0), 'Save waits for the store');
  await form.getByRole('button', { name: 'Cancel', exact: true }).click();
  await until(page, async () => !(await page.locator('#app form').count()), 'the form has gone');
  await page.evaluate(ms => { window.__skew = ms; }, skewMs);
  const failed = await hm();
  await page.evaluate(() => window.__release(false));
  await nsCard(page).waitFor({ timeout: 6000 });
  return { pressed, failed };
}
/** the place line of the one warning: "Machining · <day> · shift S1" */
const placeLine = async page => (await nsCard(page).innerText()).split('\n').find(l => /^Machining · /.test(l)) || '';

/** Astra R82 fourteenth review M1, L1: the warning names the station, production day and shift it was opened for and the time Save
 *  was pressed (the clock moved on 10 minutes while the store waited: the press time, not the failure time). The shift is then
 *  changed to S2 and the language switched (a reload) both ways: the warning stays, still naming shift S1, in Hindi and in English.
 *  Another person signed in on this tablet never sees it; the same person signed in again does. At 0d13082: no day or shift, the
 *  failure time, and the warning gone after the language switch. */
async function failed_entry_context(browser, base) {
  const st = { errors: [] };
  const { context, page } = await H.makerPage(browser, base, st, { stations: [NS_STATION], submit: () => null,
    init: () => { const u = localStorage.getItem('__r82_as'); if (u) sessionStorage.setItem('qr.register.session', JSON.stringify({ userId: Number(u), token: 'synthetic', role: 'Inspector', gen: '0' })); } });
  try {
    const { pressed, failed } = await failAfterCancel(page, { skewMs: 10 * 60 * 1000 });
    const card = nsCard(page);
    let text = await card.innerText();
    assert.match(text, /Production · SYN-M1: 47/, 'the entry: kind, machine and count');
    const place = await placeLine(page);
    assert.match(place, /^Machining · .+ · shift S1$/, 'station, production day and shift: ' + JSON.stringify(text));
    const at = (text.match(/Save pressed at (.+)/) || [])[1];
    assert.ok(pressed.includes(at), `Save pressed at the press (${pressed.join(' or ')}), not at the failure (${failed}): ${at}`);
    assert.match(text, /New Entry|New entry/, 'a new entry, not a correction');
    assert.notEqual(at, failed, 'not the time of the failure');
    assert.match(text, /Enter it again only in the shift shown here\. If that shift has ended, or the problem continues, write it on the paper slip and inform the Section Incharge\./);
    assert.equal(await card.getByRole('button', { name: 'Recorded on paper and informed the Section Incharge' }).count(), 1, 'the paper-slip outcome is offered');
    console.log(`  r82 fourteenth M1/L1: "${place}", Save pressed at ${at} (failed at ${failed})`);
    // the shift changes to S2 and the language is switched (the page reloads): the warning stays and names shift S1
    const ctx = await page.evaluate(() => fetch('/api/register/context').then(r => r.json()));
    ctx.calendar.currentShift = 'S2'; Object.assign(ctx.context.openShift, { id: 'stint-r82-s2', shiftCode: 'S2', startedAt: ctx.context.openShift.productionDate + 'T18:00:00Z' });
    await page.route('**/api/register/context', route => route.fulfill({ json: ctx }));
    await page.locator('#lang').click();
    await page.waitForLoadState('load');
    await card.waitFor({ timeout: 8000 });
    const hi = await card.innerText();
    assert.match(hi, /एक एंट्री सेव नहीं हुई/, 'shown again in Hindi after the language switch');
    assert.match(hi, /S1/, 'still names shift S1 in Hindi');
    await page.locator('#lang').click();
    await page.waitForLoadState('load');
    await card.waitFor({ timeout: 8000 });
    await page.locator('#actTitle').waitFor({ timeout: 8000 });
    assert.match(await placeLine(page), /· shift S1$/, 'English again: still shift S1');
    { const app = await page.locator('#app').innerText(); assert.match(app, /shift S2/i, 'while the shift open now is S2: ' + JSON.stringify(app.slice(0, 600))); }
    text = await card.innerText();
    assert.ok(text.includes('Save pressed at ' + at), 'the same press time after two reloads');
    console.log('  r82 fourteenth M1: after the change to shift S2 and EN→HI→EN reloads the warning stays: "' + await placeLine(page) + '"');
    // another person on this tablet never sees it; the same person signed in again does
    await page.evaluate(() => localStorage.setItem('__r82_as', '8'));
    await page.reload(); await page.locator('#actTitle').waitFor({ timeout: 8000 });
    assert.equal(await card.count(), 0, 'another person never sees the warning');
    await page.evaluate(() => localStorage.removeItem('__r82_as'));
    await page.reload(); await card.waitFor({ timeout: 8000 });
    console.log('  r82 fourteenth answer 2: another person: no warning; the same person again: the warning');
    await shot(page, 'failed_entry_context');
    await page.waitForTimeout(300);
    assert.equal(st.posts.filter(p => p.path.endsWith('/submissions')).length, 0, 'nothing sent');
    assert.deepEqual(st.errors, []);
  } finally { await context.close(); }
}

/** Astra R82 fourteenth review M1 (handover): after the failure the handover screen shows the warning, says the entry of this shift
 *  was not saved, and keeps "Close my shift" off; "Recorded on paper and informed the Quality Manager" removes it (from the tablet
 *  too) and Close is on again. At 0d13082 the handover showed nothing and Close was on. */
async function failed_entry_handover(browser, base) {
  const st = { errors: [] };
  const { context, page } = await H.makerPage(browser, base, st, { stations: [NS_STATION], submit: () => null });
  try {
    await failAfterCancel(page);
    await page.getByRole('button', { name: 'Hand Over / Close My Shift' }).or(page.getByRole('button', { name: 'Hand over / close my shift' })).first().click();
    const close = page.getByRole('button', { name: 'Close my shift', exact: true });
    await close.waitFor({ timeout: 8000 });
    const card = nsCard(page);
    assert.equal(await card.count(), 1, 'the warning is on the handover screen');
    assert.match(await page.locator('#closeNotSaved').innerText(), /1 entry of this shift was not saved on this tablet/, 'the handover says so');
    assert.ok(await close.isDisabled(), 'Close my shift is off while the warning is unresolved');
    await shot(page, 'failed_entry_handover');
    await card.getByRole('button', { name: 'Recorded on paper and informed the Section Incharge' }).click();
    await until(page, async () => !(await nsCard(page).count()) && !(await page.locator('#closeNotSaved').count()), 'the warning goes');
    await until(page, async () => (await page.getByRole('button', { name: 'Close my shift', exact: true }).count()) === 1 && !(await page.getByRole('button', { name: 'Close my shift', exact: true }).isDisabled()), 'Close is on again');
    assert.equal(await page.evaluate(() => Object.keys(localStorage).filter(k => k.startsWith('rjwl.register.ns1.')).map(k => JSON.parse(localStorage.getItem(k)).length).reduce((a, b) => a + b, 0)), 0, 'nothing kept on the tablet');
    assert.equal(st.posts.filter(p => p.path.endsWith('/submissions')).length, 0, 'nothing sent');
    assert.deepEqual(st.errors, []);
    console.log('  r82 fourteenth M1 (handover): warning shown, Close off; after "Recorded on paper and informed the Section Incharge" Close on');
  } finally { await context.close(); }
}

/** Astra R82 fourteenth review answer 2: when the tablet cannot keep the warning (its storage refuses), the card says so and asks
 *  for the paper slip now; it is shown on this page only. */
async function failed_entry_not_kept(browser, base) {
  const st = { errors: [] };
  const { context, page } = await H.makerPage(browser, base, st, { stations: [NS_STATION], submit: () => null });
  try {
    await page.locator('#actTitle').waitFor({ timeout: 8000 });
    await page.evaluate(() => { const set = Storage.prototype.setItem; Storage.prototype.setItem = function (k, v) { if (String(k).startsWith('rjwl.register.ns1.')) throw new Error('synthetic quota'); return set.call(this, k, v); }; });
    await failAfterCancel(page);
    const text = await nsCard(page).innerText();
    assert.match(text, /This tablet could not keep this note: it goes when the page is reloaded\. Write the entry on the paper slip now\./);
    assert.match(await placeLine(page), /· shift S1$/);
    assert.deepEqual(st.errors, []);
    console.log('  r82 fourteenth answer 2 (no storage): the card says it is not kept and asks for the paper slip now');
  } finally { await context.close(); }
}

/** Astra R82 fourteenth review M2: a refused production entry of 40 on this tablet is corrected to 47; the tablet's replace is held,
 *  Cancel is pressed, then: (a) the store fails: the correction warning, the 40 kept; (b) the 40 is removed meanwhile (another tab):
 *  "This entry has changed or is no longer on this tablet. Your correction was not saved ...", never "already saved"; (c) a newer
 *  version of the register takes over: "Reload the register, find the original entry and correct it again", the 40 kept. Nothing is
 *  sent in any case. At 0d13082 (b) said "This correction was already saved" and (c) "Reload this page, then enter it again". */
async function failed_correction_variants(browser, base) {
  const id = require('./r58_workflow.js').helpers.uuid(9141), fails = [];
  for (const [name, how, expect, keep] of [
    ['store failed', 'fail', /This correction was not saved or sent\. The entry it corrects is still on this tablet; please correct it again\./, 40],
    ['original removed meanwhile', 'gone', /This entry has changed or is no longer on this tablet\. Your correction was not saved\. Check your entries before trying again\. If you are unsure, ask the Section Incharge\./, null],
    ['newer register version', 'outdated', /This correction was not saved\. Reload the register, find the original entry and correct it again\. If you cannot find it, ask the Section Incharge\./, 40]]) {
    const st = { errors: [] };
    const { context, page } = await H.makerPage(browser, base, st, { stations: [NS_STATION], submit: () => null });
    try {
      await page.locator('#actTitle').waitFor({ timeout: 8000 });
      await page.evaluate(([id, date]) => Outbox.put({ id, owner: Outbox.ownerKey(7), server: location.origin, userId: 7, visit: 'stint-r58', kind: 'Production', stationCode: 'MC-SYN', shopId: 2, productionDate: date, shiftCode: 'S1',
        payload: { machineId: 1, produced: 40, modelId: 1 }, savedAt: new Date().toISOString(), rev: 'r-9141', state: 'refused', attempts: 1, lastError: 'Synthetic: refused by the server.' }), [id, H.date]);
      await page.reload();
      const fix = page.getByRole('button', { name: 'Correct and send again' }).first();
      await fix.waitFor({ timeout: 8000 });
      await fix.click();
      const form = page.locator('#app form');
      await form.locator('input[name=produced]').waitFor({ timeout: 6000 });
      await form.locator('input[name=produced]').fill('47');
      await page.evaluate(() => {
        const orig = Outbox.replace; window.__reps = 0;
        const gate = new Promise(r => { window.__release = r; });
        Outbox.replace = function (...a) { window.__reps++; return gate.then(how => how === 'gone' ? Outbox.del(a[0]).then(() => orig.apply(this, a))
          : how === 'outdated' ? (Outbox.isOutdated = () => true, Promise.reject(new Error('synthetic: a newer version took over'))) : Promise.reject(new Error('synthetic storage failure'))); };
      });
      await form.locator('button[type=submit]').click();
      await until(page, () => page.evaluate(() => window.__reps > 0), 'the correction waits for the store');
      await form.getByRole('button', { name: 'Cancel', exact: true }).click();
      await until(page, async () => !(await page.locator('#app form').count()), 'the form has gone');
      await page.evaluate(how => window.__release(how), how);
      const card = nsCard(page);
      await card.waitFor({ timeout: 6000 });
      const text = await card.innerText(), toast = await page.locator('#toast').innerText();
      assert.match(toast, expect, name + ': said on screen');
      assert.match(text, expect, name + ': the instruction');
      assert.match(text, /Correction of an Entry on This Tablet|Correction of an entry on this tablet/, name + ': a correction');
      assert.doesNotMatch(text + toast, /already saved|enter it again|Enter it again/, name + ': never "already saved", never a fresh entry');
      const left = await page.evaluate(id => Outbox.forOwner(Outbox.ownerKey(7)).then(x => x.filter(o => o.id === id).map(o => o.payload.produced)), id);
      assert.deepEqual(left, keep === null ? [] : [keep], name + ': the original on the tablet');
      await page.waitForTimeout(300);
      assert.equal(st.posts.length, 0, name + ': nothing sent');
      if (how === 'gone') {
        // the entries on screen are read again: the removed 40 is no longer listed
        await until(page, async () => !/Production · SYN-M1: 40/.test(await page.locator('#app').innerText()), 'the list shows what the tablet holds now');
        await shot(page, 'failed_correction_changed');
      }
      assert.deepEqual(st.errors, []);
      console.log(`  r82 fourteenth M2 (${name}): "${text.split('\n').find(l => expect.test(l))}"; original ${keep === null ? 'gone' : keep}`);
    } catch (e) {
      // every case is run; a failure is reported with what the screen said
      const said = await page.locator('#toast').innerText().catch(() => '');
      fails.push(`${name}: ${String(e.message).split('\n')[0]} | on screen: "${said}"`);
    } finally { await context.close(); }
  }
  assert.deepEqual(fails, [], fails.join('\n'));
}

const checks = { current_versions, duplicate_decisions, repeated_ids, repeated_across_rows, repeated_across_pages, repeated_after_refresh, l1_programmatic_value, individual_decisions, m1_rejection_casting_date, m2_booking_time, l1_validity_ownership, l1_range_order_wording,
  queue_boundary, capped_refresh, operator_summaries, m4_text_at_save, hindi_composed_labels,
  form_at_save, hidden_repeat_member, one_level_status, outbox_ambiguous, operator_numbers,
  shifted_repeat, outbox_history, returned_case, machine_board_confirm,
  receipt_ambiguous, amended_history, row_total, board_capped, zero_unreadable,
  later_booking, visible_hold,
  change_station, correct_recheck, returned_twice, held_confirmation, waiting_chips,
  during_lock, read_error_correct, read_error_rebook, fresh_start, heading, approval_deadline,
  cancel_during_lock, cancel_during_read, heading_label, approval_actionable,
  save_failed_after_cancel, operation_fallback, marker_data,
  failed_entry_context, failed_entry_handover, failed_entry_not_kept, failed_correction_variants };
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
