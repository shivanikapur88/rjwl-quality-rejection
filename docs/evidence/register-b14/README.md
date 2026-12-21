# Register stage B14: verification evidence (synthetic data only)

## R84 (14 Dec 2026): Astra's review of the R83 follow-up (`3264c81`) and the worked shift

This is one consolidated correction on the R83 follow-up. The rules are in [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section S.2, and the summary is in [README.md](../../register/README.md), "Round R84". `r84_before_after.txt` compares the behaviour before and after, including Astra's six casting-shift cases.

**Fixed**
- **M1, stale amendment:** approval re-checks the amendment against the booking in force, under the chain lock, and refuses with `409 approval_rules` when a rule fails. The amendment stays pending and the figures are unchanged.
- **M2, empty roster:** no machine is offered, the board and form say why, and Save is stopped. The handover wording is updated.
- **M3, casting shift:** the shift follows the casting date on both the server and the tablet. The new `Register:CastingShiftsBeforeCutover` setting is a plant decision; confirm it before installation.
- **M4, final month:** Reopen and Mark Not Worked check `month_final` at the instant they write. Reopen holds the shift lock.
- **L1, rebook:** both days are checked for `month_final` before `month_closed`.

**Reproductions** are in `RegisterR84Tests.cs` (4 integration tests) and `r83_plant.js` (section 6 and the M3 cases).
- M1, M3 and L1 were run against `3264c81` and failed there. They pass here.
- M4 needs the new clock seam, so it could not run against `3264c81`.

**Worked shift:** see [WORKED_SHIFT.md](../../register/WORKED_SHIFT.md).
- The synthetic workbook comes from `tools/register/worked_shift/worked_shift.py`.
- `RegisterWorkedShiftTests` puts the same fixture through the register's own code.
- The LibreOffice check found 59 of 59 figures agree.

**Screenshots**, in `screenshots/r84/`:
- `r84_01_empty_roster_form_tablet` (real API, plant profile);
- `r84_02` to `r84_04`: the worked shift's MR sheet, formula and day line.

The walkthrough and plant-profile screenshots were refreshed from this run.

No schema change and no upgrade script.

| Check | Result |
|---|---|
| Unit | **653 of 653** (1 new: the worked shift) |
| Integration | **275 of 275** (4 new), 21 min |
| Mocked r60–r82, `shop_handover`, `reviewer_cover`, r53–r59 | all pass (r82: 55 of 55) |
| `b14_recovery.js` (real API) | **227** `PASS:` lines, 0 failures |
| Full real-API walkthrough | **286 of 286**. R59 screens **123 of 123**; r77 rehearsal **33 of 33** |
| Plant profile (`r83_plant.js`) | **60 of 60** (16 new: M2 empty roster, M3 form and the six API cases) |
| Worked shift workbook check | **59 of 59** figures agree with the register |
| i18n | 1,078 screen sentences and 186 server refusals, all with Hindi |
| Bundle | `c95ba31fc4582eeb`, checked in the committed tree |
| Password, plant, name, brand and figure scans since `52f53f5` | 0 hits |
| Mutation testing | not run (owner's instruction) |

## R83 follow-up (15 Dec 2026): Astra's review of R83 (`f0d4c44`) and the Fable check

One consolidated follow-up on R83 (`f0d4c44`). The rules are in [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section S.1; the summary is in [README.md](../../register/README.md), "Round R83 follow-up". Before and after: the second table of `r83_before_after.txt`.

Fixed:
- **M1, HOLD:** an older MR/CRAM without a die can no longer newly declare its cavity unreadable through a correction, rebook or HOD amendment. Only a record already booked as unreadable keeps the flag.
- **M2, Start:** with no machine list at Start, the server takes the station's roster for that day and shift and ignores what the tablet sent. The stint stores no list; the context names the machines, so a station of any size fits the stint record.
- **M3, detection time:** the wording now says the time is the server's receipt time. Whether the plant needs the time found is a question for the plant.
- **M4, final month:** a rebook checks both days for `403 month_final`, again under the lock. Reopen and not-worked are refused too; Close stays allowed. A negative `MonthEndLockDays` stops the API at start-up.
- **L1:** a PT/FI casting shift must be in force on the casting date. Under HOLD there is no "tick cavity unreadable" alternative.
- **L2:** the plant-profile run sets and asserts lock days 0, HOD days 2 and the cutover.
- **L3:** `r59_screens` waits for the group approval to land.
- **Fable:** M1, M2, M5, M6, L1, L2, L5, L6, L7, L8 and L10 are fixed as listed in section S.1.

**Open plant decisions** (documented, not changed):
- Fable M3: an HOD's approval on the 3rd;
- Fable M4: a late offline punch from the month's last shift;
- Astra's question: may pending bookings be verified or approved during the HOD's days?

**Independent reproductions** are in `RegisterR83FollowUpTests.cs`, now part of the permanent suite.
- All four were run against `f0d4c44` first and all four failed there:
  - `month_closed` instead of `month_final`;
  - the HOLD bypass accepted (200);
  - no stop at start-up;
  - the stale Start refused.
- They pass here.
- Astra's three integration timeouts in `qa.RegisterUnresolvedBindings` were not seen: the suite passed in full twice, the second time after the change below.

**Found during verification.** The first full integration run had 18 failures, all one cause. The server stored the whole station roster in the stint's `MachineIds` column (`nvarchar(400)`). The test database holds hundreds of synthetic machines, so the value was truncated and Start answered 400. A plant station with many machines could have hit the same limit. Fix: the stint stores no list under the plant profile, and the roster is worked out when the context is read. `R58_M3` now sets `MachinesAtStart` on, since it tests the machine list at Start.

No schema change and no upgrade script.

| Check | Result |
|---|---|
| Unit | **652 of 652** (4 new) |
| Integration | **271 of 271** (4 new), 19 min |
| Mocked r60–r82, `shop_handover`, `reviewer_cover`, r53–r59 | all pass (r82 55 of 55) |
| Full real-API walkthrough | **286 of 286**; R59 screens **123 of 123**; r77 rehearsal **33 of 33** |
| Plant profile (`r83_plant.js`) | **44 of 44** (R83 had 37; 7 new). In the full run 42 of 44: the two new checks were stricter than the screen. The heading is title-cased and the date has a comma. Both checks were corrected and the phase run again |
| i18n | 1,075 screen sentences and 186 server refusals, all with Hindi |
| Bundle | service worker regenerated and checked in the committed tree |

## R83 (14 Dec 2026): the plant's answers of 14 Dec and the review of the R82 screens

The code is `861a279` (bundle **40a7968187d2d01b**, service worker included in the same commit), stacked on R82 (`52f53f5`). The confirmed rules and what was built are in [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section S; the summary is in [README.md](../../register/README.md), "Round R83". Before and after: `r83_before_after.txt`.

In short:
- **Start without a machine list** (`Register:MachinesAtStart`, off with two levels);
- **Machine Shop MR and CRAM need the casting date** (`Register:CastingDateAtMachining`, on with two levels), with the detection day and shift shown;
- **an unreadable cavity is kept on HOLD** (no "cannot be read" box on MR/CRAM; the server refuses);
- **"Pending For Verification"** as the status text, in the handover and the sheets;
- **month-end:** `Register:MonthEndHodDays` ends the HOD's correction days. After them the month is final (`403 month_final`) for bookings, corrections, amendments and decisions. The decision check was found missing before delivery and added with a test;
- **the plant profile** in `tools/register/e2e/r83_plant.js`, on its own `QRR83_*` databases with db/21 (S1/S2).

No schema change and no upgrade script.

**Screenshots.**
- `screenshots/r83/` holds the **plant-profile** versions: start (S1/S2, no machine list), Machine Shop MR form (no quantity box, casting date, detection line, HOLD note), shift after saving ("Pending For Verification") and the PT form. Use these to show the plant how its trial will look.
- The top-level `02_operator_start` and `03_operator_reject_form` come from the one-level walkthrough. It keeps A/B/C and quantities above 1 as the old-data regression checks, so it is not the plant profile.
- 89 of the 112 top-level screenshots differ from R82 as files.

**R59 screens.** They now run on S1/S2 (db/21 applied to `QRREG_Master` before them), with casting dates on the Machine Shop MR/CRAM bookings. `r59_reconciliation.json` differs from R82 only in the chosen shift (A → S1) and the booking IDs; no count changed.

**Machining rejection formula.** It was received from the plant and is documented with made-up figures only. The plant's sheet and figures are not in Git. The calculation is unchanged until the plant says whether Machine Shop production is entered gross or net of setting.

| Check | Result |
|---|---|
| Unit | **648 of 648** (5 new) |
| Integration | **267 of 267** (2 new), 17 min |
| Mocked r60–r82, `shop_handover`, `reviewer_cover`, r53–r59 | all pass (r82 55 of 55) |
| `b14_recovery.js` (real API) | **227** `PASS:` lines, 0 FAIL |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens) |
| `r59_screens.js`, real API, two levels, S1/S2 | **123 of 123** (19 screenshots) |
| R77 rehearsal (own `QRR77_*` databases) | **33 of 33** |
| R83 plant profile (own `QRR83_*` databases) | **37 of 37** (6 screenshots; axe on start, MR form and PT form); exit code 0 |
| Hindi check | **1068** screen sentences and 187 server refusals, all with Hindi |
| Committed bundle | OK `40a7968187d2d01b` (14 files) on the committed tree |
| Mutation testing | not run (owner's instruction) |

The full real-API run was standalone, and no file was edited during it. The Docker daemons were restarted before it. A first full run was stopped when the decision gap was found; it is not scored.

Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

## R82 follow-up 10 (14 Dec 2026): Astra's fourteenth review of R82 (`0d13082`)

The code under review is `9fe2711` (bundle **d485bb73502f022c**, service worker included in the same commit). `e6a3ae0` updates one walkthrough check for the new wording. It covers:
- **M1:** a warning for an entry the tablet failed to save is a separate exception record. It names:
  - the entry ("Production · SYN-M1: 47");
  - "New entry" or "Correction of an entry on this tablet";
  - the station, production day and shift it was opened for ("Machining · Tue, Mar 2 2032 · shift S1");
  - "Save pressed at …".

  A new entry is to be entered again "only in the shift shown here". The record is kept on the tablet (local storage, per person and server, best effort), so a language switch, a reload or the same person signing in again shows it again. Another person never sees it, and it is never sent. Each warning has two outcomes: "I have entered it again" (or its correction variants) and "Recorded on paper and informed the Quality Manager". The handover shows the warnings and keeps "Close my shift" off while one of that shift is unresolved. When the tablet cannot keep a warning, the card says so and asks for the paper slip now.
- **M2:** a correction whose refused entry changed or went meanwhile says 'This entry has changed or is no longer on this tablet. Your correction was not saved. Check your entries before trying again. If you are unsure, ask the Quality Manager.' (never "already saved"), and the list is read again. A correction stopped by a newer register version says 'This correction was not saved. Reload the register, find the original entry and correct it again. If you cannot find it, ask the Quality Manager.' A correction stopped by the shift asks for the original entry to be found and corrected again;
- **L1:** the time shown is when Save was pressed;
- **L2:** sign-out clears the warnings from memory;
- four new checks in `r82_workflow.js` (`failed_entry_context`, `failed_entry_handover`, `failed_entry_not_kept`, `failed_correction_variants`), and `save_failed_after_cancel` updated.

No server file, schema or upgrade script changed.

Astra's decision stands. PR #81 stays in draft.
- **Approved:** one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis.
- **Continue:** the plant reviewer's functional review.
- **Pending:** physical tablet acceptance. Astra added six cases: a failed Save followed by a shift change, by an English/Hindi switch and by handover; a failed correction after the original changed or disappeared; a failed correction during a register upgrade; actual low-storage behaviour and the paper-slip escalation.
- **Held:** PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Astra's fourteenth R82 review". Before and after: `r82_before_after.txt`, last section. Astra's package (`R82-0d13082-review.zip`, with `follow.cjs`, `variants.cjs` and `ident.cjs`) was a sandbox link and was not reachable here; the checks were written from the review's descriptions.

The walkthrough files `results.json`, `r59_screens.json`, `r59_reconciliation.json` and `r77_rehearsal.json`, and the top-level screenshots, come from the full run on `e6a3ae0` (14 December, the same day as the `0d13082` files; `walkthrough_days.json` and `register_export_expected.json` are unchanged). Against the `0d13082` files, `r59_reconciliation.json` differs only in the 16 booking IDs; shift A was chosen as before, and no number changed. 76 of the 112 top-level screenshots differ (times and booking numbers). A first full run on `9fe2711` failed one walkthrough check, T21 (two tabs correcting one retired entry), which still looked for the "already saved" wording that M2 removes. The behaviour was right: one entry stored, Save off. `e6a3ae0` changes that check to require the new wording and no "already saved"; the full run was then repeated.

In `screenshots/r82/`:
- new: `r82_failed_entry_context`, `r82_failed_entry_handover` and `r82_failed_correction_changed`;
- `r82_save_failed_after_cancel` shows the new card;
- six were retaken with no change of content.

| Check | Result |
|---|---|
| Unit | **643 of 643** (on `9fe2711`) |
| Integration | not rerun (no server file changed since `364a249`: 265 of 265) |
| `r82_workflow.js` (mocked server, 55 checks) | **55 of 55**. The five new or changed checks on the `0d13082` tablet: **0 of 5** |
| Earlier rounds' workflows (mocked) | all 21 pass, with the same counts as before |
| `shop_handover`, `reviewer_cover`, r53–r59 (mocked, as the real-API run calls them) | **47** checks pass, 0 fail |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **227** `PASS:` lines (223 + the four new r82 checks), 0 FAIL; R70 `m3_group_first_under_one_lock` passed |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens), including the guarded final Close |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33**; exit code 0 |
| Hindi check | **1063** screen sentences (1051 − 4 + 16) and 187 server refusals, all with Hindi |
| Committed bundle | OK `d485bb73502f022c` (14 files) on the committed tree |
| Mutation testing | not run (owner's instruction) |

Every walkthrough and R59 run here was standalone, not concurrent with another suite, and no file was edited during the real-API run. The Docker daemons were restarted before it.

## R82 follow-up 9 (14 Dec 2026): Astra's thirteenth review of R82 (`dd113c8`)

The code under review is `7e4597d` (bundle **00bf6b621d7d9383**, service worker included in the same commit). It covers:
- M1: an ordinary Save that fails after the person has left its form (Cancel or another screen) no longer says "Your values are still here". A failure that shows nothing was recorded asks for the entry again: 'This entry was not saved or sent. Please enter it again. If the problem continues, write it on the paper slip and inform the Quality Manager.' (Astra's English and Hindi). There are variants for a correction of a refused entry, a shift being closed, handed over or changed meanwhile, and a page taken over by a newer version. A note "An entry was not saved" names the entry (for example "Production · SYN-M1: 47") and stays on the shift and Start screens until "I have entered it again". The message while the form is open is unchanged;
- L1: a grouped rework operation code the catalogue no longer lists is shown as stored ("Rework · bore × 1 Operation"); a catalogue name is still a label in Title Case;
- L2: identifiers are objects (`Ident`), and a sentence holding one is a `Marked` text, never one string with marker characters, so a wheel number or a remark holding U+E000 or U+E001 is shown exactly as stored;
- three new checks in `r82_workflow.js`: `save_failed_after_cancel` (both the stored and the failed case), `operation_fallback` and `marker_data`.

No server file, schema or upgrade script changed.

Astra's decision stands. PR #81 stays in draft.
- **Approved:** one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis.
- **Pending:** physical tablet acceptance. As Astra asked, it now includes the failed ordinary-Save-after-Cancel case, alongside the Cancel-during-wait, rebook-during-lock, failed-read and identifier-display cases.
- **Held:** PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Astra's thirteenth R82 review". Before and after: `r82_before_after.txt`, last section. Astra's package (`R82-dd113c8-review.zip`, with `extra.cjs`) was a sandbox link and was not reachable here; the three checks were written from the review's descriptions (an ordinary production entry of 47 with the tablet's storage delayed; operation code `bore`; U+E000 in a wheel number and remarks).

The walkthrough files `results.json`, `r59_screens.json`, `r59_reconciliation.json`, `r77_rehearsal.json`, `walkthrough_days.json` and `register_export_expected.json`, and the top-level screenshots, come from the full run on `7e4597d`. The run was on 14 December, so its dates are one day later than the `dd113c8` files (`walkthrough_days.json` and `register_export_expected.json` differ only in those dates). Against the `dd113c8` files, `r59_reconciliation.json` differs only in the 16 booking IDs, the dates and the shift chosen (A instead of C, by the time of day); no number changed. 100 of the 112 top-level screenshots differ (dates, times and booking numbers). In `screenshots/r82/`, two screenshots are new (`r82_save_failed_after_cancel`, `r82_operation_fallback`), and eight were retaken with no change of content. `marker_data` takes no screenshot: the two characters are not visible.

| Check | Result |
|---|---|
| Unit | **643 of 643** (on `7e4597d`) |
| Integration | not rerun (no server file changed since `364a249`: 265 of 265) |
| `r82_workflow.js` (mocked server, 51 checks) | **51 of 51**. The three new checks on the `dd113c8` tablet: **0 of 3** (`save_failed_after_cancel` passes its stored case and fails its failed case) |
| Earlier rounds' workflows (mocked) | all 21 pass, with the same counts as before |
| `shop_handover`, `reviewer_cover`, r53–r59 (mocked, as the real-API run calls them) | **47** checks pass, 0 fail |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **223** `PASS:` lines (220 + the three new r82 checks), 0 FAIL; R70 `m3_group_first_under_one_lock` passed |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens), including the guarded final Close |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33**; exit code 0 |
| Hindi check | **1051** screen sentences (1043 + 8 new) and 187 server refusals, all with Hindi |
| Committed bundle | OK `00bf6b621d7d9383` (14 files) on the committed tree |
| Mutation testing | not run (owner's instruction) |

Every walkthrough and R59 run here was standalone, not concurrent with another suite, and no file was edited during the real-API run. The Docker daemons were restarted before it.

## R82 follow-up 8 (13 Dec 2026): Astra's twelfth review of R82 (`17d87b4`)

The code under review is `7ba0c34` (bundle **e94ec4ff448b5614**, service worker included in the same commit). The evidence commit after it changes one test only (see the screenshot note below). It covers:
- M1: Cancel during a wait ends the submission. The form's send is allowed only while the form is shown and Cancel has not been pressed, checked after every wait:
  - a rebook cancelled while it waits for another tab's rebook lock keeps nothing new and sends nothing (the write asks, inside the lock, whether the send was cancelled);
  - a rebook cancelled after its request was kept sends nothing. The request keeps its number under "Pending rebooks", and the tablet says 'Cancelled. Nothing was sent. The request is kept on this tablet under "Pending rebooks".' (with Hindi). Only the "Pending rebooks" card is drawn again;
  - a correction cancelled during its read of the saved entries sends nothing;
  - an ordinary Save is saved once pressed; after Cancel no next form is opened over the screen the person moved to, and a failure is shown as a message there;
- L2: only the identifier put into a heading keeps its spelling. Each identifier is marked where it is inserted and becomes its own text node; the `keep` lists are gone, so wheel number `wheel` no longer leaves the label "wheel" in lower case;
- L1: the walkthrough's approval clicks, the dialog's fill and OK, the waits after OK, the server read in `approveQueue` and the review filter are all bounded by the deadline. A click that cannot be made in time is not made and the dialog is cancelled. Without a deadline, a missing dialog still fails the step;
- L3: the two final waits of R70 `m3_group_first_under_one_lock` are inside the diagnostic, which also reports the message shown and the group slots left. The assertion stays strict;
- four new checks in `r82_workflow.js`: `cancel_during_lock` (two parts), `cancel_during_read`, `heading_label` and `approval_actionable`.

A complete Fable check of the first correction (`0ac7c5d`) found one Medium, six Low and three nits. Nine are fixed in `7ba0c34`; the tenth (the non-form callers pass no form check) is intended. The Medium: a rebook cancelled while it waited for the lock was still written to the tablet after Cancel. Part A of `cancel_during_lock` fails on `0ac7c5d` ("nothing new kept for a send cancelled while it waited for the lock") and passes now. No server file, schema or upgrade script changed.

Astra's decision stands. PR #81 stays in draft.
- **Approved:** one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis.
- **Pending:** physical tablet acceptance. As Astra asked, it now includes both Cancel-during-wait cases, alongside the rebook-during-lock, failed-read and identifier-display cases.
- **Held:** PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Astra's twelfth R82 review". Before and after: `r82_before_after.txt`, last section. Astra's package (`R82-17d87b4-review.zip`) was a sandbox link and was not reachable here; the checks were written from the review's reproduction steps (OK disabled 1.8 s, deadline 1 s).

The walkthrough files `results.json`, `r59_screens.json`, `r59_reconciliation.json` and `r77_rehearsal.json`, and the top-level screenshots, come from the full run on `7ba0c34`. `walkthrough_days.json` and `register_export_expected.json` are unchanged. Against the `17d87b4` files, `r59_reconciliation.json` differs only in the 16 booking IDs; no number changed. 74 of the 112 top-level screenshots differ (times and booking numbers). In `screenshots/r82/`, three screenshots are new (`r82_cancel_during_lock`, `r82_cancel_during_read`, `r82_heading_label`), and seven were retaken with no change of content.

Screenshot note: the first `r82_cancel_during_lock` showed the pending card saying "The server's answer was not about this booking and request". That came from the check's mocked server, which did not answer `GET /submissions/{id}` (the tablet correctly treated an empty answer as not about this booking). The check's mock now answers for the booking, and the card shows the ordinary state: "The server has not booked your request ... You can send the same request again." The tablet code is unchanged; the check passes as before.

| Check | Result |
|---|---|
| Unit | **643 of 643** |
| Integration | not rerun (no server file changed since `364a249`: 265 of 265) |
| `r82_workflow.js` (mocked server, 48 checks) | **48 of 48**. The three new tablet checks on the `17d87b4` tablet: **0 of 3**; `approval_actionable` on the `17d87b4` helpers: the helper returned 14,220 ms after the deadline. Part A of `cancel_during_lock` on `0ac7c5d`: fails (the Fable Medium) |
| Earlier rounds' workflows (mocked) | all 21 pass, with the same counts as before |
| `shop_handover`, `reviewer_cover`, r53–r59 (mocked, as the real-API run calls them) | **47** checks pass, 0 fail |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **220** `PASS:` lines (216 + the four new r82 checks), 0 FAIL; R70 `m3_group_first_under_one_lock` passed |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens), including the guarded final Close |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33**; exit code 0 |
| Hindi check | **1043** screen sentences (1042 + the "Cancelled. Nothing was sent. ..." sentence) and 187 server refusals, all with Hindi |
| Committed bundle | OK `e94ec4ff448b5614` (14 files) on the committed tree |
| Mutation testing | not run (owner's instruction) |

Every walkthrough and R59 run here was standalone, not concurrent with another suite. A first real-API run on `0ac7c5d` was discarded: I edited `register.js` while it ran, so its offline-app repair check (B14 H2) failed. The run reported here had no edits during it. The Docker daemons were restarted before it.

## R82 follow-up 7 (13 Dec 2026): Astra's eleventh review of R82 (`e525311`)

The code under review is `9efa806` (bundle **e5e7a542cfd30933**, service worker included in the same commit). It covers:
- M1: a rebook that waited for another tab's rebook lock is checked again after the request is kept, immediately before `POST /rebook`. A booking that became ambiguous meanwhile sends nothing; the kept request keeps its number under "Pending rebooks";
- M2: the fresh check has three outcomes. A failed read of the tablet's saved entries is "could not check", never "clear": nothing is sent, the form keeps its values, and the tablet says "This tablet could not check the saved entry. Nothing was sent. Try again or ask the Quality Manager." (Astra's English and Hindi);
- M3: identifiers in Title Case headings keep their exact spelling (wheel numbers, machine and operation codes, booking references, person names in dialog titles; also any word mixing letters and digits across a hyphen);
- answer 3: the held card quotes the option: '"No rejects" was selected when this entry was saved. Confirmation is pending.';
- L1: with no open shift, the operator's saved entries are read before the first Start screen is drawn;
- L2: the walkthrough's approval helpers check the deadline immediately before each approval click, cancel a dialog reached late, and wait for their own steps to stop before returning;
- the R70 diagnostic on every failure path of `m3_group_first_under_one_lock`; the assertion stays strict;
- six new checks in `r82_workflow.js`: `during_lock`, `read_error_correct`, `read_error_rebook`, `fresh_start`, `heading` and `approval_deadline`.

`tools/register/i18n_check.js` now also collects a sentence constant that opens with a quote mark, so the M3 sentence stays checked. No server file, schema or upgrade script changed.

Astra's decision stands. PR #81 stays in draft.
- **Approved:** one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis.
- **Pending:** physical tablet acceptance (with the rebook-during-lock, failed-read and identifier-display cases, as Astra asked).
- **Held:** PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Astra's eleventh R82 review". Before and after: `r82_before_after.txt`, last section. Astra's package (`R82-e525311-review.zip`) was a sandbox link and was not reachable here; the checks were written from the reproduction steps in the review.

The walkthrough files `results.json`, `r59_screens.json`, `r59_reconciliation.json` and `r77_rehearsal.json`, and the top-level screenshots, come from the full run on this code. `walkthrough_days.json` and `register_export_expected.json` are unchanged. Against the `e525311` files, `r59_reconciliation.json` differs in the 16 booking IDs and in the shift chosen (C instead of B: the fixture takes the current available shift first, as Astra observed); no number changed. 81 of the 112 top-level screenshots differ (times and booking numbers). In `screenshots/r82/`, five screenshots are new (`r82_rebook_during_lock`, `r82_read_error_correct`, `r82_read_error_rebook`, `r82_fresh_start`, `r82_heading_wheel_number`), and `r82_held_confirmation` shows the quoted option.

| Check | Result |
|---|---|
| Unit | **643 of 643** |
| Integration | not rerun (no server file changed since `364a249`: 265 of 265) |
| `r82_workflow.js` (mocked server, 44 checks) | **44 of 44**. The five new tablet checks on the `e525311` tablet: **0 of 5**; `approval_deadline` on the `e525311` helpers: the OK was clicked after the helper returned |
| Earlier rounds' workflows (mocked) | all 21 pass, with the same counts as before |
| `shop_handover`, `reviewer_cover`, r53–r59 (mocked, as the real-API run calls them) | **47** checks pass, 0 fail |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **216** `PASS:` lines (210 + the six new r82 checks), 0 FAIL; R70 `m3_group_first_under_one_lock` passed |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens), including the guarded final Close |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33**; exit code 0 |
| Hindi check | **1042** screen sentences (1041 + the "could not check" sentence; the M3 sentence is collected again) and 187 server refusals, all with Hindi |
| Committed bundle | OK `e5e7a542cfd30933` (14 files) on the committed tree |
| Mutation testing | not run (owner's instruction) |

Every walkthrough and R59 run here was standalone, not concurrent with another suite. The Docker daemons were restarted before the real-API run (their time limit was about to end).

## R82 follow-up 6 (13 Dec 2026): Astra's tenth review of R82 (`443a062`)

The code under review is `013b25a` (bundle **c9bca1c3cb8ca99e**, service worker included in the same commit). It covers:
- M1: no Correct and no rebook of an ambiguous booking from any screen. The tablet works out the operator's ambiguous numbers from its own outbox, whatever the screen, and reads the outbox again before a correction or rebook opens and again before it is sent;
- M2: a booking returned twice (lower and upper case) is still one held card; the ambiguous exclusion comes before the repeated-copy rule;
- M3: the held production card says "No rejects was selected when this entry was saved. Confirmation is pending." instead of "(confirmed)";
- the shorter waiting chips (Astra's English and Hindi);
- L1: the walkthrough's final Close of GDC day 2 shift B runs only when the queue is cleared within its 30 s deadline (every inner step bounded), and the remaining immediate approval-list reads of the GDC correction sequence are bounded state checks;
- the R70 diagnostic Astra asked for (the group slot as read at the locked decision point, and the order of requests); the assertion stays strict;
- the owner's request: English headings on the register screens are in Title Case. Workbook file names and other data written into a heading keep their exact spelling;
- five new checks in `r82_workflow.js`: `change_station`, `correct_recheck`, `returned_twice`, `held_confirmation` and `waiting_chips`.

The tests that compared heading text now expect Title Case or match without regard to case (38 heading locators in 20 test files). No assertion was removed. No server file, schema or upgrade script changed.

Astra's decision stands. PR #81 stays in draft.
- **Approved:** one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis.
- **Pending:** physical tablet acceptance.
- **Held:** PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Astra's tenth R82 review". Before and after: `r82_before_after.txt`, last section. Astra's package (`R82-443a062-review.zip`) was not reachable here. The checks were written from the review's descriptions of `change_station`, `returned_twice` and `held_confirmation`.

**For review:** the Hindi of the M3 sentence is my translation ("इस एंट्री को सेव करते समय 'कोई रिजेक्ट नहीं' चुना गया था। पुष्टि बाकी है।"). The chip Hindi is Astra's.

The walkthrough files `results.json`, `r59_screens.json`, `r59_reconciliation.json` and `r77_rehearsal.json`, and the top-level screenshots, now come from the full run on this code. `walkthrough_days.json` and `register_export_expected.json` are unchanged. Against the `443a062` files, `r59_reconciliation.json` differs only in booking IDs (16 values); no number changed. 106 of the 112 top-level screenshots differ, mostly because headings are now in Title Case. In `screenshots/r82/`, every screenshot is retaken (Title Case headings) and `r82_held_confirmation` and `r82_waiting_chip` are new.

| Check | Result |
|---|---|
| Unit | **643 of 643** |
| Integration | not rerun (no server file changed since `364a249`: 265 of 265) |
| `r82_workflow.js` (mocked server, 38 checks) | **38 of 38**. The five new checks on the `443a062` tablet: **0 of 5** |
| Earlier rounds' workflows (mocked) | all 21 pass, with the same counts as before |
| `shop_handover`, `reviewer_cover`, r53–r59 (mocked, as the real-API run calls them) | **47** checks pass, 0 fail |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **210** `PASS:` lines (205 + the five new r82 checks), 0 FAIL |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens), including the guarded final Close |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33** |
| Hindi (`i18n_check.js`) | **1041** screen sentences (1040 + the M3 sentence) and 187 server sentences, every one with Hindi. The waiting chips are labels, outside the sentence count; their Hindi is in `i18n.js` |
| Bundle (`bundle.js --check`, committed tree) | bundle **c9bca1c3cb8ca99e** |
| Password, plant-identifier and name scans of every line added since `5a157b9` | 0 hits |
| File-list scan (`r63` list of repository paths) | 1 hit: the path of the repository's own Hindi check script (as before); a repository file, not plant or brand text |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet | **NOT RUN here**: it needs the physical tablet |

Two runs of the real-API suite on earlier drafts of this follow-up stopped on test expectations that still assumed sentence-case headings (the station heading, a dialog title, the cutover inventory, the plant QM's reconciliation wait). One of them was a real defect, fixed before the final run: the reconciliation heading changed the workbook's file name (`a_very_long…final.xlsx` → `A_Very_Long…Final.xlsx`). File names and other data written into a heading are now left exactly as written. The figures above are from the final run, on the committed code.

## R82 follow-up 5 (13 Dec 2026): Astra's ninth review of R82 (`2a88bb0`)

The code under review is `bf746cb` (bundle **662795f2ad6353a6**, service worker included in the same commit). It covers:
- M1: an ambiguous history holds only its own entry. It stays awaiting under its number and is checked again with backoff, and the entries after it are still sent;
- M2: the ambiguous entry is shown once, as the tablet's card, with its number, Astra's explanation and the Quality Manager instruction. Server copies of that number are left out of the list, the returned card and every figure. The board and summary say it is waiting and is not counted, and no machine is confirmed while it waits;
- the Quality Manager wording (Astra's English and Hindi) and the returned-bookings hint without "not in the list above";
- the walkthrough's final Close of GDC day 2 shift B now waits until the server lists nothing of the shift awaiting approval (bounded at 30 s). The strict Close assertion is kept;
- the R70 `m3_group_first_under_one_lock` failure now reports what it saw. The intermittent failure is still open; its cause is not established;
- two new checks in `r82_workflow.js`: `later_booking` and `visible_hold`.

No server file, schema or upgrade script changed.

Astra's decision stands. PR #81 stays in draft.
- **Approved:** one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis.
- **Pending:** physical tablet acceptance.
- **Held:** PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Astra's ninth R82 review". Before and after: `r82_before_after.txt`, last section. Astra's package (`R82-2a88bb0-review.zip`) was not reachable here. The two checks were written from the review's descriptions of `later_booking` and `visible_hold`.

The walkthrough files `results.json`, `r59_screens.json`, `r59_reconciliation.json` and `r77_rehearsal.json`, and the top-level screenshots, now come from the full run on this code. `walkthrough_days.json` and `register_export_expected.json` are unchanged. Against the `2a88bb0` files, `r59_reconciliation.json` differs only in booking IDs (16 values); no number changed. 74 of the 112 top-level screenshots differ, mostly in dates and IDs. In `screenshots/r82/`, `r82_receipt_ambiguous` is retaken with the new wording and `r82_visible_hold` is new.

| Check | Result |
|---|---|
| Unit | **643 of 643** |
| Integration | not rerun (no server file changed since `364a249`: 265 of 265) |
| `r82_workflow.js` (mocked server, 33 checks) | **33 of 33**. The two new checks on the `2a88bb0` tablet: **0 of 2** |
| Earlier rounds' workflows (mocked) | all 21 pass, with the same counts as before |
| `shop_handover`, `reviewer_cover`, r53–r59 (mocked, as the real-API run calls them) | **47** checks pass, 0 fail |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **205** `PASS:` lines (203 + the two new r82 checks), 0 FAIL |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens), including the final Close that now waits for the approval queue |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33** |
| R70 `m3_group_first_under_one_lock` | 25 of 25 isolated runs under CPU load; not reproduced, cause not established |
| Hindi (`i18n_check.js`) | **1040** screen sentences (1039, less the removed hint, plus two waiting notes) and 187 server sentences, every one with Hindi. The two new board chips are labels, outside the sentence count; their Hindi is in `i18n.js` |
| Bundle (`bundle.js --check`, committed tree) | bundle **662795f2ad6353a6** |
| Password, plant-identifier and name scans of every line added since `5a157b9` | 0 hits |
| File-list scan (`r63` list of repository paths) | 1 hit: the path of the repository's own Hindi check script (as before); a repository file, not plant or brand text |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet | **NOT RUN here**: it needs the physical tablet |

## R82 follow-up 4 (13 Dec 2026): Astra's eighth review of R82 (`d9d117d`)

The code under review is `9335c28` (bundle **11a2ed92802a7bdd**, service worker included in the same commit). It covers:
- M1 and M2: one assessment of the server's history (`historyOf`: exactly one original record and exactly one record of the current version). It is used by the receipt, the look-up, the settlement and the operator's refresh. An ambiguous history keeps the entry awaiting under its own number, with no Correct and no Discard. An amendment still clears the tablet copy;
- M3: a remembered repeat is released only when the row is read to its end and the bookings read match the row's declared total;
- M4: no "Ran, no rejects (confirmed)" and no "Confirmed zero production" while an entry is not shown in full or the shift list is cut at its limit;
- the returned-bookings hint (Astra's English and Hindi);
- bounded, state-specific waits for the two walkthrough checks that failed on Astra's first run;
- five new checks in `r82_workflow.js`.

The shared test helper `pagedRows` (`r75_workflow.js`) takes an optional `row`, so a row's own fields (its total) can disagree with the bookings sent. The seventh-review check `shifted_repeat` now releases A after a Refresh whose count agrees, as the M3 rule requires. No server file, schema or upgrade script changed.

Astra's decision stands. PR #81 stays in draft.
- **Approved:** one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis.
- **Pending:** physical tablet acceptance.
- **Held:** PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Astra's eighth R82 review". Before and after: `r82_before_after.txt`, last section. Astra's regression package (`R82-d9d117d-review.zip`) is in Astra's own sandbox and was not reachable here. The five checks were written from the review's descriptions, and cover its named cases: `receipt`, `incomplete_current`, `incomplete_legacy`, `amended_unique`, `amended_ambiguous`, `capped` and `zero`.

The walkthrough files `results.json`, `r59_screens.json`, `r59_reconciliation.json` and `r77_rehearsal.json`, and the top-level screenshots, now come from the full run on this code. `walkthrough_days.json` and `register_export_expected.json` are unchanged. Against the `d9d117d` files, `r59_reconciliation.json` differs only in booking IDs (16 values); no number changed. 74 of the 112 top-level screenshots differ, mostly in dates and IDs. Three new mocked shots are in `screenshots/r82/`: `r82_receipt_ambiguous`, `r82_row_total` and `r82_board_capped`.

| Check | Result |
|---|---|
| Unit | **643 of 643** |
| Integration | not rerun (no server file changed since `364a249`: 265 of 265) |
| `r82_workflow.js` (mocked server, 31 checks) | **31 of 31**. The five new checks on the `d9d117d` tablet: **0 of 5** |
| Earlier rounds' workflows (mocked) | all 21 pass, with the same counts as before |
| `shop_handover`, `reviewer_cover`, r53–r59 (mocked, as the real-API run calls them) | **47** checks pass, 0 fail |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **203** `PASS:` lines (198 + the five new r82 checks), 0 FAIL |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens), including the two checks that now wait |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33** |
| Hindi (`i18n_check.js`) | **1039** screen sentences (1034 + 5 new) and 187 server sentences, every one with Hindi. The four new board chips are labels (no full stop, outside the sentence count); their Hindi is in `i18n.js` |
| Bundle (`bundle.js --check`, committed tree) | bundle **11a2ed92802a7bdd** |
| Password, plant-identifier and name scans of every line added since `5a157b9` | 0 hits |
| File-list scan (`r63` list of repository paths) | 1 hit: the path of the repository's own Hindi check script, named in the register documentation (added in `364a249`); a repository file, not plant or brand text |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet | **NOT RUN here**: it needs the physical tablet |

## R82 follow-up 3 (13 Dec 2026): Astra's seventh review of R82 (`1259cd9`)

The code under review is `8ab407b` (bundle **fd04121bfa8fd2f4**, service worker included in the same commit). It covers:
- M1: a remembered repeat is released only by a read of the whole row;
- M2: the outbox needs exactly one version-1 record;
- M3: repeats are found in the whole returned answer, in any letter case;
- M4: the machine board follows the server's machine rules, needs `noRejectsConfirmed === true`, and never confirms no rejects while an entry is left out;
- four new checks in `r82_workflow.js`.

The shared test helper `pagedRows` (`r75_workflow.js`) takes an optional `digest`, so a server can be simulated whose digest misses a change of the row. No server file, schema or upgrade script changed.

Astra's decision stands. PR #81 stays in draft.
- **Approved:** one supervised, release-signed diagnostic tablet on the isolated synthetic instance, and separately supervised mixed-build diagnosis.
- **Pending:** physical tablet acceptance.
- **Held:** PR merge, plant-server installation, parallel running, live capture, and retiring the sheets or the DPR.

Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Astra's seventh R82 review". Before and after: `r82_before_after.txt`, last section. Astra's regression package (`R82-1259cd9-review.zip`) is in Astra's own sandbox and was not reachable here. The four checks were written from the review's descriptions.

The walkthrough files `results.json`, `r59_screens.json`, `r59_reconciliation.json` and `r77_rehearsal.json`, and the top-level screenshots, now come from the full run on this code. `walkthrough_days.json` and `register_export_expected.json` are unchanged. Against the `3797496` files, `r59_reconciliation.json` differs only in booking IDs (16 values); no number changed. 73 of the 112 top-level screenshots differ, mostly in dates and IDs. Three new mocked shots are in `screenshots/r82/`: `r82_shifted_repeat`, `r82_returned_case` and `r82_machine_board_confirm`.

| Check | Result |
|---|---|
| Unit | **643 of 643** |
| Integration | not rerun (no server file changed since `364a249`: 265 of 265) |
| `r82_workflow.js` (mocked server, 26 checks) | **26 of 26**. The four new checks on the `1259cd9` tablet: **0 of 4** |
| Earlier rounds' workflows (mocked) | all 21 pass, with the same counts as before |
| `shop_handover`, `reviewer_cover`, r53–r59 (mocked, as the real-API run calls them) | **47** checks pass, 0 fail |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **198** `PASS:` lines (194 + the four new r82 checks), 0 FAIL |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens) |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33** |
| Hindi (`i18n_check.js`) | 1034 screen sentences and 187 server sentences, every one with Hindi. The new board state is a chip label (no full stop, so outside the check's sentence count); its Hindi is in `i18n.js` |
| Bundle (`bundle.js --check`, committed tree) | bundle **fd04121bfa8fd2f4** |
| Password, plant-identifier and name scans of every line added since `5a157b9` | 0 hits |
| File-list scan (`r63` list of repository paths) | 1 hit: the path of the repository's own Hindi check script, named in the register documentation (added in `364a249`); a repository file, not plant or brand text |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet | **NOT RUN here**: it needs the physical tablet |

## R82 follow-up 2 (13 Dec 2026): Astra's sixth review of R82 (`00bc7af`)

The code under review is `3797496` (bundle **c168cfdef82b5fbc**). Two commits on `00bc7af`:
- `51dc7b2`: M1 (Save reads every control as shown), M2 (remembered repeats hold hidden chosen bookings, checked again at Confirm), M3 (repeats found before the one-level status filter and before the tablet's reconciliation), M4 (operator figures need whole-number quantities), the "entries" wording, and five new checks in `r82_workflow.js`;
- `3797496`: the service worker's bundle list, which `51dc7b2` left naming the previous bundle. The runs below used the working tree, which already held it; the bundle check passes on the committed tree.

No server file, schema or upgrade script changed.

Astra's decision stands. PR #81 stays in draft. Approved: the supervised diagnostic tablet on the isolated synthetic instance, with mixed-build cases run separately. Held: PR merge, plant-server installation, parallel running, live capture and retiring the sheets or the DPR. Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Astra's sixth R82 review". Before and after: `r82_before_after.txt`, last section. Astra's own regression script was not available in this environment; the five checks were written from the review's descriptions.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `r77_rehearsal.json`, `walkthrough_days.json`, `register_export_expected.json`) and the top-level screenshots now come from the full run on this code. Against the `40da311` files they differ only in booking IDs, times and the shift letter of the reconciliation day; every number in `r59_reconciliation.json` is unchanged. 84 of the 112 top-level screenshots differ, mostly in dates and IDs. Three new mocked shots are in `screenshots/r82/`: `r82_form_choice_moved`, `r82_hidden_repeat_member` and `r82_one_level_status`.

| Check | Result |
|---|---|
| Unit | **643 of 643** |
| Integration | not rerun (no server file changed since `364a249`: 265 of 265) |
| `r82_workflow.js` (mocked server, 22 checks) | **22 of 22**. The five new checks on the `00bc7af` tablet: **0 of 5** |
| Earlier rounds' workflows (mocked) | all 21 pass, with the same counts as before |
| `shop_handover`, `reviewer_cover`, r53–r59 (mocked, as the real-API run calls them) | **47** checks pass, 0 fail |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **194** `PASS:` lines (189 + the five new r82 checks), 0 FAIL |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens) |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33** |
| Hindi (`i18n_check.js`) | 1034 screen sentences and 187 server sentences, every one with Hindi |
| Bundle (`bundle.js --check`, committed tree) | bundle **c168cfdef82b5fbc** |
| Password, plant-identifier and name scans of every line added since `5a157b9` | 0 hits |
| File-list scan (`r63` list of repository paths) | 1 hit: the path of the repository's own Hindi check script, named in the register documentation (added in `364a249`); a repository file, not plant or brand text |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet | **NOT RUN here**: it needs the physical tablet |

## R82 follow-up (13 Dec 2026): Astra's fifth review of R82 (`e2817d4`)

The code under review is `40da311` (bundle **d840ed0d0f3a666f**). Two commits on `e2817d4`:
- `3407708`: M1 (queue boundary), M2 (capped Refresh), M3 (operator screens), M4 (text at Save), the three Low items, the Hindi stage and category labels, and five new checks in `r82_workflow.js`;
- `40da311`: the operator's readability rule. The first M3 change used the reviewers' full field check on the operator's own list. In the first full run, r54 M2 then stopped ("timed out waiting for the first list on the board"), because that older operator fixture has no version stamps. Bookings are now held back there only for a repeated ID or a missing or ambiguous current version. That first run was stopped and is not scored. An earlier start had failed at once because the Docker daemon was down after a container restart; it is not scored either.

No server file, schema or upgrade script changed.

Astra's decision stands. PR #81 stays in draft. Approved: the supervised diagnostic tablet on the isolated synthetic instance, with mixed-build cases run separately. Held: PR merge, plant-server installation, parallel running, live capture and retiring the sheets. Nothing was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Astra's fifth R82 review". Before and after: `r82_before_after.txt`, last section.

The walkthrough files and the top-level screenshots came from the full run on `40da311` (since replaced by the run above). Against the `364a249` files, they differ only in run identifiers, run dates and the shift letter of the reconciliation day; the R59 reconciliation totals are unchanged. 100 of the 112 top-level screenshots differ, mostly in dates and IDs. Three new mocked shots are in `screenshots/r82/`: `r82_queue_boundary_rework`, `r82_capped_refresh_held` and `r82_operator_repeated`.

| Check | Result |
|---|---|
| Unit | **643 of 643** |
| Integration | not rerun (no server file changed since `364a249`: 265 of 265) |
| `r82_workflow.js` (mocked server, 17 checks) | **17 of 17**. The four new M checks on the `e2817d4` tablet: **0 of 4** |
| Earlier rounds' workflows (mocked) on `40da311` | all 21 pass, with the same counts as on `364a249` |
| `shop_handover`, `reviewer_cover`, r53–r59 (mocked, as the real-API run calls them) on `40da311` | all pass |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **189** `PASS:` lines (184 + the five new r82 checks), 0 FAIL |
| Synthetic walkthrough (real API) | **286 of 286** (91 screenshots; axe on 15 screens) |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33** |
| Hindi (`i18n_check.js`) | 1032 screen sentences and 187 server sentences, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **d840ed0d0f3a666f** |
| Password, plant-identifier, brand-name and name scans of every line added since `5a157b9` | 0 hits |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet | **NOT RUN here**: it needs the physical tablet |

## R82 check (12 Dec 2026): Astra's review of R81, the owner's corrections, the Fable check, Astra's four reviews of R82 and two complete checks

Built on R81 (`5a157b9`), isolated test instances only. The code under review is `364a249` (bundle **64c349b91d4e31cb**). It carries:
- the first R82 round (`f53994e`);
- the owner's corrections (`f38d44d`, `d69bfa3`);
- the Fable check fixes (`791c297`);
- Astra's review of `791c297` (`65991b8`: M1 across summary rows, L1);
- Astra's review of `65991b8` (`7cb0375`: M1 across the pages of one row);
- Astra's review of `7cb0375` (`bba52a9`: M1 after Refresh);
- Astra's review of `bba52a9` (`a120a72`: Refresh on a server that ignores `through`);
- the first complete Fable and Sonnet check (`656800a`: die rates, Top 3 and machine state without setting usage, booking points in Hindi, layout);
- the second complete Sonnet check and then Fable check (`364a249`: Post Operations records no casting day, the operator summary's setting line, Hindi for the entry checks, dashboard rounding, labels and headings).

Astra's decision: PR #81 stays in draft until the mixed-build refresh case is corrected. The fix and its check are in `a120a72` and kept since. Supervised synthetic diagnosis can continue. Plant-server installation, parallel running, live capture and retiring the plant sheets or the DPR stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Round R82", "R82 review follow-up", "R82 Fable check", "Astra's R82 reviews", "R82 final Fable and Sonnet check" and "R82 second check". Before and after: `r82_before_after.txt`. It holds the R82 checks on R81's tablet code and on each R82 tablet change, Astra's failed R81 walkthrough check as reported, and the full runs on `f38d44d`, `d69bfa3`, `a120a72`, `656800a` and `364a249`. No schema change and no upgrade script; the complete checks changed four server figures and the Post Operations casting-day rule.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `r77_rehearsal.json`, `walkthrough_days.json`, `register_export_expected.json`) came from the full run on `364a249` (the follow-up above replaced them with the `40da311` run). Against the files from the `d69bfa3` run (`58432e3`), they differ only in run identifiers (booking, group and press IDs, times); `walkthrough_days.json` and `register_export_expected.json` are unchanged. 104 of the 112 top-level screenshots differ from R75's, the rest are identical. The top-level screenshots all come from that run (real API), because the complete checks changed the layout. `screenshots/r82/` comes from `r82_workflow.js` (mocked server). Everything is synthetic. Mocked results and real-API results are listed apart.

| Check | Result |
|---|---|
| Unit | **643 of 643** on `364a249` |
| Integration on SQL Server (full run) | **265 of 265** on `364a249` |
| `r82_workflow.js` (mocked server, 12 checks) | **12 of 12**. On `bba52a9` **11 of 12**: `repeated_after_refresh` fails in Astra's case, pages [A, B] [A] on a server that ignores `through`. On `7cb0375` 11 of 12: `repeated_after_refresh` fails from its first case. On `65991b8` 10 of 12 (also `repeated_across_pages`). On `791c297` 8 of 12 (also `repeated_across_rows` and `l1_programmatic_value`). On `d69bfa3` and `a2ead37` 5 of 12. On R81 0 of 12 |
| Earlier rounds' workflows (mocked) on `364a249` | all 21 pass: r60 4/4, r61 12/12, r62 10/10, r63 11/11, r64 7/7, r65 11/11, r66 10/10, r67 15/15, r69 16/16, r70 10/10, r71 6/6, r72 7/7, r73 6/6, r74 8/8, r75 9/9, r76 7/7, r77 6/6, r78 3/3, r79 9/9, r80 3/3, r81 3/3 |
| `b14_recovery.js` (staged release, r55–r67, r69–r82) | **184** `PASS:` lines, 0 FAIL |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1, real API) | **286 of 286** (91 screenshots; axe on 15 screens) |
| `r59_screens.js`, real API, two levels | **123 of 123** (19 screenshots) |
| R59 reconciliation | totals as before (only booking IDs differ) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33** |
| Hindi (`i18n_check.js`) | 1030 screen sentences and 187 server sentences (refusals and, new, the entry checks in `RegisterRules.cs`), every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **64c349b91d4e31cb** |
| Password, plant-identifier, brand-name and name scans of every line added since `5a157b9` | 0 hits |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet (the 12 trial cases in the README) | **NOT RUN here**: it needs the physical tablet |

The full real-API runs on `a120a72` and `656800a` also passed (on `656800a`: recovery 184, walkthrough 286 of 286, R59 screens 123 of 123, rehearsal 33 of 33); they are intermediate evidence. The R82 screenshots were taken again on `364a249`: three show the complete checks' layout (`r82_range_order_hi`: wider filters; `r82_m1_rejection_2031_02_29` and `r82_m2_booking_time_2031_02_29`: the held card in view below the header) and were replaced; the other three are identical. The paging and refresh checks take no screenshot. Full real-API runs started on `791c297`, `65991b8`, `7cb0375` and `bba52a9` were each stopped part-way, unscored, when the next tablet fix began; their partial output is not used.

Astra's independent R81 run had the walkthrough at 285 of 286 (B3 H4 read before the card after the close); that result is kept in `r82_before_after.txt`. Clean R82 runs do not prove the intermittent stops are gone; the checks now report a timeout as a failure with what was on screen.

## R81 check (12 Dec 2026): Astra's review of R80

Built on R80 (`644368e`), isolated test instances only. Astra's decision on R80: the combined R79/R80 build is approved for one supervised release-signed tablet on the isolated synthetic instance, for diagnosis, with mixed builds run separately. Physical tablet acceptance is still required. Plant-server installation, parallel running, live capture and retiring the plant sheets or the DPR stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Round R81". Before and after: `r81_before_after.txt`, with the R81 checks on R80's tablet code, the isolation move and the older checks run again. No schema change and no upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `r77_rehearsal.json`, `walkthrough_days.json`, `register_export_expected.json`) come from the full run on this branch. Only synthetic booking ids differ from R80's run; the reconciliation totals, the walkthrough days and the expected export do not. The top-level screenshots are left as R75's run made them, except the two `r77_rehearsal_*.jpg` (real API). `screenshots/r81/` comes from `r81_workflow.js` (mocked server). Everything is synthetic. Mocked results and real-API results are listed apart.

| Check | Result |
|---|---|
| Unit | **641 pass** |
| Integration on SQL Server (full run, real API) | **265 of 265**. `R61_H3_H4` now has a day of its own (27 July 2034) |
| `r81_workflow.js` (mocked server) | **3 of 3**; on R80's tablet code **0 of 3**. On R80, casting dates 2031-02-29, 2032-04-31, 0000-01-01, 2032-01-01junk and 2032-02-29T00:00:00 kept Confirm on; the browser said "Please enter a valid value. The two nearest valid values are 1 and 2." for 1.5; no range note named the date that moved |
| `r80_workflow.js` (mocked server) on R81 | **3 of 3** (q2 accepts R80's or R81's note wording) |
| `r79_workflow.js` (mocked server) on R81 | **9 of 9** |
| `b14_recovery.js` (staged release, r55–r67, r69–r81) | **172 PASS, 0 FAIL** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1, real API) | **286 of 286**, 91 screenshots, axe on 15 screens. Check 09 now waits (bounded, 30 s) for either the Close shift button or the closed state |
| `r59_screens.js`, real API, two levels | **123 of 123**, 19 screenshots. The weld row now waits for either the recorded line or the row's button, and opens the row only when it is closed and nothing is recorded |
| R59 reconciliation | totals as R80 (only booking ids differ) |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33** |
| Hindi (`i18n_check.js`) | 1013 screen sentences and 142 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **4ce54f87918eb497** |
| Password, plant-identifier, brand-name and name scans of every line added since `644368e` | 0 hits |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet (the 12 trial cases in the README) | **NOT RUN here**: it needs the physical tablet |

The first full real-API run stopped at once: a quote in the recovery run's summary line made `b14_recovery.js` a syntax error, so nothing ran. That was fixed (`47a97bb`, `node --check` passes) and the second full run is the one above.

## R80 check (12 Dec 2026): the owner's review of R79

Built on R79 (`de1fb99`), isolated test instances only. The owner tested R79 on synthetic data and a disposable SQL Server and asked for three issues to be resolved before approving it: the tablet accepting a transfer of 100,000 (the server's limit is 99,999), a 32-day inclusive range passing the stated 31-day limit, and a paging test that failed when another test had booked on its day. Astra's decision on R78 stands: one supervised release-signed tablet on the isolated synthetic instance, yes, for diagnosis; plant-server installation, parallel running and live capture on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each issue became: [README.md](../../register/README.md), "Round R80". Before and after: `r80_before_after.txt`, with the R80 checks on R79's tablet and server and the isolation reproduction. No schema change and no upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `r77_rehearsal.json`, `walkthrough_days.json`, `register_export_expected.json`) come from the full run on this branch. Only synthetic ids and the historical shift letter of the run's clock time differ from R79's run; the figures do not. The top-level screenshots are left as R75's run made them, except the two `r77_rehearsal_*.jpg` (real API). `screenshots/r80/` comes from `r80_workflow.js` (mocked server). Everything is synthetic. Mocked results and real-API results are listed apart.

| Check | Result |
|---|---|
| Unit | **641 pass** |
| Integration on SQL Server (full run, real API) | **265 of 265** (new `RegisterR80Tests` 1). On `de1fb99`'s server the range test fails at its first 32-day read: the summary answered 200. `R57_M1` now has a day of its own; on the old day, R57_H3 followed by R57_M1 in one database failed as the owner saw (`Expected [84c0…, 2b42…] Actual [3612…, 84c0…]`) |
| `r80_workflow.js` (mocked server) | **3 of 3**; on R79's tablet code **0 of 3**. On R79 a transfer, rejection or rework of 100,000 and a leak test with no or an unreadable casting date kept Confirm on; the form's own check said nothing above 99,999 (only the browser's bound stopped it); a range of 41 days was asked for |
| `r79_workflow.js` (mocked server) on R80 | **9 of 9** |
| `b14_recovery.js` (staged release, r55–r67, r69–r80) | **169 PASS, 0 FAIL** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1, real API) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels | **123 of 123**, 19 screenshots; R59 on its own day 2026-12-13. A first full run stopped here once (a 30 s wait for the weld row's *Open* button after Rework PASS, in the step that opens the row again when the recorded line is not yet shown); recovery, walkthrough and the R80 checks had passed in it. The R59 screens alone, then a second full run, passed 123 of 123. Nothing R80 changed is on that path |
| R59 reconciliation | totals as R79 |
| R77 rehearsal (real API, own `QRR77_*` databases) | **33 of 33** |
| Hindi (`i18n_check.js`) | 1003 screen sentences and 142 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **e6caea095c191205** |
| Password, plant-identifier, brand-name and name scans of every line added since `de1fb99` | 0 hits |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet (the 12 trial cases in the README) | **NOT RUN here**: it needs the physical tablet |

## R79 check (12 Dec 2026): Astra's review of R78

Built on R78 (`3eb89c5`), isolated test instances only. Astra's decision on R78: fit for the supervised diagnostic tablet trial. One supervised release-signed tablet on the isolated synthetic instance: yes, for diagnosis, with mixed builds run separately. Plant-server installation, parallel running and live capture stay on hold, and the plant sheets and the DPR stay in use. Nothing in this round was installed, published, merged or connected to the plant. Dashboard store version 49 and the B6 package were not touched.

What each finding became: [README.md](../../register/README.md), "Round R79", which also holds the trial-case table and Astra's answers. Before and after: `r79_before_after.txt`, with the R79 tests failing on `3eb89c5` and the older expectations that changed. The 20,000-booking measurement on both builds: `r79_measure.json` (R79) and `r79_measure_before.json` (R78), on synthetic data. No schema change and no upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `r77_rehearsal.json`, `walkthrough_days.json`, `register_export_expected.json`) come from the full run on this branch. Only the days and synthetic ids differ from R78's run; the figures do not. The top-level screenshots are left as R75's run made them, except the two `r77_rehearsal_*.jpg` (real API). `screenshots/r79/` comes from `r79_workflow.js` (mocked server). Everything is synthetic. Mocked results and real-API results are listed apart.

| Check | Result |
|---|---|
| Unit | **641 pass** |
| Integration on SQL Server (full run, real API) | **264 of 264** (new `RegisterR79Tests` 3, `RegisterR79HookTests` 2). On `3eb89c5`'s server: **0 of 3**. There a row page read every booking of the range (9 SQL pages for a row of 4), `through` was ignored (one page), and the deep refresh answered 100 bookings, not 5,100. The hook tests need a hook R78 does not have |
| 20,000 bookings, refresh to page 51 | R78, 50 page reads: **230,054 ms**, 550 SQL pages, 59,775 MB allocated. R79, one `through` read: **3,828 ms**, 6 SQL pages, 1,126 MB. Two reviewers at once on R79: **4,433 ms**, with 0 reads started again while an unrelated shop booked 137 times. In-process server, SQL Server in Docker, one machine |
| `r79_workflow.js` (mocked server) | **9 of 9**; on R78's tablet code **1 of 9**. On R78 a leak test with no result read Pass and stayed confirmable; same-version differences were not compared; the old wording was used; a refresh made 4 page reads; a late 401 signed out; a late failure marked the tablet Offline; a lookup ended at its bound said Offline; 403 showed "Press Refresh". The one that already held on R78 was the late 401 after a new sign-in |
| `b14_recovery.js` (staged release, r55–r67, r69–r79) | **166 PASS, 0 FAIL**. Two earlier runs stopped: one at `r76 m3` (a capped `through` read was followed by more pages; the tablet is fixed), one at `r78 m1`/`m2` (R79 says more, so the expectations were widened). See `r79_before_after.txt` |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1, real API) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels | **123 of 123**, 19 screenshots; R59 on its own day 2026-12-13 |
| R59 reconciliation | totals as R78 |
| R77 rehearsal (real API, two levels, own `QRR77_*` databases) | **33 of 33** |
| Hindi (`i18n_check.js`) | 1002 screen sentences and 142 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **be47f428a9000c89** |
| Password, plant-identifier, brand-name and name scans of every line added since `3eb89c5` | 0 hits |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet (the 12 trial cases in the README) | **NOT RUN here**: it needs the physical tablet |

## R78 check (11 Dec 2026): Astra's review of R77

Built on R77 (`7741c55`), isolated test instances only. Astra's decision on R77: one supervised release-signed tablet on the isolated synthetic instance, yes, for diagnosis (mixed builds run separately); plant-server installation, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published, merged or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding became: [README.md](../../register/README.md), "Round R78". Before and after (the R78 tests failing on `7741c55`): `r78_before_after.txt`. The 20,000-booking measurement: `r78_measure.json` (synthetic clones). No schema change and no upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `r77_rehearsal.json`; `walkthrough_days.json` and `register_export_expected.json` came out byte-identical) come from the full run on this branch; the top-level screenshots are left as R75's run made them, except the two `r77_rehearsal_*.jpg` (real API, now on the rehearsal's own databases); `screenshots/r78/` from `r78_workflow.js` (mocked server). Everything is synthetic. Mocked results and real-API results are listed apart.

| Check | Result |
|---|---|
| Unit | **641 pass** |
| Integration on SQL Server (full run, real API) | **259 of 259** (new `RegisterR78Tests` 5, `RegisterR78HookTests` 1). On `7741c55`'s server: **0 of 5** (lookup read all 7 pages; 20,000 bookings timed out after 100 s; a cover on another day refused `503 rows_changing`; a second-level amendment not read again; a role changed during the read still answered 200 with rows) |
| 20,000 bookings (10,000 MR rejections, 10,000 reworks with a PASS) | rows **7,994 ms**, 11 SQL pages; resolve of one booking **114 ms**, 1 page; refusal at 20,001 **48 ms**, 0 pages (in-process server, SQL Server in Docker, one machine) |
| R77 rehearsal (real API, `ApprovalLevels` = 2, own `QRR77_*` databases) | **33 of 33** (as R77: page 52 stored exactly the two chosen bookings; failed migration never offered *Send again*) |
| `r78_workflow.js` (mocked server) | **3 of 3**; on R77's tablet code **0 of 3** (M1 judged by the card; M2 all six contradictions kept Confirm on; L1 no bound). L1 measured at its real length: ended after **60.3 s**, lock released, the late PASS unused |
| `b14_recovery.js` (staged release, r55–r67, r69–r78) | **157 PASS, 0 FAIL** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1, real API) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels | **123 of 123**, 19 screenshots; R59 on its own day 2026-12-12 |
| R59 reconciliation | totals as R77 |
| Hindi (`i18n_check.js`, now also counting refusals with nested result types) | 995 screen sentences and **142** server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **4b94cc9458d99e41** |
| Password, plant-identifier, workbook, brand-name and name scans of every line added since `7741c55` | 0 hits |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet (mixed builds apart; same-row v1/v2 disagreement added) | **NOT RUN here**: it needs the physical tablet; to record POST count, stored decision count, the reminder in each tab and the actual lock wait |

## R77 check (11 Dec 2026): Astra's review of R76

Built on R76 (`88738e4`), isolated test instances only. Plant-server installation, parallel running and live capture stay on hold (Astra's decision on R76); the plant sheets and the DPR stay in use. Nothing in this round was installed, published, merged or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding became: [README.md](../../register/README.md), "Round R77". Before and after (the R76 findings and the new checks failing on `88738e4`, the older checks whose expectations changed): `r77_before_after.txt`. The rehearsal, what the signer saw beside what was stored: `r77_rehearsal.json` (synthetic ids only). No schema change and no upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `walkthrough_days.json`, `r77_rehearsal.json`; `register_export_expected.json` came out byte-identical) come from the full run on this branch; the top-level screenshots are left as R75's run made them, except the two new `r77_rehearsal_*.jpg` (real API); `screenshots/r77/` from `r77_workflow.js` (mocked server). Everything is synthetic. Mocked results and real-API results are listed apart.

| Check | Result |
|---|---|
| Unit | **641 pass** |
| Integration on SQL Server (full run, real API) | **253 of 253** (new `RegisterR77Tests`: 3). On `88738e4`'s server: 0 of 3 (M2: the digest unchanged by a rework result between pages; M3: cover granted between pages never read again; a booking in an unrelated shop refused the read `503 rows_changing`) |
| R77 rehearsal (real API, `ApprovalLevels` = 2, `RowPage` = 1, `ReadPage` = 7) | **33 of 33**. Page 52: the signer saw "2 bookings, 2 wheels, each at the version shown." with both members; stored exactly 2 verifications, on those two bookings, at version 1, by that Section Incharge, one group number, one group POST. Failed migration, storage capped at the R75 record's length and 2 below: no *Send again* in 4 checks, lookup-only kept (format 5 with `lo`, or the original bytes), 1 POST attempted, 0 results stored |
| `r77_workflow.js` (mocked server) | **6 of 6**; on R76's tablet code **1 of 6** (only the 75 s wait, which R76 already bounded). Lock wait measured at its real length: **75.3 s**, 0 GETs (R76: 75.2 s). No AbortController: stopped after 58 ms |
| `r76_workflow.js` (mocked) | **7 of 7** (m3 now asserts the wheel total; on `88738e4` it fails with Astra's "1 bookings, 0 wheels") |
| `r75_workflow.js`, `r74_workflow.js` (mocked) | 9 of 9, 8 of 8 (r75's mock digest now covers every card field; r74's mock now answers the R76 lookup, since a lookup that cannot be read is "Press Refresh") |
| `b14_recovery.js` (staged release, r55–r67, r69–r77) | **154 PASS, 0 FAIL** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1, real API) | **286 of 286**, 91 screenshots, axe on 15 screens; days 2026-12-10 and 2026-12-11 recorded |
| `r59_screens.js`, real API, two levels | **123 of 123**, 19 screenshots; R59 on its own day 2026-12-12 |
| R59 reconciliation | as R76: Total rejection 11, rework 4 operations, 16 bookings |
| Hindi (`i18n_check.js`) | 995 screen sentences and 139 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **e404919e4715ec2d** |
| Password, plant-identifier, workbook, brand-name and name scans of every line added since `88738e4` | 0 hits |
| Mutation testing | **NOT RUN** (discontinued by the owner) |
| Supervised release-signed tablet (mixed-build and storage-limit cases apart from the all-R77 run) | **NOT RUN here**: it needs the physical tablet; to record POST count, stored decision count, the reminder in each tab and the actual lock-wait duration |

## R76 check (11 Dec 2026): Astra's review of R75

Built on R75 (`3bbc1a0`), isolated test instances only. Plant-server installation, parallel running and live capture stay on hold (Astra's decision on R75); the plant sheets and the DPR stay in use. Nothing in this round was installed, published, merged or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding became: [README.md](../../register/README.md), "Round R76". Before and after (the R75 findings and the new checks failing on `3bbc1a0`, the older checks whose expectations changed, and what an R73/R74 dialog open across the upgrade does): `r76_before_after.txt`. The rehearsal's export reading: `r76_two_weld_fi_scrap_export.json` (synthetic ids only). No schema change and no upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`; `register_export_expected.json` came out byte-identical) come from the full run on this branch; the top-level screenshots are left as R75's run made them (this run made the same 110, not copied again); `screenshots/r76/` from `r76_workflow.js` (mocked server). Everything is synthetic. Mocked results and real-API results are listed apart.

| Check | Result |
|---|---|
| Unit | **641 pass** |
| Integration on SQL Server (full run, real API) | **250 of 250** (new `RegisterR76Tests`: 5). On `3bbc1a0`'s server: 1 of 5 (H2: no row digest, a changing range answered 200; M3: no `review/rows/resolve`); the one that passes there is the rehearsal, which R76 does not change |
| Rehearsal: two welds, next-day FI scrap (real API) | Both days final and listed. 11 Jun (weld day): FI 0, CRAM blank, the 2 weld operations only in the "Unmapped rework" note (no Detailed Rework Data column for PT welding 3B–4: plant decision). 12 Jun (scrap day): FI 1, CRAM 1, no rework. Counted once each, on its own detection date |
| `r76_workflow.js` (mocked server) | **7 of 7**; on R75's tablet code **0 of 7** (H2: a booking silently missing from a row that looked complete, the chosen booking that left still confirmable; M3: an unchanged booking 52 called "no longer in this row" and Confirm disabled; M2: no filters on the refusal; M1: an unbounded wait) |
| L1 observed | An R73 and an R74 dialog open across the upgrade: 1 GET each when pressed, *Send the same result again* sends nothing (POSTs stay 1), the `{ oc: 5 }` press unchanged. This build: another press in the slot, 0 GETs ("Nothing was read or sent"); an emptied slot, 1 GET, no Send again |
| `r75_workflow.js` (mocked) | **9 of 9** (2 checks now expect format 5 and lookup-only; 7 of 9 on R75's code) |
| `b14_recovery.js` (staged release, r55–r67, r69–r76) | **148 PASS, 0 FAIL** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1, real API) | **286 of 286**, 91 screenshots, axe on 15 screens; days 2026-12-10 and 2026-12-11 recorded |
| `r59_screens.js`, real API, two levels | **123 of 123**, 19 screenshots; R59 on its own day 2026-12-12, apart from both walkthrough days |
| R59 reconciliation | as R75: Total rejection 11, rework 4 operations, 16 bookings |
| Hindi (`i18n_check.js`) | 991 screen sentences and 139 server refusals, every one with Hindi (the check now also reads the tablet's `OC_…` sentences that end in "." or "?", hence more than R75's 931) |
| Bundle (`bundle.js --check`) | bundle **6c9ba3b0f1271c3a** |
| Password, plant-identifier, workbook, brand-name and name scans of every line added since `3bbc1a0` | 0 hits (the brand list's known false positive, a line naming the register's script path, excepted) |
| Mutation testing | **NOT RUN** (discontinued by the owner) |

## R75 check (11 Dec 2026): Astra's review of R74

Built on R74 (`8b34fd9`), isolated test instances only. Plant-server installation, publication, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published, merged or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding became: [README.md](../../register/README.md), "Round R75". Before and after (the R74 findings and the new checks failing on `8b34fd9`, the older checks whose expectations changed): `r75_before_after.txt`. The plant example's per-member records and its workbook reading: `r75_plant_example.json`, `r75_workbook_export.json` (synthetic ids only). No schema change and no upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `register_export_expected.json`, the top-level screenshots) come from the full run on this branch; `screenshots/r75/` from `r75_workflow.js` (mocked server). Everything is synthetic. Mocked results and real-API results are listed apart.

| Check | Result |
|---|---|
| Unit | **641 pass** |
| Integration on SQL Server (full run, real API) | **244 of 244** (new `RegisterR75Tests`: 4), then the R75 class again with the fifth test added (the workbook export): **5 of 5**. On `8b34fd9`'s server the first 4: 1 of 4 (H1: the superseded count approved; H2: no row paging; M2: Approved 2 > Verified 1); the one that passes there is the plant example, an acceptance test |
| Plant example (real API) | 20 MR rejections: 18 verified in one group, 15 of them approved in one group, 1 returned, 1 unchecked. Each of the 18 holds exactly one verification at version 1 with that group's number, each of the 15 one approval; the others none. Row 20 / pending 1 / verified 18 / approved 15 / awaiting 3 / returned 1 for both roles |
| Workbook export of the plant example (real API) | Not final: "Rej. Trends" MR blank, the day not in `X-Register-Days`, named "left out: shifts not final". Final (all decided, counts confirmed, shift closed): MR **20**, the day listed |
| `r75_workflow.js` (mocked server) | **9 of 9**; on R74's tablet code **0 of 9** |
| `r74_workflow.js`, `r73_workflow.js`, `r72_workflow.js`, `r71_workflow.js`, `r70_workflow.js`, `r69_workflow.js` (mocked) | 8 of 8, 6 of 6, 7 of 7, 6 of 6, 10 of 10, 16 of 16 |
| `r60_workflow.js` to `r67_workflow.js` (mocked) | 4/4, 12/12, 10/10, 11/11, 7/7, 11/11, 10/10, 15/15 |
| `b14_recovery.js` (staged release, r55–r67, r69–r75) | **141 PASS, 0 FAIL** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1, real API) | **286 of 286**, 91 screenshots, axe on 15 screens; days 2026-12-10 and 2026-12-11 recorded |
| `r59_screens.js`, real API, two levels | **123 of 123**, 19 screenshots; R59 on its own day 2026-12-12, apart from both walkthrough days. Changed: the two one-weld punches are told apart by booking reference and punch time to the second, with no "punch n of 2 on this page" (the first full run failed this one check on the old wording, 122 of 123; the check was updated for M3 and the whole run repeated) |
| R59 reconciliation | as R74: Total rejection 11, rework 4 operations, 16 bookings |
| Hindi (`i18n_check.js`) | 931 screen sentences and 139 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **506cc8059d18796f** |
| Password, plant-identifier, workbook, brand-name and name scans of every line added since `8b34fd9` | 0 hits (the brand list's known false positive, a line naming the register's script path, excepted) |
| Mutation testing | **NOT RUN** (discontinued by the owner) |

## R74 check (10 Dec 2026): Astra's review of R73; per-weld booking and selected review (plant rules 1 and 2)

Built on R73 (`ec58e41`), isolated test instances only. Plant-server installation, publication, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published, merged or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding and rule became: [README.md](../../register/README.md), "Round R74"; the rules: [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section R. Before and after (the R73 findings and the new checks failing on `ec58e41`, the older checks whose expectations changed): `r74_before_after.txt`. No schema change and no upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `register_export_expected.json`, the top-level screenshots) come from the full run on this branch (the walkthrough and the R59 screens in one run, on their separate fixture days); `screenshots/r74/` from `r74_workflow.js` (mocked server). Everything is synthetic. Mocked results and real-API results are listed apart.

| Check | Result |
|---|---|
| Unit | **641 pass** (3 new: `RegisterR74RuleTests`) |
| Integration on SQL Server (full run, real API) | **240 of 240**; new `RegisterR74Tests` (3) and `RegisterR74SelectedTests` (1). On `ec58e41`'s server the 4 new tests: 1 of 4 (two welds stored in one booking, a correction to 3 welds stored, no `review/rows`) |
| Acceptance A (real API) | weld 1 FAIL, weld 2 PASS, each bound to its own booking; PT day 2 operations in 2 bookings, 0 rejections; FI day 1 rejection. Workbook export in that test: **NOT RUN** (the seeded synthetic DEV-PRE machines keep the PRE shop open on that day) |
| Acceptance B (real API) | 20 bookings → Approved 15, awaiting approval 3, Returned 1, pending verification 1 (the same for the Section Incharge and the HOD); a member changed after freezing: refused `already_verified`, 0 decided; a lost reply resent: replayed, 1 approval per member, 0 for unselected; continuation 21 / 2 / 19 / 15 / 4 / 0 |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1, real API) | **286 of 286**, 91 screenshots, axe on 15 screens; days 2026-12-09 and 2026-12-10 recorded |
| `r59_screens.js`, real API, two levels | **123 of 123**, 19 screenshots, axe on the rows view with a booking selected; R59 on its own day 2026-12-11, apart from both walkthrough days. New: the summary rows (Section Incharge and HOD columns), the weld row 2/0/0/2 opened to 2 labelled checkboxes, Space selects 1 of 2, Clear decides nothing, the HOD row 2/2/0/2/0 before and 2/2/2/0/0 after approval, a two-weld punch refused |
| R59 reconciliation | GDC casting defects 2, Post Operations 2, Warm-Up 3, CR 7, MR 1, CRAM at machining, PT and FI 1 each, Total rejection 11, rework 4 operations (as R73); **16 bookings** (was 14: the two two-weld bookings are four one-weld punches) |
| `r74_workflow.js` (mocked server) | **8 of 8**; on R73's tablet code 0 of 8 |
| Layout defect found in this round's own screenshots | The open row's bookings were drawn inside the summary table's sideways-scrolling box, so at tablet width the booking cards were cut off on the right and on a phone in Hindi on the left, while the page itself did not scroll sideways (the existing layout check passed). The bookings now sit below the table; a new check in `p3_refusal_hindi_widths` asserts that every booking card, checkbox and group button of the open row is fully on screen at phone 390 and tablet 820 and that the drill is not inside the table's scroll box. On the previous commit (`930e73b`) this check fails; on the fix it passes. A first fix referred to the drill by an id built from the row's key, which holds spaces; axe reported `aria-valid-attr-value` on the rows view; the drill now has a fixed id. Still open (cosmetic): at tablet width the table's last column (Open/Close) starts partly outside the table's own scroll box, reached by swiping the table as the hint under it says |
| Harness route for the final run | The Docker daemon stopped at its background time limit during the final run; the SQL Server container kept running. The final full run (`4bfa365` code) reached it without the daemon: `sqlcmd` inside the container's namespaces and the API on the container's own address. Same scripts, same fresh databases and seed |
| `r73_workflow.js`, `r72_workflow.js`, `r71_workflow.js`, `r70_workflow.js`, `r69_workflow.js` (mocked) | 6 of 6, 7 of 7, 6 of 6, 10 of 10, 16 of 16 |
| `r64_workflow.js` to `r67_workflow.js` (mocked) | 7 of 7, 11 of 11, 10 of 10, 15 of 15 |
| `b14_recovery.js` (staged release, r55–r67, r69–r74) | **131 PASS, 0 FAIL** |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API, synthetic rows) | pass |
| Rehearsal mock-up (`booking_preview.js`, name list from outside Git) | pass, name check run |
| Hindi (`i18n_check.js`) | 919 screen sentences and 138 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **8e01c7df9e90c210** |
| Password, plant-identifier, workbook, brand-name and name scans of every line added since `ec58e41` | 0 hits |
| Mutation testing | **NOT RUN** (discontinued by the owner) |

## R73 check (10 Dec 2026): Astra's review of R72

Astra found R72 fit for the isolated synthetic rehearsal and one supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding became: [README.md](../../register/README.md), "Round R73"; the rules: [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section Q, and rule 5 in section D. Before and after (the tablet checks on R72's tablet code, the server test, the older checks whose expectations changed): `r73_before_after.txt`. The server change adds `request` to refusal bodies only; no schema change and no upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `walkthrough_days.json`, the top-level screenshots) and `screenshots/r59/`, `screenshots/r60/` come from the full run on this branch; `screenshots/r73/` from `r73_workflow.js` (mocked server; the mixed-build check loads R70's, R71's and R72's `register.js` into a second tab). Everything is synthetic.

| Check | Result |
|---|---|
| Unit | **638 pass** |
| Integration on SQL Server (full run) | **236 of 236**, with the new `R73_M2_a_refusal_names_the_request_it_refused` (the echo on 403 `outcome_section_incharge`, 404 `not_found` for a decision and for a read, 409 `stale_version` and `outcome_recorded`; none on success) |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens; days 2026-12-09 and 2026-12-10 recorded |
| `r59_screens.js`, real API, two levels | **102 of 102**, 15 screenshots; 0 entries on 2026-12-11 before the fixture write |
| R59 reconciliation | GDC casting defects 2, MR 1, CR 7, CRAM at machining 1, Total rejection 11 (as R72); `bookingIds` lists the 14 |
| `r73_workflow.js` (mocked server) | **6 of 6**; on R72's tablet code 0 of 6. H2 counts: before any second send 1 POST, 0 decisions stored, 5 lookups; after a second send lost its reply 2 POSTs, 0 stored, 6 lookups (on R72's code: 2 POSTs before any second send) |
| `r72_workflow.js`, `r71_workflow.js`, `r70_workflow.js`, `r69_workflow.js` | 7 of 7, 6 of 6, 10 of 10, 16 of 16 (expectations changed for the envelope, the sticky `sending` mark and the echo: `r73_before_after.txt`) |
| `r64_workflow.js` to `r67_workflow.js` (mocks echo the refused request, `echo.js`) | 7 of 7, 11 of 11, 10 of 10, 15 of 15 |
| `b14_recovery.js` (staged release, r55–r67, r69–r73) | **124 PASS, 0 FAIL** |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API, synthetic rows) | pass |
| Rehearsal mock-up (`booking_preview.js`, name list from outside Git) | pass, name check run |
| Hindi (`i18n_check.js`) | 877 screen sentences and 138 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **94cb8972857a88ce** |
| Password, plant-identifier, workbook, brand-name and name scans of every changed file since R72 | 0 hits (the brand list matched one line: the path of `register.js` itself, which is on that list) |

## R72 check (10 Dec 2026): Astra's review of R71

Astra found R71 fit for the isolated synthetic rehearsal and one supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding became: [README.md](../../register/README.md), "Round R72"; the rules: [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section P, and the section D additions. Before and after (the tablet checks on R71's tablet code, the older checks whose expectations changed): `r72_before_after.txt`. No server change and no upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `walkthrough_days.json`, the top-level screenshots) and `screenshots/r59/`, `screenshots/r60/` come from the full run on this branch; `screenshots/r72/` from `r72_workflow.js` (mocked server; the mixed-build checks load R70's `register.js` into a second tab). Everything is synthetic.

| Check | Result |
|---|---|
| Unit | **638 pass** |
| Integration on SQL Server (full run) | **235 of 235** (no server change) |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens; days 2026-12-09 and 2026-12-10 recorded |
| `r59_screens.js`, real API, two levels | **102 of 102**, 15 screenshots; 0 entries on 2026-12-11 before the fixture write |
| R59 reconciliation | GDC casting defects 2, MR 1, CR 7, CRAM at machining 1, Total rejection 11 (as R71); `bookingIds` lists the 14 |
| `r72_workflow.js` (mocked server) | **7 of 7**; on R71's tablet code 0 of 7 |
| `r71_workflow.js`, `r70_workflow.js`, `r69_workflow.js` | 6 of 6, 10 of 10, 16 of 16 (expectations changed for the `not_found` hold, the "already recorded" wording and the `pid` field: `r72_before_after.txt`) |
| `b14_recovery.js` (staged release, r55–r67, r69–r72) | **118 PASS, 0 FAIL** |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API, synthetic rows) | pass |
| Rehearsal mock-up (`booking_preview.js`, name list from outside Git) | pass, name check run |
| Hindi (`i18n_check.js`) | 877 screen sentences and 138 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **939170237fe3dcbd** |
| Password, plant-identifier, workbook, brand-name and name scans of every changed file since R71 | 0 hits (the brand list matched one line: the path of `register.js` itself, which is on that list) |

## R71 check (10 Dec 2026): Astra's review of R70

Astra found R70 fit for the isolated synthetic rehearsal and one supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding became: [README.md](../../register/README.md), "Round R71"; the corrected plant-answer table: [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section D. Before and after (the two server tests on R70's server code, the tablet checks on R70's tablet code, the older checks whose expectations changed): `r71_before_after.txt`. No upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `walkthrough_days.json`, the top-level screenshots) and `screenshots/r59/`, `screenshots/r60/` come from the full run on this branch; `screenshots/r71/` from `r71_workflow.js` (mocked server). Everything is synthetic.

| Check | Result |
|---|---|
| Unit | **638 pass** |
| Integration on SQL Server (full run) | **235 of 235**, with the new `R71_M1_…` (v1 PASS stored, booking returned while still at v1, identical resend: `outcome_closed` on R70, the stored v1 result on R71; a different result or note is still `outcome_recorded`) and `R71_L1_…` (notes edged with U+0085, U+FEFF, U+3000 and U+2028: R70's .NET `Trim()` already removed U+0085 but kept U+FEFF, so on R70 a note edged with U+FEFF was a different note; on R71 every one is trimmed to the same text as the tablet. Corrected in R72: this line first credited U+0085); both fail on R70's server code |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens; days 2026-12-09 and 2026-12-10 recorded |
| `r59_screens.js`, real API, two levels | **102 of 102**, 15 screenshots; 0 entries on 2026-12-11 before the fixture write |
| R59 reconciliation | GDC casting defects 2, MR 1, CR 7, CRAM at machining 1, Total rejection 11 (as R70); `bookingIds` lists the 14 |
| `r71_workflow.js` (mocked server) | **6 of 6**; on R70's tablet code 0 of 6 |
| `r70_workflow.js`, `r69_workflow.js`, `r67_workflow.js`, `r66_workflow.js` | 10 of 10, 16 of 16, 15 of 15, 10 of 10 (expectations changed for the new resend and hold marks: `r71_before_after.txt`) |
| `b14_recovery.js` (staged release, r55–r67, r69–r71) | **111 PASS, 0 FAIL** |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API, synthetic rows) | pass |
| Rehearsal mock-up (`booking_preview.js`, name list from outside Git) | pass, name check run |
| Hindi (`i18n_check.js`) | 876 screen sentences and 138 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | bundle **e0f2501c8157a8c7** |
| Password, plant-identifier, workbook, brand-name and name scans of every changed file since R70 | 0 hits |

## R70 check (10 Dec 2026): Astra's review of R69

Astra found R69 fit for the isolated synthetic rehearsal and one supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding became: [README.md](../../register/README.md), "Round R70". Before and after (the two server tests on R69's server code, the tablet checks on R69's tablet code, the R59 script): `r70_before_after.txt`. No upgrade script.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `walkthrough_days.json`, the top-level screenshots) and `screenshots/r59/`, `screenshots/r60/` come from the full run on this branch; `screenshots/r70/` from `r70_workflow.js` (mocked server). Everything is synthetic.

| Check | Result |
|---|---|
| Unit | **638 pass** |
| Integration on SQL Server (full run) | **233 of 233**, with the new `R70_H1_…` (v1 PASS stored, v2 created, delayed resend: `stale_version` on R69, the stored v1 result on R70) and `R70_M1_…` (a different note: replayed on R69, `outcome_recorded` with the value `note` on R70); both fail on R69's server code |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens; days 2026-12-09 and 2026-12-10 recorded |
| `r59_screens.js`, real API, two levels | **102 of 102**, 15 screenshots. New: the date and occupancy checks ran before any fixture write, as the plant QM only (0 entries on 2026-12-11); the Period table equals the fixture's own row on screen and in the API: Unresolved, 11, 4, 14 |
| R59 reconciliation | GDC casting defects 2, MR 1, CR 7, CRAM at machining 1, Total rejection 11 (as R69); `bookingIds` lists the 14 |
| `r59_screens.js` malformed days file (no server) | stops before any request for an impossible date, a missing synthetic flag and text that is not JSON |
| `r70_workflow.js` (mocked server) | **10 of 10**; on R69's tablet code 1 of 10 (9 fail) |
| `b14_recovery.js` (staged release, r55–r67, r69 and r70) | **105 PASS, 0 FAIL** |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API, synthetic rows) | pass |
| Rehearsal mock-up (`booking_preview.js`, name list from outside Git) | pass, name check run |
| Hindi (`i18n_check.js`) | 876 screen sentences and 138 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | 14 files, bundle **8685cea0d72298e9** |
| Password, plant-identifier, workbook, brand-name and name scans of every changed file since R69 | 0 hits (the brand list matches one file path only) |

## R69 check (10 Dec 2026): Astra's review of R67 and R68

Astra found R67 and R68 fit for the isolated synthetic rehearsal and one supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding became: [README.md](../../register/README.md), "Round R69". Before and after (tablet checks on R68's code, the L1 test on R68's procedure, the R59 script): `r69_before_after.txt`. **Upgrade step:** rerun `db/27_upgrade_master_register_r67.sql` on a server that ran R67's version (it replaces the procedure; no rows change).

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, `walkthrough_days.json`, the top-level screenshots) and `screenshots/r59/`, `screenshots/r60/` come from the full run on this branch; `screenshots/r69/` from `r69_workflow.js` (mocked server). Everything is synthetic.

| Check | Result |
|---|---|
| Unit | **638 pass** |
| Integration on SQL Server (full run) | **231 of 231**, with the new `R69_L1_…` (fails on R68's db/27: the listing left out a result with recorded order 0) |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens; it records its days (2026-12-09, 2026-12-10) in `walkthrough_days.json` |
| `r59_screens.js`, real API, two levels | **101 of 101**, 15 screenshots. New: the R59 day (2026-12-11) differs from both walkthrough days as recorded; nothing on it at any status before R59 writes (plant QM); the 14 fixture bookings by ID are exactly the entries on the day, all approved, nothing else decided; Period on the R59 day shows the API's shift-map row for it (14 bookings) |
| R59 reconciliation | GDC casting defects 2, MR 1, CR 7, CRAM at machining 1, Total rejection 11 (as R68); `bookingIds` lists the 14 |
| `r69_workflow.js` (mocked server) | **16 of 16**; on R68's tablet code 1 of 16 (15 fail) |
| `b14_recovery.js` (staged release, r55–r67 and r69, inside the run) | **95 PASS, 0 FAIL** |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API, synthetic rows) | pass |
| Rehearsal mock-up (`booking_preview.js`, name list from outside Git) | pass, name check run |
| Hindi (`i18n_check.js`) | 871 screen sentences and 138 server refusals, every one with Hindi |
| Bundle (`bundle.js --check`) | 14 files, bundle **8e707d627467ee52** |
| Password, plant-identifier, workbook, brand-name and name scans of every changed file since R68 | 0 hits (brand matches on file paths only) |

## R68 check (10 Dec 2026): separate days for the walkthrough and the R59 screens

The owner asked for the walkthrough and the R59 screens to book on separate days after R67's `r59_reconciliation.json` showed a GDC total of 106 (earlier rounds: 2): the R59 screens booked on the walkthrough's current production day, so the bridge also counted the walkthrough's bookings of that shift. Only `tools/register/e2e/r59_screens.js` changed: it books on the production day after the current one (the walkthrough uses the current day and the day before; a shift starts only on the day before, the day or the day after) and sets the review, approval, rejection-sheet and period screens to that day. No server, database or tablet code changed; there is no upgrade step; the bundle stays f280ea8df34a5ad4. What R68 does: [README.md](../../register/README.md), "Round R68". Before and after: `r68_before_after.txt`. The holds stay; nothing was installed, published or connected to the plant, and dashboard store version 49 and the B6 package were not touched.

The walkthrough files (`results.json`, `r59_screens.json`, `r59_reconciliation.json`, the top-level screenshots) and `screenshots/r59/`, `screenshots/r60/` (taken by `r59_screens.js`) come from the full run on this branch. Everything is synthetic.

| Check | Result |
|---|---|
| Unit | **638 pass** |
| Integration on SQL Server (full run, logging on) | **230 of 230** (Round5's log test included) |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels | **99 of 99**, 15 screenshots: the two new checks are that nothing is booked on the R59 day (2026-12-11) before R59 books, and that every sheet row on that day is the R59 model's |
| R59 reconciliation | GDC casting defects **2** (R67: 106), MR 1, CR 7, CRAM at machining 1, Total rejection 11; register and DPR agree on every measure; the 14 R59 bookings unchanged |
| Mocked `r60`–`r67_workflow` and `b14_recovery.js` (inside the run) | 4, 12, 9, 10, 7, 11, 10 and 15 pass; recovery pass, no FAIL |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API, synthetic rows) | pass |
| Rehearsal mock-up (`booking_preview.js`, name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --check`) | 14 files, bundle f280ea8df34a5ad4 |
| Password, plant-identifier, workbook, brand-name and name scans of every changed file since R67 | 0 hits |

## R67 check (10 Dec 2026): Astra's review of R66

Astra found R66 fit for the isolated synthetic rehearsal and one supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published or connected to the plant; dashboard store version 49 and the B6 package were not touched. What each finding became: [README.md](../../register/README.md), "Round R67", and [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section L.

The walkthrough files (`results.json`, `summary.txt`, `screenshots.md`, `register_export_expected.json`, `r59_screens.json`, `r59_reconciliation.json`, `screenshots/` except the round folders) come from the full run on this branch. `screenshots/r67/` comes from `r67_workflow.js` with `R6X_SHOTS` set (mocked server): a result whose answer was lost (network, server error, storage failure kept in memory), the banner after a reload and on the Morning tab, no banner for another signer, the stored decision for case (a) ("PASS was recorded on v1. Version 2 is awaiting a result."), case (b) and a disagreeing history kept unconfirmed, History showing the server's binding, "Binding unknown" with its reason in English and Hindi, a damaged group whose members and items disagree, a receipt from another signer kept pending, and a changed or empty slot never archived. Everything is synthetic.

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Unit | **638 pass** |
| Integration on SQL Server (adds `RegisterR67Tests`, 5; `R59_S1`, `R61` readiness and `R66_H1` updated for db/27) | **229 of 230** in the full run; the one failure, `Round5Tests.Readiness_reports_…_log_why_a_shop_is_unavailable`, asserts log entries and failed only because that run switched logging off (`Logging__LogLevel__Default=None`); rerun with logging on: Round5 **5 of 5**. `R59_S1`, `R66_` and `R67_` on the final build: **10 of 10** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels | **97 of 97** inside the full run, 15 screenshots |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API, synthetic rows) | pass |
| Mocked screen checks `r55`–`r67_workflow` | 4, 7, 7, 9, 8, 4, 12, 10, 11, 7, 11, 10 and **15** pass |
| `b14_recovery.js` (now with `r67_workflow`) | pass, 79 lines, no FAIL |
| Rehearsal mock-up (`booking_preview.js`, name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --check`) | 14 files, bundle f280ea8df34a5ad4 |
| Hindi (`i18n_check.js`) | 871 screen sentences and 138 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1350) |
| db/27 | run twice on a master database: completes, the second run changes nothing; `R59_S1` checks readiness reports the db/26 trigger until db/27 runs and nothing afterwards, and again after db/26 is rerun or the trigger switched off |
| Password, plant-identifier, workbook, brand-name and name scans of every changed and new file since R66 | 0 hits: no password; plant terms 0; brand names none (the brand list's matches are file paths); staff names none |

### R66 findings: before and after (`r67_before_after.txt`)

| Check | On R66 (`fa32fce`) | On this branch |
|---|---|---|
| R67 server tests H2, H4, M1, M2, M3 | 5 of 5 fail (H4: a result bound to an amendment approved after it was trusted as a replay; M2: the 51-link result was refused with 500) | 5 of 5 pass |
| R67 screen checks (H1 ×4, H2 ×4, H3, L1, M1 ×3, M4 ×2) on the R66 tablet code | 15 of 15 fail | 15 of 15 pass |

### Found and fixed during verification

- **Review summary and Approved bookings:** the H4 test first asserted the review row of an approved booking; the summary lists only Submitted, Verified and Returned bookings, so the binding of an approved booking is asserted through `outcomes` and the stored-results list instead.
- **R67_H2 punch:** a Matrix payload is not a rejection; the test now punches a rejection.
- **Earlier mocked checks:** group receipts in `r60`, `r62`–`r66` now carry `decidedBy` and `digest`, and confirming replies carry `outcomes`. In `r66`, a stored decision with neither `outcome` nor `outcomes` is now "Still not confirmed" (R66 fell back to the raw decisions), and `outcome_binding_unknown` takes the reason as its third argument.

### Observation (not a defect)

- `r59_reconciliation.json` shows a GDC total of 106 (earlier rounds: 2). The walkthrough books its own synthetic shifts A, B and C on today's production date, and this run fell in shift A, so the R59 screens' shift-A reconciliation also counted the walkthrough's shift-A GDC bookings. The register and the DPR agree on every measure, and the 14 R59 bookings are the same as before.

## R66 check (9 Dec 2026): Astra's review of R65

Astra found R65 fit for an isolated synthetic rehearsal and one supervised synthetic tablet trial. Plant-server installation, parallel running and live capture stay on hold; the plant sheets and the DPR stay in use. Nothing in this round was installed, published or connected to the plant. What each finding became: [README.md](../../register/README.md), "Round R66", and [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section K.

The walkthrough files (`results.json`, `summary.txt`, `screenshots.md`, `register_export_expected.json`, `screenshots/` except the round folders) come from the full run on this branch. `screenshots/r66/` comes from `r66_workflow.js` with `R6X_SHOTS` set (mocked server): a rework result not confirmed by the reply, the stored decision checked, "Binding unknown" in English and Hindi, the binding on a review entry, a receipt with conflicting group notes kept pending, the matching receipt clearing it, a saved group naming two signers and one with an entry at two versions set apart as damaged, and two archives kept side by side. Everything is synthetic.

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Unit | **635 pass** |
| Integration on SQL Server (adds `RegisterR66Tests`, 4; `R65_H1` ×2 now close the shop-shift and assert the exported 42; `R59_S1` and `R61_M5` updated for db/26) | **225 pass** (first full run) |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels | **97 of 97** inside the full run, 15 screenshots |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API, synthetic rows) | pass |
| Mocked screen checks `r55`–`r66_workflow` | 4, 7, 7, 9, 8, 4, 12, 10, 11, 7, 11 and **10** pass |
| `b14_recovery.js` (now with `r66_workflow`) | pass, 64 lines |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --check`) | 14 files, bundle 6833a5b4a3443feb |
| Hindi (`i18n_check.js`) | 857 screen sentences and 138 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1321) |
| Password, plant-identifier, workbook, brand-name and name scans of every changed and new file since R65 | 0 hits: no password; plant terms 0; brand names none (the brand list's three matches are file paths); staff names none |

### R65 findings: before and after (`r66_before_after.txt`)

| Check | On R65 (`3c13695`) | On this branch |
|---|---|---|
| R66 server tests H1, M5, M6 | 3 of 3 fail | pass |
| R66 M8 and the two R65_H1 export assertions (L9) | pass (R65 already exported 42; the calendar race cannot be forced from a test, the fix is structural) | pass |
| R66 screen checks (H2 ×4, H3 ×2, H4 ×2, M7 ×2) on the R65 tablet code | 10 of 10 fail | 10 of 10 pass |

### Found and fixed during verification

- **L9 tests closing the shift:** closing the shop-shift needed every machine accounted for. The R65 tests' production count now confirms no rejects, and in the first approval order the reinstatement left pending is voided by the HOD as a duplicate of the count in force (it would otherwise hold the close).
- **db/26 run before db/25:** the read-only count of rows that break the rule referred to db/25's columns and failed with SQL error 207 instead of the script's own 50260; it now runs through `sp_executesql` after the check.
- **Earlier mocked checks:** a historical answer now carries `basis: decision_notes` (`r63`), the decision route answers a confirming reply with `outcome` (`r64`, `r65`), and R65's receipt with a note suffix the saved request never had is now kept pending (`r65`).
- **One flaky run:** `R65_leak_correction_reads_the_wheel_in_force_under_the_chain_lock` answered `409 shift_busy` once in a targeted run; it passed on the rerun and in the full run.

### Not covered here, or limits

- The binding rule, `outcome_binding_unknown` and db/26 are checked through the API (integration); the tablet's handling of them is checked in the browser against a mocked server, not in a real-API browser run.
- The calendar race (M8) cannot be forced from a test; the test checks the published states and the fix is that they are published together.
- The H3 count on the damaged-record lookup uses the record's item count when its list was saved whole, else the receipt's own count (no complete saved request exists there).
- `r59_screens.js` was run inside the full run only, not alone.
- No axe check of the new tablet states (the mocked checks have none).

## R65 check (9 Dec 2026): Astra's review of R64

Astra found R64 fit for an isolated synthetic rehearsal and a supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold. Nothing in this round was installed, published or connected to the plant. What each finding became: [README.md](../../register/README.md), "Round R65", and [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section J.

The walkthrough files (`results.json`, `summary.txt`, `screenshots.md`, `register_export_expected.json`, `screenshots/` except the round folders) come from the full run on this branch. `r59_screens.json`, `r59_reconciliation.json`, `screenshots/r59/r59_*` and `screenshots/r60/` come from `r59_screens.js` run alone on fresh databases. `screenshots/r61/` comes from `r61_usage_screens.js` against the real API with the synthetic rows of `tools/register/e2e/r61_usage_rows.sql`. `screenshots/r65/` comes from `r65_workflow.js` with `R6X_SHOTS` set (mocked server): a receipt decided by another signer kept, "Reconciliation completed" offered on a reconcile answer, a record cut after the signer's number read as damaged, historical answers worded by their basis (lookup and receipt), an entry and a rebook kept for retry on `shift_calendar_unavailable`, PASS/FAIL disabled for the amendment's author and for a booking without a readable operation, the "Rework result not recorded" refusal naming the amendment shown and the one in force, and `approval_production_clash`. Everything is synthetic.

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Unit (adds `RegisterR65Tests`: 12 note-grammar cases, the calendar snapshot and the named shift's window) | **632 pass** |
| Integration on SQL Server (adds `RegisterR65Tests`, 6, and `RegisterR65DbTests`, 3; `R59_S1`, `R61_M5` ×2, `R63_M3`, `R64_M4`, `R64_M6` updated) | **221 pass** (second full run; see "Found and fixed") |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1; the B3 H4 check now waits for the closed card) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels | **97 of 97** inside the full run and alone, 15 screenshots |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API) | pass: tile, "3 entries", the usage list on its own |
| Mocked screen checks `r60`–`r65_workflow` | 4, 12, 10, 11, 7 and **11** pass (r55–r59 run inside `b14_recovery.js`) |
| `b14_recovery.js` (now with `r65_workflow`) | pass, 54 lines |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --check`) | 14 files, bundle 0bb9edbc8789204d |
| Hindi (`i18n_check.js`) | 844 screen sentences and 138 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1302) |
| Password, plant-identifier, workbook, brand-name and name scans of every changed and new file since R64 (112 files) | 0 hits: no password; plant terms 0; workbook model terms 0 files and new heading terms 0; brand names none; staff names none. The only tracked workbook is the synthetic defect seed `db/seed/Rejection_Phinomina.xlsx`, unchanged |

### R64 findings: before and after (`r65_before_after.txt`)

| Check | On R64 (`84ba56b`) | On this branch |
|---|---|---|
| R65 server tests (H1 ×2, H4, M5, M3/M4, leak correction) and db/25 and calendar-provider tests (3) | 9 of 9 fail | pass |
| R65 unit tests (M2 note grammar, M4 snapshot) | 9 of 14 fail (the other 5 are the writer's own notes and the window rule R64 already had) | 14 of 14 pass |
| R65 screen checks (H2 ×2, H3, M1, M2, M3 ×2, M5, M6, H4, approval clash) | 11 of 11 fail | 11 of 11 pass |

### Found and fixed during verification

- **The M5 rule and an R63 test:** the first full run had 218 of 221. `R63_M3` had the same Section Incharge make the reinstating amendment and record its result, which M5 now refuses (`outcome_amender`); another Section Incharge now makes the amendment. Two `R61_M5` tests build scratch databases without db/24 or db/25 and filtered out only the db/24 readiness line; they now leave out db/25's too. The second full run passed 221 of 221.
- **Earlier mocked checks brought to the server's shapes:** receipts and lookups in `r60`–`r64_workflow` now carry the signer and the group note on each decision, an out-of-scope receipt `entries: []`, a reconcile answer `historical: true` and `basis: decision_notes`, and the rework list `reworkStage`/`reworkOperation` (what the server sends). The negative cases still fail for their own reasons.
- **Hindi review list:** regenerated in `docs/register/hindi_review.csv` (23 new sentences).

### Not covered here, or limits

- A rework list refreshed while the PASS/FAIL dialog is already open does not change the open dialog; the server's refusal (`outcome_booking_changed` or `outcome_recorded`) and the "Rework result not recorded" dialog cover that case, and the list is read again.
- The approval clash, the rework binding and the stale calendar are checked through the API (integration) and in the browser against a mocked server, not in a real-API browser run.
- "Reconciliation completed" clears the tablet's pending record only; the reconciliation itself is the HOD's check against the review list, outside the register.
- No axe check of the new tablet states (the mocked checks have none).

## R64 check (9 Dec 2026): Astra's review of R63

Astra found R63 fit for the isolated synthetic rehearsal (to include an interrupted current group, one complete pre-db/23 group and one incomplete historical group) and for a supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold. Nothing in this round was installed, published or connected to the plant. What each finding became: [README.md](../../register/README.md), "Round R64", and [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section I.

The walkthrough files (`results.json`, `summary.txt`, `screenshots.md`, `register_export_expected.json`, `screenshots/` except the round folders) come from the full run on this branch. `r59_screens.json`, `r59_reconciliation.json`, `screenshots/r59/r59_*` and `screenshots/r60/` come from `r59_screens.js` run alone on fresh databases. `screenshots/r61/` comes from `r61_usage_screens.js` against the real API with the synthetic rows of `tools/register/e2e/r61_usage_rows.sql`. `screenshots/r64/` comes from `r64_workflow.js` with `R64_SHOTS` set (mocked server): a pending group kept with the reconcile words after the retry's `group_reconcile` (the dark box is the toast carrying the same answer), and the rework PASS/FAIL list showing an amended booking as it stands, a plain one, and one whose amendment cannot be read. The numbers starting `00000000` are the mocked checks' synthetic numbers (used since R58), not the empty number. Everything is synthetic.

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Unit (adds `RegisterR64HistoricalGroupTests`, 8) | **615 pass** |
| Integration on SQL Server (adds `RegisterR64Tests`, 6, and the db/24 theory `R64_M5_…`, 3 values; `R61_M8`, `R62_M5`, `R63_H1`, `R63_M3`, `R63_M4` updated) | **212 pass** (second full run; see "Found and fixed") |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens (second run; see "Found and fixed") |
| `r59_screens.js`, real API, two levels | **97 of 97** inside the full run and alone, 15 screenshots |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API) | pass: tile, "3 entries", the usage list on its own (same figures as R61–R63) |
| Mocked screen checks `r60`–`r64_workflow` | 4, 12, 10, 11 and 7 pass (r55–r59 run inside `b14_recovery.js`) |
| `b14_recovery.js` (now with `r64_workflow`) | pass, 43 lines |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --check`) | 14 files, bundle 21ccc96d27fb163c |
| Hindi (`i18n_check.js`) | 826 screen sentences and 136 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1279) |
| Password, plant-identifier, workbook, brand-name and name scans of every changed and new file since R63 (104 files) | 0 hits: no password; plant terms 0; workbook model terms 0 files and new heading terms 0; brand names none; staff names none. The only tracked workbook is the synthetic defect seed `db/seed/Rejection_Phinomina.xlsx`, unchanged |

### R63 findings: before and after (`r64_before_after.txt`)

| Check | On R63 (`11f1123`) | On this branch |
|---|---|---|
| R64 server tests (H1, H2, H4, M3, M4, M6) and the db/24 theory (M5, 3 values) | 9 of 9 fail | pass |
| R64 unit tests (H1 evidence) | 3 of 8 fail (the other 5 are rules R63 already had) | 8 of 8 pass |
| R64 screen checks (H2, H3, M1, M2, M4) | 7 of 7 fail | 7 of 7 pass |

### Found and fixed during verification

- **R61_M8 and the H2 rule:** the first full run had 211 of 212. `R61_M8` expected `group_id_reused` when the signer whose earlier decision sits under a reserved number sends a new group with it; under H2 that signer gets `group_reconcile` (nothing decided). The test now expects that, and checks `group_id_reused` for another signer under the same number; the entry stays Submitted in both. The second full run passed 212 of 212.
- **Walkthrough, one timing failure:** the first full walkthrough had 285 of 286. "B3 H4: after the handover the QM closes the shift" read the page before it showed "Closed" (the page held the QM's handover screen, To review (0)). The check has passed in every earlier round's run, no R64 change touches the shift close, and the same check passed in the second run (286 of 286), whose files are the ones kept here. The walkthrough was not changed.
- **The note rule:** an ordinary decision's note in the group form is refused in either case (`group …` too); the sentence no longer quotes the word, so its Hindi key is plain text.
- **Hindi for the three new refusals** (`note_group_form`, `outcome_booking_changed`, `shift_calendar_unavailable`), and the tablet shows `shift_calendar_unavailable` from its code with the shift and date.

### Not covered here, or limits

- The historical rule needs every decision of a group to carry the same complete note and the same decision time. From the first group decision (R59 revised) the server stamped every row of one group request with one time inside one transaction, so decisions under one number with different times came from different requests and answer `reconcile`; the HOD settles them against the review list.
- The effective rework booking and `group_reconcile` are checked through the API (integration) and in the browser against a mocked server, not in a real-API browser run.
- No axe check of the two new tablet states (the R63 mocked checks have none either).

## R63 check (9 Dec 2026): Astra's review of R62

Astra found R62 fit for the rehearsal (to include one historical group) and for a tablet trial on the isolated test instance. Plant-server installation, parallel running and live capture stay on hold. Nothing in this round was installed, published or connected to the plant. What each finding became: [README.md](../../register/README.md), "Round R63", and [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section H.

The walkthrough files (`results.json`, `summary.txt`, `screenshots.md`, `register_export_expected.json`, `screenshots/` except the round folders) come from the full run on this branch. `r59_screens.json`, `r59_reconciliation.json`, `screenshots/r59/r59_*` and `screenshots/r60/` come from `r59_screens.js` run alone on fresh databases. `screenshots/r61/` comes from `r61_usage_screens.js` against the real API with the synthetic rows of `tools/register/e2e/r61_usage_rows.sql`. `screenshots/r63/` comes from `r63_workflow.js` with `R63_SHOTS` set (mocked server): another signer's group record, a damaged record looked up read-only ("open"), and the maker's returns split from the HODs'. Everything is synthetic.

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Unit (adds the R63 historical-schedule test; the R62 retired-shift test updated) | **607 pass** |
| Integration on SQL Server (adds `RegisterR63Tests`, 7, and one db/24 test) | **203 pass** (second full run; see "Found and fixed") |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels | **97 of 97** inside the full run and alone, 15 screenshots |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API) | pass: tile, "3 entries", the usage list on its own (same figures as R61 and R62) |
| Mocked screen checks `r60`–`r63_workflow` | 4, 12, 10 and 11 pass (r55–r59 run inside `b14_recovery.js`) |
| `b14_recovery.js` (now with `r63_workflow`, except its dashboard check, which runs in r63's own run) | pass, 36 lines |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --check`) | 14 files, bundle 92c71540e4d22e03 |
| Hindi (`i18n_check.js`) | 824 screen sentences and 134 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1274) |
| Password, plant-identifier, workbook, brand-name and name scans of every changed and new file since R62 (103 files) | 0 hits: no password; plant terms 0; workbook model terms 0 files and new heading terms 0; brand names none; staff names none. The only tracked workbook is the synthetic defect seed `db/seed/Rejection_Phinomina.xlsx`, unchanged |

The walkthrough and the r59 runs were made before the last change to the screens: a top margin on the "Returned to the HODs" heading (`register.css`, one rule). The recovery runner, the bundle check and the mocked checks were run again after it.

### R62 findings: before and after (`r63_before_after.txt`)

| Check | On R62 (`ab1a4d4`) | On this branch |
|---|---|---|
| R63 server tests (H1, H3, H4, M3, M6, M7, L2) and the db/24 test (M4) | 8 of 8 fail | pass |
| R63 unit tests (M5, and the updated R62 M6) | 2 of 2 fail | pass |
| R63 screen checks (H2, H3, historical, reconcile, M1, M2, L1, L2) | 10 of 11 fail | 11 of 11 pass |
| `l2_hod_return_needs_note` (the dialog already asked for the note) | pass | pass |

### Found and fixed during verification

- **Approval order (M3 test, intermittent):** `R63_M3` failed once in the first full run and passed alone. The test clock is fixed, so a reversal and the later amendment were approved at the same instant, and "the last approved" was arbitrary. Every reader of the latest approved amendment now breaks a tie of approval time by the order the decisions were recorded (rework queue, leak chain, the booking in force, the production figure, the rules).
- **Hindi for `shift_hours_unknown`:** the changed refusal was built with its values in the sentence and had no Hindi. It now carries the shift and the date as values, and the tablet shows it from its code in either language (`R63_M6` checks the values). The i18n check also counts refusals with an empty value list.
- **Contract change in earlier mocks:** r60's receipts carry their entries; r62's damaged-record check uses the read-only lookup.
- **Spacing:** the "Returned to the HODs" heading sat against the card above it; it has a top margin.

### Not covered here, or limits

- The read-only lookup and the historical receipt are checked through the API (integration) and in the browser against a mocked server, not in a real-API browser run.
- The historical reconstruction needs the decisions' note in the form the tablet wrote before db/23 (`Group <number> (n entries)`). Groups whose notes were edited or written otherwise answer `reconcile`.
- No axe check of the new tablet states (the R62 mocked checks have none either).

## R62 check (9 Dec 2026): Astra's review of R61

Astra found R61 fit for the rehearsal and for a tablet trial on the isolated test instance. Plant-server installation, parallel running and live capture stay on hold. Nothing in this round was installed, published or connected to the plant. What each finding became: [README.md](../../register/README.md), "Round R62", and [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section G.

The walkthrough files (`results.json`, `summary.txt`, `screenshots.md`, `register_export_expected.json`, `screenshots/` except the round folders) come from the full run on this branch. `r59_screens.json`, `r59_reconciliation.json`, `screenshots/r59/r59_*` and `screenshots/r60/` come from `r59_screens.js` run alone on fresh databases. `screenshots/r61/` comes from `r61_usage_screens.js` against the real API, with the synthetic rows of `tools/register/e2e/r61_usage_rows.sql`. Everything is synthetic.

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Unit (adds the R62 retired-shift test) | **606 pass** |
| Integration on SQL Server (adds `RegisterR62Tests`, 7, and `RegisterR62DbTests`, 7; `R61_M6` and `R59_S1` updated) | **195 pass** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels (includes the interrupted group confirmation, reload and check) | **97 of 97** inside the full run and twice alone, 15 screenshots |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API) | pass: tile 5, "3 entries in CNC", the usage list, phone width (same figures as R61) |
| Mocked screen checks `r55`–`r62_workflow` | 4, 7, 7, 9, 8, 4, 12 and 10 pass |
| `b14_recovery.js` (adds `r62_workflow`, except the dashboard check, which needs the dashboard pages this server does not serve) | pass, 26 lines |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Dashboard upload (`dashboard_upload.js`) | **not rerun**, as in R61 (the local dashboard page needs a runtime this container does not serve); the DPR export is unchanged in form |
| Bundle (`bundle.js --check`) | 14 files, bundle 27aeaa2ba5c0f5f8 |
| Hindi (`i18n_check.js`) | 808 screen sentences and 133 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1257) |
| Password, plant-identifier, workbook, brand-name and name scans of every changed and new file since R61 | 0 hits in text (the generic heading words "grinding" and "grooving" accepted). The workbook scan also matched one 4-character model-like term at byte 8,911 of the compressed data of `screenshots/03_operator_reject_form_phone.jpg`: a byte coincidence inside the image data, not text; the screenshot shows only synthetic machines, the synthetic model and the defect list of the tracked seed |

### R61 findings: before and after (`r62_before_after.txt`)

| Check | On R61 (`a10bbf6`) | On this branch |
|---|---|---|
| R62 server tests (H1, H4, H5, M2, M3, M4, M7) | 7 of 7 fail | pass |
| R62 db/24 tests (M5), R61's script | 6 of 7 fail | 7 of 7 pass |
| R62 unit test for M6 | fails | passes |
| R62 screen checks (H1, H2, H3, M1, M7, L1, L2) | 9 of 10 fail | 10 of 10 pass |
| `h1_marker_refusal_clears` (R61 cleared on any refusal) | pass | pass |

### Found and fixed during verification

- **Readiness of the route rule (M5):** the helper flagged that readiness checked only that the route check was enabled and trusted. It now checks the rule too. Reading the rule needs `VIEW DEFINITION` on `qa.RegisterVersions`, so db/15 grants it; `R59_S1` checks both, also as a reader without the grant.
- **Hindi:** two new server refusals of the settle endpoint had no Hindi; added.
- **Dashboard cache:** `dashboard/sw.js` raised to `qr-dashboard-v40` (the dashboard changed for M1).
- **Screenshot timing:** the R60 "confirmation pending" screenshot caught the review card while it was being drawn again (also in R61); it now waits for "Check the pending group".
- **Contract change in earlier mocks:** the R60 and R61 mocked refusals now carry `group:<number>`, and the R61 paging mock 101 rows (L2).

### Not covered here, or limits

- The settle endpoint and the damaged-record path are checked through the API (integration) and in the browser against a mocked server, not in a real-API browser run.
- No mocked check covers the maker's own view of an entry returned to the HODs; M7 is checked on the HOD queue and the Returned list.
- The amendments list still treats exactly 200 rows as "more" (L2 named the HOD queue and the awaiting-result list).
- The dashboard upload check was not rerun (above).

## R61 check (8 Dec 2026): Astra's review of R60, and the setting-usage figure on the old dashboard

Astra found R60 fit for an isolated synthetic rehearsal and a supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold. Nothing in this round was installed, published or connected to the plant. What each finding became: [README.md](../../register/README.md), "Round R61", and [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section F.

The walkthrough files (`results.json`, `summary.txt`, `screenshots.md`, `register_export_expected.json`, `screenshots/` except the round folders) come from the full run on this branch. `r59_screens.json`, `r59_reconciliation.json`, `screenshots/r59/r59_*` and `screenshots/r60/` come from `r59_screens.js` run alone on fresh databases. `screenshots/r61/` comes from `r61_usage_screens.js` against the real API, on fresh databases with the seven synthetic rows of `tools/register/e2e/r61_usage_rows.sql` (an invented machine, quantities 1 to 5, around the 7 Dec rule date). Everything is synthetic.

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Unit (adds `RegisterR61ReadinessTests` and the retired-shift window test) | **605 pass** |
| Integration on SQL Server (adds `RegisterR61Tests` and `RegisterR61DbTests`, 12; the R60 group-record test updated for H1) | **181 pass** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels | **97 of 97** inside the full run and alone, 15 screenshots |
| Old dashboard, setting usage (`r61_usage_screens.js`, real API): tile figure 5 (2 + 1 + 2 wheels from 7 Dec), "3 entries in CNC", the usage list on its own, phone without sideways scrolling, no page errors | pass, 3 screenshots |
| Mocked screen checks `r55_workflow`, `r56_workflow`, `r57_workflow`, `r58_workflow`, `r59_workflow`, `r60_workflow`, `r61_workflow` | 4, 7, 7, 9, 8, 4 and 12 pass |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Dashboard upload of the register's DPR export (`dashboard_upload.js`) | **not rerun**: the local dashboard v39 page now stops with "dash is not defined" (it needs the Dashboard type's runtime, which this container does not serve). R61 does not change the export: this run's `register_export_expected.json` is byte-identical to the one the R59-revised upload check passed with. `dashboard_upload.json` is unchanged |
| Bundle (`bundle.js --check`) | 14 files, bundle `a739d36586cc44a2` |
| Hindi (`i18n_check.js`) | 781 screen sentences and 131 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1225) |
| Password, plant-identifier, brand-name, name and workbook scans of every changed and new file since R60 | see the commit's scan line in the PR |

### R60 findings: before and after (`r61_before_after.txt`)

| Check | On R60 (`7b0e677`) | On this branch |
|---|---|---|
| R61 server and database tests (H3–H6, M1, M3–M6, M8, the setting-date note) | 12 of 12 fail | pass |
| R60 group-record test updated for H1 (receipt with frozen membership, out of scope) | fails | passes |
| R61 unit test for M7 (retired shift window) | fails | passes |
| R61 screen checks (H1, H2, M2, L1, H3 `hodQueue`) | 11 of 12 fail | 12 of 12 pass |
| `refusedReused` (a regression check of behaviour R60 already had) | pass | pass |

To compile on R60, scaffolding was added to the R60 tree only (route and awaiting constants, a test hook, a `HasWindow` stub that knows active shifts only). `RegisterR61ReadinessTests` calls types R60 does not have and was left out of the R60 tree.

### Found and fixed during verification

- **Test helper:** the R61 database tests read every `(db/2…)` readiness line; the db/24 line added in this round made two of them fail on scratch databases that never run db/24. The helper now leaves db/24 out for those databases. Rerun: 181 of 181.
- **Browser check timing:** in the full run, the R60 lost-answer (503) check read the page a moment before "Confirmation pending" appeared (the R61 pending slot is now reserved under a Web Lock first; the screenshot taken just after shows the notice). The check now waits up to 5 s for the notice and still requires that "Nothing was decided" never appears. Rerun: 97 of 97 inside the full run and alone.

### Not covered here, or limits

- The another-HOD queue (H3) is checked in the browser against a mocked server (`hodQueue`, two HODs) and through the API (integration), not in a real-API browser run.
- The rejected-parts tile still counts setting before 7 Dec as a rejection, as the plant rule says; only from 7 Dec is it shown apart.
- The dashboard upload check was not rerun (above).

## R60 check (8 Dec 2026): Astra's review of R59 revised

Astra found R59 revised fit for an isolated synthetic rehearsal and a supervised diagnostic tablet trial. Plant-server installation, parallel running and live capture stay on hold. Nothing in this round was installed, published or connected to the plant. What each finding became: [README.md](../../register/README.md), "Round R60", and [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section E.

The walkthrough files (`results.json`, `summary.txt`, `screenshots.md`, `register_export_expected.json`, `dashboard_upload.json`, `screenshots/` except `r55/`, `r59/` and `r60/`) come from the full run on this branch. `r59_screens.json`, `r59_reconciliation.json`, `screenshots/r59/r59_*` (the booking-point screens) and `screenshots/r60/` come from `r59_screens.js` run alone on fresh databases. Everything is synthetic.

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Unit (adds `RegisterR60RuleTests`: legacy exception by category, shift-map keys, S1/S2 cutover) | **597 pass** |
| Integration on SQL Server (adds `RegisterR60Tests`, 9, and `RegisterR60SqlTests`, 2; `R59_B2`, `R59_B4` and `R59_S1` updated for M4 and db/23) | **169 pass** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels, with the R60 browser steps: lost answer to a group (503) and reload, rework awaiting a result, axe on open dialogs at phone and tablet widths and on the populated shift-map table | **97 of 97** inside the full run and alone, 15 screenshots |
| Mocked screen checks `r55_workflow`, `r56_workflow`, `r58_workflow`, `r59_workflow`, `r60_workflow` | 4, 7, 9, 8 and 4 pass |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Dashboard upload of the register's DPR export (`dashboard_upload.js`, dashboard v39 synthetic build, store mocked) | pass: read, figures match, publish completes |
| Bundle (`bundle.js --check`) | 14 files, bundle `8b9ec3d78a1eff51` |
| Hindi (`i18n_check.js`) | 766 screen sentences and 129 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1207) |
| Password, plant-identifier, brand-name, name and workbook scans of every changed and new file since R59 revised | Password, plant identifiers and names: 0 hits. Brand names and model terms: 0 hits in this round's files. The older dashboard pages changed by the staff-name removal (`00a2846`) keep the brand and model text they already had: 283 brand lines before and after, and no added line carries a brand or model term. "grinding" and "grooving" are generic operation words |

### R59-revised findings: before and after (`r60_before_after.txt`)

| Check | On R59 revised (`2a8d85d`) | On this branch |
|---|---|---|
| R60 server tests (H1–H6, M1, M3, M5) | 11 of 11 fail | pass |
| R60 unit tests (H5, L1, M5) | 3 of 3 fail | pass |
| R60 screen checks `groupBatches`, `groupPending`, `outcomeList` (M2, H7, H2) | 3 of 3 fail | pass |
| `groupRefused` (a regression check of behaviour R59 already had) | pass | pass |

To compile on R59, scaffolding was added to the R59 tree only: `SettingUsageDto` with an optional `ReportDto.SettingUsage` that R59 never fills, and `PlantShifts.CutoverProblem`/`RanEarly` stubs that R59 never calls. So the R59 cutover unit test fails against the stub, which stands for "no check".

### Found and fixed during verification

- **L2:** the new axe check on the phone-width Period screen found that tables scrolling sideways could not be reached from the keyboard (`scrollable-region-focusable`, 3 tables). Each scrolling table is now focusable and named by its card's heading. Rerun: 97 of 97.
- **M4:** two R59 tests expected `complete` for ranges with a leak difference or unmapped rework; they now expect `awaiting_reconciliation` with the three checks named.

### Not covered here, or limits

- The month-end HOD correction, the retired-shift amendment, the leak lock, the cover end date and the cutover readiness are tested through the API (integration), not in the browser.
- The legacy dashboard screens do not display `settingUsage` yet; the figures already leave setting out from 7 Dec 2026. The entries drill-down still lists setting entries.
- Dashboard v39 still labels CR as "warm-up + casting defects + all machine setting". With setting exported as 0 its figures agree. Store version 49 and the B6 package are not touched.

## R59 revised check (8 Dec 2026): the plant's answers of 7 Dec, built

This round builds the plant's confirmed rules. Rule → code → setting → test: [DECISIONS_R59.md](../../register/DECISIONS_R59.md), section D. The seven open plant decisions and the register's behaviour until each is answered: section C.

The walkthrough files (`results.json`, `summary.txt`, `screenshots.md`, `screenshots/` except `r59/` and `r55/`) come from the full run on this branch. `r59_screens.json`, `r59_reconciliation.json` and `screenshots/r59/r59_*` (the booking-point screens) come from `r59_screens.js` run alone on fresh databases, after the browser steps for group decisions and rework PASS were added. The four other `screenshots/r59/` files are from part 1. `screenshots/r55/r55_rehearsal_*` are the rehearsal mock-up, regenerated. Everything is synthetic.

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Unit (adds `RegisterPlantShiftTests`: S1/S2 at 05:59/06:00, 17:59/18:00, midnight, 02:00, month-end, year-end; A/B/C mapping with the Unresolved bucket) | **591 pass** |
| Integration on SQL Server (adds `RegisterR59RevisedTests`: counting rules, one wheel per punch, cavity, leak, group verify and approve, rework PASS/FAIL, dated reciprocal cover, month-end HOD-only lock, shift map) | **158 pass** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `r59_screens.js`, real API, two levels. Run inside the full run (70 of 70, before the new browser steps) and alone with them | **79 of 79**, 12 screenshots |
| Mocked screen checks `r55_workflow`, `r56_workflow`, `r59_workflow` | 4, 7 and 8 pass |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Dashboard upload of the register's DPR export (`dashboard_upload.js`, dashboard v39 synthetic build, store mocked) | pass: read, figures match (CR 3, setting 0), publish completes |
| Bundle (`bundle.js --check`) | 14 files, bundle `4bccd7ec94b67524` |
| Hindi (`i18n_check.js`) | 740 screen sentences and 125 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1171) |
| Password, plant-identifier, brand-name and workbook scans of every changed and new file | 0 hits. The workbook scan finds no model term |

### R58 findings: before and after (`r59_before_after.txt`)

| Check | On R58 (`bad0708`) | On this branch |
|---|---|---|
| Part-1 server tests (`R59_P1`, `Q1`, `S1`, `E1`) | 4 of 4 fail | pass |
| `R59_Q2`, `R59_E2` (regression tests of behaviour R58 already had) | pass | pass |
| Part-1 screen checks (`legacyUnknown`, `lookupGuards`, `receiptRules`, `twoTabs`, `reloadMidSend`, `lateAnswers`, `pagesUnchecked`) | 7 of 7 fail | 7 of 7 pass |

To compile on R58, two pieces of scaffolding were added to the R58 tree only: the test helper `SqlFixture.RunScriptMessages`, and the hook property `RebookBetweenReads`, declared but never called. So `R59_P1` on R58 fails because the race cannot be staged, not by showing a wrong replay.

### Shift-to-DPR reconciliation (`r59_reconciliation.json`, one synthetic shift, everything approved)

| Line | Printed sheet | Headline | DPR | Agrees |
|---|---|---|---|---|
| Warm-Up | 3 | 3 (in CR) | 3 | yes |
| GDC casting defects | 2 | 2 | 2 | yes |
| Post Operations casting defects | 2 | 2 | 2 | yes |
| Setting usage | 1 (shown) | 1 (shown) | **0** (adds nothing) | yes |
| CR | 7 | 7 | 7 | yes |
| MR, CRAM at MC / PT / FI | 1, 1 / 1 / 1 | same | same | yes |
| Total rejection | 11 | 11 | 11 | yes |
| Rework operations (RCM inside, "of which RCM") | 4 | 4 | no DPR column yet (decision 5) | yes |
| Leak tester failures vs Air Leakage | 0 | 1 | 1 | **flagged**: one Air Leakage reject was booked with no tester failure. The rule shows such a difference instead of hiding it |

### New in the browser (`r59_screens.js`)

- The Section Incharge confirms a whole summary row: *Correct Entry for all 2 bookings*. The 2 bookings are verified, each with its own record naming the group.
- The Section Incharge records **Rework PASS** on the 3B weld. Their name and the time are shown. The booking still waits for Correct Entry.
- The HOD approves the verified row: *Approve all 2 bookings*. Each booking is signed at its verified version, with its own record.
- The period screen shows **Shifts reported as S1 / S2**. With no mapping set, every A/B/C booking is Unresolved, and the totals agree. See `18_period_*`.

### Not covered here, or limits

- The month-end lock and the reciprocal cover are tested through the API (integration), not in the browser.
- The rehearsal mock-up is English only. Its rules now match the live register: Warm-Up in the total, setting 0, RCM in rework, no leak retest, group confirm as live, Section Incharge PASS/FAIL, the FI scrap booked at FI. The live screens are English and Hindi.
- Dashboard v39 still labels CR as "warm-up + casting defects + all machine setting". With setting exported as 0 its figures agree. Changing the dashboard is outside this round (store version 49 and the B6 package are not touched).
- `ReportService` (the older report path) still counts machine setting in CR. The register's figures do not.

## R59 check (8 Dec 2026): R58 fixes, six booking points, rework matrix, Section 9 acceptance tests

The walkthrough files in this folder (`results.json`, `summary.txt`, `screenshots.md`, `screenshots/` except `r59/`, `register_export_expected.json`) and the unit, integration and Hindi logs come from this round's final run on branch `claude/shopfloor-register-r59`. Everything is synthetic: invented models (`SYN-MODEL-A`, `SYN-MODEL-R59`), machines, accounts, defect labels ("Post-op fault 1", "Weld fault 2") and the synthetic catalogue. No plant workbook, row, figure, name or screenshot is in Git. `dashboard_upload.json` is unchanged: the DPR export layout read by the dashboard is unchanged for the bookings the walkthrough makes.

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Unit (adds `RegisterR59RuleTests`: booking points, Warm-Up, cavity, stage-specific defects, 67 rework pairs, sheet totals, incomplete ranges, layout v1/v2, db/22 retirements) | **577 pass** |
| Integration on SQL Server (adds `RegisterR59Tests`, 6, and `RegisterR59BookingPointTests`, 4: matrix refusals and correction, sheet views incomplete then complete, db/22 and the catalogue seed run twice, two-level correction to one operation approved at that version) | **148 pass** |
| Synthetic walkthrough (`Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens |
| `b14_recovery.js` with the R55–R58 checks and now the eight R59 checks (`r59_workflow.js`: `directedMoves`, `legacyUnknown`, `lookupGuards`, `receiptRules`, `twoTabs`, `reloadMidSend`, `lateAnswers`, `pagesUnchecked`) | pass |
| `r59_screens.js` through the real API with two approval levels (run after the walkthrough in `run.sh`, and alone on fresh databases for `r59_reconciliation.json`) | **61 of 61** both times, 9 screenshots, axe on the maker, verifier and management screens |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --check`) | 14 files, bundle `3b77e3e459aa214e` |
| Hindi (`i18n_check.js`) | 699 screen sentences and 116 server refusals, every one with Hindi |
| Password, plant-identifier, brand-name and workbook scans of every changed and new file | 0 hits. The workbook scan finds no model term; its only new heading terms are the generic "grinding" and "grooving" |

### Synthetic reconciliation (`r59_reconciliation.json`)

One shift on fresh synthetic databases with the R59 model. Every booking is made by its maker, verified by the Section Incharge of its review group and approved by the HOD; then the sheets are read.

| Sheet | Rows (model `SYN-MODEL-R59`) | Rule shown |
|---|---|---|
| 1 GDC | cavity S1: Warm-Up **3** beside Total **2** (Rim Non Filling 2) | Warm-Up (column C) is not in the Total |
| 2 Post Operations | S2: 1; "cavity cannot be read": 1 (explicit, no die) | no Warm-Up column; PO books no Warm-Up (refused) |
| 3A Machining MR | Total **2** = CHATTERING 1 + SETTING 1 | the MR Total includes SETTING |
| 3B Machining CRAM | S1: AIR LEAKAGE 1 | Air Leakage is refused at PT |
| 4 PT CRAM | S2: POROSITY 1 (casting day and shift kept) | |
| 5 FI CRAM | S1: PAINT PEEL OFF 1 | |

Rework report: 3B Welding · Weld fault 1, **2 operations · 1 booking**. The worked example (PT finds a defect, two welds) is booked at 4: Welding · Weld fault 2, **2 operations · 1 booking**. Both are "unmapped", since the new rework DPR columns are a plant decision, and are named in the notes.

Bridge: Warm-Up 3, GDC casting 2, PO casting 2, Setting 1, MR 1, **CR 8** (3 + 2 + 2 + 1), CRAM at MC, PT and FI 1 each, RCM 0, and rework operations 4 (0 mapped to a DPR column). Each line agrees between the printed sheet, the headline and the DPR month. The status is `complete` with nothing unresolved. Before approval the same day was `incomplete`, naming "23 bookings awaiting verification" in the combined run.

### Screenshots (`screenshots/r59/`)

| File | Shows |
|---|---|
| `r59_maker_rework_cause_picker_tablet`, `_phone` | Rework at the machining line: points 3A and 3B, operations 1–4 of group 3B–4, then the seven phenomena of Welding |
| `r59_maker_reject_points_3a_3b_tablet` | The reject form at machining: MR and SETTING at 3A, CRAM at 3B |
| `r59_verifier_operations_vs_bookings_desktop`, `_tablet` | The Section Incharge's summary for review group MR+CRAM: a rework row shows Qty "2 operations" beside Bookings 1, rejects show wheels; points 3A and 3B only |
| `r59_verifier_gdc_po_group_desktop` | Review group GDC+PO: the GDC and Post Operations bookings, the unreadable cavity named |
| `r59_management_six_booking_points_desktop`, `_tablet`, `_hi_phone` | *Booking points*: the six sheets by model and cavity, the rework report and the bridge; in Hindi at phone width |
| `r59_maker_legacy_pending_rebook`, `r59_maker_legacy_both_quantities` | A rebook kept by R57 without its source version: listed under *Pending rebooks*, never sent; *Check rebook* shows the kept quantity 4 beside the booking's current version 2 (quantity 7) and offers only *Start again from this booking* |
| `r59_maker_rebook_conflict_kept` | A receipt with other values: the request stays in view, marked, until the maker confirms |
| `r59_hod_earlier_pages_unchecked` | The HOD's summary when the earlier-page check could not be made: "Earlier pages could not be checked…" with *Retry* |

The walkthrough's own screens differ from R58's by the dates and times shown and by the management tab now named *Booking points*.

### Not covered, stated plainly

- **Section 9 test 8**: S1/S2 with the plant's times is not tested, since `db/21` is still a template. The exact-version approval and the night-shift cover are tested (`R59_B4`, `R59_Q2`).
- The register's DPR workbook export of the R59 booking points is checked through the bridge's DPR-month figures, not by reopening an exported workbook. The walkthrough's export round trip covers the earlier bookings.


## R58 check (7 Dec 2026): Astra's R57 findings

The walkthrough files in this folder (`results.json`, `summary.txt`, `screenshots.md`, `screenshots/`, `register_export_expected.json`) and the unit, integration and Hindi logs come from this round's final run, on the code at `367e6fd` (later commits change docs, evidence and the screenshot step of `r58_workflow.js` only). Everything is synthetic. `dashboard_upload.json` is unchanged: R58 does not change the DPR export. The synthetic workbooks the walkthrough writes stay out of Git.

Astra's verdict on R57 (`c3fe78c`): fit for a synthetic two-level rehearsal and a supervised synthetic tablet trial; plant-server install, parallel run and live capture on hold. The finding → fix → test table is in the *Round R58* section of the [register README](../../register/README.md).

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Synthetic walkthrough (`tools/register/e2e`, Chromium, `Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens with no serious or critical violation |
| `b14_recovery.js`, now with the nine R58 checks (`r58_workflow.js`) after the R55, R56 and R57 checks | pass |
| R58 screen checks on R57's screens (`c3fe78c`) and on R58 (`r58_before_after.txt`) | 9 of 9 fail on R57, 9 of 9 pass on R58 |
| R58 server tests (`RegisterR58Tests`, 6) on R57's server code and on R58 (`r58_before_after.txt`) | 6 of 6 fail on R57, 6 of 6 pass on R58. `R58_M4` fails on R57 for want of the race hook R58 adds, not by showing a wrong replay |
| Integration on SQL Server (adds `RegisterR58Tests`, 6: covered shift behind 2001 bookings, roster by day and shift, racing rebooks and the note, work behind a cursor, signer index checks and rebuild, correction at a former station) | **138 pass** |
| Unit | 535 pass |
| `db/` scripts on a fresh set of test databases (`QRR58IDEM`), then run again | both pass (idempotent) |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --write`, then `--check`) | 14 files, bundle `4970d2386e4718af` |
| Hindi (`i18n_check.js`) | 651 screen sentences and 114 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1035) |
| Password, plant-identifier and brand-name scans of every changed and new file | 0 hits. As in R57, the walkthrough JPEG `27_b3_sheets_differs_tablet.jpg` first matched the brand pattern on compressed image bytes; the screen is synthetic with no name on it (checked by eye), and it was re-encoded and scans clean |

**Found by the full run.** The first full integration run failed `B7_H7_M3`: readiness reported the register unavailable on a correctly built database. The new M6 check reads the signer index's filter, and SQL Server shows that filter as NULL to a login without `VIEW DEFINITION`; `R58_M6` had checked readiness as the administrator only. `db/15` now grants the API login `VIEW DEFINITION` on `qa.RegisterDecisions` (that table only; it already has `SELECT` and `INSERT` there), readiness checks that grant, and `R58_M6` also runs readiness as a user with only `SELECT` and `INSERT` (the index is reported) and then with `VIEW DEFINITION` (clear). The R57-side run of `R58_M6` in `r58_before_after.txt` predates this added step.

**Changed earlier checks.** R58 opens the target station's form with that station's machines for the booking's day and shift (a new request), and checks the rebook receipt's first version (values and note). The R56 `rebook` and R57 checks' synthetic server now answers the machines request and returns the booked values and note in the receipt. The R57 `rebookLost` check accepts the R58 wording for a request without an answer. The recovery runner caught the R56 mock on its first R58 run.

**During the round.** The first runs of the new server tests failed in my own fixtures: a defect not in the synthetic GDC list, a retire pattern that did not match the established one, and a wrong result constructor in the race test. The `arrivedBehind` screen check first expected the summary's first read time for the amendments' page 2, where the amendments' first page had last been read with the summary's page 2; the check now expects that later time, which is what the screen sends.

**Screenshots.** `screenshots/r58/` adds six R58 screens:
- "This booking changed": the request's version and quantity beside the booking's current ones, with *Start again from this booking*;
- a kept request with *Check rebook*;
- the GDC form asking what was rejected (no category chosen; the die is kept and shows once a category is chosen);
- "Not sent": the tablet could not keep the request;
- the form for a back-dated day with that day's machine (`SYN-M9-OLD`, moved since);
- the HOD's summary page 2 with "New work arrived on an earlier page (1)" and *Refresh from the first page* (the first screen only: the full page with 205 amendments is too tall to save as one image).

The walkthrough's own screens are unchanged in content (it runs with one level); their files differ by the times shown. A form keeps its last error until *Book again* is pressed again, as every register form already does; the category screenshot is taken at the moment the form asks.

## R57 check (7 Dec 2026): Astra's R56 findings

The walkthrough files in this folder (`results.json`, `summary.txt`, `screenshots.md`, `screenshots/`, `register_export_expected.json`) and the unit, integration and Hindi logs come from this round's final run, on the code at `adb8eb0` (later commits add docs and evidence only). Everything is synthetic. `dashboard_upload.json` is unchanged: R57 does not change the DPR export. The synthetic workbooks the walkthrough writes stay out of Git.

Astra's verdict on R56 (`5f3fcab`): fit for an isolated synthetic rehearsal and a supervised diagnostic tablet trial; plant-server install, parallel run and live capture on hold. The finding → fix → test table is in the *Round R57* section of the [register README](../../register/README.md).

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Synthetic walkthrough (`tools/register/e2e`, Chromium, `Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens with no serious or critical violation |
| `b14_recovery.js`, now with the seven R57 checks (`r57_workflow.js`) after the R55 and R56 checks | pass |
| R57 screen checks on R56's screens (`5f3fcab`) and on R57 (`r57_before_after.txt`) | 7 of 7 fail on R56, 7 of 7 pass on R57 |
| Integration on SQL Server (adds `RegisterR57Tests`, 7: rebook bound to its request, returned after handover, amendment cursor, summary page past 2000, morning figures with an approval between reads, handover adjustments, db/20 signer preflight and readiness) | **132 pass** |
| Unit | 535 pass |
| `db/` scripts on a fresh set of test databases, then run again | both pass (idempotent) |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --write`, then `--check`) | 14 files, bundle `d92a74b934e98bed` |
| Hindi (`i18n_check.js`) | 626 screen sentences and 113 server refusals, every one with Hindi; `hindi_review.csv` regenerated (1003) |
| Password, plant-identifier and brand-name scans of every changed and new file | 0 hits. One walkthrough JPEG (`27_b3_sheets_differs_tablet.jpg`) first matched the brand pattern on four bytes of compressed image data. The screen is synthetic with no name on it (checked by eye); it was re-encoded and scans clean |

**Changed earlier tests.** Two R56 server tests now expect the R57 behaviour. A second rebook of an already rebooked entry is `already_rebooked`, not `submission_id_reused`. A direct SQL insert of a second signer on one version is now stopped by the signer index (2601) before the trigger (51906). The R56 screen check `rebook` follows the new two-step flow (place, then the target station's form). Its "same number on a retry" step moved to `rebookLost`, because a retry under the same number now happens only for a request that got no answer.

**During the round.** The first runs of the new server tests failed in my own fixtures, not in the code under test. The M2 fixture used a defect that is not in the synthetic catalogue. The M5 fixture deleted and updated rows that the append-only triggers protect; it now disables them around its own changes on the scratch database. The first screen-check run failed `rebookDiffers` because the check expected a fixed entry number, where the tablet makes a random one.

**Screenshots.** `screenshots/r57/` adds seven R57 screens:
- the maker's unanswered rebook after a reload;
- the refusal naming where the entry already is;
- the PT form opened for an MC reject;
- *Returned to me* on Start and on another day's shift;
- the HOD's amendment page 2;
- the verifier's summary page 2.

`screenshots/r56/` is left as R56 produced it. The walkthrough's own screens are unchanged in content.

## R56 check (7 Dec 2026): Astra's R55 findings

The walkthrough files in this folder (`results.json`, `summary.txt`, `screenshots.md`, `screenshots/`, `register_export_expected.json`) and the unit, integration and Hindi logs come from this round's final run, at commit `2fbefb2` (the code is unchanged since then; later commits add evidence only). Everything is synthetic. `dashboard_upload.json` is unchanged: R56 does not change the DPR export. The synthetic workbooks the walkthrough writes stay out of Git.

Astra's verdict on R55 (`693960a`): fit for an isolated synthetic rehearsal; plant-server install, parallel run and live capture on hold. The finding → fix → test table is in the *Round R56* section of the [register README](../../register/README.md).

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Synthetic walkthrough (`tools/register/e2e`, Chromium, `Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens with no serious or critical violation |
| `b14_recovery.js`, now with the seven R56 checks (`r56_workflow.js`) after the four R55 checks | pass (four R55 checks and seven R56 checks) |
| R56 screen checks on R55's screens (`693960a`) and on R56 (`r56_before_after.txt`) | 7 of 7 fail on R55, 7 of 7 pass on R56 |
| Integration on SQL Server (adds `RegisterR56Tests`, 8: rebook ×2, adjustments, amendment queue with 1000 older bookings, signer trigger by direct SQL, casting rules ×2, db/19–db/20 rerun and a drifted scratch database) | 125 pass |
| Unit | 535 pass |
| `db/` scripts on a fresh set of test databases, then run again | both pass (idempotent) |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --write`, then `--check`) | 14 files, bundle `00783706c4ed4ca1` |
| Hindi (`i18n_check.js`) | 613 screen sentences and 113 server refusals, every one with Hindi; `hindi_review.csv` regenerated (980) |
| Password, plant-identifier and brand-name scans of every changed and new file | 0 hits |

**During the round.** The first run of the R56 server tests had two failures in my own tests. The closed-shift rebook test booked onto the day the adjustments test used, so the figures counted one more booking; it now has a day of its own. The drift test expected four decisions where the fixture leaves three. Neither was a fault in the code under test.

**Screenshots.** `screenshots/r56/` adds six R56 screens: the verifier's and the HOD's drill-down with the signed contents, the HOD's Approve dialog with the contents, the maker's rebook dialog, the HOD's amendment queue and management's note on adjustments awaiting the HOD. The walkthrough's own screens are unchanged in content (it runs with one level).

## R55 check (7 Dec 2026): the plant's two-level review, placeholders and questions

The walkthrough files in this folder (`results.json`, `summary.txt`, `screenshots.md`, `screenshots/`, `register_export_expected.json`) and the unit, integration and Hindi logs come from this round's final run, at commit `a37cf8a`. Everything is synthetic. `dashboard_upload.json` is unchanged from R54: R55 does not change the DPR export. The synthetic workbooks the walkthrough writes stay out of Git.

What R55 is: [docs/register/PLANT_DECISIONS_R55.md](../../register/PLANT_DECISIONS_R55.md) (roles, confirmed rules, placeholders, the requirement → implementation → test table and the 22 questions with *My assumption for now*) and the *Round R55* section of the [register README](../../register/README.md).

### The suite (basic only, as the owner asked; no mutation run)

| Check | Result |
|---|---|
| Synthetic walkthrough (`tools/register/e2e`, Chromium, `Register:ApprovalLevels` = 1) | **286 of 286**, 91 screenshots, axe on 15 screens with no serious or critical violation |
| `b14_recovery.js`, now with the four R55 checks (`r55_workflow.js`: verifier, approver, management, maker, run with two levels) | pass |
| Integration on SQL Server (adds `RegisterVerificationTests`, 4) | 117 pass |
| Unit (adds the PT/FI casting date and shift rule) | 535 pass |
| `db/20` on a fresh set of test databases, then run again | both pass (idempotent) |
| Rehearsal mock-up (`booking_preview.js`, brand-name list from outside Git) | pass, name check run |
| Bundle (`bundle.js --write`, then `--check`) | 14 files, bundle `ff3c39e539f480bb` |
| Hindi (`i18n_check.js`) | 593 screen sentences and 102 server refusals, every one with Hindi; `hindi_review.csv` regenerated (947) |
| Password, plant-identifier and brand-name scans of every changed and new file | 0 hits |

**First full run: 285 of 286.** The walkthrough's stray-text check found a line reading "null" under the subtitle of every new booking form (screenshots 03, 20, 47 and 51). `form.append()` is the browser's own append, which prints a null as the text "null"; the empty *Saved* note was passed to it. `a37cf8a` filters the parts first. The R55 maker check now asserts no stray line on a new form and on the form opened again after a save: it fails on `1981443` and passes on `a37cf8a` (`r55_before_after.txt`). The final run above is at `a37cf8a`.

**Screenshots.** The reject and rework forms show the new *Save and book the next* button (03, 20 and the forms in 47, 51). The other screens of the one-level walkthrough are unchanged in content; their files differ only in rendering bytes. `screenshots/r55/` adds the six R55 screens (verifier summary with drill-down, Wrong Entry with a reason, approver, management's three figures, maker summary with a returned entry, the form cleared after a save) and the five rehearsal screens (Maker, Verifier, Approver, Management, Plant decisions).

### Not done, waiting on the plant

- Whether the HOD approves summary rows or single entries (question 13).
- A Hold state.
- Group verify on the live screens. It is shown in the rehearsal only (question 10).
- Post Ops booking (question 4).
- Switching S1/S2 on. `db/21` is a template with placeholder times (question 1).

## R54 check (7 Dec 2026): Astra's R53 findings

The walkthrough files in this folder (`results.json`, `summary.txt`, `screenshots.md`, `screenshots/`, `register_export_expected.json`, `dashboard_upload.json`) and the unit, integration and Hindi logs now come from this round's final run, at commit `7324a7c` (the fixes are `dcde7c8`; `7324a7c` adds Astra's exact M2 case to the `m2` check). Everything is synthetic.

The first full run of this round passed 284 of 286. The two failures were in the Quality Manager's review steps, which R54 does not touch: *the Quality Manager records being on the shift* read the page before the shift banner was drawn again (the handover capture of the same run shows "You are on shift here since …"), and the handover view was still being drawn when *day 1 shift A in GDC is Closed* was checked. The run followed a restart of this machine's Docker and SQL Server. The same code and tests were then run again unchanged and passed 286 of 286; that run is the one in this folder. The first run's results are not kept here.

Astra reviewed PR #52 at `42d1da6`. Their verdict: proceed with the separate synthetic test instance and a supervised diagnostic trial on one release-signed tablet; hold the plant-server install, the parallel run and live capture. The plant's sheets stay in use. Nothing in this round is merged, deployed or connected to the plant.

### Astra's R53 findings

Each finding has a check in `tools/register/e2e/r54_regressions.js` (run by `b14_recovery.js`, real screens and IndexedDB, synthetic loopback answers). Every check was run alone against the R53 screens at `42d1da6` and failed, then against R54 and passed (`r54_before_after.txt`).

| Finding | Fix | Check (fails on `42d1da6`, passes now) |
|---|---|---|
| H1: a form kept open across a successful Close sends its punch with no stint | A new punch form takes its stint (attendance id) when it opens, like its day and shift, and the outbox item carries it to the server. Save checks it first: if that stint was handed over on this tablet, the existing "you handed over this shift" refusal; if another stint is now open (or none), a new refusal says the form's shift is no longer the one open. Either way the values stay on screen and nothing is queued or sent. | `h1Close`: Close answered "done" while the form is open; Save is refused, no POST, nothing queued, 17 still shown. `h1Other` (Astra's second case): after reconnecting, the context names stint B at the same station; the form stays and its Save is refused. |
| H2: reconnecting discards an unsaved count | After an offline reload, the `online` event calls `start({ keepForm: true })`: the context, header, kept context and queue are refreshed, and a form on screen is never replaced (while typing or while Save runs). If the context still cannot be read, the form simply stays. | `h2Typing`: the typed 31 stays; Save sends it under the stint the form was opened for. `h2Saving`: Save waits on the server about an earlier Close while the network returns; the form stays and shows why the entry was not saved. |
| H3: an offline reload after a Close offers the closed shift again | `Outbox.endClose` now records the closed stint and retires it from the kept offline context in one IndexedDB transaction. The offline restore in `start()` also drops an open stint that is in the closed-stint record (covers a context kept by an older build). | `h3`: Close done, next read held, reload offline: the Start screen, no punch buttons. Then a kept context that still names the stint is written back and the page reloaded: still the Start screen. |
| M1: a failed calendar recheck still starts the old shift | When the recheck gets no answer, nothing is started; the choices stay and a note asks the person to check the day and shift and press *Start my shift* again (that second press, for the same day and shift, starts). The day and the shift each remember whether the person chose them: one left as offered follows the calendar when it turns; one chosen is kept (also across the redraw). | `m1`: recheck fails, first press starts nothing and keeps the choices, second press starts the chosen shift. Second case: yesterday chosen, shift left as offered, the shift turns A → B: redrawn with B and yesterday kept; nothing starts until Start is pressed again. |
| M2: a failed second list read still shows "No count yet" | Every failed read of the list marks server figures unavailable (not only the first). Rows of the last successful read of the same person and shift are kept in the list, labelled with that read's time; the machine board counts only this tablet's own entries until a read succeeds. | `m2`: a count of 50 read once, the next read fails: the board shows "Server figures unavailable", not 50 or "Ran; confirm…", and the list names the last read time. Astra's case (empty board, second read fails via *Change station or machines* → *Start*): no "No count yet". |
| M3: Repair can report success from a worker that became redundant | After the final `qr-build` answer the registration is read again: the worker that answered must still be the active one (or, for a fresh install, the active, waiting or installing one) and not redundant. Otherwise: "The offline app changed while it was being checked". When `register()` or `update()` failed, a successful repair says separately that the server could not be asked for a newer version. | `m3`: a worker replaced during the final check is not reported as repaired; a failed update check is named in the success text; a normal repair says neither. |
| L1: the Close note disappears on the next redraw | The note stays on every redraw of that stint's shift screen and handover card until its Close is settled (by number, or the stint ends), a newer Close message replaces it, or the person presses *OK*. It is announced (`role="alert"`) only the first time it is drawn. The visit and stint checks are unchanged. | `l1`: the note survives a form opened and cancelled and a trip to the handover card, without `role="alert"` the second time; *OK* removes it for good. |

### The suite

- Synthetic walkthrough: **286 of 286** checks, 91 screenshots, axe on 15 screens with no serious or critical violation.
- `b14_recovery.js`: pass, including the seven R53 checks and the nine R54 checks (`h1Close`, `h1Other`, `h2Typing`, `h2Saving`, `h3`, `m1`, `m2`, `m3`, `l1`). Each R54 check fails alone on `42d1da6` and passes on R54 (`r54_before_after.txt`).
- Integration on SQL Server: 113 pass (`integration_tests.txt`). Unit: 528 pass (`unit_tests.txt`). Die tool: 2 pass.
- Bundle: `bundle.js --write`, then `--check`: 14 files, bundle `1359f556dc28f06b`.
- Hindi: 532 screen sentences and 91 server refusals, every one has Hindi (`i18n_check.txt`); `hindi_review.csv` regenerated (859 sentences). Six new sentences this round.
- Register export through the dashboard's *Upload sheets*: the figures match the register and the publish completes (`dashboard_upload.json`).
- Screenshots that changed on purpose: 50 (M2: after a failed re-read the board no longer shows the earlier figures as current, and the list names the time of the last read) and 52, 60, 61, 66, 72, 73, 76 (L1: the Close note stays, with an *OK* button). The other differences from R53 are clock times and the scroll position of the inventory in 70.
- No mutation run (the owner's standing instruction).

### Not changed, with reasons

- Corrections of refused tablet entries keep the stint of the entry they replace (as before); only new punch forms take the stint open when the form opens.
- A *Start my shift* confirmed after a failed calendar check still goes to the server, which checks the production day; the server cannot tell shift A from B on the same day, so the person's explicit second press is the confirmation Astra asked for.
- The R52 code-review Lows are still open: an unlisted 4xx answer shown as "no answer"; a storage failure reported as a download failure; QM directory names.

## R53 check (7 Dec 2026): Astra's R52 findings and the remaining UI/UX findings

The walkthrough files in this folder (`results.json`, `summary.txt`, `screenshots.md`, `screenshots/`, `register_export_expected.json`, `dashboard_upload.json`) and the unit, integration and Hindi logs now come from this round's final run. That run was at commit `4fe0ddf` plus this evidence. The R52 section below describes the round before.

The first full run of this round stopped at check 244. Four failures were in the tests: the *Details for IT* section was left closed (the capture's init script observed the document element before it existed), and two checks expected the old Discard wording. The fifth was a real defect, the handover redraw race now covered by `h2back`. All five are fixed; the run above is the rerun.

Astra reviewed PR #51 at `c50e0aa`. Their verdict: fit for the separate synthetic test instance and a supervised one-tablet diagnostic trial; dashboard store version 49 fit for the morning quality meeting; plant-server install, parallel run and live capture stay on hold. This round fixes their seven findings and the UI/UX findings that R52 left open. The dashboard is unchanged (store version 49).

### Astra's R52 findings

Each finding has a check in `tools/register/e2e/r53_regressions.js` (run by `b14_recovery.js`, real screens and IndexedDB, synthetic loopback answers). Every check was run alone against the B14 screens at `c50e0aa` and failed, then against R53 and passed (`r53_before_after.txt`).

| Finding | Fix | Check (fails on `c50e0aa`, passes now) |
|---|---|---|
| H1: the Start screen keeps a stale calendar after the shift boundary | *Start my shift* reads the calendar again first. If the day or shift turned and the person left the defaults, the screen is drawn again with the new day and shift chosen (machines kept) and a note asks them to press Start again; nothing is started. A day or shift chosen on purpose is kept. | `h1`: shift A → B while open; no start sent, B chosen, then started as B. Deliberate C stays C. |
| H2: a delayed Close answer replaces the form being typed in | A Close's answer redraws only the handover card or the shift screen, and only while it is on screen; a form is never replaced. The note waits for the shift screen. A handover drawing also gives way when the person presses Back meanwhile (found by the walkthrough this round). | `h2`: value typed stays, note shown after Cancel. `h2back`: Back during the redraw keeps the shift screen. |
| M1: a confirmed Close can return the operator to an ended shift | The closed stint is retired on the tablet at once, also in the kept context. If the next read fails, *Handover complete* is shown with *Try again*, never the old shift. | `m1`: no punch buttons, *Try again* opens Start. |
| M2: Repair reports success for an incomplete or unrelated bundle | Success only when the worker answers `qr-build` with its build and version, every file checked and none missing, and is still live. Otherwise the missing files are named, or the result is "could not be confirmed". | `m2`: missing file named; no build, other version and redundant worker unconfirmed; complete bundle reported. |
| M3: the cannot-store alert stays after storage recovers | The queue is tried again every 5 s while the alert shows; `setBlocked` always reports an opened queue. | `m3`: first opens fail, then succeed; the alert goes. |
| M4: a failed server read shows as "No count yet" and 0 rejects | Board and list say *Server figures unavailable*; tablet-only figures are marked "(tablet only)". | `m4`: no "No count yet", the unavailable notes shown. |
| L1: the settled-Close note should name the shop as the Close recorded it | `closeShop(mark)` | walkthrough R52 UI/UX check (screenshot 76) |

### UI/UX findings F03–F05, F08, F09, F11–F34

| Finding | Change |
|---|---|
| F03 | The held-upgrade banner is a numbered list of steps with a primary *Try again*; the same steps are in *About this tablet*. New screenshot 77a. |
| F04 | See M4. |
| F05 | The unrecorded-cancel save error says first that the values are still here, then what to press. |
| F08 | *Repair the offline app* is the primary button when the offline app needs it; the header's *This tablet* button carries a mark. |
| F09 | While a Close has no answer, *Close my shift* for the same Close reads "send the same Close again"; otherwise a hint explains what the press does. (Not disabled: the B14 cross-shop flow depends on it.) |
| F11 | Refused entries are counted separately, in red; offline with nothing waiting says so. |
| F12 | The offline note and the red list-error banner are no longer shown together. |
| F13, F28 | *Send now* and *Check now* are off while offline and say the entries go when the network returns. |
| F14 | An old screen says one thing: write the values on the paper slip and reload. |
| F15 | The start-up guard screens: a plain heading, a primary *Reload* button, the IT detail as a hint. |
| F16 | The cutover inventory is a list of cards; full numbers kept for the checklist. |
| F17 | Tables wider than their card get "Swipe the table sideways to see every column." |
| F18 | Capture browser runs in `en_IN`: native dates are day/month/year. |
| F19 | The company wordmark is hidden in the captures. |
| F20 | One explanation above the held entries; each card has a short line. |
| F21 | Shift tiles three across on phones; "now" on the current shift; dates without the stray comma. |
| F22 | The defect list no longer scrolls inside a box. |
| F23 | Form errors share one alert style. |
| F24 | Movement and leak-test labels made consistent ("Send back", "Leak test · wheel N · Fail"). The sign-in "this device" wording and the capitalised *Close* (a numbered record) are kept. |
| F25, F26 | Handover card: tiles not repeated as bullets, "Shop-shift" chip, renamed tile, and the machine table says it counts approved entries only. |
| F27 | Entry and Close numbers shown as their last 8 characters, with *Show the whole number*. |
| F29 | *About this tablet*: operator rows first; versions, database and bundle under *Details for IT*; offline is an amber *Note*. |
| F30 | Header shows *Online*/*Offline*, compact on phones. |
| F31 | Entry status chips sit in one place. |
| F32 | "CR (casting rejection)". The thin Hindi font is the capture machine's font, not the app. |
| F33 | A refused discard leaves a note on the shift screen, not only a toast. |
| F34 | Morning and Period: full rate names, chips for count missing and no production, chips in the WIP boundary cells. |

Not changed: tabs of older builds that are already open cannot be changed (F14); tab counts appear once the lists have loaded (F24); the `http` artefact in F29 belongs to the capture set-up.

### Basic suite

| Check | Result |
|---|---|
| Bundle | `bundle.js --write`, then `--check`: 14 files, bundle `f78982b2ae23fcc8` |
| Unit | 528 passed |
| Integration on SQL Server (local container) | 113 passed |
| Die tool | 2 passed |
| Hindi | 527 screen sentences and 91 server refusals, all with Hindi; `hindi_review.csv` regenerated (853 sentences) |
| Recovery (`b14_recovery.js`) | passed, now including the seven R53 checks (`r53_regressions.js`) |
| Synthetic walkthrough | 286 of 286 checks; 91 screenshots (77a new); axe on 15 screens, no serious or critical violation |
| Register export through dashboard *Upload sheets* | figures match; publish completes; no page errors |
| Mutation | not run (owner's instruction) |

Still open after R53: the three R52 code-review Lows (an unlisted 4xx answer shown as "no answer"; a storage failure reported as a download failure; QM directory names) and dashboard QA items 3, 5–9 and 11–13 (the dashboard is unchanged this round). The release-signed Android trial, the screen-reader pass and the first plant reconciliation remain outstanding.

## R52 check (7 Dec 2026): three Fable reviews, fixes and the basic suite

The evidence files of R52 were replaced by R53's run (above). R52's final run was at commit `8f76291`. The sections further down describe earlier commits.

Three independent Fable reviews ran from written briefs: the B14 code diff, the register screens (90 fresh screenshots at phone, tablet portrait and landscape and desktop sizes, in English and Hindi) and dashboard v39. Each finding was checked in the code before anything was changed.

| Change | Where | Test |
|---|---|---|
| A shift start is checked against the plant's production day, not the UTC date. Before this, a valid production day near the day boundary could be refused (the walkthrough stopped at its 9th shift start). | `RegisterService.StartShiftAsync` | `RegisterStartDayTests`: 7 cases around midnight and the day boundary |
| The start screen says plainly when the tablet cannot store entries. The alert goes once storage opens. | `b14/register.js` | not covered by an automated check |
| *Repair the offline app* installs a newer bundle from the server and reports its version. On a tablet whose first install failed, it counts the worker that finished installing during the press as a fresh install, so the bundle is not downloaded twice. | `repairOffline()` | `b14_recovery.js`: empty file named, newer bundle installed. Walkthrough T27g d: 14 downloads, at most 1 at a time. |
| The CNC Save check follows the owner's shop-scoped handover (`83df15b`). The GDC Close keeps its mark and the CNC Save goes through. | walkthrough | walkthrough |
| UI/UX F01: the outcome of a Close press now stays on the handover card beside the button, not only in a 5-second toast. | `closeSay()`, handover card `#closeNote` | walkthrough (screenshot 76) |
| UI/UX F02: the settled earlier Close names its shop, and the open shift names its station. | `afterClose`, case `earlier` | new walkthrough check |
| UI/UX F06 and F07: *Offline app incomplete* says to press Repair. A tablet with no offline copy is told so; it no longer reads "keeps the version it had". | *About this tablet*, install-failed notice | walkthrough (screenshots 78 and 80) |
| UI/UX F10: an operator sees "Returned by the Quality Manager", not "user 4". | entry list | walkthrough (screenshot 07) |
| Dashboard: WIP partial cells, tab focus and file hover pass contrast in both themes; calendar day buttons read their label once. Published as store version 49. | `docs/evidence/dashboard-v39` | full dashboard suite; read-back equal to the manifest |

| Basic suite | Result |
|---|---|
| Bundle | `bundle.js --write`, then `--check`: 14 files, bundle `979ef4b674dcca32` |
| Unit | 528 passed |
| Integration on SQL Server (local container) | 113 passed |
| Die tool | 2 passed |
| Hindi | 494 screen sentences and 91 server refusals; `hindi_review.csv` regenerated (794 sentences) |
| Recovery (`b14_recovery.js`) | passed, including Repair to a newer bundle and shop-scoped handovers |
| Synthetic walkthrough | 285 of 285 checks; 90 screenshots; axe on 15 screens, no serious or critical violation |
| Register export through dashboard *Upload sheets* | figures match; publish completes; no page errors |
| Dashboard v39 suite | contrast, design, die G1–G49, load, labels, leak, stray-DOM, overview, mobile, three upload suites, 41 die-import, 38 WIP-import, 9 publish-plan and 18 builder cases: all passed |
| Mutation | not run (owner's instruction) |

The reviews' other findings are not fixed in this round:
- Code review: an unlisted 4xx answer is shown as "no answer"; a storage failure is reported as a download failure; QM directory names.
- Register UI/UX: F03–F05, F08, F09, F11–F34. These include pending-Close screens that still offer *Close my shift*, tables clipped on phones, raw entry numbers, and dates shown month-first in the capture browser.
- Dashboard QA: items 3, 5–9 and 11–13.

They are listed for the next round. The release-signed Android trial, the screen-reader pass and the first plant reconciliation remain outstanding.

## Scoped staff directory and one-wheel acceptance rehearsal

All checks here used synthetic people and wheel data. The unit suite passed 521/521, including the four context-role checks and five real DPR writer cases. The integration suite compiled and discovered 113 cases, including the shop-directory and shift-cover endpoint check. All 113 skipped without an isolated SQL Server. The disposable SQL runner preflight identified Docker as unavailable in this environment.

Chromium passed the existing booking and recovery suites and the new shop-reviewer cover picker with and without a listed alternate. All 14 tablet files matched bundle `60d20b6bcd303f87`. The Hindi check covered 488 screen sentences and 91 server refusals.

The [W-201 acceptance case](../../register/WORKED_WHEEL.md) starts with a PT observation, two welding operations and an FI disposition. Five generated DPR workbooks passed independent v39 browser checks on daily quantities, the displayed Overall rate, the defect stage and the two welding operations. Every workbook wrote all six tables to the mock store. The accepted branch showed 0.00% and all four scrap stage/date combinations showed 0.50%. These examples are isolated from plant data and do not select a booking policy.

The signed Android tablet run, screen-reader pass, two-tablet cutover and first plant reconciliation remain outstanding. The [trial record](../../register/TABLET_TRIAL.md#diagnostic-trial-record-for-the-shift-supervisor) is ready for the witnesses.

## Synthetic defect-booking rehearsal

The [standalone rehearsal](../../../tools/register/booking-preview/index.html) is a local design exercise with a simulated queue and role switcher. It sits outside the release bundle. The inputs used for the six layouts are column headings and arithmetic. Every example entry and comparison figure is synthetic.

`tools/register/e2e/booking_preview.js` exercised all six reports, the warm-up and setting exclusions, a zero rate basis, a leak booked to the previous month, a repeated FI observation, an offline resend under one number, rework OK and NG, returns, amendments and reversals. It checked the management view, workshop examples, page overflow at 360, 800 and 1280 pixels, and zero HTTP requests. The Chromium suite passed. The existing B14 recovery suite, bundle verification (14 files) and Hindi coverage (486 screen sentences and 91 refusals) also passed.

The role-screen redesign was also checked in Chromium at 360, 800 and 1280 pixels. Across the four roles and Plant decisions (15 combinations), axe-core 4.10.3 reported zero WCAG 2.0/2.1 A/AA violations. The measured buttons, form controls, disclosure summaries, disposition labels and comparison link met 48 px in height, and each page fit its viewport. The synthetic walkthrough checked the stage-chart drill-down, late-leak posting month, OK/NG selection, comparison totals and existing booking actions. These checks are browser simulations. The release-signed Android trial remains pending.

The heading contrast regression placed each of the five views on a dark host background at 360, 800 and 1280 pixels in light and dark modes. The measured title and subtitle contrasts were 14.21:1 and 8.92:1 in light mode, and 14.54:1 and 12.17:1 in dark mode. All 30 combinations passed.

## Dashboard-blue rehearsal and branch check

The rehearsal header uses the v39 morning dashboard gradient. Its buttons use the Quality dashboard primary blue. The Maker workflow now validates the wheel reference in Chromium and keeps the current draft and keyboard focus while the operator toggles the mock network, retries delivery or simulates a lost answer. On the preceding revision, `W 201` passed validation and toggling the network erased a typed wheel number.

| Synthetic check | Result |
|---|---|
| Booking workflow and layout | Passed, including six sheet layouts, role transitions, correction, reversal, and both Maker regressions |
| Accessibility | Axe 4.10.3 returned zero WCAG 2.0/2.1 A/AA violations in five views at 360, 800 and 1280 pixels in light and dark. All heading and subtitle contrast checks exceeded or met 7:1. |
| API, data, core, mobile-core and unit test projects | Compiled. Unit suite 512/512. The clean unit-project build emitted 136 compiler and analyzer warnings. |
| Register | Standalone Chromium recovery passed. All 14 bundle files verified. Hindi coverage passed for 486 screen sentences and 91 refusals. The review CSV matched its generator. |
| Dashboard and import tools | The v39 build matched the committed output byte for byte. All 18 builder cases, 9 publication-plan checks, 41 die-import cases, 38 WIP-import cases, and 2 die-master tests passed. |
| SQL integration and device | The integration project built. All 112 SQL tests skipped because the isolated environment had no test SQL Server. The full database-backed walkthrough and release-signed Android trial were not run here. |

### Shop handover follow-up

The server hands over one operator's attendance in one shop, production date and shift. The tablet now records the shop on each new punch and uses that scope in the displayed count, the final count when Close is pressed, and the check when a second tab saves. Older punches use the station's shop when available. An older punch with an unknown shop keeps handover blocked for its date and shift.

The Chromium regression in `tools/register/e2e/shop_handover.js` runs through the register form and handover screen in both directions. A synthetic operator saves a WIP count of seven while submission is unavailable. Handover in the punch's shop reports one waiting entry and disables Close. The other shop reports zero, sends one Close for its own attendance and leaves the original punch on the tablet under its original number. IndexedDB checks cover a known and an unknown legacy station and a second save while a Close is pending.

| Check on the follow-up | Result |
|---|---|
| API and test projects | Built. All 512 unit tests and both die-master tests passed. The clean unit-project build reported 136 warnings. |
| Register and booking workflow | Recovery, upgrade and the new handover regression passed. All 14 register bundle hashes matched. Hindi coverage and the generated review CSV passed. The six report layouts, return, amendment, reversal, offline retry and read-only management view passed in the booking rehearsal. Its accessibility audit passed all 30 combinations of role view, width and theme. |
| Quality web dashboard | Chromium verified shop QM, plant QM, Management and administrator navigation, report-service outage feedback and sign-out with synthetic responses. |
| Morning dashboard | The v39 rebuild matched the committed files. Overview O1–O40, Upload U1–U29, asset loading L1–L17, die review G1–G49, WIP K1–K13 and all ten mobile profiles passed. Contrast checks recorded zero failures in 14,668 measurements and in a second 7,250 measurements with the die and stock cards populated. |
| Register DPR export through Upload sheets | A new workbook generated by the register's .NET export matched the independent expected figures for both synthetic dates. The dashboard accepted the workbook and wrote all six datasets to the mock store. |
| Import and publication tools | 41 die-import cases, 38 WIP-import cases, 18 builder cases and nine publication-plan cases passed. |
| Coverage limits | All 112 integration tests were skipped because no isolated SQL Server was configured. The SQL-backed register and analysis walkthroughs and release-signed Android checks remain pending. |

## B14 review follow-up

The original walkthrough, screenshots and SQL logs below describe commit `6844791`. The follow-up was checked separately with synthetic data.

| Check | Follow-up result |
|---|---|
| .NET unit suite | 512 passed |
| Browser and package regressions (`tools/register/e2e/b14_recovery.js`) | Chromium passed the three-window upgrade, offline recovery after a damaged screen, canonical home-page fallback, proxy MIME handling and worker-only update failure. The verifier also detected an altered worker, a changed asset and a missing file in a staged copy. |
| Published API files | All 14 checked in the locally built Release output. Bundle ID `c43f1f6716c868d1`. |
| Close | Focused client checks retained the same Close number on 204 for both server outcomes. The compiled service with an in-memory store made zero writes for missing, older or future app versions from both reviewer roles, and one write per accepted current-version case. |
| Die tool and Hindi | Both synthetic die tests passed. Hindi coverage passed for 485 screen sentences and 91 server refusals. |
| Database-backed checks | Original follow-up run compiled the integration project. The subsequent independent rerun is recorded below. |

**Independent verification reported by the reviewer on 5 December 2026, at `b085cdc`.** SQL Server integration 112/112, unit 512, die tool 2, seeded walkthrough 284/284 with 90 screenshots, Chromium recovery/upgrade passed. All 14 bundle files matched `c43f1f6716c868d1`. Hindi coverage was 485 screen sentences and 91 server refusals. The reviewer reported clean password and plant-name scans on changed files. This is the reviewer's run summary. The retained JSON, logs and screenshots for the earlier 281-check run belong to `6844791`.

**Subsequent branch changes.** The Close mark keeps the original shop code and operator context supplies labels for assigned stations’ shops. The slow-open message distinguishes a local or queued upgrade from an explicit IndexedDB blocked event. The Hindi inventory reminder includes the instruction to keep the data. The synthetic unit suite passed 512/512 and the two die-tool tests passed. The integration project compiled. The standalone Chromium suite passed, including direct blockage, a queued upgrade and a slow single-window upgrade. All 14 files verified for bundle `ca638b1b3e21a2d1`. Hindi coverage passed for 486 screen sentences and 91 server refusals. A SQL Server instance was unavailable for a fresh integration and full walkthrough run of these changes.

The release-signed device trial and plant installation holds remain in effect.


Code under test: branch `claude/shopfloor-register-b14`.
- B14 is stacked on B13 at `8e1d13c` (PR #49).
- B13 is on B12 `64871df` (PR #48), B12 on B11 `64c9edc` (PR #47), B11 on B10 `e5be4bf` (PR #46), B10 on B9 `f9a4f53` (PR #45), B9 on B8 `3b72ba3` (PR #44), B8 on B7 `a48be88` (PR #43), and B7 on `main` at `810937f`.

All data here is synthetic:
- Every account, machine, model, die and figure comes from `tools/register/e2e/seed.js` or the tests' `SYN-*` names.
- The test API runs with `Register:SyntheticData=true` and `Register:Enabled=true`.
- No plant workbook or plant figure was used.
- The walkthrough's exported and edited workbooks are not kept in Git; the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Release check: the service worker holds the content hashes of the register's 14 files (`node tools/register/bundle.js --check`, run by `run.sh` before the walkthrough) | OK | — |
| Synthetic walkthrough through the real screens (Chromium, fresh test databases): B2 journeys, B3 trial cases and sheets, B4–B14 cases, the dashboard's one sign-in | 281 of 281 checks pass | `summary.txt`, `results.json` (each B9–B14 check's `detail` holds the tablet entry numbers, close numbers, stints, database versions, worker builds and server ids) |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | 90 (new in B14: 74–80) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 15 screens | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | read without error; every dashboard check agrees; daily figures match the register (Overall 7.00 %); publish to the mock store completes | `dashboard_upload.json`, `register_export_expected.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 112 pass (register 38) | `integration_tests.txt` |
| Unit suite | 512 pass | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage | every screen sentence (486) and server refusal (91) has Hindi; `hindi_review.csv` has 756 sentences | `i18n_check.txt` |
| Guard scans: SQL password, plant names (changed files and this folder) | none in text. The plant scanner reports one match inside the compressed bytes of `screenshots/19_operator_shift_hindi_phone.jpg`; B13's copy of the same screenshot gives the same match. The image was checked by eye: it shows only synthetic names (SYN-G1, SYN-G2, *Synthetic Operator GDC*) | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

The walkthrough was run until it passed; only the last run is kept. What the earlier runs found:
- **Code change: the operator's Close did not send `app`.** The server now refuses a new Close without the current version (M1), so the first run stopped at the first operator Close (`app_out_of_date`). The operator's Close now sends app 14, like the start and the QM's Close.
- **Code change: *This tablet* during a held upgrade (M3).** The panel said *Could not check waiting entries*, *Tablet database: Not reported by this browser* and *Could not read the held entries* while another window held the queue. Each row now says that another window holds the entries and not to clear the site's data (screenshot 77).
- **Code change: a failed install (H2).** *Opens without the network* gave the generic "open the register once online" hint. It now points to *Last offline update* and to *Repair the offline app* (screenshot 78).
- **Test-only change: screenshot timing.** The shop-change screenshot (76) was taken while the handover screen was being drawn again, so it still showed the settled Close's "no answer yet" card. The check already showed the mark was gone. The walkthrough now waits for the card to go, checks that it has gone, and then takes the screenshot.
- **Test-only change: messages in screenshots.** Screenshots 75 and 76 now keep the message they describe; the screenshot helper otherwise hides messages.

## Astra's B13 findings and where each is tested

| Finding | Test |
|---|---|
| H1 a Close retried for another shop erased the mark | **Walkthrough B14 H1 (T28h a), answer lost.** A two-shop operator (`op.two`, GDC and CNC) closes GDC shift C, and the answer is lost after the server stored it. Then they start at MC-LINE and press *Close my shift*. **No** Close is sent for CNC. One settle goes out, on the earlier Close's own number; the server says Closed (GDC). The screen says *An earlier Close on this tablet (…, shift C) was settled: it was done*; the mark and its card go, and the CNC stint stays open (screenshot 76). A second press sends a **new** close number with the CNC stint and app 14, and the CNC shift closes. **(T28h b), request lost.** The Close never reaches the server. At MC-LINE, *Close my shift* sends nothing and the mark stays (*no answer yet*). *Cancel the Close* cancels it on the server, and a new Close then closes the CNC shift |
| H2 an empty or wrong file was counted as saved | Unit of release: `bundle.js` writes the files' SHA-256 hashes into `sw.js`, and `--check` fails if they differ. **Walkthrough B14 H2 (T27g a–c), fresh tablet, real worker, the worker's own requests routed by the test:** <br>• `b14/outbox.js` answered `200` with an empty body; <br>• `b14/register.js` cut off; <br>• `b14/register.js` replaced by B13's file. <br>Each time the worker does **not** install and keeps nothing. The file and reason are recorded (`qr-status`), sent to the page as a message, and shown on *This tablet* (*Did not finish: version B14, file b14/register.js (it is not the file of this version)*; screenshot 78). **(T27g d)** *Repair the offline app* installs it: *The offline app is saved: version B14, 14 files checked*, and a saved entry is unchanged |
| M1 a wholly cached older app could Close | Integration `B14_M1_state_changes_need_the_current_app_and_settles_stay_open`. <br>• Shift start with app null, 13 or 15 is refused, and no stint is created. <br>• A new Close from those versions is refused; the stint stays open and the number stays unused. <br>• A settle (cancel) still answers Cancelled. <br>• A Close with app 14 succeeds; its repeat from app 13 gets the stored answer; a settle answers Closed. <br>**Walkthrough B14 M1 (T28j):** B13's page and scripts (from `8e1d13c`) are served as a wholly cached app. Its *Start shift* is refused `app_out_of_date` and no stint is created. Its *Close my shift* (no `app`) is refused `app_out_of_date`, and the screen says to reload; the stint stays open (screenshot 75) |
| M2 installs stalled behind a proxy with few HTTP/1.1 connections | Walkthrough B14 H2 (T27g d): every request the worker made during the repair was counted. Never more than one was in flight, and the worker then reports B14 with 14 of 14 files checked |
| M3 a blocked upgrade left *This tablet* waiting | Walkthrough B14 M3 (T27h). A tab holds the queue open at version 6 and does not let go. <br>• The B14 page shows the note after about 4.4 s: close the other windows, reopen and try again, and do not clear the browser's data for this site. <br>• *This tablet* opens in under a second, and its rows say the entries are not open yet (screenshot 77). <br>• When the holder closes, the note goes; the database is version 7 and the entry is held (`inheritedFrom: 6`) |
| M4 a save that met an unrecorded Close outcome said "server cannot be reached" | Walkthrough B14 M4 (T28i). With the tablet's Close record failing, a reject form's *Save* after the server cancelled the Close says *The server says your Close of this shift was cancelled… this entry was NOT saved. Your values are still here*, pointing to *Check the Close* (screenshot 74); nothing is stored. Once the tablet can write, it saves once. In the closed case the message says the Close was done; once the tablet can write, the server refuses the entry as handed over |
| L1 "Yes" for an incomplete bundle | Walkthrough B14 L1 (T27g f). One saved file is damaged in the worker's cache. *This tablet* then says *Offline app incomplete — 13 of 14 files saved · missing or damaged: b14/i18n.js* (screenshot 80). *Repair* makes it complete again (*14 of 14 files checked*), and the saved entry is unchanged. After the repair, an offline reload opens B14 from the checked bundle, and the panel says *Yes: version B14 is kept on this tablet, all 14 files checked* (screenshot 79) |

## Still open

- **Plant-server install:** on hold until two things are done:
  - the B14 cutover checklist has been rehearsed on the test instance on two tablets (T27d);
  - the device tests have passed on the release-signed tablet, including T27c and T27g with the plant proxy, and the offline reload.
- **Parallel run and live capture:** on hold (Astra). The plant's sheets stay in use.
- **Trial cases the walkthrough cannot reproduce:**
  - **Proxy behaviour (T27g):** the walkthrough routes the worker's requests itself. The plant proxy's own behaviour (a cut-off HTTP/1.1 download, a stale cached copy) is checked in the trial by the IT person.
  - **Frozen tab (T27h):** the walkthrough holds the queue from a second page. A frozen Android tab is checked in the trial.
- **Unchanged items:** roster scope (B6); a possible false alarm for a space-grouped part number (B7); RCM welding in the dashboard (B3 M5 / question 13); a shop retirement without an effective date.
- **Not verified here (Chromium only):** these need the plant:
  - the release-signed Android tablet (T1–T30c and T27g–T28j of `TABLET_TRIAL.md`);
  - the Android screen reader;
  - the plant network;
  - a plant workbook;
  - the plant's Hindi review.
