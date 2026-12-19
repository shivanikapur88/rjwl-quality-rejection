// Practice sessions have separate outboxes. A copied draft must still be
// consumed only once, even where Web Locks are unavailable. Share only random
// identifiers. No form values or catalogue data go into this database.
(() => {
  const local = { ...Outbox };
  function marker(id, action, token) {
    return new Promise((resolve,reject) => {
      const open = indexedDB.open('sam87-practice-draft-claims',1);
      open.onupgradeneeded = () => open.result.createObjectStore('claims');
      open.onerror = () => reject(open.error);
      open.onsuccess = () => {
        const db = open.result;
        const tx = db.transaction('claims',action==='read'?'readonly':'readwrite');
        const store = tx.objectStore('claims');
        const read = store.get(id);
        let result;
        read.onsuccess = () => {
          result = read.result;
          if (action==='take' && !result) store.add(token,id);
          if (action==='release' && result===token) store.delete(id);
        };
        tx.oncomplete = () => { db.close(); resolve(result); };
        tx.onabort = () => { db.close(); reject(tx.error); };
      };
    });
  }
  // Reset clears this visit, never another tab's protection against replay.
  Outbox.draftState = async (owner,id) => {
    const state = await local.draftState(owner,id);
    if (state) return state;
    return (await marker(id,'read')) ? {done:true} : undefined;
  };
  Outbox.save = async (item,pastMark) => {
    if (!item.draftId) return local.save(item,pastMark);
    const token = crypto.randomUUID();
    if (await marker(item.draftId,'take',token))
      throw Object.assign(new Error('Draft consumed'),{consumed:true});
    try { return await local.save(item,pastMark); }
    catch(error) { await marker(item.draftId,'release',token); throw error; }
  };
  Outbox.holdDraft = async (owner,id,body,revision) => {
    const state = await local.draftState(owner,id);
    if (state) return state;
    if (await marker(id,'take',body.id)) return {done:true};
    try { return await local.holdDraft(owner,id,body,revision); }
    catch(error) { await marker(id,'release',body.id); throw error; }
  };
  Outbox.releaseRefusedHold = async (owner,id,requestId) => {
    const state = await local.draftState(owner,id);
    await local.releaseRefusedHold(owner,id,requestId);
    if (state?.hold?.id===requestId) await marker(id,'release',requestId);
  };
})();
