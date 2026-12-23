# R123 review guide

Use synthetic data only. The register stays disabled in the release with two approval levels. Plant installation, parallel running, live capture and retirement of the sheets and DPR remain on hold. No plant rule changes in this round. Items 8 and 13 correct one server check and one rate.

## Corrections to R122

1. **Diagnostic under snapshot isolation.** `qa.RegisterUnresolvedBindings` created an index inside its snapshot transaction. With `ALLOW_SNAPSHOT_ISOLATION` on, a standalone call failed with error 3964. The tables and indexes are now created before the transaction starts. Rerun script 27 to replace the procedure.
2. **Report scope.** Row 4 of each report sheet names the shop or stages of its first table. It also names every other table on the sheet with a different scope. In R122 it repeated the table name.
3. **Report index.** A table that continues in several parts now has numbered labels, for example `MR wheels by machine  •  Part 1 of 2`.
4. **Review helpers in the SQL tests.** Older helpers read one page of 200 bookings. They now decide the complete queue.

## Corrections from the independent code check

5. **Pending rebooks.** A check that was still waiting when a person signed out stopped the automatic checks for every later sign-in, until the page was reloaded. Each sign-in now runs its own check. "Check rebook" was not affected.
6. **Reconciliation result.** If the list of earlier runs could not be read, its error replaced the result just shown. The result now stays.
7. **Smaller tablet corrections.** Cancel on "Resolve this problem?" returns to the list. A returned amendment names the Quality Manager who revises it. "Hand over" sends one request on a double tap. An amendment form that was left does not move the person to another screen.
8. **Casting count.** The server no longer accepts "cavity unreadable" on a casting count in place of the die. The tablet never offered this.
9. **SQL Server 2017.** The diagnostic's index uses a form that does not depend on a later SQL Server version. All tests here run on SQL Server 2022.
10. **Rerun order.** After script 27, a rerun of script 26 puts back the earlier trigger. Run 27 again, then 15. Readiness reports it until then.
11. **Allocation journal.** Send all waiting tablet entries before the first start with a journal. See INSTALL.md.
12. **Test tools.** The upgrade test stops at a failed script. Both database scripts print the reason of a failure. The connected walkthrough now runs three browser checks that no script started.

## Corrections from the last code check

13. **Analysis of a published register month.** A stage with few rejects was rated only over the days between its first and last reject. One PT reject on one day in a month of 3,100 pieces showed 1.00% instead of 0.03%. The rate now covers every day on which the register records that stage. Uploaded workbooks keep their existing rule (A11 in BUSINESS_DECISIONS.md, to be confirmed with the plant).
    *Clarified in R124:* the test month has 31 days of 100 machined pieces, 3,100 in all. Its hand-made PT figures leave day 31 blank, so PT covers 30 days, 30 × 100 = 3,000, and the rate is 1 ÷ 3,000. The 100 pieces are an uncovered day. They are not rejects or setting of an earlier stage, and MR is never deducted from this production.
14. **HOLD age in the management report.** An open HOLD older than one day now shows "Review age". The report read the setting before it was applied.
15. **Defect and model lists on the tablet.** If a list could not be read at start, the tablet replaced its good offline copy with an empty one. The last good list now stays.
16. **Double taps and late answers.** "Correct Entry" and "Start my shift" send one request. A late answer to Close shift, Confirm handover or a review decision no longer moves the person to another screen.
17. **Station taken away during a shift.** "Hand over / close my shift" now says that the station is not assigned and shows the start screen. It gave no answer before.
18. **Characters Excel cannot store.** A control character in a reason or remark stopped the workbook. It is now shown as a replacement mark.

## Evidence to collect

1. Run the diagnostic with `ALLOW_SNAPSHOT_ISOLATION` on and off. Compare the rows with the R121 procedure.
2. With the option on, confirm that bookings continue while the diagnostic runs. With it off, record how long writes wait.
3. Open the review workbook. Compare row 4 of every sheet with the tables on it.
4. Run the complete SQL suite twice, from different paths and seeds. Keep the record of any failure.
5. Repeat the R122 evidence list in [R122_REVIEW.md](R122_REVIEW.md). Its open decisions still apply.
