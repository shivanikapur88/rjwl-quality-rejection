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
  /** B3 (Astra H5): a corrected entry replaces the refused one in ONE transaction: never both, never neither. */
  const replace = (oldId, item) => tx(STORE, 'readwrite', s => { s.delete(oldId); return req(s.put(item)); });   // both requests in order, one commit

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

  return { durable, put, get, del, replace, forOwner, othersCount, ownerKey, newId, putContext, getContext, delContext, CONTEXT_HOURS };
})();
