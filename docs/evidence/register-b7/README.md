# Register stage B7: verification evidence (synthetic data only)

Code under test: branch `claude/shopfloor-register-b7` (base `main` at `810937f`). Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`, `Register:Enabled=true` on the test API, and the tests' `SYN-*` names). No plant workbook or plant figure was used. The walkthrough's exported and edited workbooks are not kept in Git; the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases): B2 journeys, B3 trial cases and sheets, B4–B7 cases, the dashboard's one sign-in | 191 of 191 checks pass | `summary.txt`, `results.json` |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | 57 (new in B7: 42–45) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 15 screens | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | read without error; every dashboard check agrees; daily figures match the register (Overall 7.00 %); publish to the mock store completes | `dashboard_upload.json`, `register_export_expected.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 104 pass (register 30) | `integration_tests.txt` |
| Unit suite | 506 pass (`RegisterSheetsTests` 31) | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage (the checker now also reads sentences kept in constants and the register switch's refusals) | every screen sentence (406) and server refusal (72) has Hindi | `i18n_check.txt` |
| Guard scans: SQL password, plant names (changed files) | none found | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

## Astra's B6 findings and where each is tested

| Finding | Test |
|---|---|
| H1 an uncertain send became discardable while its original POST could still commit (two ids, one entry) | integration `B7_H1_a_retired_entry_id_is_never_stored_and_a_stored_one_is_never_retired` (retire then submit → `409 id_retired`, nothing stored; submit then retire → the held entry is returned, not retired; 8 concurrent send/retire races, each ends with exactly one of the two). Walkthrough T18: first send 502 (held back), tablet clock +130 s, resend refused → the tablet settles the number (retired), shows "its number is closed" and offers *Discard* (screenshot 42); discard, enter again, then deliver the original request: `409 id_retired`, **one** entry stored |
| H2 a held refresh after a send stranded the outbox lock | walkthrough T17: tab A's POST succeeds, its list refresh is held; `navigator.locks.query()` shows no `qr.register.outbox` held; A signs out, the next person signs in, tab B's entry is sent at once (screenshot 43); the released refresh draws nothing on the next person's screen |
| H3 late response bodies | walkthrough T16: the handover answer's body held (`Response.text`) until after a sign-out and the next sign-in: (a) as a 401 it does not sign the next person out; (b) as a normal answer it is not drawn (screenshot 44); (c) the dashboard helper: a 401 body that arrives after the tab's session changed neither settles nor ends the newer session |
| H4 broadcasts ordered by clock; a pending login missed | walkthrough T19: (a) a login held while another tab signs out with `setItem` of the sign-out key throwing: not completed (screenshot 45); (b) a delayed broadcast of a sign-out the session already knew of, with the tablet clock 5 s back: the newer session stays; (c) a broadcast of an unknown sign-out ends it whatever its time |
| H5 three uncounted-quantity edits got an all-clear | unit `B7_H5_uncounted_quantities_withhold_the_monthly_all_clear` (Rej. Trends `A603` "Additional pieces from 5% sample" with `C603` 23; a shared-string "1 234" at `GDC Stage!BI5`; `U40` "Additional rejected wheels" with `U41` 23): each withholds agreement and names the cell |
| H6 a deactivated shift definition made a reopened day complete | integration `B7_H6_a_reopened_shift_stays_open_after_its_definition_is_deactivated` |
| H7 the package did not enforce a trial-only register | integration `B7_H7_M3_…`: off by default (`register_off`); with no list on a real-data server without cutover, everyone refused (`register_trial_unlisted`); with a list, a person not on it refused (`not_participant`) and listed people work |
| M1 retries kept a refused entry awaiting indefinitely | covered by H1 (settled at the first refusal after an unknown outcome); the B4 H6 and B5 H1 walkthrough cases (the look-up and the settle both down) still show *Awaiting server confirmation*, now with the entry number |
| M2 two fallback tabs both sent | walkthrough: two tabs without Web Locks told to send at the same moment (`online` in both): one POST in total, stored once. The B5 "page closed during the send" case also checks that a closed tab's claim is taken over at once (Web Locks tab lock) |
| M3 install sequences and readiness | integration `B7_H7_M3_…`: with the register on, revoking the API login's INSERT on `qa.RegisterRetiredIds` makes readiness 503 with `register: unavailable`; restoring it gives `ok`. `SecurityTests.Readiness_checks_every_database`: `register: off` by default. `DATABASE_RUNBOOK.md` updated (through 19, then 15 in all three databases) |
| M4 an empty final selection read "does not agree" | unit `B7_M4_an_empty_final_selection_has_no_figures_to_compare` |

## Still open

- Roster scope (Astra, B6 review): the reviewers' and Management's start-up context lists every register user's ID and display name in the plant. Acceptable for synthetic accounts; to be narrowed to the reader's shops (plus authors and deciders) before real staff accounts are used.
- B3 M5 / plant question 13: the morning dashboard's rework total still leaves out RCM welding.
- A shop retirement has no effective date.
- In a browser without Web Locks, the claim of a tab closed during its send is taken over only after two minutes.
- Not verified here: Chromium only. The release-signed Android tablet (T1–T19 of `TABLET_TRIAL.md`), the Android screen reader, the plant network, a plant workbook and the plant's Hindi review all need the plant.
