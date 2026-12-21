# R119 independent Astra review

Base b7f2f7c. Register bundle 22276c0142933865. Local source changes only. Synthetic runs used an isolated SQL Server and loopback APIs. Private reference comparisons and the private review folder were kept outside Git. No mutation testing, plant access, deployment or publication.

## Findings and verification

1. Tablet context limits allocation data to the requested and distinct open shift dates. The integration test uses a 90-day gap and an empty day. Historical lookups passed normal, offline and stale-response browser tests. Server-side history remains available.
2. The ID and label readers reject simultaneous inputs. The ID-only legacy control passes.
3. Both readers reject hidden populated rows and required columns, including grouped columns and hidden input sheets.
4. One shared visibility check reports the sheet and location. A workbook with a hidden machine column or a hidden ID row no longer stages those values.
5. For gross 1, setting 1 and two MR bookings, the report now lists all three IDs. Actual production is zero and the rate stays unavailable.
6. Both reports use Check deductions for this case. Explicit zero remains Rejects at zero. The gross 2 and gross 3 controls still give 200% and 100%. At 200 gross, 4 setting, 6 MR the results remain 196 actual, 190 after MR and 3.06%.
7. Supervised allocation previews and blocked writes identify roster gaps by station and shift. The narrow-screen preview test checks the reason and absence of a publish action.
8. Invalid publisher IDs and invalid level settings fail startup with explicit configuration messages. Seven malformed configurations passed. Four role-display checks covered absent, one and two levels. Confirmed rules retain two levels.
9. The tablet and management workbook explain late rework. Recording a late PASS or FAIL remains permitted under rule 6. Rejection rates stay fixed. The treatment of the two rework tables is for the plant.
10. The supplied R118 addendum and all identifiable earlier findings were reviewed. The original R116–R117 L1–L10 list was unavailable, so a complete item-by-item reconciliation remains open.
11. Permanent checks cover both readers, exception identities and rates, historical form recovery, allocation expiry and roster explanations. Browser-kit verification now exercises the actual S1 placement and S2 confirmation transition.
12. Rebuilt the disabled release with two levels and the separate private review kit. The kit contains ten files, a local interactive page, 33 bookmarked screens, feedback and mapping workbooks, and synthetic management and calculation examples. The private reference comparison matched 116 machines, 37 models, 241 model–cavity pairs, 16 operations and 56 causes. The 42 master-only combinations and placeholder rows still need confirmation.

## Final evidence

| Check | Result |
|---|---|
| Unit | 776 passed, 0 failed or skipped |
| SQL integration | 307 passed, 0 failed or skipped |
| Recovery | 227 PASS lines |
| Walkthrough | 289/289, 91 screenshots, axe on 15 screens |
| R59 / R77 | 123/123 and 33/33 |
| Plant and strict profiles | 68/68 and 29 passed |
| Practice | 25/25 rerun, 59/59 worked shift, 63 rollups and 7 S1 values |
| Language | 1,315 screen strings, 202 server refusals, 244 report labels and keys |
| Independent checks | 600 stage rates, 1,000 allocation history comparisons, four gross boundaries |
| Private screen checks | English and Hindi at 360, 390, 800 and 1280 pixels. No overflow, tiny controls or accessibility violations in the sampled views |
| Release | 170 hashed files, 36 compressed assets, fresh install, upgrade and rollback rehearsal, readiness and limited-login sign-in passed |

An earlier browser run was interrupted to include the final tablet changes. The replacement connected run exited 0. The expiry probe was adapted to accept the new historical context argument. A draft recovery probe timed out after the owner tab closed. The test now waits for the browser lock to be released. All five focused retries and the full 25-script repeat passed. The SQL and unit counts are single complete runs.

The 20,000-booking test measured 11.086 seconds for a single through-read to page 51 with other tests active. The legacy 50-page control took 687.026 seconds. This is a shared-host load observation, not a production target or a controlled comparison with R118.

See R119_REVIEW.md for the open business decisions. Physical acceptance remains pending. Keep plant installation, parallel running, live capture and retirement of the existing sheets and DPR on hold.
