// Rejection dashboard (read-only for supervisors; administrators can also upload production counts).
// Round 2: totals, trend by shift, top phenomena/machines, shops.
// Round 3: drill-down (click a day, phenomenon, machine or shop; filters shown as removable chips and kept in the URL),
//          comparison with the previous period of the same length, Pareto with cumulative share, entries behind the
//          selection, rejection rate where production counts exist, and production-count upload for administrators.
'use strict';
(() => {
  const { api, wireLogin, el, fmt, text, make, session } = QR;
  const SHIFT_SLOTS = ['--series-1', '--series-2', '--series-3', '--series-4'];   // fixed order by shift sort order, never by rank
  let shifts = [], cal = null, lastReport = null;
  // *Known: the label came from a click in this window (a real name from the server), not from a link's text.
  const drill = { machineId: null, machineLabel: null, machineKnown: false, phenomenonId: null, phenomenonLabel: null, phenomenonKnown: false };
  const COLLAPSED_PARETO = 15, COLLAPSED_ENTRIES = 20, MACHINE_ROWS = 15;
  let showAllPareto = false, showAllEntries = false, lastEntries = null;
  // R61: the entries card lists the rejections behind the totals, or (button on the usage tile) the machine-setting usage of the
  // same selection; lastApplied is the query of the selection on screen, so the usage list always matches the figure.
  let entriesMode = 'rejections', lastApplied = null;
  // R62 (Astra R61 M1): every request for the entries card (the selection's own list, or a switch between the rejections and the
  // setting usage) is numbered; an answer is drawn, and focus moved, only while it is still the latest one for the list on screen.
  let detailSeq = 0;
  let rangeBeforeDay = null;   // the date range in use before a day was clicked, restored when the "Day" chip is removed
  // Sixth Sonnet review: only a range from a quick button or the default view moves on with "today"; a picked day or dates
  // typed by hand stay as chosen (a supervisor looking at yesterday's night shift is not switched to an empty new day).
  let followsToday = true;
  let lastHash = '';

  const isoDay = d => d.toISOString().slice(0, 10);
  const addDays = (iso, n) => { const d = new Date(iso + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() + n); return isoDay(d); };
  const daysBetween = (a, b) => Math.round((Date.parse(b + 'T00:00:00Z') - Date.parse(a + 'T00:00:00Z')) / 86400000);
  const longDay = iso => new Date(iso + 'T00:00:00Z').toLocaleDateString(undefined, { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });
  const shortDay = iso => new Date(iso + 'T00:00:00Z').toLocaleDateString(undefined, { day: 'numeric', month: 'short', timeZone: 'UTC' });
  // R82 (Sonnet check): half away from zero, as the register rounds (toFixed works on the binary value: 0.00145 gave 0.14%)
  const pct = (x, digits = 1) => (Math.sign(x) * Math.round(Math.abs(x) * 10 ** (digits + 2) + 1e-7) / 10 ** digits).toFixed(digits) + '%';
  /** A real calendar day as YYYY-MM-DD (rejects 2026-02-31 and 2026-13-45, which the date pattern alone accepts). */
  const validDay = d => /^\d{4}-\d{2}-\d{2}$/.test(d || '') && !isNaN(Date.parse(d + 'T00:00:00Z')) && isoDay(new Date(d + 'T00:00:00Z')) === d;

  // ---- URL state: #from=..&to=..&shop=..&shift=..&m=..&ml=..&p=..&pl=.. (shareable links) ----
  function readHash() {
    const h = new URLSearchParams(location.hash.slice(1));
    // Analysis release: an analysis screen's link (#view=…) is not an Overview selection; the Overview keeps its defaults.
    if (h.get('view')) return {};
    return { from: h.get('from'), to: h.get('to'), shop: h.get('shop'), shift: h.get('shift'),
      m: h.get('m'), ml: h.get('ml'), p: h.get('p'), pl: h.get('pl') };
  }
  let pushNext = false;   // the next hash write comes from a user action: add a history step so Back undoes it
  /** sel: a captured selection (Astra fourth recheck: the link shows the APPLIED selection, not fields edited meanwhile). */
  function writeHash(sel) {
    const v = sel || { from: el('from').value, to: el('to').value, shop: el('shop').value, shift: el('shift').value };
    const h = new URLSearchParams({ from: v.from, to: v.to });
    if (v.shop) h.set('shop', v.shop);
    if (v.shift) h.set('shift', v.shift);
    if (drill.machineId) { h.set('m', drill.machineId); h.set('ml', drill.machineLabel || ''); }
    if (drill.phenomenonId) { h.set('p', drill.phenomenonId); h.set('pl', drill.phenomenonLabel || ''); }
    const next = '#' + h.toString();
    // Analysis release: while an analysis screen is shown, the Overview remembers its link but does not take over the address bar.
    if (QR.analysisShown && QR.analysisShown()) { lastHash = next; pushNext = false; return; }
    if (pushNext && next !== lastHash) history.pushState(null, '', next); else history.replaceState(null, '', next);
    pushNext = false;
    lastHash = next;
  }

  /** Applies the URL state (on start, and when a shared link is pasted into a tab that already shows the dashboard). */
  function applyHash() {
    const h = readHash();
    el('to').value = validDay(h.to) && h.to <= cal.productionDate ? h.to : cal.productionDate;   // no future end date (Fable review)
    el('from').value = validDay(h.from) && h.from <= el('to').value ? h.from : addDays(el('to').value, -6);
    el('shop').value = h.shop && [...el('shop').options].some(o => o.value === h.shop) ? h.shop : '';
    // Astra review: a link to a shift that is no longer in the calendar keeps it (old entries carry the code) as a "no longer
    // used" option instead of silently showing all shifts; the server refuses a code that never existed (error shown).
    // Astra recheck: any code (e.g. "N-1") is kept and sent; the API validates it (a refused code shows its error).
    if (h.shift && h.shift.length <= 20 && ![...el('shift').options].some(o => o.value === h.shift))
      el('shift').append(new Option(`${h.shift} (no longer used)`, h.shift));
    el('shift').value = h.shift && [...el('shift').options].some(o => o.value === h.shift) ? h.shift : '';
    // Labels from the link are only placeholders: after loading they are replaced by the names the report returns.
    drill.machineId = /^\d+$/.test(h.m || '') ? h.m : null; drill.machineLabel = drill.machineId ? h.ml : null; drill.machineKnown = false;
    drill.phenomenonId = /^\d+$/.test(h.p || '') ? h.p : null; drill.phenomenonLabel = drill.phenomenonId ? h.pl : null; drill.phenomenonKnown = false;
    rangeBeforeDay = null;
    followsToday = !validDay(h.to) || (el('to').value === cal.productionDate && el('from').value !== el('to').value);
  }

  // ---- start-up and the plant calendar ----
  // Fable review: the handlers are wired before the first request, and a failed start offers "Try again" (and retries
  // when the network comes back), so a desktop window opened while the server is down recovers without a reload.
  // The calendar ("today", current shift) is re-read when it is more than CAL_MAX_AGE old: a window stays open across
  // shift changes and the 06:00 day change.
  const CAL_MAX_AGE = 2 * 60 * 1000;
  let calReadAt = 0, started = false, lastLoadAt = 0;
  // Astra sixth recheck: every calendar read is numbered when it starts; only the NEWEST read may change the calendar, the
  // date limits or the status line (an older answer arriving late would roll the production day back).
  let calSeq = 0, viewSeq = 0;

  function showCalendar() {
    if (shifts.length) text(el('prodShifts'), shifts.map(s => s.shiftCode).join('/'));   // R129: the plant's own codes, as in the template
    el('from').max = el('to').max = cal.productionDate;
    text(el('status'), `Today's production date: ${longDay(cal.productionDate)}, current shift ${cal.currentShift} (${cal.timeZone}).`
      + (lastLoadAt ? ` Numbers as of ${new Date(lastLoadAt).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}.` : ''));
  }

  /** Re-reads the calendar if it is old. A range that ended on the old "today" moves on with it (same length). */
  /** sel: the selection captured when a load started; a range following "today" moves on in IT (and in the fields only if
   *  they still show that range), never picking up fields edited while the calendar was being read (Astra fourth recheck). */
  async function refreshCalendar(sel) {
    if (!cal || Date.now() - calReadAt < CAL_MAX_AGE) return;
    const mine = ++calSeq;
    const c = await api('/api/reports/calendar');
    if (mine !== calSeq) return;   // a newer calendar read started meanwhile: its answer is the one applied
    const old = cal.productionDate;
    cal = c; shifts = c.shifts; calReadAt = Date.now();
    const target = sel || { from: el('from').value, to: el('to').value, followsToday };
    if (c.productionDate !== old && target.followsToday && target.to === old) {
      const len = daysBetween(target.from, old), from = addDays(c.productionDate, -len);
      if (el('from').value === target.from && el('to').value === target.to) { el('from').value = from; el('to').value = c.productionDate; }
      target.from = from; target.to = c.productionDate;
    }
    showCalendar();
  }

  function startFailed(e, again = start) {
    showError(e);
    const retry = make('button', 'link-dark', 'Try again'); retry.type = 'button';
    retry.addEventListener('click', async () => {
      await again();
      if (el('error').hidden) el('shop').focus();   // succeeded: focus returns to the filters, not to the page top
    });
    el('error').append(' ', retry);
    retry.focus();
  }

  function wireManagementExport() {
    const form = el('managementExport'), button = el('exportManagement'), note = el('managementStatus');
    form.hidden = false;
    form.onsubmit = async event => {
      event.preventDefault();
      const month = form.elements.month.value, shift = form.elements.shift.value;
      const params = new URLSearchParams({ month, shift, excel:'true' });
      button.disabled = true;
      text(note, 'Preparing the report…');
      try {
        const file = await api('/api/register/reports/management?' + params, {}, true);
        const link = make('a');
        link.href = URL.createObjectURL(file);
        link.download = 'Machining-' + month + '-' + shift + '.xlsx';
        link.click();
        setTimeout(() => URL.revokeObjectURL(link.href), 30000);
        text(note, 'Download requested.');
      } catch (error) { text(note, error.message); }
      finally { button.disabled = false; }
    };
  }

  async function start() {
    el('error').hidden = true;
    try {
      const mine = ++calSeq;
      const [c, shops] = await Promise.all([api('/api/reports/calendar'), api('/api/shops')]);
      if (mine !== calSeq && cal) return;   // superseded by a newer calendar read
      cal = c; shifts = c.shifts; calReadAt = Date.now();
      if (!started) {
        for (const sh of shops) el('shop').append(new Option(sh.shopName, sh.id));
        for (const sh of shifts) el('shift').append(new Option(`${sh.shiftName} (from ${sh.startTime})`, sh.shiftCode));
        started = true;
      }
      applyHash();
      showCalendar();
      await load();
    } catch (e) { started = started && !!cal; startFailed(e); }
  }

  wireLogin(async s => {
    el('dash').hidden = false;
    if (s.role === 'Administrator') { el('prodCard').hidden = false; wireUpload(); wireManagementExport(); }
    // Astra seventh recheck: every request for a new view (Show, a quick range, a link) is numbered when it is made; a quick
    // range waiting for the calendar changes nothing if a newer request was made meanwhile.
    window.addEventListener('hashchange', () => { if (QR.isAnalysisHash && QR.isAnalysisHash()) return; if (cal && location.hash !== lastHash && location.hash.length > 1) { ++viewSeq; applyHash(); load(); } });
    document.querySelectorAll('.quick button').forEach(b => b.addEventListener('click', async () => {
      if (!cal) return start();
      const mine = ++viewSeq; userWaiting++;
      try { await refreshCalendar(); } catch { /* load() reports the problem */ } finally { userWaiting--; }
      if (mine !== viewSeq) return;   // superseded by a newer Show, quick range or link
      el('to').value = cal.productionDate; el('from').value = addDays(cal.productionDate, 1 - Number(b.dataset.days)); rangeBeforeDay = null; followsToday = true; pushNext = true; load();
    }));
    for (const id of ['from', 'to']) el(id).addEventListener('input', () => { followsToday = false; });   // typed by hand
    el('filters').addEventListener('submit', ev => { ev.preventDefault(); if (!cal) return start(); ++viewSeq; rangeBeforeDay = null; pushNext = true; load(); });
    window.addEventListener('online', () => { if (!cal) start(); else if (!shown) load(false, true); });
    // "Show" after a failed start: the empty date fields would only show the browser's "fill out this field" bubble.
    el('filters').querySelector('button[type=submit]').addEventListener('click', ev => { if (!cal) { ev.preventDefault(); start(); } });
    // Back to an open window after a while (desktop app): show current numbers.
    document.addEventListener('visibilitychange', () => { if (cal && document.visibilityState === 'visible' && Date.now() - lastLoadAt > 5 * 60 * 1000) load(false, true); });
    await start();
  });

  /** The quick-range button matching the current dates shows as selected (aria-pressed). */
  function markQuickRange() {
    document.querySelectorAll('.quick button').forEach(b => {
      const on = !!cal && el('to').value === cal.productionDate && el('from').value === addDays(cal.productionDate, 1 - Number(b.dataset.days));
      b.setAttribute('aria-pressed', String(on));
    });
  }

  function showError(e) { text(el('error'), e.message); el('error').hidden = false; }

  /** Request parameters. <base>: the filters captured when a load started (Astra second recheck: every request of one load
   *  uses the SAME filters, even if a date is edited while the first answers are on their way). */
  /** Request parameters of a captured selection. */
  function queryFor(sel) {
    const q = new URLSearchParams({ fromDate: sel.from, toDate: sel.to });
    if (sel.shop) q.set('shopId', sel.shop);
    if (sel.shift) q.set('shiftCode', sel.shift);
    if (sel.drill.machineId) q.set('machineId', sel.drill.machineId);
    if (sel.drill.phenomenonId) q.set('phenomenonId', sel.drill.phenomenonId);
    return q;
  }

  function query(extra, base) {
    if (base) { const q = new URLSearchParams(base); for (const k in extra) q.set(k, extra[k]); return q; }
    const q = new URLSearchParams({ fromDate: el('from').value, toDate: el('to').value });
    if (el('shop').value) q.set('shopId', el('shop').value);
    if (el('shift').value) q.set('shiftCode', el('shift').value);
    if (drill.machineId) q.set('machineId', drill.machineId);
    if (drill.phenomenonId) q.set('phenomenonId', drill.phenomenonId);
    for (const k in extra) q.set(k, extra[k]);
    return q;
  }

  let loadSeq = 0;
  /** focusChips: after a drill-down or chip removal, keyboard focus moves to the filter chips (the clicked control is rebuilt). */
  // The filters of the view currently shown: restored when a new selection cannot be loaded (Fable review), so chips, URL
  // and inputs never describe numbers that are not on the screen.
  let shown = null;
  const snapshot = () => ({ from: el('from').value, to: el('to').value, shop: el('shop').value, shift: el('shift').value, drill: { ...drill }, rangeBeforeDay, followsToday });
  function restore(st) {
    el('from').value = st.from; el('to').value = st.to; el('shop').value = st.shop; el('shift').value = st.shift;
    Object.assign(drill, st.drill); rangeBeforeDay = st.rangeBeforeDay; followsToday = st.followsToday;
    writeHash(); renderChips();
  }

  let userWaiting = 0;   // a user's view request (quick range) still waiting for the calendar
  let userLoads = 0;
  let lastAsked = null;  // the selection of the last load the user asked for (or the first load), shown or not     // Astra tenth recheck: user-requested loads (Show, quick range, chip, link) not finished yet
  /** background: a refresh the user did not ask for (tab shown again, back online). It never supersedes a user request:
   *  it is skipped while one is outstanding, and it reloads the selection ON SCREEN (dates typed but not shown are ignored). */
  async function load(focusChips = false, background = false) {
    if (background && (userWaiting || userLoads)) return;   // Astra ninth + tenth recheck: the user's request wins
    if (background) return loadView(false, true);
    userLoads++;
    try { return await loadView(focusChips, false); } finally { userLoads--; }
  }
  async function loadView(focusChips, background) {
    // Astra fourth recheck: the selection of THIS load is captured before anything is awaited; the calendar refresh, the
    // requests, the link and the restore after a failure all use it (fields typed meanwhile are not part of it).
    if (!background) ++viewSeq;   // Astra eighth recheck: ANY new view (Show, a chart day, a chip, a link) supersedes a quick range still waiting
    // Astra eleventh recheck: with nothing shown yet (the first load failed), a background retry uses the last selection the
    // user asked for, never dates typed since without pressing Show.
    const base = background ? (shown || lastAsked) : null;
    const requested = base ? { ...base, drill: { ...base.drill } } : snapshot();
    if (!background) lastAsked = { ...requested, drill: { ...requested.drill } };
    // Fable review: a history step asked for by THIS load's action is taken now, so a superseded load cannot leave it for the next.
    const pushThis = pushNext || focusChips; pushNext = false;
    const seq = ++loadSeq;   // Astra fifth recheck: numbered BEFORE the first wait, so a later Show always wins
    el('error').hidden = true;
    try { await refreshCalendar(requested); } catch { /* the report request below shows a connection problem */ }
    if (seq !== loadSeq) return;   // a newer load started while the calendar was read: this one changes nothing
    el('tip').hidden = true;   // the hovered element is about to be rebuilt, so its mouseleave never fires
    pushNext = pushThis;   // a user action (Show, quick range, drill-down, chip removal): Back undoes it
    const hashBefore = lastHash, pushed = pushNext;
    writeHash(requested);
    renderChips(requested);
    document.body.classList.add('busy');
    try {
      const countQ = 'status=Pending' + (requested.shop ? '&shopId=' + requested.shop : '');
      const applied = queryFor(requested).toString();   // the filters of THIS load
      ++detailSeq;   // R62 (Astra R61 M1): a list switch still on its way belongs to the earlier selection
      const [r, pending, entries] = await Promise.all([
        api('/api/reports/totals?' + query({ top: '50', compare: 'true' }, applied)),
        api('/api/corrections/count?' + countQ).catch(() => null),
        api('/api/reports/entries?' + query({ limit: '100' }, applied)).catch(e => ({ error: e })),
      ]);
      if (seq !== loadSeq) return;   // a later click started another load
      lastReport = r; showAllPareto = false; showAllEntries = false; entriesMode = 'rejections'; lastApplied = applied;
      // R63 (Astra R62 M2): this load's list from here on: a switch made before this point belonged to the earlier selection
      const detail = ++detailSeq;
      // Chip labels from a shared link are replaced by the names in the report (a link cannot relabel another machine).
      const m = drill.machineId && r.topMachines.find(x => String(x.machineId) === drill.machineId);
      // A label that cannot be confirmed (not among the report's machines) is shown as the id, not the link's text;
      // a name picked by a click in this window is kept (the machine may simply have no rows in the new selection).
      if (m) { drill.machineLabel = m.machineCode; drill.machineKnown = true; } else if (drill.machineId && !drill.machineKnown) drill.machineLabel = '#' + drill.machineId;
      const p = drill.phenomenonId && r.topPhenomena.find(x => String(x.phenomenonId) === drill.phenomenonId);
      if (p) { drill.phenomenonLabel = p.phenomenonName; drill.phenomenonKnown = true; } else if (drill.phenomenonId && !drill.phenomenonKnown) drill.phenomenonLabel = '#' + drill.phenomenonId;
      if (drill.machineId || drill.phenomenonId) { writeHash(requested); renderChips(requested); }
      render(r);
      text(el('tPending'), pending === null ? '–' : fmt(pending));
      // Astra review + recheck: the list shows the same shops as the totals above it. When the totals left a shop out
      // (unreadable in either period), the list is asked again with that shop excluded ON THE SERVER, before the newest-100
      // limit, so excluded rows can never fill the page and hide included ones.
      let list = entries;
      if (r.unavailableShops.length && !(entries && entries.error) && r.unavailableShops.some(c => !entries.unavailableShops.includes(c))) {
        list = await api('/api/reports/entries?' + query({ limit: '100', excludeShops: r.unavailableShops.join(',') }, applied)).catch(e => ({ error: e }));
        if (seq !== loadSeq) return;
      }
      // R63 (Astra R62 M2): the person may have switched the list (Show these entries) while the rejections were read again without
      // the unavailable shop: that later request draws its own list, under its own heading, and this one changes nothing
      if (detail === detailSeq && entriesMode === 'rejections') renderEntries(list);
      text(el('announce'), `Showing ${fmt(r.total.quantity)} rejected parts` + (el('chips').childElementCount ? `, filtered by ${[...el('chips').children].map(c => c.dataset.label).join(', ')}` : '') + '.');
      // The selection the numbers on screen belong to: as REQUESTED (dates typed while it loaded are not part of it), with
      // the drill-down labels confirmed by this answer.
      shown = { ...requested, drill: { ...drill } };
      // Analysis release: the Casting loss card follows the Overview's selection (same dates; the dataset is plant-level).
      document.dispatchEvent(new CustomEvent('qr:overview', { detail: { sel: shown, report: r } }));
      lastLoadAt = Date.now(); showCalendar();
      markQuickRange();
      if (focusChips) {
        // No chip left (the last one was removed): focus the first filter instead of losing focus to the page.
        const target = el('chips').hidden ? el('shop') : (el('chips').querySelector('button') || el('chips'));
        target.focus();
      }
    } catch (e) {
      if (seq !== loadSeq) return;   // an error of a superseded load must not cover the newer view
      if (shown) {
        // The failed selection's history step is removed again (otherwise Back would seem to do nothing once).
        if (pushed && location.hash !== hashBefore) { lastHash = hashBefore; history.back(); }
        const msg = /[.!?]$/.test(e.message) ? e.message : e.message + '.';
        restore(shown); showError(new Error(msg + ' The previous selection is still shown.'));
      }
      else startFailed(e, () => load());   // nothing shown yet: offer Try again (sixth Sonnet review)
    }
    finally { if (seq === loadSeq) document.body.classList.remove('busy'); }
  }

  // ---- drill-down chips ----
  /** sel: the selection being shown (Fable review: chips describe the request, not fields edited meanwhile). */
  function renderChips(sel) {
    const v = sel || { from: el('from').value, to: el('to').value, shop: el('shop').value, shift: el('shift').value };
    const host = el('chips'); host.replaceChildren();
    const chip = (label, onRemove) => {
      const b = make('button', 'chip'); b.type = 'button';
      b.append(document.createTextNode(label + ' '), make('span', 'chip-x', '×'));
      b.setAttribute('aria-label', 'Remove filter ' + label); b.dataset.label = label;
      b.addEventListener('click', () => { onRemove(); load(true); });
      host.append(b);
    };
    if (v.from && v.from === v.to) chip(`Day: ${shortDay(v.from)}`, () => {
      if (rangeBeforeDay) { el('from').value = rangeBeforeDay.from; el('to').value = rangeBeforeDay.to; followsToday = !!rangeBeforeDay.follows; rangeBeforeDay = null; }
      else el('from').value = addDays(el('to').value, -6);
    });
    const shopOpt = v.shop && [...el('shop').options].find(o => o.value === v.shop);
    if (v.shop) chip(`Shop: ${shopOpt ? shopOpt.text : v.shop}`, () => { el('shop').value = ''; });
    if (v.shift) chip(`Shift ${v.shift}`, () => { el('shift').value = ''; });
    if (drill.machineId) chip(`Machine: ${drill.machineLabel || drill.machineId}`, () => { drill.machineId = drill.machineLabel = null; });
    if (drill.phenomenonId) chip(`Phenomenon: ${drill.phenomenonLabel || drill.phenomenonId}`, () => { drill.phenomenonId = drill.phenomenonLabel = null; });
    host.hidden = host.childElementCount === 0;
  }

  // ---- comparison text ----
  /** Whole-percent change; never "100% fewer" while something is left (300 → 1 is 99.7%, shown as 99%). */
  function pctChange(now, prev) {
    const ch = Math.round(((now - prev) / prev) * 100);
    return ch <= -100 && now > 0 ? -99 : ch;
  }

  const periodText = r => r.previousFromDate === r.previousToDate ? shortDay(r.previousFromDate) : `${shortDay(r.previousFromDate)}–${shortDay(r.previousToDate)}`;
  /** The selection ends today: the current production day is still running, so the comparison is "so far". */
  const runningToday = r => cal && r.toDate === cal.productionDate;

  function delta(now, prev, r, noun) {
    if (prev === null || prev === undefined) return '';
    const period = periodText(r), sofar = runningToday(r) ? ' (today still running)' : '';
    if (prev === 0) return now === 0 ? `same as ${period} (0)` : `${fmt(now)} more than ${period} (0 before)${sofar}`;
    const ch = pctChange(now, prev);   // whole percent; under 0.5% counts as no change
    if (ch === 0) return `about the same as ${period} (${fmt(prev)})${sofar}`;
    return `${ch > 0 ? '▲' : '▼'} ${Math.abs(ch)}% ${ch > 0 ? 'more' : 'fewer'} ${noun} than ${period} (${fmt(prev)})${sofar}`;
  }

  /**
   * Tile change line: a coloured badge (fewer rejections = good, green; more = bad, red; arrow + words, never colour
   * alone) followed by the comparison period. Returns nodes for the tile.
   */
  function deltaNodes(now, prev, r) {
    if (prev === null || prev === undefined) return [];
    const period = periodText(r), sofar = runningToday(r) ? ' · today still running' : '';
    if (prev === 0) return [document.createTextNode(now === 0 ? `Same as ${period} (0)` : `${fmt(now)} more than ${period} (0 before)` + sofar)];
    const ch = pctChange(now, prev);
    const cls = ch > 0 ? 'bad' : ch < 0 ? 'good' : '';
    const badge = make('span', 'badge ' + cls, ch === 0 ? '± 0%' : `${ch > 0 ? '▲' : '▼'} ${Math.abs(ch)}% ${ch > 0 ? 'more' : 'fewer'}`);
    return [badge, document.createTextNode(` vs ${period} (${fmt(prev)})${sofar}`)];
  }
  const shortDelta = (now, prev) => {
    if (prev === null || prev === undefined) return '';
    if (prev === 0) return now ? 'new' : '–';
    const ch = pctChange(now, prev);
    return ch === 0 ? '± 0%' : (ch > 0 ? '▲ ' : '▼ ') + Math.abs(ch) + '%';
  };

  /** Entry time in the plant's time zone; if the browser does not know the zone id, the browser's own zone. */
  function savedAt(utc) {
    const o = { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' };
    try { return new Date(utc).toLocaleString(undefined, cal ? { ...o, timeZone: cal.timeZone } : o); }
    catch { return new Date(utc).toLocaleString(undefined, o); }
  }

  /** Share of rejected parts: "<1%" instead of a misleading "0%" for small non-zero shares. */
  const sharePct = x => x > 0 && x < 0.005 ? '<1%' : pct(x, 0);
  const cumHead = () => { const d = make('div', 'num'); d.append(make('span', 'cum-long', 'Cumulative'), make('span', 'cum-short', 'Cum.')); return d; };

  /** Small trend line under a tile: one point per production day of the selection, the last day highlighted. */
  function sparkline(host, r, pick, label) {
    host.replaceChildren();
    const days = []; for (let d = r.fromDate; d <= r.toDate; d = addDays(d, 1)) days.push(d);
    if (days.length < 3) return;
    const vals = days.map(d => r.byDayShift.filter(t => t.productionDate === d).reduce((a, t) => a + pick(t), 0));
    // Drawn at the tile's real width (no stretching), so the end point stays round and the line evenly thick.
    const W = Math.max(120, Math.round(host.clientWidth || 240)), H = 34, max = Math.max(1, ...vals);
    const pts = vals.map((v, i) => [ (i / (vals.length - 1)) * (W - 6) + 3, H - 4 - (v / max) * (H - 8) ]);
    const svg = svgEl('svg', { class: 'spark', viewBox: `0 0 ${W} ${H}`, role: 'img', 'aria-label': `${label}: ${vals.join(', ')}` });
    const line = pts.map((p, i) => (i ? 'L' : 'M') + p[0].toFixed(1) + ',' + p[1].toFixed(1)).join('');
    svg.append(svgEl('path', { class: 'area', d: `${line}L${pts[pts.length - 1][0]},${H}L${pts[0][0]},${H}Z` }), svgEl('path', { class: 'line', d: line }));
    const [lx, ly] = pts[pts.length - 1]; svg.append(svgEl('circle', { class: 'last', cx: lx, cy: ly, r: 3.5 }));
    hover(svg, `${label} (${shortDay(days[0])}–${shortDay(days[days.length - 1])}): last day ${fmt(vals[vals.length - 1])}`, false);
    host.append(svg);
  }

  /** Rounded DOWN, for "less than 80%" warnings: 79.6% must not read "80%". */
  const floorPct = x => Math.floor(x * 100) + '%';

  // Astra review: "coverage" is the share of REJECTED parts the rate covers. It is null when nothing was rejected (a clean
  // selection: the rate is a real 0%, nothing is missing). Plant decision 30 Nov 2026: rejections on machine-shifts counted as
  // 0 produced are IN the rate; only machine-shifts with no count at all are left out. Completeness is shown separately.
  const covered = rate => rate.coverage === null || rate.coverage === undefined ? 1 : rate.coverage;
  const inRate = rate => rate.rejectedInRate ?? (rate.rejectedWithProduction + (rate.rejectedOnZeroCount || 0));
  function uncoveredWhy(rate) {
    return rate.rejectedWithoutCount ? ` (${fmt(rate.rejectedWithoutCount)} on machine-shifts without a production count)` : '';
  }
  /** "9 rejected · 3 on shifts with no production · 4 left out (no count)": every rejected part is accounted for. */
  function rejectedLine(rate) {
    const parts = [`${fmt(inRate(rate))} rejected of ${fmt(rate.produced)} produced`];
    if (rate.rejectedOnZeroCount) parts.push(`incl. ${fmt(rate.rejectedOnZeroCount)} on shifts with no production`);
    if (rate.rejectedWithoutCount) parts.push(`${fmt(rate.rejectedWithoutCount)} left out (no production count)`);
    return parts.join(' · ');
  }
  const countsLine = rate => rate.expectedSlots > 0
    ? `Counts received for ${fmt(rate.countSlots)} of ${fmt(rate.expectedSlots)} machine-shifts (completed days)` + (rate.rosterUncertain ? ' (machine list partly uncertain: older bulk-load history)' : '') + '.'
    : '';

  /** Counts received but all 0: what is known and what is not (Astra thirteenth recheck). */
  function zeroOnlyText(rate) {
    // Astra fourteenth recheck: with any count missing (a machine-shift due, or rejected parts on a shift with no count), nothing is
    // known about the whole selection's production: only that the REPORTED shifts produced 0.
    const missingSlots = Math.max(0, (rate.expectedSlots || 0) - (rate.countSlots || 0)), complete = !missingSlots && !rate.rejectedWithoutCount, parts = [];
    if (complete) parts.push('No production on any machine-shift in the selection');
    else parts.push('0 produced on reported shifts' + (missingSlots ? `; ${fmt(missingSlots)} machine-shift${missingSlots === 1 ? ' has' : 's have'} no count yet` : ''));
    if (inRate(rate)) parts.push(`${fmt(inRate(rate))} rejected parts booked on shifts with no production`);
    if (rate.rejectedWithoutCount) parts.push(`${fmt(rate.rejectedWithoutCount)} rejected parts on shifts with no count (left out)`);
    parts.push(complete ? 'no rate: nothing was produced in the selection' : 'no rate can be calculated from the reported production');
    return parts.join(' · ') + '.';
  }

  /** Rate cell for machine/shop rows: "⚠" marks a rate based on less than 80% of that row's rejected parts (see the note). */
  function rowRate(rate) {
    // Astra thirteenth recheck: counts received but all 0. "No production" only when the row's counts are complete and no rejected
    // part is left out for a missing count; otherwise it says "0 produced" and what is missing (never the bare "–" of an unknown rate).
    if (rate && (rate.rate === null || rate.rate === undefined) && rate.countRows && !rate.produced) {
      const missingSlots = Math.max(0, (rate.expectedSlots || 0) - (rate.countSlots || 0)), complete = !missingSlots && !rate.rejectedWithoutCount;
      return { text: complete ? 'No production' : '0 produced', extra: complete ? '' : '⚠ incomplete', title: zeroOnlyText(rate) };
    }
    if (!rate || rate.rate === null || rate.rate === undefined) return '–';
    // The rate stays right-aligned with the others; the coverage mark goes on its own line underneath.
    const cov = covered(rate), missing = rate.expectedSlots > 0 && rate.countSlots < rate.expectedSlots;
    if (cov >= 0.8 && !missing) return pct(rate.rate, 2);
    if (cov >= 0.8) return { text: pct(rate.rate, 2), extra: `⚠ ${fmt(rate.countSlots)}/${fmt(rate.expectedSlots)} counts`, title: countsLine(rate) + ' Machine-shifts without a count are left out of the rate.' };
    return { text: pct(rate.rate, 2), extra: `⚠ ${floorPct(cov)} covered`, title: `Based on only ${floorPct(cov)} of the rejected parts${uncoveredWhy(rate)}.` };
  }

  function rateText(rate) {
    if (!rate) return { value: '–', note: 'No production data for this selection.' };
    if (rate.rate === null || rate.rate === undefined) {
      // Astra recheck: completeness is shown even when the rate is undefined (e.g. one machine counted 0, another missing).
      const counts = countsLine(rate), missing = rate.expectedSlots > 0 && rate.countSlots < rate.expectedSlots;
      const none = !rate.countRows;   // no count row at all in the selection (Astra third recheck: an explicit 0 today is a count)
      if (none) return { value: '–', warn: missing, note: 'No production counts received yet.' + (counts ? ' ' + (missing ? '⚠ ' : '') + counts : '') };
      const complete = !missing && !rate.rejectedWithoutCount;
      return { value: complete ? 'No production' : '0 produced', warn: !complete, note: zeroOnlyText(rate) };
    }
    const cov = covered(rate);
    const missing = rate.expectedSlots > 0 && rate.countSlots < rate.expectedSlots;
    // Below 80% coverage the rate describes only part of the selection: say so plainly, not in small grey text only.
    const warn = cov < 0.8 ? `⚠ Partial: based on only ${floorPct(cov)} of rejected parts. ` : '';   // the left-out part is named in rejectedLine
    const based = rate.coverage === null || rate.coverage === undefined ? ' · no rejected parts' : ` · based on ${floorPct(cov)} of rejected parts`;
    const counts = countsLine(rate);
    return { value: pct(rate.rate, 2), warn: !!warn || missing,
      note: warn + rejectedLine(rate) + (warn ? '' : based) + (counts ? ' · ' + (missing ? '⚠ ' : '') + counts : '') };
  }

  function render(r) {
    text(el('tParts'), fmt(r.total.quantity));
    text(el('tEntries'), fmt(r.total.entries));
    el('dParts').replaceChildren(...deltaNodes(r.total.quantity, r.total.previousQuantity, r));
    el('dEntries').replaceChildren(...deltaNodes(r.total.entries, r.total.previousEntries, r));
    el('dParts').title = delta(r.total.quantity, r.total.previousQuantity, r, 'rejected parts');
    el('dEntries').title = delta(r.total.entries, r.total.previousEntries, r, 'entries');
    sparkline(el('sParts'), r, t => t.quantity, 'Rejected parts per production day');
    sparkline(el('sEntries'), r, t => t.entries, 'Entries per production day');
    // With more than one shop in view, every shop's production is in the denominator (decision #13): say so.
    text(el('lRate'), r.shops.length > 1 && !r.machineId && !r.phenomenonId ? 'Rejection rate (all shops in view)' : 'Rejection rate (rejected ÷ produced)');
    const rt = rateText(r.total.rate);
    text(el('tRate'), rt.value); text(el('dRate'), rt.note); el('dRate').classList.toggle('warn-text', !!rt.warn);
    renderUsage(r);
    el('incomplete').hidden = r.unavailableShops.length === 0;
    text(el('incomplete'), r.unavailableShops.length ? `Incomplete: the entries of ${r.unavailableShops.join(', ')} could not be read right now. Totals below leave them out.` : '');
    renderTrend(r);
    renderPareto(r);
    // Phone: machine code, parts, change and rate only (name, shop and produced are hidden below 600 px).
    renderTable(el('machines'), ['Machine', 'Name', 'Shop', 'Parts', 'vs prev.', 'Produced', 'Rate'],
      r.topMachines.slice(0, MACHINE_ROWS).map(m => ({
        cells: [m.machineCode, m.machineName, m.shopCode, fmt(m.quantity), shortDelta(m.quantity, m.previousQuantity),
          m.rate ? fmt(m.rate.produced) : '–', rowRate(m.rate)],
        label: `Show only machine ${m.machineCode}`,
        onClick: () => { drill.machineId = String(m.machineId); drill.machineLabel = m.machineCode; drill.machineKnown = true; load(true); },
      })), 'No rejections in this selection.', 3, 6, { phoneHide: [1, 2, 5] });
    if (r.topMachines.length > MACHINE_ROWS) el('machines').append(make('p', 'muted small', r.topMachines.length >= 50 ? `Top ${MACHINE_ROWS} of 50 or more machines shown. Drill down by shop to see the others.` : `Top ${MACHINE_ROWS} of ${r.topMachines.length} machines shown. Drill down by shop to see the others.`));
    // Plant rule (30 Nov 2026): machine-setting rejections are casting rejections and count in CR (the GDC shop) only.
    // Analysis release: the rate's numerator and denominator are shown beside it ("8 ÷ 100").
    renderTable(el('shops'), ['Shop', 'Parts', 'Entries', 'In rate ÷ produced', 'Rate'],
      r.shops.map(s => ({
        cells: [s.shopName + (s.settingMovedIn ? ` (incl. ${fmt(s.settingMovedIn)} machine setting)` : s.settingMovedOut ? ` (excl. ${fmt(s.settingMovedOut)} machine setting, counted in CR)` : ''),
          fmt(s.quantity), fmt(s.entries), s.rate ? `${fmt(inRate(s.rate))} ÷ ${fmt(s.rate.produced)}` : '–', rowRate(s.rate)],
        label: `Show only ${s.shopName}`,
        onClick: () => { el('shop').value = String(s.shopId); load(true); },
      })), 'No shops.', 1, 4, { phoneHide: [2], stack: true });   // phones: one card per shop (no clipped Rate column)
    const st = r.settingTransfer;
    if (st) el('shops').append(make('p', 'muted small', (st.quantity ? `Machine setting: ${fmt(st.quantity)} rejected parts booked in ${st.fromShops.join(', ')} count in CR (${st.toShopCode}), not in machining (plant rule, 30 Nov; from 7 Dec setting usage adds 0).` : 'Machine setting counts in CR (plant rule, 30 Nov; from 7 Dec setting usage adds 0).')
      + (st.toShopInView ? '' : ` ${st.toShopCode} is not in this view, so the shops here add up to less than the total.`)
      + (st.awaitingCount ? ` ${fmt(st.awaitingCount)} of them are on machine-shifts with no production count yet, so they are outside the rate until counted.` : '')
      + (st.sourcesNotVisible ? ' Machining shops you cannot view may hold more setting rejections that belong in CR.' : '')
      + (st.sourcesUnavailable && st.sourcesUnavailable.length ? ` ${st.sourcesUnavailable.join(', ')} could not be read for setting rejections just now.` : '')
      + ' Machine rows list everything booked on the machine.'));
  }

  // Redraw the chart when its width changes (window resize, phone rotation): its size is computed from the width.
  let lastTrendWidth = 0, resizeTimer = 0;
  if (window.ResizeObserver) new ResizeObserver(entries => {
    const w = Math.round(entries[0].contentRect.width);
    if (!lastReport || !w || Math.abs(w - lastTrendWidth) < 8) return;
    clearTimeout(resizeTimer); resizeTimer = setTimeout(() => renderTrend(lastReport), 150);
  }).observe(el('trend'));

  // ---- stacked bars: one bar per production day, segments = shifts (fixed slot per shift); click = that day ----
  function renderTrend(r) {
    const host = el('trend'); host.replaceChildren();
    const days = []; for (let d = r.fromDate; d <= r.toDate; d = addDays(d, 1)) days.push(d);
    const known = shifts.map(s => s.shiftCode);
    const extra = [...new Set(r.byDayShift.map(t => t.shiftCode))].filter(c => !known.includes(c)).sort()
      .map(c => ({ shiftCode: c, shiftName: `Shift ${c} (retired)` }));
    const shown = [...shifts, ...extra].filter(s => !r.shiftCode || s.shiftCode === r.shiftCode)
      .filter(s => known.includes(s.shiftCode) || r.byDayShift.some(t => t.shiftCode === s.shiftCode));
    const val = (d, s) => { const x = r.byDayShift.find(t => t.productionDate === d && t.shiftCode === s); return x ? x.quantity : 0; };
    const totals = days.map(d => shown.reduce((a, s) => a + val(d, s.shiftCode), 0));
    const nice = niceMax(Math.max(1, ...totals));

    const legend = el('legend'); legend.replaceChildren();
    shown.forEach(s => { const i = make('span', 'key'); const sw = make('span', 'swatch'); sw.style.background = `var(${slot(s)})`; i.append(sw, document.createTextNode(s.shiftName)); legend.append(i); });
    legend.hidden = shown.length < 2;

    lastTrendWidth = host.clientWidth;
    if (!totals.some(t => t > 0)) { host.append(make('p', 'chart-empty', 'No rejected parts in this selection.')); renderTrendTable(); return; }
    // At least 12 px per day: on a phone a long range scrolls sideways inside the chart instead of squeezing the bars.
    const W = Math.max(280, host.clientWidth || 640, 44 + 8 + days.length * 12), H = 240, padL = 44, padB = 28, padT = 8, padR = 8;
    const plotW = W - padL - padR, plotH = H - padT - padB;
    const svg = svgEl('svg', { viewBox: `0 0 ${W} ${H}`, width: W > (host.clientWidth || 0) ? W : '100%', height: H });
    for (let i = 0; i <= 4; i++) {
      const y = padT + plotH - (plotH * i) / 4;
      svg.append(svgEl('line', { x1: padL, x2: W - padR, y1: y, y2: y, class: 'grid' }));
      const t = svgEl('text', { x: padL - 6, y: y + 4, class: 'axis', 'text-anchor': 'end' }); t.textContent = fmt(Math.round((nice * i) / 4)); svg.append(t);
    }
    const band = plotW / days.length, barW = Math.max(2, Math.min(48, band * 0.62));
    const labelEvery = Math.ceil(days.length / Math.max(1, Math.floor(plotW / 56)));
    days.forEach((d, i) => {
      const x = padL + band * i + (band - barW) / 2;
      let y = padT + plotH;
      shown.forEach((s, k) => {
        const v = val(d, s.shiftCode); if (!v) return;
        const h = (v / nice) * plotH;
        const top = k === shown.length - 1 || shown.slice(k + 1).every(n => !val(d, n.shiftCode));
        const seg = svgEl('path', { d: barPath(x, y - h, barW, Math.max(1, h - 2), top ? 4 : 0), class: 'mark' });
        seg.style.fill = `var(${slot(s)})`;
        hover(seg, `${shortDay(d)} · ${s.shiftName}: ${fmt(v)} parts`);
        svg.append(seg);
        y -= h;
      });
      // Transparent hit area over the whole day column, ON TOP of the bars, so clicking a bar works. Mouse only: the
      // keyboard and screen-reader path is the "Show as table" table, whose day buttons do the same.
      const hit = svgEl('rect', { x: padL + band * i, y: padT, width: band, height: plotH, class: 'hit' });
      hover(hit, `${shortDay(d)}: ${fmt(totals[i])} parts` + (shown.length > 1 ? ' — ' + shown.map(s => `${s.shiftCode} ${fmt(val(d, s.shiftCode))}`).join(', ') : '') + ' (click to show this day)');
      hit.addEventListener('click', () => pickDay(d));
      svg.append(hit);
      // Every n-th day, and always the last one (the most recent day must be readable).
      if (i === days.length - 1 || i % labelEvery === 0 && (days.length - 1 - i) * band >= 56) {   // no label crowding the last day's
         const t = svgEl('text', { x: padL + band * i + band / 2, y: H - 8, class: 'axis', 'text-anchor': 'middle' }); t.textContent = shortDay(d); svg.append(t); }
    });
    svg.setAttribute('aria-hidden', 'true');   // the container's role="img" label describes it; the table holds the numbers
    host.append(svg);
    host.scrollLeft = host.scrollWidth;   // a phone shows the newest days first (Fable review); older ones scroll into view
    renderTrendTable();

    function renderTrendTable() {
      renderTable(el('trendTable'), ['Production day', ...shown.map(s => s.shiftName), 'Total'],
        days.map((d, i) => ({ cells: [shortDay(d), ...shown.map(s => fmt(val(d, s.shiftCode))), fmt(totals[i])],
          label: `Show only ${shortDay(d)}`, onClick: days.length > 1 ? () => pickDay(d) : null })), 'No data.', 1);
    }
  }
  function pickDay(d) {
    if (el('from').value !== el('to').value) rangeBeforeDay = { from: el('from').value, to: el('to').value, follows: followsToday };
    followsToday = false;
    el('from').value = el('to').value = d; load(true);
  }

  // ---- Pareto: ranked bars (single series) with share and cumulative share as text, 80% marker ----
  function renderPareto(r) {
    const host = el('pareto'); host.replaceChildren();
    const list = r.topPhenomena;
    if (!list.length) { text(el('paretoNote'), ''); host.append(make('p', 'muted', 'No rejections in this selection.')); return; }
    const total = r.total.quantity || 1, max = list[0].quantity;
    const multiShop = new Set(list.map(p => p.shopCode)).size > 1;
    let cum = 0, vital = 0;
    for (const p of list) { if (cum / total < 0.8) vital++; cum += p.quantity; }
    const cut = list.slice(0, vital).reduce((a, p) => a + p.quantity, 0) / total;
    text(el('paretoNote'), list.length === 1 ? 'One phenomenon causes all rejected parts in this selection.'
      : `${vital} of ${r.phenomenaCount} phenomena cause ${pct(cut, 0)} of rejected parts.`);
    const head = make('div', 'prow phead');
    head.append(make('div', '', '#'), make('div', '', 'Phenomenon'), make('div', '', ''), make('div', 'num', 'Parts'), make('div', 'num', 'Share'), cumHead(), make('div', 'num', 'vs prev.'));
    host.append(head);
    cum = 0;
    const visible = showAllPareto ? list : list.slice(0, Math.max(COLLAPSED_PARETO, vital));
    visible.forEach((p, i) => {
      cum += p.quantity;
      const row = make('div', 'prow' + (i < vital ? ' vital' : ''));
      const track = make('div', 'bartrack'); const bar = make('div', 'bar'); bar.style.width = `${Math.max(2, (p.quantity / max) * 100)}%`; track.append(bar);
      // Two shops can have a phenomenon of the same name: show the shop when the selection covers more than one.
      const label = multiShop ? `${p.phenomenonName} (${p.shopCode})` : p.phenomenonName;
      const name = make('button', 'barname rowbtn', label); name.type = 'button';
      name.setAttribute('aria-label', `${p.phenomenonName}: ${fmt(p.quantity)} parts, ${pct(p.quantity / total, 0)} of rejected parts, cumulative ${pct(cum / total, 0)}. Show only this phenomenon.`);
      row.append(make('div', 'muted', String(i + 1)), name, track, make('div', 'num', fmt(p.quantity)),
        make('div', 'num', sharePct(p.quantity / total)), make('div', 'num', sharePct(cum / total)), make('div', 'num muted', shortDelta(p.quantity, p.previousQuantity)));
      hover(row, `${p.phenomenonName} (${p.shopCode}): ${fmt(p.quantity)} parts in ${fmt(p.entries)} entries, ${pct(p.quantity / total, 1)} of rejected parts; cumulative ${pct(cum / total, 1)}. Click to drill down.`, false);
      row.addEventListener('click', () => { drill.phenomenonId = String(p.phenomenonId); drill.phenomenonLabel = p.phenomenonName; drill.phenomenonKnown = true; load(true); });   // the button's click bubbles here
      host.append(row);
      if (i === vital - 1 && vital < list.length) host.append(make('div', 'pcut', `— ${pct(cut, 0)} of rejected parts above this line —`));
    });
    if (visible.length < list.length) {
      const more = make('button', 'link-dark', `Show all ${list.length} phenomena`); more.type = 'button';
      const firstNew = visible.length;
      more.addEventListener('click', () => { showAllPareto = true; renderPareto(r); focusRow(host, firstNew, '.prow:not(.phead) button.barname'); });
      host.append(more);
    }
    if (r.phenomenaCount > list.length) host.append(make('p', 'muted small', `${r.phenomenaCount - list.length} more phenomena with fewer parts are not listed.`));
  }

  /** After "Show all"/"Show more" re-renders a list, put keyboard focus on the first newly shown row (not back to the page top). */
  function focusRow(host, index, selector) {
    const rows = host.querySelectorAll(selector);
    const row = rows[index]; if (!row) return;
    if (!row.matches('button') && !row.hasAttribute('tabindex')) row.setAttribute('tabindex', '-1');
    row.focus();
  }

  /**
   * R61: machine-setting usage (plant rule of 7 Dec 2026). Not a rejection: the server keeps it out of every figure on this page
   * (parts, entries, rate, shops, machines, Pareto, the entries list), so its figure is shown here on its own, with its own list.
   */
  function renderUsage(r) {
    const u = r.settingUsage;
    el('usageTile').hidden = !u;
    el('usageTile').parentElement.classList.toggle('has-usage', !!u);
    if (!u) return;
    text(el('tUsage'), fmt(u.quantity));
    text(el('dUsage'), `${fmt(u.entries)} ${u.entries === 1 ? 'entry' : 'entries'} in ${u.shops.join(', ')} · not counted as rejected from ${longDay(u.from)}`);
    el('usageShow').setAttribute('aria-label', `Show the ${fmt(u.entries)} machine setting usage entries`);
  }

  async function showUsageEntries(on) {
    if (!lastReport || !lastApplied) return;
    const seq = loadSeq, mine = ++detailSeq, mode = on ? 'usage' : 'rejections';
    entriesMode = mode; showAllEntries = false;
    text(el('entriesTitle'), on ? 'Machine setting usage in this selection' : 'Entries in this selection');
    el('entriesMode').hidden = !on;
    const extra = { limit: '100' };
    if (on) extra.settingUsage = 'true';
    if (lastReport.unavailableShops.length) extra.excludeShops = lastReport.unavailableShops.join(',');
    text(el('entriesNote'), 'Loading…'); el('entries').replaceChildren();
    const res = await api('/api/reports/entries?' + query(extra, lastApplied)).catch(e => ({ error: e }));
    if (seq !== loadSeq) return;   // a newer selection was loaded meanwhile: its own list is on screen
    // R62 (Astra R61 M1): the person switched the list again meanwhile (Back to the rejections, or Show these entries): that later
    // request draws its own list; this answer changes nothing on screen and does not move focus
    if (mine !== detailSeq || entriesMode !== mode) return;
    renderEntries(res);
    el('entriesTitle').tabIndex = -1; el('entriesTitle').focus();
  }
  el('usageShow').addEventListener('click', () => showUsageEntries(true));
  el('usageBack').addEventListener('click', () => showUsageEntries(false));

  function renderEntries(res) {
    lastEntries = res;
    if (entriesMode === 'rejections') { text(el('entriesTitle'), 'Entries in this selection'); el('entriesMode').hidden = true; }
    const host = el('entries'); host.replaceChildren();
    if (res && res.error) { text(el('entriesNote'), ''); const p = make('p', 'error', res.error.message); p.setAttribute('role', 'alert'); host.append(p); return; }
    const all = res ? res.items : [];
    const items = showAllEntries ? all : all.slice(0, COLLAPSED_ENTRIES);
    text(el('entriesNote'), all.length === 0 ? '' : `${res.hasMore ? 'Newest ' + all.length + ' loaded (more exist: narrow the selection)' : all.length + ' entries'}` + (res.unavailableShops.length ? ` · not available: ${res.unavailableShops.join(', ')}` : '')
      + (entriesMode === 'rejections' && lastReport && lastReport.settingUsage ? ' · machine setting usage is not listed here (see its own list)' : ''));
    renderTable(host, ['Saved', 'Day / shift', 'Shop', 'Machine', 'Phenomenon', 'Qty', 'Inspector', 'Remarks'],
      items.map(e => ({ cells: [savedAt(e.serverCreatedAtUtc),
        `${e.productionDate ? shortDay(e.productionDate) : '–'} ${e.shiftCode ?? ''}`, e.shopCode, e.machineCode, e.phenomenonName, fmt(e.quantity),
        e.inspectorEmployeeCode, (e.correctsEntryId ? `[correction of #${e.correctsEntryId}] ` : '') + (e.remarks ?? '')] })),
      entriesMode === 'usage' ? 'No machine setting usage in this selection.' : 'No entries in this selection.', 5, 5, { stack: true });   // phone: each entry becomes a small card
    if (items.length < all.length) {
      const more = make('button', 'link-dark', `Show ${all.length - items.length} more`); more.type = 'button';
      const firstNew = items.length;
      more.addEventListener('click', () => { showAllEntries = true; renderEntries(lastEntries); focusRow(host, firstNew, 'tbody tr'); });
      host.append(more);
    }
  }

  /**
   * Rows: {cells, label?, onClick?}. Columns from numFrom to numTo are right-aligned numbers.
   * opts.phoneHide: column indexes hidden on narrow screens; opts.stack: on narrow screens each row is shown as a card
   * whose cells carry their column name (data-label), instead of a table too wide for a phone.
   */
  function renderTable(host, head, rows, empty, numFrom = 1, numTo = head.length - 1, opts = {}) {
    host.replaceChildren();
    if (!rows.length) { host.append(make('p', 'muted', empty)); return; }
    const isNum = i => i >= numFrom && i <= numTo;
    const hide = new Set(opts.phoneHide || []);
    const cls = i => [isNum(i) ? 'num' : '', hide.has(i) ? 'phone-hide' : ''].filter(Boolean).join(' ');
    const t = make('table', opts.stack ? 'stack' : ''); const tr = make('tr');
    head.forEach((h, i) => { const th = make('th', cls(i), h); th.scope = 'col'; tr.append(th); });
    const thead = make('thead'); thead.append(tr); t.append(thead);
    const tb = make('tbody');
    rows.forEach(r => {
      const row = make('tr', r.onClick ? 'clickable' : '');
      if (opts.stack) row.setAttribute('role', 'row');
      r.cells.forEach((c, i) => {
        const td = make(i === 0 ? 'th' : 'td', cls(i));
        if (i === 0) td.scope = 'row';
        td.dataset.label = head[i];
        if (opts.stack) td.setAttribute('role', i === 0 ? 'rowheader' : 'cell');
        // Clickable rows keep their table semantics; the first cell holds a real button for keyboard and screen readers.
        // A cell is text, or { text, extra, title } where extra is a small second line (e.g. a coverage mark).
        const ctext = c && typeof c === 'object' ? c.text : c;
        if (i === 0 && r.onClick) { const b = make('button', 'rowbtn', ctext); b.type = 'button'; if (r.label) b.title = r.label; td.append(b); }
        else td.textContent = ctext;
        if (c && typeof c === 'object') { if (c.extra) td.append(make('span', 'cov', c.extra)); if (c.title) td.title = c.title; }
        row.append(td);
      });
      if (r.onClick) row.addEventListener('click', r.onClick);   // a click anywhere on the row (the button's click bubbles here)
      tb.append(row);
    });
    if (opts.stack) {
      // Shown as cards on phones (display: block/grid), which makes some browsers drop the table semantics: state them.
      t.setAttribute('role', 'table'); thead.setAttribute('role', 'rowgroup'); tb.setAttribute('role', 'rowgroup');
      tr.setAttribute('role', 'row'); tr.querySelectorAll('th').forEach(th => th.setAttribute('role', 'columnheader'));
    }
    t.append(tb); host.append(t);
  }

  // ---- production counts upload (administrators) ----
  let parsedRows = null;
  function wireUpload() {
    el('prodTemplate').addEventListener('click', () => {
      const d = cal ? cal.productionDate : isoDay(new Date());
      // Example rows only: replace the shop and machine codes with your own (the codes shown in "Top machines" or the app).
      // R128 D11: one example row for each shift in use, from the plant's calendar
      const csv = 'shop,machine,date,shift,produced\n' + shifts.map((s, i) => `GDC,YOUR-MACHINE-CODE,${d},${s.shiftCode},${1200 - 50 * i}\n`).join('');
      const a = make('a'); a.href = URL.createObjectURL(new Blob([csv], { type: 'text/csv' })); a.download = 'production-counts-template.csv';
      document.body.append(a); a.click(); setTimeout(() => { URL.revokeObjectURL(a.href); a.remove(); }, 1000);
    });
    el('prodFile').addEventListener('change', () => { parsedRows = null; el('prodApply').disabled = true; el('prodResult').replaceChildren(); });
    el('prodCheck').addEventListener('click', () => upload(true));
    el('prodApply').addEventListener('click', () => upload(false));
  }

  /** Splits one CSV line, honouring double quotes ("a,b" and "" inside quotes). */
  function csvFields(line, sep) {
    const out = []; let cur = '', q = false;
    for (let i = 0; i < line.length; i++) {
      const ch = line[i];
      if (q) { if (ch === '"' && line[i + 1] === '"') { cur += '"'; i++; } else if (ch === '"') q = false; else cur += ch; }
      else if (ch === '"') q = true; else if (ch === sep) { out.push(cur.trim()); cur = ''; } else cur += ch;
    }
    out.push(cur.trim());
    return out;
  }

  /** Returns rows with the FILE line number of each (blank lines are skipped but still counted). Throws listing bad lines. */
  function parseCsv(textIn) {
    const lines = textIn.replace(/^\uFEFF/, '').split(/\r\n|\r|\n/).map((t, i) => ({ t, line: i + 1 })).filter(l => l.t.trim() !== '');
    if (!lines.length) throw new Error('The file is empty.');
    const sep = lines[0].t.includes(';') && !lines[0].t.includes(',') ? ';' : ',';
    const head = csvFields(lines[0].t, sep).map(h => h.toLowerCase());
    const idx = n => head.indexOf(n);
    for (const n of ['shop', 'machine', 'date', 'shift', 'produced']) if (idx(n) < 0) throw new Error(`Missing column "${n}". Expected: shop,machine,date,shift,produced`);
    const bad = [];
    const rows = lines.slice(1).map(({ t, line }) => {
      const c = csvFields(t, sep);
      // Astra review: a row with more (or fewer) fields than the header is refused. An unquoted "1,200" in the last column
      // used to become 1 produced (the ",200" was a surplus field) and could overwrite a real count.
      if (c.length !== head.length) {
        bad.push(`Line ${line}: ${c.length} fields, but the header has ${head.length}. Write numbers without a thousands separator (1200, not 1,200).`);
        return { line, row: null };
      }
      const date = c[idx('date')] || '', producedText = c[idx('produced')] || '';
      if (!validDay(date)) bad.push(`Line ${line}: date must be a real day as YYYY-MM-DD (got "${date}").`);
      // Range check here too: an out-of-range number would otherwise fail as a whole-request error without a line.
      const produced = /^\d{1,7}$/.test(producedText) ? Number(producedText) : -1;
      if (produced < 0 || produced > 1000000) bad.push(`Line ${line}: produced must be a whole number from 0 to 1,000,000 (got "${producedText}").`);
      return { line, row: { shopCode: c[idx('shop')] || '', machineCode: c[idx('machine')] || '', productionDate: date, shiftCode: (c[idx('shift')] || '').toUpperCase(), producedQuantity: produced } };
    });
    if (!rows.length) throw new Error('The file has a header but no data rows.');
    if (bad.length) { const e = new Error(`Nothing was sent: ${bad.length} line(s) need fixing.`); e.lines = bad; throw e; }
    return rows;
  }

  let uploading = false;
  async function upload(dryRun) {
    if (uploading) return;   // no double submit
    const out = el('prodResult'); out.replaceChildren();
    uploading = true; el('prodCheck').disabled = el('prodApply').disabled = el('prodFile').disabled = true;   // no file change mid-request
    let applyEnabled = false;
    try {
      if (dryRun || !parsedRows) {
        const f = el('prodFile').files[0];
        if (!f) throw new Error('Choose a CSV file first.');
        if (f.size > 1_500_000) throw new Error('The file is too large (max about 5,000 rows).');
        parsedRows = parseCsv(await f.text());
        if (parsedRows.length > 5000) { parsedRows = null; throw new Error('The file has more than 5,000 rows. Split it into smaller files.'); }
      }
      const r = await api('/api/admin/production-counts', { method: 'POST', body: JSON.stringify({ rows: parsedRows.map(x => x.row), dryRun, source: 'upload' }) });
      if (r.problems.length) {
        // The server numbers data rows from 1; show the line of the FILE instead.
        problemList(out, `Nothing was saved: ${r.problems.length} row(s) need fixing.`,
          r.problems.map(p => `Line ${parsedRows[p.row - 1] ? parsedRows[p.row - 1].line : '?'}: ${p.problem}`));
        parsedRows = null;
        return;
      }
      out.append(make('p', dryRun ? 'readout' : 'ok', (dryRun ? 'Check passed: ' : 'Saved: ') +
        `${fmt(r.rows)} rows — ${fmt(r.inserted)} new, ${fmt(r.updated)} changed, ${fmt(r.unchanged)} unchanged.` + (dryRun ? ' Press "Save counts" to store them.' : '')));
      applyEnabled = dryRun;
      if (!dryRun) { parsedRows = null; el('prodFile').value = ''; load(); }
    } catch (e) {
      if (e.lines) problemList(out, e.message, e.lines); else out.append(make('p', 'error', e.message));
      parsedRows = null;
    } finally {
      uploading = false; el('prodCheck').disabled = el('prodFile').disabled = false; el('prodApply').disabled = !applyEnabled;
    }
  }
  function problemList(out, title, lines) {
    out.append(make('p', 'error', title));
    const ul = make('ul', 'problems');
    lines.slice(0, 50).forEach(l => ul.append(make('li', '', l)));
    if (lines.length > 50) ul.append(make('li', 'muted', `… and ${lines.length - 50} more`));
    out.append(ul);
  }

  const slot = s => { const i = shifts.findIndex(x => x.shiftCode === s.shiftCode); return i >= 0 ? SHIFT_SLOTS[i % SHIFT_SLOTS.length] : '--series-other'; };
  /** Axis maximum = 4 equal whole-number steps of 1, 2 or 5 × 10^k (so ticks read 0, 10, 20, 30, 40, never 12.5). */
  function niceMax(v) {
    const raw = Math.max(1, v / 4), p = Math.pow(10, Math.floor(Math.log10(raw)));
    for (const m of [1, 2, 5, 10]) if (m * p >= raw && Number.isInteger(m * p)) return 4 * m * p;
    return 40 * p;
  }
  function barPath(x, y, w, h, r) {
    r = Math.min(r, w / 2, h);
    return `M${x},${y + h}V${y + r}Q${x},${y} ${x + r},${y}H${x + w - r}Q${x + w},${y} ${x + w},${y + r}V${y + h}Z`;
  }
  function svgEl(tag, attrs) { const n = document.createElementNS('http://www.w3.org/2000/svg', tag); for (const k in attrs) n.setAttribute(k, attrs[k]); return n; }
  function hover(node, label, setAriaLabel = true) {
    const tip = el('tip');
    node.addEventListener('mousemove', ev => {
      tip.textContent = label; tip.hidden = false;
      tip.style.left = '0px'; tip.style.top = '0px';   // measure at full width, not squeezed by the previous position
      // Keep the whole tip on screen (it used to squeeze into a thin column at the right edge).
      const w = tip.offsetWidth, h = tip.offsetHeight;
      const x = ev.clientX + 12 + w > innerWidth - 8 ? ev.clientX - 12 - w : ev.clientX + 12;
      const y = ev.clientY + 12 + h > innerHeight - 8 ? ev.clientY - 12 - h : ev.clientY + 12;
      tip.style.left = `${Math.max(8, x)}px`; tip.style.top = `${Math.max(8, y)}px`;
    });
    node.addEventListener('mouseleave', () => { tip.hidden = true; });
    if (setAriaLabel) node.setAttribute('aria-label', label);
  }
  QR.overviewHash = () => lastHash;
  QR.reloadOverview = () => { if (cal) load(); };
  void session;
})();
