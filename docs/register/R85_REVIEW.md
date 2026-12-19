# R85 review guide

Extract the review folder and open **01-TRY-IN-BROWSER.html** in desktop Chrome or Edge. The page embeds its scripts, styles and two Excel files. All register requests are simulated locally. Do not enter real records. A browser that blocks local HTML should stay locked down. Use the 12-page PDF for visual review instead.

| Screen | Review task |
|---|---|
| [01 Start](../evidence/register-b14/screenshots/r85/01-start.jpg) | Select a station and S1 or S2. Quality does not choose the running machines in advance. |
| [02 MR](../evidence/register-b14/screenshots/r85/02-machining.jpg) | Select a machine, one of 19 defects, the model, die and casting date. The yellow detection time is for feedback only. |
| [03 Summary](../evidence/register-b14/screenshots/r85/03-summary.jpg) | Check the defect and count against the detailed entry. |
| [04 Correction](../evidence/register-b14/screenshots/r85/04-correction.jpg) | Change the defect and confirm one rejection remains. |
| [05 CRAM](../evidence/register-b14/screenshots/r85/05-cram.jpg) | Keep unreadable cavities on HOLD. CRAM stays outside MR. |
| [06 Setting](../evidence/register-b14/screenshots/r85/06-setting.jpg) | Enter usage. Check whether a count greater than one is appropriate. |
| [07 Rework](../evidence/register-b14/screenshots/r85/07-rework.jpg) | Select 3A or 3B and check the numbered operations and causes. One weld per punch. |
| [08 Production](../evidence/register-b14/screenshots/r85/08-production.jpg) | Confirm whether production includes setting. |
| [09 GDC](../evidence/register-b14/screenshots/r85/09-gdc.jpg) | Check the 25 choices and one wheel per rejection. |
| [10 PT](../evidence/register-b14/screenshots/r85/10-pt.jpg) | For 10 December 2026 choose S1 or S2. The demo assumes those same choices before 14 November. Confirm historical shifts separately. |
| [11 Practice review](../evidence/register-b14/screenshots/r85/11-calculation.jpg) | Compare the two production bases and change the shift filter. Practice includes entries before approval. |
| [12 Management](../evidence/register-b14/screenshots/r85/12-monthly.jpg) | Reference screen from the separate synthetic API run. Select month and shifts in Sheets. |

## Interpreting the comparison

The monthly workbook has separate cavity, customer/model and calculation sections. It shows two possible denominators. If production includes setting, subtract setting once. If it already excludes setting, use the punched count. Rejects excluding setting are the numerator in both cases. The register cannot calculate a rate per cavity without production by cavity. Check each production date, shift and model with MR or setting before pooling. Missing production leaves both rates blank on the model, its customer and Overall. If a count is too small, suppress each inconsistent basis independently. A total cannot borrow another shift’s count. A valid count of zero contributes zero wheels. Zero denominators have no rate. Both views round percentages to two decimal places with ties rounded up (3 of 4,000 gives 0.08%). Review the shift closure and production coverage before relying on any rate. Pending bookings do not enter this comparison.

The separate worked example has 200 machined including four setting wheels and six other machining rejects. The rate is 6 / 196 = 3.06%. The balance after those deductions is 190. The workbook fixes the physical shift. Its columns J and K illustrate division by raw punches of 196 net and 200 gross respectively. The gross punch needs adjustment before division. The browser and monthly comparison hold the punch fixed when switching basis, so a punch of 200 interpreted as already net represents a different shift and gives 3.00%. Do not use the good-wheel balance as the denominator.

## Acceptance boundary

This package supports synthetic review. The actual register records server receipt time. Real machine numbers require the approved master. No sign-off, protected storage, offline recovery, device acceptance or production installation is implied. Keep both PRs in draft and continue the plant sheets and DPR. Release-signed device tests, two-tablet cutover, queues, receipts, Close, approved catalogue, shift and network checks, reconciliation and outstanding plant decisions remain open.
