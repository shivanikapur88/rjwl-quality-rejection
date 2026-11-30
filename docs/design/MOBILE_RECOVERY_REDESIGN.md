# Mobile save and recovery: redesign

Status: **implemented** on `claude/mobile-recovery-redesign` (Track 1 of the round-9 outline). §7 lists where the implementation differs from this design. It replaces the recovery logic that grew inside `EntryFormViewModel` over nine review rounds. That logic held recovery state in each form's own fields and flags, and each async path checked ownership in its own way. Each round closed the reported path while a neighbouring path stayed open.

## 1. Goals and the promise to the plant

For every rejection an inspector **confirms** by pressing *Save entry*:

1. It is stored **exactly once**, on the **server it was entered for**, under the **inspector who entered it**, with the **details they confirmed**.
2. Until the server has it, it is **kept on the phone** and shown as unresolved. It survives app restart, process kill, sign-out and server switch.
3. **Nothing about it is shown to another inspector**: no receipts, alerts or questions.

**Scope of "kept".** The guarantee starts when *Save entry* is pressed. From that moment the confirmed details are stored durably before anything is sent. Text typed but never saved is a convenience draft: it is kept on a best-effort basis and is not part of the guarantee. The form says this in one line ("Saved on this phone" appears only after Save).

## 2. Acceptance rules (the definition of "exactly once")

| Case | Required result |
|---|---|
| Retry with the same submission id and the same details | The server returns the original receipt; no second row |
| The same submission id with changed details | Conflict (`submission_payload_mismatch`); nothing stored; the phone keeps the original record |
| Two genuine rejections with identical details and **different** ids | **Both** are stored |
| Server unreachable | The record is kept and shown as unresolved; nothing is guessed |
| A refusal of today's attempt (401, 403, 429, retryable 409) | Does **not** resolve an earlier attempt whose answer was lost. The earlier uncertainty stays until one of the three things below. |
| Resolving an uncertain record | Only (a) a receipt from the entry endpoint, (b) a verified by-submission lookup, or (c) an **explicit** inspector decision ("this is a different rejection" or "discard this copy") |

**Release test pair** (must pass on a release-signed shared handset):
- **Different rejection:**
  1. Store A, then lose its answer.
  2. Reopen the machine and enter a genuine B with the **same defect and quantity**.
  3. Hand the phone to inspector 2 during the lookup.
  4. Kill and restart the app, then hand it back to inspector 1.

  Pass: two entries, two ids, two receipts, correct owners, and no cross-inspector alert.
- **Typed copy:** the same sequence, but B is a re-entry of A. Pass: exactly **one** row.

## 3. Model

### 3.1 Save record (durable)

One record per **intended rejection**, keyed by `(deployment, submissionId)`. Deployment is the normalized server address. Server, inspector, shop, stage and machine say where the record belongs and who may see and recover it. They do **not** identify it: two identical genuine rejections are two records.

```
SaveRecord
  deployment, submissionId            // key
  ownerUserId, shopId, stageId, machineId
  payload { phenomenonId, quantity, remarks }   // immutable once the record leaves Draft
  state   Draft | Ready | Sending | Uncertain | Stored | Refused | Discarded
  receipt { entryId, phenomenonName, quantity }?          // when Stored
  distinctFrom [ submissionId → payloadHash ]   // explicit "different rejection" decisions, bound to THIS payload
  pendingNotice?                                // receipt or outcome to show its owner next time they are signed in
  origin   Known | Unknown(legacy) ; declinedOn [deployment]
  attempts, createdAt, lastAttemptAt
```

- **Ready** means the inspector pressed Save. The record is written durably before any request.
- **Sending** means a request is on its way.
- **Uncertain** means at least one attempt may have reached the server. The state is sticky until it is resolved by a rule in §2.
- **Stored** means a receipt was received or a lookup found the entry.
- **Refused** means the entry endpoint refused it permanently (validation). The inspector sees why.
- **Discarded** means the inspector explicitly abandoned it. The record is remembered so a late answer cannot bring it back.

### 3.2 Recovery coordinator (single owner of all async work)

`RecoveryCoordinator` (singleton) owns the record store, every request and every lookup. View models never call `SubmitEntryAsync` or `FindEntryBySubmissionAsync` directly.

Every async step carries an **operation context**: `{ signIn (object identity of the session), deployment, visitId }`. `visitId` is issued when a form is shown and retired when it is left. It is retired even if the same form is shown again.

When a result arrives:
- **Durable effect, always.** A receipt marks the record Stored, whoever is signed in now.
- **UI effect, only if the context is still current.** Showing a receipt, asking a question or changing fields happens only if the same sign-in, deployment and visit still hold. Otherwise the outcome goes to `pendingNotice`, which only that record's owner will see.

This one rule replaces the per-path checks for opening, Save, restore, alerts, sign-out and Start new.

### 3.3 Machine gate

Before a record can be sent, the coordinator resolves every other **Uncertain** or **Ready** record of the same owner, deployment and machine. For each one it:

1. Looks it up on the server (lookup first; no claim is needed for a found receipt).
2. If the lookup finds it: Stored, **but** the new record is still asked about if its payload matches the found one ("this rejection is already recorded as #N: discard this copy, or is it a different rejection?").
3. If the lookup does not find it, or cannot be done: the new record waits for an explicit decision. Either the new record is **different** (recorded in `distinctFrom`, bound to the new payload hash), or the inspector **finishes the earlier one** (its own id is sent).
4. Legacy origin-unknown records first ask *this server / another server / cancel*. Cancel decides nothing and sends nothing.

Editing the payload invalidates `distinctFrom` (hash mismatch), so the question is asked again. That closes "edit a refused entry back to A".

### 3.4 Form (a view, not a state holder)

- The form shows one record (or a new Draft).
- **While the machine gate is unresolved, the form is read-only** and shows "Checking earlier save on this machine…". Typing cannot race recovery.
- Questions are dialogs owned by the coordinator. They are shown only while the visit is current, and a dismissal changes nothing.
- One active form per machine on the handset. A second open of the same machine shows the same record.

### 3.5 Home and sign-in

- Home lists the signed-in inspector's unresolved records on this deployment.
- If storage cannot be read, Home shows **"Could not check saved entries"**. A failed check never looks like an empty queue.
- `pendingNotice` items (late receipts, refusals) are shown to their owner on Home and nowhere else.
- Sign-out is bound to the sign-in that opened the prompt: if the sign-in changed, the prompt does nothing. Sign-out never deletes records. Records stay for their owner and server.

### 3.6 Handset rules (product rules, RJWL to agree)

1. One signed-in inspector at a time. Switching requires an explicit sign-out.
2. No server change while unresolved records exist. An administrator override keeps those records recoverable on their original server.
3. One active form per machine.

## 4. Server safety net (observation mode)

Server idempotency by submission id remains the primary control. In addition, a possible-duplicates report (`GET /api/reports/possible-duplicates`, see §7) lists, without blocking anything, every entry that matches another entry within 10 minutes on:
- inspector,
- machine,
- phenomenon,
- quantity,

under a different submission id. Supervisors review the log. The rates of confirmed duplicates and legitimate repeats decide whether it ever becomes an alert.

## 5. Testing

- **Unit tests** for the record state machine. Every transition is covered, and illegal ones are refused.
- **Interleaving tests.** A deterministic simulator drives the coordinator with a fake server, fake storage and fake dialogs. It runs random sequences (fixed seeds, several thousand per run) of these events:
  - open, type, Save, lookup reply, POST reply, lost answer, dialog answer, dialog dismissal;
  - leave and return, backgrounding, process kill and restart;
  - inspector change, server change, storage read failure, storage write failure.

  After every step it checks these invariants:
  - every confirmed record is stored at most once, and exactly once after the network heals;
  - every stored entry has its intended server and owner;
  - no record leaves the phone before it is durable;
  - no notice or question reaches another sign-in;
  - no confirmed record is lost.
- **The existing 233 unit tests and 69 integration tests** keep passing. Tests that encode the old internal flags are rewritten against the coordinator.
- **The release test pair** (§2), plus two forms on one machine, backgrounding at every prompt, unreadable storage, and lost answers at both the POST and the lookup, on a release-signed shared handset.

## 6. Implementation order

1. `SaveRecord` and its store (format 5; formats 1–4 migrate as origin-unknown or known, as today), with state-machine tests.
2. `RecoveryCoordinator` with operation contexts, the machine gate and `pendingNotice`, plus the simulator and its invariants.
3. Move `EntryFormViewModel` onto the coordinator (read-only gate state, one form per machine). Rewrite the affected tests.
4. Home (unresolved list, "could not check", owner notices), bound sign-out, handset rules.
5. Server `qa.PossibleDuplicates` (db script, insert on create, supervisor list endpoint), with integration tests.
6. Docs, clean-clone verification, PR, Astra recheck.

## 7. As implemented (differences from this design)

- **No separate coordinator class.** The operation context (sign-in object, server, visit token), the read-only gate, durable receipts, decisions and owner notices are implemented in `EntryDraftStore` and `EntryFormViewModel`. The rule of §3.2 applies to every async path: a durable effect always happens, and a UI effect happens only if the context still holds. The store format stays 4, with new optional fields; older files load unchanged.
- **Certain failures keep the record.** A 503, 429, 401, retryable 409 or certificate failure keeps the confirmed record (state Ready). Only a permanent refusal by the entry endpoint (validation, inactive phenomenon or machine) lets a first attempt go; that is the Refused state.
- **The server log is computed, not written.** Possible duplicates are found when the report is read. That gives the same list as `qa.PossibleDuplicates` without a new table in three entry databases, and without an extra write on the save path.
- **The simulator runs 40-step sequences.** By default 60 seeds run in the unit suite; 2,400 seeds were run for each round. Since the eleventh recheck it also injects storage write failures, kills the app between writes, drives Settings sign-out and fails the confirmation page.
- **One form per machine** is enforced in effect, not by navigation. A second form shows the same unsettled save (its opening check), and receipts and decisions are shared through the store.
- **Astra tenth recheck.**
  - Kept copies (*Draft*) are written to the phone with the other records. A Save-pressed copy is written **before** any lookup or question.
  - A copy is keyed by save id and is never overwritten or removed by other details.
  - Details are compared as the server compares them (integer quantity; trimmed, case-sensitive remarks).
  - The read-only gate is a count owned by the checks that set it.
  - Settings and Home bind their prompts and late answers to the visit.
  - "Start a new rejection" keeps the earlier save (there is no discard of a confirmed save on the phone; a mistaken one is sent and then corrected through a correction request).
  - The possible-duplicates report anchors each pair on its later entry.
- **Astra eleventh recheck.**
  - Kept copies are removed or moved only by **exact id** (with the hash of what was sent under it), never by equal details.
  - A Save-pressed copy carries a *Pressed* flag: sign-out keeps it, and it counts as unresolved for the server-change rule.
  - Settlement, stored hash, receipt and owner notice are **one write** (`SettleStored`); a payload mismatch keeps the details under a fresh id in the same write (`SettleAndRekey`). Lookups settle only on an equal full payload.
  - Receipts are versioned (`V = 2`); a PR #4 receipt is matched by its own rule. Receipts are aged out only at start-up.
  - The receipt is recorded and the stored id retired **before** the confirmation page opens.
  - A form reused through a new query releases its previous binding first.
  - Editing away from a save the server certainly never stored gives the form a fresh id; a save that may have reached the server keeps its id (a retype is a retry; a new wheel uses **Start a new rejection**).
  - Correction replacements are not listed as possible duplicates.
- **Astra twelfth recheck.**
  - Every successful save writes its receipt with its settlement, **before** the confirmation opens. An ordinary receipt is dropped once the confirmation is on screen for the same visit.
  - Kept entries from a file older than the Pressed flag count as pressed.
  - An edit made while a save is on its way is remembered; a definite "not stored" then gives a fresh id.
  - A failed re-key rolls back completely.
  - Outcomes no visit can show, even with nobody signed in, go to the owner's Home in the same write.
  - Phenomenon-list answers are bound to their request.
  - Receipts are trimmed (by age and by count) only at start-up, keeping those still needed.
- **Astra thirteenth recheck.**
  - The confirmation page is bound to the sign-in that saved, and only its own action (Record another or Home) acknowledges the receipt.
  - A form handed over after diverging from its save keeps its content under a fresh id.
  - Clear discards a restored record by its own fingerprint.
  - Notices are rebuilt from what is actually kept.
  - An obsolete token's 401 goes to its owner.
  - A new stage drops the old catalogue.
  - Receipts stay until acknowledged or past the window (no count trimming inside it).
  - A reset after the server stored the save gives up the id.
- **Astra fourteenth recheck.**
  - An acknowledgement keeps a receipt that a kept copy or unsettled save still matches.
  - The defect list is bound to its server.
  - Home offers **Check or discard these** for the owner's saves and kept entries; the form offers **Discard this kept entry** when its defect is retired.
  - The confirmation page hides on any sign-in change.
  - The session records which sign-in a 401 ended.
  - On a session expiry, only what was sent is a pressed entry.
  - Editing away from a restored Save-pressed entry gives the form a fresh id, and a Save equal to a Save-pressed entry kept under another id is asked about.
- **Astra fifteenth recheck.**
  - A "not found" lookup is an answer **at that moment**. A save its owner discards from Home after one stays **watched** for 14 days (persisted, outside the work queue and the server-change rule). A later entry with exactly its details is asked about first; "the same rejection" is sent under the **discarded id**, so a delayed commit is replayed, never doubled.
  - Home's resolve flow is bound to the Home visit, the sign-in and the server. A save recorded with other details, and a save from an older version whose server is unknown, each have an ending on Home.
  - A receipt is kept only for copies on its own server.
  - The confirmation page listens for sign-in changes only while it is shown.
  - **Astra sixteenth recheck:** a form edited away from a watched (discarded) save takes a fresh id; sending a watched save carries its delivery uncertainty into the pending record, in one write, restored completely if the write fails; watches keep the servers their save was declined on.
  - Editing a form away from a Save-pressed entry kept under its id (restored or kept by the form itself), or away from the details stored under its id, gives the form a fresh id; the form then no longer treats a restored entry as its own, so clearing it never discards that entry.

