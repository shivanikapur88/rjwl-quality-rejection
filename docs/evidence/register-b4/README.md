# Register stage B4: verification evidence (synthetic data only)

Code under test: commit `6fbfa42` on `claude/shopfloor-register-b4`. Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`, and the unit tests' `SYN-*` names). No plant workbook or plant figure was used. The exported and edited workbooks of the walkthrough are not kept in Git; the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases): B2 journeys, B3 trial cases and sheets, B4 cases and the dashboard's one sign-in | 138 of 138 checks pass | `summary.txt`, `results.json` |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | 44 (new in B4: 29–32) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 15 screens, the dashboard with the register tabs included | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export (now with Rej. Trends column T, rejects left out of the rate) through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | read without error; every dashboard check agrees; daily figures match the register (Overall 7.00 %); publish to the mock store completes | `dashboard_upload.json`, `register_export_expected.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 100 pass (register 26) | `integration_tests.txt` |
| Unit suite | 495 pass (`RegisterSheetsTests` 20) | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage | every screen sentence (391) and server refusal (62) has Hindi | `i18n_check.txt` |
| Guard scans: SQL password, plant names | none found | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

## Astra's B3 findings and where each is tested

| Finding | Test |
|---|---|
| H1 wrong or unreadable sheet control gets an all-clear | unit `B4_H1_*` (4): Rej. Qty ≠ defects (the AE5 5 → 91 case), formula with no saved value, misdated row, quantities with no model, blank CR, merged and duplicate cells, wrong rework total; integration: a changed AE cell on the model row is a failed check |
| H2 missing dates leave the sign-off | unit `B4_H2_*` (3); integration: 30 dates with coverage; walkthrough: "Interim result" and "Every date of the month" (screenshot 26) |
| H3 shared strings | unit `B4_H3_shared_strings_in_compact_XML_read_the_same_as_inline_strings` |
| H4 rate basis | unit `B4_H4_*`; dashboard upload with column T |
| H5 plant-wide figures for a shop QM | integration (roles, `Scope = Plant` in SQL); walkthrough: the shop QM has no Sheets tab |
| H6 uncertain save becomes a duplicate | walkthrough: no answer → refused resend with the look-up down → "Awaiting server confirmation"; stored once afterwards (screenshot 29) |
| H7 export finishes under the next login | walkthrough: download held, sign-out, next person signs in: no file, no message |
| H8 export omits model detail | unit `B4_H8_*`; `export_incomplete` refusal |
| H9 figures and states from different moments | integration: a hook changes the register between reads (reads = 2, the re-read figure is exported; a second export is byte-identical with reads = 1); publish refused without the checked fingerprint (`register_changed`) |
| M1 colliding names | unit `B4_M1_*` |
| M2 month not bound | integration: `month_invalid`, `month_mismatch` |
| M3 backdated machine move | integration `B4_M3_*` |
| M4 start of a final shift | integration (`shift_final`); walkthrough: a late start in a closed shift is refused at the start screen |
| M5 rework gaps | unit `B4_M5_*` (RCM welding named), unit `B4_H8_*` (rework with no cause refused) |
| M6 unreadable queue shown as empty | walkthrough: "Could not check waiting entries" |
| M7 long file name | walkthrough: 170-character name on a phone, no sideways scroll (screenshot 30) |

## The register in the Quality web dashboard (screenshots 31–32)

A supervisor signs in to the dashboard and sees *To review*, *Handover & close*, *Morning* and *Period* under **Shop-floor register** (not *Sheets*). *Morning* opens the register signed in, on Morning, with **Back to dashboard**. Signing out of the dashboard signs out of the register; a supervisor's sign-in at the register is the dashboard's too; signing out of the register signs out of the dashboard.

## What is not verified here

Chromium only. The release-signed Android tablet, the Android screen reader, the plant network, a plant workbook and the plant's Hindi review all need the plant.
