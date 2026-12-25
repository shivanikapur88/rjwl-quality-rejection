# R129 review guide

Use synthetic data only. The register stays disabled in the release, with two approval levels. Plant installation, parallel running, live capture and retirement of the sheets and DPR remain on hold. No open plant decision is settled by the software in this round.

R129 corrects what a deep check of R128 found. The [calculations](R128_CALCULATIONS.md) and the [requirements with the open plant decisions](R128_TRACEABILITY.md) of R128 stay valid. There is no database script.

**Who checked.** Five separate checks of R128, by two different AI reviewers: two on the server and its figures, two on the tablet and the screens, and one on the parts the first four had not reached. They are independent readings, not the plant's acceptance. Each finding was then checked again before it was corrected. "Reproduced" means that a test which passes on R129 was also run on R128 and fails there. "Covered" means that it was read in the code and has a test now.

## Bookings and approvals

| No. | On R128 | In R129 | Confirmed by |
|---|---|---|---|
| 1 High | A cancelled booking came back when an older change was corrected after the cancellation and then approved. The correction made the older change look new | A change is as old as its first version. It can be neither approved nor corrected after the cancellation. The message says to record a new change | Reproduced |
| 2 High | One wheel booked twice could be lost from the figures: the entry kept as the original could already be cancelled, or be cancelled at the same moment | The entry that is kept must still count or still wait. A cancellation asked for before its copy was removed is refused | Reproduced |
| 3 High | A change that was sent back on a cancelled booking kept its shift open for ever. Nobody could correct, approve or close it | A request that leaves nobody anything to do no longer holds the shift. It stays in the history as Returned | Reproduced |
| 4 Medium | An older request could undo a newer approval: an older change replaced newer values, and an older cancellation removed a booking that had been restored | Refused, with the reason. The older request can be returned | Reproduced |
| 5 Medium | A rejection cancelled by mistake could not be restored later than five minutes after the wheel was found, although the message said to record a new change | The restoring change is judged against what the booking last said | Reproduced |
| 6 Low | A leak test could be removed as a copy of the test of another wheel | Only a test of the same wheel is a copy | Reproduced |

## Tablet and review screens

| No. | On R128 | In R129 | Confirmed by |
|---|---|---|---|
| 7 Medium | A reject saved while the tablet clock was ahead had no way forward if the clock was right again before it was sent | The tablet remembers the difference it saw at Save and asks its clock question. If it saw none, it says to discard the entry and book it again | Reproduced |
| 8 Medium | The Open button, new in R128, covered the Pending column at 800 pixels and most columns at 390 | All columns are beside the button at 800. On a narrow screen each row is a small card with its labels | Reproduced |
| 9 Low | "My Bookings: Summary" called a refused entry "Not yet sent" | It has the same label as the entry's card | Covered |
| 10 Low | After Save by keyboard the focus was lost | It returns to the button of the next entry and stays there when the screen is refreshed | Reproduced |
| 11 Low | English words on Hindi screens: a refused selection, "Unassigned", the Coverage tile, "Post operations". "Open" was the word for an open shift | Translated. The refusal is said once, with the date in the usual form | Reproduced, except "Open" and "Post operations": covered |

## Reports, workbooks and release

| No. | On R128 | In R129 | Confirmed by |
|---|---|---|---|
| 12 Medium | A Section Incharge of one shop read "Count missing" and "0 rejects" for the other shop's figures | The screen says that casting, or machining, is not in their shops | Reproduced |
| 13 Medium | "Left out of the rates" named a machine by its number in the database | By its own code and shop | Reproduced |
| 14 Medium | A crafted workbook cell could keep the server busy for seconds: long formulas and texts were read before the limit was applied | The length is checked first, and long texts count towards the fixed amount of work | Reproduced |
| 15 Medium | In a DPR of the earlier layout, a wrong percentage under a heading such as "Casting Rej %" was only in the notes | It is checked when the heading names its counts. Otherwise it is a point to look at. Nothing is guessed | Reproduced |
| 16 Medium | The release check missed some private texts inside program files | Texts at every position are read | Reproduced |
| 17 Low | A percentage whose formula has a fixed condition, such as `IF(TRUE,0.06,…)`, counted as verified: it never uses the counts | It is named as a point to look at | Reproduced |
| 18 Low | The cavity sheet and the DPR export could put one defect under two headings | Both use the export name | Reproduced |
| 19 Low | A reconciliation stored before R128 was called unclear, though its workbook was never checked for that | It says only that it is older than the check | Reproduced |
| 20 Low | On the management report: the word "null", a heading over nothing in the print, a failed list reported far above the button, and "Bookings changed" staying after the list was read again | Corrected | Reproduced, except the heading: covered |
| 21 Low | "1 missing counts", shift letters A/B/C on a plant with S1 and S2, and no Hindi for "no figures to compare" | Corrected | Reproduced, except the first: covered |
| 22 Medium | With `--no-build`, the test runner could test an older build and write the result down for the newer commit. Found in the final run of this round | It compares our program files with their sources and refuses an older build. Nothing is run | Reproduced |

The tests are in `RegisterR129Tests`, `RegisterR129DprTests`, `RegisterR100Rules`, `RegisterR127Tests`, `RegisterRuleTests`, the extended R128 tests, `verify_test.py`, `r128_tablet.js` and `r128-reports.cjs`.

R128 already had a test that restores a cancelled rejection. It uses synthetic history, where the check of the detection time is off, so it did not show fault 5. The new test runs with the plant's rules.

## Known limits and open questions

Nothing was changed for these. Each needs a decision or is outside this round.

* **An old HOLD.** With the plant's rules, a HOLD can be booked for 24 hours, and not later than the next production day. The server's clock decides, also for an entry that waited on a tablet. After that it can be neither booked nor released, and it stays in the list. The R128 table said "nothing expires" for decision 7. That was wrong for booking and is corrected there. Decisions 7 and 9 stay open. A test shows today's behaviour on both sides of the limit.
* **A HOLD for a shift that has not begun** can be opened.
* **"Not worked" before the shift.** A Section Incharge can record a coming shift as not worked. The makers then can't start it until it is opened again. The dialog now says so.
* **A returned change that can still be corrected** keeps its shift open, and only its author can correct it. What should happen when that person is away is a question for the plant.
* **A rework result that was changed after PASS or FAIL** stays "Reconciliation required". No second result can be recorded.
* **Changes waiting on a booking** are not shown on the booking itself, and Change is offered again. The figures stay right, whichever is approved.
* **A tablet clock that was ahead** is noticed only while its time is still in the future for the server, or when the tablet saw the difference at Save. A wrong time that has since passed looks like any other time.
* **May the HOD verify an entry?** Open since R128 and unchanged.

## What was not checked

Windows, IIS and real tablets. The plant's own workbooks were not opened in this round. In the checks of the screens: GDC rejects, CRAM, leak test, rework, transfer, WIP and HOLD were booked through the server and not by hand on the screen; full tablet storage, two open tabs and a clock that is behind were left to the existing tests. No mutation testing was done, as agreed.
