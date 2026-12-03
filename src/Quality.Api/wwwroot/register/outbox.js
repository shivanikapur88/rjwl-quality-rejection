// The tablet's outbox: every entry is saved on the tablet (IndexedDB) BEFORE it is sent, under a durable id chosen here.
// It is sent with that same id until the server confirms it; the server answers a repeat of the same id and content with
// "already submitted", so a lost answer never makes a second entry. An entry belongs to the person who saved it, on the
// server it was saved for, and to their shift (visit): it is shown and sent only while that person is signed in to that
// server. Nothing else (no report, no other person's entries) is kept on the tablet.
'use strict';
const Outbox = (() => {
  const DB = 'qr-register', STORE = 'outbox', VERSION = 1;
  let dbPromise = null, memory = null;   // memory: only when this browser cannot keep data (then the page says so)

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
      };
      req.onsuccess = () => resolve(req.result);
      req.onerror = () => reject(req.error);
      req.onblocked = () => reject(new Error('blocked'));
    }).catch(e => { memory = new Map(); throw e; });
    return dbPromise;
  }

  /** True when entries survive closing the app (IndexedDB works). */
  async function durable() { try { await open(); return true; } catch { return false; } }

  async function tx(mode, fn) {
    let db;
    try { db = await open(); } catch { return fn(null); }
    return new Promise((resolve, reject) => {
      const t = db.transaction(STORE, mode); const s = t.objectStore(STORE); let out;
      Promise.resolve(fn(s)).then(v => { out = v; });
      t.oncomplete = () => resolve(out);
      t.onerror = () => reject(t.error);
      t.onabort = () => reject(t.error || new Error('aborted'));
    });
  }
  const req = r => new Promise((res, rej) => { r.onsuccess = () => res(r.result); r.onerror = () => rej(r.error); });

  /** owner = server origin + user id: entries never cross people or servers. */
  const ownerKey = userId => location.origin + '|' + userId;

  async function put(item) {
    return tx('readwrite', s => s ? req(s.put(item)) : (memory.set(item.id, structuredClone(item)), item.id));
  }
  async function get(id) {
    return tx('readonly', s => s ? req(s.get(id)) : memory.get(id));
  }
  async function del(id) {
    return tx('readwrite', s => s ? req(s.delete(id)) : memory.delete(id));
  }
  async function forOwner(owner) {
    const all = await tx('readonly', s => s ? req(s.index('owner').getAll(owner)) : [...memory.values()].filter(x => x.owner === owner));
    return (all || []).sort((a, b) => a.savedAt.localeCompare(b.savedAt));
  }
  /** How many entries of OTHER people wait on this tablet (count only: their contents are never shown). */
  async function othersCount(owner) {
    const all = await tx('readonly', s => s ? req(s.getAll()) : [...memory.values()]);
    return (all || []).filter(x => x.owner !== owner && x.owner.startsWith(location.origin + '|')).length;
  }

  /** A new durable id for an entry (RFC 4122 version 4). */
  function newId() {
    if (crypto.randomUUID) return crypto.randomUUID();
    const b = crypto.getRandomValues(new Uint8Array(16)); b[6] = (b[6] & 0x0f) | 0x40; b[8] = (b[8] & 0x3f) | 0x80;
    const hx = [...b].map(x => x.toString(16).padStart(2, '0')).join('');
    return `${hx.slice(0, 8)}-${hx.slice(8, 12)}-${hx.slice(12, 16)}-${hx.slice(16, 20)}-${hx.slice(20)}`;
  }

  return { durable, put, get, del, forOwner, othersCount, ownerKey, newId };
})();
