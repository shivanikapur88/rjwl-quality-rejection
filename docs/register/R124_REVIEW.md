# R124 review guide

Use synthetic data only. The register stays disabled in the release, with two approval levels. Plant installation, parallel running, live capture and retirement of the sheets and DPR remain on hold. No plant rule changes in this round, and 29 plant decisions stay open ([R124_TRACEABILITY.md](R124_TRACEABILITY.md)). Figures are reconciled in [R124_CALCULATIONS.md](R124_CALCULATIONS.md).

## Corrections to figures and reports

1. **A model without production is no longer hidden in a total.** The PO, PT and FI rows used the production of all models together. A model with rejects and no production of its own looked rated. The row now says "Missing production", and "Downstream source exceptions" names the model and its bookings.
2. **Setting above a model's own count.** The excess was taken from other models without a word. The row now says "Check deductions".
3. **Incomplete machining under PT and FI.** Both now show the state of the machining production they are rated on.
4. **Bookings behind each warning.** "Bookings behind production checks" lists every booking number, so a warning can be followed to its entries.
5. **One warning rule everywhere.** When setting uses up the whole count and a casting reject was found on the same machine and shift, some tables said "Recorded" and others "Check deductions". Every table and the machining workbook now agree. The casting reject only raises the question. It is never added to MR.
6. **Summary never "Clear" by mistake.** "Data completeness" was filled in before the casting, PO, PT and FI exceptions were known.
7. **Reason of a blank rate.** The month and morning rates now say "setting above the production count" instead of "count missing" when the count is there but too small.
8. **DPR day and model rows.** A note explains a day that does not equal its model rows. No figure changes.

## Corrections on the tablet

9. **A shift change without an answer locked the tablet (High).** After a lost answer to Start, every Save and Close was refused, and choosing the present shift again did nothing. Choosing it now starts it again as a new attendance. The unanswered request names the old attendance, so the server refuses it if it still arrives. Install the tablet files and the API together.
10. **Late decision.** The answer to a Return or approval closed an amendment form opened meanwhile, and its values were lost.
11. **Temporary database conflict.** It was shown as a refused entry. It is now tried again under the same number.
12. **HOLD with a lost answer.** If the station or the model was closed in between, the tablet could not finish the HOLD and blocked Close. The server now confirms a stored HOLD first.
13. **Page opened during a server error.** The shift kept on the tablet is used, as without a network.
14. **Old app version.** An entry refused for this reason was sent again at every wake. It is now sent once for each app version.
15. **Messages.** A repeated Start whose first answer was lost says "Shift started". A correction or preview without an answer no longer blames the network.
16. **Hindi.** Two texts named a button that does not exist, two showed an English label, and nine server messages, two report words and seven station names had no Hindi. What to do after each fault is in both languages in [TABLET_RECOVERY.md](TABLET_RECOVERY.md).
17. **Practice page.** Final inspection showed the pre-treatment defects. It now shows its own list, as the register does. A private copy can take the casting headings of the plant's own sheet.
18. **Example workbooks.** Two opened with empty results in viewers that do not calculate. Their results are now stored.

## Corrections to the server and database checks

19. **HOLD register.** It sent about eleven queries for each closed record. It now reads them together. See the measurements below.
20. **Decisions no longer lock the whole register (Medium).** Recording a rework result and approving a correction, a reversal or a corrected count read every booking inside their transaction. SQL Server then locked the table, and people deciding together refused each other. Script 29 adds an index, and two reads now go by key. Leak tests had the same fault once about 5,000 were stored. Their history is now read without holding locks, under the wheel's own lock.
21. **Diagnostic version.** Readiness now reports a missing or earlier `qa.RegisterUnresolvedBindings` and names the scripts. Run script 15 again after any rerun of 26 or 27. Readiness reads the procedure's text and never runs it.
22. **Diagnostic listing and deadlocks.** With snapshot reading off, the listing took its read locks step by step. Under load SQL Server could cancel it, or a booking. It now takes its three read locks once, at the start. Run script 27 again also when upgrading from R123.
23. **All scripts named.** A missing HOLD table no longer hides the other scripts to run.
24. **Script 29 says when it is done.** Like the scripts before it, it prints "completed" or "did NOT complete" and records itself in `qa.SchemaVersions`.

## Screens

`r124-roles.cjs` opens every screen of the maker, Section Incharge, Quality Manager, HOD and management in English and Hindi, at six sizes including 200% zoom: 360 screens and sizes. It checks sideways scrolling, clipped buttons, touch targets, WCAG 2.2 A and AA, visible keyboard focus and text left in English. It found the station names above and nothing else.

## Time of day

The connected S1/S2 checks no longer depend on the hour of the run. A separate test program starts the API on a synthetic clock. The released API has no setting that changes its clock.

## Measurements

Synthetic data on one test machine (4 processors, SQL Server in a container). R123 and R124 ran alternately with nothing else running. Compare the two versions. Do not read the times as plant times.

**HOLD register** (medians of two rounds, milliseconds):

| Stored bookings / HOLD records | Reviewer list R123 | R124 | Maker list R123 | R124 | Database commands R123 | R124 |
|---|---|---|---|---|---|---|
| 1,000 / 126 | 1,581 and 1,668 | 138 and 123 | 1,150 and 1,307 | 86 and 74 | 1,404 | 70 |
| 10,000 / 251 | 3,760 and 3,697 | 317 and 298 | 3,106 and 2,920 | 100 and 100 | 2,744 | 70 |
| 20,000 / 376 | 7,113 and 5,879 | 433 and 440 | 5,779 and 4,366 | 133 and 137 | 4,084 | 70 |
| 50,000 / 501 | 13,419 and 10,543 | 881 and 806 | 10,457 and 9,311 | 192 and 213 | 5,424 | 70 |

**Three people booking, checking and approving at once**, 40,000 stored bookings, 1.5 seconds for each of the repeats:

| | Before script 29 and the two reads | R124 |
|---|---|---|
| Steps completed | 18 | 450 to 612 |
| Refused with "try again" | 3 | 0 |
| Longest step | 4,939 ms | 96 to 200 ms |

**Diagnostic listing** with 20,000 rework results beside the same three people. The rows were identical in all 20 combinations.

| Call | Listing (median) | Longest wait of a booking | Refused |
|---|---|---|---|
| Standalone, snapshot allowed | 1.5 to 1.6 s | 0.1 to 0.2 s | 0 |
| Standalone, snapshot off | 1.1 s | 1.2 to 1.4 s | 0 |
| Inside another transaction, `INSERT EXEC`, or script 27 | 1.0 to 1.6 s | 1.1 to 1.8 s | 0 |

With 60,002 bookings, 45,000 of them corrections in chains of three, the listing took 1.7 to 2.3 s. The longest wait of a booking was 0.2 s standalone with snapshot allowed, and 2.4 s otherwise. No deadlock and nothing refused.

The last two rows hold up saving while they run. That protection stays: a listing without it could mix two moments. Run it outside booking time.

**Rework results waiting for review**, 20,000 bookings, 10,000 with a result (seconds, two runs of each version in turn):

| Step | R123 | R124 |
|---|---|---|
| List and totals together | 6.3 and 6.4 | 4.9 and 4.9 |
| One page | 5.0 and 4.8 | 3.5 and 3.5 |
| Refresh to page 51 in one read | 4.8 and 4.8 | 3.3 and 3.2 |
| Two reviewers doing that at once | 5.6 and 7.2 | 5.0 and 4.5 |
| Refresh by 50 single pages (the old way, not used) | 243 and 246 | 169 and 163 |

**Other screens** at 1,000, 20,000 and 50,000 bookings showed no change of more than ordinary variation: review list 40, 77 and 71 ms; period report for a month 0.3, 1.0 and 2.3 s; management report 0.25, 1.4 and 5.0 s; machining workbook 0.26, 1.1 and 2.9 s; DPR workbook 1.1, 2.0 and 3.6 s. They read the month once and need no correction now.

## Run the checks

`tools/register/verify.py` runs each group and reports what passed, failed, was skipped or did not run. It fails when a required group is missing.

| Mode | What it runs |
|---|---|
| `fast` | Build, unit tests, tablet bundle, Hindi and number checks |
| `focus` | The R124 regressions |
| `calc` | The calculation checks and the independent calculator |
| `unit`, `sql` | The complete unit suite; the complete SQL suite |
| `walk` | Connected walkthrough, recovery, older screens and strict trace in S1 and S2 |
| `kit` | Practice page, screens, accessibility and workbooks |
| `browser` | Tablet checks without a server |
| `release` | The package: files, checksums, assets, settings |
| `perf` | Measurements, apart from the normal checks |
| `report` | One table of all results |

Run the SQL suite twice, from different paths and with different seeds. Keep the record of any failure.

## Still open

The 29 decisions in the traceability file, and physical tablets, printers and barcodes. Repeat the evidence list of [R123_REVIEW.md](R123_REVIEW.md).
