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
  const DB = 'qr-register', STORE = 'outbox', CTX = 'context', VERSION = 2;
  const CONTEXT_HOURS = 16;
  let dbPromise = null;

  function open() {
    if (dbPromise) return dbPromise;
    dbPromise = new Promise((resolve, reject) => {
      let req;
      try { req = indexedDB.open(DB, VERSION); } catch (e) { reject(e); return; }
      req.onupgradeneeded = () => {
        const db = req.result;
        if (!db.objectStoreNames.contains(STORE)) {
          const s = db.createObjectStore(STORE, { keyPath: 'id' });
          s.createIndex('owner', 'owner', { unique: false });
        }
        if (!db.objectStoreNames.contains(CTX)) db.createObjectStore(CTX, { keyPath: 'owner' });
      };
      req.onsuccess = () => { const db = req.result; db.onversionchange = () => { db.close(); dbPromise = null; }; resolve(db); };
      req.onerror = () => reject(req.error);
      req.onblocked = () => reject(new Error('blocked'));
    });
    dbPromise.catch(() => { dbPromise = null; });   // the next call tries again (storage may come back)
    return dbPromise;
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
  function replace(oldId, item, revision) {
    return tx(STORE, 'readwrite', s => new Promise((resolve, reject) => {
      const g = s.get(oldId);
      g.onerror = () => reject(g.error);
      g.onsuccess = () => {
        const old = g.result;
        if (!old || old.state !== 'refused' || (revision !== undefined && old.savedAt !== revision)) { resolve(false); return; }
        if (oldId !== item.id) s.delete(oldId);
        const w = s.put(item);
        w.onerror = () => reject(w.error);
        w.onsuccess = () => resolve(true);
      };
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
        if (!it || it.state !== 'refused' || it.savedAt !== revision) { resolve(null); return; }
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
        if (!it || it.state === 'refused') { resolve(null); return; }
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

  return { durable, put, get, del, replace, replacementId, markSettled, claim, update, forOwner, othersCount, ownerKey, newId, putContext, getContext, delContext, CONTEXT_HOURS };
})();
