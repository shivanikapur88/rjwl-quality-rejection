# Register stage B5: verification evidence (synthetic data only)

Code under test: commit `1944da6` on `claude/shopfloor-register-b5`. Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`, and the unit tests' `SYN-*` names). No plant workbook or plant figure was used. The exported and edited workbooks of the walkthrough are not kept in Git; the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases): B2 journeys, B3 trial cases and sheets, B4 and B5 cases, the dashboard's one sign-in | 155 of 155 checks pass | `summary.txt`, `results.json` |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | 49 (new in B5: 33–37) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 15 screens, the dashboard with the register tabs included | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | read without error; every dashboard check agrees; daily figures match the register (Overall 7.00 %); publish to the mock store completes | `dashboard_upload.json`, `register_export_expected.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 100 pass (register 26) | `integration_tests.txt` |
| Unit suite | 500 pass (`RegisterSheetsTests` 25) | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage | every screen sentence (397) and server refusal (62) has Hindi | `i18n_check.txt` |
| Guard scans: SQL password, plant names | none found | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

## Astra's B4 findings and where each is tested

| Finding | Test |
|---|---|
| H1 a send cut off becomes a duplicate | walkthrough: the page closed during the POST after the server stored the entry, resend refused, look-up and list down → "Awaiting server confirmation", no correction offered, stored once when the look-up returns (screenshot 33); the same after a 502 |
| H2 sign-out does not reach other tabs | walkthrough: a register tab opened from the dashboard is signed out when the dashboard signs out (screenshot 34); a second dashboard tab is signed out when the register signs out; Back shows no screen of the earlier session |
| H3 the dashboard's worker deletes the register's cache | walkthrough: both service workers installed, the register's cache kept, the register opens with no network |
| H4 unaccounted quantities | unit `B5_H4_every_rework_column_is_accounted_for`, `B5_H4_stage_rows_below_the_blocks_and_columns_right_of_Rej_Qty_are_accounted_for`, `B5_H4_M3_Rej_Trends_footers_and_numeric_dates_are_checked` |
| H5 a month before cutover called complete | unit `B5_H5_a_month_starting_before_cutover_reconciles_its_covered_period_and_is_never_complete` |
| H6 publish without the checked fingerprint | walkthrough: Check and Publish through the dashboard's buttons (screenshot 36); a month amended between check and publish is refused (screenshot 37) |
| H7 stamp inputs missing | integration `B4_reconciliation_*`: a shift-name edit and a machine audit insert between reads → `X-Register-Reads: 2` |
| M1 the administrator reconciles | integration: `not_reconciler` for the administrator |
| M2 merges outside counted cells | unit `B5_M2_only_merges_over_counted_cells_are_controls` |
| M3 numeric non-date in a date cell | unit `B5_H4_M3_*` |
| M4 station move outside the transaction | integration `B4_M3_*`: direct PUT → 409 `out_of_sequence`; `SetStationMachinesAsync` throws `StationMapSequenceException`; history and station unchanged |
| M5 tab strip overflow on a tablet | walkthrough: no sideways scroll at 800×1280 and 1280×800 (screenshot 35) |

Also fixed: the "nullnull" text under the download note, and a long "Reading <file>…" line that did not wrap.

## Still open

- B3 M5 / plant question 13: the morning dashboard's rework total still leaves out RCM welding. The register names it beside the download.
- Not verified here: Chromium only. The release-signed Android tablet (including T10–T12 of `TABLET_TRIAL.md`), the Android screen reader, the plant network, a plant workbook and the plant's Hindi review all need the plant.
