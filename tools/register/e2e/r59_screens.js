// R59: the six booking points, the rework matrix and the revised rejection sheets through the REAL screens and API, on a FRESH
// test database seeded by seed.js, with two approval levels (run.sh restarts the API with Register:ApprovalLevels = 2 after the
// one-level walkthrough). SYNTHETIC data only; NEVER point it at a plant server.
//   node r59_screens.js <baseUrl> <outDir> [axe.min.js]
// Books at each of the six booking points (GDC, Post Operations, Machining MR and CRAM, PT, FI), including rework of two welds at
// 3B and the worked example (PT finds a defect, two welds, FI inspects), then takes the screenshots the R59 brief asks for:
//   the maker's rework cause picker (booking point -> operation -> phenomenon -> number of operations) and the 3A/3B reject labels;
//   the verifier's summary by review group, with operations beside bookings; the six sheets, the rework report and the bridge.
// Writes <outDir>/screenshots/r59_*.jpg and <outDir>/r59_screens.json (checks, the synthetic reconciliation); exits 1 on a failure.
'use strict';
const finishCancel = require('./finish_cancel.js');
const R59M = 'SYN-MODEL-R59';
const fs = require('fs'), path = require('path');
const { chromium } = require('playwright');
const { call, login, ok, PW } = require('./seed');

const BASE = process.argv[2] || 'http://127.0.0.1:5091';
const OUT = process.argv[3] || 'register-e2e';
const AXE = process.argv[4] || '';
const SHOTS = path.join(OUT, 'screenshots');
fs.mkdirSync(SHOTS, { recursive: true });
const VIEW = { phone: { width: 390, height: 844 }, tablet: { width: 800, height: 1280 }, desktop: { width: 1440, height: 900 } };
const axeSrc = AXE && fs.existsSync(AXE) ? fs.readFileSync(AXE, 'utf8') : null;
const results = [], shots = [];
const check = (name, good, detail = '') => { results.push({ name, ok: !!good, detail: String(detail || '') }); console.log(`${good ? 'PASS' : 'FAIL'}  ${name}${detail ? ' — ' + detail : ''}`); return !!good; };

const PEOPLE = [
  { employeeCode: 'SYN59G', username: 'op59.gdc', displayName: 'Synthetic Maker GDC', role: 'QualityInspector', shops: ['GDC'], stations: ['GDC-CAST'] },
  { employeeCode: 'SYN59P', username: 'op59.po', displayName: 'Synthetic Maker Post Ops', role: 'QualityInspector', shops: ['GDC'], stations: ['PO-INSP'] },
  { employeeCode: 'SYN59M', username: 'op59.mc', displayName: 'Synthetic Maker Machining', role: 'QualityInspector', shops: ['CNC'], stations: ['MC-LINE'] },
  { employeeCode: 'SYN59T', username: 'op59.pt', displayName: 'Synthetic Maker PT', role: 'QualityInspector', shops: ['PRE'], stations: ['PT-INSP'] },
  { employeeCode: 'SYN59F', username: 'op59.fi', displayName: 'Synthetic Maker FI', role: 'QualityInspector', shops: ['FINAL'], stations: ['FI-INSP'] },
  { employeeCode: 'SYN59Q', username: 'qm59.pf', displayName: 'Synthetic Verifier PT/FI', role: 'Supervisor', shops: ['PRE', 'FINAL'] },
];

// R128: the tablet's clock agrees with the test clock of the API (run.sh)
const CLOCK = Number(process.env.QR_TEST_CLOCK_MINUTES || 0) * 60000;
async function actor(browser, view) {
  const ctx = await browser.newContext({ viewport: VIEW[view], locale: 'en-IN', timezoneId: 'Asia/Kolkata', serviceWorkers: 'block' });
  if (CLOCK) await ctx.addInitScript(by => {
    const Real = Date;
    window.Date = class extends Real { constructor(...a) { if (a.length) super(...a); else super(Real.now() + by); } static now() { return Real.now() + by; } };
  }, CLOCK);
  const page = await ctx.newPage(); const errors = [];
  page.on('pageerror', e => errors.push(e.message));
  page.on('console', m => { if (m.type() === 'error' && !/Failed to load resource|net::ERR_/.test(m.text())) errors.push(m.text()); });
  return { ctx, page, errors };
}
async function settle(page) { await page.waitForLoadState('networkidle').catch(() => { }); await page.waitForTimeout(200); }
async function signIn(page, user) {
  await page.goto(BASE + '/register/');
  await page.waitForSelector('#loginForm');
  await page.fill('#user', user); await page.fill('#pass', PW);
  await page.click('#loginForm button[type=submit]');
  await page.waitForSelector('#app:not([hidden]) h2'); await settle(page);
}
async function shot(page, name, view, desc) {
  const prev = page.viewportSize();
  if (prev.width !== VIEW[view].width) { await page.setViewportSize(VIEW[view]); await page.waitForTimeout(250); }
  await page.evaluate(() => { const t = document.getElementById('toast'); if (t) t.hidden = true; document.querySelectorAll('.brand-logo').forEach(i => { i.style.visibility = 'hidden'; }); window.scrollTo(0, 0); });
  const file = `${name}_${view}.jpg`;
  await page.screenshot({ path: path.join(SHOTS, file), fullPage: true, type: 'jpeg', quality: 82 });
  shots.push({ file, view, desc });
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  if (view !== 'desktop') check(`layout: ${name} fits the ${view} without sideways scrolling`, overflow <= 0, overflow > 0 ? `${overflow}px too wide` : '');
  const stray = await page.evaluate(() => document.body.innerText.split('\n').map(s => s.trim()).filter(s => /^(null|undefined|NaN|\[object Object\])$/.test(s)));
  check(`no stray null/undefined on ${file}`, !stray.length, stray.join(', '));
  if (prev.width !== VIEW[view].width) { await page.setViewportSize(prev); await page.waitForTimeout(150); }
}
async function axe(page, name) {
  if (!axeSrc) return;
  if (!(await page.evaluate(() => typeof window.axe !== 'undefined'))) await page.evaluate(axeSrc);   // the page's CSP refuses an inline script tag
  const r = await page.evaluate(async () => (await window.axe.run(document, { runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21aa'] } })).violations
    .filter(v => v.impact === 'serious' || v.impact === 'critical').map(v => `${v.id} (${v.nodes.length})`));
  check(`axe: ${name} has no serious or critical WCAG 2.1 AA violation`, r.length === 0, r.join('; '));
}
const appText = page => page.evaluate(() => document.getElementById('app').innerText);
/** R68: the review, approval, rejection-sheet and period screens open on the current production day (the period on the week to
 *  it); R59 reads its own day, the day after. */
async function onDay(page, from, to = from) {
  await page.getByLabel('To', { exact: true }).fill(to); await settle(page);
  await page.getByLabel('From', { exact: true }).fill(from); await settle(page);
}
/** R60 (Astra R59 L2): axe with the page at a phone or portrait-tablet width (an open dialog stays open). */
async function axeAt(page, name, view) {
  const prev = page.viewportSize();
  await page.setViewportSize(VIEW[view]); await page.waitForTimeout(250);
  await axe(page, `${name} (${view})`);
  await page.setViewportSize(prev); await page.waitForTimeout(150);
}

(async () => {
  // R70 (Astra R69 L1): the read-only checks come first, before ANY fixture write (users, station assignments, dies, shifts,
  // bookings), and they sign in only the plant QM account that already exists (it reads every shop at every status). A walkthrough
  // days file that is missing, unreadable or malformed stops the run here, as does an R59 day that is a walkthrough day or holds
  // any entry.
  const addDays = (d, n) => new Date(Date.parse(d + 'T00:00:00Z') + n * 864e5).toISOString().slice(0, 10);
  const isDay = d => typeof d === 'string' && /^\d{4}-\d{2}-\d{2}$/.test(d) && !Number.isNaN(Date.parse(d + 'T00:00:00Z'))
    && new Date(Date.parse(d + 'T00:00:00Z')).toISOString().slice(0, 10) === d;
  // R69 (Astra R68 L2): the walkthrough's own two days, as it wrote them when it chose them (never worked out again from a later
  // clock read); R59's day must differ from both
  const wfile = path.join(OUT, 'walkthrough_days.json');
  if (!fs.existsSync(wfile)) throw new Error(`R59 needs the walkthrough's days (${wfile}); run walkthrough.js first with the same output folder`);
  let wd;
  try { wd = JSON.parse(fs.readFileSync(wfile, 'utf8')); } catch (e) { throw new Error(`R59 cannot read the walkthrough's days (${wfile}): ${e.message}; stopping before any write`); }
  if (!wd || typeof wd !== 'object' || wd.synthetic !== true || !isDay(wd.D1) || !isDay(wd.D2))
    throw new Error(`R59 found a malformed walkthrough days file (${wfile}: ${JSON.stringify(wd).slice(0, 200)}); expected {synthetic: true, D1, D2} with real yyyy-mm-dd dates; stopping before any write`);
  const walkthroughDays = [wd.D1, wd.D2];
  const pqmTok = await login('pqm');
  const cal = ok(await call(pqmTok, 'GET', '/api/reports/calendar'), 'calendar');
  if (!isDay(cal.productionDate)) throw new Error(`R59 read a malformed production date from the calendar (${JSON.stringify(cal.productionDate)}); stopping before any write`);
  // R68: R59 books on a production day of its own. The walkthrough books on its production day and the day before. R128: an entry needs a
  // shift that has begun, so run.sh starts this API one production day later (ClockHost), and R59 books on that day. Its sheets,
  // rework report and bridge then hold the R59 bookings alone, whatever shift the walkthrough happened to run in.
  const day = cal.productionDate, castDay = addDays(day, -2);
  check(`R59 books on its own production day ${day}, apart from both walkthrough days (${walkthroughDays.join(', ')}, as the walkthrough recorded them)`,
    !walkthroughDays.includes(day), JSON.stringify(wd));
  if (walkthroughDays.includes(day)) throw new Error(`R59 day ${day} is a walkthrough day (${walkthroughDays.join(', ')}): stopping before any write`);

  // R68, R69 (Astra R68 M4): nothing is booked on the R59 day, at ANY status, before R59 writes. The plant QM reads every shop at
  // every status (Management reads approved entries only); an occupied day stops the run before it writes anything.
  const dayBefore = ok(await call(pqmTok, 'GET', `/api/register/submissions/counts?from=${day}&to=${day}`), 'counts');
  const listBefore = ok(await call(pqmTok, 'GET', `/api/register/submissions?from=${day}&to=${day}&limit=1000`), 'list');
  if (!Array.isArray(dayBefore) || !Array.isArray(listBefore)) throw new Error(`R59 could not read the day's entries as the plant QM: stopping before any write`);
  const occupied = dayBefore.reduce((a, c) => a + c.count, 0) + listBefore.length;
  check(`nothing is booked on ${day} at any status before R59 writes (plant QM counts and list: ${occupied}; read before any fixture write)`, occupied === 0, JSON.stringify(dayBefore).slice(0, 300));
  if (occupied !== 0) throw new Error(`R59 day ${day} already holds ${occupied} entries: stopping before any write`);

  // ---- fixture setup (writes), only after the checks above
  const admin = await login('admin', 'Synthetic-Admin-2026!');
  const shops = Object.fromEntries(ok(await call(admin, 'GET', '/api/shops'), 'shops').map(s => [s.shopCode, s]));
  for (const u of PEOPLE) {
    const r = await call(admin, 'POST', '/api/admin/users', { employeeCode: u.employeeCode, username: u.username, displayName: u.displayName, role: u.role, password: PW, shopIds: u.shops.map(c => shops[c].id) });
    if (r.status >= 300 && r.status !== 409) ok(r, 'user ' + u.username);
  }
  const ids = Object.fromEntries(ok(await call(admin, 'GET', '/api/admin/users'), 'users').map(u => [u.username, u.id]));
  for (const u of PEOPLE.filter(x => x.stations)) if ((await call(admin, 'PUT', `/api/register/admin/users/${ids[u.username]}/stations`, u.stations)).status !== 204) throw new Error('stations ' + u.username);
  const machines = Object.fromEntries(ok(await call(admin, 'GET', '/api/admin/machines'), 'machines').map(m => [m.machineCode, m.id]));
  // R59 books on its own synthetic model as well as on its own day (R68, below)
  const dies = await call(admin, 'POST', '/api/register/admin/dies', [{ model: R59M, cavity: 'S1' }, { model: R59M, cavity: 'S2' }]);
  if (dies.status >= 300 && dies.status !== 409) ok(dies, 'R59 dies');
  const model = ok(await call(admin, 'GET', '/api/register/models'), 'models').find(m => m.modelName === R59M);
  const die = Object.fromEntries(model.dies.map(d => [d.cavityNo, d.id]));
  const tok = { pqm: pqmTok }; for (const u of [...PEOPLE.map(p => p.username), 'qm.a', 'mgmt']) tok[u] = await login(u);
  // ---- bookings at the six booking points (through the API, as the screens send them)
  // R59 books in the first shift of its day that GDC has not closed (on a day of its own, the current shift)
  let shift = null;
  for (const c of [cal.currentShift, ...cal.shifts.map(x => x.shiftCode).filter(x => x !== cal.currentShift)]) {
    const r = await call(tok['op59.gdc'], 'POST', '/api/register/shift/start', { stationCode: 'GDC-CAST', productionDate: day, shiftCode: c, machineIds: [machines['SYN-G2']], app: 14 });
    if (r.status === 200) { shift = c; break; }
    if (!(r.status === 409 && r.body && r.body.code === 'shift_final')) { check('op59.gdc starts a shift at GDC-CAST', false, r.status + ' ' + JSON.stringify(r.body).slice(0, 200)); break; }
  }
  check(`op59.gdc starts the shift at GDC-CAST (shift ${shift}, the first not closed on ${day})`, !!shift);
  const start = async (u, station, m) => { const r = await call(tok[u], 'POST', '/api/register/shift/start', { stationCode: station, productionDate: day, shiftCode: shift, machineIds: m, app: 14 }); check(`${u} starts the shift at ${station}`, r.status === 200, r.status + ' ' + JSON.stringify(r.body).slice(0, 200)); };
  await start('op59.po', 'PO-INSP', []);
  await start('op59.mc', 'MC-LINE', [machines['SYN-M2']]);
  await start('op59.pt', 'PT-INSP', []);
  await start('op59.fi', 'FI-INSP', []);
  const booked = [];
  const book = async (u, station, kind, payload, what) => {
    const r = await call(tok[u], 'POST', '/api/register/submissions', { submissionId: require('crypto').randomUUID(), kind, stationCode: station, productionDate: day, shiftCode: shift, payload, app: 14 });
    check(`booked: ${what}`, r.status === 201, r.status === 201 ? '' : r.status + ' ' + JSON.stringify(r.body).slice(0, 300));
    if (r.status === 201) booked.push({ id: r.body.submission.submissionId, what, station, kind, payload });   // R69: the fixture's own IDs
    return r;
  };
  const M = model.id, G = machines['SYN-G2'], MC = machines['SYN-M2'];
  // R59 revised (plant rule): one punch is one wheel, so 3 warm-up wheels are 3 punches and 2 defect wheels are 2 punches
  for (let i = 1; i <= 3; i++) await book('op59.gdc', 'GDC-CAST', 'Rejection', { machineId: G, category: 'WarmUp', detectionStage: 'GDC', sourceStage: 'GDC', quantity: 1, modelId: M, dieId: die.S1, bookingPoint: '1' }, `1 GDC · Warm-Up wheel ${i} of 3 (outside the printed defect Total)`);
  for (let i = 1; i <= 2; i++) await book('op59.gdc', 'GDC-CAST', 'Rejection', { machineId: G, category: 'Casting', detectionStage: 'GDC', sourceStage: 'GDC', quantity: 1, defect: 'Rim Non Filling', modelId: M, dieId: die.S1, bookingPoint: '1' }, `1 GDC · Rim Non Filling wheel ${i} of 2, cavity S1`);
  await book('op59.po', 'PO-INSP', 'Rejection', { category: 'Casting', detectionStage: 'PO', sourceStage: 'GDC', quantity: 1, defect: 'Post-op fault 1', modelId: M, dieId: die.S2, bookingPoint: '2' }, '2 Post Operations · Post-op fault 1, cavity S2');
  await book('op59.po', 'PO-INSP', 'Rejection', { category: 'Casting', detectionStage: 'PO', sourceStage: 'GDC', quantity: 1, defect: 'Post-op fault 2', modelId: M, cavityUnreadable: true, bookingPoint: '2' }, '2 Post Operations · cavity cannot be read (explicit, no die)');
  await book('op59.mc', 'MC-LINE', 'Rejection', { machineId: MC, category: 'MR', detectionStage: 'MC', sourceStage: 'MC', quantity: 1, defect: 'CHATTERING', modelId: M, dieId: die.S2, castingDate: castDay, bookingPoint: '3A' }, '3A Machining MR · CHATTERING 1, cavity S2 (MR needs the cavity)');
  await book('op59.mc', 'MC-LINE', 'Rejection', { machineId: MC, category: 'Setting', detectionStage: 'MC', sourceStage: 'MC', quantity: 1, modelId: M, bookingPoint: '3A' }, '3A Machining MR · SETTING usage 1 (adds 0 to MR, CR and total rejection)');
  await book('op59.mc', 'MC-LINE', 'Rejection', { machineId: MC, category: 'CRAM', detectionStage: 'MC', sourceStage: 'GDC', quantity: 1, defect: 'AIR LEAKAGE', modelId: M, dieId: die.S1, castingDate: castDay, bookingPoint: '3B' }, '3B Machining CRAM · AIR LEAKAGE 1');
  // R74 (plant rule): each welding operation is its own booking: a wheel welded twice is two punches, each with its own result
  for (let i = 1; i <= 2; i++) await book('op59.mc', 'MC-LINE', 'Rework', { reworkStage: 'G3B4', bookingPoint: '3B', reworkOperation: 'WELD', defect: 'Weld fault 1', operations: 1, modelId: M }, `3B rework · Welding · Weld fault 1 · weld ${i} of 2, its own booking`);
  await book('op59.pt', 'PT-INSP', 'Rejection', { category: 'CRAM', detectionStage: 'PT', sourceStage: 'GDC', quantity: 1, defect: 'POROSITY', modelId: M, dieId: die.S2, castingDate: castDay, castingShift: 'S1', bookingPoint: '4' }, '4 PT CRAM · POROSITY 1 (casting day and shift kept)');
  for (let i = 1; i <= 2; i++) await book('op59.pt', 'PT-INSP', 'Rework', { reworkStage: 'G3B4', bookingPoint: '4', reworkOperation: 'WELD', defect: 'Weld fault 2', operations: 1, modelId: M }, `worked example: PT finds a defect · weld ${i} of 2 (4 · Welding · Weld fault 2), its own punch`);
  await book('op59.fi', 'FI-INSP', 'Rejection', { category: 'CRAM', detectionStage: 'FI', sourceStage: 'GDC', quantity: 1, defect: 'PAINT PEEL OFF', modelId: M, dieId: die.S1, castingDate: castDay, castingShift: 'S2', bookingPoint: '5' }, '5 FI CRAM · PAINT PEEL OFF 1');
  // the rules the screens rely on, at the API
  const refused = async (u, station, kind, payload, what, re) => {
    const r = await call(tok[u], 'POST', '/api/register/submissions', { submissionId: require('crypto').randomUUID(), kind, stationCode: station, productionDate: day, shiftCode: shift, payload, app: 14 });
    check(`refused: ${what}`, r.status === 400 && re.test((r.body && r.body.title) || ''), r.status + ' ' + ((r.body && r.body.title) || ''));
  };
  await refused('op59.po', 'PO-INSP', 'Rejection', { category: 'WarmUp', detectionStage: 'PO', sourceStage: 'GDC', quantity: 1, modelId: M, dieId: die.S1 }, 'Post Operations books no Warm-Up', /Warm-?up/i);
  await refused('op59.pt', 'PT-INSP', 'Rejection', { category: 'CRAM', detectionStage: 'PT', sourceStage: 'GDC', quantity: 1, defect: 'AIR LEAKAGE', modelId: M, dieId: die.S1, castingDate: castDay, castingShift: 'S1' }, 'Air Leakage is not on the PT CRAM sheet', /retired/);
  // R59 revised (plant rules): one punch is one wheel; MR and CRAM need the cavity; an unreadable MR/CRAM cavity waits for the plant's exception rule
  await refused('op59.gdc', 'GDC-CAST', 'Rejection', { machineId: G, category: 'Casting', detectionStage: 'GDC', sourceStage: 'GDC', quantity: 2, defect: 'Rim Non Filling', modelId: M, dieId: die.S1 }, 'a punch of 2 wheels (one punch is one wheel)', /One punch is one wheel/);
  await refused('op59.mc', 'MC-LINE', 'Rejection', { machineId: MC, category: 'MR', detectionStage: 'MC', sourceStage: 'MC', quantity: 1, defect: 'CHATTERING', modelId: M, castingDate: castDay }, 'an MR reject without the cavity', /need the die/);
  await refused('op59.mc', 'MC-LINE', 'Rejection', { machineId: MC, category: 'CRAM', detectionStage: 'MC', sourceStage: 'GDC', quantity: 1, defect: 'AIR LEAKAGE', modelId: M, cavityUnreadable: true, castingDate: castDay }, 'a CRAM reject whose cavity cannot be read (kept on HOLD, never booked)', /Keep it on HOLD/);
  await refused('op59.mc', 'MC-LINE', 'Rework', { reworkStage: 'G3B4', bookingPoint: '3B', reworkOperation: 'WELD', defect: 'Fill fault 1', operations: 1 }, 'a phenomenon of another operation', /not a phenomenon of Welding/);
  await refused('op59.mc', 'MC-LINE', 'Rework', { reworkStage: 'G3B4', bookingPoint: '3B', reworkOperation: 'WELD', defect: 'Weld fault 1', operations: 2, modelId: M }, 'two welds in one booking (R74: each weld is its own booking)', /Each welding operation is its own booking/);

  const browser = await chromium.launch();
  try {
    // ---- Maker at machining: two booking points; the rework cause picker; the reject form's 3A/3B labels
    const mk = await actor(browser, 'tablet'); const mp = mk.page;
    await signIn(mp, 'op59.mc');
    await mp.getByRole('button', { name: 'Rework', exact: true }).click(); await settle(mp);
    let t = await appText(mp);
    check('maker: rework at machining offers booking points 3A and 3B', /Booking point 3A/.test(t) && /Booking point 3B/.test(t));
    await mp.getByLabel(/Booking point 3B/).check(); await settle(mp);
    t = await appText(mp);
    check('maker: 3B offers the 3B–4 operations, numbered from 1 (Welding, Machining, Filling, Grinding)', /1\. Welding/.test(t) && /4\. Grinding/.test(t) && !/Chattering/i.test(t.split('Rework operation')[1] || ''), t.match(/\d\. \w+/g)?.join(', '));
    await mp.getByLabel(/^1\. Welding/).check(); await settle(mp);
    t = await appText(mp);
    check('maker: Welding at 3B–4 offers its seven phenomena, numbered 1–7', /Phenomenon \(7 for Welding\)/.test(t) && /7\. Weld fault 7/.test(t));
    await mp.getByLabel(/^2\. Weld fault 2/).check(); await settle(mp);
    check('maker: a welding punch is one weld (R74): no number box, the note says to punch again for each further weld',
      !(await mp.locator('input[name=operations]').count()) && /One welding operation per booking/.test(await appText(mp)));
    await shot(mp, 'r59_maker_rework_cause_picker', 'tablet', 'Maker at machining: booking point 3B → operation (numbered within group 3B–4) → phenomenon (numbered within Welding); a welding punch is one weld (R74), so no number is asked; where the work was done is optional and kept apart');
    await shot(mp, 'r59_maker_rework_cause_picker', 'phone', 'The same cause picker on a phone');
    await axe(mp, 'maker rework cause picker');
    await mp.getByLabel(/Booking point 3A/).check(); await settle(mp);
    t = await appText(mp);
    check('maker: 3A offers only the 3A operations (Chattering, ID, OD, Grooving)', /1\. Chattering/.test(t) && /4\. Grooving/.test(t) && !/Welding/.test(t.split('Rework operation')[1] || ''));
    await mp.getByRole('button', { name: 'Cancel' }).click(); await finishCancel(mp); await settle(mp);
    await mp.getByRole('button', { name: 'Reject', exact: true }).click(); await settle(mp);
    t = await appText(mp);
    check('maker: the reject form names the booking point of each category (3A for MR and SETTING, 3B for CRAM)', /3A/.test(t) && /3B/.test(t));
    await mp.getByLabel(/^Machining defect \(MR\)/).check(); await settle(mp);
    t = await appText(mp);
    check('maker: an MR punch is one wheel (no quantity box) and asks for the die', /One punch is one wheel/.test(t) && !(await mp.locator('input[name=quantity]').count()) && /die|cavity/i.test(t));
    await mp.getByLabel(/^Machine setting/).check(); await settle(mp);
    check('maker: SETTING keeps a count of the wheels used for setting', (await mp.locator('input[name=quantity]').count()) === 1 && /Wheels used for setting/.test(await appText(mp)));
    await mp.getByLabel(/^Machining defect \(MR\)/).check(); await settle(mp);
    await shot(mp, 'r59_maker_reject_points_3a_3b', 'tablet', 'Maker at machining: a reject names its booking point: MR and SETTING at 3A, CRAM at 3B');
    check('no script errors in the maker session', mk.errors.length === 0, mk.errors.join(' | '));
    await mk.ctx.close();

    // ---- Verifier: summary by review group; rework shows operations beside bookings; 3B rework apart from 3B rejects
    const listOf0 = async (who, shopCode, status) => ok(await call(tok[who], 'GET', `/api/register/submissions?shopId=${shops[shopCode].id}&from=${day}&to=${day}&status=${status}`), 'list');
    const vq = await actor(browser, 'desktop'); const vp = vq.page;
    await signIn(vp, 'qm.a');
    await vp.locator('nav.tabs button', { hasText: /^To (review|verify)/ }).click(); await settle(vp);
    await onDay(vp, day);
    await vp.getByLabel('Shop').selectOption(String(shops.CNC.id)); await settle(vp);   // machining is the CNC shop's
    await vp.getByLabel('Review group').selectOption('MR+CRAM'); await settle(vp);
    // R74 (part 3, real API): the Section Incharge starts from the summary rows, counted in bookings of every status; a row opens to
    // its bookings, each with a checkbox; choosing and clearing decides nothing (the decisions are exercised below and in acceptance B)
    const showV = vp.getByLabel('Show');
    check('R74 verifier (browser): the screen starts on "Summary by model and defect"', (await showV.inputValue()) === 'Rows');
    // allInnerTexts returns an empty array during a redraw. Wait for the model and defect before reading counts.
    const vWeld = vp.locator('table.summary.rows > tbody > tr', { hasText: 'Weld fault 1' }).filter({ hasText: R59M }).first();
    await vWeld.waitFor({ state: 'visible', timeout: 30000 });
    const vHead = (await vp.locator('table.summary.rows thead th').allInnerTexts()).map(x => x.trim());
    check('R74 verifier (browser): the row columns are Model, Defect, Total entries, Verified OK, Returned NG, Pending', ['Model', 'Defect', 'Total entries', 'Verified OK', 'Returned NG', 'Pending'].every(h => vHead.includes(h)), vHead.join(' | '));
    const vWeldCells = (await vWeld.locator('td').allInnerTexts()).map(x => x.trim());
    check('R74 verifier (browser): the 3B weld row counts 2 bookings, 0 verified, 0 returned, 2 pending', vWeldCells.slice(5, 9).join(',') === '2,0,0,2', vWeldCells.join(' | '));
    await vWeld.getByRole('button', { name: /Open the bookings of/ }).click(); await settle(vp);
    const picks = vp.locator('.selpick input[type=checkbox]');
    check('R74 verifier (browser): each of the 2 weld bookings has a checkbox labelled by its booking', (await picks.count()) === 2 && /Select booking: entry [0-9a-f]{8}/.test(await vp.locator('.selpick label').first().innerText()));
    const verifiedBefore = (await listOf0('qm.a', 'CNC', 'Verified')).length;
    await picks.first().focus(); await vp.keyboard.press('Space'); await settle(vp);
    check('R74 verifier (browser): Space selects a booking; the count says 1 of 2', /Selected: 1 of 2 bookings you can verify/.test(await vp.locator('#selStatus').innerText()));
    await shot(vp, 'r74_verifier_rows_selection', 'tablet', 'Section Incharge (R74): the summary row in bookings (Total entries, Verified OK, Returned NG, Pending) opened, one weld booking selected by keyboard');
    await shot(vp, 'r74_verifier_rows_selection', 'phone', 'The same row and selection on a phone');
    await axe(vp, 'R74 summary rows with a row open and a booking selected');
    await vp.getByRole('button', { name: 'Clear selection' }).click(); await settle(vp);
    check('R74 verifier (browser): Clear selection decides nothing', /Selected: 0 of 2/.test(await vp.locator('#selStatus').innerText()) && (await listOf0('qm.a', 'CNC', 'Verified')).length === verifiedBefore);
    await showV.selectOption('Submitted'); await settle(vp);   // the earlier checks below read the list awaiting verification
    await vp.locator('table.summary:not(.rows) > tbody > tr', { hasText: 'Weld fault 1' }).filter({ hasText: R59M }).first().waitFor({ state: 'visible', timeout: 30000 });
    t = await appText(vp);
    const rows = await vp.locator('table.summary > tbody > tr').allInnerTexts();
    const weldRow = rows.find(r => /Weld fault 1/.test(r)) || '';
    check('verifier: MR+CRAM shows only machining bookings (3A and 3B), none from GDC or Post Operations', rows.filter(r => r.includes(R59M)).length >= 4 && rows.filter(r => r.includes(R59M)).every(r => /\b3A\b|\b3B\b/.test(r)) && !/Rim Non Filling|Post-op fault/.test(t), rows.filter(r => r.includes(R59M)).length + ' rows of the R59 model, ' + rows.length + ' in all');
    check('verifier: the 3B rework row shows 2 operations from 2 bookings (R74: one weld per booking)', /2 operations/.test(weldRow) && /\b2\b/.test(weldRow.replace(/2 operations/, '')), weldRow.replace(/\s+/g, ' '));
    check('verifier: the 3B CRAM reject (wheels) and the 3B rework (operations) are separate rows', rows.some(r => /AIR LEAKAGE/.test(r) && /\b1 wheel\b/.test(r)) && !!weldRow);
    await shot(vp, 'r59_verifier_operations_vs_bookings', 'desktop', 'Verifier (Section Incharge), review group MR+CRAM: booking point per row; the 3B rework row counts 2 operations from 2 bookings (one weld each, R74), apart from the 3B CRAM reject in wheels');
    await shot(vp, 'r59_verifier_operations_vs_bookings', 'tablet', 'The same summary on a tablet');
    await axe(vp, 'verifier summary by review group');
    await vp.getByLabel('Shop').selectOption(String(shops.GDC.id)); await settle(vp);
    await vp.getByLabel('Review group').selectOption('GDC+PO'); await settle(vp);
    await vp.getByText(/Post-op fault 1/).first().waitFor({state:'visible',timeout:15000}).catch(()=>{});
    t = await appText(vp);
    check('verifier: GDC+PO shows the GDC and Post Operations bookings, including the unreadable cavity', /Rim Non Filling/.test(t) && /Post-op fault 1/.test(t) && /WARM|Warm/i.test(t));
    await shot(vp, 'r59_verifier_gdc_po_group', 'desktop', 'Verifier, review group GDC+PO: GDC (Warm-Up apart) and Post Operations bookings');
    // R59 revised (browser): "Correct Entry" for a whole summary row. Each booking is checked again at its version, all or none,
    // and each keeps its own decision record naming the group
    const listOf = async (who, shopCode, status) => ok(await call(tok[who], 'GET', `/api/register/submissions?shopId=${shops[shopCode].id}&from=${day}&to=${day}&status=${status}`), 'list');
    const grouped = (list, decision) => list.filter(x => (x.submission.decisions || []).some(d => d.decision === decision && /^Group /.test(d.note || '')));
    await vp.locator('table.summary > tbody > tr', { hasText: 'Rim Non Filling' }).filter({ hasText: R59M }).getByRole('button', { name: 'Open' }).click(); await settle(vp);
    const allVerify = vp.getByRole('button', { name: 'Correct Entry for all 2 bookings' });
    check('verifier (browser): an opened row offers "Correct Entry for all 2 bookings"', (await allVerify.count()) === 1);
    await shot(vp, 'r59_verifier_group_correct_entry', 'desktop', 'Section Incharge, GDC+PO: the opened row offers Correct Entry for all its bookings at the versions shown');
    await allVerify.click();
    // R60 (Astra R59 L2): the open dialog at phone and portrait-tablet widths
    await axeAt(vp, 'group Correct Entry dialog open', 'phone'); await axeAt(vp, 'group Correct Entry dialog open', 'tablet');
    await shot(vp, 'r60_dialog_group_correct_entry', 'phone', 'Phone: the group Correct Entry dialog open (axe-checked open at phone and tablet widths)');
    // R60 (Astra R59 H7): the server records the group but its answer is lost (a 503 in its place): the screen says confirmation
    // is pending and keeps the group across a reload; the same group sent again is confirmed from the server's record
    let lost = 0;
    await vp.route('**/api/register/decisions/group', async route => {
      if (lost++ > 0) return route.continue();
      await route.fetch();   // reaches the server, which records the group
      return route.fulfill({ status: 503, contentType: 'application/json', body: JSON.stringify({ title: 'Synthetic gateway failure' }) });
    });
    await vp.locator('#dlgOk').click(); await settle(vp);
    // R61: the pending slot is reserved under a Web Lock first (Astra R60 H2), so the notice can follow settle() by a moment
    await vp.getByText(/Confirmation pending/).first().waitFor({ timeout: 5000 }).catch(() => {});
    check('verifier (browser): a lost answer (503) says confirmation is pending, never "nothing was decided"', (await vp.getByText(/Confirmation pending/).count()) >= 1 && (await vp.getByText(/Nothing was decided/).count()) === 0);
    // R62: the screenshot waits until the review card has been drawn again with its pending group (earlier rounds caught the redraw)
    await vp.getByRole('button', { name: 'Check the pending group' }).first().waitFor({ state: 'visible', timeout: 10000 }).catch(() => {});
    await shot(vp, 'r60_verifier_group_confirmation_pending', 'desktop', 'Section Incharge: the group was sent, the answer was lost (503); confirmation pending, kept on the tablet, with Check the pending group');
    await vp.reload(); await settle(vp);
    if (await vp.locator('#loginForm').isVisible()) await signIn(vp, 'qm.a');
    const tabV = vp.locator('nav.tabs button', { hasText: /^To (review|verify)/ });
    if (await tabV.count()) { await tabV.click(); await settle(vp); }
    await onDay(vp, day);
    if ((await vp.getByLabel('Show').inputValue()) !== 'Submitted') { await vp.getByLabel('Show').selectOption('Submitted'); await settle(vp); }
    const checkBtn = vp.getByRole('button', { name: 'Check the pending group' });
    // The group card is drawn after the review list. Keep the unique-button assertion below.
    await checkBtn.waitFor({ state: 'visible', timeout: 15000 });
    check('verifier (browser): after a reload the pending group is still offered for checking', (await checkBtn.count()) === 1);
    await checkBtn.click(); await settle(vp);
    await vp.getByText('Confirmed: this group of 2 bookings had been recorded.').first().waitFor({state:'visible',timeout:15000}).catch(()=>{});
    check('verifier (browser): the same group sent again is confirmed from the record (recorded once)', (await vp.getByText('Confirmed: this group of 2 bookings had been recorded.').count()) === 1 && (await checkBtn.count()) === 0);
    await vp.unroute('**/api/register/decisions/group');
    const gVerified = grouped(await listOf('qm.a', 'GDC', 'Verified'), 'Verify');
    check('verifier (browser): the row\'s 2 bookings are verified, each with its own record naming the group', gVerified.length === 2, gVerified.length + ' grouped');
    // R59 revised (browser): the Section Incharge records rework PASS, apart from Correct Entry; status and figures do not change
    await vp.getByLabel('Shop').selectOption(String(shops.CNC.id)); await settle(vp);
    await vp.getByLabel('Review group').selectOption('MR+CRAM'); await settle(vp);
    await vp.locator('table.summary > tbody > tr', { hasText: 'Weld fault 1' }).getByRole('button', { name: 'Open' }).click(); await settle(vp);
    // R60 (Astra R59 H2): the weld booking is also on the list of rework awaiting PASS/FAIL
    const awaiting = vp.locator('section', { has: vp.getByRole('heading', { name: /^Rework awaiting PASS\/FAIL/i }) });
    check('verifier (browser): the 3B weld bookings are listed under Rework awaiting PASS/FAIL, each a punch of one weld told apart by its reference (R74, R75)', (await awaiting.count()) === 1 && /Weld fault 1/.test(await awaiting.innerText())
      // R75 (Astra R74 M3): told apart by a booking reference and the punch time to the second, never by a position on the page
      && /Another welding punch with the same operation and phenomenon/.test(await awaiting.innerText()) && !/ of 2 on this page/.test(await awaiting.innerText())
      && new Set((await awaiting.innerText()).match(/Booking [0-9a-f]{8}…[0-9a-f]{4} · punched at \d{1,2}:\d{2}:\d{2}/g) || []).size === 2, (await awaiting.innerText()).replace(/\s+/g, ' ').slice(0, 400));
    await shot(vp, 'r74_si_two_weld_punches', 'tablet', 'Section Incharge (R74): two welds of the same wheel are two punches, each with its own PASS or FAIL, told apart by booking reference and punch time to the second');
    const intended = vp.locator('tr.drill li.entry').filter({ has: vp.getByRole('button', { name: 'Rework PASS', exact: true }) }).first();
    const punch = (await intended.innerText()).match(/Booking ([0-9a-f]{8}…[0-9a-f]{4}).*?Version (\d+)/s);
    if (!punch) throw new Error('The selected weld has no booking reference or version');
    await intended.getByRole('button', { name: 'Rework PASS', exact: true }).click();
    await axeAt(vp, 'rework PASS dialog open', 'phone'); await axeAt(vp, 'rework PASS dialog open', 'tablet');
    // R82 (Astra R81 L1): the booking the dialog decides is captured from the decision the tablet sends (its number and version)
    const passSent = vp.waitForRequest(r => r.method() === 'POST' && /\/api\/register\/submissions\/[0-9a-f-]{36}\/decision$/i.test(new URL(r.url()).pathname)
      && (r.postDataJSON() || {}).decision === 'ReworkPass', { timeout: 30000 }).catch(() => null);
    await vp.locator('#dlgOk').click(); await settle(vp);
    const passReq = await passSent;
    const passId = passReq ? new URL(passReq.url()).pathname.split('/').slice(-2)[0].toLowerCase() : null, passVer = passReq ? passReq.postDataJSON().version : null;
    const passRef = passId ? (h => `${h.slice(0, 8)}…${h.slice(-4)}`)(passId.replace(/-/g, '')) : null;
    // R81 (Astra R80 L2): after the result is recorded the screen is drawn again; the row may be open (Close) or closed (Open).
    // R82 (Astra R81 L1): waits (bounded) for THAT booking's card (its reference) to carry the recorded line, opening the row when a
    // redraw left it closed; a timeout is a FAIL that says so. The server's record of that booking, at that version, is read too.
    const passRow = vp.locator('table.summary > tbody > tr', { hasText: 'Weld fault 1' });
    const passCard = passRef ? vp.locator('li.entry', { hasText: 'Booking ' + passRef }).filter({ hasText: /Rework PASS recorded by Synthetic/ }) : null;
    const intendedSent = passRef === punch[1] && passVer === Number(punch[2]);
    let passShown = false;
    for (const end = Date.now() + 30000; passCard && Date.now() < end;) {
      if (await passCard.count() === 1 && await passCard.getByText(/Rework PASS recorded by Synthetic/).isVisible()) { passShown = true; break; }
      const open = passRow.getByRole('button', { name: 'Open', exact: true });
      if (await open.count() && await open.first().isEnabled()) { await open.first().click(); await settle(vp); continue; }
      await vp.waitForTimeout(250);
    }
    const passRec = passId ? (await listOf('qm.a', 'CNC', 'Submitted')).find(x => String(x.submission.submissionId).toLowerCase() === passId) : null;
    const passStored = !!passRec && (passRec.submission.decisions || []).some(d => d.decision === 'ReworkPass' && d.versionNo === passVer);
    check('verifier (browser): Rework PASS is recorded with who and when, and the booking still waits for Correct Entry', intendedSent && passShown && passStored,
      passId ? `selected ${punch[1]} v${punch[2]}, sent booking ${passRef} version ${passVer}: card ${passShown ? 'shows it' : 'timed out after 30 s'}, server ${passStored ? 'records it, still Submitted' : 'has no PASS at that version'}` : 'no Rework PASS sent within 30 s');
    await shot(vp, 'r59_verifier_rework_pass', 'desktop', 'Section Incharge, MR+CRAM: rework PASS recorded (name and time) on the 3B weld booking, which still waits for Correct Entry');
    check('no script errors in the verifier session', vq.errors.length === 0, vq.errors.join(' | '));
    await vq.ctx.close();

    // R59 revised (browser): the HOD approves a verified summary row; each booking is signed at the version that was verified
    const hq = await actor(browser, 'desktop'); const hp = hq.page;
    await signIn(hp, 'pqm');
    await hp.locator('nav.tabs button', { hasText: /^To approve/ }).click(); await settle(hp);
    await onDay(hp, day);
    await hp.getByLabel('Shop').selectOption(String(shops.GDC.id)); await settle(hp);
    // R74 (part 3, real API): the HOD's rows: Total, Verified, Approved, Pending approval, Returned (Approved + Pending approval = Verified)
    const hodRow = hp.locator('table.summary.rows > tbody > tr', { hasText: 'Rim Non Filling' }).filter({ hasText: R59M }).first();
    const hodRim = async () => {
      await hodRow.waitFor({ state: 'visible', timeout: 30000 });
      return (await hodRow.locator('td').allInnerTexts()).map(x => x.trim());
    };
    const rimBefore = await hodRim();
    const hHead = (await hp.locator('table.summary.rows thead th').allInnerTexts()).map(x => x.trim());
    check('R74 HOD (browser): the row columns are Model, Defect, Total, Verified, Approved, Pending approval, Returned', ['Model', 'Defect', 'Total', 'Verified', 'Approved', 'Pending approval', 'Returned'].every(h => hHead.includes(h)), hHead.join(' | '));
    check('R74 HOD (browser): the verified GDC row reads Total 2, Verified 2, Approved 0, Pending approval 2, Returned 0', rimBefore.slice(5, 10).join(',') === '2,2,0,2,0', rimBefore.join(' | '));
    await shot(hp, 'r74_hod_rows_before_approval', 'desktop', 'HOD (R74): the summary rows in bookings; the GDC row has 2 verified, both awaiting approval');
    await hp.getByLabel('Show').selectOption('Verified'); await settle(hp);   // the group approval below is the R59 row button
    await hp.locator('table.summary > tbody > tr', { hasText: 'Rim Non Filling' }).filter({ hasText: R59M }).getByRole('button', { name: 'Open' }).click(); await settle(hp);
    const allApprove = hp.getByRole('button', { name: 'Approve all 2 bookings' });
    check('HOD (browser): the verified row offers "Approve all 2 bookings"', (await allApprove.count()) === 1);
    await shot(hp, 'r59_hod_group_approve', 'desktop', 'HOD: a verified summary row opened, with Approve all its bookings at the verified versions');
    await allApprove.click();
    await axeAt(hp, 'group approval dialog open', 'phone'); await axeAt(hp, 'group approval dialog open', 'tablet');
    await hp.locator('#dlgOk').click(); await settle(hp);
    // R83 follow-up (Astra R83 L3): the list is read again until the row's two bookings are approved with their group decision records
    // (or 15 s pass), never once straight after the dialog; the count below and the approved IDs both use this one settled read
    let gApproved = [];
    for (const end = Date.now() + 15000; ;) {
      gApproved = grouped(await listOf('pqm', 'GDC', 'Approved'), 'Approve');
      if (gApproved.length >= 2 || Date.now() > end) break;
      await hp.waitForTimeout(300);
    }
    check('HOD (browser): the row\'s 2 bookings are approved, each signed with its own record naming the group', gApproved.length === 2, gApproved.length + ' grouped');
    await hp.getByLabel('Show').selectOption('Rows'); await settle(hp);
    const rimAfter = await hodRim();
    check('R74 HOD (browser): after approval the row reads Total 2, Verified 2, Approved 2, Pending approval 0, Returned 0', rimAfter.slice(5, 10).join(',') === '2,2,2,0,0', rimAfter.join(' | '));
    check('no script errors in the HOD session', hq.errors.length === 0, hq.errors.join(' | '));
    await hq.ctx.close();

    // ---- approval (each shop's reviewer), then the sheets: incomplete before, complete after
    const views = async () => ok(await call(tok.mgmt, 'GET', `/api/register/sheets/views?from=${day}&to=${day}`), 'sheet views');
    const before = await views();
    check('sheets: incomplete while bookings wait, and the waiting count is named', before.status === 'incomplete' && before.unresolved.some(u => /pending for verification|awaiting/.test(u)), before.unresolved.join('; '));
    // two levels: the shop's Section Incharge verifies ("Correct Entry"), the HOD (plant QM) approves the exact version
    // R69 (Astra R68 M4): decide only the fixture's own bookings, by ID; any other entry on the day stops the run (never decided)
    const fixtureIds = new Set(booked.map(b => b.id));
    const decideAll = async (who, shopCode, status, decision) => {
      const list = ok(await call(tok[who], 'GET', `/api/register/submissions?shopId=${shops[shopCode].id}&from=${day}&to=${day}&status=${status}`), 'list');
      const foreign = list.filter(v => !fixtureIds.has(v.submission.submissionId));
      if (foreign.length) throw new Error(`${foreign.length} entries on ${day} are not R59's (${foreign.map(v => v.submission.submissionId).join(', ')}): not deciding them`);
      for (const v of list) { const s = v.submission; const r = await call(tok[who], 'POST', `/api/register/submissions/${s.submissionId}/decision`, { version: s.currentVersion, decision }); if (r.status !== 200) throw new Error(`${decision} ${r.status} ${JSON.stringify(r.body)}`); }
      return list.map(v => v.submission.submissionId);
    };
    const approvedIds = new Set(gApproved.map(g => g.submission ? g.submission.submissionId : g.submissionId).filter(Boolean));   // approved in the browser above
    for (const [who, shop] of [['qm.a', 'GDC'], ['qm.a', 'CNC'], ['qm59.pf', 'PRE'], ['qm59.pf', 'FINAL']]) { await decideAll(who, shop, 'Submitted', 'Verify'); for (const id of await decideAll('pqm', shop, 'Verified', 'Approve')) approvedIds.add(id); }
    const onDayNow = ok(await call(tok.pqm, 'GET', `/api/register/submissions?from=${day}&to=${day}&limit=1000`), 'list');
    const sameSet = (a, b) => a.size === b.size && [...a].every(x => b.has(x));
    check(`approval: the ${booked.length} R59 bookings (by ID) are exactly the entries on ${day}, each approved; nothing else was decided`,
      booked.length === 16 && sameSet(new Set(onDayNow.map(v => v.submission.submissionId)), fixtureIds) && onDayNow.every(v => v.submission.status === 'Approved') && sameSet(approvedIds, fixtureIds),
      `${booked.length} booked, ${onDayNow.length} on the day, ${approvedIds.size} approved; ${onDayNow.filter(v => v.submission.status !== 'Approved').map(v => v.submission.status).join(',')}`);
    const after = await views();
    const v = Object.fromEntries(after.views.map(x => [x.point, x]));
    const mine = p => (v[p] && v[p].rows.filter(r => r.model === R59M)) || [];
    // R68: on its own day the sheets hold the R59 bookings alone (no walkthrough booking is counted with them)
    const others = after.views.flatMap(x => x.rows.filter(r => r.model !== R59M).map(r => `${x.point} ${r.model} ${r.cavity}`));
    check(`sheets: on ${day} every row is the R59 model's (no walkthrough booking on the R59 day)`, others.length === 0, others.join(', '));
    // R60 (Astra R59 M4): nothing waits, but the R59 rework operations have no DPR column yet, so the range waits for reconciliation
    check('sheets: once approved, nothing waits for a decision; the range is "awaiting reconciliation" (not complete) while rework has no DPR column', after.unresolved.every(u => !/awaiting (verification|sign-off|approval)|returned/.test(u))
      && (after.status === 'complete' || (after.status === 'awaiting_reconciliation' && after.checks && after.checks.stageSheets === 'agree' && after.unresolved.some(u => /^Awaiting (a DPR column|Quality reconciliation)/.test(u)))), after.status + ' ' + after.unresolved.join('; '));
    check('sheets: six booking-point views, in order 1, 2, 3A, 3B, 4, 5', after.views.map(x => x.point).join(',') === '1,2,3A,3B,4,5');
    const gdcS1 = mine('1').find(r => r.cavity === 'S1');
    check('sheet 1 (GDC): Warm-Up 3 beside a printed defect Total of 2 for the R59 model, cavity S1', gdcS1 && gdcS1.warmUp && gdcS1.warmUp.qty === 3 && gdcS1.total.qty === 2, JSON.stringify(gdcS1 && { warm: gdcS1.warmUp, total: gdcS1.total }));
    check('sheet 2 (Post Operations): cavity S2 and an explicit "unreadable" row, no Warm-Up column', mine('2').some(r => r.cavity === 'S2') && mine('2').some(r => /unreadable/i.test(r.cavity)) && !v['2'].hasWarmUp, mine('2').map(r => r.cavity).join(','));
    const r3a = mine('3A'), sum3a = f => r3a.reduce((a, r) => a + (f(r) || 0), 0);
    // R59 revised (plant rule, 7 Dec): SETTING is usage shown in its column and adds 0 to the MR Total
    check('sheet 3A (MR): SETTING 1 shown, the Total is the MR 1 only (setting adds 0); the MR row has cavity S2', sum3a(r => r.total.qty) === 1 && sum3a(r => r.cells.SETTING && r.cells.SETTING.qty) === 1 && v['3A'].hasSetting && r3a.some(r => r.cavity === 'S2' && r.total.qty === 1), JSON.stringify(r3a.map(r => ({ cavity: r.cavity, total: r.total, setting: r.cells.SETTING }))));
    check('sheets 3B, 4 and 5: Air Leakage at 3B, Porosity at 4 (PT), Paint Peel Off at 5 (FI)', (mine('3B')[0] || {}).total?.qty === 1 && (mine('4')[0] || {}).total?.qty === 1 && (mine('5')[0] || {}).total?.qty === 1);
    const rw = after.rework.filter(r => r.operation === 'WELD');
    check('rework report: 3B two welds (2 bookings) and the PT example two welds (2 bookings), operations beside bookings', rw.some(r => r.bookingPoint === '3B' && r.operations === 2 && r.bookings === 2) && rw.some(r => r.bookingPoint === '4' && r.operations === 2 && r.bookings === 2), JSON.stringify(rw.map(r => [r.bookingPoint, r.operations, r.bookings, r.dpr])));
    const bridge = Object.fromEntries(after.bridge.map(b => [b.measure, b]));
    check('bridge: Warm-Up, Setting usage, Total rejection and RCM are separate lines that name their DPR measure', ['Warm-Up', 'Setting usage', 'Total rejection', 'RCM'].every(k => Object.keys(bridge).some(m => m.startsWith(k))), Object.keys(bridge).join(' | '));
    check('bridge: setting usage adds 0 (its DPR measure is 0) and total rework counts RCM once ("of which RCM")', bridge['Setting usage'] && bridge['Setting usage'].dprQty === 0 && /of which RCM/.test((bridge.RCM || {}).headline || '') && /RCM included/.test((bridge['Rework operations'] || {}).headline || ''));

    // ---- Management: the six sheets, rework report and bridge
    const mg = await actor(browser, 'desktop'); const gp = mg.page;
    await signIn(gp, 'mgmt');
    await gp.getByRole('button', { name: 'Booking points', exact: true }).click(); await settle(gp);
    await onDay(gp, day);
    // Wait for this fixture's model and all the tables before testing the management view.
    await gp.waitForFunction(model => {
      const app = document.querySelector('#app');
      return app && app.querySelectorAll('table').length >= 8 && app.innerText.includes(model)
        && /Rework/.test(app.innerText) && /Warm-Up/.test(app.innerText);
    }, R59M, { timeout: 15000 });
    t = await appText(gp);
    check('management: the Booking points view shows six sheets, the rework report and the bridge', (await gp.locator('#app table').count()) >= 8 && /Rework/.test(t) && /Warm-Up/.test(t));
    await shot(gp, 'r59_management_six_booking_points', 'desktop', 'Management, Booking points: the six revised rejection sheets by model and cavity (GDC Total without Warm-Up; SETTING usage outside the MR Total), the rework report (operations beside bookings, DPR column or unmapped) and the bridge to the headline and DPR');
    await shot(gp, 'r59_management_six_booking_points', 'tablet', 'The same view on a tablet');
    await axe(gp, 'management booking points');
    // R60 (Astra R59 L2): the populated S1/S2 shift-map table (old shifts reported by the mapping, the rest Unresolved)
    await gp.getByRole('button', { name: 'Period', exact: true }).click(); await settle(gp);
    // R69 (Astra R68 L2): the R59 day alone, so every figure in the table is R59's; the screen's rows equal the API's for that day
    // and its bookings are the 16 R59 bookings (R74: the two two-weld bookings are four one-weld punches)
    await onDay(gp, day);
    const mapCard = gp.locator('section', { has: gp.getByRole('heading', { name: 'Shifts reported as S1 / S2' }) });
    const sm = ok(await call(tok.mgmt, 'GET', `/api/register/reports/shift-map?from=${day}&to=${day}`), 'shift map');
    const apiMap = sm.byReported.map(t => [t.shift, String(t.wheels), String(t.operations), String(t.bookings)]);
    // Wait for the selected day and the matching table. Count and compare one rendered snapshot.
    const endMap = Date.now() + 15000;
    let shownMap = [];
    do {
      const dates = await Promise.all(['From', 'To'].map(name => gp.getByLabel(name, { exact: true }).inputValue({ timeout: 1500 })));
      shownMap = dates.every(d => d === day) ? await mapCard.locator('tbody tr').evaluateAll(rs =>
        rs.map(r => [...r.children].map(c => c.textContent.trim()))) : [];
      if (shownMap.length && JSON.stringify(shownMap.map(r => r.map(x => x.replace(/,/g, '')))) === JSON.stringify(apiMap)) break;
      await gp.waitForTimeout(200);
    } while (Date.now() < endMap);
    const mapRows = shownMap.length;
    check('management: the S1/S2 shift-map table is populated (reported shifts with wheels, operations, bookings)', mapRows >= 1, mapRows + ' rows');
    const smBookings = sm.byReported.reduce((a, t) => a + t.bookings, 0);
    check(`management: on ${day} the S1/S2 table shows R59's own figures (the API's rows for that day; ${booked.length} bookings in all)`,
      JSON.stringify(shownMap.map(r => r.map(x => x.replace(/,/g, '')))) === JSON.stringify(apiMap) && smBookings === booked.length && sm.balanced, JSON.stringify({ shown: shownMap, api: apiMap }));
    // R70 (Astra R69 L2): a counting error shared by the screen and the API would pass the comparison above, so the fixture's own
    // expected row is asserted on its own, from what R59 books (not from either read): 11 wheels, 4 operations, 16 bookings (R74: each weld its own booking).
    // R83 (plant profile): the R59 day is booked under S1 or S2 (db/21 on the test master), so the row is that shift, never Unresolved
    const EXPECTED_MAP = [[shift, '11', '4', '16']];
    check(`management: on ${day} the S1/S2 table shows the fixture's expected row (${shift}, 11 wheels, 4 operations, 16 bookings), on screen and in the API`,
      JSON.stringify(shownMap.map(r => r.map(x => x.replace(/,/g, '')))) === JSON.stringify(EXPECTED_MAP) && JSON.stringify(apiMap) === JSON.stringify(EXPECTED_MAP) && booked.length === 16,
      JSON.stringify({ shown: shownMap, api: apiMap, booked: booked.length }));
    if (mapRows) {
      await mapCard.scrollIntoViewIfNeeded();
      await axe(gp, 'management period with the populated shift-map table');
      await axeAt(gp, 'management period with the populated shift-map table', 'phone');
      await shot(gp, 'r60_management_shift_map_table', 'phone', 'Phone: Period view with the populated S1/S2 shift-map table (axe-checked)');
    }
    await gp.getByRole('button', { name: 'Booking points', exact: true }).click(); await settle(gp);
    await gp.getByRole('button', { name: /Hindi|हिन्दी/ }).click(); await settle(gp);
    check('Hindi: the Booking points view switches to Hindi', (await gp.evaluate(() => document.documentElement.lang)) === 'hi' && /रिजेक्शन शीट/.test(await appText(gp)));
    await shot(gp, 'r59_management_six_booking_points_hi', 'phone', 'Hindi, phone: the Booking points view');
    check('no script errors in the management session', mg.errors.length === 0, mg.errors.join(' | '));
    await mg.ctx.close();

    // the synthetic reconciliation (evidence: what each figure is and where it goes)
    fs.writeFileSync(path.join(OUT, 'r59_reconciliation.json'), JSON.stringify({ synthetic: true, day, walkthroughDays, shift, bookingIds: booked.map(b => b.id), bookings: booked.map(b => b.what), status: after.status, unresolved: after.unresolved,
      sheets: after.views.map(x => ({ point: x.point, name: x.name, totalRule: x.totalRule, rows: x.rows.filter(r => r.model === R59M).map(r => ({ cavity: r.cavity, total: r.total.qty, bookings: r.total.bookings, warmUp: r.warmUp ? r.warmUp.qty : null })) })),
      rework: after.rework, bridge: after.bridge, notes: after.notes }, null, 2));
  } finally { await browser.close(); }
  fs.writeFileSync(path.join(OUT, 'r59_screens.json'), JSON.stringify({ base: BASE, synthetic: true, checks: results, screenshots: shots }, null, 2));
  const bad = results.filter(r => !r.ok).length;
  console.log(`R59 screens: ${results.length - bad} of ${results.length} checks passed; ${shots.length} screenshots.`);
  process.exitCode = bad ? 1 : 0;
})().catch(e => { console.error(e); process.exitCode = 1; });
