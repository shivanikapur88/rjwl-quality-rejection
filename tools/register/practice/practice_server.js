// R128 (D3): the offline practice page's register. It answers the REAL tablet screens as the API does: the same codes, sentences,
// status words, approval order and calculation (RegisterService, RegisterRules, PlantRates), for one maker, a Section Incharge and
// two HODs, so a reviewer can follow one booking from the tablet to the reports. RegisterR128PracticeTests plays one script against
// the API and against this file and compares every answer. Synthetic or privately staged lists only; nothing is stored or sent.
function createPracticeServer(data, opts) {
  'use strict';
  const { stations, models, catalogue, users, calendar } = data, shops = data.shops, points = data.layout.bookingPoints, teams = data.layout.reviewGroups;
  const practice = opts.practice !== false, cells = data.castingCells || [];
  const now = opts.now || (() => new Date().toISOString());
  // Newest first, as the practice panels read it. `found` is the detection time as punched.
  const list = [], issues = [], stints = [], closes = [], groups = new Map(), closedGroups = new Set();
  let seq = 0;

  // ---------------------------------------------------------------- small helpers
  class Refusal extends Error { constructor(status, code, title, args) { super(title); Object.assign(this, { status, code, args }); } }
  const no = (status, code, title, args) => { throw new Refusal(status, code, title, args); };
  const BAD = 400, FORBIDDEN = 403, MISSING = 404, CONFLICT = 409;
  const cp = (a, b) => a < b ? -1 : a > b ? 1 : 0;
  const by = (...keys) => (a, b) => { for (const k of keys) { const c = cp(k(a), k(b)); if (c) return c; } return 0; };
  const day = d => Date.parse(d + 'T00:00:00Z') / 86400000;
  const addDays = (d, n) => new Date((day(d) + n) * 86400000).toISOString().slice(0, 10);
  const plain = p => Object.fromEntries(Object.entries(p || {}).filter(([, v]) => v !== null && v !== undefined));
  const same = (a, b) => JSON.stringify(Object.entries(plain(a)).sort()) === JSON.stringify(Object.entries(plain(b)).sort());
  const text = v => typeof v === 'string' && v.trim() !== '';
  const sum = (rows, f) => rows.reduce((a, x) => a + (f(x) || 0), 0);
  const groupBy = (rows, f) => { const m = new Map(); for (const r of rows) { const k = f(r); if (!m.has(k)) m.set(k, []); m.get(k).push(r); } return m; };
  const percent = (n, d) => d > 0 ? Number((BigInt(n) * 20000n + BigInt(d)) / (2n * BigInt(d))) / 100 : null;   // half away from zero, exact
  // Hash of a UTF-8 text. The tablet checks a group receipt against it, also where Web Crypto is not offered (a page opened as a file).
  function sha256(s) {
    const K = [], H = []; let c = 2;
    const frac = x => ((x - Math.floor(x)) * 4294967296) | 0;
    for (; K.length < 64; c++) { let prime = true; for (let i = 2; i * i <= c; i++) if (c % i === 0) prime = false; if (prime) { if (H.length < 8) H.push(frac(Math.sqrt(c))); K.push(frac(Math.cbrt(c))); } }
    const b = [...new TextEncoder().encode(s)], n = b.length * 8; b.push(128); while (b.length % 64 !== 56) b.push(0);
    for (let i = 7; i >= 0; i--) b.push(Math.floor(n / 2 ** (8 * i)) & 255);
    const r = (x, k) => x >>> k | x << 32 - k;
    for (let i = 0; i < b.length; i += 64) {
      const w = []; for (let j = 0; j < 16; j++) w.push(b[i + 4 * j] << 24 | b[i + 4 * j + 1] << 16 | b[i + 4 * j + 2] << 8 | b[i + 4 * j + 3]);
      for (let j = 16; j < 64; j++) w.push((r(w[j - 2], 17) ^ r(w[j - 2], 19) ^ w[j - 2] >>> 10) + w[j - 7] + (r(w[j - 15], 7) ^ r(w[j - 15], 18) ^ w[j - 15] >>> 3) + w[j - 16] | 0);
      let [a, d1, d2, d3, e, f, g, h] = H;
      for (let j = 0; j < 64; j++) {
        const t = h + (r(e, 6) ^ r(e, 11) ^ r(e, 25)) + (e & f ^ ~e & g) + K[j] + w[j] | 0, u = (r(a, 2) ^ r(a, 13) ^ r(a, 22)) + (a & d1 ^ a & d2 ^ d1 & d2) | 0;
        h = g; g = f; f = e; e = d3 + t | 0; d3 = d2; d2 = d1; d1 = a; a = t + u | 0;
      }
      [a, d1, d2, d3, e, f, g, h].forEach((x, k) => { H[k] = H[k] + x | 0; });
    }
    return H.map(x => (x >>> 0).toString(16).padStart(8, '0')).join('');
  }

  // ---------------------------------------------------------------- people, places, records
  const userOf = id => users.find(u => u.id === id), nameOf = id => userOf(id)?.name ?? `user ${id}`;
  const stationOf = code => stations.find(s => s.code === code), shopOf = id => shops.find(s => s.id === id);
  const machineCode = id => stations.flatMap(s => s.machines).find(m => m.id === id)?.code ?? null;
  const isMaker = u => u.role === 'Operator', isIncharge = u => u.role === 'QualityManager', isHod = u => u.role === 'PlantQualityManager', reviews = u => isIncharge(u) || isHod(u);
  const inShop = (u, shop) => !u.shops || u.shops.includes(shop);
  const mayReview = (u, shop) => isHod(u) || isIncharge(u) && inShop(u, shop);
  const mayRead = (u, s) => isMaker(u) ? s.createdBy === u.id : isHod(u) || inShop(u, s.shopId);
  const rows = () => list.map(x => x.submission);
  const get = id => rows().find(s => s.submissionId === String(id).toLowerCase());
  const current = s => s.versions.find(v => v.versionNo === s.currentVersion).payload;
  const approvedPayload = s => s.approvedVersion ? s.versions.find(v => v.versionNo === s.approvedVersion).payload : null;
  const rootOf = s => { let r = s; while (r.amendsSubmissionId && get(r.amendsSubmissionId)) r = get(r.amendsSubmissionId); return r; };
  const approvalSeq = s => Math.max(0, ...s.decisions.filter(d => d.decision === 'Verify' || d.decision === 'Approve').map(d => d.seq));
  const pointOf = (kind, p) => kind === 'Rejection' ? points.find(b => b.stage === p.detectionStage && b.categories.includes(p.category))
    : kind === 'Rework' && /^G(12|3A|3B4|5)$/.test(p.reworkStage || '') ? points.find(b => b.code === p.bookingPoint) : undefined;
  const awaitingOf = s => s.status === 'Submitted' ? (s.amendsSubmissionId ? 'approval' : 'verification') : s.status === 'Verified' ? 'approval' : null;
  function statusText(s) {
    return s.status === 'Submitted' ? (s.amendsSubmissionId ? 'Submitted for approval' : 'Pending For Verification')
      : s.status === 'Verified' ? 'Verified (correct entry), awaiting approval' : s.status === 'Returned' ? 'Returned for correction'
      : s.status === 'Approved' ? (!s.amendsSubmissionId ? 'Approved and posted' : s.isReversal ? 'Reversal approved' : 'Amendment approved') : 'Voided as a duplicate';
  }
  function dispositions(s) {
    return s.decisions.filter(d=>['ReworkPass','ReworkFail'].includes(d.decision)).map(d=>({
      ...d,binding:'booking',boundId:s.submissionId,boundVersion:d.versionNo,reason:null
    }));
  }
  function view(s, detail=false) {
    const prev = s.versions.find(v => v.versionNo === s.currentVersion - 1)?.payload, cur = current(s), shown = v => v === undefined ? null : v === true ? 'True' : v === false ? 'False' : String(v);
    const names = prev ? [...new Set([...Object.keys(prev), ...Object.keys(cur)])].sort() : [];
    const outcomes=detail===true&&s.kind==="Rework"&&!s.amendsSubmissionId?dispositions(s):null;
    return { outcomes,outcome:outcomes?.filter(x=>x.versionNo===s.currentVersion).at(-1)??null, submission: JSON.parse(JSON.stringify({ ...s, current: cur, approvedPayload: approvedPayload(s) })), statusText: statusText(s), awaiting: awaitingOf(s),
      changesFromPrevious: names.map(field => ({ field, before: shown(prev[field]), after: shown(cur[field]) })).filter(c => c.before !== c.after) };
  }

  // ---------------------------------------------------------------- what a booking must carry
  const DIE = 'Choose the die (cavity no.) that cast the wheel.', PLANT = ['Rejection', 'Production', 'Rework'];
  const legacyOf = (p, before) => !!before && before.category === p.category;
  // RegisterValidation.Validate, RegisterCatalogue.Check, RegisterMasterRules.Check, PunchRules.Check: each list only when the one before is clean
  function fieldErrors(kind, p, before) {
    const e = [], need = (ok, m) => { if (!ok) e.push(m); }, pos = n => Number.isInteger(n) && n > 0 && n <= 99999;
    if (kind === 'Rejection') {
      const trace = traceError(p, before); if (trace) e.push(trace);
      need(p.machineId > 0 || ['PO', 'PT', 'FI'].includes(p.detectionStage), 'Choose the machine.');
      need(pos(p.quantity), 'Enter how many parts were rejected (1 or more).');
      need(['WarmUp', 'Setting', 'Casting', 'MR', 'CRAM'].includes(p.category), 'Choose the reject category: warm-up, setting, casting defect, MR or CRAM.');
      need(['GDC', 'PO', 'MC', 'PT', 'FI'].includes(p.detectionStage), 'Choose where the defect was found.');
      need(['GDC', 'MC'].includes(p.sourceStage), 'Choose where the defect was made (casting or machining).');
      if (p.category === 'WarmUp') need(p.sourceStage === 'GDC' && p.detectionStage === 'GDC', 'Warm-up is booked at GDC only.');
      if (p.category === 'Casting') need(p.sourceStage === 'GDC' && ['GDC', 'PO'].includes(p.detectionStage), 'Casting defects are made at casting and found at GDC or Post Operations.');
      if (p.category === 'Setting') need(p.sourceStage === 'MC' && p.detectionStage === 'MC', 'Machine setting usage is punched in machining (an operational count: it adds 0 to MR, CR and total rejection).');
      if (p.category === 'MR') need(p.sourceStage === 'MC' && p.detectionStage === 'MC', 'An MR reject is made and found in machining.');
      if (p.category === 'CRAM') need(p.sourceStage === 'GDC' && ['MC', 'PT', 'FI'].includes(p.detectionStage), 'A CRAM reject is a casting defect found after casting (machining, PT or final).');
      if (['Casting', 'MR', 'CRAM'].includes(p.category)) need(text(p.defect), 'Choose the defect.');
    } else if (kind === 'Production') {
      need(p.machineId > 0, 'Choose the machine.');
      need(Number.isInteger(p.produced) && p.produced >= 0 && p.produced <= 99999, 'Enter the parts made this shift; enter 0 if the machine made none.');
    } else if (kind === 'Rework') {
      need(text(p.bookingPoint) && p.bookingPoint.length <= 8, 'Choose the booking point.');
      need(text(p.reworkOperation) && p.reworkOperation.length <= 60, 'Choose the rework operation.');
      need(text(p.defect), 'Choose the phenomenon (what was reworked).');
      need(pos(p.operations), 'Enter how many operations were done (1 or more).');
    } else e.push('Unknown action.');
    if ((p.remarks || '').length > 500) e.push('Remarks are limited to 500 characters.');
    return e;
  }
  function traceError(p, before) {
    const kept = before && !before.dieId && !p.dieId && before.modelId === p.modelId && before.category === p.category && (!p.cavityUnreadable || before.cavityUnreadable);
    return before && (before.detectedLocal ?? null) !== (p.detectedLocal ?? null) ? 'Keep the original detection time when correcting a booking.'
      : (p.cavityUnreadable === true || !(p.dieId > 0)) && !kept ? 'Keep the wheel on HOLD until the Section Incharge confirms the cavity.'
      : !p.castingDate && (!before || before.castingDate || before.category !== p.category) || !text(p.castingShift) && (!before || before.castingShift || before.castingDate !== p.castingDate || before.category !== p.category) ? 'Give the casting date and shift of the wheel.'
      : !before && !text(p.detectedLocal) ? 'Choose a detection time in this shift, no later than now.'
      : !['PO','PT','FI'].includes(p.detectionStage) && !(p.machineId > 0) ? 'Choose the machine.' : !(p.modelId > 0) ? 'Choose the model.' : null;
  }
  function listErrors(st, kind, p) {
    const e = [], all = catalogue[st.code] || [];
    if (kind === 'Rejection') {
      if (p.detectionStage !== st.stage) e.push(`At this station rejects are found at ${st.stage}; choose a ${st.stage} defect.`);
      const bp = pointOf(kind, p);
      if (!bp) e.push(`${p.category} is not booked at ${p.detectionStage}.`);
      else if (p.bookingPoint && p.bookingPoint !== bp.code) e.push(`A ${p.category} reject at ${p.detectionStage} is booked at booking point ${bp.code}, not ${p.bookingPoint}.`);
      if (['Casting', 'MR', 'CRAM'].includes(p.category)) {
        const o = all.find(d => d.stage === p.detectionStage && d.category === p.category && d.name === p.defect);
        if (!o) e.push(`Choose the defect from the ${p.detectionStage} ${p.category} list.`);
        else if (o.requiresRemark && !text(p.remarks)) e.push('Say what the defect was in the remarks ("Others").');
      } else if (p.category === 'Setting' && !all.some(d => d.category === 'Setting')) e.push('Machine setting is not punched at this stage.');
      else if (text(p.defect)) e.push('Warm-up and setting rejects have no defect name.');
    } else if (kind === 'Rework') {
      const bp = points.find(b => b.code === p.bookingPoint);
      if (!bp) return ['Choose the booking point.'];
      if (bp.stage !== st.stage) e.push(`Booking point ${bp.code} (${bp.name}) is not booked at this station.`);
      if (bp.reworkGroup !== p.reworkStage) e.push(`Booking point ${bp.code} books rework of group ${bp.reworkGroup}, not ${p.reworkStage}.`);
      const rowsOf = c => all.filter(d => d.category === c && d.stage === p.reworkStage && d.operation === p.reworkOperation), op = rowsOf('ReworkOperation')[0];
      if (!op) return [...e, `This rework operation is not in the ${p.reworkStage} matrix.`];
      const cause = rowsOf('ReworkCause').find(d => d.name === p.defect);
      if (!cause) e.push(`"${p.defect}" is not a phenomenon of ${op.name} in the ${p.reworkStage} matrix.`);
      else if (cause.requiresRemark && !text(p.remarks)) e.push('Say what it was in the remarks ("Others").');
    }
    return e;
  }
  function masterErrors(st, kind, p) {
    const needModel = kind === 'Production' ? p.produced > 0 : kind === 'Rejection', needDie = kind === 'Production' ? needModel && st.stage === 'GDC' : ['WarmUp', 'Casting', 'CRAM'].includes(p.category);
    if (!needModel && !p.modelId && !p.dieId) return [];
    const m = models.find(x => x.id === p.modelId), e = [];
    if (!m) return [needModel ? 'Choose the model.' : 'Unknown model.'];
    if (!m.isActive) e.push('This model is no longer in production.');
    if (p.dieId) { const d = m.dies.find(x => x.id === p.dieId); if (!d) e.push("This die (cavity) is not one of the model's."); else if (!d.isActive) e.push('This die (cavity) is retired.'); }
    else if (needDie && !p.cavityUnreadable) e.push(DIE);
    return e;
  }
  function punchErrors(kind, p, before) {
    if (kind === 'Rework') return p.operations !== 1 && !(before && before.operations === p.operations && before.reworkOperation === p.reworkOperation) ? ['Book one rework operation at a time.'] : [];
    if (kind !== 'Rejection') return [];
    return p.quantity !== 1 && !(legacyOf(p, before) && before.quantity === p.quantity) ? ['One punch is one wheel: punch again for each rejected wheel (10 wheels = 10 punches).'] : [];
  }
  function checkPayload(st, kind, p, before) {
    for (const f of [() => fieldErrors(kind, p, before), () => listErrors(st, kind, p), () => masterErrors(st, kind, p), () => punchErrors(kind, p, before)]) {
      const e = f(); if (e.length) no(BAD, 'invalid_entry', e.join(' '));
    }
  }
  // RegisterService.CheckMachineAsync
  function checkMachine(st, kind, id) {
    if (!['Production', 'Rejection', 'LeakTest'].includes(kind) && id == null) return;
    const downstream = ['PO', 'PT', 'FI'].includes(st.stage), here = st.machines.some(m => m.id === id);
    if (downstream && kind === 'Rejection' && id == null) return;
    if (downstream && !here) no(BAD, 'machine_not_at_station', 'This machine does not work at this station.');
    if (id == null) no(BAD, 'machine_required', 'Choose the machine.');
    const at = stations.find(s => s.machines.some(m => m.id === id));
    if (!at || at.shopId !== st.shopId) no(BAD, 'machine_not_in_shop', "This machine is not in the station's shop.");
    if (!here) no(BAD, 'machine_not_at_station', 'This machine does not work at this station.');
  }
  // RegisterService.CheckCastingAsync with the confirmed rules
  function checkCasting(st, kind, p, date, shift, before) {
    const maker = data.makerWorkflow === true, production = kind === 'Production';
    if (maker) {
      if (kind === 'Rework') {
        const bp = points.find(b => b.code === p.bookingPoint && b.stage === st.stage && b.reworkGroup === p.reworkStage);
        const issue = !bp ? 'Choose the rework operation.' : !p.castingDate || !text(p.castingShift) ? 'Give the casting date and shift of the wheel.' : !(p.modelId > 0) ? 'Choose the model.'
          : !(p.dieId > 0) || p.cavityUnreadable ? DIE : (['GDC', 'MC'].includes(st.stage) ? !(p.machineId > 0) : p.machineId != null) ? 'Check the machine for this rework stage.' : null;
        if (issue) no(BAD, 'maker_workflow', issue);
      }
      const casting = st.stage === 'GDC' && PLANT.includes(kind);
      const unchanged = before && kind !== 'Rework' && ['castingCell', 'machineId', 'modelId', 'dieId'].every(k => (p[k] ?? null) === (before[k] ?? null));
      const machine = st.machines.find(m => m.id === p.machineId);
      if (casting ? !unchanged && (!cells.includes(p.castingCell) || machine?.reviewCell && machine.reviewCell !== p.castingCell) : p.castingCell != null) no(BAD, 'maker_workflow', 'Check the casting cell.');
    }
    if (!production && (p.grossMachining != null || !maker && p.castingCell != null)) no(BAD, 'production_stage', 'Check the production station and cavity.');
    if (production) {
      const downstream = ['PO', 'PT', 'FI'].includes(st.stage), basis = before ? before.grossMachining ?? null : st.stage === 'MC' ? true : null;
      if (downstream && !before) no(BAD, 'production_stage', 'Production at this stage comes from the upstream stage.');
      if ((p.grossMachining ?? null) !== basis || p.grossMachining != null && st.stage !== 'MC') no(BAD, 'production_stage', 'Check the production basis before saving.');
      const cellOk = st.stage !== 'GDC' ? p.castingCell == null : before && (before.castingCell ?? null) === (p.castingCell ?? null) && before.machineId === p.machineId || cells.includes(p.castingCell);
      if (!cellOk) no(BAD, 'production_stage', 'Check the casting cell.');
      if (p.productionStage != null || st.stage !== 'GDC' && (p.dieId != null || p.cavityUnreadable)) no(BAD, 'production_stage', 'Check the production station and cavity.');
      return;
    }
    if (kind !== 'Rejection' && (p.detectionShift != null || p.deviceCapturedAt != null || p.detectionSource != null)) no(BAD, 'detection_time', 'Only a rejection carries a detection time.');
    if (kind === 'Rejection') {
      if (before && ['detectedLocal', 'deviceCapturedAt', 'detectionSource', 'detectionShift'].some(k => (p[k] ?? null) !== (before[k] ?? null))) no(BAD, 'detection_locked', 'Keep the original detection time when correcting a booking.');
      detection(p, date, shift, before);
    } else if (!maker) return;
    const kept = before && before.castingDate === p.castingDate && before.castingShift === p.castingShift;
    if (kind === 'Rework' && p.castingDate === date && startOf(p.castingShift) > startOf(shift)) no(BAD, 'casting_after_detection', 'The casting date is after the day the reject was found.');
    if (!kept && (!p.castingDate || !text(p.castingShift))) no(BAD, 'casting_required', 'Give the casting date and shift of the wheel.');
    if (p.castingShift && !kept) {
      const known = calendar.shifts.some(s => s.shiftCode === p.castingShift), before2 = data.castingShifts?.cutover && p.castingDate < data.castingShifts.cutover;
      if (!known && !data.castingShifts?.before?.includes(p.castingShift)) no(BAD, 'casting_shift_unknown', "Choose the casting shift from the plant's shifts.");
      if (before2 ? !data.castingShifts.before.includes(p.castingShift) : !known) no(BAD, 'casting_shift_not_in_force', `Shift ${p.castingShift} was not worked on the casting date. Choose the casting shift from the shifts in force that day.`, [p.castingShift]);
    }
    if (p.castingDate > date) no(BAD, 'casting_after_detection', 'The casting date is after the day the reject was found.');
    if (!kept && day(p.castingDate) < day(date) - 366) no(BAD, 'casting_too_old', 'The casting date is more than 366 days before the day the reject was found. Check the date.', ['366']);
  }
  const startOf = code => calendar.shifts.find(s => s.shiftCode === code)?.startTime.slice(0, 5) ?? '';
  // The plant's hours: a shift runs to the start of the next one; the last one runs past midnight.
  function shiftOf(local) {
    const starts = [...calendar.shifts].sort(by(s => s.startTime)), t = local.slice(11, 16), at = [...starts].reverse().find(s => s.startTime.slice(0, 5) <= t);
    return at ? { date: local.slice(0, 10), shift: at.shiftCode } : { date: addDays(local.slice(0, 10), -1), shift: starts.at(-1).shiftCode };
  }
  function detection(p, date, shift, before) {
    const wrong = () => no(BAD, 'detection_time', 'Choose a detection time in this shift, no later than now.');
    if (!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}$/.test(p.detectedLocal || '')) wrong();
    const found = shiftOf(p.detectedLocal), at = new Date(p.detectedLocal + ':00+05:30').toISOString();
    if (p.castingDate > found.date) no(BAD, 'casting_after_detection', 'The casting date is after the day the reject was found.');
    if (p.castingDate === found.date && startOf(p.castingShift) > startOf(found.shift)) no(BAD, 'casting_window', 'Choose a casting shift that had started by the detection time.');
    if (before) return;
    // The practice page shows one fixed production day, whatever the reader's own clock says.
    if (found.date !== date || found.shift !== shift || !practice && at > now()) wrong();
    const stamp = Date.parse(p.deviceCapturedAt), minute = Date.parse(at);
    if (p.detectionShift !== found.shift || !practice && p.detectionSource !== (tagOf(p) ? 'hold' : 'tablet') || !(stamp >= minute && stamp < minute + 60000)
      || !practice && (stamp > Date.parse(now()) + 120000 || !tagOf(p) && stamp < Date.parse(now()) - 300000))
      no(BAD, 'detection_capture', 'Check the tablet clock and start the current shift before saving.');
  }

  // ---------------------------------------------------------------- the approved bookings
  /** Payload in force of a booking's chain, and the numbers of the chain (RegisterService.InForceAsync). */
  /** RegisterService.WeldBaseAsync: what a change is judged against; for a cancelled rejection what the booking last said. */
  function basisOf(target, exclude) {
    const root = rootOf(target), now = inForce(target, exclude).payload; if (now || target.kind !== 'Rejection') return now;
    const last = rows().filter(s => s !== root && rootOf(s) === root && s.submissionId !== exclude && !s.isReversal && s.status === 'Approved').sort(by(s => s.approvedAt, approvalSeq)).at(-1) || root;
    return approvedPayload(last) || current(last);
  }
  function inForce(target, exclude) {
    const root = rootOf(target), chain = rows().filter(s => rootOf(s) === root);
    let p = approvedPayload(root) || current(root);
    for (const a of chain.filter(s => s !== root && s.submissionId !== exclude && s.status === 'Approved').sort(by(s => s.approvedAt, approvalSeq))) p = a.isReversal ? null : approvedPayload(a);
    return { payload: p, own: chain.map(s => s.submissionId) };
  }
  /** PostedView.Resolve: approved bookings as amended; a reversal removes its booking. */
  function posted(shopIds, from, to, asOf) {
    const inside = rows().filter(s => (!shopIds || shopIds.includes(s.shopId)) && s.productionDate >= from && s.productionDate <= to && s.status === 'Approved' && (!asOf || s.approvedAt <= asOf));
    const result = new Map(), fact = (s, p, at) => ({ submissionId: s.submissionId, kind: s.kind, shopId: s.shopId, stationCode: s.stationCode, productionDate: s.productionDate, shiftCode: s.shiftCode, payload: p, postedAt: at });
    for (const s of [...inside].reverse().filter(s => !s.amendsSubmissionId)) result.set(s.submissionId, fact(s, approvedPayload(s), s.approvedAt));
    for (const a of inside.filter(s => s.amendsSubmissionId).sort(by(s => s.approvedAt, approvalSeq))) {
      const root = rootOf(a);
      if (a.isReversal) result.delete(root.submissionId); else if (root.status === 'Approved') result.set(root.submissionId, fact(root, approvedPayload(a), a.approvedAt));
    }
    return [...result.values()].sort(by(f => f.productionDate, f => f.shiftCode, f => f.postedAt));
  }
  const counts = c => c !== 'Setting', qty = f => f.payload.quantity || 0;
  function producing(shopId) {
    return [...new Set(stations.filter(s => s.shopId === shopId && !['PO', 'PT', 'FI'].includes(s.stage) && s.kinds.includes('Production')).flatMap(s => s.machines.map(m => m.id)))].sort((a, b) => a - b);
  }
  function machineShift(ids, facts) {
    return ids.map(id => {
      const mine = facts.filter(f => f.payload.machineId === id), prod = mine.filter(f => f.kind === 'Production'), rej = mine.filter(f => f.kind === 'Rejection');
      const loss = c => sum(rej.filter(f => f.payload.category === c), qty), setting = loss('Setting'), mr = loss('MR'), rejects = sum(rej.filter(f => counts(f.payload.category)), qty);
      const made = prod.length ? sum(prod, f => f.payload.produced) : null, ran = prod.filter(f => f.payload.produced > 0), gross = ran.length > 0 && ran.every(f => f.payload.grossMachining === true);
      const conflict = 'Conflicting production and rejection counts';
      const state = made === null ? 'Production count missing' : ran.length && prod.some(f => f.payload.produced === 0) ? conflict
        : setting > 0 && (made === 0 || gross && setting + mr > made) ? conflict : rejects > 0 && (rejects > made || ran.some(f => f.payload.noRejectsConfirmed)) ? conflict
        : made === 0 ? 'Confirmed zero production' : rejects > 0 ? 'Ran with rejects' : ran.every(f => f.payload.noRejectsConfirmed) ? 'Ran with confirmed zero rejects' : 'Ran; no rejects punched and none confirmed';
      return { machineId: id, state, produced: made, rejects, setting, mr, cram: loss('CRAM') };
    });
  }
  /** PlantRates.Of: the plant's five methods on any set of approved bookings. */
  function plantRates(facts) {
    const stage = f => ({ GDC: 'GDC', CNC: 'MC' })[shopOf(f.shopId)?.code];
    const count = s => {
      const all = facts.filter(f => f.kind === 'Production' && stage(f) === s).map(f => f.payload), ran = all.filter(p => p.produced > 0);
      const g = ran.some(p => p.grossMachining === true), h = ran.some(p => p.grossMachining !== true);
      return { basis: !all.length || all.some(p => p.produced == null) ? 'Missing' : g && h ? 'Mixed' : g ? 'Gross' : h ? 'Historical' : 'Idle', input: sum(all, p => p.produced) };
    };
    const lost = (c, d) => sum(facts.filter(f => f.kind === 'Rejection' && f.payload.category === c && (!d || d(f.payload.detectionStage))), qty);
    const actual = (c, setting) => { if (c.basis === 'Missing' || c.basis === 'Mixed') return null; const n = c.basis === 'Gross' ? c.input - setting : c.input; return n < 0 ? null : n; };
    const cast = count('GDC'), mach = count('MC'), setting = lost('Setting'), casting = actual(cast, 0), machining = actual(mach, setting);
    const gdc = lost('Casting', d => d !== 'PO') + lost('WarmUp'), po = lost('Casting', d => d === 'PO'), mr = lost('MR'), cram = lost('CRAM'), cr = gdc + po;
    const pt = lost('CRAM', d => d === 'PT'), fi = lost('CRAM', d => d === 'FI');
    return { casting, machining, gross: mach.input, setting, gdc, po, cr, mr, pt, fi, mcCram: cram - pt - fi, cram, plant: cr + mr + cram, over: machining === null && mach.basis === 'Gross' };
  }
  function period(shopIds, from, to, asOf) {
    const facts = posted(shopIds, from, to, asOf), missing = [];
    const codes = [...new Set([...calendar.shifts.map(s => s.shiftCode), ...facts.map(f => f.shiftCode)])];
    for (const shop of shops.filter(s => ['GDC', 'CNC'].includes(s.code) && (!shopIds || shopIds.includes(s.id))))
      for (let d = from; d <= to; d = addDays(d, 1)) for (const code of codes) {
        const here = facts.filter(f => f.shopId === shop.id && f.productionDate === d && f.shiftCode === code);
        const gaps = here.length ? machineShift(producing(shop.id), here).filter(m => m.produced === null).length : 0;
        const [, m, n] = d.split('-').map(Number);
        if (gaps) missing.push(`${n} ${['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'][m - 1]} ${code} ${shop.code}: ${gaps} missing count${gaps === 1 ? '' : 's'}. Approved rejects retained on detection day.`);
      }
    const q = plantRates(facts);
    const rate = (name, rejects, production, basis, onMachining) => {
      const value = percent(rejects, production ?? 0), settingAboveCount = onMachining && q.over;
      return { name, rejects, production, rate: value, basis, exclusions: missing, settingAboveCount, text: `${name}: ` + (settingAboveCount ? `${rejects} rejects · setting above the production count · rate not assessed`
        : production === null ? `${rejects} rejects · production count missing` : production === 0 ? `${rejects} rejects · no production · rate not assessed` : `${rejects} / ${production} = ${value.toFixed(2)}%`) };
    };
    return { facts, missing, rates: [rate('Overall', q.plant, q.casting, 'CR + MR + CRAM over GDC production', false),
      rate('CR', q.cr, q.casting, 'warm-up + casting defects over GDC production (setting usage adds 0)', false),
      rate('MR', q.mr, q.machining, 'machining rejects over machining production', true), rate('CRAM', q.cram, q.machining, 'casting defects found after casting over machining production', true)] };
  }
  const SOURCE = 'Synthetic data (not plant figures)';
  const readable = u => isHod(u) || !u.shops ? null : u.shops;
  function reader(u, title) { if (!reviews(u) && u.role !== 'Management') no(FORBIDDEN, 'not_reader', title); }
  const closeOf = (shopId, date, shift) => closes.find(c => c.shopId === shopId && c.productionDate === date && c.shiftCode === shift);
  const isFinal = c => ['Closed', 'Not worked'].includes(c?.status);
  function openShifts(shopIds, date) {
    const open = [];
    for (const shop of shops.filter(s => !shopIds || shopIds.includes(s.id))) {
      const mine = rows().filter(s => s.shopId === shop.id && s.productionDate === date), here = stints.filter(a => a.shopId === shop.id && a.productionDate === date);
      for (const code of new Set([...calendar.shifts.map(s => s.shiftCode), ...mine.map(s => s.shiftCode), ...here.map(a => a.shiftCode)])) {
        const close = closeOf(shop.id, date, code);
        if (isFinal(close)) continue;
        if (close) open.push(`${shop.code} ${code}: ${close.reopenedAt ? 'Reopened' : close.status}`);
        else if (mine.some(s => s.shiftCode === code) || here.some(a => a.shiftCode === code && a.stationCode)) open.push(`${shop.code} ${code}: Open`);
        else if (['GDC', 'CNC'].includes(shop.code) && producing(shop.id).length) open.push(`${shop.code} ${code}: Awaiting first entry`);
      }
    }
    return open;
  }
  const covers = mine => { const part = !mine || shops.every(s => mine.includes(s.id)) ? [] : mine.length ? shops.filter(s => mine.includes(s.id)).map(s => s.name || s.code) : ['-']; return { wholePlant: !part.length, shops: part, castingInScope: stations.some(s => s.stage === 'GDC' && (!mine || mine.includes(s.shopId))), machiningInScope: !mine || shops.some(s => s.code === 'CNC' && mine.includes(s.id)), rejectsCounted: true }; };   // R128 D2, D8
  function morning(u, date) {
    reader(u, 'The morning screen is for Quality Managers and Management.');
    const mine = readable(u), { facts, rates } = period(mine, date, date), open = openShifts(mine, date);
    const today = rows().filter(s => s.productionDate === date && (!mine || mine.includes(s.shopId))), n = st => today.filter(s => s.status === st && !settled(s)).length;
    const rej = facts.filter(f => f.kind === 'Rejection'), rework = facts.filter(f => f.kind === 'Rework'), wheels = rej.filter(f => counts(f.payload.category));
    const waiting = today.filter(s => ['Submitted', 'Verified'].includes(s.status)), fresh = waiting.filter(s => !s.amendsSubmissionId);
    const top = [...groupBy(wheels, f => f.payload.defect ?? f.payload.category)].map(([defect, f]) => ({ defect, qty: sum(f, qty) })).sort((a, b) => b.qty - a.qty || a.defect.localeCompare(b.defect)).slice(0, 3);
    return { date, source: SOURCE, provisional: open.length > 0, provisionalNote: open.length ? 'Provisional: some shifts are not closed; figures may still change.' : 'Every expected shift is closed or confirmed as not worked.',
      rates, openShifts: open, topDefects: top, awaitingApproval: n('Submitted') + n('Verified'), returned: n('Returned'), leakage: [],
      reworkOperations: Object.fromEntries([...groupBy(rework, f => `${f.payload.reworkStage} ${f.payload.reworkOperation}`)].sort((a, b) => cp(a[0], b[0])).map(([k, f]) => [k, sum(f, x => x.payload.operations)])),
      figures: { rejectedApproved: sum(wheels, qty), rejectedAwaitingSignOff: sum(fresh.filter(s => s.kind === 'Rejection' && counts(current(s).category)), s => current(s).quantity),
        warmUpApproved: sum(rej.filter(f => f.payload.category === 'WarmUp'), qty), settingApproved: sum(rej.filter(f => f.payload.category === 'Setting'), qty),
        reworkOperationsApproved: sum(rework, f => f.payload.operations), rcmOperationsApproved: sum(rework.filter(f => ['GDC', 'G12'].includes(f.payload.reworkStage)), f => f.payload.operations),
        awaitingVerification: fresh.filter(s => s.status === 'Submitted').length, awaitingApproval: fresh.filter(s => s.status === 'Verified').length, returned: n('Returned'), twoLevel: true,
        adjustmentsAwaitingApproval: waiting.length - fresh.length, awaitingAnotherHod: 0 }, reads: 1, ...covers(mine) };
  }
  function range(from, to, most, code, title) { if (!(to >= from) || day(to) - day(from) > most) no(BAD, code, title); }
  function periodReport(u, from, to, asOf) {
    reader(u, 'Reports are for Quality Managers and Management.');
    range(from, to, 92, 'period_invalid', 'Choose a period of at most 93 days.');
    const p = period(readable(u), from, to, asOf), name = id => { for (const m of models) { const d = m.dies.find(x => x.id === id); if (d) return `${m.modelName} ${d.cavityNo}`; } return `die ${id}`; };
    const dies = [...groupBy(p.facts.filter(f => f.payload.dieId), f => f.payload.dieId)].map(([id, f]) => {
      const made = f.filter(x => x.kind === 'Production' && !x.payload.productionStage && shopOf(x.shopId)?.code === 'GDC'), cast = made.length && made.every(x => x.payload.produced != null) ? sum(made, x => x.payload.produced) : null, n = sum(f.filter(x => x.kind === 'Rejection' && ['WarmUp', 'Casting', 'CRAM'].includes(x.payload.category)), qty);
      return { die: name(id), wheelsCast: cast, castingOriginRejects: n, rate: percent(n, cast), provisional: !(cast >= 2000) };
    }).sort((a, b) => (b.provisional ? -1 : b.rate ?? -1) - (a.provisional ? -1 : a.rate ?? -1));
    const wip = isIncharge(u) ? [] : ['HT', 'MC'].map(location => ({ figures: { location, opening: null, receipts: 0, issues: 0, returns: 0, closing: null, adjustment: null, note: 'opening count missing: no adjustment can be worked out' }, openingCounts: 0, closingCounts: 0, expectedClosing: null }));
    return { from, to, source: SOURCE, view: asOf ? `As it stood at ${asOf}` : 'Amended view (approved amendments and reversals applied)', rates: p.rates, excluded: p.missing, dies, wip, ...covers(readable(u)) };
  }
  function shiftMap(u, from, to) {
    reader(u, 'Reports are for Quality Managers and Management.');
    range(from, to, 92, 'period_invalid', 'Choose a period of at most 93 days.');
    const facts = posted(readable(u), from, to).filter(f => f.kind === 'Rejection' || f.kind === 'Rework');
    const map = [...groupBy(facts, f => f.productionDate + '|' + f.shiftCode)].map(([k, f]) => ({ date: k.split('|')[0], booked: k.split('|')[1], reported: /^S[12]$/.test(k.split('|')[1]) ? k.split('|')[1] : 'Unresolved',
      wheels: sum(f.filter(x => x.kind === 'Rejection' && counts(x.payload.category)), qty), operations: sum(f.filter(x => x.kind === 'Rework'), x => x.payload.operations), bookings: f.length, beforeCutover: false })).sort(by(r => r.date, r => r.booked));
    const total = key => [...groupBy(map, r => r[key])].map(([shift, r]) => ({ shift, wheels: sum(r, x => x.wheels), operations: sum(r, x => x.operations), bookings: sum(r, x => x.bookings) })).sort(by(t => t.shift));
    return { from, to, cutover: null, map: {}, rows: map, byBooked: total('booked'), byReported: total('reported'), balanced: true, notes: [] };
  }

  // ---------------------------------------------------------------- HOLD
  const tagOf = p => (p?.holdTag || '').trim().toUpperCase();
  const HOLD_TEXT = 'Check the HOLD tag and confirmed cavity with the Section Incharge. Only one matching booking is allowed.';
  const holdFor = (shop, tag, root) => { const all = issues.filter(i => i.issue === 8 && i.shopId === shop && i.ref.toUpperCase() === tag && (!i.finishedAt || i.bookingId && i.bookingId === root)); return all.find(i => i.bookingId) || all[0]; };
  function onlyOwner(shop, from, tag, owner, closing) {
    for (const s of rows().filter(s => s.kind === 'Rejection' && s.shopId === shop && s.productionDate >= from && s.status !== 'Voided')) {
      const root = rootOf(s);
      if (!root.versions.some(v => tagOf(v.payload) === tag) && !s.versions.some(v => tagOf(v.payload) === tag)) continue;
      if (root.submissionId !== owner && issues.some(i => i.bookingId === root.submissionId && i.ref.toUpperCase() === tag)) continue;
      if (root.submissionId !== owner || closing && s.status !== 'Approved') return false;
    }
    return true;
  }
  function holdOk(st, date, shift, p, existing, reversal) {
    const root = existing ? rootOf(existing) : null, original = root ? tagOf(root.versions[0].payload) : tagOf(p), tag = reversal ? original : tagOf(p);
    if (tag !== original) return false;
    if (!tag) return true;
    const h = holdFor(st.shopId, tag, root?.submissionId);
    if (!h || !h.resolved || !h.cavity || h.station !== st.code || date < h.date) return false;
    if (!root && (p.detectionSource !== 'hold' || p.deviceCapturedAt !== h.resolved || day(date) - day(h.date) > 1 || !practice && !(now() >= h.created && Date.parse(now()) - Date.parse(h.created) <= 86400000))) return false;
    if (root && !practice && root.createdAt < h.resolved) return false;
    if (!reversal && (p.quantity !== 1 || p.modelId !== h.modelId || h.machine && machineCode(p.machineId) !== h.machine || !models.find(m => m.id === h.modelId)?.dies.some(d => d.id === p.dieId && d.cavityNo === h.cavity))) return false;
    if (h.bookingId) return h.bookingId === root?.submissionId;
    return onlyOwner(st.shopId, h.date, tag, root?.submissionId, false);
  }
  /** HoldClosure.AfterApprovalAsync: the approval of a rejection closes the one open, confirmed HOLD whose tag it carries. */
  function closeHold(s, approver) {
    if (s.kind !== 'Rejection' || s.status !== 'Approved' || s.amendsSubmissionId) return;
    const tag = tagOf(s.versions[0].payload), open = tag ? issues.filter(i => i.issue === 8 && i.shopId === s.shopId && i.ref.toUpperCase() === tag && !i.finishedAt && i.resolved) : [];
    if (open.length !== 1) return;
    const h = open[0], p = approvedPayload(s);
    if (s.stationCode !== h.station || p.modelId !== h.modelId || h.machine && machineCode(p.machineId) !== h.machine || !models.find(m => m.id === h.modelId)?.dies.some(d => d.id === p.dieId && d.cavityNo === h.cavity) || !onlyOwner(s.shopId, h.date, tag, s.submissionId, true)) return;
    Object.assign(h, { finishedAt: opts.holdTime?.(h) || now(), finishedBy: approver, bookingId: s.submissionId, effectiveId: s.submissionId, effectiveVersion: s.approvedVersion });
  }
  const issueView = (i, u) => {
    const live = i.bookingId ? inForce(get(i.bookingId)) : null, last = live && rows().filter(s => rootOf(s).submissionId === i.bookingId && s.status === 'Approved').sort(by(s => s.approvedAt, approvalSeq)).at(-1);
    const open = i.issue === 8 && !i.finishedAt, extra = opts.issueTimes?.(i, u);
    const owner = open && i.resolved && rows().find(s=>s.kind==='Rejection' && !s.amendsSubmissionId &&
      s.shopId===i.shopId && s.createdAt>=i.created && ['Submitted','Verified','Returned'].includes(s.status) &&
      tagOf(s.versions.at(-1).payload)===i.ref.trim().toUpperCase());
    return { ...(owner?{bookingState:owner.status==='Returned'?'returned':'waiting'}:{}), machine: null, ref: null, modelId: null, cavity: null, resolved: null, resolvedBy: null, finishedAt: null, finishedBy: null, bookingId: null, effectiveId: null, effectiveVersion: null, closurePending: false, ...i,
      holdReviewAtUtc: open ? new Date(Date.parse(i.created) + 86400000).toISOString() : null, holdCheckedAtUtc: open ? now() : null, requiresReconciliation: !!i.bookingId && (!live.payload || last.submissionId !== i.effectiveId), ...extra };
  };

  // ---------------------------------------------------------------- bookings
  const OPERATOR_ONLY = 'Only operators punch entries.', CLASH = "This machine's production for this shift (and die) is already recorded. Correct that entry (or ask the Quality Manager to amend it) instead of punching it again.";
  const CLASH_AT_APPROVAL = "This machine's production for this shift (and die) was recorded again after this amendment was made. Approving it would count the production twice. Nothing was approved: return the amendment, or amend the entry recorded since.";
  function clash(shop, date, shift, p, self, replaces) {
    return rows().some(x => {
      if (x.kind !== 'Production' || x.amendsSubmissionId || x.shopId !== shop || x.productionDate !== date || x.shiftCode !== shift || x.submissionId === self || x.submissionId === replaces || x.status === 'Voided') return false;
      const { payload: c, own } = inForce(x, self);
      if (own.includes(self) || replaces && own.includes(replaces) || !c) return false;
      return c.machineId === p.machineId && (c.produced === 0 || p.produced === 0 || (c.modelId ?? null) === (p.modelId ?? null) && (c.dieId ?? null) === (p.dieId ?? null) && (!c.castingCell || !p.castingCell || c.castingCell === p.castingCell));
    });
  }
  const openStint = u => stints.filter(a => a.userId === u.id && !a.endedAt && !a.handoverAt).at(-1) || null;
  const reversalRequests=new WeakMap();
  function echoed(p) {
    return {...plain(p),...(p?.selectionTrace ? {selectionTrace:Object.entries(plain({...p.selectionTrace,proof:null})).sort()} : {})};
  }
  function sameReversal(a,b) {
    return !!a && !!b && same({...a,selectionTrace:null},{...b,selectionTrace:null}) &&
      same({...a.selectionTrace,proof:null},{...b.selectionTrace,proof:null});
  }
  function submit(u, b) {
    const id = String(b.submissionId).toLowerCase(), old = get(id);
    if (old) {
      const original=old.versions[0].payload;
      const known=reversalRequests.get(old);
      const empty=!known && old.isReversal && b.isReversal && same(b.payload,{});
      const target=old.amendsSubmissionId && get(old.amendsSubmissionId);
      const traced=!known && old.isReversal && b.isReversal && b.payload?.selectionTrace && target &&
        sameReversal(inForce(target,id).payload,b.payload) && same(original,{...b.payload,selectionTrace:null});
      if ((old.reason||'').trim()!==(b.reason||'').trim() || old.createdBy !== u.id || old.kind !== b.kind || old.stationCode !== b.stationCode || old.productionDate !== b.productionDate || old.shiftCode !== b.shiftCode || (known ? !same(known,echoed(b.payload)) : !empty && !traced && !same(original, b.payload)) || (old.amendsSubmissionId ?? null) !== (b.amendsSubmissionId ?? null) || old.isReversal !== !!b.isReversal)
        no(CONFLICT, 'submission_id_reused', 'This submission id was already used for a different entry. The phone must make a new one.');
      return { status: 200, body: { submission: view(old).submission, alreadySubmitted: true } };
    }
    const st = stationOf(b.stationCode); let p = plain(b.payload); if (!st) no(MISSING, 'station_not_found', 'Station not found.');
    let target = null, before = null;
    if (b.amendsSubmissionId) {
      if (!reviews(u)) no(FORBIDDEN, 'amend_not_allowed', 'Only a Quality Manager records an amendment.');
      target = get(b.amendsSubmissionId);
      if (target?.status !== 'Approved') no(CONFLICT, 'amend_target_not_posted', 'Only a posted (approved) entry can be amended or reversed.');
      if (!mayReview(u, target.shopId)) no(FORBIDDEN, 'shop_not_assigned', 'This entry is outside your shops.');
      if (!text(b.reason)) no(BAD, 'reason_required', 'Give the reason for the amendment.');
      if (target.kind !== b.kind || target.stationCode !== b.stationCode || target.productionDate !== b.productionDate || target.shiftCode !== b.shiftCode) no(BAD, 'amend_mismatch', "An amendment keeps the entry's action, station, day and shift.");
      before = basisOf(target);
    } else {
      if (!isMaker(u)) no(FORBIDDEN, 'not_operator', OPERATOR_ONLY);
      if (!st.kinds.includes(b.kind)) no(BAD, 'action_not_at_station', 'This action is not done at this station.');
      if (!stints.some(a => a.userId === u.id && a.stationCode === st.code && a.productionDate === b.productionDate && a.shiftCode === b.shiftCode)) no(CONFLICT, 'shift_not_started', 'Start your shift at this station first (sign in, choose the station and your machines).');
    }
    if (!b.isReversal) { checkPayload(st, b.kind, p, before); checkMachine(st, b.kind, p.machineId ?? null); checkCasting(st, b.kind, p, b.productionDate, b.shiftCode, before); }
    if (!target && isFinal(closeOf(st.shopId, b.productionDate, b.shiftCode))) no(CONFLICT, 'shift_closed', 'This shift is closed. A late entry needs the Quality Manager: the plant QM reopens the shift, or it is recorded as an amendment.');
    if (b.kind === 'Rejection' && !holdOk(st, b.productionDate, b.shiftCode, p, target, !!b.isReversal)) no(CONFLICT, 'hold_mismatch', HOLD_TEXT);
    if (!b.isReversal && b.kind === 'Production' && clash(st.shopId, b.productionDate, b.shiftCode, p, id, b.amendsSubmissionId)) no(CONFLICT, 'production_already_recorded', CLASH);
    if (b.isReversal) {
      const effective=target && inForce(target).payload;
      if (!effective || (p.selectionTrace && !sameReversal(effective,p)))
        no(BAD,'machine_observation','Check the machine selection again.');
      p=plain({...effective,selectionTrace:null});
    }
    const at = now(), s = { submissionId: id, kind: b.kind, stationCode: st.code, shopId: st.shopId, productionDate: b.productionDate, shiftCode: b.shiftCode, createdBy: u.id, createdAt: at, status: 'Submitted', currentVersion: 1,
      approvedVersion: null, approvedBy: null, approvedAt: null, signature: null, amendsSubmissionId: b.amendsSubmissionId ?? null, isReversal: !!b.isReversal, reason: b.reason?.trim() ?? null,
      versions: [{ versionNo: 1, payload: p, submittedBy: u.id, submittedAt: at, note: null, route: null }], decisions: [] };
    if (b.isReversal) reversalRequests.set(s,echoed(b.payload));
    list.unshift({ found: p.detectedLocal, submission: s }); opts.changed?.('saved', s);
    return { status: 201, body: { submission: view(s).submission, alreadySubmitted: false } };
  }
  function correct(u, id, b) {
    const s = get(id), p = plain(b.payload); if (!s || !mayRead(u, s)) no(MISSING, 'not_found', 'Entry not found.');
    if (s.createdBy !== u.id) no(FORBIDDEN, 'not_owner', 'Only the person who punched this entry corrects it.');
    if (!['Submitted', 'Returned'].includes(s.status)) no(CONFLICT, 'not_correctable', 'This entry is already decided; a change now needs an amendment.');
    if ((b.note || '').length > 500) no(BAD, 'note_too_long', 'Keep the note to 500 characters.', ['500']);
    if (s.currentVersion !== b.expectedVersion) no(CONFLICT, 'stale_version', 'This entry changed since you opened it. Refresh and try again.');
    const st = stationOf(s.stationCode), cur = current(s), old = s.amendsSubmissionId && overtaken(s);
    if (old) no(CONFLICT, ...(old[0] === 'approval_reversed_since' ? ['correction_reversed_since', 'This booking was cancelled after this change was made, so the change can no longer be corrected and the booking stays cancelled. If the booking should count again, record a new change.']
      : ['correction_overtaken', 'This request is older than what was approved for this booking since, so it can no longer be corrected. If the booking is still wrong, record a new change or cancellation.']));
    if (!s.isReversal) {
      const basis = s.amendsSubmissionId ? basisOf(s, s.submissionId) : cur;
      checkPayload(st, s.kind, p, basis);
      if ((p.machineId ?? null) !== (cur.machineId ?? null)) checkMachine(st, s.kind, p.machineId ?? null);
      checkCasting(st, s.kind, p, s.productionDate, s.shiftCode, basis);
    }
    if (same(p, cur)) no(BAD, 'no_change', 'Nothing was changed.');
    if (s.kind === 'Rejection' && !holdOk(st, s.productionDate, s.shiftCode, p, s, s.isReversal)) no(CONFLICT, 'hold_mismatch', HOLD_TEXT);
    if (!s.isReversal && s.kind === 'Production' && clash(s.shopId, s.productionDate, s.shiftCode, p, s.submissionId, s.amendsSubmissionId)) no(CONFLICT, 'production_already_recorded', CLASH);
    s.versions.push({ versionNo: ++s.currentVersion, payload: p, submittedBy: u.id, submittedAt: now(), note: b.note?.trim() ?? null, route: null }); s.status = 'Submitted';
    opts.changed?.('corrected', s);
    return view(s);
  }

  // ---------------------------------------------------------------- verification and approval (RegisterService.CheckDecisionAsync)
  const REASONS = ['WrongDefect', 'WrongQuantity', 'WrongModel', 'WrongStage', 'WrongDateShift', 'Other'];
  function checkDecision(u, s, r) {
    if (!mayReview(u, s.shopId)) no(FORBIDDEN, 'not_reviewer', 'You do not review this shop and shift.');
    if (s.kind === 'Rejection' && ['Verify', 'Approve'].includes(r.decision) && !holdOk(stationOf(s.stationCode), s.productionDate, s.shiftCode, current(s), s, s.isReversal)) no(CONFLICT, 'hold_mismatch', HOLD_TEXT);
    const twoLevel = !s.amendsSubmissionId;
    if (!twoLevel && !isHod(u)) no(FORBIDDEN, 'amendment_needs_plant_qm', 'An amendment or reversal is approved by the plant Quality Manager.');
    if (s.createdBy === u.id || s.versions.some(v => v.submittedBy === u.id)) no(FORBIDDEN, 'self_approval', 'You cannot decide on an entry you made or changed.');
    if (!(s.status === 'Submitted' || twoLevel && s.status === 'Verified')) no(CONFLICT, 'already_decided', `This entry is already ${statusText(s).toLowerCase()}.`, [statusText(s)]);
    if (r.version !== s.currentVersion) no(CONFLICT, 'stale_version', `You reviewed version ${r.version}; the entry is now at version ${s.currentVersion}. Review the new version.`, [String(r.version), String(s.currentVersion)]);
    const verified = s.status === 'Verified', verifier = verified ? s.decisions.findLast(d => d.decision === 'Verify' && d.versionNo === s.currentVersion)?.decidedBy : null;
    if (r.decision === 'Verify') {
      if (!twoLevel) no(BAD, 'decision_unknown', 'This server approves entries in one step; there is no separate verification.');
      if (verified) no(CONFLICT, 'already_verified', 'This entry is already verified and is awaiting approval.');
      return 'Verified';
    }
    if (r.decision === 'Approve') {
      if (twoLevel && !verified) no(CONFLICT, 'not_verified', 'Only a verified entry can be approved. This entry has not been verified yet.');
      if (twoLevel && !isHod(u)) no(FORBIDDEN, 'approver_only', 'Final approval is given by the approver (HOD).');
      if (twoLevel && verifier === u.id) no(FORBIDDEN, 'verifier_cannot_approve', 'You verified this entry, so another person must approve it.');
      return 'Approved';
    }
    if (r.decision === 'Return') {
      if (twoLevel) {
        if (verified && !isHod(u)) no(CONFLICT, 'already_verified', 'This entry is already verified; the approver (HOD) may return it.');
        if (!REASONS.includes(r.reasonCode)) no(BAD, 'reason_required', 'Choose why the entry is wrong.');
      }
      if ((!twoLevel || r.reasonCode === 'Other') && !text(r.note)) no(BAD, 'note_required', 'Say what needs correcting.');
      return 'Returned';
    }
    if (r.decision === 'Void') {
      if (verified) no(CONFLICT, 'already_verified', 'This entry is already verified; return it instead.');
      if (!text(r.note) || !r.duplicateOf) no(BAD, 'duplicate_link_required', 'Give the reason and the entry this one duplicates.');
      const d = get(r.duplicateOf);
      if (!d || d === s || d.shopId !== s.shopId || d.kind !== s.kind || d.productionDate !== s.productionDate || d.shiftCode !== s.shiftCode || d.status === 'Voided'
        || !s.amendsSubmissionId && s.kind === 'LeakTest' && String(current(d).wheelId).trim().toUpperCase() !== String(current(s).wheelId).trim().toUpperCase()
        || !s.amendsSubmissionId && (d.amendsSubmissionId || d.status === 'Approved' && !inForce(d).payload)) no(BAD, 'duplicate_link_invalid', 'The linked entry must be another booking of the same action in the same shop, day and shift that still counts or still waits: not voided, not cancelled, and not itself a change or cancellation.');
      return 'Voided';
    }
    no(BAD, 'decision_unknown', 'Unknown decision.');
  }
  function record(u, s, r, status, note, at) {
    const signature = status === 'Approved' ? sha256(`${s.submissionId}|${s.currentVersion}|${JSON.stringify(current(s))}|${u.id}|${at}`).toUpperCase() : null;
    s.decisions.push({ versionNo: s.currentVersion, decision: r.decision, decidedBy: u.id, decidedAt: at, note, signature, duplicateOf: r.duplicateOf ?? null, reasonCode: r.decision === 'Return' && !s.amendsSubmissionId ? r.reasonCode : null, seq: ++seq });
    s.status = status; if (status === 'Approved') Object.assign(s, { approvedVersion: s.currentVersion, approvedBy: u.id, approvedAt: at, signature });
  }
  /** RegisterService.OvertakenAsync (R128, R129): a request does not undo what was approved after it was made. */
  /** RegisterService.Settled: sent back, and nothing left for anybody to do. */
  const settled = s => s.status === 'Returned' && !!s.amendsSubmissionId && (s.isReversal || !!overtaken(s));
  function overtaken(s) {
    const made = x => x.versions[0].submittedAt, root = rootOf(s), at = made(s), done = rows().filter(x => x !== s && x.amendsSubmissionId && x.status === 'Approved' && rootOf(x) === root), cancelled = done.some(x => x.isReversal && x.approvedAt > at);
    if (!s.isReversal) return cancelled ? ['approval_reversed_since', 'This booking was cancelled after this change was made, so the change was not approved and the booking stays cancelled. Return the change. If the booking should count again, record a new change.']
      : done.some(x => !x.isReversal && made(x) > at) ? ['approval_newer_change', 'A newer change of this booking is already approved, so this older change was not approved and the newer values stay. Return it. If the booking is still wrong, record a new change.'] : null;
    if (!inForce(root).payload) return null;
    if (cancelled) return ['approval_restored_since', 'This booking was cancelled and then restored after this cancellation was requested, so it was not cancelled again. Return the request. If the booking should still be cancelled, request it again.'];
    return rows().some(x => x.status === 'Voided' && x.decisions.some(d => d.decision === 'Void' && d.duplicateOf === root.submissionId && d.decidedAt > at))
      ? ['approval_copy_removed', 'Another entry was removed as a copy of this booking after this cancellation was requested, so the booking was not cancelled: the wheel would be counted nowhere. Return the request. If the booking should still be cancelled, request it again.'] : null;
  }
  function decide(u, id, b) {
    const s = get(id), note = b.note?.trim() || null; if (!s || !mayRead(u, s)) no(MISSING, 'not_found', 'Entry not found.');
    if (note && /^\s*Group\s+[0-9a-f]{32}\s*\(/i.test(note)) no(BAD, 'note_group_form', 'A note cannot start with the word Group followed by a group number: that form is kept for group decisions.');
    if(['ReworkPass','ReworkFail'].includes(b.decision)){
      if(!isIncharge(u)||!mayReview(u,s.shopId)||s.createdBy===u.id||s.versions.some(v=>v.submittedBy===u.id))no(FORBIDDEN,'not_reviewer','Not permitted.');
      if(s.kind!=='Rework'||s.amendsSubmissionId||!['Submitted','Verified','Approved'].includes(s.status)
        ||s.currentVersion!==b.version||b.effectiveId||rows().some(a=>a.amendsSubmissionId&&rootOf(a)===s&&a.status==='Approved'))
          no(CONFLICT,'stale_version','Check the version before recording this result.');
      const prior=dispositions(s).find(d=>d.versionNo===b.version);
      if(prior){
        if(prior.decision!==b.decision||prior.decidedBy!==u.id||prior.note!==note)no(CONFLICT,'outcome_recorded','Result already recorded.');
        return view(s,true);
      }
      s.decisions.push({versionNo:b.version,decision:b.decision,decidedBy:u.id,decidedAt:now(),note,signature:null,duplicateOf:null,reasonCode:null});
      opts.changed?.(b.decision,s);return view(s,true);
    }
    const status = checkDecision(u, s, b), old = status === 'Approved' && s.amendsSubmissionId && overtaken(s); if (old) no(CONFLICT, ...old);
    if (status === 'Approved' && s.amendsSubmissionId && !s.isReversal) {
      const lost = 'This amendment can no longer be approved: the booking in force changed after it was made, and against that booking it breaks a booking rule. Nothing was approved; the figures in force are unchanged.';
      if (s.kind === 'Production') { if (clash(s.shopId, s.productionDate, s.shiftCode, current(s), s.submissionId, s.amendsSubmissionId)) no(CONFLICT, 'approval_production_clash', CLASH_AT_APPROVAL); }
      else {
        const basis = basisOf(s, s.submissionId), e = punchErrors(s.kind, current(s), basis);
        if (e.length) no(CONFLICT, 'approval_rules', lost + ' ' + e.join(' '));
        try { checkCasting(stationOf(s.stationCode), s.kind, current(s), s.productionDate, s.shiftCode, basis); }
        catch (x) { if (!(x instanceof Refusal)) throw x; no(CONFLICT, 'approval_rules', lost + ' ' + x.message, [x.code]); }
      }
    }
    record(u, s, b, status, note, now()); closeHold(s, u.id); opts.changed?.(b.decision, s);
    return view(s);
  }
  const hex32 = id => String(id).replace(/-/g, '').toLowerCase();
  const groupNote = (id, n, note) => `Group ${hex32(id)} (${n} ${n === 1 ? 'entry' : 'entries'})` + (text(note) ? ': ' + note.trim() : '');
  const receipt = (g, replayed, items = g.items) => ({ groupId: g.groupId, decision: g.decision, replayed, entries: items.map(i => view(get(i))), members: g.members, outOfScope: false, historical: false, basis: null, decidedBy: g.decidedBy,
    digest: sha256([hex32(g.groupId), g.decision, g.members, groupNote(g.groupId, g.items.length, g.note), g.decidedBy].join('\n')) });
  function groupDecide(u, b) {   // a refusal names the group, so the tablet settles exactly that one
    try { return decideGroup(u, b); } catch (x) { if (x instanceof Refusal && x.code !== 'group_id_required') x.args = [...(x.args || []), 'group:' + b.groupId]; throw x; }
  }
  function decideGroup(u, b) {
    if (!['Verify', 'Approve'].includes(b.decision)) no(BAD, 'group_decision_unknown', 'Only Correct Entry (verify) and approval are given to a group; return each wrong entry on its own.');
    const id = String(b.groupId || '').toLowerCase(), items = (b.items || []).map(i => ({ ...i, submissionId: String(i.submissionId).toLowerCase() }));
    if (!hex32(id) || /^0+$/.test(hex32(id))) no(BAD, 'group_id_required', 'The group number is missing.');
    if (!items.length || items.length > 200) no(BAD, 'group_size', 'A group decision covers 1 to 200 entries.');
    if (new Set(items.map(i => i.submissionId)).size !== items.length) no(BAD, 'group_duplicate', 'An entry is listed twice in the group.');
    if ((b.note || '').length > 300) no(BAD, 'note_too_long', 'Keep the note under 300 characters.');
    const members = [...items].sort(by(i => i.submissionId)).map(i => `${i.submissionId}:${i.version}`).join(','), note = b.note?.trim() || null, REUSED = 'This group number was already used for another decision or another set of entries. Nothing was decided now.';
    const had = groups.get(id);
    if (had) { if (had.decidedBy !== u.id || had.decision !== b.decision || had.members !== members || had.note !== note) no(CONFLICT, 'group_id_reused', REUSED); return receipt(had, true); }
    if (!reviews(u)) no(FORBIDDEN, 'not_reviewer', 'Group decisions are for verifiers and approvers.');
    if (closedGroups.has(id)) no(CONFLICT, 'group_id_reused', REUSED);
    const plan = [];
    try {
      items.forEach((i, k) => {
        const s = get(i.submissionId), which = s ? `entry ${k + 1} of ${items.length} (${s.kind} at ${s.stationCode}, ${s.productionDate} shift ${s.shiftCode}${current(s).defect ? ', ' + current(s).defect : ''}${current(s).quantity != null ? ', ' + current(s).quantity : ''})` : `entry ${k + 1} of ${items.length}`;
        if (!s || !mayRead(u, s)) no(MISSING, 'not_found', `Nothing was decided: entry ${k + 1} of ${items.length} was not found.`, [i.submissionId]);
        if (s.amendsSubmissionId) no(BAD, 'group_amendment', `Nothing was decided: ${which} is an amendment or reversal; approve it on its own.`, [i.submissionId]);
        try { plan.push([s, checkDecision(u, s, { version: i.version, decision: b.decision })]); }
        catch (x) { if (!(x instanceof Refusal)) throw x; no(x.status, x.code, `Nothing was decided: ${which}: ${x.message}`, [i.submissionId]); }
      });
    } catch (x) { closedGroups.add(id); throw x; }
    const at = now(), g = { groupId: b.groupId, decision: b.decision, members, note, decidedBy: u.id, items: items.map(i => i.submissionId) };
    for (const [s, status] of plan) { record(u, s, { decision: b.decision }, status, groupNote(id, items.length, note), at); closeHold(s, u.id); }
    groups.set(id, g); opts.changed?.(b.decision, plan.at(-1)[0], plan.length);
    return receipt(g, false);
  }
  function settle(u, id, close) {
    const g = groups.get(id);
    if (g && g.decidedBy === u.id) return { settled: 'recorded', ...receipt(g, true, [...g.items].sort()) };
    if (g) no(CONFLICT, 'group_id_reused', 'This group number was used by another person. Nothing of yours is recorded under it.', ['group:' + id]);
    if (close) closedGroups.add(id);
    return { groupId: id, settled: close || closedGroups.has(id) ? 'not_recorded' : 'open', decision: null, replayed: false, entries: null, members: null, outOfScope: false, historical: false, basis: null, decidedBy: null, digest: null };
  }

  // ---------------------------------------------------------------- the reviewers' lists
  function filtered(u, q, all) {
    const f = k => q.get(k), bool = k => q.has(k) ? q.get(k) === 'true' : null, amended = bool('amendments'), hod = bool('hodRoute');
    const waiting=bool('awaitingOutcome');
    return rows().filter(s => mayRead(u, s) && (!f('shopId') || s.shopId === Number(f('shopId'))) && (!f('from') || s.productionDate >= f('from')) && (!f('to') || s.productionDate <= f('to')) && (!f('shift') || s.shiftCode === f('shift'))
      && (!waiting || (s.kind==='Rework' && !s.amendsSubmissionId && ['Submitted','Verified','Approved'].includes(s.status)
        && !dispositions(s).some(d=>d.versionNo===s.currentVersion) && inForce(s).payload))
      && (all || !f('status') || s.status === f('status')) && (amended === null || !!s.amendsSubmissionId === amended) && hod !== true);
  }
  const oldest = s => [...s].reverse();
  function entry(s) {
    const result=dispositions(s).find(d=>d.versionNo===s.currentVersion);
    const p = current(s), verify = s.decisions.findLast(d => d.decision === 'Verify' && d.versionNo === s.currentVersion), back = s.status === 'Returned' ? s.decisions.findLast(d => d.decision === 'Return') : null;
    return { submissionId: s.submissionId, version: s.currentVersion, status: s.status, statusText: statusText(s), createdAt: s.createdAt, createdBy: s.createdBy, makerName: nameOf(s.createdBy), stationCode: s.stationCode, machineId: p.machineId ?? null,
      quantity: s.kind === 'Rejection' ? p.quantity : s.kind === 'Rework' ? p.operations : 1, castingDate: p.castingDate ?? null, verifiedBy: verify?.decidedBy ?? null, verifierName: verify ? nameOf(verify.decidedBy) : null,
      returnReason: back?.reasonCode ?? null, returnNote: back?.note ?? null, versions: s.versions.length, payload: p, reworkOutcome: result?.decision??null, outcomeByName: result?nameOf(result.decidedBy):null, outcomeAt: result?.decidedAt??null, awaiting: awaitingOf(s), outcomeBinding: result?.binding??null, outcomeBoundId: result?.boundId??null,
      outcomeBoundVersion: result?.boundVersion??null, outcomeBindingReason: null, approvalRoute: s.status !== 'Approved' ? null : verify ? 'verified' : 'one_level' };
  }
  function label(s) {
    const p = current(s);
    return s.kind === 'Rejection' ? p.defect ?? p.category : s.kind === 'Rework' ? `${(catalogue[s.stationCode] || []).find(o => o.category === 'ReworkOperation' && o.operation === p.reworkOperation)?.name ?? p.reworkOperation} · ${p.defect}` : 'Production count';
  }
  function scope(u, q) {
    if (!reviews(u)) no(FORBIDDEN, 'not_reviewer', 'The review summary is for verifiers and approvers.');
    range(q.get('from'), q.get('to'), 30, 'range_invalid', 'Choose a range of up to 31 days.');
    const team = q.get('reviewGroup') ? teams.find(t => t.code.toUpperCase() === q.get('reviewGroup').toUpperCase()) : null;
    if (q.get('reviewGroup') && !team) no(BAD, 'review_group_invalid', 'Choose a review group from the list.');
    return oldest(filtered(u, q, true)).filter(s => !s.amendsSubmissionId && s.status !== 'Voided' && (!team || team.stages.includes(stationOf(s.stationCode).stage)));
  }
  function grouped(found, withStatus) {
    const key = s => [s.shopId, s.stationCode, s.productionDate, s.shiftCode, s.kind, current(s).modelId ?? '', label(s).toUpperCase(), withStatus ? s.status : '*', pointOf(s.kind, current(s))?.code ?? ''].join('|');
    return [...groupBy(found, key)].map(([k, of]) => {
      const s = of[0], entries = of.map(entry);
      return { key: k, shopId: s.shopId, stationCode: s.stationCode, productionDate: s.productionDate, shiftCode: s.shiftCode, kind: s.kind, modelId: current(s).modelId ?? null, defect: label(s), category: s.kind === 'Rejection' ? current(s).category : null,
        bookingPoint: pointOf(s.kind, current(s))?.code ?? null, unit: { Rejection: 'wheels', Rework: 'operations' }[s.kind] || 'entries', quantity: sum(entries, e => e.quantity), entries, status: s.status };
    }).sort(by(g => g.productionDate, g => g.shiftCode, g => g.stationCode, g => g.defect));
  }
  function reviewRows(u, q) {
    const found = scope(u, q), n = (e, f) => e.filter(f).length;
    const all = grouped(found, false).map(({ status, ...g }) => ({ ...g, total: g.entries.length, pendingVerification: n(g.entries, e => e.status === 'Submitted'), verified: n(g.entries, e => e.status === 'Verified' || e.approvalRoute === 'verified'),
      approved: n(g.entries, e => e.approvalRoute === 'verified'), awaitingApproval: n(g.entries, e => e.status === 'Verified'), returned: n(g.entries, e => e.status === 'Returned'), otherRoute: 0, approvedUnverified: n(g.entries, e => e.approvalRoute === 'one_level'),
      approvedDirectHod: 0, more: false, nextAfter: null, digest: sha256(JSON.stringify(g.entries)).slice(0, 32) })).filter(g => !q.get('rowKey') || g.key === q.get('rowKey'));
    return { twoLevel: true, rows: all, bookings: found.length, partial: false, inRange: found.length, readAt: now(), watermark: String(++seq) };
  }
  function reviewSummary(u, q) {
    const found = scope(u, q), status = q.get('status') || (isHod(u) ? 'Verified' : 'Submitted');
    if (!['Submitted', 'Verified', 'Returned'].includes(status)) no(BAD, 'status_invalid', 'Choose entries awaiting verification, awaiting approval or returned.');
    const of = found.filter(s => s.status === status);
    return { status, twoLevel: true, groups: grouped(of, true), entries: of.length, truncated: false, total: of.length, nextAt: null, nextId: null, before: 0, readAt: now(), arrivedBehind: 0, watermark: String(++seq), behind: null };
  }
  function countRows(found) {
    return [...groupBy(found, s => [s.shopId, s.productionDate, s.shiftCode, s.status].join('|'))].map(([, of]) => ({ shopId: of[0].shopId, productionDate: of[0].productionDate, shiftCode: of[0].shiftCode, status: of[0].status, count: of.length })).sort(by(r => r.shopId, r => r.productionDate, r => r.shiftCode, r => r.status));
  }

  // ---------------------------------------------------------------- shifts
  function startShift(u, b) {
    if (!calendar.shifts.some(s => s.shiftCode === b.shiftCode)) no(BAD, 'shift_unknown', 'Unknown shift.');
    const st = isMaker(u) ? stationOf(b.stationCode) : null;
    if (isMaker(u) && !st) no(FORBIDDEN, 'station_not_assigned', 'You are not assigned to this station.');
    if (!isMaker(u) && !(reviews(u) && mayReview(u, b.shopId))) no(FORBIDDEN, 'shop_not_assigned', 'You do not review this shop.');
    const shopId = st ? st.shopId : b.shopId, close = closeOf(shopId, b.productionDate, b.shiftCode);
    if (isFinal(close)) no(CONFLICT, 'shift_final', close.status === 'Not worked' ? 'This shift was recorded as not worked. A late entry needs the plant Quality Manager to reopen it.' : 'This shift is already closed. A late entry needs the plant Quality Manager to reopen it.', [close.status]);
    const at = now(); for (const a of stints) if (a.userId === u.id && !a.endedAt) a.endedAt = at;
    const a = { id: crypto.randomUUID(), userId: u.id, shopId, stationCode: st?.code ?? null, productionDate: b.productionDate, shiftCode: b.shiftCode, machineIds: [], startedAt: at, endedAt: null, handoverAt: null, handoverBy: null, handoverNote: null };
    stints.push(a); return stintView(a);
  }
  const stintView = a => ({ ...a, isOperatorStint: !!a.stationCode, handedOver: !!a.handoverAt });
  function handover(shopId, date, shift) {
    const all = rows().filter(s => s.shopId === shopId && s.productionDate === date && s.shiftCode === shift), n = f => all.filter(f).length, machines = machineShift(producing(shopId), posted([shopId], date, date).filter(f => f.shiftCode === shift));
    const pending = n(s => s.status === 'Submitted'), adjustments = n(s => s.status === 'Submitted' && s.amendsSubmissionId), verified = n(s => s.status === 'Verified'), returned = n(s => s.status === 'Returned' && !settled(s)), toVerify = pending - adjustments;
    for (const m of machines) if (m.state === 'Production count missing') {   // R128 D15: a count that was entered but waits is not a missing one
      const c = all.filter(s => s.kind === 'Production' && !s.amendsSubmissionId && current(s).machineId === m.machineId); m.countWaits = c.some(s => ['Submitted', 'Verified'].includes(s.status)) ? 'awaiting' : c.some(s => s.status === 'Returned') ? 'returned' : null;
    }
    const counted = machines.filter(m => m.countWaits === 'awaiting').length, missing = machines.filter(m => m.state === 'Production count missing').length - counted, unconfirmed = machines.filter(m => m.state.startsWith('Ran; no rejects')).length, ex = [], conflict = 'Conflicting production and rejection counts';
    if (machines.some(m => m.state === conflict)) ex.push(conflict);
    if (toVerify) ex.push(`${toVerify} pending for verification`); if (verified) ex.push(`${verified} verified and awaiting approval`);
    if (adjustments) ex.push(adjustments === 1 ? "1 adjustment awaiting the HOD's approval" : `${adjustments} adjustments awaiting the HOD's approval`); if (returned) ex.push(`${returned} returned for correction`);
    if (missing) ex.push(`${missing} machine${missing > 1 ? 's' : ''} without a production count`); if (counted) ex.push(`${counted} machine${counted > 1 ? 's' : ''} with a production count awaiting approval`); if (unconfirmed) ex.push(`${unconfirmed} machine${unconfirmed > 1 ? 's' : ''} ran with no rejects punched and none confirmed`);
    const here = stints.filter(a => a.shopId === shopId && a.productionDate === date && a.shiftCode === shift), handovers = [...groupBy(here.filter(a => a.stationCode && !a.handoverAt), a => a.userId + '|' + a.stationCode).values()].map(g => {
      const last = g.at(-1); ex.push(`Handover not confirmed: ${nameOf(last.userId)} at ${last.stationCode}`);
      return { attendanceId: last.id, userId: last.userId, name: nameOf(last.userId), stationCode: last.stationCode, startedAt: g[0].startedAt, endedAt: last.endedAt };
    });
    const close = closeOf(shopId, date, shift), at = all.flatMap(s => s.versions.map(v => v.submittedAt)).sort().at(-1) ?? null;
    return { shopId, productionDate: date, shiftCode: shift, status: close?.status ?? 'Open', pending, returned, missingCounts: missing, unconfirmedZero: unconfirmed, unsynced: 0, lastSync: at, machines, exceptions: ex, supervisors: users.filter(u => isIncharge(u) && inShop(u, shopId)).map(u => u.id),
      attendance: here.map(stintView), handovers, note: close?.note ?? null, close: null, awaitingApproval: verified, adjustmentsAwaitingApproval: adjustments, awaitingVerification: toVerify, awaitingAnotherHod: 0, countsAwaitingApproval: counted };
  }
  const place = b => [b.shopId, b.productionDate, b.shiftCode], notReviewer = u => no(FORBIDDEN, 'not_reviewer', 'You do not review this shop and shift.');
  function setClose(b, next) { const c = closeOf(...place(b)); if (c) Object.assign(c, next, { version: c.version + 1 }); else closes.push({ shopId: b.shopId, productionDate: b.productionDate, shiftCode: b.shiftCode, closedBy: null, closedAt: null, reopenedBy: null, reopenedAt: null, reopenReason: null, note: null, version: 1, ...next }); return closeOf(...place(b)); }
  // The practice page shows one fixed production day, whatever the reader's own clock says.
  const notBegun = b => { if (!practice && startOf(b.shiftCode) && Date.parse(`${b.productionDate}T${startOf(b.shiftCode)}:00+05:30`) > Date.parse(now())) no(BAD, 'shift_not_begun', 'This shift has not started yet. Check the date and the shift.'); };
  function closeShift(u, b) {
    if (!mayReview(u, b.shopId)) no(FORBIDDEN, 'shop_not_assigned', 'This shop is outside your scope.');   // the maker's own close is a preview only
    const h = handover(...place(b)); if (isFinal(closeOf(...place(b)))) return h;
    notBegun(b);
    return { ...h, status: setClose(b, h.exceptions.length ? { status: 'Shift ended — exceptions open', closedBy: null, closedAt: null } : { status: 'Closed', closedBy: u.id, closedAt: now() }).status };
  }
  function confirmHandover(u, b) {
    if (!mayReview(u, b.shopId)) notReviewer(u);
    if (!text(b.reason) || b.reason.trim().length > 400) no(BAD, 'reason_required', 'Say how the handover was checked (for example: tablet checked, nothing waiting).');
    const target = stints.find(a => a.id === b.attendanceId && a.stationCode && a.shopId === b.shopId && a.productionDate === b.productionDate && a.shiftCode === b.shiftCode);
    if (!target) no(MISSING, 'attendance_not_found', 'That operator stint is not in this shift.');
    const at = now(); for (const a of stints) if (a.userId === target.userId && a.stationCode === target.stationCode && a.shopId === b.shopId && a.productionDate === b.productionDate && a.shiftCode === b.shiftCode && !a.handoverAt) Object.assign(a, { handoverAt: at, handoverBy: u.id, handoverNote: b.reason.trim(), endedAt: a.endedAt || at });
    return handover(...place(b));
  }
  function notWorked(u, b) {
    if (!mayReview(u, b.shopId)) notReviewer(u);
    if (!text(b.note) || b.note.trim().length > 400) no(BAD, 'note_required', 'Say why the shift was not worked (for example: no production planned).');
    if (rows().some(s => s.shopId === b.shopId && s.productionDate === b.productionDate && s.shiftCode === b.shiftCode)) no(CONFLICT, 'shift_has_entries', 'This shift has entries, so it was worked. Close it from the handover screen.');
    if (stints.some(a => a.stationCode && a.shopId === b.shopId && a.productionDate === b.productionDate && a.shiftCode === b.shiftCode)) no(CONFLICT, 'shift_has_attendance', 'An operator started this shift, so it was worked. Close it from the handover screen.');
    if (isFinal(closeOf(...place(b)))) no(CONFLICT, 'already_final', 'This shift is already closed.');
    return setClose(b, { status: 'Not worked', closedBy: u.id, closedAt: now(), note: b.note.trim() });
  }
  function reopen(u, b) {
    if (!isHod(u)) no(FORBIDDEN, 'reopen_needs_plant_qm', 'Only the plant Quality Manager reopens a closed shift.');
    if (!text(b.reason)) no(BAD, 'reason_required', 'Give the reason for reopening.');
    if (!isFinal(closeOf(...place(b)))) no(CONFLICT, 'not_closed', 'This shift is not closed.');
    return setClose(b, { status: 'Shift ended — exceptions open', reopenedBy: u.id, reopenedAt: now(), reopenReason: b.reason.trim() });
  }

  // ---------------------------------------------------------------- problems and HOLD records
  const stored = i => ({ ...issueView(i), holdReviewAtUtc: null, holdCheckedAtUtc: null });   // the receipt; the times come with the list
  function newIssue(u, b) {
    if (!isMaker(u)) no(FORBIDDEN);
    const st = stationOf(b.station), ref = b.ref?.trim() || null, old = issues.find(i => i.id === b.id);
    if (old) return old.station === b.station && old.date === b.date && old.shift === b.shift && old.ref === ref && old.issue === b.issue ? stored(old) : no(CONFLICT);
    if (!st) no(FORBIDDEN, 'issue_station');
    if (b.issue === 8 && (!ref || !st.kinds.includes('Rejection') || b.modelId != null && !models.some(m => m.id === b.modelId && m.isActive))) no(BAD);
    if (b.issue === 8 && issues.some(i => i.issue === 8 && !i.finishedAt && i.shopId === st.shopId && i.ref.toUpperCase() === ref.toUpperCase())) no(CONFLICT);
    const i = { id: b.id, ownerId: u.id, shopId: st.shopId, station: st.code, date: b.date, shift: b.shift, machine: b.machine?.trim() || null, ref, modelId: b.modelId ?? null, issue: b.issue, created: opts.issueStamp?.(b, 'created') || now() };
    issues.unshift(i); return stored(i);
  }
  function resolveIssue(u, id, b) {
    // The practice page also offers the Section Incharge's HOLD desk to the maker, as a preview.
    const i = issues.find(x => x.id === id), hold = i?.issue === 8, cavity = b.cavity?.trim() || null;
    if (!practice && !reviews(u)) no(FORBIDDEN); if (!i) no(MISSING); if (hold && isHod(u)) no(FORBIDDEN);
    if (i.resolved) return i.resolvedBy === u.id && i.cavity === (hold ? cavity : null) ? { id } : no(CONFLICT);
    const stamp = opts.issueStamp?.(i, 'resolved') || now(), modelId = i.modelId ?? b.modelId;
    if (hold) {
      if (!cavity || b.modelId != null && b.modelId !== modelId) no(CONFLICT);
      const fits = models.filter(m => m.isActive && (modelId == null || m.id === modelId) && m.dies.some(d => d.isActive && d.cavityNo === cavity));
      if (fits.length !== 1) no(BAD);
      if (stamp < i.created) no(CONFLICT, 'hold_mismatch', HOLD_TEXT);
      Object.assign(i, { modelId: fits[0].id, cavity });
    }
    Object.assign(i, { resolved: stamp, resolvedBy: u.id }); return practice ? issueView(i, u) : { id };
  }
  function confirmation(u, b) {
    const h = issues.find(i => i.issue === 8 && !i.finishedAt && i.station === b.station && i.ref.toUpperCase() === String(b.tag || '').trim().toUpperCase());
    return h?.resolved ? { resolved: h.resolved } : no(MISSING);
  }

  // ---------------------------------------------------------------- the addresses the tablet calls
  function route(u, method, path, q, b) {
    const p = path.replace(/^.*\/api\/register\//, ''), id = p.split('/')[1]?.toLowerCase(), post = method === 'POST';
    if (post) {
      if (p === 'submissions/reversal-receipt') {
        const old=get(String(b.submissionId).toLowerCase());
        if(!old || !mayRead(u,old)) no(MISSING,'not_found','Entry not found.');
        let matches=false;
        if(b.isReversal && !b.replacesSubmissionId && !b.replacesAttemptId){
          try { matches=submit(u,b).body.alreadySubmitted===true; } catch { matches=false; }
        }
        return {status:200,body:{matches}};
      }
      if (p === 'submissions') return submit(u, b);
      if (/^submissions\/[^/]+\/versions$/.test(p)) return correct(u, id, b);
      if (/^submissions\/[^/]+\/decision$/.test(p)) return decide(u, id, b);
      if (p === 'decisions/group') return groupDecide(u, b);
      if (/^decisions\/group\/[^/]+\/settle$/.test(p)) return settle(u, p.split('/')[2].toLowerCase(), true);
      if (p === 'review/rows/resolve') {
        const found = scope(u, new Map(Object.entries({ shopId: b.shopId, from: b.from, to: b.to, shift: b.shift, reviewGroup: b.reviewGroup }).filter(([, v]) => v != null)));
        return { entries: grouped(found, false).flatMap(g => g.entries.filter(e => (b.selected || []).some(x => x.toLowerCase() === e.submissionId)).map(e => ({ rowKey: g.key, entry: e }))), readAt: now() };
      }
      if (p === 'shift/start') return startShift(u, b);
      if (p === 'shifts/close') return closeShift(u, b);
      if (p === 'shifts/handover/confirm') return confirmHandover(u, b);
      if (p === 'shifts/not-worked') return notWorked(u, b);
      if (p === 'shifts/reopen') return reopen(u, b);
      if (p === 'issues') return newIssue(u, b);
      if (p === 'issues/confirmation') return confirmation(u, b);
      if (/^issues\/[^/]+\/resolve$/.test(p)) return resolveIssue(u, p.split('/')[1], b);
      if (/^issues\/[^/]+\/finish$/.test(p)) no(CONFLICT, 'hold_mismatch', HOLD_TEXT);
      return undefined;
    }
    if (p === 'submissions') { const found = filtered(u, q), cap = Number(q.get('limit') || 200); return (q.get('order') === 'oldest' ? oldest(found) : found).slice(0, cap).map(view); }
    if (p === 'submissions/counts') return countRows(filtered(u, q));
    if (p === 'submissions/behind') return [];
    if (p === 'submissions/watermark') return String(++seq);
    if (/^submissions\/[^/]+$/.test(p)) { const s = get(id); return s && mayRead(u, s) ? view(s,true) : no(MISSING, 'not_found', 'Entry not found.'); }
    if (p === 'review/rows') return reviewRows(u, q);
    if (p === 'review/summary') return reviewSummary(u, q);
    if (/^decisions\/group\/[^/]+$/.test(p)) return settle(u, p.split('/')[2].toLowerCase(), false);
    if (p === 'shifts/handover') return handover(Number(q.get('shopId')), q.get('productionDate'), q.get('shiftCode'));
    if (p === 'reports/morning') return morning(u, q.get('date'));
    if (p === 'reports/period') return periodReport(u, q.get('from'), q.get('to'), q.get('asOf'));
    if (p === 'reports/shift-map') return shiftMap(u, q.get('from'), q.get('to'));
    if (p === 'issues') return issues.filter(i => isMaker(u) ? i.ownerId === u.id : reviews(u)).map(i => issueView(i, u));
    return undefined;
  }
  return {
    list, issues, stints, openStint: id => openStint({ id }), plantRates: (from, to) => plantRates(posted(null, from, to)),
    /** One request, as the API answers it: { status, body }; null when the practice has no such address. */
    handle(userId, method, url, body) {
      const at = new URL(url, 'http://localhost'), u = userOf(userId);
      try {
        const r = route(u, method, at.pathname, at.searchParams, body || {});
        return r === undefined ? null : r && typeof r.status === 'number' && 'body' in r ? r : { status: 200, body: r };
      } catch (x) {
        if (!(x instanceof Refusal)) throw x;
        if (!x.code) return { status: x.status, body: x.status === FORBIDDEN ? { title: 'You do not have access to this function.', status: 403, code: 'forbidden' } : { title: { 400: 'Bad Request', 404: 'Not Found', 409: 'Conflict' }[x.status], status: x.status } };
        return { status: x.status, body: { title: x.message, status: x.status, code: x.code, ...(x.args ? { args: x.args } : {}) } };
      }
    },
    /** The whole state, so that the page can be opened again as another person of the same exercise. */
    save: () => JSON.parse(JSON.stringify({ list, issues, stints, closes, groups: [...groups], closedGroups: [...closedGroups], seq })),
    load(state) {
      for (const [mine, saved] of [[list, state.list], [issues, state.issues], [stints, state.stints], [closes, state.closes]]) mine.splice(0, mine.length, ...saved);
      state.groups.forEach(([k, g]) => groups.set(k, g)); state.closedGroups.forEach(g => closedGroups.add(g)); seq = state.seq;
    },
  };
}
if (typeof module !== 'undefined') module.exports = { createPracticeServer };
