// R83 (plant profile): the screens the plant reviews, through the REAL screens and API, as the plant will run them: shifts S1 and S2
// only (db/21 applied to the test master), two approval levels, one wheel per punch, the cavity required on MR and CRAM with an
// unreadable cavity kept on HOLD (never booked), the casting date on Machine Shop MR and CRAM rejects, and no machine list at Start
// (Quality names the machine on each entry). run.sh starts the API for it on FRESH databases of its own (QRR83_*), seeded by seed.js.
// SYNTHETIC data only (synthetic accounts, machines, model and cavities); NEVER point it at a plant server.
//   node r83_plant.js <baseUrl> <outDir> [axe.min.js]
// Writes <outDir>/screenshots/r83_*.jpg and <outDir>/r83_plant.json (checks, screenshots); exits 1 on a failure.
'use strict';
const P83M = 'SYN-MODEL-P83';
const fs = require('fs'), path = require('path');
const { chromium } = require('playwright');
const { call, login, ok, PW } = require('./seed');

const BASE = process.argv[2] || 'http://127.0.0.1:5091';
const OUT = process.argv[3] || 'register-e2e';
const strict = process.argv.includes('--trace');
// R124: with the clock host (src/Quality.Tests.ClockHost) the tablet's clock is moved by the same minutes, and the shift that must be running is named.
const CLOCK = Number(process.env.QR_TEST_CLOCK_MINUTES || 0) * 60000, EXPECT_SHIFT = process.env.QR_TEST_SHIFT || '';
const AXE = process.argv[4] || '';
const SHOTS = path.join(OUT, 'screenshots');
fs.mkdirSync(SHOTS, { recursive: true });
const VIEW = { phone: { width: 390, height: 844 }, tablet: { width: 800, height: 1280 } };
const axeSrc = AXE && fs.existsSync(AXE) ? fs.readFileSync(AXE, 'utf8') : null;
const results = [], shots = [], axeRuns = [];
const check = (name, good, detail = '') => { results.push({ name, ok: !!good, detail: String(detail || '') }); console.log(`${good ? 'PASS' : 'FAIL'}  ${name}${detail ? ' — ' + detail : ''}`); return !!good; };
const HOLD_NOTE = 'If the cavity number cannot be read, do not book this wheel. Keep it on HOLD and ask the Section Incharge to confirm the cavity first.';
const NO_MACHINES = 'No machines are in service at this station for this shift. Check the station and shift or ask the Section Incharge.';
const HOLD_REFUSED = 'The cavity cannot be read: do not book this wheel. Keep it on HOLD; the Section Incharge must confirm the cavity before it is booked. Nothing was saved.';

const PEOPLE = [
  { employeeCode: 'SYN83M', username: 'op83.mc', displayName: 'Synthetic Maker Machine Shop', role: 'QualityInspector', shops: ['CNC'], stations: ['MC-LINE'] },
  { employeeCode: 'SYN83T', username: 'op83.pt', displayName: 'Synthetic Maker PT', role: 'QualityInspector', shops: ['PRE'], stations: ['PT-INSP'] },
  { employeeCode: 'SYN83Q', username: 'qm83.mc', displayName: 'Synthetic Section Incharge Machine Shop', role: 'Supervisor', shops: ['CNC'] },
];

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
  check(`layout: ${name} fits the ${view} without sideways scrolling`, overflow <= 0, overflow > 0 ? `${overflow}px too wide` : '');
  const stray = await page.evaluate(() => document.body.innerText.split('\n').map(s => s.trim()).filter(s => /^(null|undefined|NaN|\[object Object\])$/.test(s)));
  check(`no stray null/undefined on ${file}`, !stray.length, stray.join(', '));
  if (prev.width !== VIEW[view].width) { await page.setViewportSize(prev); await page.waitForTimeout(150); }
}
async function axe(page, what) {
  if (!axeSrc) return;
  if (!(await page.evaluate(() => typeof window.axe !== 'undefined'))) await page.evaluate(axeSrc);   // the page's CSP refuses an inline script tag
  const r = await page.evaluate(async () => (await window.axe.run(document, { runOnly: { type: 'tag', values: ['wcag2a', 'wcag2aa', 'wcag21aa'] } })).violations
    .filter(v => v.impact === 'serious' || v.impact === 'critical').map(v => `${v.id} (${v.nodes.length})`));
  axeRuns.push({ what, violations: r });
  check(`axe: ${what} has no serious or critical WCAG 2.1 AA violation`, r.length === 0, r.join('; '));
}
const text = page => page.evaluate(() => document.getElementById('app').innerText);
const radio = (page, name, value) => page.locator(`input[type=radio][name="${name}"][value="${value}"]`).check();
async function openAction(page, label) { await page.locator('.actions button', { hasText: new RegExp(`^${label}$`) }).click(); await page.waitForSelector('form h2'); await settle(page); }
async function pickDie(page, cavity) { await page.locator('label.choice', { has: page.locator('input[name=dieId]'), hasText: new RegExp(`^${cavity}$`) }).locator('input').check(); }
async function startHere(page) {
  await page.locator('#app form button[type=submit]').click();
  await page.waitForSelector('#outboxCount, #app form p.error[role=alert]:not([hidden])', { timeout: 15000 }); await settle(page);
}
async function sent(page) {
  await page.waitForFunction(() => { const n = document.getElementById('outboxCount'); return n && n.className === 'note' && n.textContent.length > 0 && !document.querySelector('.chip.saved, .chip.awaiting, .chip.refused'); }, null, { timeout: 30000 });
  await settle(page);
}

(async () => {
  const addDays = (d, n) => new Date(Date.parse(d + 'T00:00:00Z') + n * 864e5).toISOString().slice(0, 10);
  const pqm = await login('pqm');
  const cal = ok(await call(pqm, 'GET', '/api/reports/calendar'), 'calendar');
  const codes = (cal.shifts || []).map(s => s.shiftCode);
  check('plant calendar: the shifts are S1 and S2 only (db/21 on the test master; A, B and C switched off)', JSON.stringify(codes) === '["S1","S2"]', JSON.stringify(codes));
  if (ok(await call(pqm, 'GET', '/api/register/models'), 'models').some(m => m.modelName === P83M))
    throw new Error(`${P83M} already exists: the plant-profile run is for a fresh test database only; stopping before any write`);
  const day = cal.productionDate, castDay = addDays(day, -3);
  if (EXPECT_SHIFT) check(`the run is in shift ${EXPECT_SHIFT}`, cal.currentShift === EXPECT_SHIFT, cal.currentShift);

  // ---- fixture (writes): synthetic people, model and cavities 1, 2 and 3 (cavity numbers, not shifts)
  const admin = await login('admin', 'Synthetic-Admin-2026!');
  const shops = Object.fromEntries(ok(await call(admin, 'GET', '/api/shops'), 'shops').map(s => [s.shopCode, s]));
  for (const u of PEOPLE) {
    const r = await call(admin, 'POST', '/api/admin/users', { employeeCode: u.employeeCode, username: u.username, displayName: u.displayName, role: u.role, password: PW, shopIds: u.shops.map(c => shops[c].id) });
    if (r.status >= 300 && r.status !== 409) ok(r, 'user ' + u.username);
  }
  const ids = Object.fromEntries(ok(await call(admin, 'GET', '/api/admin/users'), 'users').map(u => [u.username, u.id]));
  for (const u of PEOPLE.filter(x => x.stations)) if ((await call(admin, 'PUT', `/api/register/admin/users/${ids[u.username]}/stations`, u.stations)).status !== 204) throw new Error('stations ' + u.username);
  const machines = Object.fromEntries(ok(await call(admin, 'GET', '/api/admin/machines'), 'machines').map(m => [m.machineCode, m.id]));
  ok(await call(admin, 'POST', '/api/register/admin/dies', [{ model: P83M, cavity: '1' }, { model: P83M, cavity: '2' }, { model: P83M, cavity: '3' }]), 'P83 dies');
  const model = ok(await call(admin, 'GET', '/api/register/models'), 'models').find(m => m.modelName === P83M);
  const die = Object.fromEntries(model.dies.map(d => [d.cavityNo, d.id]));
  const mk = await login('op83.mc');
  const ctx = ok(await call(mk, 'GET', '/api/register/context'), 'context').context || {};
  check('plant profile on the server: two levels, one wheel per punch, cavity required, no unreadable-cavity booking, MR/CRAM casting date at the Machine Shop, no machine list at Start',
    ctx.approvalLevels === 2 && ctx.oneWheelPerPunch === true && ctx.cavityRequired === true && ctx.unreadableCavityAllowed === false && ctx.castingDateAtMachining === true && ctx.machinesAtStart === false,
    JSON.stringify({ a: ctx.approvalLevels, w: ctx.oneWheelPerPunch, c: ctx.cavityRequired, u: ctx.unreadableCavityAllowed, d: ctx.castingDateAtMachining, m: ctx.machinesAtStart }));
  // R83 follow-up (Astra R83 L2): the documented month-end settings are in force in this run too (lock on the 1st, HOD until the 2nd)
  check('plant profile on the server: the month closes on the 1st (lock days 0) and the HOD corrects until the 2nd (HOD days 2)',
    ctx.monthEndLockDays === 0 && ctx.monthEndHodDays === 2, JSON.stringify({ lock: ctx.monthEndLockDays, hod: ctx.monthEndHodDays }));

  const browser = await chromium.launch({executablePath:process.env.CHROMIUM_PATH || undefined});
  try {
    // ---- 1. Quality maker at the Machine Shop: Start without a machine list, S1/S2 only
    const a = await actor(browser, 'tablet'); const gp = a.page;
    await signIn(gp, 'op83.mc');
    const shiftRadios = await gp.locator('input[name=shift]').evaluateAll(es => es.map(e => e.value));
    check('start: the shift choices are S1 and S2 only', JSON.stringify(shiftRadios) === '["S1","S2"]', JSON.stringify(shiftRadios));
    check('start: no machine list to tick (Quality cannot tell which machines are running)', (await gp.locator('input[name=machine]').count()) === 0);
    check('start: the screen says the machine is named on each entry', /You name the machine on each entry/.test(await text(gp)));
    await shot(gp, 'r83_02_operator_start', 'tablet', 'Plant profile: a Quality maker starts the shift with the station and the shift (S1 or S2) only; there is no machine list, the machine is named on each entry.');
    await shot(gp, 'r83_02_operator_start', 'phone', 'Plant profile: the start screen on a phone (S1 and S2 only, no machine list).');
    await axe(gp, 'plant-profile start');
    await radio(gp, 'shift', cal.currentShift);
    await startHere(gp);
    const head = await text(gp);
    // R83 follow-up (Astra R83 M2): with no machine list at Start, the server recorded the station's machines in service for the shift
    const stint = (ok(await call(mk, 'GET', '/api/register/context'), 'context after start').context || {}).openShift || {};
    const stationNow = ((ok(await call(mk, 'GET', '/api/register/context'), 'context').context || {}).stations || []).find(x => x.code === 'MC-LINE') || {};
    check('start: the server recorded the station\'s machines in service for the shift (the tablet sent none)', Array.isArray(stint.machineIds) && stint.machineIds.length > 0
      && stint.machineIds.every(id => (stationNow.machines || []).some(m => m.id === id)), JSON.stringify({ stint: stint.machineIds, station: (stationNow.machines || []).map(m => m.id) }));
    check('shift screen: the board is titled for the station\'s machines, with a plain (not red) "No count from you"',
      /Machines at this station this shift/i.test(head) && !/My machines this shift/i.test(head) && (await gp.locator('#boardTitle').count()) === 1, head.match(/Machines[^\n]*/)?.[0]);
    check('shift screen: the header names the station and the S1/S2 shift, and offers "Change station" (not machines)',
      /Shift S[12]/.test(head) && (await gp.getByRole('button', { name: 'Change station', exact: true }).count()) === 1, head.split('\n').slice(0, 3).join(' | '));

    // ---- 2. Machine Shop MR reject: one wheel, cavity with the HOLD rule, casting date, detection day and shift
    await openAction(gp, 'Reject');
    await radio(gp, 'category', 'MR');
    await settle(gp);
    check('MR form: no quantity box; one punch is one wheel', (await gp.locator('input[name=quantity]').count()) === 0 && (await gp.locator('#oneWheel').count()) === 1);
    check('traceability profile matches this phase', ctx.stageTraceability === strict);
    if (!strict) {
    check('MR form: the casting date of the wheel is asked', (await gp.locator('input[name=castingDate]').count()) === 1 && (await gp.locator('input[name=castingShift]').count()) === 0);
    check('Detection is automatic with legacy casting rules too', ctx.automaticDetection &&
      await gp.locator('#whenFound').evaluate(n=>n.readOnly && !!n.value) && /Save records the tablet time even offline/.test(await text(gp)));
    }
    const capture = shift => {
      const detectedLocal = day + (shift==='S1'?'T06:00':'T18:00');
      return {detectedLocal,detectionShift:shift,deviceCapturedAt:new Date(detectedLocal+':00+05:30').toISOString(), detectionSource:'tablet'};
    };
    const mcMachine = await gp.locator('input[name=machineId]').first().getAttribute('value');
    await radio(gp, 'machineId', mcMachine);
    await gp.locator('input[name=defect]').first().check();
    const mrDefect = await gp.locator('input[name=defect]').first().getAttribute('value');
    await gp.locator('select[name=modelId]').selectOption({ label: P83M }); await settle(gp);
    check('MR form: the cavity (die) is chosen from the model\'s cavities 1, 2, 3', (await gp.locator('input[name=dieId]').count()) === 3);
    check('MR form: no "cavity cannot be read" box; the HOLD rule is said instead', (await gp.locator('input[name=cavityUnreadable]').count()) === 0 && (await gp.locator('#cavityHold').innerText()).trim() === HOLD_NOTE);
    await pickDie(gp, '2');
    if (strict) {
      const shift = stint.shiftCode;

      const post = payload => call(mk,'POST','/api/register/submissions',{
        submissionId:require('crypto').randomUUID(),kind:'Rejection',stationCode:'MC-LINE',
        productionDate:day,shiftCode:shift,payload,queued:true,app:14});
      const good = {machineId:Number(mcMachine),category:'MR',detectionStage:'MC',sourceStage:'MC',
        quantity:1,defect:mrDefect,modelId:model.id,bookingPoint:'3A',dieId:die['2'],
        ...capture(shift),castingDate:day,castingShift:'S1'};
      for(const field of ['castingShift','castingDate','dieId','detectedLocal']){
        const result=await post({...good,[field]:null});
        check('strict profile refuses missing '+field,result.status===400,result.body?.code);
      }
      const invalid=await post({...good,castingDate:addDays(day,1)});
      check('future casting refused',invalid.status===400);
      check('detection is automatic',await gp.locator('#whenFound').evaluate(n=>n.readOnly&&!!n.value));
      await gp.fill('[name=castingDate]',day); await settle(gp);
      // Even in S2, a detection before S2 cannot claim a wheel cast in S2.
      const later=await post({...good,...capture('S1'),castingShift:'S2'});
        check('later casting shift refused',later.status===400 && later.body.code==='casting_window');
      if(shift==='S1'){
        await radio(gp,'castingShift','S2');
        await gp.locator('#app form button[type=submit]').click();
        await gp.getByText(/Choose a casting shift that had started/).first().waitFor();
        check('S1: the tablet stops a casting shift that has not started',true);
      } else {
        // R124: in S2 a wheel cast in this S2 is allowed on the day and stopped for the day after
        await radio(gp,'castingShift','S2'); await settle(gp);
        check('S2: the tablet offers the running shift as the casting shift',await gp.locator('input[name=castingShift][value=S2]').isChecked() && await gp.locator('input[name=castingShift][value=S2]').isEnabled());
        await gp.fill('[name=castingDate]',addDays(day,1)); await settle(gp);
        await gp.locator('#app form button[type=submit]').click(); await settle(gp);
        check('S2: the tablet stops a casting date after today',await gp.locator('#app form p.error').isVisible(),await gp.locator('#app form p.error').innerText().catch(()=>''));
        await gp.fill('[name=castingDate]',day); await settle(gp);
      }
      await radio(gp,'castingShift','S1');
      const receipt=gp.waitForResponse(r=>r.url().endsWith('/submissions')&&r.request().method()==='POST');
      await gp.locator('#app form button[type=submit]').click();
      const response=await receipt;
      check('strict browser punch saved',response.status()===201);
      const id=response.request().postDataJSON().submissionId;
      for(const [reviewer,decision] of [[await login('qm83.mc'),'Verify'],[pqm,'Approve']]){
        const r=await call(reviewer,'POST','/api/register/submissions/'+id+'/decision',{version:1,decision});
        check(decision+' strict punch',r.status===200,r.body?.code);
      }
      const report=ok(await call(await login('mgmt'),'GET','/api/register/reports/management?month='+day.slice(0,7)+'&shift='+shift),'management');
      check('management includes approved model',JSON.stringify(report).includes(P83M));
      fs.writeFileSync(path.join(OUT,'r90_trace.json'),JSON.stringify(results,null,2));
      if(results.some(r=>!r.ok))throw Error('Strict profile failed');
      console.log('Strict profile passed',results.length);
      return;
    }

    await gp.locator('#app form button[type=submit]').click(); await settle(gp);
    const missing = await gp.locator('#app form p.error').innerText().catch(() => '');
    check('MR form: Save without the casting date is stopped with "Enter the wheel\'s casting date."', missing.trim() === "Enter the wheel's casting date.", missing);
    await gp.locator('input[name=castingDate]').fill(castDay); await settle(gp);
    // R83 follow-up (Fable M5): the message is gone once the date is filled, and the day is said in words under the date box
    check('MR form: filling the casting date clears "Enter the wheel\'s casting date."', await gp.locator('#app form p.error').isHidden());
    const punch = gp.waitForRequest(r=>r.url().endsWith('/submissions') && r.method()==='POST');
    const castSaid = (await gp.locator('#castingDateSaid').innerText()).trim();
    check('MR form: the chosen casting date is written out under the box (never only dd/mm or mm/dd)', /^Casting date: \w{3},? \d{1,2} \w{3} \d{4}$/.test(castSaid), castSaid);
    await shot(gp, 'r83_03_operator_reject_form', 'tablet', 'Plant profile: a Machine Shop MR reject: machine, defect, one wheel, model, cavity (with the HOLD rule for an unreadable cavity), casting date, and the detection day and shift (time taken at Save).');
    await shot(gp, 'r83_03_operator_reject_form', 'phone', 'Plant profile: the Machine Shop MR reject form on a phone.');
    await axe(gp, 'plant-profile MR reject form');
    await gp.locator('#app form button[type=submit]').click(); await gp.waitForSelector('#outboxCount', { timeout: 15000 }); await sent(gp);
    const saved = (await punch).postDataJSON().payload;
    const found = saved.detectedLocal;
    check('Legacy casting saves tablet provenance', saved.detectionSource==='tablet' && Number.isFinite(Date.parse(saved.deviceCapturedAt)));
    const after = await text(gp);
    // R128: the day as everywhere on the screens (25 Dec 2026 and the time), written out here on its own
    const [fy, fm, fd] = found.slice(0, 10).split('-').map(Number);
    const foundSaid = `${fd} ${'Jan Feb Mar Apr May Jun Jul Aug Sept? Oct Nov Dec'.split(' ')[fm - 1]} ${fy} ${found.slice(11, 16)}`;
    check('R87: detection time is present after server receipt', new RegExp(`Found at \\w{3},? ${foundSaid} · plant time`).test(after), foundSaid);
    check('R85: the maker subtotal names the chosen MR defect and its quantity',
      (await gp.locator('section[aria-labelledby=msTitle]').innerText()).includes(mrDefect + ' × 1'));
    check('shift screen: the MR reject is listed with its casting date and "Pending For Verification"', /Cast on/.test(after) && /Pending For Verification/.test(after), after.match(/Reject[^\n]*\n[^\n]*\n[^\n]*/)?.[0]);
    await shot(gp, 'r83_05_operator_shift', 'tablet', 'Plant profile: the shift screen; the reject reads "Pending For Verification" with its cavity and casting date.');

    // ---- 3. the server's rules, through the API (synthetic): HOLD refusal, casting date after the find, no casting shift at MC
    const shiftCode = (/Shift (S[12])/.exec(head) || [])[1];
    const post = payload => call(mk, 'POST', '/api/register/submissions', { submissionId: require('crypto').randomUUID(), kind: 'Rejection', stationCode: 'MC-LINE', productionDate: day, shiftCode, payload, queued:true, app: 14 });
    const base = { ...capture(shiftCode), machineId: Number(mcMachine), category: 'MR', detectionStage: 'MC', sourceStage: 'MC', quantity: 1, defect: mrDefect, modelId: model.id, bookingPoint: '3A' };
    const invalidTime = await post({...base, dieId:die['1'], castingDate:castDay, detectedLocal:castDay+'T06:00'});
    check('R87: detection outside the shift is refused',invalidTime.status===400 && invalidTime.body.code==='detection_time');
    let r = await post({ ...base, cavityUnreadable: true, castingDate: castDay });
    check('server: an MR reject with an unreadable cavity is refused with the HOLD rule (nothing saved)', r.status === 400 && JSON.stringify(r.body).includes(HOLD_REFUSED), r.status + ' ' + JSON.stringify(r.body).slice(0, 240));
    r = await post({ ...base, dieId: die['1'] });
    check('server: an MR reject without the casting date is refused', r.status === 400 && /casting date/i.test(JSON.stringify(r.body)), r.status + ' ' + JSON.stringify(r.body).slice(0, 240));
    r = await post({ ...base, dieId: die['1'], castingDate: addDays(day, 1) });
    check('server: a casting date after the day the reject was found is refused', r.status >= 400 && JSON.stringify(r.body).includes('casting_after_detection'), r.status + ' ' + JSON.stringify(r.body).slice(0, 240));
    r = await post({ ...base, dieId: die['1'], castingDate: castDay, castingShift: 'S1' });
    check('server: no casting shift at the Machine Shop', r.status === 400, r.status + ' ' + JSON.stringify(r.body).slice(0, 240));
    await a.ctx.close();
    check('no page errors on the Machine Shop maker\'s screens', !a.errors.length, a.errors.join(' | '));

    // ---- 4. PT CRAM: no machine, the casting date and the casting shift (S1/S2), cavity with the HOLD rule
    const b = await actor(browser, 'tablet'); const pp = b.page;
    await signIn(pp, 'op83.pt'); await radio(pp,'shift',cal.currentShift); await startHere(pp);
    await openAction(pp, 'Reject');
    const castShifts = await pp.locator('input[name=castingShift]').evaluateAll(es => es.map(e => e.value));
    check('PT form: the casting shift choices are S1 and S2 only', JSON.stringify(castShifts) === '["S1","S2"]', JSON.stringify(castShifts));
    // R84 (Astra R83 follow-up M3): the choices follow the casting date: the day before the cutover offers A, B and C (the synthetic
    // history), the cutover day S1 and S2 again, and a choice that is not among the new date's shifts is cleared
    const cutDay = (ctx.castingShifts || {}).cutover;
    check('context: the casting schedule names the S1/S2 cutover and the shifts before it (A, B, C)', !!cutDay && JSON.stringify((ctx.castingShifts || {}).before) === '["A","B","C"]', JSON.stringify(ctx.castingShifts));
    const castChoices = () => pp.locator('input[name=castingShift]').evaluateAll(es => es.map(e => e.value + (e.checked ? '*' : '')));
    await pp.locator('input[name=castingDate]').fill(addDays(cutDay, -1)); await settle(pp);
    const beforeCut = await castChoices();
    check('PT form: a casting date before the cutover offers shifts A, B and C', JSON.stringify(beforeCut) === '["A","B","C"]', JSON.stringify(beforeCut));
    await radio(pp, 'castingShift', 'A');
    await pp.locator('input[name=castingDate]').fill(cutDay); await settle(pp);
    const onCut = await castChoices();
    check('PT form: changing the casting date to the cutover day offers S1 and S2 and clears the chosen A', JSON.stringify(onCut) === '["S1","S2"]', JSON.stringify(onCut));
    await pp.locator('input[name=castingDate]').fill(castDay); await radio(pp, 'castingShift', 'S1');
    await pp.locator('input[name=defect]').first().check();
    await pp.locator('select[name=modelId]').selectOption({ label: P83M }); await settle(pp);
    check('PT form: the HOLD rule is said in place of an unreadable-cavity box', (await pp.locator('input[name=cavityUnreadable]').count()) === 0 && (await pp.locator('#cavityHold').count()) === 1);
    await pickDie(pp, '3');
    await shot(pp, 'r83_03b_pt_reject_form', 'tablet', 'Plant profile: a PT CRAM reject: casting date and casting shift (S1 or S2), one wheel, model and cavity with the HOLD rule; PT books no machine.');
    await axe(pp, 'plant-profile PT reject form');
    let ptPosts = 0;
    pp.on('request', r => { if (r.method() === 'POST' && r.url().endsWith('/register/submissions')) ptPosts++; });
    await pp.locator('input[name=castingDate]').evaluate((el, date) => { el.value = date; }, addDays(cutDay, -1));
    await pp.locator('#app form button[type=submit]').click(); await settle(pp);
    check('R85: silent casting date change clears S1 before sending anything',
      ptPosts === 0 && JSON.stringify(await castChoices()) === '["A","B","C"]');
    await pp.locator('input[name=castingDate]').fill(castDay); await radio(pp, 'castingShift', 'S1');
    await pp.locator('#app form button[type=submit]').click(); await pp.waitForSelector('#outboxCount', { timeout: 15000 }); await sent(pp);
    await b.ctx.close();
    check('no page errors on the PT maker\'s screens', !b.errors.length, b.errors.join(' | '));

    // R83 follow-up (Astra R83 L1): a retired shift (A) is not a casting shift on a day after the S1/S2 cutover, and the server's
    // refusal of a missing PT cavity never offers "tick cavity unreadable"
    const pt = await login('op83.pt');
    const ptCtx = ok(await call(pt, 'GET', '/api/register/context'), 'pt context').context || {};
    const ptShift = (ptCtx.openShift || {}).shiftCode;
    const ptBase = { ...capture(ptShift), category: 'CRAM', detectionStage: 'PT', sourceStage: 'GDC', quantity: 1, modelId: model.id, dieId: die['3'], castingDate: castDay, bookingPoint: '4' };
    const ptPost = payload => call(pt, 'POST', '/api/register/submissions', { submissionId: require('crypto').randomUUID(), kind: 'Rejection', stationCode: 'PT-INSP', productionDate: day, shiftCode: ptShift, queued:true, payload: { ...ptBase, defect: 'POROSITY', ...payload }, app: 14 });
    r = await ptPost({ castingShift: 'A' });
    check('server: a PT reject naming retired shift A as the casting shift (cast after the S1/S2 cutover) is refused', r.status === 400 && JSON.stringify(r.body).includes('casting_shift_not_in_force'), r.status + ' ' + JSON.stringify(r.body).slice(0, 240));
    r = await ptPost({ castingShift: 'S1', dieId: null });
    check('server: a PT CRAM reject without its cavity is asked for the die only (no "tick cavity unreadable")', r.status === 400 && JSON.stringify(r.body).includes('Choose the die (cavity no.) that cast the wheel.') && !/tick/.test(JSON.stringify(r.body)), r.status + ' ' + JSON.stringify(r.body).slice(0, 240));

    // R84 (Astra R83 follow-up M3): the casting date decides the casting shift's schedule on the server, in both directions; the
    // casting-age limit (366 days with the plant workflow) is a typing-slip check
    for (const [castOn, cs, want, what] of [[addDays(cutDay, -1), 'A', 201, 'the day before the cutover, shift A'], [addDays(cutDay, -1), 'S1', 400, 'the day before the cutover, shift S1'],
      [cutDay, 'A', 400, 'the cutover day, shift A'], [cutDay, 'S1', 201, 'the cutover day, shift S1'], [addDays(day, -366), 'A', 201, '366 days before, shift A'], [addDays(day, -367), 'A', 400, '367 days before, shift A']]) {
      r = await ptPost({ castingDate: castOn, castingShift: cs, dieId: die['3'] });
      const code = JSON.stringify(r.body);
      check(`server: a PT reject cast ${what} is ${want === 201 ? 'accepted' : 'refused'}`, r.status === want && (want === 201 || (castOn === addDays(day, -367) ? code.includes('casting_too_old') : code.includes('casting_shift_not_in_force'))), r.status + ' ' + code.slice(0, 200));
    }

    // ---- 5. the Section Incharge's handover lists the pending entry as "pending for verification"
    const si = await login('qm83.mc');
    const h = ok(await call(si, 'GET', `/api/register/shifts/handover?shopId=${shops.CNC.id}&productionDate=${day}&shiftCode=${shiftCode}`), 'handover');
    check('handover: the Machine Shop shift lists "1 pending for verification"', (h.exceptions || []).includes('1 pending for verification'), JSON.stringify(h.exceptions));

    // ---- 6. R84 (Astra R83 follow-up M2): a shift whose roster is empty (no machine in service) shows no machines, says why, and a
    // new entry that needs a machine is not saved. The server's context is given an empty roster (as Astra's synthetic context did)
    const e6 = await actor(browser, 'tablet'); const ep = e6.page;
    await ep.route('**/api/register/context**', async route => {
      const res = await route.fetch(); const body = await res.json();
      if (body && body.context && body.context.openShift) body.context.openShift.machineIds = [];
      await route.fulfill({ response: res, json: body });
    });
    await signIn(ep, 'op83.mc');
    const emptyHead = await text(ep);
    check('empty roster: the shift screen says no machines are in service at this station for this shift', (await ep.locator('#noMachinesInService').innerText().catch(() => '')).trim() === NO_MACHINES, emptyHead.slice(0, 200));
    check('empty roster: the machine board has no rows (never the station\'s whole list)', (await ep.locator('section[aria-labelledby=boardTitle] tbody tr').count()) === 0);
    await openAction(ep, 'Reject');
    await radio(ep, 'category', 'MR'); await settle(ep);
    check('empty roster: the reject form offers no machine and says why', (await ep.locator('input[name=machineId]').count()) === 0 && (await ep.locator('#formNoMachines').innerText()).trim() === NO_MACHINES);
    await ep.locator('#app form button[type=submit]').click(); await settle(ep);
    const refusedSave = (await ep.locator('#app form p.error').innerText().catch(() => '')).trim();
    check('empty roster: Save is stopped with the same words (nothing is stored)', refusedSave === NO_MACHINES, refusedSave);
    await shot(ep, 'r84_01_empty_roster_form', 'tablet', 'R84: a shift with no machine in service at the station: the reject form offers no machine, says why, and Save is stopped.');
    await e6.ctx.close();
    const empty = await actor(browser, 'tablet');
    await empty.page.route('**/api/register/context**', async route => {
      const res = await route.fetch(), body = await res.json();
      body.context.openShift.machineIds = [];
      body.context.stations.find(x => x.code === 'MC-LINE').machines = [];
      await route.fulfill({ response: res, json: body });
    });
    await signIn(empty.page, 'op83.mc');
    check('R85: no machines all day still warns on the board', await empty.page.locator('#noMachinesInService').isVisible());
    await openAction(empty.page, 'Reject');
    await radio(empty.page, 'category', 'MR');
    await empty.page.locator('#app form button[type=submit]').click(); await settle(empty.page);
    check('R85: no machines all day stops Save', await empty.page.locator('#formNoMachines').isVisible()
      && (await empty.page.locator('#app form p.error').innerText()).trim() === NO_MACHINES);
    await empty.ctx.close();
    check('no page errors on the empty-roster screens', !e6.errors.length, e6.errors.join(' | '));
  } finally { await browser.close(); }

  const failed = results.filter(x => !x.ok);
  fs.writeFileSync(path.join(OUT, 'r83_plant.json'), JSON.stringify({ synthetic: true, profile: 'plant (S1/S2, two levels, one wheel per punch, cavity HOLD, MR/CRAM casting date at the Machine Shop, no machine list at Start)', checks: results, axe: axeRuns, screenshots: shots }, null, 1));
  console.log(`R83 plant profile: ${results.length - failed.length} of ${results.length} checks pass`);
  process.exit(failed.length ? 1 : 0);
})().catch(e => { console.error(e); process.exit(1); });
