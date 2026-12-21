# R118 independent review

Base e0f46ae. Final register bundle 8eda4bfd1534fc47. The code is for isolated synthetic review. The private reference comparison was separate from the synthetic tests. No mutation testing or plant contact.

## Reproductions and changes

* A supervised preview covering both cells but omitting a second machine now lists the missing ID and blocks confirmation. The API refuses a direct publish and the revision stays at zero. The same inspection applies to restores. Outside supervised mode an unassigned machine remains advisory. Existing full-cell requirements still apply.
* The S1 placement and S2 confirmation probe failed against the previous browser kit. In R118 the confirmation is current in S2 and marked earlier on the next morning. Actual approval and automatic closure still need the connected register.
* The two-gross, one-setting, two-MR probe now identifies all three rejection records at 200%. A second model can mask the aggregate overrun. Local detail remains available. No losses move between days. A separate probe retained 200 gross, 10 total, 4 setting, 196 actual, 6 MR, 190 after MR and 3.06%.
* Exact-label preparation refuses duplicate or ambiguous references, bad dates, mixed entry methods, formulas and invalid codes. A repeated production source within one downstream stage is flagged for review. Sharing an MC source between PT and FI is valid.
* The wider language audit found the untranslated label “Selected period”. The final offline package verifies the server fixture and embedded translation table. The practice wording and language preference remain isolated.
* Master comparison matched 116 machine references, 37 models and 241 pairs. The 199 named MR pairs all matched. There are 42 master-only combinations, four detail placeholders and two subtotal placeholders. No named duplicate subtotal was found. The operation and cause lists matched in order.

## Verification

| Check | Result |
|---|---|
| Unit | 770 passed, 0 failures or skips |
| SQL integration | 306 passed, 0 failures or skips |
| Focused SQL | 2 passed, including the new R118 test and a repeat of R115 |
| Recovery and walkthrough | 227 recovery passes and 289/289 walkthrough checks, 91 screenshots, axe on 15 screens |
| R59, R77, plant and strict synthetic profiles | 123/123, 33/33, 68/68, 29 passed |
| Practice | 25 successful runs, 59/59 worked-shift checks |
| Private browser checks | 20 forms, 112 cause selections, sampled widths 360, 390, 800 and 1280, English and Hindi |
| Language | 1,313 screen sentences, 202 server refusals, 244 report labels and keys including unchanged codes |
| Rates and allocation history | 600 stage rate comparisons over 200 shuffled shifts, 1,000 history comparisons, 1,669,724 bytes after 360 publications |
| Release | 170 hashed files, 36 compressed assets, register off, two levels, disposable fresh install, upgrade and rollback |
| Private review | Ten files, 33 bookmarked screen pages, 197 catalogue rows, 24 access decisions, 18 device checks |

The complete basic run used afb53ce41fcab280. The only subsequent tablet change was the Hindi label and corresponding service worker hash. The final archive was rebuilt and independently checked, including report translations, static assets, offline browser tests, cross-tab queues, publication UI and installation rehearsals. The entire walkthrough was not repeated for that label. The new SQL test ran separately. An initial staging check caught missing SQL scripts before release. The rebuilt archive includes all 29 intended SQL scripts, excluding the development seed.

## Performance and limits

With the SQL suite, browser tests and other build work sharing this host, the 20,000-booking test took 10.156 s for a single through-read to page 51, 15.406 s for two reviewers and 486.954 s for the repeated-page control. R117 recorded 5.303 s, 14.068 s and 351.725 s. The measured difference needs a controlled comparison under equal load before a performance conclusion.

See R118_REVIEW.md for unresolved decisions. Physical acceptance, plant installation, parallel running, live capture and retirement of sheets or DPR are not authorised. No external review of R116 or R117 was available during this round.
