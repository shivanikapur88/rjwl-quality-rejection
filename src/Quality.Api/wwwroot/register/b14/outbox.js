// The tablet's outbox: every entry is saved on the tablet (IndexedDB) BEFORE it is sent, under a durable id chosen here.
// It is sent with that same id until the server confirms it; the server answers a repeat of the same id and content with
// "already submitted", so a lost answer never makes a second entry. An entry belongs to the person who saved it, on the
// server it was saved for, and to their shift (visit): it is shown and sent only while that person is signed in to that
// server. Nothing else (no report, no other person's entries) is kept on the tablet.
//
// B3 (Astra H6): there is NO memory fallback. When the tablet cannot store an entry, saving fails and says so; the screen
// keeps the values and the entry is not recorded anywhere until a save succeeds. B3 (Astra M5): the person's shift context
// (station, machines, punch lists) is kept per person for at most 16 hours, so a reload while offline can carry on.
'use strict';
const Outbox = (() => {
  // B9 (Astra H1): version 3. Opening it closes every connection of an earlier version of this app (they close on versionchange) and
  // they can never open the database again (VersionError): a tab still running an older app cannot save, correct or send from this
  // tablet's queue once this version has opened it, so an old correction form left open cannot add a second correction.
  // B10 (Astra H1): version 4. Entries an earlier version (B8 or older, database version 1 or 2) left on the tablet are kept as they
  // are and marked held:'inherited' in the upgrade: they are never sent on their own (two corrections of one entry made by B7 and B8
  // screens look like two ordinary entries); the operator or the Quality Manager checks each, then sends or discards it.
  // B11 (Astra H1): version 5. A tablet whose queue was opened once by B9 (database version 3) holds older entries that B9 did not
  // mark: their origin cannot be proved. So EVERY entry on the tablet when this version first opens it (database version 1 to 4)
  // is held for a person to check (Send, Correct or Discard), whatever app saved it; nothing is sent on its own. Entries saved
  // from now on carry origin: 11.
  // B13 (Astra H1): version 6. B11 and B12 both used version 5, so an entry a B11 screen saved (origin 11, not held) was never held
  // when B12 opened the queue, and a B11 tab left open kept writing to it. Version 6 holds EVERY entry on the tablet in the upgrade
  // transaction (database version 1 to 5, whichever app saved it), and the upgrade closes every older connection: a B11 or B12 tab
  // left open can no longer open the queue (VersionError), so it cannot save after the cutover inventory. Each release that changes
  // what the tablet keeps raises this version. Entries saved from now on carry origin: 13.
  // B14: version 7 (origin 14), the same rule: every entry left by versions 1 to 6 is held in the upgrade, and a B13 tab left open
  // (or a wholly cached B13 app) can no longer open the queue.
  const DB = 'qr-register', STORE = 'outbox', CTX = 'context', CLOSING = 'closing', VERSION = 7, ORIGIN = 14;
  // B12 (Astra H1): the register's files are one version. A tablet whose update stopped part-way (a worker supplying its saved copy of
  // one file) could run a newer screen over an older queue file. This file names its build; the screen attaches with ITS build, and
  // until a screen of the same build has attached, the queue is never opened (nothing is read, upgraded, changed or sent). A screen
  // of another version (older or newer) therefore cannot use this file, and the newer screen refuses an older file (register.js).
  // B13 (Astra H2): the files are also named after their build (b13/…), so a page loads one build only; this check stays.
  const BUILD = 'B14';
  let attached = false;
  const attach = b => (attached = b === BUILD);
  // B10 (Astra H2): a Close's mark has no time limit. It is removed by its own Close (endClose), taken over by a later Close once the
  // first one's tab is gone (its Web Lock is free), or resolved against the server by a save (see register.js).
  const CLOSED_KEY = owner => owner + '|closed', CLOSED_KEEP = 20;
  const CONTEXT_HOURS = 16;
  let dbPromise = null;
  let outdated = false; const outdatedFns = [];
  const notifyOutdated = () => outdatedFns.forEach(f => { try { f(); } catch { } });
  /** B9 (Astra H1): fn runs when a newer version of the app takes over the tablet's queue (this page must then be reloaded). */
  const onOutdated = fn => { outdatedFns.push(fn); if (outdated) fn(); };
  // Keep a single open request after the UI timeout. Only IndexedDB's blocked event identifies another connection.
  const BLOCKED_MS = 4000;
  let pending = null, blockedNow = false, blockedByWindow = false;
  const blockedFns = [];
  // R53 (Astra M3): every opening of the queue is announced (opened = true), also when no wait was shown before it: a first open
  // that failed and a retry that succeeded at once must clear the screen's "cannot store" alert
  function setBlocked(waiting, opened = false, otherWindow = false) {
    if (blockedNow === waiting && blockedByWindow === otherWindow && !opened) return;
    blockedNow = waiting;
    blockedByWindow = otherWindow;
    blockedFns.forEach(fn => { try { fn(waiting, opened, otherWindow); } catch { } });
  }
  const onBlocked = fn => { blockedFns.push(fn); if (blockedNow) fn(true, false, blockedByWindow); };
  const blockedError = () => { const e = new Error('The register is still waiting to open the saved entries.'); e.blocked = true; return e; };

  function open() {
    if (!attached) { const e = new Error('The register\'s files on this tablet are not all the same version.'); e.mismatch = true; return Promise.reject(e); }
    if (dbPromise) return dbPromise;
    if (pending) return Promise.reject(blockedError());   // B14 (Astra M3): the one upgrade request is still waiting
    let settled = false, timer = null, otherWindow = false;
    dbPromise = new Promise((resolve, reject) => {
      let req;
      try { req = indexedDB.open(DB, VERSION); } catch (e) { reject(e); return; }
      // A request queued behind another pending upgrade may never get its own
      // blocked event. Bound the caller's wait while retaining this request.
      pending = req;
      timer = setTimeout(() => { settled = true; setBlocked(true, false, otherWindow); reject(blockedError()); }, BLOCKED_MS);
      req.onblocked = () => {
        otherWindow = true;
        if (settled) setBlocked(true, false, true);
      };
      req.onupgradeneeded = ev => {
        otherWindow = false;
        if (settled) setBlocked(true);
        const db = req.result;
        if (!db.objectStoreNames.contains(STORE)) {
          const s = db.createObjectStore(STORE, { keyPath: 'id' });
          s.createIndex('owner', 'owner', { unique: false });
        }
        if (!db.objectStoreNames.contains(CTX)) db.createObjectStore(CTX, { keyPath: 'owner' });
        if (!db.objectStoreNames.contains(CLOSING)) db.createObjectStore(CLOSING, { keyPath: 'owner' });
        // B10 (Astra H1) / B11 (Astra H1) / B13 (Astra H1): every entry an older version saved is held for a person to check
        // (nothing is merged, changed or dropped), whichever version (B8 to B12) last opened the queue, in this upgrade transaction
        if (ev.oldVersion > 0 && ev.oldVersion < VERSION) {
          const cur = req.transaction.objectStore(STORE).openCursor();
          cur.onsuccess = () => {
            const c = cur.result; if (!c) return;
            const it = c.value;
            if (!it.held) { it.held = 'inherited'; it.inheritedFrom = ev.oldVersion; it.rev = it.rev || newId(); c.update(it); }
            c.continue();
          };
        }
      };
      req.onsuccess = () => {
        const db = req.result; clearTimeout(timer); pending = null;
        db.onversionchange = () => { db.close(); dbPromise = null; outdated = true; notifyOutdated(); };
        // B14 (Astra M3): the other window let go after the wait ended: the queue is open now, for the next call
        if (settled) dbPromise = Promise.resolve(db); else { settled = true; resolve(db); }
        setBlocked(false, true);
      };
      // B9 (Astra H1): a newer version of the app opened the tablet's queue: this page is out of date and must be reloaded
      req.onerror = () => {
        clearTimeout(timer); pending = null; setBlocked(false);
        if (req.error && req.error.name === 'VersionError') { outdated = true; notifyOutdated(); }
        if (!settled) { settled = true; reject(req.error); }
      };
    });
    const p = dbPromise;
    p.catch(() => { if (dbPromise === p) dbPromise = null; });   // the next call tries again (storage may come back)
    return p;
  }

  /** True when entries survive closing the app (IndexedDB works). */
  async function durable() { try { await open(); return true; } catch { return false; } }

  /** One IndexedDB transaction over the given stores. Rejects when the tablet cannot store (never pretends to have saved). */
  async function tx(stores, mode, fn) {
    const db = await open();
    return new Promise((resolve, reject) => {
      let t;
      try { t = db.transaction(stores, mode); } catch (e) { reject(e); return; }
      let out;
      Promise.resolve(fn(...[].concat(stores).map(n => t.objectStore(n)))).then(v => { out = v; }, e => { try { t.abort(); } catch { } reject(e); });
      t.oncomplete = () => resolve(out);
      t.onerror = () => reject(t.error);
      t.onabort = () => reject(t.error || new Error('aborted'));
    });
  }
  const req = r => new Promise((res, rej) => { r.onsuccess = () => res(r.result); r.onerror = () => rej(r.error); });

  /** owner = server origin + user id: entries never cross people or servers. */
  const ownerKey = userId => location.origin + '|' + userId;

  const put = item => tx(STORE, 'readwrite', s => req(s.put(item)));
  const get = id => tx(STORE, 'readonly', s => req(s.get(id)));
  const del = id => tx(STORE, 'readwrite', s => req(s.delete(id)));
  /** B3 (Astra H5): a corrected entry replaces the refused one in ONE transaction: never both, never neither.
   *  B8 (Astra H2): only while the refused entry is still there, still refused and still the revision the form was opened on
   *  (its savedAt); otherwise nothing is written and the promise resolves false (the correction was already saved, or the entry
   *  changed). Resolves true when the correction replaced it. */
  //  B9 (Astra H1): a correction made under a new number because the old one was retired names the number it replaces
  //  (item.replaces), so the server keeps at most one correction of a retired number. B9 (Astra H3): refused (closingError) while
  //  the entry's shift is being handed over in another tab.
  //  B10 (Astra M1): a correction of a correction keeps the ORIGINAL number (item.replaces, the root) and names the retired
  //  intermediate number it replaces now (item.attempt); the server links both to this one entry, so the original keeps exactly one
  //  correction however often it is corrected again. B10 (Astra M2): the revision is the record's own token (rev), never a clock.
  function replace(oldId, item, revision, pastMark) {
    return tx([STORE, CLOSING], 'readwrite', (s, c) => closingCheck(c, item, pastMark).then(() => new Promise((resolve, reject) => {
      const g = s.get(oldId);
      g.onerror = () => reject(g.error);
      g.onsuccess = () => {
        const old = g.result;
        if (!old || old.state !== 'refused' || old.owner !== item.owner || (revision !== undefined && revOf(old) !== revision)) { resolve(false); return; }
        if (oldId !== item.id) {
          s.delete(oldId);
          if (old.replaces) { item.replaces = old.replaces; if (old.retired) item.attempt = oldId; }
          else if (old.retired) item.replaces = oldId;
        } else if (old.replaces) { item.replaces = old.replaces; if (old.attempt) item.attempt = old.attempt; }
        const w = s.put(Object.assign(item, { origin: ORIGIN }));
        w.onerror = () => reject(w.error);
        w.onsuccess = () => resolve(true);
      };
    })));
  }
  /** B10 (Astra M2): the revision a card or form was opened on: the record's own token (savedAt only for a record without one). */
  const revOf = it => it.rev || it.savedAt;
  // A handover covers every station in one shop on this date and shift. Older punches
  // only carry a station code. If its shop is unknown, keep it in the count.
  function belongsToHandover(item, productionDate, shiftCode, shopId, stations) {
    if (item.state === 'refused' && !item.held && !item.ambiguous && item.code === 'offline_expired') return false;
    if (item.productionDate !== productionDate || item.shiftCode !== shiftCode) return false;
    const itemShop = item.shopId ?? stations?.find(s => s.code === item.stationCode)?.shopId;
    return shopId == null || itemShop == null || itemShop === shopId;
  }
  /** B9 (Astra H3): rejects (err.closing, err.mark) while the person's shift of this item is marked as being closed. B10 (Astra H2):
   *  the mark has no time limit; pastMark is the token of a mark the caller resolved with the server (its Close is over and the shift
   *  is still open), and only that mark is passed. B10 (Astra H3): a NEW entry of a stint this tablet handed over is refused
   *  (err.handedOver): a form left open across the handover never saves into the next stint. */
  function closingCheck(c, item, pastMark, isNew) {
    return req(c.get(item.owner)).then(m => {
      if (m && belongsToHandover(item, m.productionDate, m.shiftCode, m.shopId) && !(pastMark && m.token === pastMark)) {
        const e = new Error('closing'); e.closing = true; e.mark = markOf(m); throw e;
      }
      if (!isNew || item.visit === null || item.visit === undefined) return;
      return req(c.get(CLOSED_KEY(item.owner))).then(x => {
        if (x && (x.visits || []).includes(item.visit)) { const e = new Error('handed over'); e.handedOver = true; throw e; }
      });
    });
  }
  /** B9 (Astra H3): saves a NEW entry, in one transaction with the check that its shift is not being handed over in another tab. */
  //  B11 (Astra H1): the entry carries the version that saved it (origin), so a later upgrade can tell it from an inherited one.
  // The draft receipt and outbox entry commit together. Keep the receipt after
  // sync so that another tab with a copy of sessionStorage cannot replay it.
  const draftKey = (owner, id) => owner + '|draft|' + id;
  const draftState = (owner,id) => tx(CTX,'readonly', c => req(c.get(draftKey(owner,id))));
  const holdRows = async (c,owner) => {
    const prefix = draftKey(owner,'');
    const rows = await req(c.getAll(IDBKeyRange.bound(prefix,prefix+'\uffff')));
    return rows.filter(row=>row.hold).map(row=>({...row,id:row.owner.slice(prefix.length)}));
  };
  const pendingHolds = owner => tx(CTX,'readonly',c=>holdRows(c,owner));
  const holdDraft = (owner,id,body,revision) => tx([CTX,CLOSING],'readwrite',async (c,closing) => {
    if (await req(closing.get(owner))) throw Error('closing');
    const key = draftKey(owner,id), prior = await req(c.get(key));
    if (prior) return prior;
    const state = {owner:key,hold:body,revision};
    await req(c.add(state));
    return state;
  });
  // Only release a definite refusal of this exact request. A lost
  // receipt must keep its identity for idempotent retry in either tab.
  const releaseRefusedHold = (owner,id,requestId) => tx(CTX,'readwrite',async c => {
    const key = draftKey(owner,id), state = await req(c.get(key));
    if (state?.hold?.id === requestId) await req(c.delete(key));
  });
  const finishDraft = (owner,id) => tx(CTX,'readwrite',async c=>{
    const key=draftKey(owner,id), row=await req(c.get(key));
    return req(c.put({owner:key,done:true,revision:row?.revision}));
  });
  const save = (item, pastMark) => tx([STORE, CLOSING, CTX], 'readwrite', async (s, c, k) => {
    await closingCheck(c, item, pastMark, true);
    if (item.draftId) {
      const key = draftKey(item.owner, item.draftId);
      if (await req(k.get(key))) throw Object.assign(new Error('Draft consumed'), { consumed:true });
      await req(k.add({owner:key,done:true,revision:item.draftRevision}));
    }
    return req(s.add(Object.assign(item, {origin:ORIGIN})));
  });
  /** B9 (Astra H3): the start of "Close my shift", in ONE transaction: count this person's entries of the shift on the tablet; when
   *  there are none, mark the shift as being closed (saves of it in any tab are then refused until endClose). Resolves {left} (the
   *  count; no mark when it is not zero) and the mark's token. Rejects when the tablet cannot read its queue.
   *  B10 (Astra H2): a mark already there (another Close of this person) is never overwritten: {busy, mark} is returned, unless the
   *  caller takes over exactly that mark (takeOver = its token: its Close is known to be over, its tab gone). */
  //  B11 (Astra H3, H4): the mark is the Close's durable record: its token is the Close's own number (sent to the server), and it
  //  keeps the stint the Close is for (visit). It stays until that Close is settled: answered, or settled with the server.
  //  B13 (Astra M1): the mark also keeps the shop, so the Close's receipt is checked against all it asked for.
  function beginClose(owner, productionDate, shiftCode, takeOver, visit, shopId, shopLabel, stations) {
    return tx([STORE, CLOSING, CTX], 'readwrite', (s, c, drafts) => req(c.get(owner)).then(async m => {
      if ((await holdRows(drafts,owner)).length) return {pendingHold:true};
      if (m && !(takeOver && m.token === takeOver)) return { busy: true, mark: markOf(m), left: null, token: null };
      if (m) return { left: 0, token: m.token, mark: markOf(m), resumed: true };   // the same Close, taken over: sent again under its number
      return req(s.index('owner').getAll(owner)).then(all => {
        const left = (all || []).filter(o => belongsToHandover(o, productionDate, shiftCode, shopId, stations)).length;
        if (left) return { left, token: null };
        const token = newId();
        const mark = { owner, productionDate, shiftCode, at: new Date().toISOString(), token, visit: visit === undefined ? null : visit, shopId: shopId === undefined ? null : shopId, shopLabel: shopLabel || null };
        return req(c.put(mark)).then(() => ({ left: 0, token, mark: markOf(mark) }));
      });
    }));
  }
  const markOf = m => ({ token: m.token, at: m.at, productionDate: m.productionDate, shiftCode: m.shiftCode, visit: m.visit === undefined ? null : m.visit, shopId: m.shopId === undefined ? null : m.shopId, shopLabel: m.shopLabel || null });
  /** Removes this Close's mark (only its own). B10 (Astra H3): closedVisit, when given, is the stint this Close handed over: new
   *  entries of it are refused on this tablet from now on (in the same transaction as the mark is removed). */
  //  R54 (Astra H3): in the same transaction, the shift context kept for an offline reload stops naming the handed-over stint as
  //  open, so a reload with no network after the Close never offers it for punching again.
  const endClose = (owner, token, closedVisit) => tx([CLOSING, CTX], 'readwrite', (c, k) => req(c.get(owner)).then(m => {
    const done = m && m.token === token ? req(c.delete(owner)) : null;
    if (closedVisit === null || closedVisit === undefined) return done;
    return req(c.get(CLOSED_KEY(owner))).then(x => {
      const visits = ((x && x.visits) || []).filter(v => v !== closedVisit).concat([closedVisit]).slice(-CLOSED_KEEP);
      return req(c.put({ owner: CLOSED_KEY(owner), visits }));
    }).then(() => req(k.get(owner))).then(row => {
      const ctx = row && row.value && row.value.ctx;
      if (!ctx || !ctx.openShift || ctx.openShift.id !== closedVisit) return;
      return req(k.put(Object.assign({}, row, { value: Object.assign({}, row.value, { ctx: Object.assign({}, ctx, { openShift: null }) }) })));
    });
  }));
  /** R54 (Astra H1, H3): the stints this tablet handed over for this person (the newest last). */
  const closedVisits = owner => tx(CLOSING, 'readonly', c => req(c.get(CLOSED_KEY(owner)))).then(x => (x && x.visits) || []);
  /** B10 (Astra H2): this person's Close mark, if any (for the handover screen and a save that found it). */
  // Serialize local draft edits with beginClose and endClose. The callback
  // runs synchronously while this owner’s durable Close record is locked.
  const guardDraft = (owner, change, id, visit) => tx([CLOSING,CTX], 'readwrite', async (c,k) => {
    const m=await req(c.get(owner));
    const state=id ? await req(k.get(draftKey(owner,id))) : null;
    // Read the durable end marker in the same transaction as the pending
    // marker. A failed localStorage write must never reopen an attendance.
    const history=visit ? await req(c.get(CLOSED_KEY(owner))) : undefined;
    if (history !== undefined && (!Array.isArray(history?.visits) ||
        history.visits.some(x=>typeof x!=='string' || !x))) throw new Error('Unreadable attendance history');
    return change(m ? markOf(m) : null,state,!!history?.visits.includes(visit));
  });
  const closeMark = owner => tx(CLOSING, 'readonly', c => req(c.get(owner))).then(m => m ? markOf(m) : null);
  /** B9 (Astra H2): discards a refused entry only if it is still the refused revision the person was shown (same owner, same
   *  revision, still refused), in one transaction. Resolves true when it was removed, false when it changed (corrected, sent again).
   *  B10 (Astra H1): an inherited entry held for checking is discarded the same way (it need not be refused). */
  function discard(id, revision, owner) {
    return tx(STORE, 'readwrite', s => req(s.get(id)).then(it => {
      if (!it || it.owner !== owner || !(it.state === 'refused' || it.held) || revOf(it) !== revision) return false;
      return req(s.delete(id)).then(() => true);
    }));
  }
  /** B9 (Astra H2): "Send again" of a refused entry: only that refused revision is put back in the queue, as stored (never a copy
   *  from the screen). Resolves true, or false when it changed. B10 (Astra H1): also "Send" of an inherited entry once a person
   *  checked it (it is sent as stored, under its own number). B10 (Astra M2): the record gets a new revision token. */
  function requeue(id, revision, owner) {
    return tx(STORE, 'readwrite', s => req(s.get(id)).then(it => {
      if (!it || it.owner !== owner || !(it.state === 'refused' || it.held) || revOf(it) !== revision) return false;
      if (it.held) { it.checkedAt = new Date().toISOString(); delete it.held; }
      Object.assign(it, { state: it.state === 'refused' ? 'saved' : it.state, lastError: null, code: null, rev: newId() });
      return req(s.put(it)).then(() => true);
    }));
  }
  /** B8 (Astra H2): the ONE number under which a refused entry is corrected, made once and kept on the entry, so that two forms
   *  opened on it (two tabs) save under the same number. Resolves null when the entry is gone or no longer refused. */
  function replacementId(id) {
    return tx(STORE, 'readwrite', s => new Promise((resolve, reject) => {
      const g = s.get(id);
      g.onerror = () => reject(g.error);
      g.onsuccess = () => {
        const it = g.result;
        if (!it || it.state !== 'refused') { resolve(null); return; }
        if (it.replacementId) { resolve(it.replacementId); return; }
        it.replacementId = newId();
        const w = s.put(it);
        w.onerror = () => reject(w.error);
        w.onsuccess = () => resolve(it.replacementId);
      };
    }));
  }
  /** B8 (Astra H1): records on a refused entry that the server settled its number (retired, or held by another entry), in one
   *  transaction, only while it is still that refused revision. Resolves the entry, or null. */
  function markSettled(id, revision, how) {
    return tx(STORE, 'readwrite', s => new Promise((resolve, reject) => {
      const g = s.get(id);
      g.onerror = () => reject(g.error);
      g.onsuccess = () => {
        const it = g.result;
        if (!it || it.state !== 'refused' || revOf(it) !== revision) { resolve(null); return; }
        if (how === 'retired') it.retired = true; else { it.code = 'receipt_mismatch'; it.settled = true; }
        const w = s.put(it);
        w.onerror = () => reject(w.error);
        w.onsuccess = () => resolve(it);
      };
    }));
  }

  /** B7 (Astra M2): claims an entry for sending, in ONE read-write transaction: read it, check no other tab claimed it less than
   *  claimMs ago, mark it "awaiting" and uncertain (an earlier send's unknown outcome is returned as priorUnknown), count the
   *  attempt and write the claim. Two tabs can never both claim it, with or without Web Locks. Resolves null when the entry is
   *  gone, {busy, by, at, locks} when another tab holds a fresh claim, else {item, priorUnknown}. locks: this tab holds its own
   *  Web Lock for as long as it lives, so another tab can tell whether it is still open. stale: {tab, at} of a claim found to
   *  belong to a closed tab (its lock is gone); exactly that claim may be taken over. */
  function claim(id, tab, claimMs, stale = null, locks = false) {
    return tx(STORE, 'readwrite', s => new Promise((resolve, reject) => {
      const g = s.get(id);
      g.onerror = () => reject(g.error);
      g.onsuccess = () => {
        const it = g.result;
        if (!it || it.state === 'refused' || it.held) { resolve(null); return; }   // B10 (Astra H1): an inherited entry waits for a person
        const at = it.sending ? Date.parse(it.sending.at) : NaN;
        // a claim of another tab within claimMs either way (a clock moved back still counts as recent)
        const mine = !it.sending || it.sending.tab === tab, old = !(Math.abs(Date.now() - at) < claimMs);
        const closed = !!(stale && it.sending && stale.tab === it.sending.tab && stale.at === it.sending.at);
        if (!mine && !old && !closed) { resolve({ busy: true, by: it.sending.tab, at: it.sending.at, locks: !!it.sending.locks }); return; }
        const priorUnknown = !!it.uncertain;
        const now = new Date().toISOString();
        // B8 (Astra M1): each claim carries its own attempt token; only the send that holds it may complete the entry
        const token = newId();
        Object.assign(it, { state: 'awaiting', uncertain: true, attempts: (it.attempts || 0) + 1, lastTry: now, sending: { tab, at: now, locks: !!locks, token } });
        const w = s.put(it);
        w.onerror = () => reject(w.error);
        w.onsuccess = () => resolve({ item: it, priorUnknown, token });
      };
    }));
  }
  /** B7 (Astra M2): changes a claimed entry after its send, in ONE read-write transaction. B8 (Astra M1): only while the entry still
   *  carries this send's own claim (its attempt token): an entry another send completed, settled or claimed since (its claim is
   *  then empty or another one) is never changed by a late answer. fn changes the stored copy; resolves the copy, or null. */
  function update(id, token, fn) {
    return tx(STORE, 'readwrite', s => new Promise((resolve, reject) => {
      const g = s.get(id);
      g.onerror = () => reject(g.error);
      g.onsuccess = () => {
        const it = g.result;
        if (!it || !it.sending || !token || it.sending.token !== token) { resolve(null); return; }
        fn(it);
        const w = s.put(it);
        w.onerror = () => reject(w.error);
        w.onsuccess = () => resolve(it);
      };
    }));
  }

  async function forOwner(owner) {
    const all = await tx(STORE, 'readonly', s => req(s.index('owner').getAll(owner)));
    return (all || []).sort((a, b) => a.savedAt.localeCompare(b.savedAt));
  }
  /** B9 (Astra M3): this person's and other people's waiting entries, counted from ONE read of the queue. */
  async function counts(owner) {
    const all = await tx(STORE, 'readonly', s => req(s.getAll()));
    const here = (all || []).filter(x => x.owner && x.owner.startsWith(location.origin + '|'));
    // B11 (Astra L2): entries held for a person to check are counted apart: they wait for a person, not for the network
    let mine = 0, others = 0, mineExpired = 0, othersExpired = 0;
    for (const x of here) {
      if (x.state === 'refused' && !x.held && !x.ambiguous && x.code === 'offline_expired') {
        if (x.owner === owner) mineExpired++; else othersExpired++;
      } else if (x.owner === owner) mine++; else others++;
    }
    return { mine, others, mineExpired, othersExpired,
      othersHeld: here.filter(x => x.owner !== owner && x.held).length, held: here.filter(x => x.held).length };
  }
  /** How many entries of OTHER people wait on this tablet (count only: their contents are never shown). */
  async function othersCount(owner) {
    const all = await tx(STORE, 'readonly', s => req(s.getAll()));
    return (all || []).filter(x => x.owner !== owner && x.owner.startsWith(location.origin + '|')).length;
  }

  /** The person's shift context for an offline reload (M5). Kept per person; expires after 16 hours. */
  const putContext = (owner, value) => tx(CTX, 'readwrite', s => req(s.put({ owner, savedAt: new Date().toISOString(), value })));
  async function getContext(owner) {
    const row = await tx(CTX, 'readonly', s => req(s.get(owner)));
    if (!row) return null;
    if (Date.now() - Date.parse(row.savedAt) > CONTEXT_HOURS * 3600 * 1000) { await delContext(owner).catch(() => { }); return null; }
    return row;
  }
  const delContext = owner => tx(CTX, 'readwrite', s => req(s.delete(owner)));

  /** A new durable id for an entry (RFC 4122 version 4). */
  function newId() {
    if (crypto.randomUUID) return crypto.randomUUID();
    const b = crypto.getRandomValues(new Uint8Array(16)); b[6] = (b[6] & 0x0f) | 0x40; b[8] = (b[8] & 0x3f) | 0x80;
    const hx = [...b].map(x => x.toString(16).padStart(2, '0')).join('');
    return `${hx.slice(0, 8)}-${hx.slice(8, 12)}-${hx.slice(12, 16)}-${hx.slice(16, 20)}-${hx.slice(20)}`;
  }

  /** B12 (Astra M2): the cutover inventory: every entry held for a person to check, of every person on this server, read offline
   *  without signing in. Only what the reconciliation needs (number, person's id, when, action, place, day, shift, machine, model,
   *  die, quantity, the version it came from); never remarks or names. */
  //  B13 (Astra M4): the quantity with its unit (rework is counted in operations), and the details that tell two entries apart for
  //  the duplicate decision: rework stage and operation, reject category and defect, transfer route, WIP location, leak-test wheel
  //  and result. These are catalogue values and codes, never remarks or names.
  const QTY = [['quantity', 'pieces'], ['produced', 'pieces'], ['countedQuantity', 'pieces'], ['operations', 'operations']];
  const DETAIL = { Rework: ['reworkStage', 'reworkOperation', 'defect'], Rejection: ['category', 'defect'], Transfer: ['fromLocation', 'toLocation'], WipCount: ['wipLocation', 'wipBoundary'], LeakTest: ['wheelId', 'castingDate', 'leakResult'] };
  async function inventory() {
    const all = await tx(STORE, 'readonly', s => req(s.getAll()));
    const val = v => v !== undefined && v !== null && v !== '';
    return (all || []).filter(x => x.held && x.owner && x.owner.startsWith(location.origin + '|')).sort((a, b) => String(a.savedAt).localeCompare(String(b.savedAt))).map(x => {
      const p = x.payload || {}, q = QTY.find(([k]) => val(p[k]));
      return { id: x.id, user: x.owner.slice(location.origin.length + 1), savedAt: x.savedAt, kind: x.kind, station: x.stationCode, date: x.productionDate, shift: x.shiftCode,
        machineId: p.machineId === undefined ? null : p.machineId, modelId: p.modelId === undefined ? null : p.modelId, dieId: p.dieId === undefined ? null : p.dieId,
        qty: q ? p[q[0]] : null, unit: q ? q[1] : null, details: (DETAIL[x.kind] || []).filter(k => val(p[k])).map(k => String(p[k])),
        from: x.inheritedFrom || null, state: x.state };
    });
  }
  /** B11 (cutover checklist): the tablet database's version, read without upgrading it. */
  //  B14 (Astra M3): never waits behind an upgrade that is blocked, and answers within 3 s (null: not known now)
  const dbVersion = () => pending ? Promise.resolve(null) : new Promise(res => {
    let r, t = setTimeout(() => res(null), 3000);
    const done = v => { clearTimeout(t); res(v); };
    try { r = indexedDB.open(DB); } catch { done(null); return; }
    r.onsuccess = () => { const v = r.result.version; r.result.close(); done(v); }; r.onerror = () => done(null); r.onblocked = () => done(null);
  });
  const isBlocked = () => blockedNow;
  /** R53 (Fable UI/UX F14): a newer version of the app took over the queue: this page can no longer save. */
  const isOutdated = () => outdated;
  return { BUILD, VERSION, attach, onBlocked, isBlocked, isOutdated, inventory, dbVersion, durable, put, save, draftState, pendingHolds, holdDraft, releaseRefusedHold, finishDraft, get, del, discard, requeue, belongsToHandover, beginClose, endClose, closeMark, guardDraft, revOf, onOutdated, replace, replacementId, markSettled, claim, update, forOwner, othersCount, counts, ownerKey, newId, putContext, getContext, delContext, closedVisits, CONTEXT_HOURS };
})();
