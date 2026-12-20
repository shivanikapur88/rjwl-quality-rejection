# R115 | Astra review

Synthetic data only. Based on 11bd929. No schema change, mutation run or plant deployment. Review the [controls and open decisions](R115_REVIEW.md) before any further rehearsal.

| Check | Result |
|---|---|
| Unit | 765/765 |
| SQL integration, uninterrupted | 306/306, zero errors or skips, 7348 s |
| Browser recovery | 227 PASS lines |
| Walkthrough | 289/289, axe on 15 screens |
| R59, R77, R83, strict | 123/123, 33/33, 68/68, 29 passes |
| Practice | 25 runs passed |
| Worked shift | 59/59 figures matched |
| Hindi | 1,307 screen texts and 202 refusals covered |
| Published assets | 14 register files, bundle 02690d5f293166f8, 36 compressed assets compared |
| Release rehearsal | Fresh install, upgrade, R115 → R112 → R115 application switch, readiness, sign-in, dashboard and register passed on disposable SQL databases |
| Independent package checks | 600 rate comparisons, 1,000 snapshot comparisons after restart, 60 stale writes blocked, 15 restores, cross-tab retry and Close, 360 px allocation review |
| ZIP | 170 manifest entries verified, register disabled, two approval levels |

## What the results establish

The allocation API test uses real SQL and a synthetic clock. The separate 360 px test uses mocked responses to exercise CSV upload, preview invalidation and a lost publication reply. Test simultaneous writes on physical devices before acceptance. The synthetic journal is a private file on one API instance. No real master was loaded. No independent timed race was forced for the simultaneous replay and readiness refusal, or the amended-tag recovery hint. Those paths were reviewed in code alongside existing integration coverage.

The 20,000-booking test used an in-process test server, local containerised SQL Server, DOTNET_PROCESSOR_COUNT=2, warning-level logging overrides and concurrent browser tests. The single through-read returned 5,100 bookings in 19.201 s, six SQL pages. Two simultaneous reads took 41.185 s together. The old repeated-page comparison took 1,376.045 s. Whole-process peak reached 1,579 MB. These figures include the test client and do not predict tablet rendering or plant latency. Use the same operation and workload before drawing a performance conclusion.

The comparison period for cavity rates, calendar policy, holiday and partial carry, publication authority and exceptions remain subject to the decisions listed in the review. Do not enable provisional carry in a plant profile.
