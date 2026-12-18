# R102 • Rework amendments, casting age and draft recovery

This correction retains the [R101 maker workflow](R101_REVIEW.md), the [R100 confirmed rules](R100_REVIEW.md) and [R99 attendance protections](R99_REVIEW.md). Use a matching API and tablet bundle for synthetic review. No new database migration or configuration. Keep the existing sheets and DPR. Plant installation, parallel running, live capture and retiring the current records remain on hold.

## Behaviour to check

* Approving a rework amendment under the maker profile now runs both the existing welding check and the maker rules under the same chain lock. A pending historical note that would replace newly traced work with untraced work receives 409 approval_rules. Reversals retain their own treatment.
* Rebooking checks the original cast against the destination day and shift schedule. An unchanged casting date still ages. A cast at 366 days is permitted in the confirmed profile. Moving it to a day where it is 367 days old must fail. Ordinary historical corrections retain their exception.
* Draft writes check the durable list of recently closed attendances in the same IndexedDB transaction as pending Close and draft state. They also respect the cross-tab end marker. The existing device history retains 20 closed visits per owner. The server remains authoritative. Existing cleanup and quarantine can still run.
* An observed end takes priority over a pending Keep or autosave refusal. A delayed end event updates the inline warning without discarding values or moving focus. A failed local marker write still prevents a subsequent draft through the durable Close record.
* Casting cells survive GDC Keep Draft and Resume for rejection, rework and production. Repeating a rejection or rework keeps the applicable cell. The selected combination is checked again before saving. A retired choice requires reselection. No automatic booking occurs on Resume or Repeat.

## Permanent checks

1. Run the basic unit and integration projects on an isolated synthetic database. RegisterR102Tests covers a historical note overtaken by traced work and a rebook from 366 to 367 days.
2. Run tools/register/e2e/run.sh with the synthetic environment. Its legacy phase runs r98-recovery.cjs for damaged drafts, lost Close and marker-write failure. The final warning, retained text, missing drafts and absence of Resume are checked alongside the existing R99 cases.
3. From the repository root run node tools/register/practice/r101-connected.cjs with the confirmed loopback maker API URL. Use a disposable synthetic matrix and at least two casting cells. The check reloads three forms in separate browser contexts and verifies cell and remarks. It also checks the actual rework submissions.
4. Run node tools/register/practice/r102-drafts.cjs with the extracted synthetic kit directory. The kit supports Keep Draft and Resume within the practice session. Reload resets the practice context. Run r101.cjs as well to exercise all five stages and Repeat Last Entry.
5. On a supervised device check a delayed Close, disabled storage, offline recovery, sign-out, a new shift after Close and an old tablet during a separately supervised mixed-build test. Record physical acceptance independently.

Use synthetic fixtures only in the repository. No workbooks, private labels, real assignments or screenshots belong in Git. The R100 and R101 open decisions remain outstanding.
