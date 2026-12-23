# R125 review guide

Use synthetic data only. The register stays disabled in the release, with two approval levels. Plant installation, parallel running, live capture and retirement of the sheets and DPR remain on hold. No plant rule changes in this round, and all 29 plant decisions stay open.

R125 corrects the seven findings of the independent review of R124. Each one was reproduced on R124 first.

## The seven findings

| No. | On R124 | In R125 |
|---|---|---|
| M1 | `Register:LeakNoRetest=false` was accepted together with the confirmed rules, so a wheel that failed the leak test could be tested again | The service does not start and names the setting. The same gap was found and closed for `CavityRequired`, `OneWeldPerBooking`, `CastingDateAtMachining` and `StageTraceability` |
| M2 | A reject of a cavity that was never cast, or 51 rejects of 50 wheels, said "Clear" in the summary | "Exceptions" says "Review required". "Cavity source exceptions" lists the day, shift, stage, cavity, quantity and booking. "Data completeness" has a line for casting and one for cavity production |
| M3 | Management showed 1.00% and the analysis 0.50% for the same month, without a word | "Rate comparison" shows both, and "Rejects outside the analysis rate" lists each booking between them. The analysis screen shows the management figure beside its own. **Neither rule changed** |
| M4 | `verify.py focus` with a wrong name ran nothing and ended well | It is an error. So is an empty test list, a part in which everything was skipped, and a results table with nothing in it |
| M5 | The release check demanded the development-only script that the guide says never to run | The package is built by `verify.py package`, which leaves it out. The check refuses a package that contains it, and names every script of the guide that is missing |
| L1 | The requirements said that setting and non-welding rework keep a quantity | Corrected in S06: with the confirmed rules every booking is one wheel or one operation. The code already did this |
| L2 | A casting defect found at Post Operations was shown as found at GDC | The analysis has its own Post Operations stage and column. The DPR has one GDC sheet for both, so its total stays and a note gives the part found at Post Operations |

**Publish again.** A register month published to the analysis before R125 still shows Post Operations under GDC. Publish that month again to separate them.

**Why two rates.** The management report counts every approved reject of the period over all production of the period. The analysis uses only the days that have a count, so that a reject without a count cannot raise a rate it does not belong to. Which day a reject belongs to when production is entered on the next day, or after the month, is the plant's to decide (decisions 10 and 11).

## Also in this round

* **Rework choices.** One test goes through all five stages, 16 operations and 56 causes with synthetic names. Each choice is accepted only at its own stage, with its own causes, as one operation.
* **Daily GDC allocations.** The Section Incharge sees at once whether a list is published for the day, and which cells, machines and shifts have no row. The history shows how many rows each version added and removed. Yesterday's list never counts.
* **Two people at one leak booking.** One person corrects a change to a leak test while another approves a second change to it. The approval sometimes waited about five seconds and was refused with "Try again in a moment". It read the booking before it took the lock, so each could wait for the other. Nothing was stored wrongly. It now takes the lock first, as the other approvals do. The test `R65_leak_correction` uses neighbouring booking numbers, so the old order fails every time.
* **Who reads and who signs.** One test follows a month from booking to the final lock. The morning report, the period report and the bookings agree after every step. Waiting entries and waiting corrections change nothing.

## Run the checks

`tools/register/verify.py` works as in [R124_REVIEW.md](R124_REVIEW.md), with one new mode. `python3 tools/register/verify_test.py` tests the runner itself.

| Mode | What it does |
|---|---|
| `package FOLDER` | Builds the release folder from the commit: the API, the plant's database scripts and the guides |
| `release FOLDER` | Checks a release folder |

`report --require unit,calc,sql-run1,sql-run2,browser,walk,kit,release` fails when a suite is missing, failed, skipped a test, or belongs to another commit. Two SQL runs count only with their own seed and their own folder.

The second SQL run found an old test, `R69_L1`, that made the listing of `db/27` anew without `db/15` after it. A readiness test that came later in the same database then failed, rightly. `R69_L1` now follows the guide and checks readiness before and after.

## Still open

The 29 decisions in [R125_TRACEABILITY.md](R125_TRACEABILITY.md), and physical tablets, printers and barcodes. The updated master sheet, rework list and booking flow of the plant were not available for this round, so the comparison with the plant's own lists is not complete.
