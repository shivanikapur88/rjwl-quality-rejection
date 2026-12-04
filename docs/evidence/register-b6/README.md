# Register stage B6: verification evidence (synthetic data only)

Code under test: commit `a6ac549` on `claude/shopfloor-register-b6`. Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`, and the tests' `SYN-*` names). No plant workbook or plant figure was used. The walkthrough's exported and edited workbooks are not kept in Git; the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases): B2 journeys, B3 trial cases and sheets, B4–B6 cases, the dashboard's one sign-in | 172 of 172 checks pass | `summary.txt`, `results.json` |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | 53 (new in B6: 38–41) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 15 screens | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | read without error; every dashboard check agrees; daily figures match the register (Overall 7.00 %); publish to the mock store completes | `dashboard_upload.json`, `register_export_expected.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 101 pass (register 27) | `integration_tests.txt` |
| Unit suite | 504 pass (`RegisterSheetsTests` 29) | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage | every screen sentence (410) and server refusal (62) has Hindi | `i18n_check.txt` |
| Guard scans: SQL password, plant names (changed files) | none found | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

## Astra's B5 findings and where each is tested

| Finding | Test |
|---|---|
| H1 a second tab retries while the first POST is on its way, is refused, finds nothing and offers a correction | walkthrough: tab A's POST held; tab B reloads and taps *Send now*: B makes **no** POST, offers no correction, shows *Awaiting server confirmation* (screenshot 38); once released, stored once. The same in a browser with Web Locks removed (the in-flight mark) |
| H2 a late context answer restores the previous operator; a login begun before another tab's sign-out is completed | walkthrough: op.gdc's context answer held, another tab signs out, op.mc signs in, the held answer arrives: the screen stays op.mc's with no GDC station. A login held while another tab signs out ends with "You were signed out on this device while signing in" (screenshot 39) |
| H3 storage failures at sign-out | walkthrough: `localStorage.setItem` of the sign-out key throws: this tab says it could not tell its other tabs (screenshot 40) and the other tab is still signed out (broadcast). IndexedDB `getAll` throws: Sign out asks "The tablet could not check its saved entries" (screenshot 41); *Sign out anyway* signs out; the sign-in screen says it could not check for waiting entries |
| H4 unreadable rework control / text figures | unit `B6_H4_unreadable_control_cells_and_text_figures_withhold_the_all_clear` (a rework control holding text "999", a formula with no saved value, or `#VALUE!`; a text "23" right of Rej. Qty; a "Rej. %" column's `#DIV/0!` stays calculated) |
| H5 figures outside the scan | unit `B6_H5_figures_just_outside_the_read_area_are_named` (stage sheet beyond the last column read, rework below the total row, Rej. Trends row 603) |
| H6 snapshot retry did not re-read names and shops | integration `B6_a_retry_rereads_names_…`: a model renamed between reads → `X-Register-Reads: 2` and the export carries the new name |
| H7 a reopened shift (Not worked, no entries) not open | integration `B6_…`: after the plant QM reopens it, the morning screen lists "GDC A: Reopened" and the reconciliation reports the day *Open in the register*; after Not worked again it is gone |
| H8 a retired shop loses its history | integration `B6_…`: with the machining shop deactivated the month's export is byte-identical and its days are kept |
| M1 a stale "Sign out anyway" signs out the next user | walkthrough: the question open in tab A when tab B signs out is closed unanswered; the next person signs in and stays signed in |
| M2 footer labels from the whole row, TOTAL before % | unit `B6_M2_footer_labels_are_read_from_their_label_cell` |
| M3 "1–31 May" for 1 and 31 May | unit `B6_M3_a_run_of_selected_dates_names_only_those_dates` ("2 selected dates reconciled (1 and 31 May)") |

Also: the shift screen's count and the outbox's send loop now treat an unreadable queue as unknown (no "Every entry has reached the server", no unhandled error); the walkthrough's *no script errors* checks cover the storage-failure tabs.

## Still open

- B3 M5 / plant question 13: the morning dashboard's rework total still leaves out RCM welding. The register names it beside the download.
- A shop retirement has no effective date: a shop retired mid-month is no longer expected to have shifts on any day of that month (its entered figures are kept).
- The reviewers' and Management's start-up context lists every register user's ID and display name in the plant (Astra's scope note; unchanged, see the README).
- Not verified here: Chromium only. The release-signed Android tablet (including T10–T15 of `TABLET_TRIAL.md`), the Android screen reader, the plant network, a plant workbook and the plant's Hindi review all need the plant.
