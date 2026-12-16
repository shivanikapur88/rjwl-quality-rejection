# R98 · Draft conflicts and attendance changes

Local review build based on R97 merge `82c7a70`. No database schema changes or upgrade scripts. The operator Start request adds an optional attendance precondition. Older clients that omit it keep the old behaviour. Use matching tablet and server builds to test R98.

## Operator behaviour

- Discard checks the displayed draft again when the person confirms. A different revision survives. Read the warning and reopen the newer draft before deciding what to keep.
- A stale Keep or edit cannot silently overwrite the latest draft. The older form stays open so its operator can note the differences. Cancel clears the local form without deleting a different revision. There is no automatic merging of two entries.
- When a shift changes or ends, another idle tab in the same browser profile refreshes. An open form stays on screen. Note its values before leaving. The form cannot promise recovery in a shift that has ended.
- An earlier draft remains read-only. Check against the register and paper record with the Quality Manager before entering it again.

## Recovery after an interruption

- A Close with no answer remains pending across tabs. While it is unresolved the draft cannot be kept automatically or by pressing Keep draft. Keep typed values visible, note them on the paper slip and use Check the Close. If Close was confirmed, reconcile the entry before deciding whether it should be recorded. A warning is announced once per continuous failure on the form.
- If a damaged draft or a type no longer offered at that station prevents handover, consult the Quality Manager. Press Set aside only after checking the record. Confirming copies the original local text, key and time into separate browser storage for that operator. Removal occurs only after verifying the copy and checking that the original has not changed. This never sends an entry. A set-aside record is not a booking or an approval. There is no automatic restoration or network upload.
- When storage cannot be read at all or the copy cannot be verified, leave the original in place. Do not clear site data. Reconcile local work, receipts and paper records first. If the tablet cannot complete handover, the Quality Manager can use the existing authorised remote shift-close procedure subject to its normal checks. Remote Close does not recover unsent values.
- One unreadable earlier draft no longer hides its neighbours. Expand an earlier draft to check it. Remove earlier draft permanently deletes that local copy after confirmation. Check it with the Quality Manager first. A pending HOLD must be reconciled separately.

## Controls and compatibility

Each new draft write includes a random revision. The comparison uses the full stored row, including the revision. Existing R97 drafts do not need a conversion. Normal tabs use the existing Web Lock for the editing session. Connected draft writes run in the same IndexedDB transaction scope used for the Close marker. A write checks the marker before touching local storage. In practice mode without Web Locks a separate IndexedDB transaction serialises cooperating writers. Its gate store holds no draft contents. Local storage and IndexedDB do not form a single atomic database. Cross-process, crashed-browser and mixed-version behaviour still needs supervised tests. Blocked storage must be restored before relying on recovery. The outbox continues to arbitrate submission and HOLD identity.

The tablet includes `expectedAttendanceId` on operator Start. An empty GUID means the tablet observed no open attendance in the calendar window. Under the existing shift transaction, the server also locks starts for the user. A retry for the same active selection returns the existing ID. A competing change against an obsolete ID returns HTTP 409 with `stint_changed`. The test covers an initial race, a retry and a stale request for another target.

A browser-local completion marker is written on a successful shift change or a verified Close. It does not notify another browser profile or physical device. A different device, a missed response or denied storage can leave local screens out of date. Never treat a local draft as a booking receipt. A new tablet paired with an older server cannot enforce the new server precondition.

## Focused reproduction

Use only the disposable synthetic S1/S2 API and test catalogue from the R97 connected checks. The new check changes and closes synthetic operator attendance. Run the connected scripts sequentially. Example from the repository root with Playwright configured and the isolated API listening on the port shown.

    node tools/register/practice/r97-connected.cjs http://127.0.0.1:5193
    node tools/register/practice/r98-connected.cjs http://127.0.0.1:5193
    node tools/register/practice/r98-recovery.cjs http://127.0.0.1:5193
    dotnet test --project src/Quality.Tests.Integration -- --filter-method '*R98*'
    node tools/register/bundle.js --check
    node tools/register/i18n_check.js

The integration fixture needs a disposable SQL Server configured via QR_TEST_SQL. It must run without skipped tests. Use the existing basic suite only.

## Review material

Regenerate the blank Hindi reviewer sheet with `node tools/register/hindi_review.js`. Keep completed reviewer files outside Git. The R98 private practice file uses a separate namespace. It does not migrate earlier practice drafts. It cannot exercise a real server Close.

## Decision

Development review only. Independent feedback, complete regression, release-signed tablet acceptance, mixed builds and two-device tests remain pending. Keep the existing plant restrictions, sheets and DPR in place. No plant connection or rollout.
