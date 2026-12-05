# Register stage B12: verification evidence (synthetic data only)

Code under test: branch `claude/shopfloor-register-b12` (stacked on B11 at `64c9edc`, PR #47; B11 on B10 `e5be4bf`, PR #46; B10 on B9 `f9a4f53`, PR #45; B9 on B8 `3b72ba3`, PR #44; B8 on B7 `a48be88`, PR #43; B7 on `main` at `810937f`). Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`, `Register:Enabled=true` on the test API, and the tests' `SYN-*` names). No plant workbook or plant figure was used. The walkthrough's exported and edited workbooks are not kept in Git; the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases): B2 journeys, B3 trial cases and sheets, B4–B12 cases, the dashboard's one sign-in | N_PASS of N_TOTAL checks pass | `summary.txt`, `results.json` (each B9–B12 check's `detail` holds the tablet entry numbers, close numbers, stints, database versions and server ids) |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | N_SHOTS (new in B12: 63–66) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 15 screens | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | DASH_RESULT | `dashboard_upload.json`, `register_export_expected.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 110 pass (register 36) | `integration_tests.txt` |
| Unit suite | 511 pass (`RegisterSheetsTests` 36) | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage | every screen sentence (449) and server refusal (88) has Hindi | `i18n_check.txt` |
| Guard scans: SQL password, plant names (changed files and this folder) | none found | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

The walkthrough was run until it passed; only the last run is kept. What the earlier runs found:
- The first run stopped at the B12 H2 case: the tab it used was still on the start screen after the B11 Close cases. The case now starts the shift first. No code change.
- The second run had two failures. (1) The B12 H2 case passed on the tablet side but made no look-up: an incomplete `201` keeps the entry awaiting without asking the server, so the look-up path was not reached. The case now answers the resend with a complete receipt naming another remark, which makes the tablet look the number up; that look-up leaves the remark out too. (2) An older check ("day 1 shift A in GDC is Closed") clicked the QM's *Close shift* before the handover view had drawn it; its screenshot showed every operator stint handed over and the button still there. The check now waits for the button. No code change.

## Astra's B11 findings and where each is tested

| Finding | Test |
|---|---|
| H1 a partly updated tablet (B11 screen, cached B10 `outbox.js`) sent two older copies | Walkthrough B12 H1 (T27c), **service worker on**: the B10 files (`e5be4bf`) are installed as the tablet's app (its worker caches them) and two unsent copies (9 and 11) are put in its queue (database version 4). The server then serves B12 but answers `outbox.js` with 503: the new worker cannot install and the old one supplies its saved B10 `outbox.js`. The B12 screen stops (*The register did not finish updating on this tablet*, naming `outbox.js`); the database stays at version 4, both entries unchanged, no POST (screenshot 63). With every file downloading, B12 opens the queue (version 5), holds both (`inheritedFrom: 4`), sends nothing, and *This tablet* lists both numbers in the cutover inventory without their remarks (screenshot 64). Also: an entry sent with `app: 11` is refused `app_out_of_date`, not stored |
| H2 a receipt and look-up omitting only the remark led to *Correct* and a second row | Walkthrough B12 H2 (T30c): the server stores a reject of 9 with a remark; the first `201` leaves the remark out, the resend's answer names another remark, and the look-up leaves it out. The entry stays *Awaiting server confirmation* under its own number, no *Correct* (screenshot 65); once the answers are whole, one row, same number, quantity 9 |
| H3 a Close answered `200 {}` cleared the mark; a settle naming another number cleared it | Walkthrough B12 H3 (T28e): the Close is answered `200 {}` (it never reaches the server, the stint stays open): the tablet says the server answered without confirming, keeps the mark; a save in another tab is refused as waiting for that Close (not *handed over*), values kept. *Check the Close* answered `Cancelled` for **another** close number: nothing settled, mark kept (screenshot 66), the save still refused. *Cancel the Close* (real server) settles it; the form saves once. Integration `B12_…`: the Close's answer carries `close` (number, stint, Closed, shop, shift), also on a repeat; a Close without a number answers `close: null` |
| H4 a delayed Close of the first stint handed over a later ended stint | Integration `B12_…`: s1 at GDC-CAST, a move to GDC-HT (s2), then shift B (s2 ends). The delayed Close naming s1 hands over s1 only; s2 stays ended and not handed over; the shift-B stint is untouched |
| H5 "Total Dispatch Nos." or "Additional casting rejects" over a counted column got all-clear | Unit `B12_H5_a_counted_column_under_another_measure_is_named`: R40 = "Total Dispatch Nos.", "Additional casting rejects", "Rejection % of production" or empty: R41 (4) is named each time; "Warm-up" merged over Q40:R40 is named with the merge; "Dispatch" over B40 is named (*does not name its measure (GDC production)*). Controls: "GDC Prod.", "WARM UP", "Setting Qty", "MR (Nos.)", the export's own headings and the O40:P40 dispatch merge all agree. `B10_H5_…` now expects P41 **and** R41 under "Total Dispatch Nos." merged over P40:R40 |
| M1 a B10 correction with two unlabelled links made a replay throw | Integration `B12_…`: a correction linked to original and attempt, then both roles set to NULL (as B10 stored them): the replay naming both is answered (either order); one naming only the original, or none, is `409 submission_id_reused`; one row; no exception |
| M2 the inventory asked for details the panel did not give | Walkthrough B12 H1 (screenshot 64): *Held entries: cutover inventory* lists every held number with person id, action, station, day, shift, machine/model/die ids, quantity and source database version, without signing in to send and without remarks. `TABLET_TRIAL.md`: cutover checklist rewritten (register switched off while the app is staged and verified; one decision per number), T27d rehearses it |
| L1 a Close repeat naming another shift answered success | Integration `B12_…`: the Close number and stint of a done Close, repeated with shift B: `409 close_id_reused`; nothing changes |

## Still open

- The plant-server install stays on hold (Astra, B9–B11) until the B12 cutover checklist has been rehearsed on the test instance (T27d) and the device tests have passed on the release-signed tablet (including T27c with its service worker).
- The parallel run stays on hold until the duplicate-punch and handover findings are closed and the first supervised reconciliation has flagged ambiguous counted columns (a percentage heading and a dispatch heading). The plant's sheets stay in use.
- The heading patterns for counted columns (`CountedHead`) are the export's wording and plain variants; a plant workbook with other wording fails the check until its wording is reviewed and added. Expect this at the first supervised reconciliation.
- An entry whose outcome is uncertain holds the send loop (unchanged). A Close whose mark stays blocks saves of that person until it is checked or cancelled with the server.
- Roster scope (B6), a possible false alarm for a space-grouped part number (B7), RCM welding in the dashboard (B3 M5 / question 13), a shop retirement without an effective date: unchanged.
- Not verified here: Chromium only. The release-signed Android tablet (T1–T30c of `TABLET_TRIAL.md`), the Android screen reader, the plant network, a plant workbook and the plant's Hindi review all need the plant.
