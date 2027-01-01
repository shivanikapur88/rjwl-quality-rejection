# R139 engineering candidate | Isolated verification only

Read docs/register/R139_REVIEW.md. No schema change from R138. The register remains disabled with two levels. Leave assistance off, with no source or dashboard configured. No plant use.

For a disposable upgrade, drain or reconcile every pending entry on its original build first. Preserve the original directory, identity and protected key ring. The R132 and R133 Data Protection application name is Quality.Register. Use a dedicated key ring shared only between authorised copies of this service. Moving an R133 installation must preserve both the name and key access. The pre-R132 directory discriminator makes earlier proofs and previews incompatible even with the same keys. Do not strip evidence or reset capture times to force acceptance. Finish outstanding work in the original isolation boundary or stop for review. Recreate previews after an upgrade. On return, restore the matching directory, identity, keys, settings and databases together.

## R131 engineering candidate | Isolated verification only

**Isolated rehearsal only.** Keep the plant installation, parallel running, live capture and retirement of existing sheets and DPR on hold. This guide supersedes R112 installation advice. Historical round notes describe earlier behaviour.

## R131 boundary

Read docs/register/R131_REVIEW.md first. Use synthetic databases only. Keep the register disabled and both approval levels configured in the release. Leave dashboard links and AndonSnapshot unset. A test upgrade from R130 has no new schema step. Back up all three disposable databases and Data Protection keys together before any rehearsal. Preserve the prior binaries and configuration. Stop writers, drain the test outbox and verify readiness and the new bundle after restart. Avoid mixed writers. Selection history is optional JSON. Older readers may discard it on edits. Validate rollback on a copy before resuming a test. The procedures below document earlier upgrade paths and grant no plant permission.

## R130 boundary

Use only on disposable test infrastructure. Read R130_REVIEW.md before using the historical guides. Keep all plant gates closed. No schema script is added. A first amendment version now carries server-only request ordering metadata. Preserve the entire version JSON and allocation journal. Do not interleave binaries of different versions on a shared database. A rollback loses the ordering guard. Drain and reconcile all pending changes and restore a matched database snapshot and binary instead of operating mixed versions.

## Before changing anything

1. Compare the archive SHA-256 with the separately supplied digest. Extract into a new folder and verify every file against SHA256SUMS.txt (on Linux run `sha256sum -c SHA256SUMS.txt` from that folder). Reject extra files. Use ASP.NET Core 10 and SQL Server 2017 or later. See docs/BUILD_AND_DEPLOY.md for hosting and HTTPS, and docs/WINDOWS_IIS_GUIDE.md for the steps on Windows Server with IIS. Those steps have not been carried out on Windows yet.
2. Record the current API, configuration, secret references, tablet bundle, schema markers, shift calendar and service identity. Stop writes, account for outboxes and drafts on every tablet and stop the API. Preserve the old build separately. Obtain consistent DBA backups of the master and both shared entry databases and verify restoration on an isolated copy before any authorised change.
3. Never overwrite site configuration with example settings. Use protected secrets for authentication and all five connections. PRE and FINAL normally share the master. Never run the service as the installer.

## Database sequence

Use docs/DATABASE_RUNBOOK.md sections 1 and 2 and stop at any error. The package holds only the scripts meant for a plant database. The runbook also names a development-only script for placeholder machines, which is never run at the plant and is not supplied.

R125 to R136 add no script: an R124 database needs none of them again. R124 adds no tables or columns over R112. It adds script 29, one index on the bookings table. Script 27 changes one thing in the listing: with snapshot reading off it now takes its three read locks once, at the start. Run it again also when upgrading from R123. Script 15 gives one more read right (see "R124 database version check").

* Fresh master — 01, 02c, 03, 04, 08, 09, 11, 12, 13, 16–20, 22–29 in ascending order. GDC and machining entry databases each take their own 02a or 02b, then 09 and 12.
* Existing installation — check prerequisites and existing objects first. Use 06 and 07 only where required. Follow the upgrade sequence through 29 even when the old guide stops at 22. Resolve duplicate tags and ambiguous historical rework records with the data owner before retrying. Never discard a record to make an upgrade pass.
* Apply 15 last in **all three databases** with the correct limited login. Check the issue table rights. Scripts 10, 14 and 21 are separate controlled operations. Script 11's initial A/B/C calendar is not the approved S1/S2 schedule. Confirm the calendar, cutover and earlier casting shifts separately. No development seed or private catalogue is supplied.

## Configuration gate

Ship with Register disabled, SyntheticData false and ApprovalLevels explicitly 2. Omitting ApprovalLevels selects two levels. An invalid value prevents the entire API from starting even when the register is disabled. Explicit one-level mode is only for isolated legacy exercises. Never substitute that workflow for an outstanding decision. Two levels alone do not activate confirmed rules.

With ConfirmedRules the safeguards LeakNoRetest, CavityRequired, OneWheelPerPunch, OneWeldPerBooking, CastingDateAtMachining and StageTraceability are on and cannot be switched off. From R125 the service does not start when one of them is set to false, and the message names it. Remove the setting or set it to true. Search the site configuration and the environment for these names before the upgrade.

For a separately authorised isolated synthetic trial, set Register Enabled, SyntheticData, ConfirmedRules, SupervisedTrial, StageTraceability, OneWheelPerPunch, CavityRequired and RequireDailyAssignments true. Use ApprovalLevels 2, MachinesAtStart and UnreadableCavityAllowed false, CastingDateMaxAgeDays 366, MonthEndLockDays 0 and MonthEndHodDays 2. Supply validated CastingCells, MakerFlowPath, independent ApprovedMakerFlowPath and trial customer configuration. Validate the roster, 16 operations, 56 causes, dated assignments and approved reference in the trial check. Never enable SupervisedTrial on a live database. Keep AllowPreviousAllocation false. Section Incharge updates the dated list between 09:00 and 10:00 IST. No carry is authorised.

## Verification and rollback

Check /api/health and /api/health/ready as the isolated service, including all databases, calendar and expected register state. Verify sign-in, dashboard, register assets and bundle identity. An off register does not validate trial readiness. Check pending operations and approval history before releasing any write freeze. Keep the service stopped if a check fails.

For application rollback before new writes, restore the preserved compatible API and configuration, restart and repeat the checks. Confirm each tablet has the expected build without clearing unsent data. If schema compatibility is uncertain or writes have occurred, keep all writers stopped. Reconcile changes with the DBA using the recovery section of the database runbook. Restore to separate databases first. Never rewind unrelated applications by restoring shared databases in place.

## R116 allocation storage

Read docs/register/R129_REVIEW.md and docs/register/R128_REVIEW.md. Leave EnableAllocationPublishing off and AllocationJournal unset in the release. A journal requires a persistent, private directory outside all code, static file and sync roots. Use a single writer on local storage. Never use a symlink or a network share. Stop the API before backing up or restoring. Back up the original baseline, JSON head and its entire .days directory together. Never delete or edit individual revisions.

Before the first start with a journal, sign in on each tablet that holds unsent entries and wait until all of them are sent. The journal has no assignments for a time before its first revision, so a casting entry written earlier is refused when it arrives later.

Before upgrading an R115 rehearsal, take a complete offline backup including the old JSON. The first successful migration replaces that file with a format 2 head and creates the adjacent revision directory. Check readback before reopening the rehearsal. For rollback restore the matching application, pre-upgrade JSON and baseline to a clean private location. Do not point R115 at an R116 head. Reconcile any later publications and outstanding entries before a downgrade.

## Allocation recovery and Data Protection

Before migration, stop the single writer, take a dated, access-controlled backup of the journal, its matching .days directory, configuration and references and verify the backup. R120 saves the original cumulative journal as .r115 before conversion. Retain that copy independently. Never replace a newer journal with an older pointer alone. A part beyond the committed head blocks recovery. Preserve both, compare the last confirmed publication against the backup and operator record, and reconcile in an isolated copy. Never promote an extra file on filename alone. Restore a consistent pair and verify every revision and the current day before re-enabling writes. Treat retired or unknown cell warnings as a reason to check the dated reference. Never reactivate a retired cell to boot the service.

For an authorised Windows rehearsal, use a dedicated stable IIS application pool identity. Enable Load User Profile, use the same persistent content root on recycle, and verify that ASP.NET Core Data Protection persists keys in the identity's LocalAppData ASP.NET DataProtection-Keys directory with DPAPI encryption at rest. Verify storage and encryption through startup diagnostics. Do not accept an ephemeral provider. Restrict access to the service identity and authorised recovery administrators. Keep the keys outside the site. Back up the protected key ring and the identity/profile recovery material through the approved Windows backup service. Test recovery under the same identity on an isolated host. Copying DPAPI-protected files alone is insufficient.

For multiple workers or hosts, provision an explicitly shared protected key ring with a stable application discriminator and certificate protection before using it. This package does not provision a farm. Never share a file journal between writers. Verify a valid unchanged preview across a recycle within its ten-minute lifetime, then verify that expired previews, another user and changed revisions are refused. If continuity fails, stop publication and restore the original profile and protected keys or obtain a new preview after reconciliation. Never export keys into the review package.

## R122 interrupted migration and publication

Stop the API before recovery. Preserve the cumulative file, .r115 copy, .days directory, head, logs and matching baseline as one private snapshot. If the cumulative file remains authoritative, restart on an isolated copy. Conversion resumes only when every existing revision matches the exact bytes derived from the original, and the backup matches the source. Verify the head, each affected date and the count of revisions. Never edit a conflicting part to make the check pass.

If a part differs, exceeds the head, or the tablet reports a stopped publication, suspend publishing. Check the service log and the last confirmed publication. Restore a complete known-good snapshot with the DBA if needed. Confirm the day and version on the tablet and generate a new preview. Never retry an unanswered write blindly. Retired cell names in the restricted service log need a dated reference check.

Publish into a new empty directory. The release is built without symbols; build the same commit again if they are needed for authorised diagnostics. Reject a release containing any PDB or any file outside the verified manifest.

## R123 diagnostic and journal checks

In the isolated upgrade rehearsal, rerun script 27 on the master database even if the R67 objects already exist. It refreshes the administrator's unresolved-binding procedure and uses session-local temporary tables. No stored results are rewritten. Compare unresolved IDs and reasons before and after. Run script 15 again, as script 27 says, then check permissions and readiness. From R124 readiness reports a missing or outdated procedure (see below). Then run the diagnostic under the normal timeout.

If the journal head, revision directory or any part is missing or unreadable, stop publication. Preserve the complete directory and all adjacent files before recovery. Restore a verified matching head and revision set together under the single writer. Never initialise an empty journal to bypass an error. Check the last revision and dated assignments before reopening publication.

Keep the same protected key ring and application identity across restarts. In the isolated rehearsal preview a change, restart the host and verify that the unchanged preview remains valid within its lifetime. Verify rejection with an isolated replacement key ring and restore the original ring. Do not rotate or delete live keys as a test. Windows/IIS identity, ACL, encrypted key backup and restore still need evidence.

For an interrupted first start there may be no backup. With the writer stopped, preserve the entire original folder. Only if the head is absent, the only part is revision zero, its original input matches, and there is independent confirmation that no publication occurred, initialise a fresh journal in a separate empty directory with that verified input. Compare all assignments before use. If any condition is uncertain, stop for recovery review.

With ALLOW_SNAPSHOT_ISOLATION on, a standalone call reads one consistent set and does not hold up bookings. With it off, or when the upgrade script counts the rows, the diagnostic holds read locks on bookings, versions and decisions until it ends, so nobody can save meanwhile (about two seconds at 60,000 bookings in the rehearsal). Up to R123 it took these locks step by step and could be cancelled by a deadlock with somebody booking. From R124 it cannot take part in such a deadlock at its own reads. Run both outside active booking times. The R122 procedure fails with error 3964 when the option is on. Rerun script 27 from this release to replace it. The manifest counts the files it verifies, excluding SHA256SUMS.txt itself.

## R124 database version check

`/api/health/ready` now compares the text of the listing that script 27 creates with the text this release expects. It reads the definition only. It never runs the listing. The answer names the scripts to run, in order. The names of the objects go to the restricted service log only.

**This check needs the register switched on.** The release has it off, and readiness then says `"register": "off"` and `"status": "ok"` without looking at the register scripts. Before a trial, start the API on an isolated test copy of the databases with `Register__Enabled=true` and read the answer there.

The order on the master database is 26, 27, 28, 29, then 15 on all three databases.

| What happened | What readiness says | What to do |
| --- | --- | --- |
| Script 27 has not run, or the listing was removed | not ready, "Run db/27, then db/15 again" | Run 27, then 15 |
| The listing is the R122 or R123 version or any other text | not ready, "Run db/27, then db/15 again" | Run 27, then 15 |
| Script 26 was run again after 27 | not ready, names db/27 | Run 27, then 15. Script 26 puts its older trigger back |
| Script 27 ran but 15 did not run after it | not ready, names db/27 and db/15 | Run 15. If the message stays, run 27, then 15 |
| Script 29 has not run, or its index was removed or switched off | not ready, "Run db/29, then db/15 again" | Run 29, then 15 |
| Script 27 was interrupted | as before the script (it is one transaction) | Run 27 again, then 15 |

A login that may not read a definition does not see that the procedure exists, so a missing procedure and a missing right give the same message. Script 15 gives the API login `VIEW DEFINITION` on `qa.RegisterUnresolvedBindings`. The API login still cannot run the procedure. Each script can be run again without harm. Readiness reads the database again after ten seconds, so no restart is needed after a repair.

**Script 29.** Every decision reads the corrections of a booking. Without this index SQL Server reads the whole bookings table and locks it until the decision ends. With 40,000 bookings and three people working at the same time, about one action in six was refused with "somebody else is working on this" and some waited five seconds. Run it outside working hours: writing to the bookings table waits while the index is built.

An R123 or older API runs on the R124 database. It does not check the listing or the index. The additional right does not affect it.

## R129 upgrade

The same steps apply from R128, R127 and R126. No script changes and no table is touched. From R127 or R126 one shipped setting changes: `appsettings.json` no longer logs every database command. Settings of your own site stay as they are.

1. Wait until the tablets have sent their entries, or note which tablet still holds some. They stay on the tablet and are sent to R129.
2. Back up the three databases. Record the present release and keep its folder.
3. Stop the API. Install the release in a new folder. Do not copy over the old one.
4. Start the API with the settings it already has. Check `/api/health/ready`, sign-in, the dashboard and the tablet version.
5. Open the register on every tablet once while it is connected.

**From R128:** the figures of approved entries do not change by the upgrade. Changes and cancellations that still wait are judged by the new rules in R129_REVIEW.md when they are approved: an older one may be refused and has to be returned.

**From R127:** as from R128. The figures of approved entries do not change by the upgrade. Read R128_REVIEW.md for the workbooks that R127 accepted and R128 refuses.

**From R126:** do the above. Read "R127 upgrade from R126" below as well: the stage-wise basis of the DPR came with R127, and a register month that the analysis already shows keeps the earlier basis until it is published again.

**Interrupted.** R129 runs no script, so a stop in the middle leaves the databases as they were. Compare the release folder with SHA256SUMS.txt. If a file is missing or differs, empty the folder and install again. If the API stopped while somebody was saving, the entry is either stored completely or not at all, and the tablet sends it again under its own number.

**Rollback to R128, R127 or R126.** Stop the API, start the older release from its own folder, repeat the checks and open the register on every tablet once. Do not restore a database to go back one release: entries made with R129 are read by R128, R127 and R126. After going back to R126, publish again each month that R127, R128 or R129 published.

`tools/register/e2e/install_rehearsal.sh` in the source repository carries out this upgrade, both rollbacks and the interrupted cases on disposable databases.

## R127 upgrade from R126

Replace the application and the tablet files. No script or setting changes. A register month that the analysis already shows keeps the earlier basis, with setting inside CR, until it is published again. Publish it again to move it to the stage-wise basis. The DPR export keeps its earlier layout unless the new one is asked for. Do not give the new layout to the morning dashboard: it knows the earlier one only.

R126 can be put back in the same way. It does not know the stage-wise basis: after a rollback publish again each month that R127 published.

## R126 upgrade from R125

Replace the application and the tablet files. No script, setting or published month changes. R125 can be put back in the same way.

## R125 upgrade from R124

Replace the application only. Then publish each register month again that the analysis already shows, so that defects found at Post Operations appear under their own stage. Until then the older publication keeps them under GDC. An R124 API reads the same databases, but it does not know the Post Operations stage of a month published by R125 and counts those defects with the later stages. After a rollback publish that month again with R124.
