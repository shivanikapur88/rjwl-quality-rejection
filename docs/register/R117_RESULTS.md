# R117 | Astra verification

Local change against R116, built on 41fdfd1. API release bundle 25c045301a83e657. No schema change or mutation testing. The only live-like operations were isolated local rehearsals using synthetic bookings. No plant contact or external sending. Existing records and DPR remain in use.

## Reproductions and outcome

* The offline HOLD mock had used the computer date for creation and a fixed practice day for confirmation. The independent check now records S1 at 08:30 then 08:45 and S2 at 20:30 then 20:45 IST on the same practice day. On the following S1 only the earlier S1 exceeds the provisional interval. The signed connected application continues to use server confirmation time.
* With one gross count, two setting punches and one MR, actual production and rate stay blank. All three affected booking references appear with Check deductions, gross 1 and setting 2. These are diagnostic totals repeated on each line. The fix assigns no loss to a later day.
* A stale allocation triggered the warning on both the shift and the form. A valid assignment cleared it. Expiry checks passed with clock offsets. The update window does not settle the carry rule.
* The machine-link template reports all three downstream rosters missing. Structural validation rejects ambiguous links, wrong stages, missing codes, formulas and Excel error cells. No machine rate has been inferred.
* The approval workbook recalculation, example formulas, management table comparisons, PDF page bounds and private ZIP integrity passed. The catalogue review, role and device sheets were matched to the local browser output and print-checked. No grant, device acceptance or deployment decision is implied by a workbook entry.

## Basic suite and independent checks

| Check | Result |
|---|---|
| Unit | 768/768 |
| SQL integration | 306/306 |
| Recovery | 227 PASS lines |
| Walkthrough | 289/289, 91 screenshots, axe on 15 screens |
| R59 and R77 | 123/123 and 33/33 |
| Plant and strict synthetic profiles | 68/68 and 29 passed on the fresh rerun |
| Offline practice | 25 successful scripts, 59/59 worked-shift comparisons |
| Private browser | 20 forms and 112 cause selections, English and Hindi, four sampled widths from 360 to 1280 px |
| Hindi | 1,310 screen sentences and 202 server refusals |
| Independent report stress check | 600 rate comparisons across 200 shuffled synthetic shifts |
| Revision store | 1,000 historical comparisons, 1,669,724 bytes at 180 days, no empty restore |
| Rebuilt release | 170 hashes, 36 compressed assets, fresh and upgrade rehearsals passed |

The combined browser run stopped after R77 and the first three plant API assertions. The host ran out of temporary space before Playwright launched. Completed synthetic databases were cleared and both plant profiles were restarted from the beginning with fresh databases on unchanged code. This evidence spans two runs. An earlier packaging run also needed a missing destination folder. The builder now creates it. The browser used intercepted local HTML offline. File opening on the recipient's device and physical tablet acceptance are unverified.

## Workload and remaining limits

With 20,000 synthetic bookings the page 51 through-read took 5.303 seconds and the concurrent pair took 14.068 seconds. The repeated-page control took 351.725 seconds. These are shared-host server measurements, with two .NET processors and other tests running. They do not establish a plant latency guarantee.

Use the private ZIP only for authorised feedback. No approval to install, run in parallel, capture live transactions or retire sheets or DPR. Keep the register and publication disabled in the release. See R117_REVIEW.md for unresolved business decisions.
