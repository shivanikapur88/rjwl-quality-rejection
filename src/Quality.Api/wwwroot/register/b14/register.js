// Shop-floor register: the screens of the three roles (Operator, Quality Manager / plant QM, Management), for Android tablets,
// phones and desktops. The API decides every permission; this page only offers what the person's role can do. No external
// libraries; no inline script (strict content-security policy). Text from the server is always set as text, never as HTML.
'use strict';
(() => {
  // Gate a newly displayed choice from the first paint, including transitions
  // following an asynchronous save. Ignore the entire burst, not every other tap.
  const readMs=360, repeatMs=1250, radius=48;
  let lastPress, down, surface, visibleAt=0, timer;
  // An asynchronous response can spend most of a burst loading. Count
  // nearby protection from the first paint or the last contact, whichever is later.
  const protectedFrom=()=>Math.max(lastPress.released,surface?.isConnected?visibleAt:0);
  const near=(a,b)=>Math.hypot(a.x-b.x,a.y-b.y)<=radius;
  const route=b=>b?.closest('.guided137,#choose137,#newEntry137,#new-Rejection,#new-Rework');
  function clearGate(){
    clearTimeout(timer);
    if(surface){
      surface.removeAttribute('data-settling');
      for(const b of surface.querySelectorAll('[data-guard140]')){
        b.removeAttribute('aria-disabled');delete b.dataset.guard140;
      }
    }
  }
  function readiness(){
    clearGate();
    if(!lastPress?.guided||!surface?.isConnected)return;
    const now=performance.now(),reading=visibleAt+readMs-now,repeat=protectedFrom()+repeatMs-now;
    if(reading<=0&&repeat<=0){surface=null;return;}
    // Show the affected targets, without moving them or covering the form.
    surface.dataset.settling=reading>0?'reading':'nearby';
    for(const b of surface.querySelectorAll('button:not([aria-disabled])')){
      const rect=b.getBoundingClientRect();
      if(rect.width && (reading>0||near(lastPress,{x:rect.x+rect.width/2,y:rect.y+rect.height/2}))){
        b.dataset.guard140='';b.setAttribute('aria-disabled','true');
      }
    }
    if(Number.isFinite(visibleAt))timer=setTimeout(readiness,Math.max(1,Math.ceil(reading>0?reading:repeat)));
  }
  function newStep(root){
    clearGate();surface=root;visibleAt=Infinity;
    if(!lastPress?.guided){surface=null;return;}
    readiness();
    requestAnimationFrame(()=>{
      if(surface===root&&root.isConnected&&lastPress?.guided){
        visibleAt=performance.now();readiness();
      }
    });
  }
  function separateAction(){lastPress=down=null;clearGate();}
  document.addEventListener('pointerdown',e=>{
    if(e.isTrusted&&e.isPrimary)down={x:e.clientX,y:e.clientY,t:e.timeStamp,id:e.pointerId,button:e.target.closest('button'),
      guarded:!!e.target.closest('[data-guard140]')};
  },true);
  document.addEventListener('input',e=>{if(e.isTrusted&&e instanceof InputEvent)separateAction();},true);
  document.addEventListener('keydown',e=>{if(e.isTrusted&&!e.repeat)separateAction();},true);
  document.addEventListener('pointercancel',e=>{if(down?.id===e.pointerId)down=null;},true);
  document.addEventListener('click',e=>{
    if(!e.isTrusted)return;
    if(!e.detail){separateAction();return;}
    const point=down&&(e.pointerId===down.id||e.pointerId==null)?down:
      {x:e.clientX,y:e.clientY,t:e.timeStamp};
    down=null;
    const button=e.target.closest('button'), guided=!!route(button);
    if(!button)return; // a gap between buttons must not reset the sequence
    const nav=button.dataset.repeatNav,day=button.closest('.days137')&&button.getAttribute('aria-label');
    const wanted=lastPress&&((nav&&nav===lastPress.nav)||(day&&lastPress.day&&day!==lastPress.day));
    const now=performance.now();
    if((point.button&&point.button!==button&&guided)||
       (lastPress?.guided&&!wanted&&(
          // A delayed timer must not enable an answer while the button
          // still looks guarded. A long press retains its down-time state.
          point.guarded||(surface?.contains(button)&&point.t<visibleAt+readMs)||
          (point.t-protectedFrom()<=repeatMs&&near(point,lastPress))))){
      e.preventDefault();e.stopImmediatePropagation();
      lastPress={...lastPress,x:point.x,y:point.y,released:now};
      readiness();
      document.querySelector('.steps137[data-step="castingDate"] .shift138 button')?.focus({preventScroll:true});return;
    }
    clearGate();
    lastPress={x:point.x,y:point.y,nav,day,guided,released:now};
  },true);
  const SKEY = 'qr.register.session';
  const $ = id => document.getElementById(id);
  const tr = s => I18N.tr(s);
  // Astra R82 (thirteenth review) L2: an identifier put into a sentence (idText) and a sentence holding one (see setText)
  class Ident { constructor(s) { this.s = s; } toString() { return this.s; } }
  class Marked { constructor(parts) { this.parts = parts; } toString() { return this.parts.map(String).join(''); } }
  /** A sentence with values (I18N.T). Astra R82 (thirteenth review) L2: when a value is an identifier made with idText(), the result
   *  is a Marked text (pieces of the translated sentence and the identifiers themselves), never one string, so no character of the
   *  data (a private-use character included) is ever read as a mark. Without an identifier the result is the same string as before. */
  const T = (s, ...a) => {
    if (!a.some(x => x instanceof Ident || x instanceof Marked)) return I18N.T(s, ...a);
    const t = I18N.T(s, ...a.map((_, i) => '{' + i + '}'));   // the translated sentence with its places, our own text only
    const parts = [];
    t.split(/\{(\d+)\}/).forEach((x, j) => {
      if (!(j % 2)) { if (x) parts.push(x); return; }
      const v = a[Number(x)];
      if (v instanceof Marked) parts.push(...v.parts); else if (v instanceof Ident) parts.push(v); else parts.push(String(v ?? ''));
    });
    return new Marked(parts);
  };
  /** One/many sentence with a count: the template for 1, or the template for other counts. */
  const Tn = (n, one, many) => T(n === 1 ? one : many, fmtN(n));
  const S = { visit: 0, aborts: new Set(), session: null, ctx: null, cal: null, catalogue: {}, models: [], entries: [], outbox: [], view: '', q: null, list: [], durable: true, online: navigator.onLine };

  // ---------------------------------------------------------------- small helpers
  /** The owner's instruction (R82, tenth review round): headings are shown in Title Case in English. Only the display changes: the
   *  sentence-case text stays the translation key, and Hindi is shown as translated. A word that already has a capital or a digit
   *  (DPR, HOD, SYN-M1, S1) is kept as it is; short joining words stay lower case except at the start of the heading or of a part
   *  after ':', '·', '—', '→', '(' or '/'. Text inside a <code> element (an entry number) is never changed. */
  const MINOR_WORDS = new Set(['a', 'an', 'the', 'and', 'but', 'or', 'nor', 'as', 'at', 'by', 'for', 'from', 'in', 'into', 'of', 'off', 'on', 'onto', 'per', 'to', 'up', 'via', 'vs', 'with']);
  const PHRASAL = new Set(['in', 'on', 'up', 'off', 'over', 'out']);
  // Astra R82 (eleventh review) M3: the values that identify something (a wheel number, a machine code, an operation code, a booking
  // reference, a person) are kept exactly as supplied. Astra R82 (twelfth review) L2: only the value itself, where it was put in:
  // the heading marks it with idText() when it is made, and it becomes a text node of its own that Title Case never changes. R82
  // (eleventh) protected every occurrence of the value's text, so wheel "wheel" also kept the label before it in lower case.
  // `atStart`: false for a text that follows other text of the same heading (a joining word there stays lower case)
  function titleCase(s, atStart = true) {
    if (typeof s !== 'string' || !s) return s;
    let start = atStart;
    // a file name, address or code written as one word (a_b.xlsx, x@y, v1.2) is data: kept exactly as written; so is a word that
    // mixes letters and digits across a hyphen (syn-abc-007, m-12a), which reads as an identifier, not as words
    const asWritten = [];
    for (const m of s.matchAll(/\S+/g)) {
      const lead = m[0].match(/^[(\[]*/)[0].length, w = m[0].slice(lead).replace(/[)\]:;,.?!·]+$/, '');
      if (/[_@\\]|[A-Za-z0-9]\.[A-Za-z0-9]/.test(w) || (/-/.test(w) && /[A-Za-z]/.test(w) && /\d/.test(w))) asWritten.push([m.index + lead, m.index + lead + w.length]);
    }
    return s.replace(/[A-Za-z0-9][A-Za-z0-9']*|[:·—→(\/]/g, (w, at) => {
      if (asWritten.some(([a, b]) => at >= a && at < b)) { start = false; return w; }
      if (/^[:·—→(\/]$/.test(w)) { start = true; return w; }
      const first = start; start = false;
      if (!/^[a-z][a-z']*$/.test(w)) return w;                 // has a capital or a digit: kept
      // a particle of a phrasal verb is capitalised ("Sign In", "Hand Over"); other joining words stay lower case
      if (!first && MINOR_WORDS.has(w) && !(PHRASAL.has(w) && /\b(sign|log|hand|check|start|book|set)\s*$/i.test(s.slice(0, at)))) return w;
      const prev = at > 0 ? s[at - 1] : '';
      if (/[A-Za-z0-9]/.test(prev)) return w;                  // inside a code such as 3fa85f64: kept
      return w[0].toUpperCase() + w.slice(1);
    });
  }
  /** Title Case for every text of a heading element (h1–h3) in English; nothing inside <code>, and no identifying value marked with
   *  idText() (Astra R82, eleventh review M3, twelfth review L2): such a value is its own text node, kept as supplied. */
  function titleHeading(n) {
    if (!n || !/^H[1-3]$/.test(n.tagName) || (typeof I18N !== 'undefined' && I18N.get && I18N.get() === 'hi')) return n;
    const w = document.createTreeWalker(n, NodeFilter.SHOW_TEXT);
    let first = true;
    for (let x = w.nextNode(); x; x = w.nextNode()) {
      if (!x.asWritten && !(x.parentElement && x.parentElement.closest('code'))) x.nodeValue = titleCase(x.nodeValue, first);
      if (/\S/.test(x.nodeValue)) first = false;
    }
    return n;
  }
  // Astra R82 (twelfth review) L2: an identifying value put into a heading's text is marked where it is put in, and setText() makes
  // it a text node of its own, kept exactly as supplied. Astra R82 (thirteenth review) L2: the mark is an object (Ident), never a
  // character inside the text, so data holding U+E000 or U+E001 (a wheel number, a remark) is shown exactly as stored.
  // plainText() gives the same words as one plain string, for a text that is not shown as a heading
  const idText = x => (typeof x === 'string' && x ? new Ident(x) : x);
  const plainText = s => (s instanceof Marked || s instanceof Ident ? String(s) : s);
  function setText(n, s) {
    if (!(s instanceof Marked || s instanceof Ident)) { n.textContent = s; return n; }   // Fable check finding 9: data shown as it is
    n.textContent = '';
    for (const part of s instanceof Marked ? s.parts : [s]) {
      const t = document.createTextNode(String(part));
      if (part instanceof Ident) t.asWritten = true;
      n.append(t);
    }
    return n;
  }
  function el(tag, props, ...kids) {
    const n = document.createElement(tag);
    if (tag === 'th' && !(props && props.scope)) n.scope = 'col';   // R82 (Sonnet check G): row headings pass scope 'row'
    for (const [k, v] of Object.entries(props || {})) {
      if (v === undefined || v === null || v === false) continue;
      if (k === 'class') n.className = v;
      else if (k === 'text') setText(n, tr(v));   // Astra R82 (twelfth review) L2: a marked identifier is its own text node
      else if (k === 'placeholder' || k === 'aria-label') n.setAttribute(k, tr(v));
      else if (k === 'title') n.title = tr(v);   // R82 (Sonnet check L6): a tooltip is translated like the text
      else if (k.startsWith('on') && typeof v === 'function') n.addEventListener(k.slice(2), v);
      else if (k.startsWith('aria-') || k.startsWith('data-') || k === 'for' || k === 'role' || k === 'inputmode' || k === 'autocomplete' || k === 'list') n.setAttribute(k, v === true ? 'true' : v);
      else n[k] = v;
    }
    for (const c of kids.flat(Infinity)) if (c !== null && c !== undefined && c !== false) n.append(c instanceof Node ? c : document.createTextNode(tr(String(c))));
    // Format static toolbar actions only. Preserve accessible names used by voice controls.
    if (tag==='button' && I18N.get()==='en' && !n.children.length &&
        /^(Keep draft|Resume draft|Discard draft|Repeat last entry|Report entry|HOLD register|Mark resolved|QM preview|All reports|My reports|Quality alerts|Hand over|Check now)$/.test(n.textContent)) {
      if (!n.hasAttribute('aria-label')) n.setAttribute('aria-label',n.textContent);
      n.textContent=titleCase(n.textContent);
    }
    // R60 (Astra L2, axe scrollable-region-focusable): a table that scrolls sideways on a phone can be reached and scrolled from
    // the keyboard, and is announced by its card's heading
    if (n.classList.contains('scroll')) n.tabIndex = 0;
    if (tag === 'section') labelScrolls(n);
    if (tag === 'h1' || tag === 'h2' || tag === 'h3') titleHeading(n);
    return n;
  }
  /** R61 (Astra R60 L1): every .scroll wrapper of a section is a region named by the section's heading. el() calls it when a section
   *  is built; a screen that adds a wrapper to a section built earlier (a redrawn table) calls it again once the wrapper is in. */
  /** R129: on a phone a row of a wide review table stands as a card, each figure under its heading (register.css): nothing lies under Open. */
  const labelCells = (row, heads) => [...row.cells].forEach((c, i) => { if (heads[i]) c.dataset.label = tr(heads[i]); });
  /** "Open" is also the state of a shift, which Hindi names with another word than the button. */
  const openWord = () => I18N.get() === 'hi' ? 'खोलें' : 'Open';
  function labelScrolls(sec) {
    const h = sec.querySelector(':scope > h2, :scope > h3');
    if (h) for (const w of sec.querySelectorAll('.scroll:not([aria-labelledby])')) {
      if (!h.id) h.id = 'h-' + Math.random().toString(36).slice(2, 10);
      w.setAttribute('role', 'region'); w.setAttribute('aria-labelledby', h.id);
    }
    return sec;
  }
  let uid = 0; const nid = p => `${p}-${++uid}`;
  let dlgDone = null;   // the open question's "done", so a handover can close it unanswered (B6, Astra M1)
  const TAB = Math.random().toString(36).slice(2, 10) + Date.now().toString(36);   // this tab, for the outbox's in-flight mark
  const fmtN = n => n === null || n === undefined ? '–' : new Intl.NumberFormat(I18N.locale() || 'en-IN').format(n);   // one grouping in both languages (Astra M6)
  const fmtPct = r => r === null || r === undefined ? '–' : Number(r).toFixed(2) + '%';
  // R53 (Fable UI/UX F21): "Mon, 7 Dec 2026" (no comma before the year)
  // R82 (Astra R81 M1): a day is formatted only when it is a real day written exactly (isoDay); anything else is shown as it came,
  // never rolled over by Date (2031-02-29 read as Sat, Mar 1 2031), and a missing day reads "–"
  const dayOr = (iso, f) => isoDay(iso) ? f(new Date(iso + 'T00:00:00')) : iso === null || iso === undefined || iso === '' ? '–' : String(iso);
  const fmtDate = iso => dayOr(iso, d => d.toLocaleDateString(I18N.locale(), { weekday: 'short', day: 'numeric', month: 'short', year: 'numeric' }).replace(/,(\s+\d{4})$/, '$1'));
  const fmtShort = iso => dayOr(iso, d => d.toLocaleDateString(I18N.locale(), { day: 'numeric', month: 'short' }));
  // Use the same instant for display and comparison, including an explicit UTC offset.
  function clockText(iso, seconds) {
    const t = timeOf(iso);
    if (!t) return iso == null ? '' : String(iso);
    return new Date(t.ms).toLocaleTimeString(I18N.locale(), { hour: '2-digit', minute: '2-digit', second: seconds ? '2-digit' : undefined });
  }
  const fmtTime = iso => clockText(iso, false);
  const fmtTimeSec = iso => clockText(iso, true);
  // Astra R82 (low): the day of an instant, read as fmtTime reads it (an offset that crosses midnight moves both together)
  const fmtShortAt = iso => { const t = timeOf(iso); return t ? new Date(t.ms).toLocaleDateString(I18N.locale(), { day: 'numeric', month: 'short' }) : iso == null ? '–' : String(iso); };
  function compareTimes(a, b) {
    const x = timeOf(a), y = timeOf(b);
    return x && y ? x.ms - y.ms || x.sub - y.sub : Number(!!x) - Number(!!y);
  }
  /** R75 (Astra R74 M3): a booking's reference on screen: the first 8 and the last 4 hex digits of its number (abcd1234…9f0e). It is
   *  the booking's own, so it never changes with the page, the filter or the order, and two bookings whose numbers start alike
   *  (abcd1234) are still told apart. */
  const bookingRef = id => { const h = String(id || '').replace(/-/g, '').toLowerCase(); return /^[0-9a-f]{32}$/.test(h) ? `${h.slice(0, 8)}…${h.slice(-4)}` : String(id || '').slice(0, 8); };
  // R80 (owner's R79 review 1, 2): the server's bounds, held on the tablet too
  const QTY_MAX = 99999, COUNT_MAX = 999999, RANGE_DAYS = 31;
  const QTY_MAX_SAID = 'Enter a number of 99999 or less.', COUNT_MAX_SAID = 'Enter a number of 999999 or less.';
  // R81 (Astra R80 L1): a whole number, as the server's whole-number fields take it (1.5 is not a quantity)
  const WHOLE_SAID = 'Enter a whole number.';
  const VALUE_MISSING_SAID = 'Fill in this field.';
  const NUMBER_MAX_SAID = 'Enter a number of {0} or less.';
  const NUMBER_MIN_SAID = 'Enter a number of {0} or more.';
  const DATE_BAD_SAID = 'Enter the complete date.';
  const DATE_MAX_SAID = 'Choose a date on or before {0}.';
  const DATE_MIN_SAID = 'Choose a date on or after {0}.';
  // R81 (Astra R80 range note): the note names the date that moved and the date it moved to
  const RANGE_TO_MOVED = 'The maximum range is 31 days. To date changed to {0}.';
  const RANGE_FROM_MOVED = 'The maximum range is 31 days. From date changed to {0}.';
  // R82 (Astra R81 answer 3): a range turned round says the plain fact, with no negative comparison to work out
  const ORDER_TO_MOVED = 'To date changed to {0} to match the From date.';
  const ORDER_FROM_MOVED = 'From date changed to {0} to match the To date.';
  /** R81 (Astra R80 M1): a day of the calendar: year 1 to 9999 (as the server's DateOnly), month 1 to 12, and a day that month has
   *  (no 29 February outside a leap year, no 31 April). Shared by the casting date and the server's times (timeOf). */
  const realDate = (y, mo, d) => {
    const leap = y % 4 === 0 && (y % 100 !== 0 || y % 400 === 0), days = [31, leap ? 29 : 28, 31, 30, 31, 30, 31, 31, 30, 31, 30, 31];
    return Number.isInteger(y) && Number.isInteger(mo) && Number.isInteger(d) && y >= 1 && y <= 9999 && mo >= 1 && mo <= 12 && d >= 1 && d <= days[mo - 1];
  };
  /** R81 (Astra R80 M1): exactly yyyy-mm-dd and a real day (R80 read the first ten characters through Date.parse, which rolls
   *  2031-02-29 over to 1 March, takes year 0 and ignored anything after the day). */
  const isoDay = v => { const m = typeof v === 'string' ? /^(\d{4})-(\d{2})-(\d{2})$/.exec(v) : null; return !!m && realDate(+m[1], +m[2], +m[3]); };
  const fmtLongDate = iso => dayOr(iso, d => d.toLocaleDateString(I18N.locale(), { day: 'numeric', month: 'long', year: 'numeric' }));
  const addDays = (iso, n) => { const d = new Date(iso + 'T00:00:00Z'); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
  /** R80 (owner's R79 review 2): a review or sheet range is up to 31 days counting both ends, as the server takes it. Moving one
   *  end past that (or before the other end) moves the other end with it, and the screen says so once.
   *  R81 (Astra R80): the note names the date that moved and its new value, and a range turned round (From after To) says so too. */
  const keepRange = (q, fk, tk, moved) => {
    let said = null, day = null;
    if (q[tk] < q[fk]) {
      if (moved === fk) { q[tk] = q[fk]; said = ORDER_TO_MOVED; day = q[tk]; } else { q[fk] = q[tk]; said = ORDER_FROM_MOVED; day = q[fk]; }
    }
    const span = Math.round((Date.parse(q[tk] + 'T00:00:00Z') - Date.parse(q[fk] + 'T00:00:00Z')) / 864e5) + 1;
    if (span > RANGE_DAYS) {
      if (moved === fk) { q[tk] = addDays(q[fk], RANGE_DAYS - 1); said = RANGE_TO_MOVED; day = q[tk]; }
      else { q[fk] = addDays(q[tk], -(RANGE_DAYS - 1)); said = RANGE_FROM_MOVED; day = q[fk]; }
    }
    q.rangeMoved = said ? { card: fk, said, day } : null;
  };
  const rangeMovedNote = (q, fk) => {
    const m = q.rangeMoved;
    if (!m || m.card !== fk) return '';
    q.rangeMoved = null;
    return el('p', { class: 'note', role: 'status', text: T(m.said, fmtLongDate(m.day)) });
  };

  let toastTimer = null;
  /** R52 (Fable UI/UX F01): the outcome of a Close is also kept on the handover card drawn next (a toast goes after 5 seconds).
   *  R53 (Astra H2): the note is bound to the sign-in visit, the stint the Close was for and the Close's number; it is shown once,
   *  on the next handover card or shift screen of that same stint (never on another stint's or another person's screen). */
  //  R54 (Astra L1): the note stays on every redraw of that stint's screens until the Close it is about is settled (or the stint ends),
  //  a newer Close message replaces it, or the person presses OK; it is announced (role alert) only the first time it is drawn.
  function closeSay(msg, kind, stint, token) { toast(msg); S.closeNote = { text: tr(msg), kind: kind || 'bad', visit: S.visit, stint: stint ?? null, token: token ?? null, shown: false }; }
  /** R54 (Astra L1): the kept note goes when the Close it is about (its number, or its stint) is settled. */
  function settleCloseNote(token, stint) {
    const said = S.closeNote;
    if (said && ((token && said.token === token) || (stint !== null && stint !== undefined && said.stint === stint))) S.closeNote = null;
  }
  /** R53 (Astra H2): the kept Close outcome, if it belongs to this visit and to the stint on screen. */
  function takeCloseNote() {
    const said = S.closeNote, stint = S.ctx && S.ctx.openShift ? S.ctx.openShift.id : null;
    if (!said || said.visit !== S.visit || (said.stint !== null && said.stint !== stint)) return null;
    const first = !said.shown; said.shown = true;
    const p = el('p', { id: 'closeNote', class: 'note ' + (said.kind === 'info' ? '' : said.kind), role: first ? 'alert' : null, text: said.text },
      ' ', el('button', { type: 'button', class: 'btn', id: 'closeNoteOk', text: 'OK', 'aria-label': 'OK, hide this message', onclick: () => { if (S.closeNote === said) S.closeNote = null; p.remove(); } }));
    return p;
  }
  /** R53 (Astra H1): the context and the calendar of the same answer are applied together, whenever the app reads them. */
  function applyContext(res) {
    if (!res || !res.context) return false;
    S.ctx = res.context; S.ctx.machineAssist=!!res.machineAssist; S.ctx.andonPreview=!!res.andonPreview; S.ctx.productionLinks=res.productionLinks||[]; I18N.oneLevel(!twoLevel());   // R128 L22
    if (res.calendar) S.cal = res.calendar;
    return true;
  }
  /** R53 (Fable UI/UX F27): a long number (entry, Close) shown as its last 8 characters; the whole number is one tap away and kept
   *  in data-id (for the Quality Manager's search and the tests). */
  function idView(label, id) {
    const s = String(id || ''), short = s.length > 12 ? '…' + s.slice(-8) : s;
    const code = el('code', { 'data-id': s, title: s, textContent: short });
    const more = s.length > 12 ? el('button', { type: 'button', class: 'link', text: 'Show the whole number', onclick: () => { code.textContent = s; more.remove(); } }) : null;
    return el('p', { class: 'meta', lang: 'en' }, el('span', { text: label }), ' ', code, more ? ' ' : null, more);
  }
  function toast(msg) { const t = $('toast'); t.classList.toggle('delivery138', ['Shift started.','Sent for verification.','Submitted for approval.','Saved on this tablet. Sending…','Draft kept on this device. Resume it in the same shift.'].includes(msg)); t.textContent = tr(msg); t.hidden = false; clearTimeout(toastTimer); toastTimer = setTimeout(() => { t.hidden = true; }, 5000); }

  function setNet(online) {
    S.online = online;
    const n = $('net');
    // R53 (Fable UI/UX F30): one short word in the header; the screens say what offline means
    n.textContent = tr(online ? 'Online' : 'Offline');
    n.classList.toggle('off', !online);
  }
  // R53 (Fable UI/UX F13): the shift screen's send buttons follow the network (it holds nothing being typed, so it is drawn again)
  const netRedraw = () => { if (S.session && S.ctx && S.ctx.registerRole === 'Operator' && S.view === 'shift') renderShift(); };
  // R54 (Astra H2): back online after an offline reload: the context and the queue are read again, and a form being typed or being saved
  // stays on screen (start() redraws only when no form is open)
  window.addEventListener('online', () => { setNet(true); if (S.session && S.offline) start({ keepForm: true }); else { netRedraw(); flush(); } });
  window.addEventListener('offline', () => { setNet(false); netRedraw(); });

  // ---------------------------------------------------------------- session and API
  // B4 (one sign-in with the Quality web dashboard, same browser tab): a person signed in to the dashboard opens the register
  // signed in; signing out of either, or a session that has ended, signs out of both.
  const DKEY = 'qr.dashboard.session', DASH_ROLES = ['Supervisor', 'Administrator'];
  const readKey = k => { try { return JSON.parse(sessionStorage.getItem(k) || 'null'); } catch { return null; } };
  // B5 (Astra H2): a device-wide sign-out generation, shared by every tab of this browser (localStorage). A sign-out in any tab of
  // the register or the dashboard moves it on; a session signed in under an earlier generation (a tab opened from another, which
  // copies its sessionStorage, or one restored from the back-forward cache) is then over and its screen is cleared.
  const GEN = 'qr.device.signout';
  // B9 (Astra H1): the version of this app sent with every entry; the server refuses an operator's entry from an older version
  // B12 (Astra H1): 12; the server refuses an operator's entry from B11 or older (a B11 screen could run over an older queue file)
  // B13 (Astra H1, L1): 13; the server accepts exactly this version from an operator (older: out of date; any other: not supported)
  const APP_N = 14;
  const genNow = () => { try { return localStorage.getItem(GEN) || '0'; } catch { return null; } };
  // B6 (Astra H3): the sign-out is also announced on a BroadcastChannel (it reaches the other tabs when the storage key cannot be
  // written), and bumpGen says whether the key was written, so the person is told when the other tabs may not know.
  const BC = (() => { try { return new BroadcastChannel('qr.device'); } catch { return null; } })();
  // B7 (Astra H4): sign-outs are ordered by their generation, never by this tablet's clock. Every generation this tab has learnt
  // of (its own, the storage key, a broadcast) is remembered; a sign-in records the generations known when it began.
  const seenGens = new Set();
  const noteGen = g => { if (g) seenGens.add(g); };
  const bumpGen = () => {
    const g = Date.now().toString(36) + '.' + Math.random().toString(36).slice(2, 8);
    let ok = false;
    noteGen(g);
    try { localStorage.setItem(GEN, g); ok = localStorage.getItem(GEN) === g; } catch { }
    try { if (BC) BC.postMessage({ signout: g }); } catch { }
    return ok;
  };
  // B6 (Astra H3): a generation that cannot be read is not a verified one: no session is current without it
  const fresh = s => { if (!s) return true; const g = genNow(); return g !== null && (s.gen || '0') === g; };
  const loadSession = () => {
    const own = readKey(SKEY); if (own && own.token) return fresh(own) ? own : (clearSession(), null);
    const d = readKey(DKEY);
    if (!d || !d.token) return null;
    if (!fresh(d)) { clearSession(); return null; }
    const s = { token: d.token, userId: d.userId, displayName: d.displayName, role: d.role, fromDashboard: true, gen: d.gen || '0', seen: Array.isArray(d.seen) ? d.seen : [], signedAt: d.signedAt };
    saveSession(s); return s;
  };
  const saveSession = s => { try { sessionStorage.setItem(SKEY, JSON.stringify(s)); } catch { } };
  const clearSession = () => { try { sessionStorage.removeItem(SKEY); sessionStorage.removeItem(DKEY);
    for (const key of Object.keys(sessionStorage)) if (key.startsWith('qr.draft.')) sessionStorage.removeItem(key); } catch { } };
  /** A sign-in here is also the dashboard's for a supervisor or administrator; anyone else's ends a dashboard session in this tab. */
  const shareSignIn = (body, gen, seen) => { try { if (DASH_ROLES.includes(body.role)) sessionStorage.setItem(DKEY, JSON.stringify(Object.assign({}, body, { gen, seen, signedAt: Date.now() }))); else sessionStorage.removeItem(DKEY); } catch { } };
  /** B5 (Astra H2): this tab's session was signed out in another tab: nothing of it stays on screen or in memory. */
  function endedElsewhere() {
    if (!S.session && !readKey(SKEY) && !readKey(DKEY)) return;
    clearSession(); resetPersonState();
    showLogin('You were signed out on this device. Sign in again.');
  }
  /** Checked when another tab writes the generation, when this tab is shown again (focus, pageshow from the back-forward cache,
   *  visibility) and before every call to the server. */
  const checkSignedOut = () => { if ((S.session && !fresh(S.session)) || (!S.session && (readKey(SKEY) || readKey(DKEY)) && !fresh(readKey(SKEY) || readKey(DKEY)))) { endedElsewhere(); return true; } return false; };
  // B7 (Astra H4): a sign-out announced by another tab ends this tab's session unless the session began knowing of that sign-out
  // (its generation is the session's, or was seen before the session's sign-in started). A sign-in still on its way is ended too
  // (the visit moves on), also when this tab has no session yet.
  // B8 (Astra M2) / B9 (Astra M4): a sign-out this tab already learnt of (its storage key, its own, an earlier broadcast or storage
  // event) is old news, however it is delivered: it ended what it had to end when it was first seen, and a sign-in begun after that
  // is not refused by a late copy of it. The storage event and the broadcast go through this ONE check.
  function signoutNews(g) {
    if (!g) return true;   // a sign-out key that was removed or cannot be read: treated as new
    const s = S.session || readKey(SKEY) || readKey(DKEY);
    const known = seenGens.has(g) || !!(s && s.token && (s.gen === g || (Array.isArray(s.seen) && s.seen.includes(g))));
    noteGen(g);
    if (known) return false;
    S.visit++;   // a sign-in on its way is refused when it returns
    return true;
  }
  window.addEventListener('storage', e => { if (e.key === GEN || e.key === null) { if (e.key === GEN) signoutNews(e.newValue); checkSignedOut(); } });
  if (BC) BC.onmessage = e => {
    const g = e.data && e.data.signout; if (!g) return;
    const s = S.session || readKey(SKEY) || readKey(DKEY);
    if (signoutNews(g) && s && s.token) endedElsewhere();
  };
  window.addEventListener('focus', checkSignedOut);
  /** R81 (Astra R80 L1): the browser keeps its own checks on every form (whole numbers, the lowest and highest number, the latest
   *  date, a field that must be filled), and says them in the tablet's words and language. Each control the browser finds wrong is
   *  given the tablet's sentence before the browser shows it; the sentence is cleared as soon as the field is changed, so the
   *  browser then judges the new value afresh. A case without a sentence here keeps the browser's own message. */
  const validitySaid = n => {
    const v = n.validity;
    if (n.type === 'datetime-local' && (v.badInput || v.rangeOverflow || v.rangeUnderflow || v.stepMismatch)) return T(DETECTION_TIME);
    if (n.type === 'date' && v.badInput) return T(DATE_BAD_SAID);
    if (n.type === 'number' && (v.badInput || v.stepMismatch)) return T(WHOLE_SAID);   // R82 (Astra R81 answer 2): numbers only
    if (v.valueMissing) return T(VALUE_MISSING_SAID);
    if (n.type === 'number' && v.rangeOverflow) return n.max === String(COUNT_MAX) ? T(COUNT_MAX_SAID) : n.max === String(QTY_MAX) ? T(QTY_MAX_SAID) : T(NUMBER_MAX_SAID, n.max);
    if (n.type === 'number' && v.rangeUnderflow) return T(NUMBER_MIN_SAID, n.min);
    if (n.type === 'date' && v.rangeOverflow && isoDay(n.max)) return T(DATE_MAX_SAID, fmtLongDate(n.max));
    if (n.type === 'date' && v.rangeUnderflow && isoDay(n.min)) return T(DATE_MIN_SAID, fmtLongDate(n.min));
    return '';
  };
  // A different validator may replace our message before the next invalid or input event.
  const saidBy = new WeakMap();
  function ownsMessage(n) {
    if (!saidBy.has(n)) return false;
    if (n.validity.customError && n.validationMessage === saidBy.get(n)) return true;
    saidBy.delete(n);
    return false;
  }
  document.addEventListener('invalid', e => {
    const n = e.target;
    if (!n || !n.setCustomValidity || !n.validity || (!ownsMessage(n) && n.validity.customError)) return;
    const said = validitySaid(n);
    if (said) {
      n.setCustomValidity(said); saidBy.set(n, said);
      const form = n.form;
      if (form?.classList.contains('card') && n === form.querySelector(':invalid')) {
        const error = form.querySelector('.error[role=alert]');
        if (error) {
          error.textContent = said;
          error.hidden = false;
          const clear = () => {
            if (error.textContent === said) error.hidden = true;
            n.removeEventListener('input', clear);
            n.removeEventListener('change', clear);
          };
          n.addEventListener('input', clear);
          n.addEventListener('change', clear);
        }
      }
    }
    else if (ownsMessage(n)) { saidBy.delete(n); n.setCustomValidity(''); }   // Fable R82 L6: its value was fixed without an input event
  }, true);
  const clearSaid = ({ target: n }) => {
    if (ownsMessage(n)) { saidBy.delete(n); n.setCustomValidity(''); }
  };
  document.addEventListener('input', clearSaid, true);
  document.addEventListener('change', clearSaid, true);
  // Astra R82 L1: a value changed without an input event (by a script or an assistive tool) is judged afresh when the form is sent:
  // the tablet's own sentences are taken off first, the browser checks every value as it is now, and says them again where still wrong
  function refreshSaid(form) {
    for (const n of (form && form.elements) || []) if (ownsMessage(n)) { saidBy.delete(n); n.setCustomValidity(''); }
  }
  document.addEventListener('click', e => {
    const b = e.target && e.target.closest ? e.target.closest('button, input') : null;
    if (b && b.type === 'submit' && b.form) refreshSaid(b.form);
  }, true);
  window.addEventListener('pageshow', checkSignedOut);
  document.addEventListener('visibilitychange', () => { if (document.visibilityState === 'visible') checkSignedOut(); });
  const dashboardLink = () => { const a = $('toDash'); const d = readKey(DKEY); if (a) a.hidden = !(d && d.token); };

  /** Calls the API. Returns {status, body}; throws {network: true} when the server cannot be reached. */
  /** B6 (Astra H2): a promise that never settles. An answer that arrives after the person on this screen changed is dropped with
   *  it: nothing after the await runs, so a late answer can neither draw the earlier person's screen nor end a new session (401). */
  const dropped = () => new Promise(() => { });
  async function api(path, opts = {}) {
    // B5 (Astra H2): a request of a session signed out in another tab is not sent
    if (S.session && checkSignedOut()) { const e = new Error('You were signed out on this device. Sign in again.'); e.ended = true; throw e; }
    // R62 (Astra R61 H2): a request bound to a session (opts.session) is sent only while that very session is the one on this
    // screen, and always with ITS token. The check and the send happen in one step (nothing is awaited between them), so a sign-out
    // and another person's sign-in can never make it go under the next person's session.
    if (opts.session !== undefined && (!opts.session || S.session !== opts.session || !fresh(opts.session))) { const e = new Error('The person signed in changed, so nothing was sent.'); e.notSent = true; throw e; }
    const visit = S.visit, sess0 = S.session, bound = opts.token === undefined && !!S.session;   // the outbox binds its own sends to their owner
    // R75 (Astra R74 M1): a request that holds something shared while it waits (the lookup lock of a kept press) asks to be SETTLED
    // when the person changes (opts.settle): it ends with an error marked `moved` instead of never settling, so its holder releases
    // what it holds; nothing of it is shown (the caller returns on `moved`), and the next person's screen is not touched
    const gone = () => { if (!opts.settle) return dropped(); const e = new Error('The person signed in changed.'); e.moved = true; throw e; };
    // R79 (Astra R78 M3): a request whose caller has stopped waiting for it (opts.live() is false: its check was bounded and has ended)
    // has no side effect when its answer or failure arrives late: the network state is not changed, a 401 does not end the session and
    // nothing of it is read. R78 dropped the late answer only after call() had already acted on it
    const over = () => !!opts.live && !opts.live();
    const late = () => { const e = new Error('The answer came after this check had ended, so it was not used.'); e.late = true; throw e; };
    const headers = { Accept: 'application/json' };
    const token = opts.token !== undefined ? opts.token : opts.session ? opts.session.token : S.session && S.session.token;   // H1: the outbox sends with its owner's token
    if (token) headers.Authorization = 'Bearer ' + token;
    if (opts.body !== undefined) headers['Content-Type'] = 'application/json';
    let r;
    try { r = await fetch(path, { method: opts.method || 'GET', headers, body: opts.body !== undefined ? JSON.stringify(opts.body) : undefined, cache: 'no-store', signal: opts.signal }); }
    catch { if (bound && S.visit !== visit) return gone(); if (over()) return late(); setNet(false); const e = new Error('The server cannot be reached. Check the network.'); e.network = true; throw e; }
    if (bound && (S.visit !== visit || S.session !== sess0 || !fresh(S.session))) return gone();
    if (over()) return late();
    setNet(true);
    let text;
    try { text = await r.text(); }
    catch { if (bound && (S.visit !== visit || S.session !== sess0)) return gone(); if (over()) return late(); const e = new Error('The server cannot be reached. Check the network.'); e.network = true; throw e; }
    // B7 (Astra H3): the body can arrive long after the headers. The person on this screen is checked again once it has arrived,
    // so a late body (a 401 too) can neither draw the earlier person's screen nor end the next person's session.
    if (bound && (S.visit !== visit || S.session !== sess0 || !fresh(S.session))) return gone();
    if (over()) return late();
    let body = null; try { body = text ? JSON.parse(text) : null; } catch { body = text; }
    return { status: r.status, body, date: Date.parse(r.headers.get('date') || '') };   // R128 D13: the server's clock
  }
  /** B3 (Astra M6): refusals whose sentence holds values are shown from the code and its values, so they read in Hindi too. */
  const REFUSALS = {
    // R74 (plant rule): one welding operation per booking (the number of operations the entry says, or the earlier booking keeps)
    weld_one_operation: 'Each welding operation is its own booking: this entry says {0} welding operations. Book one weld here, then punch each further weld of the wheel as a new booking, so each gets its own PASS or FAIL. Nothing was saved.',
    weld_aggregate_count: 'This booking is an earlier record of {0} welding operations in one booking, kept as booked. Its number of operations stays {0}, or is corrected to 1 if only one weld was done; book any other weld as a new punch. Nothing was saved.',
    stale_version: 'You reviewed version {0}; the entry is now at version {1}. Review the new version.',
    already_decided: 'This entry is already decided: {0}.',
    decided_meanwhile: 'Another decision was recorded first: {0} (version {1}).',
    entries_on_tablet: '{0} entries are still on this tablet. Send them before you close your shift.',
    workbook_unreadable: 'The workbook cannot be read: {0}',
    // R57 (Astra R56 H1, M6): a rebook under a number already used shows where the entry really is
    rebook_differs: 'This entry was already booked again at {0} (entry {1}). Your change was not made. To change it, correct that entry.',
    already_rebooked: 'This entry was already booked again at {0} (entry {1}).',
    note_too_long: 'Keep the note to {0} characters.',
    // R63 (Astra R62 M5/M6): a booking on a shift whose hours cannot be established (shift, date)
    shift_hours_unknown: 'The hours of shift {0} on {1} cannot be established (it is not a shift of the schedule in force on that day), so the machine cannot be checked against that shift. Ask the administrator to check the historical shifts (Register:HistoricalShifts) and the shift table; nothing was recorded.',
    // R64 (Astra R63 M6): the shift table could not be read, so a machine is not checked against fallback hours (shift, date)
    shift_calendar_unavailable: 'The shift table could not be read just now, so the machine cannot be checked against the hours of shift {0} on {1}. Nothing was recorded; try again in a minute. If it keeps happening, tell the administrator.',
    // R65 (Astra R64 H4): a rework result is bound to the booking in force that was shown (the amendment and its version, or the
    // booking as booked); args: shown amendment, shown version, amendment now in force, its version ('' = the booking as booked)
    outcome_booking_changed: 'Nothing was recorded: the booking in force changed since the list was read. You were shown {0}; now {1} is in force. The list is refreshed: record the result against the booking as it stands now.',
    // args: PASS or FAIL, the amendment it was recorded against and its version ('' = the booking as booked)
    outcome_recorded: 'The rework result is already recorded: {0}, against {1}. A different result needs a correction of the booking first.',
    // R70 (Astra R69 M1): the same press by the same signer with another note (4th value 'note'); args as outcome_recorded
    outcome_recorded_note: 'The rework result is already recorded: {0}, against {1}, by you, but with a different note. One result is kept per version and its note is not changed. Nothing was recorded now.',
    outcome_effective_version: 'Refresh the list: the version of the amendment shown is missing, so the result cannot be bound to it. Nothing was recorded.',
    // R65 (Astra R64 M5): the author of the amendment in force does not record the rework result
    outcome_amender: 'You made the amendment in force for this rework booking, so another eligible Section Incharge records its result. Nothing was recorded.',
    // R66 (Astra R65 H2): a result is already recorded for this version, but not which booking it was recorded against (recorded
    // before the register kept that, after an amendment was in force); args: PASS or FAIL, the version
    // R67 (Astra R66 L1): args: PASS or FAIL, the version, and why it cannot be established (BINDING_REASONS, or ''): the reason
    // sentence is added only when the reason is known, then "Binding unknown — HOD reconciles" (see problem())
    outcome_binding_unknown: 'A {0} result is already recorded for version {1}, but the booking and version it was recorded against could not be established. Nothing was recorded now.',
    // R65: approving a production amendment after that machine's production for the shift was recorded again
    // R75 (Astra R74 H1): an amendment that would put back a several-weld count no longer in force (proposed, in force now)
    approval_weld_count: 'Nothing was approved: this amendment books {0} welding operations, but the booking in force now records {1}. An earlier several-weld booking keeps the count in force or is corrected to 1. Return this amendment, or record a new one from the booking in force.',
    // R84 (Astra R83 follow-up M1): a rejection amendment that no longer keeps its booking rules against the booking in force now
    casting_window: 'Choose a casting shift that had started by the detection time.',
    offline_expired: 'Not accepted. The two-day offline limit has passed. The original entry remains on this tablet.',
    detection_capture: 'Check the tablet clock and start the current shift before saving.',
    detection_locked: 'Keep the original detection time when correcting a booking.',
    hold_mismatch: 'Check the HOLD tag and confirmed cavity with the Section Incharge. Only one matching booking is allowed.',
    production_already_recorded: 'Count already recorded. Correct the existing count.',
    approval_rules: 'Nothing was approved: the booking in force changed after this amendment was made, and against it the amendment breaks a booking rule (for example an unreadable cavity or a missing casting date). The figures in force are unchanged. Return this amendment, or record a new one from the booking in force.',
    // R75 (Astra R74 H2): the range holds more bookings than one screen counts (bookings, limit)
    range_too_large: 'This range holds {0} bookings, more than the {1} one screen counts. Choose fewer days, one shift or one review group.',
    cursor_invalid: 'The list could not be continued from where it was. Press Refresh.',
    // R76 (Astra R75 H2): the range changed during every one of three reads; (M3) a look-up of chosen bookings with too many or none
    rows_changing: 'Bookings of this range were being changed while it was read. Try again in a moment.',
    selected_invalid: 'Name between 1 and {0} bookings.',
    approval_production_clash: 'This machine\'s production for this shift (and die) was recorded again after this amendment was made. Approving it would count the production twice. Nothing was approved: return the amendment, or amend the entry recorded since.',
  };
  /** R65 (Astra R64 H4): the booking a rework result is bound to, from a refusal's values: an amendment (number and version) or, for
   *  '', the rework booking as it was booked. */
  const boundBooking = (id, v) => id && isGuid(String(id)) ? T('amendment {0} v{1}', String(id).slice(0, 8), v || '?') : tr('the booking as booked');
  const PLACE_ARGS = new Set(['rebook_differs', 'already_rebooked']);
  const STATUS_ARGS = new Set(['already_decided', 'decided_meanwhile']);
  const REGISTER_SWITCH = new Set(['register_off', 'register_trial_unlisted', 'not_participant']);
  // R128 (workstream 1): 409 submission_id_reused: the register compared the whole action (kind, place, day, shift, values, reason, what it
  // amends or replaces) with the one it holds under this number, and they differ. What was sent is not recorded, and no look-up here,
  // which compares less, may say otherwise
  const ID_REUSED = 'submission_id_reused';
  const REUSED_SAID = 'NOT saved: the register already holds another request under this number, so this one was not recorded. Do not send it again as a new entry before the Quality Manager has compared the two.';
  const NOT_SAVED_REUSED = 'NOT saved in the register: it already holds another entry under this number. This entry is kept on this tablet as you entered it. Do not enter it again. Show this entry number to the Quality Manager, who compares the two.';
  function problem(r) {
    const b = r.body && typeof r.body === 'object' ? r.body : null;
    if (b && b.code === ID_REUSED) return tr(REUSED_SAID);
    // R62 (Astra R61 H1): a group refusal carries its group number ("group:<id>") among its values; it is never shown in a sentence
    const args = b && Array.isArray(b.args) ? b.args.filter(a => !/^group:/.test(String(a))) : null;
    if (b && b.code === 'outcome_booking_changed' && args && args.length >= 4) return T(REFUSALS[b.code], boundBooking(args[0], args[1]), boundBooking(args[2], args[3]));
    if (b && b.code === 'outcome_recorded' && args && args.length >= 3 && (args[0] === 'PASS' || args[0] === 'FAIL'))
      return T(REFUSALS[args[3] === 'note' ? 'outcome_recorded_note' : b.code], tr(args[0]), boundBooking(args[1], args[2]));
    // R67 (Astra R66 L1): the reason sentence only when the server names a reason the tablet knows; then "Binding unknown — HOD reconciles"
    if (b && b.code === 'outcome_binding_unknown' && args && args.length >= 2 && (args[0] === 'PASS' || args[0] === 'FAIL') && /^[1-9]\d{0,9}$/.test(String(args[1])))
      return [T(REFUSALS[b.code], tr(args[0]), fmtN(Number(args[1]))), bindingReason(args[2]), tr(BINDING_UNKNOWN_SAID)].filter(Boolean).join(' ');
    if (b && PLACE_ARGS.has(b.code) && args && args.length >= 4)
      return T(REFUSALS[b.code], T('{0} · {1} · shift {2}', args[0], fmtDate(args[1]), args[2]), String(args[3]).slice(0, 8));
    if (b && REFUSALS[b.code] && b.code !== 'outcome_booking_changed' && b.code !== 'outcome_recorded' && b.code !== 'outcome_binding_unknown' && args && args.length >= (REFUSALS[b.code].match(/\{\d+\}/g) || []).length)
      return T(REFUSALS[b.code], ...args.map((a, i) => STATUS_ARGS.has(b.code) && i === 0 ? tr(a) : /^\d+$/.test(a) ? fmtN(Number(a)) : a));
    if (b?.code==='stint_changed' && b.title==='The active shift changed. Refresh and check your shift before starting again.') return tr(b.title);
    return (b && (b.title || b.detail)) || T('The server had a problem ({0}). Please try again.', r.status);
  }
  /** As api(), but a refusal becomes an Error with the server's own sentence, and 401 ends the session. */
  // Never compare a cached server time with the time a screen is redrawn.
  const clockSamples = new WeakMap();
  function clockNote() {
    if (!S.ctx.automaticDetection || visitPreview()) return [];
    const sample = !S.offline && clockSamples.get(S.ctx);
    if (!sample) return [el('p',{class:'hint',text:'Tablet clock has not been checked against the server.'})];
    const seconds = Math.round(Math.abs(sample.offset)/1000);
    return [el('p',{id:'clockSample',class:Math.abs(sample.offset)>120000?'note bad':'hint'},
      T('Clock check at {0} · difference about {1} seconds',fmtTimeSec(sample.at),seconds))];
  }
  async function call(path, opts) {
    const sess = S.session;
    const r = await api(path, opts);
    if (opts && opts.live && !opts.live()) { const e = new Error('The answer came after this check had ended, so it was not used.'); e.late = true; throw e; }   // R79 (Astra R78 M3)
    // B7 (Astra H3): a 401 ends only the session that asked
    if (r.status === 401) { if (sess && S.session !== sess) { if (opts && opts.settle) { const e = new Error('The person signed in changed.'); e.moved = true; throw e; } return dropped(); } sessionExpired(); throw new Error('Your session has ended. Sign in again.'); }
    if (r.status >= 300) { const e = new Error(problem(r)); e.code = r.body && r.body.code; e.args = r.body && r.body.args; e.status = r.status; e.request = r.body && r.body.request; throw e; }
    if (path.startsWith('/api/register/context') && r.body?.context?.serverUtc) {
      const at = r.body.context.serverUtc, t = timeOf(at);
      if (t) clockSamples.set(r.body.context,{at,offset:Date.now()-t.ms,ms:t.ms,tick:performance.now()});
    }
    return r.body;
  }

  /** B3 (Astra H2): nothing of the previous person stays in memory: entries, outbox view, lists, counts, context, filters. */
  function resetPersonState() {
    S.savedInfo = null;
    // B6 (Astra H2, M1): a new visit: late answers of the earlier one are dropped, and a question left open is closed unanswered
    S.visit++;
    if (dlgDone) dlgDone(null);
    // R62 (Astra R61 H2): a message shown to the previous person (a group of theirs pending, say) is not left for the next one
    { const t = $('toast'); clearTimeout(toastTimer); t.hidden = true; t.textContent = ''; }
    // B4 (Astra H7): a download or upload started by the previous person is cancelled and can no longer act on this screen
    for (const c of S.aborts || []) { try { c.abort(); } catch { } }
    S.aborts = new Set();
    Object.assign(S, { session: null, ctx: null, cal: null, entries: [], entriesFor: null, entriesError: false, entriesAt: null, outbox: [], view: '', q: null, list: [], dayList: [], counts: null, totals: null, offline: null,
      notSaved: [], notSavedDone: new Set() });   // Astra R82 (fourteenth review) L2: the previous person's failed-entry warnings leave memory too
    sweeping = null;   // R123: the next sign-in starts its own check of pending rebooks
    clearTimeout(retryTimer); backoff = 5000;
  }

  function sessionExpired() {
    clearSession(); resetPersonState();
    showLogin('Your session has ended. Sign in again. Entries saved on this tablet are kept and are sent once you sign in.');
  }

  // ---------------------------------------------------------------- sign-in
  async function showLogin(message) {
    $('app').hidden = true; $('app').replaceChildren(); $('signout').hidden = true; $('who').textContent = ''; $('source').hidden = true;
    { const gb = $('gpBanner'); if (gb) { gb.hidden = true; gb.replaceChildren(); } }
    { const ob = $('ocBanner'); if (ob) { ob.hidden = true; ob.replaceChildren(); } }   // R67 (Astra R66 H1): never shown to the next person
    dashboardLink();
    $('login').hidden = false;
    const err = $('loginError'); err.hidden = !message; err.textContent = tr(message || '');
    let others = 0, held = 0; try { ({ others, othersHeld: held } = await Outbox.counts('')); } catch { others = null; }
    const w = $('waiting'); w.hidden = others === 0;
    // B6 (Astra H3): a queue that cannot be read is said to be unknown, never "nothing waiting"; its entries stay on the tablet
    // B11 (Astra L2): an entry waiting for the network is sent when its person signs in; an entry held from an earlier version
    // waits for that person to check it (Send or Discard) and is never sent on its own
    const net = (others || 0) - held;
    w.textContent = others === null ? tr('This tablet could not check whether entries are waiting to be sent. Anything saved stays on this tablet.')
      : [net ? Tn(net, '{0} entry saved on this tablet waits to be sent. It is sent when the person who saved it signs in.', '{0} entries saved on this tablet wait to be sent. Each is sent when the person who saved it signs in.') : '',
        held ? Tn(held, '{0} entry saved by an earlier version of the register waits for the person who saved it to check it. It is not sent until they press Send.', '{0} entries saved by an earlier version of the register wait for the people who saved them to check them. None is sent until they press Send.') : ''].filter(Boolean).join(' ');
    $('user').focus();
  }

  $('loginForm').addEventListener('submit', async ev => {
    ev.preventDefault();
    const err = $('loginError'); err.hidden = true;
    const username = $('user').value.trim(), password = $('pass').value;
    if (!username || !password) { err.textContent = tr('Enter your ID and your password or PIN.'); err.hidden = false; return; }
    // B6 (Astra H2, H3): the sign-in is bound to the visit and the sign-out generation read BEFORE it is sent. A sign-out in another
    // tab (or here) while it is on its way ends it; a browser that cannot keep the generation cannot sign in safely on a shared tablet.
    noteGen(genNow());
    const v0 = S.visit, g0 = genNow(), seen0 = [...seenGens];
    if (g0 === null) { err.textContent = tr('This browser blocks the site storage the register needs to sign out safely on a shared tablet. Allow site data for this site, then sign in.'); err.hidden = false; return; }
    try {
      const r = await api('/api/auth/login', { method: 'POST', body: { username, password } });
      if (S.visit !== v0 || genNow() !== g0) throw new Error('You were signed out on this device while signing in. Sign in again.');
      if (r.status !== 200) throw new Error(r.status === 401 ? 'The ID or password is not correct.' : problem(r));
      resetPersonState();
      S.session = { token: r.body.token, userId: r.body.userId, displayName: r.body.displayName, role: r.body.role, gen: g0, seen: seen0, signedAt: Date.now() };
      try {
        const pref=localStorage.getItem('qr.lang135.'+S.session.userId);
        if(['en','hi'].includes(pref)&&pref!==I18N.get()){I18N.set(pref);applyStatic();}
      } catch {}
      saveSession(S.session); shareSignIn(r.body, g0, seen0);
      $('pass').value = '';
      await start();
    } catch (e) { err.textContent = tr(e.message); err.hidden = false; $('pass').focus(); $('pass').select(); }
  });

  $('signout').addEventListener('click', async () => {
    // B6 (Astra M1): the question is bound to the session and visit that asked it; B6 (Astra H3): sign-out is always possible here,
    // also when the tablet cannot read its queue (the count is then unknown and the entries stay on the tablet)
    const sess = S.session, v = S.visit; if (!sess) return;
    let mine; try { mine = await Outbox.forOwner(owner()); } catch { mine = null; }
    if (S.visit !== v) return;
    if (mine === null || mine.length) {
      const expired = (mine || []).filter(expiredOffline);
      const ok = await ask({ title: mine === null ? 'The tablet could not check its saved entries' : 'Entries are still on this tablet', body: [el('p', { text: mine === null
        ? 'How many of your entries wait to be sent is not known. Anything saved stays on this tablet and is sent the next time you sign in here.'
        : expired.length ? tr('Expired entries stay here for review. They will not be sent again. Show their numbers to the Quality Manager.')+' · '+tr('Other entries')+' '+fmtN(mine.length-expired.length)
        : Tn(mine.length, '{0} entry you saved has not reached the server yet. It stays on this tablet and is sent the next time you sign in here.', '{0} entries you saved have not reached the server yet. They stay on this tablet and are sent the next time you sign in here.') }), ...expired.map(o => idView('Entry number:', o.id))], okText: 'Sign out anyway' });
      if (!ok || S.visit !== v || S.session !== sess) return;
    }
    const draft = $('app').querySelector('form');
    if (draft?.leaveDraft && !await draft.leaveDraft()) return;
    if (S.visit !== v || S.session !== sess) return;
    const was = owner();
    const told = bumpGen();   // B5 (Astra H2): every other tab of this browser, register or dashboard, is signed out too
    clearSession(); resetPersonState(); Outbox.delContext(was).catch(() => { });
    showLogin(told ? '' : 'Signed out here, but this tablet could not tell its other tabs. Close any other register or dashboard tab.');
  });

  const owner = () => Outbox.ownerKey(S.session ? S.session.userId : 'none');

  // ---------------------------------------------------------------- start-up
  async function start(opts) {
    if (S.halt) return;   // B12 (Astra H1): the files are not one build: nothing starts (no sign-in, no queue, no send)
    $('login').hidden = true;
    // B6 (Astra H2): everything start() draws belongs to this visit; after a sign-out or another sign-in it stops
    const v = S.visit, here = () => v === S.visit && !!S.session;
    // R54 (Astra H2): on reconnect, a form on screen (typed values, or a Save in progress) is never replaced
    const keepForm = () => !!(opts && opts.keepForm) && S.view === 'form' && !!document.querySelector('#app form');
    let res;
    try { res = await call('/api/register/context'); }
    catch (e) {
      if (!here()) return;
      if (keepForm()) return;   // R54 (Astra H2): still no context: the form and its values stay; the next reconnect tries again
      // B4: only the register's own sign-in is dropped; a dashboard session in this tab stays (Back to dashboard is offered)
      if (e.code === 'no_register_role') { try { sessionStorage.removeItem(SKEY); } catch { } resetPersonState(); showLogin('This account has no register role. Ask the administrator.'); return; }
      // B7 (Astra H7): the register is switched off on this server, or limited to the people of a supervised trial
      if (REGISTER_SWITCH.has(e.code)) { try { sessionStorage.removeItem(SKEY); } catch { } resetPersonState(); showLogin(e.message); return; }
      // B3 (Astra M5): offline after a reload: an operator carries on from the shift kept on this tablet (at most 16 hours old)
      const kept = e.network || e.status >= 500 ? await Outbox.getContext(owner()).catch(() => null) : null;
      if (!here()) return;
      if (kept && kept.value && kept.value.ctx && kept.value.ctx.registerRole === 'Operator' && kept.value.ctx.userId === S.session.userId) {
        // R54 (Astra H3): a stint this tablet handed over is never restored as open (the Close retires it in the kept context too;
        // this also covers a context kept by an older build)
        const closed = await Outbox.closedVisits(owner()).catch(() => []);
        if (!here()) return;
        let ctx = kept.value.ctx;
        if (ctx.openShift) {
          try {
            if (closed.includes(ctx.openShift.id) || endedHere(ctx.openShift.id)) ctx = {...ctx,openShift:null};
          } catch { ctx = {...ctx,openShift:null}; }
        }
        Object.assign(S, { ctx, cal: kept.value.cal, catalogue: kept.value.catalogue || {}, models: kept.value.models || [], offline: kept.savedAt });
        $('who').textContent = `${S.ctx.displayName} · ${tr(roleLabel(S.ctx.registerRole))}`;
        $('signout').hidden = false; $('app').hidden = false;
        S.durable = await Outbox.durable();
        await operatorHome();
        return;
      }
      $('app').hidden = false;
      $('app').replaceChildren(el('section', { class: 'card' }, el('h2', { text: 'Cannot load the register' }), el('p', { text: e.message }),
        el('p', { text: 'Entries you save are kept on this tablet; the register opens once the server answers.' }),
        el('button', { class: 'btn primary', type: 'button', text: 'Try again', onclick: start })));
      return;
    }
    if (!here()) return;
    S.ctx = res.context; S.ctx.machineAssist=!!res.machineAssist; S.ctx.andonPreview=!!res.andonPreview; S.ctx.productionLinks=res.productionLinks||[]; I18N.oneLevel(!twoLevel()); S.cal = res.calendar; S.offline = null;
    dashboardLink();
    $('who').textContent = `${S.ctx.displayName} · ${tr(roleLabel(S.ctx.registerRole))}`;
    $('signout').hidden = false;
    const src = $('source'); src.textContent = tr(S.ctx.synthetic ? 'Synthetic data – not plant figures' : S.ctx.source); src.hidden = !S.ctx.synthetic;
    $('app').hidden = false;
    S.durable = await Outbox.durable();
    try { if (navigator.storage && navigator.storage.persist) await navigator.storage.persist(); } catch { }
    let [cat, models] = await Promise.all([call('/api/register/catalogue').catch(() => null), call('/api/register/models').catch(() => null)]);
    if (!here()) return;
    // R123: a list that could not be read keeps this person's last good one (in memory, or kept on the tablet for offline use); an
    // empty list never replaces it
    if (!cat || !models) {
      const same = S.mastersOf === S.session.userId;
      const kept = !same && S.ctx.registerRole === 'Operator' ? await Outbox.getContext(owner()).catch(() => null) : null;
      if (!here()) return;
      const last = same ? S : kept?.value?.ctx?.userId === S.session.userId ? kept.value : {};
      cat = cat || last.catalogue; models = models || last.models;
    }
    S.catalogue = cat || {}; S.models = models || []; S.mastersOf = S.session.userId;
    if (S.ctx.registerRole === 'Operator') {
      await keepContext();
      if (!here()) return;
      if (keepForm()) { flush(); return; }   // R54 (Astra H2): the open form keeps its values; its Save checks the stint it was opened for
      await operatorHome(); flush();
      if (here()) { gpBanner(); ocBanner(); }
    }
    else if (!isoDay(S.cal?.productionDate)) {
      // Fable R82 L1/L2: every reviewer and Management screen needs the production day. The note names the button it means, and a
      // retry that fails again puts the focus back on that button
      const again = el('button', { type: 'button', class: 'btn', text: 'Try again', onclick: () => { S.dayRetry = true; start(); } });
      $('app').replaceChildren(el('section', { class: 'card' },
        el('p', { class: 'note bad', role: 'alert', text: 'The production day could not be read. Press Try again.' }), again));
      if (S.dayRetry) { S.dayRetry = false; again.focus(); }
    }
    else { S.q = defaultQuery(); go(hashView() || (S.ctx.registerRole === 'Management' ? 'morning' : 'review')); }
  }
  /** M5: keep this person's shift context on the tablet for an offline reload (never another person's; removed at sign-out). */
  async function keepContext() {
    if (!S.session || !S.ctx || S.ctx.registerRole !== 'Operator') return;
    try { await Outbox.putContext(owner(), { ctx: S.ctx, cal: S.cal, catalogue: S.catalogue, models: S.models }); } catch { }
  }
  // R55 (plant, 7 Dec): with two-level review the roles read as the plant names them (maker, verifier, approver)
  // Explicit one-level legacy contexts remain supported. A missing level cannot
  // grant direct approval when the confirmed workflow is in force.
  const twoLevel = () => !!S.ctx && (S.ctx.confirmedRules === true || S.ctx.approvalLevels >= 2);
  const roleLabel = r => (twoLevel()
    ? { Operator: 'Quality maker', QualityManager: 'Section Incharge (verifier)', PlantQualityManager: 'HOD (approver)', Management: 'Management (read only)' }
    : { Operator: 'Operator', QualityManager: 'Quality Manager', PlantQualityManager: 'Plant Quality Manager', Management: 'Management (read only)' })[r] || r;

  // ---------------------------------------------------------------- dialog
  /** A modal question. Resolves to the form's values (object) on OK, or null on cancel. */
  function ask({ title, body, okText = 'OK', okClass = 'primary', validate, noCancel = false }) {
    if (dlgDone) dlgDone(null);   // one question at a time
    const d = $('dlg'), form = $('dlgForm'), visit = S.visit;
    setText($('dlgTitle'), tr(title)); titleHeading($('dlgTitle')); $('dlgBody').replaceChildren(...body); $('dlgCancel').textContent = tr('Cancel'); $('dlgCancel').hidden = noCancel;
    const ok = $('dlgOk'); ok.textContent = tr(okText); ok.className = 'btn ' + okClass; ok.disabled = false;
    return new Promise(resolve => {
      // B6 (Astra M1): an answer given after the person on the tablet changed is no answer
      const done = v => { dlgDone = null; form.removeEventListener('submit', onSubmit); $('dlgCancel').removeEventListener('click', onCancel); d.removeEventListener('cancel', onCancel); if (d.open) d.close(); resolve(visit === S.visit ? v : null); };
      dlgDone = done;
      const onCancel = ev => { ev.preventDefault(); if (!busy) done(null); };
      // R69 (Astra R68 H2): `validate` may answer later (a promise): the form stays open, its OK button off, until it has; an
      // error it names keeps the form open with that error (what it guards is then never done)
      let busy = false;
      const onSubmit = async ev => {
        ev.preventDefault();
        if (busy) return;
        const values = Object.fromEntries(new FormData(form).entries());
        let msg = validate ? validate(values) : null;
        if (msg && typeof msg.then === 'function') {
          busy = true; ok.disabled = true;
          try { msg = await msg; } catch { msg = 'Nothing was done. Try again.'; }
          busy = false; ok.disabled = false;
          if (dlgDone !== done) return;   // closed meanwhile (another person, another question)
        }
        if (msg) { const e = $('dlgBody').querySelector('.error') || $('dlgBody').appendChild(el('p', { class: 'error', role: 'alert' })); e.textContent = tr(msg); return; }
        done(values);
      };
      form.addEventListener('submit', onSubmit); $('dlgCancel').addEventListener('click', onCancel); d.addEventListener('cancel', onCancel);
      d.showModal();
      const first = $('dlgBody').querySelector('input, select, textarea'); (first || ok).focus();
    });
  }

  // ---------------------------------------------------------------- names
  const stationOf = code => (S.ctx.stations || []).find(s => s.code === code);
  function machineName(id) {
    if (id === null || id === undefined) return '';
    for (const s of S.ctx.stations || []) { const m = s.machines.find(x => x.id === id); if (m) return m.code; }
    const m = (S.ctx.shopMachines || []).find(x => x.id === id); return m ? m.code : T('machine {0}', id);
  }
  const personName = id => ((S.ctx.people || []).find(p => p.id === id) || {}).displayName || (S.session && id === S.session.userId ? S.ctx.displayName : T('user {0}', id));
  const modelOf = id => S.models.find(m => m.id === id);
  const dieName = id => { for (const m of S.models) { const d = m.dies.find(x => x.id === id); if (d) return `${m.modelName} ${d.cavityNo}`; } return id ? T('die {0}', id) : ''; };
  const dieCavity = (modelId, dieId) => { const m = modelOf(modelId); const d = m && m.dies.find(x => x.id === dieId); return d ? d.cavityNo : null; };
  const stageLabel = s => tr(({ GDC: 'GDC (casting)', PO: 'Post Operations', RCM: 'RCM (casting rework)', MC: 'Machining', PT: 'Pre-treatment', FI: 'Final inspection', HT: 'Heat treatment', LEAK: 'Leak test', REWORK: 'Rework', STORE: 'Store', CUSTOMER: 'Customer' })[s] || s);   // R82 (Fable check 1): the chosen label is translated
  const stockTiming = value => tr(value === 'Opening' ? 'Start of production day' : value === 'Closing' ? 'End of production day' : 'During the shift');
  const reworkStageLabel = s => tr(({ GDC: 'RCM (casting)', MC: 'Machining', PT: 'Pre-treatment', FI: 'Final', G12: 'Rework 1–2', G3A: 'Rework 3A', G3B4: 'Rework 3B–4', G5: 'Rework 5' })[s] || s);   // R82 (Fable check 1): the chosen label is translated
  // R59: the six booking points, the review groups and the rework groups come with the context (configuration); these are the
  // plant's 8 Dec layout, used when a context saved by an earlier version has none
  const POINTS0 = [{ code: '1', name: 'GDC', stage: 'GDC', categories: ['WarmUp', 'Casting'], reviewGroup: 'GDC+PO', reworkGroup: 'G12' },
    { code: '2', name: 'Post Operations', stage: 'PO', categories: ['Casting'], reviewGroup: 'GDC+PO', reworkGroup: 'G12' },
    { code: '3A', name: 'Machining MR', stage: 'MC', categories: ['MR', 'Setting'], reviewGroup: 'MR+CRAM', reworkGroup: 'G3A' },
    { code: '3B', name: 'Machining CRAM', stage: 'MC', categories: ['CRAM'], reviewGroup: 'MR+CRAM', reworkGroup: 'G3B4' },
    { code: '4', name: 'PT CRAM', stage: 'PT', categories: ['CRAM'], reviewGroup: 'PT+FI', reworkGroup: 'G3B4' },
    { code: '5', name: 'FI CRAM', stage: 'FI', categories: ['CRAM'], reviewGroup: 'PT+FI', reworkGroup: 'G5' }];
  const layoutOf = () => (S.ctx && S.ctx.layout && S.ctx.layout.bookingPoints && S.ctx.layout.bookingPoints.length ? S.ctx.layout : { bookingPoints: POINTS0, reviewGroups: [], reworkGroups: [] });
  const pointsAt = stage => layoutOf().bookingPoints.filter(b => b.stage === stage);
  const catsAt = stage => { const c = []; pointsAt(stage).forEach(b => b.categories.forEach(x => { if (!c.includes(x)) c.push(x); })); return c; };
  const pointFor = (stage, cat) => pointsAt(stage).find(b => b.categories.includes(cat)) || null;
  const pointLabel = code => { const b = layoutOf().bookingPoints.find(x => x.code === code); return b ? T('Booking point {0} · {1}', b.code, tr(b.name)) : T('Booking point {0}', code); };
  const isGroup = s => s === 'G12' || s === 'G3A' || s === 'G3B4' || s === 'G5';
  // R74 (plant rule): each welding operation is its own booking. Welding is, as on the server (WeldRules), a matrix operation code of
  // the server's welding list (WELD unless configured) or the earlier stages' "Welding"; RCM welding (group 1–2) included
  const oneWeld = () => !!(S.ctx && S.ctx.oneWeldPerBooking);
  const weldCodes = () => (S.ctx && Array.isArray(S.ctx.weldingOperations) && S.ctx.weldingOperations.length ? S.ctx.weldingOperations : ['WELD']);
  const isWelding = p => !!p && (isGroup(p.reworkStage) ? weldCodes().includes(p.reworkOperation) : p.reworkOperation === 'Welding');
  /** an earlier booking of several welds in one booking (before per-weld booking): kept as booked, never split */
  const weldAggregate = p => isWelding(p) && Number.isInteger(p.operations) && p.operations > 1;
  /** R59: PO, PT and FI book no machine on a reject (PT and FI record when the wheel was cast instead). */
  const makerFlow = () => S.ctx?.makerWorkflow === true;
  const confirmedRules = () => S.ctx?.confirmedRules === true;
  const autoDetect = () => S.ctx?.automaticDetection ?? traceRequired();
  const traceRequired = () => S.ctx?.stageTraceability === true;
  const noMachineStage = s => ['PO','PT','FI'].includes(s);
  /** R59: the catalogue version a station's lists come from (kept with each booking; a later catalogue never rewrites it). */
  const catVersion = code => (S.catalogue[code] || []).reduce((a, o) => Math.max(a, o.catalogueVersion || 0), 0) || null;
  // Astra R82 (thirteenth review) L1: an operation the catalogue no longer lists is shown by its code, an identifier kept as stored
  // (idText), never put in Title Case; a name found in the catalogue is a label, shown in Title Case in a heading
  const opName = (group, op) => { for (const l of Object.values(S.catalogue || {})) { const o = (l || []).find(x => x.category === 'ReworkOperation' && x.stage === group && x.operation === op); if (o) return o.name; } return idText(op); };
  const numbered = o => (o.optionNo ? o.optionNo + '. ' : '') + o.name;
  const catLabel = c => tr(({ WarmUp: 'Warm-up', Setting: 'Machine setting usage', Casting: 'Casting defect', MR: 'Machining defect (MR)', CRAM: 'Casting defect found after casting (CRAM)' })[c] || c);   // R82 (Fable check 1): the chosen label is translated
  /** R82 (Fable check 7): a review group's defect: a category code the server sends as the defect is shown by its label. */
  const defectLabel = g => g.kind === 'Rejection' ? (g.defect && !['WarmUp', 'Setting', 'Casting', 'MR', 'CRAM'].includes(g.defect) ? g.defect : catLabel(g.category || g.defect)) : g.defect || kindLabel(g.kind);
  const kindLabel = k => tr(({ Production: 'Production count', Rejection: 'Reject', Rework: 'Rework', LeakTest: 'Leak test', Transfer: 'Transfer / return', WipCount: 'WIP count' })[k] || k);   // R82 (Fable check 1): the chosen label is translated

  /** One line title and detail lines describing an entry's payload, in floor words. */
  // R128 L22: what a correction changed, in the words of the form: never a field name of the program or the number of a die
  const FIELD_NAMES = { machineId: 'Machine', modelId: 'Model', dieId: 'Cavity', quantity: 'Quantity', category: 'Category', detectionStage: 'Found at', sourceStage: 'Made at', defect: 'Defect', produced: 'Production count',
    castingCell: 'Casting cell', castingDate: 'Casting date', castingShift: 'Casting shift', detectedLocal: 'Detected at', detectionShift: 'Detection shift', detectionSource: 'Detection source', deviceCapturedAt: 'Tablet capture time',
    remarks: 'Remarks', wheelId: 'Wheel number', leakResult: 'Result', reworkStage: 'Rework stage', reworkOperation: 'Operation', operations: 'Operations', workLocation: 'Done at', bookingPoint: 'Booking point', fromLocation: 'From', toLocation: 'To',
    direction: 'Direction', wipLocation: 'Location', wipBoundary: 'Count time', countedQuantity: 'Counted quantity', holdTag: 'HOLD tag', cavityUnreadable: 'Cavity number could not be read', noRejectsConfirmed: 'Confirmed no rejects',
    grossMachining: 'Gross count', productionStage: 'Production stage', catalogueVersion: 'Catalogue version' };
  function changeValue(field, v) {
    if (v === null || v === undefined || v === '') return '–';
    if (/^(true|false)$/i.test(v)) return tr(/^t/i.test(v) ? 'Yes' : 'No');
    if (field === 'machineId') return machineName(Number(v));
    if (field === 'modelId') return (modelOf(Number(v)) || {}).modelName || T('model {0}', v);
    if (field === 'dieId') return dieName(Number(v));
    if (field === 'category') return catLabel(v);
    if (/^(detectionStage|sourceStage|workLocation|fromLocation|toLocation|wipLocation|productionStage)$/.test(field)) return stageLabel(v);
    if (field === 'castingDate') return fmtDate(v);
    if (field === 'detectedLocal') return localSaid(v);
    if (field === 'deviceCapturedAt') return fmtTimeSec(v);
    return /^\d+$/.test(v) ? fmtN(Number(v)) : /^(leakResult|direction|wipBoundary|detectionSource)$/.test(field) ? tr(v) : v;
  }
  const changesText = list => list.map(c => `${tr(FIELD_NAMES[c.field] || c.field)}: ${changeValue(c.field, c.before)} → ${changeValue(c.field, c.after)}`).join('; ');

  function describe(kind, p, pending) {
    if (!p || typeof p !== 'object' || Array.isArray(p)) return { title: UNREADABLE_BOOKING, heading: UNREADABLE_BOOKING, lines: [] };
    const lines = [];
    if(p.selectionTrace){
      const a=p.selectionTrace;
      lines.push([tr('Selection history'),tr(a.method==='qr'?'QR scan':a.method==='repeat'?'Repeated entry':'Machine selection'),a.origin||a.source,a.physicalTool&&T('Physical die {0}',a.physicalTool),a.mappingRevision&&T('Mapping {0}',a.mappingRevision),a.observed&&fmtTime(a.observed),a.counter,a.changed?tr('Changed'):null].filter(x=>x!=null).join(' · '));
    }
    const md = [p.modelId ? T('Model {0}', (modelOf(p.modelId) || {}).modelName || p.modelId) : null, p.dieId ? T('die {0}', dieCavity(p.modelId, p.dieId) || dieName(p.dieId)) : null].filter(Boolean).join(', ');
    let title = kindLabel(kind);
    // Astra R82 (eleventh review) M3, twelfth review L2: the identifying values put into the title (wheel number, machine code,
    // operation code) are marked where they are put in, so the heading keeps exactly those, and nothing else, as supplied
    // (a defect or operation name from the catalogue is a label, shown in Title Case; a machine the tablet does not know is said in words)
    const mc = p.machineId != null ? machineName(p.machineId) : null;
    const mcId = mc !== null && mc !== T('machine {0}', p.machineId) ? idText(mc) : mc;
    switch (kind) {
      case 'Production':
        title = p.produced === 0 ? T('Production · {0}: 0 (did not run)', mcId) : T('Production · {0}: {1}', mcId, fmtN(p.produced));
        if (md) lines.push(md);
        // Astra R82 (tenth review) M3: an entry whose history is ambiguous is not confirmed, so its saved choice is described neutrally
        if (p.noRejectsConfirmed === true) lines.push(tr(pending ? NO_REJECTS_PENDING : 'No rejects on this machine this shift (confirmed)'));
        break;
      case 'Rejection':
        title = T('Reject · {0} × {1}', catLabel(p.category) + (p.defect ? ': ' + p.defect : ''), fmtN(p.quantity));
        if (p.machineId) lines.push(T('Machine {0}', machineName(p.machineId)) + (md ? ' · ' + md : '')); else if (md) lines.push(md);
        if (p.cavityUnreadable) lines.push(tr('Cavity number could not be read'));
        lines.push(T('Found at {0}, made at {1}', stageLabel(p.detectionStage), stageLabel(p.sourceStage)) + (pointFor(p.detectionStage, p.category) ? ' · ' + pointLabel(pointFor(p.detectionStage, p.category).code) : ''));
        if (p.castingDate) lines.push(T('Cast on {0}', fmtDate(p.castingDate)) + (p.castingShift ? ' · ' + T('Shift {0}', p.castingShift) : ''));
        break;
      case 'LeakTest':
        // R79 (Astra R78 H1): only a recorded Pass reads as Pass; a missing or unknown result is said, never taken for Pass
        title = T(p.leakResult === 'Fail' ? 'Leak test · wheel {0} · Fail' : p.leakResult === 'Pass' ? 'Leak test · wheel {0} · Pass' : 'Leak test · wheel {0} · result not recorded', idText(p.wheelId));
        lines.push(p.machineId ? T('Cast {0} · tester {1}', p.castingDate ? fmtDate(p.castingDate) : '–', machineName(p.machineId)) : T('Cast {0}', p.castingDate ? fmtDate(p.castingDate) : '–'));
        break;
      case 'Rework':
        if (isGroup(p.reworkStage)) {
          // R59: booking point → operation → phenomenon, counted in operations (never wheels)
          title = T(p.operations === 1 ? 'Rework · {0} × {1} operation' : 'Rework · {0} × {1} operations', opName(p.reworkStage, p.reworkOperation), fmtN(p.operations));
          if (p.defect) lines.push(T('Phenomenon: {0}', p.defect));
          if (weldAggregate(p)) lines.push(T(WELD_AGGREGATE, fmtN(p.operations)));
          lines.push(pointLabel(p.bookingPoint) + ' · ' + reworkStageLabel(p.reworkStage) + (p.workLocation ? ' · ' + T('done at {0}', stageLabel(p.workLocation)) : ''));
        } else {
          title = T(p.operations === 1 ? 'Rework · {0} {1} × {2} operation' : 'Rework · {0} {1} × {2} operations', reworkStageLabel(p.reworkStage), idText(p.reworkOperation), fmtN(p.operations));
          if (p.defect) lines.push(T('Cause: {0}', p.defect));
          if (weldAggregate(p)) lines.push(T(WELD_AGGREGATE, fmtN(p.operations)));
        }
        break;
      case 'Transfer':
        title = T(p.direction === 'Return' ? 'Sent back · {0} from {1} to {2}' : 'Transfer · {0} from {1} to {2}', fmtN(p.quantity), stageLabel(p.fromLocation), stageLabel(p.toLocation));
        break;
      case 'WipCount':
        title = T('WIP count · {0}: {1}', stageLabel(p.wipLocation), fmtN(p.countedQuantity));
        lines.push(stockTiming(p.wipBoundary));
        break;
    }
    if (kind === 'Rework' && p.castingDate) {
      if (p.machineId) lines.push(T('Machine {0}', machineName(p.machineId)));
      if (md) lines.push(md);
      lines.push(T('Cast on {0}',fmtDate(p.castingDate)) + ' · ' + T('Shift {0}',p.castingShift));
    }
    if (p.castingCell) lines.push(T('Casting cell · {0}',p.castingCell));
    if (p.holdTag) lines.push(T('HOLD tag · {0}',p.holdTag));
    if (p.detectedLocal) lines.push(T('Found at {0} · plant time', localSaid(p.detectedLocal)));
    if (p.remarks) lines.push(T('Remarks: {0}', p.remarks));
    // `heading`: the title with its identifying values marked (for an h1–h3); `title`: the same words as plain text
    return { title: plainText(title), heading: title, lines };
  }

  // ---------------------------------------------------------------- the outbox: save on the tablet first, then send
  let flushing = false, retryTimer = null, backoff = 5000;
  function scheduleRetry() {
    clearTimeout(retryTimer);
    retryTimer = setTimeout(flush, backoff); backoff = Math.min(backoff * 2, 60000);
  }
  setInterval(() => { if (S.session) flush(); }, 30000);

  /** Saves an entry on the tablet (state "Saved on this tablet") and tries to send it at once. The id is the form's own
   *  (B3, Astra H3): pressing Save twice, or saving again after a storage error, keeps ONE entry. Throws when the tablet cannot
   *  store it (Astra H6): the caller keeps the values on screen and nothing is recorded. */
  /** R129: how far the tablet's clock stands from the server's at this moment, by the time that has passed since the shift was read. That does not
   *  need the network; it is kept with a new rejection, so that a clock which is put right before the sending can still be explained. */
  const clockAtSave = () => { const s = clockSamples.get(S.ctx); if (!s || visitPreview()) return 0; const d = Math.round(Date.now() - s.ms - (performance.now() - s.tick)); return clockWrong(d) ? d : 0; };
  async function saveEntry(entry, replaces) {
    // B10 (Astra M2): rev is this record's own revision token (a new one on every save); savedAt is only shown
    const item = { id: entry.id, draftId: entry.draftId, draftRevision:entry.draftRevision, owner: owner(), server: location.origin, userId: S.session.userId, visit: entry.visit !== undefined ? entry.visit : S.ctx.openShift ? S.ctx.openShift.id : null,
      kind: entry.kind, stationCode: entry.stationCode, shopId: replaces?.shopId ?? stationOf(entry.stationCode)?.shopId ?? null,
      productionDate: entry.productionDate, shiftCode: entry.shiftCode, payload: entry.payload,
      savedAt: new Date().toISOString(), offlineAtSave: !navigator.onLine || !!replaces || (!!S.offline && !!entry.payload.selectionTrace), rev: Outbox.newId(), state: 'saved', attempts: 0, lastError: null };
    const clockSeen = !replaces && entry.payload.detectionSource === 'tablet' ? clockAtSave() : 0; if (clockSeen) item.clockAtSave = clockSeen;
    const write = pastMark => replaces ? Outbox.replace(replaces.id, item, Outbox.revOf(replaces), pastMark) : Outbox.save(item, pastMark).then(() => true);
    const refused = (text, flag) => { const e = new Error(text); e.closing = true; e[flag] = true; return e; };
    // R54 (Astra H1): a NEW entry belongs to the stint its form was opened for. When that stint is no longer the one open here (it was
    // closed, or another stint was started at this station) nothing is saved: never under no stint, never under the newer one.
    if (entry.stintCheck) {
      const now = S.ctx && S.ctx.openShift ? S.ctx.openShift.id : null;
      if (item.visit === null || item.visit === undefined || item.visit !== now) {
        const closed = item.visit === null || item.visit === undefined ? [] : await Outbox.closedVisits(item.owner).catch(() => []);
        if (closed.includes(item.visit)) throw refused(HANDED_OVER, 'handedOver');
        throw refused(STINT_CHANGED, 'stintChanged');
      }
    }
    let done;
    try { done = await write(); }
    catch (x) {
      // B10 (Astra H3): a NEW entry of a stint this tablet handed over (a form left open across the handover) is never saved
      if (x && x.handedOver) throw refused(HANDED_OVER, 'handedOver');
      if (!(x && x.closing)) throw x;
      // B9 (Astra H3) / B10 (Astra H2): the shift is marked as being closed. While the Close that marked it is running (its tab holds
      // the close lock) nothing is saved. B11 (Astra H3): otherwise the server is asked about THAT Close (its number): done → the
      // stint is handed over; cancelled (never done) → the mark goes and the save is tried again; not seen yet (it may still arrive)
      // or no answer → nothing is saved until the person checks or cancels that Close. Never by the age of the mark, and never by
      // whether the shift still looks open.
      const how = await resolveCloseMark(item, x.mark);
      if (how === 'busy') throw refused(BUSY_SAVE, 'busy');
      if (how === 'pending') throw refused('Your Close of this shift has no answer from the server yet, so this entry was NOT saved. Your values are still here. On your shift screen, check that Close or cancel it, then save again.', 'pending');
      // B14 (Astra M4): the server's outcome is known but the tablet could not record it, or the answer was about another Close: the
      // person is told what is known (never "the server could not be reached"), the values stay, and the Close is checked on the shift screen
      // R53 (Fable UI/UX F05): what matters first ("not saved, values still here"), then the outcome, then the steps
      if (how === 'closed-unrecorded' || how === 'cancelled-unrecorded') {
        throw refused([tr('Not saved: your values are still here.'), closeOutcome(x.mark, how === 'closed-unrecorded'),
          tr('This tablet could not record that result. Press Cancel, press "Check the Close" on your shift screen, then save again.')].join(' '), 'unrecorded');
      }
      if (how === 'invalid') throw refused('The server\'s answer was about another Close, so this entry was NOT saved. Your values are still here. On your shift screen, press "Check the Close"; if this stays, show this screen to the Quality Manager.', 'invalid');
      if (how !== 'settled') throw refused('A Close of your shift on this tablet did not finish, and the server could not be reached to check it, so this entry was NOT saved. Your values are still here. Try again when the network works.', 'unknown');
      try { done = await write(); }
      catch (y) { if (y && y.handedOver) throw refused(HANDED_OVER, 'handedOver'); if (y && y.closing) throw refused(BUSY_SAVE, 'busy'); throw y; }
    }
    // B8 (Astra H2): the correction replaces the refused entry only if it is still that refused revision; a second form on it (another
    // tab, or a form left open) finds it already corrected and saves nothing
    // Astra R82 (fourteenth review) M2: "no" from the replace says only that the refused entry is no longer that revision on this
    // tablet (changed, gone or already corrected), never that this correction was saved
    if (!done) { const e = new Error('This entry has changed or is no longer on this tablet, so your correction was NOT saved. Press Cancel and check your entries before trying again. If you are unsure, ask the Quality Manager.'); e.stale = true; throw e; }
    // B9 (Astra H4): the toast, the send and the screen after a save are the caller's, and only while the same visit is on screen
    return item;
  }

  const HANDED_OVER = 'You handed over this shift at this station, so this entry was NOT saved. Your values are still here. If it belongs to this shift, start your shift again and save it; otherwise show it to the Quality Manager.';
  const STINT_CHANGED = 'The shift this form was opened for is no longer the one open on this tablet, so this entry was NOT saved. Your values are still here. Note them, press Cancel to see the shift open now, and enter them there only if they belong to it; otherwise show them to the Quality Manager.';
  const BUSY_SAVE = 'Your shift is being closed in another tab of this tablet, so this entry was NOT saved. Your values are still here. Wait a moment, then check whether your shift is still open.';
  const expiredOffline = o => o.state === 'refused' && !o.held && !o.ambiguous && o.code === 'offline_expired';
  function displayShop(id) {
    const shop = (S.ctx?.shops || []).find(x => x.id === Number(id));
    return shop?.name?.trim() || shop?.code || T('Shop {0}', id);
  }
  function shopLabel(shopId) {
    const shop = (S.ctx?.shops || []).find(s => s.id === shopId);
    return shop?.code || shop?.name;
  }
  function closeShop(mark) {
    return mark.shopLabel || shopLabel(mark.shopId) || (mark.shopId == null ? tr('Shop not recorded') : T('Shop {0}', mark.shopId));
  }
  function closeOutcome(mark, closed) {
    return T(closed ? 'Close completed for {0}, {1}, shift {2}.' : 'Close cancelled for {0}, {1}, shift {2}.', closeShop(mark), fmtDate(mark.productionDate), mark.shiftCode);
  }
  // R53 (Fable UI/UX F05): a step the operator can take (never "when storage is available", which they cannot judge)
  const recordCloseHint = () => tr('This tablet could not record the result. Press "Check the Close" again; if it stays, reload the register and press it again.');
  const CLOSE_LOCK = own => 'qr.register.close.' + own;
  /** True while a tab of this browser runs a Close of this person (it holds the close lock); null when the locks cannot be read. */
  async function closeRunning(own) {
    if (!hasLocks) return false;
    try { return new Set(((await navigator.locks.query()).held || []).map(l => l.name)).has(CLOSE_LOCK(own)); } catch { return null; }
  }
  /** B11 (Astra H3): what became of this person's Close with this number, asked of the server: 'closed' (done), 'cancelled' (never
   *  done; with cancel, the server records that it never will be), 'unknown' (not seen yet: it may still arrive), 'unavailable'.
   *  B12 (Astra H3): 'invalid': the answer named another Close or another stint; nothing is settled. A
   *  settled Close's mark is removed here (a closed one records its stint as handed over on this tablet). The request carries its
   *  owner's token and a time limit: it always finishes, also after a sign-out (B11, Astra M1). */
  async function settleClose(own, mark, cancel, sess) {
    let r;
    try { r = await outboxCall(`/api/register/shifts/close/${encodeURIComponent(mark.token)}/settle`, sess, { method: 'POST', body: { cancel: !!cancel } }); } catch { return 'unavailable'; }
    const o = r.status === 200 && r.body && typeof r.body === 'object' ? r.body.outcome : null;
    // B12 (Astra H3): the answer must name THIS Close (its number) and, for a Close that was done, the stint this mark is for;
    // an answer about another number, or a stint that is not this one, settles nothing: the mark stays and the person checks again
    if (o && (r.body.closeId !== mark.token || (o === 'Closed' && mark.visit !== null && mark.visit !== undefined && r.body.attendanceId !== mark.visit))) return 'invalid';
    // B13 (Astra M1): a Close that was done must also be THIS Close's shop, day and shift; a Cancelled answer that names a scope must
    // name this one. A contradictory answer settles nothing
    if (o === 'Closed' && !sameScope(r.body, mark, true)) return 'invalid';
    if (o === 'Cancelled' && !sameScope(r.body, mark, false)) return 'invalid';
    // B13 (Astra M2): the server's outcome is known, but the tablet must record it (remove the mark) before it is settled here; if it
    // cannot write, the Close stays on the screen with its number and "Check the Close", and the person is told both facts
    if (o === 'Closed') { rememberEnd(mark.visit || r.body.attendanceId,'closed'); try { await Outbox.endClose(own, mark.token, mark.visit !== null && mark.visit !== undefined ? mark.visit : r.body.attendanceId || null); } catch { return 'closed-unrecorded'; } return 'closed'; }
    if (o === 'Cancelled') { try { await Outbox.endClose(own, mark.token); } catch { return 'cancelled-unrecorded'; } return 'cancelled'; }
    return o === 'Unknown' ? 'unknown' : 'unavailable';
  }
  /** B13 (Astra M1): an answer about a Close names the shop, day and shift that Close asked for (strict: every one must be there and
   *  match; otherwise only the ones it names must match). A mark saved before B13 has no shop: its day and shift are compared. */
  function sameScope(b, mark, strict) {
    const has = v => v !== null && v !== undefined;
    if (strict && !(has(b.productionDate) && has(b.shiftCode) && (has(b.shopId) || !has(mark.shopId)))) return false;
    if (has(b.productionDate) && b.productionDate !== mark.productionDate) return false;
    if (has(b.shiftCode) && b.shiftCode !== mark.shiftCode) return false;
    if (has(b.shopId) && has(mark.shopId) && b.shopId !== mark.shopId) return false;
    return true;
  }
  /** B10 (Astra H2) / B11 (Astra H3): a Close's mark found by a save. 'busy': the Close that set it is still running (its tab holds
   *  the close lock). Otherwise that Close is asked about by its number: 'settled' (done or cancelled: its mark is gone, the save is
   *  tried again and finds whether the stint was handed over), 'pending' (not seen by the server yet), 'unknown' (no answer).
   *  B14 (Astra M4): 'closed-unrecorded' / 'cancelled-unrecorded' (the server's outcome is known; the tablet could not record it) and
   *  'invalid' (the answer was about another Close) are passed on as they are, never as "no answer". */
  async function resolveCloseMark(item, mark) {
    const running = await closeRunning(item.owner);
    if (running !== false) return 'busy';
    const s = await settleClose(item.owner, mark, false, S.session);
    return s === 'closed' || s === 'cancelled' ? 'settled' : s === 'unknown' ? 'pending'
      : s === 'closed-unrecorded' || s === 'cancelled-unrecorded' || s === 'invalid' ? s : 'unknown';
  }

  /** The payload with empty fields left out and keys in order, to compare what was sent with what the server holds. */
  const canon = p => {
    function ordered(v,trace=false){
      if(Array.isArray(v))return v.map(x=>ordered(x));
      if(!v || typeof v!=='object')return v;
      const fields=Object.keys(v).sort().filter(k=>!(trace && k==='proof') &&
        v[k]!=null && v[k]!=='' && v[k]!==false);
      return Object.fromEntries(fields.map(k=>[k,ordered(v[k],k==='selectionTrace')]));
    }
    return JSON.stringify(ordered(p||{}));
  };
  /** Astra R82 (eighth review) M1, M2: ONE assessment of the server's history of an entry, used by the send's receipt, the look-up
   *  (reconcile), the settlement (retire) and the operator's refresh alike: exactly one original record (version 1) and exactly one
   *  record of the current version, each with a payload. Anything else (two originals, two current versions, no current version
   *  number) is an ambiguous history: { ok: false }, which never removes the tablet copy and never says "a different entry". */
  function historyOf(sub) {
    const obj = x => !!x && typeof x === 'object' && !Array.isArray(x);
    if (!obj(sub) || !Array.isArray(sub.versions) || !posInt(sub.currentVersion)) return { ok: false };
    const firsts = sub.versions.filter(v => obj(v) && v.versionNo === 1), currents = sub.versions.filter(v => obj(v) && v.versionNo === sub.currentVersion);
    if (firsts.length !== 1 || currents.length !== 1 || !obj(firsts[0].payload) || !obj(currents[0].payload)) return { ok: false };
    return { ok: true, first: firsts[0], current: currents[0] };
  }
  /** B3 (Astra H7): the server holds THIS entry: same id, same person, same action, place, day, shift and content. */
  function holdsEntry(sub, it, userId) {
    if (!sub || sub.submissionId !== it.id || sub.createdBy !== userId) return false;
    if (sub.kind !== it.kind || sub.stationCode !== it.stationCode || sub.productionDate !== it.productionDate || sub.shiftCode !== it.shiftCode) return false;
    // Astra R82 (seventh review) M2: exactly ONE original record (version 1). Two version-1 records are an ambiguous history: R82
    // compared the first listed, so with quantities 3 and 8 the order of the answer decided whether the tablet copy was removed.
    // Eighth review M2: and exactly one record of the current version (historyOf). A legitimate amendment (one version 2 that
    // differs) still clears the tablet copy: what the tablet sent is the ORIGINAL, compared with the one version 1.
    const h = historyOf(sub);
    return h.ok && canon(h.first.payload) === canon(it.payload);
  }
  /** Astra R82 (eighth review) M1: the server's answer names this entry but its history is ambiguous. Not an answer: the entry stays
   *  awaiting under its own number, never offered for correction under a new number or discarded as though disproved. */
  // Ninth review: Astra's wording (the assessment also covers a missing record or payload, not only two versions), with the way out:
  // the entry number for the Quality Manager
  const AMBIGUOUS_HISTORY = 'This entry cannot be confirmed because its version history is unclear. It is saved on this tablet and will be checked again. Do not enter it again. Show this entry number to the Quality Manager.';
  /** Astra R82 (tenth review) M3: the saved "No rejects" of an entry whose history is ambiguous (it is not confirmed). */
  // Astra R82 (eleventh review), answer 3: the option is quoted, as on the form
  const NO_REJECTS_PENDING = '"No rejects" was selected when this entry was saved. Confirmation is pending.';
  /** Astra R82 (ninth review) M2: an entry of this tablet whose server history was found ambiguous (`ambiguous`, kept until the server
   *  answers it either way). It is shown once, as this tablet's own card with its number and the explanation, never hidden behind the
   *  server's copy of the same number, and counted in no figure. */
  const ambiguousLocal = o => !!o && o.ambiguous === true && o.state !== 'refused';
  /** Astra R82 (tenth review) M1: the signed-in operator's own entries with an ambiguous history (lower-case IDs), whatever screen is
   *  shown. Every operator screen leaves their server copies out (the shift list, the returned bookings on the shift screen and on
   *  the start screen, also when repeated in the returned answer) and offers no Correct and no rebook for them. */
  const ambiguousIds = () => { const me = owner(); return new Set((S.outbox || []).filter(o => o.owner === me && ambiguousLocal(o) && typeof o.id === 'string').map(o => o.id.toLowerCase())); };
  /** Astra R82 (eleventh review) M2: what the tablet says when it could not read its own saved entries, so a correction or rebook
   *  could not be checked. The form (or the kept request) stays; nothing is sent until a fresh read succeeds. */
  const CANNOT_CHECK = 'This tablet could not check the saved entry. Nothing was sent. Try again or ask the Quality Manager.';
  // Astra R82 (twelfth review) M1: a rebook cancelled after its request was kept: nothing was sent, and the request keeps its number
  const CANCELLED_KEPT = 'Cancelled. Nothing was sent. The request is kept on this tablet under "Pending rebooks".';
  /** Astra R82 (tenth review) M1: read again from this tablet's storage just before a correction or a rebook of `id` is opened or sent
   *  (another tab may have marked it since the screen was drawn); the read is kept as the current outbox while the same visit is on
   *  screen. Astra R82 (eleventh review) M2: three outcomes. 'clear' only from a successful fresh read that does not hold the
   *  operator's own entry `id` as ambiguous; 'ambiguous' when it does; 'unknown' when the read failed (the outbox last read is kept
   *  for showing what was known, never as proof that the entry is still clear). */
  async function ambiguityNow(id) {
    if (typeof id !== 'string' || !S.session) return 'unknown';
    const sess = S.session, v0 = S.visit, me = owner();
    let list = null;
    try { list = await Outbox.forOwner(me); } catch { list = null; }
    if (!Array.isArray(list)) return 'unknown';
    if (S.session === sess && S.visit === v0) S.outbox = list;
    return list.some(o => o.owner === me && ambiguousLocal(o) && typeof o.id === 'string' && o.id.toLowerCase() === id.toLowerCase()) ? 'ambiguous' : 'clear';
  }
  const ambiguousHistory = (sub, it) => !!sub && typeof sub === 'object' && sub.submissionId === it.id && Array.isArray(sub.versions) && !historyOf(sub).ok;

  /** Sends every waiting entry of the signed-in person, in the order saved, each with its own id. B3 (Astra H1): the batch is
   *  bound to the person who started it: it is sent with their token, stops the moment the person on the tablet changes, and
   *  says nothing on the next person's screen. */
  // B6 (Astra H1): one tab of this browser sends at a time (Web Locks: the lock is released when its tab closes). A second tab
  // waits and tries again, so it never resends an entry whose first send is still on its way from the other tab.
  const OUTBOX_LOCK = 'qr.register.outbox';
  async function flush() {
    if (S.halt || flushing || !S.session) return;
    if (navigator.onLine === false) { renderOutboxCount(); return; }   // no network: entries stay "Saved on this tablet"; the online event sends them
    const sess = S.session;
    let changed = false;
    if (!hasLocks) changed = await flushLocked();
    else {
      flushing = true; let ran = false;
      try { await navigator.locks.request(OUTBOX_LOCK, { ifAvailable: true }, async lock => { if (!lock) return; ran = true; flushing = false; changed = await flushLocked(); }); }
      catch { }
      finally { if (!ran) { flushing = false; if (S.session) scheduleRetry(); } }
    }
    // B7 (Astra H2): the lock is released BEFORE the screen is refreshed. Nothing that a sign-out can drop (a screen request) is
    // awaited while it is held: the sends and look-ups carry their owner's token and a time limit, so the lock is always released.
    if (S.session !== sess) { if (S.session) setTimeout(flush, 0); }   // the next person's own entries
    else if (changed && S.ctx && S.ctx.registerRole === 'Operator') refreshOperator().catch(() => { });
  }
  /** B6 (Astra H1) / B7 (Astra M2): a send claims its entry in ONE IndexedDB transaction (Outbox.claim) in every browser, with or
   *  without Web Locks: another tab skips an entry claimed less than CLAIM_MS ago. The claim only keeps tabs from sending at the
   *  same time; whether a send arrived is settled by the server (retire), never by a clock. */
  const CLAIM_MS = 120000, SEND_TIMEOUT_MS = 60000, LOOKUP_TIMEOUT_MS = 20000;
  const hasLocks = !!(navigator.locks && navigator.locks.request);
  // B7: with Web Locks, this tab holds a lock of its own for as long as it is open. A claim by a tab whose lock is gone (the tab was
  // closed or discarded during its send) is taken over at once instead of after CLAIM_MS; a claim by a tab without Web Locks, or
  // one still open, is always respected.
  const TAB_LOCK = t => 'qr.register.tab.' + t;
  let tabLive = false;
  if (hasLocks) try { navigator.locks.request(TAB_LOCK(TAB), () => { tabLive = true; return new Promise(() => { }); }).catch(() => { }); } catch { }
  async function claimEntry(id) {
    let c = await Outbox.claim(id, TAB, CLAIM_MS, null, tabLive);
    if (c && c.busy && c.locks && hasLocks) {
      // the claim was read first, then the locks: a tab that wrote the claim held its lock before it did, so if the lock is gone now
      // the tab is gone, and only that same claim is taken over
      let held = null; try { held = new Set(((await navigator.locks.query()).held || []).map(l => l.name)); } catch { }
      if (held && !held.has(TAB_LOCK(c.by))) c = await Outbox.claim(id, TAB, CLAIM_MS, { tab: c.by, at: c.at }, tabLive);
    }
    return c;
  }
  /** A request of the outbox, with its owner's token and a time limit (it is never dropped, and never waits for ever). */
  async function outboxCall(path, sess, opts = {}, ms = LOOKUP_TIMEOUT_MS) {
    const ctl = new AbortController(); const timer = setTimeout(() => ctl.abort(), ms);
    try { return await api(path, Object.assign({}, opts, { token: sess.token, signal: ctl.signal })); } finally { clearTimeout(timer); }
  }
  const SWITCHED_OFF = 'The register is switched off, or you are not on its list, just now. This entry is kept on this tablet and is sent again automatically; do not enter it again.';
  // R128 D13: a detection time the server refuses because the tablet's clock is wrong. What is measured is the difference between the two
  // clocks at that answer (the server's own Date header); the entry's time is never changed here
  const CLOCK_LIMIT = 120000, CLOCK_BEHIND = 300000;   // the server takes a time up to 5 minutes old, and none that is still to come
  const CLOCK_WAIT = 'The tablet clock is a little ahead of the server. This entry is kept and is sent again in a minute or two; do not enter it again.';
  const clockRefused = (it, r) => r.status === 400 && r.body && ['detection_time', 'detection_capture'].includes(r.body.code) && it.payload?.detectionSource === 'tablet'
    && !!it.payload.deviceCapturedAt && Number.isFinite(r.date);
  const clockEarly = (it, r) => clockRefused(it, r) ? Math.floor(Date.parse(it.payload.deviceCapturedAt) / 60000) * 60000 - r.date : 0;   // how far its time is still to come
  const clockOff = (it, r) => { if (!clockRefused(it, r)) return 0; const d = Date.now() - r.date; return d > CLOCK_LIMIT || d < -CLOCK_BEHIND ? d : 0; };
  /** R129: a clock that was wrong at Save and has been put right before the sending shows no difference at the answer. Then the one seen at Save
   *  counts: a clock behind as it is (elapsed time never runs fast), one ahead only when the entry's time is really still to come. Without one
   *  the entry says that its time cannot be put right here (`ahead: 0`): it is never a form that can only be refused again. */
  const clockCause = (it, r) => {
    const now = clockOff(it, r), early = clockEarly(it, r), kept = it.clockAtSave || 0; if (!clockRefused(it, r)) return null;
    if (now) return { ahead: now }; if (kept < -CLOCK_BEHIND) return { ahead: kept };
    return early > CLOCK_LIMIT ? { ahead: kept >= early ? kept : 0 } : null;
  };
  async function flushLocked() {
    if (flushing || !S.session) return false;
    const sess = S.session, own = owner(), mine = () => S.session === sess;
    flushing = true;
    let changed = false;
    // B7 (Astra M2) / B8 (Astra M1): every change after a send is made only while the entry still carries THIS send's claim (its
    // attempt token): a late answer never changes an entry that another send or a settle has finished since
    let tok = null;
    const update = (id, fn) => Outbox.update(id, tok, fn).catch(() => null);
    try {
      // B6 (Astra H3): a queue that cannot be read is tried again later; nothing is concluded from it
      let items; try { items = await Outbox.forOwner(own); } catch { if (mine()) scheduleRetry(); return changed; }
      // B9 (Astra H1): an entry an earlier version of the app sent and the server refused as out of date was not stored: it is sent
      // again, as stored, under its own number, by this version
      // B10 (Astra H1): never an entry inherited from B8 or older, held for a person to check
      const old = items.filter(o => o.state === 'refused' && !o.held && (o.code === 'app_out_of_date' && o.refusedApp !== APP_N   // R124: once for each app version, not at every wake
        || REGISTER_SWITCH.has(o.code)));   // R128 D12: refused for good by an earlier version while the register was off
      if (old.length) { for (const o of old) await Outbox.requeue(o.id, Outbox.revOf(o), own).catch(() => false); try { items = await Outbox.forOwner(own); } catch { if (mine()) scheduleRetry(); return changed; } }
      for (const queued of items) {
        if (!mine()) break;
        if (queued.held && queued.state !== 'refused') continue;   // B10 (Astra H1): sent only once a person pressed Send on it
        if (queued.state === 'refused') {
          if (queued.reused) continue;   // R128: the register said this number holds another action; a look-up compares less
          // a refused copy whose id the server holds after all (an earlier answer was lost) is not left on the tablet
          const found = await reconcile(queued, sess);
          if (found === 'held') { changed = true; if (mine()) toast('Entry received. Do not enter it again.'); }
          // Astra R82 (eighth review) M1: a copy refused as "a different entry" (by R82 or this tablet earlier) whose server history is
          // ambiguous was never disproved: it goes back to awaiting under its own number; Correct and Discard are no longer offered
          else if (found === 'ambiguous' && queued.code === 'receipt_mismatch' && await Outbox.requeue(queued.id, Outbox.revOf(queued), own).catch(() => false)) { changed = true; if (mine()) scheduleRetry(); }
          continue;
        }
        // B5 (Astra H1): the entry is marked "uncertain" on the tablet BEFORE it is sent, in the same transaction as the claim.
        // priorUnknown: an earlier send's outcome is unknown (uncertain from before).
        let c; try { c = await claimEntry(queued.id); } catch { if (mine()) scheduleRetry(); break; }
        if (!c) continue;                                       // gone: another tab settled it
        if (c.busy) { if (mine()) scheduleRetry(); continue; }  // another tab is sending it now
        const it = c.item, priorUnknown = c.priorUnknown; tok = c.token;
        changed = true; if (mine()) renderOutboxCount();
        let r;
        // An uncertain receipt still needs server reconciliation. Never re-time or drop a known bad capture.
        if (!priorUnknown && !it.everUncertain && it.clockAtSave < -CLOCK_BEHIND && it.payload?.detectionSource === 'tablet') {
          await update(it.id, x => Object.assign(x, { sending: null, state: 'refused', uncertain: false,
            clock: { ahead: it.clockAtSave }, code: 'detection_capture', refusedApp: APP_N,
            lastError: 'Check the tablet clock and start the current shift before saving.' }));
          if (mine()) toast('An entry was not accepted. Open it to correct it.');
          continue;
        }
        try { r = await outboxCall('/api/register/submissions', sess, { method: 'POST', body: { submissionId: it.id, savedAtUtc: it.savedAt || null, queued: !!it.offlineAtSave || it.attempts > 1 || Date.now()-Date.parse(it.savedAt)>60000,
          kind: it.kind, stationCode: it.stationCode, productionDate: it.productionDate, shiftCode: it.shiftCode, payload: it.payload, replacesSubmissionId: it.replaces || null, replacesAttemptId: it.attempt || null, attendanceId: it.visit || null, app: APP_N } }, SEND_TIMEOUT_MS); }
        catch {
          // B4 (Astra H6): no answer: the server may have taken it. Until the server says otherwise this entry is "uncertain"
          await update(it.id, x => { x.sending = null; x.unknownSince = x.unknownSince || x.lastTry; x.lastError = 'No answer from the server yet. It is sent again automatically.'; });
          if (mine()) scheduleRetry(); break;
        }
        if (r.status === 201 || r.status === 200) {
          const sub = r.body && r.body.submission;
          if (!completeEntry(sub, it)) {
            // B10 (Astra H4): a success without a complete receipt (201 {}) says the server took something, not what: the entry stays
            // awaiting confirmation under its own number and is sent again (the server answers a repeat with the stored entry). It is
            // never offered for correction under a new number on such an answer. Astra R82 (eighth review) M1: nor on a receipt whose
            // history is ambiguous (two originals, two current versions), said as such
            const amb = ambiguousHistory(sub, it), why = amb ? AMBIGUOUS_HISTORY : 'The server accepted it but did not confirm what it stored. It is checked again automatically; do not enter it again.';
            await update(it.id, x => { x.sending = null; x.state = 'awaiting'; x.unknownSince = x.unknownSince || x.lastTry; x.lastError = why; if (amb) x.ambiguous = true; });
            // Astra R82 (ninth review) M1: an ambiguous history belongs to THIS entry, not to the server or the network: it is checked
            // again later (with backoff) and the entries after it are still sent. A receipt that says nothing (201 {}) stops the batch.
            if (mine()) scheduleRetry();
            if (amb) continue;
            break;
          }
          if (holdsEntry(sub, it, sess.userId)) {
            await Outbox.del(it.id).catch(() => { }); backoff = 5000;
            if(mine()){
              const sent=r.status === 200 ? 'Entry received. Do not enter it again.' : twoLevel() ? 'Sent for verification.' : 'Submitted for approval.';
              const inline=document.querySelector('.guided137 .note.ok[role=status]');
              if(inline)inline.append(el('div',{text:sent}));else toast(sent);
            }
          } else {
            // B11 (Astra H2): a success that names a different entry is not believed on its own: the server is asked what it holds
            // under this number. Only a complete stored entry that differs is a mismatch (then a correction under a new number is
            // offered); anything else keeps the entry awaiting under its own number, sent again later.
            const found = await reconcile(it, sess);
            if (found === 'held') { changed = true; backoff = 5000; if (mine()) toast('Entry received. Do not enter it again.'); continue; }
            if (found === 'mismatch') await update(it.id, x => {   // the server holds another entry under this number: kept, never marked received
              Object.assign(x, { sending: null, state: 'refused', uncertain: false, unknownSince: null, ambiguous: false, code: 'receipt_mismatch', lastError: NOT_SAVED_REUSED });
            });
            else {
              const amb = found === 'ambiguous', why = amb ? AMBIGUOUS_HISTORY : 'The server accepted it but did not confirm what it stored. It is checked again automatically; do not enter it again.';
              await update(it.id, x => { x.sending = null; x.state = 'awaiting'; x.unknownSince = x.unknownSince || x.lastTry; x.lastError = why; if (amb) x.ambiguous = true; });
              // Astra R82 (ninth review) M1: as above, the entries after an ambiguous one are still sent
              if (mine()) scheduleRetry();
              if (amb) continue;
              break;
            }
          }
        } else if (r.status === 401) { await update(it.id, x => { x.sending = null; }); if (mine()) sessionExpired(); break; }
        else if (r.status === 503 && r.body?.code === 'snapshot_unavailable') {
          await update(it.id, x => { x.sending=null; x.lastError=problem(r); });
          if (mine()) scheduleRetry();
          continue;
        }
        else if (r.body && r.body.code === 'shift_calendar_unavailable') {
          // R65 (Astra R64 M3): the shift table could not be read just now (503; a 400 from an R64 server says the same): nothing was
          // recorded and nothing is wrong with the entry. It stays queued under its own number and is sent again later, never refused.
          await update(it.id, x => { x.sending = null; x.lastError = T('{0} It is sent again automatically; do not enter it again.', problem(r)); });
          if (mine()) scheduleRetry(); break;
        }
        else if (r.status >= 500 || r.status === 429 || r.status === 408 || (r.body && ['shift_busy', 'concurrent_change'].includes(r.body.code))) {   // R124: a database conflict stored nothing and is not a refusal
          // B5 (Astra H1): a server error (a 502 from a proxy after the server stored it, a 503) does not say the entry was not
          // stored: it stays uncertain, with its own id, and is sent again
          await update(it.id, x => { x.sending = null; x.unknownSince = x.unknownSince || x.lastTry; x.lastError = 'The server did not confirm it yet. It is sent again automatically; do not enter it again.'; });
          if (mine()) scheduleRetry(); break;
        }
        else if (r.status === 403 && r.body && REGISTER_SWITCH.has(r.body.code)) {
          // R128 D12: the register is off, or this person is off its list, just now. Nothing was stored and nothing is wrong with the
          // entry: it waits under its own number and is sent again
          await update(it.id, x => { Object.assign(x, { sending: null, lastError: SWITCHED_OFF }); if (!priorUnknown) Object.assign(x, { state: 'saved', uncertain: false }); });
          if (mine()) scheduleRetry(); break;
        }
        else if (r.status === 409 && r.body && r.body.code === ID_REUSED) {
          await update(it.id, x => Object.assign(x, { sending: null, state: 'refused', uncertain: false, unknownSince: null, ambiguous: false, reused: true, code: 'receipt_mismatch', lastError: NOT_SAVED_REUSED, refusedApp: APP_N }));
          if (mine()) toast('An entry was NOT saved. Open it to see why.');
        }
        else if (clockEarly(it, r) > 0 && clockEarly(it, r) <= CLOCK_LIMIT) {
          // R128 D13: the tablet clock is a little ahead: the same entry is taken as soon as the server's clock reaches its time
          await update(it.id, x => { Object.assign(x, { sending: null, lastError: CLOCK_WAIT }); if (!priorUnknown) Object.assign(x, { state: 'saved', uncertain: false }); });
          if (mine()) scheduleRetry(); continue;
        }
        else if (r.body && r.body.code === 'id_retired') {
          // B7 (Astra H1): the id was retired (this tablet settled it earlier, in another tab): it is not stored and never will be
          await update(it.id, x => Object.assign(x, { sending: null, state: 'refused', uncertain: false, retired: true, unknownSince: null, code: 'id_retired', lastError: problem(r) }));
          if (mine()) toast('An entry was not accepted. Open it to correct it.');
        }
        else {
          // A definite refusal. B7 (Astra H1, M1): when an earlier send's outcome is unknown, the refusal of this one does not say
          // whether that earlier one will still arrive. The server settles it under the id's lock (retire): either it holds the
          // entry (received), or the id is retired so that the earlier send is refused when it arrives. No clock decides it.
          const found = priorUnknown ? await settle(it, sess) : await reconcile(it, sess);
          if (found === 'held') { changed = true; if (mine()) toast('Entry received. Do not enter it again.'); continue; }
          // Astra R82 (eighth review) M1: the server holds this number with an ambiguous history: a refusal of this send does not
          // disprove the entry, so it stays awaiting under its own number (never Correct under a new one, never Discard)
          if (found === 'ambiguous') {
            await update(it.id, x => { x.sending = null; x.state = 'awaiting'; x.lastError = AMBIGUOUS_HISTORY; x.ambiguous = true; });
            if (mine()) scheduleRetry(); continue;
          }
          if (priorUnknown && found === 'unavailable') {
            await update(it.id, x => { x.sending = null; x.state = 'awaiting'; x.lastError = 'Awaiting confirmation: the server may already have this entry. It is checked again automatically; do not enter it again.'; });
            if (mine()) scheduleRetry(); continue;
          }
          await update(it.id, x => Object.assign(x, { sending: null, state: 'refused', uncertain: false, unknownSince: null, ambiguous: false, everUncertain: x.everUncertain || priorUnknown, retired: x.retired || found === 'retired',
            lastError: found === 'mismatch' ? NOT_SAVED_REUSED : problem(r), ...(found !== 'mismatch' && clockCause(it, r) ? { clock: clockCause(it, r) } : {}),
            code: found === 'mismatch' ? 'receipt_mismatch' : r.body && r.body.code, refusedApp: APP_N }));
          if (mine()) toast(r.body?.code==='offline_expired' ? 'Expired entries stay here for review. They will not be sent again. Show their numbers to the Quality Manager.' : 'An entry was not accepted. Open it to correct it.');
        }
      }
    } finally { flushing = false; }
    return changed;
  }

  /** H7: looks the entry up by its id. When the server holds exactly this entry, the tablet copy is removed.
   *  B4 (Astra H6): the answer has four values, never a yes/no: 'held' (the server has exactly this entry; the copy is removed),
   *  'absent' (the server says it has no entry with this id), 'mismatch' (it holds something else under this id), and
   *  'unavailable' (no network, a server error, a refusal to answer, no answer in time): nothing is known, so nothing is concluded.
   *  Astra R82 (eighth review) M1: and 'ambiguous' (an entry under this number whose history lists two originals or two current
   *  versions): nothing is concluded either; the entry stays awaiting under its own number. */
  async function reconcile(it, sess) {
    let r;
    try { r = await outboxCall(`/api/register/submissions/${it.id}`, sess); } catch { return 'unavailable'; }
    if (r.status === 404) return 'absent';
    if (r.status !== 200) return 'unavailable';
    const sub = r.body && r.body.submission;
    // Astra R82 (eighth review) M1: an entry under this number with an ambiguous history is no answer either way ('ambiguous')
    if (ambiguousHistory(sub, it)) return 'ambiguous';
    // B9 (Astra M1): only a complete entry under this number is an answer; anything less says nothing
    if (!completeEntry(sub, it)) return 'unavailable';
    if (!holdsEntry(sub, it, sess.userId)) return 'mismatch';
    await Outbox.del(it.id).catch(() => { });
    return 'held';
  }
  /** B9 (Astra M1): the server's copy of an entry, complete enough to compare: this number, its person, place, day, shift and first version.
   *  B12 (Astra H2): REQUIRED is kept for the form's checks; completeness is judged on every field the tablet sent.
   *  B11 (Astra H2): and that first version carries every field this kind of entry requires (the ones the tablet sent): a receipt
   *  with an empty or partial payload says the server took something, not what, so it is never read as "a different entry". */
  const REQUIRED = { Production: ['machineId', 'produced', 'modelId', 'dieId'], Rejection: ['machineId', 'category', 'quantity', 'defect', 'modelId', 'dieId'], Rework: ['reworkStage', 'reworkOperation', 'defect', 'operations'],
    LeakTest: ['machineId', 'wheelId', 'castingDate', 'leakResult'], Transfer: ['fromLocation', 'toLocation', 'quantity'], WipCount: ['wipLocation', 'countedQuantity'] };
  const has = x => x !== null && x !== undefined && x !== '';
  const completeEntry = (sub, it) => {
    if (!(sub && sub.submissionId === it.id && Number.isInteger(sub.createdBy) && sub.kind && sub.stationCode && sub.productionDate && sub.shiftCode && Array.isArray(sub.versions))) return false;
    // Astra R82 (eighth review) M1: an ambiguous history (two originals, two current versions) is no complete answer: the caller
    // keeps the entry awaiting (R82 found it "different", offered Correct and booked the count twice under a new number)
    const h = historyOf(sub);
    if (!h.ok) return false;
    const first = h.first;
    // B12 (Astra H2): EVERY field the tablet sent (not only the required ones): a receipt or look-up that leaves out a remark the
    // tablet sent says the server took something, not what; it is never read as "a different entry" (that offered Correct and
    // stored the punch twice). The same fields as canon() compares.
    const p = it.payload || {}, need = Object.keys(p).filter(k => has(p[k]) && p[k] !== false);
    return need.every(k => has(first.payload[k]) && first.payload[k] !== false);
  };
  /** B7 (Astra H1): asks the server to settle an entry whose send may still arrive. Under the id's lock it answers with the entry
   *  ('held': the tablet copy is removed) or retires the id ('retired': a late send of it is refused, so the entry is definitely
   *  not in the register and can be corrected under a new id or discarded). 'mismatch' and 'unavailable' as in reconcile. */
  async function settle(it, sess) {
    let r;
    try { r = await outboxCall(`/api/register/submissions/${it.id}/retire`, sess, { method: 'POST', body: {} }); } catch { return 'unavailable'; }
    if (r.status === 409 && r.body && r.body.code === 'submission_id_reused') return 'mismatch';
    if (r.status !== 200 || !r.body || typeof r.body !== 'object') return 'unavailable';
    // B9 (Astra M1): the answer must say one of two things in full: the number is retired, or here is the complete entry held under
    // it. An empty or partial answer settles nothing: the entry stays waiting. A mismatch is only an explicit conflict (above) or a
    // complete entry under this number that is not this one.
    if (r.body.retired === true && !r.body.held) return 'retired';
    const sub = r.body.retired === false && r.body.held && r.body.held.submission;
    if (ambiguousHistory(sub, it)) return 'ambiguous';   // Astra R82 (eighth review) M1
    if (!completeEntry(sub, it)) return 'unavailable';
    if (!holdsEntry(sub, it, sess.userId)) return 'mismatch';
    await Outbox.del(it.id).catch(() => { });
    return 'held';
  }

  // Observe durable delivery transitions, including refusals that retain
  // the ID. Ignore retry bookkeeping. A failed read never clears a warning.
  let peerTimer;
  function watchPeerDelivery(node, rows, belongs = () => true, closeButton = null) {
    if (!node.isConnected || !S.session) return;
    clearTimeout(peerTimer);
    const who = S.session, visit = S.visit, me = owner(), view = S.view;
    const snapshot = items => JSON.stringify(items.filter(o => o.owner === me && belongs(o))
      .map(o => JSON.stringify([o.id, o.state, !!o.held, !!o.ambiguous, o.code])).sort());
    const shown = snapshot(rows);
    let stale = false;
    const current = () => node.isConnected && S.session === who && S.visit === visit && S.view === view;
    async function poll() {
      if (!current()) return;
      const local = await Outbox.forOwner(me).catch(()=>null);
      if (!current()) return;
      // Never replace an active confirmation or compete with its atomic close check.
      if (closeButton && ($('dlg')?.open || closeButton.dataset.checking)) {
        peerTimer=setTimeout(poll,1000);
        return;
      }
      const readable = Array.isArray(local);
      const changed = readable && snapshot(local) !== shown;
      // A redraw may need the network. Disable Close before starting it.
      if (!closeButton && !readable) {
        stale = true;
        node.dataset.readFailed='1';
        node.textContent = tr('The tablet could not check its saved entries');
        node.className = 'note warn';
      }
      if (closeButton && (!readable || changed)) {
        closeButton.disabled = true;
        stale = true;
        if (!readable && !node.querySelector('[data-peer-error]'))
          node.prepend(el('p', {class:'note bad', 'data-peer-error':'1', text:'The tablet could not check its saved entries'}));
      }
      if(readable && !closeButton && !changed && node.dataset.readFailed){
        renderOutboxCount();
        return;
      }
      if (readable && (changed || stale) && !$('dlg')?.open && !flushing) {
        // Read the updated handover summary even if some entries remain.
        // Skip flush so a redraw cannot send, retry, or close anything.
        if (view === 'handover') await renderOperatorHandover(true).catch(()=>{});
        else if (!S.online || S.offline) { S.outbox = local; renderShift(); }
        else await refreshOperator().catch(()=>{});
      }
      if (current()) peerTimer=setTimeout(poll,4000);
    }
    peerTimer=setTimeout(poll,4000);
  }

  function renderOutboxCount() {
    const n = $('outboxCount') || $('supportCount'); if (!n) return;
    if (n.id === 'outboxCount' && S.view === 'shift') watchPeerDelivery(n, S.outbox || []);
    // R53 (Fable UI/UX F11): an entry the server refused is not "not yet confirmed": it is said apart, in red, with what to do.
    // F12: offline, an empty queue says only that nothing waits here (whether the server has everything cannot be known offline)
    Outbox.forOwner(owner()).then(items => {
      delete n.dataset.readFailed;
      const expired = items.filter(expiredOffline).length;
      const refused = items.filter(o => o.state === 'refused' && !o.held).length - expired, waiting = items.length - refused - expired;
      const parts = [expired ? tr('Expired entries stay here for review. They will not be sent again. Show their numbers to the Quality Manager.') : '', refused ? Tn(refused, '{0} entry was not accepted by the server: correct it or discard it.', '{0} entries were not accepted by the server: correct or discard each.') : '',
        waiting ? Tn(waiting, '{0} entry on this tablet not yet confirmed by the server', '{0} entries on this tablet not yet confirmed by the server') : ''].filter(Boolean);
      n.textContent = parts.length ? parts.join(' ') : tr(S.online && !S.offline ? 'Every entry has reached the server' : 'Nothing waits to be sent from this tablet');
      if (expired && n.id === 'supportCount' && S.view === 'start')
        n.append(...items.filter(expiredOffline).map(o => idView('Entry number:', o.id)));
      n.className = refused || expired ? 'note bad' : waiting ? 'note warn' : 'note';
    }, () => { n.dataset.readFailed='1'; n.textContent = tr('The tablet could not check its saved entries'); n.className = 'note warn'; });   // B6 (Astra H3): unknown, never "all sent"
  }
  /** R53 (Fable UI/UX F33): a one-time note on the shift screen (an action the tablet did not carry out, and why). */
  function shiftNote() {
    const n = S.shiftNote; S.shiftNote = null;
    return n && n.visit === S.visit ? el('p', { class: 'note ' + (n.kind || 'warn'), role: 'alert', text: n.text }) : null;
  }

  // ---------------------------------------------------------------- operator
  const shiftKey = () => S.ctx.openShift ? { date: S.ctx.openShift.productionDate, shift: S.ctx.openShift.shiftCode, station: S.ctx.openShift.stationCode } : null;

  async function operatorHome() {
    // Astra R82 (eleventh review) L1: with no open shift the Start screen is drawn only after this operator's saved entries are read
    // (as the shift screen does), so its "Returned to me" list never offers Correct or rebook on an entry held as ambiguous. A failed
    // read keeps what was read before; each action still checks again when pressed
    if (!S.ctx.openShift || !stationOf(S.ctx.openShift.stationCode)) {
      const sess = S.session, v0 = S.visit, own = owner();
      const [, local] = await Promise.all([loadReturned(), Outbox.forOwner(own).catch(() => null)]);
      if (S.session !== sess) return;
      if (Array.isArray(local) && S.visit === v0) S.outbox = local;
      renderStart(); return;
    }
    await refreshOperator(true);
  }

  /** R57 (Astra R56 H3): every booking of this person returned for correction, whatever day or shift it was booked for. A booking
   *  returned after the handover is corrected (or booked again) from here, from Start or from the active shift, without starting
   *  the old shift again. The server lists only the signed-in maker's own bookings. */
  const RETURNED_LIMIT = 200;
  let sweeping = null;
  // Astra R82 (thirteenth review) M1: an ordinary Save that failed after the person left its form (Cancel, or another screen). Nothing
  // of it was saved or sent; the person is asked to enter it again.
  // Astra R82 (fourteenth review) M1, M2, L1: each warning is a separate exception record that names the entry (its kind and values),
  // the station, production day and shift it was opened for, whether it was a new entry or a correction, and when Save was pressed
  // (taken at the press, not at the failure). Its instruction says what to do for that case: a new entry is entered again only in
  // the shift shown; a correction is made again on the original entry; a correction whose entry changed or is gone sends the person
  // to check their entries first. It never makes a booking and is never sent or retried.
  // Kept on this tablet (best effort, localStorage) for this person on this server only, so a language switch, a reload or the
  // same person signing in again shows it again; another person never sees it. Sign-out clears it from memory (resetPersonState).
  // When the tablet cannot keep it, the card says so and asks for the paper slip now. The shift's handover shows it and keeps
  // "Close my shift" off until the person says it was entered again or recorded on paper (with the Quality Manager informed).
  const NOT_SAVED_LEFT = 'This entry was not saved or sent. Enter it again only in the shift shown here. If that shift has ended, or the problem continues, write it on the paper slip and inform the Quality Manager.';
  const NOT_SAVED_LEFT_SHIFT = 'This entry was not saved or sent, because the shift it was opened for was being closed, was handed over or was changed while it was saved. Enter it again only in the shift shown here; if that shift has ended, or you are not sure, write it on the paper slip and inform the Quality Manager.';
  const NOT_SAVED_LEFT_RELOAD = 'This entry was not saved or sent, because a newer version of the register was opened on this tablet. Reload this page, then enter it again only in the shift shown here. If that shift has ended, write it on the paper slip and inform the Quality Manager.';
  const NOT_SAVED_LEFT_FIX = 'This correction was not saved or sent. The entry it corrects is still on this tablet; please correct it again. If the problem continues, write it on the paper slip and inform the Quality Manager.';
  const NOT_SAVED_FIX_SHIFT = 'This correction was not saved or sent, because the shift of the entry was being closed or was handed over while it was saved. Find the original entry on this tablet and correct it again. If you cannot find it, write it on the paper slip and inform the Quality Manager.';
  const NOT_SAVED_FIX_RELOAD = 'This correction was not saved. Reload the register, find the original entry and correct it again. If you cannot find it, ask the Quality Manager.';
  const NOT_SAVED_FIX_CHANGED = 'This entry has changed or is no longer on this tablet. Your correction was not saved. Check your entries before trying again. If you are unsure, ask the Quality Manager.';
  const notSavedText = x => x.why === 'changed' ? NOT_SAVED_FIX_CHANGED
    : x.fix ? (x.why === 'outdated' ? NOT_SAVED_FIX_RELOAD : x.why === 'shift' ? NOT_SAVED_FIX_SHIFT : NOT_SAVED_LEFT_FIX)
      : x.why === 'outdated' ? NOT_SAVED_LEFT_RELOAD : x.why === 'shift' ? NOT_SAVED_LEFT_SHIFT : NOT_SAVED_LEFT;
  const NS_KEY = uid => `rjwl.register.ns1.${location.host}.${uid}`;
  const NS_MAX = 100;
  const nsUid = () => S.session ? S.session.userId : null;
  const nsOk = x => x && typeof x === 'object' && typeof x.key === 'string' && typeof x.kind === 'string' && typeof x.at === 'string';
  /** the warnings kept on this tablet for this person on this server; null when they cannot be read */
  function nsRead(uid) {
    try { const a = JSON.parse(localStorage.getItem(NS_KEY(uid)) || '[]'); return Array.isArray(a) ? a.filter(nsOk) : []; } catch { return null; }
  }
  /** writes the list (read again just before, so another tab's warnings are kept) and says whether it was written */
  function nsWrite(uid, list) {
    try {
      const k = NS_KEY(uid), t = JSON.stringify(list.slice(-NS_MAX));
      if (list.length) localStorage.setItem(k, t); else localStorage.removeItem(k);
      return localStorage.getItem(k) === (list.length ? t : null);
    } catch { return false; }
  }
  /** this person's unresolved warnings: those kept on the tablet and those only this page holds (not kept), oldest first */
  function notSavedHere() {
    const uid = nsUid(); if (uid === null || uid === undefined) return [];
    const done = S.notSavedDone || new Set();
    const kept = (nsRead(uid) || []).filter(x => !done.has(x.key)).map(x => ({ ...x, kept: true }));
    const mem = (S.notSaved || []).filter(x => x.uid === uid && !done.has(x.key) && !kept.some(y => y.key === x.key));
    return [...kept, ...mem].sort((a, b) => a.at < b.at ? -1 : a.at > b.at ? 1 : 0);
  }
  function keepNotSaved(x) {
    const uid = nsUid(); if (uid === null || uid === undefined) return;
    const rec = { ...x, key: Outbox.newId() };
    const now = nsRead(uid);
    const kept = now !== null && nsWrite(uid, [...now, rec]);
    if (!kept) S.notSaved = [...(S.notSaved || []).filter(y => y.uid === uid), { ...rec, uid, kept: false }];
    showNotSaved();
  }
  /** "entered again" or "recorded on paper": the warning goes from the tablet and from this page */
  function resolveNotSaved(key) {
    const uid = nsUid(); if (uid === null || uid === undefined) return;
    const now = nsRead(uid);
    if (now !== null && now.some(y => y.key === key)) nsWrite(uid, now.filter(y => y.key !== key));
    S.notSaved = (S.notSaved || []).filter(y => y.key !== key);
    S.notSavedDone = new Set([...(S.notSavedDone || []), key]);   // gone from this page even if the tablet could not write it
    if (S.view === 'handover') renderOperatorHandover(); else showNotSaved();
  }
  /** the warnings of the shift a handover closes (same production day and shift, same shop) */
  const notSavedOf = (date, shift, shopId, stations) => notSavedHere().filter(x => Outbox.belongsToHandover(x, date, shift, shopId, stations));
  function notSavedCard(only) {
    const list = only || notSavedHere();
    if (!list.length) return null;
    const placeOf = x => { const st = stationOf(x.stationCode); return T('{0} · {1} · shift {2}', st ? tr(st.name) : idText(x.stationCode || ''), fmtDate(x.productionDate), idText(x.shiftCode || '')); };
    const done = x => x.why === 'changed' ? 'I have checked my entries' : x.fix ? 'I have corrected it again' : 'I have entered it again';
    return el('section', { class: 'card', 'aria-labelledby': 'notSavedTitle' },
      el('h2', { id: 'notSavedTitle', text: Tn(list.length, 'An entry was not saved', '{0} entries were not saved') }),
      el('ul', { class: 'list' }, list.map(x => el('li', { class: 'entry', 'data-ns': x.key },
        el('h3', { text: describe(x.kind, x.payload).title }),
        el('p', { class: 'muted', text: x.fix ? 'Correction of an entry on this tablet' : 'New entry' }),
        el('p', { text: placeOf(x) }),
        el('p', { text: T('Save pressed at {0}', fmtTime(x.at)) }),
        el('p', { class: 'note bad', text: notSavedText(x) }),   // announced once by the message on screen (toast), not at every redraw
        x.kept ? null : el('p', { class: 'note warn', text: 'This tablet could not keep this note: it goes when the page is reloaded. Write the entry on the paper slip now.' }),
        el('div', { class: 'row' },
          el('button', { type: 'button', class: 'btn', text: done(x), onclick: () => resolveNotSaved(x.key) }),
          el('button', { type: 'button', class: 'btn', text: 'Recorded on paper and informed the Quality Manager', onclick: () => resolveNotSaved(x.key) }))))));
  }
  /** the "not saved" card on screen is drawn again, or put in at the top of the Start or shift screen; the handover is drawn again
   *  (its Close depends on it); nothing else changes */
  function showNotSaved() {
    if (S.view === 'handover') { renderOperatorHandover(); return; }
    const next = notSavedCard();
    const sec = document.getElementById('notSavedTitle') && document.getElementById('notSavedTitle').closest('section');
    if (sec) { if (next) sec.replaceWith(next); else sec.remove(); return; }
    if (!next || (S.view !== 'start' && S.view !== 'shift')) return;
    $('app').prepend(next);
  }
  /** R82 Fable check (twelfth review, finding 2): the "Pending rebooks" card on screen is drawn again with what this tablet keeps, or
   *  put in before "Returned to me" on the Start or shift screen; nothing else on the screen changes (an open dialog, the choices on
   *  the Start screen and the screen's place stay). */
  function showPendingRebooks() {
    const next = pendingRebooksCard();
    const sec = document.getElementById('pendRbTitle') && document.getElementById('pendRbTitle').closest('section');
    if (sec) { if (next) sec.replaceWith(next); else sec.remove(); return; }
    if (!next || (S.view !== 'start' && S.view !== 'shift')) return;
    const ret = document.getElementById('retTitle') && document.getElementById('retTitle').closest('section');
    if (ret && ret.parentNode === $('app')) $('app').insertBefore(next, ret); else $('app').append(next);
  }
  function sweepInBackground(sess) {
    if (sweeping) return sweeping;
    // R123: each sign-in runs its own check. An earlier one that ends late does not clear a newer one.
    const mine = sweeping = sweepRebooks(sess).catch(() => { }).finally(() => {
      if (sweeping === mine) sweeping = null;
      if (S.session !== sess) return;
      // the "Pending rebooks" card on screen is redrawn with what the server said; nothing else on the screen changes
      const sec = document.getElementById('pendRbTitle') && document.getElementById('pendRbTitle').closest('section');
      if (sec) { const next = pendingRebooksCard(); if (next) sec.replaceWith(next); else sec.remove(); }
    });
    return sweeping;
  }
  async function sweepRebooks(sess) {
    const uid = sess.userId;
    await rbMigrate(uid);
    for (const [id, rec] of rbList(uid).slice(0, 25)) {
      const res = await lookupRebook(id, rec, sess);
      if (S.session !== sess) return;   // R123: the person changed, so nothing more is asked or shown for the earlier one
      const kind = res.kind || rec.kind;
      if (res.state === 'stale') { (S.rbState || (S.rbState = {}))[id] = { state: 'stale-kept', text: rebookOutcome(res, rec, kind) }; continue; }   // shown with both quantities until started again
      const done = await settleRebook(uid, id, rec, res);
      if (done === 'cleared' && S.session === sess) toast(rebookOutcome(res, rec, kind));
    }
  }
  async function loadReturned() {
    const sess = S.session; if (!sess) return;
    try {
      const list = await call(`/api/register/submissions?status=Returned&order=oldest&limit=${RETURNED_LIMIT}`);
      if (S.session !== sess) return;
      S.returned = list; S.returnedFor = sess.userId; S.returnedError = false; S.returnedMore = list.length >= RETURNED_LIMIT;
      // R58 (Astra R57 H2): a kept request is settled only by what the server says became of it, never because its booking left this
      // list (a list is a page, and leaving it says nothing about where the booking went)
      // R59 (Astra R58): every kept request of this maker is asked about (they are listed under "Pending rebooks" whether or not their
      // booking is in this list); a booked or closed request is settled; a changed one (or one without its version) stays, labelled,
      // until the person starts again; the answers are recorded even when the person has moved to another screen. The lookups run in
      // the background: a slow server never holds up this list
      sweepInBackground(sess);
    } catch {
      if (S.session !== sess) return;
      if (S.returnedFor !== sess.userId) { S.returned = []; S.returnedFor = sess.userId; }
      S.returnedError = true;
    }
  }
  /** The "Returned to me" card: returned bookings not already in the list on screen.
   *  R58 (Astra R57 H4): left out by what the list above actually SHOWS (`shown`: its entry numbers), not by its day and shift: a booking
   *  of this shift beyond the shift list's limit is listed here. The card has its own pages ("Show more"). */
  function returnedCard(k, shown) {
    if (!S.session || S.returnedFor !== S.session.userId) return null;
    // Astra R82 (seventh review) M3: repeats are found in the WHOLE returned answer before anything is left out, and the bookings
    // the list above shows are left out by ID in any letter case. R82 left them out first and compared the ID's exact spelling, so
    // one ID listed in lower and upper case lost a copy to the filter and the other kept its Correct action. The copies of an ID
    // repeated in this answer stay listed here (held, as not shown in full) even when the list above shows the ID (held there too)
    markTwice(S.returned || []);
    const low = x => typeof x === 'string' ? x.toLowerCase() : x, shownLow = new Set([...(shown || [])].map(low));
    // Astra R82 (tenth review) M1, M2: the operator's own ambiguous entries are left out on EVERY screen (the start screen passes no
    // `shown`), and before the repeated-copy rule: a repeated returned copy of such an ID is not listed either (the tablet's card is
    // its one card). Other repeated IDs keep their held copies here, as before
    const amb = ambiguousIds();
    const all = (S.returned || []).filter(v => !amb.has(low(v?.submission?.submissionId)) && (twice.has(v) || !shownLow.has(low(v?.submission?.submissionId))));
    if (!all.length && !S.returnedError && !S.returnedMore) return null;
    // R63 (Astra R62 L1): a booking returned to the HODs after month-end is not the maker's to correct: it is counted and listed
    // under its own read-only heading, never under "Returned to me" with its "Correct them here"
    const hods = all.filter(v => hodCorrectionDue(v)), mine = all.filter(v => !hodCorrectionDue(v));
    const showMine = mine.length || S.returnedError || S.returnedMore;
    const line = v => entryCard(serverItem(v, true));
    const card = el('section', { class: 'card', 'aria-labelledby': showMine ? 'retTitle' : 'retHodTitle' });
    if (showMine) card.append(el('h2', { id: 'retTitle', text: T('Returned to me ({0})', fmtN(mine.length) + (S.returnedMore ? '+' : '')) }),
      // Astra R82 (eighth review), answer 3: when a copy here cannot be shown in full (held), the hint says which ones to correct and
      // what to do about the others; every copy stays listed
      el('p', { class: 'hint', text: mine.some(v => serverItem(v, true).bad)
        // Astra R82 (ninth review), low: a held ID repeated in the returned answer is shown in both lists, so this opening never
        // says "not in the list above"
        ? 'Bookings that a reviewer sent back to you. Correct the entries that have a Correct button. If an entry cannot be shown in full, refresh or ask the Quality Manager.'
        : (k ? 'Bookings a reviewer sent back to you that are not in the list above. Correct them here; you do not need to start that shift again.' : 'Bookings that a reviewer sent back to you. Correct them here; you do not need to start that shift again.') }));
    if (S.returnedError) card.append(el('p', { class: 'note warn', role: 'status', text: 'The bookings returned to you could not be loaded. They are listed once the server answers.' }));
    if (mine.length) card.append(el('ul', { class: 'list' }, mine.map(line)));
    if (hods.length) card.append(el(showMine ? 'h3' : 'h2', { id: 'retHodTitle', text: T('Returned to the HODs ({0})', fmtN(hods.length)) }),
      el('p', { class: 'hint', text: 'The HODs correct these after month-end. Nothing to do here.' }),
      el('ul', { class: 'list' }, hods.map(line)));
    if (S.returnedMore) {
      const more = el('button', { type: 'button', class: 'btn', text: 'Show more returned bookings', onclick: async () => {
        more.disabled = true;
        const ok = await moreReturned();
        if (!card.isConnected) return;
        const next = returnedCard(k, shown);
        if (next) card.replaceWith(next); else card.remove();
        if (!ok) toast('More returned bookings could not be loaded. Try again when the tablet is online.');
      } });
      card.append(el('p', { class: 'note', text: 'More returned bookings are waiting, oldest first.' }), el('div', { class: 'row' }, more));
    }
    card._redraw = () => returnedCard(k, shown);
    return card;
  }
  /** The next page of "Returned to me": after the last booking listed (its time and number). */
  async function moreReturned() {
    const sess = S.session, list = S.returned || [], last = list[list.length - 1]; if (!sess || !last) return false;
    try {
      const page = await call(`/api/register/submissions?status=Returned&order=oldest&limit=${RETURNED_LIMIT}&afterAt=${encodeURIComponent(last.submission.createdAt)}&afterId=${last.submission.submissionId}`);
      if (S.session !== sess) return false;
      // Astra R82 M3: every booking the next page brings is kept, also one whose ID an earlier page showed; both copies are then marked
      // repeated (returnedCard) and neither can be corrected. R82 dropped the later copy, and the first kept its Correct action
      S.returned = list.concat(Array.isArray(page) ? page : []);
      S.returnedMore = page.length >= RETURNED_LIMIT;
      return true;
    } catch { return false; }
  }

  async function refreshOperator(render, { stayOnScreen = false } = {}) {
    const state = () => JSON.stringify([S.entriesFor,S.entries,S.entriesError,S.totals,S.outbox,S.returned,S.online,S.offline]);
    const previous = !render && S.view === 'shift' ? state() : null;
    const stintAtRead = S.ctx.openShift?.id;
    const k = shiftKey(); if (!k) return;
    const sess = S.session, key = `${sess.userId}|${k.date}|${k.shift}`;
    if (render) await loadReturned();
    if (S.session !== sess) return;
    try {
      const list = await call(`/api/register/submissions?from=${k.date}&to=${k.date}&shift=${encodeURIComponent(k.shift)}&limit=1000`);
      if (S.session !== sess) return;   // H2: an answer for the previous person is dropped
      S.entries = list; S.entriesFor = key; S.entriesError = false; S.entriesAt = new Date().toISOString();
      S.totals = list.length >= 1000 ? (await call(`/api/register/submissions/counts?from=${k.date}&to=${k.date}&shift=${encodeURIComponent(k.shift)}`).catch(() => [])).reduce((a, c) => a + c.count, 0) : null;
    } catch {
      if (S.session !== sess) return;
      // R54 (Astra M2): every failed read marks the list as not current (also a second failure of the same list); the rows of the last
      // read of this same person and shift are kept, labelled with the time of that read, never another person's or shift's list
      if (S.entriesFor !== key) { S.entries = []; S.entriesFor = key; S.entriesAt = null; }
      S.entriesError = true;
    }
    // B8 (Astra H3): the tablet queue is read into a local list and kept only when the same person's visit is still on screen;
    // a read that comes back after a sign-out never becomes the next person's list
    const own = owner(), v0 = S.visit, same = () => S.session === sess && S.visit === v0;
    let local;
    try { local = await Outbox.forOwner(own); } catch { local = []; }
    if (!same()) return;
    S.outbox = local;
    // H7: a tablet copy the server already holds is removed (the server's copy is shown)
    // Astra R82 follow-up M3: the server's answer is matched by ID only when the ID is listed ONCE in it. Two server copies of this
    // ID (agreeing or not) are ambiguous, so the tablet copy is kept for reconciliation; R82 took the first copy listed, so the
    // order of the answer decided whether the local entry was removed
    const entries = Array.isArray(S.entries) ? S.entries : [], lowerId = x => typeof x === 'string' ? x.toLowerCase() : null;
    for (const o of local) {
      const hits = entries.filter(x => lowerId(x?.submission?.submissionId) === lowerId(o.id));
      if (hits.length === 1 && holdsEntry(hits[0].submission, o, sess.userId)) await Outbox.del(o.id).catch(() => { });
    }
    try { local = await Outbox.forOwner(own); } catch { local = null; }
    if (!same()) return;   // B7 (Astra H3): never draw this person's shift on the next person's screen
    if (local) S.outbox = local;
    if (local && previous && S.view === 'shift' && previous === state()) {
      if($('outboxCount')?.dataset.readFailed)renderOutboxCount();
      return;
    }
    if ((render && !stayOnScreen) || S.view === 'shift') renderShift();
    // A retry may finish after Send now has already redrawn the blocked card.
    // Re-read the handover only when its queue clears. Never resubmit from a redraw.
    else if (local && S.view === 'handover' && ($('handoverWaiting') || $('handoverRefused') || $('handoverHeld')) &&
      S.ctx.openShift?.id === stintAtRead && !local.some(o=>Outbox.belongsToHandover(o,k.date,k.shift,
        stationOf(k.station).shopId,S.ctx.stations))) await renderOperatorHandover(true);
    else renderOutboxCount();
  }

  // R86. Reports are a local handoff on this tablet. No free text or booking payload
  // is copied to the report. A report never touches the booking outbox or shift totals.
  const issues = ['Missing or incorrect machine', 'Missing defect', 'Incorrect model or cavity',
    'Incorrect booking', 'Rework option unavailable', 'Synchronisation problem', 'Application problem', 'Other issue'];
  const localOnly = 'This report stays on this tablet. Show it to the Quality Manager here.';
  const reportFailure = 'The tablet could not store the report. Tell the Quality Manager directly.';
  const visitPreview = () => false;   // Enabled only in the standalone practice build.
  const issuePrefix = () => 'qr.register.problem.' + (visitPreview() ? practiceId : S.ctx.synthetic ? 'synthetic' : 'register') + '.';
  const tool = (text, onclick) => el('button', { type: 'button', class: 'btn', text, onclick });
  function issuePlace(x) { return [x.station, isoDay(x.date) ? fmtDate(x.date) : x.date, x.shift, x.machine, x.ref].filter(Boolean).join(' · '); }
  function reviewAllowed(shop) {
    return visitPreview() || (isReviewer() && S.ctx.shops?.some(s => s.id === shop));
  }
  async function reportProblem(place) {
    const x = place();
    if (!x || !x.shop) { toast('Choose a station first.'); return; }
    const entry = el('select', { id: 'issueType', name: 'issue' },
      issues.map((text, i) => el('option', { value: String(i), text })));
    const visit = S.visit;
    const ok = await ask({ title: 'Report a Problem', okText: 'Keep report on tablet',
      body: [el('p', { class: 'note warn', text: localOnly }), el('p', { class: 'issuePlace' }, raw(issuePlace(x))),
        el('label', { for: 'issueType', text: 'Problem type' }), entry],
      validate: a => {
        if (visit !== S.visit || !issues[Number(a.issue)]) return reportFailure;
        try {
          const id = Outbox.newId();
          const report = { ...x, id, issue: Number(a.issue), at: new Date().toISOString(), owner: owner() };
          localStorage.setItem(issuePrefix() + id, JSON.stringify(report));
        } catch { return reportFailure; }
      } });
    if (ok && visit === S.visit) toast('Report saved on this tablet. Show it to the Quality Manager.');
  }
  async function problemList(manage) {
    const visit = S.visit, prefix = issuePrefix(), records = [];
    try {
      for (const key of Object.keys(localStorage)) {
        if (!key.startsWith(prefix)) continue;
        const r = JSON.parse(localStorage.getItem(key));
        if (r && key === prefix + r.id && issues[r.issue] && (manage ? reviewAllowed(r.shop) : r.owner === owner())) records.push(r);
      }
    } catch { toast('The reports could not be read. Ask the Quality Manager.'); return; }
    const rows = records.sort((a,b) => b.at.localeCompare(a.at)).map(r => {
      const box = el('article', { class: 'issueRow', id:'report-' + r.id }, el('strong', { text: issues[r.issue] }),
        el('p', { class: 'issuePlace' }, raw(issuePlace(r))),
        el('p', {}, raw(fmtShortAt(r.at) + ' · ' + fmtTime(r.at))),
        el('p', { class: 'chip ' + (r.done ? 'ok' : 'warn'), text: r.done ? 'Resolved' : 'Open problem' }));
      if (manage && !r.done) box.append(tool('Mark resolved', async () => {
        if (!await ask({ title: 'Resolve this problem?', body: [el('p', { text: issues[r.issue] }), el('p', { text: 'This changes the report only. The booking remains unchanged.' })], okText: 'Mark resolved' })) { if (visit === S.visit) problemList(true); return; }
        if (visit !== S.visit || !reviewAllowed(r.shop)) return;
        try {
          const key = prefix + r.id;
          if (localStorage.getItem(key) !== JSON.stringify(r)) { problemList(true); return; }
          localStorage.setItem(key, JSON.stringify({ ...r, done: new Date().toISOString() }));
        } catch { toast(reportFailure); return; }
        problemList(true);
      }));
      return box;
    });
    await ask({ title: manage ? 'Tablet problems' : 'My reports', noCancel: true, okText: 'Done',
      body: [el('p', { class: 'note', text: localOnly }), ...(rows.length ? rows : [el('p', { text: 'No reports on this tablet.' })])] });
  }
  const deskPath = '/api/register/issues';
  const holdLabel = 'HOLD · unreadable cavity';
  const deskFailure = 'No confirmation. Check Alerts before trying again and inform the Quality Manager.';
  function holdModels(selected) {
    return el('select', {id:'holdModel',name:'holdModel'},
      el('option',{value:'',text:'Choose a model'}),
      S.models.filter(m=>m.isActive).map(m=>el('option',{value:String(m.id),selected:m.id===selected},raw(m.modelName))));
  }
  function heldScreen(body,station) {
    S.view = 'held';
    $('app').replaceChildren(el('section',{class:'card',role:'status'},
      el('h2',{text:'Wheel placed on HOLD'}),el('p',{},raw(issuePlace(body))),
      el('p',{class:'note warn',text:'Label and separate the wheel. Do not book it until the Section Incharge confirms its cavity.'}),
      el('div',{class:'row'},tool('View HOLD',()=>desk(false,true)),
        tool('Start New Entry',()=>renderForm({kind:'Rejection',station})),tool('Back to Shift',renderShift))));
  }
  function pendingHoldCard() {
    const own=owner(), session=S.session, visit=S.visit;
    const card=el('section',{class:'card',hidden:true});
    Outbox.pendingHolds(own).then(rows=>{
      if (!rows.length || session!==S.session || visit!==S.visit) return;
      card.hidden=false;
      card.append(el('p',{class:'note warn',text:HOLD_WAIT}));
      for(const {id,hold} of rows) card.append(el('div',{class:'row'},raw(issuePlace(hold)),
        tool(CHECK_HOLD,()=>retryHold(own,id,hold))));
    }).catch(()=>{ if(session===S.session && visit===S.visit){card.hidden=false;setText(card,tr(DRAFT_CHECK));} });
    return card;
  }
  async function retryHold(own,id,body) {
    const session=S.session, visit=S.visit;
    const view=S.view;
    const same=()=>session===S.session && visit===S.visit && view===S.view;
    let saved;
    try { saved=await Outbox.draftState(own,id); }
    catch { if(same()) toast(DRAFT_CHECK); return; }
    if (!same()) return;
    if (saved?.hold?.id!==body.id) { await operatorHome(); return; }
    try {
      const reply=await call(deskPath,{session,method:'POST',body});
      if(reply?.id!==body.id) throw Error();
      await Outbox.finishDraft(own,id);
      if (!same()) return;
      const k=shiftKey();
      if (k && saved.revision) {
        const key=draftPrefix(k)+id;
        await serialDraft(()=>{
          const text=localStorage.getItem(key);
          if (text && JSON.parse(text)?.rev===saved.revision) localStorage.removeItem(key);
        }).catch(()=>{ /* damaged drafts remain available for Set aside */ });
      }
      if (same()) { await operatorHome(); if(same()) toast('Wheel placed on HOLD'); }
    } catch (e) {
      if ([400,409].includes(e.status) || e.status===403 && e.code==='issue_station') {
        try { await Outbox.releaseRefusedHold(own,id,body.id); }
        catch { if(same()) toast(deskFailure); return; }
        if (same()) { await operatorHome(); if(same()) toast(HOLD_REFUSED); }
      } else if(same()) toast(deskFailure);
    }
  }
  async function fileIssue(place, hold = false, guard) {
    const x = place();
    if (!x?.shop || !x.shift) return toast('Choose a station and shift first.');
    const id = Outbox.newId(), session = S.session;
    let held;
    const selectedModel = Number($('app').querySelector('form [name=modelId]')?.value);
    const type = el('select', { id: 'issueType', name: 'issue' },
      issues.map((text, i) => el('option', { value: String(i), text })));
    const ok = await ask({ title: hold ? holdLabel : 'Report a Problem', okText: hold ? 'Record HOLD' : 'Send report',
      body: [el('p', { class: 'issuePlace' }, raw(issuePlace(x))),
        el('p', { class: 'note warn', text: hold ? 'Label and separate the wheel. Do not book it until the Section Incharge confirms its cavity.' : 'This report goes to Quality. It does not change a booking.' }),
        ...(hold ? [el('label', { for: 'holdTag', text: 'Wheel or HOLD tag number' }), el('input', { id: 'holdTag', name: 'tag', maxLength: 80, onkeydown:e=>{if(e.key==='Enter'){e.preventDefault();$('holdModel')?.focus();}} }),
          el('label',{for:'holdModel',text:'Model'}), holdModels(selectedModel)]
          : [el('label', { for: 'issueType', text: 'Problem type' }), type])],
      validate: async a => {
        if (hold && !a.tag?.trim()) return 'Enter a HOLD tag number.';
        if (hold && !a.holdModel) return 'Choose a model.';
        try {
          let body = { ...x, id, modelId: hold ? Number(a.holdModel) : undefined, issue: hold ? 8 : Number(a.issue), ref: hold ? a.tag.trim() : x.ref };
          if(hold){
            if(!await guard?.ready()) return DRAFT_BUSY;
            const reserved=await Outbox.holdDraft(guard.owner,guard.id,body,guard.revision());
            if (!reserved.hold) return DRAFT_USED;
            body=reserved.hold;
            if(body.ref!==a.tag.trim() || body.modelId!==Number(a.holdModel)) return deskFailure;
            held=body;
          }
          const r = await call(deskPath, { session, method: 'POST', body });
          if (r?.id !== body.id) return deskFailure;
          if (hold) await Outbox.finishDraft(guard.owner,guard.id);
        } catch (e) {
          if (hold && held && ([400,409].includes(e.status) || e.status===403 && e.code==='issue_station')) {
            await Outbox.releaseRefusedHold(guard.owner, guard.id, held.id);
            held = null;
            return HOLD_REFUSED;
          }
          return deskFailure;
        }
      } });
    if (hold && held && session===S.session) guard.finish(held,ok);
    else if (ok) toast('Report recorded. Check Alerts for updates.');
  }
  function ageLabel(at, now=Date.now()) {
    const t = timeOf(at);
    if (!t) return '';
    const n = Math.max(0, Math.floor((now - t.ms) / 60000));
    return T('Waiting · {0} h {1} min', Math.floor(n / 60), n % 60);
  }
  function addAge(li, s) {
    if (s.status === 'Submitted' && twoLevel()) {
      const label = ageLabel(s.createdAt);
      if (label) li.append(el('p', { class: 'age', text: label }));
    }
  }
  // Filter the already-authorised records. Keep the actions on the original card.
  function reviewAge(r) {
    if (!confirmedRules() || r.finishedAt) return false;
    if (r.holdReviewAtUtc && r.holdCheckedAtUtc) return utcMs(r.holdCheckedAtUtc)>utcMs(r.holdReviewAtUtc);
    return Date.now()-utcMs(r.created)>86400000;
  }
  // Compare the confirmation with the start of the current plant shift.
  // A warning cannot grant an exception or change the detection timestamp.
  function priorConfirmation(r, now) {
    const time=utcMs(r.resolved);
    if (!confirmedRules() || r.finishedAt || !Number.isFinite(time) || time>now) return false;
    const starts=(S.cal.shifts||[]).map(s=>s.startTime?.slice(0,5)).filter(x=>/^([01]\d|2[0-3]):[0-5]\d$/.test(x)).sort();
    const minute=plantMinute(new Date(now)), confirmed=plantMinute(new Date(time));
    if (!starts.length || !minute || !confirmed) return false;
    const day=minute.slice(0,10), start=starts.filter(x=>x<=minute.slice(11)).pop();
    const boundary=start ? day+'T'+start : addDays(day,-1)+'T'+starts[starts.length-1];
    return confirmed < boundary;
  }
  function holdControls(records, rows) {
    const at=Date.now(), prior=records.map(r=>priorConfirmation(r,at));
    const groups = records.map(r => r.finishedAt ? (r.requiresReconciliation ? 'review' : 'closed') :
      r.resolved ? 'booking' : 'cavity');
    const options = [['all','All HOLD records'],['cavity','Awaiting cavity confirmation'],
      ['booking','Awaiting closure'],['review','Check changed booking'],['closed','Closed']];
    if (confirmedRules()) options.push(['age','Open over 24 hours'],['prior','Confirmed in an earlier shift']);
    if (records.some(r=>r.closurePending)) options.push(['pending','Approved, closure pending']);
    const stage = el('select',{id:'holdStage',onchange:filter},options.map(([value,label])=>
      el('option',{value},tr(label)+' ('+(value==='all'?records.length:value==='pending'?records.filter(r=>r.closurePending).length:value==='prior'?prior.filter(Boolean).length:value==='age'?records.filter(reviewAge).length:groups.filter(g=>g===value).length)+')')));
    const query = el('input',{id:'holdSearch',type:'search',oninput:filter,
      onkeydown:e=>{if(e.key==='Enter') e.preventDefault();}});
    const count = el('p',{role:'status',id:'holdMatches',class:'hint'});
    function filter() {
      const term = query.value.trim().toLowerCase();
      let n = 0;
      records.forEach((r,i)=>{
        const line = [issuePlace(r),r.modelId && modelLabel(r.modelId),r.cavity,r.bookingId].filter(Boolean).join(' ');
        rows[i].hidden = !(stage.value==='all' || groups[i]===stage.value || (stage.value==='pending' && r.closurePending) || (stage.value==='prior' && prior[i]) || (stage.value==='age' && reviewAge(r))) || !line.toLowerCase().includes(term);
        if (!rows[i].hidden) n++;
      });
      count.textContent = T('HOLD records shown · {0} of {1}',n,rows.length);
    }
    filter();
    return [el('div',{class:'holdFilters'},
      el('label',{},tr('HOLD status'),stage),el('label',{},tr('Search tag, machine, model or booking'),query)),count];
  }
  async function desk(manage, holds = false) {
    const session = S.session, visit = S.visit;
    let records;
    try {
      records = await call(deskPath, { session });
      if (!Array.isArray(records)) throw Error();
    } catch { if (visit === S.visit) toast('Alerts unavailable. Check the connection and tell the Quality Manager.'); return; }
    if (visit !== S.visit || $('dlg').open) return;
    if (holds) records = records.filter(r=>r.issue===8).sort((a,b)=>
      Number(!!a.finishedAt)-Number(!!b.finishedAt) || (utcMs(a.created)||0)-(utcMs(b.created)||0));
    const rows = records.map(r => {
      const held = r.issue === 8;
      const box = el('article', { class: 'issueRow', id:'report-' + r.id }, el('strong', { text: held ? holdLabel : issues[r.issue] }),
        el('p', { class: 'issuePlace' }, raw(issuePlace(r))), el('p', {class:'meta'}, raw(fmtShortAt(r.created) + ' · ' + fmtTime(r.created))),
        el('span', { class: 'chip ' + (r.resolved && (!held || r.finishedAt) ? 'ok' : held ? 'hold' : 'warn'),
          text: held && r.resolved && !r.finishedAt ? 'Cavity confirmed' : r.resolved ? 'Resolved' : held ? 'HOLD' : 'Open problem' }),
        r.modelId ? el('p',{},raw(modelLabel(r.modelId))) : null,
        held && r.resolved && !r.closurePending ? el('p',{},r.finishedAt ? (r.bookingId ? T('Booked as {0}',r.bookingId) : T('Released')) : T(confirmedRules() ? 'Awaiting rejection booking or approval' : 'Awaiting booking or release')) : null,
        r.cavity ? el('p', {}, T('Confirmed cavity · {0}', r.cavity)) : null,
        (!r.resolved || (held && !r.finishedAt)) ? el('p', { class: 'age', text: r.holdCheckedAtUtc ? T('{0} · Checked at {1}',ageLabel(r.created,utcMs(r.holdCheckedAtUtc)),fmtShortAt(r.holdCheckedAtUtc)+' '+fmtTime(r.holdCheckedAtUtc)) : ageLabel(r.created) }) : null);
      if(r.bookingState)box.append(el('p',{class:'note',text:r.bookingState==='returned'?'Returned for correction. Correct the existing booking.':'Booking awaiting approval.'}));
      if(!manage && !r.bookingState && held && r.resolved && !r.finishedAt && !r.closurePending && !r.requiresReconciliation &&
          confirmedRules() && r.station===shiftKey()?.station && r.ref && r.cavity && r.modelId){
        box.append(el('p',{class:'note warn',text:'Check for an existing booking before using this confirmed tag.'}));
        const st=stationOf(r.station);
        if(st?.kinds.includes('Rejection') && S.ctx.registerRole==='Operator'){
          const stint=S.ctx.openShift.id, view=S.view;
          const current=()=>S.visit===visit && S.session===session && S.view===view &&
            S.ctx.openShift?.id===stint && !endedHere(stint) && shiftKey()?.station===st.code;
          box.append(tool('Prepare HOLD details',async()=>{
            if(!await ask({title:'Prepare HOLD details',okText:'Prepare entry',body:[
              el('p',{text:'Check for an existing booking before using this confirmed tag.'}),
              el('p',{},raw(issuePlace(r))),el('p',{},raw(modelLabel(r.modelId)+' · '+r.cavity))
            ]})||!current())return;
            // The question replaces the list. Check the visit and current server state instead.
            const [issues,res]=await Promise.all([call(deskPath,{session}),call('/api/register/context',{session})]).catch(()=>[]);
            if(!current() || $('dlg').open)return;
            const ctx=res?.context, shift=ctx?.openShift;
            if(!ctx || !Array.isArray(issues))return toast(deskFailure);
            if(ctx.userId!==S.ctx.userId || ctx.registerRole!=='Operator' || shift?.id!==stint ||
                shift.endedAt || shift.handedOver || shift.stationCode!==st.code){
              toast('The HOLD details changed. Check Alerts before booking.');
              return operatorHome();
            }
            const item=issues.find(x=>x.id===r.id);
            if(!item || item.issue!==8 || item.bookingState || item.finishedAt || item.closurePending || item.requiresReconciliation ||
                item.bookingId || ['resolved','station','ref','machine','modelId','cavity'].some(k=>item[k]!==r[k]))
              return toast('The HOLD details changed. Check Alerts before booking.');
            const station=ctx.stations.find(x=>x.code===st.code && x.kinds.includes('Rejection'));
            const machine=station?.machines?.find(m=>m.code===r.machine);
            if(!station || (r.machine && (!machine || ((!ctx.machinesAtStart || shift.machineIds.length) &&
                !shift.machineIds.includes(machine.id)))))return toast('Machine unavailable for this shift or cell.');
            applyContext(res);
            renderForm({kind:'Rejection',station,confirmedTag:item,quickMachine:machine?.id});
          }));
        }
      }
      if (held && r.resolved) box.append(el('p',{class:'meta'},T('Cavity confirmed at {0}',fmtShortAt(r.resolved)+' · '+fmtTime(r.resolved))));
      if (held && priorConfirmation(r,Date.now()))
        box.append(el('p',{class:'note warn',text:'Confirmed in an earlier shift. Check for an existing booking and ask the Quality Manager before proceeding.'}));
      if (held && !r.finishedAt && confirmedRules() && !r.closurePending && Number.isFinite(utcMs(r.created))) {
        const due = r.holdReviewAtUtc || new Date(utcMs(r.created)+86400000).toISOString();
        box.append(el('p',{class:'meta'},tr('Provisional HOLD review time'), ' · ', raw(fmtShortAt(due)+' '+fmtTime(due))));
      }
      if (held && !r.finishedAt && confirmedRules() && (reviewAge(r) || !navigator.onLine))
        box.append(el('p',{class:'note warn',text:'Review time is provisional. If overdue or delayed offline, ask Quality to check the tag and receipt. Do not release or book twice.'}));
      if (held && reviewAge(r)) {
        const at = utcMs(r.holdCheckedAtUtc), due = utcMs(r.holdReviewAtUtc);
        const next = Number.isFinite(at) && Number.isFinite(due) && plantMinute(new Date(at)).slice(0,10) > plantMinute(new Date(due)).slice(0,10);
        box.append(el('p',{class:'note bad',text:next ? 'Escalate to the Plant Head for follow-up within two days. Do not book twice.' : 'Escalate to the HOD for clearance today. Do not book twice.'}));
      }
      if (held && r.finishedAt) box.append(el('p',{class:'meta'},T('Closed at {0}',fmtShortAt(r.finishedAt)+' · '+fmtTime(r.finishedAt))));
      if (r.closurePending) box.append(el('p',{class:'note bad',text:'Approved booking found. Check the booking and close this HOLD. Do not book it again.'}));
      if(r.requiresReconciliation) box.append(el('p',{class:'note warn',text:'Booking changed after closure. Ask Quality to reconcile this HOLD.'}));
      if (manage && held && r.resolved && !r.finishedAt && !(confirmedRules() && visitPreview())) box.append(tool('Close HOLD', async () => {
        const load = () => call(deskPath+'/'+encodeURIComponent(r.id)+'/candidates',{session}).catch(()=>null);
        let choices = visitPreview() ? [] : await load();
        if (session!==S.session) return;
        if (!Array.isArray(choices)) return toast(deskFailure);
        const select = el('select',{name:'booking',id:'bookingLink'});
        const verified = el('input',{type:'checkbox',name:'verifiedWheel'});
        const hint = el('p',{role:'status',class:'note'});
        const search = el('input',{type:'search',id:'bookingSearch',oninput:filter});
        function filter() {
          const key = search.value.trim().toLowerCase();
          const options = choices.map(c=>el('option',{value:c.bookingId},raw([c.bookingId.slice(0,8),c.machine,
            modelLabel(r.modelId), r.cavity, fmtDate(c.date), c.shift, c.defect, fmtTime(c.created)].filter(Boolean).join(' · '))))
            .filter(option=>option.textContent.toLowerCase().includes(key) || option.value.toLowerCase().startsWith(key));
          select.replaceChildren(el('option',{value:'',text:'Choose an approved booking'}),...options);
          verified.checked = false;
          hint.textContent = options.length ? '' : tr(key ? 'No booking matches this search.' :
            'No matching approved booking. Check the tag, shift and cavity with Quality.');
        }
        select.onchange = () => { verified.checked = false; };
        filter();
        const refresh = tool('Refresh', async () => {
          if ($('dlgOk').disabled) return;
          refresh.disabled = true;
          choices = []; filter();
          const fresh = await load();
          if (session !== S.session || !select.isConnected) return;
          refresh.disabled = false;
          if (!Array.isArray(fresh)) { hint.textContent = tr(deskFailure); return; }
          choices = fresh; filter();
        });
        await ask({title:'Close HOLD',okText:'Confirm',body:[el('p',{},raw(issuePlace(r))),
          el('p',{},raw([modelLabel(r.modelId),r.cavity].join(' · '))),
          ...(!visitPreview() ? [el('label',{for:'bookingSearch',text:'Find a booking'}),search,refresh,hint,
            el('label',{for:'bookingLink',text:'Approved booking number'}),select,
            el('label',{},verified,tr('I checked the wheel and its HOLD tag.'))] :
            [el('p',{class:'note',text:'No matching approved booking. Check the tag, shift and cavity with Quality.'})]),
          S.ctx.synthetic && !confirmedRules() ? el('label',{},el('input',{type:'checkbox',name:'release'}),tr('Released without a rejection booking')) : null],
          validate:async a=>{
            const match=choices.find(x=>x.bookingId===a.booking);
            const bookingId = match?.bookingId || null, released = !!a.release;
            if (!bookingId && !released) return 'Choose an approved booking';
            if (bookingId && released) return 'Check the approved booking, station, model and cavity.';
            if (bookingId && !a.verifiedWheel) return 'Check the wheel and tick the HOLD tag confirmation.';
            try {
              const reply = await call(deskPath+'/'+encodeURIComponent(r.id)+'/finish',{session,method:'POST',body:{bookingId,released,effectiveId:match?.effectiveId,effectiveVersion:match?.effectiveVersion}});
              if (reply?.id !== r.id) return deskFailure;
            } catch (e) {
              if (e.status !== 409 || visitPreview()) return deskFailure;
              select.value = ''; verified.checked = false;
              return 'The booking or HOLD changed. Refresh and check again.';
            }
          }});
        if (session===S.session) desk(manage, holds);
      }));
      if (manage && !r.resolved && (!held || !traceRequired() || visitPreview() || S.ctx.registerRole === 'QualityManager')) box.append(tool('Mark resolved', async () => {
        await ask({ title: 'Resolve this problem?', okText: 'Mark resolved',
          body: [el('p', {}, raw(issuePlace(r))), el('p', { text: 'This changes the report only. The booking remains unchanged.' }),
            ...(held && confirmedRules() ? [el('p',{class:'note warn',text:'Confirmation sets the detection time. Ask the maker to book in this shift. If the window has passed, refer the tag to Quality.'})] : []),
            ...(held && !r.modelId ? [el('label',{for:'holdModel',text:'Model'}), holdModels()] : []),
            ...(held ? [el('label', { for: 'confirmedDie', text: 'Cavity confirmed by the Section Incharge' }),
              el('input', { id: 'confirmedDie', name: 'cavity', maxLength: 40 })] : [])],
          validate: async a => {
            const modelId = r.modelId || Number(a.holdModel);
            if (held && !modelId) return 'Choose a model.';
            if (held && !a.cavity?.trim()) return 'Enter the confirmed cavity.';
            if (held && !modelOf(modelId)?.dies.some(d=>d.isActive && d.cavityNo===a.cavity.trim())) return 'Choose a cavity listed for this model.';
            try {
              const reply = await call(deskPath + '/' + encodeURIComponent(r.id) + '/resolve', { session, method: 'POST', body: { cavity: a.cavity?.trim(), modelId: held ? modelId : undefined } });
              if (reply?.id !== r.id) return deskFailure;
            } catch { return deskFailure; }
          } });
        if (session === S.session) desk(manage, holds);
      }));
      return box;
    });
    await ask({ title: holds ? 'HOLD register' : manage ? 'Quality alerts' : 'My reports', noCancel: true, okText: 'Done',
      body: [el('p', { class: 'note', text: 'Open issues and reports resolved in the last 30 days.' }),
        tool(holds ? 'All reports' : 'HOLD register', () => { dlgDone(null); desk(manage, !holds); }),
        ...(holds && rows.length ? holdControls(records,rows) : []),
        ...(rows.length ? rows : [el('p', { text: 'No reports to show.' })])] });
  }
  // Refresh status in place. Never redraw a form or silently change its shift.
  // Derive the shift boundary from the configured plant calendar. Never guess
  // the end from the tablet's wall clock or a dashboard observation timestamp.
  function countPeriod(k) {
    const sample=clockSamples.get(S.ctx);
    const shifts=(S.cal.shifts||[]).map(x=>[x.shiftCode,x.startTime?.slice(0,5)])
      .filter(x=>/^([01]\d|2[0-3]):[0-5]\d$/.test(x[1])).sort((a,b)=>a[1].localeCompare(b[1]));
    const i=shifts.findIndex(x=>x[0]===k.shift);
    const now=sample&&plantMinute(new Date(sample.ms+performance.now()-sample.tick));
    if(!now||i<0||!isoDay(k.date))return {note:tr('Shift end unavailable. Check the shift total before saving.')};
    const next=(i+1)%shifts.length, time=shifts[next][1];
    const ended=now>=(next?k.date:addDays(k.date,1))+'T'+time;
    return {ended,note:ended?T('Shift ended at {0}. Check the shift total before saving.',time):
      T('Running count. Shift ends at {0}. Check the shift total before saving.',time)};
  }
  function countForSignal(signal,k){
    return myItems().find(i=>{
      if(i.bad||i.other||i.kind!=='Production'||i.payload.machineId!==signal.machineId)return false;
      const s=i.v?.submission;
      // Approved originals can be superseded. The server's countRecorded flag
      // follows their effective versions. Supplement it only with pending/local counts.
      if(s?(s.productionDate!==k.date||s.shiftCode!==k.shift||s.status==='Voided'||s.status==='Approved'||s.amendsSubmissionId):
        (i.o.held||i.o.state==='refused'))return false;
      const p=i.payload;
      return p.produced===0||signal.actual===0||(p.modelId===signal.modelId&&
        (p.dieId??null)===(signal.dieId??null)&&(p.castingCell==null||signal.cell==null||p.castingCell===signal.cell));
    });
  }
  function shiftHealth(k) {
    const status=el('div',{class:'shiftHealth'});
    const connection=el('span'), capacity=el('span'), warning=el('p',{role:'status',class:'note warn',hidden:true});
    const preview=visitPreview(), ctx=S.ctx;
    status.append(connection,capacity,warning);
    let lastEstimate=0;
    const set=(node,value)=>{if(node.textContent!==value)node.textContent=value;};
    async function refresh() {
      if(!status.isConnected || ctx!==S.ctx){clearInterval(timer);return;}
      const offline=S.offline || !navigator.onLine;
      connection.classList.toggle('healthy',!preview&&!offline);
      set(connection,tr(preview?'Offline practice':offline?'Offline · entries stay on this tablet':'Network available'));
      if(!preview){
        const sample=clockSamples.get(ctx);
        const drift=sample && Date.now()-sample.ms-(performance.now()-sample.tick);
        const alerts=[];
        if(sample && Math.abs(drift)>120000)alerts.push(tr('Clock differs by over two minutes. Check the tablet time before saving.'));
        const shifts=(S.cal.shifts||[]).map(x=>[x.shiftCode,x.startTime?.slice(0,5)]).filter(x=>/^([01]\d|2[0-3]):[0-5]\d$/.test(x[1])).sort((a,b)=>a[1].localeCompare(b[1]));
        const i=shifts.findIndex(x=>x[0]===k.shift);
        const now=plantMinute();
        if(i>=0 && isoDay(k.date) && now) {
          const next=(i+1)%shifts.length;
          const end=(next? k.date:addDays(k.date,1))+'T'+shifts[next][1];
          if(now>=end || now<k.date+'T'+shifts[i][1]) alerts.push(T('Outside shift {0}. Check the shift before saving.',k.shift));
          else if(Date.parse(end+'Z')-Date.parse(now+'Z')<=600000) alerts.push(T('Shift {0} ends at {1}. Check outstanding entries.',k.shift,shifts[next][1]));
        }
        set(warning,alerts.join(' '));warning.hidden=!alerts.length;
      }
      if(lastEstimate && Date.now()-lastEstimate<60000)return;
      lastEstimate=Date.now();
      let bytes;
      try {const est=await navigator.storage?.estimate?.();bytes=est.quota-est.usage;}catch{}
      const known=Number.isFinite(bytes),low=known && bytes<10485760;
      capacity.className=low?'lowSpace':known?'healthy':'';
      set(capacity,!known?tr('Browser storage unknown'):low?tr('Low browser storage. Check queued entries.'):T('Browser space · about {0} MB free',fmtN(Math.floor(bytes/1048576))));
    }
    const timer=setInterval(refresh,15000);
    queueMicrotask(refresh);
    return status;
  }
  function machiningLosses(items) {
    const sum = category => items.reduce((n,i) => n + (i.kind === 'Rejection' && i.payload.category === category ? i.payload.quantity : 0), 0);
    return { setting:sum('Setting'), mr:sum('MR'), cram:sum('CRAM') };
  }
  function lossLine({setting,mr,cram}) {
    return el('div',{class:'hint'},T('Setting {0} · MR {1} · CRAM {2}',fmtN(setting),fmtN(mr),fmtN(cram)));
  }
  function progressPanel(k, items, partial, machines) {
    const scan = inspectDrafts(k);
    const posted = items.filter(i => i.src === 'server' && !['Voided','Returned'].includes(i.v.submission.status));
    const total = (kind, field) => posted.reduce((n,i) => n + (i.kind === kind && i.payload.category !== 'Setting' ? (i.payload[field] ?? 0) : 0), 0);
    const missing = machines.filter(m => !posted.some(i => i.kind === 'Production' && i.payload.machineId === m.id));
    const pending = posted.filter(i => ['Submitted','Verified'].includes(i.v.submission.status)).length;
    const returned = items.filter(i => i.src === 'server' && i.v.submission.status === 'Returned').length;
    const cells = [['Produced',missing.length || !posted.some(i=>i.kind==='Production') ? null : total('Production','produced')],['Rejected',total('Rejection','quantity')],['Rework',total('Rework','operations')],['Awaiting verification or approval',pending]];
    return el('section', { class:'card progress' }, el('h2',{text:'My shift progress'}),
      el('p',{class:'hint',text:'Listed server entries, including pending bookings. Setting is separate.'}),
      el('div',{class:'metrics'}, cells.map(([label,n])=>el('div',{},el('strong',{text:partial || n == null?'–':fmtN(n)}),el('span',{text:label})))),
      !partial && confirmedRules() && stationOf(k.station)?.stage==='MC' ? lossLine(machiningLosses(posted)) : null,
      items.some(i=>i.src==='tablet') ? el('p',{class:'note warn',text:'Entries waiting on this tablet are excluded from these figures.'}) : null,
      partial ? el('p',{class:'note warn',text:'Incomplete list. Refresh before checking totals.'}) : null,
      el('div',{class:'shiftWork'},
        el('span',{},T('Drafts · {0}',scan.incomplete ? '–' : Object.keys(scan.records).length)),
        el('span',{},T('On this tablet · {0}',items.filter(i=>i.src==='tablet').length)),
        el('span',{},T('Returned for correction · {0}',partial?'–':returned)),
        machines.length ? el('span',{},T('Machines counted · {0} of {1}',partial?'–':machines.length-missing.length,machines.length)):null),
      el('details',{},el('summary',{text:'Shift checklist'}),
        !partial && machines.length ? el('p',{},T('Machines without your production count · {0}',missing.map(m=>m.code).join(', ') || '–')) : null,
        el('p',{text:'Check outstanding reports and HOLD tags. Confirm which machines actually ran.'}),
        tool('Alerts',()=>desk(false))));
  }
  const DETECTION_TIME = 'Choose a detection time in this shift, no later than now.';
  function plantMinute(at = new Date()) {
    // Practice uses a fixed synthetic production day. Real offline saves use the tablet clock in plant time.
    if (visitPreview() && !arguments.length) return '9999-12-31T23:59';
    const zone = S.cal.timeZone;
    try {
      const parts = new Intl.DateTimeFormat('en-GB', { timeZone: !zone || zone === 'India Standard Time' ? "Asia/Kolkata" : zone,
        year:'numeric', month:'2-digit', day:'2-digit', hour:'2-digit', minute:'2-digit', hourCycle:'h23' }).formatToParts(at);
      const t = Object.fromEntries(parts.map(p => [p.type,p.value]));
      return t.year+'-'+t.month+'-'+t.day+'T'+t.hour+':'+t.minute;
    } catch { return ''; }
  }
  // Re-read the clock at Save, including after a draft or a shift change.
  function punchMinute(k, at) {
    if (visitPreview()) return k.date + (k.shift === 'S2' ? 'T20:45' : 'T08:45');
    return plantMinute(at);
  }
  function foundInput(k, value, original) {
    const field = el('input', {type:'datetime-local', name:'detectedLocal', id:'whenFound', value:value || ''});
    if (autoDetect()) {
      field.readOnly = true;
      field.value = original ? (original.detectedLocal || '') : punchMinute(k);
    }
    const shifts = [...(S.cal.shifts || [])].sort((a,b)=>a.startTime.localeCompare(b.startTime));
    const i = shifts.findIndex(s=>s.shiftCode===k.shift);
    if (!original && i >= 0 && isoDay(k.date)) {
      field.min = k.date + 'T' + shifts[i].startTime.slice(0,5);
      const until = Date.parse(k.date + 'T' + shifts[(i+1)%shifts.length].startTime.slice(0,5)+'Z') + (i+1===shifts.length?86400000:0);
      if (Number.isFinite(until)) field.max = new Date(until-60000).toISOString().slice(0,16);
    }
    return el('div',{},el('label',{for:'whenFound', text:autoDetect() ? (original ? (original.detectedLocal ? 'Original detection time (plant time)' : 'Detection time was not recorded on this entry.') : 'Detection time (automatic at Save, plant time)') : 'When was the defect found? (Plant time, optional)'}),field);
  }
  // One local key per draft. Never replace a sibling draft from a second tab.
  // Production scopes recovery to the exact attendance stint. Practice assigns
  // a fresh stint on reload, so use its synthetic station, day and shift.
  const draftPrefix = k => 'qr.recovery.' + owner() + '.' + JSON.stringify(k) + '.' +
    (visitPreview() ? 'practice' : S.ctx.openShift?.id) + '.';
  const DRAFT_CHECK = 'Drafts could not be checked. Stay in this shift and ask the Quality Manager.';
  const DRAFT_MOVE = 'Resume or discard your drafts before changing shifts or stations.';
  const DRAFT_CLOSE = 'Resume or discard your drafts before handover.';
  const DRAFT_WAIT = 'Shift change in progress. Keep this form open and check the shift before saving.';
  const draftKinds = ['Rejection','Production','Transfer','Rework','WipCount','LeakTest'];
  function readDraft(text) {
    const row = JSON.parse(text);
    if (!row?.payload || typeof row.payload !== 'object' || Array.isArray(row.payload) ||
        !timeOf(row.at) || !draftKinds.includes(row.kind)) throw Error(DRAFT_CHECK);
    return row;
  }
  // Readable drafts remain visible even when a neighbouring row cannot be read.
  // A partial scan is never evidence that it is safe to leave the stint.
  function inspectDrafts(k) {
    const texts=Object.create(null), records = Object.create(null), damaged = [], prefix = draftPrefix(k);
    const legacy = 'qr.draft.'+owner()+'.'+JSON.stringify(k)+'.'+S.ctx.openShift?.id;
    let incomplete = false, legacyText = null;
    try {
      const text = sessionStorage.getItem(legacy);
      legacyText=text;
      if (text !== null) {
        const old = JSON.parse(text);
        if (!old || Array.isArray(old) || typeof old !== 'object') throw Error(DRAFT_CHECK);
        for (const [id,row] of Object.entries(old)) {
          if (!id) throw Error(DRAFT_CHECK);
          const data = JSON.stringify(row);
          readDraft(data);
          if (localStorage.getItem(prefix+id) === null) localStorage.setItem(prefix+id,data);
        }
        sessionStorage.removeItem(legacy);
      }
    } catch {
      incomplete=true;
      if (legacyText!==null) damaged.push({key:legacy,text:legacyText,legacy:true});
    }
    try {
      for (const key of Object.keys(localStorage)) {
        if (!key.startsWith(prefix)) continue;
        let text=null;
        try {
          const id = key.slice(prefix.length);
          text=localStorage.getItem(key);
          if (!id) throw Error(DRAFT_CHECK);
          records[id] = readDraft(text);
          texts[id] = text;
        } catch {
          incomplete=true;
          if (text!==null) damaged.push({key,text});
        }
      }
    } catch { incomplete = true; }
    return {records,texts,incomplete,damaged};
  }
  function draftBlock(k, reason) {
    const {records,incomplete} = inspectDrafts(k);
    return incomplete ? DRAFT_CHECK : Object.keys(records).length ? reason : null;
  }
  // Each request owns its marker. Close also has an IndexedDB reservation.
  // An uncertain Start must fence its old attendance even after reload. A
  // retry targets the same expected attendance, so a late Start cannot move
  // a newer attendance. Never expire this fence merely because time passed.
  const movePrefix = prefix => 'qr.moving.'+prefix+'.';
  function moving(prefix) {
    const base = movePrefix(prefix);
    let closing=false;
    for (const key of Object.keys(localStorage)) if (key.startsWith(base)) {
      const value = localStorage.getItem(key);
      if (value==='pending/start') return 'start';
      const until = Number(value?.split('/')[0]);
      if (until > Date.now()) {
        if (value.endsWith('/start')) return 'start';
        closing=true;
      } else localStorage.removeItem(key);
    }
    return closing ? 'close' : false;
  }
  async function withDraftGate(k, reason, send) {
    const prefix = draftPrefix(k), key = movePrefix(prefix)+Outbox.newId();
    const changing=reason===DRAFT_MOVE, previous=S.ctx.openShift?.id, session=S.session;
    let blocked, uncertain=false;
    try {
      if (!changing && moving(prefix)==='start') return {draftError:START_WAIT};
      localStorage.setItem(key,changing?'pending/start':String(Date.now()+120000));
      blocked = draftBlock(k,reason);
    } catch { blocked = DRAFT_CHECK; }
    try {
      if (blocked) return {draftError:blocked};
      if (changing && (await Outbox.pendingHolds(owner())).length) return {draftError:HOLD_WAIT};
      if (changing && (session!==S.session || previous!==S.ctx.openShift?.id)) return {draftError:SHIFT_ENDED};
      uncertain=changing;
      const result=await send();
      if (changing) {
        // Do not release the fence if recording the completed change fails.
        // R124: a Start that kept the same attendance (an older server) ended nothing.
        if (!visitPreview() && result?.id!==previous) localStorage.setItem(endedKey(previous),'changed');
      }
      uncertain=false;
      return result;
    } catch(e) {
      if (changing && e.status>=400 && e.status<500 && e.status!==408 && e.code!=='stint_changed') uncertain=false;
      throw e;
    } finally {
      if (!uncertain) try { localStorage.removeItem(key); } catch { /* fail closed */ }
    }
  }
  // An interrupted or remotely ended stint may still have local work. Keep
  // this view read-only. Never retarget a punch or inherit its old timestamp.
  const UNREADABLE = 'This draft cannot be read.';
  const NOT_OFFERED = 'This type of entry is unavailable at this station.';
  const ASIDE = 'Set aside';
  const REMOVE_OLD = 'Remove earlier draft';
  const asidePrefix = () => 'qr.quarantine.'+owner()+'.';
  function recoverButton({key,text,legacy=false}, archive=true) {
    const own=owner(), session=S.session, visit=S.visit, view=S.view;
    const same=()=>S.session===session && S.visit===visit && S.view===view && owner()===own;
    const label=archive?ASIDE:REMOVE_OLD;
    return tool(label,async()=>{
      if (!same() || !await ask({title:label,body:[el('p',{text:archive
        ? 'Keep a separate copy on this tablet for the Quality Manager? Nothing will be sent.'
        : 'Remove this local copy only after checking it with the Quality Manager. This cannot be undone.'})],
        okText:label,okClass:'danger'}) || !same()) return;
      try {
        const id=key.slice(key.lastIndexOf('.')+1);
        const move=async()=>{
          if (!same()) return;
          if (!legacy && id && (await Outbox.draftState(own,id))?.hold) return toast(HOLD_WAIT);
          const changed=await serialDraft((mark,state)=>{
            if (state?.hold) return 'hold';
            if (!same()) return false;
            const source=legacy?sessionStorage:localStorage;
            if (source.getItem(key)!==text) return false;
            if (archive) {
              const copy=asidePrefix()+Outbox.newId();
              const value=JSON.stringify({key,text,legacy,at:new Date().toISOString()});
              localStorage.setItem(copy,value);
              if (localStorage.getItem(copy)!==value) throw Error(DRAFT_CHECK);
            }
            if (source.getItem(key)!==text) return false;
            source.removeItem(key);
            return true;
          },legacy ? null : id);
          if (!same()) return;
          if (changed==='hold') return toast(HOLD_WAIT);
          if (!changed) toast(DRAFT_CONFLICT);
          else if (archive) toast('Draft set aside on this tablet. Inform the Quality Manager.');
          if (view==='shift') renderShift();
          else if (view==='start') renderStart();
        };
        if (hasLocks && !legacy) await navigator.locks.request('register-draft:'+own+':'+id,
          {ifAvailable:true},lock=>lock?move():toast(DRAFT_BUSY));
        else await move();
      } catch { if(same()) toast(DRAFT_CHECK); }
    });
  }
  function earlierDrafts() {
    if (visitPreview() || S.ctx.registerRole !== 'Operator') return null;
    const base = 'qr.recovery.'+owner()+'.', current = shiftKey();
    const rows = [];
    try {
      for (const key of Object.keys(localStorage)) {
        if (!key.startsWith(base) || (current && key.startsWith(draftPrefix(current)))) continue;
        let text=null;
        try {
          text=localStorage.getItem(key);
          const tail=key.slice(base.length), split=tail.lastIndexOf('}.');
          const k=JSON.parse(tail.slice(0,split+1));
          const row=readDraft(text);
          rows.push(el('details',{},el('summary',{},raw([k.station,fmtDate(k.date),k.shift,kindLabel(row.kind),fmtTime(row.at)].join(' · '))),
            el('p',{},raw(savedDetails(row.kind,row.payload))),
            el('p',{},raw([row.payload.castingDate,row.payload.castingShift,row.payload.remarks].filter(Boolean).join(' · '))),
            recoverButton({key,text},false)));
        } catch {
          rows.push(el('div',{class:'row'},el('span',{text:UNREADABLE}),text===null?null:recoverButton({key,text})));
        }
      }
    } catch { rows.push(el('p',{class:'note warn',text:DRAFT_CHECK})); }
    return rows.length ? el('section',{class:'card earlierDrafts'},
      el('h2',{text:'Earlier drafts'}),
      el('p',{class:'note warn',text:'Read only. Check these entries with the Quality Manager before entering anything again.'}),rows) : null;
  }
  const START_WAIT = 'Shift change not confirmed. Open Change station and start the shift you want again, the new one or this one, before entering anything.';
  const HOLD_WAIT = 'A HOLD is waiting for confirmation. Check the pending HOLD before continuing.';
  const HOLD_REFUSED = 'HOLD was refused. Check the tag and model, then try again.';
  const CHECK_HOLD = 'Check pending HOLD';
  const OTHER_REVISION = 'Another version was saved. Check these values with the Quality Manager before discarding this draft.';
  const DRAFT_CONFLICT = 'This draft changed in another tab. The newer draft was not replaced. Note your changes and reopen the draft.';
  const SHIFT_ENDED = 'This shift changed or ended. Note your entries and refresh before continuing.';
  const endedKey = id => 'qr.ended.' + id;
  function rememberEnd(id, reason = "changed") {
    if (!id || visitPreview()) return;
    try { localStorage.setItem(endedKey(id),reason); } catch { toast(DRAFT_CHECK); }
  }
  function endedHere(id) {
    return !visitPreview() && id && localStorage.getItem(endedKey(id)) !== null;
  }
  window.addEventListener('storage',e=>{
    const id=S.ctx?.openShift?.id;
    if (!id || e.key!==endedKey(id) || !e.newValue || visitPreview()) return;
    $('app').querySelector('form')?.attendanceEnded?.(id);
    toast(SHIFT_ENDED);
    // Only replace a passive shift board. Keep typed values and dialogs intact.
    if (S.view==='shift' && !document.querySelector('dialog[open], #app form')) {
      S.view='refreshing';
      $('app').replaceChildren(el('p',{class:'note warn',text:SHIFT_ENDED}));
      start({keepForm:true});
    }
  });
  // Browsers without Web Locks serialise the revision comparison and the
  // localStorage change inside a readwrite transaction's request callback.
  // This database contains no draft payloads. Practice tabs share it too.
  let gateDb;
  async function serialDraft(change,id) {
    if (!visitPreview()) return Outbox.guardDraft(owner(),change,id);
    if (hasLocks) return change();
    if (!gateDb) gateDb = new Promise((resolve,reject)=>{
      const request=indexedDB.open('qr.draft-guard',1);
      request.onupgradeneeded=()=>request.result.createObjectStore('gate');
      request.onerror=()=>reject(request.error);
      request.onsuccess=()=>resolve(request.result);
    });
    const db=await gateDb.catch(e=>{gateDb=null;throw e;});
    return new Promise((resolve,reject)=>{
      const tx=db.transaction('gate','readwrite');
      let result;
      tx.objectStore('gate').get(0).onsuccess=()=>{
        try { result=change(); } catch(e) { reject(e); }
      };
      tx.oncomplete=()=>resolve(result);
      tx.onabort=()=>reject(tx.error);
    });
  }
  async function discardStored(k,id,shown) {
    if (!await discardDraft() || S.view!=='shift' || !S.ctx?.openShift ||
        JSON.stringify(k)!==JSON.stringify(shiftKey())) return;
    const key=draftPrefix(k)+id;
    const remove=async()=>{
      if ((await Outbox.draftState(owner(),id))?.hold) return toast(HOLD_WAIT);
      const removed=await serialDraft((mark,state)=>{
        if (state?.hold) return 'hold';
        if (localStorage.getItem(key)!==shown) return false;
        localStorage.removeItem(key);
        return true;
      },id);
      if (removed==='hold') return toast(HOLD_WAIT);
      if (S.view==='shift') renderShift();
      if (!removed) toast(DRAFT_CONFLICT);
    };
    try {
      if(navigator.locks) await navigator.locks.request('register-draft:'+owner()+':'+id,
        {ifAvailable:true}, lock=>lock ? remove() : toast(DRAFT_BUSY));
      else await remove();
    } catch { toast('Draft storage unavailable.'); }
  }
  const DRAFT_USED = 'This draft was already saved or placed on HOLD. Check the shift and Alerts.';
  const DRAFT_BUSY = 'This draft is already open in another tab. Check that tab before continuing.';
  function waitForDraftExit(form) {
    if (!form?.isConnected) return Promise.resolve();
    return new Promise(resolve=>{
      const observer = new MutationObserver(()=>{
        if (!form.isConnected) { observer.disconnect(); resolve(); }
      });
      observer.observe($('app'),{childList:true,subtree:true});
    });
  }
  async function resumeDraft(k, station, id, r) {
    const session=S.session, own=owner(), visit=S.visit;
    const open = async () => {
      const state = await Outbox.draftState(own,id);
      if (session!==S.session || visit!==S.visit || S.view!=='shift') return;
      if (endedHere(S.ctx.openShift?.id)) { toast(SHIFT_ENDED); return; }
      const snapshot=inspectDrafts(k);
      r = snapshot.records[id];
      if (!r || !station.kinds.includes(r.kind)) { renderShift(); return; }
      if (state?.hold) return retryHold(own,id,state.hold);
      if (state?.done || (visitPreview() && localStorage.getItem('practice.used.'+id))) {
        // A consumed ID does not authorise deleting a different revision.
        if (state?.revision && state.revision===r.rev) {
          await serialDraft(()=>{
            const key=draftPrefix(k)+id;
            if (localStorage.getItem(key)===snapshot.texts[id]) localStorage.removeItem(key);
          });
          if (session===S.session && visit===S.visit) renderShift();
        } else {
          const panel=el('section',{class:'card',role:'status'},el('p',{class:'note warn',text:OTHER_REVISION}),
            el('p',{},raw(describe(r.kind,r.payload).title)),el('p',{},raw(savedDetails(r.kind,r.payload))),
            el('p',{},raw(r.payload.remarks||'')));
          $('app').querySelector('.revisionReview')?.remove();
          panel.classList.add('revisionReview'); $('app').prepend(panel);
        }
        toast(DRAFT_USED); return;
      }
      if($('toast').classList.contains("delivery138"))$('toast').hidden=true;
      renderForm({kind:r.kind,station,initial:r.payload,draftId:id,recovered:true,guided:r.guided===true,draftRevision:snapshot.texts[id]});
      const form=$('app').querySelector('form');
      await waitForDraftExit(form);
    };
    try {
      if (navigator.locks) await navigator.locks.request('register-draft:'+own+':'+id,{ifAvailable:true},lock=>lock?open():toast(DRAFT_BUSY));
      else await open(); // IndexedDB still arbitrates the final save.
    } catch { toast('Draft storage unavailable.'); }
  }
  function draftControls(k, station) {
    const {records,texts,incomplete,damaged} = inspectDrafts(k);
    const rows = Object.entries(records).map(([id,r])=>{
      const label=el('span',{},raw([kindLabel(r.kind),fmtTime(r.at)].join(' · ')));
      if (!station.kinds.includes(r.kind)) return el('div',{class:'row'},label,el('span',{text:NOT_OFFERED}),
        recoverButton({key:draftPrefix(k)+id,text:texts[id]}));
      return el('div',{class:'row'},el('span',{class:'chip draft',text:'Draft'}),label,
        tool('Resume draft',()=>resumeDraft(k,station,id,r)),
        tool('Discard draft',()=>discardStored(k,id,texts[id])));
    });
    for (const row of damaged) rows.push(el('div',{class:'row'},el('span',{text:UNREADABLE}),recoverButton(row)));
    if (incomplete) rows.unshift(el('p',{class:'note warn',role:'alert',text:DRAFT_CHECK}));
    return rows.length?el('section',{class:'card'},el('h2',{text:'Unsent drafts'}),rows):null;
  }
  function support({ back, home, place, kind, guard, count = false } = {}) {
    const bar = el('div', { class: 'support' });
    if (back) bar.append(tool('Back', back));
    if (home) bar.append(tool('My Shift Summary', home));
    const help = {
      Rejection: 'Choose the defect and model. If a required cavity cannot be read, keep the wheel on HOLD and ask the Section Incharge.',
      Production: 'Enter the machine count for this shift. Zero means the machine did not run.',
      Rework: 'Choose the booking point, operation and work location. Record each weld separately.',
      LeakTest: 'Check the wheel number, casting date and test result before saving.',
      Transfer: 'Check the destination and the number of wheels moved.',
      WipCount: 'Enter the number of wheels counted at this station.'
    };
    const advice = help[kind] || 'Check the station, production day and shift. Review entries waiting on this tablet before handover.';
    bar.append(tool('Help', () => ask({ title: 'Help', okText: 'Done', noCancel: true,
      body: [el('p', { text: advice }), el('p', { text: 'If an entry is waiting for confirmation, do not enter it again.' })] })));
    if (place) bar.append(tool('Report a Problem', () => fileIssue(place)), tool('Alerts', () => desk(false)));
    if (isReviewer() || visitPreview()) bar.append(tool(visitPreview() ? 'QM preview' : 'Quality alerts', () => desk(true)));
    if (place && kind === 'Rejection' && guard) {
      const record=tool('Record HOLD', () => fileIssue(place, true, guard));
      record.dataset.holdAction='true';
      bar.append(record);
    }
    if (place || isReviewer()) {
      try {
        if (Object.keys(localStorage).some(key=>key.startsWith(issuePrefix())))
          bar.append(tool('Earlier tablet reports',()=>problemList(isReviewer())));
      } catch { /* The shared desk remains available. */ }
    }
    if (count) bar.append(el('div', { id: 'supportCount', role: 'status', class: 'note' }));
    return bar;
  }
  function issueContext(k, machineId, ref) {
    const st = k && stationOf(k.station);
    return st && { station: st.code, shop: st.shopId, date: k.date, shift: k.shift,
      machine: st.machines?.find(m => m.id === machineId)?.code, ref };
  }
  const lastSavedId = id => !!S.savedInfo && typeof id === 'string' && id.toLowerCase() === S.savedInfo.id.toLowerCase();
  function recentChoices(station,field,id) {
    try {
      const key=recentKey(station,'choices',field);
      const old=recentDefects(key).filter(Number.isSafeInteger);
      if (Number.isSafeInteger(id)) localStorage.setItem(key,JSON.stringify([...new Set([id,...old])].slice(0,3)));
      return old;
    } catch { return []; }
  }
  function rememberEntry(k, kind, station, payload, at, id) {
    for(const field of ['machineId','modelId']) recentChoices(k.station,field,payload[field]);
    S.savedInfo = { id, visit: S.visit, key: JSON.stringify(k), kind, payload, at,
      machine: station.machines?.find(m => m.id === payload.machineId)?.code };
  }
  function lastEntry(k) {
    const r = S.savedInfo;
    if (!r || r.visit !== S.visit || r.key !== JSON.stringify(k)) return null;
    return el('div', { class: 'note ok savedSummary', role: 'status' },
      tr('Last saved on this tablet'),' · ',raw(k.station+' · '+fmtDate(k.date)+' · '+k.shift+' · '+r.id.slice(0,8)),
      ' · ',
      raw([savedDetails(r.kind,r.payload), fmtTimeSec(r.at)].filter(Boolean).join(' · ')));
  }
  function savedDetails(kind,p,detailsOnly=false) {
    const d = describe(kind,p);
    if (kind !== 'Rejection') return detailsOnly ? '' : [d.title,p.modelId && modelLabel(p.modelId),
      p.dieId && T('die {0}',dieCavity(p.modelId,p.dieId))].filter(Boolean).join(' · ');
    return [!detailsOnly && d.title,p.machineId && machineName(p.machineId),p.modelId && modelLabel(p.modelId),
      p.dieId && T('die {0}',dieCavity(p.modelId,p.dieId) || dieName(p.dieId)),
      p.detectedLocal && localSaid(p.detectedLocal),p.detectionShift].filter(Boolean).join(' · ');
  }
  const recentKey = (station,kind,category) => 'qr.recent.' + owner() + '.' + JSON.stringify([station,kind,category]);
  function recentDefects(key) {
    try { const names=JSON.parse(localStorage.getItem(key)); return Array.isArray(names)?names.slice(0,6):[]; } catch { return []; }
  }
  const discardDraft = () => ask({ title: 'Discard unsaved changes?', body: [el('p', { text: 'Only this form will be cleared. Saved entries stay on the tablet or server.' })], okText: 'Discard changes', okClass: 'danger' });

  function renderStart(prefill) {
    S.view = 'start';
    const app = $('app');
    const stations = S.ctx.stations || [];
    if (!stations.length) { app.replaceChildren(el('section', { class: 'card' }, el('h2', { text: 'No station assigned' }), el('p', { text: 'Ask the administrator to assign you to your station.' }))); return; }
    const form = el('form', { class: 'card' });
    const locationKey='station135:'+S.session.userId;
    let preferred;
    try { preferred=localStorage.getItem(locationKey); } catch {}
    let station = (prefill && stationOf(prefill.station)) || stations.find(s=>s.code===preferred) || stations[0];
    // R53 (Astra H1): the production day and shift this screen offers by default; checked again against the server's calendar
    // when Start is pressed (the day or shift may have turned while the screen was open)
    // Astra R82 (low): the operator's start screen counts days from the production day, so an unreadable one is said, with Try again,
    // as on the reviewers' screens (R82 drew nothing: addDays threw on it)
    if (!isoDay(S.cal?.productionDate)) {
      const again = el('button', { type: 'button', class: 'btn', text: 'Try again', onclick: () => { S.dayRetry = true; start(); } });
      app.replaceChildren(el('section', { class: 'card' }, el('p', { class: 'note bad', role: 'alert', text: 'The production day could not be read. Press Try again.' }), again));
      if (S.dayRetry) { S.dayRetry = false; again.focus(); }
      return;
    }
    const date0 = S.cal.productionDate, shift0 = S.cal.currentShift;
    // R54 (Astra M1): the day and the shift each remember whether the person chose them (a choice survives the redraw below)
    let dayTouched = !!(prefill && prefill.touched && prefill.touched.day), shiftTouched = !!(prefill && prefill.touched && prefill.touched.shift);
    // R54 (Astra M1): a Start whose calendar check got no answer is confirmed by pressing Start again for the same day and shift
    let confirmedFor = null;
    const stationField = el('fieldset', {}, el('legend', { text: 'Station' }), el('div', { class: 'choices wide' }, stations.map(s =>
      el('label', { class: 'choice' }, el('input', { type: 'radio', name: 'station', value: s.code, checked: s.code === station.code, onchange: () => { station = s; drawMachines(); } }),
        el('span', {}, s.name, el('small', { text: `${s.code} · ${stageLabel(s.stage)}` }))))));
    const shiftField = el('fieldset', {}, el('legend', { text: 'Shift' }), el('div', { class: 'choices shifts' }, S.cal.shifts.map(sh =>
      el('label', { class: 'choice' }, el('input', { type: 'radio', name: 'shift', value: sh.shiftCode, checked: sh.shiftCode === ((prefill && prefill.shift) || S.cal.currentShift), onchange: () => { shiftTouched = true; } }),
        el('span', {}, T('Shift {0}', sh.shiftCode), el('small', { text: sh.shiftCode === S.cal.currentShift ? T('from {0} · now', sh.startTime.slice(0, 5)) : T('from {0}', sh.startTime.slice(0, 5)) }))))));
    const dateId = nid('date');
    const dateField = el('div', {}, el('label', { for: dateId, text: 'Production day' }),
      el('select', { id: dateId, name: 'date', onchange: () => { dayTouched = true; } }, [date0, addDays(date0, -1)].concat(prefill && prefill.date && prefill.date !== date0 && prefill.date !== addDays(date0, -1) ? [prefill.date] : []).map(d =>
        el('option', { value: d, text: d === date0 ? T('{0} (today)', fmtDate(d)) : d === addDays(date0, -1) ? T('{0} (yesterday – a night shift that began yesterday)', fmtDate(d)) : fmtDate(d), selected: prefill && prefill.date ? prefill.date === d : d === date0 }))));
    const machinesBox = el('div');
    function drawMachines() {
      const ms = station.machines || [];
      if (!ms.length) { machinesBox.replaceChildren(el('p', { class: 'hint', text: 'No machines are chosen at this station.' })); return; }
      // R83 (plant decision): Quality cannot tell at Start which machines are running; each entry names its machine instead
      if (!machinesAtStart()) { machinesBox.replaceChildren(el('p', { class: 'hint', text: T('You name the machine on each entry ({0} machines at this station).', ms.length) })); return; }
      const all = el('button', { type: 'button', class: 'btn', text: 'Select all', onclick: () => machinesBox.querySelectorAll('input[name=machine]').forEach(c => { c.checked = true; }) });
      machinesBox.replaceChildren(el('fieldset', {}, el('legend', { text: T('Machines you run this shift ({0} at this station)', ms.length) }),
        el('div', { class: 'choices' }, ms.map(m => el('label', { class: 'choice' }, el('input', { type: 'checkbox', name: 'machine', value: m.id, checked: !!(prefill && prefill.machines && prefill.machines.includes(m.id)) }), el('span', {}, m.code, el('small', { text: m.name }))))),
        el('div', { class: 'row', style: 'margin-top:.5rem' }, all)));
    }
    drawMachines();
    const err = el('p', { class: 'error', role: 'alert', hidden: true });
    const startBtn = el('button', { type: 'submit', class: 'btn primary wide', text: 'Start my shift', 'data-close-guard': 'start' });
    // B11 (Astra M3): a handover the Quality Manager confirmed for this person ended that stint, here as on the server
    const qmEnded = S.ctx.handedOverShift;
    form.append(el('h2', { text: 'Start your shift' }),
      ...(qmEnded ? [el('p', { class: 'note warn', role: 'status', text: T('The Quality Manager confirmed your handover at {0} ({1}, shift {2}) at {3}. Entries of that shift are no longer accepted. To go on punching, start your shift again.', qmEnded.stationCode, fmtDate(qmEnded.productionDate), qmEnded.shiftCode, fmtTime(qmEnded.handoverAt)) })] : []),
      el('p', { class: 'muted', text: machinesAtStart() ? 'Choose where you work and the machines you run. Every entry you punch carries your name, this station and this shift.' : 'Choose where you work and the shift. Every entry you punch carries your name, this station and this shift.' }),
      ...(prefill && prefill.turned ? [el('p', { class: 'note warn', role: 'alert', text: T('The production day or shift changed while this screen was open. It is now {0}, shift {1}: check the day and the shift below, then press "Start my shift" again.', fmtDate(prefill.turned.date), prefill.turned.shift) })] : []),
      stationField, shiftField, dateField, machinesBox, ...clockNote(), err, startBtn);
    form.addEventListener('submit', async ev => {
      ev.preventDefault(); err.hidden = true;
      const fd = new FormData(form);
      // R83: without the machine list at Start, every machine of the station is offered on the entries. R83 follow-up (Astra R83 M2):
      // the SERVER takes the station's machines in service for the chosen day AND shift; the tablet sends none (its list is the
      // day's, which can hold a machine retired between shifts) and shows the set the server recorded (the open shift's machines)
      const machines = machinesAtStart() ? fd.getAll('machine').map(Number) : [];
      const needs = machinesAtStart() && !noMachineStage(station.stage) && (station.machines || []).length > 0 && station.kinds.some(k => k === 'Production' || k === 'Rejection' || k === 'LeakTest');
      if (needs && !machines.length) { err.textContent = tr('Choose at least one machine you run this shift.'); err.hidden = false; return; }
      const v0 = S.visit, sess0 = S.session, same = () => S.visit === v0 && S.session === sess0;
      startBtn.disabled = true;
      try {
        // R53 (Astra H1): the calendar is read again first. If the production day or the current shift changed while this screen was
        // open, the screen is drawn again with the new day and shift chosen, and the person presses Start again to confirm (the
        // previous day stays offered for a deliberate late start)
        const previousId=S.ctx.openShift?.id;
        const now = await call('/api/register/context').catch(e => { if (e && e.network) return null; throw e; });
        if (!same()) return;
        // R54 (Astra M1): no answer: the choices stay, and Start is pressed again (for this same day and shift) to start without the check
        const chosen = fd.get('date') + '|' + fd.get('shift');
        if (!now && confirmedFor !== chosen) {
          confirmedFor = chosen;
          err.textContent = T('The server\'s calendar could not be checked, so your shift was NOT started. Check that the production day ({0}) and the shift ({1}) are right, then press "Start my shift" again.', fmtDate(fd.get('date')), fd.get('shift'));
          err.hidden = false; startBtn.disabled = false; return;
        }
        // R54 (Astra M1): the day and the shift are judged separately: one the person chose on purpose is kept as chosen, one left as
        // first offered follows the calendar when it turned
        if (now?.context?.automaticDetection && !visitPreview()) {
          const server = utcMs(now.context.serverUtc);
          if (!Number.isFinite(server) || Math.abs(Date.now()-server) > 120000)
            throw new Error(tr('Check the tablet clock and start the current shift before saving.'));
        }
        if (now && applyContext(now)) {
          const dayTurned = S.cal.productionDate !== date0, shiftTurned = S.cal.currentShift !== shift0;
          if ((dayTurned && !dayTouched) || (shiftTurned && !shiftTouched)) {
            await keepContext(); if (!same()) return;
            renderStart({ station: station.code, machines, date: dayTouched ? fd.get('date') : undefined, shift: shiftTouched ? fd.get('shift') : undefined,
              touched: { day: dayTouched, shift: shiftTouched }, turned: { date: S.cal.productionDate, shift: S.cal.currentShift } });
            return;
          }
        }
        const os = S.ctx.openShift;
        const chosenOpen = os && os.stationCode === station.code && os.productionDate === fd.get('date') &&
            os.shiftCode === fd.get('shift') && (!machinesAtStart() ||
              (os.machineIds?.length === machines.length && machines.every(id=>os.machineIds.includes(id))));
        if (now && previousId!==os?.id) {
          rememberEnd(previousId);
          await keepContext();
          // R124: a Start whose answer was lost did arrive: this is the shift that was asked for.
          if (same()) { await operatorHome(); toast(chosenOpen ? 'Shift started.' : SHIFT_ENDED); }
          return;
        }
        // R124: staying after a change that got no answer takes a new attendance for this same shift, so that the unanswered change is
        // refused if it still arrives. Nothing is entered before the server says so.
        const stay = chosenOpen && moving(draftPrefix(shiftKey())) === 'start';
        if (chosenOpen && !stay) {
          await operatorHome();
          return;
        }
        const start = () => call('/api/register/shift/start', { method: 'POST', body: { stationCode: station.code, productionDate: fd.get('date'), shiftCode: fd.get('shift'), machineIds: machines,
          expectedAttendanceId: os?.id || '00000000-0000-0000-0000-000000000000', app: APP_N, ...(stay ? { renew: true } : {}) } });
        if (os) {
          const result = await withDraftGate(shiftKey(),DRAFT_MOVE,start);
          if (result?.draftError) throw Error(tr(result.draftError));
        } else await start();
        const res = await call('/api/register/context?date=' + fd.get('date'));
        if (!same()) return;
        applyContext(res);
        try { localStorage.setItem(locationKey,station.code); } catch {}
        toast('Shift started.');
        await keepContext();
        await operatorHome();
      } catch (e) { if (!same()) return; err.textContent = tr(e.message); err.hidden = false; startBtn.disabled = false; }
    });
    const startPlace = () => issueContext({ station: station.code, date: form.elements.date.value, shift: form.elements.shift.value });
    const initialStart = JSON.stringify([...new FormData(form)]);
    const leaveStart = async () => {
      if (initialStart !== JSON.stringify([...new FormData(form)]) && !await discardDraft()) return;
      if (form.isConnected && S.ctx.openShift && !startBtn.disabled) renderShift();
    };
    app.replaceChildren(...[support({ back: S.ctx.openShift ? leaveStart : null, place: startPlace, count: true }),
      notSavedCard(), pendingHoldCard(), earlierDrafts(), form, pendingRebooksCard(), returnedCard(null)].filter(Boolean));
    renderOutboxCount();
    closeBanner();
    // R52: while the saved entries are still opening (a slow or held upgrade: see the note at the top) the tablet CAN store
    // entries; only a queue that failed to open is reported as unable to store
    if (!S.durable && !Outbox.isBlocked()) app.prepend(el('p', { id: 'noStore', class: 'note bad', role: 'alert', text: 'This tablet cannot store entries, so Save will not work. Use the installed register app in Chrome, or write entries on the paper slip.' }));
    // R53 (Astra M3): the queue is tried again every few seconds while the alert is shown; when it opens, the alert goes (onBlocked)
    if ($('noStore')) { const v = S.visit, retry = () => { if (!$('noStore') || S.visit !== v) return; Outbox.durable().then(ok => { if (ok) { S.durable = true; const a = $('noStore'); if (a) a.remove(); } else setTimeout(retry, 5000); }); }; setTimeout(retry, 3000); }
  }

  /** Merged list for the operator: entries the server has (with their state) and entries still on the tablet. */
  function myItems() {
    const k = shiftKey();
    const entries = markTwice(S.entries || []);
    // Astra R82 (seventh review) M3: an ID repeated in the returned answer holds its copy in this list too (both copies are held)
    const retTwice = returnedTwice();
    for (const v of entries) { const sub = v && typeof v === 'object' ? v.submission : null; if (sub && typeof sub.submissionId === 'string' && retTwice.has(sub.submissionId.toLowerCase())) { twice.add(v); twice.add(sub); } }
    // B8 (Astra H3): only the signed-in person's own tablet entries, whatever the list holds
    const me = owner();
    // Astra R82 (ninth review) M2: an entry of this tablet with an ambiguous server history is shown ONCE, as this tablet's card (its
    // number, the explanation and the way to the Quality Manager): every server copy of that number is left out of this list, and
    // the card is counted in no figure (`bad`: it withholds the board's confirmations, as an unreadable booking does)
    const amb = ambiguousIds();
    const server = entries.map(v => serverItem(v)).filter(x => !(typeof x.id === 'string' && amb.has(x.id.toLowerCase())));
    const known = new Set(server.map(x => x.id));
    // a tablet copy with the id of a server entry it does not match stays visible (never hidden behind the server copy)
    const local = (S.outbox || []).filter(o => o.owner === me && (!known.has(o.id) || o.state === 'refused' || ambiguousLocal(o))).map(o => {
      const x = { src: 'tablet', id: o.id, kind: o.kind, station: o.stationCode, payload: o.payload, at: o.savedAt, o, other: !(o.productionDate === k.date && o.shiftCode === k.shift) };
      if (ambiguousLocal(o)) x.bad = true;
      return x;
    });
    return [...local, ...server].sort((a, b) => compareTimes(b.at, a.at));
  }
  // Never show an earlier payload under a later version number, even for a partial response.
  function currentRecord(s) {
    if (!s || !posInt(s.currentVersion) || !Array.isArray(s.versions)) return null;
    const matches = s.versions.filter(v => v?.versionNo === s.currentVersion);
    return matches.length === 1 ? matches[0] : null;
  }
  const currentPayload = s => currentRecord(s)?.payload;
  // Fable R82 M1: one booking listed more than once in the same answer cannot be told apart, so no copy is decided or returned.
  // markTwice marks every copy (the list item and its submission) and returns the list.
  const twice = new WeakSet();
  /** the review cards held only because their ID is remembered as repeated in their row (rowDrill): released by a whole-row read */
  const heldByMemory = new WeakSet();
  function markTwice(items) {
    const by = new Map();
    for (const it of Array.isArray(items) ? items : []) {
      const s = it && typeof it === 'object' && it.submission && typeof it.submission === 'object' ? it.submission : it;
      if (!s || typeof s !== 'object' || !isGuid(s.submissionId)) continue;
      const k = s.submissionId.toLowerCase(), b = by.get(k) || { n: 0, copies: [] };
      b.n++; b.copies.push(it, s); by.set(k, b);
    }
    for (const b of by.values()) if (b.n > 1) b.copies.forEach(o => twice.add(o));
    return items;
  }
  const identifiable = s => isGuid(s?.submissionId) && !twice.has(s) && !!currentRecord(s);
  /** The IDs (lower case) listed more than once in this person's returned answer, all its pages. */
  function returnedTwice() {
    const list = S.session && S.returnedFor === S.session.userId && Array.isArray(S.returned) ? S.returned : [], n = new Map();
    for (const v of list) { const id = v?.submission?.submissionId; if (isGuid(id)) n.set(id.toLowerCase(), (n.get(id.toLowerCase()) || 0) + 1); }
    return new Set([...n].filter(([, c]) => c > 1).map(([id]) => id));
  }
  /** Astra R82 M3: one of the operator's server bookings as listed: `bad` when it is repeated in the answer, has no single current
   *  version (exactly one record of the current version, with a payload). A bad booking shows only "could not be shown in full",
   *  has no Correct action and is counted in no figure; its payload is never read (R82 read machineId of a missing version and
   *  left the operator's screen blank). The reviewers' stricter check of every field (submissionKnown) is not applied here: the
   *  operator's own list shows what the server holds, and a decision is never taken from it. */
  function serverItem(v, other) {
    const s = v && typeof v === 'object' ? v.submission : null;
    let ok = false;
    try { const p = s && typeof s === 'object' ? currentPayload(s) : null; ok = identifiable(s) && !!p && typeof p === 'object' && !Array.isArray(p) && figuresKnown(s.kind, p); } catch { ok = false; }
    const item = { src: 'server', id: s?.submissionId, kind: s?.kind, station: s?.stationCode, payload: (ok && currentPayload(s)) || {}, at: s?.createdAt, v: s && typeof s === 'object' ? v : { submission: {} }, bad: !ok };
    if (other) item.other = true;
    return item;
  }
  // Astra R82 follow-up (answer 4): the records left out are counted as entries, never as bookings (two copies are not two bookings)
  /** Astra R82 follow-up M4: the fields the operator's figures add up or group by, by kind, within the server's bounds: a whole
   *  number (never a string such as "9", which R82 joined to 2 as 92), and a machine as a whole number or none. Nothing else of the
   *  booking is checked here (the reviewers' decisions and the server check every field). */
  function figuresKnown(kind, p) {
    const whole = (x, lo, hi) => Number.isInteger(x) && x >= lo && x <= hi;
    if (p.machineId != null && !whole(p.machineId, 1, 2147483647)) return false;
    // Astra R82 (seventh review) M4: as the server requires (RegisterValidation): a production count and a reject found at GDC or in
    // machining name their machine. Earlier PO, PT and FI rows can predate machine capture. Check "no rejects" is a true/false tick, never the string "false"
    if (p.noRejectsConfirmed != null && typeof p.noRejectsConfirmed !== 'boolean') return false;
    switch (kind) {
      case 'Production': return p.machineId != null && whole(p.produced, 0, QTY_MAX);
      case 'Rejection': return (p.machineId != null || ['PO','PT','FI'].includes(p.detectionStage)) && whole(p.quantity, 1, QTY_MAX);
      case 'Transfer': return whole(p.quantity, 1, QTY_MAX);
      case 'Rework': return whole(p.operations, 1, QTY_MAX);
      case 'WipCount': return whole(p.countedQuantity, 0, COUNT_MAX);
      default: return true;   // a leak test (one wheel) and any other kind add nothing to these figures
    }
  }
  const NOT_CONFIRMED_LEFT_OUT = 'Ran; cannot be confirmed while an entry is not shown in full';
  // Astra R82 (eighth review) M4
  /** R84 (Astra R83 follow-up M3): the casting shifts of a casting date: the shifts in force, or before the S1/S2 cutover the
   *  schedule in force then (the server's CastingSchedule). Without a cutover, or without a valid date, the shifts in force. */
  function castingShiftsOn(day) {
    const now = ((S.cal && S.cal.shifts) || []).map(x => x.shiftCode);
    const cs = S.ctx && S.ctx.castingShifts;
    if (!cs || !cs.cutover || !day || !isoDay(day) || day >= cs.cutover) return now;
    return Array.isArray(cs.before) ? cs.before.slice() : [];
  }
  // R84 (Astra R83 follow-up M2)
  const NO_MACHINES_IN_SERVICE = 'No machines are in service at this station for this shift. Check the station and shift or ask the Quality Manager.';
  const ZERO_NOT_CONFIRMED_LEFT_OUT = 'Count 0; cannot be confirmed while an entry is not shown in full';
  const NOT_CONFIRMED_CAPPED = 'Ran; cannot be confirmed while not every entry of the shift is listed';
  const ZERO_NOT_CONFIRMED_CAPPED = 'Count 0; cannot be confirmed while not every entry of the shift is listed';
  // Astra R82 (ninth review) M2: an entry of this tablet whose server history is ambiguous is shown in full (its own card) but is in
  // no figure: the board and the summary say so in their own words, and no machine is shown as confirmed meanwhile
  // Astra R82 (tenth review), answer 2: the shorter chips Astra proposed; the note under the board gives the reason
  const NOT_CONFIRMED_WAITING = 'Ran — confirmation pending';
  const ZERO_NOT_CONFIRMED_WAITING = 'Count 0 — confirmation pending';
  const WAITING_ONE = '{0} entry awaits a check of its version history and is not counted.';
  const WAITING_MANY = '{0} entries await a check of their version history and are not counted.';
  const waitingNote = n => n ? el('p', { class: 'note warn', role: 'status', text: Tn(n, WAITING_ONE, WAITING_MANY) }) : null;
  const LEFT_OUT_ONE = '{0} entry could not be shown in full and is not counted.';
  const LEFT_OUT_MANY = '{0} entries could not be shown in full and are not counted.';
  // Astra R82 follow-up M1: the form's controls whose key in the values differs from their name, the choices other choices depend
  // on (cleared with them, as their own change event clears them), and what is said when such a choice changed without its event
  const FORM_KEYS = Object.freeze({ note: '_note', reason: '_reason', noRejects: 'noRejectsConfirmed' });
  const DEPENDS = Object.freeze({ category: ['defect'], reworkStage: ['reworkOperation', 'defect'], reworkOperation: ['defect'], bookingPoint: ['reworkOperation', 'defect'], modelId: ['dieId'], cavityUnreadable: ['dieId'] });
  const FORM_MOVED = 'A choice on this form changed without being recorded, so nothing was saved. The form now shows that choice: check the form and press Save again.';
  const normVal = x => x == null || x === false ? '' : String(x);   // an unticked box is false or absent alike
  const sameVal = (a, b) => normVal(a) === normVal(b);
  const leftOutNote = n => n ? el('p', { class: 'note warn', role: 'status', text: Tn(n, LEFT_OUT_ONE, LEFT_OUT_MANY) }) : null;
  // Fable R82 M2: a reviewer is told what to do and given the button for it; the operator, who decides nothing, is only told
  function unreadableCard(s, decides = true) {
    return el('li', { class: 'entry' },
      isGuid(s?.submissionId) ? el('h3', { text: T('Booking {0}', idText(bookingRef(s.submissionId))) }) : '',
      decides ? unreadableNote() : el('p', { class: 'note warn', role: 'status', text: UNREADABLE_SHOWN }));
  }
  // Fable R82 M2/L4: the note with a Refresh button beside it; a button it holds back points to the note (aria-describedby)
  function unreadableNote(...held) {
    const id = nid('unread');
    held.filter(b => b && b.disabled).forEach(b => b.setAttribute('aria-describedby', id));
    return el('div', { class: 'row' }, el('p', { class: 'note warn', role: 'status', id, text: UNREADABLE_BOOKING }),
      el('button', { type: 'button', class: 'btn', text: 'Refresh', onclick: () => go(S.view) }));
  }

  /** R62 (Astra R61 M7): a returned booking whose current version is an HOD's month-end resolution: the month is closed, so an HOD
   *  (never the maker) corrects it. The server says so (awaiting "hod_correction"); for older answers, the current version's route, or
   *  its author when it is not the maker's. Returns the current version, or null. */
  function hodCorrectionDue(v) {
    const s = v && v.submission;
    if (!s || s.status !== 'Returned' || s.amendsSubmissionId || s.isReversal) return null;
    const cur = (s.versions || []).find(x => x.versionNo === s.currentVersion);
    if (!cur) return null;
    if (v.awaiting) return v.awaiting === 'hod_correction' ? cur : null;
    if (cur.route) return cur.route === 'HodResolution' ? cur : null;
    return cur.submittedBy !== s.createdBy ? cur : null;
  }
  /** R83 follow-up (Fable L7): the server's refusal for a change to a FINAL month, said before the form is filled: from the context's
   *  month-end setting (the HOD's correction days) and the plant's production day now. Null while the month may still change (or the
   *  server sends no setting). The server stays the judge: it checks again on Save. */
  function monthFinalText(date) {
    const n = S.ctx && S.ctx.monthEndHodDays, today = S.cal && S.cal.productionDate;
    if (!Number.isInteger(n) || n < 0 || !isoDay(date) || !isoDay(today)) return null;
    const [y, m] = date.split('-').map(Number);
    if (today < new Date(Date.UTC(y, m, 1 + n)).toISOString().slice(0, 10)) return null;   // month m (1-12): index m is the next month
    const name = new Date(Date.UTC(y, m - 1, 1)).toLocaleString('en-GB', { month: 'long', year: 'numeric', timeZone: 'UTC' });
    return `${name} is final: the HOD's correction days after month-end have passed. Nothing in it can be changed now.`;
  }
  const hodCorrectionText = cur => T('Returned to the HODs: correct it after month-end (last corrected by {0})', personName(cur.submittedBy));
  function stateChip(item) {
    if (item.src === 'tablet') {
      const o = item.o;
      if (o.held) return el('span', { class: 'chip missing', text: 'Check before sending' });
      if (o.state === 'refused') return el('span', { class: 'chip refused', text: o.code === 'receipt_mismatch' ? 'NOT saved' : 'Not accepted' });
      if (o.state === 'awaiting') return el('span', { class: 'chip awaiting', text: 'Awaiting server confirmation' });
      return el('span', { class: 'chip saved', text: 'Saved on this tablet' });
    }
    const s = item.v.submission;
    if (s.amendsSubmissionId) return el('span', { class: 'chip ' + s.status.toLowerCase(), text: T(s.isReversal ? 'Reversal · {0}' : 'Amendment · {0}', tr(item.v.statusText)) });
    if (hodCorrectionDue(item.v)) return el('span', { class: 'chip returned', text: 'Returned to the HODs for correction (month closed)' });
    const map = { Submitted: ['submitted', twoLevel() ? 'Pending For Verification' : 'Submitted for approval'], Verified: ['verified', 'Verified, awaiting approval'], Returned: ['returned', 'Returned for correction'], Approved: ['approved', 'Approved'], Voided: ['voided', 'Voided as duplicate'] };
    const [c, t] = map[s.status] || ['submitted', item.v.statusText];
    return el('span', { class: 'chip ' + c, text: t });
  }

  function startNotice(k) {
    try {
      if (moving(draftPrefix(k))==='start') return el('p',{class:'note warn',role:'status',text:START_WAIT});
    } catch { return el('p',{class:'note warn',text:DRAFT_CHECK}); }
    return null;
  }
  const NO_DAILY_GDC = 'No valid GDC assignment for this shift. Ask the Section Incharge for today’s list and refresh. Do not use yesterday’s list.';
  // A receipt between pointerdown and click must not detach the pressed control.
  const activePresses = new Set(), touchTokens=new Map();
  let pendingShift = null;
  document.addEventListener('pointerdown', e => {
    if (S.view === 'shift' && e.target.closest?.('button,a,input,label')) {
      activePresses.add(e.pointerId);
      if(e.pointerType==='touch'||e.pointerType==='pen')touchTokens.set(e.pointerId,{});
    }
  }, true);
  function releasePress(e) {
    if (e.type === 'blur') {activePresses.clear();touchTokens.clear();}
    else {activePresses.delete(e.pointerId);touchTokens.delete(e.pointerId);}
    if (!activePresses.size && pendingShift) setTimeout(() => {
      const pending = pendingShift;
      if (!pending || activePresses.size) return;
      pendingShift = null;
      if (S.view === 'shift' && S.session === pending.session && S.visit === pending.visit) renderShift();
    }, 0);
  }
  document.addEventListener('keydown',e=>{
    if(S.view==='shift' && [' ','Enter'].includes(e.key) && e.target.closest?.('button,a,input,label')) activePresses.add(e.key);
  },true);
  document.addEventListener('keyup',e=>releasePress({pointerId:e.key}),true);
  document.addEventListener('pointerup',e=>{
    const pointerId=e.pointerId;
    if(e.pointerType==='touch'||e.pointerType==='pen'){
      const token=touchTokens.get(pointerId);
      if(token)setTimeout(()=>{if(token===touchTokens.get(pointerId))releasePress({pointerId});},400);
    }
    else releasePress(e);
  },true);
  document.addEventListener('pointercancel',releasePress,true);
  window.addEventListener('blur',releasePress);
  function renderShift() {
    if (S.view === 'shift' && activePresses.size) {
      pendingShift = {session:S.session,visit:S.visit};
      return;
    }
    pendingShift = null;
    // R53 (Astra M1, H2): a stint closed meanwhile (a Close answered while a form was open) is never drawn as open
    if (!S.ctx.openShift || !stationOf(S.ctx.openShift.stationCode)) { renderStart(); return; }
    S.view = 'shift'; const focused = /^new-/.test(document.activeElement?.id) ? document.activeElement.id : null;   // R129: an answer that redraws the screen leaves the focus where it was
    const k = shiftKey(); const station = stationOf(k.station); const os = S.ctx.openShift;
    const items = myItems();
    const mine = items.filter(i => !i.other);
    const shiftMachines = (station.machines || []).filter(m => os.machineIds.includes(m.id));
    const head = el('section', { class: 'card' },
      el('div', { class: 'row between' },
        el('div', {}, el('h2', { text: T('{0} · Shift {1}', tr(station.name), k.shift) }),
          el('p', { class: 'muted', text: shiftMachines.length && machinesAtStart() ? T('{0} · started {1} · machines {2}', fmtDate(k.date), fmtTime(os.startedAt), shiftMachines.map(m => m.code).join(', ')) : T('{0} · started {1}', fmtDate(k.date), fmtTime(os.startedAt)) })),
        el('div', { class: 'row' },
          el('button', { type: 'button', class: 'btn', text: machinesAtStart() ? 'Change station or machines' : 'Change station', onclick: () => renderStart({ station: k.station, shift: k.shift, date: k.date, machines: os.machineIds }) }),
          el('button', { type: 'button', class: 'btn primary', text: 'Hand over / close my shift', onclick: renderOperatorHandover }))),
      takeCloseNote(),
      shiftNote(), ...clockNote(), shiftHealth(k),
      el('p', { id: 'outboxCount', class: 'note', text: '' }),
      // R53 (Fable UI/UX F12): offline, one amber note says it all (the server list is expected to be missing); online, a list that
      // could not be loaded is said in red
      S.offline ? el('p', { class: 'note warn', text: T('Offline: working from the shift kept on this tablet ({0}). Entries are saved here and sent when the network returns; your entries on the server are listed once it answers.', fmtTime(S.offline)) })
        : S.entriesError ? el('p', { class: 'note bad', role: 'alert', text: 'Your entries on the server could not be loaded. Entries saved on this tablet are shown; the list fills in once the server answers.' }) : null,
      S.totals ? el('p', { class: 'note warn', text: T('Showing the latest {0} of {1} entries.', fmtN((S.entries || []).length), fmtN(S.totals)) }) : null);
    if (confirmedRules() && ['PO','PT','FI'].includes(station.stage)) head.append(el('p',{class:'note',text:station.stage==='PO'
      ? 'Production comes from Casting. Do not enter it again.' : 'Production comes from the Machine Shop. Do not enter it again.'}));
    const actions = el('section', { class: 'card', 'aria-labelledby': 'actTitle' }, el('h2', { id: 'actTitle', text: 'Punch' }),
      station.kinds.length ? null : el('p', { class: 'note', text: 'Nothing is entered at this station now.' }),   // R128 L22: never an empty card
      el('div', { class: 'actions' }, station.kinds.map(kind => el('button', { type: 'button', id: 'new-' + kind, class: 'btn primary', text: kindLabel(kind), onclick: () => renderForm({ kind, station, guided:true }) }))));
    const left = el('div', {}, actions, productionLinks131(station.shopId));
    // A later version must not leave an obsolete defect in the banner or Repeat.
    if (S.savedInfo && items.some(i => lastSavedId(i.id) &&
        (i.bad || (i.src === 'server' ? i.v.submission.currentVersion !== 1 ||
          ['Returned','Voided'].includes(i.v.submission.status) : i.o.held || i.o.state === 'refused'))))
      S.savedInfo = null;
    const recent = S.savedInfo;
    const quick = el('div',{class:'row quick'},station.kinds.length ? el('button',{id:'newEntry137',type:'button',class:'btn primary',text:'New entry',onclick:()=>{
      if(!quick.isConnected)return;
      const picker=el('div',{class:'actions',id:'choose137'},station.kinds.map(kind=>tool(kindLabel(kind),()=>{
        if(picker.isConnected && !endedHere(S.ctx.openShift?.id))renderForm({kind,station,guided:true});
      })),tool('Back to Shift',renderShift));
      quick.replaceChildren(picker);newStep(picker);picker.querySelector('button')?.focus();
    }}) : null);
    if (recent && !confirmedRules() && !recent.guided && recent.visit === S.visit && recent.key === JSON.stringify(k) && station.kinds.includes(recent.kind)
        && ['Rejection','Rework'].includes(recent.kind)) {
      quick.append(tool('Repeat last entry',async()=>{
        if (!await ask({title:'Prepare another entry?',body:[el('p',{},raw(describe(recent.kind,recent.payload).title)),
          el('p',{text:'Check the new wheel or operation. Save separately only if this is a different punch.'})],okText:'Prepare entry'}) || !quick.isConnected) return;
        const payload = clean(recent.kind, recent.payload);
        delete payload.remarks; delete payload.detectedLocal; delete payload.holdTag;
        delete payload.selectionTrace;
        if(S.ctx.machineAssist&&S.ctx.synthetic){delete payload.castingDate;delete payload.castingShift;}
        renderForm({ kind:recent.kind, station, initial:payload, repeated:true });
      }));
    }
    // R53 (Astra M4, Fable UI/UX F04): when the server's list did not load, the board and the list never read as "nothing punched"
    const unknown = !!S.entriesError;
    // R54 (Astra M2): without a current server list the board counts only this tablet's own entries (rows of an older read are not
    // presented as figures)
    // Astra R82 M3: bookings that cannot be shown in full are counted in no figure, and the board and the summary say how many
    const usable = i => !i.bad && !(traceRequired() && !noMachineStage(station.stage) && i.kind === "Rejection" && i.payload.machineId == null);
    const unread = unknown ? 0 : mine.filter(i => !usable(i) && i.src !== "tablet").length, counted = mine.filter(usable);
    // Astra R82 (ninth review) M2: this tablet's entries awaiting a check of an ambiguous history (shown, counted in no figure)
    const waiting = mine.filter(i => i.bad && i.src === 'tablet').length;
    // Astra R82 (eighth review) M4: a list cut at its limit (the latest 1,000 of 1,001) leaves entries of the shift out just as an
    // unreadable one does: no machine is then shown as confirmed (zero production or no rejects)
    const listed = (S.entries || []).length, capped = !unknown && listed >= LIST_LIMIT && S.totals !== listed;
    // R84 (Astra R83 follow-up M2): with no machine list at Start the shift's roster (resolved by the server) is the list, even when it
    // is empty: a shift can have no machine in service although the station had machines earlier in the day
    if (makerFlow() && station.stage==='GDC' && S.ctx.dailyRequired &&
        !(S.ctx.dailyCells||[]).some(a=>a.day===k.date && shiftMachines.some(m=>m.id===a.machineId) && !previousAllocationExpired(k.date,a.cell)))
      left.append(el('p',{class:'note bad',id:'allocationMissing',role:'status',text:NO_DAILY_GDC}));
    const boardMachines = machinesAtStart() ? (shiftMachines.length ? shiftMachines : station.machines) : shiftMachines;
    if (!machinesAtStart() && !shiftMachines.length && (station.kinds.includes('Production') || station.kinds.includes('LeakTest') || (station.kinds.includes('Rejection') && !noMachineStage(station.stage)))) left.append(el('p', { class: 'note warn', role: 'status', id: 'noMachinesInService', text: NO_MACHINES_IN_SERVICE }));
    if(S.ctx.synthetic && S.ctx.machineAssist && confirmedRules() && ['GDC','MC'].includes(station.stage) && boardMachines.length){
      const quick=el('details',{id:'machine135',open:!!$('machine135')?.open},el('summary',{text:'Start from machine'}));
      const eligible=boardMachines.filter(m=>station.stage!=='GDC'||!S.ctx.dailyRequired||(S.ctx.dailyCells||[]).some(a=>a.day===k.date&&a.machineId===m.id&&a.modelId>0&&a.dieId>0&&!previousAllocationExpired(k.date,a.cell)));
      const choices=station.kinds.filter(kind=>['Rejection','Production','Rework'].includes(kind));
      const open=(m,kind,qr=false)=>renderForm({kind,station,quickMachine:m.id,qr});
      if(choices.includes('Rejection')){
        const scan=el('input',{type:'text',autocomplete:'off','aria-label':'Machine QR label',placeholder:'Machine QR label'});
        scan.onkeydown=e=>{
          if(e.key!=='Enter')return;
          e.preventDefault();
          const id=/^RJWLQR:M:([1-9][0-9]{0,8})(?::[^:]*)?$/i.exec(scan.value.trim());
          const m=id&&eligible.find(a=>a.id===Number(id[1]));
          if(m)open(m,'Rejection',true);else toast('Machine unavailable for this shift or cell.');
        };
        quick.append(el('label',{},tr('Machine QR label'),scan));
      }
      for(const m of eligible)quick.append(el('div',{class:'row quick'},choices.map(kind=>tool(m.code+' · '+kindLabel(kind),()=>open(m,kind)))));
      if(choices.includes('Production')&&!unknown&&!capped&&!unread&&!waiting){
        const missing=eligible.filter(m=>!counted.some(i=>i.kind==='Production'&&i.payload.machineId===m.id));
        if(missing.length)actions.append(el('details',{},el('summary',{},tr('No count from you'),raw(' · '+missing.length)),
          el('div',{class:'row quick'},missing.map(m=>tool(m.code+' · '+kindLabel('Production'),()=>open(m,'Production'))))));
      }
      actions.append(quick);
      if(choices.includes('Production') && S.ctx.andonPreview && !S.offline && S.online){
        // Load on demand, using the same scoped endpoint as a single entry. No bulk booking.
        const summary=el('details',{id:'readings135'},el('summary',{text:'Review dashboard counts'}));
        const table=el('div',{'aria-live':'polite'});
        const timing=el('p',{class:'note warn'});
        let generation=0;
        const load=tool('Refresh',async()=>{
          if(load.disabled||!summary.isConnected||!summary.open)return;
          const session=S.session, own=++generation;
          const live=()=>generation===own&&summary.isConnected&&session===S.session&&summary.open;
          load.disabled=true;
          timing.textContent=countPeriod(k).note;
          table.replaceChildren();
          const pending=eligible.map(m=>{
            const cell=el('span',{text:'Loading…'});
            table.append(el('div',{class:'row quick'},el('strong',{},raw(m.code)),cell));
            return {m,cell};
          });
          async function read(){
            while(live() && pending.length){
              const {m,cell}=pending.shift();
              try{
                const result=await call('/api/register/production-preview?machine='+m.id+'&day='+encodeURIComponent(k.date),{live});
                if(!live())return;
                const signal=result.signal;
                if(result.state!=='current'||signal?.machineId!==m.id||signal.day!==k.date||
                   signal.shift!==k.shift||!Number.isSafeInteger(signal.actual)||signal.actual<=0){
                  cell.textContent=tr('Check machine');continue;
                }
                cell.textContent=[modelLabel(signal.modelId),tr('Shift output'),fmtN(signal.actual),fmtTime(signal.at)].join(' · ');
                if(result.countRecorded||countForSignal(signal,k))cell.append(raw(' · '+tr('Count already recorded.')));
                cell.after(tool('Production count',()=>open(m,'Production')));
              }catch{if(live())cell.textContent=tr('Unavailable');}
            }
          }
          try{await Promise.all([read(),read()]);}finally{if(generation===own)load.disabled=false;}
        });
        summary.append(timing,load,table);
        summary.ontoggle=()=>{
          if(summary.open){load.click();return;}
          generation++;load.disabled=false;table.replaceChildren();
        };
        actions.append(summary);
      }
    }
    if (station.kinds.includes('Production')) left.append(machineBoard(boardMachines, unknown ? mine.filter(i => i.src === 'tablet' && !i.bad) : counted, unknown, unread, capped, waiting, confirmedRules() && station.stage === 'MC'));
    const listCard = el('section', { class: 'card', 'aria-labelledby': 'listTitle' }, el('h2', { id: 'listTitle', text: 'My entries this shift' }));
    const keptRows = unknown && S.entriesAt && items.some(i => i.src === 'server');
    if (keptRows) listCard.append(el('p', { class: 'note warn', role: 'status', text: T('Server figures unavailable: the list could not be read again. Entries from the server are as of {0} (the last time the list was read); entries kept on this tablet are as they are now. Do not punch an entry again because it is missing here.', fmtTime(S.entriesAt)) }));
    else if (unknown) listCard.append(el('p', { class: 'note warn', role: 'status', text: items.length ? 'Server figures unavailable: only the entries kept on this tablet are listed. Do not punch an entry again because it is missing here.' : 'Server figures unavailable: your entries on the server could not be listed. Do not punch an entry again because it is missing here.' }));
    // R53 (Fable UI/UX F20): entries held from an earlier version are explained once, above the list
    if (items.some(i => i.src === 'tablet' && i.o.held)) listCard.append(el('p', { class: 'note warn', text: 'Entries marked "Check before sending" were saved by an earlier version of the register on this tablet and were not sent. Check each against your entries: if it is right and not already there, press Send; if it is a second copy or an older correction, discard it. Ask the Quality Manager if you are not sure.' }));
    if (!items.length) { if (!unknown) listCard.append(el('p', { class: 'muted', text: 'Nothing punched yet.' })); }
    else listCard.append(el('ul', { class: 'list' }, items.map(entryCard)));
    // R55: the maker's summary (Date | Model | Qty) sits under the actions; it counts only what this screen already lists
    const summary = unknown ? null : makerSummary(counted, unread, waiting);
    if(summary && confirmedRules()) left.append(summary131(counted.map(i=>({
      id:i.id,kind:i.kind,p:i.payload,status:i.src==='tablet'?'Local':i.v.submission.status,
      qty:i.kind==='Rework'?i.payload.operations:i.payload.quantity
    })),!!(unread||waiting||capped||S.totals>listed),false,null,[k.date,k.shift,station.code,displayShop(station.shopId)]));
    if(confirmedRules()&&!unknown){
      const cmp=comparisons131(counted.map(i=>({kind:i.kind,p:i.payload,day:k.date,shift:k.shift,status:i.src==='tablet'?'Local':i.v.submission.status})),!!(unread||waiting||capped||S.totals>listed));
      if(cmp)left.append(cmp);
    }
    if (summary) left.append(summary);
    $('app').replaceChildren(...[support({ place: () => issueContext(k), home: () => {
      const target = $('msTitle') || $('boardTitle') || listCard;
      target.tabIndex = -1; target.focus(); target.scrollIntoView({ block: 'center' });
    } }), notSavedCard(), pendingHoldCard(), startNotice(k), head, lastEntry(k), quick, draftControls(k,station), earlierDrafts(),
      progressPanel(k, counted, unknown || capped || unread || waiting, station.kinds.includes('Production') ? boardMachines : []), el('div', { class: 'grid2' }, left, listCard), pendingRebooksCard(), returnedCard(k, new Set(items.filter(i => i.src === 'server' || (i.src === 'tablet' && ambiguousLocal(i.o))).map(i => i.id)))].filter(Boolean));
    renderOutboxCount();
    closeBanner();
    if (focused && document.activeElement === document.body) document.getElementById(focused)?.focus({ preventScroll: true });
  }

  /** Each machine of the shift: its count and rejects from the person's own entries (approved or not), as the handover will judge it. */
  function machineBoard(machines, items, unknown, unread = 0, capped = false, waiting = 0, machining = false) {
    const soft = !machinesAtStart();
    const rows = machines.map(m => {
      // B10 (Astra H1): an entry held from an earlier version is not counted until a person decides it (two copies may be one reject)
      const live = items.filter(i => i.payload.machineId === m.id && !(i.src === 'server' && ['Voided','Returned'].includes(i.v.submission.status)) && !(i.src === 'tablet' && (i.o.state === 'refused' || i.o.held)));
      const losses = machiningLosses(live);
      const prod = live.filter(i => i.kind === 'Production');
      const produced = prod.length ? prod.reduce((a, i) => a + (i.payload.produced || 0), 0) : null;
      // R82 (Fable check H3): setting usage adds 0 to rejection (plant rule, 7 Dec), as in the server's machine states
      const counted = live.filter(i => i.kind === 'Rejection' && i.payload.category !== 'Setting');
      const rejects = counted.reduce((a, i) => a + (i.payload.quantity || 0), 0);
      // R82 (Fable check 4): as the server (MachineShiftRules.Classify): every count that ran must be ticked
      const ran = prod.filter(i => (i.payload.produced || 0) > 0);
      const confirmed = ran.length > 0 && ran.every(i => i.payload.noRejectsConfirmed === true);
      let state, cls;
      // R53 (Astra M4): without the server's list only this tablet's own entries are known: never "No count yet" or 0 rejects
      if (unknown) {
        const tab = n => n === null || n === undefined ? '–' : T('{0} (tablet only)', fmtN(n));
        const tabRejects = counted.length ? rejects : null;
        return el('tr', {}, el('th', { scope: 'row', class: 'machineCode', text: m.code }), el('td', { class: 'num', text: tab(produced) }), el('td', { class: 'num', text: tab(tabRejects) }), el('td', {}, el('span', { class: 'chip submitted', text: 'Server figures unavailable' })));
      }
      // R83 follow-up (Fable M6): without a machine list at Start the board lists the station's machines in service, which the person
      // may not run: a missing count is said plainly, not in red
      if (produced === null && (rejects > 0 || losses.setting > 0)) { state = 'Production count pending'; cls = soft ? 'submitted' : 'missing'; }
      else if (produced === null) { state = soft ? 'No count from you' : 'No count yet'; cls = soft ? 'submitted' : 'missing'; }
      // Astra R82 (eighth review) M4: nor "confirmed zero production" while an entry of the shift is left out (unreadable, or beyond
      // a list cut at its limit): it may be another count of this machine. The readable count is still shown, with why
      else if (ran.length && prod.some(i => i.payload.produced === 0)) { state = 'Check counts'; cls = 'missing'; }
      else if (losses.setting && (!produced || (ran.length && ran.every(i=>i.payload.grossMachining===true) && losses.setting+losses.mr>produced))) { state='Check setting and production'; cls='missing'; }
      else if (rejects > 0 && (rejects > produced || ran.some(i => i.payload.noRejectsConfirmed === true))) { state = 'Rejects recorded — check production'; cls = 'missing'; }
      else if (produced === 0 && (unread || capped || waiting)) { state = unread ? ZERO_NOT_CONFIRMED_LEFT_OUT : capped ? ZERO_NOT_CONFIRMED_CAPPED : ZERO_NOT_CONFIRMED_WAITING; cls = 'missing'; }
      else if (produced === 0) { state = 'Confirmed zero production'; cls = 'ok'; }
      else if (rejects > 0) { state = 'Ran with rejects'; cls = 'ok'; }
      // Astra R82 (seventh review) M4: never an affirmative "no rejects" while an entry of the shift is left out (it may be a reject
      // of this machine); eighth review M4: nor while the list is cut at its limit
      else if (confirmed && unread) { state = NOT_CONFIRMED_LEFT_OUT; cls = 'missing'; }
      else if (confirmed && capped) { state = NOT_CONFIRMED_CAPPED; cls = 'missing'; }
      else if (confirmed && waiting) { state = NOT_CONFIRMED_WAITING; cls = 'missing'; }
      else if (confirmed) { state = machining && losses.setting ? 'No MR or CRAM (confirmed)' : 'Ran, no rejects (confirmed)'; cls = 'ok'; }
      else { state = 'Ran; confirm no rejects or punch them'; cls = 'missing'; }
      return el('tr', {}, el('th', { scope: 'row', class: 'machineCode', text: m.code }), el('td', { class: 'num', text: produced === null ? '–' : fmtN(produced) }), el('td', { class: 'num', text: fmtN(rejects) }), el('td', {}, el('span', { class: 'chip ' + cls, text: state }), machining ? lossLine(losses) : null));
    });
    return el('section', { class: 'card', 'aria-labelledby': 'boardTitle' }, el('h2', { id: 'boardTitle', text: soft ? 'Machines at this station this shift' : 'My machines this shift' }),
      unknown ? el('p', { class: 'note warn', text: 'Server figures unavailable: counts and rejects already on the server are not shown. Figures marked "tablet only" are entries kept on this tablet.' }) : leftOutNote(unread),
      unknown ? null : waitingNote(waiting),
      !unknown && capped ? el('p', { class: 'note warn', role: 'status', id: 'boardCapped', text: T('Only the latest {0} entries of this shift are listed, so no count of 0 and no "no rejects" is shown as confirmed.', fmtN((S.entries || []).length)) }) : null,
      el('div', { class: 'scroll' }, el('table', {}, el('thead', {}, el('tr', {}, el('th', { text: 'Machine' }), el('th', { class: 'num', text: 'Count' }), el('th', { class: 'num', text: 'Rejects' }), el('th', { text: 'State' }))), el('tbody', {}, rows))),
      el('p', { class: 'hint', text: soft ? 'The station\'s machines in service this shift. The counts and rejects are your own entries only.' : 'Every machine needs a count each shift: 0 if it did not run. A machine that ran with no rejects needs "No rejects" ticked on its count.' }));
  }

  const twinQty = o => { const p = o.payload || {}; return p.quantity ?? p.produced ?? p.countedQuantity ?? p.operations ?? null; };
  /** Astra R82 (tenth review) M1: a Correct or rebook pressed on a server copy whose entry this tablet holds with an ambiguous history
   *  is refused with the explanation, and the screen is drawn again without that copy. */
  // Astra R82 (eleventh review) M2: a failed read opens nothing either (the person is told the tablet could not check; nothing is sent)
  async function refuseAmbiguous(id, btn) {
    if (btn) btn.disabled = true;
    const st = await ambiguityNow(id);
    if (btn) btn.disabled = false;
    if (st === 'clear') return false;
    if (st === 'unknown') { toast(CANNOT_CHECK); return true; }
    toast(AMBIGUOUS_HISTORY);
    if (S.view === 'shift') renderShift();
    else { const sec = btn && btn.closest('section'); if (sec && sec.isConnected && typeof sec._redraw === 'function') { const n = sec._redraw(); if (n) sec.replaceWith(n); else sec.remove(); } }
    return true;
  }
  function entryCard(item) {
    if (item.src === 'server' && item.bad) return unreadableCard(item.v.submission, false);   // Astra R82 M3
    const d = describe(item.kind, item.payload, item.src === 'tablet' && ambiguousLocal(item.o));
    const li = el('li', { class: 'entry' }, el('div', { class: 'row between' }, el('h3', { text: d.heading }), stateChip(item)));
    d.lines.forEach(l => li.append(el('p', { class: 'meta', text: l })));
    if (item.src === 'server') addAge(li, item.v.submission);
    const meta = [item.station, T(item.src === 'tablet' ? 'saved {0}' : item.payload.detectionSource === 'tablet' ? 'Received {0}' : 'punched {0}', fmtTime(item.at))];
    const at = item.src === 'tablet' ? item.o : item.v.submission;
    if (item.payload.detectionSource && item.payload.detectedLocal && item.payload.detectionShift) {
      meta.push(T('Automatic detection · {0} · shift {1}',fmtDate(item.payload.detectedLocal.slice(0,10)),item.payload.detectionShift));
      if (item.src === 'server' && item.payload.detectionSource === 'tablet') {
        const elapsed = utcMs(at.createdAt) - utcMs(item.payload.deviceCapturedAt);
        if (Number.isFinite(elapsed)) meta.push(elapsed < 0 ? tr('Receipt precedes detection. Check the tablet clock.') :
          T('Reached the server {0} min after the wheel was found', Math.floor(elapsed/60000)));
      }
    }
    if (item.other) meta.push(T('for {0} shift {1}', fmtDate(at.productionDate), at.shiftCode));
    li.append(el('p', { class: 'meta', text: meta.join(' · ') }));
    const row = el('div', { class: 'row' });
    if (item.src === 'tablet' && item.o.held) {
      // B10 (Astra H1): an entry an earlier version left on the tablet is never sent on its own: two corrections of one entry saved by
      // older screens look like two ordinary entries. The operator (or the Quality Manager) checks it first. B11 (Astra H1): every
      // entry on the tablet when B11 first opened it is held, whichever earlier version (B8, B9 or B10) saved or last opened it.
      const o = item.o;
      // R53 (Fable UI/UX F20): the explanation is above the list; each card says only what is particular to it
      const twins = (S.outbox || []).filter(x => x.id !== o.id && x.owner === o.owner && x.held && x.kind === o.kind && x.stationCode === o.stationCode && x.productionDate === o.productionDate && x.shiftCode === o.shiftCode
        && (x.payload || {}).machineId === (o.payload || {}).machineId);
      if (twins.length) li.append(el('p', { class: 'note bad', text: twins.length === 1
        ? T('Possible duplicate: another held entry (× {0}) has the same action, machine, day and shift. Send only the right one.', fmtN(twinQty(twins[0])))
        : T('Possible duplicate: {0} other held entries have the same action, machine, day and shift. Send only the right one.', fmtN(twins.length)) }));
      if (o.lastError) li.append(el('p', { class: 'note', text: tr(o.lastError) }));
      li.append(idView('Entry number:', o.id));
      // an inherited entry the server refused for its content (not merely as sent by an older version) is corrected, never re-sent
      if (o.state !== 'refused' || o.code === 'app_out_of_date') row.append(el('button', { type: 'button', class: 'btn primary', text: 'Send', onclick: () => sendHeldLocal(o) }));
      else if (stationOf(item.station)) row.append(el('button', { type: 'button', class: 'btn primary', text: 'Correct and send again', onclick: () => correctLocal(item) }));
      row.append(el('button', { type: 'button', class: 'btn danger', text: 'Discard', onclick: () => discardLocal(o) }));
    } else if (item.src === 'tablet') {
      // Astra R82 (ninth review) M2: the explanation of an ambiguous history stays on the card whatever the last attempt said
      if (ambiguousLocal(item.o) && item.o.lastError !== AMBIGUOUS_HISTORY) li.append(el('p', { class: 'note warn', role: 'status', text: tr(AMBIGUOUS_HISTORY) }));
      const mismatch = item.o.state === 'refused' && item.o.code === 'receipt_mismatch';
      if (mismatch) li.append(el('p', { class: 'note bad', text: NOT_SAVED_REUSED }));   // R128: also for a copy an earlier version marked
      else if (item.o.clock && item.o.state === 'refused') li.append(el('p', { class: 'note bad', text: clockSaid(item.o) }));
      else if (item.o.lastError) li.append(el('p', { class: item.o.state === 'refused' ? 'note bad' : ambiguousLocal(item.o) && item.o.lastError === AMBIGUOUS_HISTORY ? 'note warn' : 'note', text: tr(item.o.lastError) }));
      // B7 (Astra M1): an entry whose send is unconfirmed shows its own number: the Quality Manager can find it under that number,
      // and the tablet keeps it until the server has settled it (received, or its number retired)
      if (item.o.uncertain || item.o.state === 'awaiting' || item.o.code === 'receipt_mismatch')
        li.append(idView('Entry number:', item.o.id));
      if (item.o.uncertain && item.o.state !== 'refused' && !ambiguousLocal(item.o))   // the ambiguous history's note says it already
        li.append(el('p', { class: 'hint', text: 'If it stays waiting while the network works, show this entry number to the Quality Manager. Do not enter it again.' }));
      if (item.o.state === 'refused') {
        // B7 (Astra H1): the server retired this entry's number, so no earlier send of it can still arrive
        if (item.o.retired && !expiredOffline(item.o)) li.append(el('p', { class: 'note', text: 'This entry is not in the register, and its number is closed, so an earlier send of it can never be stored. Correct it (it is sent under a new number) or discard it.' }));
        if (item.o.code === 'offline_expired') {
          // No correction can change the original capture time. Keep the local record.
          li.append(el('p',{class:'note warn',text:'Keep this entry for review. Do not enter it again.'}), idView('Entry number:',item.o.id), el('p',{text:'Expired entries stay here for review. They will not be sent again. Show their numbers to the Quality Manager.'}));
        } else if (item.o.code === 'machine_observation' && item.o.payload?.selectionTrace?.source) {
          li.append(idView('Entry number:',item.o.id),
            el('p',{class:'note warn',text:'The reading could not be verified. Show this number and the original reading to the Quality Manager before changing anything.'}));
        } else if (item.o.code === 'stint_changed') {
          li.append(el('p',{class:'note warn',text:'This attendance ended. Check this entry with the Quality Manager before entering it again or discarding it.'}));
        } else if (mismatch) {
          // R128: never a one-press "Correct and send again" here: a new number could book the wheel a second time
          row.append(el('button', { type: 'button', class: 'btn primary', text: 'Compare with the register', onclick: () => compareReused(item) }));
        } else if (item.o.code === 'stint_ended' && !item.o.retired) {
          // B10 (Astra H3): punched before the handover but sent after it: kept here; after starting the shift again, Send again
          li.append(el('p', { class: 'note warn', text: 'If this entry belongs to this shift, start your shift at this station again, then press "Send again". Otherwise show it to the Quality Manager.' }));
          row.append(el('button', { type: 'button', class: 'btn primary', text: 'Send again', onclick: () => sendAgainLocal(item.o) }));
        } else if (item.o.code === 'shift_closed' && !item.o.retired) {
          // B3 (Astra H5): the shift was closed before this entry arrived. It stays here for the Quality Manager: they reopen the
          // shift (then "Send again") or record it as an amendment (then discard this copy).
          li.append(el('p', { class: 'note warn', text: 'Show this entry to the Quality Manager: the plant QM reopens the shift, or it is recorded as an amendment. After a reopen, press "Send again".' }));
          row.append(el('button', { type: 'button', class: 'btn primary', text: 'Send again', onclick: () => sendAgainLocal(item.o) }));
        } else if (item.o.code === 'weld_one_operation') {
          // R74: an entry of several welds (an older screen queued it): corrected to one weld here, each other weld punched anew
          li.append(el('p', { class: 'note warn', text: 'Each welding operation is now its own booking. Correct this entry to one weld and send it, then punch each other weld as a new booking.' }));
          if (stationOf(item.station)) row.append(el('button', { type: 'button', class: 'btn primary', text: 'Correct and send again', onclick: () => correctLocal(item) }));
        } else if (item.o.code === 'already_corrected') li.append(el('p', { class: 'note warn', text: 'This entry was already corrected under another number. Check your entries; discard this copy.' }));
        else if (item.o.clock?.ahead === 0) { /* R129: its time cannot be put right here: the note above says what to do */ }
        else if (stationOf(item.station)) row.append(el('button', { type: 'button', class: 'btn primary', text: 'Correct and send again', onclick: () => correctLocal(item) }));
        if (!expiredOffline(item.o)) row.append(el('button', { type: 'button', class: 'btn danger', text: 'Discard', onclick: () => discardLocal(item.o) }));
      } else {
        // R53 (Fable UI/UX F28, F13): an entry awaiting confirmation is checked, not sent again by hand; offline nothing can be sent
        const awaiting = item.o.state === 'awaiting' || !!item.o.unknownSince;
        row.append(el('button', { type: 'button', class: 'btn', text: awaiting ? 'Check now' : 'Send now', disabled: !S.online, onclick: () => { backoff = 5000; flush(); } }));
        if (!S.online) row.append(el('span', { class: 'hint', text: 'Sent when the network returns.' }));
      }
    } else {
      const s = item.v.submission;
      const last = statusDecisions(s).pop();
      // R55: a wrong entry comes back with its reason (and a note when the reason is Other or the reviewer added one)
      if (s.status === 'Returned' && last && (last.note || last.reasonCode)) li.append(el('p', { class: 'note bad', text: T('Returned by {0}: {1}', (S.ctx.people || []).some(p => p.id === last.decidedBy) || (S.session && last.decidedBy === S.session.userId) ? personName(last.decidedBy) : tr('the Quality Manager'), [last.reasonCode ? reasonLabel(last.reasonCode) : null, last.note].filter(Boolean).join(' · ')) }));
      if (item.v.changesFromPrevious && item.v.changesFromPrevious.length && s.currentVersion > 1) li.append(el('p', { class: 'diff', text: T('Changed: {0}', changesText(item.v.changesFromPrevious)) }));
      // R57 (Astra R56 H1): a request to book this again that got no answer is shown on the booking until the server settles it
      const pend = s.status === 'Returned' && rebookPending(s.submissionId);
      if (pend) {
        // R58 (Astra R57 H2): the request stays until the server says what became of it ("Check rebook")
        li.append(el('p', { class: 'note warn', role: 'status', text: knownVersion(pend) ? T('Your request to book this again at {0} is not confirmed by the server yet. Press "Check rebook" to see what the server holds.', placeText(pend.body.stationCode, pend.body.productionDate, pend.body.shiftCode))
          : T('A request to book this again at {0} (quantity {1}) was kept without the version it was made from, so it is not sent. Press "Check rebook" to compare it with this booking.', placeText(pend.body.stationCode, pend.body.productionDate, pend.body.shiftCode), qtyText(s.kind, pend.body.payload)) }));
        row.append(el('button', { type: 'button', class: 'btn primary', text: 'Check rebook', onclick: () => checkRebook(s.submissionId) }));
      }
      // R57 (Astra R56 H3): a booking at a station no longer assigned to this person cannot be opened on its own form here
      const own = stationOf(s.stationCode);
      // R62 (Astra R61 M7): returned to the HODs after month-end: the maker cannot correct it, an HOD does
      const hodDue = hodCorrectionDue(item.v);
      if (hodDue) li.append(el('p', { class: 'note warn', role: 'status', text: hodCorrectionText(hodDue) }));
      // R58 (Astra R57 M7): the server applies the same rule to a correction
      else if (!own && s.status === 'Returned' && !s.amendsSubmissionId) li.append(el('p', { class: 'note', text: 'This station is no longer assigned to you, so it cannot be corrected here. Book it again at your station if that is where it belongs, or ask the Quality Manager.' }));
      else if (!own && s.status === 'Submitted' && !s.amendsSubmissionId) li.append(el('p', { class: 'note', text: 'This station is no longer assigned to you, so you cannot correct this booking. Ask the Quality Manager if it is wrong.' }));
      if ((s.status === 'Returned' || s.status === 'Submitted') && !s.amendsSubmissionId && own && !hodDue)
        row.append(el('button', { type: 'button', class: s.status === 'Returned' ? 'btn primary' : 'btn', text: 'Correct', onclick: async ev => { if (await refuseAmbiguous(s.submissionId, ev.currentTarget)) return; renderForm({ kind: s.kind, station: stationOf(s.stationCode), initial: item.payload, correct: s }); } }));
      // R56 (Astra R55 H2): a booking at the wrong station, day or shift is booked again at the right one (a new, linked entry)
      if (s.status === 'Returned' && !s.amendsSubmissionId && !s.isReversal && S.ctx.registerRole === 'Operator' && s.createdBy === S.session.userId && !hodDue)
        row.append(el('button', { type: 'button', class: 'btn', text: 'Wrong station, day or shift?', onclick: async ev => { if (await refuseAmbiguous(s.submissionId, ev.currentTarget)) return; rebook(item); } }));
      if (s.status === 'Voided' && last && last.decision === 'Void' && last.decidedBy === s.createdBy && last.duplicateOf)
        li.append(el('p', { class: 'note', text: T('Booked again as entry {0}. {1}', String(last.duplicateOf).slice(0, 8), last.note || '') }));
    }
    if (item.src === 'server' && !item.bad && stationOf(item.station)) {
      const b = item.v.submission;
      row.append(tool('Report entry', () => fileIssue(() => issueContext({
        station: item.station, date: b.productionDate, shift: b.shiftCode
      }, item.payload.machineId, item.id))));
    }
    if (row.childNodes.length) li.append(row);
    return li;
  }

  /** R56 (Astra R55 H2): book a returned entry again at the right station, day or shift. The station, day and shift of an entry
   *  never change, so the server makes a NEW entry linked to this one, closes this one as "Rebooked", and the new one goes to
   *  verification.
   *  R57 (Astra R56 H1, H2): first the place (station, day, shift), then the TARGET station's own form, opened with the values that
   *  fit there (quantity, model and die kept; a defect, machine or casting date and shift asked again where the station needs its
   *  own), so a machining reject can be booked at PT with its casting date and shift. The request (its new number, place and values)
   *  is kept on this tablet until the server has answered it, also across a reload: pressing again offers that same request, and
   *  the confirmation is built from the server's receipt, never from what was asked. A changed request under a number the server
   *  already stored is refused with where the entry really is. */
  // R58 (Astra R57 M1): a request is written to this tablet's storage and read back BEFORE it is sent. If the tablet cannot keep it,
  // nothing is sent: there is no copy kept only in memory, which a reload would lose while the server may have stored the entry.
  // R59 (Astra R58): one storage record per request, keyed by server, maker and original booking, written under one lock (one tab at a
  // time), with an immutable request id (the new entry's number) and a revision. A completion removes the record only while it is
  // still the request and revision it settled, so a newer request saved meanwhile (another tab) survives. Requests kept by R57/R58 in
  // the single map are moved into their own records (a request of R57 carries no source version: it stays "version unknown").
  const RB_PREFIX = uid => `rjwl.register.rb2.${location.host}.${uid}.`;
  const RB_LEGACY = uid => `rjwl.register.rebook.${uid}`;
  const rbLock = (uid, fn) => navigator.locks && navigator.locks.request ? navigator.locks.request(`rjwl-rb2-${location.host}-${uid}`, fn) : Promise.resolve().then(fn);
  const rbUid = () => S.session ? S.session.userId : null;
  function rbRead(uid, origId) {
    try { const r = JSON.parse(localStorage.getItem(RB_PREFIX(uid) + origId) || 'null'); return r && typeof r === 'object' && r.id && r.body ? r : null; } catch { return null; }
  }
  /** Every kept request of this maker on this server, oldest first: [original id, record]. */
  function rbList(uid) {
    const out = [], p = RB_PREFIX(uid);
    try { for (let i = 0; i < localStorage.length; i++) { const k = localStorage.key(i); if (k && k.startsWith(p)) { const r = rbRead(uid, k.slice(p.length)); if (r) out.push([k.slice(p.length), r]); } } } catch { }
    return out.sort((a, b) => String(a[1].savedAt || '').localeCompare(String(b[1].savedAt || '')));
  }
  const sameRev = (cur, exp) => (!cur && !exp) || (!!cur && !!exp && cur.id === exp.id && cur.rev === exp.rev);
  /** Writes a request, or a new revision of the same request, and reads it back. `expect` (optional): the request and revision this
   *  write replaces; without it, only an empty slot or the same request may be written. The record written, or null (nothing kept). */
  // R82 Fable check (twelfth review, finding 1): `abort` (optional) is asked inside the lock, immediately before anything is written:
  // when it says so, nothing is written and 'aborted' is returned (a send cancelled while it waited for the lock keeps nothing new;
  // a request kept by an earlier press stays exactly as it was)
  async function rbPut(uid, origId, rec, expect, abort) {
    try {
      return await rbLock(uid, () => {
        if (abort && abort()) return 'aborted';
        const cur = rbRead(uid, origId);
        if (expect !== undefined ? !sameRev(cur, expect) : (cur && cur.id !== rec.id)) return null;
        const next = { ...rec, v: 2, rev: (cur && cur.id === rec.id ? cur.rev || 1 : 0) + 1, savedAt: rec.savedAt || new Date().toISOString() };
        const text = JSON.stringify(next);
        localStorage.setItem(RB_PREFIX(uid) + origId, text);
        return localStorage.getItem(RB_PREFIX(uid) + origId) === text ? next : null;
      });
    } catch { return null; }
  }
  /** Removes a request only while it is still the request and revision `settled`: 'cleared' (gone, or already gone), 'kept' (a newer
   *  request or revision is there, left as it is) or 'failed' (the tablet could not change its storage). */
  async function rbClear(uid, origId, settled) {
    try {
      return await rbLock(uid, () => {
        const cur = rbRead(uid, origId);
        if (!cur) return 'cleared';
        if (!sameRev(cur, settled)) return 'kept';
        localStorage.removeItem(RB_PREFIX(uid) + origId);
        return localStorage.getItem(RB_PREFIX(uid) + origId) === null ? 'cleared' : 'failed';
      });
    } catch { return 'failed'; }
  }
  /** Moves the requests of the R57/R58 single map into their own records; an entry leaves the old map only once its record reads back. */
  async function rbMigrate(uid) {
    try { if (!localStorage.getItem(RB_LEGACY(uid))) return; } catch { return; }
    try {
      await rbLock(uid, () => {
        let m; try { m = JSON.parse(localStorage.getItem(RB_LEGACY(uid)) || '{}') || {}; } catch { m = {}; }
        for (const [origId, r] of Object.entries(m)) {
          if (!r || !r.id || !r.body) { delete m[origId]; continue; }
          if (!rbRead(uid, origId)) {
            const rec = { v: 2, rev: 1, id: r.id, expectedVersion: Number.isInteger(r.expectedVersion) ? r.expectedVersion : null, body: r.body, savedAt: r.at || null, migrated: true };
            const text = JSON.stringify(rec);
            localStorage.setItem(RB_PREFIX(uid) + origId, text);
            if (localStorage.getItem(RB_PREFIX(uid) + origId) !== text) continue;   // stays in the old map
          }
          delete m[origId];
        }
        if (Object.keys(m).length) localStorage.setItem(RB_LEGACY(uid), JSON.stringify(m)); else localStorage.removeItem(RB_LEGACY(uid));
      });
    } catch { }
  }
  function rebookPending(id) { const u = rbUid(); return u == null ? null : rbRead(u, id); }
  const knownVersion = rec => Number.isInteger(rec && rec.expectedVersion);
  const placeText = (station, date, shift) => T('{0} · {1} · shift {2}', station, fmtDate(date), shift);
  const qtyOf = (kind, p) => !p ? null : kind === 'Rework' ? p.operations : kind === 'WipCount' ? p.countedQuantity : kind === 'Production' ? p.produced : p.quantity;
  const qtyText = (kind, p) => qtyOf(kind, p) == null ? '–' : fmtN(qtyOf(kind, p));

  /** R59 (Astra R58): ONE comparison for the answer to a send and for every later check. The answer is this request's entry only when
   *  its number, kind, maker, station, day and shift, every field of its first version's payload (both ways: a field the server added
   *  or dropped counts) and its note are the ones asked. Equivalent empty values: missing, null, and text that is empty after trimming.
   *  Text is compared trimmed, with each run of white space as one space; numbers and true/false by value and type. Not compared: the
   *  server's own fields (status, times, decisions, later versions, the shop it takes from the station). */
  const normV = x => x === undefined || x === null ? null : typeof x === 'string' ? (x.trim().replace(/\s+/g, ' ') || null) : x;
  const sameV = (a, b) => { a = normV(a); b = normV(b); return a === null || b === null ? a === b : typeof a === 'object' || typeof b === 'object' ? JSON.stringify(a) === JSON.stringify(b) : a === b; };
  function rebookReceiptOk(r, rec, userId, kind) {
    if (!r || !rec || !rec.body || r.submissionId !== rec.id || r.createdBy !== userId) return false;
    const k = rec.kind || kind; if (k && r.kind !== k) return false;
    const b = rec.body;
    if (r.stationCode !== b.stationCode || r.productionDate !== b.productionDate || r.shiftCode !== b.shiftCode) return false;
    const first = (r.versions || []).find(x => x.versionNo === 1);
    if (!first || !first.payload || typeof first.payload !== 'object') return false;
    const asked = b.payload || {}, got = first.payload;
    for (const key of new Set([...Object.keys(asked), ...Object.keys(got)])) if (!sameV(asked[key], got[key])) return false;
    return sameV(first.note, b.note);
  }

  /** What became of a kept request, asked of the server (never concluded from a list it left). The original is read and must be THIS
   *  booking of THIS maker (R59: an empty answer, another booking, another maker's or a failed read says nothing: 'unknown').
   *  Still returned: at the request's version 'open', at another 'stale'; a request saved without its version 'unproven' (it is never
   *  given the version now shown). Voided by its maker with a link to this request's number, at the request's version, and that entry
   *  read back as this maker's: 'booked' (`differs` when its values are not the request's). Closed otherwise: 'closed'. */
  async function lookupRebook(origId, rec, sess) {
    const uid = sess.userId;
    let a;
    // R123: bound to its own sign-in and settled when the person changes, so a waiting check never stops the next person's check
    try { a = await call(`/api/register/submissions/${origId}`, { session: sess, settle: true }); }
    catch (x) { return { state: 'unknown', why: x.status === 404 ? 'hidden' : 'failed' }; }
    const orig = a && a.submission;
    if (!orig || orig.submissionId !== origId || orig.createdBy !== uid || (rec.kind && orig.kind !== rec.kind) || !Number.isInteger(orig.currentVersion)) return { state: 'unknown', why: 'mismatch' };
    const kind = orig.kind;
    if (orig.status === 'Returned') return { state: !knownVersion(rec) ? 'unproven' : orig.currentVersion === rec.expectedVersion ? 'open' : 'stale', orig, kind };
    const ds = statusDecisions(orig), last = ds[ds.length - 1];
    const linked = orig.status === 'Voided' && last && last.decision === 'Void' && last.decidedBy === orig.createdBy ? last.duplicateOf : null;
    if (linked && linked === rec.id) {
      if (knownVersion(rec) && Number.isInteger(last.versionNo) && last.versionNo !== rec.expectedVersion) return { state: 'unknown', why: 'mismatch' };
      let b; try { b = await call(`/api/register/submissions/${rec.id}`, { session: sess, settle: true }); } catch { return { state: 'unknown', why: 'failed' }; }
      const r = b && b.submission;
      if (!r || r.submissionId !== rec.id || r.createdBy !== uid || r.kind !== kind) return { state: 'unknown', why: 'mismatch' };
      return { state: 'booked', r, kind, differs: !rebookReceiptOk(r, rec, uid, kind) };
    }
    return { state: 'closed', orig, linked, kind };
  }
  /** The words for a request's state. */
  function rebookOutcome(res, rec, kind) {
    const asked = placeText(rec.body.stationCode, rec.body.productionDate, rec.body.shiftCode);
    switch (res.state) {
      case 'booked': return res.differs
        ? T('The server holds entry {1} at {0} under this request, but its values are not the ones on this tablet. Check that entry with the Quality Manager.', placeText(res.r.stationCode, res.r.productionDate, res.r.shiftCode), String(res.r.submissionId).slice(0, 8))
        : T('Booked again at {0} (entry {1}).', placeText(res.r.stationCode, res.r.productionDate, res.r.shiftCode), String(res.r.submissionId).slice(0, 8));
      case 'closed': return res.linked ? T('This booking was already booked again as entry {0}. Your request to book it at {1} was not made.', String(res.linked).slice(0, 8), asked)
        : T('This booking is no longer returned, so your request to book it again at {0} was not made.', asked);
      case 'stale': return T('Your request to book this again at {0} was made from version {1} (quantity {2}); the booking is now version {3} (quantity {4}). That request was not booked and cannot be.',
        asked, fmtN(rec.expectedVersion), qtyText(kind, rec.body.payload), fmtN(res.orig.currentVersion), qtyText(kind, currentPayload(res.orig)));
      case 'unproven': return T('Your request to book this again at {0} (quantity {1}) was kept by an earlier version of the register without the version it was made from. The booking is now version {2} (quantity {3}). That request is not sent: start again from this booking.',
        asked, qtyText(kind, rec.body.payload), fmtN(res.orig.currentVersion), qtyText(kind, currentPayload(res.orig)));
      case 'open': return T('The server has not booked your request to book this again at {0}. You can send the same request again.', asked);
      default: return res.why === 'mismatch' ? 'The server\'s answer was not about this booking and request, so the request stays on this tablet. Check it again later, or show it to the Quality Manager.'
        : 'The server could not be asked now. The request stays on this tablet; check it again when the tablet is online.';
    }
  }
  const SETTLED = new Set(['booked', 'closed', 'stale']);
  /** Records the server's answer about a kept request, whatever screen is shown: a settled request is removed (only that request and
   *  revision); a request whose entry holds other values is kept and marked, until the person has looked at it. */
  async function settleRebook(uid, origId, rec, res) {
    (S.rbState || (S.rbState = {}))[origId] = { state: res.state, text: rebookOutcome(res, rec, res.kind || rec.kind) };
    if (res.state === 'booked' && res.differs) return (await rbPut(uid, origId, { ...rec, conflict: { entry: res.r.submissionId } }, rec)) ? 'kept' : 'failed';
    return SETTLED.has(res.state) ? rbClear(uid, origId, rec) : 'kept';
  }

  /** R59 (Astra R58): "Pending rebooks": every request this maker made on this tablet that the server has not confirmed, shown on its
   *  own (whether or not its booking is in "Returned to me"), until the server settles it. It survives sign-out, a new shift and an
   *  upgrade (it is kept per server, maker and booking). */
  function pendingRebooksCard() {
    const uid = rbUid(); if (uid == null) return null;
    const list = rbList(uid); if (!list.length) return null;
    return el('section', { class: 'card', 'aria-labelledby': 'pendRbTitle' }, el('h2', { id: 'pendRbTitle', text: T('Pending rebooks ({0})', fmtN(list.length)) }),
      el('p', { class: 'hint', text: 'Requests to book a returned booking again that the server has not confirmed yet. Each stays on this tablet until the server says what became of it.' }),
      el('ul', { class: 'list' }, list.map(([origId, rec]) => {
        const st = (S.rbState || {})[origId];
        const li = el('li', { class: 'entry' }, el('p', { class: 'meta', text: T('Entry {0}: book again at {1} · quantity {2}', origId.slice(0, 8), placeText(rec.body.stationCode, rec.body.productionDate, rec.body.shiftCode), qtyText(rec.kind, rec.body.payload)) }));
        // what the server last said about it, else what this tablet knows
        if (rec.conflict) li.append(el('p', { class: 'note bad', role: 'status', text: T('The server holds entry {0} under this request with other values. Check that entry with the Quality Manager.', String(rec.conflict.entry).slice(0, 8)) }));
        else if (st && st.text && !SETTLED.has(st.state)) li.append(el('p', { class: 'note warn', role: 'status', text: st.text }));
        else if (!knownVersion(rec)) li.append(el('p', { class: 'note warn', text: 'Kept by an earlier version of the register without the version it was made from, so it is never sent as it is. Check it to compare it with the booking now.' }));
        li.append(el('div', { class: 'row' }, el('button', { type: 'button', class: 'btn primary', text: 'Check rebook', onclick: () => checkRebook(origId) })));
        return li;
      })));
  }

  /** "Check rebook": the server says what became of a kept request. Its storage is settled whatever screen is shown when the answer
   *  comes; the screen changes only while the one it was asked from is still shown, in the same visit. */
  async function checkRebook(origId) {
    const sess = S.session, uid = rbUid(), rec = rebookPending(origId); if (!sess || !rec) return;
    const v0 = S.visit, scr = $('app').firstElementChild, here = () => S.session === sess && S.visit === v0 && $('app').firstElementChild === scr;
    const res = await lookupRebook(origId, rec, sess);
    if (S.session !== sess) return;
    const done = await settleRebook(uid, origId, rec, res);
    if (S.session !== sess || S.visit !== v0) return;
    const kind = res.kind || rec.kind, msg = rebookOutcome(res, rec, kind);
    if (done === 'failed') { toast('This tablet could not update its storage. Try again.'); return; }
    if (!here()) { toast(msg); return; }
    if (res.state === 'open' && rec.conflict) {   // R128: its number holds another entry, so sending it again can only be refused: a person compares first
      const ok = await ask({ title: 'Check rebook', okText: 'I have checked that entry', okClass: 'primary', body: [
        el('p', { text: T('The server holds entry {0} under this request with other values. Check that entry with the Quality Manager.', String(rec.conflict.entry).slice(0, 8)) }), el('p', { class: 'meta', text: T('This request was not booked: {0} · quantity {1}', placeText(rec.body.stationCode, rec.body.productionDate, rec.body.shiftCode), qtyText(kind, rec.body.payload)) }),
        el('p', { class: 'hint', text: 'This removes the request from this tablet. The booking stays returned.' })] });
      const now = rebookPending(origId);
      if (ok && here() && now && now.id === rec.id && await rbClear(uid, origId, now) === 'failed') toast('This tablet could not update its storage. Try again.');
      if (here()) await operatorHome();
      return;
    }
    if (res.state === 'open') {
      const again = await ask({ title: 'Check rebook', okText: 'Send the same request again', okClass: 'primary', body: [el('p', { text: msg }), el('p', { class: 'meta', text: T('Quantity {0}', qtyText(kind, rec.body.payload)) })] });
      const now = rebookPending(origId);
      if (again && here() && now && now.id === rec.id) await sendRebook(res.orig, now, null, here);
      return;
    }
    if (res.state === 'unproven' || res.state === 'stale') {
      const fresh = await ask({ title: 'This booking changed', okText: 'Start again from this booking', okClass: 'primary', body: [el('p', { text: msg }), el('p', { class: 'hint', text: 'Start again to book it from its current values. Nothing is sent until you press Book again.' })] });
      if (!fresh || !here()) return;
      const now = rebookPending(origId);
      if (res.state === 'unproven' && now && now.id === rec.id && await rbClear(uid, origId, now) === 'failed') { toast('This tablet could not update its storage. Try again.'); return; }
      await rebook({ v: { submission: res.orig }, payload: currentPayload(res.orig) });
      return;
    }
    if (res.state === 'booked' && res.differs) {
      const ok = await ask({ title: 'Check rebook', okText: 'I have checked that entry', okClass: 'primary', body: [el('p', { text: msg })] });
      const now = rebookPending(origId);
      if (ok && here() && now && now.id === rec.id && await rbClear(uid, origId, now) === 'failed') toast('This tablet could not update its storage. Try again.');
      if (here()) await operatorHome();
      return;
    }
    toast(msg);
    if (SETTLED.has(res.state)) await operatorHome();
  }

  async function rebook(item) {
    const s = item.v.submission, p = item.payload || {};
    const sess = S.session, uid = sess.userId, v0 = S.visit, scr0 = $('app').firstElementChild;
    const here = () => S.session === sess && S.visit === v0 && $('app').firstElementChild === scr0;
    const stations = (S.ctx.stations || []).filter(x => x.kinds.includes(s.kind));
    if (!stations.length) { toast('None of your stations takes this action.'); return; }
    let pending = rebookPending(s.submissionId);
    if (pending && pending.conflict) { await checkRebook(s.submissionId); return; }   // R128
    // R59 (Astra R58): a request kept without its source version is never given the version now shown: its saved quantity is shown
    // beside the booking's current version and quantity, and only a fresh start (from the current values) books it again
    // R58 (Astra R57 H1): a request is bound to the version it was made from; if the booking changed since, it can never be booked
    if (pending && (!knownVersion(pending) || pending.expectedVersion !== s.currentVersion)) {
      const fresh = await ask({ title: 'This booking changed', okText: 'Start again from this booking', okClass: 'primary',
        body: [el('p', { text: rebookOutcome({ state: knownVersion(pending) ? 'stale' : 'unproven', orig: s }, pending, s.kind) }), el('p', { class: 'hint', text: 'Start again to book it from its current values. Nothing is sent until you press Book again.' })] });
      if (!fresh || !here()) return;
      if (await rbClear(uid, s.submissionId, pending) === 'failed') { toast('This tablet could not update its storage. Try again.'); return; }
      pending = rebookPending(s.submissionId);   // a request another tab saved meanwhile is kept, and shown
      if (pending && (!knownVersion(pending) || pending.expectedVersion !== s.currentVersion)) return;
    }
    const sid = nid('rb'), did = nid('rb'), hid = nid('rb');
    const d = describe(s.kind, p);
    const at = pending ? pending.body : { stationCode: s.stationCode, productionDate: s.productionDate, shiftCode: s.shiftCode };
    const values = await ask({ title: 'Book at the right station, day or shift', okText: 'Next', okClass: 'primary',
      body: [el('p', { class: 'meta', text: d.title }), ...d.lines.map(l => el('p', { class: 'meta', text: l })),
        el('p', { class: 'meta', text: T('Booked at {0}', placeText(s.stationCode, s.productionDate, s.shiftCode)) }),
        pending ? el('p', { class: 'note warn', role: 'status', text: T('Your request to book this again at {0} got no answer from the server. Keep that place to send the same request again; the server says whether it was booked.', placeText(pending.body.stationCode, pending.body.productionDate, pending.body.shiftCode)) }) : null,
        el('label', { for: sid, text: 'Station' }), el('select', { id: sid, name: 'station' }, stations.map(st => el('option', { value: st.code, text: st.name ? `${st.code} · ${tr(st.name)}` : st.code, selected: st.code === at.stationCode }))),
        el('label', { for: did, text: 'Production day' }), el('input', { id: did, name: 'date', type: 'date', value: at.productionDate, max: S.cal && S.cal.productionDate ? addDays(S.cal.productionDate, 1) : null }),
        el('label', { for: hid, text: 'Shift' }), el('select', { id: hid, name: 'shift' }, ((S.cal && S.cal.shifts) || []).map(sh => el('option', { value: sh.shiftCode, text: T('Shift {0}', sh.shiftCode), selected: sh.shiftCode === at.shiftCode }))),
        // R58 (Astra R57 L1): with one level the new entry goes for approval, not verification
        el('p', { class: 'hint', text: twoLevel() ? 'Next opens the booking for that station: check its values there. This entry is closed as "Rebooked" and keeps its history; the new entry goes to verification.'
          : 'Next opens the booking for that station: check its values there. This entry is closed as "Rebooked" and keeps its history; the new entry goes for approval.' })].filter(Boolean),
      validate: v => !v.station || !v.date || !v.shift ? 'Choose the station, day and shift.'
        : v.station === s.stationCode && v.date === s.productionDate && v.shift === s.shiftCode ? 'The station, day and shift are unchanged. Use Correct to change the values.' : null });
    if (!values || !here()) return;
    const target = stationOf(values.station);
    if (!target) return;
    // the same place as the request that got no answer: that same request is sent again, unchanged (its values and version too)
    if (pending && pending.body.stationCode === values.station && pending.body.productionDate === values.date && pending.body.shiftCode === values.shift) {
      await sendRebook(s, pending, null, here);
      return;
    }
    // R58 (Astra R57 M3): the target station's machines on THAT day and shift, by the server's own rule (not today's roster)
    // R59 (Astra R58): an answer that comes after the person moved on (another form, another visit) opens nothing
    let machines;
    try { machines = await call(`/api/register/stations/${encodeURIComponent(values.station)}/machines?date=${values.date}&shift=${encodeURIComponent(values.shift)}`); }
    catch (x) { if (here()) toast(x.network ? 'The machines of that station for that day could not be loaded, so the booking cannot be opened. Try again when the tablet is online.' : x.message); return; }
    if (!here()) return;
    renderForm({ kind: s.kind, station: target, initial: fitFor(s.kind, p, target, machines),
      rebook: { s, date: values.date, shift: values.shift, id: pending ? pending.id : Outbox.newId(), expectedVersion: s.currentVersion, machines } });
  }

  /** R57 (Astra R56 H2): the values of an entry that fit another station: what the target's form would offer keeps its value;
   *  anything the target books its own way (its defect list, its machines, PT/FI's casting date and shift) is asked again.
   *  R58 (Astra R57 H3): a category the target does not book is asked again, never replaced by the first one offered; the die is kept
   *  meanwhile (it belongs to the model, not the category). Only when the target books exactly one category is it chosen. */
  function fitFor(kind, p0, station, machines) {
    const p = { ...p0 }; delete p.detectionStage; delete p.sourceStage;
    const mine = (machines || station.machines || []).map(m => m.id);
    const cat = S.catalogue[station.code] || [];
    if (makerFlow() && station.stage !== 'GDC') delete p.castingCell;
    if (makerFlow() && kind === 'Rework' && !['GDC','MC'].includes(station.stage)) delete p.machineId;
    if (p.machineId && !mine.includes(p.machineId)) delete p.machineId;
    if (kind === 'Rejection') {
      // R59: the categories of the target's booking points (GDC: Warm-Up and casting; PO: casting; MC: MR, setting, CRAM; PT, FI: CRAM).
      // A category the target does not book is asked again (PT → GDC never becomes Warm-Up); its booking point is derived again.
      const ptFi = station.stage === 'PT' || station.stage === 'FI';
      const cats = catsAt(station.stage);
      delete p.bookingPoint; delete p.catalogueVersion;
      if (!cats.includes(p.category)) { delete p.category; delete p.defect; }
      else if (p.defect && !cat.some(o => o.category === p.category && o.name === p.defect)) delete p.defect;
      if (!p.category && cats.length === 1) p.category = cats[0];
      if (noMachineStage(station.stage)) delete p.machineId;
      if (!traceRequired() && !ptFi) { delete p.castingShift; if (!mcCastingDate(station.stage, p.category)) delete p.castingDate; }
      if (p.category && !dieCats().includes(p.category)) { delete p.dieId; delete p.cavityUnreadable; }
    }
    if (kind === 'Rework') {
      delete p.catalogueVersion;
      if (isGroup(p.reworkStage)) {
        // R59: kept only where the target books the same rework group and offers the same operation and phenomenon
        const bp = pointsAt(station.stage).find(b => b.reworkGroup === p.reworkStage);
        const ok = bp && cat.some(o => o.category === 'ReworkCause' && o.stage === p.reworkStage && o.operation === p.reworkOperation && o.name === p.defect);
        if (ok) p.bookingPoint = bp.code; else { delete p.reworkStage; delete p.reworkOperation; delete p.defect; delete p.bookingPoint; }
      } else if (!cat.some(o => o.category === 'ReworkOperation' && o.stage === p.reworkStage && o.operation === p.reworkOperation)) { delete p.reworkStage; delete p.reworkOperation; delete p.defect; }
    }
    return p;
  }

  /** Sends one rebook request and confirms it from the server's receipt.
   *  R58 (Astra R57 H1, H2, M1, M2): the request (number, source version, place, values, note) is kept on this tablet and read back
   *  BEFORE it is sent, and the very same request is what is sent; an answer is accepted only when it is that request's entry.
   *  R59 (Astra R58): the answer settles the kept request whatever screen is shown when it comes (only the request and revision this
   *  send wrote); it moves the screen only while the screen it was sent from is still shown, in the same visit (`shown`). A server
   *  answer that the number holds an entry with other values keeps the request, marked, in "Pending rebooks". */
  async function sendRebook(s, rec, onError, shown, live) {
    const sess = S.session, uid = sess.userId, v0 = S.visit, same = () => S.session === sess && S.visit === v0;
    const here = () => same() && (!shown || shown());
    const say = m => { if (!same()) return; if (onError && here()) onError(m); else toast(m); };
    // Astra R82 (twelfth review) M1: `live` (the form's own send): false once the person pressed Cancel or left the form. It is
    // asked after every wait. A send cancelled before its request was written keeps nothing new and sends nothing (the write itself
    // asks it, inside the rebook lock: R82 Fable check, finding 1); one cancelled after keeps the request as it is (its new number
    // and version) under "Pending rebooks" and sends nothing
    const cancelled = () => !!live && !live();
    const keptNotSent = () => {
      if (!same()) return;
      toast(CANCELLED_KEPT);
      showPendingRebooks();
    };
    // Astra R82 (tenth review) M1: checked before the request is kept: nothing is kept or sent for an entry this tablet holds as
    // ambiguous. Astra R82 (eleventh review) M2: nor when the tablet could not read its saved entries
    const before = await ambiguityNow(s.submissionId);
    if (cancelled()) return;
    if (before !== 'clear') { say(before === 'ambiguous' ? AMBIGUOUS_HISTORY : CANNOT_CHECK); return; }
    const kept = await rbPut(uid, s.submissionId, { id: rec.id, expectedVersion: rec.expectedVersion, kind: s.kind, body: rec.body, savedAt: rec.savedAt || rec.at || null }, undefined, cancelled);
    if (kept === 'aborted') return;   // cancelled while it waited for the lock: nothing written, nothing sent
    if (cancelled()) { if (kept) keptNotSent(); return; }
    if (!kept) {
      say('Not sent: this tablet could not keep the request, so nothing was sent to the server. Close other register tabs or free space on the tablet, then press Book again.');
      return;
    }
    // Astra R82 (eleventh review) M1: keeping the request can wait for another tab's rebook lock, and the entry can be marked ambiguous
    // meanwhile: it is checked again after the request is kept, immediately before the POST. When it is now held (or the check
    // failed), nothing is sent; the kept request stays on this tablet as it is, with its own new number and version, under "Pending
    // rebooks", so a later send (once the entry is clear) is the same request
    const after = await ambiguityNow(s.submissionId);
    if (cancelled()) { keptNotSent(); return; }
    if (after !== 'clear') { say(after === 'ambiguous' ? AMBIGUOUS_HISTORY : CANNOT_CHECK); return; }
    let settled = false;
    try {
      // nothing is awaited between the last check above and the send
      const res = await call(`/api/register/submissions/${s.submissionId}/rebook`, { method: 'POST', body: { submissionId: kept.id, expectedVersion: kept.expectedVersion, ...kept.body } });
      const r = res && res.submission;
      if (rebookReceiptOk(r, kept, uid, s.kind)) {
        settled = (await rbClear(uid, s.submissionId, kept)) !== 'failed';
        if (!same()) return;
        if (lastSavedId(s.submissionId)) S.savedInfo = null;
        // R58 (Astra R57 L1): the receipt's own state (one level: approval; two levels: verification)
        toast(T(r.status === 'Submitted' && twoLevel() ? 'Booked again at {0}. It goes to verification.' : 'Booked again at {0}. It goes for approval.', placeText(r.stationCode, r.productionDate, r.shiftCode)));
      } else {
        say('The server answered, but not with the entry this request asked for, so the request is kept on this tablet. Press "Check rebook" under "Pending rebooks" to see what the server holds.');
        if (onError && here()) return;
      }
    } catch (x) {
      // R65 (Astra R64 M3): shift_calendar_unavailable (503) is retryable: nothing was booked, and the kept request (the same new
      // number, values and version) stays on this tablet to be sent again, never cleared as refused
      const retry = x.code === 'shift_calendar_unavailable';
      const definite = [400, 403, 404, 409, 422].includes(x.status) && !retry;
      if (!definite) {
        say(retry ? T('{0} Your request is kept on this tablet: book it again at the same station, day and shift to send the same request.', x.message)
          : 'No answer from the server, so it is not known whether this was booked. Your request is kept on this tablet: press "Check rebook" under "Pending rebooks" to see what the server holds.');
        if (onError && here()) return;
      } else if (x.code === 'rebook_differs' || x.code === ID_REUSED) {   // R128: a number used by any other entry is kept in view too (R127 removed the request)
        // the number holds an entry with other values: a real conflict, kept in view until the person has checked it
        await rbPut(uid, s.submissionId, { ...kept, conflict: { entry: kept.id } }, kept);
        say(x.message);
        if (onError && here()) return;
      } else {
        // a definite answer (the server checks the number first): booked elsewhere already, with where, or refused and not stored
        settled = (await rbClear(uid, s.submissionId, kept)) !== 'failed';
        const m = x.code === 'stale_version' ? 'This booking changed since this request was made, so nothing was booked. Open it again to book it from its current values.' : x.message;
        if (!same()) return;
        if (onError && here() && !(x.code === 'already_rebooked' || x.code === 'stale_version')) { onError(m); return; }
        toast(m);
      }
    }
    if (here()) await operatorHome();
    else if (settled && same()) await loadReturned();   // the lists are brought up to date; the screen the person moved to stays as it is
  }

  /** B8 (Astra H1): an entry an earlier send of which may still arrive (it was ever unconfirmed, also one saved by an earlier
   *  version of this app) and whose number the server has not settled. */
  // B9 (Astra M1): also an entry still marked uncertain (a send of it began and its outcome was never recorded)
  const needsSettle = o => !o.retired && !o.settled && o.code !== 'receipt_mismatch' && (!!o.everUncertain || !!o.unknownSince || !!o.uncertain);
  /** B8 (Astra H1, H2): opens the correction of a refused tablet entry. An entry an earlier send of which may still arrive is first
   *  settled by the server (its number retired, or the entry found there and shown as received); while the server cannot answer it
   *  stays as it is. An entry corrected under a new number gets ONE replacement number, kept on the entry, so a second form on it
   *  (another tab) saves under the same number and finds the correction already saved. */
  async function correctLocal(item) {
    const sess = S.session, v = S.visit, same = () => S.session === sess && S.visit === v; if (!sess) return;
    let o = item.o;
    // Astra R82 (eighth review) M1: "a different entry under this number" is asked again before a correction under a new number:
    // an ambiguous history there was never a disproof (R82 booked the count twice this way)
    if (o.code === 'receipt_mismatch' && await mismatchStands(o, sess, same) !== true) return;
    if (needsSettle(o)) {
      const found = await settle(o, sess);
      if (!same()) return;
      if (found === 'held') { toast('Entry received. Do not enter it again.'); await refreshOperator(true); return; }
      if (found === 'ambiguous') { toast(AMBIGUOUS_HISTORY); await refreshOperator(true); return; }
      if (found !== 'retired' && found !== 'mismatch') { toast('The server could not confirm this entry yet, so it is kept as it is. Try again when the network works.'); return; }
      let marked = null; try { marked = await Outbox.markSettled(o.id, Outbox.revOf(o), found); } catch { }
      if (!same()) return;
      if (!marked) { toast('This entry changed on this tablet. Check your entries again.'); await refreshOperator(true); return; }
      o = marked;
      if (found === 'mismatch') { toast(NOT_SAVED_REUSED); await refreshOperator(true); return; }   // R128: compared first, never corrected at once
    }
    if (o.clock) { const p = await clockCorrected(o, same); if (!p) return; item = { ...item, payload: p }; }   // R128 D13
    const keep = o.code !== 'receipt_mismatch' && o.code !== 'id_retired' && !o.retired && !o.everUncertain && !o.unknownSince;
    let id = o.id;
    if (!keep) {
      try { id = await Outbox.replacementId(o.id); } catch { id = null; }
      if (!same()) return;
      if (!id) { toast('This entry was already corrected or removed on this tablet. Check your entries again.'); await refreshOperator(true); return; }
      try { o = (await Outbox.get(o.id)) || o; } catch { }
      if (!same()) return;
    }
    renderForm({ kind: item.kind, station: stationOf(item.station), initial: o.clock ? item.payload : o.payload, replaceLocal: o, formId: id });
  }

  /** Astra R82 (eighth review) M1: a copy refused as "a different entry under this number" is looked up again before it is corrected
   *  under a new number or discarded. true: the server still holds a complete, different entry (the refusal stands). Otherwise the
   *  person is told why nothing is done: received after all, an ambiguous history (the copy goes back to awaiting under its own
   *  number), or no answer. */
  async function mismatchStands(o, sess, same) {
    if (o.reused) return true;   // R128: the register itself compared the two
    const found = await reconcile(o, sess);
    if (!same()) return false;
    if (found === 'mismatch') return true;
    if (found === 'held') toast('Entry received. Do not enter it again.');
    else if (found === 'ambiguous') { toast(AMBIGUOUS_HISTORY); if (await Outbox.requeue(o.id, Outbox.revOf(o), owner()).catch(() => false)) { backoff = 5000; flush(); } }
    else toast('The server could not confirm this entry yet, so it is kept as it is. Try again when the network works.');
    await refreshOperator(true);
    return false;
  }

  /** R128 (workstream 1): the two entries under one number side by side: what this tablet holds, and what the register holds. Nothing is sent.
   *  Only after a person says that both were compared and the wheel is not in the register does the usual correction form open, under a
   *  new number; its own Save sends it. */
  async function compareReused(item) {
    const sess = S.session, v = S.visit, o = item.o, same = () => S.session === sess && S.visit === v; if (!sess) return;
    let r; try { r = await outboxCall(`/api/register/submissions/${o.id}`, sess); } catch { r = null; }
    if (!same()) return;
    if (!r || r.status >= 500 || r.status === 429 || r.status === 408) { toast('The register could not be asked now. This entry stays on this tablet. Try again when the network works.'); return; }
    if (r.status === 401) { sessionExpired(); return; }
    const sub = r.status === 200 && r.body && r.body.submission;
    if (!o.reused && sub && holdsEntry(sub, o, sess.userId) && await mismatchStands(o, sess, same) !== true) return;
    const tick = el('input', { type: 'checkbox', name: 'compared', value: '1', id: nid('cmp') });
    const again = stationOf(item.station) && o.code === 'receipt_mismatch';
    const yes = await ask({ title: 'Two entries under one number', okText: again ? 'Enter it as a new entry' : 'OK', noCancel: false,
      body: [...sideBySide({ kind: o.kind, payload: o.payload, station: o.stationCode, date: o.productionDate, shift: o.shiftCode }, sub), idView('Entry number:', o.id),
        again ? el('label', { class: 'check', for: tick.id }, tick, ' ', el('span', { text: 'The Quality Manager compared both, and this wheel is not in the register.' })) : ''],
      validate: a => again && !a.compared ? 'Compare the two entries with the Quality Manager first. Nothing was sent.' : null });
    if (!yes || !same() || !again) return;
    if (await mismatchStands(o, sess, same) !== true) return;
    let id = null, now = null; try { id = await Outbox.replacementId(o.id); now = await Outbox.get(o.id); } catch { }
    if (!same()) return;
    if (!id || !now) { toast('This entry was already corrected or removed on this tablet. Check your entries again.'); await refreshOperator(true); return; }
    renderForm({ kind: now.kind, station: stationOf(now.stationCode), initial: now.payload, replaceLocal: now, formId: id });
  }
  /** What is on this tablet and what the register holds under the same number, in the same order. `mine` may name an action and a reason. */
  function sideBySide(mine, sub) {
    const part = (title, kind, payload, place, action, reason, by) => { const d = describe(kind, payload || {});
      return el('section', { class: 'entry' }, el('h3', { text: title }), action ? el('p', { class: 'meta', text: action }) : '', el('p', { text: d.title }), ...d.lines.map(l => el('p', { class: 'meta', text: l })),
        el('p', { class: 'meta', text: place }), reason ? el('p', { class: 'meta', text: T('Reason: {0}', reason) }) : '', by ? el('p', { class: 'meta', text: by }) : ''); };
    const action = (amends, reverse) => amends ? T(reverse ? 'Reversal of booking {0}' : 'Amendment of booking {0}', bookingRef(amends)) : null;
    const h = sub ? historyOf(sub) : null, first = h && h.ok ? h.first.payload : sub && currentPayload(sub);
    return [part('On this tablet (NOT saved)', mine.kind, mine.payload, placeText(mine.station, mine.date, mine.shift), action(mine.amends, mine.reverse), mine.reason),
      sub ? part('In the register', sub.kind, first, placeText(sub.stationCode, sub.productionDate, sub.shiftCode), action(sub.amendsSubmissionId, sub.isReversal), sub.reason, T('Booked by {0} at {1}', personName(sub.createdBy), fmtTimeSec(sub.createdAt)))
        : el('p', { class: 'note warn', text: 'The register does not show you the entry it holds under this number (it may be another person\'s). Ask the Quality Manager to look it up.' })];
  }

  /** R128 D13: the clock of this tablet against the server's, measured now: milliseconds ahead (negative: behind), or null when no answer. */
  async function clockNow(sess) {
    let c; try { c = await call('/api/register/context', { session: sess, settle: true }); } catch { return null; }
    const n = c && c.context && clockSamples.get(c.context); if (n && S.ctx) clockSamples.set(S.ctx, n);
    return n ? n.offset : null;
  }
  const clockWrong = d => d > CLOCK_LIMIT || d < -CLOCK_BEHIND;
  const clockMin = d => fmtN(Math.round(Math.abs(d) / 60000));
  const clockSaid = o => o.clock.ahead === 0 ? T('Not accepted: the tablet clock was ahead when this wheel was booked, so its detection time ({0}) is later than now. How far it was ahead is not known, so the time cannot be put right here. Note the values, press Discard and book the wheel again. If its shift is over, show it to the Quality Manager first.', localSaid(o.payload.detectedLocal))
    : T(o.clock.ahead > 0 ? 'Not accepted: the tablet clock was about {0} minutes ahead of the server, so its detection time ({1}) was refused. Set the tablet date and time to automatic, then press "Correct and send again".'
    : 'Not accepted: the tablet clock was about {0} minutes behind the server, so its detection time ({1}) was refused. Set the tablet date and time to automatic, then press "Correct and send again".', clockMin(o.clock.ahead), localSaid(o.payload.detectedLocal));
  const localSaid = t => typeof t === 'string' && t.length >= 16 ? fmtDate(t.slice(0, 10)) + ' ' + t.slice(11, 16) : '–';
  /** A new rejection is not saved with a clock the server would refuse: the difference seen when the shift was read is measured again
   *  first (a tablet that slept can look wrong and be right). Without an answer the tablet's time is kept, as offline. */
  async function clockBlock(sess) {
    const s = clockSamples.get(S.ctx); if (!s || visitPreview()) return null;
    const est = Date.now() - s.ms - (performance.now() - s.tick);
    if (!clockWrong(est)) return null;
    const now = await clockNow(sess), d = now === null ? (clockWrong(s.offset) ? s.offset : 0) : now;
    return clockWrong(d) ? T(d > 0 ? 'Not saved: the tablet clock is about {0} minutes ahead of the server. Set the tablet date and time to automatic, then press Save again. Your values are still here.'
      : 'Not saved: the tablet clock is about {0} minutes behind the server. Set the tablet date and time to automatic, then press Save again. Your values are still here.', clockMin(d)) : null;
  }
  /** A copy refused for its clock: once the clock is right, its detection time is put right by the difference that was measured, only when the
   *  maker confirms that time, and both times are written in the remarks for the verifier. Never a time of now. */
  async function clockCorrected(o, same) {
    const d = await clockNow(S.session); if (!same()) return null;
    if (d === null) { toast('The server clock could not be read, so this entry stays as it is. Try again when the network works.'); return null; }
    if (clockWrong(d)) { toast(T('The tablet clock is still about {0} minutes wrong. Set the tablet date and time to automatic, then press "Correct and send again".', clockMin(d))); return null; }
    const at = new Date(Date.parse(o.payload.deviceCapturedAt) - o.clock.ahead), local = plantMinute(at), was = o.payload.detectedLocal;
    const range = foundInput({ date: o.productionDate, shift: o.shiftCode }, null, null).querySelector('input');
    if (!local || !range.min || local < range.min || local > range.max) {
      await ask({ title: 'Detection time to be checked', noCancel: true, body: [el('p', { text: T('By the server\'s clock this wheel was found at {0}, which is outside {1}. It cannot be booked in that shift. Show it to the Quality Manager.', localSaid(local), placeText(o.stationCode, o.productionDate, o.shiftCode)) })] });
      return null;
    }
    const ok = await ask({ title: 'Was the wheel found at this time?', okText: 'Yes, use this time', body: [
      el('p', { text: T('The tablet clock was about {0} minutes wrong for this entry.', clockMin(o.clock.ahead)) }),
      el('p', { text: T('Time kept by the tablet: {0}', localSaid(was)) }), el('p', {}, el('strong', { text: T('Time by the server\'s clock: {0}', localSaid(local)) })),
      el('p', { class: 'hint', text: 'If this is not when the wheel was found, press Cancel and show the entry to the Quality Manager. Both times are written in the remarks.' })] });
    if (!ok || !same()) return null;
    const said = `Tablet clock ${clockMin(o.clock.ahead)} min ${o.clock.ahead > 0 ? 'ahead' : 'behind'}: detection time ${was.replace('T', ' ')} put right to ${local.replace('T', ' ')}.`;
    return { ...o.payload, detectedLocal: local, deviceCapturedAt: at.toISOString(), remarks: [o.payload.remarks, said].filter(Boolean).join(' ') };
  }

  /** B9 (Astra H2): "Send again" puts back in the queue exactly the refused revision shown on this card (never this screen's copy);
   *  when it changed meanwhile (corrected or discarded in another tab), nothing is written. */
  async function sendAgainLocal(o) {
    const sess = S.session, v = S.visit, own = owner(), rev = Outbox.revOf(o); if (!sess) return;
    let ok = false; try { ok = await Outbox.requeue(o.id, rev, own); } catch { toast('The tablet could not change it. Try again.'); return; }
    if (S.session !== sess || S.visit !== v) return;
    if (!ok) { toast('This entry changed on this tablet. Check your entries again.'); await refreshOperator(true); return; }
    backoff = 5000; flush();
  }
  /** B10 (Astra H1): "Send" of an entry inherited from an earlier version, once the operator checked it: that revision is sent as
   *  stored, under its own number (the server answers a copy it already holds as received). */
  async function sendHeldLocal(o) {
    const sess = S.session, v = S.visit, own = owner(), rev = Outbox.revOf(o); if (!sess) return;
    const ok = await ask({ title: 'Send this entry?', body: [el('p', { text: 'Send it only if it is right and is not already in your entries (also not as a correction of another entry).' })], okText: 'Send' });
    if (!ok || S.visit !== v || S.session !== sess) return;
    let done = false; try { done = await Outbox.requeue(o.id, rev, own); } catch { toast('The tablet could not change it. Try again.'); return; }
    if (S.session !== sess || S.visit !== v) return;
    if (!done) { toast('This entry changed on this tablet. Check your entries again.'); await refreshOperator(true); return; }
    backoff = 5000; flush(); await refreshOperator(true);
  }

  async function discardLocal(o) {
    // B9 (Astra H2): the discard is bound to the refused revision on this card, read BEFORE the question is asked
    // B10 (Astra M2): the revision is the record's own token, never its time
    const sess = S.session, v = S.visit, own = owner(), rev = Outbox.revOf(o); if (!sess) return;
    const ok = await ask({ title: 'Discard this entry?', body: [el('p', { text: o.held ? 'It was saved by an earlier version of the register and has not been sent by this one. Discarding removes it from this tablet.' : o.code === 'receipt_mismatch' ? 'Discard it only after the Quality Manager has compared it with the entry the register holds under this number. Discarding removes the only copy of what you entered.' : 'The server did not accept it, so it is not in the register. Discarding removes it from this tablet.' })], okText: 'Discard', okClass: 'danger' });
    if (!ok || S.visit !== v || S.session !== sess) return;
    if (o.code === 'receipt_mismatch' && await mismatchStands(o, sess, () => S.visit === v && S.session === sess) !== true) return;   // Astra R82 (eighth review) M1
    // B7 (Astra H1): an entry an earlier send of which may still arrive is discarded only once the server has settled it: its
    // number retired (a late send is then refused), or the entry found there (then it was received and is not discarded)
    if (needsSettle(o)) {
      const found = await settle(o, sess);
      if (S.visit !== v || S.session !== sess) return;
      if (found === 'held') { toast('Entry received. Do not enter it again.'); await refreshOperator(true, { stayOnScreen:true }); return; }
      // 'mismatch': another entry holds this number, so this one can never be stored under it either
      if (found === 'ambiguous') { toast(AMBIGUOUS_HISTORY); await refreshOperator(true, { stayOnScreen:true }); return; }
      if (found !== 'retired' && found !== 'mismatch') { toast('The server could not confirm this entry yet, so it is kept. Try again when the network works.'); return; }
    }
    // B9 (Astra H2): removed only if it is still that refused revision of this person (one transaction); a correction saved
    // meanwhile (another tab, offline, under the same number) is never discarded by a question left open on this screen
    let gone = null; try { gone = await Outbox.discard(o.id, rev, own); } catch { toast('The tablet could not remove it. Try again.'); }
    if (S.session !== sess || S.visit !== v) return;
    if (gone === true) {
      if (lastSavedId(o.id)) S.savedInfo = null;
      toast('Discarded.');
    }
    else if (gone === false) { const t = 'Not discarded: this entry changed on this tablet (corrected or sent again in another tab). Check your entries again.'; toast(t); S.shiftNote = { text: tr(t), kind: 'warn', visit: v }; }
    await refreshOperator(true, { stayOnScreen:true });
  }

  // ---------------------------------------------------------------- the punch forms
  /** The form of one action at a station. opts: {kind, station, initial, correct (server submission), replaceLocal (outbox item), amend:{target, reverse}} */
  // Only rows carried into this particular day expire. Dated historical rows remain valid.
  function previousAllocationExpired(day, cell, context=S.ctx) {
    if (context.previousAllocationDay !== day || !context.previousAllocationUntilUtc ||
        (context.carriedCells && !context.carriedCells.includes(cell))) return false;
    const sample = clockSamples.get(context);
    if (!sample) return true;
    const elapsed = performance.now() - sample.tick;
    const now = sample.ms + elapsed, limit = Date.parse(context.previousAllocationUntilUtc);
    // Sleep or a clock reset can invalidate a monotonic estimate. Refresh before relying on carry.
    return !Number.isFinite(now + limit) || elapsed < 0 || now >= limit ||
      Math.abs(Date.now() - sample.offset - now) > 120000;
  }

  let formRequest = 0;
  function renderForm(opts) {
    const request = ++formRequest;
    const { kind, station } = opts;
    const p0 = opts.initial || {};
    const before0 = opts.correct || opts.rebook || opts.amend ? p0 : null;   // R83 follow-up: the record a change is checked against
    let legacyNote = makerFlow() && kind === 'Rework' && !opts.rebook && !!before0 &&
      ['machineId','modelId','dieId','castingDate','castingShift','castingCell'].every(key=>p0[key]==null);
    if (traceRequired() && kind === 'Rejection' && !opts.rebook && before0 &&
        p0.machineId == null && (!p0.detectedLocal || !p0.castingDate || !p0.castingShift || !p0.dieId) && ['PO','PT','FI'].includes(p0.detectionStage)) legacyNote = true;
    const detectionBase = before0 || (opts.replaceLocal && p0.deviceCapturedAt ? p0 : null);
    // H5: a correction of a refused tablet entry keeps the entry's own day and shift (never the shift open now)
    const k = opts.rebook ? { date: opts.rebook.date, shift: opts.rebook.shift } : opts.correct ? { date: opts.correct.productionDate, shift: opts.correct.shiftCode } : opts.amend ? { date: opts.amend.target.productionDate, shift: opts.amend.target.shiftCode }
      : opts.replaceLocal ? { date: opts.replaceLocal.productionDate, shift: opts.replaceLocal.shiftCode } : shiftKey();
    // Fetch only the historical day being edited. Never replace the live shift or its clock.
    const allocation = opts.allocation || S.ctx;
    if (makerFlow() && station.stage==='GDC' && !opts.amend?.reverse &&
        Array.isArray(allocation.allocationDays) && !allocation.allocationDays.includes(k.date)) {
      const session=S.session, origin=S.ctx, view=S.view, screen=app.firstElementChild;
      const current=()=>request===formRequest && S.session===session && S.ctx===origin && S.view===view && app.firstElementChild===screen;
      call('/api/register/context?date='+encodeURIComponent(k.date),{live:current}).then(res=>{
        if (!current()) return;
        if (!res.context?.allocationDays?.includes(k.date)) throw Error();
        renderForm({...opts,allocation:res.context});
      }).catch(()=>{ if(current()) toast('Could not check the allocation for this day. Reconnect and try again.'); });
      return;
    }
    S.view = 'form';
    // H3: one id per form, made once: a second Save (double tap, or again after a storage error) is the same entry.
    // B6 (Astra H1): a correction of a refused tablet entry keeps the entry's own id (unless the server holds another entry under
    // it). If an earlier send of it reaches the server after all, the corrected copy is answered as that entry, never stored twice.
    // B7 (Astra H1): an entry whose number was retired, or an earlier send of which was ever unconfirmed, is corrected under a NEW
    // number: its old number may be retired on the server, and a retired number is never stored
    // B8 (Astra H1, H2): a correction opened from an entry card brings its number (correctLocal: the entry's own, or its one
    // replacement number after the server settled the old one); a form without one never reuses a refused entry's number
    const rl = opts.replaceLocal;
    const formId = opts.formId || (rl && rl.code !== 'receipt_mismatch' && rl.code !== 'id_retired' && !rl.retired && !rl.everUncertain && !rl.unknownSince ? rl.id : Outbox.newId());
    const draftId = opts.draftId || formId;
    let busy = false, cancelled = false;
    const form = el('form', { class: 'card' });
    // Astra R82 (twelfth review) M1: a send still waiting (for another tab's lock, or for this tablet's saved entries) is sent only
    // while this form is still shown and Cancel was not pressed; Cancel ends it at once, as the form disappears
    const live = () => !cancelled && form.isConnected;
    const fields = el('div');
    const err = el('p', { class: 'error', role: 'alert', hidden: true });
    const opts2 = S.catalogue[station.code] || [];
    const os = S.ctx.openShift;
    // R54 (Astra H1): the stint this form is opened for, taken now (like its day and shift); a new entry carries it to the server and
    // its Save is refused when that stint is no longer the one open on this tablet
    const visit0 = os ? os.id : null;
    // R57: a rebook is for another day or shift than the one open here.
    // R58 (Astra R57 M3): it offers the target station's machines of THAT day and shift (read from the server, its own rule)
    const shiftMs = os && os.stationCode === station.code && !opts.rebook ? (station.machines || []).filter(m => os.machineIds.includes(m.id)) : [];
    // R84 (Astra R83 follow-up M2): with no machine list at Start, the open shift's roster is authoritative, also when it is empty
    const rosterOnly = !opts.rebook && !machinesAtStart() && os && os.stationCode === station.code;
    const machines = opts.rebook ? (opts.rebook.machines || []) : rosterOnly ? shiftMs : shiftMs.length ? shiftMs : (station.machines || []);
    const noneInService = (rosterOnly || !!opts.rebook) && !machines.length;
    const v = { ...p0 };   // the values being edited
    const guided=!!(opts.guided && makerFlow() && traceRequired() && confirmedRules() && !before0 && !rl &&
      ['Rejection','Rework'].includes(kind) && ['MC','GDC','PO','PT','FI'].includes(station.stage));
    let guidedRefresh=null;
    if(guided && !machines.some(m=>m.id===v.machineId))v.machineId=null;
    if (opts.recovered && v.modelId != null) {
      const active = S.models.find(m=>m.id===v.modelId && m.isActive);
      if (!active) v.modelId = null;
      if (!active?.dies?.some(d=>d.id===v.dieId && d.isActive)) v.dieId = null;
    }
    // R74: a stored booking of several welds in one booking being corrected, rebooked or amended; or several welds in an entry kept
    // on this tablet (queued by an older screen, refused by the server): each is said on the form
    const storedAggregate = (opts.correct || opts.amend || opts.rebook) && weldAggregate(p0) ? p0.operations : 0;
    const queuedWelds = !storedAggregate && weldAggregate(p0) ? p0.operations : 0;
    const isGdc = station.stage === 'GDC';

    const field = (label, input, hint) => { const id = input.id || (input.id = nid('f')); return el('div', {}, el('label', { for: id, text: label }), input, hint ? el('p', { class: 'hint', text: hint }) : null); };
    const radios = (legend, name, options, value, onpick) => el('fieldset', {}, el('legend', { text: legend }), el('div', { class: 'choices' }, options.map(o =>
      el('label', { class: 'choice' }, Object.assign(el('input', { type: 'radio', name, value: o.value, checked: String(o.value) === String(value), onchange: () => onpick(o.value) }), { _v: o.value }), el('span', {}, o.label, o.small ? el('small', { text: o.small }) : null)))));
    const num = (name, value, min, max = 99999) => el('input', { type: 'number', name, inputmode: 'numeric', min: String(min), max: String(max), step: '1', value: value ?? '', oninput: e => {
      v[name] = e.target.value === '' ? null : Number(e.target.value);
      // only a change between "0" and "made parts" changes the form; redraw then, and keep the cursor in the count
      if (name === 'produced' && (v.produced === 0) !== wasZero) { wasZero = v.produced === 0; draw(); const n = fields.querySelector('input[name=produced]'); if (n) { n.focus(); n.setSelectionRange && n.type !== 'number' && n.setSelectionRange(n.value.length, n.value.length); } }
    } });
    let wasZero = v.produced === 0;
    const assigned = (allocation.dailyCells || []).filter(a=>a.day===k.date && !previousAllocationExpired(k.date, a.cell, allocation));
    const scheduled = makerFlow() && isGdc && (allocation.dailyRequired || allocation.dailyCells?.length);
    const filtered = scheduled && (!before0 || opts.rebook) && ['Production','Rejection','Rework'].includes(kind);
    const allowed = (machine,model,die) => !filtered || assigned.some(a=>a.cell===v.castingCell &&
      a.machineId===machine && (model==null || a.modelId===model) && (die==null || a.dieId===die));
    function clearDependents() {
      if (!allowed(v.machineId,v.modelId)) v.modelId=null;
      if (!v.modelId || !allowed(v.machineId,v.modelId,v.dieId)) v.dieId=null;
    }
    const cellMachines = () => machines.filter(m=>allowed(m.id) &&
      (!isGdc || !m.reviewCell || !v.castingCell || m.reviewCell===v.castingCell));
    function clearImportedCount(){
      if(!used131)return;
      used131=false;v.produced=null;wasZero=false;v.noRejectsConfirmed=null;
      const count=fields.querySelector('[name=produced]');
      if(count)count.value='';
    }
    function changeCell(e) {
      clearImportedCount();
      revision131++;signal131=suggested131=null;status131='';
      v.castingCell=e.target.value;
      if (!cellMachines().some(m=>m.id===v.machineId)) v.machineId=null;
      clearDependents();
      draw();
    }
    if (filtered) changeInvalid();
    function changeInvalid() {
      if (!assigned.some(a=>a.cell===v.castingCell)) v.castingCell=null;
      if (!allowed(v.machineId)) v.machineId=null;
      clearDependents();
    }
    // Assisted selection is for a fresh punch. Never infer the casting instant or an earlier wheel from a dashboard total.
    const assist = S.ctx.synthetic && S.ctx.machineAssist && confirmedRules() && !before0 && !opts.replaceLocal && !opts.recovered &&
      (isGdc || station.stage==='MC') && ['Production','Rejection','Rework'].includes(kind);
    let revision131=0, pending131=null, signal131=null, suggested131=null, status131='';
    let method131=opts.repeated?'repeat':'selection', scanned131=false, used131=false;
    const autoBox=el('div',{'aria-live':'polite'});
    const runLabel=(model,die)=>[modelLabel(model),die && (dieCavity(model,die)||dieName(die))].filter(Boolean).join(' / ');
    const notice=el('p',{class:'note warn',role:'status',hidden:true});
    const countNote=el('p',{class:'note warn'});
    function changedRun(prev,fresh){
      if(!fresh||!Number.isSafeInteger(fresh.actual))return true;
      const at=Date.parse(fresh.at), prior=Date.parse(prev.at);
      return !Number.isFinite(at)||!Number.isFinite(prior)||at<prior||
        ['run','day','shift','machineId','modelId','dieId','source','cell','physicalTool','mappingRevision','origin'].some(x=>prev[x]!==fresh[x])||
        fresh.actual<prev.actual || (fresh.actual!==prev.actual && at===prior);
    }
    let refreshHint;
    function paint131(){
      if(!signal131){notice.hidden=true;notice.textContent='';}
      autoBox.replaceChildren();
      if(status131)autoBox.append(el('p',{class:'hint',text:status131}));
      const s=signal131;
      if(!s||s.machineId!==v.machineId)return;
      autoBox.append(el('p',{class:'note'},raw([s.source,fmtTime(s.at),modelLabel(s.modelId),s.customer,tr('Shift output'),fmtN(s.actual)].filter(x=>x!=null).join(' · '))));
      autoBox.append(notice);
      if(s.origin){
        const age=Math.max(0,Math.floor((Date.now()-Date.parse(s.at))/1000));
        autoBox.append(el('p',{class:'hint'},raw([s.origin,T('Reading age at display: {0} s',age),
          T('Mapping {0}',s.mappingRevision),s.physicalTool?T('Physical die {0}',s.physicalTool):tr('Physical die not supplied'),
          tr('Check the assignment against the wheel.')].join(' · '))));
      }
      if(s.conflict){
        autoBox.append(el('p',{class:'note warn'},raw(T('Published allocation: {0}. Dashboard: {1}. Check the wheel and choose the model. If it is outside the allocation, ask the Section Incharge to update it.',s.assigned,runLabel(s.modelId,s.dieId)))));
        return;
      }
      if(guided && (!v.modelId || (isGdc && s.modelId===v.modelId && !v.dieId)))return;
      if(s.modelId!==v.modelId || (isGdc && s.dieId!==v.dieId)){
        autoBox.append(el('p',{class:'note warn',text:'Different run. Confirm the wheel details manually.'}));return;
      }
      if(kind==='Production'){
        const prior=countForSignal(s,k);
        if(prior||s.countRecorded){
          const sub=prior?.v?.submission;
          const rec=el('div',{id:'countRecorded136',class:'note warn'},el('p',{text:'Count already recorded.'}));
          if(sub&&sub.createdBy===S.session.userId&&['Submitted','Returned'].includes(sub.status)&&
            !hodCorrectionDue(prior.v)&&stationOf(sub.stationCode)){
            rec.append(tool('Correct',async e=>{
              if(busy||!live()||await refuseAmbiguous(sub.submissionId,e.currentTarget))return;
              const edited=opts.recovered||v.produced!=null||v.noRejectsConfirmed||v.remarks?.trim();
              if(!live()||!(edited?await form.leaveDraft():await updateDraft(true))||!live())return;
              renderForm({kind:sub.kind,station:stationOf(sub.stationCode),initial:prior.payload,correct:sub});
            }));
          }
          autoBox.append(rec);
          return;
        }
        const compare=el('p',{class:'meta'});
        const refresh=()=>{compare.textContent=v.produced==null?tr('No count entered'):tr('Difference')+' '+(v.produced-s.actual);};
        refresh();autoBox.append(compare);
        const count=fields.querySelector('[name=produced]');
        if(count)count.onchange=refresh;
        if(s.actual>0 && s.actual<=QTY_MAX){
          const applyCount=save=>{
            if(signal131!==s || busy || !live())return;
            if(save && (pending131!==null || !count || count.value!=='' || v.produced!=null || submit.disabled || !navigator.onLine || S.offline))return;
            used131=true;v.produced=s.actual;wasZero=false;draw();
            const input=form.querySelector('[name=produced]');
            input?.focus();
            input?.dispatchEvent(new Event('input',{bubbles:true}));
            if(save){ next=false;refreshSaid(form);form.requestSubmit(); }
          };
          countNote.textContent=countPeriod(k).note;
          autoBox.append(countNote);
          autoBox.append(el('button',{type:'button',class:'btn',text:'Use displayed count',onclick:()=>applyCount(false)}));
          if(s.countRecorded===false && s.origin && s.mappingRevision && !opts.rebook && !S.offline && navigator.onLine){
            const confirmCount=el('button',{type:'button',class:'btn primary',hidden:v.produced!=null,text:T('Confirm {0} gross wheels and save',fmtN(s.actual)),onclick:()=>applyCount(true)});
            count?.addEventListener('input',()=>{confirmCount.hidden=count.value!=='';});
            autoBox.append(el('div',{style:'margin-top:16px'},confirmCount));
          }
        }
      }
    }
    const readSignal=id=>call('/api/register/production-preview?machine='+id+'&day='+encodeURIComponent(k.date),{live});
    function fill131(modelId,dieId){
      const model=modelOf(modelId);
      if(!model?.isActive||!allowed(v.machineId,modelId)||v.cavityUnreadable||v.produced===0)return;
      if(isGdc && dieId && (!model.dies.some(d=>d.id===dieId&&d.isActive)||!allowed(v.machineId,modelId,dieId)))return;
      if(guided){
        suggested131={modelId,dieId:isGdc?dieId||null:null};
        status131='Suggested selection. Check the actual wheel before saving.';
        return;
      }
      v.modelId=modelId;v.dieId=isGdc?dieId||null:null;
      suggested131={modelId,dieId:v.dieId};
      status131='Suggested selection. Check the actual wheel before saving.';
    }
    async function select131(id){
      const rev=++revision131;
      clearImportedCount();
      method131=scanned131?'qr':'selection'; used131=false;
      v.machineId=id;signal131=suggested131=null;status131='';
      if(!assist){if(filtered){clearDependents();draw();}return;}
      if(guided)clearDependents();else v.modelId=v.dieId=null;
      if(filtered){
        const matches=assigned.filter(a=>a.machineId===id && !previousAllocationExpired(k.date,a.cell,allocation) && a.modelId>0 && a.dieId>0 && (!v.castingCell||a.cell===v.castingCell));
        if(matches.length && matches.every(a=>a.cell===matches[0].cell)){
          if(v.castingCell&&v.castingCell!==matches[0].cell)return;
          v.castingCell=matches[0].cell;
          if(matches.every(a=>a.modelId===matches[0].modelId))fill131(matches[0].modelId,matches.length===1?matches[0].dieId:null);
        }
      }
      draw();
      if(!S.ctx.synthetic||S.offline||!S.ctx.andonPreview)return;
      pending131=rev;
      const current=()=>live()&&!busy&&revision131===rev&&v.machineId===id;
      try {
        const res=await readSignal(id);
        if(!current())return;
        if(res.state==='stale'){status131='Reading is over five minutes old. Check manually.';paint131();return;}
        if(isGdc && (res.modelOnly || (res.state==='ambiguous' && v.modelId && !v.dieId))){
          status131='Choose the allocated cavity. A machine total cannot be used for one cavity.';paint131();return;
        }
        if(!['current','allocation'].includes(res.state)||!res.signal||res.signal.machineId!==id)throw Error();
        const s=res.signal;
        if(s.day!==k.date||s.shift!==k.shift||!modelOf(s.modelId)?.isActive)throw Error();
        if(isGdc && res.state==='current' && assigned.filter(a=>a.machineId===id&&a.cell===s.cell&&a.modelId===s.modelId).length>1){
          status131='Choose the allocated cavity. A machine total cannot be used for one cavity.';paint131();return;
        }
        signal131={...s,proof:res.proof,countRecorded:res.countRecorded};
        if(isGdc && (res.state==='allocation'||(guided&&!allowed(id,s.modelId,s.dieId))||s.cell!==v.castingCell||(v.modelId&&s.modelId!==v.modelId)||(v.dieId&&s.dieId!==v.dieId))){
          const names=[...new Set(assigned.filter(a=>a.machineId===id&&a.modelId>0).map(a=>runLabel(a.modelId,a.dieId)))];
          signal131.conflict=true;
          signal131.assigned=names.join(', ');
          suggested131={modelId:s.modelId,dieId:s.dieId};
          status131='';
          if(guided){paint131();refreshHint?.();return;}
          v.modelId=v.dieId=null;draw();return;
        }
        if((!v.modelId || (isGdc && v.modelId===s.modelId && !v.dieId && s.dieId)) && (!isGdc||s.cell===v.castingCell))fill131(s.modelId,s.dieId);
        if(s.modelId!==v.modelId || (isGdc&&s.dieId!==v.dieId))suggested131={modelId:s.modelId,dieId:s.dieId};
        if(guided){paint131();refreshHint?.();}else draw();
      }catch{if(current()){status131='No reliable dashboard reading. Check the entry manually.';paint131();}}
      finally{
        if(pending131===rev)pending131=null;
        if(current() && method131==='qr' && document.activeElement===document.body)
          fields.querySelector('[name=machineId]:checked')?.focus();
      }
    }
    function scan131(available,choose){
      const scan=el('input',{type:'text',autocomplete:'off',placeholder:'Machine QR label','aria-label':'Machine QR label'});
      function pick(){
        const hit=/^RJWLQR:M:([1-9][0-9]{0,8})(?::[^:]*)?$/i.exec(scan.value.trim());
        const m=hit&&available.find(x=>x.id===Number(hit[1]));
        if(!m){toast('Machine unavailable for this shift or cell.');return;}
        const radio=fields.querySelector('input[name=machineId][value="'+m.id+'"]');
        if(radio&&!radio.disabled){scanned131=true;try{if(choose)return choose(radio);radio.click();fields.querySelector('[name=machineId]:checked')?.focus();}finally{scanned131=false;}}
      }
      scan.addEventListener('keydown',e=>{if(e.key==='Enter'){e.preventDefault();pick();}});
      return el('details',{class:'scan132'},el('summary',{text:'Machine QR label'}),scan,el('button',{type:'button',class:'btn',text:'Choose machine',onclick:pick}));
    }
    function machinePick(legend) {
      const available = assist&&filtered&&!v.castingCell ?
        machines.filter(m=>assigned.some(a=>a.machineId===m.id&&a.modelId>0&&a.dieId>0&&(!m.reviewCell||m.reviewCell===a.cell))) : cellMachines();
      return available.length ? el('div',{},assist?scan131(available):null,shortcuts('machineId',available,'Recent machines'),radios(legend || 'Machine', 'machineId', available.map(m => ({ value: m.id, label: m.code, small: m.name })), v.machineId, x => { if (v.machineId!==Number(x)) { select131(Number(x)); } })
     ) : noneInService ? el('p', { class: 'note warn', role: 'status', id: 'formNoMachines', text: NO_MACHINES_IN_SERVICE }) : '';
    }
    function shortcuts(name,options,label) {
      const choices=recentChoices(station.code,name).map(id=>options.find(o=>o.id===id && o.isActive!==false)).filter(Boolean);
      if(!choices.length)return null;
      return el('div',{class:'row quick shortcuts'},el('strong',{text:label}),choices.map(o=>
        el('button',{type:'button',class:'btn',onclick:()=>{
          if(name==='modelId'){
            const sel=form.elements.modelId;
            if(sel && sel.value!==String(o.id)){sel.value=String(o.id);sel.dispatchEvent(new Event('change',{bubbles:true}));}
          }else form.querySelector('input[name=machineId][value="'+o.id+'"]')?.click();
        }},raw(name==='modelId'?o.modelName:o.code))));
    }
    function modelPick(needDie) {
      const box = el('div');
      const models = S.models.filter(m => (m.isActive || m.id === v.modelId) && (allowed(v.machineId,m.id)||(signal131?.conflict&&signal131.modelId===m.id)));
      if (filtered && !v.machineId) return el('p',{class:'hint',text:'Choose the cell and machine first.'});
      if(!models.length && filtered && assigned.some(a=>a.machineId===v.machineId && !a.modelId && !a.dieId))
        return el('p',{class:'hint',text:'Machine marked idle in the allocation. Check with the Section Incharge.'});
      if (!models.length) return el('p', { class: 'note bad', text: 'The model and die list is empty. Ask the administrator to load it.' });
      const sel = el('select', { name: 'modelId', onchange: e => { clearImportedCount(); v.modelId = e.target.value ? Number(e.target.value) : null; v.dieId = null; revision131++; status131=""; drawDie(); paint131(); } },
        el('option', { value: '', text: 'Choose the model' }), models.map(m => el('option', { value: m.id, text: m.modelName, selected: m.id === v.modelId })));
      const dieBox = el('div',{class:'cavityPicker'});
      function drawDie() {
        if (!needDie) { dieBox.replaceChildren(); v.cavityUnreadable = null; return; }
        const m = modelOf(v.modelId);
        if (!m) { dieBox.replaceChildren(el('p', { class: 'hint', text: 'Choose the model to see its dies.' })); return; }
        // R59: a cavity number that cannot be read is booked as such (never guessed); the cavity is not the shift
        // R83 (plant rule): where MR and CRAM need the cavity, an unreadable one is never booked: the wheel goes on HOLD instead
        const hold = kind === 'Rejection' && cavityStrict(v.category);
        // R83 follow-up (Fable L9, Astra R83 M1): only an older record ALREADY booked as unreadable (before the HOLD rule, same
        // category, no die) keeps that when it is changed, as the server allows; anything else never books an unreadable cavity
        const keptUnreadable = hold && keptUnreadableOf(before0, v.category);
        if (hold && v.cavityUnreadable && !keptUnreadable) v.cavityUnreadable = null;
        if (keptUnreadable && !v.dieId && before0.cavityUnreadable) v.cavityUnreadable = true;
        let unread = hold ? el('p', { class: 'note warn', id: 'cavityHold', text: keptUnreadable && v.cavityUnreadable ? CAVITY_KEPT : CAVITY_HOLD }) : kind === 'Rejection' ? el('label', { class: 'choice', style: 'margin-top:.5rem' }, el('input', { type: 'checkbox', name: 'cavityUnreadable', checked: !!v.cavityUnreadable,
          onchange: e => { v.cavityUnreadable = e.target.checked || null; if (v.cavityUnreadable) v.dieId = null; drawDie(); } }), el('span', { text: 'Cavity number cannot be read' })) : null;
        if(hold && !rl && !before0 && S.ctx.registerRole==='Operator' && S.ctx.openShift && !keptUnreadable && kind==='Rejection'){
          const shortcut=tool('Cavity number cannot be read',()=>bar.querySelector('[data-hold-action]')?.click());
          // Keep the instruction readable on its own, with the action beside it.
          unread=el('div',{},unread,shortcut);
        }
        dieBox.replaceChildren(v.cavityUnreadable && !hold ? el('p', { class: 'note', text: 'Booked against the model with the cavity marked unreadable.' })
          : radios('Die (cavity) that cast the wheel', 'dieId', m.dies.filter(d => (d.isActive || d.id === v.dieId) && allowed(v.machineId,m.id,d.id)).map(d => ({ value: d.id, label: d.cavityNo })), v.dieId, x => { clearImportedCount(); v.dieId = Number(x); v.cavityUnreadable = null; paint131(); }), unread || '');
      }
      drawDie();
      const recentModels=shortcuts('modelId',models,'Recent models');
      if (recentModels) box.append(recentModels);
      box.append(field('Model', sel), dieBox);
      return box;
    }

    /** The casting date, with the chosen day written out under it (R83 follow-up, Fable M5): the browser shows a date box in its own
     *  order (12/11/2026 may read as 11 December or 12 November), so the day is also said as "12 Nov 2026". */
    function drawCell(cells=S.ctx.castingCells||[]) {
      if (makerFlow() && (!before0 || opts.rebook)) fields.append(el('p',{class:scheduled && !assigned.length?'note warn':'hint',id:'dailyStatus',
        text:!scheduled?'Review only. Daily casting assignments have not been supplied.':assigned.length?'Daily casting assignments are in use.':'No casting assignments for this day. Ask Quality before booking.'}));
      fields.append(field('Casting cell', el('select',{name:'castingCell',onchange:changeCell},
        el('option',{value:'',text:'Choose the casting cell.'}),
        cells.filter(code=>!filtered || assigned.some(a=>a.cell===code && machines.some(m=>m.id===a.machineId))).map(code=>el('option',{value:code,selected:code===v.castingCell},raw(code))))));
    }
    function drawCasting() {
      // R84 (Astra R83 follow-up M3): the casting shifts are those of the schedule in force on the casting date (A/B/C before
      // the S1/S2 cutover, S1/S2 from it), as the server checks; a changed date offers its own shifts and clears a choice that
      // is not among them. A record being corrected keeps its recorded date and shift while the date is unchanged.
      const shiftBox = el('div');
      const drawCastShifts = () => {
        const codes = castingShiftsOn(v.castingDate);
        const keptCode = p0.castingShift && v.castingDate === p0.castingDate && (opts.correct || opts.amend || opts.rebook) ? p0.castingShift : null;
        const list = keptCode && !codes.includes(keptCode) ? codes.concat([keptCode]) : codes;
        if (v.castingShift && !list.includes(v.castingShift)) v.castingShift = null;
        shiftBox.replaceChildren(list.length ? radios('Casting shift', 'castingShift', list.map(c => ({ value: c, label: T('Shift {0}', c) })), v.castingShift, x => { v.castingShift = x; })
          : el('p', { class: 'note warn', role: 'status', id: 'noCastingShifts', text: 'No shift is known for this casting date. Check the date or ask the Quality Manager.' }));
      };
      if(!opts.correct && !opts.amend && !opts.rebook && traceRequired()){
        const quick=el('div',{class:'row quick',id:'cast135'});
        for(const day of [k.date,addDays(k.date,-1)])for(const code of castingShiftsOn(day)){
          if(day===k.date && S.cal.shifts.findIndex(x=>x.shiftCode===code)>S.cal.shifts.findIndex(x=>x.shiftCode===k.shift))continue;
          quick.append(tool(fmtDate(day)+' · '+T('Shift {0}',code),()=>{
            const input=fields.querySelector('[name=castingDate]');
            input.value=day;input.dispatchEvent(new Event('input',{bubbles:true}));
            const pick=[...shiftBox.querySelectorAll('input')].find(x=>x.value===code);
            if(pick&&!pick.disabled){pick.click();pick.focus();}
          }));
        }
        fields.append(quick);
      }
      fields.append(castingDateField(drawCastShifts));
      drawCastShifts();
      fields.append(shiftBox);
    }
    function castingDateField(changed) {
      const said = el('p', { class: 'hint', id: 'castingDateSaid', 'aria-live': 'polite', text: v.castingDate && isoDay(v.castingDate) ? T('Casting date: {0}', fmtDate(v.castingDate)) : '' });
      const input = el('input', { type: 'date', name: 'castingDate', value: v.castingDate || '', max: k.date, oninput: e => {
        v.castingDate = e.target.value || null; said.textContent = v.castingDate && isoDay(v.castingDate) ? T('Casting date: {0}', fmtDate(v.castingDate)) : ''; if (changed) changed(); } });
      const box = field('Casting date of the wheel', input); box.append(said); return box;
    }
    function draw() {
      const active = document.activeElement;
      const restore = fields.contains(active) && active.name;
      fields.replaceChildren();
      if (filtered && !assigned.some(a=>machines.some(m=>m.id===a.machineId) && !previousAllocationExpired(k.date,a.cell,allocation)))
        fields.append(el('p',{class:'note bad',id:'formAllocationMissing',role:'status',text:NO_DAILY_GDC}));
      switch (kind) {
        case 'Production': {
          if (confirmedRules() && isGdc && (!before0 || before0.castingCell || before0.machineId!==v.machineId)) {
            const cells = new Set(S.ctx.castingCells||[]);
            if (before0?.castingCell && before0.machineId===v.machineId) cells.add(before0.castingCell);
            drawCell([...cells]);
          }
          fields.append(machinePick());
          fields.append(field(confirmedRules() && station.stage==='MC' && (!before0 || before0.grossMachining)
            ? 'Total machined including setting wheels' : 'Parts made this shift', num('produced', v.produced, 0), 'Enter 0 if the machine did not run. A blank is never a zero.'));
          if (v.produced !== 0) {
            fields.append(modelPick(isGdc));
            fields.append(el('label', { class: 'choice', style: 'margin-top:.8rem' }, el('input', { type: 'checkbox', name: 'noRejects', checked: !!v.noRejectsConfirmed, onchange: e => { v.noRejectsConfirmed = e.target.checked || null; } }),
              el('span', { text: 'No rejects on this machine this shift' })));
          } else { v.modelId = null; v.dieId = null; v.noRejectsConfirmed = null; fields.append(el('p', { class: 'note', text: '0 records that this machine did not run this shift (a confirmed zero).' })); }
          break;
        }
        case 'Rejection': {
          if (legacyNote) {
            fields.append(el('p',{class:'note',text:'This earlier rejection has no machine. Edit remarks only to keep the original details.'}),
              el('p',{},raw([p0.category,p0.defect,p0.quantity].filter(has).join(' · '))),
              tool('Change rejection details',()=>{legacyNote=false;draw();}));
            break;
          }
          const cats = catsAt(station.stage);
          const pts = pointsAt(station.stage);
          // R58 (Astra R57 H3): a rebook asks for the category when the target books several and the old one is not among them
          if (v.category && !cats.includes(v.category)) v.category = null;
          // R59 revised (plant rule, 7 Dec): after a durable save every choice is made again; nothing is pre-chosen where there is a choice
          if (!v.category && (cats.length === 1 || (!guided && !opts.rebook && !opts.saved))) v.category = cats[0];
          // R55 (plant, 7 Dec): PT and FI book no machine; they record when the wheel was cast (date and shift)
          if (makerFlow() && isGdc) drawCell();
          if (traceRequired() && !noMachineStage(station.stage)) fields.append(machinePick());
          if (traceRequired() || station.stage === 'PT' || station.stage === 'FI') {
            drawCasting();
          } else if (!noMachineStage(station.stage)) fields.append(machinePick());
          if(assist && cats.length>1){
            const approved=opts2.filter(o=>cats.includes(o.category)&&['Casting','MR','CRAM'].includes(o.category));
            const unique=approved.filter(o=>approved.filter(a=>a.name===o.name).length===1);
            const recent=cats.flatMap(c=>recentDefects(recentKey(station.code,kind,c)));
            const quick=el('div',{class:'row quick',id:'defect135'});
            function use(o){v.category=o.category;v.defect=o.name;draw();fields.querySelector('[name=defect]:checked')?.focus();}
            for(const name of [...new Set(recent)].slice(0,6)){
              const o=unique.find(x=>x.name===name);
              if(o)quick.append(tool(name,()=>use(o)));
            }
            const code=el('input',{type:'search','aria-label':'Exact defect name',placeholder:'Exact defect name'});
            code.onkeydown=e=>{
              if(e.key!=='Enter')return;
              e.preventDefault();
              const hits=unique.filter(o=>o.name.toUpperCase()===code.value.trim().toUpperCase());
              if(hits.length===1)use(hits[0]);else toast('Choose the defect.');
            };
            fields.append(quick,el('details',{},el('summary',{text:'Exact defect name'}),code));
          }
          // R59: where a station has two booking points (machining: 3A MR and setting, 3B CRAM) each category names its point
          if (pts.length === 1) fields.append(el('p', { class: 'note', text: pointLabel(pts[0].code) }));
          if (cats.length > 1) fields.append(radios('What was rejected', 'category', cats.map(c => ({ value: c, label: catLabel(c), small: pts.length > 1 && pointFor(station.stage, c) ? pointLabel(pointFor(station.stage, c).code) : null })), v.category, x => { v.category = x; v.defect = null; draw(); }));
          if (['Casting', 'MR', 'CRAM'].includes(v.category)) fields.append(defectPick(opts2.filter(o => o.category === v.category)));
          else if (!v.category) fields.append(el('p', { class: 'note warn', text: 'Choose what was rejected: this station books it differently from where it was booked.' }));
          else fields.append(el('p', { class: 'note', text: v.category === 'WarmUp' ? 'Warm-up shots have no defect name. They count in CR (casting rejection).' : 'Machine setting usage has no defect name. It is an operational count: it adds 0 to MR, CR and total rejection.' }));
          // R59 revised: one punch is one wheel (10 wheels = 10 punches); machine-setting usage keeps a count
          if (oneWheel() && (v.category !== 'Setting' || confirmedRules()) && !(confirmedRules() && before0 && before0.category===v.category && before0.quantity>1)) { v.quantity = 1; fields.append(el('p', { class: 'note', id: 'oneWheel', text: 'One punch is one wheel. Punch again for each rejected wheel.' })); }
          else fields.append(field(v.category === 'Setting' ? 'Wheels used for setting' : 'Quantity rejected', num('quantity', v.quantity, 1)));
          fields.append(modelPick(dieCats().includes(v.category)));
          // R83 (plant review): MR and CRAM at the Machine Shop record when the wheel was cast; the detection day and time are the punch's own
          if (!traceRequired() && mcCastingDate(station.stage, v.category)) fields.append(castingDateField());
          else if (!traceRequired() && station.stage !== 'PT' && station.stage !== 'FI') v.castingDate = null;
          // R83 follow-up (Astra R83 M3, Fable L8): the booking time is when the SERVER receives the entry (at Save when the tablet is
          // online; later when it was offline). Said only on a new punch: a correction, amendment or rebook keeps its own times
          if (!opts.correct && !opts.rebook && !opts.amend) fields.append(el('p', { class: 'note', id: 'detectedAt', text: T(autoDetect() ? 'Detection day {0}, shift {1}. Save records the tablet time even offline.' : DETECTED_NOTE, fmtDate(k.date), k.shift) }));
          break;
        }
        case 'Rework': {
          if (legacyNote) {
            fields.append(el('p',{class:'note',text:'This earlier operation has no casting details. Keep it unchanged to edit remarks only.'}),
              el('p',{},raw([p0.reworkOperation,p0.defect,p0.operations].filter(has).join(' · '))),
              tool('Choose a new operation',()=>{legacyNote=false;v.reworkOperation=null;v.defect=null;draw();}));
            break;
          }
          if (makerFlow()) {
            if (isGdc) drawCell();
            if (isGdc || station.stage === 'MC') fields.append(machinePick());
            else v.machineId = null;
            drawCasting();
          }
          const ops = opts2.filter(o => o.category === 'ReworkOperation');
          if (ops.some(o => isGroup(o.stage))) { drawMatrix(ops); break; }
          const stages = [...new Set(ops.map(o => o.stage))];
          if (!v.reworkStage && (stages.length === 1 || !opts.saved)) v.reworkStage = stages[0];
          fields.append(radios('Stage where the rework was done', 'reworkStage', stages.map(s => ({ value: s, label: reworkStageLabel(s) })), v.reworkStage, x => { v.reworkStage = x; v.reworkOperation = null; v.defect = null; draw(); }));
          const here = ops.filter(o => o.stage === v.reworkStage);
          if (!here.some(o => o.operation === v.reworkOperation)) v.reworkOperation = here.length ? here[0].operation : null;
          fields.append(radios('Operation', 'reworkOperation', here.map(o => ({ value: o.operation, label: o.name })), v.reworkOperation, x => { v.reworkOperation = x; v.defect = null; draw(); }));
          const causes = opts2.filter(o => o.category === 'ReworkCause' && o.stage === v.reworkStage && o.operation === v.reworkOperation);
          if (causes.length) fields.append(defectPick(causes, 'Cause'));
          else v.defect = null;
          fields.append(opsField('Operations done'));
          break;
        }
        case 'LeakTest': {
          fields.append(machinePick('Leak-test machine'));
          fields.append(field('Wheel number', el('input', { name: 'wheelId', value: v.wheelId || '', autocapitalize: 'characters', spellcheck: false, oninput: e => { v.wheelId = e.target.value; } })));
          fields.append(field('Casting date of the wheel', el('input', { type: 'date', name: 'castingDate', value: v.castingDate || '', max: k.date, oninput: e => { v.castingDate = e.target.value || null; } })));
          fields.append(radios('Result', 'leakResult', [{ value: 'Pass', label: 'Pass' }, { value: 'Fail', label: 'Fail' }], v.leakResult, x => { v.leakResult = x; }));
          // R59 revised (plant rule, 7 Dec): a leak-test reject is never retested; the server refuses a test of a wheel that already failed
          if (S.ctx && S.ctx.leakNoRetest) fields.append(el('p', { class: 'note', id: 'leakNoRetest', text: 'A wheel that fails is never tested again: keep it aside as a reject.' }));
          break;
        }
        case 'Transfer': {
          const locs = ['GDC', 'HT', 'MC', 'PT', 'FI', 'STORE', 'CUSTOMER'];
          const here = { GDC: 'GDC', HT: 'HT', MC: 'MC', PT: 'PT', FI: 'FI' }[station.stage] || 'GDC';
          if (!v.direction) v.direction = 'Transfer';
          if (!v.fromLocation) v.fromLocation = here;
          fields.append(radios('Movement', 'direction', [{ value: 'Transfer', label: 'Transfer (send on)' }, { value: 'Return', label: 'Send back' }], v.direction, x => { v.direction = x; }));
          const sel = (name, label) => field(label, el('select', { name, onchange: e => { v[name] = e.target.value; } }, el('option', { value: '', text: 'Choose' }), locs.map(l => el('option', { value: l, text: stageLabel(l), selected: v[name] === l }))));
          fields.append(sel('fromLocation', 'From'), sel('toLocation', 'To'));
          fields.append(field('Quantity moved', num('quantity', v.quantity, 1)));
          break;
        }
        case 'WipCount': {
          if (!v.wipLocation) v.wipLocation = station.stage === 'HT' ? 'HT' : 'MC';
          fields.append(radios('Area counted', 'wipLocation', [{ value: 'HT', label: 'Heat treatment WIP' }, { value: 'MC', label: 'Machining WIP' }], v.wipLocation, x => { v.wipLocation = x; }));
          fields.append(radios('Count timing', 'wipBoundary', ['', 'Opening', 'Closing'].map(value => ({ value, label: stockTiming(value) })),
            v.wipBoundary || '', value => { v.wipBoundary = value; }));
          fields.append(field('Counted quantity', num('countedQuantity', v.countedQuantity, 0, 999999), 'A count is stock at this moment, not a movement. Enter 0 if the area is empty.'));
          break;
        }
      }
      if (kind === 'Rejection') fields.append(field('HOLD tag (only after cavity confirmation)',
        el('input',{name:'holdTag',maxLength:80,value:v.holdTag || '',oninput:e=>{v.holdTag=e.target.value;}})));
      if(assist){fields.prepend(autoBox);paint131();}
      const remarksRequired = currentOption() && currentOption().requiresRemark;
      fields.append(field(remarksRequired ? 'Remarks (required: say what it was)' : 'Remarks (optional)', el('textarea', { name: 'remarks', maxLength: 500, value: v.remarks || '', oninput: e => { v.remarks = e.target.value; } })));
      if(assist && !remarksRequired && !signal131?.conflict && !suggested131){
        const hints=el('details',{},el('summary',{text:'Remark shortcuts'}));
        for(const phrase of ['Check machine','Check model','Check cavity']){
          hints.append(tool(phrase,()=>{
            const input=fields.querySelector('[name=remarks]');
            const value=[input.value.trim(),tr(phrase)].filter(Boolean).join(' · ');
            if(value.length<=input.maxLength){input.value=value;input.dispatchEvent(new Event('input',{bubbles:true}));}
            input.focus();
          }));
        }
        fields.append(hints);
      }
      if (opts.rebook) fields.append(field('Note (optional)', el('textarea', { name: 'note', maxLength: 500, value: v._note || '', oninput: e => { v._note = e.target.value; } })));
      // R60 (Astra R59 H3): the HOD's correction of a returned booking of a closed month carries its reason (required)
      if (opts.correct) fields.append(field(opts.hodFix ? 'Reason for correcting it after month-end (required)' : 'What did you change? (optional)', el('input', { name: 'note', maxLength: 200, required: !!opts.hodFix, value: v._note || '', oninput: e => { v._note = e.target.value; } })));
      if (opts.amend) fields.append(field(opts.amend.reverse ? 'Reason for the reversal (required)' : 'Reason for the amendment (required)', el('textarea', { name: 'reason', maxLength: 500, value: v._reason || '', oninput: e => { v._reason = e.target.value; } })));
      if(guidedRefresh)guidedRefresh();
      if (restore && !guided) {
        const match = [...fields.querySelectorAll('[name]')].find(n => n.name === restore &&
          (n.type !== 'radio' || n.value === active.value));
        match?.focus({preventScroll:true});
      }
    }
    /** R74 (plant rule): the number of operations. Welding is ONE operation per booking: no number is asked, and a wheel welded
     *  twice is two punches. A stored booking of several welds in one booking (a correction, a rebook, an amendment of it) keeps its
     *  number or is corrected to 1 (the server's rule); an entry of several welds kept on this tablet (an older screen queued it) is
     *  said as such before it becomes one weld, never silently. Other rework keeps its number. */
    function opsField(label) {
      if (confirmedRules() && !isWelding(v) && !(before0?.operations>1 && before0.reworkOperation===v.reworkOperation)) {
        v.operations=1;
        return el('p',{class:'note',text:'Book one rework operation at a time.'});
      }
      if (!(oneWeld() && isWelding(v))) return field(label, num('operations', v.operations ?? 1, 1), oneWeld() ? 'Rework is counted in operations.' : 'Rework is counted in operations: one wheel welded twice is 2.');
      if (storedAggregate) return el('div', {}, el('p', { class: 'note warn', id: 'weldAggregate', text: T(WELD_KEEP, fmtN(storedAggregate)) }),
        field(label, num('operations', v.operations ?? storedAggregate, 1)));
      v.operations = 1;
      return el('div', {}, ...(queuedWelds ? [el('p', { class: 'note warn', role: 'status', id: 'weldWasMany', text: T(WELD_WAS_MANY, fmtN(queuedWelds)) })] : []),
        el('p', { class: 'note', id: 'oneWeld', text: WELD_ONE }));
    }
    /** R59: the rework matrix. Booking point → operation → phenomenon → number of operations; where it was done is separate.
     *  Option numbers restart in each rework group and in each operation, as on the plant's matrix. Nothing is pre-chosen. */
    function drawMatrix(ops) {
      const pts = pointsAt(station.stage).filter(b => ops.some(o => o.stage === b.reworkGroup));
      if (!pts.some(b => b.code === v.bookingPoint)) v.bookingPoint = pts.length === 1 ? pts[0].code : null;
      if (pts.length > 1) fields.append(radios('Booking point', 'bookingPoint', pts.map(b => ({ value: b.code, label: T('Booking point {0}', b.code), small: tr(b.name) + ' · ' + reworkStageLabel(b.reworkGroup) })), v.bookingPoint,
        x => { v.bookingPoint = x; v.reworkOperation = null; v.defect = null; draw(); }));
      else if (pts.length === 1) fields.append(el('p', { class: 'note', text: makerFlow() ? T('Booking point {0}',pts[0].code) + ' · ' + stageLabel(station.stage) : pointLabel(pts[0].code) + ' · ' + reworkStageLabel(pts[0].reworkGroup) }));
      const bp = pts.find(b => b.code === v.bookingPoint);
      if (!bp) { v.reworkStage = null; fields.append(el('p', { class: 'note warn', text: 'Choose the booking point.' })); }
      else {
        v.reworkStage = bp.reworkGroup;
        const here = ops.filter(o => o.stage === bp.reworkGroup);
        if (!here.some(o => o.operation === v.reworkOperation)) { v.reworkOperation = null; v.defect = null; }
        fields.append(radios('Rework operation', 'reworkOperation', here.map(o => ({ value: o.operation, label: numbered(o) })), v.reworkOperation, x => { v.reworkOperation = x; v.defect = null; draw(); }));
        if (v.reworkOperation) {
          const phen = opts2.filter(o => o.category === 'ReworkCause' && o.stage === bp.reworkGroup && o.operation === v.reworkOperation);
          if (!phen.some(o => o.name === v.defect)) v.defect = null;
          fields.append(el('fieldset', {}, el('legend', { text: T('Phenomenon ({0} for {1})', phen.length, opName(bp.reworkGroup, v.reworkOperation)) }),
            el('div', { class: 'choices defects' }, phen.map(o => el('label', { class: 'choice' },
              el('input', { type: 'radio', name: 'defect', value: o.name, checked: o.name === v.defect, onchange: () => { v.defect = o.name; draw(); } }), el('span', { text: numbered(o) }))))));
        }
      }
      if (makerFlow()) {
        v.workLocation = null;
        fields.append(modelPick(true), opsField('Number of operations'));
        return;
      }
      fields.append(opsField('Number of operations'));
      const locs = ['', 'GDC', 'PO', 'HT', 'MC', 'PT', 'FI', 'RCM', 'STORE'];
      fields.append(field('Where it was done (optional)', el('select', { name: 'workLocation', onchange: e => { v.workLocation = e.target.value || null; } },
        locs.map(l => el('option', { value: l, text: l ? stageLabel(l) : tr('Same as the booking point'), selected: (v.workLocation || '') === l })))));
    }
    function currentOption() {
      if (kind === 'Rejection' && v.defect) return opts2.find(o => o.category === v.category && o.name === v.defect);
      if (kind === 'Rework' && v.defect) return opts2.find(o => o.category === 'ReworkCause' && o.stage === v.reworkStage && o.operation === v.reworkOperation && o.name === v.defect);
      return null;
    }
    function defectPick(options, legend) {
      const listId = nid('defects');
      const matches=el('span',{class:'matchCount',role:'status'});
      const clear=tool('Clear search',()=>{filter.value='';filter.dispatchEvent(new Event('input'));filter.focus();});
      const recent = recentDefects(recentKey(station.code,kind,v.category || v.reworkOperation)).filter(name=>options.some(o=>o.name===name));
      const mismatch = el('p', { class: 'note warn', hidden: true, role: 'status' });
      const filter = el('input', { type: 'search', placeholder: 'Type to filter', 'aria-label':'Type to filter', 'aria-controls': listId, oninput: e => {
        const q = e.target.value.trim().toUpperCase();
        const words=q.split(/\s+/);
        let count=0;
        list.querySelectorAll('label').forEach(l=>{
          l.hidden=!words.every(w=>l.textContent.toUpperCase().includes(w));
          if(!l.hidden)count++;
        });
        matches.textContent=q ? T('Matches · {0} of {1}',count,options.length) : '';
        clear.hidden=!q;
        const held = list.querySelector('label[hidden] input:checked');
        mismatch.hidden = !held;
        mismatch.textContent = held ? T('Your selection ({0}) is hidden. Clear the filter or choose another option before saving.', held.value) : '';
      } });
      filter.addEventListener('keydown',e=>{
        if(e.key!=='Enter')return;
        e.preventDefault();
        const value=filter.value.trim().toUpperCase();
        const hits=options.filter(o=>value && (o.name.toUpperCase()===value ||
          (o.optionNo && value==='#'+o.optionNo)));
        if(hits.length!==1){toast('Choose the defect.');return;}
        const match=[...list.querySelectorAll('input')].find(n=>n.value===hits[0].name);
        if(match){
          filter.value='';filter.dispatchEvent(new Event('input'));match.click();
          fields.querySelector('[name=defect]:checked')?.focus();
        }
      });
      const list = el('div', { id: listId, class: 'choices defects' }, options.map(o => el('label', { class: 'choice' },
        el('input', { type: 'radio', name: 'defect', value: o.name, checked: o.name === v.defect, onchange: () => { v.defect = o.name; draw(); } }), el('span', { text: o.name }))));
      return el('fieldset', {}, el('legend', { text: T(legend === 'Cause' ? 'Cause ({0} on the {1} sheet)' : 'Defect ({0} on the {1} sheet)', options.length, options[0] ? options[0].sourceSheet : '') }), recent.length ? el('div',{class:'row quick'},el('strong',{text:'Recently used'}),recent.map(name=>tool(name,()=>{
        const radio = [...list.querySelectorAll('input')].find(n=>n.value===name);
        if (radio) { filter.value=''; filter.dispatchEvent(new Event('input')); radio.focus(); radio.click(); }
      }))) : null, options.length > 1 ? el('div',{class:'defectFind'},filter,Object.assign(clear,{hidden:true}),matches) : null, mismatch, list);
    }
    /** Astra R82 follow-up M1: every named control of the form as it is on screen, by the key of `v` it edits. A radio group gives
     *  its chosen option's own value (a number stays a number); none chosen gives null, but only when the value in `v` is one of its
     *  options (a value the group never showed is left to check()). A select is read the same way. A checkbox gives true or null. */
    function readForm() {
      const out = new Map(), groups = new Set();
      for (const n of form.querySelectorAll('input[name], select[name], textarea[name]')) {
        const name = n.name, key = FORM_KEYS[name] || name;
        if (n.type === 'radio') {
          if (groups.has(name)) continue;
          groups.add(name);
          const group = [...form.querySelectorAll('input[type=radio]')].filter(r => r.name === name), val = r => r._v !== undefined ? r._v : r.value;
          const on = group.find(r => r.checked);
          if (on) out.set(key, val(on));
          else if (group.some(r => sameVal(val(r), v[key]))) out.set(key, null);
        } else if (n.type === 'checkbox') out.set(key, n.checked ? true : null);
        else if (n.type === 'number') out.set(key, n.value === '' ? null : Number(n.value));
        else if (n.tagName === 'SELECT') {
          if (![...n.options].some(o => o.value === normVal(v[key])) && n.selectedIndex <= 0) continue;
          out.set(key, name === 'modelId' ? (n.value ? Number(n.value) : null) : name === 'workLocation' ? (n.value || null) : n.value);
        } else if (typeof n.value === 'string') out.set(key, ['castingDate','detectedLocal'].includes(name) ? (n.value || null) : n.value);
      }
      return out;
    }
    draw();

    const title = opts.amend ? (opts.amend.reverse ? 'Reverse a posted entry' : 'Amend a posted entry') : opts.rebook ? T('Book again: {0}', kindLabel(kind)) : opts.correct ? T('Correct: {0}', kindLabel(kind)) : kindLabel(kind);
    // R55 (plant, 7 Dec): after a durable save the form opens again empty for the next booking (same station, day and shift)
    let next = false;
    const saveNext = opts.amend || opts.correct || opts.replaceLocal || opts.rebook ? null : el('button', { type: 'button', class: 'btn', text: 'Save and book the next', onclick: () => { next = true; refreshSaid(form); form.requestSubmit(); } });   // one submit button: Save stays the form's default
    const submit = el('button', { type: 'submit', class: 'btn primary', onclick: () => { next = false; }, text: opts.amend ? 'Submit for the plant QM' : opts.rebook ? 'Book again' : opts.correct ? (opts.correct.amendsSubmissionId ? 'Send the revised amendment' : 'Send correction') : 'Save' });
    // R83 follow-up (Fable L7): a correction, amendment or rebook of (or into) a final month is said at once, and Save is not offered
    const finalSaid = opts.correct ? monthFinalText(opts.correct.productionDate) : opts.amend ? monthFinalText(opts.amend.target.productionDate)
      : opts.rebook ? monthFinalText(opts.rebook.s.productionDate) || monthFinalText(opts.rebook.date) : null;
    // R128: a second request for a booking whose earlier one has no answer could change it twice
    const amWaiting = opts.amend && amList(S.session.userId).some(x => x.body.amendsSubmissionId === opts.amend.target.submissionId);
    if (amWaiting) submit.disabled = true;
    if (finalSaid) { submit.disabled = true; if (saveNext) saveNext.disabled = true; }
    form.append(...[el('h2', { text: title }), el('p', { class: 'muted', text: T('{0} · {1} · shift {2}', tr(station.name), fmtDate(k.date), k.shift) }),
      finalSaid ? el('p', { class: 'note bad', role: 'alert', id: 'monthFinal', text: finalSaid }) : null,
      amWaiting ? el('p', { class: 'note warn', role: 'alert', id: 'amWaiting', text: AM_OTHER }) : null,
      opts.rebook && p0.detectedLocal ? el('p',{class:'note',text:'A rebooked entry keeps the time the reject was found.'}) : null,
      opts.rebook ? el('p', { class: 'note', text: T('Booked at {0}. Check every value for this station: anything this station books its own way is asked again.', placeText(opts.rebook.s.stationCode, opts.rebook.s.productionDate, opts.rebook.s.shiftCode)) }) : null,
      kind === 'Rejection' && !opts.amend?.reverse ? foundInput(k, v.detectedLocal, detectionBase) : null,
      opts.saved ? el('div', {class:'note ok',role:'status'},
        el('span',{},guided?tr('Saved on this tablet. Check the next wheel.'):T('Saved: {0}. The form is clear for the next booking.',opts.saved)),
        opts.savedDetail ? el('div',{},raw(opts.savedDetail)) : null) : null, fields, err,
      el('div', { class: 'row end', style: 'margin-top:1rem' },
        el('button', { type: 'button', class: 'btn', text: 'Cancel', onclick: back }),
        submit, saveNext)].filter(Boolean));   // Save stays the default (Enter) button; native append would print a null as "null"
    // R57 (Astra R56 H3): a correction or rebook can be made with no shift open, so Cancel returns to whichever screen is current
    async function back() {
      // An in-flight cancellation must take effect immediately, before any awaited read finishes.
      if (!busy && draftChanged() && !await discardDraft()) return;
      if (!live()) return;
      if (!busy && !await updateDraft(true)) { toast(draftFailure); return; }
      if (!live()) return;
      cancelled = true; if (S.ctx.registerRole === 'Operator') { if (opts.correct || opts.rebook) operatorHome(); else renderShift(); } else go(S.view0 || 'posted'); }

    // R83 follow-up (Fable M5): what the tablet's own check said before Save ("Enter the wheel's casting date.") is cleared as soon as
    // the person changes the form, so a filled field never stands under a stale message; the server's refusals stay until Save
    err.id = 'entryError';
    err.tabIndex = -1;
    function showEntryError(message) {
      err.textContent = tr(message); err.hidden = false; checkSaid = true;
      const field = [[/casting shift/i,'castingShift'],[/casting date/i,'castingDate'],[/cavity|die/i,'dieId'],
        [/machine/i,'machineId'],[/model/i,'modelId'],[/defect/i,'defect'],[/rejected|category/i,'category'],
        [/reason/i,'reason'],[/parts made/i,'produced'],[/operation/i,'operation'],[/wheel/i,'wheelId']]
        .find(([pattern])=>pattern.test(message))?.[1];
      const target = field && [...form.querySelectorAll('[name="'+field+'"]')].find(n=>!n.disabled && n.getClientRects().length);
      if (target) {
        target.setAttribute('aria-invalid','true');
        const ids = (target.getAttribute('aria-describedby') || '').split(/\s+/).filter(Boolean);
        target.setAttribute('aria-describedby', [...new Set([...ids,err.id])].join(' '));
      }
      (target || err).focus();
      err.scrollIntoView({block:'nearest'});
    }
    let checkSaid = false;
    const clearCheck = () => { if (checkSaid) { checkSaid = false; err.hidden = true;
      for (const n of form.querySelectorAll('[aria-describedby~="entryError"]')) {
        n.removeAttribute('aria-invalid');
        const ids = n.getAttribute('aria-describedby').split(/\s+/).filter(id=>id!==err.id);
        if (ids.length) n.setAttribute('aria-describedby',ids.join(' ')); else n.removeAttribute('aria-describedby');
      }
    } };
    form.addEventListener('input', clearCheck); form.addEventListener('change', clearCheck);
    form.addEventListener('submit', async ev => {
      ev.preventDefault();
      if (busy) return;   // H3: the first Save is still running
      checkSaid = false;
      const who = S.session, seen = S.visit;   // the person and visit this Save was pressed in
      revision131++;
      const pressedAt = new Date().toISOString();   // Astra R82 (fourteenth review) L1: when Save was pressed, not when it failed
      err.hidden = true;
      // Astra R82 follow-up M1: what is on screen is what is sent. Every control (number, text, date, radio, select, checkbox) is
      // read as it is on screen NOW, all of them before anything is redrawn, also one changed without an input or change event (by a
      // script or an assistive tool). R82 read the numbers first and redrew on a count changed to 0, which put back the remarks of the
      // last input event; a leak-test result or a transfer destination changed without an event was sent as it was before.
      const detected = form.elements.detectedLocal;
      let captured = new Date();
      const tag = form.elements.holdTag?.value.trim().toUpperCase();
      const fromHold = confirmedRules() && detected && (!detectionBase || opts.replaceLocal) && !!tag;
      if (fromHold) {
        busy=true; submit.disabled=true;
        let matches;
        try {
          const confirmation = await call(deskPath+'/confirmation',{session:who,method:'POST',body:{station:station.code,tag}});
          matches=confirmation?.resolved ? [confirmation] : [];
        } catch { matches=[]; }
        finally { busy=false; submit.disabled=false; }
        if (!live() || who!==S.session || seen!==S.visit) return;
        if (matches.length!==1 || !Number.isFinite(utcMs(matches[0].resolved)) || tag!==form.elements.holdTag.value.trim().toUpperCase()) {
          showEntryError('Check the HOLD confirmation with the Section Incharge and reconnect before booking.'); return;
        }
        captured=new Date(utcMs(matches[0].resolved));
      }
      if (detected && autoDetect() && !fromHold && !detectionBase) {   // R128 D13
        busy = true; submit.disabled = true;
        const wrong = await clockBlock(who); busy = false; submit.disabled = false;
        if (!live() || who !== S.session || seen !== S.visit) return;
        if (wrong) { showEntryError(wrong); return; }
      }
      if (detected && autoDetect()) {
        detected.value = detectionBase && !fromHold ? (detectionBase.detectedLocal || '') : fromHold ? plantMinute(captured) : punchMinute(k, captured);
        if (!detectionBase && (!detected.min || !detected.max || !detected.value ||
            detected.value < detected.min || detected.value > detected.max)) {
          err.textContent = tr(fromHold ? 'This HOLD was confirmed in another shift. Ask the Quality Manager before booking.' : 'Check the tablet clock and start the current shift before saving.');
          err.hidden = false; checkSaid = true; return;
        }
      }
      if (detected?.value && (!detected.validity.valid || detected.value > plantMinute())) {
        err.textContent = tr(DETECTION_TIME); err.hidden = false; checkSaid = true; detected.focus(); return;
      }
      const hiddenChoice = form.querySelector('.defects label[hidden] input[name=defect]:checked');
      if (hiddenChoice) {
        err.textContent = T('Your selection ({0}) is hidden. Clear the filter or choose another option before saving.', hiddenChoice.value);
        err.hidden = false; checkSaid = true;
        hiddenChoice.closest('fieldset').querySelector('input[type=search]')?.focus();
        return;
      }
      const shown = readForm(), changed = [...shown.keys()].filter(key => !sameVal(shown.get(key), v[key]));
      for (const key of changed) v[key] = shown.get(key);
      // A choice that other choices depend on (what was rejected, stage, operation, booking point, model, unreadable cavity) changed
      // without its event: its dependent choices are cleared as its own event clears them, the form is drawn again from what was on
      // screen, and nothing is sent. The person checks the form and presses Save again
      // PT and FI choices depend on the casting date, including edits made without an input event.
      if (((kind === 'Rejection' && (traceRequired() || ['PT', 'FI'].includes(station.stage))) || (kind === 'Rework' && makerFlow())) && changed.includes('castingDate')) {
        v.castingShift = null;
        draw();
        err.textContent = tr(FORM_MOVED); err.hidden = false; err.scrollIntoView({ block: 'center' });
        return;
      }
      const parents = changed.filter(key => DEPENDS[key]);
      if (parents.length) {
        for (const key of parents) for (const c of DEPENDS[key]) v[c] = null;
        wasZero = v.produced === 0; draw();
        err.textContent = tr(FORM_MOVED); err.hidden = false; err.scrollIntoView({ block: 'center' });
        return;
      }
      // a count changed between 0 and made parts redraws the form, as on input; every other value was read above, so none is lost
      if (changed.includes('produced') && (v.produced === 0) !== wasZero) { wasZero = v.produced === 0; draw(); }
      if (opts.recovered && v.modelId != null) {
        const model = S.models.find(m=>m.id===v.modelId && m.isActive);
        if (!model || (v.dieId != null && !model.dies.some(d=>d.id===v.dieId && d.isActive))) {
          showEntryError('Some draft choices are no longer available. Check the entry and choose again.');
          return;
        }
      }
      if(pending131!==null && pending131===revision131){showEntryError('Checking the machine reading. Please wait.');return;}
      if(signal131?.conflict && !allowed(v.machineId,v.modelId,v.dieId)){
        showEntryError('This choice needs an updated allocation. Ask the Section Incharge.');return;
      }
      if(signal131 && navigator.onLine && !S.offline && (suggested131||kind==='Production')){
        const prev=signal131, rev=revision131, snapshot=JSON.stringify(v);
        busy=true; submit.disabled=true;
        let fresh,reply;
        try{reply=await readSignal(prev.machineId);fresh=reply?.signal;}catch{fresh=null;}
        finally{busy=false;submit.disabled=false;}
        if(!live()||who!==S.session||seen!==S.visit)return;
        if(snapshot!==JSON.stringify(v)||rev!==revision131){showEntryError(FORM_MOVED);return;}
        if(changedRun(prev,fresh)){
          signal131=suggested131=null;status131='Run changed or unavailable. Check the machine and wheel again.';
          v.modelId=v.dieId=null;if(used131 && v.produced===prev.actual)v.produced=null;used131=false;
          draw();showEntryError(status131);return;
        }
        if(kind==='Production'&&fresh.modelId===v.modelId&&(!isGdc||fresh.dieId===v.dieId)&&
          (reply.countRecorded||countForSignal(fresh,k))){
          signal131.countRecorded=true;paint131();showEntryError('Count already recorded.');return;
        }
        // Refresh only identical observations. A moving counter keeps the value the maker used.
        if(fresh.actual===prev.actual && reply.proof)signal131={...prev,at:fresh.at,proof:reply.proof};
      }
      const payload = legacyNote ? {...p0, remarks: (v.remarks || '').trim() || null} : clean(kind, v);
      if(assist && payload.machineId && (signal131||method131==='qr')){
        const sig=signal131, hint=sig?{modelId:sig.modelId,dieId:sig.dieId}:null;
        payload.selectionTrace={...(sig?.origin?{origin:sig.origin,physicalTool:sig.physicalTool??null,mappingRevision:sig.mappingRevision,runRef:sig.run}:{}),proof:sig?.proof??null,method:method131,machine:payload.machineId,suggestedModel:hint?.modelId??null,
          suggestedDie:hint?.dieId??null,source:sig?.source??null,observed:sig?.at??null,counter:sig?.actual??null,
          usedCount:!!(used131&&sig&&payload.produced===sig.actual),changed:!!(sig?.conflict||(hint&&hint.modelId!==payload.modelId)||
          (hint?.dieId&&hint.dieId!==payload.dieId)||(used131&&sig&&sig.actual!==payload.produced))};
      }
      if(payload.selectionTrace?.changed && !payload.remarks){
        showEntryError('Explain the changed suggestion in Remarks.');return;
      }
      if (!isGdc && !legacyNote) delete payload.castingCell;
      if (confirmedRules() && kind==='Production') {
        if (station.stage==='MC' && (!before0 || before0.grossMachining)) payload.grossMachining=true;
      }
      if (!legacyNote && detected && autoDetect() && detected.value) {
        if (detectionBase?.deviceCapturedAt && !fromHold) {
          payload.deviceCapturedAt = detectionBase.deviceCapturedAt;
          payload.detectionSource = detectionBase.detectionSource;
          payload.detectionShift = detectionBase.detectionShift;
        } else if (!detectionBase || fromHold) {
          payload.deviceCapturedAt = visitPreview() && !fromHold ? new Date(detected.value+':00+05:30').toISOString() : captured.toISOString();
          payload.detectionShift = k.shift;
          payload.detectionSource = fromHold ? 'hold' : visitPreview() ? 'practice' : 'tablet';
        }
      }
      // R56 (Astra R55 M1): a correction keeps the machine a PT/FI reject was booked against (one-level review allows it)
      // R83 follow-up (Fable L5/L9): a correction, rebook or amendment is checked against the record it changes, as the server does
      // R84 (Astra R83 follow-up M2): a new entry that needs a machine cannot be saved when no machine is in service this shift
      const needsMachineNow = kind === 'Production' || kind === 'LeakTest' || (kind === 'Rejection' && !noMachineStage(station.stage));
      const msg = legacyNote || opts.amend && opts.amend.reverse ? null : noneInService && needsMachineNow && !opts.correct && !opts.amend ? NO_MACHINES_IN_SERVICE : check(kind, payload, station, machines, !!(opts.correct && p0.machineId), before0, k, !!opts.rebook, allocation);
      if (!msg && kind === 'Production' && !before0 && ((!confirmedRules() && payload.produced === 0) || payload.noRejectsConfirmed) &&
          S.ctx.openShift && S.ctx.registerRole === 'Operator' && myItems().some(x =>
            !x.other && !x.bad && x.kind === 'Rejection' && x.payload.category !== 'Setting' &&
            x.station === station.code && x.payload.machineId === payload.machineId &&
            (x.src === 'server' ? x.v.submission.status !== 'Voided' : !x.o.held && x.o.state !== 'refused'))) {
        showEntryError('Rejects are already listed for this machine. Check the count and clear the no rejects box.'); return;
      }
      if (!msg && visitPreview() && kind === 'Production' && !opts.correct && !opts.amend &&
          myItems().some(x => !x.other && !x.bad && x.kind === kind && x.payload.machineId === payload.machineId &&
            (!payload.produced || !x.payload.produced || (x.payload.modelId === payload.modelId &&
              (x.payload.dieId ?? null) === (payload.dieId ?? null))))) {
        err.textContent = tr('Count already recorded. Correct the existing count.');
        err.hidden = false; checkSaid = true; err.scrollIntoView({block:'center'}); return;
      }
      const reasonMissing = opts.amend && !(v._reason || '').trim();
      if (msg || reasonMissing) { showEntryError(msg || 'Give the reason.'); return; }
      if(kind==='Production'&&signal131&&payload.produced>0){
        const period=countPeriod(k);
        countNote.textContent=period.note;
        if(!period.ended){
          const snapshot=JSON.stringify(v);
          busy=true;submit.disabled=true;
          let accepted;
          try{
            const original=signal131,rev=revision131;
            accepted=await ask({title:period.ended===undefined?T('Save {0} wheels?',fmtN(payload.produced)):T('Save {0} wheels before shift end?',fmtN(payload.produced)),
              body:[el('p',{},raw(period.note))],okText:'Save'});
            if(accepted && live() && who===S.session && seen===S.visit){
              const latest=await readSignal(original.machineId).catch(()=>null);
              if(!live()||who!==S.session||seen!==S.visit)return;
              if(rev!==revision131||snapshot!==JSON.stringify(v)){showEntryError(FORM_MOVED);return;}
              if(latest?.countRecorded||countForSignal(original,k)){
                original.countRecorded=true;paint131();showEntryError('Count already recorded.');return;
              }
              const sample=clockSamples.get(S.ctx);
              const age=sample?sample.ms+performance.now()-sample.tick-Date.parse(original.at):NaN;
              if(latest?.state!=='current'||changedRun(original,latest.signal)||!Number.isFinite(age)||age>300000){
                showEntryError('Reading expired or unavailable. Check the machine and try again.');return;
              }
            }
          }finally{busy=false;submit.disabled=false;}
          if(!accepted||!live()||who!==S.session||seen!==S.visit)return;
          if(snapshot!==JSON.stringify(v)){showEntryError(FORM_MOVED);return;}
        }
      }
      // R128: the line about a wrong clock can make the remarks too long: said here, not by a second refusal
      if (opts.replaceLocal && (v.remarks || '').length > 500) { showEntryError('Keep the remarks to 500 characters.'); return; }
      // R128: another tab may have sent a request for this booking since the form was opened
      if (opts.amend && amList(S.session.userId).some(x => x.id !== formId && x.body.amendsSubmissionId === opts.amend.target.submissionId)) { showEntryError(AM_OTHER); return; }
      if (canDraft) {
        busy=true; submit.disabled=true;
        const written=await updateDraft(false,true);
        // Ordinary Save belongs to the original operator even if Cancel closed the form.
        if (S.session!==who || S.visit!==seen) return;
        if (!written && (draftFailure===START_WAIT || draftFailure===HOLD_WAIT || draftFailure===HANDED_OVER || opts.recovered || draftFailure===DRAFT_CONFLICT || draftFailure===SHIFT_ENDED)) {
          busy=false; submit.disabled=false;
          if (live()) showEntryError(draftFailure); else toast(draftFailure);
          return;
        }
      }
      busy = true; submit.disabled = true;
      try {
        if (opts.amend) {
          const t = opts.amend.target;
          await amSend({ id: formId, at: pressedAt, body: { submissionId: formId, kind: t.kind, stationCode: t.stationCode, productionDate: t.productionDate, shiftCode: t.shiftCode, payload: opts.amend.reverse ? { ...opts.amend.payload, selectionTrace:null } : payload, amendsSubmissionId: t.submissionId, isReversal: !!opts.amend.reverse, reason: v._reason.trim(), app: APP_N } });
          toast(opts.amend.reverse ? 'Reversal submitted. The plant QM approves it.' : 'Amendment submitted. The plant QM approves it.');
          if (live()) go('posted');   // R123: a form left while the request ran does not move the person to another screen
        } else if (opts.rebook) {
          const rb = opts.rebook;
          await sendRebook(rb.s, { id: rb.id, expectedVersion: rb.expectedVersion, body: { stationCode: station.code, productionDate: k.date, shiftCode: k.shift, payload, note: (v._note || '').trim() || null }, at: new Date().toISOString() },
            m => { err.textContent = tr(m); err.hidden = false; err.scrollIntoView({ block: 'center' }); busy = false; submit.disabled = false; },
            () => form.isConnected,   // R58 (Astra R57 M2): a late answer never replaces the screen the person moved to
            live);                    // Astra R82 (twelfth review) M1: Cancel during a wait sends nothing
          return;
        } else if (opts.correct) {
          const sess0 = S.session;
          // Astra R82 (tenth review) M1: checked again just before sending: no correction of an entry this tablet holds as ambiguous.
          // Astra R82 (eleventh review) M2: a failed read sends nothing either; the form and its values stay, to try again
          const st = await ambiguityNow(opts.correct.submissionId);
          // Astra R82 (twelfth review) M1: Cancel pressed (or the form left) while the read was running: nothing is sent
          if (!live()) return;
          if (st !== 'clear') {
            if (S.session !== sess0) return;
            err.textContent = tr(st === 'ambiguous' ? AMBIGUOUS_HISTORY : CANNOT_CHECK); err.hidden = false; err.scrollIntoView({ block: 'center' }); busy = false; submit.disabled = false; return;
          }
          const fixed = await call(`/api/register/submissions/${opts.correct.submissionId}/versions`, { method: 'POST', body: { expectedVersion: opts.correct.currentVersion, payload, note: (v._note || '').trim() || null } });
          if (S.session !== sess0) return;
          // R56 (Astra R55 L1): with two-level review an ordinary booking goes back to the verifier, not to approval.
          // R61 (Astra R60 H3): the server says where it waits; a month-end correction by the HOD waits for ANOTHER HOD
          if (lastSavedId(opts.correct.submissionId)) S.savedInfo = null;
          const waits = fixed && fixed.awaiting;
          toast(waits === 'another_hod' ? 'Corrected. Another HOD approves or returns it now.' : waits === 'verification' || (!waits && twoLevel() && !opts.correct.amendsSubmissionId) ? 'Correction sent for verification.' : 'Correction sent for approval.');
          if (!form.isConnected) return;   // R58 (Astra R57 M2): the person has left this form: the answer does not move their screen
          if (S.ctx.registerRole === 'Operator') await operatorHome(); else go('returned');
        } else {
          // H5/H6: a refused entry is replaced by the corrected one in one tablet transaction, keeping its station, day and shift
          // B9 (Astra H4): the person, owner and visit are taken BEFORE the save; if they changed while it ran, the entry stays saved
          // for its person, and nothing of it (toast, send, list, screen) touches the next person's screen
          const sess = S.session, v = S.visit, own = owner(), same = () => S.session === sess && S.visit === v;
          const r0 = opts.replaceLocal;
          try {
            await saveEntry({ id: formId, draftId: canDraft ? draftId : null, draftRevision:revision && JSON.parse(revision).rev, kind, stationCode: r0 ? r0.stationCode : station.code, productionDate: k.date, shiftCode: k.shift, payload, visit: r0 ? r0.visit : visit0, stintCheck: !r0 }, r0);
          } catch (x) {
            if (!same()) return;
            // Astra R82 (thirteenth review) M1: a failure that shows nothing was recorded carries what was not saved (`notSaved`), so a
            // person who has left the form is told to enter it again (never "your values are still here").
            // Astra R82 (fourteenth review) M1, M2, L1: with the station, day, shift and stint it was opened for, whether it was a
            // correction, and the time Save was pressed. A correction whose entry changed or is gone (stale: the tablet's replace
            // found no refused entry of that revision, so nothing was written) says so: the person checks their entries first
            const lost = why => ({ why, fix: !!r0, kind, payload, stationCode: r0 ? r0.stationCode : station.code, shopId: r0?.shopId ?? station.shopId ?? null,
              productionDate: k.date, shiftCode: k.shift, stint: r0 ? r0.visit ?? null : visit0 ?? null, at: pressedAt });
            if (x?.consumed) {
              // A different tab may have consumed another revision while this
              // form was saving. Resume compares its receipt before cleanup.
              if (live()) { cancelled = true; renderShift(); toast(DRAFT_USED); }
              return;
            }
            if (x && x.stale) { x.notSaved = lost('changed'); throw x; }
            if (x && x.closing) { x.notSaved = lost('shift'); throw x; }
            // R53 (Fable UI/UX F14): a page a newer version has taken over can never save: one instruction, note the values and reload
            if (Outbox.isOutdated && Outbox.isOutdated()) {
              const e = new Error(r0 ? 'Not saved: a newer version of the register was opened on this tablet, so this page cannot save. Note your values, reload the register, find the original entry and correct it again. If you cannot find it, ask the Quality Manager.'
                : 'Not saved: a newer version of the register was opened on this tablet, so this page cannot save. Write your values on the paper slip, reload this page, then enter them again.');
              e.storage = true; e.notSaved = lost('outdated'); throw e;
            }
            const e = new Error('Not saved: this tablet could not store the entry, so it is NOT recorded. Your values are still here. Try Save again; if it fails again, write it on the paper slip and tell the Quality Manager.');
            e.storage = true; e.notSaved = lost('storage'); throw e;
          }
          // The write committed for the original owner. Only touch the key
          // captured when that form opened, even if another user signed in.
          const draftRemoved = await updateDraft(true);
          if (!same()) return;
          if (!draftRemoved) toast('Draft storage unavailable.');
          if (canDraft && visitPreview()) try { localStorage.setItem('practice.used.'+draftId,'1'); } catch {}
          rememberEntry(k, kind, station, payload, pressedAt, formId);
          if(guided && S.savedInfo)S.savedInfo.guided=true;
          if (payload.defect) {
            const key=recentKey(station.code,kind,payload.category || payload.reworkOperation);
            try { localStorage.setItem(key,JSON.stringify([...new Set([payload.defect,...recentDefects(key)])].slice(0,6))); } catch { /* optional shortcut */ }
          }
          if(!guided || !next)toast('Saved on this tablet. Sending…');
          flush();
          // B8 (Astra H3): the list is read for this person and kept only while they are still on screen
          const list = await Outbox.forOwner(own).catch(() => null);
          if (!same()) return;
          if (list) S.outbox = list;
          // R82 Fable check (twelfth review, finding 3): Save was pressed first, so the entry is saved and sent; when Cancel was pressed
          // (or the form left) while it was being saved, the screen the person moved to stays (no next form opened over it)
          if (!live()) return;
          if (next && S.ctx.openShift && stationOf(station.code) && (!guided || (S.ctx.openShift.id===visit0 &&
              JSON.stringify(shiftKey())===JSON.stringify(k) && !endedHere(visit0)))) {
            renderForm({ kind, guided, initial:guided?carryForward():undefined, station: stationOf(station.code), saved: describe(kind,payload).title, savedDetail: savedDetails(kind,payload,true) }); return; }
          renderShift();
          if (document.activeElement === document.body) document.getElementById('new-' + kind)?.focus({ preventScroll: true });   // R129: the next booking is one key away
          return;
        }
      } catch (e) {
        const m = opts.amend && e.code === ID_REUSED ? (opts.amend.reverse ? 'This reversal was NOT saved: the register already holds another request under its number (an earlier press may have been stored). Your reason is kept on this tablet under Posted. Press Cancel and compare the two there.'
          : 'This amendment was NOT saved: the register already holds another request under its number (an earlier press may have been stored). Your values and reason are kept on this tablet under Posted. Press Cancel and compare the two there.')
          : opts.amend && e.network ? 'No answer from the register: this request may or may not have been recorded. It is kept on this tablet. Press the button again to send the same request, or check it under Posted.'
          : e.network && opts.correct ? 'No answer from the server. The correction may have been saved. Refresh and check this entry before sending it again.' : e.message;
        // R82 Fable check (twelfth review, finding 3): a failure after the person left the form is said where they are now
        // Astra R82 (thirteenth review) M1: the form is gone, so a failure that shows nothing was recorded says so and asks for the entry
        // again, on the screen and in a note that stays on the shift and Start screens until the person says it was entered again
        if (!live()) {
          if (e.notSaved && canDraft) updateDraft(true);
          if (S.session !== who || S.visit !== seen || !m || e.late || e.moved) return;
          if (e.notSaved) { keepNotSaved(e.notSaved); toast(notSavedText(e.notSaved)); } else toast(m);
          // Astra R82 (fourteenth review) M2: the entry changed or went (another tab): the entries on screen are read again, so the
          // person checks what the tablet holds now, not the list as it was
          if (e.notSaved && e.notSaved.why === 'changed') Outbox.forOwner(owner()).then(l => { if (S.session === who && S.visit === seen) { S.outbox = l; if (S.view === 'shift') renderShift(); } }).catch(() => { });
          return;
        }
        err.textContent = tr(m); err.hidden = false; err.scrollIntoView({ block: 'center' });
        if (opts.amend && e.code === ID_REUSED) return;   // R128: this number can never take it: Submit stays off
        if (e.stale) return;   // B8 (Astra H2): this form's entry was corrected already: Save stays off, Cancel shows the entries
      }
      busy = false; submit.disabled = false;
    });
    const snapshot = () => JSON.stringify([...new FormData(form)]);
    if (opts.recovered || opts.repeated && p0.castingCell) {
      if (opts.recovered) fields.before(el('p',{class:'note warn',text:'Recovered draft. Check every field before saving.'}));
      const restored = readForm();
      let stale = false;
      for (const key of ['machineId','modelId','dieId','defect','reworkOperation','category','castingShift','castingCell']) {
        const old = opts.initial[key];
        if (old != null && old !== '' && !sameVal(restored.get(key), old)) {
          stale = true;
          v[key] = null;
          if (key === 'modelId') v.dieId = null;
        }
      }
      if (stale) {
        draw();
        fields.before(el('p',{class:'note warn',role:'alert',text:'Some draft choices are no longer available. Check the entry and choose again.'}));
      }
    }
    const initial = snapshot();
    const draftChanged = () => live() && (opts.recovered || opts.repeated || snapshot() !== initial);
    const canDraft = !rl && !before0 && S.ctx.registerRole === 'Operator' && os;
    // Acquire the same Web Lock before a second tab can resume this form's first autosave.
    // Outbox.save also consumes the receipt atomically on browsers without Web Locks.
    if (canDraft && !opts.recovered && navigator.locks?.request) {
      navigator.locks.request('register-draft:'+owner()+':'+draftId, () => waitForDraftExit(form))
        .catch(() => { if (live()) toast('Draft storage unavailable.'); });
    }
    const recoveryPrefix = canDraft ? draftPrefix(k) : '';
    const storageKey = recoveryPrefix+draftId;
    let draftFailure, revision=opts.draftRevision ?? null;
    const draftOwner=owner();
    // A settlement can be observed before or after the pending refusal
    // resolves. Keep both the inline warning and toast on the final state.
    let draftEnded=false;
    if (canDraft) form.attendanceEnded=id=>{
      if (id!==visit0 || !live()) return;
      draftEnded=true;
      if (draftFailure===DRAFT_WAIT) draftFailure=SHIFT_ENDED;
      if (!err.hidden && err.textContent===tr(DRAFT_WAIT)) err.textContent=tr(SHIFT_ENDED);
    };
    function currentDraftFailure() {
      if (draftFailure===DRAFT_WAIT && draftEnded) return SHIFT_ENDED;
      return draftFailure;
    }
    let queued=Promise.resolve();
    function updateDraft(remove, saving=false) {
      if (!canDraft) return true;
      const next=remove ? null : JSON.stringify({kind,...(guided?{guided:true}:{}),rev:Outbox.newId(),
        payload:clean(kind,{...v,...Object.fromEntries(readForm())}),at:new Date().toISOString()});
      const change=(mark,state,closed)=>{
        if (state?.hold) { draftFailure=HOLD_WAIT; return false; }
        if (state?.done && !remove) { draftFailure=DRAFT_CONFLICT; return false; }
        draftFailure='Draft storage unavailable.';
        const stored=localStorage.getItem(storageKey);
        // A new form can still save through the outbox if browser storage was
        // cleared. A recovered revision never has permission to recreate it.
        if (stored!==revision && !(saving && !opts.recovered && stored===null)) {
          draftFailure=DRAFT_CONFLICT;
          return remove; // Leave this form without deleting anyone else's update.
        }
        if (remove) localStorage.removeItem(storageKey);
        else {
          if (closed || draftEnded || endedHere(visit0)) {
            draftEnded=true;
            draftFailure=saving && (closed || localStorage.getItem(endedKey(visit0))==='closed') ? HANDED_OVER : SHIFT_ENDED;
            return false;
          }
          if (mark && (!mark.visit || mark.visit===visit0)) {draftFailure=DRAFT_WAIT;return false;}
          const transition=moving(recoveryPrefix);
          if (transition) {draftFailure=transition==='start' ? START_WAIT : DRAFT_WAIT;return false;}
          localStorage.setItem(storageKey,next);
        }
        revision=next;
        return true;
      };
      if (!visitPreview()) {
        queued=queued.then(()=>Outbox.guardDraft(draftOwner,change,draftId,remove ? null : visit0))
          .catch(()=>{draftFailure='Draft storage unavailable.';return false;});
        return queued;
      }
      if (hasLocks) {
        try {return change();} catch {return false;}
      }
      queued=queued.then(()=>serialDraft(change)).catch(()=>{draftFailure='Draft storage unavailable.';return false;});
      return queued;
    }
    if (canDraft) {
      let lastWarning;
      const autosave = async () => {
        if (busy || !live()) return;
        if (await updateDraft(!draftChanged())) lastWarning=null;
        else if (live() && lastWarning!==currentDraftFailure()) { lastWarning=currentDraftFailure(); toast(lastWarning); }
      };
      form.addEventListener('input',autosave);
      // Text edits are already captured on input. A second write on blur can
      // raise a warning under the pointer between Save's down and up events.
      form.addEventListener('change',e=>{
        if (!e.target.matches('textarea,input[type=text],input:not([type]),input[type=number]')) autosave();
      });
    }
    form.leaveDraft = async () => !draftChanged() || (!!await discardDraft() && live() && updateDraft(true));
    const op = S.ctx.registerRole === 'Operator';
    const place = () => issueContext({ ...k, station: station.code }, Number(form.elements.machineId?.value),
      opts.correct?.submissionId || opts.rebook?.s.submissionId || rl?.id);
    const bar = support({ back, home: op && S.ctx.openShift ? back : null, place: op ? place : null, kind, count: op, guard: canDraft ? {
      id:draftId, owner:owner(), revision:()=>revision && JSON.parse(revision).rev, ready:()=>live() && !busy && updateDraft(false),
      finish:(body,ok)=>{
        if (!live()) return;
        cancelled=true;
        if (ok) {
          updateDraft(true);
          if (visitPreview()) try { localStorage.setItem('practice.used.'+draftId,'1'); } catch {}
          heldScreen(body,station);
        } else { renderShift(); toast(deskFailure); }
      }
    } : null });
    if (canDraft) bar.append(tool('Keep draft',async ()=>{
      if (busy || !live()) return;
      if (!await updateDraft(false)) {
        if (live()) { const warning=currentDraftFailure(); showEntryError(warning); toast(warning); }
        return;
      }
      if (!live()) return;
      renderShift(); toast('Draft kept on this device. Resume it in the same shift.');
    }));
    const duplicate = el('p', { class: 'note warn', hidden: true, role: 'status', id: 'repeatWarning',
      text: 'This matches a recent entry. Check that it is a separate operation or wheel before saving.' });
    err.before(duplicate);
    const prior=canDraft ? myItems().filter(x=>!x.bad && !x.other && x.kind===kind && x.station===k.station &&
      (x.src==='tablet' || !['Returned','Voided'].includes(x.v.submission.status))) : [];
    function warnRepeat() {
      const last = S.savedInfo;
      if (!op || rl || before0 || !canDraft) { duplicate.hidden = true; return; }
      const shown = Object.fromEntries(readForm());
      const fingerprint=p=>{
        const x=clean(kind,p); delete x.detectedLocal; delete x.remarks; return canon(x);
      };
      const signature=fingerprint({...v,...shown});
      const matches=(p,at)=>{
        const when=timeOf(at);
        return when && Math.abs(Date.now()-when.ms)<=120000 && signature===fingerprint(p);
      };
      duplicate.hidden=!(last && last.visit===S.visit && last.kind===kind &&
        last.key===JSON.stringify(k) && matches(last.payload,last.at)) &&
        !prior.some(x=>matches(x.payload,x.at));
    }
    form.addEventListener('input', warnRepeat);
    form.addEventListener('change', warnRepeat);
    $('app').replaceChildren(bar, form);
    if(canDraft)form.querySelector('h2').after(shiftHealth(k));
    if (op) renderOutboxCount();
    if(opts.confirmedTag && canDraft && !opts.recovered){
      const r=opts.confirmedTag;
      const tag=fields.querySelector('[name=holdTag]');
      if(tag){
        tag.value=r.ref;tag.dispatchEvent(new Event('input',{bubbles:true}));
        form.prepend(el('p',{class:'note warn'},raw([r.ref,modelLabel(r.modelId),r.cavity].join(' · ')),
          el('br'),tr('Check for an existing booking before using this confirmed tag.')));
      }
    }
    if((assist || opts.confirmedTag) && opts.quickMachine && !opts.recovered){
      const radio=fields.querySelector('[name=machineId][value="'+opts.quickMachine+'"]');
      if(radio&&!radio.disabled){scanned131=!!opts.qr;try{radio.click();}finally{scanned131=false;}}
      else toast('Machine unavailable for this shift or cell.');
    }
    if(assist && opts.repeated && v.machineId && S.ctx.andonPreview && !S.offline) {
      select131(v.machineId);method131='repeat';
    }
    // A guided form shares the live form's validation, queue, draft and attendance.
    // These are the only values allowed to cross a successful booking boundary.
    function carryForward() {
      const keep = kind === 'Rework' ? ['bookingPoint','reworkStage','reworkOperation'] : ['category'];
      if (isGdc) keep.push('castingCell');
      if (isGdc || station.stage === 'MC') keep.push('machineId');
      return Object.fromEntries(keep.filter(key=>v[key]!=null).map(key=>[key,v[key]]));
    }

    function installSteps() {
      const panel=el('div',{class:'steps137'}), nav=el('div',{class:'trail137'});
      const heading=el('h3',{tabIndex:-1}), body=el('div');
      panel.append(nav,heading,body);
      fields.before(panel);
      form.classList.add('guided137');
      if($('toast').classList.contains('delivery138'))$('toast').hidden=true;
      const menu=submit.parentElement;
      const names={
        castingCell:'Casting cell', machineId:'Machine', category:'What was rejected',
        bookingPoint:'Booking point',reworkOperation:'Rework operation',
        defect:kind==='Rework'?'Cause':'Defect',modelId:'Model',dieId:'Die (cavity) that cast the wheel',
        castingDate:'Casting date of the wheel',review:'Check this entry'
      };
      const input=name=>fields.querySelector('[name="'+name+'"]');
      const choices=name=>[...fields.querySelectorAll('[name="'+name+'"]')];
      const steps=()=>{
        const a=[];
        if(isGdc)a.push('castingCell');
        if(isGdc||station.stage==='MC')a.push('machineId');
        if(kind==='Rejection'){
          if(catsAt(station.stage).length>1)a.push('category');
          if(!['WarmUp','Setting'].includes(v.category))a.push('defect');
        }else{
          if(input('bookingPoint'))a.push('bookingPoint');
          a.push('reworkOperation','defect');
        }
        return [...a,'modelId','dieId','castingDate','review'];
      };
      const chosen=name=>{
        if(name==='castingDate')return v.castingDate && v.castingShift && input('castingDate')?.value===v.castingDate &&
          choices('castingShift').some(r=>r.checked&&r.value===v.castingShift)&&v.castingDate>=addDays(k.date,-366)&&v.castingDate<=k.date&&
          (v.castingDate!==k.date||S.cal.shifts.findIndex(x=>x.shiftCode===v.castingShift)<=S.cal.shifts.findIndex(x=>x.shiftCode===k.shift));
        if(name==='review')return false;
        return !!v[name] && choices(name).some(r=>!r.disabled && r.value===String(v[name]) &&
          (r.tagName==='SELECT'||r.checked));
      };
      let displayed,current,month,query='',page=0;
      function move(name){
        if(!live()||busy)return;
        page=0;query='';month=null;current=name;paint();
        heading.focus({preventScroll:true});panel.scrollIntoView({block:'nearest'});
      }
      function resetAfter(name) {
        if(name==='modelId')v.dieId=null;
        if(name==='castingCell'||name==='machineId'){
          ++revision131;signal131=suggested131=null;status131='';
        }
        if(name==='category'||name==='reworkOperation'||name==='bookingPoint')v.defect=null;
      }
      function select(name,node){
        if(busy || !live() || current!==name || !fields.contains(node))return;
        const value=node.value, control=input(name);
        if(String(v[name])!==value){
          resetAfter(name);
          if(control.tagName==='SELECT'){
            control.value=value;
            control.dispatchEvent(new Event('change',{bubbles:true}));
          }else node.click();
          draw();
          form.dispatchEvent(new Event('input',{bubbles:true}));
        }
        const list=steps();
        if(name==='castingCell'&&v.machineId&&assist)select131(v.machineId);
        move(list.find(n=>!chosen(n)));
      }
      function dateStep(){
        const pick=day=>{
          if(busy||!live()||current!=='castingDate')return;
          v.castingShift=null;
          const date=input('castingDate');
          date.value=day;date.dispatchEvent(new Event('input',{bubbles:true}));
          paint();
          body.querySelector('.shift138 button')?.focus({preventScroll:true});
        };
        const low=addDays(k.date,-366);
        month=month||(v.castingDate>=low&&v.castingDate<=k.date?v.castingDate:k.date).slice(0,7);
        const first=month+'-01';
        const prev=addDays(first,-1).slice(0,7),after=addDays(first,32).slice(0,7);
        const jump=delta=>{month=delta;paint();heading.focus();};
        const pairs=el('div',{class:'row pairs138'});
        for(const day of [k.date,addDays(k.date,-1)])for(const code of castingShiftsOn(day)){
          if(day===k.date && S.cal.shifts.findIndex(x=>x.shiftCode===code)>S.cal.shifts.findIndex(x=>x.shiftCode===k.shift))continue;
          pairs.append(tool(fmtDate(day)+' · '+T('Shift {0}',code),()=>{
            if(busy||!live()||current!=='castingDate')return;
            pick(day);
            choices('castingShift').find(r=>r.value===code)?.click();move('review');
          }));
        }
        const buttons=el('div',{class:'row quick'});
        for(const day of [k.date,addDays(k.date,-1)])buttons.append(tool(fmtDate(day),()=>pick(day)));
        const cal=el('div',{class:'days137'});
        const locale=I18N.get()==='hi'?'hi-IN':'en-GB';
        for(let i=0;i<7;i++)cal.append(el('span',{},raw(new Date(Date.UTC(2024,0,7+i)).toLocaleDateString(locale,{weekday:'short',timeZone:'UTC'}))));
        for(let d=1;d<=31;d++){
          const day=addDays(first,d-1);if(!day.startsWith(month))break;
          const b=tool(String(d),()=>pick(day));
          if(d===1)b.style.gridColumnStart=String(new Date(first+'T00:00Z').getUTCDay()+1);
          b.disabled=day<low||day>k.date;
          b.setAttribute('aria-label',fmtDate(day));
          b.setAttribute('aria-pressed',String(day===v.castingDate));cal.append(b);
        }
        const backMonth=tool('Previous month',()=>jump(prev)),nextMonth=tool('Next month',()=>jump(after));
        backMonth.dataset.repeatNav='month-';nextMonth.dataset.repeatNav='month+';
        backMonth.disabled=prev<low.slice(0,7);nextMonth.disabled=after>k.date.slice(0,7);
        const shifts=el('div',{class:'row quick shift138'});
        if(v.castingDate){
          shifts.append(el('strong',{},raw(fmtDate(v.castingDate))));
          for(const r of choices('castingShift')){
            if(v.castingDate===k.date&&S.cal.shifts.findIndex(x=>x.shiftCode===r.value)>S.cal.shifts.findIndex(x=>x.shiftCode===k.shift))continue;
            shifts.append(tool(T('Shift {0}',r.value),()=>{if(!busy&&live()){r.click();move('review');}}));
          }
          if(!shifts.querySelector('button'))shifts.append(el('p',{class:'note warn',text:'No shift is known for this casting date. Check the date or ask the Quality Manager.'}));
        }
        body.append(pairs,buttons,el('div',{class:'row'},backMonth,el('strong',{},raw(new Date(first+'T00:00Z').toLocaleDateString(locale,{month:'long',year:'numeric',timeZone:'UTC'}))),nextMonth),cal,shifts);
      }
      function matrix(name){
        const grid=el('div',{class:'grid137'}), pages=el('div',{class:'row quick'});
        const nodes=input(name)?.tagName==='SELECT'?[...input(name).options].filter(o=>o.value):choices(name);
        const label=n=>{
          const span=n.closest('label')?.querySelector('span');
          return span?[...span.childNodes].map(c=>c.textContent.trim()).filter(Boolean).join(' '):n.textContent.trim()||n.value;
        };
        if(name==='machineId'&&assist)body.append(scan131(cellMachines(),node=>select(name,node)));
        if(name==='modelId'&&v.modelId){
          const pin=nodes.find(n=>!n.disabled&&n.value===String(v.modelId));
          if(pin)body.append(tool('✓ '+label(pin),()=>select(name,pin)));
        }
        if(assist&&(name==='modelId'||name==='dieId')){
          // Reserve the same slot even while the source is silent. Only this
          // non-selecting hint changes when a delayed reply reaches this step.
          const slot=el('div',{class:'suggest140','aria-live':'polite'});
          body.append(slot);
          refreshHint=()=>{
            const id=!signal131?.conflict && (name==='modelId'||v.modelId===suggested131?.modelId)&&suggested131?.[name];
            const hint=id&&nodes.find(n=>n.value===String(id)&&!n.disabled);
            slot.replaceChildren();
            if(hint){
              slot.append(el('span',{},raw(tr('Suggested selection. Check the actual wheel before saving.'))));
              if(name==='modelId'&&id!==v.modelId)slot.append(tool('→ '+label(hint),()=>select(name,hint)));
              else slot.append(el('strong',{},raw(label(hint))));
            }
          };
          refreshHint();
        }
        const size=window.innerWidth<540?8:['modelId','dieId'].includes(name)?Math.max(nodes.length,1):16;
        const list=()=>{
          const eligible=nodes.filter(n=>label(n).toLowerCase().includes(query.toLowerCase()));
          page=Math.min(page,Math.max(0,Math.ceil(eligible.length/size)-1));
          grid.replaceChildren();pages.replaceChildren();
          for(const n of eligible.slice(page*size,(page+1)*size)){
            const selected=n.value===String(v[name]);
            const b=el('button',{type:'button',class:'btn','aria-pressed':String(selected),disabled:n.disabled,
              onclick:()=>select(name,n)},raw((selected?'✓ ':'')+label(n)));
            b.dataset.value=n.value;grid.append(b);
          }
          if(!eligible.length)grid.append(el('p',{class:'note warn',text:'No eligible choices. Check the previous step.'}));
          if(eligible.length>size){
            const prev=tool('Previous page',()=>{page--;list();grid.querySelector('button')?.focus();}),more=tool('Next page',()=>{page++;list();grid.querySelector('button')?.focus();});
            prev.dataset.repeatNav=name+'-';more.dataset.repeatNav=name+'+';
            prev.disabled=!page;more.disabled=(page+1)*size>=eligible.length;
            pages.append(prev,raw((page+1)+' / '+Math.ceil(eligible.length/size)),more);
          }
        };
        if(name==='modelId'||nodes.length>size)body.append(el('input',{type:'search',placeholder:'Type to filter','aria-label':'Type to filter',value:query,oninput:e=>{query=e.target.value;page=0;list();}}));
        body.append(grid,pages);list();
        if(name==='dieId'&&fields.querySelector('#cavityHold')&&kind==='Rejection')
          body.append(tool('Cavity number cannot be read',()=>bar.querySelector('[data-hold-action]')?.click()));
      }
      function paint(){
        if(!live())return;
        const list=steps(), first=list.findIndex(n=>!chosen(n));
        if(!list.includes(current)||list.indexOf(current)>first){current=list[first];query='';page=0;}
        const pos=list.indexOf(current),last=current==="review";panel.dataset.step=current;
        const detected=form.querySelector('#whenFound');
        if(detected)detected.parentElement.hidden=!last;
        nav.replaceChildren();
        if(!last && first===list.length-1)nav.append(tool('Check this entry',()=>move('review')));
        if(pos)nav.append(tool('Previous step',()=>move(list[pos-1])));
        const summary=el('div',{class:'row quick'});
        for(const n of list.slice(0,pos)){
          const value=n==='machineId'?machines.find(m=>m.id===v.machineId)?.code:
            n==='modelId'?modelLabel(v.modelId):n==='dieId'?dieCavity(v.modelId,v.dieId):
            n==='castingDate'?fmtDate(v.castingDate)+' · '+v.castingShift:
            n==='reworkOperation'?opName(v.reworkStage,v[n]):
            n==='category'?catLabel(v.category):v[n];
          const chip=tool(tr(names[n])+' · '+String(value),()=>move(n));
          chip.dataset.choice=n;summary.append(chip);
        }
        nav.append(summary);
        heading.textContent=T('Step {0} of {1}',pos+1,list.length)+' · '+tr(names[current]);
        refreshHint=null;body.replaceChildren();
        for(const child of fields.children)child.hidden=!(child===autoBox || child.id==='formAllocationMissing' ||
          child.id==='formNoMachines'||(last&&(child.id==='oneWheel'||child.querySelector('[name=remarks],[name=holdTag],[name=operations],[name=quantity]'))));
        menu.hidden=!last;
        if(current==='castingDate')dateStep();
        else if(!last)matrix(current);
        if(displayed!==current){displayed=current;newStep(form);}
      }
      guidedRefresh=paint;
      form.addEventListener('submit',e=>{
        if(current!=='review'||!steps().slice(0,-1).every(chosen)||e.submitter!==saveNext && !next){
          e.preventDefault();e.stopImmediatePropagation();move(current);
        }
      },true);
      form.addEventListener('keydown',e=>{if(e.key==='Enter'&&e.target.tagName==='INPUT')e.preventDefault();});
      submit.hidden=true;
      saveNext.classList.add('primary');

      paint();
      if(assist && v.machineId && !opts.recovered)select131(v.machineId);
    }

    if(guided && canDraft)installSteps();
    warnRepeat();
    // Read-only polling. A newer value never replaces the evidence or a typed count.
    if(assist && S.ctx.andonPreview){

      let polling=false;
      const poll=setInterval(async()=>{
        if(!live()){clearInterval(poll);return;}
        const prev=signal131;
        if(countNote.isConnected)countNote.textContent=countPeriod(k).note;
        if(!prev||busy||polling||document.hidden||S.offline||!navigator.onLine)return;
        polling=true;
        try{
          const res=await readSignal(prev.machineId);
          if(!live()||busy||signal131!==prev)return;
          const fresh=res.signal;
          const changed=res.state!=='current'||changedRun(prev,fresh);
          if(!changed&&kind==='Production'&&res.countRecorded&&!prev.countRecorded){
            prev.countRecorded=true;paint131();
          }
          notice.hidden=!changed && fresh.actual===prev.actual;
          notice.textContent=changed?tr('Run changed or unavailable. Check the machine and wheel again.'):
            tr('Latest gross count')+' · '+fmtN(fresh.actual)+' · '+fmtTime(fresh.at)+' · '+tr('Original selection retained');
        }catch{
          if(live()&&signal131===prev){notice.hidden=false;notice.textContent=tr('No reliable dashboard reading. Check the entry manually.');}
        }finally{polling=false;}
      },30000);
    }
    const repeatTimer=setInterval(()=>{if(!live())clearInterval(repeatTimer);else if(!duplicate.hidden)warnRepeat();},10000);
    form.querySelector('h2').setAttribute('tabindex', '-1'); form.querySelector('h2').focus();
  }

  /** The payload as the server expects it: only the fields of this action, numbers as numbers, the stages of the reject. */
  function clean(kind, v) {
    const p = {};
    const put = (k, x) => { if (x !== undefined && x !== null && x !== '') p[k] = x; };
    if (kind==='Production' || (makerFlow() && ['Rejection','Rework'].includes(kind)))
      put('castingCell',v.castingCell);
    put('machineId', v.machineId); put('remarks', (v.remarks || '').trim() || null);
    switch (kind) {
      case 'Production': put('produced', v.produced); if (v.produced !== 0) { put('modelId', v.modelId); put('dieId', v.dieId); if (v.noRejectsConfirmed) p.noRejectsConfirmed = true; } break;
      case 'Rejection':
        put('holdTag',v.holdTag?.trim() || null); put('detectedLocal', v.detectedLocal); put('category', v.category); put('quantity', v.quantity); put('defect', ['Casting', 'MR', 'CRAM'].includes(v.category) ? v.defect : null);
        put('modelId', v.modelId);
        if (dieCats().includes(v.category)) { if (v.cavityUnreadable) p.cavityUnreadable = true; else put('dieId', v.dieId); }
        put('castingDate', v.castingDate); put('castingShift', v.castingShift);
        break;
      case 'Rework':
        put('reworkStage', v.reworkStage); put('reworkOperation', v.reworkOperation); put('defect', v.defect); put('operations', v.operations ?? 1);
        if (isGroup(v.reworkStage)) { put('bookingPoint', v.bookingPoint); put('workLocation', v.workLocation); }
        if (makerFlow()) {
          for (const key of ['modelId','dieId','castingDate','castingShift']) put(key,v[key]);
        } else delete p.machineId;
        break;
      case 'LeakTest': put('wheelId', (v.wheelId || '').trim().toUpperCase()); put('castingDate', v.castingDate); put('leakResult', v.leakResult); break;
      case 'Transfer': put('direction', v.direction); put('fromLocation', v.fromLocation); put('toLocation', v.toLocation); put('quantity', v.quantity); delete p.machineId; break;
      case 'WipCount': put('wipLocation', v.wipLocation); put('wipBoundary', v.wipBoundary); put('countedQuantity', v.countedQuantity); delete p.machineId; break;
    }
    return p;
  }

  /** The same checks the server makes, in the same words, so the operator sees them before saving. */
  function check(kind, p, station, machines, keepMachine, before, k, rebook=false, allocation=S.ctx) {
    const ptFi = kind === 'Rejection' && (station.stage === 'PT' || station.stage === 'FI');
    const noMach = kind === 'Rejection' && noMachineStage(station.stage);
    const needMachine = (kind === 'Production' || kind === 'Rejection' || kind === 'LeakTest') && machines.length > 0 && !noMach;
    // R128 D16: GDC lists the machines of a casting cell, so the empty cell is named first
    if (needMachine && !p.machineId) return makerFlow() && station.stage === 'GDC' && !p.castingCell && ['Rejection', 'Production'].includes(kind) ? 'Choose the casting cell.' : 'Choose the machine.';
    if (noMach && !keepMachine) delete p.machineId;
    // R81 (Astra R80 L1): a casting date given must be a real day, exactly as the date input writes it
    if (p.castingDate && !isoDay(p.castingDate)) return "Enter the wheel's casting date.";
    if (!traceRequired() && ptFi && p.castingDate === k.date && p.castingShift && p.detectedLocal) {
      const start = S.cal.shifts.find(x => x.shiftCode === p.castingShift)?.startTime;
      if (!start || k.date + 'T' + start.slice(0,5) > p.detectedLocal)
        return 'Choose a casting shift that had started by the detection time.';
    }
    if (makerFlow() && station.stage === 'GDC' && ['Rejection','Rework','Production'].includes(kind)) {
      const kept = !rebook && kind !== 'Rework' && before && ['castingCell','machineId','modelId','dieId'].every(key=>(before[key]??null)===(p[key]??null));
      if (!kept && !S.ctx.castingCells?.includes(p.castingCell)) return 'Choose the casting cell.';
      if (p.machineId && machines.some(m=>m.reviewCell) && !machines.some(m=>m.id===p.machineId && m.reviewCell===p.castingCell))
        return 'Check the daily cell, machine, model and cavity combination.';
      if (!kept && previousAllocationExpired(k.date, p.castingCell, allocation)) return 'The previous allocation has expired. Refresh the shift and check the current assignment.';
      if (!kept && (allocation.dailyRequired || allocation.dailyCells?.length) && !(allocation.dailyCells||[]).some(a=>a.day===k.date && a.cell===p.castingCell &&
        a.machineId===p.machineId && ((kind==='Production' && p.produced===0) || (a.modelId===p.modelId && a.dieId===p.dieId))))
        return 'Check the daily cell, machine, model and cavity combination.';
    }
    if (makerFlow() && kind==='Rework') {
      if (['MC','GDC'].includes(station.stage) && !machines.some(m=>m.id===p.machineId) && !(keepMachine && before?.machineId===p.machineId && p.machineId)) return 'Choose the machine.';
      if (!p.castingDate || p.castingDate>k.date || (Date.parse(k.date)-Date.parse(p.castingDate))/86400000>366) return "Enter the wheel's casting date.";
      if (!castingShiftsOn(p.castingDate).includes(p.castingShift) && !(before?.castingDate===p.castingDate && before?.castingShift===p.castingShift && p.castingShift)) return 'Choose the casting shift.';
      if (p.castingDate===k.date && S.cal.shifts.findIndex(x=>x.shiftCode===p.castingShift)>S.cal.shifts.findIndex(x=>x.shiftCode===k.shift)) return 'Check the casting shift against the work shift.';
      if (!p.reworkOperation) return 'Choose the rework operation.';
      if (!p.defect) return 'Choose the phenomenon (what was reworked).';
      if (!modelOf(p.modelId)?.isActive) return 'Choose the model.';
      if (!modelOf(p.modelId).dies.some(d=>d.id===p.dieId && d.isActive)) return 'Choose the die (cavity no.) that cast the wheel.';
    }
    if (traceRequired() && kind === 'Rejection') {
      if (!p.detectedLocal && !before) return DETECTION_TIME;
      if (!noMach && !p.machineId) return 'Choose the machine.';
      const kept = before && before.category === p.category && (before.castingDate || null) === (p.castingDate || null);
      if (!p.castingDate && !kept) return "Enter the wheel's casting date.";
      if (!p.castingShift && !(kept && !before.castingShift)) return 'Choose the casting shift.';
      if (p.castingDate > k.date) return 'The casting date is after the day the reject was found.';
      if (p.castingDate === k.date && p.castingShift && p.detectedLocal) {
        const start = S.cal.shifts.find(x => x.shiftCode === p.castingShift)?.startTime;
        if (!start || k.date + 'T' + start.slice(0,5) > p.detectedLocal)
          return 'Choose a casting shift that had started by the detection time.';
      }
      const historical = before && before.category===p.category && before.modelId===p.modelId && !before.dieId && !p.dieId &&
        (!p.cavityUnreadable || before.cavityUnreadable);
      if ((!p.dieId || p.cavityUnreadable) && !historical) return CAVITY_HOLD;
    }
    if (ptFi && !traceRequired()) { if (twoLevel() && !p.castingDate) return "Enter the wheel's casting date."; if (twoLevel() && !p.castingShift) return 'Choose the casting shift.'; }
    // R82 (Fable check): only PT and FI record the casting day; a correction elsewhere never re-sends one the form cannot show
    // R83 (plant review): at the Machine Shop, MR and CRAM rejects carry the wheel's casting date (never a casting shift)
    if (kind === 'Rejection' && !traceRequired() && !ptFi) { delete p.castingShift; if (!mcCastingDate(station.stage, p.category)) delete p.castingDate; else if (!p.castingDate && !(before && before.category === p.category && !before.castingDate)) return "Enter the wheel's casting date."; }
    if (kind === 'Rejection') {
      p.detectionStage = station.stage;
      p.sourceStage = ['WarmUp', 'Casting', 'CRAM'].includes(p.category) ? 'GDC' : 'MC';
      // R59: the booking point follows from the station's stage and the category (the server checks the same rule)
      const bp = pointFor(station.stage, p.category);
      if (bp) p.bookingPoint = bp.code;
    }
    // R59: the catalogue version this screen's lists came from (a choice retired since is named on Save, never rewritten)
    if ((kind === 'Rejection' || kind === 'Rework') && catVersion(station.code)) p.catalogueVersion = catVersion(station.code);
    switch (kind) {
      case 'Production':
        if (confirmedRules() && station.stage==='GDC' && (!before || before.castingCell || before.machineId!==p.machineId) && !(before?.castingCell && before.machineId===p.machineId && before.castingCell===p.castingCell) && !S.ctx.castingCells?.includes(p.castingCell)) return 'Check the casting cell.';
        if ((traceRequired() || before?.productionStage) && ['PO','PT','FI'].includes(station.stage)) p.productionStage = station.stage;
        if (p.produced === undefined || p.produced === null || !(p.produced >= 0)) return 'Enter the parts made this shift; enter 0 if the machine made none.';
        if (!Number.isInteger(p.produced)) return WHOLE_SAID;   // R81: 1.5 is not a count
        if (p.produced > QTY_MAX) return QTY_MAX_SAID;   // R80: the server's bound, said before Save
        if (p.produced > 0 && !p.modelId) return 'Choose the model.';
        if (p.produced > 0 && station.stage === 'GDC' && !p.dieId) return 'Choose the die that cast the wheels.';
        break;
      case 'Rejection':
        if (!p.category) return 'Choose what was rejected.';
        if (['Casting', 'MR', 'CRAM'].includes(p.category) && !p.defect) return 'Choose the defect.';
        if (!(p.quantity >= 1)) return 'Enter how many parts were rejected (1 or more).';
        if (!Number.isInteger(p.quantity)) return WHOLE_SAID;
        if (p.quantity > QTY_MAX) return QTY_MAX_SAID;
        if (!p.modelId) return 'Choose the model.';
        if (oneWheel() && (p.category !== 'Setting' || confirmedRules()) && p.quantity !== 1 && !(confirmedRules() && before && before.category===p.category && before.quantity===p.quantity)) return 'One punch is one wheel: punch again for each rejected wheel (10 wheels = 10 punches).';
        // R83 follow-up (Fable L9): an older MR record (same category) keeps the missing die it already had, as the server allows
        if (dieCats().includes(p.category) && !p.dieId && !p.cavityUnreadable && !(p.category === 'MR' && before && before.category === 'MR' && !before.dieId)) return 'Choose the die that cast the wheel.';
        // R83 (plant rule): MR and CRAM need the cavity; an unreadable one is never booked (the wheel is kept on HOLD). R83 follow-up
        // (Astra R83 M1): an older record already booked as unreadable keeps that; nothing newly declares it
        if (cavityStrict(p.category) && p.cavityUnreadable && !keptUnreadableOf(before, p.category)) return 'The cavity cannot be read: do not book this wheel. Keep it on HOLD; the Section Incharge must confirm the cavity before it is booked. Nothing was saved.';
        break;
      case 'Rework':
        if (isGroup(p.reworkStage) || (S.catalogue[station.code] || []).some(o => isGroup(o.stage))) {
          if (!p.bookingPoint || !isGroup(p.reworkStage)) return 'Choose the booking point.';
          if (confirmedRules() && p.operations!==1 && !(before?.operations===p.operations && before?.reworkOperation===p.reworkOperation && before?.reworkStage===p.reworkStage)) return 'Book one rework operation at a time.';
        if (!p.reworkOperation) return 'Choose the rework operation.';
          if (!p.defect) return 'Choose the phenomenon (what was reworked).';
        }
        if (!p.reworkOperation) return 'Choose the rework operation.'; if (!(p.operations >= 1)) return 'Enter how many operations were done (1 or more).'; if (!Number.isInteger(p.operations)) return WHOLE_SAID; if (p.operations > QTY_MAX) return QTY_MAX_SAID; break;
      case 'LeakTest': if (!p.wheelId) return 'Enter the wheel number.'; if (!p.castingDate) return "Enter the wheel's casting date."; if (!p.leakResult) return 'Choose Pass or Fail.'; break;
      case 'Transfer': if (!p.fromLocation || !p.toLocation || p.fromLocation === p.toLocation) return 'Choose two different locations.'; if (!(p.quantity >= 1)) return 'Enter the quantity moved (1 or more).'; if (!Number.isInteger(p.quantity)) return WHOLE_SAID; if (p.quantity > QTY_MAX) return QTY_MAX_SAID; break;
      case 'WipCount': if (p.countedQuantity === undefined || !(p.countedQuantity >= 0)) return 'Enter the counted quantity; enter 0 if the area is empty.'; if (!Number.isInteger(p.countedQuantity)) return WHOLE_SAID; if (p.countedQuantity > COUNT_MAX) return COUNT_MAX_SAID; break;
    }
    const opt = kind === 'Rejection' ? (S.catalogue[station.code] || []).find(o => o.category === p.category && o.name === p.defect)
      : kind === 'Rework' ? (S.catalogue[station.code] || []).find(o => o.category === 'ReworkCause' && o.stage === p.reworkStage && o.operation === p.reworkOperation && o.name === p.defect) : null;
    if (opt && opt.requiresRemark && !p.remarks) return 'Say what it was in the remarks ("Others").';
    return null;
  }

  /** R53 (Astra M1): a Close of the stint `stint` is confirmed (done on the server). The stint is retired from this tablet's working
   *  state at once: the shift is read again, and if that read fails (or still shows the same stint) the stint is no longer offered
   *  for punching; "Handover complete" is shown with a retry. Punching is offered again only for an open stint the server confirms.
   *  The screen is drawn only while `onScreen()` (the screen the Close was pressed on is still shown, Astra H2). */
  async function handedOver(stint, onScreen) {
    const v = S.visit, sess = S.session, same = () => S.visit === v && S.session === sess;
    const res = await call('/api/register/context').catch(() => null);
    if (!same()) return;
    applyContext(res);
    if (S.ctx.openShift && stint !== null && stint !== undefined && S.ctx.openShift.id === stint) S.ctx = Object.assign({}, S.ctx, { openShift: null });
    await keepContext(); if (!same()) return;
    if (!onScreen()) return;
    if (!res) { renderHandedOver(stint); return; }
    if (S.ctx.openShift) renderShift(); else renderStart();
  }
  /** R53 (Astra M1): the shift is closed, but the next shift could not be read: nothing of the closed stint can be punched here. */
  function renderHandedOver() {
    S.view = 'handedOver';
    const v = S.visit, sess = S.session, msg = el('p', { class: 'note bad', role: 'alert', hidden: true });
    const retry = el('button', { type: 'button', class: 'btn primary', text: 'Try again', onclick: async () => {
      retry.disabled = true; msg.hidden = true;
      const res = await call('/api/register/context').catch(e => ({ error: e }));
      if (S.visit !== v || S.session !== sess || S.view !== 'handedOver') return;
      retry.disabled = false;
      if (res.error || !applyContext(res)) { msg.textContent = tr(res.error && !res.error.network ? res.error.message : 'The server cannot be reached. Check the network.'); msg.hidden = false; return; }
      await keepContext(); if (S.visit !== v || S.session !== sess) return;
      operatorHome();
    } });
    $('app').replaceChildren(el('section', { class: 'card' }, el('h2', { text: 'Handover complete' }),
      el('p', { class: 'note', role: 'status', text: 'Your shift is closed on the server. The register could not load your next shift yet, so nothing can be punched for the closed shift here.' }),
      msg, el('div', { class: 'row' }, retry)));
    closeBanner();
  }

  /** B11 (Astra H3): a Close of this person whose answer was lost is shown on every operator screen until it is settled: its
   *  number, when it was pressed, and two choices: ask the server about it, or cancel it (the server then refuses it if it arrives
   *  later). Nothing of that shift is saved on this tablet meanwhile. Not shown while a tab is still running it. */
  async function closeBanner() {
    const own = owner(), sess = S.session, v = S.visit, view = S.view, same = () => S.session === sess && S.visit === v && S.view === view;
    let m; try { m = await Outbox.closeMark(own); } catch { return; }
    if (!m || !same() || await closeRunning(own) !== false || !same()) return;
    const msg = el('p', { class: 'note', role: 'status', hidden: true });
    const cancelBtn = el('button', { type: 'button', class: 'btn danger', text: 'Cancel the Close', onclick: async () => {
      const ok = await ask({ title: 'Cancel this Close?', body: T('Cancel the Close for {0}, {1}, shift {2}? If the server already completed it, the recorded outcome is shown.', closeShop(m), fmtDate(m.productionDate), m.shiftCode), okText: 'Cancel the Close', okClass: 'danger' });
      if (ok) done(await settleClose(own, m, true, sess));
    } });
    const done = async s => {
      if (!same()) return;
      if (s === 'closed' || s === 'cancelled') settleCloseNote(m.token, m.visit);   // R54 (Astra L1)
      if (s === 'closed') {
        toast(closeOutcome(m, true));
        await handedOver(m.visit ?? null, () => same() && box.isConnected); return;
      }
      if (s === 'cancelled') { toast(closeOutcome(m, false)); box.remove(); releaseGuards(); if (S.view === 'handover') renderOperatorHandover(); return; }
      msg.hidden = false;
      // B13 (Astra M2): the server's answer is known but the tablet could not record it: both are said, the Close keeps its number.
      // R53 (Fable UI/UX F09): the outcome is known, so "Cancel the Close" is no longer offered; "Check the Close" records it
      if (s === 'closed-unrecorded' || s === 'cancelled-unrecorded') {
        msg.textContent = closeOutcome(m, s === 'closed-unrecorded') + ' ' + recordCloseHint();
        cancelBtn.hidden = true;
        return;
      }
      msg.textContent = tr(s === 'unknown' ? 'The server has not received that Close yet. It may still arrive: check again in a moment, or cancel it.'
        : s === 'invalid' ? 'The server\'s answer was about another Close, so nothing was settled. Check again; if this stays, show this screen to the Quality Manager.'
        : 'The server cannot be reached. Try again when the network works.');
    };
    const box = el('section', { class: 'card', id: 'closePending', 'aria-labelledby': 'closePendingTitle' },
      el('h2', { id: 'closePendingTitle', text: 'Close my shift: no answer yet' }),
      el('p', { class: 'note warn', text: T('Close requested for {0}, {1}, shift {2} at {3}. Check the result before saving another entry.', closeShop(m), fmtDate(m.productionDate), m.shiftCode, fmtTime(m.at)) }),
      idView('Close number:', m.token), msg,
      el('div', { class: 'row' },
        el('button', { type: 'button', class: 'btn primary', text: 'Check the Close', onclick: async () => done(await settleClose(own, m, false, sess)) }),
        cancelBtn));
    if (same() && !$('closePending')) { $('app').prepend(box); guardWhilePending(m); }
  }
  /** R53 (Fable UI/UX F09): while a Close has no answer, the other Close and Start buttons say what pressing them does with it:
   *  a Close of the SAME shop, shift and stint sends the same Close again (same number); any other Close or Start first settles
   *  the pending one by its number (B14, Astra H1). Nothing is disabled: the operator can still work at another station. */
  function guardWhilePending(m) {
    for (const b of $('app').querySelectorAll('[data-close-guard]')) {
      if (b.dataset.guarded) continue;
      b.dataset.guarded = '1';
      const same = b.dataset.closeGuard === 'close' && b.dataset.stint && m.visit && String(m.visit) === b.dataset.stint && m.shopId === Number(b.dataset.shop) && m.productionDate === b.dataset.date && m.shiftCode === b.dataset.shift;
      if (same) { b.textContent = tr('Close my shift: send the same Close again'); continue; }
      b.after(el('p', { class: 'hint', 'data-guard-hint': '1', text: b.dataset.closeGuard === 'close'
        ? 'Pressing "Close my shift" first checks the Close above; then press it again for this shift.'
        : 'The Close above has no answer yet: check it or cancel it above. You can still start a shift here.' }));
    }
  }
  function releaseGuards() {
    for (const b of $('app').querySelectorAll('[data-guarded]')) { delete b.dataset.guarded; if (b.dataset.closeGuard === 'close') b.textContent = tr('Close my shift'); }
    for (const n of $('app').querySelectorAll('[data-guard-hint]')) n.remove();
  }

  // ---------------------------------------------------------------- operator handover
  async function renderOperatorHandover(skipFlush = false) {
    S.view = 'handover';
    // B7 (Astra H3): the handover screen belongs to this visit; after a sign-out or another sign-in nothing of it is drawn
    const v = S.visit, sess = S.session, here = () => v === S.visit && S.session === sess && !!sess, owner0 = owner();
    // R53: this drawing gives way once the person has left the card (Back, a form) or the card is drawn again: a late redraw
    // (after a Close's answer, for one) never covers the screen the person moved to
    const draw = S.handoverDraw = (S.handoverDraw || 0) + 1, live = () => here() && S.view === 'handover' && S.handoverDraw === draw;
    if (skipFlush !== true) await flush();
    if (!live()) return;
    // B11 (Astra H4): the Close names the stint shown here, so the shift is read again from the server first (another tab may have
    // started it again); offline, the kept context is used and the server refuses a Close of a stint that has since changed
    const fresh = await call('/api/register/context').catch(() => null);
    if (!here()) return;
    if (applyContext(fresh)) { await keepContext(); if (!live()) return; }
    if (!live()) return;
    if (!S.ctx.openShift) { renderStart(); return; }
    const k = shiftKey(); const station = stationOf(k.station);
    // R123: the station was taken from this person while the shift was open: said, with the start screen, as after a new sign-in
    if (!station) { toast('You are not assigned to this station.'); await operatorHome(); return; }
    const stations = S.ctx.stations;
    let owned;
    try { owned = await Outbox.forOwner(owner0); } catch { owned = null; }
    if (!live()) return;
    if (owned === null) { toast('The tablet could not check its saved entries'); renderShift(); return; }
    // Expired entries from any day remain visible, outside the shift's close gate.
    const left = owned.filter(o => Outbox.belongsToHandover(o, k.date, k.shift, station.shopId, stations));
    const card = el('section', { class: 'card' }, el('h2', { text: 'Hand over / close my shift' }), el('p', { class: 'muted', text: T('{0} · {1} · shift {2}', tr(station.name), fmtDate(k.date), k.shift) }));
    // R52 (Fable UI/UX F01): the outcome of the last Close press stays here, beside the button, until the card is drawn again.
    // R53 (Astra H2): only the note of this visit and this stint
    let h = null;
    try { h = await call(`/api/register/shifts/handover?shopId=${station.shopId}&productionDate=${k.date}&shiftCode=${encodeURIComponent(k.shift)}&unsyncedOnDevice=${left.length}`); }
    catch (e) { if (!live()) return; card.append(el('p', { class: 'note bad', text: e.network ? 'The server cannot be reached, so the shift cannot be closed now. Your entries stay on this tablet.' : e.message })); }
    if (!live()) return;
    // (taken only by the drawing that is shown, so a drawing that gave way never uses up the note)
    const said = takeCloseNote(); if (said) card.insertBefore(said, card.children[2] || null);
    // R53 (Fable UI/UX F13): offline, "Send now" cannot work: it is off and says that the entries go when the network returns
    const expiredItems=owned.filter(expiredOffline);
    if(expiredItems.length) card.append(el('section',{class:'note warn',id:'expired135'},
      el('p',{text:'Expired entries stay here for review. They will not be sent again. Show their numbers to the Quality Manager.'}),
      expiredItems.map(o=>idView('Entry number:',o.id))));
    const rejected = left.filter(o => o.state === 'refused').length;
    const held = left.filter(o => o.held && o.state !== 'refused').length;
    const waiting = left.length - rejected - held;
    if (held) card.append(el('p', { id: 'handoverHeld', class: 'note warn', text: Tn(held, '{0} held entry needs individual review. Return to the shift before closing.', '{0} held entries need individual review. Return to the shift before closing.') }));
    if (rejected) card.append(el('p', { id: 'handoverRefused', class: 'note bad', text: Tn(rejected, '{0} entry was not accepted. Go back to the shift to review it.', '{0} entries were not accepted. Go back to the shift to review them.') }));
    if (waiting) card.append(el('p', { id: 'handoverWaiting', class: 'note bad', text: Tn(waiting, '{0} entry of this shift is still on this tablet. Send it before you close your shift.', '{0} entries of this shift are still on this tablet. Send them before you close your shift.') }),
      el('button', { type: 'button', class: 'btn primary', text: 'Send now', disabled: !S.online, onclick: async () => { backoff = 5000; await flush(); if (onCard()) renderOperatorHandover(); } }),
      S.online ? '' : el('p', { class: 'hint', text: 'They are sent when the network returns.' }));
    if (h) card.append(handoverSummary(h, S.ctx.openShift.machineIds, S.ctx.displayName));
    // Astra R82 (fourteenth review) M1: an entry of this shift that the tablet failed to save is in no queue, so the count above cannot
    // see it. Its warning is shown above, and "Close my shift" stays off until the person says it was entered again or recorded on
    // the paper slip with the Quality Manager informed
    const unsavedNow = () => notSavedOf(k.date, k.shift, station.shopId, stations).length;
    const unsaved = unsavedNow();
    if (unsaved) card.append(el('p', { class: 'note bad', id: 'closeNotSaved', text: Tn(unsaved, '{0} entry of this shift was not saved on this tablet (shown above). Enter it again, or record it on the paper slip and inform the Quality Manager, before you close your shift.', '{0} entries of this shift were not saved on this tablet (shown above). Enter each again, or record it on the paper slip and inform the Quality Manager, before you close your shift.') }));
    const visit0 = S.ctx.openShift ? S.ctx.openShift.id : null;
    // R53 (Astra H2): a Close's answer redraws the screen only while THIS card is still shown; after Back (a form opened, values being
    // typed) the outcome is kept for the next handover card or shift screen of this stint, and said in a toast
    const onCard = () => here() && card.isConnected && S.view === 'handover';
    const say = (msg, kind, mark) => closeSay(msg, kind, visit0, mark && mark.token);
    const BUSY = 'Your shift is already being closed in another tab of this tablet. Wait for it to finish, then check your shift.';
    // B10 (Astra H2): one Close of a person at a time on this tablet: the Close holds a Web Lock while it runs. B11 (Astra H3, H4):
    // the Close has its own number (its mark's token) and names the stint it closes (visit0). Its mark stays until that Close is
    // settled: answered, or asked about by its number. A Close whose answer was lost is sent again under the SAME number (the server
    // answers a repeat without closing twice); without Web Locks, or for another shift, it is asked about, never replaced.
    // B11 (Astra M1): nothing inside the lock waits on a request that a sign-out drops: the close and settle requests carry their
    // owner's token and a time limit, so the lock is always released; the screen is drawn after it, only for the same visit.
    const sameClose = m => m.shopId === station.shopId && m.productionDate === k.date && m.shiftCode === k.shift && !!m.visit && m.visit === visit0;
    async function runClose(locked) {
      const blocked = draftBlock(k,DRAFT_CLOSE);
      if (blocked) return {outcome:'draft',blocked};
      let mark;
      try {
        for (let round = 0; ; round++) {
          mark = await Outbox.beginClose(owner0, k.date, k.shift, undefined, visit0, station.shopId, shopLabel(station.shopId), stations);
          if (!mark.busy) break;
          const m = mark.mark;
          // B14 (Astra H1): the earlier Close is sent again under its number only when it is THIS Close: the same shop, day, shift and
          // stint. Any other (another shop, a stint since started again, a mark kept from before B13 without its shop) is settled by
          // its number with its own stored details; its outcome is shown, and a new Close is offered after it. Its mark stays until
          // that outcome is known
          if (locked && sameClose(m)) { mark = await Outbox.beginClose(owner0, k.date, k.shift, m.token, visit0, station.shopId, shopLabel(station.shopId), stations); break; }
          if (round > 0) return { outcome: 'pending', mark: m };
          const s = await settleClose(owner0, m, false, sess);
          if (s === 'closed-unrecorded' || s === 'cancelled-unrecorded') return { outcome: 'unrecorded', settled: s, mark: m };
          if (s === 'closed' && sameClose(m)) return { outcome: 'already' };
          if (s === 'closed' || s === 'cancelled') return { outcome: 'earlier', settled: s, mark: m };
          if (s === 'invalid') return { outcome: 'invalid', mark: m };
          return { outcome: s === 'unknown' ? 'pending' : 'unavailable', mark: m };
        }
      } catch { return { outcome: 'queue' }; }
      if (mark.pendingHold) return {outcome:'draft',blocked:HOLD_WAIT};
      if (mark.busy) return { outcome: 'busy' };
      if (mark.left) return { outcome: 'left', left: mark.left };
      const resumed = !!mark.resumed, token = mark.token, visit = resumed ? mark.mark.visit : visit0;
      if (resumed && !sameClose(mark.mark)) return { outcome: 'pending', mark: mark.mark };   // never another Close's number
      let r;
      try {
        const gated = await withDraftGate(k,DRAFT_CLOSE,()=>outboxCall('/api/register/shifts/close', sess, { method: 'POST', body: { shopId: station.shopId, productionDate: k.date, shiftCode: k.shift, unsyncedOnDevice: 0, attendanceId: visit, closeId: token, app: APP_N } }, SEND_TIMEOUT_MS));
        if (gated.draftError) {
          if (!resumed) await Outbox.endClose(owner0, token);
          return {outcome:'draft',blocked:gated.draftError};
        }
        r = gated;
      }
      catch (e) {
        // not sent at all (signed out elsewhere first): a new Close's mark goes; one sent before keeps its mark
        if (e && e.ended && !resumed) { await Outbox.endClose(owner0, token).catch(() => { }); return { outcome: 'ended' }; }
        return { outcome: 'unknown', token };   // no answer: the Close may have been done; its mark stays
      }
      // B12 (Astra H3): a 200 removes the mark only with the Close's receipt: this number, this stint, Closed. Any other 200 (an empty
      // body, another number or stint) says nothing about this Close: its mark stays, and it is checked by its number
      if (r.status >= 200 && r.status < 300) {
        const c = r.body && typeof r.body === 'object' ? r.body.close : null;
        // B13 (Astra M1): all six fields: this number, this stint, Closed, and the shop, day and shift this Close asked for
        if (!(c && c.closeId === token && c.attendanceId === visit && c.outcome === 'Closed' && c.shopId === station.shopId && c.productionDate === k.date && c.shiftCode === k.shift)) return { outcome: 'unconfirmed', token };
        // B13 (Astra M2): closed on the server; if the tablet cannot record it, the mark stays and the person is told
        rememberEnd(visit,'closed');
        try { await Outbox.endClose(owner0, token, visit); } catch { return { outcome: 'closedUnrecorded', body: r.body }; }
        return { outcome: 'closed', body: r.body };
      }
      // A proxy error (even a 4xx HTML response) cannot settle a Close.
      const definitive = ['shop_not_assigned', 'attendance_required', 'attendance_mismatch', 'entries_on_tablet',
        'stint_changed', 'close_id_reused', 'close_cancelled', 'app_out_of_date', 'app_not_supported',
        'register_off', 'register_trial_unlisted', 'not_participant'];
      const code = r.body && r.body.code;
      if (r.status === 401) return { outcome: 'refused', r }; // Reauthenticate with the original mark intact.
      if (r.status < 400 || r.status >= 500 || !definitive.includes(code))
        return { outcome: 'unknown', status: r.status, token };
      // B14 (Astra H1): a Close sent before under this number (resumed) that is refused now may still arrive from its first send: it
      // is settled by its number with cancel (the server then refuses it for good, or says it was done), and its mark stays until
      // that outcome is known. A new Close that is refused was never sent before: its mark goes
      if (resumed && !(r.body && r.body.code === 'close_cancelled')) {
        const s = await settleClose(owner0, mark.mark, true, sess);
        if (s === 'closed') return { outcome: 'already' };
        if (s === 'closed-unrecorded' || s === 'cancelled-unrecorded') return { outcome: 'unrecorded', settled: s, mark: mark.mark };
        if (s !== 'cancelled') return { outcome: s === 'invalid' ? 'invalid' : s === 'unknown' ? 'pending' : 'unavailable', mark: mark.mark };
        return { outcome: 'refused', r };
      }
      // a definite refusal: this Close was not done (close_cancelled too); its mark goes
      await Outbox.endClose(owner0, token).catch(() => { });
      return { outcome: 'refused', r };
    }
    const close = el('button', { type: 'button', class: 'btn primary', text: 'Close my shift', disabled: !h || left.length > 0 || unsaved > 0, 'data-close-guard': 'close',
      'data-stint': visit0 ?? '', 'data-shop': station.shopId ?? '', 'data-date': k.date, 'data-shift': k.shift, onclick: async () => {
      const blocked = draftBlock(k,DRAFT_CLOSE);
      if (blocked) { toast(blocked); return; }
      const confirmed = await ask({ title: 'Confirm handover and close', okText: 'Confirm handover',
        body: [el('p', { text: placeText(station.code, k.date, k.shift) }),
          el('p', { text: 'Check your entries. Closing confirms your handover and ends your shift at this station.' })] });
      if (!confirmed || !onCard() || close.disabled || S.ctx.openShift?.id !== visit0) return;
      const late = draftBlock(k,DRAFT_CLOSE);
      if (late) { toast(late); return; }
      // B9 (Astra H3): the count is taken again when Close is pressed, in ONE tablet transaction that also marks this shift as being
      // closed: a save of this shift in any other tab is then refused (its values stay on its screen) until the close is settled.
      if (unsavedNow()) { renderOperatorHandover(); return; }   // Astra R82 (fourteenth review) M1: a warning of this shift came meanwhile
      close.disabled = true;
      close.dataset.checking='1';
      let res = null;
      if (!hasLocks) res = await runClose(false);
      else {
        try { await navigator.locks.request(CLOSE_LOCK(owner0), { ifAvailable: true }, async lock => { if (lock) res = await runClose(true); }); }
        catch { }
        if (!res) res = { outcome: 'busy' };
      }
      if (!here()) return;
      try { await afterClose(res); } finally { delete close.dataset.checking; }
    } });
    async function afterClose(res) {
      const again = () => { if (onCard() && !unsavedNow()) close.disabled = false; };
      // the shift screen holds nothing being typed: it is drawn again too (with the note); a form is never replaced
      const onShift = () => here() && S.view === 'shift';
      const redraw = () => { if (onCard()) renderOperatorHandover(true); else if (onShift()) renderShift(); };
      switch (res.outcome) {
        case 'closed': case 'already': {
          toast(res.outcome === 'closed' ? T('Your shift is closed. The shop-shift is: {0}.', tr(res.body && res.body.status)) : 'Your shift was already closed.');
          // R53 (Astra M1): the closed stint is retired here at once, also when the next read fails
          settleCloseNote(null, visit0);   // R54 (Astra L1): the earlier note about this stint's Close is settled
          await handedOver(visit0, () => onCard() || onShift());
          return;
        }
        case 'draft': toast(res.blocked); again(); return;
        case 'busy': toast(BUSY); again(); return;
        case 'left': {
          say(T('An entry is still on this tablet. Check its status before closing your shift.'));
          // The local transaction has already refused Close. Do not wait for
          // another context and handover request to explain the disabled button.
          if (onCard()) {
            const note = takeCloseNote();
            if (note) {
              card.querySelector('#closeNote')?.remove();
              card.insertBefore(note, card.children[2] || null);
            }
          }
          redraw(); return;
        }
        case 'queue': toast('The tablet could not check its saved entries, so the shift stays open. Try again.'); again(); return;
        case 'pending': say('An earlier Close of your shift has no answer from the server yet. Check it or cancel it below before you close again.', 'bad', res.mark); redraw(); return;
        case 'unavailable': toast('A Close of your shift on this tablet did not finish, and the server could not be reached to check it. Try again when the network works.'); again(); return;
        case 'closedUnrecorded': {
          toast('The server closed your shift, but this tablet could not record it. Nothing of that shift is saved here until it does: press "Check the Close".');
          await handedOver(visit0, () => onCard() || onShift());
          return;
        }
        case 'unrecorded': say(closeOutcome(res.mark, res.settled === 'closed-unrecorded') + ' ' + recordCloseHint(), 'bad', res.mark); redraw(); return;
        // B14 (Astra H1): an earlier Close (another shop, day, shift or stint) was settled first; its outcome is said, and this shift is
        // closed by pressing "Close my shift" again (a new Close). R53 (Astra L1): the shop as the Close recorded it
        case 'earlier': {
          const m = res.mark;
          const here0 = tr((stationOf(k.station) || {}).name || '');
          say(T(res.settled === 'closed' ? 'An earlier Close on this tablet ({0}, {1}, shift {2}) is settled: it was done. Your shift at {3} is still open: press "Close my shift" again to close it.'
            : 'An earlier Close on this tablet ({0}, {1}, shift {2}) is settled: it was not done and is cancelled. Your shift at {3} is still open: press "Close my shift" again to close it.', closeShop(m), fmtDate(m.productionDate), m.shiftCode, here0), 'warn', m);
          redraw(); return;
        }
        case 'invalid': say('The server\'s answer was about another Close, so nothing was settled. Check the Close below; if this stays, show this screen to the Quality Manager.', 'bad', res.mark); redraw(); return;
        case 'unconfirmed': say('The server answered without confirming this Close, so your shift may or may not be closed. Nothing of this shift is saved until this Close is settled: check it below.', 'bad', res); redraw(); return;
        case 'unknown': say('No answer from the server: your shift may or may not be closed. Nothing of this shift is saved until this Close is settled. Press "Close my shift" again to send the same Close, or check it below.', 'bad', res); redraw(); return;
        case 'ended': endedElsewhere(); return;
        default: {
          const r = res.r;
          if (r.status === 401) { sessionExpired(); return; }
          toast(problem(r)); again();
          if (r.body && (r.body.code === 'entries_on_tablet' || r.body.code === 'stint_changed')) redraw();
        }
      }
    }
    card.append(el('div', { class: 'row end', style: 'margin-top:1rem' }, close));
    $('app').replaceChildren(...[support({ back: renderShift, home: renderShift, place: () => issueContext(k) }), notSavedCard(), card].filter(Boolean));
    watchPeerDelivery(card, left,
      o => Outbox.belongsToHandover(o, k.date, k.shift, station.shopId, stations), close);
    closeBanner();
  }

  /** The handover facts: what is pending, returned, missing, unconfirmed or still on tablets, and the state of each machine. */
  // R53 (Fable UI/UX F25): the tiles carry the counts; a bullet that only repeats a tile's count is not listed again
  // R83 follow-up (Fable L1): with two levels the tile is "Pending For Verification", and its bullet is not listed again either
  const TILE_REPEAT = /^\d+ (awaiting approval|pending for verification|returned for correction|machines? without a production count|machines? with a production count awaiting approval|machines? ran with no rejects punched|saved on a (device|tablet) and not yet confirmed)/;
  function handoverSummary(h, onlyMachines, operatorName) {
    const box = el('div');
    // R53 (Fable UI/UX F09, F25): the chip is the SHOP-shift's state (not the operator's own), and an open shift is amber, not red
    const st = h.status === 'Open' ? 'Open' : h.status;
    box.append(el('p', {}, el('span', { class: 'chip ' + (h.status === 'Closed' || h.status === 'Not worked' ? 'ok' : h.exceptions.length ? 'saved' : 'submitted'), text: T('Shop-shift: {0}', tr(st)) })));
    const facts = [[twoLevel() ? 'Pending For Verification' : 'Awaiting approval', h.pending], ['Returned for correction', h.returned], ['Machines without a count', h.missingCounts], ['Ran, but rejects not entered or confirmed', h.unconfirmedZero], ['Entries still on tablets', h.unsynced]];
    const conflicts = h.machines.filter(m=>m.state === 'Conflicting production and rejection counts').length;
    if (conflicts) facts.push(['Machines with conflicting counts',conflicts]);
    if (h.countsAwaitingApproval) facts.splice(3, 0, ['Machines whose count awaits approval', h.countsAwaitingApproval]);   // R128 D15
    box.append(el('div', { class: 'kpis' }, facts.map(([l, n]) => el('div', { class: 'kpi' }, el('div', { class: 'v', text: fmtN(n) }), el('div', { class: 'w', text: l })))));
    box.append(el('p', { class: 'muted', text: h.lastSync ? T('Last entry received {0}', fmtTime(h.lastSync)) : 'No entry received yet' }));
    const rest = h.exceptions.filter(x => !TILE_REPEAT.test(x));
    if (rest.length) box.append(el('ul', {}, rest.map(x => el('li', { text: x }))));
    // R53 (Fable UI/UX F25): the operator whose own handover is listed is told that their Close is what confirms it
    if (operatorName && rest.some(x => x.startsWith('Handover not confirmed: ' + operatorName + ' '))) box.append(el('p', { class: 'hint', text: 'Your own handover is confirmed when you press "Close my shift" below.' }));
    const ms = h.machines.filter(m => !onlyMachines || onlyMachines.includes(m.machineId));
    // R53 (Fable UI/UX F26): this table counts approved entries only; the shift screen also counts entries still awaiting approval
    if (ms.length) box.append(el('div', { class: 'scroll' }, el('table', {}, el('caption', { text: 'Machines (approved entries only: entries awaiting approval or returned are not counted here)' }),
      el('thead', {}, el('tr', {}, el('th', { text: 'Machine' }), el('th', { text: 'State' }), el('th', { class: 'num', text: 'Count' }), el('th', { class: 'num', text: 'Rejects' }))),
      el('tbody', {}, ms.map(m => el('tr', {}, el('th', { scope: 'row', text: machineName(m.machineId) }),
        el('td', {}, el('span', { class: 'chip ' + (['Ran with rejects','Ran with confirmed zero rejects','Confirmed zero production'].includes(m.state) ? 'ok' : 'missing'), text: m.setting && m.state==='Ran with confirmed zero rejects' ? 'No MR or CRAM (confirmed)' : m.countWaits === 'awaiting' ? 'Count entered, awaiting approval' : m.countWaits === 'returned' ? 'Count returned for correction' : m.state }),   // R128 D15
          (m.setting || m.mr || m.cram) && m.setting!=null ? lossLine(m) : null),
        el('td', { class: 'num', text: m.produced === null ? '–' : fmtN(m.produced) }), el('td', { class: 'num', text: fmtN(m.rejects) })))))));
    return box;
  }

  // ---------------------------------------------------------------- Quality Manager, plant QM and Management
  function defaultQuery() {
    const shops = S.ctx.shops || [];
    return { shopId: shops.length ? shops[0].id : null, date: S.cal.productionDate, shift: S.cal.currentShift, morning: addDays(S.cal.productionDate, -1), from: addDays(S.cal.productionDate, -6), to: S.cal.productionDate };
  }
  const isReviewer = () => S.ctx.registerRole === 'QualityManager' || S.ctx.registerRole === 'PlantQualityManager';
  const isPlantQm = () => S.ctx.registerRole === 'PlantQualityManager';

  const tabItems = () => isReviewer()
    ? [['review', 'To review'], ['returned', 'Returned'], ['posted', 'Posted'], ['handover', 'Handover & close'], ['morning', 'Morning'], ['period', 'Period'], ['rejsheets', 'Booking points'], ...(isPlantQm() ? [['sheets', 'Sheets'], ['management','Management']] : S.ctx.shopManagementReport === true ? [['management','Management']] : [])]
    : S.ctx.registerRole === 'Management' ? [['morning', 'Morning'], ['period', 'Period'], ['rejsheets', 'Booking points'], ['sheets', 'Sheets'], ['management','Management']] : [];
  /** B4: a screen named in the address (#view=…, the dashboard's register tabs), if this role has it; otherwise none. */
  function hashView() {
    const v = new URLSearchParams(location.hash.slice(1)).get('view');
    return v && S.ctx && tabItems().some(([k]) => k === v) ? v : null;
  }
  function tabs(current) {
    const items = tabItems();
    return el('nav', { class: 'tabs', 'aria-label': 'Register views' }, items.map(([v, label]) => el('button', { type: 'button', 'aria-current': v === current ? 'page' : null, text: v === 'review' && twoLevel() ? (isPlantQm() ? 'To approve' : 'To verify') : v === 'review' && S.counts ? T('To review ({0})', fmtN(S.counts.submitted)) : v === 'returned' && S.counts ? T('Returned ({0})', fmtN(S.counts.returned)) : label, onclick: () => go(v) })));
  }

  function shiftFilters(onchange) {
    const q = S.q;
    const shop = el('select', { onchange: e => { q.shopId = Number(e.target.value); onchange(); } }, (S.ctx.shops || []).map(s => el('option', { value: s.id, text: s.name, selected: s.id === q.shopId })));
    const date = el('input', { type: 'date', value: q.date, onchange: e => { if (e.target.value) { q.date = e.target.value; onchange(); } else e.target.value = q.date; } });   // R82 (Fable check 5)
    const shift = el('select', { onchange: e => { q.shift = e.target.value; onchange(); } }, S.cal.shifts.map(s => el('option', { value: s.shiftCode, text: T('Shift {0}', s.shiftCode), selected: s.shiftCode === q.shift })));
    const f = (label, input) => { input.id = nid('q'); return el('div', {}, el('label', { for: input.id, text: label }), input); };
    return el('div', { class: 'filters' }, f('Shop', shop), f('Production day', date), f('Shift', shift));
  }

  // Allocation changes are isolated from the ordinary shift and review forms.
  function allocationPanel() {
    const url = '/api/register/allocations', day = S.cal.productionDate, session = S.session;
    const root = el('details', { class:'card' }, el('summary', { text:'Daily GDC allocations' }));
    const live = () => root.isConnected && S.session === session;
    const status = el('p', { role:'status' }), content = el('div');
    const refresh = el('button', { type:'button', text:'Load allocation history' });
    root.append(el('p', {}, tr('Production day'), ' · ', raw(day)), refresh, status, content);
    refresh.onclick = async () => {
      refresh.disabled = true;
      status.textContent = '';
      content.replaceChildren();
      try {
        const current = await call(url+'?day='+day, { live });
        if (!live()) return;
        const file = el('input', { type:'file', accept:'.csv', id:'allocationFile' });
        file.style.maxWidth = '100%';
        const reason = el('input', { type:'text', maxLength:200, id:'allocationReason' });
        const source = el('select', { id:'allocationSource' }, el('option', { value:'', text:'New CSV file' }));
        const history = el('ol');
        for (const h of current.history) {
          const line = '#' + h.version + ' · ' + new Date(h.atUtc).toLocaleString('en-IN',{timeZone:'Asia/Kolkata'}) + ' IST · ' +
            h.count + ' · ' + (h.actor ? '#' + h.actor + ' · ' + h.reason : tr('Starting list')) +
            (h.restore == null ? '' : ' ← #' + h.restore) + (h.added || h.removed ? ' · +' + (h.added || 0) + ' −' + (h.removed || 0) : '');
          if (h.count > 0 && h.version < current.version) source.append(el('option',{value:String(h.version)},raw('#'+h.version)));
          history.append(el('li',{},raw(line)));
        }
        const preview = el('button',{type:'button',text:'Preview changes'});
        const publish = el('button',{type:'button',class:'primary',text:'Confirm and publish',hidden:true});
        const changes = el('div',{'aria-live':'polite'});
        const header = 'Production day,Cell,Machine ID,Model ID,Cavity ID';
        function list(title, rows) {
          const section = el('details',{},el('summary',{},tr(title),' · ',raw(rows.length)));
          const data = el('pre',{},raw([header,...rows.map(x=>[x.day,x.cell,x.machineId,x.modelId,x.dieId].join(','))].join('\n')));
          data.style.whiteSpace='pre-wrap';
          section.append(data);
          return section;
        }
        // R125: the state of the day's list before anything is changed. Yesterday's rows never count.
        const gaps = el('div',{id:'allocationState'});
        if (current.missing) {
          const warn = (text, value) => gaps.append(el('p',{class:'warn'},tr(text),' · ',raw(value)));
          if (!current.rows.length) gaps.append(el('p',{class:'warn',text:'No list is published for this day.'}));
          else {
            if (current.missing.length) warn('Cells without published rows',current.missing.join(', '));
            if (current.uncovered?.length) warn('Unassigned machine IDs',current.uncovered.join(', '));
            for (const g of current.gaps || []) warn('No usable assignment',g.station+' / '+g.shift);
            if (!gaps.childElementCount) gaps.append(el('p',{class:'note',text:'Every cell and machine of this day has a published row.'}));
          }
        }
        content.append(gaps,list('Published rows',current.rows),
          el('details',{},el('summary',{text:'Version, time, rows, reviewer and reason'}),history),
          el('label',{for:'allocationSource',text:'Upload or restore a version'}),source,
          el('label',{for:'allocationFile',text:'CSV file with these five columns'}), el('p',{},raw(header)),el('p',{class:'hint',text:'For an idle machine enter 0 for both model and cavity.'}),file,
          el('label',{for:'allocationReason',text:'Reason for the change'}),reason, preview, changes, publish);
        let plan;
        function invalidate() {
          plan = null;
          changes.replaceChildren();
          publish.hidden = true;
          file.disabled = !!source.value;
        }
        source.onchange = file.onchange = reason.oninput = invalidate;
        function busy(on) {
          refresh.disabled = source.disabled = file.disabled = reason.disabled = preview.disabled = publish.disabled = on;
          file.disabled = on || !!source.value;
        }
        preview.onclick = async () => {
          invalidate();
          busy(true);
          try {
            const rows = [], restore = source.value ? Number(source.value) : null;
            if (!reason.value.trim()) throw Error();
            if (restore === null) {
              const input = file.files[0];
              if (!input || input.size > 524288) throw Error();
              const lines = (await input.text()).replace(/^\uFEFF/,'').replace(/\r?\n$/,'').split(/\r?\n/);
              if (lines.shift() !== header || !lines.length || lines.length > 5000) throw Error();
              for (const line of lines) {
                const [date,cell,...ids] = line.split(',');
                if (date !== day || !cell || ids.length !== 3 || ids.some(x=>!/^\d+$/.test(x))) throw Error();
                rows.push({day,cell,machineId:+ids[0],modelId:+ids[1],dieId:+ids[2]});
              }
            }
            if (!live()) return;
            const body = { day, version:current.version, reason:reason.value.trim(), rows, restore, publish:false };
            const diff = await call(url,{method:'POST',body,live});
            changes.append(list('Rows to add',diff.added),list('Rows to remove',diff.removed));
            if (diff.missing.length) changes.append(el('p',{class:'warn'},tr('Cells without published rows'),' · ',raw(diff.missing.join(', '))));
            if (diff.uncovered?.length) changes.append(el('p',{class:'warn'},tr('Unassigned machine IDs'),' · ',raw(diff.uncovered.join(', '))));
            for (const g of diff.rosterGaps || []) changes.append(el('p',{class:'warn'},tr('No machines rostered for this station and shift'),' · ',raw(g.station+' / '+g.shift)));
            for (const g of diff.gaps || []) changes.append(el('p',{class:'warn'},tr('No usable assignment'),' · ',raw(g.station+' / '+g.shift)));
            if (diff.blocked) {
              changes.append(el('p',{role:'alert',text:'Check all GDC machines and shifts before publishing. Preview the corrected list again.'}));
              return;
            }
            plan = {...body,preview:diff.preview};
            publish.hidden = !(diff.added.length || diff.removed.length);
          } catch (error) {
            changes.append(el('p',{role:'alert',text:allocationMessage(error) || tr(error.network ? 'No answer from the server. Nothing was published. Preview again when the tablet is online.' : 'Check the reason, date, columns and IDs. Reload the list if it changed.')}));
          } finally { busy(false); }
        };
        function allocationMessage(error) {
          switch (error.code) {
            case 'allocation_day': return tr('Check the production day and shift calendar.');
            case 'allocation_rows': return tr('Check the assignment rows, cells and dates.');
            case 'allocation_reference': return tr('Check cell coverage, machines and model–cavity pairs.');
            case 'allocation_duplicate': return tr('Remove duplicate assignments.');
            case 'allocation_unchanged': return tr('No assignments changed. Nothing to publish.');
            case 'allocation_preview': return tr('Preview expired or changed. Preview again.');
            case 'allocation_recovery': return tr('Publication stopped. Ask the administrator to check the allocation history before retrying.');
            case 'allocation_stale': return tr('The allocation changed. Reload the history.');
            case 'allocation_coverage': return tr('Check roster coverage and preview again.');
            case 'allocation_restore': return tr('Choose a non-empty earlier list for this day.');
            case 'allocation_reason': return tr('Enter a reason of up to 200 characters.');
            default: return '';
          }
        }
        publish.onclick = async () => {
          if (!plan || !live() || publish.disabled) return;
          busy(true);
          try {
            const answer = await call(url,{method:'POST',body:{...plan,publish:true},live});
            status.textContent = tr('Allocation published. Refresh other tablets.') + ' #' + answer.version;
          } catch (error) {
            status.textContent = allocationMessage(error) || tr('Publication unconfirmed. Reload the history before trying again.');
          } finally { content.replaceChildren(); refresh.disabled = false; }
        };
      } catch { status.textContent = tr('Could not load allocation history. Try again.'); }
      finally { refresh.disabled = false; }
    };
    return root;
  }

  async function go(view) {
    S.view = view; S.view0 = view;
    if (location.hash !== '#view=' + view) { try { history.replaceState(null, '', '#view=' + view); } catch { } }
    const app = $('app');
    const body = el('div');
    const first = tabItems()[0]?.[0];
    app.replaceChildren(support({ back: first && first !== view ? () => go(first) : null }), tabs(view), body);
    const nav = app.querySelector('nav');
    try {
      if (view === 'review' && S.ctx.allocationPublishing) app.insertBefore(allocationPanel(),body);
      if (view === 'review' && twoLevel()) await renderReviewSummary(body);
      else if (['review', 'returned', 'posted', 'handover'].includes(view)) {
        body.append(el('section', { class: 'card' }, shiftFilters(() => go(view)), qmShiftBanner()));
        if (!await loadShopShift(view)) return;
        nav.replaceWith(tabs(view));
        if (view === 'handover') await renderQmHandover(body); else { const kept = view === 'posted' ? amendsCard() : null; if (kept) body.append(kept); renderQmList(body, view); }
      } else if (view === 'morning') await renderMorning(body);
      else if (view === 'period') await renderPeriod(body);
      else if (view === 'sheets' || view === 'management') await renderSheets(body, view === 'management');
      else if (view === 'rejsheets') await renderRejectionSheets(body);
    } catch (e) {   // R82 (Sonnet check M5): a screen that could not be read offers Try again
      body.append(el('div', { class: 'note bad', role: 'alert' }, el('p', { text: e.message }), el('button', { type: 'button', class: 'btn', text: 'Try again', onclick: () => go(view) })));
    }
    const h = body.querySelector('h2'); if (h) { h.setAttribute('tabindex', '-1'); }
    if (S.view === view) { gpBanner(); ocBanner(); }   // R62 (Astra R61 H1, H3): a group of this signer waiting or damaged on this tablet; R67 (Astra R66 H1): a rework result not confirmed
  }

  /** R59: the six revised rejection sheets, the rework report and the bridge, from APPROVED bookings. Detail rows come first; each
   *  figure shows its bookings beside it. "Complete" only when nothing in the range still waits; otherwise every unresolved item is
   *  named; a source that could not be read says "unavailable". Operations are never shown as wheels. */
  async function renderRejectionSheets(body) {
    const q = S.q;
    if (!q.sFrom) q.sFrom = q.date;
    if (!q.sTo) q.sTo = q.date;
    const f = (label, input) => { input.id = nid('s'); return el('div', {}, el('label', { for: input.id, text: label }), input); };
    const from = el('input', { type: 'date', value: q.sFrom, onchange: e => { if (e.target.value) { q.sFrom = e.target.value; keepRange(q, 'sFrom', 'sTo', 'sFrom'); go('rejsheets'); } else e.target.value = q.sFrom; } });
    const to = el('input', { type: 'date', value: q.sTo, onchange: e => { if (e.target.value) { q.sTo = e.target.value; keepRange(q, 'sFrom', 'sTo', 'sTo'); go('rejsheets'); } else e.target.value = q.sTo; } });
    body.append(el('section', { class: 'card' }, el('h2', { text: 'Rejection sheets' }), el('div', { class: 'filters' }, f('From', from), f('To', to)), rangeMovedNote(q, 'sFrom'),
      el('p', { class: 'muted', text: 'The six booking points laid out as the plant\'s revised sheets, from approved bookings. Each figure shows the bookings it comes from.' })));
    const sess = S.session, v0 = S.visit;
    const r = await call(`/api/register/sheets/views?from=${q.sFrom}&to=${q.sTo}`);
    if (S.session !== sess || S.visit !== v0 || S.view !== 'rejsheets') return;
    const cell = c => c && c.qty ? T('{0} ({1})', fmtN(c.qty), fmtN(c.bookings)) : '–';
    const totalCell = c => c && c.bookings ? T('{0} ({1})', fmtN(c.qty || 0), fmtN(c.bookings)) : cell(c);   // R82 (Fable check L2): a real 0 prints 0
    const state = { complete: ['ok', 'Complete: every booking of the range is decided and on its sheet.'], incomplete: ['warn', 'Incomplete: not everything in this range is decided yet.'],
      awaiting_reconciliation: ['warn', 'Awaiting Quality reconciliation: the stage sheets agree, but a leak difference or unmapped rework is still open.'],
      unavailable: ['bad', 'Unavailable: a source could not be read.'] }[r.status] || ['bad', r.status];
    body.append(el('section', { class: 'card', 'aria-labelledby': 'shStatus' }, el('h2', { id: 'shStatus', text: 'Status' }),
      el('p', { class: 'note ' + state[0], role: 'status', text: tr(state[1]) + (r.synthetic ? ' ' + tr('Synthetic data (not plant figures).') : '') }),
      // R60 (Astra R59 M4): the three results apart: the stage sheets, the leak reconciliation and the DPR coverage of rework
      r.checks ? el('ul', { class: 'checks' }, [
        el('li', { text: T('Stage sheets: {0}', tr(r.checks.stageSheets === 'agree' ? 'agree with the register' : 'not complete yet')) }),
        el('li', { text: T('Leak tester vs Air Leakage: {0}', tr(r.checks.leak === 'agree' ? 'agree' : 'differ (Quality reconciles)')) }),
        el('li', { text: r.checks.dprCoverage === 'mapped' ? tr('Rework operations: every operation has a DPR column') : T('Rework operations: {0} with no DPR column yet (still counted in the register)', fmtN(r.checks.unmappedOperations)) }),
      ]) : '',
      r.unresolved.length ? el('ul', {}, r.unresolved.map(u => { return el('li', { text: tr(u) }); })) : ''));
    if (r.status === 'unavailable') return;
    for (const v of r.views) {
      const cols = v.columns.filter(c => v.totalRow.cells[c] && v.totalRow.cells[c].qty > 0);
      const shown = cols.length ? cols : [];
      const head = ['Model', 'Cavity', ...(v.hasWarmUp ? ['Warm-Up'] : []), ...shown.map(c => v.hasSetting && c === 'DENT' ? 'DENT MR' : c),
        ...(v.hasSetting ? ['Total including setting', 'MR excluding setting'] : v.hasWarmUp ? ['Defects only','Including Warm-Up'] : ['Total'])];
      const row = (x, th) => el('tr', th ? { class: 'total' } : {}, el('th', { scope: 'row', text: x.model }),   // R82 (Sonnet check L5)
        el('td', { text: x.cavity === 'unreadable' ? tr('unreadable') : x.cavity === 'not recorded' ? tr('not recorded') : x.cavity }),
        v.hasWarmUp ? el('td', { class: 'num', text: cell(x.warmUp) }) : '', shown.map(c => el('td', { class: 'num', text: cell(x.cells[c]) })),
        v.hasSetting ? el('td', { class: 'num', text: totalCell({
          qty: x.total.qty + (x.cells.SETTING?.qty || 0), bookings: x.total.bookings + (x.cells.SETTING?.bookings || 0)
        }) }) : null, el('td', { class: 'num strong', text: totalCell(x.total) }),
        v.hasWarmUp ? el('td',{class:'num strong',text:totalCell({qty:x.total.qty+x.warmUp.qty,bookings:x.total.bookings+x.warmUp.bookings})}) : null);
      body.append(el('section', { class: 'card', 'aria-labelledby': 'sh' + v.point.replace(/\W/g, '') },
        el('h2', { id: 'sh' + v.point.replace(/\W/g, ''), text: T('{0} · {1}', T('Booking point {0}', v.point), tr(v.name)) }),
        el('p', { class: 'hint', text: (v.hasSetting ? tr('Total includes setting wheels. MR excludes setting wheels.') : tr(v.totalRule)) +
          (traceRequired() ? ' · ' + tr('New rejection entries require the machine, casting date, casting shift and cavity.') :
            v.castingDayShift ? ' · ' + tr('No machine; the casting day and shift are recorded.') : '') }),
        v.rows.length ? el('div', { class: 'scroll' }, el('table', { class: 'summary' }, el('caption', { text: T('{0}: wheels (bookings)', tr(v.name)) }),
          el('thead', {}, el('tr', {}, head.map((h, i) => el('th', { scope: 'col', class: i >= 2 ? 'num' : null, text: tr(h) })))),   // figures and their headings both right-aligned
          el('tbody', {}, v.rows.map(x => row(x, false)), row({ ...v.totalRow, model: tr('Total'), cavity: '' }, true))))
          : el('p', { class: 'muted', text: 'No approved bookings in this range.' })));
    }
    body.append(el('section', { class: 'card', 'aria-labelledby': 'shRw' }, el('h2', { id: 'shRw', text: 'Rework report (operations)' }),
      el('p', { class: 'hint', text: 'Rework is counted in operations, not wheels: no unique-wheel or first-pass-yield figure is drawn from it.' }),
      r.rework.length ? el('div', { class: 'scroll' }, el('table', { class: 'summary' },
        el('thead', {}, el('tr', {}, ['Group', 'Point', 'Operation', 'Phenomenon', 'Operations', 'Bookings', 'DPR column'].map((h, i) => el('th', { scope: 'col', class: i === 4 || i === 5 ? 'num' : null, text: tr(h) })))),
        el('tbody', {}, r.rework.map(x => el('tr', {}, el('td', { text: tr(x.groupName) }), el('td', { text: x.bookingPoint || '–' }), el('td', { text: (x.optionNo ? x.optionNo + '. ' : '') + x.operationName }),
          el('td', { text: (x.phenomenonNo ? x.phenomenonNo + '. ' : '') + (x.phenomenon || '–') }), el('td', { class: 'num', text: fmtN(x.operations) }), el('td', { class: 'num', text: fmtN(x.bookings) }),
          el('td', { class: x.dpr === 'unmapped' ? 'warn' : null, text: x.dpr === 'unmapped' ? tr('unmapped') : tr(x.dpr) }))))))
        : el('p', { class: 'muted', text: 'No approved rework in this range.' })));
    body.append(el('section', { class: 'card', 'aria-labelledby': 'shBr' }, el('h2', { id: 'shBr', text: 'Bridge: sheet total → register → DPR' }),
      // R82 (Fable check M1): "Agrees" compares the sheet with the register only (the DPR figure can differ by rule: setting 0,
      // unmapped rework; the notes say why). R82 (Sonnet check M2): on a phone each measure is a card (register.css table.bridge).
      el('div', { class: 'scroll' }, el('table', { class: 'summary bridge' },
        el('thead', {}, el('tr', {}, ['Measure', 'Sheet shows', '', 'Register headline', '', 'DPR measure', '', 'Sheet = register'].map((h, i) => h ? el('th', { scope: 'col', text: tr(h) })
          : el('th', { scope: 'col', class: 'num' }, el('span', { class: 'sr-only', text: 'Quantity' }))))),
        el('tbody', {}, r.bridge.map(b => el('tr', {}, el('th', { scope: 'row', text: tr(b.measure) }), el('td', { 'data-label': tr('Sheet shows'), text: tr(b.printed) }), el('td', { class: 'num', text: fmtN(b.printedQty) }),
          el('td', { 'data-label': tr('Register headline'), text: tr(b.headline) }), el('td', { class: 'num', text: fmtN(b.headlineQty) }), el('td', { 'data-label': tr('DPR measure'), text: tr(b.dprMeasure) }), el('td', { class: 'num', text: b.dprQty === null ? '–' : fmtN(b.dprQty) }),
          el('td', { class: 'agree', 'data-label': tr('Sheet = register'), text: b.agrees ? tr('Yes') : tr('No') }))))),
      el('ul', { class: 'hint' }, r.bridge.filter(b => b.note).map(b => el('li', { text: `${tr(b.measure)}: ${tr(b.note)}` })))),
      r.notes.length ? el('ul', {}, r.notes.map(n => el('li', { text: tr(n) }))) : ''));
  }

  function qmShiftBanner() {
    const q = S.q, os = S.ctx.openShift;
    if (os && os.shopId === q.shopId && os.productionDate === q.date && os.shiftCode === q.shift) return el('p', { class: 'muted', text: T('You are on shift here since {0}.', fmtTime(os.startedAt)) });
    return el('div', { class: 'row', style: 'margin-top:.6rem' }, el('span', { class: 'muted', text: 'Record that you are on this shift:' }),
      el('button', { type: 'button', class: 'btn', text: 'Start my shift', onclick: oneTap(async () => {
        const view = S.view;
        try { await call('/api/register/shift/start', { method: 'POST', body: { shopId: q.shopId, productionDate: q.date, shiftCode: q.shift, app: APP_N } }); applyContext(await call('/api/register/context?date=' + q.date)); toast('Shift started.'); if (S.view === view) go(view); }
        catch (e) { toast(e.message); }
      }) }));
  }

  const WANT = { review: ['Submitted'], returned: ['Returned'], posted: ['Approved', 'Voided'], handover: [] };
  const LIST_LIMIT = 1000;
  /** B3 (Astra H9): the shift's entries of the tab's statuses, filtered on the server BEFORE the limit and oldest first, and the
   *  day's complete counts by shift and status. A list that reaches the limit says "showing N of M". */
  async function loadShopShift(view) {
    const q = S.q, key = `${q.shopId}|${q.date}|${q.shift}|${view}`, sess = S.session;
    const counts = await call(`/api/register/submissions/counts?shopId=${q.shopId}&from=${q.date}&to=${q.date}`);
    const lists = await Promise.all((WANT[view] || []).map(st => call(`/api/register/submissions?shopId=${q.shopId}&from=${q.date}&to=${q.date}&shift=${encodeURIComponent(q.shift)}&status=${st}&order=oldest&limit=${LIST_LIMIT}`)));
    if (S.session !== sess || key !== `${S.q.shopId}|${S.q.date}|${S.q.shift}|${view}`) return false;   // the filters changed meanwhile
    S.dayCounts = counts;
    const n = (shift, st) => counts.filter(c => c.shiftCode === shift && st.includes(c.status)).reduce((a, c) => a + c.count, 0);
    S.counts = { submitted: n(q.shift, ['Submitted']), returned: n(q.shift, ['Returned']) };
    S.list = lists.flat();
    S.listTotal = n(q.shift, WANT[view] || []);
    return true;
  }

  function renderQmList(body, view) {
    const want = WANT[view];
    // Astra R82 follow-up M3: the whole answer is marked BEFORE it is filtered by status, so one ID listed as Submitted and as Returned
    // is held in either list (R82 filtered first, and the Submitted copy kept Ratify & approve)
    markTwice(S.list);
    const rows = S.list.filter(v => want.includes(v?.submission?.status)).sort((a, b) => compareTimes(a.submission.createdAt, b.submission.createdAt));
    const title = { review: 'Entries to review ({0})', returned: 'Returned for correction ({0})', posted: 'Posted entries ({0})' }[view];
    const card = el('section', { class: 'card' }, el('h2', { text: T(title, fmtN(S.listTotal)) }));
    if (rows.length < S.listTotal) card.append(el('p', { class: 'note warn', role: 'status', text: T('Showing the oldest {0} of {1}. Decide these, and the next ones appear.', fmtN(rows.length), fmtN(S.listTotal)) }));
    if (view === 'review') card.append(el('p', { class: 'muted', text: 'Check each entry against the floor. "Ratify & approve" signs the exact version you see under your name. Nobody approves an entry they made or changed.' }));
    if (!rows.length) card.append(el('p', { class: 'muted', text: view === 'review' ? 'Nothing waits for approval in this shift.' : 'None.' }));
    else card.append(el('ul', { class: 'list' }, rows.map(v => reviewCard(v, view))));
    // the same day's other shifts: say what waits there, one tap away (a reviewer never has to guess which shift to open)
    if (view !== 'posted') {
      const others = {};
      for (const c of S.dayCounts || []) if (c.shiftCode !== S.q.shift && want.includes(c.status) && c.count > 0) others[c.shiftCode] = (others[c.shiftCode] || 0) + c.count;
      const codes = Object.keys(others).sort();
      if (codes.length) card.append(el('div', { class: 'row', style: 'margin-top:.6rem' }, el('span', { text: view === 'review' ? 'Also waiting on this day:' : 'Also returned on this day:' }),
        codes.map(c => el('button', { type: 'button', class: 'btn', text: T('Shift {0}: {1}', c, fmtN(others[c])), onclick: () => { S.q.shift = c; go(view); } }))));
    }
    body.append(card);
  }

  // ---------------------------------------------------------------- R55: two-level review (verifier, then approver)
  // The plant's 7 Dec replies: the Section Incharge (Quality Manager role here) verifies each booking as a Correct Entry or a Wrong
  // Entry with a reason; the HOD (plant QM) approves only verified entries. Three decisions are kept apart: was it booked right
  // (verify), what happened to the wheel (the entry itself), and sign-off (approve). Every entry is decided on its own; the summary
  // groups bookings of one day, shift, model and defect so a reviewer sees ten bookings as one line and opens it to decide each.

  /** R59 revised (plant rules, 7 Dec): an ordinary rejection punch is one wheel (setting usage keeps its count); MR and CRAM need the
   *  die (cavity). Both follow the server's context (the plant workflow), so the screen never offers what the server would refuse. */
  const oneWheel = () => !!(S.ctx && S.ctx.oneWheelPerPunch);
  // R74 (plant rule): per-weld booking
  const WELD_ONE = 'One welding operation per booking. Punch again for each further weld of the wheel: a wheel welded twice is two punches, each with its own PASS or FAIL.';
  const WELD_WAS_MANY = 'This entry said {0} welding operations. Each weld is now its own booking: this one is saved as one weld. Punch each other weld as a new booking.';
  const WELD_KEEP = 'An earlier booking of {0} welding operations in one booking, kept as booked. Keep {0}, or correct it to 1 if only one weld was done; book any other weld as a new punch.';
  // R75 (Astra R74 M3): no position on the page ("punch 1 of 2" changed with the page); the booking reference and the time to the second
  const WELD_TWINS = 'Another welding punch with the same operation and phenomenon at this station and shift is listed. Each is one weld with its own result: tell them apart by the booking reference and the punch time.';
  const WELD_AGGREGATE = 'Earlier booking of {0} welding operations in one booking (before per-weld booking): kept as booked, with one result for all of them.';
  const dieCats = () => traceRequired() ? ['WarmUp','Casting','CRAM','MR','Setting'] : (S.ctx && S.ctx.cavityRequired) ? ['WarmUp', 'Casting', 'CRAM', 'MR'] : ['WarmUp', 'Casting', 'CRAM'];
  // R83 (plant profile): an older server sends neither flag (machines chosen at Start; no casting date at the Machine Shop)
  const machinesAtStart = () => !(S.ctx && S.ctx.machinesAtStart === false);
  const mcCastingDate = (stage, cat) => !!(S.ctx && S.ctx.castingDateAtMachining) && stage === 'MC' && (cat === 'MR' || cat === 'CRAM');
  const CAVITY_HOLD = 'If the cavity number cannot be read, do not book this wheel. Keep it on HOLD and ask the Section Incharge to confirm the cavity first.';
  const CAVITY_KEPT = 'This older entry was booked with the cavity unreadable before the HOLD rule. It is kept as booked; choose the die only if the Section Incharge has confirmed it.';
  /** R83 follow-up (Astra R83 M1): an older record booked as "cavity unreadable" (no die) in this category keeps that when changed */
  const keptUnreadableOf = (before, cat) => !!(before && before.category === cat && !before.dieId && before.cavityUnreadable);
  // R83 follow-up (Astra R83 M3): the time kept is the server's receipt time, so the note says exactly that
  const DETECTED_NOTE = 'Detected: {0}, shift {1}. The time recorded is when the server receives this entry: at Save when the tablet is online, later if it is offline.';
  const cavityStrict = c => traceRequired() || !!(S.ctx && S.ctx.cavityRequired && !S.ctx.unreadableCavityAllowed) && ['MR', 'CRAM'].includes(c);
  const RETURN_REASONS = [['WrongDefect', 'Wrong defect'], ['WrongQuantity', 'Wrong quantity'], ['WrongModel', 'Wrong model'], ['WrongStage', 'Wrong stage or location'], ['WrongDateShift', 'Wrong date or shift'], ['Other', 'Other']];
  const reasonLabel = c => { const r = RETURN_REASONS.find(x => x[0] === c); return r ? tr(r[1]) : (c || ''); };
  const modelLabel = id => id ? ((modelOf(id) || {}).modelName || String(id)) : '–';

  async function renderReviewSummary(body) {
    const q = S.q;
    // R74: with selected review (two levels, a server that sends `selectedReview`) the screen starts from the summary rows
    const rowsOn = !!(S.ctx && S.ctx.selectedReview && twoLevel());
    if (q.rStatus === 'Rows' && !rowsOn) q.rStatus = null;
    if (!q.rStatus) q.rStatus = rowsOn ? 'Rows' : isPlantQm() ? 'Verified' : 'Submitted';
    if (!q.rFrom) q.rFrom = q.date;
    if (!q.rTo) q.rTo = q.date;
    const f = (label, input) => { input.id = nid('r'); return el('div', {}, el('label', { for: input.id, text: label }), input); };
    const shop = el('select', { onchange: e => { q.shopId = Number(e.target.value); q.aPages = null; q.rPages = null; go('review'); } }, (S.ctx.shops || []).map(s => el('option', { value: s.id, text: s.name, selected: s.id === q.shopId })));
    const from = el('input', { type: 'date', value: q.rFrom, onchange: e => { if (e.target.value) { q.rFrom = e.target.value; keepRange(q, 'rFrom', 'rTo', 'rFrom'); q.aPages = null; q.rPages = null; go('review'); } else e.target.value = q.rFrom; } });
    const to = el('input', { type: 'date', value: q.rTo, onchange: e => { if (e.target.value) { q.rTo = e.target.value; keepRange(q, 'rFrom', 'rTo', 'rTo'); q.aPages = null; q.rPages = null; go('review'); } else e.target.value = q.rTo; } });
    const status = el('select', { onchange: e => { q.rStatus = e.target.value; q.rOpen = null; q.rPages = null; go('review'); } },
      [...(rowsOn ? [['Rows', 'Summary by model and defect']] : []), ['Submitted', 'Pending For Verification'], ['Verified', 'Verified, awaiting approval'], ['Returned', 'Returned (wrong entry)']].map(([v, t]) => el('option', { value: v, text: t, selected: v === q.rStatus })));
    // R57 (Astra R56 M2): the shift is filtered by the server, and a range with more bookings than one page is read page by page,
    // each following on from the last booking of the page before (time and number), so every booking of the range is reachable
    const rShift = el('select', { onchange: e => { q.rShift = e.target.value || null; if (q.rStatus !== 'Rows') q.rOpen = null; q.rPages = null; go('review'); } },   // R74: the rows view keeps its open row
      el('option', { value: '', text: 'All shifts' }), ((S.cal && S.cal.shifts) || []).map(s => el('option', { value: s.shiftCode, text: T('Shift {0}', s.shiftCode), selected: s.shiftCode === q.rShift })));
    // R59: a Section Incharge verifies one review group (GDC+PO, MR+CRAM, PT+FI); the server narrows the list to its stations
    const groupsCfg = layoutOf().reviewGroups || [];
    if (q.rGroup && !groupsCfg.some(g => g.code === q.rGroup)) q.rGroup = null;
    const rGroup = el('select', { onchange: e => { q.rGroup = e.target.value || null; if (q.rStatus !== 'Rows') q.rOpen = null; q.rPages = null; go('review'); } },
      el('option', { value: '', text: 'All review groups' }), groupsCfg.map(g => el('option', { value: g.code, text: `${g.code} · ${tr(g.name)}`, selected: g.code === q.rGroup })));
    if (q.rStatus === 'Rows') return renderReviewRows(body, { f, shop, from, to, status, rShift, rGroup, groupsCfg });
    const rPages = q.rPages || (q.rPages = [{}]);
    const rCur = rPages[rPages.length - 1];
    // R58 (Astra R57 M5): a later page asks for the bookings that entered the queue behind its cursor after the first page was read
    // (a returned booking corrected goes back to its old place, which forward pages never show again).
    // R59 (Astra R58): decided by COMMIT, not by the clock: the first page keeps the server's commit watermark (taken before it was
    // read); a later page sends it, and the server lists the bookings at or before the cursor that changed at or after it. Those this
    // screen already showed at the same version are left out (a booking committed before the read but after the watermark).
    const r = await call(`/api/register/review/summary?shopId=${q.shopId}&from=${q.rFrom}&to=${q.rTo}&status=${q.rStatus}`
      + (q.rShift ? `&shift=${encodeURIComponent(q.rShift)}` : '') + (q.rGroup ? `&reviewGroup=${encodeURIComponent(q.rGroup)}` : '') + (rCur.at ? `&afterAt=${encodeURIComponent(rCur.at)}&afterId=${rCur.id}` : '')
      + (rCur.at && rPages[0].watermark ? `&fromWatermark=${encodeURIComponent(rPages[0].watermark)}` : ''));
    if (S.view !== 'review') return;
    // Astra R82 M1: one booking ID anywhere in the answer (under two defects, models or shifts) is repeated, before any row is drawn
    markTwice(r.groups.flatMap(g => Array.isArray(g.entries) ? g.entries : []));
    if (rPages.length === 1) { rPages[0].watermark = r.watermark || null; rPages[0].readAt = r.readAt; }
    rCur.seen = Object.fromEntries(r.groups.flatMap(g => g.entries.map(e => [e.submissionId, e.version])));
    const rBehind = behindNotShown(rPages, r.behind, r.arrivedBehind);
    const models = [...new Set(r.groups.map(g => g.modelId).filter(Boolean))];
    const defects = [...new Set(r.groups.map(g => g.defect))].sort();
    // R56 (Astra R55 M2): a filter left from another date, shop or status that is not among these options is dropped, so the
    // selector and the list always agree ("All models" never hides bookings)
    if (q.rModel && !models.some(m => String(m) === String(q.rModel))) q.rModel = null;
    if (q.rDefect != null && !defects.includes(q.rDefect)) q.rDefect = null;
    const model = el('select', { onchange: e => { q.rModel = e.target.value || null; draw(); } }, el('option', { value: '', text: 'All models' }), models.map(m => el('option', { value: m, text: modelLabel(m), selected: String(m) === String(q.rModel) })));
    const defect = el('select', { onchange: e => { q.rDefect = e.target.value || null; draw(); } }, el('option', { value: '', text: 'All defects' }), defects.map(d => el('option', { value: d, text: d || '–', selected: d === q.rDefect })));
    body.append(el('section', { class: 'card' }, el('div', { class: 'filters' }, f('Shop', shop), f('From', from), f('To', to), f('Show', status), f('Shift', rShift), groupsCfg.length ? f('Review group', rGroup) : '', f('Model', model), f('Defect', defect)), rangeMovedNote(q, 'rFrom')));
    const card = el('section', { class: 'card', 'aria-labelledby': 'rsTitle' });
    body.append(card);
    if (isPlantQm()) { await hodResolutionsWaiting(body); await amendmentsWaiting(body, r.watermark); }
    else if (S.ctx.registerRole === 'QualityManager') await reworkAwaitingOutcome(body);
    function draw() {
      const groups = r.groups.filter(g => (!q.rModel || String(g.modelId) === String(q.rModel)) && (!q.rDefect || g.defect === q.rDefect));
      const head = { Submitted: 'Bookings to verify', Verified: 'Verified bookings to approve', Returned: 'Bookings returned as wrong entries' }[q.rStatus];
      card.replaceChildren(el('h2', { id: 'rsTitle', text: T('{0} ({1})', tr(head), fmtN(groups.reduce((a, g) => a + g.entries.length, 0))) }),
        el('p', { class: 'muted', text: q.rStatus === 'Submitted'
          ? 'Check each booking against the wheels. Correct Entry passes it to the HOD for approval; Wrong Entry returns it to the maker with the reason. A whole row can be marked correct at once: the server checks every booking in it again, and if one has changed nothing is recorded.'
          : q.rStatus === 'Verified' ? 'Each booking here was verified as a correct entry. Approving signs the exact version that was verified. Nobody approves a booking they verified.'
            : 'Returned bookings wait for the maker to correct them; a corrected booking comes back for verification.' }));
      card.append(groupPendingNote());
      const paged = r.truncated || rPages.length > 1;
      if (paged) {
        card.append(el('p', { class: 'note warn', role: 'status', text: r.entries ? T('Showing bookings {0}–{1} of {2}, oldest first.', fmtN(r.before + 1), fmtN(r.before + r.entries), fmtN(r.total)) : 'Nothing left on this page: press Previous.' }));
        if (q.rModel || q.rDefect) card.append(el('p', { class: 'hint', text: 'The model and defect filters apply to the page shown. Use Next to see the same model or defect on the next page.' }));
      }
      if (rBehind === null) card.append(earlierUnchecked(() => { q.rOpen = null; go('review'); }));
      else if (rBehind > 0) card.append(el('div', { class: 'note warn', role: 'status' }, el('span', { text: T('New work arrived on an earlier page ({0}). Refresh from the first page to see it.', fmtN(rBehind)) }), ' ',
        el('button', { type: 'button', class: 'btn', text: 'Refresh from the first page', onclick: () => { q.rPages = null; q.rOpen = null; go('review'); } })));
      const pager = el('div', { class: 'row' });
      if (rPages.length > 1) pager.append(el('button', { type: 'button', class: 'btn', text: 'Previous', onclick: () => { rPages.pop(); q.rOpen = null; go('review'); } }));
      if (r.truncated && r.nextAt && r.nextId) pager.append(el('button', { type: 'button', class: 'btn', text: 'Next', onclick: () => { rPages.push({ at: r.nextAt, id: r.nextId }); q.rOpen = null; go('review'); } }));
      if (!groups.length) { card.append(el('p', { class: 'muted', text: 'Nothing here for these filters.' })); if (pager.childNodes.length) card.append(pager); return; }
      const named = ['Date', 'Shift', 'Point', 'Station', 'Model', 'Defect', 'Qty', 'Bookings', ''];
      card.append(el('div', { class: 'scroll' }, el('table', { class: 'summary openers' },
        el('thead', {}, el('tr', {}, named.map((c, i) => c ? el('th', { scope: 'col', class: i === 6 || i === 7 ? 'num' : null, text: c })
          : el('th', { scope: 'col' }, el('span', { class: 'sr-only', text: 'Details' }))))),
        el('tbody', {}, groups.map(g => {
          const open = q.rOpen === g.key;
          const rows = [el('tr', { class: open ? 'open' : null }, el('td', { text: fmtDate(g.productionDate) }), el('td', { text: g.shiftCode }), el('td', { text: g.bookingPoint || '–' }), el('td', { text: g.stationCode }),
            el('td', { text: modelLabel(g.modelId) }), el('td', { class:'defectName', text: defectLabel(g) }),
            el('td', { class: 'num', text: g.unit === 'wheels' ? Tn(g.quantity, '{0} wheel', '{0} wheels') : g.unit === 'operations' ? Tn(g.quantity, '{0} operation', '{0} operations') : Tn(g.quantity, '{0} entry', '{0} entries') }), el('td', { class: 'num', text: fmtN(g.entries.length) }),
            el('td', {}, el('button', { type: 'button', class: 'btn', 'aria-expanded': open ? 'true' : 'false', text: open ? 'Close' : openWord(), onclick: () => { q.rOpen = open ? null : g.key; draw(); } })))];
          labelCells(rows[0], named);
          if (open) rows.push(el('tr', { class: 'drill' }, el('td', { colSpan: 9 }, groupBar(g), cavityLine(g), el('ul', { class: 'list' }, markTwice(g.entries).map(e => reviewEntryCard(g, e))))));
          return rows;
        }).flat()))));
      labelScrolls(card);   // R61 (Astra R60 L1): the table is drawn after the card was built
      if (pager.childNodes.length) card.append(pager);
    }
    draw();
  }

  /** R74 (selected verification and approval): the summary rows of a date range, each with its bookings of EVERY status and counted in
   *  bookings. The Section Incharge's columns: Model, Defect, Total entries, Verified OK, Returned NG, Pending; the HOD's: Model, Defect,
   *  Total, Verified, Approved, Pending approval, Returned (Approved and Pending approval are the two parts of Verified: 18 verified =
   *  15 approved + 3 awaiting). A row opens to its bookings; those this person may decide carry a checkbox labelled by the booking.
   *  The chosen bookings are confirmed together: their numbers and versions are frozen in the confirmation and sent as ONE group
   *  (groupDecide: group number, pending record, receipt check; a retry sends the same number and members). Refresh, filters, paging
   *  or a booking that arrives never add a member or move a chosen one to a newer version: a chosen booking that changed is named
   *  and must be taken out before confirming. Wrong Entry stays one booking at a time, with its reason (reviewEntryCard). */
  const rowSel = key => { const all = S.q.rSel || (S.q.rSel = {}); return all[key] || (all[key] = []); };
  const setRowSel = (key, items) => { (S.q.rSel || (S.q.rSel = {}))[key] = items; };
  function selEligible(e) {
    const me = S.session.userId;
    if (e.createdBy === me) return false;
    return isPlantQm() ? e.status === 'Verified' && e.verifiedBy !== me
      : e.status === 'Submitted' && (e.awaiting == null || e.awaiting === 'verification');
  }
  const rowDefect = defectLabel;
  const entryNo = e => bookingRef(e.submissionId);   // R75 (Astra R74 M3)
  // R75 (Astra R74 L1): a chosen booking keeps its number, the version chosen and its punch time (to name it if it leaves the row)
  const selItem = e => ({ submissionId: e.submissionId, version: e.version, at: e.createdAt || null });
  function selLabel(g, e) {
    return T('Select booking: entry {0}, {1}, booked by {2} at {3}, version {4}', entryNo(e), describe(g.kind, e.payload || {}).title, e.makerName, fmtTime(e.createdAt), e.version);
  }

  async function renderReviewRows(body, c) {
    const q = S.q, hod = isPlantQm(), decision = hod ? 'Approve' : 'Verify';
    const rowsUrl = `/api/register/review/rows?shopId=${q.shopId}&from=${q.rFrom}&to=${q.rTo}`
      + (q.rShift ? `&shift=${encodeURIComponent(q.rShift)}` : '') + (q.rGroup ? `&reviewGroup=${encodeURIComponent(q.rGroup)}` : '');
    // R76 (Astra R75 M2): the range's own filters are on screen BEFORE the rows are read and stay usable when the read is refused
    // (range_too_large says to choose fewer days, one shift or one review group: those controls are here); R75 drew them after the read
    const filters = el('div', { class: 'filters' }, c.f('Shop', c.shop), c.f('From', c.from), c.f('To', c.to), c.f('Show', c.status), c.f('Shift', c.rShift),
      c.groupsCfg.length ? c.f('Review group', c.rGroup) : '');
    body.append(el('section', { class: 'card' }, filters, rangeMovedNote(q, 'rFrom')));
    let r;
    try { r = await call(rowsUrl); }
    catch (x) {
      if (S.view !== 'review' || x.notSent) return;
      body.append(el('section', { class: 'card' }, el('p', { class: 'note bad', role: 'alert', text: x.message })));
      return;
    }
    if (S.view !== 'review') return;
    // Astra R82 M1: a booking ID on two rows of the answer is repeated, whichever row is opened
    markTwice(r.rows.flatMap(g => Array.isArray(g.entries) ? g.entries : []));
    const restartNote = q.rRestart || null; q.rRestart = null;
    // R75 (Astra R74 H2): every count is over all the row's bookings in the range; the bookings themselves come a page at a time
    // (oldest first, a stable cursor), so a row of any size can be worked through: "Show the next bookings of this row"
    // R76 (Astra R75 H2): every page of a row carries the row's digest (each booking's number, version and status). A page whose row
    // no longer has the digest the first page had is not merged: the row changed between the two (a booking left it, another entered
    // it, one was corrected or decided), so it is read again from its first booking ({ restart }). R75 kept the earlier cards and could
    // show a set of bookings the row never held at once, with the right total and no More button
    const loaded = new Map();
    const pageOf = g => loaded.get(g.key) || { entries: g.entries || [], more: !!g.more, next: g.nextAfter || null, digest: g.digest || null };
    async function nextPage(g, cur) {
      const x = await call(`${rowsUrl}&rowKey=${encodeURIComponent(g.key)}&after=${encodeURIComponent(cur.next)}`);
      const row = x && Array.isArray(x.rows) ? x.rows.find(y => y.key === g.key) : null;
      if (cur.digest && (!row || row.digest !== cur.digest)) return { restart: true };
      if (!row) return { ...cur, more: false, next: null };
      // Astra R82 M1 (paging): every booking a page brings is kept, also one whose ID an earlier page showed. Both copies are then
      // marked as repeated (rowDrill) and neither can be decided; R75-R82 dropped the later copy and decided the first
      return { entries: [...cur.entries, ...(Array.isArray(row.entries) ? row.entries : [])], more: !!row.more, next: row.nextAfter || null, digest: cur.digest };
    }
    // the row is read again from its first booking (the pages shown are forgotten, so this happens once): the open row stays open,
    // every choice stays as it was (frozen versions), and the members that changed are named (rowDrill)
    const restartRow = key => {
      if (q.rUpTo) delete q.rUpTo[key];
      q.rRestart = key;
      q.rFocus = 'selStatus';
      go('review');
    };
    // a refresh reads the open row again as far as it was shown, so the bookings chosen there are still on screen.
    // Astra R82 M1 (refresh): how far is the NUMBER of bookings shown ({ id, count }), not the ID of the last one: R76-R82 stopped
    // at the first booking with that ID, so with a repeated ID shown last, page 1 alone was read again, the later copy was gone,
    // nothing was marked repeated and the first copy could be decided again. The ID is still what `through` asks the server for
    const open0 = q.rOpen ? r.rows.find(g => g.key === q.rOpen) : null, upTo = q.rUpTo && open0 ? q.rUpTo[open0.key] : null;
    const upToCount = upTo && Number.isInteger(upTo.count) && upTo.count > 0 ? upTo.count : 0;
    const reached = c => c.entries.length >= upToCount;
    const sameId = (x, y) => String(x).toLowerCase() === String(y).toLowerCase();
    let shortNote = null;
    if (open0 && upToCount) {
      let cur = pageOf(open0), n = 0;
      // R79 (Astra R78 M2): the row is read again up to the booking shown last in ONE request (through), with the same digest check
      // as page by page; R78 read up to 50 further pages one after another, each re-reading the whole range on the server. A server
      // that does not know `through` answers its first page: the pages are then read on, as before
      if (cur.more && cur.next && !reached(cur)) {
        const x = await call(`${rowsUrl}&rowKey=${encodeURIComponent(open0.key)}&through=${encodeURIComponent(upTo.id)}`);
        if (S.view !== 'review') return;
        const row = x && Array.isArray(x.rows) ? x.rows.find(y => y.key === open0.key) : null;
        if (cur.digest && (!row || row.digest !== cur.digest)) { restartRow(open0.key); return; }
        // a server that knows `through` answers more than the first page: that one answer is the whole re-read, capped at the same
        // 51 pages as before, so no page is read after it; only a first-page answer falls back to the loop.
        // (Astra R82 M1, refresh) `through` is asked only when the first page holds fewer bookings than were shown, so only an answer
        // LONGER than the first page shows that the server knows it. An answer as long as the first page is read on page by page,
        // whether it comes from a server that ignores `through` or one that stopped at an earlier copy on the first page; the ID
        // appearing in it proves nothing (R82 bba52a9 took it as proof and stopped after page 1 of an older server). A longer
        // answer that ends at a booking with that ID short of the count stopped at an earlier copy of a repeated ID: it is kept and
        // the pages are read on from it, within the same bound. One that ends elsewhere short of the count is the capped re-read
        // (51 pages), and no page is read after it, as before
        if (row && Array.isArray(row.entries) && row.entries.length >= cur.entries.length) {
          const knew = row.entries.length > cur.entries.length;
          const last = row.entries[row.entries.length - 1];
          cur = { entries: row.entries, more: !!row.more, next: row.nextAfter || null, digest: cur.digest };
          if (reached(cur) || (knew && !(last && sameId(last.submissionId, upTo.id)))) n = ROW_PAGES_AGAIN;
        }
      }
      while (cur.more && cur.next && !reached(cur) && n++ < ROW_PAGES_AGAIN) {
        const nx = await nextPage(open0, cur);
        if (S.view !== 'review') return;
        if (nx.restart) { restartRow(open0.key); return; }
        cur = nx;
      }
      if (S.view !== 'review') return;
      loaded.set(open0.key, cur);
      // R76 (Astra R75 M3): the page shown last before the refresh could not be read again within the bound: said as such, and
      // nothing is called changed because of it (the chosen bookings are looked up by number below)
      if (!reached(cur) && cur.more) shortNote = T('Before Refresh this row was shown further than the {0} bookings read again now. Press Show the next bookings of this row to continue. Your choices are kept, and none of them is said to have changed because of this.', fmtN(cur.entries.length));
    }
    // R76 (Astra R75 M3): the open row's chosen bookings are looked up by number, as the range holds them now, whatever pages are
    // loaded: R75 called a chosen booking changed when it was only beyond the pages read again (52 pages of one booking, or 5,100
    // bookings at the usual page size)
    const asked = new Set(), resolved = new Map();
    // R79 (Astra R78 M4): a lookup refused because this person's access changed says the server's own sentence (sign in again)
    let resolveFailed = false, resolveDenied = null;
    const sel0 = open0 ? rowSel(open0.key) : [];
    if (sel0.length) {
      // R77 (Astra R76 M1): every choice looked up is judged by this lookup, whether it answered or failed
      for (const i of sel0) asked.add(String(i.submissionId).toLowerCase());
      try {
        const x = await call('/api/register/review/rows/resolve', { method: 'POST', body: { shopId: q.shopId, from: q.rFrom, to: q.rTo, shift: q.rShift || null, reviewGroup: q.rGroup || null,
          selected: sel0.map(i => i.submissionId) } });
        if (x && typeof x === 'object' && Array.isArray(x.entries)) {
          // R79 (Astra R78 M1): one answer per booking; the same booking answered twice in different ways (another row, version or
          // details) is no answer at all: every choice is then unknown and Confirm stays off (Press Refresh)
          for (const y of x.entries) {
            if (!(y && typeof y.rowKey === 'string' && y.entry && typeof y.entry.submissionId === 'string')) continue;
            const id = y.entry.submissionId.toLowerCase(), had = resolved.get(id);
            if (had && (had.rowKey !== y.rowKey || had.entry.version !== y.entry.version || !sameDetails(had.entry, y.entry) || selEligible(had.entry) !== selEligible(y.entry))) resolveFailed = true;
            else if (!had) resolved.set(id, y);
          }
        } else resolveFailed = true;
      } catch (x) {
        if (x.notSent) return;
        resolveFailed = true;
        if (x.status === 403 && x.code === 'access_changed') resolveDenied = x.message;
      }
      if (S.view !== 'review') return;
    }
    const models = [...new Set(r.rows.map(g => g.modelId).filter(Boolean))];
    const defects = [...new Set(r.rows.map(g => g.defect))].sort();
    if (q.rModel && !models.some(m => String(m) === String(q.rModel))) q.rModel = null;
    if (q.rDefect != null && !defects.includes(q.rDefect)) q.rDefect = null;
    const model = el('select', { onchange: e => { q.rModel = e.target.value || null; draw(); } }, el('option', { value: '', text: 'All models' }), models.map(m => el('option', { value: m, text: modelLabel(m), selected: String(m) === String(q.rModel) })));
    const defect = el('select', { onchange: e => { q.rDefect = e.target.value || null; draw(); } }, el('option', { value: '', text: 'All defects' }), defects.map(d => el('option', { value: d, text: d || '–', selected: d === q.rDefect })));
    filters.append(c.f('Model', model), c.f('Defect', defect));
    const card = el('section', { class: 'card', 'aria-labelledby': 'rsTitle' });
    body.append(card);
    if (hod) { await hodResolutionsWaiting(body); await amendmentsWaiting(body, r.watermark); }
    else if (S.ctx.registerRole === 'QualityManager') await reworkAwaitingOutcome(body);
    const heldForReview=new Set();
    const cols = hod ? [['total', 'Total'], ['verified', 'Verified'], ['approved', 'Approved'], ['awaitingApproval', 'Pending approval'], ['returned', 'Returned']]
      : [['total', 'Total entries'], ['verified', 'Verified OK'], ['returned', 'Returned NG'], ['pendingVerification', 'Pending']];
    function draw() {
      const rows = r.rows.filter(g => (!q.rModel || String(g.modelId) === String(q.rModel)) && (!q.rDefect || g.defect === q.rDefect));
      const waiting = rows.reduce((a, g) => a + (hod ? g.awaitingApproval : g.pendingVerification), 0);
      card.replaceChildren(el('h2', { id: 'rsTitle', text: T(hod ? 'Verified bookings to approve, by model and defect ({0})' : 'Bookings to verify, by model and defect ({0})', fmtN(waiting)) }),
        el('p', { class: 'muted', text: hod
          ? 'Each row counts bookings. Verified counts every booking the Section Incharge confirmed: Approved and Pending approval are its two parts. Open a row, choose the verified bookings to approve and confirm them together. Only verified bookings can be approved.'
          : 'Each row counts bookings. Open a row, tick the bookings you checked against the wheels and confirm them together. Return a wrong booking on its own with its reason. Leave a booking you could not check unticked: it stays pending.' }));
      const links131=productionLinks131(q.shopId); if(links131)card.append(links131);
      if(confirmedRules()&&!hod){
        const productions=rows.filter(g=>g.kind==='Production');
        const compare=comparisons131(productions.flatMap(g=>pageOf(g).entries.filter(e=>entryKnown(e,g)).map(e=>({kind:g.kind,p:e.payload,day:g.productionDate,shift:g.shiftCode,status:e.status}))),
          r.partial||productions.some(g=>pageOf(g).more||pageOf(g).entries.length!==g.total||pageOf(g).entries.some(e=>!entryKnown(e,g))));
        if(compare)card.append(compare);
        const groupRows=rows.filter(g=>['Rejection','Rework'].includes(g.kind));
        const data=groupRows.flatMap(g=>pageOf(g).entries.map(e=>({
          g,e,id:e.submissionId,kind:g.kind,status:e.status,outcome:e.reworkOutcome,p:e.payload,qty:e.quantity
        })));
        const incomplete=r.partial||groupRows.some(g=>pageOf(g).more||pageOf(g).entries.length!==g.total)||
          data.some(a=>!entryKnown(a.e,a.g)||(a.outcome&&(a.e.outcomeBinding!=='booking'||a.e.outcomeBoundVersion!==a.e.version))||q.rTwice?.[twiceKey(a.g.key)]?.has(a.id.toLowerCase()));
        card.append(summary131(data,incomplete,true,a=>{
          q.rOpen=a.g.key; q.rFocus='card-'+a.id;draw();
          document.getElementById(q.rFocus||'card-'+a.id)?.scrollIntoView({block:'center'});
        },[q.rFrom+' – '+q.rTo,q.rShift||tr('All'),[...new Set(groupRows.map(g=>g.stationCode))].join(' / ')||tr('All'),q.shopId?displayShop(q.shopId):tr('All')],heldForReview));
        if(!r.partial&&[...groupRows,...productions].some(g=>pageOf(g).more)){
          const load=el('button',{type:'button',class:'btn',text:'Load all for verification',onclick:async()=>{
            load.disabled=true;
            try{
              const pending=new Map();
              for(const g of [...groupRows,...productions]){
                let pg=pageOf(g);
                while(pg.more){
                  if(!pg.next||!pg.digest||!load.isConnected)throw Error();
                  const part=await nextPage(g,pg);
                  if(part.restart||part.entries.length<=pg.entries.length||part.entries.length>g.total)throw Error();
                  pg=part;
                }
                pending.set(g.key,pg);
              }
              if(!load.isConnected)return;
              for(const [key,pg] of pending)loaded.set(key,pg);
              markTwice([...groupRows,...productions].flatMap(g=>pageOf(g).entries));draw();
            }catch{if(load.isConnected){load.disabled=false;toast('List changed or unavailable. Refresh before deciding.');}}
          }});
          card.append(load);
        }
      }
      card.append(groupPendingNote());
      // R74: read the rows again; the open row and every selection stay as they are (nothing is added or moved to a newer version)
      card.append(el('div', { class: 'row' }, el('button', { type: 'button', class: 'btn', id: 'rowsRefresh', text: 'Refresh', onclick: () => { q.rFocus = 'rowsRefresh'; go('review'); } }),
        el('span', { class: 'muted', text: T('Read at {0}', fmtTime(r.readAt)) })));
      if (r.partial) card.append(el('p', { class: 'note warn', role: 'status', text: T('This range holds {0} bookings; these rows count only the oldest {1}, so they are not the totals. Choose fewer days or one shift to count every booking.', fmtN(r.inRange), fmtN(r.bookings)) }));
      // R79 (Astra R78 L1): the row that was open is no longer in this range (its bookings were corrected into other rows, decided out of
      // it, voided or moved outside the range) while choices made in it are kept: said, with a way to clear them. R78 kept them silently
      const gone = q.rOpen && !r.rows.some(g => g.key === q.rOpen) && rowSel(q.rOpen).length ? q.rOpen : null;
      if (gone) card.append(el('div', { class: 'note warn', role: 'alert', id: 'rowGone' },
        el('span', { text: Tn(rowSel(gone).length, 'The row you had open is no longer in this range: its bookings were corrected into other rows, decided, voided or moved outside the range. The {0} booking you chose in it cannot be confirmed. Clear it, then choose again from the rows shown.', 'The row you had open is no longer in this range: its bookings were corrected into other rows, decided, voided or moved outside the range. The {0} bookings you chose in it cannot be confirmed. Clear them, then choose again from the rows shown.') }), ' ',
        el('button', { type: 'button', class: 'btn', id: 'rowGoneClear', text: 'Clear these choices', onclick: () => { setRowSel(gone, []); q.rOpen = null; q.rFocus = 'rowsRefresh'; draw(); } })));
      if (!rows.length) { card.append(el('p', { class: 'muted', text: 'Nothing here for these filters.' })); focusAfter(); return; }
      const head = ['Date', 'Shift', 'Point', 'Model', 'Defect', ...cols.map(x => x[1]), ''];
      card.append(el('div', { class: 'scroll' }, el('table', { class: 'summary rows openers' },
        el('thead', {}, el('tr', {}, head.map((h, i) => el('th', { scope: 'col', class: i >= 5 && i < head.length - 1 ? 'num' : null, text: h })))),
        el('tbody', {}, rows.map(g => {
          const open = q.rOpen === g.key;
          const out = [el('tr', { class: open ? 'open' : null }, el('td', { text: fmtDate(g.productionDate) }), el('td', { text: g.shiftCode }), el('td', { text: g.bookingPoint || g.stationCode }),
            el('td', { text: modelLabel(g.modelId) }), el('td', { text: rowDefect(g) }), cols.map(([k]) => el('td', { class: 'num', text: fmtN(g[k]) })),
            el('td', {}, el('button', { type: 'button', class: 'btn', id: 'open-' + g.key, 'aria-expanded': open ? 'true' : 'false', 'aria-controls': open ? 'rowDrill' : null, 'aria-label': T(open ? 'Close the bookings of {0}, {1}' : 'Open the bookings of {0}, {1}', modelLabel(g.modelId), rowDefect(g)),
              // R76 (Astra R75 M3): a row with bookings already chosen is read again on opening, so its choices are looked up by number
              text: open ? 'Close' : openWord(), onclick: () => { q.rOpen = open ? null : g.key; q.rFocus = 'open-' + g.key; if (!open && rowSel(g.key).length) go('review'); else draw(); } })))];
          labelCells(out[0], head);
          return out;
        }).flat()))));
      // R74: the open row's bookings sit below the table, not inside its sideways-scrolling box, so every card and checkbox is
      // fully on screen at phone and tablet widths whatever the table's scroll position
      const openG = rows.find(g => q.rOpen === g.key);
      if (openG) { const pg = pageOf(openG); card.append(el('section', { class: 'rowdrill', id: 'rowDrill', 'aria-labelledby': 'drillTitle' }, rowDrill({ ...openG, entries: pg.entries }, pg))); }
      labelScrolls(card);
      focusAfter();
    }
    // a focus asked for is taken by the render that shows it (an earlier render still drawing into a replaced screen leaves it)
    function focusAfter() {
      const t = q.rFocus && document.getElementById(q.rFocus);
      if (t && t.isConnected) { q.rFocus = null; t.focus(); }
    }
    const twiceKey = key => [q.shopId, q.rFrom, q.rTo, q.rShift || '', q.rGroup || '', key].join('|');
    // Astra R82 (low): the card of entry n: 'card-<id>', and 'card-<id>-2', -3 ... for later copies of a repeated booking
    const cardId = (list, n) => { const k = String(list[n].submissionId).toLowerCase(), c = list.slice(0, n).filter(x => String(x.submissionId).toLowerCase() === k).length; return 'card-' + list[n].submissionId + (c ? '-' + (c + 1) : ''); };
    function rowDrill(g0, pg) {
      const box = el('div', { class: 'selbox' });
      const sel = rowSel(g0.key);
      // R79 (Astra R78 M1): a card the lookup answered for the same row, at the same version and with the same booking details is shown
      // as the lookup has it (its later state, e.g. a rework result recorded since); any other card stays as read and is judged below
      const fresher = e => { const y = resolved.get(String(e.submissionId).toLowerCase()); return y && !resolveFailed && y.rowKey === g0.key && y.entry.version === e.version && sameDetails(e, y.entry) ? y.entry : e; };
      const g = { ...g0, entries: g0.entries.map(fresher) };
      // Astra R82 (seventh review) M1: a hold that came only from the remembered set (below) is taken off the card first, so a read of
      // the whole row judges every card afresh; markTwice then marks again whatever this answer itself repeats
      for (const e of g.entries) if (heldByMemory.has(e)) { heldByMemory.delete(e); twice.delete(e); }
      // Astra R82 M1: the open row as shown (its further pages too) against every other row of the answer
      markTwice([...r.rows.filter(x => x.key !== g0.key).flatMap(x => Array.isArray(x.entries) ? x.entries : []), ...g.entries]);
      // Astra R82 M2: an ID found repeated in this row stays repeated until a read that covers it again shows it once: the whole row
      // (no further page; since the seventh review no Refresh short of that, see below). A capped Refresh (51 pages of a longer row) read
      // only part of it, and R82 then let the first copy be decided again
      const known = q.rTwice || (q.rTwice = {}), lower = x => String(x).toLowerCase();
      const tk = twiceKey(g0.key);   // these filters and this row only
      const before = known[tk] instanceof Set ? known[tk] : new Set();
      // Astra R82 (seventh review) M1: only a read of the WHOLE row (no further page) shows the ID once. A Refresh that read as many
      // bookings as were shown proves nothing: the row may have grown, moving the later copy to the next page ([A,B,C,A,E] read to
      // 4, then [A,B,C,D,A,E] read to 4 released A in R82)
      // Astra R82 (eighth review) M3: and only a whole row that ADDS UP: its last page has arrived and the bookings read are exactly
      // the row's declared total. A last page short of that total (the row says 6, the pages hold [A,B,C,D]) contradicts itself:
      // the hold stays and Refresh is asked for (R82 released A on such an answer, with or without through)
      const counted = Number.isInteger(g0.total) && g0.total >= 0 && g.entries.length === g0.total;
      const covered = !pg.more && counted, contradicts = !pg.more && !counted;
      if (!covered) for (const e of g.entries) if (before.has(lower(e.submissionId)) && !twice.has(e)) { twice.add(e); heldByMemory.add(e); }
      const seen = new Set(g.entries.filter(e => twice.has(e)).map(e => lower(e.submissionId)));
      known[tk] = covered ? seen : new Set([...before, ...seen]);
      // Astra R82 follow-up M2: a chosen booking whose ID is known to be repeated in this row is held whether or not a copy of it is
      // on screen: after a capped Refresh both copies may lie beyond the 51 pages, and the choice was then judged by the lookup alone
      const heldIds = known[tk];      const byId = new Map(g.entries.map(e => [e.submissionId, e]));
      const eligible = g.entries.filter(e => selEligible(e) && !twice.has(e));
      // R76 (Astra R75 M3): a chosen booking is judged by its number as looked up for this screen (resolved), else by its card;
      // one neither looked up nor on screen is said as not checked (Refresh), never as changed
      // R77 (Astra R76 M1): a choice that was looked up is judged by the lookup FIRST, card or no card: absent from it (or in another
      // row) it has gone, whatever card is still on screen; R76 let a visible card override that newer answer. A card that disagrees
      // with the lookup (another version, no longer decidable) is said as changed too. When the lookup failed, the choice is not
      // judged here at all: Press Refresh
      const stateOf = i => {
        const id = String(i.submissionId).toLowerCase(), y = resolved.get(id), card = byId.get(i.submissionId);
        if (heldIds.has(id)) return { why: 'twice' };
        if (asked.has(id)) {
          if (resolveFailed) return { why: 'unknown' };
          if (!y || y.rowKey !== g.key) return { why: 'gone' };
          // R78 (Astra R77 M1): a card on screen that disagrees with the lookup (another version, or decidable on one and not the
          // other) makes the choice CHANGED, with both versions said. R77 returned the card here, so a v1 card beside a lookup
          // that said v2 kept a v1 choice confirmable
          if (card && (card.version !== y.entry.version || selEligible(card) !== selEligible(y.entry))) return { e: y.entry, card, why: 'disagree' };
          // R79 (Astra R78 M1): at the SAME version, a card whose booking details (wheels, payload, maker, booking time) differ from
          // the lookup's is disputed: Confirm stays off and the choice is said as such. R78 compared only version and decidability
          if (card && !sameDetails(card, y.entry)) return { e: y.entry, card, why: 'conflict' };
          return { e: y.entry };
        }
        if (card) return { e: card };
        return { why: 'unknown' };
      };
      const judged = sel.map(i => ({ i, s: stateOf(i) }));
      // R79 (Astra R78 L1): a choice taken out because the card on screen is out of date (another version, or other details) reads the
      // list again, so the card shown next is the corrected entry; R78 drew the same old card again and said "choose it again"
      const takenOut = out => { q.rFocus = 'selStatus'; if (out.some(i => { const w = (stateById.get(i.submissionId) || {}).why; return w === 'disagree' || w === 'conflict'; })) go('review'); else draw(); };
      const unknown = judged.filter(x => x.s.why === 'unknown').map(x => x.i);
      const stale = judged.filter(x => x.s.why === 'twice' || x.s.why === 'gone' || x.s.why === 'disagree' || x.s.why === 'conflict' || (x.s.e && (x.s.e.version !== x.i.version || !selEligible(x.s.e)))).map(x => x.i);
      const stateById = new Map(judged.map(x => [x.i.submissionId, x.s]));
      // R77 (Astra R76 H2): the confirmation is built from the entry judged for EVERY frozen choice, at exactly its version (the
      // lookup's answer, or its card): its wheels, its booking and its maker. R76 counted only the cards on screen, so 52 pages of
      // one booking each read as "1 bookings, 0 wheels". A choice without those details keeps Confirm off
      const members = new Map();
      // R78 (Astra R77 M1, M2): only an entry that is not disputed and passes the member check for THIS choice and this row's kind
      for (const x of judged) if (x.s.e && !x.s.why && x.s.e.version === x.i.version && selEligible(x.s.e) && memberKnown(x.s.e, x.i, g)) members.set(x.i.submissionId, x.s.e);
      const missing = sel.filter(i => !members.has(i.submissionId) && !stale.includes(i) && !unknown.includes(i));
      box.append(el('p', { class: 'meta', id: 'drillTitle', text: T('{0} · shift {1} · {2} · {3} · {4}', fmtDate(g.productionDate), g.shiftCode, g.bookingPoint || g.stationCode, modelLabel(g.modelId), rowDefect(g)) }),
        el('p', { class: 'meta', text: hod ? T('{0} bookings: {1} verified ({2} approved, {3} awaiting approval), {4} returned, {5} not verified yet.', fmtN(g.total), fmtN(g.verified), fmtN(g.approved), fmtN(g.awaitingApproval), fmtN(g.returned), fmtN(g.pendingVerification))
          : T('{0} bookings: {1} verified OK, {2} returned NG, {3} pending.', fmtN(g.total), fmtN(g.verified), fmtN(g.returned), fmtN(g.pendingVerification)) }));
      if (g.otherRoute) box.append(el('p', { class: 'meta', text: Tn(g.otherRoute, '{0} booking waits for another HOD (HOD resolution); it is not in these columns.', '{0} bookings wait for another HOD (HOD resolution); they are not in these columns.') }));
      if (g.approvedUnverified) box.append(el('p', { class: 'meta', text: Tn(g.approvedUnverified, '{0} booking was approved without a verification (one-level workflow).', '{0} bookings were approved without a verification (one-level workflow).') }));
      // R75 (Astra R74 M2): an HOD's month-end correction approved directly by another HOD, by its recorded route: outside the columns
      if (g.approvedDirectHod) box.append(el('p', { class: 'meta', text: Tn(g.approvedDirectHod, '{0} booking was corrected by an HOD after month-end and approved directly by another HOD (no Section Incharge verification); it is not in these columns.', '{0} bookings were corrected by an HOD after month-end and approved directly by another HOD (no Section Incharge verification); they are not in these columns.') }));
      box.append(el('p', { id: 'selStatus', class: 'selcount', role: 'status', tabIndex: -1, text: pg.more
        ? T(hod ? 'Selected: {0} of {1} bookings you can approve among the {2} shown of this row.' : 'Selected: {0} of {1} bookings you can verify among the {2} shown of this row.', fmtN(sel.length), fmtN(eligible.length), fmtN(g.entries.length))
        : T(hod ? 'Selected: {0} of {1} bookings you can approve in this row.' : 'Selected: {0} of {1} bookings you can verify in this row.', fmtN(sel.length), fmtN(eligible.length)) }));
      if (q.rLast && q.rLast.key === g.key) box.append(el('p', { id: 'selResult', class: 'note ' + (q.rLast.state === 'recorded' ? 'ok' : 'warn'), tabIndex: -1, text: q.rLast.text }));
      if (stale.length) box.append(el('div', { class: 'note warn', role: 'alert' },
        el('span', { text: Tn(stale.length, '{0} booking you chose has changed, was decided or is no longer yours to decide. It stays at the version you chose, never a newer one: take it out before confirming.',
          '{0} bookings you chose have changed, were decided or are no longer yours to decide. They stay at the versions you chose, never newer ones: take them out before confirming.') }),
        // R75 (Astra R74 L1): each one by the reference and version it was chosen at, with what changed, beside its own removal
        el('ul', { class: 'stale' }, stale.map(i => {
          const s = stateById.get(i.submissionId) || {}, e = s.e || null, ref = bookingRef(i.submissionId);
          const why = s.why === 'twice' ? tr(CHOSEN_TWICE)
            : !e ? tr('no longer in this row: corrected into another row, voided, or out of this range')
            // R78 (Astra R77 M1): the version chosen (above), the version on screen and the version the register now holds
            // R79 (Astra R78 L1): Take out reads the list again, so the corrected entry is what is then shown and can be chosen
            : s.why === 'disagree' ? (s.card.version !== e.version ? T('This screen shows version {0}. The register now holds version {1}. Take this booking out (the list is then read again), check the corrected entry and choose it again.', s.card.version, e.version) : tr('decided meanwhile, or no longer yours to decide'))
            : s.why === 'conflict' ? T('The details on this screen differ from the register\'s for the same version {0}. Take this booking out; the list is read again, then check the entry and choose it again.', e.version)
            : e.version !== i.version ? T('now at version {0}', e.version) : tr('decided meanwhile, or no longer yours to decide');
          return el('li', {}, el('span', { text: T('Booking {0}, version {1}', ref, i.version) + (i.at ? ' · ' + T('punched at {0}', fmtTimeSec(i.at)) : '') + ' — ' + why }), ' ',
            el('button', { type: 'button', class: 'btn', 'aria-label': T('Take booking {0} out of the selection', ref), text: 'Take out',
              onclick: () => { setRowSel(g.key, rowSel(g.key).filter(x => x.submissionId !== i.submissionId)); takenOut([i]); } }));
        })),
        el('button', { type: 'button', class: 'btn', text: 'Take the changed bookings out', onclick: () => { setRowSel(g.key, sel.filter(i => !stale.includes(i))); takenOut(stale); } })));
      // R76 (Astra R75 H2, M3): the row was read again from its first booking; the page shown before Refresh was not read again
      if (restartNote === g.key) box.append(el('p', { class: 'note warn', role: 'status', id: 'rowRestarted',
        text: 'This row changed while its bookings were being shown (a booking was corrected, decided, added or taken out), so it was read again from its first booking. Your choices are kept at the versions you chose; any that changed are listed here.' }));
      if (shortNote) box.append(el('p', { class: 'note', role: 'status', text: shortNote }));
      if (contradicts) box.append(el('p', { class: 'note warn', role: 'status', id: 'rowShort',
        text: T('This row counts {0} bookings, but {1} were read. Bookings found repeated earlier stay held until the row is read in full: press Refresh.', fmtN(g0.total), fmtN(g.entries.length)) }));
      if (unknown.length && resolveDenied) box.append(el('p', { class: 'note bad', role: 'alert', id: 'accessChanged', text: resolveDenied }));
      else if (unknown.length) box.append(el('p', { class: 'note warn', role: 'status', text: resolveFailed
        ? Tn(unknown.length, '{0} booking you chose could not be checked just now and is not shown here. It is kept as you chose it. Press Refresh before confirming.', '{0} bookings you chose could not be checked just now and are not shown here. They are kept as you chose them. Press Refresh before confirming.')
        : Tn(unknown.length, '{0} booking you chose is not shown here and was not checked on this screen. It is kept as you chose it. Press Refresh before confirming.', '{0} bookings you chose are not shown here and were not checked on this screen. They are kept as you chose them. Press Refresh before confirming.') }));
      const bar = el('div', { class: 'row groupbar' });
      const free = eligible.filter(e => !sel.some(i => i.submissionId === e.submissionId));
      const room = GROUP_MAX - sel.length;
      if (free.length && room > 0) bar.append(el('button', { type: 'button', class: 'btn', text: free.length <= room ? T('Select all {0} you can decide', fmtN(free.length)) : T('Select the next {0}', fmtN(room)),
        onclick: () => { setRowSel(g.key, [...sel, ...free.slice(0, room).map(selItem)]); q.rFocus = 'selStatus'; draw(); } }));
      if (sel.length) bar.append(el('button', { type: 'button', class: 'btn', text: 'Clear selection', onclick: () => { setRowSel(g.key, []); q.rFocus = 'selStatus'; draw(); } }));
      if (sel.length && !gpHasLocks()) bar.append(el('p', { class: 'note warn', role: 'status', text: GROUP_PAUSED }));
      else if (sel.length) bar.append(el('button', { type: 'button', class: 'btn ok', id: 'selConfirm', disabled: stale.length > 0 || unknown.length > 0 || missing.length > 0 || members.size !== sel.length,
        text: T(hod ? 'Approve the selected ({0})…' : 'Correct Entry for the selected ({0})…', fmtN(sel.length)), onclick: () => confirmSelected(g, members) }));
      if (missing.length) bar.append(el('p', { class: 'note warn', role: 'status', id: 'selMissing', text: Tn(missing.length, '{0} booking you chose could not be shown in full (its wheels, booking or maker), so it cannot be confirmed yet. Press Refresh.', '{0} bookings you chose could not be shown in full (their wheels, booking or maker), so they cannot be confirmed yet. Press Refresh.') }));
      box.append(bar);
      if (room <= 0) box.append(el('p', { class: 'note', text: T('One confirmation takes at most {0} bookings. Confirm these, then choose the next ones.', fmtN(GROUP_MAX)) }));
      const list = el('ul', { class: 'list' });
      const boxed = new Set();   // Astra R82 M1 (paging): one box per booking number, even when two cards repeat it
      for (const [n, e] of g.entries.entries()) {
        const li = reviewEntryCard(g, e);
        li.id = cardId(g.entries, n); li.tabIndex = -1;   // Astra R82 (low): a repeated booking's second card has its own id
        const chosen = sel.some(i => i.submissionId === e.submissionId);
        const key = String(e.submissionId).toLowerCase();
        if (((selEligible(e) && !twice.has(e)) || chosen) && !boxed.has(key)) {
          boxed.add(key);
          const id = 'sel-' + e.submissionId;
          const cb = el('input', { type: 'checkbox', id, checked: chosen, disabled: !chosen && room <= 0,
            onchange: ev => {
              const cur = rowSel(g.key).filter(i => i.submissionId !== e.submissionId);
              setRowSel(g.key, ev.target.checked ? [...cur, selItem(e)] : cur);
              q.rFocus = id; draw();
            } });
          li.prepend(el('div', { class: 'selpick' }, cb, el('label', { for: id, text: selLabel(g, e) })));
        }
        list.append(li);
      }
      box.append(list);
      // R75 (Astra R74 H2): the rest of the row, a page at a time
      if (pg.more && pg.next) {
        const btn = el('button', { type: 'button', class: 'btn', id: 'rowMore', text: T('Show the next bookings of this row ({0} not shown yet)', fmtN(Math.max(0, g.total - g.entries.length))) });
        btn.onclick = async () => {
          btn.disabled = true;
          const visit = S.visit;
          try {
            const cur = await nextPage(g, pageOf(g));
            if (S.visit !== visit || S.view !== 'review') return;
            if (cur.restart) { restartRow(g.key); return; }   // R76 (Astra R75 H2)
            loaded.set(g.key, cur);
            const last = cur.entries[cur.entries.length - 1];
            if (last) (q.rUpTo || (q.rUpTo = {}))[g.key] = { id: last.submissionId, count: cur.entries.length };   // Astra R82 M1 (refresh)
            const first = cur.entries[g.entries.length];
            q.rFocus = first ? cardId(cur.entries, g.entries.length) : 'selStatus';
            draw();
          } catch (x) { btn.disabled = false; if (!x.notSent) toast(x.message); }
        };
        box.append(el('div', { class: 'row' }, btn));
      }
      return box;
    }
    async function confirmSelected(g, members) {
      // frozen HERE: exactly these numbers and versions are shown in the confirmation and sent; nothing is added or updated after
      const items = rowSel(g.key).map(i => ({ submissionId: i.submissionId, version: i.version }));
      // Astra R82 follow-up M2: checked again at the moment of confirming, against the IDs known to be repeated in this row (a copy
      // on screen or not): such a booking is never sent as a member
      const held = (q.rTwice || {})[twiceKey(g.key)];
      if (items.some(i => !members.has(i.submissionId) || (held instanceof Set && held.has(String(i.submissionId).toLowerCase())))) {
        q.rLast = { key: g.key, state: 'notSent', text: tr(CHOSEN_TWICE_NOT_SENT) }; q.rFocus = 'selResult'; draw(); return;
      }
      const out = await groupDecide(g, decision, items, members);
      if (!out || out.state === 'cancelled' || out.state === 'notSent') { if (out && out.text) q.rLast = { key: g.key, state: 'notSent', text: out.text }; q.rFocus = out && out.text ? 'selResult' : 'selConfirm'; draw(); return; }
      // decided, refused (nothing decided: a fresh selection) or pending (the tablet keeps the group with its frozen members until it is
      // confirmed): the selection is finished either way
      setRowSel(g.key, []);
      q.rLast = { key: g.key, state: out.state, text: out.text };
      q.rFocus = 'selResult';
      go('review');
    }
    draw();
  }

  /** R59 revised (plant rule, 7 Dec): Correct Entry (Section Incharge) or approval (HOD) for every booking of an open row at once.
   *  The ids and versions are frozen when the row is drawn; the server checks each one again and records each booking's own decision,
   *  all or nothing. Bookings this person made (or verified, for approval) are left out and named. A retry of the same frozen list
   *  sends the same group number, so a lost answer is never recorded twice. */
  function groupBar(g) {
    if (!twoLevel()) return '';
    const me = S.session.userId;
    const verify = q => q.status === 'Submitted', approve = q => q.status === 'Verified' && isPlantQm();
    const kind = g.entries.some(verify) ? 'Verify' : g.entries.some(approve) ? 'Approve' : null;
    if (!kind) return '';
    // Astra R82 M1: a booking whose ID is repeated in the answer is never a member of a group
    const repeated = g.entries.filter(e => twice.has(e)).length;
    const fits = e => !twice.has(e) && (kind === 'Verify' ? verify(e) : approve(e)) && e.createdBy !== me && !(kind === 'Approve' && e.verifiedBy === me);
    const all = g.entries.filter(fits).map(e => ({ submissionId: e.submissionId, version: e.version }));
    // R60 (Astra R59 M2): the server takes at most GROUP_MAX bookings in one group. A larger row is offered as explicit batches
    // (the oldest first, as listed), with the number still left after this batch.
    const items = all.slice(0, GROUP_MAX), rest = all.length - items.length;
    const left = g.entries.length - all.length - repeated;
    const bar = el('div', { class: 'row groupbar' });
    if (repeated) bar.append(el('p', { class: 'note warn', role: 'status', text: Tn(repeated, REPEATED_ONE, REPEATED_MANY) }));
    // R62 (Astra R61 H3): without Web Locks no new group is signed here; each booking is decided on its own below
    if (items.length && !gpHasLocks()) bar.append(el('p', { class: 'note warn', role: 'status', text: GROUP_PAUSED }));
    else if (items.length) bar.append(el('button', { type: 'button', class: 'btn ok', onclick: () => groupDecide(g, kind, items),
      text: rest ? T(kind === 'Verify' ? 'Correct Entry for the next {0} bookings' : 'Approve the next {0} bookings', fmtN(items.length))
        : Tn(items.length, kind === 'Verify' ? 'Correct Entry for this booking' : 'Approve this booking', kind === 'Verify' ? 'Correct Entry for all {0} bookings' : 'Approve all {0} bookings') }));
    if (rest) bar.append(el('p', { class: 'note warn', role: 'status', text: T('This row has {0} bookings to decide; one group takes at most {1}. {2} remain after this batch: open the row again for the next batch.', fmtN(all.length), fmtN(GROUP_MAX), fmtN(rest)) }));
    if (left) bar.append(el('p', { class: 'note', text: Tn(left, '{0} booking in this row is not included (you made or verified it, or it is not waiting for you): decide it below.', '{0} bookings in this row are not included (you made or verified them, or they are not waiting for you): decide them below.') }));
    return bar;
  }

  /** R60 (Astra R59 H7): a group decision is kept on this tablet (its number and its frozen list of bookings and versions) from
   *  before it is sent until the server answers it. A lost answer, a server error (5xx) or a reload leaves it pending: the screen
   *  says confirmation is pending, never "nothing was decided", and the same group is sent again (the server answers a recorded
   *  group from its record) before this person decides anything else. Only an answer that refuses the group clears it.
   *  R61 (Astra R60 H1): or a receipt for exactly this group (its number, decision and frozen membership). */
  const GROUP_MAX = 200;
  // R75 (Astra R74 H2): at most this many further pages of a row are read again on a refresh (then "Show the next bookings" continues)
  const ROW_PAGES_AGAIN = 50;
  const GP_KEY = uid => 'qr-reg-group-pending:' + uid;
  // R62 (Astra R61 H3): a damaged record is never overwritten or deleted: once settled (or set aside by the person) its exact text
  // is moved to an archive key of its own, kept on this tablet as evidence. R66 (Astra R65 M7): `t` is the time and 128 random bits
  // (gpArchiveKey), and a key that exists is never written (gpArchiveWrite)
  const GP_DAMAGED = (uid, t) => `qr-reg-group-damaged:${uid}:${t}`;
  // R61 (Astra R60 H2): the slot is one per signer and shared by every tab of this browser. It is reserved, read and cleared under
  // one Web Lock per signer (as the rebook requests are), so a tab never overwrites another tab's group, and a completion clears
  // only the slot that still holds its own group (same signer, same group number).
  // R62 (Astra R61 H3): a browser without Web Locks cannot reserve the slot in one step, so it signs no NEW group (single decisions
  // go on); a group already waiting can still be checked and settled there.
  const gpHasLocks = () => !!(navigator.locks && navigator.locks.request);
  const gpLock = (uid, fn) => gpHasLocks() ? navigator.locks.request(`rjwl-gp-${location.host}-${uid}`, fn) : Promise.resolve().then(fn);
  // R63 (Astra R62 H3): a record that names another signer is set aside (after its copy is kept), never checked with the server
  const GP_FOREIGN = (uid, t) => `qr-reg-group-foreign:${uid}:${t}`;
  const GUID_RE = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
  // R64 (Astra R63 M2): the empty number (all zeros) is never a group or entry number: the tablet never makes one and the server
  // refuses it without naming the group, so a record holding one is damaged, and it is never sent or looked up
  const isGuid = v => typeof v === 'string' && GUID_RE.test(v) && !/^[0-]+$/.test(v);
  const posInt = v => Number.isInteger(v) && v > 0 && v <= 2147483647;
  // R80 (owner's R79 review 1): a booking's quantity is held to the server's bounds (RegisterRules.Pos: 1..99999; a WIP count
  // 0..999999), so a transfer of 100000 is never shown as a booking that can be confirmed, nor saved from the form
  const posQty = v => posInt(v) && v <= QTY_MAX;
  /** The signer named in a record: its uid as text, undefined when none is named, null when the name cannot be read. A cut-off text
   *  names its signer only when the whole number is there ("uid":44 followed by "," or "}").
   *  R64 (Astra R63 M1): a quoted number with its closing quote ("uid":"44") is whole too, even at the very end of a cut-off text. */
  const gpNamed = v => typeof v === 'number' && posInt(v) ? String(v) : typeof v === 'string' && /^[1-9]\d{0,9}$/.test(v) ? v : null;
  function gpOwner(text) {
    // R65 (Astra R64 M1): read from the complete tokens of the cut-off text only: "uid":44 at the cut (with or without a space after
    // it) may be the start of 440, so it names nobody yet; two different signers named in one text cannot be read
    // R66 (Astra R65 H4): ALWAYS from the raw text, never from JSON.parse (which keeps the last of two "uid" keys and so names one
    // of two signers), and from every field a signer is kept under at the top of the record: they must all name the same person
    const top = gpPrefix(text), vs = GP_OWNER_KEYS.map(k => gpOne(top, k)).filter(v => v !== undefined);
    if (!vs.length) return undefined;
    const names = new Set(vs.map(v => v === GP_TWICE ? null : gpNamed(v)));
    return names.has(null) || names.size > 1 ? null : [...names][0];
  }
  /** R66 (Astra R65 H4): the fields a record keeps its signer under (R60-R65 records: uid; an archive copy: uid and reviewer). */
  const GP_OWNER_KEYS = ['uid', 'reviewer', 'signer', 'owner'];
  /** R66 (Astra R65 H4): a gpPrefix value written out the same way whatever it holds, to compare two values read under one key. */
  function gpCanon(v) {
    if (v && typeof v === 'object' && v.obj instanceof Map) return '{' + [...v.obj].map(([k, vs]) => JSON.stringify(k) + ':' + vs.map(gpCanon).join('|')).join(',') + (v.closed ? '}' : '');
    if (v && typeof v === 'object' && Array.isArray(v.list)) return '[' + v.list.map(gpCanon).join(',') + (v.closed ? ']' : '');
    return JSON.stringify(v);
  }
  /** R66 (Astra R65 H4): the record contradicts itself, read from its raw text (gpPrefix keeps every value written under a key, where
   *  JSON.parse silently keeps the last): a key written twice with different values at any level (signer, group, decision, items,
   *  an entry's number or version, members), two different signers in the fields a signer is kept under (at any level), an entry
   *  listed twice with different versions (in the items, in the members, or between the two), or members that are not the items.
   *  Such a record is damaged, and it is never sent, checked or settled under any sign-in: it is only set aside (its copy kept). */
  function gpContradicts(text) {
    const top = gpPrefix(text), owners = new Set();
    let bad = false;
    (function walk(v) {
      if (bad || !v || typeof v !== 'object') return;
      if (v.obj instanceof Map) for (const [k, vs] of v.obj) {
        if (vs.length > 1 && new Set(vs.map(gpCanon)).size > 1) { bad = true; return; }
        if (GP_OWNER_KEYS.includes(k)) vs.forEach(x => owners.add(gpNamed(x) || '?' + gpCanon(x)));
        vs.forEach(walk);
      } else if (Array.isArray(v.list)) v.list.forEach(walk);
    })(top);
    if (bad || owners.size > 1) return true;
    // each entry with one version: in the items, in the members, and the same in both. R67 (Astra R66 M1): and one list read whole
    // names every entry the other names (members read whole, items cut off: each entry read in the items is a member)
    return gpMembership(top).bad;
  }
  /** R67 (Astra R66 M1): every COMPLETE entry number (and version) a possibly cut-off record still names, from EITHER of its two lists:
   *  `items` ([{ submissionId, version }]) and `members` ("id:version,…", or a list of such texts or of { submissionId, version }).
   *  Returns { pairs: Map(entry → version), ids: Set(entry), count: the number of entries when one list was read whole (else null),
   *  bad }. `bad`: the two disagree, or one contradicts itself: a list written twice, an entry at two versions (in one list or between
   *  them), members that cannot be read as entries, an entry of one list missing from the other list read whole, two whole lists of
   *  different lengths. A version cut off is not compared; an entry number counts only with its closing quote. */
  function gpMembership(top) {
    const items = gpOne(top, 'items'), members = gpOne(top, 'members');
    let bad = items === GP_TWICE || members === GP_TWICE;
    const byItems = new Map(), byMembers = new Map(), idsItems = new Set(), idsMembers = new Set();
    const note = (map, ids, id, ver) => {
      if (typeof id !== 'string' || !GUID_RE.test(id)) return;   // an entry number cut off: not read
      const k = id.toLowerCase();
      ids.add(k);
      if (ver === undefined) return;   // its version cut off: not compared
      if (map.has(k) && map.get(k) !== ver) bad = true; else map.set(k, ver);
    };
    const list = items && typeof items === 'object' && Array.isArray(items.list) ? items : null;
    for (const it of list ? list.list : []) note(byItems, idsItems, gpOne(it, 'submissionId'), gpOne(it, 'version'));
    let mWhole = false, mCount = null;
    if (members !== undefined && members !== null && members !== GP_TWICE) {
      const parts = typeof members === 'string' ? members.split(',') : members && typeof members === 'object' && Array.isArray(members.list) ? members.list : null;
      if (!parts) bad = true;   // members that cannot be read as a list of entries are not the items
      else {
        mWhole = typeof members === 'string' || !!members.closed;
        mCount = mWhole ? parts.length : null;
        for (const m of parts) {
          if (typeof m === 'string') { const x = /^([0-9a-fA-F-]{36}):(\d{1,10})$/.exec(m); if (!x) bad = true; else note(byMembers, idsMembers, x[1], Number(x[2])); }
          else if (m && m.obj instanceof Map) note(byMembers, idsMembers, gpOne(m, 'submissionId'), gpOne(m, 'version'));
          else bad = true;
        }
      }
    }
    for (const [k, v] of byMembers) if (byItems.has(k) && byItems.get(k) !== v) bad = true;
    const iWhole = !!(list && list.closed), iCount = iWhole ? list.list.length : null;
    if (mWhole) for (const k of idsItems) if (!idsMembers.has(k)) bad = true;
    if (iWhole) for (const k of idsMembers) if (!idsItems.has(k)) bad = true;
    if (iCount !== null && mCount !== null && iCount !== mCount) bad = true;
    const pairs = new Map();
    for (const map of [byItems, byMembers]) for (const [k, v] of map) if (Number.isInteger(v) && v >= 0) pairs.set(k, v);
    return { pairs, ids: new Set([...idsItems, ...idsMembers]), count: iCount !== null ? iCount : mCount, bad };
  }
  /** R65 (Astra R64 M1): the complete JSON tokens at the start of a (possibly cut-off) text, read as far as they go. An object is
   *  { obj: Map(key -> [every value read under it]), closed } and a list { list: [values], closed }; a container cut off inside is
   *  kept with what was read whole before the cut. A string counts only with its closing quote, and a number (or true, false, null)
   *  only when a delimiter (",", "}" or "]") follows it: whitespace alone at the cut is not enough ("version":2 may be 21). Anything
   *  that is not JSON stops the reading where it starts. Returns the top value, or undefined when not even that can be read. */
  function gpPrefix(text) {
    const s = String(text === null || text === undefined ? '' : text), CUT = {};
    let i = 0, stop = false;
    const ws = () => { while (i < s.length && (s[i] === ' ' || s[i] === '\t' || s[i] === '\n' || s[i] === '\r')) i++; };
    const end = () => { ws(); if (i >= s.length) { stop = true; return true; } return false; };
    const ESC = { '"': '"', '\\': '\\', '/': '/', b: '\b', f: '\f', n: '\n', r: '\r', t: '\t' };
    function str() {
      let j = i + 1, out = '';
      while (j < s.length) {
        const c = s[j];
        if (c === '"') { i = j + 1; return out; }
        if (c < ' ') break;
        if (c === '\\') {
          const e = s[j + 1];
          if (e === 'u' && /^[0-9a-fA-F]{4}$/.test(s.slice(j + 2, j + 6))) { out += String.fromCharCode(parseInt(s.slice(j + 2, j + 6), 16)); j += 6; continue; }
          if (e === undefined || !Object.prototype.hasOwnProperty.call(ESC, e)) break;
          out += ESC[e]; j += 2; continue;
        }
        out += c; j++;
      }
      stop = true; return CUT;
    }
    function scalar() {
      const m = /^(?:-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?|true|false|null)/.exec(s.slice(i));
      if (!m) { stop = true; return CUT; }
      let j = i + m[0].length;
      while (j < s.length && (s[j] === ' ' || s[j] === '\t' || s[j] === '\n' || s[j] === '\r')) j++;
      if (j >= s.length || !(s[j] === ',' || s[j] === '}' || s[j] === ']')) { stop = true; return CUT; }
      i += m[0].length;
      return JSON.parse(m[0]);
    }
    function value() {
      if (end()) return CUT;
      const c = s[i];
      if (c === '"') return str();
      if (c === '{') {
        i++; const o = { obj: new Map(), closed: false };
        if (end()) return o;
        if (s[i] === '}') { i++; o.closed = true; return o; }
        for (;;) {
          if (end()) return o;
          if (s[i] !== '"') { stop = true; return o; }
          const k = str(); if (k === CUT) return o;
          if (end()) return o;
          if (s[i] !== ':') { stop = true; return o; }
          i++;
          const v = value();
          if (v !== CUT) { if (!o.obj.has(k)) o.obj.set(k, []); o.obj.get(k).push(v); }
          if (stop || end()) return o;
          if (s[i] === ',') { i++; continue; }
          if (s[i] === '}') { i++; o.closed = true; return o; }
          stop = true; return o;
        }
      }
      if (c === '[') {
        i++; const a = { list: [], closed: false };
        if (end()) return a;
        if (s[i] === ']') { i++; a.closed = true; return a; }
        for (;;) {
          const v = value();
          if (v !== CUT) a.list.push(v);
          if (stop || end()) return a;
          if (s[i] === ',') { i++; continue; }
          if (s[i] === ']') { i++; a.closed = true; return a; }
          stop = true; return a;
        }
      }
      return scalar();
    }
    const top = value();
    return top === CUT ? undefined : top;
  }
  /** R65 (Astra R64 M1): the one value read under `key` in a gpPrefix object: undefined when none was read whole, GP_TWICE when
   *  the text names it more than once with different values (or as a container more than once). */
  const GP_TWICE = Object.freeze({ twice: true });
  function gpOne(o, key) {
    const vs = o && o.obj instanceof Map ? o.obj.get(key) : undefined;
    if (!vs || !vs.length) return undefined;
    if (vs.length === 1) return vs[0];
    return vs.every(v => v !== null && typeof v !== 'object' && v === vs[0]) ? vs[0] : GP_TWICE;
  }
  /** R62 (Astra R61 H3): what the slot holds: { rec: null } when it is empty, { rec } for a group, and { damaged: text } for anything
   *  else stored there (cut off, not JSON, not a group), which is never read as an empty slot.
   *  R63 (Astra R62 H3): { foreign: text } when the record names another signer (whatever else it holds): it is never checked or
   *  sent from this sign-in. R63 (Astra R62 M1): a group is intact only with a group number and member numbers that are entry
   *  numbers, versions that are positive whole numbers and a known decision; anything else is damaged before any send. */
  function gpParse(text, uid) {
    if (text === null || text === undefined) return { rec: null };
    const s = String(text);
    let r; try { r = JSON.parse(s); } catch { r = undefined; }
    // R66 (Astra R65 H4): a record that contradicts itself (read from its raw text) is damaged first, whoever it names
    if (gpContradicts(s)) return { damaged: s };
    const owner = gpOwner(s);
    if (owner && owner !== String(uid)) return { foreign: s };
    if (!r || typeof r !== 'object' || Array.isArray(r) || owner === null) return { damaged: s };
    const items = r.items;
    if (!isGuid(r.groupId) || !(r.decision === 'Verify' || r.decision === 'Approve') || !Array.isArray(items) || !items.length || items.length > GROUP_MAX
      || !items.every(i => i && typeof i === 'object' && isGuid(i.submissionId) && posInt(i.version))
      || new Set(items.map(i => i.submissionId.toLowerCase())).size !== items.length
      || !(r.note === undefined || r.note === null || typeof r.note === 'string')) return { damaged: s };
    return { rec: { ...r, uid } };   // a group kept by R60 carries no signer: its slot is the signer's own
  }
  /** The group number still readable in a damaged record's text (lowercase), or null. R64 (Astra R63 M2): never the empty number. */
  // R65 (Astra R64 M1): read from the complete tokens of the text (gpPrefix), at the top of the record only
  const gpNumberIn = text => { const v = gpOne(gpPrefix(text), 'groupId'); return isGuid(v) ? v.toLowerCase() : null; };
  /** R64 (Astra R63 H3): every field of a damaged record's text that can still be read without doubt: its decision (a complete
   *  quoted value; false when the text names two different ones), each entry number with its complete version (pairs), each
   *  complete entry number (ids) and, when the items list is closed and reads as a list, how many items it holds (count; else
   *  null). An answer about this record is complete only when it agrees with every one of them.
   *  R65 (Astra R64 M1): only COMPLETE JSON tokens of the prefix are read (gpPrefix): a version cut right after its digits, even with a
   *  space after them, is not legible; an entry number only with its closing quote; a record naming its decision or items twice
   *  differently contradicts itself (`twice`: no answer agrees with it). */
  function gpLegible(text) {
    const top = gpPrefix(text), d = gpOne(top, 'decision'), nt = gpOne(top, 'note');
    // R67 (Astra R66 M1): the entries and versions read from the items AND the members (gpMembership); lists that disagree are read as
    // contradicting the record (`twice`), so no answer agrees with it
    const m = gpMembership(top);
    return { decision: d === undefined ? null : typeof d === 'string' ? d : false, pairs: [...m.pairs], ids: [...m.ids],
      count: m.count, twice: m.bad || nt === GP_TWICE,
      // R66 (Astra R65 H3): the request's own note when it can still be read whole (undefined: not readable, so not known)
      // (a record read whole with no note had none)
      note: nt === null || typeof nt === 'string' ? nt : nt === undefined && top && top.obj instanceof Map && top.closed ? null : undefined };
  }
  /** The slot of the signed-in person: { rec, uid } (rec null when empty), { damaged, uid }, or { unreadable } when the tablet's
   *  storage cannot be read, so a group kept there cannot be ruled out. */
  function gpPeek() {
    const uid = S.session && S.session.userId;
    if (!uid) return { rec: null };
    // R67 (Astra R66 M4): with the exact text read, which a confirmation of the person is bound to
    try { const text = localStorage.getItem(GP_KEY(uid)); return { ...gpParse(text, uid), uid, text }; } catch { return { unreadable: true }; }
  }
  const gpRead = () => gpPeek().rec || null;
  /** Reserves the slot for `rec` and reads it back: { reserved, text } (R69, Astra R68 H4: with the exact text written, which its
   *  completion clears), { busy: another group } or { damaged } (left as they are), 'failed' (not kept), or 'moved' (R62, Astra R61
   *  H2: the session that confirmed it is no longer the one on this screen: nothing reserved). */
  async function gpReserve(rec, sess) {
    try {
      return await gpLock(rec.uid, () => {
        if (S.session !== sess || sess.userId !== rec.uid) return 'moved';   // checked again once the lock is held
        const cur = gpParse(localStorage.getItem(GP_KEY(rec.uid)), rec.uid);
        if (cur.foreign !== undefined) return { foreign: true };
        if (cur.damaged !== undefined) return { damaged: true };
        if (cur.rec && cur.rec.groupId !== rec.groupId) return { busy: cur.rec };
        const text = JSON.stringify(rec);
        localStorage.setItem(GP_KEY(rec.uid), text);
        return localStorage.getItem(GP_KEY(rec.uid)) === text ? { reserved: true, text } : 'failed';
      });
    } catch { return 'failed'; }
  }
  /** Clears the slot only while it still holds `rec` (same signer and group number); a newer group reserved meanwhile is kept.
   *  R69 (Astra R68 H4): only while it still holds, character for character, `text`: the exact text the request was sent from (written
   *  at its reservation, or read from the slot when it was sent again). 'done' (removed), 'gone' (the slot is empty, or holds an intact
   *  group under ANOTHER number: this one was settled by another tab, and that group is left as it is), 'changed' (it holds anything
   *  else: the same group number with other members, versions or text, a damaged text: left untouched), 'failed' (the lock or the
   *  storage failed: left as it is). */
  async function gpClear(rec, text) {
    try {
      return await gpLock(rec.uid, () => {
        const cur = localStorage.getItem(GP_KEY(rec.uid));
        if (cur === null) return 'gone';
        if (typeof text === 'string' && cur === text) { localStorage.removeItem(GP_KEY(rec.uid)); return 'done'; }
        const now = gpParse(cur, rec.uid);
        return now.rec && String(now.rec.groupId).toLowerCase() !== String(rec.groupId).toLowerCase() ? 'gone' : 'changed';
      });
    } catch { return 'failed'; }
  }
  // R69 (Astra R68 H4): what a completion is told when the slot no longer holds the request it sent
  const GP_CHANGED_SEND = 'The kept record changed while it was being sent. It was left on this tablet as it is now. Review it again.';
  /** R66 (Astra R65 M7): an archive copy's permanent identity: the time AND 128 random bits (crypto.getRandomValues), so two copies
   *  made in the same millisecond (two reconciliations, a reconciliation and a damaged record) never share a key. */
  function gpArchiveKey(keyOf, uid) {
    const b = new Uint8Array(16);
    crypto.getRandomValues(b);
    return keyOf(uid, `${Date.now()}:${Array.from(b, x => x.toString(16).padStart(2, '0')).join('')}`);
  }
  /** R66 (Astra R65 M7): writes `text` under a NEW archive key, never over one that exists (another identity is drawn instead), reads
   *  it back and compares the exact text. True only when the copy is kept; false (the caller keeps the pending record) otherwise. */
  function gpArchiveWrite(keyOf, uid, text) {
    for (let n = 0; n < 4; n++) {
      const key = gpArchiveKey(keyOf, uid);
      if (localStorage.getItem(key) !== null) continue;   // taken: an earlier archive is never overwritten
      localStorage.setItem(key, text);
      return localStorage.getItem(key) === text;
    }
    return false;
  }
  /** R62 (Astra R61 H3): moves a damaged record (exactly the text that was read) to its archive key, then frees the slot.
   *  R67 (Astra R66 M4): only the EXACT text the person reviewed is moved: 'done'; the slot empty and an archive copy of exactly that
   *  text found under this signer's archive keys (another tab moved it): 'already'; the slot empty and no such copy: 'missing'; the
   *  slot holding anything else: 'changed' (left untouched, reviewed again); the archive not written: 'failed' (the record stays). */
  async function gpSetAside(uid, text, keyOf = GP_DAMAGED) {
    try {
      return await gpLock(uid, () => {
        const cur = localStorage.getItem(GP_KEY(uid));
        if (cur === null) return gpArchived(uid, keyOf, v => v === text) ? 'already' : 'missing';
        if (typeof text !== 'string' || cur !== text) return 'changed';
        // R66 (Astra R65 M7): under a key of its own (never one that exists), read back, and only then is the slot freed
        if (!gpArchiveWrite(keyOf, uid, text)) return 'failed';
        localStorage.removeItem(GP_KEY(uid));
        return 'done';
      });
    } catch { return 'failed'; }
  }
  /** R67 (Astra R66 M4): an archive copy of signer `uid` (under keyOf(uid, …)) whose stored value satisfies `match`. */
  function gpArchived(uid, keyOf, match) {
    const prefix = keyOf(uid, '');
    for (let i = 0; i < localStorage.length; i++) {
      const k = localStorage.key(i);
      if (k && k.startsWith(prefix) && match(localStorage.getItem(k))) return true;
    }
    return false;
  }
  /** R67 (Astra R66 M4): the record text kept in a "reconciled by HOD" archive copy (null when the copy is not one). */
  const gpReconciledRecord = v => { try { const c = JSON.parse(v); return c && typeof c === 'object' && c.disposition === 'reconciled by HOD' && typeof c.record === 'string' ? c.record : null; } catch { return null; } };
  // R67 (Astra R66 M4): what a confirmation is told when the slot no longer holds the text the person reviewed
  const GP_CHANGED = 'The kept record changed while you were confirming. Nothing was archived. Review it again.';
  const GP_MISSING = 'The kept record is no longer on this tablet and no archived copy of it was found, so nothing was confirmed. Review the screen again.';
  const GP_CHANGED_CHECK = 'The kept record changed while it was being checked. Nothing was archived. Review it again.';
  /** Before any other decision: a group waiting on this tablet is sent again first (true), and a tablet that cannot read its storage
   *  or holds a damaged group record decides nothing (true), as it cannot tell whether a group is waiting. False: nothing waits. */
  async function groupFirst() {
    const sess = S.session, p = gpPeek();
    if (p.unreadable) { toast('This tablet cannot read its storage, so it cannot check for a group decision waiting here. Nothing was sent.'); return true; }
    if (p.foreign !== undefined) { toast('A group decision saved in your place on this tablet belongs to another signer. Set it aside first (see "Group record of another signer" on this screen). Nothing was sent.'); gpRedraw(sess); return true; }
    if (p.damaged !== undefined) { toast('A group decision kept on this tablet is damaged. Check it first (see "Damaged group record" on this screen). Nothing was sent.'); gpRedraw(sess); return true; }
    if (p.rec) { await groupSend(p.rec, sess, p.text); return true; }
    return false;
  }
  /** After a group answer: the screen of the session that asked is drawn again (never the next person's). */
  function gpRedraw(sess) {
    if (!S.session || S.session !== sess) return;
    if (S.ctx && tabItems().some(([k]) => k === S.view)) go(S.view); else gpBanner();
  }
  /** R62 (Astra R61 H1, H3): the pending or damaged group of the signed-in person is shown on every screen of the register, not only
   *  on the review list (whose card shows it itself), so a signer whose reviewer role was removed can still settle it. */
  function gpBanner() {
    let host = $('gpBanner');
    if (!host) { host = el('div', { id: 'gpBanner' }); $('app').before(host); }
    const onSummary = S.view === 'review' && S.ctx && isReviewer() && twoLevel();
    const note = S.session && S.ctx && !onSummary ? groupPendingNote() : '';
    host.replaceChildren(...(note ? [el('section', { class: 'card', 'aria-label': 'Group decision on this tablet' }, note)] : []));
    host.hidden = !note;
  }
  function groupPendingNote() {
    const p = gpPeek(), sess = S.session;
    if (p.foreign !== undefined) return foreignNote(p.foreign, p.uid, sess);
    if (p.damaged !== undefined) return damagedNote(p.damaged, p.uid, sess);
    const pg = p.rec;
    if (!pg) return '';
    const reconcile = gpSaid.get(gpSaidKey(pg.uid, GP_INTACT + pg.groupId)) === 'reconcile';
    return el('div', { class: 'note warn', role: 'status' },
      el('p', { text: T(pg.decision === 'Verify' ? 'Confirmation pending: Correct Entry for a group of {0} bookings was sent at {1}, but the server has not confirmed it.' : 'Confirmation pending: approval of a group of {0} bookings was sent at {1}, but the server has not confirmed it.', fmtN(pg.items.length), fmtTime(pg.at)) }),
      el('p', { text: 'It may already be recorded. Check it before deciding anything else: the same group is sent again and is never recorded twice.' }),
      // R64 (Astra R63 H2): the server found earlier decisions of this signer under this number: said until the group is settled
      ...(reconcile ? [el('p', { class: 'gp-said', text: GP_SAID.reconcile })] : []),
      el('button', { type: 'button', class: 'btn', text: 'Check the pending group', onclick: () => groupSend(pg, sess, p.text) }),
      // R65 (Astra R64 H3): once the HOD has reconciled those decisions, the signer closes the group here (its record is kept)
      ...(reconcile ? [' ', el('button', { type: 'button', class: 'btn', text: 'Reconciliation completed', onclick: () => gpAskReconciled(pg, sess, p.text) })] : []));
  }
  /** R65 (Astra R64 H3): an intact pending group that the server answered with group_reconcile (earlier decisions of this signer
   *  under its number, not this group's exact replay) would block its signer for good: every check and every decision sends it again
   *  and gets the same answer. Once the HOD has reconciled those decisions against the review list, the signer says so here: after a
   *  confirmation, the group's record (its number, decision, frozen membership of entries and versions, the signer, the record's own
   *  text) is kept with the disposition "reconciled by HOD" and the time, in the same archive the damaged records are set aside to
   *  (qr-reg-group-damaged:<uid>:<time>, R66: :<128 random bits> after the time), read back, and only then is the slot freed.
   *  Nothing is sent. */
  async function gpAskReconciled(rec, sess, reviewed) {
    const ok = await ask({ title: 'Reconciliation completed?', okText: 'Reconciliation completed', okClass: 'danger',
      body: [el('p', { text: T('Group {0}: the server found earlier decisions of yours under this group number. Press this only after the HOD has reconciled them against the review list.', String(rec.groupId).slice(0, 8)) }),
        el('p', { text: 'The group\'s record (its number, bookings and versions, and you as the reviewer) is kept on this tablet marked "reconciled by HOD" with the time. It is not sent again. You can then decide bookings again.' })] });
    if (!ok || !sess || S.session !== sess || sess.userId !== rec.uid) return;
    // R67 (Astra R66 M4): bound to the exact text the person reviewed
    const res = await gpArchiveReconciled(rec, reviewed);
    // a kept record that changed meanwhile is checked with the server again before it can be confirmed (its "earlier decisions" said
    // for the record the person reviewed, not for this one)
    if (res === 'done' || res === 'already' || res === 'changed') gpSaid.delete(gpSaidKey(rec.uid, GP_INTACT + rec.groupId));
    if (S.session === sess) toast(res === 'done' ? 'The group was set aside as reconciled by the HOD; its record is kept on this tablet. Nothing was sent. You can decide again.'
      : res === 'already' ? 'The group had already been set aside as reconciled by the HOD; its record is kept on this tablet. Nothing was sent. You can decide again.'
      : res === 'changed' ? GP_CHANGED : res === 'missing' ? GP_MISSING
      : 'The group could not be set aside, so it is kept on this tablet. Check that this browser can store data (not a private window, storage not full), then try again.');
    gpRedraw(sess);
  }
  /** R65 (Astra R64 H3): the archive copy of a reconciled group, written and read back under the signer's slot lock; the slot is freed
   *  only once the copy is kept, and only while it still holds this group.
   *  R67 (Astra R66 M4): only while the slot holds, character for character, the text the person reviewed (`reviewed`): 'done'. The
   *  slot empty: 'already' only when an archive copy of this signer keeps exactly that text as its record (another tab archived it),
   *  else 'missing'. The slot holding anything else (damaged, another group, the same group at other versions): 'changed', left
   *  untouched. 'failed': the copy could not be kept. */
  async function gpArchiveReconciled(rec, reviewed) {
    try {
      return await gpLock(rec.uid, () => {
        const text = localStorage.getItem(GP_KEY(rec.uid));
        if (text === null) return typeof reviewed === 'string' && gpArchived(rec.uid, GP_DAMAGED, v => gpReconciledRecord(v) === reviewed) ? 'already' : 'missing';
        if (typeof reviewed !== 'string' || text !== reviewed) return 'changed';
        const cur = gpParse(text, rec.uid);
        if (!cur.rec || cur.rec.uid !== rec.uid || cur.rec.groupId !== rec.groupId) return 'changed';
        const g = cur.rec;
        const copy = JSON.stringify({ groupId: g.groupId, decision: g.decision, uid: rec.uid, reviewer: rec.uid,
          items: g.items.map(i => ({ submissionId: i.submissionId, version: i.version })), members: membersOf(g.items), at: g.at === undefined ? null : g.at,
          disposition: 'reconciled by HOD', dispositionAt: new Date().toISOString(), record: text });
        // R66 (Astra R65 M7): two reconciliations in the same millisecond each keep their own copy
        if (!gpArchiveWrite(GP_DAMAGED, rec.uid, copy)) return 'failed';
        localStorage.removeItem(GP_KEY(rec.uid));
        return 'done';
      });
    } catch { return 'failed'; }
  }
  /** R63 (Astra R62 H3): what the read-only lookup last said about a damaged record still in the slot (by signer and exact text):
   *  'open', 'reconcile' or 'incomplete'. Kept in memory only; the record itself stays in the slot until it is set aside.
   *  R64 (Astra R63 H2): and 'reconcile' for an intact pending group the server answered with group_reconcile (by signer and
   *  GP_INTACT + its number). */
  const gpSaid = new Map();
  const gpSaidKey = (uid, text) => uid + '\n' + text;
  const GP_INTACT = '\u0000group:';
  const GP_SAID = {
    open: 'Nothing is recorded under this group number so far. A request still on its way may yet be recorded. Check again later, or show this to the HOD.',
    // R64 (Astra R63 H2): the same words for the lookup's "reconcile" and a retry's group_reconcile: decisions exist, none was made now
    reconcile: 'Earlier decisions were found under this group number. This check made no new decision. Reconcile them with the HOD; the group stays on this tablet.',
    incomplete: 'The server\'s answer was incomplete, so nothing was settled. The damaged record is kept on this tablet; press Check the damaged group again.',
  };
  /** R62 (Astra R61 H3): a damaged record blocks every decision of its signer until it is settled with the server (its number can
   *  still be read) or, when it cannot be, set aside by the person after checking the review list.
   *  R63 (Astra R62 H3): its number is checked with the READ-ONLY lookup, which never closes anything (the record may be another
   *  signer's whose request is still on its way). When the lookup finds nothing recorded yet ('open') or decisions recorded before
   *  group records were kept ('reconcile'), the record may be set aside (its copy is kept first). */
  function damagedNote(text, uid, sess) {
    const id = gpNumberIn(text), said = gpSaid.get(gpSaidKey(uid, text));
    const box = el('div', { class: 'note bad', role: 'status' }, el('h3', { text: 'Damaged group record' }));
    // R66 (Astra R65 H4): a record that contradicts itself (two signers, two versions of an entry, items and members that differ)
    // could be read as either: it is never checked, sent or settled under any sign-in; the HOD reconciles it, then it is set aside
    if (gpContradicts(text)) box.append(el('p', { text: 'A group decision kept on this tablet contradicts itself: it names its signer, group, entries or versions in two different ways, so it cannot be told which was meant. It is not sent or checked under any sign-in. Show it to the HOD to reconcile against the review list. No other decision can be made here until the record is set aside; its text is kept on this tablet.' }),
      el('button', { type: 'button', class: 'btn', text: 'Set the damaged record aside', onclick: () => gpAskSetAside(text, uid, sess) }));
    else if (id) {
      box.append(el('p', { text: T('A group decision kept on this tablet is damaged, so it cannot be sent again. Its group number ({0}) can still be read: check with the server whether it was recorded. No other decision can be made here until then.', id.slice(0, 8)) }));
      if (said) box.append(el('p', { class: 'gp-said', text: GP_SAID[said] }));
      box.append(el('button', { type: 'button', class: 'btn', text: 'Check the damaged group', onclick: () => gpLookup(id, text, uid, sess) }));
      if (said === 'open' || said === 'reconcile') box.append(' ', el('button', { type: 'button', class: 'btn', text: 'Set the damaged record aside', onclick: () => gpAskSetAside(text, uid, sess) }));
    } else box.append(el('p', { text: 'A group decision kept on this tablet is damaged and its group number cannot be read, so this tablet cannot tell whether it was recorded. Check the review list with the HOD: a booking that was decided shows its decision there. No other decision can be made here until the record is set aside.' }),
      el('button', { type: 'button', class: 'btn', text: 'Set the damaged record aside', onclick: () => gpAskSetAside(text, uid, sess) }));
    return box;
  }
  /** R63 (Astra R62 H3): a record in this signer's slot that names another signer. It is never checked or sent from here (that
   *  could close the other signer's number while their own request is on its way); it may be set aside once its copy is kept. */
  function foreignNote(text, uid, sess) {
    return el('div', { class: 'note bad', role: 'status' }, el('h3', { text: 'Group record of another signer' }),
      el('p', { text: 'A group decision saved in your place on this tablet belongs to another signer, so it is not checked or sent under your sign-in. The original signer must check it on their own sign-in, or the HOD reconciles it. No other decision can be made here until it is set aside.' }),
      el('button', { type: 'button', class: 'btn', text: 'Keep a copy and set it aside', onclick: () => gpAskSetAsideForeign(text, uid, sess) }));
  }
  const NOT_SET_ASIDE = 'The damaged record could not be set aside, so it is kept on this tablet. Check that this browser can store data (not a private window, storage not full), then try again.';
  /** R67 (Astra R66 M4): gpSetAside's answer: moved now, or found archived with exactly this text; otherwise what to say. */
  const gpAsideDone = res => res === 'done' || res === 'already';
  const gpAsideFailed = (res, check, failed = NOT_SET_ASIDE) => res === 'changed' ? (check ? GP_CHANGED_CHECK : GP_CHANGED) : res === 'missing' ? GP_MISSING : failed;
  /** R63 (Astra R62 H2, H3): the READ-ONLY lookup (GET .../group/{id}) says what became of the number read from a damaged record:
   *  recorded (a complete receipt: its membership, and its entries unless out of scope), not recorded (already closed), open
   *  (nothing yet, not closed), reconcile (decisions from before group records). Only a complete recorded or not-recorded answer
   *  sets the record aside; anything else keeps it, and nothing is ever closed by this check. */
  async function gpLookup(id, text, uid, sess) {
    if (!sess || S.session !== sess || sess.userId !== uid) return;
    if (gpContradicts(text)) return;   // R66 (Astra R65 H4): never checked under any sign-in
    const key = gpSaidKey(uid, text);
    let r;
    try { r = await call(`/api/register/decisions/group/${id}`, { session: sess }); }
    catch (x) {
      if (x.notSent) return;
      // another person's number: nothing of this signer is (or can be) recorded under it
      if (x.code === 'group_id_reused' && refusedGroup(x, id)) { gpSaid.delete(key); const res = await gpSetAside(uid, text); if (S.session === sess) toast(gpAsideDone(res) ? T('Nothing of yours was recorded under this group number: {0} The damaged record was set aside on this tablet.', x.message) : gpAsideFailed(res, true)); }
      // R64 (Astra R63 H2): decisions of this signer exist under the number: the record is kept, in the same words as a 200 "reconcile"
      else if (x.code === 'group_reconcile' && refusedGroup(x, id)) { gpSaid.set(key, 'reconcile'); if (S.session === sess) toast(GP_SAID.reconcile); }
      else if (S.session === sess) toast(T('Not confirmed yet: {0} The damaged record is kept on this tablet; press Check the damaged group again.', x.message));
      gpRedraw(sess);
      return;
    }
    const a = gpAnswer(r, id, gpLegible(text), uid);   // R65 (Astra R64 H2): the signer of this slot
    if (a.state === 'recorded' || a.state === 'not_recorded') { gpSaid.delete(key); const res = await gpSetAside(uid, text); if (S.session === sess) toast(gpAsideDone(res) ? T('{0} The damaged record was set aside on this tablet.', a.msg) : gpAsideFailed(res, true)); }
    else { gpSaid.set(key, a.state); if (S.session === sess) toast(GP_SAID[a.state]); }
    gpRedraw(sess);
  }
  /** R64 (Astra R63 H3): "nothing" in an answer: absent, null, or an empty list or text. */
  const gpNone = v => v === undefined || v === null || v === '' || (Array.isArray(v) && !v.length);
  /** R63 (Astra R62 H2): reads a group answer for number `id`: { state: 'recorded', msg } only for a complete receipt, 'not_recorded'
   *  (with msg), 'open', 'reconcile', or 'incomplete' for anything incomplete or contradictory.
   *  R64 (Astra R63 H3): `legible` (gpLegible) holds what the damaged record still says; a recorded answer must agree with all of it
   *  (its decision, each entry number and version, the number of items). Each state is read on its own terms: 'not_recorded' and
   *  'open' carry no decision, no replay, no members, no entries, and are neither out of scope nor historical; 'reconcile' carries
   *  no decision, replay, members or entries. Anything else is 'incomplete': the record is kept and nobody is told to decide again. */
  function gpAnswer(r, id, legible, signer) {
    if (!r || typeof r !== 'object' || typeof r.groupId !== 'string' || r.groupId.toLowerCase() !== id.toLowerCase()) return { state: 'incomplete' };
    // R65 (Astra R64 M1): each settled state carries only its own fields: "not_recorded" and "open" carry nothing but the number
    // (no decision, replay, members, entries, out of scope, historical or basis); "reconcile" is historical with the basis
    // "decision_notes" and nothing else; "recorded" carries a basis only when historical, and then only "decision_notes"
    // R69 (Astra R68 M3): and no signer or digest (those belong to a receipt): a "not_recorded" naming a signer is incomplete
    const bare = gpNone(r.decision) && gpOff(r.replayed) && gpNone(r.members) && gpNone(r.entries) && gpOff(r.outOfScope) && gpNone(r.decidedBy) && gpNone(r.digest);
    if (r.settled === 'recorded') {
      // R66 (Astra R65 H3): the request the damaged record still names: its count of items (when its list is whole) and its note
      // (when readable); otherwise the receipt's own count, and one well-formed note shared by every entry
      const g = gpRecorded(r, id, legible && legible.decision !== null ? legible.decision : undefined, undefined, signer,
        { n: legible && legible.count !== null ? legible.count : undefined, note: legible ? legible.note : undefined });
      if (!g || (legible && !gpAgrees(r, legible))) return { state: 'incomplete' };
      return { state: 'recorded', msg: gpRecordedSaid(g, r.decision) };
    }
    const plain = bare && gpOff(r.historical) && gpNone(r.basis);
    if (r.settled === 'not_recorded' && plain) return { state: 'not_recorded', msg: tr('Nothing was recorded under this group number, and it can no longer be recorded. Decide those bookings again.') };
    if (r.settled === 'open' && plain) return { state: 'open' };
    if (r.settled === 'reconcile' && bare && r.historical === true && r.basis === GP_NOTES) return { state: 'reconcile' };
    return { state: 'incomplete' };
  }
  /** R65 (Astra R64 M1): "no" in an answer: absent, null or false. */
  const gpOff = v => v === undefined || v === null || v === false;
  const GP_NOTES = 'decision_notes';
  /** R65 (Astra R64 M2): what a recorded answer is said as. A group recorded before group records were kept was found by the server
   *  from the decision notes (its basis): it is said so, and that the HOD confirms it against the review list; the tablet never
   *  declares such a group recorded on its own. */
  function gpRecordedSaid(g, decision) {
    const verify = decision === 'Verify';
    if (g.historical) return g.outOfScope ? tr('Recorded before group records were kept — found from the decision notes; the HOD confirms it against the review list. You can no longer see its entries.')
      : T(verify ? 'Recorded before group records were kept — found from the decision notes: a group of {0} bookings verified as correct entries by you. The HOD confirms it against the review list.'
        : 'Recorded before group records were kept — found from the decision notes: a group of {0} bookings approved and signed by you. The HOD confirms it against the review list.', fmtN(g.n));
    return g.outOfScope ? tr('This group was recorded. You can no longer see its entries.')
      : T(verify ? 'Recorded: this group of {0} bookings had been verified as correct entries by you.' : 'Recorded: this group of {0} bookings had been approved and signed by you.', fmtN(g.n));
  }
  /** R64 (Astra R63 H3): a recorded answer agrees with what a damaged record still says: its membership holds each entry number and
   *  version still legible (and each entry number whose version is cut off), and as many members as the items list held. */
  function gpAgrees(r, legible) {
    const ms = gpMembers(r.members);
    if (!ms) return false;
    const have = new Set(ms.map(([i, v]) => `${i}:${v}`)), ids = new Set(ms.map(([i]) => i));
    return legible.decision !== false && !legible.twice && legible.pairs.every(([i, v]) => have.has(`${i}:${v}`)) && legible.ids.every(i => ids.has(i))
      && (legible.count === null || legible.count === ms.length);
  }
  async function gpAskSetAside(text, uid, sess) {
    const ok = await ask({ title: 'Set the damaged record aside?', okText: 'Set it aside', okClass: 'danger',
      body: [el('p', { text: 'Check the review list with the HOD first: a booking that was decided shows its decision there. The damaged text is kept on this tablet as evidence; it is not deleted. Group decisions are possible again once it is set aside.' })] });
    if (!ok || !sess || S.session !== sess || sess.userId !== uid) return;
    const res = await gpSetAside(uid, text);   // R67 (Astra R66 M4): the exact text shown, or nothing
    if (gpAsideDone(res)) gpSaid.delete(gpSaidKey(uid, text));
    if (S.session === sess) toast(gpAsideDone(res) ? 'The damaged record was set aside on this tablet. Nothing was sent.' : gpAsideFailed(res, false));
    gpRedraw(sess);
  }
  async function gpAskSetAsideForeign(text, uid, sess) {
    const ok = await ask({ title: 'Set the other signer\'s record aside?', okText: 'Set it aside', okClass: 'danger',
      body: [el('p', { text: 'Its exact text is first copied to a place of its own on this tablet and read back; it is set aside only once that copy is kept. Nothing is sent to the server. Tell the original signer or the HOD.' })] });
    if (!ok || !sess || S.session !== sess || sess.userId !== uid) return;
    const res = await gpSetAside(uid, text, GP_FOREIGN);   // R67 (Astra R66 M4): the exact text shown, or nothing
    if (S.session === sess) toast(gpAsideDone(res) ? 'The other signer\'s record was set aside on this tablet; its copy is kept. Nothing was sent.'
      : gpAsideFailed(res, false, 'The other signer\'s record could not be copied, so it is kept where it is. Check that this browser can store data (not a private window, storage not full), then try again.'));
    gpRedraw(sess);
  }
  /** R61 (Astra R60 H1): the frozen membership as the server records it (DecisionGroup.MembersOf): "entry id:version", sorted by the
   *  entry id (lowercase, ordinal), joined with ",". */
  const membersOf = items => items.map(i => [String(i.submissionId).toLowerCase(), String(i.version)]).sort((a, b) => a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0).map(([id, v]) => `${id}:${v}`).join(',');
  /** R63 (Astra R62 H2): a membership as the server sends it, read strictly: [[entry id (lowercase), version], ...] for a non-empty
   *  list of "entry id:positive version" sorted by entry id with no id twice; null for anything else. */
  function gpMembers(s) {
    if (typeof s !== 'string' || !s) return null;
    const out = [];
    for (const part of s.split(',')) {
      const m = /^([0-9a-fA-F-]{36}):([1-9]\d{0,9})$/.exec(part);
      if (!m || !isGuid(m[1]) || !posInt(Number(m[2]))) return null;   // R64 (Astra R63 M2): never the empty number
      out.push([m[1].toLowerCase(), Number(m[2])]);
    }
    for (let i = 1; i < out.length; i++) if (!(out[i - 1][0] < out[i][0])) return null;
    return out;
  }
  /** R63 (Astra R62 H2): a recorded answer for group `id` is complete only with its decision (`decision` when the tablet knows it),
   *  a valid non-empty membership (equal to `frozen`, the membership the tablet holds, when it holds one) and, unless the group is
   *  out of the signer's scope now, entries that are exactly the members (each entry's number in the membership, none twice, none
   *  missing). Returns { n, outOfScope, historical }, or null.
   *  R66 (Astra R65 H3): `saved` is the request as saved on this tablet: { n: its number of members, note: its own note (null or
   *  '' for none; undefined when it cannot be read) }. Every entry's decision carries the ONE note that request would produce.
   *  R67 (Astra R66 M1): every receipt names its signer (`decidedBy`, the saved signer) and the `digest` of the request it records
   *  (gpDigest of the group number, decision, members, the note as written and the signer), computed here from the SAVED request; an
   *  out-of-scope receipt (no entries to compare) is accepted on them alone, and an in-scope one must carry them too. */
  function gpRecorded(r, id, decision, frozen, signer, saved) {
    if (!r || typeof r !== 'object' || typeof r.groupId !== 'string' || r.groupId.toLowerCase() !== String(id).toLowerCase()) return null;
    if (!(r.decision === 'Verify' || r.decision === 'Approve') || (decision && r.decision !== decision)) return null;
    const ms = gpMembers(r.members);
    if (!ms || (frozen !== undefined && ms.map(([i, v]) => `${i}:${v}`).join(',') !== frozen)) return null;
    if (!(gpOff(r.historical) || r.historical === true)) return null;
    const historical = r.historical === true;
    // R65 (Astra R64 M1): a basis only on a historical answer, and then only "decision_notes"
    // R66 (Astra R65 H3): and a historical answer always names that basis (it is said as found from the decision notes)
    if (historical ? r.basis !== GP_NOTES : !gpNone(r.basis)) return null;
    // R66 (Astra R65 H3): the count in the note is the SAVED request's (not the receipt's), and the note is the one that request
    // produces: "Group <hex> (<n> entry|entries)", then ": " and its own trimmed note when it had one. All entries carry it.
    const n = saved && saved.n !== undefined ? saved.n : ms.length;
    if (!posInt(n) || n !== ms.length) return null;
    const ids = new Map(ms), seen = new Set(), tag = gpNoteTag(id, n), by = Number(signer);
    const want = saved && saved.note !== undefined ? gpNoteOf(tag, saved.note) : undefined;
    let common = null;   // the notes every entry so far carries on a matching decision
    if (!posInt(by)) return null;
    // R67 (Astra R66 M1): the signer the receipt names is the saved signer, and its digest is the saved request's (with the note as
    // written: the saved one, or, when it cannot be read, the note every entry carries; out of scope, the tag alone)
    if (r.decidedBy !== by || typeof r.digest !== 'string' || !/^[0-9a-f]{64}$/.test(r.digest)) return null;
    const canon = ms.map(([i, v]) => `${i}:${v}`).join(',');
    const digestOk = note => gpDigest(id, r.decision, canon, note, by) === r.digest;
    // R65 (Astra R64 H2): out of scope, the receipt lists NO entries (the signer can no longer see them); one that lists any is not
    // a receipt the tablet can check, so it is not this group's
    if (r.outOfScope === true) return Array.isArray(r.entries) && !r.entries.length && digestOk(want !== undefined ? want : tag) ? { n: ms.length, outOfScope: true, historical } : null;
    if (!gpOff(r.outOfScope)) return null;
    if (!Array.isArray(r.entries) || r.entries.length !== ms.length) return null;
    for (const e of r.entries) {
      const s = e && typeof e === 'object' ? (e.submission && typeof e.submission === 'object' ? e.submission : e) : null;
      const eid = s && typeof s.submissionId === 'string' ? s.submissionId.toLowerCase() : null;
      if (!eid || !ids.has(eid) || seen.has(eid)) return null;
      // R64 (Astra R63 H3): each entry's own history holds this group's decision on the member's version (a receipt whose entries
      // were decided on another version, or not with this decision, is not this group's receipt)
      // R65 (Astra R64 H2): and that decision is THIS group's: made by this signer (the signed-in person, the record's owner) and
      // carrying this group's note ("Group <number> (<count> entries)", as the server writes it). Another signer's decision on the
      // same version, or one of another group, is not this group's receipt.
      if (!Array.isArray(s.decisions)) return null;
      const notes = new Set(s.decisions.filter(d => d && d.versionNo === ids.get(eid) && d.decision === r.decision && d.decidedBy === by
        && (want !== undefined ? d.note === want : gpTagged(d.note, tag))).map(d => d.note));
      common = common === null ? notes : new Set([...common].filter(x => notes.has(x)));
      if (!common.size) return null;   // R66 (Astra R65 H3): members whose notes differ are not one group's receipt
      seen.add(eid);
    }
    if (![...common].some(digestOk)) return null;   // R67 (Astra R66 M1)
    return { n: ms.length, outOfScope: false, historical };
  }
  /** R65 (Astra R64 H2): the note the server writes on each decision of a group (RegisterService.GroupNote): "Group <number as 32
   *  lowercase hex digits> (<count> entry|entries)", the count with no leading zero, then ": " and the trimmed note when one was given. */
  const gpNoteTag = (id, n) => `Group ${String(id).toLowerCase().replace(/-/g, '')} (${n} ${n === 1 ? 'entry' : 'entries'})`;
  /** R66 (Astra R65 H3): the one note a saved request produces: the tag alone when its own note is blank, else tag + ": " + it trimmed. */
  const gpNoteOf = (tag, note) => typeof note === 'string' && note.trim() ? `${tag}: ${note.trim()}` : tag;
  /** R67 (Astra R66 M1): SHA-256 in plain JavaScript (crypto.subtle is missing on a page served over plain http) of the UTF-8 bytes of
   *  `text`, as 64 lower-case hex digits. Its standard vectors ("" and "abc") are checked by tools/register/e2e/r67_workflow.js. */
  const SHA_PRIMES = (() => { const p = []; for (let n = 2; p.length < 64; n++) if (p.every(q => n % q)) p.push(n); return p; })();
  const shaFrac = x => ((x - Math.floor(x)) * 4294967296) | 0;
  const SHA_K = SHA_PRIMES.map(p => shaFrac(Math.cbrt(p))), SHA_H = SHA_PRIMES.slice(0, 8).map(p => shaFrac(Math.sqrt(p)));
  function utf8Bytes(text) {
    if (typeof TextEncoder === 'function') return new TextEncoder().encode(text);
    const out = [];
    for (let i = 0; i < text.length; i++) {
      let c = text.charCodeAt(i);
      if (c >= 0xd800 && c <= 0xdbff && i + 1 < text.length && (text.charCodeAt(i + 1) & 0xfc00) === 0xdc00) c = 0x10000 + ((c - 0xd800) << 10) + (text.charCodeAt(++i) - 0xdc00);
      else if (c >= 0xd800 && c <= 0xdfff) c = 0xfffd;   // a lone surrogate, as UTF-8 encoders write it
      if (c < 0x80) out.push(c);
      else if (c < 0x800) out.push(0xc0 | c >> 6, 0x80 | c & 63);
      else if (c < 0x10000) out.push(0xe0 | c >> 12, 0x80 | c >> 6 & 63, 0x80 | c & 63);
      else out.push(0xf0 | c >> 18, 0x80 | c >> 12 & 63, 0x80 | c >> 6 & 63, 0x80 | c & 63);
    }
    return out;
  }
  function sha256Hex(text) {
    const bytes = utf8Bytes(String(text)), l = bytes.length, words = new Array(((l + 8) >> 6) * 16 + 16).fill(0);
    for (let i = 0; i < l; i++) words[i >> 2] |= bytes[i] << (24 - (i & 3) * 8);
    words[l >> 2] |= 0x80 << (24 - (l & 3) * 8);
    words[words.length - 2] = Math.floor(l / 536870912);   // the length in bits, as two 32-bit words
    words[words.length - 1] = (l * 8) | 0;
    const ror = (x, n) => (x >>> n) | (x << (32 - n)), w = new Array(64), h = SHA_H.slice();
    for (let j = 0; j < words.length; j += 16) {
      for (let i = 0; i < 64; i++) {
        if (i < 16) { w[i] = words[j + i] | 0; continue; }
        const a = w[i - 15], b = w[i - 2];
        w[i] = (w[i - 16] + (ror(a, 7) ^ ror(a, 18) ^ (a >>> 3)) + w[i - 7] + (ror(b, 17) ^ ror(b, 19) ^ (b >>> 10))) | 0;
      }
      let [a, b, c, d, e, f, g, k] = h;
      for (let i = 0; i < 64; i++) {
        const t1 = (k + (ror(e, 6) ^ ror(e, 11) ^ ror(e, 25)) + ((e & f) ^ (~e & g)) + SHA_K[i] + w[i]) | 0;
        const t2 = ((ror(a, 2) ^ ror(a, 13) ^ ror(a, 22)) + ((a & b) ^ (a & c) ^ (b & c))) | 0;
        k = g; g = f; f = e; e = (d + t1) | 0; d = c; c = b; b = a; a = (t1 + t2) | 0;
      }
      [a, b, c, d, e, f, g, k].forEach((x, i) => { h[i] = (h[i] + x) | 0; });
    }
    return h.map(x => (x >>> 0).toString(16).padStart(8, '0')).join('');
  }
  /** R67 (Astra R66 M1): the digest the server sends on every group receipt (DecisionGroup.Digest): SHA-256 of "<group number as 32
   *  lower-case hex digits>\n<decision>\n<members>\n<the note as written on every member>\n<signer>". */
  const gpDigest = (id, decision, members, writtenNote, signer) => sha256Hex(`${String(id).toLowerCase().replace(/-/g, '')}\n${decision}\n${members}\n${writtenNote}\n${signer}`);
  /** R66 (Astra R65 H3): the note a saved group request was sent with (null for none: R60-R65 groups carry none). */
  const gpSavedNote = rec => typeof rec.note === 'string' && rec.note.trim() ? rec.note : null;
  function gpTagged(note, tag) {
    if (typeof note !== 'string') return false;
    if (note === tag) return true;
    if (!note.startsWith(tag + ': ')) return false;
    const rest = note.slice(tag.length + 2);
    return rest.length > 0 && rest === rest.trim();
  }
  /** 'recorded' or 'outOfScope' for a receipt of exactly this group (number, decision and frozen membership, and R63: its entries
   *  are exactly the members unless out of scope); null for any other 200.
   *  R65 (Astra R64 H2): each entry's decision is this signer's, under this group's note. Returns { state, g }. */
  function receiptOf(r, rec) {
    // R64 (Astra R63 H3): a receipt that says anything but "recorded" contradicts itself
    if (!r || typeof r !== 'object' || (r.settled !== undefined && r.settled !== null && r.settled !== 'recorded')) return null;
    // R66 (Astra R65 H3): against the SAVED request: its member count and its own note
    const g = gpRecorded(r, rec.groupId, rec.decision, membersOf(rec.items), rec.uid, { n: rec.items.length, note: gpSavedNote(rec) });
    return !g ? null : { state: g.outOfScope ? 'outOfScope' : 'recorded', g };
  }
  /** R62 (Astra R61 H1): only the REGISTER's refusal of this very group number is definitive: a 4xx (but 401, the session, and 408 and
   *  429, try again) whose values carry "group:<this number>". After its record lookup the server closes a number it refuses, so it
   *  can never be recorded later. A proxy's refusal, a 4xx without the marker, a 5xx or a network failure leave the group pending. */
  const refusedGroup = (x, groupId) => x.status >= 400 && x.status < 500 && ![401, 408, 429].includes(x.status)
    && Array.isArray(x.args) && x.args.some(a => String(a) === 'group:' + String(groupId).toLowerCase());
  /** R62 (Astra R61 H2): sent only by the session of the signer who confirmed it (or who checks it now), with that session's token.
   *  R69 (Astra R68 H4): `text` is the exact slot text it is sent from; its receipt or refusal clears the slot only while it still
   *  holds exactly that text (gpClear), else the record is left and the person reviews it again. */
  async function groupSend(rec, sess, text) {
    if (!sess || S.session !== sess || sess.userId !== rec.uid) return null;   // another person: the group stays in its signer's slot
    // a 401 ends the session while the group is on its way: the sign-in screen stays (the group stays on the tablet for its signer)
    const redraw = () => gpRedraw(sess);
    // R70 (Astra R69 M4): every completion or refusal is said only while the signer who sent it is still the one on this screen,
    // checked again after each await (the slot's lock can be held by another tab while the next person signs in); the slot of the
    // signer is settled whoever is on the screen
    // R74: what was said is also returned ({ state, text }: recorded, refused, pending), for the selected-review row to show and focus
    let out = null;
    // R129: the server says "Nothing was decided" itself; its days are shown as on every other screen
    const undecided = m => /^Nothing was decided: /.test(m) ? tr(m).replace(/\b\d{4}-\d\d-\d\d\b/g, d => fmtDate(d)) : T('Nothing was decided: {0}', m);
    const say = (msg, state) => { out = { state, text: tr(msg) }; if (S.session === sess) toast(msg); };
    let r;
    try { r = await call('/api/register/decisions/group', { method: 'POST', session: sess, body: { groupId: rec.groupId, decision: rec.decision, items: rec.items, note: gpSavedNote(rec) } }); }
    catch (x) {
      if (x.notSent) return { state: 'pending', text: tr('Confirmation pending: the group is kept on this tablet; press Check the pending group.') };
      if (x.code === 'group_reconcile' && refusedGroup(x, rec.groupId)) {
        // R64 (Astra R63 H2): decisions of this signer are already recorded under this number, but this retry is not their exact
        // replay: nothing new was decided, and those decisions exist. The group (number and membership) stays in the slot, never
        // cleared here; the HOD reconciles it.
        gpSaid.set(gpSaidKey(rec.uid, GP_INTACT + rec.groupId), 'reconcile');
        say(GP_SAID.reconcile, 'pending');
        redraw();
        return out;
      }
      if (refusedGroup(x, rec.groupId)) {
        // the register answered and refused this group number: nothing of it was recorded and it never can be, so it is no longer pending
        const cl = await gpClear(rec, text);
        if (cl === 'changed' || cl === 'failed') { say(cl === 'changed' ? GP_CHANGED_SEND : undecided(x.message), 'pending'); redraw(); return out; }
        gpSaid.delete(gpSaidKey(rec.uid, GP_INTACT + rec.groupId));
        say(x.code === 'stale_version' || x.code === 'decided_meanwhile' || x.code === 'not_verified'
          ? tr('Nothing was decided: a booking in this row changed or cannot be decided by you. The list is refreshed: check it and decide again.')
          : undecided(x.message), 'refused');
      } else say(T('Confirmation pending: {0} The group is kept on this tablet; press Check the pending group.', x.message), 'pending');
      redraw();
      return out;
    }
    const got = receiptOf(r, rec);
    const n = fmtN(rec.items.length), one = rec.items.length === 1;
    // R61 (Astra R60 H1): only a receipt for this very group settles it; any other answer leaves it pending
    if (!got) say(tr('The server answered, but the answer could not be confirmed as the receipt for this group. The group is kept on this tablet; press Check the pending group.'), 'pending');
    else {
      const cl = await gpClear(rec, text);
      if (cl === 'changed' || cl === 'failed') { say(cl === 'changed' ? GP_CHANGED_SEND : tr('The group could not be cleared from this tablet, so it is kept. Press Check the pending group again.'), 'pending'); redraw(); return out; }
      gpSaid.delete(gpSaidKey(rec.uid, GP_INTACT + rec.groupId));
      // R65 (Astra R64 M2): a group the server found from the decision notes (historical) is said with that basis
      say(got.g.historical ? gpRecordedSaid(got.g, rec.decision)
        : got.state === 'outOfScope' ? 'This group was recorded. You can no longer see its entries.'
        : r.replayed ? one ? 'Confirmed: this 1 booking had been recorded.' : T('Confirmed: this group of {0} bookings had been recorded.', n)
          : rec.decision === 'Verify' ? one ? '1 booking verified as a correct entry.' : T('{0} bookings verified as correct entries.', n) : one ? '1 booking approved and signed.' : T('{0} bookings approved and signed.', n), 'recorded');
    }
    redraw();
    return out;
  }
  const GROUP_PAUSED = 'Group decisions are paused on this browser: it cannot reserve a group safely between its tabs. Decide each booking on its own below, or use an up-to-date browser.';
  /** R77 (Astra R76 H2): an entry whose wheels, booking and maker can be shown in the confirmation.
   *  R78 (Astra R77 M2): checked against the choice it stands for and the fields the confirmation actually shows: the same booking
   *  number and version as chosen, a maker's name, a readable booking time, a payload object (never an array), and a whole-number
   *  quantity that AGREES with what the member line says: a rejection's wheels (payload.quantity) and category, a rework's operations
   *  (payload.operations) and booking point; any other booking counts 1. R77 accepted quantity 0 beside payload.quantity 1, so the
   *  headline said 0 wheels while the line said × 1. */
  function memberKnown(e, i, g) {
    return !!i && entryKnown(e, g) && e.submissionId.toLowerCase() === String(i.submissionId).toLowerCase() && e.version === i.version;
  }
  function entryKnown(e, g) {
    if (!e || twice.has(e) || !isGuid(e.submissionId) || !posInt(e.version)) return false;
    if (typeof e.makerName !== 'string' || !e.makerName.trim()) return false;
    return bookingKnown(g.kind, g.productionDate, e, e.payload, e.quantity);
  }
  // The date in the row heading is part of the decision. Both copies of a casting day must agree.
  function bookingKnown(kind, day, e, p, quantity) {
    if (!isoDay(day) || !timeOf(e.createdAt) || !p || typeof p !== 'object' || Array.isArray(p)) return false;
    if (e.castingDate != null && (!isoDay(e.castingDate) || (p.castingDate != null && e.castingDate !== p.castingDate))) return false;
    return Number.isInteger(quantity) && quantity >= 0 && payloadKnown(kind, p, quantity);
  }
  // Submission cards have no separate summary quantity. Check the payload being shown (possibly amended).
  function submissionKnown(s, p) {
    const current = currentRecord(s);
    if (!current || !isGuid(s.submissionId) || !timeOf(current.submittedAt)) return false;
    const quantity = s.kind === 'Rejection' ? p?.quantity : s.kind === 'Rework' ? p?.operations : 1;
    return bookingKnown(s.kind, s.productionDate, s, p, quantity);
  }
  const UNREADABLE_BOOKING = 'This booking could not be shown in full. Refresh before deciding it.';
  const UNREADABLE_SHOWN = 'This booking could not be shown in full.';
  // Astra R82 follow-up M2: a chosen booking whose ID was found repeated in its row (a copy shown or not)
  const CHOSEN_TWICE = 'listed more than once in this row, so it cannot be decided until the whole row is read again';
  const CHOSEN_TWICE_NOT_SENT = 'Nothing was sent: a booking you chose is listed more than once in this row or could not be checked. Take it out, or read the whole row again, then confirm.';
  const REPEATED_ONE = '{0} booking in this row could not be shown in full and is not included. Refresh before deciding it.';
  const REPEATED_MANY = '{0} bookings in this row could not be shown in full and are not included. Refresh before deciding them.';
  /** R79 (Astra R78 H1): every field the member line shows is checked by the same rules the server books by (RegisterRules.Validate),
   *  for every kind: a leak test with no Pass or Fail, a transfer with no direction, a production count with no machine, or a WIP count
   *  with no area is never confirmed. R78 checked only the quantity of kinds other than rejection and rework, and the line then said
   *  "Pass" for a leak booking whose result was missing. A production of 0 and a WIP count of 0 stay valid, as the server books them. */
  /** R79 (Astra R78 M1): the details of one version of a booking that never change: its wheels, payload, maker and booking time. Two
   *  answers for the same version that differ here are not the same booking as shown, whatever else agrees. Keys are compared sorted. */
  const canonDeep = v => Array.isArray(v) ? '[' + v.map(canonDeep).join(',') + ']'
    : v && typeof v === 'object' ? '{' + Object.keys(v).filter(k => v[k] !== undefined).sort().map(k => JSON.stringify(k) + ':' + canonDeep(v[k])).join(',') + '}'
    : JSON.stringify(v === undefined ? null : v);
  const detailsOf = e => canonDeep({ quantity: e.quantity, payload: e.payload, makerName: e.makerName, createdBy: e.createdBy, createdAt: e.createdAt, stationCode: e.stationCode, machineId: e.machineId ?? null, castingDate: e.castingDate ?? null });
  const sameDetails = (a, b) => !!a && !!b && detailsOf(a) === detailsOf(b);
  const REJECT_CATS = ['WarmUp', 'Setting', 'Casting', 'MR', 'CRAM'];
  const REWORK_OLD_STAGES = ['GDC', 'MC', 'PT', 'FI'], REWORK_OLD_OPS = ['Runout', 'Welding', 'Casting', 'BearingBore', 'Paint'];
  const MOVE_PLACES = ['GDC', 'HT', 'MC', 'PT', 'FI', 'STORE', 'CUSTOMER'];
  function payloadKnown(kind, p, qty) {
    const word = v => typeof v === 'string' && v.trim() !== '';
    const whole = (v, lo, hi) => Number.isInteger(v) && v >= lo && v <= hi;
    // R82 (Astra R81 M1): a casting date the booking carries, of any kind, is a real day written exactly; an absent one (no key, or
    // null) keeps each kind's own rule below (a rejection's is optional, a leak test's is required). R81 checked only the leak test's,
    // so a rejection cast on 2031-02-29 was confirmed and shown as "Cast on Sat, Mar 1 2031".
    if (p.detectedLocal != null && (kind !== 'Rejection' || typeof p.detectedLocal !== 'string' || !/^\d{4}-\d{2}-\d{2}T(?:[01]\d|2[0-3]):[0-5]\d$/.test(p.detectedLocal) || !isoDay(p.detectedLocal.slice(0,10)))) return false;
    if (p.castingDate != null && !isoDay(p.castingDate)) return false;
    switch (kind) {
      case 'Rejection':
        return REJECT_CATS.includes(p.category) && (!['Casting', 'MR', 'CRAM'].includes(p.category) || word(p.defect)) && posQty(p.quantity) && p.quantity === qty;
      case 'Rework':
        if (!posQty(p.operations) || p.operations !== qty) return false;
        return isGroup(p.reworkStage) ? word(p.bookingPoint) && word(p.reworkOperation) && word(p.defect)
          : REWORK_OLD_STAGES.includes(p.reworkStage) && REWORK_OLD_OPS.includes(p.reworkOperation);
      case 'LeakTest':
        return qty === 1 && word(p.wheelId) && isoDay(p.castingDate) && (p.leakResult === 'Pass' || p.leakResult === 'Fail');   // R80: the casting date, as the server requires; R81: a real day, exactly
      case 'Production':
        return qty === 1 && posInt(p.machineId) && whole(p.produced, 0, QTY_MAX);
      case 'Transfer':
        return qty === 1 && (p.direction === 'Transfer' || p.direction === 'Return') && MOVE_PLACES.includes(p.fromLocation) && MOVE_PLACES.includes(p.toLocation)
          && p.fromLocation !== p.toLocation && posQty(p.quantity);
      case 'WipCount':
        return qty === 1 && (p.wipLocation === 'HT' || p.wipLocation === 'MC') && (p.wipBoundary == null || p.wipBoundary === 'Opening' || p.wipBoundary === 'Closing')
          && whole(p.countedQuantity, 0, COUNT_MAX);
      default: return false;   // a kind this tablet does not know is never confirmed
    }
  }
  async function groupDecide(g, decision, items, members) {
    // R62 (Astra R61 H2): the confirmation, the reservation and the send belong to the session that confirmed
    // R74: returns what happened ({ state, text }): cancelled, notSent (nothing reserved or sent), or groupSend's answer
    const sess = S.session; if (!sess) return null;
    if (!gpHasLocks()) { toast(GROUP_PAUSED); return { state: 'notSent', text: tr(GROUP_PAUSED) }; }   // R62 (Astra R61 H3)
    if (await groupFirst()) return { state: 'notSent', text: tr('A group decision kept on this tablet was dealt with first, so your selection was not sent. It is still selected: confirm it again.') };   // the earlier group first
    // R77 (Astra R76 H2): every frozen member by its own entry at exactly the version frozen (the row's lookup, or the cards of the
    // whole row on the row's own button): the quantity and the list are the sum and the list of ALL of them, never of the cards on
    // screen. A member without its entry is not confirmed: nothing is reserved or sent
    const byId = members instanceof Map ? members : new Map(g.entries.map(e => [e.submissionId, e]));
    const ents = items.map(i => { const e = byId.get(i.submissionId); return e && e.version === i.version && memberKnown(e, i, g.combined ? g.origins.get(e.submissionId) : g) ? e : null; });
    if (ents.some(e => !e)) { const said = tr('A booking you chose could not be shown in full in the confirmation, so nothing was sent. Press Refresh, then confirm again.'); toast(said); return { state: 'notSent', text: said }; }
    const qty = ents.reduce((a, e) => a + e.quantity, 0);
    const what = g.unit === 'wheels' ? Tn(qty, '{0} wheel', '{0} wheels') : g.unit === 'operations' ? Tn(qty, '{0} operation', '{0} operations') : Tn(qty, '{0} entry', '{0} entries');
    const ok = await ask({ title: decision === 'Verify' ? T('Correct Entry for {0} bookings?', fmtN(items.length)) : T('Approve {0} bookings?', fmtN(items.length)), okText: decision === 'Verify' ? 'Correct Entry for all' : 'Approve all', okClass: 'ok',
      body: [el('p', { class: 'meta', text: g.combined ? 'Forward for approval' : T('{0} · {1} · {2}', fmtDate(g.productionDate), g.shiftCode, defectLabel(g)) }),
        el('p', { class: 'meta', text: items.length === 1 ? T('1 booking, {0}, at the version shown.', what) : T('{0} bookings, {1}, each at the version shown.', fmtN(items.length), what) }),
        el('p', { text: decision === 'Verify' ? 'Each booking gets its own Correct Entry record. If any booking changed or was decided meanwhile, nothing is recorded and the list is refreshed.' : 'Each booking is signed at the exact version that was verified. If any booking changed or was decided meanwhile, nothing is recorded and the list is refreshed.' }),
        // R74: the frozen members, each by its booking and the version that will be signed; nothing that arrives later is added
        el('p', { class: 'meta', text: items.length === 1 ? tr('Exactly this 1 booking is decided; a booking that arrives after this is not included:') : T('Exactly these {0} bookings are decided; a booking that arrives after this is not included:', fmtN(items.length)) }),
        el('ol', { class: 'members', tabIndex: 0, 'aria-label': T('The {0} bookings to decide', fmtN(items.length)) }, items.map((i, n) => {
          const e = ents[n];
          const context=g.combined?g.origins.get(e.submissionId):null;
          return el('li', { text: (context?[context.productionDate,context.shiftCode,context.stationCode].join(' · ')+' · ':'')+T('Entry {0} · version {1} · {2} · booked by {3} at {4}', entryNo(e), i.version, describe(g.kind, e.payload || {}).title, e.makerName, fmtTime(e.createdAt)) });
        }))] });
    if (!ok || S.session !== sess) return { state: 'cancelled' };
    // R61 (Astra R60 H2): the slot is reserved after the confirmation and BEFORE the send, in one locked step; a group that another tab
    // reserved meanwhile is left as it is, and a group this tablet cannot keep is not sent at all
    const rec = { groupId: Outbox.newId(), decision, items, at: new Date().toISOString(), uid: sess.userId };
    const res = await gpReserve(rec, sess);
    if (res === 'moved') return null;   // another person is signed in now: nothing was reserved or sent, nothing is said to them
    if (res && res.reserved) return await groupSend(rec, sess, res.text);
    if (S.session !== sess) return null;
    const said = res === 'failed' ? 'This tablet could not keep the group decision, so it was not sent. Nothing was decided. Check that this browser can store data (not a private window, storage not full), then try again.'
      : res.foreign ? 'A group decision saved in your place on this tablet belongs to another signer. Set it aside first (see "Group record of another signer" on this screen). Nothing was sent.'
      : res.damaged ?'A group decision kept on this tablet is damaged. Check it first (see "Damaged group record" on this screen). Nothing was sent.'
        : 'Another group decision of yours is waiting for confirmation (sent from another tab or window), so this one was not sent. Check the pending group, then decide this row again.';
    toast(said);
    gpRedraw(sess);
    return { state: 'notSent', text: tr(said) };
  }

  /** R59: the cavity drill-down of a reject row: each cavity (or "unreadable") with its wheels and bookings. A cavity is never a shift. */
  function cavityLine(g) {
    if (g.kind !== 'Rejection') return '';
    const by = new Map();
    for (const e of g.entries) {
      const p = e.payload || {};
      const c = p.cavityUnreadable ? tr('unreadable') : p.dieId ? (dieCavity(p.modelId, p.dieId) || T('die {0}', p.dieId)) : tr('not recorded');
      const x = by.get(c) || { q: 0, n: 0 }; x.q += e.quantity; x.n++; by.set(c, x);
    }
    return el('p', { class: 'meta', text: T('By cavity: {0}', [...by].map(([c, x]) => T(x.n === 1 ? '{0}: {1} wheels ({2} booking)' : '{0}: {1} wheels ({2} bookings)', c, fmtN(x.q), fmtN(x.n))).join(' · ')) });
  }

  /** R66 (Astra R65 H2): what a review entry's rework result was recorded against (ReviewEntry.outcomeBinding, outcomeBoundId,
   *  outcomeBoundVersion): "against the booking as booked vN", "against amendment xxxxxxxx vN", or "Binding unknown — HOD reconciles"
   *  (also for an amendment named incompletely); '' when the server names no binding.
   *  R67 (Astra R66 H3): said by the one formatter of History and the stored-decision check (outcomeBindingSaid), with the reason
   *  (outcomeBindingReason) when the binding is unknown and the server names why. */
  function reviewEntryBinding(e) {
    if (e.outcomeBinding === null || e.outcomeBinding === undefined) return '';
    // R69 (Astra R68 M1): a row's binding that contradicts itself (the booking at another version than the row's result) is "Binding
    // not confirmed", by the same check as History and "Check the stored decision"
    const o = { binding: e.outcomeBinding, boundId: e.outcomeBoundId, boundVersion: e.outcomeBoundVersion, reason: e.outcomeBindingReason, versionNo: e.version };
    const b = outcomeBindingSaid(outcomeBindingAgrees(o, undefined, e.submissionId) ? o : null, e.submissionId);
    return b.text + (b.reason ? ' ' + b.reason : '');
  }
  function reviewEntryCard(g, e) {
    const me = S.session.userId;
    // R56 (Astra R55 H1): the booking's own contents (the version being signed), in the same words as everywhere else: a
    // production count of 247 with "no rejects" confirmed reads so, not "Production count × 1"
    const p = e.payload || {};
    const d = describe(g.kind, p);
    const li = el('li', { class: 'entry' }, el('div', { class: 'row between' },
      el('h3', { text: d.heading }),
      el('span', { class: 'chip ' + e.status.toLowerCase(), text: tr(e.statusText) })));
    d.lines.forEach(l => li.append(el('p', { class: 'meta', text: l })));   // R57 (Astra R56 L1): the remarks are one of these lines
    addAge(li, e);
    const facts = [T('Booked by {0} at {1}', e.makerName, fmtTime(e.createdAt)), T('Version {0}', e.version) + (e.versions > 1 ? ' · ' + tr('corrected') : '')];
    // R74: two weld punches told apart; R75 (Astra R74 M3): by the booking reference and the punch time to the second, on every card
    facts.unshift(T('Booking {0}', bookingRef(e.submissionId)));
    if (g.kind === 'Rework') facts[1] = T('Booked by {0} at {1}', e.makerName, fmtTimeSec(e.createdAt));
    li.append(el('p', { class: 'meta', text: facts.join(' · ') }));
    if (e.verifierName) li.append(el('p', { class: 'meta', text: T('Verified as a correct entry by {0}', e.verifierName) }));
    if (e.returnReason) li.append(el('p', { class: 'note bad', text: T('Wrong entry: {0}', reasonLabel(e.returnReason)) + (e.returnNote ? ' · ' + e.returnNote : '') }));
    // R59 revised (plant rule, 7 Dec): the Section Incharge's rework result (who and when), apart from Correct / Wrong Entry
    // R66 (Astra R65 H2): and the booking it was recorded against (outcomeBinding); "unknown" is said so, never as the latest amendment
    const bound = reviewEntryBinding(e);
    if (e.reworkOutcome) li.append(el('p', { class: 'meta outcome', text: T(e.reworkOutcome === 'ReworkPass' ? 'Rework PASS recorded by {0} at {1}' : 'Rework FAIL recorded by {0} at {1}', e.outcomeByName || '–', fmtTime(e.outcomeAt)) + (bound ? ' · ' + bound : '') }));
    const hist = el('div');
    li.append(hist);
    const row = el('div', { class: 'row' });
    const known = entryKnown(e, g), canReturn = isGuid(e.submissionId) && posInt(e.version) && !twice.has(e);
    const decideOne = decision => reviewDecide(e, decision, g);
    if (e.createdBy === me) li.append(el('p', { class: 'note', text: 'You made this booking, so another reviewer decides on it.' }));
    else if (e.status === 'Submitted') row.append(
      el('button', { type: 'button', class: 'btn ok', text: 'Correct Entry', disabled: !known, onclick: oneTap(() => decideOne('Verify')) }),
      el('button', { type: 'button', class: 'btn danger', text: 'Wrong Entry', disabled: !canReturn, onclick: oneTap(() => decideOne('Return')) }));
    else if (e.status === 'Verified' && isPlantQm()) {
      if (e.verifiedBy === me) li.append(el('p', { class: 'note', text: 'You verified this booking, so another approver signs it.' }));
      else row.append(
        el('button', { type: 'button', class: 'btn ok', text: 'Approve', disabled: !known, onclick: oneTap(() => decideOne('Approve')) }),
        el('button', { type: 'button', class: 'btn', text: 'Return', disabled: !canReturn, onclick: oneTap(() => decideOne('Return')) }));
    } else if (e.status === 'Verified') li.append(el('p', { class: 'note', text: 'Verified: the HOD approves it.' }));
    if (g && g.kind === 'Rework' && !e.reworkOutcome && e.createdBy !== me && !isPlantQm() && ['Submitted', 'Verified', 'Approved'].includes(e.status)) row.append(
      el('button', { type: 'button', class: 'btn', text: 'Rework PASS', disabled: !known, onclick: () => decideOne('ReworkPass') }),
      el('button', { type: 'button', class: 'btn', text: 'Rework FAIL', disabled: !known, onclick: () => decideOne('ReworkFail') }));
    // Fable R82 L7: the note only on a card where it holds a decision back (not an approved booking or the maker's own)
    if (!known || !canReturn) { const held = [...row.querySelectorAll('button:disabled')]; if (held.length) li.append(unreadableNote(...held)); }
    if (e.versions > 1 || e.status === 'Verified') row.append(el('button', { type: 'button', class: 'btn', text: 'History', onclick: async ev => {
      ev.target.disabled = true;
      try {
        const v = await call(`/api/register/submissions/${e.submissionId}`);
        const s = v.submission;
        hist.replaceChildren(el('ol', { class: 'history' }, s.versions.map(x => el('li', { text: T('Version {0} by {1} at {2}', x.versionNo, personName(x.submittedBy), fmtTime(x.submittedAt)) + (x.note ? ` (“${x.note}”)` : '') })),
          s.decisions.map(d => el('li', { text: T(d.decision === 'Verify' ? 'Verified by {0} at {1}' : d.decision === 'Approve' ? 'Approved by {0} at {1}' : d.decision === 'Return' ? 'Returned by {0} at {1}' : d.decision === 'ReworkPass' ? 'Rework PASS recorded by {0} at {1}' : d.decision === 'ReworkFail' ? 'Rework FAIL recorded by {0} at {1}' : 'Voided by {0} at {1}', personName(d.decidedBy), fmtTime(d.decidedAt)) + (d.reasonCode ? ' · ' + reasonLabel(d.reasonCode) : '') + (d.note ? ' · ' + d.note : '')
            // R66 (Astra R65 H2): a stored rework result with the booking it was recorded against
            // R67 (Astra R66 H3): as the SERVER established it (`outcomes`, matched by version, result, signer and time), never the raw
            // stored number; a result no entry accounts for is "Binding not confirmed"
            + (d.decision === 'ReworkPass' || d.decision === 'ReworkFail' ? ' · ' + (b => b.text + (b.reason ? ' ' + b.reason : ''))(outcomeBindingSaid(historyOutcome(d, s, v.outcomes), s.submissionId)) : '') }))));
        if (v.changesFromPrevious && v.changesFromPrevious.length) hist.append(el('p', { class: 'diff', text: T('Changed: {0}', changesText(v.changesFromPrevious)) }));
      } catch (x) { toast(x.message); ev.target.disabled = false; }
    } }));
    if (row.childNodes.length) li.append(row);
    return li;
  }

  /** R66 (Astra R65 H2): the booking a rework result is bound to as SHOWN to the Section Incharge: the amendment in force and its
   *  version, or the rework booking itself at the version shown (as the server stores it: effectiveId = the booking's own number).
   *  R67: `e` may also be a result kept on this tablet (ocRecord), which carries the same fields. */
  function outcomeShown(e) {
    const amended = !!e.effectiveId;
    return { amended, id: String(amended ? e.effectiveId : e.submissionId).toLowerCase(), version: amended ? e.effectiveVersion ?? null : e.version };
  }
  const lowerId = v => typeof v === 'string' ? v.toLowerCase() : null;
  /** R66 (Astra R65 H2): the reply to a rework result confirms it only when it holds, on THIS booking, a decision of the result pressed
   *  on the version shown, by the person who pressed it, bound to exactly the booking shown; and its `effective` agrees (null for the
   *  booking itself, else that amendment and version).
   *  R67 (Astra R66 H2): and its stored records agree with each other (outcomesRead): `outcomes` holds that result for the version, as
   *  the decisions and `outcome` do. */
  /** R70 (Astra R69 H1, M1): returns 'yes' (confirmed), 'note' (the same signer, result and booking, but stored with ANOTHER note:
   *  not a confirmation) or false. The result is read from the `outcomes` entry of the version PRESSED, never from `outcome` (the
   *  current version's): a replay of a press on a version since corrected is answered with the booking at its later version. The
   *  note of the press (trimmed; empty = none) must be the stored one. */
  function outcomeConfirmed(r, e, decision, sess) {
    const s = r && typeof r === 'object' && !Array.isArray(r) ? r.submission : null;
    if (!s || typeof s !== 'object' || lowerId(s.submissionId) !== String(e.submissionId).toLowerCase() || !Array.isArray(s.decisions)) return false;
    const shown = outcomeShown(e), by = sess && sess.userId;
    if (!posInt(by) || !posInt(e.version) || !posInt(shown.version)) return false;
    if (!Object.prototype.hasOwnProperty.call(r, 'effective')) return false;
    const f = r.effective;
    if (shown.amended ? !(f && typeof f === 'object' && lowerId(f.submissionId) === shown.id && f.version === shown.version) : f !== null) return false;
    // the stored records agree with each other (outcomesRead: `outcomes`, the decisions and `outcome`), and the entry of the version
    // pressed holds this result, by this signer, bound to the booking shown
    const c = outcomesRead(r, e.submissionId);
    const o = c.ok ? c.byVersion.get(e.version) : null;
    if (!o || o.decision !== decision || o.versionNo !== e.version || o.decidedBy !== by || o.binding !== (shown.amended ? 'amendment' : 'booking')
      || o.boundId !== shown.id || o.boundVersion !== shown.version) return false;
    if (!s.decisions.some(d => d && typeof d === 'object' && d.decision === decision && d.versionNo === e.version && d.decidedBy === by
      && lowerId(d.effectiveId) === shown.id && d.effectiveVersion === shown.version)) return false;
    const agrees = ocNoteAgrees(e, ocStoredNote(o));
    return agrees === true ? 'yes' : agrees === false ? 'note' : false;
  }
  /** R74 (Astra R73 M1): the booking's own history establishes that it moved on from version `pressed` to version `current`: its
   *  `versions` list (of this booking: the reply's submission was matched to it) is readable, numbers each version once, holds the
   *  version pressed AND the current one, and the current one is the latest recorded. A reply that only CLAIMS a later version (no
   *  such version listed, the list missing or contradictory) settles nothing. */
  function ocLaterShown(s, pressed, current) {
    if (!s || !Array.isArray(s.versions) || !posInt(pressed) || !posInt(current) || current <= pressed) return false;
    const nos = new Set();
    for (const x of s.versions) {
      if (!x || typeof x !== 'object' || !posInt(x.versionNo) || nos.has(x.versionNo)) return false;
      nos.add(x.versionNo);
    }
    return nos.has(pressed) && nos.has(current) && Math.max(...nos) === current;
  }
  /** R66 (Astra R65 H2): the server's `outcome` of a rework booking (the result stored for its current version), read strictly:
   *  { decision, versionNo, decidedBy, decidedAt, binding, boundId (lowercase or null), boundVersion }; null when it is absent or
   *  malformed. "booking" names the booking's own number, "amendment" another one, both with a version; "unknown" names none.
   *  R67 (Astra R66 L1): an entry of `outcomes` is read the same way, with `reason` (for "unknown": a reason the tablet knows, else
   *  null) and `decidedAt` (a time, which the decisions are matched by). */
  function outcomeRead(o, bookingId) {
    if (!o || typeof o !== 'object' || Array.isArray(o)) return null;
    if (!(o.decision === 'ReworkPass' || o.decision === 'ReworkFail') || !posInt(o.versionNo) || !posInt(o.decidedBy) || Number.isNaN(utcMs(o.decidedAt))) return null;   // R73 (Astra R72 L1): a time as the server writes it
    const own = String(bookingId).toLowerCase(), id = isGuid(o.boundId) ? o.boundId.toLowerCase() : null;
    const ok = o.binding === 'booking' ? id === own && posInt(o.boundVersion)
      : o.binding === 'amendment' ? !!id && id !== own && posInt(o.boundVersion)
      : o.binding === 'unknown' ? (o.boundId === null || o.boundId === undefined) && (o.boundVersion === null || o.boundVersion === undefined) : false;
    // R70 (Astra R69 M1): the stored result's note (`outcomes` entries carry it: a string or null); undefined when the server sent
    // none (an older server: the decision row's note is read instead, ocStoredNote); anything else is not a result
    const hasNote = Object.prototype.hasOwnProperty.call(o, 'note');
    if (hasNote && !(o.note === null || typeof o.note === 'string')) return null;
    // R72 (Astra R71 M1): the reason as sent (a string or null), compared between `outcome` and its entry (outcomesRead)
    const hasReason = Object.prototype.hasOwnProperty.call(o, 'reason');
    if (hasReason && !(o.reason === null || typeof o.reason === 'string')) return null;
    return ok ? { decision: o.decision, versionNo: o.versionNo, decidedBy: o.decidedBy, decidedAt: o.decidedAt, binding: o.binding, boundId: id, boundVersion: o.binding === 'unknown' ? null : o.boundVersion,
      reason: o.binding === 'unknown' && Object.prototype.hasOwnProperty.call(BINDING_REASONS, o.reason) ? o.reason : null,
      note: hasNote ? ocNote(o.note) : undefined, rawReason: hasReason ? o.reason : undefined } : null;
  }
  /** R70 (Astra R69 M1): a note as the register keeps it: trimmed, and an empty one is none (null).
   *  R71 (Astra R70 L1): trimmed of exactly the characters the server trims (RegisterService.NoteSpace): U+0009–U+000D, U+0020,
   *  U+0085, U+00A0, U+1680, U+2000–U+200A, U+2028, U+2029, U+202F, U+205F, U+3000 and U+FEFF (JavaScript's trim() kept U+0085,
   *  which .NET trimmed). Case and inner spaces are kept. */
  const OC_SPACE = '\\u0009-\\u000D\\u0020\\u0085\\u00A0\\u1680\\u2000-\\u200A\\u2028\\u2029\\u202F\\u205F\\u3000\\uFEFF';
  const OC_TRIM = new RegExp(`^[${OC_SPACE}]+|[${OC_SPACE}]+$`, 'g');
  const ocNote = v => typeof v === 'string' && v.replace(OC_TRIM, '') ? v.replace(OC_TRIM, '') : null;
  /** R70 (Astra R69 M1): the note stored with the result `o` (an outcomesRead entry) of booking view `s` (its submission): the
   *  entry's own note, else that of its PASS/FAIL decision row on the same version (an older server's entry carries none). */
  // R73 (Astra R72 M1): the note outcomesRead resolved for the version (every copy present agreeing, `outcome`'s included); undefined
  // when no copy carries one. (R72 read the entry and the decision row again here, and a missing decision note read as none.)
  function ocStoredNote(o) { return o ? o.storedNote : undefined; }
  /** R70 (Astra R69 M1): the press's note agrees with the stored one; a press kept by R67/R68 has no note kept (`note` undefined),
   *  so its note cannot be compared (null: not known). */
  // R73 (Astra R72 M1): 'unknown' when the stored note is not established (never a confirmation, never "another note")
  const ocNoteAgrees = (rec, stored) => rec.note === undefined ? null : stored === undefined ? 'unknown' : ocNote(rec.note) === stored;
  /** R67 (Astra R66 H2): two stored times are the same instant (the server writes them alike; a time without its zone is UTC). */
  // R73 (Astra R72 L1): only a time as the server writes it (ISO 8601 date and time, up to 7 decimals, with Z, an offset, or no zone
  // for UTC) is a time; anything else is NaN, and two such values are never the same time (R72 accepted two identical invalid texts)
  const SERVER_TIME = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})(?:\.(\d{1,7}))?(Z|([+-])(\d{2}):(\d{2}))?$/;
  /** R74 (Astra R73 L1): a stored time read exactly: { ms (UTC milliseconds), sub (the 100 ns ticks after them, 0–9999) }, or null.
   *  The date must exist (no 30 February: it is refused BEFORE any conversion, which would roll it over), the clock must be a time of
   *  day and the offset a real one. No digit is dropped: .1230001 and .1239999 are different times (the decision column keeps
   *  milliseconds, datetime2(3), so a receipt carrying other digits is not that stored time, and is never matched by truncating them);
   *  trailing zeros are the same time (.123 = .1230000), and so are equal instants written with different offsets. */
  function timeOf(t) {
    const m = typeof t === 'string' ? SERVER_TIME.exec(t) : null;
    if (!m) return null;
    const [y, mo, d, h, mi, se] = m.slice(1, 7).map(Number);
    if (!realDate(y, mo, d) || h > 23 || mi > 59 || se > 59) return null;   // R81: the same calendar as the casting date (isoDay)
    let off = 0;
    // R75 (Astra R74 L2): an offset of 14 hours has no minutes (+14:30 is not an offset)
    if (m[9]) { const oh = Number(m[10]), om = Number(m[11]); if (oh > 14 || om > 59 || (oh === 14 && om !== 0)) return null; off = (oh * 60 + om) * (m[9] === '-' ? -1 : 1); }
    // R75 (Astra R74 L2): Date.UTC reads the years 0–99 as 1900–1999, so 0099-12-11 matched 1999-12-11; the year is set on its own
    const at = new Date(0);
    at.setUTCFullYear(y, mo - 1, d);
    at.setUTCHours(h, mi, se, 0);
    const frac = (m[7] || '').padEnd(7, '0'), base = at.getTime() - off * 60000;
    return { ms: base + Number(frac.slice(0, 3)), sub: Number(frac.slice(3)) };
  }
  const utcMs = t => { const x = timeOf(t); return x ? x.ms : NaN; };
  const sameTime = (a, b) => { const x = timeOf(a), y = timeOf(b); return !!x && !!y && x.ms === y.ms && x.sub === y.sub; };
  const sameOutcome = (a, b) => a === b || (!!a && !!b && a.versionNo === b.versionNo && a.decision === b.decision && a.decidedBy === b.decidedBy
    && sameTime(a.decidedAt, b.decidedAt) && a.binding === b.binding && a.boundId === b.boundId && a.boundVersion === b.boundVersion);
  /** R67 (Astra R66 H2): every rework result stored on a booking, as the server established them (`outcomes`, one per version), cross-
   *  checked against the booking's own decisions and its `outcome`: { ok: true, byVersion: Map(version → outcomeRead), current }, or
   *  { ok: false, malformed } when they cannot be read (malformed: an entry that is not a result) or DISAGREE: `outcomes` missing, two
   *  results on one version, a version with a PASS/FAIL decision and no entry (or the reverse), an entry whose result, signer or time
   *  is not its decision's, or `outcome` (the current version's) that is not the entry for the current version. */
  function outcomesRead(v, bookingId) {
    const s = v && typeof v === 'object' ? v.submission : null, no = { ok: false, malformed: false };
    if (!s || typeof s !== 'object' || !Array.isArray(s.decisions) || !Array.isArray(v.outcomes) || !Object.prototype.hasOwnProperty.call(v, 'outcome')) return no;
    const byVersion = new Map();
    for (const x of v.outcomes) {
      const o = outcomeRead(x, bookingId);
      if (!o) return { ok: false, malformed: true };
      if (byVersion.has(o.versionNo)) return no;
      byVersion.set(o.versionNo, o);
    }
    const now = v.outcome === null ? null : outcomeRead(v.outcome, bookingId);
    if (v.outcome !== null && !now) return { ok: false, malformed: true };
    const raw = new Map();
    for (const d of s.decisions) {
      if (!d || typeof d !== 'object') return no;
      if (d.decision !== 'ReworkPass' && d.decision !== 'ReworkFail') continue;
      if (raw.has(d.versionNo)) return no;   // two results on one version
      raw.set(d.versionNo, d);
    }
    if (raw.size !== byVersion.size) return no;
    for (const [ver, o] of byVersion) {
      const d = raw.get(ver);
      // R69 (Astra R68 M1): and the binding the server established agrees with the one stored with the decision (outcomeBindingAgrees)
      if (!d || d.decision !== o.decision || d.decidedBy !== o.decidedBy || !sameTime(d.decidedAt, o.decidedAt) || !outcomeBindingAgrees(o, d, bookingId)) return no;
      // R71 (Astra R70 M2): the note of the entry and of its signed decision row agree (normalised alike); an older server's entry
      // carries none (undefined) and the decision row's note is then the stored one
      // R72 (Astra R71 M1): EVERY copy of the note present for this version is collected (the entry's, the signed decision row's,
      // and for the current version `outcome`'s), each of its type (a string or null), normalised alike, and all must agree: two
      // present notes that disagree are never "recorded", whichever copy is missing
      const notes = [];
      if (o.note !== undefined) notes.push(o.note);
      if (Object.prototype.hasOwnProperty.call(d, 'note')) {
        if (!(d.note === null || typeof d.note === 'string')) return no;
        notes.push(ocNote(d.note));
      }
      if (ver === s.currentVersion && now && now.note !== undefined) notes.push(now.note);
      if (notes.some(n => n !== notes[0])) return no;
      // R73 (Astra R72 M1): the note stored on this version, resolved ONCE from the copies present and used for confirmation, the
      // check and what is shown. It is established only by the signed decision row (every server since R65 sends its note, null for
      // none): a note carried only by the entry or by `outcome` is not the one signed, so it stays undefined (not established:
      // nothing is confirmed by it, and no "different note" is said). An explicit null (no note) is a note
      o.storedNote = Object.prototype.hasOwnProperty.call(d, 'note') ? notes[0] : undefined;
    }
    const current = s.currentVersion;
    if (!posInt(current) || !sameOutcome(now, byVersion.get(current) || null)) return no;
    // R72 (Astra R71 M1): and `outcome` gives the same reason as its entry why the binding cannot be established (the reason the HOD
    // is told to reconcile by), when both give one
    const curEntry = byVersion.get(current);
    if (now && curEntry && now.rawReason !== undefined && curEntry.rawReason !== undefined && now.rawReason !== curEntry.rawReason) return no;
    return { ok: true, byVersion, current };
  }
  /** R66 (Astra R65 H2): the booking a result is bound to, said as "the booking as booked vN" or "amendment xxxxxxxx vN"; null when a
   *  stored result names none (recorded before the register kept it), or names it incompletely. R67: only for what the tablet SHOWED
   *  (the booking a result was pressed against), never for a stored result (outcomeBindingSaid). */
  function bindingPhrase(id, version, bookingId) {
    if (!isGuid(id) || !posInt(version)) return null;
    return id.toLowerCase() === String(bookingId).toLowerCase() ? T('the booking as booked v{0}', version) : T('amendment {0} v{1}', id.slice(0, 8), version);
  }
  const BINDING_UNKNOWN = 'Binding unknown — HOD reconciles';
  const BINDING_UNKNOWN_SAID = 'Binding unknown — HOD reconciles.';
  // R67 (Astra R66 H3): a stored result the server's resolved bindings (`outcomes`) do not account for
  const BINDING_NOT_CONFIRMED = 'Binding not confirmed';
  /** R67 (Astra R66 L1): why the booking a stored result was recorded against cannot be established (the server's codes); said only
   *  when the server names one of these. */
  const BINDING_REASONS = {
    outside_history: 'The stored booking and version are not this booking at that version, nor a version of one of its own amendments.',
    not_in_force: 'The stored booking and version were not the work in force when the result was recorded.',
    before_binding: 'It was recorded before the register kept that, after an amendment of the booking had been approved.',
    order_unclear: 'The recorded order of its approvals and this result disagrees with their recorded times.',
  };
  const bindingReason = code => typeof code === 'string' && Object.prototype.hasOwnProperty.call(BINDING_REASONS, code) ? tr(BINDING_REASONS[code]) : '';
  /** R67 (Astra R66 H3): the ONE way a stored rework result's binding is said (History, the review row and "Check the stored decision"),
   *  from what the SERVER established, never from a raw stored number: `o` = { binding, boundId, boundVersion, reason } (an `outcomes`
   *  entry, or a review entry's outcomeBinding…). Returns { text, reason, known }: "against the booking as booked vN", "against
   *  amendment xxxxxxxx vN" (known), "Binding unknown — HOD reconciles" with the reason sentence when one is known (also for an
   *  amendment named incompletely: never the latest one), or "Binding not confirmed" when `o` is null (no server binding matched). */
  function outcomeBindingSaid(o, bookingId) {
    if (!o || typeof o !== 'object') return { text: tr(BINDING_NOT_CONFIRMED), reason: '', known: false };
    const own = String(bookingId).toLowerCase(), id = isGuid(o.boundId) ? o.boundId.toLowerCase() : null;
    if (o.binding === 'booking' && (o.boundId === null || o.boundId === undefined || id === own))
      return { text: T('against {0}', posInt(o.boundVersion) ? T('the booking as booked v{0}', o.boundVersion) : tr('the booking as booked')), reason: '', known: true };
    if (o.binding === 'amendment' && id && id !== own && posInt(o.boundVersion)) return { text: T('against {0}', T('amendment {0} v{1}', id.slice(0, 8), o.boundVersion)), reason: '', known: true };
    if (o.binding === 'unknown' || o.binding === 'amendment') return { text: tr(BINDING_UNKNOWN), reason: o.binding === 'unknown' ? bindingReason(o.reason) : '', known: false };
    return { text: tr(BINDING_NOT_CONFIRMED), reason: '', known: false };
  }
  /** R67 (Astra R66 H3): the binding of one PASS/FAIL row of a booking's history: the `outcomes` entry of the same version, result,
   *  signer and time (the only PASS/FAIL on that version), else null ("Binding not confirmed"). */
  function historyOutcome(d, s, outcomes) {
    if (!Array.isArray(outcomes) || s.decisions.filter(x => x && (x.decision === 'ReworkPass' || x.decision === 'ReworkFail') && x.versionNo === d.versionNo).length !== 1) return null;
    const found = outcomes.map(x => outcomeRead(x, s.submissionId)).filter(o => o && o.versionNo === d.versionNo && o.decision === d.decision && o.decidedBy === d.decidedBy && sameTime(o.decidedAt, d.decidedAt));
    // R69 (Astra R68 M1): an entry whose binding contradicts the decision's stored one is not this row's binding
    return found.length === 1 && outcomeBindingAgrees(found[0], d, s.submissionId) ? found[0] : null;
  }
  /** R69 (Astra R68 M1): the ONE check that a result's binding as the server established it (`o`, an `outcomes` entry read by
   *  outcomeRead, or a review row's binding with the row's version as `versionNo`) agrees with itself and with the binding stored
   *  with its decision (`d`, the PASS/FAIL row of submission.decisions; undefined on the review row, which carries no decisions).
   *  "booking" names this booking at the result's own version (boundVersion === versionNo). With a stored binding (d.effectiveId):
   *  "booking" needs d.effectiveId = this booking and d.effectiveVersion = the result's version; "amendment" needs that amendment
   *  and version; "unknown" is allowed (the server could not establish it). With none (a result recorded before bindings were
   *  stored): "booking" (with no stored version either) and "unknown" are allowed, "amendment" contradicts it. Anything else: the
   *  records disagree (used by outcomesRead, so by the reply and "Check the stored decision"; by History; by the review row). */
  function outcomeBindingAgrees(o, d, bookingId) {
    if (!o || typeof o !== 'object' || !posInt(o.versionNo)) return false;
    const own = String(bookingId).toLowerCase();
    const none = v => v === null || v === undefined;
    // (a booking named without its number is the booking itself, as outcomeBindingSaid reads it; an `outcomes` entry always names it)
    if (o.binding === 'booking' && !((none(o.boundId) || lowerId(o.boundId) === own) && o.boundVersion === o.versionNo)) return false;
    if (o.binding !== 'booking' && o.binding !== 'amendment' && o.binding !== 'unknown') return false;
    if (d === undefined) return true;
    if (!d || typeof d !== 'object') return false;
    if (none(d.effectiveId)) return o.binding === 'unknown' || (o.binding === 'booking' && none(d.effectiveVersion));
    if (o.binding === 'unknown') return true;
    const sid = lowerId(d.effectiveId);
    return o.binding === 'booking' ? sid === own && d.effectiveVersion === o.versionNo : sid === lowerId(o.boundId) && d.effectiveVersion === o.boundVersion;
  }
  const pfOf = decision => decision === 'ReworkPass' ? 'PASS' : 'FAIL';

  /** R67 (Astra R66 H1): a rework result pressed on this tablet whose reply was lost or did not confirm it (no reply, a timeout, a 5xx,
   *  an answer that cannot be read or is incomplete) is kept on this tablet under the SIGNER's own key until a check of the stored
   *  decision establishes what is stored for the version pressed. The record: booking number, version, signer, PASS/FAIL, the
   *  amendment shown (effectiveId, effectiveVersion), what the booking showed, and the time. It is shown on every register screen of
   *  that signer only.
   *  R69 (Astra R68 H2, H3): each press has its own identity (pressId: 128 random bits) and its note, so a second send is the identical
   *  request. It is reserved in its slot (signer, booking, version) under a Web Lock of that signer, written and read back BEFORE
   *  anything is sent; a press this tablet cannot keep is never sent (nothing is held in memory instead). A slot holding a press that
   *  is not resolved (or a text that cannot be read) is never overwritten: that press is checked first. A press is cleared only under
   *  the same lock and only while its slot still holds exactly it (the text written at its reservation). A browser without Web Locks
   *  records no rework result (OC_PAUSED); a press already kept can still be checked there. */
  const OC_PREFIX = uid => `qr-reg-outcome-pending:${uid}:`;
  const OC_KEY = (uid, id, version) => `${OC_PREFIX(uid)}${String(id).toLowerCase()}:${version}`;
  const OUTCOME_TIMEOUT_MS = 60000;
  const ocHasLocks = () => !!(navigator.locks && navigator.locks.request);
  // R70 (Astra R69 M3): ONE lock per signer for the group slot and the rework presses (the group's own lock, gpLock): the check that
  // no group of the signer is waiting and the reservation of a press happen in one locked step, so a group reserved in another tab
  // is never overtaken by a PASS/FAIL. Web Locks are not re-entrant: every holder of this lock only reads and writes this tablet's
  // storage synchronously, and never asks for the lock again (or awaits anything that does) while holding it.
  const ocLock = (uid, fn) => gpLock(uid, fn);
  /** R74 (Astra R73 H1): the lookup lock of ONE press (signer, booking, version), shared by every tab of this browser and held across
   *  the network wait of "Check the stored decision". A second check of the same press waits (onWait is told once), then reads the
   *  slot as the first check left it. { release, locked }: locked false when this browser has no Web Locks (the lookup then never
   *  offers a second send). */
  // R76 (Astra R75 M1): `stopped`: the wait for another tab's lookup ended without the lock: 'moved' (a sign-out, or another person
  // signed in, cancelled it) or 'timeout' (OC_LOCK_WAIT_MS passed: an older tab may hold it for ever). Nothing is read or sent then.
  async function ocPressLock(rec, onWait) {
    if (!ocHasLocks()) return { release: () => { }, locked: false };
    const name = `rjwl-oc-check-${location.host}-${rec.uid}-${String(rec.submissionId).toLowerCase()}-${rec.version}`;
    const take = opts => new Promise(granted => {
      navigator.locks.request(name, opts, lock => lock ? new Promise(done => granted(done)) : (granted(null), null)).catch(() => granted(undefined));
    });
    let done = await take({ ifAvailable: true });
    // R77 (Astra R76 L2): without AbortController the wait below could be neither cancelled nor bounded (R76 waited with no end):
    // this check stops at once instead, and nothing is read, marked or sent
    if (done === null && typeof AbortController !== 'function') return { release: () => { }, locked: false, stopped: 'busy' };
    if (done === null) {
      if (onWait) onWait();
      // R76 (Astra R75 M1): R75 waited here with nothing to stop it, so an R74 tab signed out during its lookup (whose GET never
      // settles) kept this check queued until that tab closed. The wait is now cancelled by a sign-out in this tab (S.aborts) and
      // bounded; the press stays as it is (checked only, if it was)
      const ctl = new AbortController();
      let late = false;
      const aborts = S.aborts; aborts.add(ctl);
      const timer = setTimeout(() => { late = true; ctl.abort(); }, OC_LOCK_WAIT_MS);
      try { done = await take({ signal: ctl.signal }); } finally { clearTimeout(timer); aborts.delete(ctl); }
      if (typeof done !== 'function') return { release: () => { }, locked: false, stopped: late ? 'timeout' : 'moved' };
    }
    return typeof done === 'function' ? { release: done, locked: true } : { release: () => { }, locked: false };
  }
  // R76 (Astra R75 M1): longer than this build's own lookup can hold the lock (OUTCOME_TIMEOUT_MS), so only a lookup that never ends
  // (an older tab's) is given up on
  const OC_LOCK_WAIT_MS = OUTCOME_TIMEOUT_MS + 15000;
  // R77 (Astra R76 L2): a browser that cannot cancel a wait (no AbortController) does not wait for another tab's check at all
  const OC_LOCK_BUSY = 'Another tab is checking this result now. This browser cannot wait for it safely, so nothing was read or sent from here. Check again once that check has finished.';
  // R78 (Astra R77 L1): a check whose read could not be cancelled and did not answer within its bound
  const OC_NO_ANSWER = 'the register did not answer within a minute. This check has ended, and a late answer will not be used. Check again.';
  const OC_LOCK_TIMEOUT = 'Another tab is still checking this result and has not finished after more than a minute. It may be a tab of an earlier register version that was signed out during its check. Nothing was read or sent from here. Close or reload every other tab of the register on this tablet, then check again.';
  /** R70 (Astra R69 M3): read under the signer's lock: a group of this signer waits on this tablet (or its slot holds a record of
   *  another signer, a damaged record, or cannot be read): it goes first. */
  function gpSlotBusy(uid) {
    try { const p = gpParse(localStorage.getItem(GP_KEY(uid)), uid); return !!(p.rec || p.foreign !== undefined || p.damaged !== undefined); } catch { return true; }
  }
  // R70 (Astra R69 M1): pressId is this tablet's own identity of a press (which press a slot holds); it is never sent to the server
  function ocPressId() {
    const b = new Uint8Array(16);
    crypto.getRandomValues(b);
    return Array.from(b, x => x.toString(16).padStart(2, '0')).join('');
  }
  function ocRecord(e, decision, sess, what, note) {
    const amended = !!e.effectiveId;
    return { uid: sess.userId, submissionId: String(e.submissionId).toLowerCase(), version: e.version, decision,
      effectiveId: amended ? String(e.effectiveId).toLowerCase() : null, effectiveVersion: amended ? e.effectiveVersion ?? null : null,
      note: typeof note === 'string' && note ? note : null, what: String(what || '').slice(0, 200), at: new Date().toISOString(), pid: ocPressId() };
  }
  /** The fields a press is kept with (never its `text`). */
  /** R72 (Astra R71 H1): a press's identity is kept as `pid`. R70 and R71 kept it as `pressId`, and read a press WITHOUT one as kept by
   *  R67/R68: lookup-only, never sent again. So a press this tablet keeps cannot be sent again by an R70 or R71 page still open in
   *  another tab (R70 sent a kept press again without rewriting it, so the refusal of the first send here looked like a single
   *  attempt). A press kept by R70/R71 is read with its `pressId` as its `pid`, and kept as `pid` once rewritten. */
  const ocPlain = r => ({ uid: r.uid, submissionId: r.submissionId, version: r.version, decision: r.decision, effectiveId: r.effectiveId, effectiveVersion: r.effectiveVersion,
    note: r.note, what: r.what, at: r.at, pid: r.pid !== undefined ? r.pid : r.pressId, resent: r.resent, sending: r.sending, hold: r.hold, check: r.check, upg: r.upg, lo: r.lo });
  /** R73 (Astra R72 H1): the exact text a press is kept as: { oc: 3, press }. R70, R71 and R72 read only a press kept flat (its signer at
   *  the top), so they read this one as a kept record they cannot read: it stays in its slot (blocking another press of that booking
   *  version), shown as unreadable, and they never check, settle, clear or send it. This build reads both. */
  /** R75 (Astra R74 H3): kept as { oc: 4, press }. R73 and R74 read { oc: 3 } only, and R73 never takes the lookup lock of R74, so an
   *  R73 tab could send a press again while this tablet's lookup of it was under way. R70–R74 read this format as a kept record they
   *  cannot read: it stays in its slot, and they never check, settle, clear, rewrite or send it. This build reads { oc: 3 } and the flat
   *  form as well, and rewrites them as { oc: 4 } under the signer's lock (ocMigrate), the lock R71–R74 rewrite and send under. */
  /** R76 (Astra R75 H1): kept as { oc: 5, press }. A press may now carry `lo` (lookup only, for good): set when a check marker of an
   *  earlier build is carried over. R75 reads { oc: 4 } only and would drop `lo` when it rewrites a press, so it reads this format as a
   *  kept record it cannot read (it never checks, settles, rewrites or sends it). This build reads { oc: 3 } and { oc: 4 } as well. */
  const OC_FORMAT = 5;
  const ocText = r => JSON.stringify({ oc: OC_FORMAT, press: ocPlain(r) });
  /** R71 (Astra R70 H1, M3): what a kept press records about itself besides the press: `resent` (true once a second send was started,
   *  written under the signer's lock BEFORE it is sent: the press may then have more than one request on its way) and `hold`
   *  ('not_reviewer' or 'not_found': a second send was refused that way with nothing stored; it is kept for the HOD and never sent
   *  again, on every screen, after Check again, a reload and in another tab, until a check settles it). */
  // R73 (Astra R72 M2): and 'outcome_section_incharge' (a second send refused because the signer may no longer record rework results)
  const OC_HOLDS = ['not_reviewer', 'not_found', 'outcome_section_incharge'];
  /** R73 (Astra R72 H2): the checks this page has under way (their `check` tokens): a press whose slot holds another token is checked
   *  only (another tab is checking it, or a check could not save its answer: the token stays until a check settles the press). */
  const ocMyChecks = new Set();
  /** R72 (Astra R71 M2): presses (by pid) whose hold this tablet could not save: this page never sends them again. */
  const ocHeldHere = new Map();
  // (a press kept by R67/R68 has no pressId or note: its identity is its exact text)
  // R72 (Astra R71 M2): `sending` (true while a second send has not been answered on this tablet: written with `resent`, under the
  // signer's lock, BEFORE that send; cleared only by that send's own answer, unless the answer keeps it for the HOD). A press marked
  // so is only checked, never sent again: if the tablet cannot save the hold (or the page was closed while the send was on its way),
  // it stays lookup-only after a reload and in every tab.
  const ocId = v => v === undefined || (typeof v === 'string' && /^[0-9a-f]{32}$/.test(v));
  const ocValid = (r, uid) => !!r && typeof r === 'object' && !Array.isArray(r) && r.uid === uid && isGuid(r.submissionId) && posInt(r.version)
    && (r.decision === 'ReworkPass' || r.decision === 'ReworkFail') && typeof r.what === 'string' && typeof r.at === 'string'
    && (r.effectiveId === null ? r.effectiveVersion === null : isGuid(r.effectiveId) && (r.effectiveVersion === null || posInt(r.effectiveVersion)))
    && ocId(r.pressId) && ocId(r.pid) && ocId(r.check) && (r.sending === undefined || r.sending === true)
    && (r.note === undefined || r.note === null || (typeof r.note === 'string' && r.note.length <= 500))
    && (r.resent === undefined || r.resent === true) && (r.hold === undefined || OC_HOLDS.includes(r.hold))
    && (r.upg === undefined || (r.upg === true && r.check !== undefined)) && (r.lo === undefined || r.lo === true);
  /** R70 (Astra R69 M2): a press kept by R67/R68 (no pressId, or no note kept): its note is not known, so it is never sent again (a
   *  second send would go without the inspector's note); it can only be checked, and it stays until a check settles it. */
  const ocLegacy = r => (r.pid === undefined && r.pressId === undefined) || r.note === undefined;
  /** What a slot's exact text holds: null (empty), { rec } (the press, with `text`: the exact text), or { unreadable: text }. */
  function ocParse(text, uid, key) {
    if (text === null || text === undefined) return null;
    let r, fmt = 0; try { r = JSON.parse(text); } catch { r = null; }
    // R73 (Astra R72 H1): { oc: 3, press }, or a press kept flat by R70–R72 (rewritten as { oc: 3 } when it is marked)
    // R75 (Astra R74 H3): { oc: 4, press } (this build); { oc: 3 } (R73, R74) and the flat form are read, and marked `old` (ocMigrate)
    if (r && typeof r === 'object' && !Array.isArray(r) && Object.prototype.hasOwnProperty.call(r, 'oc')) {
      fmt = r.oc;
      r = (r.oc === 3 || r.oc === 4 || r.oc === OC_FORMAT) && Object.keys(r).length === 2 && r.press && typeof r.press === 'object' && !Array.isArray(r.press) && r.press.oc === undefined ? r.press : null;
      if (r && fmt === 3 && r.upg !== undefined) r = null;   // R73 and R74 never wrote `upg`
      if (r && fmt !== OC_FORMAT && r.lo !== undefined) r = null;   // R76: no earlier build wrote `lo`
    }
    else if (r && typeof r === 'object' && r.check !== undefined) r = null;   // a flat press never had a check token
    // R77 (Astra R76 H1): a press of an earlier format that carries a check marker is lookup-only (`lo`) as soon as it is READ, not
    // only once ocMigrate has rewritten it: every rewrite of it (a check of this build taking its marker over, the marker cleared, a
    // hold) writes `lo` with it. R76 set `lo` only in ocMigrate, so when that longer write could not be kept, a check here rewrote the
    // press shorter without `lo`, an empty answer cleared the marker, and the press could be sent a second time
    if (r && fmt !== OC_FORMAT && ocValid(r, uid) && r.check !== undefined) r = { ...r, lo: true };
    return ocValid(r, uid) && key === OC_KEY(uid, r.submissionId, r.version) ? { rec: { ...ocPlain(r), text, ...(fmt === OC_FORMAT ? {} : { old: true }) } } : { unreadable: text };
  }
  /** R69 (Astra R68 H2, H3): reserves the slot of a new press under the signer's lock: { text } once written and read back exactly;
   *  { busy } when the slot already holds a press (or a text that cannot be read), left as it is; 'failed' when this tablet could not
   *  keep it (nothing is sent); 'moved' when another person is signed in now (nothing reserved). */
  async function ocReserve(rec, sess) {
    const key = OC_KEY(rec.uid, rec.submissionId, rec.version), text = ocText(rec);
    try {
      return await ocLock(rec.uid, () => {
        if (S.session !== sess || sess.userId !== rec.uid) return 'moved';
        // R70 (Astra R69 M3): { group } when a group of the signer waits (checked under the same lock as its reservation): nothing
        // is reserved, the group goes first
        if (gpSlotBusy(rec.uid)) return { group: true };
        const cur = localStorage.getItem(key);
        if (cur !== null) return { busy: ocParse(cur, rec.uid, key) };
        try { localStorage.setItem(key, text); if (localStorage.getItem(key) === text) return { text }; } catch { }
        // the slot was empty under this lock: whatever a failed write left there is this press's, and it is never sent
        try { localStorage.removeItem(key); } catch { }
        return 'failed';
      });
    } catch { return 'failed'; }
  }
  /** R75 (Astra R74 H3): every press of signer `uid` kept in an earlier format ({ oc: 3 } by R73/R74, flat by R70–R72) is rewritten as
   *  { oc: 4 } in ONE step under the signer's lock (the lock every earlier build since R71 rewrites, marks and sends a press under):
   *  a second send an earlier tab started is then already marked on it (resent, sending), and once rewritten no earlier tab can mark it
   *  or send it again. A check marker it carries (a check of R73 or R74 under way at the upgrade, or one that could not end) is kept,
   *  marked `upg`: the press is checked only until a check of this build, holding the press's lookup lock, replaces that marker (R74
   *  checks hold that lock too; an R73 check can no longer write it). A press of R67/R68 (no identity, checked only by every build) and
   *  a text that cannot be read stay exactly as they are. Returns how many were rewritten. */
  async function ocMigrate(uid) {
    if (!uid || !ocHasLocks()) return 0;
    try {
      return await ocLock(uid, () => {
        let n = 0;
        const keys = [];
        for (let i = 0; i < localStorage.length; i++) { const k = localStorage.key(i); if (k && k.startsWith(OC_PREFIX(uid))) keys.push(k); }
        for (const k of keys) {
          const cur = localStorage.getItem(k), p = ocParse(cur, uid, k);
          if (!p || !p.rec || !p.rec.old || ocLegacy(p.rec)) continue;
          // R76 (Astra R75 H1): a check marker of an earlier build cannot tell a check that was simply under way from a check that
          // kept the press for the HOD and could not save why (R74 and R75 leave their marker as the only protection then): the
          // press is lookup-only for good (`lo`). A check that finds what is stored still settles it; nothing sends it again
          const next = { ...ocPlain(p.rec), ...(p.rec.check ? { upg: true, lo: true } : {}) }, text = ocText(next);
          try { localStorage.setItem(k, text); if (localStorage.getItem(k) === text) { n++; continue; } } catch { }
          try { localStorage.setItem(k, cur); } catch { }
        }
        return n;
      });
    } catch { return 0; }
  }
  let ocMigrating = false;
  /** R71 (Astra R70 H1): the same press (its pressId, signer, booking, version, result, booking shown and note), whatever it records
   *  about itself (resent, hold). A press kept by R67/R68 (no pressId) is the same only as its exact text. */
  const ocSamePress = (a, b) => !!a && !!b && typeof a.pid === 'string' && a.pid === b.pid && a.uid === b.uid && a.submissionId === b.submissionId
    && a.version === b.version && a.decision === b.decision && a.effectiveId === b.effectiveId && a.effectiveVersion === b.effectiveVersion && a.note === b.note;
  /** R71 (Astra R70 H1, M3): rewrites the kept press with `patch` (resent or hold) in ONE locked step, only while its slot still holds
   *  the same press: { rec } (with its new exact text, written and read back), 'changed' (the slot holds another press, or nothing),
   *  'failed' (this tablet could not keep it: the slot is left as it was). For a second send (`resend`), also 'group' (a group of the
   *  signer waits: it goes first) and 'hold' (it is kept for the HOD: never sent again). */
  async function ocRewrite(rec, patch, resend) {
    const key = OC_KEY(rec.uid, rec.submissionId, rec.version);
    try {
      return await ocLock(rec.uid, () => {
        if (resend && gpSlotBusy(rec.uid)) return 'group';
        const cur = localStorage.getItem(key), p = ocParse(cur, rec.uid, key);
        if (!p || !p.rec || !(cur === rec.text || ocSamePress(p.rec, rec))) return 'changed';
        // R72 (Astra R71 M2): and `sending`; R73 (Astra R72 H2): and a check under way, or one that could not save its answer
        // R76 (Astra R75 H1): and a press made lookup-only at an upgrade (`lo`)
        if (resend && (p.rec.hold || p.rec.sending || p.rec.check || p.rec.lo || ocHeldHere.has(p.rec.pid))) return 'hold';
        const d = typeof patch === 'function' ? patch(p.rec) : patch;
        if (typeof d === 'string') return d;
        // R77 (Astra R76 H1): a press read as lookup-only stays lookup-only, whatever the patch; if this write cannot be read back
        // intact, the slot is given back its original bytes (below) and the press, read again, is still lookup-only
        const next = { ...ocPlain(p.rec), ...d, ...(p.rec.lo ? { lo: true } : {}) }, text = ocText(next);
        try { localStorage.setItem(key, text); if (localStorage.getItem(key) === text) return { rec: { ...next, text } }; } catch { }
        try { localStorage.setItem(key, cur); } catch { }
        return 'failed';
      });
    } catch { return 'failed'; }
  }
  /** R71 (Astra R70 H1): clears the press once its state is ESTABLISHED (confirmed, or a check found what is stored), under the
   *  signer's lock, while its slot holds the same press, whatever it records about itself (another tab may have marked it resent). A
   *  different press kept there stays. True when it was removed. */
  // R74 (Astra R73 M2): returns 'removed', 'absent' (the slot was already empty), 'other' (another press is kept there: left exactly
  // as it is) or 'failed' (this press is still kept: the tablet could not remove it, or could not read its slot). The server's
  // confirmation is said apart from this answer (OC_CLEANUP_FAILED): a reminder that stays is checked again later, never sent
  async function ocSettle(rec) {
    try {
      return await ocLock(rec.uid, () => {
        const key = OC_KEY(rec.uid, rec.submissionId, rec.version), cur = localStorage.getItem(key);
        if (cur === null) return 'absent';
        const p = ocParse(cur, rec.uid, key);
        if (!(cur === rec.text || (p && p.rec && ocSamePress(p.rec, rec)))) return 'other';
        try { localStorage.removeItem(key); } catch { return 'failed'; }
        return localStorage.getItem(key) === null ? 'removed' : 'failed';
      });
    } catch { return 'failed'; }
  }
  /** R69 (Astra R68 H3): clears the slot under the signer's lock only while it still holds exactly this press (its text); a different
   *  press kept there meanwhile (another tab's) stays. True when it was removed.
   *  R71 (Astra R70 H1): used only where the press is NOT established: a press never sent, and the refusal of a FIRST send, which
   *  settles it only while the slot still holds its exact first text (a single attempt: a second send rewrites it as resent first). */
  async function ocDrop(rec) {
    if (typeof rec.text !== 'string') return false;
    try {
      return await ocLock(rec.uid, () => {
        const key = OC_KEY(rec.uid, rec.submissionId, rec.version);
        if (localStorage.getItem(key) !== rec.text) return false;
        localStorage.removeItem(key);
        return true;
      });
    } catch { return false; }
  }
  /** The press kept for the same signer, booking and version as `rec`: null, { rec }, { unreadable }, or { failed } (the tablet's
   *  storage cannot be read: the reservation then fails and nothing is sent). */
  function ocFind(rec) {
    const key = OC_KEY(rec.uid, rec.submissionId, rec.version);
    try { return ocParse(localStorage.getItem(key), rec.uid, key); } catch { return { failed: true }; }
  }
  /** The presses of signer `uid` (each with its exact `text`), oldest first, and how many of its keys cannot be read. */
  function ocList(uid) {
    const list = [];
    let unreadable = 0;
    try {
      for (let i = 0; i < localStorage.length; i++) {
        const k = localStorage.key(i);
        if (!k || !k.startsWith(OC_PREFIX(uid))) continue;
        const p = ocParse(localStorage.getItem(k), uid, k);
        if (p && p.rec) list.push(p.rec); else unreadable++;
      }
    } catch { unreadable++; }
    return { list: list.sort((a, b) => a.at < b.at ? -1 : a.at > b.at ? 1 : 0), unreadable };
  }
  /** The booking a kept result was pressed against, as it was shown. */
  const ocShownPhrase = r => bindingPhrase(r.effectiveId ? r.effectiveId : r.submissionId, outcomeShown(r).version, r.submissionId) || tr('the booking shown');
  const OC_ANSWERED = 'The server answered, but its reply did not confirm what was recorded, so this tablet does not say the result was recorded. Do not record it again before checking.';
  const OC_NO_REPLY = 'No reply came back from the server (the network failed, or it took too long), so this tablet does not know whether the result was recorded. Do not record it again before checking.';
  const OC_SERVER = 'The server had a problem ({0}) and did not say whether the result was recorded, so this tablet does not say it was. Do not record it again before checking.';
  const OC_KEPT = 'What you pressed is kept on this tablet under your sign-in and shown on every screen until a check finds what is stored for that version.';
  const OC_UNREADABLE = 'A rework result kept on this tablet cannot be read, so it cannot be checked here. Ask the HOD to check the review list; its text stays on this tablet.';
  // R69 (Astra R68 H2): a press this tablet could not keep is never sent (the confirmation stays open with this message)
  const OC_NOT_SAVED = 'Could not save this request on this tablet. Nothing sent.';
  // R69 (Astra R68 H3): no Web Locks: a press cannot be reserved safely between the tabs, so none is sent (as GROUP_PAUSED)
  const OC_PAUSED = 'Rework results are paused on this browser: it cannot keep a pressed result safely between its tabs. Nothing was sent. Use an up-to-date browser.';
  const OC_WAITING = 'A result for this booking version is already waiting on this tablet: it was pressed, but the server has not confirmed it. Nothing was sent now. Check the stored decision first.';
  // R69 (Astra R68 H1): the booking still at the version pressed and no result on it yet: a request still on its way may yet be recorded
  const OC_NOT_VISIBLE = 'No result is visible yet. Check again.';
  const OC_SEND_AGAIN = 'Send the same result again sends exactly what you pressed: the same version, result and booking. The register keeps one result per version, so sending the same result again either records it or confirms the one already recorded, and can never record it twice.';
  // R76 (Astra R75 L1): a check pressed on a screen showing a press its slot no longer holds
  // R77 (Astra R76 L1): the press's slot cannot be read, so who keeps it is not known: nothing is read
  const OC_SLOT_UNKNOWN = 'This tablet cannot read what it keeps for this result just now, so nothing was read or sent. Close this and check again; if it keeps happening, reload the register.';
  const OC_GONE_HERE = 'This result is no longer kept on this tablet as this screen showed it: another result is kept for this booking version now, or a newer version of the register app took it over. Nothing was read or sent. Close this to see what is kept now.';
  const OC_CHANGED = 'The result kept on this tablet changed meanwhile (another tab checked it or kept another one), so nothing was sent. Review it again.';
  const OC_ALREADY = 'The register keeps one result per version, and one is already stored for this version, so yours was not added. Check the stored decision to see what is stored and against which booking.';
  // R70 (Astra R69 H1): a refusal of a press SENT BEFORE (sent again) is not the answer to its first send: the stored decision decides
  const OC_RETRY_REFUSED = 'The register refused this second send, but the result you pressed before may already be recorded, so this tablet checked what is stored for the version you pressed.';
  // R71 (Astra R70 H1): the FIRST send refused after the press kept on this tablet changed (sent again, or checked, in this or
  // another tab): another request of it may be recorded, so the stored decision decides
  const OC_FIRST_REFUSED = 'The register refused this send, but meanwhile the result was sent again or checked (in this or another tab), so this tablet checked what is stored for the version you pressed.';
  const OC_NOT_REVIEWER = 'You no longer review this booking\'s shop and shift. The result you pressed is kept on this tablet for the HOD to reconcile.';
  // R72 (Astra R71 M2): the hold could not be saved on this tablet (said, never "kept"); and a second send left unanswered here
  // R73 (Astra R72 H2): said without promising what another tab does: only a marker SAVED in the slot is honoured by every tab
  const OC_HOLD_NOT_SAVED = 'This tablet could not save that this result is kept for the HOD. This screen will not send it again, but another open tab of the register, or the app after a reload, may offer to: do not send it again from anywhere. Show it to the HOD.';
  const OC_HOLD_REASON_NOT_SAVED = 'This tablet could not save why this result is kept for the HOD, but it did save that it can only be checked: no tab on this tablet will send it again. Show it to the HOD.';
  // R73 (Astra R72 H2): a second send is marked before it leaves and the mark stays until a check settles the press (a lost reply,
  // a timeout or an unreadable answer never re-enables a send)
  const OC_SENDING = 'This result was already sent a second time, and that send did not settle what is stored, so it can only be checked now, not sent again. If nothing is recorded on it, the HOD reconciles it.';
  // R73 (Astra R72 H2): the slot holds another check's marker: under way in another tab, or left by a check that could not save its answer
  const OC_CHECKING = 'Another check of this result on this tablet is under way, or did not finish and could not save its answer, so it can only be checked here, not sent again. If nothing is recorded on it, the HOD reconciles it.';
  // R73 (Astra R72 M2): a second send refused because the signer may no longer record rework results (they may still read the booking)
  const OC_NOT_SECTION_INCHARGE = 'You can no longer record rework results for this booking (only the Section Incharge of its shop records them). The result you pressed is kept on this tablet for the HOD to reconcile.';
  /** R72 (Astra R71 M2): why a kept press can only be checked: its hold (saved, or only on this page), or a second send left unanswered.
   *  R73 (Astra R72 H2): or another check's marker in its slot. */
  function ocHoldSaid(r) {
    const h = r.hold || ocHeldHere.get(r.pid);
    const why = h === 'not_found' ? OC_GONE : h === 'not_reviewer' ? OC_NOT_REVIEWER : h === 'outcome_section_incharge' ? OC_NOT_SECTION_INCHARGE : null;
    const unsaved = !r.hold && h ? (r.sending || r.check ? OC_HOLD_REASON_NOT_SAVED : OC_HOLD_NOT_SAVED) : null;
    // R76 (Astra R75 H1): a press made lookup-only at an upgrade says so once its carried-over marker is replaced
    const rest = h ? null : r.sending ? OC_SENDING : r.check && r.upg ? OC_UPGRADED : r.check && !ocMyChecks.has(r.check) ? OC_CHECKING : r.lo ? OC_LOOKUP_ONLY : null;
    return [why, unsaved, rest].filter(Boolean);
  }
  /** R72 (Astra R71 M2): keeps the press for the HOD (hold `code`, written under the signer's lock and read back). { rec, saved: true }
   *  once kept (or already held); { rec, saved: false } when this tablet could not save it (this page never sends it again; if its slot
   *  holds a `sending` or `check` marker, no tab does); { gone: true } when its slot no longer holds it (another tab settled it).
   *  R73 (Astra R72 H2): `sending` stays; this check's marker is replaced by the hold in the same write. */
  async function ocKeepForHod(rec, code) {
    if (rec.hold) return { rec, saved: true };
    const w = await ocRewrite(rec, { hold: code, check: undefined, upg: undefined }, false);
    if (w && w.rec) { ocHeldHere.delete(rec.pid); return { rec: w.rec, saved: true }; }
    if (w === 'changed') return { gone: true };
    if (typeof rec.pid === 'string') ocHeldHere.set(rec.pid, code);
    return { rec, saved: false };
  }
  /** R73 (Astra R72 H2): before a check of a press that could still be sent again (not kept by R67/R68, not held, not marked sending,
   *  no other check's marker), a marker of THIS check is written in its slot under the signer's lock and read back. Until this check
   *  settles the press, replaces the marker with a hold, or clears it, no tab sends the press. { rec, token } (token null when none was
   *  needed or it could not be saved), or { gone } when the slot no longer holds the press. */
  // R75 (Astra R74 H3): `locked`: this check holds the press's lookup lock. A marker carried over from a check of an earlier build
  // (upg) is then replaced by this check's own: no check of R74 or this build is under way without that lock, and an R73 check can
  // no longer write the press (ocMigrate)
  async function ocCheckStart(rec, locked) {
    const upgraded = !!(locked && rec.upg && rec.check && !ocMyChecks.has(rec.check));
    if (ocLegacy(rec) || rec.hold || rec.sending || (rec.check && !upgraded) || ocHeldHere.has(rec.pid)) return { rec, token: null };
    const token = ocPressId();
    ocMyChecks.add(token);
    const w = await ocRewrite(rec, cur => cur.hold || cur.sending || (cur.check && !(upgraded && cur.upg && cur.check === rec.check)) ? 'busy' : { check: token, upg: undefined }, false);
    if (w && w.rec) return { rec: w.rec, token };
    ocMyChecks.delete(token);
    if (w === 'changed') return { gone: true };
    if (w === 'busy') { const k = ocFind(rec); return { rec: k && k.rec && ocSamePress(k.rec, rec) ? k.rec : rec, token: null }; }
    return { rec, token: null };
  }
  /** R73 (Astra R72 H2): this check's marker removed (only while the slot holds this press with this marker); if it cannot be removed,
   *  it stays, and the press is checked only. Returns the press as kept now. */
  async function ocCheckEnd(rec, token) {
    if (!token) return rec;
    const w = await ocRewrite(rec, cur => cur.check === token ? { check: undefined, upg: undefined } : 'other', false);
    ocMyChecks.delete(token);
    return w && w.rec ? w.rec : rec;
  }
  // R74 (Astra R73 H1): another check of the same press is under way in this or another tab: this one follows it
  const OC_CHECK_WAIT = 'Another check of this result is under way on this tablet. This check follows it.';
  // R75 (Astra R74 H3): a check of the previous register version was under way when this tablet was updated
  // R76 (Astra R75 H1): that check may have kept the result for the HOD without being able to save why: never sent again from here
  const OC_UPGRADED = 'A check of this result was under way, or could not save its answer, in a tab of an earlier register version when this tablet was updated. That check may have kept it for the HOD, so this tablet only checks it and never sends it again. Press Check the stored decision.';
  const OC_LOOKUP_ONLY = 'This result was being checked in an earlier register version when this tablet was updated, and that check may have kept it for the HOD. It can only be checked, never sent again. If nothing is recorded on it, the HOD reconciles it.';
  // R74 (Astra R73 H1): an open answer withdraws its "Send the same result again" once another check or send changed the kept press
  const OC_RESEND_WITHDRAWN = 'Another check or send of this result on this tablet changed what is kept, so it can no longer be sent again from here. Check it again.';
  // R74 (Astra R73 M2): the server's result is confirmed, but the reminder on this tablet could not be removed
  const OC_CLEANUP_FAILED = 'The server\'s result is confirmed above, but this tablet could not clear its reminder, so it is still listed here. Check it again later to clear it: nothing more will be sent.';
  // R74 (Astra R73 M2): the press checked is settled, but its slot now holds ANOTHER press of that booking version (kept exactly)
  const OC_CLEANUP_OTHER = 'This check found what is stored for the version you pressed. Another result kept on this tablet for the same booking version was left exactly as it is: check it on its own.';
  // R74 (Astra R73 M2): refusals of a rework result that name who records it instead
  const OC_SELF_RESULT = 'You made this booking, so another eligible Section Incharge records its rework result. Nothing was recorded.';
  const OC_AMENDER_RESULT = 'You made the amendment in force for this rework booking, so another eligible Section Incharge records its result. Nothing was recorded.';
  const ocRefusalText = x => x && x.code === 'self_approval' ? tr(OC_SELF_RESULT) : x && x.code === 'outcome_amender' ? tr(OC_AMENDER_RESULT) : x ? x.message : '';
  // (a Section Incharge who no longer reviews the shop is answered 404 not_found, by the check and by a second send alike)
  const OC_GONE = 'This booking cannot be read from the server now: you may no longer review its shop and shift. The result you pressed is kept on this tablet for the HOD to reconcile.';
  // R70 (Astra R69 M2): a press kept by R67/R68 (its note was not kept) is checked only, never sent again
  const OC_LEGACY = 'This result was pressed on an earlier version of the register app, which did not keep its note, so it can only be checked, not sent again.';
  const OC_LEGACY_NOTE = 'Its note was not kept on this tablet (an earlier version of the register app), so the note was not compared.';
  // R70 (Astra R69 M1): the same signer, result and booking stored with another note is not the press confirmed
  const OC_NOTE_DIFFERS = 'A result is already stored for this version with a different note. The register keeps one result per version and does not change its note, so the note you pressed was not recorded. Show it to the HOD if the note matters.';
  /** R70 (Astra R69 M1): the stored note and the note pressed, said side by side. */
  const ocNotesSaid = (stored, rec) => [el('p', { class: 'meta', text: stored === null ? tr('Stored with no note.') : T('Stored note: {0}', stored) }),
    el('p', { class: 'meta', text: ocNote(rec.note) === null ? tr('You pressed it with no note.') : T('Your note: {0}', ocNote(rec.note)) })];
  /** R69 (Astra R68 M2): the register's own refusals of a rework result (RegisterService.DecideAsync, ReworkOutcomeAsync): the request
   *  was answered and refused, so nothing of it was recorded and it is no longer pending. */
  // R73 (Astra R72 M2): each with the status the register answers it with (RegisterService: NotFound 404, Validation 400,
  // Forbidden 403, Conflict 409)
  const OUTCOME_REFUSALS = { not_found: 404, outcome_rework_only: 400, outcome_section_incharge: 403, not_reviewer: 403, self_approval: 403,
    outcome_closed: 409, stale_version: 409, note_too_long: 400, outcome_effective_version: 400, outcome_booking_changed: 409, outcome_amender: 403,
    outcome_recorded: 409, outcome_binding_unknown: 409, decided_meanwhile: 409 };
  /** R69 (Astra R68 M2): a reply is the register's definitive answer to a press only as a 4xx (but 401: the session, and 408 and 429:
   *  try again) carrying one of those codes. Throttling, a session that ended, a 5xx, the network, an unreadable or unfamiliar reply
   *  (a gateway's 4xx with a code of its own) leave the press pending ("Result not confirmed" and its check).
   *  (R67's outcomeUnknown read any 4xx with a code as the register's answer.) */
  /** R73 (Astra R72 M2): the register's refusal of exactly the request `req`: the code's own status AND the register's echo of the
   *  request it refused (`request`: { action: 'decision', submissionId, version, decision } for a result sent, { action: 'read',
   *  submissionId } for a check). A known code on another status, or without that echo (a gateway's), is not the register's answer:
   *  the press stays pending. */
  const outcomeRefused = (x, req) => {
    if (!x || typeof x.code !== 'string' || !Object.prototype.hasOwnProperty.call(OUTCOME_REFUSALS, x.code) || OUTCOME_REFUSALS[x.code] !== x.status) return false;
    const q = x.request;
    if (!req || !q || typeof q !== 'object' || Array.isArray(q) || q.action !== req.action || lowerId(q.submissionId) !== String(req.submissionId).toLowerCase()) return false;
    return req.action !== 'decision' || (q.version === req.version && q.decision === req.decision);
  };
  /** After an outcome check or answer: the screen of the session that asked is drawn again (the list, or the banners). */
  function ocRedraw(sess) {
    if (!S.session || S.session !== sess) return;
    if (S.ctx && tabItems().some(([k]) => k === 'review')) go('review'); else { ocBanner(); gpBanner(); }
  }
  /** A button inside a question that answers it with `value` (the question's own buttons stay OK and Cancel). */
  const dlgAction = (text, value) => el('button', { type: 'button', class: 'btn', text, onclick: () => { if (dlgDone) dlgDone(value); } });
  /** R67 (Astra R66 H1): the pending results of the signed-in person, shown on every register screen (as gpBanner is). */
  function ocBanner() {
    let host = $('ocBanner');
    if (!host) { host = el('div', { id: 'ocBanner' }); $('app').before(host); }
    const sess = S.session, uid = sess && S.ctx ? sess.userId : null;
    const { list, unreadable } = uid ? ocList(uid) : { list: [], unreadable: 0 };
    // R75 (Astra R74 H3): presses kept by R70–R74 are rewritten in this build's format as soon as they are listed
    if (list.some(r => r.old && !ocLegacy(r)) && !ocMigrating) {
      ocMigrating = true;
      ocMigrate(uid).then(n => { ocMigrating = false; if (n && S.session === sess) ocBanner(); }, () => { ocMigrating = false; });
    }
    const cards = list.map(r => el('section', { class: 'card', 'aria-label': 'Rework result not confirmed' }, el('div', { class: 'note bad', role: 'status' },
      el('h3', { text: 'Result not confirmed' }),
      el('p', { text: T('You pressed Rework {0} on version {1} of {2} (entry {3}) at {4}, against {5}. The server did not confirm it, so it may or may not be recorded. Check it before recording it again.', pfOf(r.decision), r.version, r.what || '–', bookingRef(r.submissionId), fmtTime(r.at), ocShownPhrase(r)) }),
      ...(ocLegacy(r) ? [el('p', { class: 'meta', text: OC_LEGACY })] : []),   // R70 (Astra R69 M2)
      ...ocHoldSaid(r).map(t => el('p', { class: 'meta', text: t })),   // R71 (Astra R70 M3); R72 (Astra R71 M2): also unsaved, and sending
      el('button', { type: 'button', class: 'btn', text: 'Check the stored decision', onclick: () => outcomeStored(r, sess) }))));
    if (unreadable) cards.push(el('section', { class: 'card' }, el('p', { class: 'note bad', role: 'status', text: OC_UNREADABLE })));
    host.replaceChildren(...cards);
    host.hidden = !cards.length;
  }
  /** R66 (Astra R65 H2): a rework result whose reply did not confirm it. Nothing is said as recorded; the list is refreshed, and the
   *  Section Incharge can read what is stored on the booking (GET submissions/{id}: result, version, signer, binding).
   *  R67 (Astra R66 H1): also for a reply that never came (or a 5xx): `cause` says which; `rec` is the result kept on this tablet. */
  async function outcomeNotConfirmed(rec, cause, sess) {
    const check = await ask({ title: 'Result not confirmed', okText: 'Check the stored decision', okClass: 'primary',
      body: [el('p', { class: 'note bad', role: 'alert', text: cause }),
        el('p', { class: 'meta', text: T('You pressed: Rework {0} on version {1}, against {2}, signed by you.', pfOf(rec.decision), rec.version, ocShownPhrase(rec)) }),
        el('p', { class: 'meta', text: OC_KEPT }),
        el('p', { text: 'Check the stored decision reads this booking again from the server and shows what is stored: the result, its version, who recorded it and the booking it was recorded against. The list is refreshed.' })] });
    if (!check || !sess || S.session !== sess) return;
    await outcomeStored(rec, sess);
  }
  /** R69 (Astra R68 H3): PASS/FAIL pressed on a booking version whose earlier press is not resolved (in this tab or another): nothing is
   *  sent; that press is checked instead (or, when its text cannot be read, the HOD is asked). */
  async function outcomeWaiting(found, sess) {
    const r = found && found.rec;
    const check = await ask({ title: 'A result is already waiting', okText: r ? 'Check the stored decision' : 'Close', okClass: 'primary', noCancel: !r,
      body: r ? [el('p', { class: 'note warn', role: 'alert', text: OC_WAITING }),
        el('p', { class: 'meta', text: T('You pressed: Rework {0} on version {1}, against {2}, signed by you.', pfOf(r.decision), r.version, ocShownPhrase(r)) }),
        el('p', { text: 'Check the stored decision reads this booking again from the server and shows what is stored: the result, its version, who recorded it and the booking it was recorded against. The list is refreshed.' })]
        : [el('p', { class: 'note bad', role: 'alert', text: OC_UNREADABLE })] });
    if (!r || !check || !sess || S.session !== sess) return;
    await outcomeStored(r, sess);
  }
  const OC_DISAGREE = 'Still not confirmed: the stored records of this booking disagree, so this tablet cannot say what was recorded. Ask the HOD before recording anything.';
  /** R66 (Astra R65 H2): "Check the stored decision" (read only).
   *  R67 (Astra R66 H2): for the VERSION PRESSED, from the server's `outcomes` cross-checked with the booking's decisions and its
   *  `outcome` (outcomesRead): recorded as pressed (result, signer and the booking shown), recorded otherwise (said exactly), binding
   *  unknown (with the reason), the booking corrected since with nothing on the version pressed (a request for that version is
   *  refused stale_version, so nothing of it can be recorded now). Records that disagree, or a read that fails, are "still not
   *  confirmed": the kept result stays. Only an established state clears it (ocDrop: exactly that press).
   *  R69 (Astra R68 H1): the booking still at the version pressed and NO result on it is not established: the original request may
   *  still be on its way and be recorded. The press stays: "No result is visible yet. Check again.", with "Check again" and "Send the
   *  same result again" (the identical request, outcomeResend).
   *  R70 (Astra R69 M1): "recorded as pressed" also needs the press's note (trimmed; empty = none) to be the stored one; the same
   *  signer, result and booking with another note is said as such and settles the press (one result per version: it cannot be
   *  recorded now). A press kept by R67/R68 has no note kept: its note is not compared, and it is never sent again (M2).
   *  R70 (Astra R69 H1): `why` = { refused: x } when this check follows the register's refusal of a press SENT BEFORE (outcomeSend
   *  with first = false): that refusal is not the answer to the first send, so this check decides. A check the server refuses because
   *  the signer no longer reviews the booking's shop and shift (403, not_reviewer), or cannot find the booking (404), keeps the press
   *  for the HOD to reconcile; so does a refusal not_reviewer or not_found of the second send when nothing is stored yet (a Section
   *  Incharge who lost the shop is answered 404 not_found by both). */
  async function outcomeStored(rec, sess, why) {
    if (!sess || S.session !== sess || sess.userId !== rec.uid) return;
    // R74 (Astra R73 H1): ONE lookup of a press at a time on this tablet (every tab of this browser): the lookup holds a lock of its
    // own for this signer, booking and version across the network wait (not the signer's lock: the rest of the screen stays usable).
    // A second check of the same press waits for it, then reads the slot as the first one left it, so an earlier empty answer can
    // never be read after a later lookup established the HOD hold, and never clears the marker that hold left.
    // R75 (Astra R74 H3): a press kept by R73/R74 is first rewritten in this build's format, so no earlier tab sends it during the lookup
    if (rec.old && await ocMigrate(rec.uid)) { const k = ocFind(rec); if (k && k.rec && ocSamePress(k.rec, rec)) rec = k.rec; }
    if (!sess || S.session !== sess) return;
    const lk = await ocPressLock(rec, () => { if (S.session === sess) toast(OC_CHECK_WAIT); });
    if (lk.stopped) {   // R76 (Astra R75 M1): a sign-out says nothing; a wait given up on says what to do
      if ((lk.stopped === 'timeout' || lk.stopped === 'busy') && S.session === sess) await ask({ title: 'Stored rework result', body: [el('p', { class: 'note warn', role: 'alert', text: lk.stopped === 'busy' ? OC_LOCK_BUSY : OC_LOCK_TIMEOUT })], okText: 'Close', okClass: 'primary', noCancel: true });
      return;
    }
    let found;
    try { found = await outcomeLookup(rec, sess, why, lk.locked); } finally { lk.release(); }
    if (!found || !sess || S.session !== sess) return;
    rec = found.rec;
    const { body, empty } = found;
    ocRedraw(sess);
    // R74 (Astra R73 H1): "Send the same result again" is withdrawn from this open dialog as soon as the press's slot no longer holds it
    // free to send (another tab's check left its marker, a hold, a second send, or the press was settled)
    const key = OC_KEY(rec.uid, rec.submissionId, rec.version), resendBtn = found.resendBtn || null, withdrawn = el('p', { class: 'note warn', role: 'status', hidden: true, text: OC_RESEND_WITHDRAWN });
    if (resendBtn) body.push(withdrawn);
    const watch = ev => {
      if (!resendBtn || (ev && ev.key !== null && ev.key !== key)) return;
      const k = ocFind(rec);
      if (k && k.rec && ocSamePress(k.rec, rec) && !k.rec.hold && !k.rec.sending && !k.rec.check && !k.rec.lo && !ocHeldHere.has(k.rec.pid)) return;
      resendBtn.remove(); withdrawn.hidden = false;
    };
    // (read once now as well: another tab may have written between this lookup's lock being released and this listener)
    if (resendBtn) { window.addEventListener('storage', watch); watch(null); }
    let choice;
    try { choice = await ask({ title: 'Stored rework result', body, okText: 'Close', okClass: 'primary', noCancel: true }); }
    finally { if (resendBtn) window.removeEventListener('storage', watch); }
    if (!empty || !choice || !sess || S.session !== sess) return;
    if (choice.again) await outcomeStored(rec, sess);
    else if (choice.resend) await outcomeResend(rec, sess);
  }
  /** R74 (Astra R73 H1): the lookup part of "Check the stored decision", run while this press's lookup lock is held (ocPressLock):
   *  { rec, body, empty, resendBtn } for the dialog, or null when the screen moved on. `locked` false: no lookup lock could be taken
   *  (a browser without Web Locks), so this lookup never offers a second send. */
  /** R76 (Astra R75 L1): the press's slot holds something (another press, or this press rewritten by a newer build). */
  // R77 (Astra R76 L1): a slot this tablet cannot read is of unknown occupancy: held (R76 read it as empty)
  const ocSlotHeld = rec => { try { return localStorage.getItem(OC_KEY(rec.uid, rec.submissionId, rec.version)) !== null; } catch { return true; } };
  /** R77 (Astra R76 L1): what the press's slot holds now: 'same' (this press, as kept or rewritten), 'empty', 'other' (another press, or
   *  a text this build cannot read) or 'unknown' (the slot cannot be read). */
  function ocSlotState(rec) {
    const key = OC_KEY(rec.uid, rec.submissionId, rec.version);
    let cur; try { cur = localStorage.getItem(key); } catch { return 'unknown'; }
    if (cur === null) return 'empty';
    if (cur === rec.text) return 'same';
    const p = ocParse(cur, rec.uid, key);
    return p && p.rec && ocSamePress(p.rec, rec) ? 'same' : 'other';
  }
  async function outcomeLookup(rec, sess, why, locked) {
    if (!sess || S.session !== sess || sess.userId !== rec.uid) return null;
    // R71 (Astra R70 H1, M3): the press as its slot holds it now (another tab, or an earlier dialog, may have marked it resent or held)
    // R76 (Astra R75 L1): when this check cannot mark the press because its slot no longer holds it as read (another tab settled or
    // rewrote it, or a newer build of the register app took it over), it stops before the GET: nothing is read or sent
    const goneNow = () => ({ rec, body: [el('p', { class: 'note warn', role: 'status', text: OC_GONE_HERE })], empty: false, resendBtn: null });
    // R77 (Astra R76 L1): the slot's occupant is compared FIRST, before any check of what the press records about itself (held,
    // sending, checked, kept by R67/R68): R76 compared it only when this check could mark the press, so an old dialog of a held press
    // whose slot now holds another press still read the server. Another press there, or a slot that cannot be read: nothing is read
    if (!why) {
      const st = ocSlotState(rec);
      if (st === 'other') return goneNow();
      if (st === 'unknown') return { rec, body: [el('p', { class: 'note warn', role: 'status', text: OC_SLOT_UNKNOWN })], empty: false, resendBtn: null };
    }
    { const k = ocFind(rec); if (k && k.rec && (k.rec.text === rec.text || ocSamePress(k.rec, rec))) rec = k.rec; }
    // R73 (Astra R72 H2): this check's marker, written and read back BEFORE the lookup (ocCheckStart): no tab sends the press until
    // this check clears it, replaces it with a hold, or settles the press; if the hold cannot be saved, the marker stays (keepMark)
    const ck = await ocCheckStart(rec, locked), token = ck.token || null;
    // R76 (Astra R75 L1): a check pressed on a screen whose press has gone stops before the GET; the answer to this tab's own send
    // (why) still reads what is stored, to say what became of it (nothing is sent from here either way)
    // An EMPTY slot (the press was settled or cleared, here or in another tab) is still looked up when asked: that read sends nothing
    if (ck.gone && !why && ocSlotHeld(rec)) return goneNow();
    if (ck.rec) rec = ck.rec;
    let keepMark = false;
    const endCheck = async () => { if (!token) return; if (keepMark) ocMyChecks.delete(token); else rec = await ocCheckEnd(rec, token); };
    let v, failed = null, lostCode = null;
    // R74 (Astra R73 H1): bounded, so a lookup that hangs releases this press's lookup lock (it then reads as not answered)
    const ctl = typeof AbortController === 'function' ? new AbortController() : null;
    // R79 (Astra R78 M3): once the bound has passed, this read is over: whatever arrives later (a 401, a network failure, an answer) has
    // no effect on this screen, the network state or the session; R78 still signed the person out on a late 401
    let ended = false;
    const timer = ctl ? setTimeout(() => { ended = true; ctl.abort(); }, OUTCOME_TIMEOUT_MS) : null;
    // R75 (Astra R74 M1): a sign-out (or another person's sign-in) aborts this read and settles it (settle: `moved`), so the lookup ends
    // and its lock is released at once, in this tab too; R74 left the read waiting forever and the lock held until the tab closed
    const aborts = S.aborts;
    if (ctl && aborts) aborts.add(ctl);
    // R78 (Astra R77 L1): a browser without AbortController cannot cancel the read, so it is RACED against the same bound: after
    // OUTCOME_TIMEOUT_MS this check ends as not answered and its press lock is released; the late answer is dropped unread
    // (nothing is marked, kept, said or sent from it). R77 waited for that GET with no end while holding the lock
    const read = call(`/api/register/submissions/${rec.submissionId}`, { session: sess, settle: true, live: () => !ended, ...(ctl ? { signal: ctl.signal } : {}) });
    let bound = null;
    const bounded = ctl ? read : (read.catch(() => { }), Promise.race([read, new Promise((_, no) => { bound = setTimeout(() => { ended = true; no(new Error(tr(OC_NO_ANSWER))); }, OUTCOME_TIMEOUT_MS); })]));
    try { v = await bounded; clearTimeout(timer); clearTimeout(bound); }
    catch (x) {
      clearTimeout(timer); clearTimeout(bound);
      if (x.notSent || x.moved || !sess || S.session !== sess) { if (ctl && aborts) aborts.delete(ctl); await endCheck(); return null; }
      failed = x.late ? tr(OC_NO_ANSWER) : x.message;
      // R72 (Astra R71 M2): only the REGISTER's own refusal of the check keeps the press for the HOD, and that is saved with it
      // (ocKeepForHod), so a later readable check never offers "Send the same result again"
      // R73 (Astra R72 M2): the register's refusal is its status, its code and its echo of THIS read of THIS booking (outcomeRefused);
      // a gateway's 404, or a known code on another status, names no reason: the press just stays unresolved
      if (outcomeRefused(x, { action: 'read', submissionId: rec.submissionId }) && x.code === 'not_found') lostCode = x.code;
    }
    if (ctl && aborts) aborts.delete(ctl);
    if (!sess || S.session !== sess) { await endCheck(); return null; }
    const s = v && typeof v === 'object' ? v.submission : null;
    if (!failed && (!s || typeof s !== 'object' || lowerId(s.submissionId) !== String(rec.submissionId).toLowerCase() || !Array.isArray(s.decisions)))
      failed = tr('the reply was not this booking.');
    const c = failed ? null : outcomesRead(v, rec.submissionId);
    if (c && c.malformed) failed = tr('the stored result could not be read.');
    // R73 (Astra R72 M1): the note stored on the version pressed could not be established from the copies sent: nothing is said as
    // recorded (a press kept by R67/R68 has no note to compare, and is read as before)
    const pressed = c && c.ok ? c.byVersion.get(rec.version) : null, noteUnknown = !!pressed && rec.note !== undefined && pressed.storedNote === undefined;
    const body = [], me = rec.uid, shown = outcomeShown(rec), legacy = ocLegacy(rec);
    const refused = why && why.refused ? why.refused : null;
    if (refused) body.push(el('p', { class: 'note warn', role: 'alert', text: ocRefusalText(refused) }), el('p', { text: why.first ? OC_FIRST_REFUSED : OC_RETRY_REFUSED }));
    let settled = false, empty = false, resendBtn = null, cleanup = null;
    if (failed) {
      body.push(el('p', { class: 'note bad', role: 'alert', text: T('The stored decision could not be read: {0} Nothing is said as recorded; check the list, or ask the HOD.', failed) }));
      if (lostCode && !legacy) {
        const k = await ocKeepForHod(rec, lostCode);
        if (!k.gone && !k.saved && token) keepMark = true;   // R73 (Astra R72 H2): the marker stays as the shared protection
        if (!sess || S.session !== sess) { await endCheck(); return null; }
        if (k.gone) body.push(el('p', { class: 'note warn', role: 'status', text: OC_CHANGED }));
        else {   // what this check was told; "could not save" when the hold is not saved (and whether any tab still honours it)
          rec = k.rec;
          body.push(el('p', { class: 'note warn', role: 'status', text: lostCode === 'not_found' ? OC_GONE : OC_NOT_REVIEWER }));
          if (!k.saved) body.push(el('p', { class: 'note warn', role: 'status', text: keepMark || rec.sending ? OC_HOLD_REASON_NOT_SAVED : OC_HOLD_NOT_SAVED }));
        }
      } else if (lostCode) body.push(el('p', { class: 'note warn', role: 'status', text: lostCode === 'not_found' ? OC_GONE : OC_NOT_REVIEWER }));
      // R73: a check that could not read what is stored still says why the press is checked only (its saved hold, `sending`, a check)
      else body.push(...ocHoldSaid(rec).map(t => el('p', { class: 'note warn', role: 'status', text: t })));
    }
    // R74 (Astra R73 M1): a booking said to be at a LATER version than the one pressed is believed only when its own history shows it
    // (ocLaterShown); otherwise the records disagree and the press stays
    else if (!c.ok || c.current < rec.version || noteUnknown || (c.current > rec.version && !ocLaterShown(s, rec.version, c.current))) body.push(el('p', { class: 'note bad', role: 'alert', text: OC_DISAGREE }));
    else {
      const o = c.byVersion.get(rec.version), cur = c.current, later = cur > rec.version ? c.byVersion.get(cur) || null : null;
      if (o) {
        const b = outcomeBindingSaid(o, rec.submissionId), stored = ocStoredNote(o), noteOk = ocNoteAgrees(rec, stored);
        const mine = o.decision === rec.decision && o.decidedBy === me;
        const bound = o.binding === (shown.amended ? 'amendment' : 'booking') && o.boundId === shown.id && o.boundVersion === shown.version;
        const same = mine && bound && noteOk !== false;
        const mineUnknown = mine && o.binding === 'unknown' && noteOk !== false;
        const otherNote = mine && (bound || o.binding === 'unknown') && noteOk === false;
        body.push(el('p', { class: 'meta', text: T('Stored: Rework {0} on version {1}, recorded by {2} at {3}.', pfOf(o.decision), o.versionNo, personName(o.decidedBy), fmtTime(o.decidedAt)) }),
          el('p', { class: 'meta', text: b.known ? T('Recorded {0}.', b.text) : b.text }),
          ...(b.reason ? [el('p', { class: 'meta', text: b.reason })] : []),
          el('p', { class: same ? 'note ok' : 'note warn', role: 'status', text: same ? 'This is the result you pressed: it is recorded.'
            : mineUnknown ? 'This result of yours is recorded, but the booking it was recorded against could not be established. The HOD reconciles it against the review list; do not record it again.'
            : otherNote ? OC_NOTE_DIFFERS
            : 'This is not exactly the result you pressed (result, version, signer or booking differ). Show it to the HOD before recording anything.' }),
          ...(otherNote ? ocNotesSaid(stored, rec) : []),
          ...((same || mineUnknown) && noteOk === null ? [el('p', { class: 'meta', text: OC_LEGACY_NOTE })] : []));
        // R67 (Astra R66 H2 case a): the booking was corrected after the result: the later version is said with its own state
        if (cur > rec.version) body.push(el('p', { class: 'note', role: 'status', text: later
          ? T('{0} was recorded on v{1}. Version {2} has its own result: Rework {3}, recorded by {4} at {5}.', pfOf(o.decision), rec.version, cur, pfOf(later.decision), personName(later.decidedBy), fmtTime(later.decidedAt))
          : T('{0} was recorded on v{1}. Version {2} is awaiting a result.', pfOf(o.decision), rec.version, cur) }));
        settled = true;
      } else if (cur === rec.version) {
        // R69 (Astra R68 H1): not established: kept, checked again, or the identical request sent again
        // R70 (Astra R69 M2, H1): a press kept by R67/R68 is checked only; after not_reviewer it is kept for the HOD (a second send
        // would be refused the same way)
        // R71 (Astra R70 M3): that hold is kept WITH the press (hold), so Check again, a reload and another tab keep it too; only a
        // check that finds what is stored settles it
        // R72 (Astra R71 M2): the hold is said as kept only once it is saved (ocKeepForHod); a press still marked `sending` (a second
        // send left unanswered on this tablet) is checked only, too
        let gone = false;
        if (refused && OC_HOLDS.includes(refused.code) && !rec.hold && !legacy) {
          const k = await ocKeepForHod(rec, refused.code);
          if (!k.gone && !k.saved && token) keepMark = true;
          if (!sess || S.session !== sess) { await endCheck(); return null; }
          if (k.gone) gone = true; else rec = k.rec;
        }
        const said = gone ? [OC_CHANGED] : ocHoldSaid(rec), noScope = gone || said.length > 0 || !locked;
        empty = true;
        body.push(el('p', { class: 'note warn', role: 'status', text: OC_NOT_VISIBLE }),
          ...said.map(t => el('p', { class: 'note warn', role: 'status', text: t })),
          el('p', { text: legacy ? OC_LEGACY : noScope ? OC_KEPT : OC_SEND_AGAIN }),
          el('div', { class: 'row' }, dlgAction('Check again', { again: true }), ...(legacy || noScope ? [] : [resendBtn = dlgAction('Send the same result again', { resend: true })])));
      } else {
        body.push(el('p', { class: 'note warn', role: 'status', text: later
          ? T('Nothing was recorded on version {0}. The booking was corrected since: version {1} has its own result, Rework {2}, recorded by {3} at {4}.', rec.version, cur, pfOf(later.decision), personName(later.decidedBy), fmtTime(later.decidedAt))
          : T('Nothing was recorded on version {0}. The booking was corrected since: version {1} is awaiting a result.', rec.version, cur) }));
        settled = true;
      }
    }
    if (settled) { cleanup = await ocSettle(rec); if (token) ocMyChecks.delete(token); }   // R71 (Astra R70 H1): the same press, whatever it records about itself
    else await endCheck();   // R73 (Astra R72 H2): before the answer is shown (its "Send the same result again" needs the marker gone)
    if (!sess || S.session !== sess) return null;
    // R74 (Astra R73 M2): what the SERVER holds is said above; whether THIS TABLET cleared its reminder is said apart. A reminder the
    // tablet could not remove stays listed; a later check clears it without sending anything
    body.push(el('p', { class: settled && cleanup === 'failed' ? 'note warn' : 'meta', role: settled && cleanup === 'failed' ? 'status' : null,
      text: !settled ? 'It stays listed on this tablet as not confirmed. Check it again later, or ask the HOD.'
        : cleanup === 'failed' ? OC_CLEANUP_FAILED
        : cleanup === 'other' ? OC_CLEANUP_OTHER
        : 'This check found what is stored for the version you pressed, so it is no longer listed as not confirmed on this tablet.' }));
    return { rec, body, empty, resendBtn };
  }
  /** R69 (Astra R68 H1, H3): "Send the same result again": the press kept in its slot, sent again exactly (the same version, result,
   *  booking shown, note and press), only while the slot still holds exactly it. The register keeps one result per version: the
   *  identical request either records it or is answered as that result already recorded (a replay), never twice.
   *  R70 (Astra R69 M3): a group of the signer waiting goes first (read in the same locked step as the press, as for a new press).
   *  R70 (Astra R69 M2): a press kept by R67/R68 (its note not kept) is never sent again. */
  async function outcomeResend(rec, sess) {
    if (!sess || S.session !== sess || sess.userId !== rec.uid) return;
    if (ocLegacy(rec)) { toast(OC_LEGACY); return; }
    if (!ocHasLocks()) { toast(OC_PAUSED); return; }
    // R71 (Astra R70 H1): marked resent in the slot, in the same locked step that checks it still holds this press, BEFORE it is
    // sent: a refusal of the first send (in this tab or another) then never clears it. Not kept: not sent
    // R72 (Astra R71 M2): and `sending` in the same write: until this send is answered here, the press is checked only (a reload, a
    // hold this tablet cannot save, another tab)
    const w = await ocRewrite(rec, { resent: true, sending: true }, true);
    if (S.session !== sess) return;
    if (w === 'group') { await groupFirst(); return; }
    if (w === 'hold') {   // R71 (Astra R70 M3); R72: also a press still sending, or held on this page only
      const k = ocFind(rec), cur = k && k.rec && ocSamePress(k.rec, rec) ? k.rec : rec;
      toast(ocHoldSaid(cur)[0] || OC_CHANGED); ocRedraw(sess); return;
    }
    if (w === 'failed') { toast(OC_NOT_SAVED); ocRedraw(sess); return; }
    if (!w || !w.rec) { toast(OC_CHANGED); ocRedraw(sess); return; }
    const res = await outcomeSend(w.rec, sess, false);
    // R73 (Astra R72 H2): `sending` is NOT cleared by this send's answer (R72 cleared it after a lost reply): a second send whose answer
    // did not settle the press leaves it checked only, in every tab, until a check settles it (or the HOD reconciles it)
    await outcomeAnswered(res, w.rec, sess);
  }
  /** R69 (Astra R68 H1, M2): sends the press kept in its slot exactly as kept. Returns { confirmed } (the reply confirms it:
   *  outcomeConfirmed), { unconfirmed } (a reply that does not), { refused: x } (the register's own refusal: outcomeRefused),
   *  { unknown: x } (no reply, a timeout, a 5xx, a 401, 408 or 429, a reply that is not the register's), or { notSent } (nothing left
   *  the tablet). The press is cleared (exactly it) on a confirmation and on a refusal; on { notSent } only for its FIRST send (a
   *  press sent before may still be recorded).
   *  R70 (Astra R69 H1): only the refusal of a FIRST send settles the press. A press sent before (its first send got no definitive
   *  answer) may already be recorded, or still be on its way: the refusal of a later send ({ retryRefused: x }) never clears it; the
   *  stored decision of the version pressed is checked instead (outcomeStored) and decides. The register's switch (register_off,
   *  register_trial_unlisted, not_participant) is not a refusal of the press: it stays pending.
   *  R70 (Astra R69 M1): { otherNote } when the reply holds this result by this signer on the booking shown, but with another note: not
   *  a confirmation; the press is settled (one result per version: it cannot be recorded now). */
  async function outcomeSend(rec, sess, first) {
    const ctl = typeof AbortController === 'function' ? new AbortController() : null;
    const timer = ctl ? setTimeout(() => ctl.abort(), OUTCOME_TIMEOUT_MS) : null;
    let r;
    try {
      // R64 (Astra R63 M4): a rework result names the booking in force it was recorded against (the approved amendment shown, or
      // null for the booking as booked); the server refuses it (outcome_booking_changed) when another one is in force now
      // R65 (Astra R64 H4): and the version of that amendment shown (effectiveVersion; null with no amendment), so an amendment
      // approved again while the dialog was open is refused too
      // R70 (Astra R69 M1): the note as kept with the press (pressId stays on this tablet: it is not sent)
      r = await call(`/api/register/submissions/${rec.submissionId}/decision`, { method: 'POST', session: sess, ...(ctl ? { signal: ctl.signal } : {}),
        body: { version: rec.version, decision: rec.decision, note: rec.note || null, duplicateOf: null, reasonCode: null, effectiveId: rec.effectiveId, effectiveVersion: rec.effectiveVersion } });
    } catch (x) {
      clearTimeout(timer);
      if (x.notSent || x.ended) { if (first) await ocDrop(rec); return { notSent: x }; }
      if (outcomeRefused(x, { action: 'decision', submissionId: rec.submissionId, version: rec.version, decision: rec.decision })) {
        if (!first) return { retryRefused: x };
        // R71 (Astra R70 H1): the refusal of a first send settles the press only while its slot still holds the exact text it was
        // first sent with (a single attempt). A second send rewrites it as resent BEFORE sending, and another tab's check may have
        // settled it: then the stored decision decides, as for a refused second send
        if (!(await ocDrop(rec))) return { retryRefused: x, first: true };
        return { refused: x };
      }
      return { unknown: x };
    }
    clearTimeout(timer);
    // R66 (Astra R65 H2): said as recorded ONLY when the reply confirms it: this booking, holding this result on the version shown, by
    // the person signed in, bound to the booking shown, and the reply's `effective` agreeing
    const ok = outcomeConfirmed(r, rec, rec.decision, sess);
    if (!ok) return { unconfirmed: true };
    const cleanup = await ocSettle(rec);   // R71 (Astra R70 H1): established: the same press, even if another tab marked it resent
    // R72 (Astra R71): the booking corrected or closed since: the reply is the result stored before (a replay), said as such
    const s = r.submission, earlier = s.currentVersion !== rec.version || s.status === 'Returned' || s.status === 'Voided';
    // R74 (Astra R73 M2): the server's confirmation and the tablet's cleanup are said apart
    return ok === 'yes' ? { confirmed: true, earlier, cleanupFailed: cleanup === 'failed' } : { otherNote: ocStoredNote(outcomesRead(r, rec.submissionId).byVersion.get(rec.version)), cleanupFailed: cleanup === 'failed' };
  }
  /** What the tablet says after a press was sent (outcomeSend). Another person on the screen (or the sign-in screen after a 401) is
   *  told nothing: the press stays for its signer. */
  async function outcomeAnswered(res, rec, sess) {
    if (!sess || S.session !== sess) return;
    if (res.notSent) { ocRedraw(sess); return; }
    if (res.confirmed) {
      const said = res.earlier ? T('Rework {0} was already recorded on version {1}.', pfOf(rec.decision), rec.version) : tr(rec.decision === 'ReworkPass' ? 'Rework PASS recorded.' : 'Rework FAIL recorded.');
      ocRedraw(sess);
      // R74 (Astra R73 M2): the reminder that could not be cleared is said, never "no longer listed"
      if (res.cleanupFailed) await ask({ title: 'Rework result recorded', okText: 'Close', okClass: 'primary', noCancel: true,
        body: [el('p', { class: 'note ok', role: 'status', text: said }), el('p', { class: 'note warn', role: 'status', text: OC_CLEANUP_FAILED })] });
      else toast(said);
      return;
    }
    if (res.unconfirmed) { ocRedraw(sess); await outcomeNotConfirmed(rec, tr(OC_ANSWERED), sess); return; }
    if (res.unknown) {
      const x = res.unknown;
      ocRedraw(sess);
      await outcomeNotConfirmed(rec, x.network ? tr(OC_NO_REPLY) : Number.isInteger(x.status) ? T(OC_SERVER, String(x.status)) : tr(OC_ANSWERED), sess);
      return;
    }
    // R70 (Astra R69 H1): a second send refused: the stored decision of the version pressed decides (the press is kept until it does)
    if (res.retryRefused) { ocRedraw(sess); await outcomeStored(rec, sess, { refused: res.retryRefused, first: !!res.first }); return; }
    // R70 (Astra R69 M1): stored by this signer on the booking shown, with another note
    if (res.otherNote !== undefined) {
      ocRedraw(sess);
      const choice = await ask({ title: 'A rework result is already stored', okText: 'Close', okClass: 'primary', noCancel: true,
        body: [el('p', { class: 'note warn', role: 'alert', text: OC_NOTE_DIFFERS }), ...ocNotesSaid(res.otherNote, rec), ...(res.cleanupFailed ? [el('p', { class: 'note warn', role: 'status', text: OC_CLEANUP_FAILED })] : []),
          el('div', { class: 'row' }, dlgAction('Check the stored decision', { check: true }))] });
      if (choice && choice.check && S.session === sess) await outcomeStored(rec, sess);
      return;
    }
    const x = res.refused;
    toast(ocRefusalText(x));   // outcome_booking_changed: the server's sentence, and the list is read again
    ocRedraw(sess);
    // R69 (Astra R68 M2): a result IS stored for the version (another one, or one whose binding cannot be established): the stored
    // decision is offered, never "nothing was recorded"
    if (x.code === 'outcome_recorded' || x.code === 'outcome_binding_unknown') {
      const choice = await ask({ title: 'A rework result is already stored', okText: 'Close', okClass: 'primary', noCancel: true,
        body: [el('p', { class: 'note warn', role: 'alert', text: x.message }), el('p', { text: OC_ALREADY }),
          el('div', { class: 'row' }, dlgAction('Check the stored decision', { check: true }))] });
      if (choice && choice.check && S.session === sess) await outcomeStored(rec, sess);
      return;
    }
    // R65 (Astra R64 H4): a rework result the server refused (the booking in force changed while the dialog was open, the amendment's
    // version missing, the amendment's own author) is shown in a dialog of its own, never as a success
    await ask({ title: 'Rework result not recorded', body: [el('p', { class: 'note bad', role: 'alert', text: ocRefusalText(x) })], okText: 'Close', okClass: 'primary', noCancel: true });
  }

  /** R59 revised: the decisions that set a status, in order (a rework result is recorded beside them, never one of them). */
  function statusDecisions(s) { return (s.decisions || []).filter(d => d.decision !== 'ReworkPass' && d.decision !== 'ReworkFail'); }

  /** R69 (Astra R68 H3): a group of this signer waiting (or damaged, another signer's, or a storage that cannot be read) on this tablet. */
  const gpWaiting = () => { const p = gpPeek(); return !!(p.unreadable || p.foreign !== undefined || p.damaged !== undefined || p.rec); };
  async function reviewDecide(e, decision, g, submission = null) {
    // Returning an unreadable booking still requires an unambiguous target.
    if (twice.has(e) || !isGuid(e.submissionId) || !posInt(e.version) ||
        (submission && (!identifiable(submission) || submission.submissionId !== e.submissionId || submission.currentVersion !== e.version)) ||
        (decision !== 'Return' && !(submission ? submissionKnown(submission, e.payload) : entryKnown(e, g)))) {
      toast(UNREADABLE_BOOKING); return;
    }
    const sess = S.session;   // R66 (Astra R65 H2): the signer a rework result must be confirmed for
    // R60 (Astra R59 H7): a group whose answer was lost is confirmed before any other decision
    if (await groupFirst()) return;
    const outcome = decision === 'ReworkPass' || decision === 'ReworkFail';
    if (outcome) {
      if (!sess) return;
      // R69 (Astra R68 H3): no Web Locks: no rework result is sent from this browser; a press of this booking version still waiting
      // (in this tab or another) is checked instead of sending another
      if (!ocHasLocks()) { toast(OC_PAUSED); return; }
      const found = ocFind({ uid: sess.userId, submissionId: String(e.submissionId).toLowerCase(), version: e.version });
      if (found && !found.failed) { await outcomeWaiting(found, sess); return; }
    }
    let values = {};
    const d = describe(g ? g.kind : 'Rejection', e.payload || {});
    // R75 (Astra R74 M3): the confirmation names the booking by its reference and punch time, as its card does
    const signed = [el('p', { class: 'meta', text: d.title }), ...d.lines.map(l => el('p', { class: 'meta', text: l })), el('p', { class: 'meta', text: T('Version {0}, booked by {1}', e.version, e.makerName) }),
      el('p', { class: 'meta ref', text: e.createdAt ? T('Booking {0} · punched at {1}', bookingRef(e.submissionId), fmtTimeSec(e.createdAt)) : T('Booking {0}', bookingRef(e.submissionId)) }),
      ...(e.effectiveId ? [el('p', { class: 'note amended', text: T(AS_AMENDED, String(e.submissionId).slice(0, 8)) }),
        el('p', { class: 'meta', text: T(IN_FORCE, String(e.effectiveId).slice(0, 8), e.effectiveVersion) })] : [])];   // R64 (Astra R63 M4), R65 (Astra R64 H4)
    if (decision === 'Return') {
      const rid = nid('rr'), nid2 = nid('rn');
      // R62 (Astra R61 M7): an HOD's month-end correction goes back to the HODs, not to the maker: the month is closed, so an HOD
      // corrects it again (with a reason) and another HOD then signs it. The server requires the reason code here too.
      const toHods = !!e.hodFix;
      values = await ask({ title: toHods ? 'Return to the HODs for correction' : decision === 'Return' && e.status === 'Verified' ? 'Return to the maker' : 'Wrong Entry', okText: toHods ? 'Return to the HODs for correction' : 'Return to the maker', okClass: 'danger',
        body: [...signed,
          ...(toHods ? [el('p', { class: 'note warn', text: 'The month is closed, so the maker can no longer correct this booking. An HOD (not the maker) corrects it with the reason, and another HOD then signs it.' })] : []),
          ...(e.payload?.selectionTrace?.changed ? [el('p',{class:'note warn',text:
            e.payload.selectionTrace.suggestedModel!==e.payload.modelId?'Check model':'Check cavity'})] : []),
          el('label', { for: rid, text: 'What is wrong?' }), el('select', { id: rid, name: 'reason' }, el('option', { value: '', text: 'Choose the reason' }), RETURN_REASONS.map(([v, t]) => el('option', { value: v, text: t }))),
          el('label', { for: nid2, text: toHods ? 'Note for the HODs (required)' : 'Note for the maker (required for Other)' }), el('textarea', { id: nid2, name: 'note', maxLength: 500 })],
        validate: v => !v.reason ? 'Choose the reason.' : (v.reason === 'Other' || e.hodFix) && !(v.note || '').trim() ? 'Say what is wrong.' : null });
      if (!values) return;
    } else if (outcome) {
      const nid3 = nid('ro');
      // R67 (Astra R66 H1): what is pressed is kept on this tablet (under the signer, read back) BEFORE it is sent, so a reply that never
      // comes (the network, a timeout, the tab closed) or cannot be read leaves "Result not confirmed" with its check
      // R69 (Astra R68 H2, H3): reserved under the signer's lock when OK is pressed: a press this tablet cannot keep keeps the question
      // open with OC_NOT_SAVED and sends nothing; a press of this version reserved meanwhile in another tab is checked instead; a group
      // reserved in another tab while the question was open goes first (R61), with nothing reserved for this press
      let reserved = null, busy = null, groupWaits = false;
      values = await ask({ title: decision === 'ReworkPass' ? 'Record rework PASS' : 'Record rework FAIL', okText: decision === 'ReworkPass' ? 'Record PASS' : 'Record FAIL', okClass: decision === 'ReworkPass' ? 'ok' : 'danger',
        body: [...signed, el('p', { text: decision === 'ReworkPass' ? 'The reworked wheel passed. This records your name and the time; the booking and its figures do not change.'
          : 'The reworked wheel failed. The operations stay counted. Book the scrapped wheel as a rejection where it is found, on that date and shift.' }),
          el('label', { for: nid3, text: 'Note (optional)' }), el('textarea', { id: nid3, name: 'note', maxLength: 500 })],
        validate: async v => {
          if (gpWaiting()) { groupWaits = true; return null; }
          const r = ocRecord(e, decision, sess, d.title, ocNote(v.note));   // R71 (Astra R70 L1): the server's trim
          const res = await ocReserve(r, sess);
          if (res === 'failed') return OC_NOT_SAVED;
          if (res === 'moved') return null;
          // R70 (Astra R69 M3): a group reserved (in another tab) before this press's locked step goes first; nothing was reserved
          if (res.group) { groupWaits = true; return null; }
          if (res.busy !== undefined) { busy = res.busy; return null; }
          r.text = res.text; reserved = r;
          return null;
        } });
      if (!values || S.session !== sess) { if (reserved) await ocDrop(reserved); return; }   // nothing was sent
      if (groupWaits) { await groupFirst(); return; }
      if (busy) { await outcomeWaiting(busy, sess); return; }
      if (!reserved) return;
      await outcomeAnswered(await outcomeSend(reserved, sess, true), reserved, sess);
      return;
    } else if (decision === 'Approve') {
      values = await ask({ title: T('Approve version {0}?', e.version), okText: 'Approve', okClass: 'ok',
        body: [...signed, el('p', { text: e.hodFix ? 'Approving records your signature on this exact version, corrected by another HOD after month-end. A posted entry is never edited; a later change needs an amendment.'
          : 'Approving records your signature on the exact version that was verified. A posted entry is never edited; a later change needs an amendment.' })] });
      if (!values) return;
    }
    if (await groupFirst()) return;   // R61 (Astra R60 H2): a group reserved in another tab while the question was open goes first
    try {
      await call(`/api/register/submissions/${e.submissionId}/decision`, { method: 'POST', body: { version: e.version, decision, note: (values.note || '').trim() || null, duplicateOf: null, reasonCode: values.reason || null } });
      toast(decision === 'Verify' ? 'Verified as a correct entry.' : decision === 'Approve' ? 'Approved and signed.' : e.hodFix ? 'Returned to the HODs for correction.' : 'Returned to the maker.');
    } catch (x) {
      toast(x.message);
    }
    if (S.view === 'review') { if (g && g.key) S.q.rFocus = 'open-' + g.key; go('review'); }   // R128 L21: the decided card is gone; the focus stays at its row
  }

  /** R55: amendments and reversals skip verification; the plant QM sees them under the summary, as before.
   *  R56 (Astra R55 H4): the server selects them before its limit (amendments=true) and counts them; more than a page shows
   *  "showing N of M" with the next page, so a new amendment is never hidden behind ordinary bookings. */
  const AMEND_PAGE = 200;
  /** R59 (Astra R58): how many bookings arrived behind a later page's cursor and were not shown at that version on an earlier page;
   *  null when that cannot be told (the first page has no watermark, or the server did not list them): the screen says so. */
  function behindNotShown(pages, behind, count) {
    if (pages.length < 2) return 0;
    if (!pages[0].watermark || !Array.isArray(behind)) return null;
    const shown = b => pages.slice(0, -1).some(p => p.seen && p.seen[b.submissionId] === b.version);
    return behind.filter(b => !shown(b)).length + Math.max(0, (count || 0) - behind.length);   // past the list's cap: counted as new
  }
  const earlierUnchecked = retry => el('div', { class: 'note warn', role: 'status' }, el('span', { text: 'Earlier pages could not be checked for work that arrived after they were read.' }), ' ',
    el('button', { type: 'button', class: 'btn', text: 'Retry', onclick: retry }));
  async function amendmentsWaiting(body, watermark) {
    const q = S.q;
    const base = `shopId=${q.shopId}&from=${q.rFrom}&to=${q.rTo}&status=Submitted&amendments=true`;
    // R57 (Astra R56 M1): pages follow on from the last entry shown (its time and number), never from a position: an amendment
    // approved meanwhile does not push another one past the page boundary
    const pages = q.aPages || (q.aPages = [{ n: 0 }]);
    const cur = pages[pages.length - 1], skip = cur.n;
    const after = cur.at ? `&afterAt=${encodeURIComponent(cur.at)}&afterId=${cur.id}` : '';
    // R59 (Astra R58): the watermark the summary took before ITS first read (so before this list's first read too) is kept with the
    // first page; a later page lists what changed behind its cursor at or after it. A failed check is shown, never read as "nothing".
    if (pages.length === 1) pages[0].watermark = watermark || null;
    const behindQ = cur.at && pages[0].watermark ? call(`/api/register/submissions/behind?${base}&order=oldest&changedFrom=${encodeURIComponent(pages[0].watermark)}&upToAt=${encodeURIComponent(cur.at)}&upToId=${cur.id}`).catch(() => null) : Promise.resolve(cur.at ? null : []);
    const [list, counts, behindL] = await Promise.all([call(`/api/register/submissions?${base}&order=oldest&limit=${AMEND_PAGE}${after}`), call(`/api/register/submissions/counts?${base}`), behindQ]);
    if (S.view !== 'review') return;
    cur.seen = Object.fromEntries(list.map(v => [v.submission.submissionId, v.submission.currentVersion]));
    const behind = behindNotShown(pages, behindL, behindL ? behindL.length : 0);
    const total = counts.reduce((a, c) => a + c.count, 0);
    if (!total) return;
    const sec = el('section', { class: 'card', 'aria-labelledby': 'amTitle' }, el('h2', { id: 'amTitle', text: T('Amendments and reversals to approve ({0})', fmtN(total)) }));
    if (total > list.length || pages.length > 1) sec.append(el('p', { class: 'note', role: 'status', text: list.length ? T('Showing {0}–{1} of {2}, oldest first.', fmtN(Math.min(skip + 1, total)), fmtN(Math.min(skip + list.length, total)), fmtN(total)) : 'Nothing left on this page: press Previous.' }));
    if (behind === null) sec.append(earlierUnchecked(() => go('review')));
    else if (behind > 0) sec.append(el('div', { class: 'note warn', role: 'status' }, el('span', { text: T('New work arrived on an earlier page ({0}). Refresh from the first page to see it.', fmtN(behind)) }), ' ',
      el('button', { type: 'button', class: 'btn', text: 'Refresh from the first page', onclick: () => { q.aPages = null; go('review'); } })));
    sec.append(el('ul', { class: 'list' }, markTwice(list).map(v => reviewCard(v, 'review'))));
    const pager = el('div', { class: 'row' });
    if (pages.length > 1) pager.append(el('button', { type: 'button', class: 'btn', text: 'Previous', onclick: () => { pages.pop(); go('review'); } }));
    const lastV = list[list.length - 1];
    if (list.length === AMEND_PAGE && lastV) pager.append(el('button', { type: 'button', class: 'btn', text: 'Next', onclick: () => { pages.push({ n: skip + list.length, at: lastV.submission.createdAt, id: lastV.submission.submissionId }); go('review'); } }));
    if (pager.childNodes.length) sec.append(pager);
    body.append(sec);
  }

  /** R61 (Astra R60 H3): the HOD's queue of bookings another HOD corrected after month-end. They are never verified (they are not in
   *  the verification groups): an HOD who did not correct them approves or returns them. Pages follow on from the last booking shown. */
  const HOD_PAGE = 100;
  async function hodResolutionsWaiting(body) {
    const q = S.q;
    const key = `${q.shopId}|${q.rFrom}|${q.rTo}`;
    if (!q.hPages || q.hPages.key !== key) q.hPages = Object.assign([{ n: 0 }], { key });
    const pages = q.hPages, cur = pages[pages.length - 1], skip = cur.n;
    const after = cur.at ? `&afterAt=${encodeURIComponent(cur.at)}&afterId=${cur.id}` : '';
    let list;
    // R62 (Astra R61 L2): one row more than a page is asked for; "more are waiting" only when that row came back
    try { list = await call(`/api/register/submissions?shopId=${q.shopId}&from=${q.rFrom}&to=${q.rTo}&status=Submitted&hodRoute=true&order=oldest&limit=${HOD_PAGE + 1}${after}`); }
    catch (x) { if (S.view === 'review') body.append(el('section', { class: 'card' }, el('h2', { text: 'Corrected after month-end, awaiting another HOD' }), el('p', { class: 'note bad', role: 'status', text: T('This list could not be read: {0}', x.message) }))); return; }
    if (S.view !== 'review' || !Array.isArray(list) || (!list.length && pages.length === 1)) return;
    const me = S.session.userId;
    const more = list.length > HOD_PAGE;
    // Astra R82 M1 (queues): the whole answer is checked for repeated IDs, the row asked for beyond the page too, before the page is
    // cut: R82 cut first, so booking 101 repeating booking 1 left booking 1 decidable
    markTwice(list);
    if (more) list = list.slice(0, HOD_PAGE);
    const last = list[list.length - 1];
    const sec = el('section', { class: 'card', 'aria-labelledby': 'hrTitle' }, el('h2', { id: 'hrTitle', text: T('Corrected after month-end, awaiting another HOD ({0})', more || pages.length > 1 ? fmtN(skip + list.length) + (more ? '+' : '') : fmtN(list.length)) }),
      el('p', { class: 'muted', text: 'An HOD corrected each of these bookings after the month closed, with a reason. They are not verified: an HOD who did not correct the booking approves it or returns it.' }));
    if (more || pages.length > 1) sec.append(el('p', { class: 'note', role: 'status', text: !list.length ? 'Nothing left on this page: press Previous.'
      : T(more ? 'Showing {0}–{1}, oldest first. More are waiting: press Next.' : 'Showing {0}–{1}, oldest first.', fmtN(skip + 1), fmtN(skip + list.length)) }));
    sec.append(el('ul', { class: 'list' }, markTwice(list).map(v => {
      const s = v.submission;
      if (!identifiable(s)) return unreadableCard(s);
      const cv = currentRecord(s), p = cv.payload, d = describe(s.kind, p);
      const li = el('li', { class: 'entry' }, el('div', { class: 'row between' }, el('h3', { text: d.heading }), stateChip({ src: 'server', v })));
      d.lines.forEach(l => li.append(el('p', { class: 'meta', text: l })));
      li.append(el('p', { class: 'meta', text: T('{0} · {1} · shift {2} · punched by {3}', s.stationCode, fmtDate(s.productionDate), s.shiftCode, personName(s.createdBy)) }));
      li.append(el('p', { class: 'meta', text: T('Corrected by {0} at {1}', personName(cv.submittedBy), fmtTime(cv.submittedAt)) + (cv.note ? ` (“${cv.note}”)` : '') }));
      if (v.changesFromPrevious && v.changesFromPrevious.length) li.append(el('p', { class: 'diff', text: T('Changed: {0}', changesText(v.changesFromPrevious)) }));
      // R62 (Astra R61 L1): as the server's self-approval rule: nobody decides a booking they made or ANY version of which they wrote
      const e = { submissionId: s.submissionId, version: s.currentVersion, payload: p, makerName: personName(s.createdBy), status: s.status, createdAt: s.createdAt, hodFix: true };
      if (cv.submittedBy === me) li.append(el('p', { class: 'note', text: 'You corrected this booking: another HOD approves or returns it.' }));
      else if (s.createdBy === me) li.append(el('p', { class: 'note', text: 'You made this booking, so another HOD approves or returns it.' }));
      else if (s.versions.some(x => x?.submittedBy === me)) li.append(el('p', { class: 'note', text: 'You wrote an earlier version of this booking, so another HOD approves or returns it.' }));
      else {
        const known = submissionKnown(s, p);
        const approve = el('button', { type: 'button', class: 'btn ok', text: 'Approve', disabled: !known, onclick: () => reviewDecide(e, 'Approve', { kind: s.kind }, s) });
        if (!known) li.append(unreadableNote(approve));
        li.append(el('div', { class: 'row' }, approve,
          el('button', { type: 'button', class: 'btn danger', text: 'Return to the HODs for correction', onclick: () => reviewDecide(e, 'Return', { kind: s.kind }, s) })));
      }
      return li;
    })));
    const pager = el('div', { class: 'row' });
    if (pages.length > 1) pager.append(el('button', { type: 'button', class: 'btn', text: 'Previous', onclick: () => { pages.pop(); go('review'); } }));
    if (more && last) pager.append(el('button', { type: 'button', class: 'btn', text: 'Next', onclick: () => { pages.push({ n: skip + list.length, at: last.submission.createdAt, id: last.submission.submissionId }); go('review'); } }));
    if (pager.childNodes.length) sec.append(pager);
    body.append(sec);
  }

  /** R60 (Astra R59 H2): the Section Incharge's list of rework bookings still waiting for their PASS/FAIL result, whatever their
   *  Correct Entry or approval state (an approved booking keeps its signature: the result is recorded beside it). */
  const OUTCOME_PAGE = 100;
  /** R64 (Astra R63 M4): the booking in force for a rework awaiting its result: null when the original booking stands as booked,
   *  { submissionId, version, payload } of the approved amendment that changed it, or false when the server names one that cannot
   *  be read (nothing is recorded from the list then). */
  function outcomeEffective(v) {
    const f = v && v.effective;
    if (f === null || f === undefined) return null;
    // R65 (Astra R64 M5): `authors` (the amendment's maker and everyone who submitted a version of it) is a list of user numbers
    const authors = f && typeof f === 'object' ? f.authors : undefined;
    if (!(authors === undefined || authors === null || (Array.isArray(authors) && authors.every(posInt)))) return false;
    return f && typeof f === 'object' && isGuid(f.submissionId) && posInt(f.version) && f.payload && typeof f.payload === 'object' && !Array.isArray(f.payload) ? f : false;
  }
  /** R65 (Astra R64 M6): a rework booking's result is recorded only against a booking that names its operation and a whole number of
   *  operations (1 or more): the fields the rework form books (reworkStage, reworkOperation, operations) and the server requires. */
  function reworkReadable(p) {
    if (!p || typeof p !== 'object') return false;
    const text = x => typeof x === 'string' && x.trim() !== '';
    return text(p.reworkStage) && text(p.reworkOperation) && posInt(p.operations);
  }
  const AS_AMENDED = 'As amended (amendment approved): shown as it stands now. Booked as entry {0}.';
  const IN_FORCE = 'Amendment in force: {0}, version {1}. The result is recorded against it.';
  async function reworkAwaitingOutcome(body) {
    const q = S.q;
    // R61 (Astra R60 M2): pages follow on from the last booking shown (its time and number, oldest first), as the amendments do; the
    // pages are kept for this shop and these dates only
    const key = `${q.shopId}|${q.rFrom}|${q.rTo}`;
    if (!q.oPages || q.oPages.key !== key) q.oPages = Object.assign([{ n: 0 }], { key });
    const pages = q.oPages, cur = pages[pages.length - 1], skip = cur.n;
    const after = cur.at ? `&afterAt=${encodeURIComponent(cur.at)}&afterId=${cur.id}` : '';
    let list;
    // R62 (Astra R61 L2): one row more than a page is asked for; "more are waiting" only when that row came back
    try { list = await call(`/api/register/submissions?shopId=${q.shopId}&from=${q.rFrom}&to=${q.rTo}&awaitingOutcome=true&order=oldest&limit=${OUTCOME_PAGE + 1}${after}`); }
    catch (x) { if (S.view === 'review') body.append(el('section', { class: 'card' }, el('h2', { text: 'Rework awaiting PASS/FAIL' }), el('p', { class: 'note bad', role: 'status', text: T('This list could not be read: {0}', x.message) }))); return; }
    if (S.view !== 'review' || !Array.isArray(list) || (!list.length && pages.length === 1)) return;
    const me = S.session.userId;
    const more = list.length > OUTCOME_PAGE;
    // Astra R82 M1 (queues): the whole answer is checked for repeated IDs, the row asked for beyond the page too, before the page is
    // cut: R82 cut first, so booking 101 repeating booking 1 left booking 1 decidable
    markTwice(list);
    if (more) list = list.slice(0, OUTCOME_PAGE);
    const last = list[list.length - 1];
    const sec = el('section', { class: 'card', 'aria-labelledby': 'roTitle' }, el('h2', { id: 'roTitle', text: T('Rework awaiting PASS/FAIL ({0})', more || pages.length > 1 ? fmtN(skip + list.length) + (more ? '+' : '') : fmtN(list.length)) }),
      el('p', { class: 'muted', text: 'Record the result when the reworked wheel is checked. Approved bookings are listed too: the result is recorded beside the signature, which does not change.' }));
    if (more || pages.length > 1) sec.append(el('p', { class: 'note', role: 'status', text: !list.length ? 'Nothing left on this page: press Previous.'
      : T(more ? 'Showing {0}–{1}, oldest first. More are waiting: press Next.' : 'Showing {0}–{1}, oldest first.', fmtN(skip + 1), fmtN(skip + list.length)) }));
    sec.append(el('ul', { class: 'list' }, markTwice(list).map(v => {
      // R64 (Astra R63 M4): a booking reversed and then reinstated by an approved amendment is shown as it stands now (the in-force
      // amendment's operation and quantity: `effective`), under the original booking's number, station and date; the result is
      // sent with the amendment it was recorded against (effectiveId), so a later change is refused instead of being misfiled.
      const s = v.submission, eff = outcomeEffective(v);
      if (!identifiable(s)) return unreadableCard(s);
      const p = eff ? eff.payload : currentPayload(s), d = describe(s.kind, p);
      const li = el('li', { class: 'entry' }, el('div', { class: 'row between' }, el('h3', { text: d.heading }), stateChip({ src: 'server', v })));
      d.lines.forEach(l => li.append(el('p', { class: 'meta', text: l })));
      li.append(el('p', { class: 'meta', text: T('{0} · {1} · shift {2} · punched by {3}', s.stationCode, fmtDate(s.productionDate), s.shiftCode, personName(s.createdBy)) }));
      // R74 (per-weld booking): each weld is its own punch with its own result; the punch time and entry number tell two apart
      // R75 (Astra R74 M3): the booking reference and the time to the second (two welds of the same minute read differently)
      li.append(el('p', { class: 'meta ref', text: T('Booking {0} · punched at {1}', bookingRef(s.submissionId), fmtTimeSec(s.createdAt)) }));
      const twins = isWelding(p) ? list.filter(x => { const xp = currentPayload(x.submission); return x.submission.stationCode === s.stationCode && x.submission.productionDate === s.productionDate
        && x.submission.shiftCode === s.shiftCode && isWelding(xp) && xp.reworkStage === p.reworkStage && xp.reworkOperation === p.reworkOperation && xp.defect === p.defect && xp.modelId === p.modelId; }) : [];
      if (twins.length > 1) li.append(el('p', { class: 'note', text: tr(WELD_TWINS) }));
      if (eff) li.append(el('p', { class: 'note amended', text: T(AS_AMENDED, String(s.submissionId).slice(0, 8)) }),
        el('p', { class: 'meta', text: T(IN_FORCE, String(eff.submissionId).slice(0, 8), eff.version) }));
      const mine = s.createdBy === me || s.versions.some(x => x?.submittedBy === me);
      // R65 (Astra R64 H4): the result is bound to the amendment shown AND its version (both null for the booking as booked)
      const e = { submissionId: s.submissionId, version: s.currentVersion, payload: p, makerName: personName(s.createdBy), status: s.status, createdAt: s.createdAt,
        effectiveId: eff ? eff.submissionId : null, effectiveVersion: eff ? eff.version : null };
      // R65 (Astra R64 M5): the maker of the amendment in force, or anyone who submitted a version of it, does not record the result
      const amender = !!eff && Array.isArray(eff.authors) && eff.authors.includes(me);
      // R65 (Astra R64 M6): nor is a result recorded against a booking with no valid operation or number of operations
      const why = amender ? 'You made the amendment in force; another Section Incharge records the result.'
        : !reworkReadable(p) ? 'This booking names no valid operation or number of operations, so its result cannot be recorded. Refresh the list, or ask the HOD.'
        : !submissionKnown(s, p) ? UNREADABLE_BOOKING : null;
      if (mine) li.append(el('p', { class: 'note', text: 'You booked or changed this rework: another Section Incharge records its result.' }));
      else if (eff === false) li.append(el('p', { class: 'note warn', role: 'status', text: 'This booking was changed by an amendment that cannot be read here, so its result cannot be recorded from this list. Refresh the list, or ask the HOD.' }));
      else {
        if (why) li.append(el('p', { class: 'note warn', role: 'status', text: why }));
        li.append(el('div', { class: 'row' },
          el('button', { type: 'button', class: 'btn ok', text: 'Rework PASS', disabled: !!why, onclick: () => reviewDecide(e, 'ReworkPass', { kind: s.kind }, s) }),
          el('button', { type: 'button', class: 'btn danger', text: 'Rework FAIL', disabled: !!why, onclick: () => reviewDecide(e, 'ReworkFail', { kind: s.kind }, s) })));
      }
      return li;
    })));
    const pager = el('div', { class: 'row' });
    if (pages.length > 1) pager.append(el('button', { type: 'button', class: 'btn', text: 'Previous', onclick: () => { pages.pop(); go('review'); } }));
    if (more && last) pager.append(el('button', { type: 'button', class: 'btn', text: 'Next', onclick: () => { pages.push({ n: skip + list.length, at: last.submission.createdAt, id: last.submission.submissionId }); go('review'); } }));
    if (pager.childNodes.length) sec.append(pager);
    body.append(sec);
  }

  /** R55: the maker's own shift in one table: Date | Model | Qty, by state (the plant asked for this summary on the maker screen). */
  // R131. Bookings, rework operations and unresolved physical tags have different units.
  // Display operational totals separately from posted management figures.
  function productionLinks131(shop){
    if(S.offline)return null;
    const links=(S.ctx.productionLinks||[]).filter(l=>!shop||l.shop===Number(shop));
    if(!links.length)return null;
    return el('div',{class:'row'},links.map(l=>el('a',{href:l.url,target:'_blank',rel:'noopener noreferrer',class:'btn'},raw(tr('Production dashboard')+' · '+l.source+' · '+displayShop(l.shop)))));
  }
  // Use the snapshot attached to each count. Never combine a moving live counter with a signed figure.
  function comparisons131(items,incomplete){
    const counts=items.filter(i=>i.kind==='Production'&&!['Voided','Returned','Local'].includes(i.status));
    if(!counts.length)return null;
    const section=el('details',{class:'card'},el('summary',{text:'Production comparison'}));
    if(incomplete){section.append(el('p',{class:'note warn',text:'Incomplete list. Totals and bulk actions are unavailable.'}));return section;}
    section.append(el('p',{class:'hint',text:'Snapshot at entry. These are individual counts, not posted totals.'}));
    const keys=new Map();
    for(const a of counts){
      const p=a.p,key=JSON.stringify([a.day,a.shift,p.machineId,p.modelId,p.dieId,p.castingCell]);
      keys.set(key,(keys.get(key)||0)+1);
    }
    for(const a of counts){
      const p=a.p,t=p.selectionTrace, key=JSON.stringify([a.day,a.shift,p.machineId,p.modelId,p.dieId,p.castingCell]);
      const same=t&&t.machine===p.machineId&&t.suggestedModel===p.modelId&&(!t.suggestedDie||t.suggestedDie===p.dieId);
      const reliable=same&&Number.isInteger(t.counter)&&Number.isInteger(p.produced)&&keys.get(key)===1;
      const difference=reliable?p.produced-t.counter:null;
      section.append(el('article',{class:reliable&&difference===0?'note':'note warn'},
        el('strong',{},raw([a.day,a.shift,machineName(p.machineId),modelLabel(p.modelId),dieCavity(p.modelId,p.dieId),tr(a.status)].filter(Boolean).join(' · '))),
        el('p',{},raw([tr('Count'),p.produced??'—',t?.source||'—',t?.counter??'—',t?.observed&&fmtTime(t.observed),
          keys.get(key)>1?tr('Conflicting counts'):tr('Difference'),difference??'—'].filter(x=>x!=null).join(' · ')))));
    }
    return section;
  }
  function summary131(records, partial, verifier, onOpen, scope, deferred) {
    const box = el('section',{class:'card', id:verifier?'verification131':'maker131'});
    const line = (...children)=>el('div',{class:'row'},...children);
    const button = (text,onclick)=>el('button',{type:'button',class:'btn',text,onclick});
    const title=verifier?'Verification summary':'Booking overview';
    box.append(el('h3',{text:title}));
    const seen=new Set(), valid=[];
    for(const a of records){
      if(!['Rework','Rejection'].includes(a.kind)||a.status==='Voided')continue;
      const id=String(a.id||'').toLowerCase();
      if(!id||seen.has(id)||!posQty(a.qty)){partial=true;continue;}
      seen.add(id);valid.push(a);
    }
    if(partial){
      box.append(el('p',{class:'note warn',text:'Incomplete list. Totals and bulk actions are unavailable.'}));
      return box;
    }
    const rejection=a=>a.kind==='Rejection' && a.p.category!=='Setting';
    const rework=a=>a.kind==='Rework';
    const sum=arr=>arr.reduce((n,a)=>n+a.qty,0);
    const active=valid.filter(a=>!['Returned','Local'].includes(a.status));
    const work=active.filter(rework), rejects=active.filter(rejection);
    const wait=a=>rework(a)?!a.outcome:a.status==='Submitted';
    const cards=line();
    const tile=(name,n)=>cards.append(el('div',{class:'card',style:'flex:1 1 8rem;min-width:0;overflow-wrap:anywhere'},
      el('div',{class:'muted',text:name}),el('strong',{style:'font-size:1.6rem'},raw(fmtN(n)))));
    tile('Rejected wheels',sum(rejects));
    tile('Setting',sum(active.filter(a=>a.p.category==='Setting')));
    tile('Rework operations',sum(work));
    tile('Pending rejection checks',sum(rejects.filter(wait)));
    if(verifier){
      tile('OK · PASS',sum(work.filter(a=>a.outcome==='ReworkPass')));
      tile('NG · FAIL',sum(work.filter(a=>a.outcome==='ReworkFail')));
      tile('Pending disposition',sum(work.filter(wait)));
    }else tile('Local bookings',valid.filter(a=>a.status==='Local').length);
    box.append(cards,el('p',{class:'hint',text:'Operational totals only. Pending is a subset. Physical HOLD tags are tracked separately.'}));
    const totals=[];
    for(const [label,key] of [['By model',a=>modelLabel(a.p.modelId)],['By defect',a=>a.p.defect||catLabel(a.p.category)]]){
      const map=new Map();
      for(const a of rejects)map.set(key(a),(map.get(key(a))||0)+a.qty);
      const list=el('details',{},el('summary',{text:label}));
      for(const [name,n] of map){
        list.append(line(raw(name),el('strong',{},raw(fmtN(n)))));
        totals.push([tr(label),name,n]);
      }
      box.append(list);
    }
    const print=()=>{
      const copy=box.cloneNode(true);
      copy.removeAttribute('id');copy.classList.add('mgPrint');
      copy.querySelectorAll('input,select,button').forEach(e=>e.remove());
      copy.querySelectorAll('details').forEach(e=>e.open=true);
      copy.querySelectorAll('details').forEach(e=>{if(e.querySelector('article')||e.querySelector('[aria-live]'))e.remove();});
      copy.prepend(el('p',{},raw(scope.join(' · '))));
      document.body.append(copy);
      try{window.print();}finally{copy.remove();}
    };
    const controls=line(button('Print',print),button('Export summary CSV',()=>{
      const rows=[[tr('Date'),tr('Shift'),tr('Station'),tr('Shop'),tr(title),tr('Model or defect'),tr('Quantity')],
        ...(totals.length?totals:[['','','']]).map(row=>[...scope,...row])];
      const csv=rows.map(row=>row.map(x=>'"'+String(x).replace(/^([\s]*[=+@-])/,"'$1").replaceAll('"','""')+'"').join(',')).join('\r\n');
      const url=URL.createObjectURL(new Blob(['\ufeff'+csv],{type:'text/csv;charset=utf-8'}));
      el('a',{href:url,download:'rejection-summary.csv'}).click();setTimeout(()=>URL.revokeObjectURL(url),5000);
    }));
    const holdCount=el('span',{'aria-live':'polite'});
    controls.append(button('Count open HOLD tags',async()=>{
      const session=S.session,visit=S.visit;
      try{
        const all=await call(deskPath,{session});
        if(!box.isConnected||session!==S.session||visit!==S.visit)return;
        if(!Array.isArray(all))throw Error();
        holdCount.textContent=tr('All accessible open tags')+' · '+all.filter(r=>r.issue===8&&!r.finishedAt).length;
      }catch{holdCount.textContent=tr('Unavailable');}
    }),holdCount);
    box.append(controls);
    if(!verifier)return box;
    const summaryStates=line();
    for(const status of ['Submitted','Verified','Returned','Approved']){
      const count=valid.filter(a=>a.status===status).length;
      if(count)summaryStates.append(el('span',{class:'chip'},tr(status),raw(' · '+fmtN(count))));
    }
    box.append(summaryStates);
    const needsCheck=a=>a.p.selectionTrace?.changed || a.status==='Returned' || a.e.version>1;
    const exceptions=valid.filter(needsCheck);
    if(exceptions.length)box.append(el('p',{class:'note warn'},tr('Changed or returned'),raw(' · '+fmtN(exceptions.length))));
    const panel=el('details',{},el('summary',{text:'Verification queue'}));
    const options=el('select',{'aria-label':'Status',onchange:show},
      ['All','Pending','Rework','Returned','Verified','Changed or returned'].map((s,i)=>el('option',{value:String(i),text:s})));
    const search=el('input',{type:'search',placeholder:'Machine, maker, model or defect','aria-label':'Machine, maker, model or defect',oninput:show});

    const area=el('div'), pick=line(), tally=el('p',{'aria-live':'polite'});
    panel.append(line(options,search),pick,tally,area);box.append(panel);
    function show(){
      const chosen=new Set(), rows=[];
      area.replaceChildren();pick.replaceChildren();
      const query=search.value.toLocaleLowerCase().trim();
      let position=0;
      for(const a of valid){
        if(![true,wait(a)&&a.status!=='Returned',rework(a),a.status==='Returned',a.status==='Verified',needsCheck(a)][Number(options.value)])continue;
        const p=a.p, m=modelOf(p.modelId), e=a.e;
        const text=[a.g.productionDate,a.g.shiftCode,a.g.stationCode,e.makerName,p.machineId?machineName(p.machineId):'—',modelLabel(p.modelId),
          m?.dies?.find(d=>d.id===p.dieId)?.cavityNo,p.defect||p.reworkOperation||catLabel(p.category),entryNo(e)].filter(Boolean).join(' · ');
        if(!text.toLocaleLowerCase().includes(query))continue;
        const spoken = [++position,text,fmtTime(e.createdAt)].join(' · ');
        const info=el('article',{class:'card',style:'overflow-wrap:anywhere'},line(el('strong',{},raw(text)),raw('× '+a.qty)),
          el('p',{class:'meta'},raw(fmtTime(e.createdAt)),raw(' · '),raw(rework(a)?tr(a.outcome==='ReworkPass'?'OK · PASS':a.outcome==='ReworkFail'?'NG · FAIL':a.status==='Returned'?'Returned':'Pending disposition'):tr(e.statusText||e.status))));
        if(needsCheck(a))info.append(el('p',{class:'note warn',text:'Changed or returned'}));
        const trace=p.selectionTrace;
        if(trace?.source)info.append(el('p',{class:'meta'},raw([trace.source,trace.observed&&fmtTime(trace.observed),trace.suggestedModel&&modelLabel(trace.suggestedModel),trace.suggestedDie&&dieCavity(trace.suggestedModel,trace.suggestedDie),trace.physicalTool].filter(Boolean).join(' · '))));
        if(a.kind==='Rejection' && twoLevel() && !isPlantQm() && selEligible(e) && entryKnown(e,a.g)){
          const check=el('input',{type:'checkbox',onchange:()=>{if(check.checked)chosen.add(a);else chosen.delete(a);update();}});
          check.disabled=deferred.has(a.id);
          const defer=button(check.disabled?'Resume review':'Hold for review',()=>{
            if(check.disabled)deferred.delete(a.id);
            else {deferred.add(a.id);chosen.delete(a);check.checked=false;}
            check.disabled=deferred.has(a.id);
            defer.textContent=tr(check.disabled?'Resume review':'Hold for review');
            defer.setAttribute('aria-label',defer.textContent+' · '+spoken);
            note.hidden=!check.disabled;update();
          });
          const note=el('p',{class:'note warn',text:'Paused in this list until refresh. No physical HOLD or server decision.'});
          note.hidden=!check.disabled;
          info.append(defer,note,button('Send back',oneTap(()=>reviewDecide(e,'Return',a.g))));
          rows.push({a,check});info.prepend(el('label',{class:'choice'},check,el('span',{text:'Forward for approval'})));
        }
        info.append(button('Review booking',()=>onOpen(a)));
        for(const control of info.querySelectorAll('input,button')){
          control.setAttribute('aria-label',(control.tagName==='INPUT'?tr('Forward for approval'):control.textContent)+' · '+spoken);
        }
        area.append(info);
      }
      const forward=button('Forward for approval',async()=>{
        const selected=[...chosen];if(!selected.length||selected.length>GROUP_MAX)return;
        const entries=selected.map(a=>a.e), members=entries.map(e=>({submissionId:e.submissionId,version:e.version}));
        forward.disabled=true;
        const result=await groupDecide({...selected[0].g,entries,combined:true,origins:new Map(selected.map(a=>[a.id,a.g]))},'Verify',members);
        if(!panel.isConnected)return;
        if(result?.state==='cancelled'||result?.state==='notSent')update();
        else go('review');
      });
      function update(){
        tally.textContent=tr('Selected wheels')+' · '+sum([...chosen])+' ('+chosen.size+'/'+GROUP_MAX+')';
        forward.disabled=!chosen.size||chosen.size>GROUP_MAX;
      }
      if(rows.length)pick.append(button('Select eligible rejections',()=>{
        for(const {a,check} of rows){if(check.disabled)continue;check.checked=true;chosen.add(a);}update();
      }),button('Clear selection',()=>{for(const {check} of rows)check.checked=false;chosen.clear();update();}),forward);
      update();
    }
    panel.addEventListener('toggle',()=>{if(panel.open&&!area.childElementCount)show();});
    return box;
  }
  function makerSummary(items, unread = 0, waiting = 0) {
    const by = new Map();
    for (const i of items) {
      if (i.kind !== 'Rejection' && i.kind !== 'Rework') continue;
      if (i.src === 'server' && i.v.submission.status === 'Voided') continue;
      const day = i.src === 'server' ? i.v.submission.productionDate : (i.o.productionDate || shiftKey().date);
      const st = i.src === 'tablet' ? (i.o.held || ['refused', 'awaiting'].includes(i.o.state) ? stateChip(i).textContent : 'Not yet sent') : {   // R129: the words of the entry's own card
         Submitted: twoLevel() ? 'Pending For Verification' : 'Awaiting approval', Verified: 'Verified', Returned: 'Returned', Approved: 'Approved' }[i.v.submission.status] || i.v.submission.status;
      // R82 (Sonnet check A): machine setting usage adds 0 to rejection, so it has its own line and is never in "Rejected wheels"
      const kind = i.kind === 'Rejection' && i.payload.category === 'Setting' ? 'Setting' : i.kind;
      const key = `${day}|${kind}|${i.payload.modelId || ''}|${st}`;
      const row = by.get(key) || { day, kind, modelId: i.payload.modelId, st, qty: 0, defects: new Map() };
      // Show the causes behind each subtotal without mixing setting or rework into MR.
      if (kind === 'Rejection') {
        const name = typeof i.payload.defect === 'string' ? i.payload.defect : '';
        const label = catLabel(i.payload.category) + (name ? ' · ' + name : '');
        row.defects.set(label, (row.defects.get(label) || 0) + (i.payload.quantity || 0));
      }
      row.qty += i.kind === 'Rejection' ? (i.payload.quantity || 0) : (i.payload.operations || 0);
      by.set(key, row);
    }
    if (!by.size && !unread && !waiting) return null;
    const rows = [...by.values()].sort((a, b) => a.day.localeCompare(b.day) || a.kind.localeCompare(b.kind) || modelLabel(a.modelId).localeCompare(modelLabel(b.modelId)));
    return el('section', { class: 'card', 'aria-labelledby': 'msTitle' }, el('h2', { id: 'msTitle', text: 'My bookings: summary' }), leftOutNote(unread), waitingNote(waiting),
      !rows.length ? null : el('div', { class: 'scroll' }, el('table', { class: 'summary' }, el('thead', {}, el('tr', {}, ['Date', 'Model', 'Booking', 'Qty', 'State'].map((c, n) => el('th', { scope: 'col', class: n === 3 ? 'num' : null, text: c })))),
        el('tbody', {}, rows.map(r => el('tr', {}, el('td', { text: fmtDate(r.day) }), el('td', { text: modelLabel(r.modelId) }), el('td', {},
          r.kind === 'Rejection' ? 'Rejected wheels' : r.kind === 'Setting' ? 'Setting usage (adds 0)' : 'Rework operations',
          [...r.defects].map(([label, qty]) => el('div', { class: 'note defectTag' }, raw(label + ' × ' + qty)))),
          el('td', { class: 'num', text: fmtN(r.qty) }), el('td', { text: r.st })))))));
  }

  /** R55: the three figures management reads first. R59 revised (plant rules): approved total rejection in wheels (Warm-Up included
   *  once, setting usage adds 0), approved total rework in operations (RCM included once), and pending entries as a count of bookings
   *  split into to verify, to approve and adjustments. */
  function managementFigures(f) {
    if (!f) return null;
    const k = (n, label, cls) => el('div', { class: 'kpi' + (cls ? ' ' + cls : '') }, el('div', { class: 'v', text: fmtN(n) }), el('div', { class: 'w', text: label }));
    const pending = (f.awaitingVerification || 0) + (f.awaitingApproval || 0) + (f.adjustmentsAwaitingApproval || 0) + (f.awaitingAnotherHod || 0);
    return el('section', { class: 'card', 'aria-labelledby': 'mfTitle' }, el('h2', { id: 'mfTitle', text: 'The three figures' }),
      el('div', { class: 'kpis' }, k(f.rejectedApproved, 'Total rejection, approved (wheels)'), k(f.reworkOperationsApproved, 'Total rework, approved (operations)'), k(pending, 'Entries pending (bookings)')),
      el('p', { class: 'muted', text: T('Of which Warm-Up: {0} wheels. Of which RCM: {1} operations. Machine setting usage: {2} wheels (adds 0). Pending entries: {3} to verify, {4} to approve, {5} adjustments; {6} returned.',
        fmtN(f.warmUpApproved), fmtN(f.rcmOperationsApproved), fmtN(f.settingApproved), fmtN(f.awaitingVerification), fmtN(f.awaitingApproval), fmtN(f.adjustmentsAwaitingApproval || 0), fmtN(f.returned)) }),
      // R56 (Astra R55 H3): an amendment or reversal changes the approved figure only once the HOD approves it
      // R61 (Astra R60 H3): month-end corrections by an HOD wait for another HOD, counted apart from the verifier's work
      f.awaitingAnotherHod ? el('p', { class: 'note warn', role: 'status', text: T(f.awaitingAnotherHod === 1 ? '{0} booking corrected by an HOD after month-end awaits another HOD.' : '{0} bookings corrected by an HOD after month-end await another HOD.', fmtN(f.awaitingAnotherHod)) }) : null,
      f.adjustmentsAwaitingApproval ? el('p', { class: 'note warn', role: 'status', text: T(f.adjustmentsAwaitingApproval === 1 ? '{0} amendment or reversal awaits HOD approval; the approved figure changes when it is approved.' : '{0} amendments or reversals await HOD approval; the approved figure changes when they are approved.', fmtN(f.adjustmentsAwaitingApproval)) }) : null);
  }

  /** R128 (workstream 1): an amendment or a reversal is kept on this tablet from the moment it is sent until the register has answered it, with
   *  its action, reason and values: a lost answer, a reload or a refusal of its number never loses what the reviewer meant. One record per
   *  request, for this person on this server. Nothing here is sent by itself, and "Send the same request again" keeps its number. */
  const AM_PREFIX = uid => `rjwl.register.am1.${location.host}.${uid}.`;
  function amList(uid) {
    const out = [];
    try { for (let i = 0; i < localStorage.length; i++) { const k = localStorage.key(i); if (!k.startsWith(AM_PREFIX(uid))) continue;
      let x = null; try { x = JSON.parse(localStorage.getItem(k)); } catch { } if (x && x.id && x.body && x.body.payload) out.push(x); } } catch { }
    return out.sort((a, b) => a.at < b.at ? -1 : 1);
  }
  const amPut = (uid, x) => { try { localStorage.setItem(AM_PREFIX(uid) + x.id, JSON.stringify(x)); return true; } catch { return false; } };
  const amDrop = (uid, id) => { try { localStorage.removeItem(AM_PREFIX(uid) + id); } catch { } };
  const amWord = x => tr(x.body.isReversal ? 'Reversal' : 'Amendment');
  const amSame = (sub, x, uid) => { const b = x.body, h = sub && historyOf(sub);
    return !!sub && sub.submissionId === x.id && sub.createdBy === uid && sub.kind === b.kind && sub.stationCode === b.stationCode && sub.productionDate === b.productionDate && sub.shiftCode === b.shiftCode
      && sub.amendsSubmissionId === b.amendsSubmissionId && !!sub.isReversal === b.isReversal && sameV(sub.reason, b.reason) && h.ok && canon(h.first.payload) === canon(b.payload); };
  /** Sends one kept request. Throws the refusal; the record stays unless the register took it or definitely refused it before anything was stored. */
  async function amSend(x) {
    const uid = S.session.userId, before = amList(uid).find(y => y.id === x.id), unsure = !!before && before.state === 'unknown';
    // nothing leaves the tablet that it could not keep: a lost answer would lose the reason and the values too
    if (!amPut(uid, { ...x, state: 'unknown' })) throw new Error(AM_NO_ROOM);
    try { await call('/api/register/submissions', { method: 'POST', body: x.body }); amDrop(uid, x.id); }
    catch (e) {
      const sure = [400, 403, 404, 409, 422].includes(e.status) && !['shift_busy', 'concurrent_change', 'shift_calendar_unavailable'].includes(e.code) && !REGISTER_SWITCH.has(e.code);
      if (e.code === ID_REUSED) amPut(uid, { ...x, state: 'reused' });
      else if (sure && !unsure) amDrop(uid, x.id);
      e.refused = sure && e.code !== ID_REUSED;
      throw e;
    }
  }
  const AM_NO_ROOM = 'NOT sent: this tablet has no room to keep the request until the register answers. Nothing was recorded. Ask for help with the tablet, then press the button again.';
  const AM_OTHER = 'An earlier amendment or reversal of this booking from this tablet is not confirmed. Press Cancel and check it under Posted before you send another.';
  const AM_WAIT = 'No answer from the register yet: it may or may not have been recorded. Check it before you send anything again for this booking.';
  const AM_REUSED = 'NOT saved: the register already holds another request under this number, so this one was not recorded. Compare the two before you send anything again.';
  function amendsCard() {
    const uid = rbUid(), list = uid == null ? [] : amList(uid); if (!list.length || !isReviewer()) return null;
    return el('section', { class: 'card', 'aria-labelledby': 'amWaitTitle' }, el('h2', { id: 'amWaitTitle', text: T('Amendments and reversals not confirmed ({0})', fmtN(list.length)) }),
      el('p', { class: 'hint', text: 'Kept on this tablet with their reason and values until the register has answered. Nothing here is sent by itself.' }),
      el('ul', { class: 'list' }, list.map(x => { const d = describe(x.body.kind, x.body.payload); return el('li', { class: 'entry', 'data-am': x.id },
        el('div', { class: 'row between' }, el('h3', { text: d.heading }), el('span', { class: 'chip ' + (x.state === 'reused' ? 'refused' : 'awaiting'), text: x.state === 'reused' ? 'NOT saved' : 'Awaiting server confirmation' })),
        el('p', { class: 'meta', text: T(x.body.isReversal ? 'Reversal of booking {0}' : 'Amendment of booking {0}', bookingRef(x.body.amendsSubmissionId)) + ' · ' + placeText(x.body.stationCode, x.body.productionDate, x.body.shiftCode) }),
        ...d.lines.map(l => el('p', { class: 'meta', text: l })), el('p', { class: 'meta', text: T('Reason: {0}', x.body.reason) }), el('p', { class: 'meta', text: T('Sent at {0}', fmtTime(x.at)) }), idView('Entry number:', x.id),
        el('p', { class: 'note ' + (x.state === 'reused' ? 'bad' : 'warn'), text: x.state === 'reused' ? AM_REUSED : AM_WAIT }),
        el('div', { class: 'row' }, el('button', { type: 'button', class: 'btn primary', text: x.state === 'reused' ? 'Compare with the register' : 'Check now', onclick: ev => amCheck(x, ev.currentTarget) }))); })));
  }
  /** What the register holds under a kept request's number: this request (settled), nothing (it can be sent again as it is), or another one. */
  async function amCheck(x, btn) {
    const sess = S.session, v = S.visit, view = S.view, uid = sess.userId, here = () => S.session === sess && S.visit === v && S.view === view;
    btn.disabled = true;
    let sub = null, absent = false, receipt = false;
    try {
      if(x.body.isReversal) receipt=x.id===x.body.submissionId && (await call('/api/register/submissions/reversal-receipt',{method:'POST',body:x.body,session:sess,settle:true})).matches===true;
      if(!receipt) sub = (await call(`/api/register/submissions/${x.id}`, { session: sess, settle: true })).submission; }
    catch (e) { if (!here()) return; btn.disabled = false; absent = e.status === 404 && e.code === 'not_found'; if (!absent) { toast(e.network || e.status >= 500 ? 'The register could not be asked now. This request stays on this tablet. Try again when the network works.' : e.message); return; } }
    if (S.session !== sess) return;
    if (x.body.isReversal ? receipt : amSame(sub, x, uid)) { amDrop(uid, x.id); toast(T('The register holds this request ({0}). Nothing more to send.', amWord(x))); if (here()) go(view); return; }
    if (!here()) return;
    btn.disabled = false;
    if (absent) {
      const ok = await ask({ title: 'Not in the register', okText: 'Send the same request again', body: [el('p', { text: T('The register holds nothing under this number, so this request ({0}) was not recorded. It can be sent again exactly as it is.', amWord(x)) }), el('p', { class: 'meta', text: T('Reason: {0}', x.body.reason) })] });
      if (!ok || !here()) return;
      try { await amSend(x); toast(x.body.isReversal ? 'Reversal submitted. The plant QM approves it.' : 'Amendment submitted. The plant QM approves it.'); }
      catch (e) {
        if (!here()) return;
        // the register held nothing and now refuses it for good: the person reads why and may let it go, or it would block this booking for ever
        if (!e.refused) toast(e.message);
        else if (await ask({ title: 'Not accepted', okText: 'Remove it from this tablet', okClass: 'danger', body: [el('p', { text: e.message }), el('p', { text: T('This request ({0}) was not recorded. Its reason and values stay on this tablet until you remove it.', amWord(x)) }),
          ...describe(x.body.kind, x.body.payload).lines.map(l => el('p', { class: 'meta', text: l })), el('p', { class: 'meta', text: T('Reason: {0}', x.body.reason) })] }) && S.session === sess) amDrop(uid, x.id);
      }
      if (here()) go(view);
      return;
    }
    if (x.state !== 'reused') amPut(uid, { ...x, state: 'reused' });
    const b = x.body, tick = el('input', { type: 'checkbox', name: 'compared', value: '1', id: nid('cmp') });
    const ok = await ask({ title: 'Two requests under one number', okText: 'Remove it from this tablet', okClass: 'danger', body: [
      ...sideBySide({ kind: b.kind, payload: b.payload, station: b.stationCode, date: b.productionDate, shift: b.shiftCode, amends: b.amendsSubmissionId, reverse: b.isReversal, reason: b.reason }, sub), idView('Entry number:', x.id),
      el('p', { class: 'hint', text: 'If the change is still needed, open the posted entry again after this and enter it there.' }), el('label', { class: 'check', for: tick.id }, tick, ' ', el('span', { text: 'I compared both and noted what is on this tablet.' }))],
      validate: a => a.compared ? null : 'Compare the two requests first. Nothing was removed.' });
    if (ok && S.session === sess) amDrop(uid, x.id);
    if (here()) go(view);
  }

  function reviewCard(view0, tab) {
    const s = view0.submission;
    if (!identifiable(s)) return unreadableCard(s);
    const cur = currentRecord(s), p = cur.payload, d = describe(s.kind, p);
    const li = el('li', { class: 'entry' }, el('div', { class: 'row between' }, el('h3', { text: d.heading }), stateChip({ src: 'server', v: view0 })));
    d.lines.forEach(l => li.append(el('p', { class: 'meta', text: l })));
    addAge(li, s);
    li.append(el('p', { class: 'meta', text: s.currentVersion > 1
      ? T('{0} · punched by {1} at {2} · version {3} by {4} at {5}', s.stationCode, personName(s.createdBy), fmtTime(s.createdAt), s.currentVersion, personName(cur.submittedBy), fmtTime(cur.submittedAt))
      : T('{0} · punched by {1} at {2}', s.stationCode, personName(s.createdBy), fmtTime(s.createdAt)) }));
    if (s.amendsSubmissionId) li.append(el('p', { class: 'note warn', text: T(s.isReversal ? 'Reverses a posted entry. Reason: {0}. The plant QM approves it.' : 'Amends a posted entry. Reason: {0}. The plant QM approves it.', s.reason || '–') }));
    if (view0.changesFromPrevious && view0.changesFromPrevious.length && s.currentVersion > 1) li.append(el('p', { class: 'diff', text: T('Changed: {0}', changesText(view0.changesFromPrevious) + (cur.note ? ` (“${cur.note}”)` : '')) }));
    const last = statusDecisions(s).pop();
    if (last && (s.status !== 'Submitted')) li.append(el('p', { class: 'meta', text: T(last.decision === 'Approve' ? 'Approved by {0} at {1}' : last.decision === 'Return' ? 'Returned by {0} at {1}' : last.decision === 'Verify' ? 'Verified by {0} at {1}' : 'Voided by {0} at {1}', personName(last.decidedBy), fmtTime(last.decidedAt)) + (last.reasonCode ? ' · ' + reasonLabel(last.reasonCode) : '') + (last.note ? ' · ' + last.note : '') }));
    const row = el('div', { class: 'row' });
    const me = S.session.userId;
    const mine = s.createdBy === me || s.versions.some(x => x?.submittedBy === me);
    if (tab === 'review' && isReviewer()) {
      if (mine) li.append(el('p', { class: 'note', text: s.amendsSubmissionId ? isPlantQm() ? 'You made or changed this entry, so another plant QM decides on it.' : 'Amendments and reversals are approved by the plant QM.' : 'You made or changed this entry, so another Quality Manager decides on it.' }));
      else if (s.amendsSubmissionId && !isPlantQm()) li.append(el('p', { class: 'note', text: 'Amendments and reversals are approved by the plant QM.' }));
      else {
        const known = submissionKnown(s, p);
        const approve = el('button', { type: 'button', class: 'btn ok', text: 'Ratify & approve', disabled: !known, onclick: () => decide(s, 'Approve', d) });
        const voidIt = el('button', { type: 'button', class: 'btn danger', text: 'Void as duplicate', disabled: !canCompare(s), onclick: () => decide(s, 'Void', d) });
        // Fable R82 L5: Void held back while the booking itself reads (its station, shift, maker or shop does not) is said too
        if (!known || voidIt.disabled) li.append(unreadableNote(approve, voidIt));
        row.append(approve, el('button', { type: 'button', class: 'btn', text: 'Return', onclick: () => decide(s, 'Return', d) }), voidIt);
      }
    }
    // B3 (Astra M3): the Quality Manager who raised an amendment revises it when the plant QM returns it
    if (tab === 'returned' && isReviewer() && s.amendsSubmissionId && s.createdBy === me && !s.isReversal) {
      const station = stationOf(s.stationCode);
      if (station) row.append(el('button', { type: 'button', class: 'btn primary', text: 'Revise the amendment', onclick: () => renderForm({ kind: s.kind, station, initial: p, correct: s }) }));
    }
    // R129: a cancellation that was sent back had no way on from this list, and no word about it
    if (tab === 'returned' && s.isReversal) li.append(el('p', { class: 'note', text: 'This request was sent back and the booking was not cancelled by it. There is nothing to correct here. If the booking should still be cancelled, open it under Posted and request it again.' }));
    else if (tab === 'returned' && s.amendsSubmissionId && s.createdBy !== me) li.append(el('p', { class: 'note', text: 'The Quality Manager who raised this amendment revises it.' }));
    // R60 (Astra R59 H3): after month-end the maker can no longer correct a returned booking; the HOD corrects it with a reason and
    // another HOD signs it (the server refuses this while the month is still open)
    const hodDue = hodCorrectionDue(view0);
    if (tab === 'returned' && hodDue) li.append(el('p', { class: 'note warn', role: 'status', text: hodCorrectionText(hodDue) }));
    if (tab === 'returned' && isPlantQm() && s.status === 'Returned' && !s.amendsSubmissionId && !s.isReversal && s.createdBy !== me) {
      const station = stationOf(s.stationCode);
      if (station) {
        if (!hodDue) li.append(el('p', { class: 'note', text: 'If this month is closed, the maker can no longer correct this booking. Correct it here with the reason; another HOD signs it.' }));
        row.append(el('button', { type: 'button', class: 'btn', text: 'Correct after month-end', onclick: () => renderForm({ kind: s.kind, station, initial: p, correct: s, hodFix: true }) }));
      }
    }
    if (tab === 'posted' && isReviewer() && s.status === 'Approved' && !s.isReversal) {
      const station = stationOf(s.stationCode);
      if (station) row.append(
        el('button', { type: 'button', class: 'btn', text: 'Amend', onclick: () => renderForm({ kind: s.kind, station, initial: p, amend: { target: s } }) }),
        el('button', { type: 'button', class: 'btn danger', text: 'Reverse', onclick: () => renderForm({ kind: s.kind, station, initial: p, amend: { target: s, reverse: true, payload: p } }) }));
    }
    if (row.childNodes.length) li.append(row);
    return li;
  }

  function canCompare(s) {
    return submissionKnown(s, currentPayload(s)) && posInt(s.createdBy) && posInt(s.shopId)
      && typeof s.stationCode === 'string' && !!s.stationCode.trim() && typeof s.shiftCode === 'string' && !!s.shiftCode.trim();
  }
  function duplicateLabel(s) {
    const p = currentPayload(s);
    return [T('Booking {0}, version {1}', bookingRef(s.submissionId), s.currentVersion),
      placeText(s.stationCode, s.productionDate, s.shiftCode),
      T('Booked by {0} at {1}', personName(s.createdBy), fmtTimeSec(s.createdAt)),
      T('Quantity {0}', s.kind === 'LeakTest' ? '1' : qtyText(s.kind, p)), describe(s.kind, p).title].join(' · ');
  }
  function duplicateChoices(s, list) {
    const choices = new Map();
    for (const row of Array.isArray(list) ? list : []) {
      const other = row?.submission;
      if (!isGuid(other?.submissionId)) continue;
      const key = other.submissionId.toLowerCase();
      // Multiple copies of one ID do not establish a unique original.
      if (choices.has(key)) { choices.set(key, null); continue; }
      const eligible = key !== s.submissionId.toLowerCase() && other.kind === s.kind && other.shopId === s.shopId
        && other.productionDate === s.productionDate && other.shiftCode === s.shiftCode
        && ['Submitted', 'Verified', 'Approved', 'Returned'].includes(other.status) && (s.amendsSubmissionId || !other.amendsSubmissionId) && canCompare(other);   // R129: a request for a change keeps no wheel in the figures
      choices.set(key, eligible ? other : null);
    }
    return [...choices.values()].filter(Boolean);
  }
  async function decide(s, decision, d) {
    if (!identifiable(s) || (decision !== 'Return' && !submissionKnown(s, currentPayload(s)))) {
      toast(UNREADABLE_BOOKING); return;
    }
    // R61 (Astra R60 H2): the amendment decisions too wait for a group of this signer still waiting on this tablet (sent again
    // first), before the question and again after it (another tab may reserve one meanwhile); unreadable storage decides nothing
    if (await groupFirst()) return;
    let values;
    if (decision === 'Approve') {
      values = await ask({ title: T('Ratify & approve version {0}?', s.currentVersion), okText: 'Ratify & approve', okClass: 'ok',
        body: [el('p', { class: 'meta', text: d.title }), ...d.lines.map(l => el('p', { class: 'meta', text: l })),
          el('p', { text: 'Approving records your signature: your name, the time and this exact version. A posted entry is never edited; a later change needs an amendment.' })] });
    } else if (decision === 'Return') {
      const id = nid('note');
      values = await ask({ title: 'Return for correction', okText: 'Return', body: [el('p', { class: 'meta', text: d.title }), el('label', { for: id, text: 'What needs correcting? (required)' }), el('textarea', { id, name: 'note', maxLength: 500, required: true })],
        validate: v => (v.note || '').trim() ? null : 'Say what needs correcting.' });
    } else {
      if (!canCompare(s)) { toast(UNREADABLE_BOOKING); return; }
      let shiftList = [];
      try { shiftList = await call(`/api/register/submissions?shopId=${s.shopId}&from=${s.productionDate}&to=${s.productionDate}&shift=${encodeURIComponent(s.shiftCode)}&order=oldest&limit=${LIST_LIMIT}`); } catch (e) { toast(e.message); return; }
      const candidates = duplicateChoices(s, shiftList);
      if (!candidates.length) { toast('No readable original booking was found for this shift. Refresh or return the booking for correction.'); return; }
      const id = nid('dup'), nid2 = nid('note');
      const choose = 'Choose the original booking.';
      const original = el('p', { class: 'meta', role: 'status' });
      const select = el('select', { id, name: 'dup', onchange: ev => {
        const match = candidates.find(c => c.submissionId === ev.target.value);
        original.textContent = match ? T('Original: {0}', duplicateLabel(match)) : '';
        // Fable R82 L4: once an original is chosen, the message asking for one goes too
        if (match) { ev.target.removeAttribute('aria-invalid'); const e = $('dlgBody').querySelector('.error'); if (e && e.textContent === tr(choose)) e.remove(); }
      } }, el('option', { value: '', text: choose, selected: true }),
      candidates.map(c => el('option', { value: c.submissionId, text: duplicateLabel(c) })));
      values = await ask({ title: 'Void as duplicate', okText: 'Void as duplicate', okClass: 'danger', body: [
        el('p', { class: 'meta', text: T('Booking to void: {0}', duplicateLabel(s)) }),
        el('label', { for: id, text: 'It repeats this entry' }), select, original,
        el('label', { for: nid2, text: 'Reason (required)' }), el('textarea', { id: nid2, name: 'note', maxLength: 500 })],
        // Fable R82 L4: no original chosen: the list is marked invalid and takes the focus
        validate: v => !candidates.some(c => c.submissionId === v.dup) ? (select.setAttribute('aria-invalid', 'true'), select.focus(), choose)
          : (v.note || '').trim() ? null : 'Give the reason.' });
    }
    if (!values) return;
    if (await groupFirst()) return;
    const shown = S.view, visit0 = S.visit;
    try {
      await call(`/api/register/submissions/${s.submissionId}/decision`, { method: 'POST', body: { version: s.currentVersion, decision, note: (values.note || '').trim() || null, duplicateOf: values.dup || null } });
      toast(decision === 'Approve' ? 'Approved and signed.' : decision === 'Return' ? (s.amendsSubmissionId ? 'Returned to the Quality Manager who raised it.' : 'Returned to the operator.') : 'Voided as duplicate.');
    } catch (e) { toast(e.code === 'decided_meanwhile' || e.code === 'already_decided' || e.code === 'stale_version' ? T('{0} The list is refreshed.', tr(e.message)) : e.message); }
    if (S.view === shown && S.visit === visit0) go(shown);   // R124: a form opened meanwhile (Amend) keeps its values
  }

  // Authorise each local reference against attendance returned by the handover
  // endpoint. Do not render raw storage or unrelated operators' draft contents.
  function setAsideList(h) {
    if (!isReviewer()) return null;
    const scopes = h.attendance.filter(a => a.stationCode && a.shopId===h.shopId &&
      a.productionDate===h.productionDate && a.shiftCode===h.shiftCode).map(a => {
      const own = Outbox.ownerKey(a.userId)+'.';
      const suffix = own+JSON.stringify({date:a.productionDate,shift:a.shiftCode,station:a.stationCode})+'.'+a.id;
      return {a, archive:'qr.quarantine.'+own, legacy:'qr.draft.'+suffix, current:'qr.recovery.'+suffix+'.'};
    });
    const rows=[];
    try {
      for (const key of Object.keys(localStorage)) {
        if (!key.startsWith('qr.quarantine.')) continue;
        const text=localStorage.getItem(key);
        let copy;
        try { copy=JSON.parse(text); } catch { continue; }
        if (typeof copy?.key!=='string') continue;
        const match=scopes.find(m=>key.startsWith(m.archive) &&
          (copy.legacy ? copy.key===m.legacy : copy.key.startsWith(m.current)));
        if (!match) continue;
        let details=el('span',{text:UNREADABLE});
        try {
          const row=readDraft(copy.text);
          details=el('span',{},raw([kindLabel(row.kind),savedDetails(row.kind,row.payload)].join(' · ')));
        } catch { /* A damaged draft still has a dated archive reference. */ }
        rows.push(el('li',{},el('div',{},raw([match.a.stationCode,personName(match.a.userId),
          timeOf(copy.at)?fmtTime(copy.at):'–',key.slice(match.archive.length,match.archive.length+8)].join(' · '))),details));
      }
    } catch { rows.push(el('li',{class:'note warn',text:'Set-aside drafts could not be checked on this tablet.'})); }
    return rows.length ? el('section',{class:'setAsideList'},el('h3',{text:'Drafts set aside on this tablet'}),
      el('p',{text:'Read only. Check the paper record with the operator. These copies are never sent.'}),
      el('ul',{class:'list'},rows)) : null;
  }
  async function renderQmHandover(body) {
    const q = S.q;
    const h = await call(`/api/register/shifts/handover?shopId=${q.shopId}&productionDate=${q.date}&shiftCode=${encodeURIComponent(q.shift)}`);
    const card = el('section', { class: 'card' }, el('h2', { text: 'Handover and shift close' }), handoverSummary(h, null));
    const aside=setAsideList(h);
    if (aside) card.append(aside);
    if (h.attendance.length) card.append(el('div', { class: 'scroll' }, el('table', {}, el('caption', { text: 'Who worked this shift' }),
      el('thead', {}, el('tr', {}, el('th', { text: 'Person' }), el('th', { text: 'Station' }), el('th', { text: 'Machines' }), el('th', { text: 'From' }), el('th', { text: 'To' }), el('th', { text: 'Handover' }))),
      el('tbody', {}, h.attendance.map(a => el('tr', {}, el('th', { scope: 'row', text: personName(a.userId) }), el('td', { text: a.stationCode || 'Quality Manager' }), el('td', { text: a.machineIds.map(machineName).join(', ') || (a.stationCode && !machinesAtStart() ? 'All machines in service at this station for the shift' : '–') }), el('td', { text: fmtTime(a.startedAt) }), el('td', { text: a.endedAt ? fmtTime(a.endedAt) : 'on shift' }),
        el('td', { text: !a.stationCode ? '–' : a.handoverAt ? (a.handoverBy === a.userId ? T('Handed over {0}', fmtTime(a.handoverAt)) : T('Confirmed by {0}: {1}', personName(a.handoverBy), a.handoverNote || '')) : 'Not handed over' })))))))
    labelScrolls(card);   // R61 (Astra R60 L1)
    // B3 (Astra H4): each operator hands over from their tablet; if one could not, the Quality Manager confirms it with a reason
    const pend = h.handovers || [];
    if (pend.length) card.append(el('div', { class: 'note warn' }, el('h3', { text: 'Handover not confirmed' }),
      el('p', { text: 'These operators have not closed their shift on their tablet, so an entry may still be waiting there. Check the tablet with them, then confirm.' }),
      el('ul', { class: 'list' }, pend.map(ph => el('li', { class: 'row between' },
        el('span', { text: T('{0} at {1} · since {2}', ph.name, ph.stationCode, fmtTime(ph.startedAt)) }),
        el('button', { type: 'button', class: 'btn', text: 'Confirm handover', onclick: async () => {
          const id = nid('hr');
          const v = await ask({ title: T('Confirm the handover of {0}?', idText(ph.name)), okText: 'Confirm handover',
            body: [el('p', { text: 'Confirm only after checking the tablet: an entry still on it may be refused once the shift is closed.' }), el('label', { for: id, text: 'How was it checked? (required)' }), el('textarea', { id, name: 'reason', maxLength: 400 })],
            validate: x => (x.reason || '').trim() ? null : 'Say how the handover was checked.' });
          if (!v) return;
          try { await call('/api/register/shifts/handover/confirm', { method: 'POST', body: { shopId: q.shopId, productionDate: q.date, shiftCode: q.shift, attendanceId: ph.attendanceId, reason: v.reason.trim() } }); toast('Handover confirmed.'); } catch (e) { toast(e.message); }
          if (S.view === 'handover') go('handover');   // R123: a late answer never leaves the screen the person moved to
        } }))))));
    if (h.status === 'Not worked') card.append(el('p', { class: 'note', text: T('Recorded as not worked: {0}', h.note || '–') }));
    const row = el('div', { class: 'row', style: 'margin-top:1rem' });
    const quiet = !h.attendance.length && !h.lastSync && !h.pending && !h.returned;
    if (h.status !== 'Closed' && h.status !== 'Not worked' && quiet) row.append(el('button', { type: 'button', class: 'btn', text: 'Record as not worked', onclick: oneTap(async () => {
      const id = nid('nw');
      const v = await ask({ title: 'Record this shift as not worked?', okText: 'Record as not worked', body: [el('p', { text: 'Only for a shift that did not run: nobody started it and it has no entries.' }), el('p', { class: 'note', text: 'Its makers cannot start this shift or book in it after that, until the plant QM reopens it.' }), el('label', { for: id, text: 'Why was it not worked? (required)' }), el('textarea', { id, name: 'note', maxLength: 400 })],
        validate: x => (x.note || '').trim() ? null : 'Say why the shift was not worked.' });
      if (!v) return;
      try { await call('/api/register/shifts/not-worked', { method: 'POST', body: { shopId: q.shopId, productionDate: q.date, shiftCode: q.shift, note: v.note.trim() } }); toast('Recorded as not worked.'); } catch (e) { toast(e.message); }
      if (S.view === 'handover') go('handover');
    }) }));
    if (h.status !== 'Closed' && h.status !== 'Not worked' && !quiet) row.append(el('button', { type: 'button', class: 'btn primary', text: 'Close shift', onclick: oneTap(async () => {
      try { const r = await call('/api/register/shifts/close', { method: 'POST', body: { shopId: q.shopId, productionDate: q.date, shiftCode: q.shift, app: APP_N } }); toast(r.status === 'Closed' ? 'Shift closed.' : T('Not closed: {0}. Clear the exceptions first.', tr(r.status))); } catch (e) { toast(e.message); }
      if (S.view === 'handover') go('handover');
    }) }));
    if ((h.status === 'Closed' || h.status === 'Not worked') && isPlantQm()) row.append(el('button', { type: 'button', class: 'btn danger', text: 'Reopen shift', onclick: oneTap(async () => {
      const id = nid('r');
      const v = await ask({ title: 'Reopen this closed shift?', okText: 'Reopen', okClass: 'danger', body: [el('label', { for: id, text: 'Reason (required)' }), el('textarea', { id, name: 'reason', maxLength: 500 })], validate: x => (x.reason || '').trim() ? null : 'Give the reason.' });
      if (!v) return;
      try { await call('/api/register/shifts/reopen', { method: 'POST', body: { shopId: q.shopId, productionDate: q.date, shiftCode: q.shift, reason: v.reason.trim() } }); toast('Shift reopened.'); } catch (e) { toast(e.message); }
      if (S.view === 'handover') go('handover');
    }) }));
    if (['QualityManager', 'PlantQualityManager'].includes(S.ctx.registerRole)) {
      const id = nid('alt'), loginId = nid('altLogin');
      const sel = el('select', { id }, (S.ctx.alternates || []).map(a => el('option', { value: a.id, text: a.displayName })));
      sel.append(el('option', { value: '', text: 'Other supervisor' }));
      const login = el('input', { id: loginId, type: 'text', autocomplete: 'off' });
      const loginLabel = el('label', { for: loginId, text: 'Supervisor username or employee ID' });
      const choose = () => { login.hidden = loginLabel.hidden = !!sel.value; };
      sel.addEventListener('change', choose); choose();
      row.append(el('label', { for: id, text: 'Hand this shift to', style: 'margin:0' }), sel, loginLabel, login, el('button', { type: 'button', class: 'btn', text: 'Hand over', onclick: oneTap(async () => {
        const alternate = sel.value ? { userId: Number(sel.value) } : { alternateLogin: login.value.trim() };
        if (!sel.value && !alternate.alternateLogin) { login.focus(); return; }
        const label = sel.value ? sel.selectedOptions[0].textContent : alternate.alternateLogin;
        try { await call('/api/register/shifts/cover', { method: 'POST', body: { shopId: q.shopId, productionDate: q.date, shiftCode: q.shift, ...alternate } }); toast(T('{0} now covers this shift.', label)); } catch (e) { toast(e.message); }
      }) }));
    }
    card.append(row);
    body.append(card);
  }

  /** R82 (Sonnet check J): the button is disabled while its request runs, so a double tap sends one request. */
  function oneTap(fn) {
    return async e => {
      const b = e.currentTarget; if (b.disabled) return; b.disabled = true;
      try { await fn(e); } finally { if (b.isConnected) { b.disabled = false; const a = document.activeElement; if (!a || a === document.body || a.closest('dialog:not([open])')) b.focus(); } }   // R82 (Fable check 3), R128 L21: right after a question closes, focus is still on its hidden control
    };
  }

  // ---------------------------------------------------------------- morning screen and period report
  // R53 (Fable UI/UX F34): the rate names in words beside their abbreviations
  const COUNTED_ANYWAY = 'Counts missing. The rejects are in the rates.';   // R128 (D8)
  const RATE_NAMES = { CR: 'casting rejection', MR: 'machining rejection', CRAM: 'casting defects found after casting' };
  // R128 (D2): the plant's 5% target is held against the plant's figure only. A reader of some shops sees their part, named as such.
  function rateKpis(rates, leftOut = true, scope = {}) {
    const part = scope.wholePlant === false, shops = (scope.shops || []).join(', ');
    // R129: these two are taken over the casting production, which a reader without a casting shop never gets: no count is missing
    const noCasting = r => scope.castingInScope === false && (r.name === 'Overall' || r.name === 'CR'), noMachining = r => scope.machiningInScope === false && r.name === 'MR';
    const notTheirs = r => r.production === null && r.name !== 'Overall' && !r.rejects && (noCasting(r) || noMachining(r));   // nor are there "0 rejects": they are not shown to them
    // R82 (Sonnet check L7): the left-out list is said once under the tiles, not on every tile
    const out = leftOut ? [...new Set(rates.flatMap(r => r.exclusions || []))] : [];
    const tiles = el('div', { class: 'kpis' }, rates.map(r => {
      const over = r.rate !== null && r.rate > 5;
      return el('div', { class: 'kpi' }, el('div', { class: 'w strong', text: RATE_NAMES[r.name] ? T('{0} · {1}', r.name, tr(RATE_NAMES[r.name])) : part && r.name === 'Overall' ? 'Overall, your shops only' : r.name }), el('div', { class: 'v', text: r.production ? fmtPct(r.rate) : '–' }),
        r.production ? null : el('span', { class: 'chip ' + (r.production === null ? 'missing' : 'submitted'), text: r.settingAboveCount ? 'Setting above count' : r.production === null ? (noCasting(r) ? 'Casting is not in your shops' : noMachining(r) ? 'Machining is not in your shops' : 'Count missing') : 'No production' }),
        notTheirs(r) ? null : el('div', { class: 'w', text: r.production ? `${fmtN(r.rejects)} ÷ ${fmtN(r.production)} = ${fmtPct(r.rate)}` : T('{0} rejects', fmtN(r.rejects)) }),
        el('div', { class: 'w', text: r.basis }),
        r.name === 'Overall' && part ? el('div', { class: 'w', text: T('Rejects booked in {0}. This is not the plant figure, so the 5% target does not apply.', shops) })
          : r.name === 'Overall' && r.rate !== null ? el('div', { class: 't ' + (over ? 'over' : 'under'), text: over ? 'Above the 5% target' : 'Within the 5% target' }) : null,
        null);
    }));
    return out.length ? el('div', {}, tiles, el('h3', { text: scope.rejectsCounted ? COUNTED_ANYWAY : 'Left out of the rates' }), el('ul', { class: 'hint' }, out.map(x => el('li', { text: x })))) : tiles;
  }

  async function renderMorning(body) {
    const q = S.q;
    const id = nid('m');
    const date = el('input', { id, type: 'date', value: q.morning, onchange: e => { if (e.target.value) { q.morning = e.target.value; go('morning'); } else e.target.value = q.morning; } });   // R82 (Sonnet check L9)
    // R82 (Sonnet check M5): the provisional note says "Refresh to read them again", so the screen has a Refresh
    body.append(el('section', { class: 'card' }, el('div', { class: 'filters' }, el('div', {}, el('label', { for: id, text: 'Day reviewed' }), date),
      el('div', {}, el('button', { type: 'button', class: 'btn', text: 'Refresh', onclick: () => go('morning') })))));
    const m = await call(`/api/register/reports/morning?date=${q.morning}`);
    const head = el('section', { class: 'card' }, el('h2', { text: T('Morning meeting · {0}', fmtDate(m.date)) }), el('p', { class: 'muted', text: T('Source: {0}', tr(m.source)) }));
    if (m.provisional) head.append(el('p', { class: 'note warn', text: m.provisionalNote || 'Some shifts are still open: these figures are provisional.' }));
    if (!m.rates.length) { head.append(el('p', { class: 'note', text: 'The register gives no figures for this day (before the cutover). Use the historical workbook for this period.' })); body.append(head); return; }
    body.append(head);
    const figs = managementFigures(m.figures);
    if (figs) body.append(figs);
    body.append(el('section', { class: 'card' }, el('h2', { text: '1. Rates, with the working' }), rateKpis(m.rates, true, m)));
    body.append(el('div', { class: 'grid2' },
      el('section', { class: 'card' }, el('h2', { text: '2. Open shifts' }), m.openShifts.length ? el('ul', {}, m.openShifts.map(s => el('li', { text: s }))) : el('p', { text: 'Every expected shift is closed or confirmed as not worked.' })),
      el('section', { class: 'card' }, el('h2', { text: '3. Top 3 defects' }), m.topDefects.length ? el('ol', {}, m.topDefects.map(t => el('li', { text: `${catLabel(t.defect)}: ${fmtN(t.qty)}` }))) : el('p', { text: 'No defects punched.' })),
      el('section', { class: 'card' }, el('h2', { text: '4. Waiting for a decision' }), el('p', { text: m.figures && m.figures.twoLevel ? (m.figures.awaitingAnotherHod ? T('{0} pending for verification · {1} awaiting approval · {2} awaiting another HOD · {3} returned for correction', fmtN(m.figures.awaitingVerification), fmtN(m.figures.awaitingApproval), fmtN(m.figures.awaitingAnotherHod), fmtN(m.returned))
          : T('{0} pending for verification · {1} awaiting approval · {2} returned for correction', fmtN(m.figures.awaitingVerification), fmtN(m.figures.awaitingApproval), fmtN(m.returned))) : T('{0} awaiting approval · {1} returned for correction', fmtN(m.awaitingApproval), fmtN(m.returned)) })),
      el('section', { class: 'card' }, el('h2', { text: '5. Leakage and rework' }),
        m.leakage.length ? el('div', { class: 'scroll' }, el('table', {}, el('caption', { text: 'Air leakage, by casting date (each wheel once)' }),
          el('thead', {}, el('tr', {}, el('th', { text: 'Cast on' }), el('th', { class: 'num', text: 'Wheels tested' }), el('th', { class: 'num', text: 'Failed' }), el('th', { class: 'num', text: 'Runs' }), el('th', { class: 'num', text: '% of tested' }))),
          el('tbody', {}, m.leakage.map(l => el('tr', {}, el('th', { scope: 'row', text: fmtDate(l.castingDate) }), el('td', { class: 'num', text: fmtN(l.wheelsTested) }), el('td', { class: 'num', text: fmtN(l.wheelsFailed) }), el('td', { class: 'num', text: fmtN(l.runs) }), el('td', { class: 'num', text: fmtPct(l.perWheelTested) }))))))
          : el('p', { text: 'No leak tests.' }),
        Object.keys(m.reworkOperations).length ? el('div', { class: 'scroll' }, el('table', {}, el('caption', { text: 'Rework, in operations' }),
          el('thead', {}, el('tr', {}, el('th', { scope: 'col', text: 'Rework operation' }), el('th', { scope: 'col', class: 'num', text: 'Operations' }))),
          el('tbody', {}, Object.entries(m.reworkOperations).map(([k, n]) => { const [st, ...op] = k.split(' '); return el('tr', {}, el('th', { scope: 'row', text: `${reworkStageLabel(st)} ${op.join(' ')}` }), el('td', { class: 'num', text: fmtN(n) })); }))))
          : el('p', { text: 'No rework.' }))));
  }

  async function renderPeriod(body) {
    const q = S.q;
    const f = (label, key) => { const id = nid('p'); return el('div', {}, el('label', { for: id, text: label }), el('input', { id, type: 'date', value: q[key], onchange: e => { if (e.target.value) { q[key] = e.target.value; go('period'); } else e.target.value = q[key]; } })); };
    body.append(el('section', { class: 'card' }, el('div', { class: 'filters' }, f('From', 'from'), f('To', 'to'),
      el('div', {}, el('button', { type: 'button', class: 'btn', text: 'Refresh', onclick: () => go('period') })))));   // R82 (Sonnet check M5)
    const r = await call(`/api/register/reports/period?from=${q.from}&to=${q.to}`);
    const head = el('section', { class: 'card' }, el('h2', { text: T('Period {0} – {1}', fmtDate(r.from), fmtDate(r.to)) }), el('p', { class: 'muted', text: T('Source: {0} · {1}', tr(r.source), tr(r.view)) }));
    body.append(head);
    if (r.wip?.length) {
      // R53 (Fable UI/UX F34): a missing or doubled count is a chip, like the other missing states
      const boundary = (n, value) => n > 1 ? el('span', { class: 'chip missing', text: 'Multiple counts' }) : value == null ? el('span', { class: 'chip missing', text: 'Count missing' }) : fmtN(value);
      const cols = ['Area', 'Opening count', 'Received', 'Returned to area', 'Issued', 'Expected closing', 'Physical closing', 'Physical minus expected'];
      body.append(el('section', { class: 'card' }, el('h2', { text: 'WIP reconciliation' }),
        el('p', { class: 'muted', text: 'Approved movements for the whole period. Opening and closing use the marked counts on the first and last production days.' }),
        el('div', { class: 'scroll' }, el('table', {}, el('thead', {}, el('tr', {}, cols.map((c, i) => el('th', { scope: 'col', class: i ? 'num' : null, text: c })))),
          el('tbody', {}, r.wip.map(row => {
            const f = row.figures;
            const values = [boundary(row.openingCounts, f.opening), fmtN(f.receipts), fmtN(f.returns), fmtN(f.issues),
              fmtN(row.expectedClosing), boundary(row.closingCounts, f.closing), (f.adjustment > 0 ? '+' : '') + fmtN(f.adjustment)];
            return el('tr', {}, el('th', { scope: 'row', text: stageLabel(f.location) }), values.map(v => v instanceof Node ? el('td', { class: 'num' }, v) : el('td', { class: 'num', text: v })));
          }))))));
    }
    if (!r.rates.length) { head.append(el('p', { class: 'note', text: 'The register gives no figures for this period (before the cutover).' })); return; }
    body.append(el('section', { class: 'card' }, el('h2', { text: 'Rates (Σ rejects ÷ Σ production)' }), rateKpis(r.rates, false, r)));
    // R59 revised: the plant's S1/S2 shifts; old A/B/C bookings by the agreed mapping, the rest in "Unresolved" (never split)
    try {
      const m = await call(`/api/register/reports/shift-map?from=${q.from}&to=${q.to}`);
      if (S.view === 'period' && m.byReported.length) body.append(el('section', { class: 'card' }, el('h2', { text: 'Shifts reported as S1 / S2' }),
        el('p', { class: 'muted', text: 'Approved figures. Old A/B/C bookings keep their shift; they are reported by the agreed mapping. A shift with no agreed mapping is shown as Unresolved, never split.' }),
        el('div', { class: 'scroll' }, el('table', {}, el('thead', {}, el('tr', {}, ['Reported shift', 'Wheels rejected', 'Rework operations', 'Bookings'].map((c, i) => el('th', { scope: 'col', class: i ? 'num' : null, text: c })))),
          el('tbody', {}, m.byReported.map(t => el('tr', {}, el('th', { scope: 'row', text: t.shift === 'Unresolved' ? tr('Unresolved') : t.shift }),
            el('td', { class: 'num', text: fmtN(t.wheels) }), el('td', { class: 'num', text: fmtN(t.operations) }), el('td', { class: 'num', text: fmtN(t.bookings) })))))),
        el('p', { class: 'note' + (m.balanced ? '' : ' bad'), text: m.balanced ? 'The reported totals equal the booked totals.' : 'The reported totals do not equal the booked totals: report this.' }),
        ...m.notes.map(n => el('p', { class: 'note warn', text: n }))));
    } catch { /* the period figures above stand on their own */ }
    if (r.excluded.length) body.append(el('section', { class: 'card' }, el('h2', { text: r.rejectsCounted ? COUNTED_ANYWAY : 'Left out of the rates' }), el('ul', {}, r.excluded.map(x => el('li', { text: x })))));
    if (r.dies.length) body.append(el('section', { class: 'card' }, el('h2', { text: 'Dies: casting-origin rejects against wheels cast' }),
      el('p', { class: 'muted', text: 'Warm-up, casting defects and CRAM count against the die. Machining rejects (MR) and setting do not. Under 2,000 wheels cast a rate is provisional.' }),
      el('div', { class: 'scroll' }, el('table', {}, el('thead', {}, el('tr', {}, el('th', { text: 'Die' }), el('th', { class: 'num', text: 'Wheels cast' }), el('th', { class: 'num', text: 'Rejects' }), el('th', { class: 'num', text: 'Rate' }), el('th', { text: 'Exposure' }))),
        el('tbody', {}, r.dies.map(d => el('tr', {}, el('th', { scope: 'row', text: d.die }), el('td', { class: 'num', text: fmtN(d.wheelsCast) }), el('td', { class: 'num', text: fmtN(d.castingOriginRejects) }), el('td', { class: 'num', text: fmtPct(d.rate) }),
          el('td', {}, el('span', { class: 'chip ' + (d.wheelsCast == null ? 'missing' : d.provisional ? 'saved' : 'ok'), text: d.wheelsCast == null ? (r.castingInScope === false ? 'Casting is not in your shops' : 'Count missing') : !d.wheelsCast ? 'No wheels cast' : d.provisional ? 'Provisional (under 2,000)' : 'Enough exposure' })))))))));
  }

  // ---------------------------------------------------------------- B3: the plant's DPR sheets beside the register
  // The sheets stay in use. Quality Managers reconcile the plant's DPR workbook with the register (day by day, model by model,
  // defect by defect, rework); every run is kept. The plant QM and Management download the register month as a DPR workbook
  // for the morning dashboard's "Upload sheets".
  const RECON_STATUS = { Agree: ['ok', 'Agrees'], Differs: ['returned', 'Differs'], 'Register only': ['saved', 'Register only'], 'Sheet only': ['saved', 'Sheet only'] };
  const LEVELS = { Day: 'Day total', Model: 'Model', Defect: 'Defect (month)', Rework: 'Rework' };
  const raw = x => { const n = document.createTextNode(String(x)); n.asWritten = true; return n; };   // names and file names as written (never translated, never put in Title Case)
  function reconVerdict(n) {
    const bad = n.differs + n.registerOnly + n.sheetOnly, compared = n.agree + bad;
    if (!compared) return tr('No figures to compare: neither the register nor the sheets record a figure on the dates compared.');
    return bad ? T('{0} of {1} figures do not agree.', fmtN(bad), fmtN(compared)) : T('The register and the sheets agree on all {0} figures compared.', fmtN(compared));
  }
  function reconCounts(n) {
    return el('div', { class: 'kpis' }, [['Agree', n.agree, 'ok'], ['Differ', n.differs, n.differs ? 'returned' : 'ok'], ['Register only', n.registerOnly, n.registerOnly ? 'saved' : 'ok'], ['Sheet only', n.sheetOnly, n.sheetOnly ? 'saved' : 'ok']]
      .map(([w, v, c]) => el('div', { class: 'kpi' }, el('div', { class: 'w', text: w }), el('div', { class: 'v', text: fmtN(v) }), el('span', { class: 'chip ' + c, text: v ? (c === 'ok' ? 'Agrees' : 'Check') : 'None' }))));
  }
  /** B4 (Astra H1, H2): the decision first (interim or complete, agrees or not), then the failed workbook checks, every date of
   *  the month and what was done with it, the figures that do not agree, and the notes. Used for a new run and a reopened one. */
  const COVERAGE = { Compared: ['ok', 'Compared'], 'Register only': ['returned', 'Register only'], 'Sheet only': ['returned', 'Sheet only'], 'No entries on either side': ['ok', 'No entries on either side'],
    'Open in the register': ['saved', 'Open in the register'], 'Before cutover': ['saved', 'Before cutover'], 'Not reached yet': ['saved', 'Not reached yet'], 'Not selected': ['saved', 'Not selected'] };
  // R128 (M3): what the workbook itself allows to be said; the figures can agree while a formula, an Excel error or a percentage is still open
  const OUTCOMES = {
    calculated: ['ok', 'Calculation reconciled', 'The saved figures agree, and every formula behind them was worked out again and gives its saved result.'],
    saved: ['ok', 'Saved values reconciled', 'The saved figures agree. The sheets hold typed values and no formulas, so there was no formula to check.'],
    formulas_open: ['saved', 'Formula verification incomplete', 'The saved figures agree, but not every formula could be worked out again. Those results were read as saved, not confirmed.'],
    errors: ['returned', 'Workbook contains errors', 'The workbook has failed checks or Excel errors. Correct them and compare again.'],
    review: ['returned', 'Workbook requires review', 'The workbook has points that a person must look at before its figures are used.'],
    differs: ['returned', 'Figures differ from the register', 'The workbook is consistent in itself, but figures differ from the register.'],
    nothing: ['saved', 'Nothing compared', 'No figure was compared.'],
  };
  const DPR_LAYOUTS = { earlier: 'Earlier plant layout', 'stage-wise-1': 'New plant layout (stage-wise)' };
  function reconOutcome(sm) {
    const o = OUTCOMES[sm.outcome]; if (!o) return el('p', { class: 'note warn', role: 'note', text: 'This run was made before formulas and percentages were checked. Compare the workbook again.' });
    const ch = sm.checks || {}, open = ch.open || [], layout = DPR_LAYOUTS[sm.layout];
    return el('div', {},
      el('p', { class: 'note ' + (o[0] === 'ok' ? '' : 'warn'), role: 'status' }, el('strong', { text: o[1] }), ' ', tr(o[2])),
      el('p', { class: 'muted', text: (layout ? T('Layout: {0}.', tr(layout)) + ' ' : '') + (ch.formulas ? T('Formulas behind the figures: {0}; worked out again with the same result: {1}.', fmtN(ch.formulas), fmtN(ch.verified)) : tr('No formulas behind the figures.')) }),
      open.length ? el('div', { class: 'scroll' }, el('table', {}, el('caption', { text: 'Points of the workbook that are open' }),
        el('thead', {}, el('tr', {}, el('th', { text: 'Cell or sheet' }), el('th', { text: 'Check' }), el('th', { text: 'What' }), el('th', { class: 'num', text: 'In the sheet' }), el('th', { class: 'num', text: 'Expected' }))),
        el('tbody', {}, open.map(c => el('tr', {}, el('th', { scope: 'row', lang: 'en', class: 'file' }, raw(c.where)), el('td', {}, el('span', { class: 'chip ' + (c.kind === 'Not verified' ? 'saved' : 'returned'), text: c.kind })),
          el('td', { lang: 'en' }, raw(c.what)), el('td', { class: 'num', lang: 'en' }, raw(c.recorded ?? '–')), el('td', { class: 'num', lang: 'en' }, raw(c.expected ?? '–'))))))) : null);
  }
  function reconSummaryView(sm) {
    const n = { agree: sm.agree, differs: sm.differ, registerOnly: sm.registerOnly, sheetOnly: sm.sheetOnly };
    const controls = sm.controls || [], coverage = sm.coverage || [];
    const notFinal = coverage.filter(c => c.registerState === 'Open in the register' || c.registerState === 'Not reached yet');
    // B5 (Astra H5): a month that starts before the register's cutover is never "complete": the covered period is reconciled and
    // the dates the workbook alone holds are named.
    // B6 (Astra M3): dates before cutover (the workbook alone holds them) and dates not selected for this run are named apart
    const beforeCut = coverage.filter(c => c.registerState === 'Before cutover' && c.coverage !== 'Not selected');
    const notSel = coverage.filter(c => c.coverage === 'Not selected');
    const listed = xs => xs.slice(0, 8).map(c => fmtShort(c.date)).join(', ') + (xs.length > 8 ? ' …' : '');
    const wbNote = beforeCut.length || notSel.length ? el('div', {},
      beforeCut.length ? el('p', { class: 'note warn', role: 'note', text: T(beforeCut.length === 1 ? 'Before the register\'s cutover, workbook only, not compared: {0} (1 date).' : 'Before the register\'s cutover, workbook only, not compared: {0} ({1} dates).', listed(beforeCut), fmtN(beforeCut.length)) }) : null,
      notSel.length ? el('p', { class: 'note warn', role: 'note', text: T(notSel.length === 1 ? 'Not selected for this run, not compared: {0} (1 date).' : 'Not selected for this run, not compared: {0} ({1} dates).', listed(notSel), fmtN(notSel.length)) }) : null) : null;
    const covered = coverage.length - beforeCut.length - notSel.length;
    const selected = sm.coveredKind === 'Selected';
    // B7 (Astra M4): final dates with no figure on either side and no failed check: "no figures to compare", neither agree nor not
    const none = !sm.allAgree && !controls.length && !(n.agree + n.differs + n.registerOnly + n.sheetOnly);
    const oc = (agree, empty, differ) => sm.allAgree ? agree : none ? empty : differ;
    const openPoints = sm.allAgree && !sm.legacy && !!sm.outcome && !sm.clean;   // R129: a run stored before R128 says nothing about its workbook
      // R128: the figures agree, the workbook is not clear: said in the same line
    const status = sm.legacy ? null : !sm.monthComplete && sm.periodComplete
      ? el('p', { class: 'note warn', role: 'status' }, el('strong', { text: selected
          ? T(covered === 1 ? oc('1 selected date reconciled ({1}): the register and the sheets agree.', '1 selected date reconciled ({1}): no figures to compare.', '1 selected date reconciled ({1}): they do not agree.')
              : oc('{0} selected dates reconciled ({1}): the register and the sheets agree.', '{0} selected dates reconciled ({1}): no figures to compare.', '{0} selected dates reconciled ({1}): they do not agree.'), fmtN(covered), sm.coveredPeriod || '')
          : T(oc('Register-covered period reconciled ({0}): the register and the sheets agree.', 'Register-covered period reconciled ({0}): no figures to compare.', 'Register-covered period reconciled ({0}): they do not agree.'), sm.coveredPeriod || '') }),
        ' ', openPoints ? tr('The workbook itself is not clear: see its result above.') + ' ' : '', tr(selected ? 'The month is not complete: only the selected dates were compared.' : 'The month is not complete: the register does not cover every date.'))
      : !sm.monthComplete
      ? el('p', { class: 'note warn', role: 'status' }, el('strong', { text: 'Interim result: monthly reconciliation incomplete. ' }), T(notFinal.length === 1 ? '{0} date is not final in the register: {1}.' : '{0} dates are not final in the register: {1}.', fmtN(notFinal.length), notFinal.slice(0, 8).map(c => fmtShort(c.date)).join(', ') + (notFinal.length > 8 ? ' …' : '')))
      : el('p', { class: 'note ' + (sm.allAgree && !openPoints ? '' : 'warn'), role: 'status' }, el('strong', { text: oc('Monthly reconciliation complete: the register and the sheets agree.', 'Monthly reconciliation complete: no figures to compare.', 'Monthly reconciliation complete: they do not agree.') }),
        openPoints ? ' ' + tr('The workbook itself is not clear: see its result above.') : '');
    const verdict = controls.length
      ? T(controls.length === 1 ? '{0} workbook check failed or could not be read: the sheets get no all-clear.' : '{0} workbook checks failed or could not be read: the sheets get no all-clear.', fmtN(controls.length)) + ' ' + reconVerdict(n)
      : reconVerdict(n);
    const counts = {}; coverage.forEach(c => { counts[c.coverage] = (counts[c.coverage] || 0) + 1; });
    return el('div', {},
      sm.legacy ? null : reconOutcome(sm), status, wbNote,
      el('p', { class: 'note ' + (sm.allAgree && !openPoints ? '' : 'warn'), text: verdict }),
      reconCounts(n),
      controls.length ? el('div', { class: 'scroll' }, el('table', {}, el('caption', { text: 'Workbook checks that failed' }),
        el('thead', {}, el('tr', {}, el('th', { text: 'Cell or sheet' }), el('th', { text: 'Check' }), el('th', { text: 'What' }), el('th', { class: 'num', text: 'In the sheet' }), el('th', { class: 'num', text: 'Expected' }))),
        el('tbody', {}, controls.slice(0, 300).map(c => el('tr', {}, el('th', { scope: 'row', lang: 'en', class: 'file' }, raw(c.where)), el('td', {}, el('span', { class: 'chip returned', text: c.kind })),
          el('td', { lang: 'en' }, raw(c.what)), el('td', { class: 'num', lang: 'en' }, raw(c.recorded ?? '–')), el('td', { class: 'num', lang: 'en' }, raw(c.expected ?? '–'))))))) : null,
      coverage.length ? el('details', {}, el('summary', { text: T('Every date of the month: {0}', Object.entries(counts).map(([k, v]) => `${tr((COVERAGE[k] || [0, k])[1])} ${fmtN(v)}`).join(' · ')) }),
        el('div', { class: 'scroll' }, el('table', {}, el('thead', {}, el('tr', {}, el('th', { text: 'Date' }), el('th', { text: 'Coverage' }), el('th', { text: 'In the register' }), el('th', { text: 'In the workbook' }))),
          el('tbody', {}, coverage.map(c => { const [cls, w] = COVERAGE[c.coverage] || ['saved', c.coverage];
            return el('tr', {}, el('th', { scope: 'row', class: 'nowrap', text: fmtDate(c.date) }), el('td', {}, el('span', { class: 'chip ' + cls, text: w })),
              el('td', { text: c.registerState }, c.detail ? el('span', { class: 'muted', lang: 'en' }, ' · ', raw(c.detail)) : null), el('td', { text: c.onSheet ? 'Yes' : 'No' })); }))))) : null,
      sm.daysWithDifferences && sm.daysWithDifferences.length ? el('p', { text: T('Days with differences: {0}', sm.daysWithDifferences.map(fmtDate).join(', ')) }) : null,
      reconLines(sm.lines || [], 'Figures that do not agree'),
      (sm.notes || []).length ? el('details', {}, el('summary', { text: T('Notes ({0})', fmtN(sm.notes.length)) }), el('ul', {}, sm.notes.map(x => el('li', { lang: 'en', class: 'wrap' }, raw(x))))) : null);
  }
  function reconLines(lines, caption) {
    const shown = lines.filter(l => l.status !== 'Agree');
    if (!shown.length) return el('p', { class: 'note', text: 'Every figure compared agrees.' });
    const top = shown.slice(0, 300);
    return el('div', { class: 'scroll' }, el('table', {}, el('caption', { text: caption }),
      el('thead', {}, el('tr', {}, el('th', { text: 'Day' }), el('th', { text: 'Level' }), el('th', { text: 'Figure' }), el('th', { class: 'num', text: 'Register' }), el('th', { class: 'num', text: 'Sheet' }), el('th', { text: 'Status' }))),
      el('tbody', {}, top.map(l => { const [c, w] = RECON_STATUS[l.status] || ['saved', l.status];
        return el('tr', {}, el('th', { scope: 'row', text: l.date ? fmtDate(l.date) : 'Month' }), el('td', { text: LEVELS[l.level] || l.level }), el('td', { lang: 'en' }, raw(l.figure)),
          el('td', { class: 'num', text: fmtN(l.register) }), el('td', { class: 'num', text: fmtN(l.sheet) }), el('td', {}, el('span', { class: 'chip ' + c, text: w }))); }))),
      shown.length > top.length ? el('p', { class: 'muted', text: T('Showing {0} of {1} figures that do not agree.', fmtN(top.length), fmtN(shown.length)) }) : null);
  }
  /** B4 (Astra H7): a request bound to the person who started it. It is cancelled when that person signs out or the session
   *  ends (resetPersonState aborts it); its answer, a late 401 included, is ignored once someone else is on the tablet. Throws
   *  {stale: true} in that case, which callers drop without a word. */
  class Stale extends Error { constructor() { super(''); this.stale = true; } }
  async function sessionFetch(path, init = {}) {
    const sess = S.session; if (!sess) throw new Stale();
    const ctrl = new AbortController(); S.aborts.add(ctrl);
    const mine = () => S.session === sess && !ctrl.signal.aborted;
    try {
      let r;
      try { r = await fetch(path, { ...init, headers: { ...(init.headers || {}), Authorization: 'Bearer ' + sess.token }, cache: 'no-store', signal: ctrl.signal }); }
      catch { if (!mine()) throw new Stale(); setNet(false); throw new Error('The server cannot be reached. Check the network.'); }
      if (!mine()) throw new Stale();
      if (r.status === 401) { sessionExpired(); throw new Stale(); }
      let blob = null, body = null;
      if (r.ok && init.asBlob) { try { blob = await r.blob(); } catch { if (!mine()) throw new Stale(); throw new Error('The download was interrupted. Try again.'); } }
      else { const text = await r.text().catch(() => ''); try { body = text ? JSON.parse(text) : null; } catch { body = text; } }
      if (!mine()) throw new Stale();   // checked again after the body arrived: nothing of this answer reaches the next person
      return { r, blob, body, mine };
    } finally { S.aborts.delete(ctrl); }
  }
  async function sessionCall(path) {
    const { r, body } = await sessionFetch(path, { headers: { Accept: 'application/json' } });
    if (!r.ok) throw new Error(problem({ status: r.status, body }));
    return body;
  }
  async function download(path, fallbackName) {
    const { r, blob, body, mine } = await sessionFetch(path, { asBlob: true });
    if (!r.ok) throw new Error(problem({ status: r.status, body }));
    const cd = r.headers.get('Content-Disposition') || '';
    const name = (cd.match(/filename\*=UTF-8''([^;]+)/i) || [])[1] || (cd.match(/filename="?([^";]+)"?/i) || [])[1] || fallbackName;
    if (!mine()) throw new Stale();   // the link is made only for the person who asked for the file
    const a = el('a', { href: URL.createObjectURL(blob), download: decodeURIComponent(name) }); document.body.append(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(a.href), 30000);
    const num = h => Number(r.headers.get(h) || 0) || 0;
    return { name: decodeURIComponent(name), days: (r.headers.get('X-Register-Days') || '').split(',').filter(Boolean), rcm: num('X-Register-Rcm-Welding'), leftOut: num('X-Register-Left-Out'), dashboard: r.headers.get('X-Register-Dashboard') !== 'does-not-read' };
  }
  const BOOKING_ID = /[0-9a-f]{8}-[0-9a-f]{4}-/i, PLANT_DAY = /^\d{4}-\d\d(-\d\d)?( |$)[ \d:/S+]*$/;   // R128: neither is broken over two lines in print
  const managementWarnings = new Set(['Review','Conflicting counts','Review required','Incomplete','Above target',
    'Check deductions','Mixed basis','Rejects at zero','Missing production','Review age','Mapping pending',
    'Basis pending','Includes zero','Zero production','No count on some days','Rejects above casting']);
  // R128 (W10 C): the screen opens the report without its long booking lists. The first list that is opened, or the complete print, reads the whole
  // report once. If a booking changed in between, the new report replaces the old one: a list never stands beside figures of another moment.
  function managementPanel(report, readAll, note) {
    const panel = el('section', { class: 'mgPanel', tabIndex: -1 });
    const omitted = () => report.tables.flatMap(t => t.breakdown || []).filter(t => t.omittedRows);
    const say = el('p', { class: 'mgSay', role: 'status', text: note || '' });
    let reading = null;
    const complete = () => reading ||= (async () => {
      try {
        const all = await readAll();
        if (all.stamp !== report.stamp || all.baselineUtc !== report.baselineUtc) {
          if (panel.isConnected) { const fresh = managementPanel(all, readAll, 'Bookings changed after this report was opened. The report was read again: open the list or print once more.'); panel.replaceWith(fresh); fresh.focus(); }
          return false;
        }
        const lists = new Map(all.tables.flatMap(t => (t.breakdown || []).map(b => [t.name + '\n' + b.name, b.rows])));
        for (const t of report.tables) for (const b of t.breakdown || []) if (b.omittedRows) { b.rows = lists.get(t.name + '\n' + b.name); delete b.omittedRows; }
        say.textContent = '';   // R129: what it asked for is done
        return true;
      } catch (e) { reading = null; if (!e.stale) { say.textContent = e.message; toast(e.message); } return false; }
    })();
    const ist = utc => {
      const parsed = timeOf(String(utc).replace(' ', 'T'));
      return parsed ? new Date(parsed.ms + 330 * 60000).toISOString().slice(0,16).replace('T',' ') + ' IST' : utc;
    };
    const later = [];
    // R127: the summary for the Plant Head. Booking lists stay in the complete print and in Excel, and the page says so.
    const SUMMARY = ['Executive summary', 'Stage-wise calculation', 'Die-wise rejection', 'Stage performance', 'Defect Pareto', 'Plant Head review', 'Period trends', 'Open review'];
    let printWaits = false;   // R128: a second press while the lists are read prints nothing more
    const printed = async short => {
      if (!short && omitted().length) {
        if (printWaits) return; printWaits = true;
        try { if (!await complete()) return; } finally { printWaits = false; }
      }
      if (!short) later.splice(0).forEach(b => { if (b.isConnected) b.click(); });
      const clone = panel.cloneNode(true);
      if (short) {
        clone.querySelectorAll('details').forEach(n => { if (!SUMMARY.includes(n.dataset.section)) n.remove(); });
        clone.querySelectorAll('[data-list]').forEach(n => n.replaceWith(el('p', { text: T('{0} rows. See the Excel report.', n.dataset.list) })));
      }
      clone.querySelectorAll('[hidden]').forEach(n=>n.hidden=false);
      clone.querySelectorAll('.mgDrill').forEach(n=>n.replaceWith(raw(n.textContent)));
      clone.querySelectorAll('.mgNav,.mgCompare,.mgSay,.scroll-hint').forEach(n=>n.remove());
      clone.querySelectorAll('details').forEach(d => { d.open = true; });
      clone.querySelectorAll('details').forEach(d => {
        const heading = d.querySelector(':scope > summary');
        if (!heading || heading.nextElementSibling?.tagName !== 'P') return;
        heading.classList.add('mgLead');
        const note = heading.nextElementSibling;
        const span = document.createElement('span');
        span.className = 'mgPrintNote'; span.textContent = note.textContent;
        heading.append(span); note.remove();
      });
      // Keep the heading and first short table together even when a long breakdown follows.
      clone.querySelectorAll('details > summary').forEach(heading => {
        const first = heading.nextElementSibling;
        if (!first?.classList.contains('mgShort')) return;
        const head = first.querySelector('thead');
        if (!head?.rows[0]) return;
        const title = document.createElement('th');
        title.colSpan = head.rows[0].cells.length;
        title.style.cssText = 'font-size:11pt;white-space:normal;text-align:left;background:white;color:#173654';
        title.append(...heading.childNodes);
        heading.style.display = 'none';
        head.insertRow(0).append(title);
      });
      clone.classList.add('mgPrint');
      document.body.append(clone);
      try { window.print(); } finally { clone.remove(); }
    };
    const print = el('button', { type: 'button', class: 'btn', text: 'Print or save PDF', onclick: () => printed(false) });
    const printShort = report.confirmedRules === true && el('button', { type: 'button', class: 'btn', text: 'Print summary', onclick: () => printed(true) });
    panel.append(el('header', { class:'mgBanner' }, el('p',{class:'mgType',text:report.synthetic ? 'Synthetic review' : 'Management report'}), el('h2', { text: 'Rejection management report' }),
      el('p', { class: 'mgMeta' }, raw([report.day || report.month, report.shift, ist(report.generatedUtc)].join(' · '))), say));
    const total = report.tables[0].rows[0];
    const scoped131=S.ctx?.registerRole==='QualityManager' && S.ctx.shopManagementReport===true;
    if(scoped131)panel.append(el('p',{class:'note warn',text:'Assigned shops only. This is not the consolidated plant report.'}));
    const formatted = (c, v) => v == null ? '—' : c.endsWith('%') && Number.isFinite(v) ? v.toFixed(2) + '%' : String(v);
    // R127: the official plant figures first, each from its own row of the stage-wise calculation
    const stageWise = report.tables.find(t => t.name === 'Stage-wise calculation');
    if (stageWise?.rows.length) {
      const at = name => stageWise.rows.find(r => r[1] === name) || [];
      const tiles = [['Casting production', at('Casting production')[2], at('Casting production')[6]],
        ...['Consolidated CR', 'Actual MR', 'Overall CRAM', 'Plant rejection'].map(n => [n + ' %', at(n)[4], at(n)[6]])];
      panel.append(el('div', { class: 'mgStats mgPlant', role: 'group', 'aria-label': scoped131?tr('Assigned shops'):tr('Official plant figures') }, tiles.map(([name, value, state]) =>
        el('div', {}, el('span', { text: name }), el('strong', {}, raw(formatted(name, value))), state && state !== 'Recorded' ? el('small', { class: 'mgWarning', text: state }) : null))));
      panel.append(el('h3', { text: 'Machine Shop' }));
    }
    if (total) panel.append(el('div', { class: 'mgStats' }, report.tables[0].columns.slice(1).map((c,i) =>
      el('div', {}, el('span', { text: c }), el('strong', {}, raw(c === 'Coverage' ? tr(formatted(c,total[i+1])) : formatted(c,total[i+1])))))));
    else panel.append(el('p', { class: 'note', text: 'No approved production or MR figures in this selection.' }));
    panel.append(el('p', { text: report.confirmedRules === true ? 'New machining counts include setting. Setting is deducted once.' : 'Approved figures only. Use the first rate for gross production and the second for net production. A dash means a count or rate is unavailable.' }),
      el('p', { class: 'mgMeta' }, raw(tr('Comparison baseline') + ' · ' + ist(report.baselineUtc))), print, ...(printShort ? [printShort] : []));
    // These controls navigate an approved snapshot. Do not recompute rates from a filtered subset.
    const views = [
      ['Plant Head', 'Executive summary', 'Stage-wise calculation', 'Plant Head review', 'Period trends', 'Month-end adjustments', 'DPR reconciliation'],
      ['Quality review', 'Stage-wise calculation', 'Die-wise rejection', 'Stage performance', 'Top five MR defects', 'Defect Pareto', 'Machine defect heatmap',
        'Machine and cavity', 'Customer and model', 'Recurring MR defects'],
      ['Shift review', 'Shift comparison', 'Daily reconciliation', 'Open review', 'HOLD and ageing', 'Recorded rework decisions']
    ];
    if (report.confirmedRules) panel.append(el('p',{class:'note warn',text:'Machine Shop totals. Stage tables cover all stages. Check flagged rates before use. Matched means internal arithmetic only.'}));
    const dailyTrend = report.tables.find(t=>t.name==='Daily reconciliation');
    if (dailyTrend?.rows.length) {
      const scale = Math.max(1,...dailyTrend.rows.map(r=>r[3]));
      const plot=el('div',{class:'mgTrend',role:'group','aria-label':'Daily MR quantities'});
      for (const row of dailyTrend.rows) {
        const bar=el('meter',{min:0,max:scale,value:row[3],'aria-label':row[0]});
        plot.append(el('div',{},raw(row[0].slice(-2)),bar,el('strong',{},raw(row[3]))));
      }
      panel.append(el('h3',{class:'mgTrendHead',text:'Daily MR quantities'}),plot);
    }
    const sections = new Map();
    const controls = el('div', {class:'mgNav'});
    const status = el('div', {role:'status',class:'mgMeta'});
    const search = el('input', {type:'search',placeholder:'Find a section', 'aria-label':'Find a section'});
    const reset = el('button', {type:'button', class:'btn', text:'Show all sections'});
    const groups = views.map(([name,...names]) => {
      const b = el('button', {type:'button',class:'btn',text:name,'aria-pressed':'false'});
      b.onclick = () => {
        b.setAttribute('aria-pressed', b.getAttribute('aria-pressed')==='true'?'false':'true');
        apply();
      };
      return {b,names};
    });
    const back = el('button',{type:'button',class:'btn',text:'Back to report',hidden:true});
    let restore;
    function apply() {
      const selected = groups.filter(g => g.b.getAttribute('aria-pressed')==='true');
      const term = search.value.trim().toLowerCase();
      let count=0;
      for (const [name,node] of sections) {
        node.hidden = (selected.length && !selected.some(g=>g.names.includes(name))) ||
          ![name,tr(name)].some(s=>s.toLowerCase().includes(term));
        if (!node.hidden) count++;
      }
      status.textContent = count ? tr('Visible sections')+' · '+count+' / '+sections.size : tr('No matching entries.');
    }
    search.oninput=apply;
    reset.onclick=()=>{
      groups.forEach(g=>g.b.setAttribute('aria-pressed','false'));
      search.value='';
      apply();
    };
    controls.append(...groups.map(g=>g.b),search,reset,status,
      el('small',{text:'Filters change the sections shown. Totals, Excel and printing cover the full selection.'}));
    panel.append(controls,back);
    // Reconcile the Pareto number with both independent groupings. Missing
    // counts must never be treated as zero or silently added across tables.
    function drill(button,defect,expected) {
      const heat=report.tables.find(t=>t.name==='Machine defect heatmap');
      const detail=heat?.breakdown?.find(t=>t.name==='MR detail');
      function sum(rows,code,qty,machine,column) {
        const found=rows?.filter(r=>r[code]===defect && (!machine || r[column]===machine));
        return found?.length && found.every(r=>Number.isSafeInteger(r[qty]) && r[qty]>=0)
          ? found.reduce((n,r)=>n+r[qty],0):null;
      }
      const machineList=[...new Set((heat?.rows||[]).filter(r=>r[1]===defect).map(r=>r[0]))];
      const pick=el('select',{'aria-label':'Filter by machine'},el('option',{value:'',text:'All machines'}),
        machineList.map(code=>el('option',{value:code},raw(code))));
      const message=el('p',{role:'status'});
      const compare=el('div',{class:'mgCompare'},el('strong',{},raw(defect)),pick,message);

      const target=sections.get('Machine defect heatmap');
      const rows=target.querySelectorAll('tbody tr[data-defect]');
      const reconcile=()=>{
        const machine=pick.value;
        const a=sum(heat?.rows,1,2,machine,0),b=sum(detail?.rows,4,5,machine,2);
        const full=sum(heat?.rows,1,2),grouped=sum(detail?.rows,4,5);
        const consistent=Number.isSafeInteger(expected) && expected===full && full===grouped &&
          machineList.every(m=>sum(heat.rows,1,2,m,0)===sum(detail?.rows,4,5,m,2));
        message.className=consistent?'note ok':'note warn';
        message.textContent=T('Pareto total {0} · Selected machines {1} · Matching detail {2}',expected??'–',a??'–',b??'–')+
          ' · '+tr(consistent?'Counts agree':'Check counts before reporting');
        rows.forEach(row=>row.hidden=row.dataset.defect!==defect || (!!machine && row.dataset.machine!==machine));
      };
      pick.onchange=reconcile;
      back.after(compare);
      const saved=Array.from(sections.values(),node=>[node,node.hidden,node.open]);
      restore=()=>{
        saved.forEach(([node,hidden,open])=>{node.hidden=hidden;node.open=open;});
        rows.forEach(row=>row.hidden=false);
        target.querySelectorAll('[data-matrix]').forEach(node=>node.hidden=false);
        compare.remove();
        controls.hidden=false;
        back.hidden=true;
        button.focus();
        button.scrollIntoView({block:'center'});
      };
      for (const node of sections.values()) node.hidden=node!==target;
      target.open=true;
      reconcile();
      target.querySelectorAll('[data-matrix]').forEach(node=>node.hidden=true);
      controls.hidden=true;
      back.hidden=false;
      back.focus();
      back.scrollIntoView({block:'start'});
    }
    back.onclick=()=>restore();
    const notes = {
      'Stage-wise calculation':'Official figures for the selected shifts, open days included. Casting rates use casting production. Machining and CRAM rates use production without setting. Percentages are never added.',
      'Die-wise rejection':'Casting-related rejection by model and cavity, over casting production. Machining MR is not included. Post Operations, PT and FI placement and the period basis await plant confirmation.',
      'Period trends':'Rates use recorded production days. Check coverage before comparing periods. The April year start is provisional.',
      'Stage performance':'Compare stages separately. Only casting has production by cavity. MC shows MR only.',
      'Machine defect heatmap':'Darker cells show more MR rejects. Rates use production on that machine.',
      'HOLD and ageing':'Machine Shop holds raised in this period. Hours stop when the HOLD closes.',
      'DPR reconciliation':'Preview for the selected shifts, including open days. Compare with the signed DPR separately.',
      'Defect Pareto':'Select a defect to see its machines and bookings. The priority group includes the defect that reaches 80%.',
      'Machine and cavity': 'Do not add groups together. Each group shows the same wheels. Cavity rates require casting production.',
      'Recurring MR defects': 'Repeated bookings on one machine do not prove the same wheel failed twice.',
      'Plant Head review': 'Blank production means missing or incomplete counts. Changes include late approvals, amendments and reversals. Check the signed DPR.',
      'Recorded rework decisions': 'Pass % covers recorded decisions, including earlier versions. Closed rework totals stay fixed. Check opening quantities physically.',
      'Open review': 'These bookings are outside the approved totals.',
      'Daily reconciliation': 'The calendar shows every day. A dash means no figure is available. Check missing counts by day, shift and model.'
    };
    const order = ['Executive summary','Stage-wise calculation','Die-wise rejection','Stage performance','Defect Pareto','Machine defect heatmap'];
    const priority = t=>order.includes(t.name)?order.indexOf(t.name):order.length;
    for (const t of [...report.tables].sort((a,b)=>priority(a)-priority(b))) {
      const detail = el('details', { open: t.name==='Executive summary', 'data-section': t.name },
        el('summary', { text: t.name }));
      if (report.confirmedRules && t.name==='Open review') detail.append(el('p',{text:'Machine Shop queue. Pending counts by station cover all stages. Received after shift close covers every shop. Adjustments are a subset.'}));
      if (notes[t.name]) detail.append(el('p', { text: notes[t.name] }));
      function renderTable(t, extra) {
        const matrix=t.name==='MR wheels by machine';
        if (extra) detail.append(el('h3',{text:t.name,'data-matrix':matrix}));
        const size = t.omittedRows ?? t.rows.length;
        // R127: thousands of booking rows are drawn only when asked for, and always for the complete print
        if (extra && size > 300 && t.name !== 'MR detail') {
          const open = el('button', { type:'button', class:'btn mgRows', text: T('Show {0} rows', fmtN(size)) }), place = el('div', { 'data-list': fmtN(size) }, open);
          open.onclick = () => { if (t.omittedRows) { open.disabled = true; complete().then(ok => ok ? place.replaceWith(tableOf(t, extra)) : open.disabled = false); } else { say.textContent = ''; place.replaceWith(tableOf(t, extra)); } };
          detail.append(place); later.push(open);
        } else if (!size) { detail.append(el('p', { text: 'No matching entries.' })); }
        else detail.append(tableOf(t, extra));
      }
      function tableOf(t, extra) {
        const matrix=t.name==='MR wheels by machine';
        // words read from the left, figures line up on the right
        const words = t.columns.map((c, i) => t.rows.some(r => typeof r[i] === 'string' && !/^[+\-−]?[\d.,]+%?$/.test(r[i])));
        const table = el('table', { class:t.name === 'Top five MR defects' ? 'mgChart' : '', 'aria-label': tr(t.name) },
          el('thead', {}, el('tr', {}, t.columns.map((c, i) => (t.name === 'MR by defect and model' && c !== 'Defect') || (matrix && c !== 'Machine') ? el('th',{},raw(c)) : el('th', { class: words[i] ? 'mgText' : null, text: c })))));
        const rows = el('tbody');
        const peak = matrix ? t.rows.reduce((a,r)=>Math.max(a,...r.slice(1)),1) : 1;
        for (const row of t.rows) {
          const cells = row.map((v,i) => {
            const value = formatted(t.columns[i],v);
            const label = t.columns[i];
            const cell = el('td', { class: words[i] ? BOOKING_ID.test(value) ? 'mgText mgId' : PLANT_DAY.test(value) ? 'mgText mgDay' : 'mgText' : null }, raw(['Total','Subtotal','Idle machine','Unassigned'].includes(value) || ['Balance','Check','State','Group','Basis','Kind','Measure','Coverage','Period','Through 80%','Link','Action','Numerator','Denominator','Scope','Source','Status','Comparison','Follow-up','Section','Title','Calculation','Block','Affected rate'].includes(label) ||
              label==='Reason' && ['Rejects outside the analysis rate','Rejects on days without a count'].includes(t.name) ? tr(value) : value));   // R126: elsewhere a reason is a person's own words
            if (cell.classList.contains('mgId')) cell.replaceChildren(...value.split(' ').flatMap((part, n) => [n ? ' ' : '', el('span', {}, raw(part))]));
            if (matrix && i>0 && v>0) cell.className = v/peak >= 0.67 ? 'mgHigh' : v/peak >= 0.33 ? 'mgMid' : 'mgLow';
            if (t.name==='Defect Pareto' && i===0) {
              const button=el('button',{type:'button',class:'mgDrill'},raw(value));
              button.onclick=()=>drill(button,value,row[1]);
              cell.replaceChildren(button);
            }
            if (['Check','State','Coverage','Status','Basis','Link','Comparison','Source','Follow-up'].includes(label) &&
                value.split(' · ').some(part => managementWarnings.has(part))) cell.classList.add('mgWarning');
            if (typeof v==='number' && ((['Defect Pareto','Top five MR defects'].includes(t.name) && (i===2 || i===3)) ||
                (['Period trends','Daily movement'].includes(t.name) && label.endsWith('%'))))
              cell.append(el('meter', { min: 0, max: 100, value: v, 'aria-hidden': 'true' }));
            return cell;
          });
          rows.append(el('tr', { 'data-machine':t.name==='MR detail'?row[2]:t.name==='Machine defect heatmap'?row[0]:null,'data-defect':t.name==='MR detail'?row[4]:t.name==='Machine defect heatmap'?row[1]:null, class:row[0] === 'Total' || row[1] === 'Subtotal' ? 'mgTotal' : '' }, cells));
        }
        table.append(rows);
        // R128 (L18): the summary names every list of single bookings by its length, however short it is
        const ids = extra && t.rows.some(r => r.some(v => typeof v === 'string' && BOOKING_ID.test(v)));
        return el('div', { class: 'mgScroll' + (t.rows.length <= 14 ? ' mgShort' : '') + (t.columns.length >= 9 ? ' mgWide' : ''), 'data-list': ids || t.rows.length > 300 && extra || t.rows.length > 40 && (t.columns.includes('Booking') || t.name === 'MR detail') ? fmtN(t.rows.length) : null, 'data-matrix':matrix, role: 'region', tabIndex: 0, 'aria-label': tr(t.name) }, table);
      }
      renderTable(t, false);
      for (const extra of t.breakdown || []) renderTable(extra, true);
      sections.set(t.name,detail);
      panel.append(detail);
    }
    apply();
    return panel;
  }

  async function renderSheets(body, managementOnly = false) {
    const q = S.q; q.sheetMonth = q.sheetMonth || q.morning.slice(0, 7);
    // B4 (Astra H5): the plant's sheets cover every shop: the plant QM reconciles; Management downloads and reads the runs
    const role = S.ctx.registerRole, canExport = role === 'PlantQualityManager' || role === 'Management' || (managementOnly && S.ctx.shopManagementReport === true && role === 'QualityManager'), canReconcile = isPlantQm();
    const dashboardLinks=productionLinks131(null);if(dashboardLinks)body.append(dashboardLinks);
    const mid = nid('sm');
    body.append(el('section', { class: 'card' }, el('h2', { text: managementOnly ? 'Management report' : "The plant's DPR sheets" }),
      el('p', { class: 'muted', text: managementOnly ? 'Select a month and shifts to review approved figures and open exceptions.' : "The plant's sheets stay in use beside the register. Reconcile each month's DPR workbook with the register here; the differences are listed day by day and each run is kept." }),
      el('div', { class: 'filters' }, el('div', {}, el('label', { for: mid, text: 'Month' }), el('input', { id: mid, type: 'month', value: q.sheetMonth, onchange: e => { if (/^\d{4}-\d{2}$/.test(e.target.value)) { q.sheetMonth = e.target.value; go(managementOnly ? 'management' : 'sheets'); } } })))));
    if (canExport) {
      if (role !== 'QualityManager' && !visitPreview()) {
        const checks=el('div',{role:'status'});
        const check=tool('Check trial configuration',async()=>{
          check.disabled=true;
          checks.replaceChildren();
          try {
            const x=await sessionCall('/api/register/reports/trial-check');
            if (!checks.isConnected) return;
            const counts=[x.operations,x.choices,x.assignments,x.missingCustomers,x.invalidLinks,x.unassignedMachines];
            if (!Array.isArray(x.issues) || !Array.isArray(x.rosterGaps) || !Array.isArray(x.assignmentGaps) ||
                !counts.every(n=>Number.isSafeInteger(n) && n>=0) || x.invalidLinks>x.assignments ||
                !isoDay(x.day) || x.checksPassed !== !x.issues.length ||
                (x.checksPassed && (x.rosterGaps.length || x.assignmentGaps.length || x.operations!==16 ||
                  x.choices!==56 || !x.assignments || x.missingCustomers || x.invalidLinks || x.unassignedMachines))) throw Error();
            checks.append(el('p',{class:x.checksPassed?'note':'note warn',text:x.checksPassed?'Configuration checks passed. Plant approval is still required.':'Configuration needs review. Keep the existing records in use.'}),
              el('p',{},T('Day {0} · Operations {1} · Choices {2} · Daily rows {3}',x.day,x.operations,x.choices,x.assignments)),
              el('p',{},T('Missing customers {0} · Invalid links {1} · Unassigned machines {2}',x.missingCustomers,x.invalidLinks,x.unassignedMachines)),
              el('ul',{},x.issues.map(v=>el('li',{},tr(v)))),
              x.assignmentGaps.length ? el('ul',{id:'assignmentGaps'},x.assignmentGaps.map(g=>el('li',{},raw(['GDC',g.station,g.shift].join(' · '))))) : null,
              x.rosterGaps.length ? el('ul',{},x.rosterGaps.map(g=>el('li',{},raw([g.stage,g.station,g.shift].filter(Boolean).join(' · '))))) : null);
          } catch { checks.append(el('p',{class:'note bad',text:'Configuration could not be checked. Try again.'})); }
          finally { check.disabled=false; }
        });
        body.append(el('section',{class:'card'},check,checks));
      }
      const sid = nid('mrShift'), did = nid('mrDay'), feedback = el('p', { role: 'status' });
      // R127: one production day for the daily report. The machining review download stays monthly.
      const lastDay = new Date(Date.UTC(+q.sheetMonth.slice(0, 4), +q.sheetMonth.slice(5, 7), 0)).getUTCDate();
      const dayBox = el('input', { id: did, type: 'date', min: q.sheetMonth + '-01', max: q.sheetMonth + '-' + lastDay });
      const select = el('select', { id: sid }, ['S1+S2', 'S1', 'S2'].map(value => el('option', { value, text: value })));
      const save = el('button', { type: 'button', class: 'btn', text: 'Download machining review', onclick: async () => {
        const month = q.sheetMonth, shift = select.value;
        save.disabled = select.disabled = true;
        feedback.textContent = '';
        try {
          const file = await download(`/api/register/export/machining-review?month=${month}&shift=${encodeURIComponent(shift)}`, `Machining_review_${month}_${shift}.xlsx`);
          feedback.textContent = file.name;
        } catch (e) { if (!e.stale) feedback.textContent = e.message; }
        finally { save.disabled = select.disabled = false; }
      } });
      body.append(el('section', { class: 'card' },
        el('h2', { text: 'Machine Shop MR review' }),
        el('p', { class: 'note', text: confirmedRules() ? 'New machining counts include setting. Setting is deducted once.' : 'Approved entries only. Compare gross and net production before choosing a rate. The DPR is unchanged.' }),
        el('label', { for: sid, text: 'Reported shifts' }), select, el('label', { for: did, text: 'Day (blank for the whole month)' }), dayBox, save, feedback));
      const result = el('div');
      const show = el('button', { type:'button', class:'btn', text:'Management report', onclick: async () => {
        const month = q.sheetMonth, shift = select.value, one = dayBox.value;
        const path = '/api/register/reports/management?month=' + month + '&shift=' + encodeURIComponent(shift) + (one ? '&day=' + encodeURIComponent(one) : '');
        show.disabled = select.disabled = dayBox.disabled = save.disabled = true;
        result.replaceChildren();
        feedback.textContent = tr('Loading…');
        try {
          const data = await sessionCall(path + '&lists=on-demand');
          if (!result.isConnected || select.value !== shift || dayBox.value !== one || q.sheetMonth !== month) return;
          const panel = managementPanel(data, () => sessionCall(path));
          const excel = el('button', { type:'button', class:'btn', text:'Download latest Excel report', onclick: async () => {
            excel.disabled = true;
            try { feedback.textContent = (await download(path + '&excel=true', 'Management.xlsx')).name; }
            catch (e) { if (!e.stale) feedback.textContent = e.message; }
            finally { excel.disabled = false; }
          } });
          panel.querySelector('button').after(excel);
          result.append(panel);
          feedback.textContent = '';
          panel.focus();
        } catch (e) { if (!e.stale) feedback.textContent = e.message; }
        finally { show.disabled = select.disabled = dayBox.disabled = save.disabled = false; }
      } });
      for (const box of [select, dayBox]) box.addEventListener('change', () => { result.replaceChildren(); feedback.textContent = ''; });
      const actions = el('div',{class:'mgActions'});
      save.before(actions);
      actions.append(save,show);
      feedback.after(result);
      if (managementOnly) {
        save.hidden=true;
        show.click();
        return;
      }
    }
    if (canReconcile) {
      const fid = nid('sf'), out = el('div', { role: 'status' });
      out.style.marginTop = '.8rem';
      const file = el('input', { id: fid, type: 'file', accept: '.xlsx,.xlsm,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });
      const btn = el('button', { type: 'button', class: 'btn primary', text: 'Reconcile with the register', onclick: async () => {
        const f = file.files[0]; if (!f) { out.replaceChildren(el('p', { class: 'error', role: 'alert', text: "Choose the plant's DPR workbook (.xlsx or .xlsm)." })); return; }
        btn.disabled = true; out.replaceChildren(el('p', { class: 'muted wrap', text: T('Reading {0}…', f.name) }));   // a long name wraps
        try {
          // B4 (Astra M2): the chosen month travels with the workbook; the server refuses a workbook of another month
          const fd = new FormData(); fd.append('file', f, f.name); fd.append('month', q.sheetMonth);
          const { r, body: b } = await sessionFetch('/api/register/reconcile', { method: 'POST', headers: { Accept: 'application/json' }, body: fd });
          if (!r.ok) throw new Error(problem({ status: r.status, body: b }));
          out.replaceChildren(el('h3', { class: 'wrap' }, raw(f.name), ' · ', b.month), reconSummaryView(b.summary));
          // R123: the run is recorded, so a failure of the list of earlier runs does not replace its result
          try { await drawRuns(); } catch (e) { if (!e.stale) toast(e.message); }
        } catch (e) { if (!e.stale) out.replaceChildren(el('p', { class: 'error', role: 'alert', text: e.message })); }
        finally { btn.disabled = false; }
      } });
      body.append(el('section', { class: 'card' }, el('h2', { text: 'Reconcile a DPR workbook' }),
        el('p', { class: 'muted', text: 'Only days on which every expected shift is closed or confirmed as not worked are compared. The workbook itself is not kept; its name, its fingerprint and the compared figures are.' }),
        el('p', { text: T('The workbook must be for {0} (the month chosen above).', q.sheetMonth) }),
        el('div', {}, el('label', { for: fid, text: "Plant's DPR workbook" }), file), el('div', { class: 'row', style: 'margin-top:.6rem' }, btn), out));
    }
    if (canExport) {
      const out = el('div', { role: 'status' });
      const btn = el('button', { type: 'button', class: 'btn', text: 'Download the register month as a DPR workbook', onclick: async () => {
        btn.disabled = true;
        try {
          const d = await download(`/api/register/export/dpr?month=${q.sheetMonth}`, `Register_DPR_${q.sheetMonth}.xlsx`);
          // replaceChildren() writes a null argument as the text "null": absent notes are filtered out
          out.replaceChildren(...[el('p', { class: 'note wrap', text: d.days.length ? T(d.days.length === 1 ? '{0} downloaded: {1} complete day ({2}).' : '{0} downloaded: {1} complete days ({2}).', d.name, fmtN(d.days.length), d.days.map(fmtDate).join(', ')) : T('{0} downloaded: no day of this month is complete yet.', d.name) }),
            // B4 (Astra M5): the RCM welding the morning dashboard's rework total leaves out, beside the figure
            d.rcm ? el('p', { class: 'note warn', text: T('RCM welding at the casting shop: {0} operations this month are in the file. The morning dashboard\'s rework total leaves them out (plant question 13); the register counts them.', fmtN(d.rcm)) }) : null,
            // B4 (Astra H4): the export is on the morning screen's rate basis
            d.leftOut ? el('p', { class: 'note', text: T('{0} rejects without a production count are left out of the rate, as on the morning screen; they are in their own column of Rej. Trends.', fmtN(d.leftOut)) }) : null].filter(Boolean));
        } catch (e) { if (!e.stale) out.replaceChildren(el('p', { class: 'error', role: 'alert', text: e.message })); }
        finally { btn.disabled = false; }
      } });
      body.append(el('section', { class: 'card' }, el('h2', { text: 'For the morning dashboard' }),
        el('p', { class: 'muted', text: "The register month in the DPR layout. Upload it with the dashboard's \"Upload sheets\"; days whose shifts are still open are left blank and named in the file." }),
        el('div', { class: 'row' }, btn), out));
      const said = el('div', { role: 'status' });
      const next = el('button', { type: 'button', class: 'btn', text: 'Download in the new layout', onclick: async () => {
        next.disabled = true;
        try {
          const d = await download(`/api/register/export/dpr?month=${q.sheetMonth}&layout=stage-wise-1`, `Register_DPR_${q.sheetMonth}_new_layout.xlsx`);
          said.replaceChildren(...[d.dashboard ? null : el('p', { class: 'note warn', role: 'alert', text: T('{0}: not for the morning dashboard. It reads only the earlier layout and refuses this file. The file says so too.', d.name) }), el('p', { class: 'note wrap', text: d.days.length ? T(d.days.length === 1 ? '{0} downloaded: {1} complete day ({2}).' : '{0} downloaded: {1} complete days ({2}).', d.name, fmtN(d.days.length), d.days.map(fmtDate).join(', ')) : T('{0} downloaded: no day of this month is complete yet.', d.name) })].filter(Boolean));
        } catch (e) { if (!e.stale) said.replaceChildren(el('p', { class: 'error', role: 'alert', text: e.message })); }
        finally { next.disabled = false; }
      } });
      body.append(el('section', { class: 'card' }, el('h2', { text: 'New plant layout' }),
        el('p', { class: 'muted', text: 'First day on row 46, with overall CRAM, overall plant rejection and setting wheels in their own columns. The blank layout still needs plant approval.' }),
        el('p', { class: 'note warn', text: 'Do not upload this file to the morning dashboard. The dashboard reads only the earlier layout.' }),
        el('div', { class: 'row' }, next), said));
    }
    const runs = el('section', { class: 'card' }, el('h2', { text: 'Earlier reconciliations' }));
    body.append(runs);
    async function drawRuns() {
      let list; try { list = await sessionCall(`/api/register/reconciliations?month=${q.sheetMonth}`); } catch (e) { if (e.stale) return; throw e; }
      const detail = el('div');
      runs.replaceChildren(el('h2', { text: T('Earlier reconciliations · {0}', q.sheetMonth) }),
        list.length ? el('div', { class: 'scroll' }, el('table', {}, el('thead', {}, el('tr', {}, el('th', { text: 'Run' }), el('th', { text: 'Workbook' }), el('th', { class: 'num', text: 'Agree' }), el('th', { class: 'num', text: 'Differ' }), el('th', { class: 'num', text: 'Register only' }), el('th', { class: 'num', text: 'Sheet only' }), el('th', { class: 'num', text: 'Checks failed' }), el('th', { text: 'Month' }), el('th', { scope: 'col' }, el('span', { class: 'sr-only', text: 'Details' })))),
          el('tbody', {}, list.map(x => el('tr', {}, el('th', { scope: 'row', class: 'nowrap', text: `${fmtShortAt(x.runAt)} ${fmtTime(x.runAt)}` }), el('td', { lang: 'en', class: 'file' }, raw(x.fileName)),
            el('td', { class: 'num', text: fmtN(x.agree) }), el('td', { class: 'num', text: fmtN(x.differs) }), el('td', { class: 'num', text: fmtN(x.registerOnly) }), el('td', { class: 'num', text: fmtN(x.sheetOnly) }),
            el('td', { class: 'num', text: fmtN(x.controls || 0) }), el('td', {}, el('span', { class: 'chip ' + (x.monthComplete ? 'ok' : 'saved'), text: x.monthComplete ? 'Complete' : 'Interim' }), /: the figures agree, /.test(x.verdict || '') ? el('span', { class: 'chip returned', text: 'Workbook not clear' }) : null),
            el('td', { class: 'nowrap' }, el('button', { type: 'button', class: 'btn', text: 'Open', 'aria-label': T('Open the run of {0}', x.fileName), onclick: async () => {
              try {
                const d = await sessionCall(`/api/register/reconciliations/${x.id}`);
                // B4 (Astra H2): a reopened run shows everything it was decided on: coverage, controls, notes, figures
                const dd = d.detail || {};
                const sm = { agree: d.agree, differ: d.differs, registerOnly: d.registerOnly, sheetOnly: d.sheetOnly, lines: dd.lines || [], notes: dd.notes || [], coverage: dd.coverage || [],
                  controls: dd.controls || [], monthComplete: d.monthComplete, daysCompared: dd.daysCompared || [], daysWithDifferences: dd.daysWithDifferences || [], legacy: !dd.coverage,
                  periodComplete: dd.periodComplete, coveredPeriod: dd.coveredPeriod, coveredKind: dd.coveredKind, allAgree: dd.allAgree, outcome: dd.outcome, clean: dd.clean, checks: dd.checks, layout: dd.layout };
                sm.allAgree = !(sm.differ + sm.registerOnly + sm.sheetOnly) && !sm.controls.length && (sm.agree > 0);
                detail.replaceChildren(el('h3', { class: 'wrap' }, raw(d.fileName), ' · ', d.month),
                  el('p', { class: 'muted' }, el('span', { text: 'Fingerprint (SHA-256): ' }), el('code', { lang: 'en' }, raw(d.fileSha256.slice(0, 16) + '…'))),
                  reconSummaryView(sm));
                detail.querySelector('h3').setAttribute('tabindex', '-1'); detail.querySelector('h3').focus();
              } catch (e) { if (!e.stale) toast(e.message); }
            } }))))))) : el('p', { class: 'muted', text: 'No reconciliation for this month yet.' }), detail);
    }
    await drawRuns();
  }

  // ---------------------------------------------------------------- B12 (Astra H1): an update that did not complete
  function appIncomplete(wrong) {
    S.halt = true;
    const say = s => { try { return tr(s); } catch { return s; } };
    document.body.setAttribute('data-incomplete', wrong.join(' '));
    const box = document.createElement('section'); box.className = 'card'; box.id = 'incomplete'; box.setAttribute('role', 'alert');
    const h = document.createElement('h2'); h.textContent = say('The register did not finish updating on this tablet'); try { titleHeading(h); } catch { }
    const p1 = document.createElement('p'); p1.className = 'note bad';
    p1.textContent = say('Some of its files are from another version, so the register stopped before opening the entries saved on this tablet. Nothing was sent, changed or deleted.');
    const p2 = document.createElement('p'); p2.className = 'meta'; p2.lang = 'en'; p2.textContent = (BUILD + ' · ') + wrong.map(f => f + ': ' + (files[f] === undefined ? 'not loaded' : files[f])).join(', ');
    const p3 = document.createElement('p'); p3.textContent = say('Connect the tablet to the network and press Reload. If this screen stays, do not use the tablet: tell IT (cutover checklist, step 3).');
    const b = document.createElement('button'); b.type = 'button'; b.className = 'btn primary'; b.textContent = say('Reload'); b.onclick = () => location.reload();
    box.append(h, p1, p2, p3, b);
    const login = $('login'); if (login) login.hidden = true;
    const app = $('app'); if (app) { app.hidden = false; app.replaceChildren(box); } else document.body.prepend(box);
  }

  // ---------------------------------------------------------------- B3: about this tablet (the trial's checks)
  const APP_VERSION = 'B14 · qr-register-v15';
  /** B13 (Astra H2): which build the worker serving this page has, and whether its whole bundle is saved; null without a worker.
   *  B14 (Astra H2, L1): the worker checks each saved file against its content hash (saved = files present AND correct). */
  function workerAsk(msg, ms, worker) {
    const c = worker || ('serviceWorker' in navigator ? navigator.serviceWorker.controller : null);
    if (!c) return Promise.resolve(null);
    return new Promise(res => {
      const ch = new MessageChannel(), t = setTimeout(() => res({}), ms);
      ch.port1.onmessage = e => { clearTimeout(t); res(e.data || {}); };
      try { c.postMessage(msg, [ch.port2]); } catch { clearTimeout(t); res({}); }
    });
  }
  const workerBuild = () => workerAsk({ type: 'qr-build' }, 5000);
  /** B14 (Astra H2): the last install or repair of the offline app, as the worker recorded it (also when that install failed and
   *  no worker of it exists): {build, ok, file, code, status, at} or null. */
  async function installStatus() {
    try { const r = await (await caches.open('qr-status')).match(new URL('__install-status', location.href).href); return r ? await r.json() : null; } catch { return null; }
  }
  /** B14 (Astra H2): why a file of the offline app was refused, in words */
  const whyFile = s => s.code === 'status' ? T('the server answered {0}', String(s.status)) : tr(s.code === 'empty' ? 'it arrived empty'
    : s.code === 'differs' ? 'it is not the file of this version' : s.code === 'interrupted' ? 'the download was cut off' : 'it could not be downloaded');
  /** B14 (Astra H2): "Repair the offline app": the worker downloads its bundle again and checks every file; without a worker (its
   *  install failed) the worker is registered again, which downloads and checks the bundle. The saved entries are never touched. */
  async function repairOffline() {
    if (!('serviceWorker' in navigator) || !window.isSecureContext) return { ok: false, text: tr('This browser cannot keep the register for offline use.') };
    const pressed = new Date().toISOString();
    const failed = s => T('The offline app could not be repaired: {0} ({1}). The saved entries were not touched. Reload the register with the network on and try again; if this stays, tell IT.', s.file || '?', whyFile(s));
    const noAnswer = { ok: false, text: tr('The offline app did not answer. The saved entries were not touched. Reload the register with the network on and try again.') };
    // R53 (Astra M2): success is said only when the worker itself confirms a complete bundle: its build and bundle named, every
    // file present and checked against its hash, nothing missing. Anything less (a file missing, a worker that became redundant, a
    // time-out, a status record that a timestamp alone would have to match) leaves Repair unconfirmed.
    const complete = w => !!w && w.verified === true && Number.isInteger(w.total) && w.total > 0 && w.saved === w.total && Array.isArray(w.missing) && w.missing.length === 0 && !!w.build && !!w.version;
    const incomplete = w => w && Array.isArray(w.missing) && w.missing.length
      ? T('The offline app is still incomplete: {0} of {1} files checked, missing or damaged: {2}. The saved entries were not touched. Press "Repair the offline app" again with the network on; if this stays, tell IT.', fmtN(w.saved || 0), fmtN(w.total || 0), w.missing.join(', '))
      : tr('The offline app could not be confirmed as complete. The saved entries were not touched. Reload the register with the network on and try again.');
    // R52: the worker that was active before the press. Any other worker found below is a fresh install (also one that finished
    // while register() or update() was waiting): it is not asked to repair again
    let before = null;
    try { before = (await navigator.serviceWorker.getRegistration()) || null; } catch { }
    const beforeActive = before ? before.active : null;
    let reg = null, unchecked = false;
    try { reg = await navigator.serviceWorker.register('sw.js', { updateViaCache: 'none' }); } catch { unchecked = true; }
    // R52: the server's worker is checked first. When the server has a NEWER bundle (an earlier install of it failed), that worker
    // installs and checks its own files. R54 (Astra M3): when the server could not be asked, the result says so separately
    if (reg && beforeActive) { try { await reg.update(); } catch { unchecked = true; } }
    const notAsked = () => unchecked ? ' ' + tr('The server could not be asked whether it has a newer version, so this is the version already on this tablet. Press Repair again with the network on to check.') : '';
    // R54 (Astra M3): after the last answer the registration is read again: the worker that answered must still be the one in
    // charge (not redundant, not replaced by another worker while the check ran)
    const changed = { ok: false, text: tr('The offline app changed while it was being checked (another version took over). The saved entries were not touched. Reload the register with the network on, then press "Repair the offline app" again.') };
    const stillIn = async (worker, slots) => {
      if (!worker || worker.state === 'redundant') return false;
      let now = null;
      try { now = await navigator.serviceWorker.getRegistration(); } catch { return false; }
      return !!now && slots.some(k => now[k] === worker) && !(slots.length === 1 && (now.installing || now.waiting));
    };
    const fresh = reg && (reg.installing || reg.waiting || (reg.active && reg.active !== beforeActive ? reg.active : null));
    const own = !fresh && (navigator.serviceWorker.controller || (reg && reg.active));
    if (own) {
      const r = await workerAsk({ type: 'qr-repair' }, 120000, own);
      if (!r || (!r.ok && !r.file)) return noAnswer;
      if (!r.ok) return { ok: false, text: failed(r) };
      // the repairing worker must still be live, and its own check of the saved bundle must be complete
      if (own.state === 'redundant') return { ok: false, text: incomplete(null) };
      const w = await workerAsk({ type: 'qr-build' }, 10000, own);
      if (!complete(w) || (r.version && w.version !== r.version)) return { ok: false, text: incomplete(w) };
      if (!await stillIn(own, ['active'])) return changed;
      return { ok: true, text: T('The offline app is complete again: {0} of {1} files checked. The saved entries were not touched.', fmtN(w.saved), fmtN(w.total)) + notAsked() };
    }
    if (!fresh) return noAnswer;
    await new Promise(res => {
      const done = () => ['installed', 'activated', 'redundant'].includes(fresh.state);
      if (done()) { res(); return; }
      const t = setTimeout(res, 120000);
      fresh.addEventListener('statechange', () => { if (done()) { clearTimeout(t); res(); } });
    });
    if (fresh.state === 'redundant' || !['installed', 'activating', 'activated'].includes(fresh.state)) {
      // the install failed (or never finished): its record may name the file; a record from before the press is not this install
      const s = await installStatus();
      if (s && !s.ok && s.at && s.at >= pressed) return { ok: false, text: failed(s) };
      return { ok: false, text: incomplete(null) };
    }
    // R53 (Astra M2): the installed worker is asked for its exact build, bundle and checked files (never a status record alone)
    const w = await workerAsk({ type: 'qr-build' }, 10000, fresh);
    if (!complete(w)) return { ok: false, text: incomplete(w) };
    if (!await stillIn(fresh, ['active', 'waiting', 'installing'])) return changed;
    return { ok: true, text: T('The offline app is saved: version {0}, {1} files checked. Reload the register to use it. The saved entries were not touched.', w.build, fmtN(w.total)) };
  }
  async function aboutTablet() {
    // B9 (Astra M3): the panel belongs to the person and visit that opened it; its counts come from one read of the queue
    const sess = S.session, v = S.visit, own = sess ? owner() : null, same = () => S.session === sess && S.visit === v;
    // R53 (Fable UI/UX F29): the rows an operator reads come first; the technical ones (versions, database, bundle) are under
    // "Details for IT". "Check" (red) is for a problem to act on; "Note" (amber) for a state that is expected (offline, for one)
    const rows = [], tech = [];
    const row = (k, v, ok) => el('tr', {}, el('th', { scope: 'row', text: k }), el('td', {}, ok === undefined ? null
      : el('span', { class: 'chip ' + (ok === 'note' ? 'saved' : ok ? 'ok' : 'returned'), text: ok === 'note' ? 'Note' : ok ? 'OK' : 'Check' }), ' ', v));
    const add = (k, v, ok) => rows.push(row(k, v, ok));
    const addTech = (k, v, ok) => tech.push(row(k, v, ok));
    addTech('App version', APP_VERSION);
    // B12 (Astra H1, M2): the three files of the register are one build (the screen checked this before opening the queue)
    addTech('App files', T('page, screen, queue and language files: {0}', BUILD), true);
    add('Network', tr(navigator.onLine ? 'Online' : 'Offline: entries are saved here and sent when the network returns'), navigator.onLine ? true : 'note');
    let persisted = null, est = null;
    try { persisted = navigator.storage && navigator.storage.persisted ? await navigator.storage.persisted() : null; } catch { }
    try { est = navigator.storage && navigator.storage.estimate ? await navigator.storage.estimate() : null; } catch { }
    add('Storage kept by the browser', persisted === null ? tr('Not reported by this browser') : tr(persisted ? 'Yes: entries are not cleared to free space' : 'No: the browser may clear saved entries when space runs low'), persisted === true);
    if (est && est.quota) addTech('Storage used', T('{0} MB of {1} MB', fmtN(Math.round((est.usage || 0) / 1048576)), fmtN(Math.round(est.quota / 1048576))));
    const durable = await Outbox.durable(), blocked = !durable && Outbox.isBlocked();
    // B14 (Astra M3): an upgrade another window holds is said as such (never "cannot be saved", never a wait without end)
    // R53 (Fable UI/UX F03): the steps are said here too (the dialog covers the note at the top)
    add('Entries saved on this tablet', tr(durable ? 'Yes' : Outbox.isBlocked() ? 'Waiting for the saved entries to open. 1. Close every other register tab or window on this tablet. 2. Close the register and open it again. 3. Do not clear the browser\'s data for this site: the saved entries stay on the tablet.' : 'No: entries cannot be saved on this tablet'), durable);
    // B4 (Astra M6): a queue that cannot be read is never shown as "0 waiting"
    let mine = 0, others = 0, held = 0, mineExpired = 0, othersExpired = 0, queueRead = true;
    try { ({ mine, others, held, mineExpired, othersExpired } = await Outbox.counts(own)); } catch { queueRead = false; }
    const dbv = await Outbox.dbVersion();
    if (!same()) return;
    if (queueRead) add('Waiting to be sent', T('{0} yours · {1} of other people', fmtN(mine), fmtN(others)), mine + others === 0);
    // B11 (cutover checklist): entries held for a person to check (never sent on their own), and the tablet database's version
    if (queueRead) add('Held for a person to check', T('{0} entries (included above)', fmtN(held)), held === 0);
    else add('Waiting to be sent', tr(blocked ? 'The count is pending. Check again before handing over the tablet.'
      : 'Could not check waiting entries. Do not hand the tablet over: reload the register and look again.'), false);
    if (queueRead) add('Expired entries', T('{0} yours · {1} of other people', fmtN(mineExpired), fmtN(othersExpired)), mineExpired + othersExpired === 0 ? true : 'note');
    addTech('Tablet database', dbv === null ? tr(blocked ? 'Waiting for the tablet database to open' : 'Not reported by this browser') : T('version {0}', fmtN(dbv)));
    // B12 (Astra M2): the cutover inventory: every held entry on this tablet, of every person, readable offline without signing in
    let inv = null; try { inv = await Outbox.inventory(); } catch { }
    if (!same()) return;
    // B13 (Astra H2): the worker that serves this page must be this build with its whole bundle saved (checked again after an
    // offline reload, cutover checklist)
    const wb = await workerBuild(), last = await installStatus();
    if (!same()) return;
    // B14 (Astra L1): "Yes" only for this build's bundle with every file present and checked against its hash; anything less is
    // "incomplete", with the files that are missing or damaged
    const swOk = !!wb && wb.build === BUILD && wb.verified === true && wb.saved === wb.total && wb.total > 0;
    add('Opens without the network', !wb ? tr(last && !last.ok ? 'Not yet: the offline app did not finish saving (see "Last offline update"). Press "Repair the offline app" with the network on.' : 'Not yet: open the register once online over HTTPS')
      : wb.build === undefined ? tr('An older version keeps the app on this tablet: reload with the network on, then look again')
        : wb.build !== BUILD ? T('Another version ({0}) keeps the app on this tablet: reload with the network on, then look again', wb.build)
          : swOk ? T('Yes: version {0} is kept on this tablet, all {1} files checked', wb.build, fmtN(wb.total))
            : T('Offline app incomplete — {0} of {1} files saved', fmtN(wb.saved || 0), fmtN(wb.total || 0)) + ((wb.missing || []).length ? ' · ' + T('missing or damaged: {0}', wb.missing.join(', ')) : '') + '. ' + tr('Press "Repair the offline app" with the network on.'), swOk);
    if (wb?.version) addTech('Offline bundle', wb.version);
    // B14 (Astra H2): the last install of the offline app, and the file that stopped it
    // R53 (Fable UI/UX F06): a finished download is not shown as "OK" while the check above finds the copy incomplete
    if (last) add('Last offline update', last.ok ? T(wb && !swOk ? 'Last download finished: version {0} (since then a file is missing or damaged: see above)' : 'Complete: version {0}', last.build) + (last.repaired ? ' · ' + tr('repaired') : '')
      : T(wb ? 'Did not finish: version {0}, file {1} ({2}). The tablet keeps the version it had.' : 'Did not finish: version {0}, file {1} ({2}). No offline copy is saved on this tablet yet.', last.build || '?', last.file || '?', whyFile(last)), !!last.ok && (!wb || swOk));
    addTech('Screen', `${window.innerWidth} × ${window.innerHeight}`);
    add('Language', I18N.get() === 'hi' ? 'हिन्दी' : 'English');
    const msg = el('p', { role: 'status' });
    const persist = el('button', { type: 'button', class: 'btn', text: 'Ask the browser to keep the saved entries', disabled: persisted === true || !(navigator.storage && navigator.storage.persist), onclick: async () => {
      let ok = false; try { ok = await navigator.storage.persist(); } catch { }
      msg.textContent = tr(ok ? 'The browser will keep the saved entries.' : 'The browser did not agree. Install the register on the home screen, then ask again.');
    } });
    // B14 (Astra H2): the offline app is downloaded again and checked; the saved entries are not touched
    const needsRepair = !swOk && window.isSecureContext && 'serviceWorker' in navigator && (!!wb || (last && !last.ok));
    const fix = el('button', { type: 'button', class: 'btn' + (needsRepair ? ' primary' : ''), id: 'repairOffline', text: 'Repair the offline app', onclick: async () => {
      fix.disabled = true; msg.textContent = tr('Downloading and checking the offline app…');
      const r = await repairOffline();
      msg.textContent = r.text; fix.disabled = false;
    } });
    if (!same()) return;
    const invBox = el('div', { id: 'inventory' }, el('h3', { text: 'Held entries: cutover inventory' }),
      inv === null && blocked ? el('p', { class: 'note warn', text: 'The held entries can be read once the saved entries open. Keep the data on this tablet.' })
      : inv === null ? el('p', { class: 'note bad', text: 'Could not read the held entries. Do not send anything from this tablet: reload the register and look again.' })
        : !inv.length ? el('p', { class: 'muted', text: 'No entry on this tablet is held for checking.' })
          // R53 (Fable UI/UX F16): one card per held entry (no clipped columns), with the entry list's own words and date format.
          // The number is shown whole: it is what the cutover checklist records
          : el('ul', { class: 'list' }, inv.map(x => el('li', { class: 'entry' },
            el('h3', { text: [kindLabel(x.kind || ''), x.qty === null ? null : x.unit === 'operations' ? Tn(x.qty, '{0} operation', '{0} operations') : Tn(x.qty, '{0} piece', '{0} pieces')].filter(Boolean).join(' · ') }),
            el('p', { class: 'meta', lang: 'en' }, el('span', { text: 'Entry number:' }), ' ', el('code', { class: 'wrap', textContent: x.id })),
            el('p', { class: 'meta', text: [x.station || '', x.date ? T('{0}, shift {1}', fmtDate(x.date), x.shift || '?') : ''].filter(Boolean).join(' · ') }),
            el('p', { class: 'meta', text: T('Saved {0} by person {1}', x.savedAt ? new Date(x.savedAt).toLocaleString(I18N.locale(), { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' }) : '–', x.user) }),
            (x.details || []).length ? el('p', { class: 'meta', text: (x.details || []).join(' · ') }) : null,
            el('p', { class: 'meta', text: T('Machine, model, die (ids): {0}', [x.machineId, x.modelId, x.dieId].map(v => v === null || v === undefined ? '–' : String(v)).join(' · ')) + (x.from ? ' · ' + T('saved by database version {0}', String(x.from)) : '') })))),
      el('p', { class: 'muted', text: 'For the cutover checklist: copy each number with its decision (Send, confirmed duplicate: discard, or keep for the Quality Manager). Remarks and names are not shown here.' }));
    await ask({ title: 'About this tablet', okText: 'Close', noCancel: true, body: [el('div', { class: 'scroll' }, el('table', {}, el('tbody', {}, rows))),
      el('div', { class: 'row', style: 'margin-top:.6rem' }, ...(needsRepair ? [fix, persist] : [persist, fix])), msg, invBox,
      el('details', { id: 'aboutTech' }, el('summary', { text: 'Details for IT' }), el('div', { class: 'scroll' }, el('table', {}, el('tbody', {}, tech))),
        el('p', { class: 'muted', text: 'Read this panel at the start of the tablet trial and after every reload. Nothing here leaves the tablet.' }))] });
  }
  $('about').addEventListener('click', () => { aboutTablet().catch(e => toast(e.message)); });

  // ---------------------------------------------------------------- language (English / हिन्दी), kept on this tablet
  function applyStatic() {
    document.title = tr('Shop-floor register');
    document.querySelectorAll('[data-t]').forEach(n => { n.textContent = tr(n.dataset.t); titleHeading(n); });
    const b = $('lang'); const hi = I18N.get() === 'hi';
    b.textContent = hi ? 'English' : 'हिन्दी';
    b.setAttribute('lang', hi ? 'en' : 'hi');
    b.setAttribute('aria-label', hi ? 'Switch the screens to English' : 'स्क्रीन हिन्दी में दिखाएँ (Switch to Hindi)');
  }
  $('lang').addEventListener('click', async () => {
    const draft = $('app').querySelector('form');
    if (draft?.leaveDraft && !await draft.leaveDraft()) return;
    I18N.set(I18N.get() === 'hi' ? 'en' : 'hi');
    try {if(S.session)localStorage.setItem('qr.lang135.'+S.session.userId,I18N.get());} catch {}
    location.reload();   // the session and the entries on this tablet are kept; the screen is drawn again in the new language
  });
  // B12 (Astra H1): the screen, the queue file and the language file must be one build before anything touches the tablet's queue.
  // B13 (Astra H2): the page too (index.html names its build), and the files come from a folder named after their build, so only a
  // file that did not arrive at all can be out of step here; a stale screen (this file) cannot run under a page of this build.
  const BUILD = 'B14';
  const files = { 'index.html': document.documentElement.getAttribute('data-build') || undefined, 'b14/outbox.js': typeof Outbox !== 'undefined' ? Outbox.BUILD : undefined, 'b14/i18n.js': typeof I18N !== 'undefined' ? I18N.BUILD : undefined };
  const wrong = Object.keys(files).filter(f => files[f] !== BUILD);
  { const b = $('booting'); if (b) b.remove(); }
  if (wrong.length || !Outbox.attach(BUILD)) { appIncomplete(wrong); return; }
  // B13 (Astra H2): a new version of the register took over this tablet (its worker installed a complete new bundle): this page
  // keeps working until it is reloaded, and says so
  if ('serviceWorker' in navigator && navigator.serviceWorker.controller) navigator.serviceWorker.addEventListener('controllerchange', () => notOnCurrent());
  applyStatic();

  window.addEventListener('hashchange', () => { if (!S.ctx || S.ctx.registerRole === 'Operator' || !S.q) return; const v = hashView(); if (v && v !== S.view) go(v); });
  // B13 (Astra H2): the worker script is always fetched from the server when the browser checks for an update (never its HTTP cache)
  if ('serviceWorker' in navigator && window.isSecureContext) window.addEventListener('load', () => { navigator.serviceWorker.register('sw.js', { updateViaCache: 'none' }).catch(() => { }); });
  // R53 (Fable UI/UX F17): a table wider than its card gets a line under it: "Swipe the table sideways to see every column"
  let hintTimer = null;
  function markWideTables() {
    // R128: every table is measured before the first line is added, so the page is laid out once and not once for each table;
    // one in a closed section waits until the section opens, or the browser would lay out every closed section too
    const seen = [...document.querySelectorAll('#app .scroll, #dlg .scroll, #app .mgScroll')].filter(box => !box.closest('details:not([open])')).map(box => [box, box.scrollWidth > box.clientWidth + 2]);
    for (const [box, wide] of seen) {
      const next = box.nextElementSibling, has = next && next.classList.contains('scroll-hint');
      if (wide && !has) box.after(el('p', { class: 'scroll-hint', text: 'Swipe the table sideways to see every column.' }));
      else if (!wide && has) next.remove();
    }
  }
  let toggled = 0;
  try { new MutationObserver(() => { clearTimeout(hintTimer); hintTimer = setTimeout(markWideTables, 120); }).observe(document.body, { childList: true, subtree: true }); } catch { }
  document.addEventListener('toggle', e => { if (e.target.matches?.('.mgPanel details')) toggled ||= requestAnimationFrame(() => { toggled = 0; markWideTables(); }); }, true);   // R128 (L19): a closed section has no width yet
  window.addEventListener('resize', () => { clearTimeout(hintTimer); hintTimer = setTimeout(markWideTables, 120); });
  // R53 (Fable UI/UX F08): the header's "This tablet" button carries a mark when the offline app needs a repair (the worker serving
  // this page has an incomplete bundle, or the last install failed)
  async function offlineCue() {
    if (!('serviceWorker' in navigator) || !window.isSecureContext || !navigator.serviceWorker.controller) return;
    const [wb, last] = await Promise.all([workerBuild(), installStatus()]);
    const bad = (wb && wb.build && !(wb.verified === true && wb.saved === wb.total)) || (last && last.ok === false);
    const b = $('about'); if (!b) return;
    b.classList.toggle('warn', !!bad);
    b.setAttribute('aria-label', tr(bad ? 'This tablet: the offline app needs a repair' : 'This tablet'));
  }
  setTimeout(() => { offlineCue().catch(() => { }); }, 2500);
  // B9 (Astra H1): a newer version of the app opened this tablet's queue (another tab): this page can no longer save; it says so
  function notOnCurrent() {
    if ($('outdated')) return;
    document.body.prepend(el('p', { id: 'outdated', class: 'note bad', role: 'alert', style: 'margin:0;border-radius:0', text: tr('A newer version of the register was opened on this tablet, so this page cannot save. Write down any values you are typing, then reload this page.') }));
  }
  Outbox.onOutdated(notOnCurrent);
  // B14 (Astra M3): the queue's upgrade is held by another window of the register (an older version that did not let go): the person
  // is told what to do, and that the saved entries stay (the site's data must not be cleared). The note goes when the queue opens.
  Outbox.onBlocked((b, opened, otherWindow) => {
    const n = $('dbBlocked');
    if (!b) {
      if (n) { n.remove(); if (opened) toast('The entries saved on this tablet are open again.'); }
      // R52: the queue opened late: the tablet can store entries after all (the start screen's alert goes) and the count is read again
      if (opened) { S.durable = true; const a = $('noStore'); if (a) a.remove(); renderOutboxCount(); }
      return;
    }
    if (n) n.remove();
    if (!otherWindow) {
      document.body.prepend(el('div', { id: 'dbBlocked', class: 'note', role: 'status', style: 'margin:0;border-radius:0' },
        el('p', { text: 'Opening saved entries. Keep the data on this tablet.' })));
      return;
    }
    // R53 (Fable UI/UX F03): numbered steps in a strong alert, at the top of the page AND in the (otherwise empty) app area
    document.body.prepend(el('div', { id: 'dbBlocked', class: 'note bad', role: 'alert', style: 'margin:0;border-radius:0' },
      el('p', {}, el('strong', { text: 'The register is still waiting to open the saved entries. Another register window may be updating them.' })),
      el('ol', {}, el('li', { text: 'Close every other tab or window of the register on this tablet.' }), el('li', { text: 'Close the register and open it again, then press Try again.' }),
        el('li', { text: 'Do not clear the browser\'s data for this site: the saved entries stay on the tablet.' })),
      el('button', { type: 'button', class: 'btn primary', text: 'Try again', onclick: () => location.reload() })));
  });
  // B14 (Astra H2): a new version of the offline app could not be saved (a file was refused): which file and why; the tablet keeps
  // the version it had
  if ('serviceWorker' in navigator) navigator.serviceWorker.addEventListener('message', e => {
    const d = e.data; if (!d || d.type !== 'qr-install-failed') return;
    offlineCue().catch(() => { });
    toast(T(navigator.serviceWorker.controller ? 'The offline copy of version {0} was not saved: file {1} ({2}). The tablet keeps the version it had. "About this tablet" can repair it.'
      : 'The offline copy of version {0} was not saved: file {1} ({2}). No offline copy is saved on this tablet yet. "About this tablet" can repair it.', d.build || '?', d.file || '?', whyFile(d)));
  });
  setNet(navigator.onLine);
  S.session = loadSession();
  if (S.session && S.session.token) start(); else showLogin('');
})();
