// Analysis release (pilot): Model & Defect, Air Leakage, Rework Workload, Casting WIP & Late Detection, Daily Reconciliation,
// the Overview's Casting loss card, and the administrators' dataset publication. Read-only screens over the published workbook
// dataset (/api/analysis/*), kept apart from live rejection entries. Every screen shows its source, reporting period and
// data-through date, and names what is missing. Filters live in the address (#view=…&…), so a drill-down and Back keep them.
// Charts are HTML bars (values printed on them; each bar is a button or a focusable element with a full label), graphs first,
// tables below. No external libraries.
'use strict';
(() => {
  const { api, el, fmt, make, text } = QR;
  const VIEWS = { model: 'Model & Defect', leak: 'Air Leakage', rework: 'Rework Workload', wip: 'Casting WIP & Late Detection', recon: 'Daily Reconciliation' };
  const GROUP = { model: 'Analysis', leak: 'Analysis', rework: 'Analysis', wip: 'Analysis', recon: 'Supervisor' };
  let shownView = null, seq = 0, calendar = null, lastRouted = null, session = null;

  const params = () => new URLSearchParams(location.hash.slice(1));
  QR.isAnalysisHash = () => !!VIEWS[params().get('view')];
  QR.analysisShown = () => shownView !== null;

  // ---------- formatting ----------
  // R82 (Sonnet check): half away from zero, as the register rounds
  const pct = (x, d = 1) => x === null || x === undefined ? '–' : (Math.sign(x) * Math.round(Math.abs(x) * 10 ** (d + 2) + 1e-7) / 10 ** d).toFixed(d) + '%';
  const num = x => x === null || x === undefined ? '–' : fmt(x);
  const p100 = x => x === null || x === undefined ? '–' : x.toFixed(2);
  const dd = iso => new Date(iso + 'T00:00:00Z').toLocaleDateString(undefined, { day: 'numeric', month: 'short', timeZone: 'UTC' });
  const ddd = iso => new Date(iso + 'T00:00:00Z').toLocaleDateString(undefined, { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });
  const dnum = iso => String(Number(iso.slice(8, 10)));
  const validDay = d => /^\d{4}-\d{2}-\d{2}$/.test(d || '') && !isNaN(Date.parse(d + 'T00:00:00Z'));
  const addDays = (iso, n) => { const d = new Date(iso + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
  const signed = x => x === null || x === undefined ? '–' : (x > 0 ? '+' : x < 0 ? '−' : '') + fmt(Math.abs(x));
  const node = (tag, cls, ...kids) => { const n = make(tag, cls); for (const k of kids) if (k !== null && k !== undefined && k !== false) n.append(k); return n; };
  const tc = t => t ? 't-' + t : '';   // chart tone class (prefixed: .ok/.warning are message styles)
  const keyed = (n, k) => { n.dataset.key = k; return n; };
  const plural = (n, one, many) => `${fmt(n)} ${n === 1 ? one : (many || one + 's')}`;
  const isPhone = () => window.matchMedia('(max-width: 600px)').matches;
  const btn = (label, cls, onClick) => { const b = make('button', cls, label); b.type = 'button'; b.addEventListener('click', onClick); return b; };

  // ---------- navigation ----------
  function hashFor(view, p) {
    const h = new URLSearchParams({ view });
    for (const [k, v] of Object.entries(p || {})) if (v !== null && v !== undefined && v !== '') h.set(k, v);
    return '#' + h.toString();
  }
  // Fable check: Back and drill-downs keep the user's place. Before each navigation the scroll position and the focused control (its
  // data-key) are saved for the address being left; when that address is shown again, both are restored.
  const places = new Map();
  const savePlace = () => { if (loading) return; const a = document.activeElement; places.set(location.hash, { y: window.scrollY, key: a && a.dataset ? a.dataset.key : null }); };
  function restorePlace(hash) {
    const pl = places.get(hash); if (!pl) return false;
    if (pl.y !== null) window.scrollTo(0, pl.y);
    if (pl.key) { const n = [...document.querySelectorAll('#analysis [data-key]')].find(x => x.dataset.key === pl.key);
      if (n) { n.focus({ preventScroll: true }); if (pl.y === null) n.scrollIntoView({ block: 'center' }); return true; } }
    return true;
  }
  /** A user action: a history step (Back undoes it), then the screen is redrawn from the address. */
  function go(view, p, opts = {}) {
    const next = hashFor(view, p);
    savePlace();
    if (next !== location.hash) { if (opts.replace) history.replaceState(null, '', next); else history.pushState(null, '', next); }
    route(opts.focus !== false);
  }
  function markTabs(view) {
    const p = params(), keep = {};
    for (const k of ['from', 'to']) if (p.get(k) && view && view !== 'recon' && view !== 'leak') keep[k] = p.get(k);
    let active = null;
    document.querySelectorAll('#tabs a[data-tab]').forEach(a => {
      const t = a.dataset.tab, on = (view || 'overview') === t;
      a.setAttribute('aria-current', on ? 'page' : 'false'); if (on) active = a;
      if (t === 'overview') a.href = (QR.overviewHash && QR.overviewHash()) || '#';
      else a.href = hashFor(t, t === 'recon' || t === 'leak' ? {} : keep);
    });
    // Fable check: the active tab is scrolled into the visible part of the tab strip (phones), without moving the page.
    const bar = el('tabs');
    if (active && bar.scrollWidth > bar.clientWidth) bar.scrollLeft = Math.max(0, active.offsetLeft - (bar.clientWidth - active.offsetWidth) / 2);
    tabEdges();
  }
  // Design check (r2): when tabs are off-screen, the strip fades at that edge so the hidden tabs are noticed.
  function tabEdges() {
    const bar = el('tabs'); if (!bar) return;
    bar.classList.toggle('more-left', bar.scrollLeft > 2);
    bar.classList.toggle('more-right', bar.scrollLeft + bar.clientWidth < bar.scrollWidth - 2);
  }
  function route(focus = false) {
    if (!session) return;
    const p = params(), view = VIEWS[p.get('view')] ? p.get('view') : null;
    const key = location.hash;
    markTabs(view);
    if (!view) {
      if (shownView !== null) { shownView = null; el('analysis').hidden = true; el('dash').hidden = false; document.title = 'Rejection Analysis'; }
      lastRouted = key; return;
    }
    if (key === lastRouted && shownView === view) return;
    lastRouted = key; shownView = view;
    el('dash').hidden = true; el('analysis').hidden = false; el('tip').hidden = true;
    document.title = VIEWS[view] + ' · Rejection Analysis';
    const run = { model: showModel, leak: showLeak, rework: showRework, wip: showWip, recon: showRecon }[view];
    const mine = ++seq; loading = true;
    Promise.resolve(run(p, mine, focus && !places.has(key))).then(() => { if (mine !== seq) return; if (!focus) restorePlace(key); loading = false; }, () => { if (mine === seq) loading = false; });
  }
  window.addEventListener('hashchange', () => route(false));
  window.addEventListener('popstate', () => route(false));
  // The place of the screen on show is kept up to date (scroll and focus), but never while a screen is loading: its "Loading…"
  // frame collapses the page and would overwrite the saved position with 0 (Fable re-check N1). Forward then restores focus too.
  let loading = false;
  const notePlace = () => { if (!shownView || loading) return; const a = document.activeElement; const pl = places.get(location.hash) || {};
    places.set(location.hash, { y: window.scrollY, key: a && a.dataset && a.dataset.key ? a.dataset.key : pl.key || null }); };
  window.addEventListener('scroll', notePlace, { passive: true });
  document.addEventListener('focusin', notePlace);

  // ---------- page frame: title, source line, missing fields ----------
  function frame(view, p) {
    const head = el('anaHead'); head.replaceChildren();
    const h1 = make('h1', 'view-title', VIEWS[view]); h1.tabIndex = -1;
    head.append(node('p', 'crumb muted small', GROUP[view] + ' →'), h1);
    const body = el('anaView'); body.replaceChildren(node('p', 'muted', 'Loading…'));
    return { head, body, h1 };
  }
  function sourceBlock(h) {
    const box = node('div', 'source');
    // Minimal text on phones: one line (source and data-through date); the period, revision and notes open from it.
    if (isPhone()) {
      const d = make('details', 'source-phone'); d.append(node('summary', 'small', node('b', null, 'Source: '), `${h.source} · to ${dd(h.dataThrough)}`));
      d.append(make('p', 'small muted', `${dd(h.periodFrom)} – ${dd(h.periodTo)} · showing ${h.from === h.to ? dd(h.from) : dd(h.from) + ' – ' + dd(h.to)} · revision ${h.revision.slice(0, 8)}` + (h.inventoryStatus ? ` · inventory ${h.inventoryStatus}` : '')));
      if (h.missing && h.missing.length) { d.append(make('p', 'small', `Not in the source (${h.missing.length}):`)); const ul = make('ul', 'small'); for (const m of h.missing) ul.append(make('li', null, m)); d.append(ul); }
      if (h.notes && h.notes.length) { const ul = make('ul', 'notes small'); for (const m of h.notes) ul.append(make('li', null, m)); d.append(ul); }
      box.append(d); return box;
    }
    box.append(node('p', 'small', node('b', null, 'Source: '), h.source));
    box.append(node('p', 'small muted', `Reporting period ${ddd(h.periodFrom)} – ${ddd(h.periodTo)} · data through ${ddd(h.dataThrough)}`
      + ` · showing ${h.from === h.to ? ddd(h.from) : dd(h.from) + ' – ' + dd(h.to)} · revision ${h.revision.slice(0, 8)}, published ${new Date(h.publishedAtUtc).toLocaleString()}`
      + (h.inventoryStatus ? ` · inventory ${h.inventoryStatus}` : '')));
    // Design pass: on phones the details start closed so the charts come first; the count stays visible in the summary.
    if ((h.missing && h.missing.length) || (h.notes && h.notes.length)) {
      const d = make('details', 'missing'); d.open = !isPhone();
      d.append(make('summary', null, h.missing.length ? `What this source does not record (${h.missing.length}) and notes` : 'Notes on these figures'));
      if (h.missing.length) { const ul = make('ul'); for (const m of h.missing) ul.append(make('li', null, m)); d.append(ul); }
      if (h.notes && h.notes.length) { const ul = make('ul', 'notes small'); for (const m of h.notes) ul.append(make('li', null, m)); d.append(ul); }
      box.append(d);
    }
    return box;
  }
  /** Fable check: an error is never a dead end: the user can go back, reset the filters or try again. */
  function failed(body, e, view) {
    body.replaceChildren();
    const box = node('div', 'card empty-state');
    box.append(make('h2', null, e.message.includes('No analysis dataset') ? 'No analysis dataset yet' : 'Could not load ' + VIEWS[view]));
    box.append(make('p', null, e.message));
    const acts = make('div', 'daynav');
    if (history.length > 1) acts.append(btn('Back', null, () => history.back()));
    if (location.hash !== hashFor(view, {})) acts.append(btn('Reset filters', 'primary', () => go(view, {})));
    acts.append(btn('Try again', 'link-dark', () => { lastRouted = null; route(); }));
    box.append(acts);
    body.append(box);
  }
  function chip(label, onRemove) { const b = make('button', 'chip'); b.type = 'button'; b.append(document.createTextNode(label + ' '), make('span', 'chip-x', '×')); b.setAttribute('aria-label', 'Remove filter ' + label); b.addEventListener('click', onRemove); return b; }

  /** Filter row. fields: [{ name, label, type: 'date'|'select', value, options: [[value,label]], min, max }]. */
  function filters(fields, onApply, extra) {
    const f = make('form', 'filters ana-filters'); f.setAttribute('aria-label', 'Filters');
    const inputs = {};
    for (const x of fields) {
      const lab = make('label', null, x.label + ' ');
      let input;
      if (x.type === 'select') { input = make('select'); for (const [v, l] of x.options) input.append(new Option(l, v)); input.value = x.value ?? ''; }
      else { input = make('input'); input.type = x.type; input.value = x.value || ''; if (x.min) input.min = x.min; if (x.max) input.max = x.max; }
      input.name = x.name; inputs[x.name] = input; lab.append(input); f.append(lab);
      if (x.type === 'select' && x.auto) input.addEventListener('change', () => f.requestSubmit());
    }
    const phone = isPhone();
    if (extra && !phone) f.append(extra);
    const sub = make('button', 'primary', 'Show'); sub.type = 'submit'; f.append(sub);
    f.addEventListener('submit', ev => { ev.preventDefault(); const v = {}; for (const k in inputs) v[k] = inputs[k].value; onApply(v); });
    if (!phone) return f;
    // Minimal text on phones: the filters fold into one line that names the current choice (the first chart moves up a screen);
    // day navigation stays outside, always visible.
    const now = fields.map(x => { const i = inputs[x.name]; return x.type === 'select' ? (i.selectedOptions[0] ? i.selectedOptions[0].textContent : '') : x.type === 'date' && i.value ? dd(i.value) : i.value; }).filter(Boolean).join(' · ');
    const box = make('details', 'filters-box'); box.append(make('summary', null, 'Filters: ' + (now || 'all')), f);
    const outer = make('div', 'filters-phone'); outer.append(box); if (extra) outer.append(extra);
    return outer;
  }
  function segmented(label, options, value, onPick) {
    const g = make('div', 'seg'); g.setAttribute('role', 'group'); g.setAttribute('aria-label', label);
    for (const [v, l] of options) { const b = btn(l, null, () => onPick(v)); b.setAttribute('aria-pressed', String(v === value)); g.append(b); }
    return g;
  }

  // ---------- charts (HTML) ----------
  /** Horizontal bars. items: { label, value, text, title, tone, onClick, sub, key }. Values are printed; each bar has a full label.
   *  opts.max: the scale (Fable check: a low-volume 50% row no longer flattens the others; its bar is capped and marked). */
  function hbars(items, opts = {}) {
    const host = make('div', 'hbars' + (opts.compact ? ' compact' : ''));
    if (!items.length) { host.append(make('p', 'muted small', opts.empty || 'Nothing to show.')); return host; }
    const max = opts.max || Math.max(...items.map(i => i.value || 0)) || 1;
    for (const it of items) {
      const row = it.onClick ? make('button', 'hbar') : make('div', 'hbar');
      if (it.onClick) { row.type = 'button'; row.addEventListener('click', it.onClick); } else row.tabIndex = 0;
      row.dataset.key = 'bar:' + (it.key || it.label);
      if (it.title) row.title = it.title;
      const lab = node('span', 'hbar-label', it.label); if (it.sub) lab.append(make('span', 'hbar-sub', it.sub));
      const track = make('span', 'hbar-track'); const fill = make('span', 'hbar-fill ' + tc(it.tone));
      const w = 100 * (it.value || 0) / max; fill.style.width = Math.max(0, Math.min(100, w)) + '%'; if (w > 100) track.classList.add('capped'); track.append(fill);
      row.append(lab, track, make('span', 'hbar-val', it.text));
      host.append(row);
    }
    return host;
  }
  /** Vertical (column) bars per day. cols: { key, label, title, segments: [{ value, tone }], total, tone, onClick, mark, selected }.
   *  Fable check: every column is a button; tapping, focusing or hovering shows its value in the readout under the chart (touch and
   *  keyboard users read values there). A column with an action runs it on tap. The selected column is scrolled into view. */
  // Width of a text in an element's own font (marks are thinned by what they really need, not by a guess).
  const measure = document.createElement('canvas').getContext('2d');
  function textWidth(t, el) { const cs = getComputedStyle(el); measure.font = `${cs.fontWeight} ${cs.fontSize} ${cs.fontFamily}`; return measure.measureText(t).width; }
  function columns(cols, opts = {}) {
    const wrap = make('div', 'cols-wrap');
    // Astra, PR #14: a range with no days says so (no stepper over nothing).
    if (!cols.length) { wrap.append(make('p', 'muted small', opts.empty || 'No days in this range.')); return wrap; }
    const scroller = make('div', 'cols-scroll');
    const host = make('div', 'cols'); host.setAttribute('role', 'group'); host.setAttribute('aria-label', opts.label || 'Chart');
    // Design pass: the scale tops out at a clean value (1, 2, 2.5, 5 × 10ⁿ), so its labels read naturally.
    const nice = v => { if (!(v > 0)) return 1; const e = Math.pow(10, Math.floor(Math.log10(v))); for (const m of [1, 2, 2.5, 5, 10]) if (v <= m * e + 1e-12) return m * e; return 10 * e; };
    const max = nice(Math.max(...cols.map(c => c.total || 0), opts.ref || 0));
    const h = opts.height || 140;
    host.style.setProperty('--h', h + 'px');
    const out = make('p', 'col-readout small'); out.setAttribute('aria-live', 'polite');
    const hint = opts.hint || (cols.some(c => c.onClick) ? 'Tap a day to open it.' : 'Tap a day to read it.');
    out.textContent = hint;
    const fmtAxis = opts.axis || (v => fmt(Math.round(v)));
    host.classList.add('has-axis');
    const gutter = make('div', 'cols-gutter'); gutter.setAttribute('aria-hidden', 'true'); gutter.style.height = `calc(${h}px + 34px)`;
    for (const f of [0, 0.5, 1]) {
      const g = make('span', 'cols-grid'); g.style.bottom = (h * f + 20) + 'px'; host.append(g);
      const l = make('span', 'cols-grid-label', fmtAxis(max * f)); l.style.bottom = (h * f + 20) + 'px'; gutter.append(l);
    }
    if (opts.ref) { const line = make('span', 'cols-ref'); line.style.bottom = (h * opts.ref / max + 20) + 'px'; line.title = opts.refLabel || ''; host.append(line); }
    // Astra, PR #14: ONE active column. Tap, focus and the ‹ › arrows make a column active; the readout and Open always refer to it.
    // Hover only previews a value and the readout returns to the active column when the pointer leaves.
    const all = [];
    let at = Math.max(0, cols.findIndex(c => c.selected)), engaged = cols.some(c => c.selected), openBtn = null;
    const show = i => { out.textContent = cols[i].title; };
    const activate = i => { at = i; engaged = true; if (openBtn) openBtn.disabled = false; all.forEach((x, j) => x.classList.toggle('stepped', j === at)); show(at); fit(); };
    cols.forEach((c, i) => {
      const col = make('button', 'col'); col.type = 'button';
      col.dataset.key = 'col:' + c.key;
      col.addEventListener('click', () => { activate(i); if (c.onClick) c.onClick(); });
      col.addEventListener('focus', () => activate(i));
      col.addEventListener('mouseenter', () => show(i));
      col.addEventListener('mouseleave', () => { if (engaged) show(at); else out.textContent = hint; });
      col.title = c.title;
      if (c.selected) { col.classList.add('selected'); col.setAttribute('aria-current', 'date'); out.textContent = c.title; }
      const stack = make('span', 'col-stack ' + tc(c.tone));
      if (c.mark) { const m = make('span', 'col-mark ' + tc(c.tone), c.mark); m.dataset.text = c.mark; stack.append(m); }
      for (const sg of (c.segments || [])) { const seg = make('span', 'col-seg ' + tc(sg.tone)); seg.style.height = (h * (sg.value || 0) / max) + 'px'; stack.append(seg); }
      col.append(stack, make('span', 'col-label', c.label), make('span', 'sr-only', ' · ' + c.title));
      host.append(col); all.push(col);
    });
    scroller.append(host); const frame = make('div', 'cols-frame'); frame.append(gutter, scroller); wrap.append(frame);
    if (opts.refLabel) wrap.append(make('p', 'cols-ref-note small', '- - - ' + opts.refLabel));
    const dotKey = make('p', 'dot-key small muted'); dotKey.hidden = true; wrap.append(dotKey);
    if (opts.legend) { const lg = make('div', 'legend'); for (const [tone, l] of opts.legend) { const sp = make('span'); sp.append(make('i', 'sw ' + tc(tone)), document.createTextNode(l)); lg.append(sp); } wrap.append(lg); }
    // Astra, PR #14: labels and marks are thinned by the MEASURED column width. Labels are spaced at least 26 px apart, counted back
    // from the last day; the selected or active day keeps its label and its neighbours inside that spacing give way. A mark wider
    // than its own column becomes a dot of the same tone (the value is in the readout).
    function fit() {
      const w = host.clientWidth / all.length; if (!(w > 0)) return;
      const every = w >= 26 ? 1 : Math.ceil(26 / w);
      const keep = new Set([at, ...all.map((x, i) => x.classList.contains('selected') ? i : -1).filter(i => i >= 0)]); const dots = new Set();
      all.forEach((x, i) => {
        let on = (all.length - 1 - i) % every === 0;
        for (const k of keep) if (k !== i && Math.abs(k - i) < every) on = false;
        if (keep.has(i)) on = true;
        x.querySelector('.col-label').classList.toggle('thin', !on);
        const m = x.querySelector('.col-mark');
        if (m) {
          m.classList.remove('dot', 'dot-ring', 'dot-sq', 'dot-dash'); const wide = textWidth(m.dataset.text, m) + 2 > w;
          // Fable check (r4): a dot keeps the mark's meaning by its SHAPE (ring = …, square = ?, dash = a zero), not only by colour.
          const shape = { '…': 'dot-ring', '?': 'dot-sq', '0': 'dot-dash', '0.00': 'dot-dash', '0%': 'dot-dash', 'NC': 'dot-dash', '–': 'dot-dash' }[m.dataset.text];
          const zeroDifference = wide && m.dataset.text === '0 !';
          m.classList.toggle('dot', wide && !zeroDifference);
          if (wide && shape) m.classList.add(shape);
          m.textContent = zeroDifference ? '!' : wide ? '' : m.dataset.text;
          if (wide) dots.add(m.dataset.text);
        }
      });
      const names = { '…': '○ …', '?': '□ ?', '0': '– 0', '0 !': '! physical zero with unexplained difference', '0.00': '– 0.00', '0%': '– 0%', 'NC': '– NC', '–': '– not run', '!': '● !', '✓': '● ✓' };
      dotKey.textContent = dots.size ? 'Narrow chart: ' + [...dots].map(t => names[t] || '● ' + t).join(' · ') : '';
      dotKey.hidden = !dots.size;
    }
    if (typeof ResizeObserver === 'function') new ResizeObserver(() => fit()).observe(host);
    requestAnimationFrame(fit);
    const bar = make('div', 'col-step');
    bar.append(btn('‹', 'stepbtn', () => activate(Math.max(0, at - 1))), btn('›', 'stepbtn', () => activate(Math.min(all.length - 1, at + 1))));
    bar.children[0].setAttribute('aria-label', 'Previous day'); bar.children[1].setAttribute('aria-label', 'Next day');
    if (cols.some(c => c.onClick)) { const o = btn('Open', 'stepbtn open', () => { const c = cols[at]; if (engaged && c && c.onClick) c.onClick(); }); o.setAttribute('aria-label', 'Open the active day'); o.disabled = !engaged; openBtn = o; bar.append(o); }
    bar.append(out); wrap.append(bar);
    return wrap;
  }
  function tiles(list) {
    const t = make('div', 'tiles ana-tiles');
    for (const x of list) { const d = make('div', 'tile' + (x.hero ? ' hero' : '')); if (x.title) d.title = x.title; d.append(make('div', 'tile-label', x.label), make('div', 'tile-value', x.value)); if (x.note) d.append(make('div', 'tile-delta', x.note)); t.append(d); }
    return t;
  }
  /** Table inside a horizontal scroller (phones). cells: text | { text, cls, title, node }. */
  function table(head, rows, opts = {}) {
    const wrap = make('div', 'table-wrap');
    if (!rows.length) { wrap.append(make('p', 'muted small', opts.empty || 'No rows.')); return wrap; }
    // Fable check: wide tables become one card per row on phones (opts.stack), so every column stays readable without sideways scrolling.
    const t = make('table', [opts.cls || '', opts.stack ? 'stack' : '', opts.stack && head.length >= 7 && !(opts.cls || '').includes('recon') ? 'stack-wide' : '', head.length <= 4 ? 'tbl-narrow' : ''].join(' ').trim()); if (opts.caption) t.append(make('caption', 'sr-only', opts.caption));
    const tr = make('tr'); head.forEach((h, i) => { const th = make('th', (opts.num || []).includes(i) ? 'num' : '', h); th.scope = 'col'; tr.append(th); });
    const thead = make('thead'); thead.append(tr); t.append(thead);
    const tb = make('tbody');
    // Long tables show their first rows; "Show all" opens the rest (phones especially).
    const limit = opts.limit ?? (window.matchMedia('(max-width: 600px)').matches ? 8 : 25);   // Fable re-check N3: shorter on phones
    rows.forEach((r, idx) => {
      const row = make('tr', (r.cls || '') + (r.onClick ? ' clickable' : ''));
      r.cells.forEach((c, i) => {
        const td = make(i === 0 ? 'th' : 'td', (opts.num || []).includes(i) ? 'num' : ''); if (i === 0) td.scope = 'row'; td.dataset.label = head[i];
        const o = c && typeof c === 'object' && !(c instanceof Node) ? c : { text: c };
        if (i === 0 && r.onClick) { const b = btn(o.text ?? '', 'rowbtn', ev => { ev.stopPropagation(); r.onClick(); }); b.dataset.key = 'row:' + (r.key || o.text); if (r.label) b.setAttribute('aria-label', r.label); td.append(b); }
        else if (o.node) td.append(o.node); else if (c instanceof Node) td.append(c); else td.textContent = o.text ?? '';
        if (o.cls) td.classList.add(...o.cls.split(' ')); if (o.title) td.title = o.title;
        if ((opts.phoneHide || []).includes(i)) td.classList.add('phone-hide');
        row.append(td);
      });
      if (r.onClick) row.addEventListener('click', r.onClick);
      if (limit && idx >= limit) row.hidden = true;
      tb.append(row);
    });
    t.append(tb); wrap.append(t);
    if (limit && rows.length > limit) {
      const more = btn(`Show all ${rows.length} rows`, 'link-dark more', () => { tb.querySelectorAll('tr[hidden]').forEach(x => { x.hidden = false; }); more.remove(); });
      wrap.append(more);
    }
    return wrap;
  }
  const card = (title, ...kids) => { const s = make('section', 'card wide'); s.append(make('h2', null, title)); for (const k of kids) if (k) s.append(k); return s; };
  const pill = (label, tone) => make('span', 'pill ' + tc(tone), label);


  // =====================================================================================================================
  // Model & Defect
  // =====================================================================================================================
  // R125: the management report counts every reject on the day it was found, over the whole period. Show that figure beside this one.
  const both = x => x.periodRate === null || x.periodRate === undefined ? '' : `with them: ${pct(x.periodRate, 2)} (${fmt(x.rejected)} ÷ ${fmt(x.periodDenominator)}), as the management report counts`;
  async function showModel(p, mine, focus) {
    const { body, h1 } = frame('model', p);
    const q = new URLSearchParams(); for (const k of ['from', 'to', 'stage', 'model', 'mode']) if (p.get(k)) q.set({ from: 'fromDate', to: 'toDate' }[k] || k, p.get(k));
    let r; try { r = await api('/api/analysis/model-defect?' + q); } catch (e) { if (mine === seq) failed(body, e, 'model'); return; }
    if (mine !== seq) return;
    const mode = r.mode, h = r.header;
    const state = { from: h.from, to: h.to, stage: r.stage || '', model: r.model || '', mode };
    const set = (patch, o) => go('model', { ...state, ...patch }, o);
    body.replaceChildren(sourceBlock(h));
    body.append(filters([
      { name: 'from', label: 'From', type: 'date', value: h.from, min: h.periodFrom, max: h.periodTo },
      { name: 'to', label: 'To', type: 'date', value: h.to, min: h.periodFrom, max: h.periodTo },
      { name: 'stage', label: 'Found at', type: 'select', value: state.stage, auto: true, options: [['', 'All stages'], ['GDC', 'GDC stage'], ['MACHINING', 'Machining'], ['POSTOPS', 'Post Operations'], ['PT', 'PT'], ['FINAL', 'Final']] },
      { name: 'model', label: 'Model', type: 'select', value: state.model, auto: true, options: [['', 'All models'], ...r.availableModels.map(m => [m, m])] },
    ], v => set(v)));
    const cavities = make('a', 'link-dark cavityLink', 'Rejection by cavity, ' + h.to.slice(0, 7));
    cavities.href = '../register/#view=management&section=cavity&month=' + h.to.slice(0, 7); cavities.hidden = !mayOpenCavities;
    body.append(cavities);
    const chips = make('div', 'chips');
    if (r.model) chips.append(chip('Model: ' + r.model, () => set({ model: '' })));
    if (r.stage) chips.append(chip('Found at: ' + r.stage, () => set({ stage: '' })));
    if (chips.childElementCount) body.append(chips);
    // Fable check (r3): KPI tiles like the other screens.
    const lead = [...r.rows].sort((a, b) => b.rejected - a.rejected
      || (a.model || '').localeCompare(b.model || '') || a.stage.localeCompare(b.stage) || a.defect.localeCompare(b.defect))[0];
    const withRate = r.rows.filter(x => x.rate !== null), low = r.rows.filter(x => x.lowVolume).length;
    body.append(tiles([
      { label: r.model ? `Rejects · ${r.model}` : 'Rejects in view', value: fmt(r.totalRejects), hero: true, note: `${plural(r.rows.length, 'model · stage · defect row')}${r.stage ? ' · found at ' + r.stage : ''}` },
      { label: 'Most rejected wheels in one row', value: lead ? fmt(lead.rejected) : '–', note: lead ? `${lead.model || 'Model not recorded'} · ${lead.defect} (${pct(lead.shareOfRejects)} of rejects)` : '' },
      { label: 'Rows with a rate', value: `${fmt(withRate.length)} / ${fmt(r.rows.length)}`, note: withRate.length < r.rows.length ? 'the others have no denominator at their stage' : 'every row has a denominator at its stage' },
      { label: 'Low-volume rows', value: fmt(low), note: `fewer than ${r.lowVolumeThreshold} pieces: read with their numbers` },
    ]));
    body.append(segmented('Rank by', [['count', 'Most rejects'], ['rate', 'Highest rejection rate']], mode, v => set({ mode: v })));

    const top = r.rows.slice(0, 12);
    const chart = hbars(top.map(x => ({
      label: `${x.model || 'Model not recorded'} · ${x.defect}`,
      value: mode === 'rate' ? (x.rate || 0) : x.rejected,
      text: mode === 'rate' ? (x.rate === null ? 'no rate' : `${pct(x.rate, 2)} (${fmt(x.rateNumerator)} ÷ ${fmt(x.denominator)})` + (x.excludedFromRate ? ` · ${fmt(x.excludedFromRate)} excl.` : '')) : `${fmt(x.rejected)} · ${pct(x.shareOfRejects)} of rejects`,
      tone: x.lowVolume ? 'low' : mode === 'rate' && x.rate === null ? 'none' : '', sub: x.stageLabel + (x.lowVolume ? ` · low volume (${fmt(x.denominator)} pieces)` : ''),
      title: `${x.model || 'Model not recorded'}, ${x.defect}, found at ${x.stageLabel}: ${fmt(x.rejected)} rejected (${pct(x.shareOfRejects)} of rejects in view)`
        + (x.rate === null ? `; no rate: ${x.rateUnavailable}` : `; ${x.rateLabel}: ${pct(x.rate, 2)} = ${fmt(x.rateNumerator)} ÷ ${fmt(x.denominator)} ${x.denominatorLabel}`)
        + (x.excludedFromRate ? `; ${fmt(x.excludedFromRate)} rejects on dates with no recorded ${x.denominatorLabel} are left out of the rate${both(x) && '; ' + both(x)}` : '') + (x.lowVolume ? '; low volume' : ''),
      onClick: x.model && !r.model ? () => set({ model: x.model }) : null, key: `${x.model}|${x.stage}|${x.defect}`,
    })), { empty: 'No rejects in this selection.',
      // Fable check: in rate mode the scale comes from rows with enough volume, so one low-volume row cannot flatten the rest.
      max: mode === 'rate' ? Math.max(...top.filter(x => !x.lowVolume).map(x => x.rate || 0), 0) || undefined : undefined });
    body.append(card(r.model ? `Defect breakdown of ${r.model}` : (mode === 'rate' ? 'Highest rejection rate' : 'Most rejects') + ' · top ' + top.length,
      make('p', 'muted small note', mode === 'rate'
        ? `Rate = rejects ÷ the quantity recorded for the stage (shown beside it). Hatched bars are low volume (fewer than ${r.lowVolumeThreshold} pieces): read them with their numbers; the scale is set by the other rows, and a bar that runs off it ends in an arrow. Rows with no denominator have no rate and rank last, never as 0%.`
        : 'Share of rejects = this row ÷ all rejects in view (not a rejection rate). Select a row to see that model’s defects.'), chart));

    if (r.summaryChecks.length) {
      const box = card('Old summary sheet vs GDC Stage');
      for (const c of r.summaryChecks) box.append(make('p', 'warning small', `${c.sheet} “${c.heading}”: ${fmt(c.summaryQuantity)}. ${c.explanation}`));
      body.append(box);
    }
    const po = r.models.some(m => m.postOpsRejected);   // only a register month knows this stage
    if (!r.model) body.append(card('Models', make('p', 'muted small note', 'Select a model for its defects.'),
      table(['Model', 'Rejected', 'Share', 'GDC rejects ÷ wheels cast', ...(po ? ['Post Operations rejects ÷ wheels cast'] : []), 'Later rejects per machining piece'], r.models.map(m => ({
        cells: [m.model || 'Model not recorded', fmt(m.rejected), pct(m.shareOfRejects),
          m.gdcRate === null ? (m.gdcRateNote || '–') : `${pct(m.gdcRate, 2)} (${fmt(m.gdcInRate)} ÷ ${fmt(m.cast)})` + (m.gdcRejected > m.gdcInRate ? ` · ${fmt(m.gdcRejected - m.gdcInRate)} excl.` : '') + (m.gdcLowVolume ? ' · low volume' : ''),
          ...(po ? [!m.postOpsRejected ? '–' : m.postOpsRate === null ? (m.postOpsRateNote || '–') : `${pct(m.postOpsRate, 2)} (${fmt(m.postOpsInRate)} ÷ ${fmt(m.postOpsCast)})` + (m.postOpsRejected > m.postOpsInRate ? ` · ${fmt(m.postOpsRejected - m.postOpsInRate)} excl.` : '')] : []),
          m.laterPerMachiningPiece === null ? (m.laterRateNote || '–') : `${pct(m.laterPerMachiningPiece, 2)} (${fmt(m.laterInRate)} ÷ ${fmt(m.machiningPieces)})` + (m.laterRejected > m.laterInRate ? ` · ${fmt(m.laterRejected - m.laterInRate)} excl.` : '') + (m.laterLowVolume ? ' · low volume' : '')],
        onClick: m.model ? () => set({ model: m.model }) : null, label: m.model ? 'Show defects of ' + m.model : null,
      })), { num: po ? [1, 2, 3, 4, 5] : [1, 2, 3, 4], stack: true })));
    body.append(card(r.model ? `All defects of ${r.model}` : 'All rows', make('p', 'muted small note', `${fmt(r.totalRejects)} rejects. Found at = where found, not the cause.`),
      table(['Model', 'Found at', 'Defect', 'Rejected', 'Share of rejects', 'Denominator', 'Rate', 'Note'], r.rows.map(x => ({
        cells: [x.model || 'Model not recorded', x.stageLabel, x.defect, fmt(x.rejected), pct(x.shareOfRejects),
          x.denominator === null ? '–' : `${fmt(x.denominator)} ${x.denominatorLabel}`,
          { text: x.rate === null ? 'no rate' : `${pct(x.rate, 2)} (${fmt(x.rateNumerator)} ÷ ${fmt(x.denominator)})`, title: x.rateLabel },
          [x.lowVolume ? 'Low volume' : '', x.rate === null ? x.rateUnavailable : x.rateLabel, x.excludedFromRate ? `${fmt(x.excludedFromRate)} rejects left out of the rate (no recorded quantity those days)` : '',
            both(x),
            x.confirmedCause ? 'Confirmed cause: ' + x.confirmedCause : ''].filter(Boolean).join(' · ')],
        onClick: x.model && !r.model ? () => set({ model: x.model }) : null, label: x.model ? 'Show defects of ' + x.model : null, key: `${x.model}|${x.stage}|${x.defect}`,
      })), { num: [3, 4, 6], cls: 'dense', stack: true })));
    if (focus) h1.focus();
  }

  // =====================================================================================================================
  // Air leakage
  // =====================================================================================================================
  const LEAK_TONE = { Covered: 'ok', Provisional: 'prov', AwaitingTests: 'await', NoTestEvidence: 'missing', NoCasting: 'neutral', NoCastingRecord: 'missing', NoCastRecord: 'missing' };
  const LEAK_LABEL = { Covered: 'Test evidence', NoTestEvidence: 'No test evidence', Provisional: 'Provisional', AwaitingTests: 'Awaiting tests', NoCasting: 'No casting', NoCastingRecord: 'No casting record', NoCastRecord: 'Failures, no cast record' };
  const TEST_LABEL = { FailuresRecorded: 'Failures recorded', RunNoFailures: 'Test run, no failures', NotRun: 'Not run', NoRecord: 'No record', AfterLastTest: 'After last test', Conflict: 'Log conflict: not run, yet a run or failure is recorded' };
  async function showLeak(p, mine, focus) {
    const { body, h1 } = frame('leak', p);
    const q = new URLSearchParams(); if (p.get('model')) q.set('model', p.get('model')); if (p.get('from')) q.set('fromDate', p.get('from')); if (p.get('to')) q.set('toDate', p.get('to'));
    if (p.get('die')) q.set('die', p.get('die'));
    let r; try { r = await api('/api/analysis/air-leakage?' + q); } catch (e) { if (mine === seq) failed(body, e, 'leak'); return; }
    if (mine !== seq) return;
    const h = r.header, state = { model: r.model, from: r.cohortFrom, to: r.cohortTo, die: r.die || '' };
    const set = patch => go('leak', { ...state, ...patch });
    body.replaceChildren(sourceBlock(h));
    body.append(filters([
      { name: 'model', label: 'Model', type: 'select', value: r.model, auto: true, options: r.models.map(m => [m, m]) },
      { name: 'die', label: 'Die', type: 'select', value: state.die, auto: true, options: [['', 'All dies'], ...r.allDies.map(d => [d, 'Die ' + d])] },
      { name: 'from', label: 'Cast from', type: 'date', value: r.cohortFrom, min: h.periodFrom, max: h.periodTo },
      { name: 'to', label: 'Cast to', type: 'date', value: r.cohortTo, min: h.periodFrom, max: h.periodTo },
    ], v => set(v.model !== state.model ? { ...v, die: '' } : v)));
    if (r.die) body.append(node('div', 'chips', chip('Die: ' + r.die, () => set({ die: '' }))));
    const att = r.attribution;
    body.append(tiles([
      { label: 'Failures per 100 cast', value: r.cohortPer100 === null ? '–' : p100(r.cohortPer100), hero: true,
        note: r.cohortPer100 === null ? (r.lastTestDate ? 'No casting date with test evidence' : 'No test evidence yet')
          : `${fmt(r.cohortFailures)} ÷ ${fmt(r.cohortCast)} cast` + (r.rateCastFrom ? `, ${dd(r.rateCastFrom)}–${dd(r.rateCastTo)}` : '') + (r.rateCastTo && r.rateCastTo < r.cohortTo ? ' · later casts not tested yet' : '') + (r.failuresNotInRate ? ` · ${fmt(r.failuresNotInRate)} failures not in the rate (no cast count or no test evidence)` : '') },
      { label: 'Failures in test period', value: fmt(r.testPeriod.failures), note: `incl. ${fmt(r.testPeriod.castBeforePeriod)} cast before ${dd(h.periodFrom)}` },
      { label: 'Last test', value: r.lastTestDate ? dd(r.lastTestDate) : '–', note: r.provisionalDays === 0 ? 'Same-day lag: none provisional' : `Last ${plural(r.provisionalDays, 'day')} provisional` },
      { label: 'Failures with a machine', value: att.coverage === null ? '–' : pct(att.coverage, 0), note: `${fmt(att.unknownMachine)} unknown · ${fmt(att.suppressed)} withheld` },
    ]));
    body.append(make('p', 'muted small note', r.leakTestRateNote));
    if (!r.reconciliation.verified) body.append(make('p', 'warning', `Tracker check: the Consolidate sheet and the daily sheets disagree on ${plural(r.reconciliation.mismatches.length, 'model + die + casting-date key')}. ` + (r.reconciliation.suppressed.length ? 'Machine attribution for the affected dies is withheld until the plant resolves it; other dies are unaffected.' : 'The affected dates ran on the same machine, so attribution is unaffected.')));

    const dies = r.dies;
    const hasRate = dies.some(d => d.per100 !== null);
    body.append(card('Dies · ' + (hasRate ? 'known failures per 100 wheels cast on the die (die matrix)' : 'known failures (counts only: no wheels-cast count for this cohort)'),
      make('p', 'muted small note', r.die ? `Die ${r.die}: casting dates and machines below.` : 'Select a die for its casting dates and machines.'),
      // Astra, PR #14: the reference prints its own numerator; with a die lacking a matrix count it covers counted dies only, labelled.
      hbars([...(r.allDiesPer100 !== null && r.allDiesPer100 !== undefined && hasRate ? [{ label: r.allDiesComplete ? 'All dies' : 'Counted dies', key: 'die:all', value: r.allDiesPer100, tone: 'none',
        text: `${p100(r.allDiesPer100)} (${fmt(r.allDiesFailures)} ÷ ${fmt(r.allDiesCast)})`, sub: r.allDiesComplete ? 'reference, same basis' : `excl. ${(r.allDiesMissing || []).join(', ')} (no count)`,
        title: `${r.allDiesComplete ? 'All dies' : 'Dies with a die-matrix count'}: ${fmt(r.allDiesFailures)} known failures ÷ ${fmt(r.allDiesCast)} wheels cast × 100 = ${p100(r.allDiesPer100)}`
          + (r.allDiesComplete ? '' : `. Not included (no wheels-cast count): ${(r.allDiesMissing || []).join(', ')}.`) }] : []), ...dies.map(d => ({ label: 'Die ' + d.die, key: 'die:' + d.die, onClick: r.die ? null : () => set({ die: d.die }), sub: d.attribution === 'Suppressed: tracker conflict' ? 'machine withheld' : d.machines.join(', ') || 'no machine recorded',
        value: hasRate ? (d.per100 || 0) : d.failuresCohort, tone: d.attribution.startsWith('Suppressed') ? 'warn' : '',
        text: hasRate ? (d.per100 === null ? 'no rate' : `${p100(d.per100)} (${fmt(d.failuresCohort)} ÷ ${num(d.castCohort)})`) : `${fmt(d.failuresCohort)} failures`,
        title: `Die ${d.die}: ${fmt(d.failuresCohort)} known failures from wheels cast ${dd(r.cohortFrom)}–${dd(r.cohortTo)}, tests through ${r.lastTestDate ? dd(r.lastTestDate) : '—'}; ${d.castNote}`
          + (d.per100 === null ? '' : `; ${p100(d.per100)} per 100 wheels cast`) + `; ${fmt(d.failuresTestPeriod)} failures in the test period; machines: ${d.machines.join(', ') || 'none recorded'} (${d.attribution})` }))]),
      make('p', 'muted small note', `Tests through ${r.lastTestDate ? dd(r.lastTestDate) : '—'} · die matrix, same casting period` + (r.untestedShareOfDieCast > 0 ? ` · ${pct(r.untestedShareOfDieCast, 0)} cast on dates without test evidence: understated` + (r.untestedShareOfDieCast >= 0.5 ? ', no die rates.' : '.') : '.'))));

    const cd = r.castingDates;
    body.append(card(r.die ? `Casting dates · die ${r.die} · known failures (counts: wheels cast per die per day are not recorded)` : 'Casting dates · known failures per 100 wheels cast that day',
      columns(cd.map(d => ({ key: d.date, label: dnum(d.date), tone: LEAK_TONE[d.status], total: r.die ? d.failures : (d.per100 ?? 0),
        segments: r.die ? (d.failures ? [{ value: d.failures, tone: LEAK_TONE[d.status] }] : []) : d.per100 === null ? [] : [{ value: d.per100, tone: LEAK_TONE[d.status] }], mark: d.status === 'AwaitingTests' ? '…' : d.status === 'NoCasting' ? '0' : d.status === 'NoTestEvidence' ? '?' : r.die ? (d.failures === 0 && (d.status === 'Covered' || d.status === 'Provisional') ? '0' : null) : d.per100 === 0 ? '0.00' : null,
        title: `${ddd(d.date)}: ${LEAK_LABEL[d.status]}` + (d.cast === null ? ', no wheels-cast count' : `, ${fmt(d.cast)} wheels cast${r.die ? ' (all dies of the model)' : ''}`) + `, ${fmt(d.failures)} known failures${r.die ? ' on die ' + r.die : ''}` + (d.per100 === null ? '' : ` (${p100(d.per100)} per 100)`) })),
        { label: 'Known failures per 100 wheels cast by casting date', axis: v => r.die ? fmt(Math.round(v)) : v.toFixed(1), legend: [['ok', 'Test evidence'], ['prov', 'Provisional (follow-up incomplete)'], ['missing', 'No test evidence (no rate)'], ['await', 'Awaiting tests (no rate)'], ['neutral', 'No casting']] }),
      make('h3', 'sub', 'Leak-test days'),
      columns(r.testDays.map(d => ({ key: d.date, label: dnum(d.date), tone: { FailuresRecorded: 'bad', RunNoFailures: 'ok', NotRun: 'neutral', NoRecord: 'missing', AfterLastTest: 'await', Conflict: 'warn' }[d.status],
        total: d.failures, segments: [{ value: d.failures, tone: 'bad' }], mark: d.status === 'RunNoFailures' ? '✓' : d.status === 'NoRecord' ? '?' : d.status === 'NotRun' ? '–' : d.status === 'Conflict' ? '!' : null,
        title: `${ddd(d.date)}: ${TEST_LABEL[d.status]}` + (d.failures ? `, ${fmt(d.failures)} failures` : '') })),
        { label: 'Leak failures by test date', height: 70, legend: [['bad', 'Failures'], ['ok', 'Run, none (✓)'], ['neutral', 'Not run (–)'], ['missing', 'No record (?)'], ['warn', 'Log conflict (!)'], ['await', 'After last test']] }),
      make('p', 'muted small note', 'Tested-clean needs a recorded run. Test evidence: a run, or a failure of this model, within the follow-up window. "Not run" is never evidence.')));

    body.append(card('GDC machines · failure counts, for investigation (not a ranking)',
      hbars(r.machines.map(m => ({ label: m.machine, sub: 'dies ' + m.dies.join(', '), value: m.failures, text: fmt(m.failures), tone: m.kind === 'machine' ? '' : m.kind === 'unknown' ? 'none' : 'warn',
        title: `${m.machine}: ${fmt(m.failures)} known failures from wheels cast in the cohort (dies ${m.dies.join(', ')})` }))),
      make('p', 'muted small note', 'Counts only: no machine-level production in the source.')));

    body.append(card('Lag from casting to test', hbars(r.lag.buckets.filter(b => b.failures).map(b => ({ label: b.label, value: b.failures, text: fmt(b.failures), title: `${b.label} after casting: ${fmt(b.failures)} failures` })), { compact: true }),
      make('p', 'muted small', `${fmt(r.lag.knownFailures)} failures with both dates · median ${r.lag.medianDays ?? '–'} days · 90% within ${r.lag.p90Days ?? '–'} days.`)));

    body.append(card('Dies (table)', table(['Die', 'Wheels cast (cohort)', 'Known failures (cohort)', 'Per 100 cast', 'Failures in test period', 'Machines', 'Attribution'],
      dies.map(d => ({ key: 'die:' + d.die, cells: [d.die, { text: num(d.castCohort), title: d.castNote }, fmt(d.failuresCohort), p100(d.per100), fmt(d.failuresTestPeriod), d.machines.join(', ') || '–', d.attribution],
        onClick: r.die ? null : () => set({ die: d.die }), label: 'Show die ' + d.die })), { num: [1, 2, 3, 4], stack: true })));
    body.append(card('Wheels cast by die vs by casting date', make('p', 'muted small note', 'Each count is used for its own view only.'),
      table(['Model', 'By die (matrix)', 'Matrix period', 'By casting date', 'Difference (date − die)', 'Note'],
        r.castComparison.map(c => ({ cells: [c.model, num(c.byDie), c.byDiePeriod, num(c.byDate), signed(c.difference), c.note] })), { num: [1, 3, 4], stack: true })));
    const rec = r.reconciliation;
    body.append(card('Tracker reconciliation · Consolidate vs daily sheets',
      make('p', 'small', `${fmt(rec.keysCompared)} model + die + casting-date keys compared; ${fmt(rec.keysMatched)} agree.` + (rec.dieTotalsBalancedButDatesDiffer.length ? ' ' + rec.dieTotalsBalancedButDatesDiffer.join('; ') + '.' : '')),
      table(['Model', 'Die', 'Casting date', 'Consolidate', 'Daily sheets', 'Difference (daily − consolidate)'],
        rec.mismatches.map(m => ({ cells: [m.model, m.die, dd(m.castingDate), fmt(m.consolidate), fmt(m.daily), signed(m.difference)] })), { num: [3, 4, 5], empty: 'Every key agrees.', stack: true }),
      ...rec.suppressed.map(s => make('p', 'warning small', `${s.model} die ${s.die} (${s.dates.map(dd).join(', ')}): ${s.reason}`))));
    body.append(card('Casting dates (table)', table(['Casting date', 'Status', r.die ? 'Wheels cast (all dies)' : 'Wheels cast', r.die ? `Known failures (die ${r.die})` : 'Known failures', 'Per 100 cast'],
      cd.map(d => ({ cells: [dd(d.date), LEAK_LABEL[d.status], num(d.cast), fmt(d.failures), p100(d.per100)] })), { num: [2, 3, 4], stack: true })));
    if (focus) h1.focus();
  }

  // =====================================================================================================================
  // Daily reconciliation
  // =====================================================================================================================
  const STATUS_TONE = { 'Matched': 'ok', 'Differs': 'bad', 'No casting': 'neutral' };
  // Fable re-check: badges stay short (the full status is their tooltip and the explanation says why).
  const SHORT_STATUS = { 'No independent comparison available': 'Not compared', 'Rejection data missing': 'Data missing', 'Missing production count': 'No count', 'Awaiting register': 'Awaiting', 'Not confirmed': 'Unconfirmed 0' };
  async function showRecon(p, mine, focus) {
    const { body, h1 } = frame('recon', p);
    const q = new URLSearchParams(); if (validDay(p.get('date'))) q.set('date', p.get('date')); if (p.get('shift')) q.set('shiftCode', p.get('shift'));
    let r; try { r = await api('/api/analysis/reconciliation?' + q); } catch (e) { if (mine === seq) failed(body, e, 'recon'); return; }
    if (mine !== seq) return;
    try { if (!calendar) calendar = await api('/api/reports/calendar'); } catch { /* shifts unavailable: the select keeps "All shifts" */ }
    if (mine !== seq) return;
    const h = r.header, state = { date: r.date, shift: r.shift || '' };
    const set = (patch, o) => go('recon', { ...state, ...patch }, o);
    body.replaceChildren(sourceBlock(h));
    const nav = make('div', 'daynav');
    const prev = btn('‹ Previous day', 'link-dark', () => set({ date: addDays(r.date, -1), open: '' })); prev.disabled = r.date <= h.periodFrom; nav.append(prev);
    if (r.date < h.periodTo) nav.append(btn('Next day ›', 'link-dark', () => set({ date: addDays(r.date, 1), open: '' })));
    body.append(filters([
      { name: 'date', label: 'Production date', type: 'date', value: r.date, min: h.periodFrom, max: h.periodTo },
      { name: 'shift', label: 'Shift', type: 'select', value: state.shift, options: [['', 'All shifts'], ...((calendar && calendar.shifts) || []).map(s => [s.shiftCode, s.shiftName])] },
    ], v => set({ ...v, open: '' }), nav));

    // Month strip first (graph), then the day's table.
    const per = r.period;
    const strip = columns(per.days.map(d => ({ key: d.date, label: dnum(d.date), selected: d.date === r.date,
      tone: d.tone, total: d.displayRate ?? 0, segments: d.displayRate === null || d.status === 'NoCasting' ? [] : [{ value: d.displayRate, tone: d.tone }],
      mark: d.status === 'NoCasting' ? '0%' : d.status === 'AwaitingRegister' ? '…' : d.status === 'MissingProductionCount' || d.status === 'MissingRejectionData' || d.status === 'UnconfirmedZero' ? '?' : null,
      title: `${ddd(d.date)}: ${d.label}` + (d.status === 'Normal' ? `, ${pct(d.displayRate, 2)} (${fmt(d.rejects)} ÷ ${fmt(d.gdcProduction)})` : d.status === 'NoCasting' ? `, plant display 0%; ${fmt(d.rejects)} rejects count in the month` : d.status === 'MissingProductionCount' ? `, ${fmt(d.rejects)} rejects not in the rate` : d.status === 'MissingRejectionData' ? ': not in the month rate until its rejects are recorded' : ''),
      onClick: () => set({ date: d.date, open: '' }) })),
      { label: 'Overall rejection by production day', ref: 0.05, refLabel: '5% target', axis: v => pct(v, 1), legend: [['good', 'At or below 5%'], ['over', 'Above 5%'], ['neutral', 'No casting (0% display, neutral)'], ['missing', 'Awaiting register (…) / missing count or data (?)']] });
    body.append(tiles([
      // R128 (L15): the same words as on the loss card: this is not the plant figure, which counts every reject over all casting production
      { label: `${r.header.calculation === 'stage-wise-1' ? 'On days with recorded production' : 'Overall'}, ${dd(per.from)} – ${dd(per.to)}`, value: pct(per.overallRate, 2), note: `(CR ${fmt(per.castingRejects)} + MR ${fmt(per.machiningRejects)} + CRAM ${fmt(per.cram)}) ÷ GDC ${fmt(per.gdcProduction)}`, hero: true },
      { label: 'No-casting days', value: fmt(per.noCastingDays), note: `${plural(per.noCastingRejects, 'rejected wheel')} included in the period rate` },
      { label: 'Left out of the rate', value: plural(per.missingCountDays.length + per.missingRejectionDays.length + (per.unconfirmedZeroDays || []).length, 'day'),
        note: [per.missingCountDays.length ? `no GDC count: ${per.missingCountDays.map(dd).join(', ')}` : '',
               per.missingRejectionDays.length ? `data missing: ${per.missingRejectionDays.map(dd).join(', ')}` : '',
               (per.unconfirmedZeroDays || []).length ? `0 cast, unconfirmed: ${per.unconfirmedZeroDays.map(dd).join(', ')}` : ''].filter(Boolean).join(' · ') || 'none' },
      { label: 'Awaiting register', value: plural(per.awaitingRegister.length, 'day'), note: per.awaitingRegister.length ? per.awaitingRegister.map(dd).join(', ') : 'none' },
    ]));
    const rates = make('details'); rates.append(make('summary', null, 'Show daily rates as a table'));
    rates.append(table(['Day', 'Status', 'Rejects', 'GDC production', 'Overall (day)'], per.days.map(d => ({ key: 'day:' + d.date, cells: [dd(d.date), d.label, d.status === 'AwaitingRegister' ? '–' : fmt(d.rejects), d.gdcProduction === null ? '–' : fmt(d.gdcProduction),
      d.status === 'NoCasting' ? 'No casting (0% display)' : d.displayRate === null ? '–' : pct(d.displayRate, 2)], onClick: () => set({ date: d.date, open: '' }), label: 'Reconcile ' + dd(d.date) })), { num: [2, 3, 4], limit: 0 }));
    body.append(card('Overall rejection by production day', strip, make('p', 'muted small note', 'Grey 0% = no casting (not a day on target).'), rates));

    const dayBox = card(`${ddd(r.date)} · ${r.dayLabel}`);
    dayBox.classList.add('day-' + r.dayStatus);
    dayBox.append(make('p', 'muted small note', r.shiftNote));
    const open = p.get('open');
    // Design pass: the sources sit under the explanation (one readable column instead of two narrow ones).
    dayBox.append(table(['Measure', 'Register', 'Calculated', 'Difference (calc − reg.)', 'Status', 'Rows', 'Explanation and sources'], r.rows.map(x => {
      const v = y => y === null || y === undefined ? '–' : x.isRate ? pct(Number(y), 2) : fmt(y);
      const dif = x.difference === null ? '–' : x.isRate ? (x.difference > 0 ? '+' : '') + (Number(x.difference) * 100).toFixed(2) + ' pts' : signed(Number(x.difference));
      return { cls: x.status === 'Differs' ? 'differs' : '', cells: [x.measure, v(x.register), v(x.calculated), dif,
        { node: Object.assign(pill(SHORT_STATUS[x.status] || x.status, STATUS_TONE[x.status] || 'missing'), { title: x.status }) },
        x.contributors.length ? { node: keyed(btn(`View ${plural(x.contributors.length, 'row')}`, 'rowsbtn', ev => { ev.stopPropagation(); set({ open: x.key }); }), 'rows:' + x.key) } : '–',
        { node: node('span', 'expl', x.explanation || '–', node('span', 'srcline', `Register: ${x.registerSource.replace(/^Register: /, '')} · Calculated: ${x.calculatedSource}`)) }],
        onClick: x.contributors.length ? () => set({ open: x.key }) : null, label: x.contributors.length ? `Show the ${x.contributors.length} rows behind ${x.measure}` : null };
    }).map((row, i) => ({ ...row, key: r.rows[i].key })), { num: [1, 2, 3], cls: 'recon', stack: true, limit: 0 }));
    body.append(dayBox);
    const sel = r.rows.find(x => x.key === open);
    if (sel) {
      const box = card(`Rows behind “${sel.measure}” · ${ddd(r.date)}`);
      box.classList.add('drill');
      box.append(make('p', 'small', `Register ${sel.register ?? '–'} (${sel.registerSource}); calculated ${sel.calculated ?? '–'} from ${sel.calculatedSource}. ${sel.explanation}`));
      box.append(table(['Sheet', 'Date', 'Model', 'Item', 'Quantity'], sel.contributors.map(c => ({ cells: [c.sheet, dd(c.date), c.model || '—', c.item, fmt(c.quantity)] })), { num: [4], stack: true }));
      box.append(make('p', 'small', `Total ${fmt(sel.contributors.reduce((a, c) => a + c.quantity, 0))}.`));
      // Fable check: returns to the same day without leaving the app (a shared link with &open= has no history to go back to).
      const back = btn('Back to all measures', 'primary', () => { places.set(hashFor('recon', { ...state }), { y: null, key: 'rows:' + sel.key }); go('recon', { ...state, open: '' }, { replace: true, focus: false }); });
      box.append(back);
      body.insertBefore(box, dayBox.nextSibling);
      // Fable re-check N3: focus goes to the drill's heading (its top), not to the button at its bottom.
      const h2 = box.querySelector('h2'); h2.tabIndex = -1; h2.focus({ preventScroll: true }); box.scrollIntoView({ block: 'start' });
    }
    // Live app records for the same date and shift: machine-shift coverage (decision 13). Shift detail exists only here.
    const live = card('Live app records · ' + ddd(r.date) + (r.shift ? ', shift ' + r.shift : ', all shifts'));
    live.append(make('p', 'muted small note', 'App entries and uploaded counts, by machine and shift. A confirmed 0 and a missing count are kept apart.'));
    body.append(live);
    const lq = new URLSearchParams({ fromDate: r.date, toDate: r.date }); if (r.shift) lq.set('shiftCode', r.shift);
    api('/api/reports/totals?' + lq).then(t => {
      if (mine !== seq) return;
      const row = (name, q, rate) => ({ cells: [name, fmt(q), rate ? fmt(rate.rejectedWithProduction) : '–', rate ? fmt(rate.rejectedOnZeroCount || 0) : '–', rate ? fmt(rate.rejectedWithoutCount) : fmt(q),
        rate ? `${fmt(rate.countSlots)} / ${fmt(rate.expectedSlots)}` : '–', rate && rate.rate !== null ? pct(rate.rate, 2) : rate && rate.countRows && !rate.produced ? 'No production' : '–'] });
      if (!t.total.quantity) { live.append(make('p', 'muted', 'No rejections were entered in the app for this day' + (r.shift ? ' and shift' : '') + ' (live shared-handset capture is on hold).')); return; }
      live.append(table(['Shop', 'Rejected', 'On shifts with production', 'On confirmed-zero shifts', 'Left out (no count)', 'Counts received', 'Rate'],
        [...t.shops.map(s => row(s.shopName, s.quantity, s.rate)), row('All shops', t.total.quantity, t.total.rate)], { num: [1, 2, 3, 4, 5, 6], empty: 'No live records for this day.', stack: true }));
    }).catch(e => { if (mine === seq) live.append(make('p', 'error', e.message)); });
    if (focus && !sel) h1.focus();
  }

  // =====================================================================================================================
  // Rework workload
  // =====================================================================================================================
  async function showRework(p, mine, focus) {
    const { body, h1 } = frame('rework', p);
    const q = new URLSearchParams(); if (p.get('from')) q.set('fromDate', p.get('from')); if (p.get('to')) q.set('toDate', p.get('to')); if (p.get('cause')) q.set('cause', p.get('cause'));
    let r; try { r = await api('/api/analysis/rework?' + q); } catch (e) { if (mine === seq) failed(body, e, 'rework'); return; }
    if (mine !== seq) return;
    const h = r.header, state = { from: h.from, to: h.to, cause: r.cause || '' };
    const set = patch => go('rework', { ...state, ...patch });
    body.replaceChildren(sourceBlock(h));
    body.append(filters([
      { name: 'from', label: 'From', type: 'date', value: h.from, min: h.periodFrom, max: h.periodTo },
      { name: 'to', label: 'To', type: 'date', value: h.to, min: h.periodFrom, max: h.periodTo },
      { name: 'cause', label: 'Cause', type: 'select', value: state.cause, auto: true, options: [['', 'All causes'], ...r.allCauses.map(c => [c, c])] },
    ], v => set(v)));
    if (r.cause) body.append(node('div', 'chips', chip('Cause: ' + r.cause, () => set({ cause: '' }))));
    body.append(tiles([
      { label: r.cause ? `Rework operations · ${r.cause}` : 'Rework operations', value: fmt(r.totalOperations), hero: true, note: 'a wheel at welding and runout counts as two operations' },
      { label: 'Top cause', value: r.causes[0] ? r.causes[0].cause : '–', note: r.causes[0] ? `${fmt(r.causes[0].operations)} operations · ${pct(r.causes[0].share)} of all` : '' },
      { label: 'Without a model', value: fmt(r.operationsWithoutModel), note: 'operations whose sheet row names no model' },
      { label: 'Per 100 machining pieces', value: r.operationsPer100 === null ? '–' : r.operationsPer100.toFixed(2),
        note: r.totalOperations === 0 && r.machiningPiecesSource.startsWith('No rework') ? 'no rework records in these dates' : r.machiningPieces === null ? 'no machining count'
          : `${fmt(r.operationsInRate)} ÷ ${fmt(r.machiningPieces)} × 100` + ((m => m ? `, ${m[1]}` : '')(/, ([^,]+–[^,]+)$/.exec(r.machiningPiecesSource))) + (r.operationsExcluded ? ` · ${fmt(r.operationsExcluded)} left out (no count)` : ''),
        title: r.machiningPiecesSource },
    ]));
    const tones = ['s1', 's2', 's3', 's4', 's5'];
    const toneOf = c => tones[Math.max(0, r.causes.findIndex(x => x.cause === c)) % tones.length];
    body.append(card('Causes · operations', hbars(r.causes.map(c => ({ label: c.cause, value: c.operations, text: `${fmt(c.operations)} · ${pct(c.share)}`, tone: toneOf(c.cause),
      title: `${c.cause}: ${fmt(c.operations)} operations (${pct(c.share)} of all rework operations)`, onClick: () => set({ cause: r.cause === c.cause ? '' : c.cause }) })))));
    body.append(card('Operations by date', columns(r.byDate.map(d => ({ key: d.date, label: dnum(d.date), total: d.operations,
      segments: Object.entries(d.byCause).map(([c, v]) => ({ value: v, tone: toneOf(c) })),
      title: `${ddd(d.date)}: ${fmt(d.operations)} operations (${Object.entries(d.byCause).map(([c, v]) => `${c} ${v}`).join(', ')})` })),
      { label: 'Rework operations by date', legend: r.causes.map(c => [toneOf(c.cause), c.cause]) })));
    body.append(card('Measures that need more fields', table(['Measure', 'Available', 'Value', 'What it needs / how it is computed'],
      r.measures.map(m => ({ cells: [m.name, m.available ? 'Yes' : 'Not yet', m.available ? (m.name === 'Recovery yield' ? pct(m.value) : fmt(Math.round(m.value * 10) / 10)) : '–', m.detail] })), { num: [2], stack: true })));
    // Fable check (r3): the two short tables sit side by side on wide screens (no stranded narrow tables).
    const pair = make('div', 'pair'); pair.append(card('By model', table(['Model', 'Operations'], [...r.byModel.map(m => ({ cells: [m.model, fmt(m.operations)] })),
      ...(r.operationsWithoutModel ? [{ cells: ['Model not recorded', fmt(r.operationsWithoutModel)] }] : [])], { num: [1] })));
    pair.append(card('Causes (table)', table(['Cause', 'Operations', 'Share'], r.causes.map(c => ({ cells: [c.cause, fmt(c.operations), pct(c.share)] })), { num: [1, 2] })));
    body.append(pair);
    if (focus) h1.focus();
  }

  // =====================================================================================================================
  // Casting WIP & late detection
  // =====================================================================================================================
  async function showWip(p, mine, focus) {
    const { body, h1 } = frame('wip', p);
    const q = new URLSearchParams(); if (p.get('from')) q.set('fromDate', p.get('from')); if (p.get('to')) q.set('toDate', p.get('to')); if (p.get('model')) q.set('model', p.get('model'));
    let r; try { r = await api('/api/analysis/wip?' + q); } catch (e) { if (mine === seq) failed(body, e, 'wip'); return; }
    if (mine !== seq) return;
    const h = r.header, state = { from: h.from, to: h.to, model: p.get('model') || '' };
    const set = patch => go('wip', { ...state, ...patch });
    const models = r.availableModels;   // Fable check: every model of the dataset, not only those in the filtered view
    body.replaceChildren(sourceBlock(h));
    body.append(filters([
      { name: 'from', label: 'From', type: 'date', value: h.from, min: h.periodFrom, max: h.periodTo },
      { name: 'to', label: 'To', type: 'date', value: h.to, min: h.periodFrom, max: h.periodTo },
      { name: 'model', label: 'Model', type: 'select', value: state.model, auto: true, options: [['', 'All models'], ...models.map(m => [m, m])] },
    ], v => set(v)));
    // Graphs first: closing stock and late detection.
    const stockCard = card('Cast-wheel stock awaiting machining');
    if (!r.stockAvailable) stockCard.append(make('p', 'warning', r.stockNote + ' Upload the Casting WIP sheet (opening, cast, transferred to machining, adjustments, closing, by model and day) to unlock this view.'));
    else if (!r.stock.length) stockCard.append(make('p', 'muted', r.stockNote + ' ' + (h.notes.find(n => n.startsWith('No casting-WIP records in the selected dates')) || '')));
    else {
      const byModel = {}; for (const s of r.stock) (byModel[s.model] ||= []).push(s);
      for (const [m, rows] of Object.entries(byModel)) {
        stockCard.append(make('h3', 'sub', m));
        stockCard.append(columns(rows.map(s => ({ key: s.date, label: dnum(s.date), total: s.closingReported ?? 0,
          segments: s.closingReported == null ? [] : [{ value: s.closingReported, tone: s.unexplained ? 'warn' : s.adjustmentAssumed ? 'prov' : 's1' }],
          mark: s.closingReported == null ? '?' : s.closingReported === 0 ? (s.unexplained ? '0 !' : '0') : [s.cast === 0 ? 'NC' : '', s.unexplained ? '!' : '', s.adjustmentAssumed ? '*' : ''].join('') || null,
          title: `${ddd(s.date)} ${m}: opening ${num(s.opening)} + cast ${num(s.cast)} − transferred ${num(s.transferred)} + adjustments ${num(s.adjustments)} = calculated ${num(s.closingCalculated)}; ${s.closingReported == null ? 'physical count missing' : 'reported closing ' + num(s.closingReported)}. ${s.note}` })),
          { label: 'Reported closing stock, ' + m, height: 100, legend: [['s1', 'Reported closing'], ['missing', '? Count missing · 0 physical zero'], ['warn', 'Unexplained difference (!)'], ['prov', 'Adjustment not recorded, 0 assumed (*)']] }));
      }
      stockCard.append(make('p', 'muted small note', r.stockNote + ' NC = no casting.'));
    }
    body.append(stockCard);
    const lateCard = card('Late detection · rejects found at PT and final');
    if (!r.lateAvailable) lateCard.append(make('p', 'warning', r.lateNote + ' Upload the PT and Final stage sheets to unlock this view.'));
    else {
      const byDate = {}; for (const l of r.late) { const x = (byDate[l.date] ||= { PT: 0, FINAL: 0 }); x[l.stage] += l.quantity; }
      lateCard.append(columns(Object.entries(byDate).map(([d, x]) => ({ key: d, label: dnum(d), total: x.PT + x.FINAL, segments: [{ value: x.PT, tone: 's2' }, { value: x.FINAL, tone: 's3' }],
        title: `${ddd(d)}: ${fmt(x.PT)} found at PT, ${fmt(x.FINAL)} at final` })), { label: 'Rejects found at PT and final by detection date', legend: [['s2', 'PT'], ['s3', 'Final']] }));
      lateCard.append(make('p', 'muted small note', r.lateNote + ' Linked to a batch only by lot, heat or wheel id.'));
    }
    body.append(lateCard);
    if (r.stockAvailable) body.append(card('Stock movement (table)', table(['Date', 'Model', 'Opening', 'Cast', 'Transferred', 'Adjustments', 'Calculated closing', 'Reported closing', 'Unexplained', 'Status', 'Note'],
      r.stock.map(s => ({ cls: s.unexplained ? 'differs' : '', cells: [dd(s.date), s.model, num(s.opening), num(s.cast), num(s.transferred), s.adjustmentAssumed ? 'not recorded' : num(s.adjustments),
        num(s.closingCalculated) + (s.adjustmentAssumed ? ' *' : ''), num(s.closingReported), signed(s.unexplained), s.status + (s.adjustmentAssumed ? ' · adjustment assumed 0' : ''), s.note] })),
      { num: [2, 3, 4, 5, 6, 7, 8], cls: 'dense', stack: true })));
    if (r.lateAvailable) body.append(card('Late detection (table)', table(['Detection date', 'Model', 'Found at', 'Defect', 'Quantity', 'Casting batch'],
      r.late.map(l => ({ cells: [dd(l.date), l.model || 'Model not recorded', l.stage === 'PT' ? 'PT' : 'Final', l.defect, fmt(l.quantity), l.link] })), { num: [4], cls: 'dense', stack: true })));
    if (focus) h1.focus();
  }

  // =====================================================================================================================
  // Overview: Casting loss breakdown. R127: setting is a part of CR only in datasets on the earlier workbook basis.
  // =====================================================================================================================
  let lossSeq = 0, lossDay = null, lastOverview = null, lossFocus = null;
  async function renderLoss(detail) {
    lastOverview = detail;
    const mine = ++lossSeq, { sel, report } = detail;
    const bodyEl = el('lossBody');
    let c;
    try { c = await api(`/api/analysis/casting-loss?fromDate=${sel.from}&toDate=${sel.to}`); }
    catch (e) {
      if (mine !== lossSeq) return;
      text(el('lossEq'), '');
      bodyEl.replaceChildren(make('p', 'muted small', e.message.includes('No analysis dataset') ? 'No analysis dataset is published yet: the breakdown needs the register and GDC Stage sheets.' + (session.role === 'Administrator' ? ' Publish one under “Analysis data” below.' : '') : e.message));
      return;
    }
    if (mine !== lossSeq) return;
    const h = c.header;
    const days = c.days;
    const stageWise = h.calculation === 'stage-wise-1';
    const partsKnown = d => [d.warmUp, d.castingDefects, ...(stageWise ? [] : [d.setting])].every(Number.isFinite);
    const partsTotal = d => d.warmUp + d.castingDefects + (stageWise ? 0 : d.setting);
    const reconciled = d => partsKnown(d) && partsTotal(d) === d.cr;
    const dailyBreakdown = d => {
      if (d.cr == null) return 'Casting rejects not recorded';
      if (!partsKnown(d)) return `${fmt(d.cr)} casting rejects · breakdown unavailable`;
      if (!reconciled(d)) return `CR ${fmt(d.cr)} · components total ${fmt(partsTotal(d))} · difference ${signed(d.cr - partsTotal(d))}`;
      return `Warm-up ${fmt(d.warmUp)} + casting defects ${fmt(d.castingDefects)}${stageWise ? '' : ` + machine setting ${fmt(d.setting)}`} = CR ${fmt(d.cr)}`;
    };
    const missingCr = days.filter(d => d.cr == null).length;
    const unsplit = days.filter(d => d.cr != null && !partsKnown(d)).length;
    const conflicts = days.filter(d => partsKnown(d) && d.cr != null && !reconciled(d));
    let headline;
    if (days.length === 1) headline = dailyBreakdown(days[0]);
    else if (!days.length) headline = 'No register days in this range';   // R128 (L16)
    else if (missingCr === days.length) headline = 'Casting rejects not recorded';
    else if (!missingCr && !unsplit && !conflicts.length) headline = dailyBreakdown(c);
    else headline = [`${fmt(c.cr)} recorded casting rejects`,
      unsplit && `breakdown unavailable on ${plural(unsplit, 'day')}`,
      conflicts.length && `components differ on ${plural(conflicts.length, 'day')} (net difference ${signed(c.unresolvedAdjustment)})`,
      missingCr && `CR missing on ${plural(missingCr, 'day')}`].filter(Boolean).join(' · ');
    text(el('lossEq'), headline);
    const box = make('div');
    const outside = sel.from < h.periodFrom || sel.to > h.periodTo;
    box.append(node('p', 'small', node('b', null, 'Source: '), `${h.source}, ${dd(h.from)} – ${dd(h.to)} (data through ${dd(h.dataThrough)}, revision ${h.revision.slice(0, 8)})`
      + (outside ? `. The Overview range extends beyond the dataset, which covers ${dd(h.periodFrom)} – ${dd(h.periodTo)}.` : '.')));
    // Astra, PR #14 (minimal text): two figures, each with its own divisor; every day left out is named once.
    const out = [...new Set([...c.missingCountDays, ...c.missingRejectionDays, ...(c.missingCrDays || []), ...(c.unconfirmedZeroDays || [])])].sort();
    // R127: the plant figure counts every reject over all casting production, as the management report. The rate of the days with a count stands apart.
    // R128 (L16): without a register day there is nothing to rate and no day to name. "Every day has a casting count" would be untrue.
    if (!days.length) box.append(make('p', 'small', 'The register has no day in this range, so there is no casting loss and no rate to show.'));
    else if (stageWise) box.append(make('p', 'small', (c.plantRate == null ? `Plant rejection: ${fmt(c.plantRejects)} wheels, no rate because the casting count is not complete. `
      : `Plant rejection ${pct(c.plantRate, 2)} = ${fmt(c.plantRejects)} ÷ ${fmt(c.plantProduction)} cast (target 5%) · Consolidated CR ${pct(c.plantCrRate, 2)} = ${fmt(c.cr)} ÷ ${fmt(c.plantProduction)}. `)
      + (c.missingCountDays.length ? `Rejects of days without a casting count are included: ${c.missingCountDays.map(dd).join(', ')}.` : 'Every day has a casting count.')));
    if (days.length) box.append(make('p', 'small', `${stageWise ? 'On days with recorded production:' : 'Overall, earlier workbook basis,'} ${pct(c.overallRate, 2)} = ${fmt(c.overallRejectsInRate)} ÷ ${fmt(c.overallGdcInRate)} cast (target 5%, incl. warm-up${stageWise && c.postOps ? ` and ${fmt(c.postOps)} from Post Operations` : ''}) · CR ${pct(c.crRate, 2)} = ${fmt(c.crInRate)} ÷ ${fmt(c.crGdcInRate)}`
      + (out.length ? ` · left out: ${out.map(dd).join(', ')}` : '') + ` · ${plural(c.daysOverWarmUpTarget, 'day')} over ${c.warmUpTarget} warm-up shots.`));
    for (const m of h.missing) box.append(make('p', 'warning small', m));
    const gdc = report && report.shops.find(s => s.shopCode === 'GDC');
    if (gdc) {
      const live = make('p', 'small');
      live.append(document.createTextNode(`Live app, GDC (CR) row: ${fmt(gdc.quantity)} rejected` + (gdc.settingMovedIn ? ` incl. ${fmt(gdc.settingMovedIn)} machine setting booked on machining machines` : '')
        + (gdc.rate && gdc.rate.rate !== null ? ` · ${fmt(gdc.rate.rejectedInRate ?? gdc.rate.rejectedWithProduction)} ÷ ${fmt(gdc.rate.produced)} = ${pct(gdc.rate.rate, 2)}` : '') + '. Warm-up is not recorded in the app. '));
      if (String(sel.shop) !== String(gdc.shopId)) live.append(btn('Open GDC', 'link-dark', () => { el('shop').value = String(gdc.shopId); el('filters').requestSubmit(); }));
      box.append(live);
    }
    box.append(columns(days.map(d => ({ key: d.date, label: dnum(d.date), selected: d.date === lossDay,
      total: d.cr ?? 0,
      segments: reconciled(d) ? [{ value: d.warmUp, tone: d.overWarmUpTarget ? 's4' : 's1' }, { value: d.castingDefects, tone: 's2' }, ...(stageWise ? [] : [{ value: d.setting, tone: 's3' }])] : d.cr !== null ? [{ value: d.cr, tone: 'none' }] : [],
      mark: d.noCasting ? 'NC' : d.rule === 'Unresolved' ? '!' : d.cr === null ? '?' : null,
      title: `${ddd(d.date)}: ${dailyBreakdown(d)} · register CR ${num(d.crRegister)}`
        + (d.warmUpShare == null ? '' : ` · warm-up ${pct(d.warmUpShare, 2)} of ${fmt(d.gdcProduction)} cast`),
      onClick: () => { lossDay = lossDay === d.date ? null : d.date; lossFocus = 'col:' + d.date; renderLoss(lastOverview); } })),
      { label: 'Casting loss by day', legend: [['s1', 'Warm-up'], ['s4', 'Warm-up over 60'], ['s2', 'Casting defects'], ...(stageWise ? [] : [['s3', 'Setting']]), ['none', 'CR total only'], ['neutral', 'NC no casting · ! unresolved · ? not recorded']] }));
    const pick = days.find(d => d.date === lossDay);
    if (pick) {
      const d = make('div', 'drill small');
      d.append(make('p', null, `${ddd(pick.date)}: ${dailyBreakdown(pick)}` + (pick.warmUpShare == null ? '' : `. Warm-up ${pct(pick.warmUpShare, 2)} of ${fmt(pick.gdcProduction)} cast.`)));
      const a = make('a', 'link-dark', 'Open Daily Reconciliation for this day'); a.href = hashFor('recon', { date: pick.date }); d.append(a);
      box.append(d);
      requestAnimationFrame(() => d.scrollIntoView({ block: 'nearest' }));   // Fable re-check N2: the day's breakdown is brought into view
    }
    // Fable check: graphs on top, tables below: the day table opens on request, like the Overview's other "Show as table".
    const tableBox = make('details'); tableBox.append(make('summary', null, 'Show as table')); tableBox.open = false;
    tableBox.append(table(['Day', 'GDC cast', 'Warm-up', 'Warm-up % of day', 'Casting defects', ...(stageWise ? [] : ['Setting']), 'CR', 'Register CR', 'Rule'], days.map(d => ({
      cls: d.rule === 'Unresolved' ? 'differs' : '', cells: [dd(d.date), d.noCasting ? 'No casting' : num(d.gdcProduction), num(d.warmUp) + (d.overWarmUpTarget ? ' ▲' : ''), d.warmUpShare === null ? '–' : pct(d.warmUpShare, 2),
        num(d.castingDefects), ...(stageWise ? [] : [num(d.setting)]), num(d.cr), num(d.crRegister), { SettingAdded: 'Setting added', AlreadyIncluded: 'Already included', Unresolved: dailyBreakdown(d), Matches: 'Matches', NoRegister: 'No register CR', RegisterTotal: 'Breakdown unavailable', Missing: 'Not recorded' }[d.rule]],
      onClick: () => { lossDay = d.date; lossFocus = 'row:' + dd(d.date); renderLoss(lastOverview); }, label: 'Show the breakdown of ' + dd(d.date),
    })), { num: stageWise ? [1, 2, 3, 4, 5, 6] : [1, 2, 3, 4, 5, 6, 7], cls: 'dense', stack: true, limit: 0 }));
    box.append(tableBox);
    box.append(make('p', 'muted small note', h.notes.join(' ')));
    bodyEl.replaceChildren(box);
    // Fable check: after tapping a day, keyboard focus stays on what was tapped (the card is rebuilt).
    if (lossFocus) { const n = [...bodyEl.querySelectorAll('[data-key]')].find(x => x.dataset.key === lossFocus); lossFocus = null; if (n) n.focus({ preventScroll: true }); }
  }
  document.addEventListener('qr:overview', ev => { if (session) renderLoss(ev.detail); });

  // =====================================================================================================================
  // Administrators: publish a dataset (validated whole; current version kept on any problem)
  // =====================================================================================================================
  // Astra, PR #13: each check is bound to the file chosen when it started (a selection number and the File itself). A check that
  // finishes after another file was chosen is discarded; Publish names the checked file and refuses if the picker now holds another.
  let checked = null, selection = 0;
  async function wirePublish() {
    el('anaCard').hidden = false;
    let statusRead = 0;
    const showCurrent = async () => {
      const read = ++statusRead, status = el('anaCurrent');
      text(status, 'Checking publication status…');
      try {
        const i = await api('/api/analysis/dataset');
        if (read === statusRead) text(status, `Visible now: ${i.source}, ${i.periodFrom} to ${i.periodTo}, data through ${i.dataThrough}, revision ${i.revision.slice(0, 8)}.`);
      } catch (e) {
        if (read !== statusRead) return;
        if (e.status === 404 && e.code === 'no_analysis_dataset') text(status, 'No dataset published yet.');
        else status.replaceChildren('Publication status unavailable. ', btn('Retry', 'stepbtn', showCurrent));
      }
    };
    await showCurrent();
    const out = el('anaResult'), apply = el('anaApply');
    const reset = () => { checked = null; apply.disabled = true; apply.textContent = 'Publish dataset'; out.replaceChildren(); el('anaPeriodBox').hidden = true; };
    el('anaFile').addEventListener('change', () => { selection++; reset(); });
    el('anaCheck').addEventListener('click', async () => {
      const mine = ++selection; reset();
      const f = el('anaFile').files[0]; if (!f) { out.append(make('p', 'error', 'Choose a JSON file first.')); return; }
      out.append(make('p', 'muted small', `Checking ${f.name}…`));
      let bundle; try { bundle = JSON.parse(await f.text()); } catch { if (mine === selection) { out.replaceChildren(make('p', 'error', `${f.name} is not valid JSON.`)); } return; }
      if (mine !== selection) return;   // another file was chosen (or checked) while this one was read
      try {
        const r = await api('/api/admin/analysis-datasets', { method: 'POST', body: JSON.stringify({ bundle, dryRun: true }) });
        if (mine !== selection || el('anaFile').files[0] !== f) return;   // stale: the picker no longer holds this file
        out.replaceChildren();
        out.append(make('p', r.problems.length ? 'error' : 'ok-text', r.problems.length ? `${f.name}: ${plural(r.problems.length, 'problem')}; nothing can be published.` : `Checked ${f.name}: ${r.periodFrom} to ${r.periodTo}, data through ${r.dataThrough}.`));
        out.append(table(['Table', 'Rows'], Object.entries(r.tableRows).map(([k, v]) => ({ cells: [k, fmt(v)] })), { num: [1], limit: 0 }));
        if (r.problems.length) { const ul = make('ul', 'small'); for (const p of r.problems.slice(0, 50)) ul.append(make('li', null, `${p.table}${p.row ? ' row ' + p.row : ''}: ${p.message}`)); out.append(ul); return; }
        checked = { bundle, basedOn: r.currentRevision, file: f, name: f.name, seq: mine };
        const newPeriod = `${r.periodFrom}..${r.periodTo}`;
        if (r.currentPeriod && r.currentPeriod !== newPeriod) { el('anaPeriodBox').hidden = false; el('anaPeriodOk').checked = false; text(el('anaPeriodText'), `Replace the visible period ${r.currentPeriod} with ${newPeriod}.`); }
        apply.textContent = `Publish ${f.name}`; apply.disabled = false;
      } catch (e) { if (mine === selection) { out.replaceChildren(make('p', 'error', e.message)); } }
    });
    wireRegisterPublish(showCurrent);
    apply.addEventListener('click', async () => {
      if (!checked) return;
      if (checked.seq !== selection || el('anaFile').files[0] !== checked.file) { reset(); out.append(make('p', 'error', 'The chosen file changed after it was checked. Check it again before publishing.')); return; }
      const job = checked; apply.disabled = true;
      try {
        // Published as checked: the server re-reads the current version and refuses if another one was published meanwhile
        // (basedOnRevision) or the period changed without confirmation; it re-validates the whole file either way.
        const r = await api('/api/admin/analysis-datasets', { method: 'POST', body: JSON.stringify({ bundle: job.bundle, dryRun: false, basedOnRevision: job.basedOn, confirmPeriodChange: el('anaPeriodOk').checked }) });
        // Astra, PR #14: a late answer reports its own file, and resets the form only if no other file was chosen or checked since.
        const current = job.seq === selection;
        out.append(make('p', 'ok-text', r.published ? `Published ${job.name}: revision ${r.revision.slice(0, 8)}.` : `${job.name}: not published.`));
        if (current) { checked = null; apply.textContent = 'Publish dataset'; }
        await showCurrent(); if (lastOverview) renderLoss(lastOverview);
      } catch (e) {
        out.append(make('p', 'error', `${job.name}: ${e.message}`));
        if (job.seq === selection) { checked = null; apply.textContent = 'Publish dataset'; }
      }
    });
  }

  /** B3: the register month as the dataset. Check (dry run) and publish are bound to the month that was checked; the server
   *  rebuilds and re-validates the month on publish and refuses if another version was published meanwhile. */
  function wireRegisterPublish(showCurrent) {
    let job = null, seq = 0;
    const month = el('regMonth'), out = el('regResult'), apply = el('regApply');
    const now = new Date(); now.setUTCDate(1); now.setUTCMonth(now.getUTCMonth() - 1); month.value = now.toISOString().slice(0, 7);
    const reset = () => { job = null; apply.disabled = true; apply.textContent = 'Publish register month'; out.replaceChildren(); el('regPeriodBox').hidden = true; };
    month.addEventListener('change', () => { seq++; reset(); });
    el('regCheck').addEventListener('click', async () => {
      const mine = ++seq, m = month.value; reset();
      if (!/^\d{4}-\d{2}$/.test(m)) { out.append(make('p', 'error', 'Choose a month first.')); return; }
      out.append(make('p', 'muted small', `Checking the register for ${m}…`));
      try {
        const r = await api('/api/register/admin/analysis-dataset', { method: 'POST', body: JSON.stringify({ month: m, dryRun: true }) });
        if (mine !== seq || month.value !== m) return;
        out.replaceChildren(make('p', r.problems.length ? 'error' : 'ok-text', r.problems.length ? `Register ${m}: ${plural(r.problems.length, 'problem')}; nothing can be published.` : `Checked register ${m}: ${r.periodFrom} to ${r.periodTo}, complete days through ${r.dataThrough}.`));
        out.append(table(['Table', 'Rows'], Object.entries(r.tableRows).map(([k, v]) => ({ cells: [k, fmt(v)] })), { num: [1], limit: 0 }));
        if (r.problems.length) { const ul = make('ul', 'small'); for (const p of r.problems.slice(0, 50)) ul.append(make('li', null, `${p.table}${p.row ? ' row ' + p.row : ''}: ${p.message}`)); out.append(ul); return; }
        job = { month: m, basedOn: r.currentRevision, fingerprint: r.fingerprint, seq: mine };   // B5 (Astra H6): the checked bundle's fingerprint
        const newPeriod = `${r.periodFrom}..${r.periodTo}`;
        if (r.currentPeriod && r.currentPeriod !== newPeriod) { el('regPeriodBox').hidden = false; el('regPeriodOk').checked = false; text(el('regPeriodText'), `Replace the visible period ${r.currentPeriod} with ${newPeriod}.`); }
        apply.textContent = `Publish register ${m}`; apply.disabled = false;
      } catch (e) { if (mine === seq) out.replaceChildren(make('p', 'error', e.message)); }
    });
    apply.addEventListener('click', async () => {
      if (!job) return;
      if (job.seq !== seq || month.value !== job.month) { reset(); out.append(make('p', 'error', 'The month changed after it was checked. Check it again before publishing.')); return; }
      const j = job; apply.disabled = true;
      try {
        const r = await api('/api/register/admin/analysis-dataset', { method: 'POST', body: JSON.stringify({ month: j.month, dryRun: false, fingerprint: j.fingerprint, basedOnRevision: j.basedOn, confirmPeriodChange: el('regPeriodOk').checked }) });
        // the server publishes only the bundle that was checked: a register changed since then is refused (register_changed)
        out.append(make('p', r.published ? 'ok-text' : 'error', r.published ? `Published register ${j.month}: revision ${r.revision.slice(0, 8)}.` : `Register ${j.month}: not published.`));
        if (j.seq === seq) { job = null; apply.textContent = 'Publish register month'; }
        await showCurrent(); if (lastOverview) renderLoss(lastOverview);
      } catch (e) { out.append(make('p', 'error', `Register ${j.month}: ${e.message}`)); if (j.seq === seq) { job = null; apply.textContent = 'Publish register month'; } }
    });
  }

  // ---------- B4: the shop-floor register's screens, by register role (the API decides; this only hides what the role cannot open)
  // R82 (Sonnet check M3): Booking points, as the register offers it to these roles
  const REG_TABS = { QualityManager: ['review', 'handover', 'morning', 'period', 'rejsheets'], PlantQualityManager: ['review', 'handover', 'morning', 'period', 'rejsheets', 'sheets'], Management: ['morning', 'period', 'rejsheets', 'sheets'] };
  // R127: the register's cavity report of the month in view, for the roles that may open it
  let mayOpenCavities = false;
  function cavityReport(allowed) { mayOpenCavities = allowed; document.querySelectorAll('.cavityLink').forEach(n => { n.hidden = !allowed; }); }
  async function registerTabs() {
    const me = await api('/api/register/me');
    const show = REG_TABS[me && me.registerRole] || [];
    cavityReport(show.includes('sheets') && me.registerRole !== 'QualityManager');
    document.querySelectorAll('#tabs a[data-reg]').forEach(a => { a.hidden = !show.includes(a.dataset.reg); });
    el('regGroup').hidden = show.length === 0;
    tabEdges();
  }

  // ---------- start ----------
  document.addEventListener('DOMContentLoaded', () => {
    const s = QR.session(); if (!s || !s.token) return;
    session = s;
    el('tabs').hidden = false;
    el('tabs').addEventListener('scroll', tabEdges, { passive: true }); window.addEventListener('resize', tabEdges);
    // Minimal text on phones: a clamped note or tile sub-line opens on tap.
    const NOTE = '#analysis p.note, #lossCard p.note, #analysis .tile-delta, #lossCard .tile-delta, #analysis p.warning';
    const toggleNote = n => { n.classList.toggle('open'); n.setAttribute('aria-expanded', String(n.classList.contains('open'))); };
    document.addEventListener('click', e => { const n = e.target.closest && e.target.closest(NOTE); if (n && isPhone()) toggleNote(n); });
    document.addEventListener('keydown', e => { const n = e.target.closest && e.target.closest(NOTE); if (n && isPhone() && (e.key === 'Enter' || e.key === ' ')) { e.preventDefault(); toggleNote(n); } });
    // Fable check (r4): on phones a clamped note is focusable and says it expands.
    // Fable re-check (r4): only a note that is really cut off is marked (and focusable); a one-line note stays plain text.
    const markNotes = () => { for (const n of document.querySelectorAll(NOTE)) {
      const clamped = isPhone() && (n.classList.contains('open') || n.scrollHeight > n.clientHeight + 1);
      if (clamped && !n.hasAttribute('tabindex')) { n.tabIndex = 0; n.setAttribute('role', 'button'); n.setAttribute('aria-expanded', String(n.classList.contains('open'))); }
      else if (!clamped && n.hasAttribute('tabindex')) { n.removeAttribute('tabindex'); n.removeAttribute('role'); n.removeAttribute('aria-expanded'); }
    } };
    let markPending = false;
    new MutationObserver(() => { if (markPending) return; markPending = true; requestAnimationFrame(() => { markPending = false; markNotes(); }); }).observe(document.body, { childList: true, subtree: true });
    window.addEventListener('resize', markNotes);
    // Fable re-check (r4): crossing the phone width (rotation, resize) redraws the screen with the matching layout.
    window.matchMedia('(max-width: 600px)').addEventListener('change', () => { if (shownView !== null) { lastRouted = null; route(false); } });
    if (s.role === 'Administrator') wirePublish().catch(() => { /* the card shows its own errors on use */ });
    registerTabs().catch(() => { /* no register role, or the register is not reachable: the group stays hidden */ });
    route(false);
  });
})();
