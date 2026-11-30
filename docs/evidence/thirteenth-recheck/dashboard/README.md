# Shared analysis dashboard (claude.ai), page version 11

`analysis-dashboard-page-v11.html` is the page as published (version 11). It holds the code and wording (a few plant figures appear in its notes); the plant data itself is CSV files in the dashboard's own store and is not copied here.

## Changes since version 8 (Astra thirteenth recheck)

| Finding | Change |
|---|---|
| High: a write that commits and loses its reply left mixed datasets | Every source is **read back**, never assumed from replies. After any error, the sources pointing at the new files are put back and read again, and only a verified state is reported: *failed* means every source was verified as before; *partial* means a verified mix, with the tables named. Success is also verified by reading back all five sources. |
| High: rejects booked after the last production day disappeared | A day counts when it has production **or anything booked** (rejects, warm-up, setting). In-month rework rows are no longer cut at the last production day. A check counts in-month register rejects the reader could not place; it must be 0. |
| Medium: text, fractional or formula-without-value counts passed | Every cell that is counted must be empty, a dash, or a whole non-negative number. Text, fractions, Excel error values, formulas without a saved value, invalid shared-string references and duplicate cells refuse the workbook, naming the sheet and cell (for example `GDC Stage!K24: text "abc"`). Dispatch is shown, not counted, and is exempt. |
| Medium: a single rework operation disappeared | A cause column counts when its month total is a positive whole number (1 included); fractions are the % columns. |
| Medium: a second workbook could not be checked on the same page | The check results are kept separately from the check function, and the file picker is emptied after each read, so the same file can be chosen again. |
| Reconciliation differences | A workbook whose checks differ can **no longer replace** the data ("1 check differs, so this workbook cannot replace the dashboard data"). |
| `apply()` checked services, not edit rights | It now also requires `canEdit()`, as the button does. The store's access rule remains the real guard. |
| Stored (uncompressed) members | They count towards the unpack limits too. |
| Wording | "Rework operations"; the period line says how many days had production and how many had rejects but no production. |

## Upload acceptance run (`upload_acceptance.js`, result in `upload_acceptance_result.json`)

| Case | Result |
|---|---|
| A. November workbook | checked; done; 5 sources switched; no row outside November |
| B. A switch fails before committing | failed, 5 still published; the retry is done |
| B2. The third switch **commits and loses its reply** | failed, **5 still published** (read back and put back) |
| C. Damaged GDC Stage XML | refused |
| D. Zip bomb (200 MB sheet) | refused at the 120 MB limit |
| E. "n/a" as GDC production | refused: `Rej. Trends!B46: text "n/a"` |
| F. 41 MB file | refused |
| G. 1904 date system | dates identical to the 1900 original |
| H. Non-editor | no button; apply refused; 5 still published |
| I. The same workbook read twice on one page | checked, then checked |
| J. 3 CR rejects on 30 Nov with no production | 30 Nov kept (cr 3). The CR check differs by 3, so replace is blocked; 5 still published. |
| K. One rework operation (Paint Rework "Cessing", total 1) | kept (qty 1, 5 Nov) |
| L. Text defect count on GDC Stage | refused: `GDC Stage!K24: text "abc"` |
| M. Formula without a saved value | refused: `Rej. Trends!C46: formula without a saved value` |
| N. 1.5 as a count | refused: `Rej. Trends!H46: not a whole number` |
| O. Invalid shared-string reference | refused: `GDC Stage!K24: invalid text reference` |
| P. Duplicate cell | refused: `Rej. Trends!C46 appears twice` |

`uptest.js` (separately): the reader still rebuilds all five published tables from the November workbook with **0 differences**.

The test workbooks were made from the plant's November workbook by changing one part each. They are not committed.

## Not verified

* The final 1–30 November tie-out: the full November sheet has not arrived yet.
* A real screen reader.
* The live store's behaviour on a lost reply. That case was simulated in the harness; the store itself was not made to lose a reply.
