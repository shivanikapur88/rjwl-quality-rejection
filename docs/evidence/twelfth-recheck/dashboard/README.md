# Shared analysis dashboard (claude.ai), page version 8

`analysis-dashboard-page-v8.html` is the page as published (version 8). It holds the code and wording (a few plant figures appear in its notes); the plant data itself is CSV files in the dashboard's own store and are not copied here.

## Upload sheets acceptance run (`upload_acceptance.js`, result in `upload_acceptance_result.json`)

The run used the local preview harness, a stand-in for the dashboard runtime. Its store starts with the five published sources; every case reads back all five afterwards.

| Case | Expected | Result |
|---|---|---|
| A. The November workbook | Read and checked; all five sources switch; no row outside November (the 1 Dec row is dropped) | checked, 1–27 Nov, 0 rows outside November, done, 5 switched |
| B. The third source switch fails | The two already switched are put back; nothing mixes; Replace can be pressed again | failed, 5 still published, Replace enabled; the retry is done with 5 switched |
| C. A damaged GDC Stage sheet (truncated XML) | Refused before anything can change | error "The workbook is damaged (the "GDC Stage" sheet cannot be read)", 5 still published |
| D. A zip bomb (a sheet unpacking to 200 MB) | Refused, reading stops at the limit | error "unpacks to more than 120 MB", under a second |
| E. A count that is text ("n/a" for GDC production on 1 Nov) | Refused | error "daily: "gdc_production" is not a count (n/a)" |
| F. A 41 MB file | Refused | error "larger than 40 MB" |
| G. The same Rej. Trends in the 1904 date system | Same dates as the 1900 original | 50 rows, identical, first 1 Nov |
| H. A non-editor | No Upload sheets button; the apply path refuses | button hidden; "Only editors of this dashboard can upload sheets."; 5 still published |

The test workbooks were made from the plant's November workbook by changing one part each. They are not committed.

`uptest.js` was rerun separately: the reader still rebuilds all five published tables from the November workbook with 0 differences.

## Access rules on the live store

* A write to `datasets/daily` as a non-editor (`interact` level) was refused by the store's access rules.
* A read as a viewer succeeded.

## Not verified

* The final 1–30 November tie-out: the full November sheet has not arrived yet.
* A real screen reader. The trend charts' accessible label now names the no-casting days ("no casting on 10 Nov, 15 Nov, 22 Nov (shown as 0, rejects counted in the month)"), and they are not counted as the lowest day.
