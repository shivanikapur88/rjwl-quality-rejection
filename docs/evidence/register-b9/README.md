# Register stage B9: verification evidence (synthetic data only)

Code under test: branch `claude/shopfloor-register-b9` (stacked on B8 at `3b72ba3`, PR #44; B8 on B7 `a48be88`, PR #43; B7 on `main` at `810937f`). Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`, `Register:Enabled=true` on the test API, and the tests' `SYN-*` names). No plant workbook or plant figure was used. The walkthrough's exported and edited workbooks are not kept in Git; the walkthrough recreates them.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases): B2 journeys, B3 trial cases and sheets, B4–B9 cases, the dashboard's one sign-in | 214 of 214 checks pass | `summary.txt`, `results.json` (each check's `detail` holds the tablet entry numbers and server ids) |
| Screenshots: phone, Android tablet portrait and landscape, desktop; English and Hindi | 65 (new in B9: 49–53) | `screenshots.md` |
| Accessibility (axe-core, WCAG 2.1 A and AA) on 15 screens | no serious or critical violation | `results.json` (`axe`) |
| The register's DPR export through the morning dashboard's own *Upload sheets* (dashboard v39 synthetic build; claude.ai store mocked in the browser, nothing published) | read without error; every dashboard check agrees; daily figures match the register (Overall 7.00 %); publish to the mock store completes | `dashboard_upload.json`, `register_export_expected.json` |
| Integration suite on SQL Server (real API, low-privilege login) | 107 pass (register 33) | `integration_tests.txt` |
| Unit suite | 508 pass (`RegisterSheetsTests` 33) | `unit_tests.txt` |
| Die master tool (`tools/tests`) | 2 pass | — |
| Hindi coverage | every screen sentence (416) and server refusal (77) has Hindi | `i18n_check.txt` |
| Guard scans: SQL password, plant names (changed files and this folder) | none found | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

The walkthrough was run three times; only the third run is kept. The register's code was the same in all three; the walkthrough itself was corrected twice:
- Run 1 stopped after T24 (139 of 140): the check that the second tab had sent everything read that tab's list, which had not been drawn again after the **other** tab sent the entry. The entry was stored once. The check now reloads that tab first.
- Run 2 gave 212 of 214. (a) T26: only the second tab's sends were held, so the handover screen, which also tries to send the tablet's entries when it is drawn again, sent the entry itself and showed nothing waiting (no close was sent; the warning toast appeared). The sends are now held on the whole tablet, so the screen is checked while the entry waits (screenshot 52). (b) The B4 M6 check made `Outbox.forOwner` fail, but the B9 panel reads through `Outbox.counts`; the check now makes every queue read fail, and the panel still says *Could not check waiting entries*.

## Astra's B8 findings and where each is tested

| Finding | Test |
|---|---|
| H1 a B7/B8 correction form could store a second correction | integration `B9_H1_a_retired_id_has_one_correction_and_an_older_app_is_refused`: an entry without `app`, or with `app` 8, is `409 app_out_of_date`; a correction of a retired number is linked (`ReplacedBy` set), repeating the same correction is accepted, a second correction under another number is `already_corrected`; a correction of a number never retired is `replaces_not_retired`; another operator's is `submission_id_reused`; a correction naming itself is `replaces_invalid`; six concurrent corrections of one number store exactly one; marker `19c_register_replacements`. Walkthrough T23: a tab running the B8 files (from commit `3b72ba3`) saves an entry (refused `app_out_of_date`, kept), then opens the correction of a retired entry; the B9 app opens in another tab, sends the B8 entry once and corrects the retired entry; the B8 tab's Save shows *Not saved* (screenshot 49); one correction stored, under a new number |
| H2 a stale Discard removed a newer offline correction; *Send again* wrote the old copy | walkthrough T24: *Discard this entry?* left open in tab 1; offline, tab 2 corrects the quantity 9 → 11; tab 1 confirms: nothing removed, *not discarded* (screenshot 50); back online the correction is stored once with 11; `Outbox.requeue` with a stale revision returns false |
| H3 handover reported nothing waiting while another tab saved | walkthrough T26: handover screen open with nothing waiting; the second tab saves an entry (sends held on the tablet); *Close my shift*: no close request, toast and note *1 entry of this shift is still on this tablet*, Close off (screenshot 52); the entry is then sent once. The other order: `Outbox.beginClose` in tab 1, a save of the shift in tab 2 is refused (*being closed in another tab*) with its values kept; after `endClose` it saves and is stored once |
| H4 A's held Save erased B's open form | walkthrough T25: A's `Outbox.save` completion held; A signed out in another tab; B signs in, opens a form, types 17; release: B's form and 17 stay, B's name shown (screenshot 51); A's entry is on the tablet as A's and is stored once when A signs in |
| H5 T heading with another measure | unit `B9_H5_M2_M5_…`: "Rejects left out of the rate + additional casting rejects" with 23 at `T41` withholds agreement and names the cell |
| M1 `uncertain`-only discard; `200 {}` retire answer | walkthrough B9 M1: retire answered `200 {}`: no form, toast *could not confirm*, the entry unchanged (no replacement number); an entry marked only `uncertain` is settled by the server (retire called) before it is discarded |
| M2 "Total rejection %" stage footer threw | unit `B9_H5_M2_M5_…`: "Total rejection %" at `GDC Stage!A1300` with 0.05 at `D1300`: read without error, no figure counted |
| M3 panel showed A's counts over B | walkthrough B9 M3: A opens *This tablet*, its queue read held; B signs in; release: no dialog; B's panel: *0 yours · 1 of other people* (screenshot 53) |
| M4 storage event of a known sign-out cancelled a login | walkthrough B9 M4: register and dashboard: a known sign-out generation delivered again as a storage event during a held sign-in: the sign-in completes; an unseen one still ends it |
| M5 merged "Total Dispatch Nos." false flag | unit `B9_H5_M2_M5_…`: `O40:P40` merged "Total Dispatch Nos." with 23 at `P41`: quiet; a merge `P40:R40` over a counted column with a figure: flagged |
| L1 runbook | `DATABASE_RUNBOOK.md` step 7a: checks 19, 19b, 19c, the table and `ReplacedBy`; rerun 19, check again, then 15 in all three databases |

Also changed: B8's T21 walkthrough case now retires the entry's number on the server before the two tabs correct it (B9's server links a correction only to a retired number).

## Still open

- An older (B7/B8) tab whose database was closed by the upgrade shows its own message (*Not saved: this tablet could not store the entry… write it on the paper slip*), not *reload*; the B9 app shows *A newer version of the register was opened* in its own tabs. The trial should note what the operator does with an old tab (T23).
- Every tablet must be updated with the server: an older screen's entries are refused (`app_out_of_date`) until the register is reloaded.
- Roster scope (Astra, B6 review): acceptable for synthetic accounts; to be narrowed before real staff accounts.
- Possible false alarm (Astra, B7): a space-grouped part number right of Rej. Qty is still named (as *unknown*); to be checked at the first supervised reconciliation.
- B3 M5 / plant question 13: the morning dashboard's rework total still leaves out RCM welding.
- A shop retirement has no effective date. Without Web Locks a closed tab's claim is taken over only after two minutes.
- Not verified here: Chromium only. The release-signed Android tablet (T1–T26 of `TABLET_TRIAL.md`), the Android screen reader, the plant network, a plant workbook and the plant's Hindi review all need the plant.
