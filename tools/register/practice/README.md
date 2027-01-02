# Building the synthetic operator review

Use a new temporary output directory outside the repository. From the repository root with Python 3, openpyxl, LibreOffice, reportlab, DejaVu Sans, Node and Playwright available, set OUT to that directory. The reviewer needs only a browser.

Generate the synthetic management example first with
`R100_REVIEW=1 R87_REPORT_DIR="$OUT" dotnet test --project src/Quality.Tests.Unit` in a prepared test environment.
The output directory must already exist. The practice builder reads report.json and Management-review.xlsx.

1. Run the R83 profile on its disposable synthetic databases. Before stopping its local API run `node tools/register/practice/fixture.cjs http://127.0.0.1:5091 "$OUT"`. The fixture reads synthetic operators, the shift schedule, model choices and the available operations. The practice date stays 2026-12-14. Use the ordinary synthetic seed. Never use a production connection.
2. Run the worked shift unit test with REGISTER_WORKED_SHIFT_DIR set to OUT. Run `python tools/register/practice/workbook.py "$OUT"` and `python tools/register/practice/master.py "$OUT"`. The files are generated outside Git.
3. Run `python tools/register/practice/build.py "$OUT"`. The simulator uses the register sources plus a local adapter. It isolates its practice outbox, disables service worker installation and uses synthetic replies. It is a review aid only.
4. Run `node tools/register/practice/test.cjs "$OUT"` with the same Chromium and Playwright environment as the register browser tests. This exercises the page with intercepted navigation and network disabled after loading. Save an 800-pixel-wide screenshot through the machining download panel of the synthetic management Sheets view as screens/12-monthly.jpg inside OUT. See the [review guide](../../../docs/register/R87_REVIEW.md).
5. Run `node tools/register/practice/stages.cjs "$OUT"` for the stage checks and images 25–28. Run `node tools/register/practice/r102-drafts.cjs "$OUT"`, `node tools/register/practice/r100.cjs "$OUT"` and `node tools/register/practice/r101.cjs "$OUT"` to verify the confirmed rules and generate images 29–33. Run `node tools/register/practice/print.cjs "$OUT"` to prepare Management-review.pdf. Run `python tools/register/practice/package.py "$OUT" "$OUT"`. Only send the resulting browser kit after reviewing it. The packaging script includes the readme, interactive HTML, PDF, worked shift, blank master and 48 guided and supporting screenshots and Management-review.xlsx. Keep generated JSON, workbook inputs and any returned equipment master outside Git.

## Review before sharing

Extract the ZIP into a clean directory and rerun the browser test on that directory. The script writes disposable screenshots in its lowercase screens directory. Keep the original ZIP intact. Test the start screen, expanded guide, MR form and problem dialog at 360, 390, 800 and 1280 CSS pixels. Check that only the wide tables scroll horizontally and verify keyboard focus on each table. Check the calculator with a blank field, with three rejects out of 4,000, and with S2 rejects lacking S2 production. Confirm that all 48 PDF bookmarks match the numbered images and that all three embedded Excel downloads match the files in the ZIP.

For the register report flow run `node tools/register/practice/support.cjs http://127.0.0.1:5091` against a disposable loopback API with the synthetic walkthrough accounts. This checks separate operator views and Quality Manager resolution on the same browser profile. The preview button is available only in the generated simulator.
Run `node tools/register/practice/buttons.cjs "$OUT"` on the extracted kit to check the downloads, English and Hindi buttons, keyboard focus, contrast and touch targets.

Run `node tools/register/practice/hindi-grids.cjs "$OUT"` on the extracted kit. It selects the last option in each synthetic defect and welding group, then measures label boundaries, contrast, spacing and alignment. The English walkthrough checks the same layout when PRACTICE_AXE points to the local axe script. Verify the connected HOLD workflow with `hold.cjs` and management access with `management.cjs` using the same synthetic API argument as support.cjs. The machine master must remain blank. Only generated synthetic screenshots belong in the evidence folder.

Run `node tools/register/practice/duplicate-draft.cjs "$OUT"` against the extracted HTML. It copies a draft between two simulated stints and checks that only one tab can resume, ownership transfers when that tab closes and a saved copy cannot be replayed. The Hindi grid check also verifies the HOLD instruction and keyboard focus. The English test rejects an unknown cavity and exercises confirmation and simulated release separately.

For the database checks use the updated master script 28 and repeat 15 for the restricted API identity on all three databases. Use only disposable synthetic databases. The walkthrough recovery suite needs the complete Git history.

### R88 regression checks

Use the existing synthetic test prerequisites only. From the repository root run the following against a newly built example.

- Run `node tools/register/practice/draft-storage.cjs` to exercise the real IndexedDB transaction with two local documents. Run `node tools/register/practice/duplicate-draft.cjs "$OUT"` for tab ownership, owner exit and replay.
- Run `python tools/register/practice/workbook-check.py "$OUT/Worked-shift.xlsx"` with LibreOffice on PATH. The checks work on temporary copies.
- On the seeded test API run `node tools/register/practice/hold-picker.cjs "$BASE" "$OUT/screens/24-picker.jpg"`. It uses the real synthetic login and intercepts only the issues desk for the example. Run `node tools/register/practice/admin.cjs "$BASE"` with the synthetic bootstrap credentials supplied by the test environment. Do not put a password in a script.
- For readiness use a separate QRHELP88 disposable database set and dedicated qr_fix88 restricted principal. Set the same synthetic API environment and local SQLCMD command as the test harness. Run `bash tools/register/practice/readiness.sh "$BASE"` only while the API is isolated. It temporarily denies SELECT, waits out the cache, checks 503 and restores the grant. After confirming a test HOLD, run `bash tools/register/practice/upgrade-check.sh` on the same disposable set. It stages a duplicate within an uncommitted transaction and checks the error and rollback.
- From the output directory run the repository's `tools/register/practice/verify.py` with Python, PyMuPDF and openpyxl after packaging. It checks all 28 pages, the Excel files embedded in the browser, workbook figures and report layout.

## R90 checks

Run `node tools/register/practice/r90.cjs "$OUT"` against the rebuilt offline kit. This covers the order of casting and detection, duplicate counts and correction to 55. Run `python tools/register/stage_masters_check.py` for the synthetic staging check. The connected runner executes the legacy profile first and then the strict S1/S2 profile in separate disposable databases. See [R90 scope and limits](../../../docs/register/R90_REVIEW.md).

## R92 checks

Run `python tools/register/stage_masters_check.py` and `python tools/register/practice/private_sample_check.py "$OUT"` with synthetic fixtures. For a separate authorised private preview, use the R91 instructions. Keep the generated HTML and its companion .counts.json file outside the repository and the shareable ZIP. The date used to filter service is the fixture date. The private preview does not certify real assignments.

Run duplicate-draft.cjs, hold-retry.cjs, buttons.cjs, hindi-grids.cjs and draft-storage.cjs with Node and the output directory as their argument. Use hold-picker.cjs against the connected synthetic API. The reviewer needs no Node installation.

## R94 checks

Run the worked-shift test with R87_REPORT_DIR pointing at the synthetic output directory, then rebuild the kit. Run `node tools/register/practice/r94.cjs "$OUT"` with PRACTICE_AXE pointing at your local axe-core script. This checks section filters, the defect drill-down, Back, printing and accessibility in both languages. Run `management-screen.cjs` and `management.cjs` with a disposable, seeded S1/S2 loopback URL. The former exercises a read-only management session. The latter verifies the operator restrictions on both formats. Print and package before running verify.py in the output directory. See [the R94 review](../../../docs/register/R94_REVIEW.md).

## R96 checks

Build the synthetic HTML with the steps above. Run the following with Playwright and the test Chromium configured. The connected test requires a separate, fresh, local S1/S2 synthetic instance and leaves one synthetic stint open. Do not run it against a shared shift or a plant server.

```sh
node tools/register/practice/r96.cjs "$OUT/01-TRY-IN-BROWSER.html"
node tools/register/practice/r96-independent.cjs "$OUT"
node tools/register/practice/r96-connected.cjs http://127.0.0.1:5093
node tools/register/practice/practice-drafts.cjs "$OUT"
node tools/register/practice/duplicate-draft.cjs "$OUT" --saved-owner --reset
node tools/register/practice/duplicate-draft.cjs "$OUT" --saved-owner
node tools/register/practice/duplicate-draft.cjs "$OUT" --exit
```

For internal catalogue review only, run private_sample.py with the synthetic kit directory, staged workbook and a new, separate output HTML path outside Git. The builder also writes a counts manifest for internal checking. Keep all private outputs outside the synthetic package. Test the HTML with private_review.cjs using the HTML path. Set INTERCEPT=1 for an offline intercepted origin when local file navigation is unavailable. This fallback does not test local-file storage permissions. See [R96 review limits](../../../docs/register/R96_REVIEW.md).

## R97 checks

Build the synthetic practice page as above. The catalogue probe requires the synthetic fixture with at least two active models and two cavities on the first model. It tests retiring the chosen model or cavity separately, followed by an explicit replacement.

```sh
node tools/register/practice/r97-catalogue.cjs "$OUT/01-TRY-IN-BROWSER.html"
node tools/register/practice/r97-connected.cjs http://127.0.0.1:5193
```

Use a disposable seeded S1/S2 API on loopback only for the second command. It leaves a synthetic attendance open. The test changes storage only in its fresh browser contexts. One case intercepts Close to return a refusal after a second tab tries to keep a draft. Other cases assert that no transition POST was sent. The offline file has simulated shift behaviour. See [R97 review notes](../../../docs/register/R97_REVIEW.md).

## R98 connected checks

The basic runner now calls the R97 catalogue and connected tests, followed by the R98 tests on its own synthetic two-level profile. Python 3 is required. The runner builds a temporary catalogue-only page with the same forms and no document downloads. Do not distribute that test page. The normal browser package still requires all three example workbooks and the synthetic management fixture.

For a focused check, use the fresh seeded S1/S2 loopback profile above. Run these scripts sequentially. They change operator attendance and simulate a lost network response after a real synthetic Close.

```sh
node tools/register/practice/r98-connected.cjs http://127.0.0.1:5193
node tools/register/practice/r98-recovery.cjs http://127.0.0.1:5193
```

The second script deliberately damages browser-only synthetic draft fixtures. It checks that the damaged draft can be set aside, that intact earlier drafts remain visible, and that a lost Close response blocks both automatic and explicit draft writes. See the [R98 review notes](../../../docs/register/R98_REVIEW.md).

## R99 connected and practice checks

After the R98 checks, the basic runner calls the following on its disposable legacy S1/S2 profile.

    node tools/register/practice/r99-connected.cjs http://127.0.0.1:5193

This changes synthetic attendance. It checks the lost Start reply, formatted JSON, pending HOLD recovery with intact and damaged drafts, two competing revisions without Web Locks, Cancel during the draft write and the Quality Manager’s scoped list of set-aside drafts. The HOLD refusal and production submission responses in this focused script are simulated. The adjacent plant profile exercises the connected API. Run buttons.cjs against the rebuilt practice folder to check both round labels and Excel downloads. See the [R99 review guide](../../../docs/register/R99_REVIEW.md).

## R100 synthetic review package

This procedure supersedes earlier packaging instructions. Use the synthetic fixture, master template and workbook builders above. Generate the management fixture with R100_REVIEW=1 and both R87_REPORT_DIR and REGISTER_WORKED_SHIFT_DIR pointing at the output directory. Run build.py, then the browser checks including test.cjs, stages.cjs, r100.cjs and print.cjs. The new test supplies screens 12 and 24. Do not add the old picker or export images. From the output directory run package.py with the kit and destination paths, then verify.py. The ZIP contains 28 JPGs, an indexed screen PDF, an offline page, an operator guide, a management PDF and three workbooks.

For a fresh, isolated synthetic S1/S2 API with the R100 settings in docs/register/R100_REVIEW.md, run node tools/register/practice/r100-connected.cjs with the loopback base URL as its only argument. It submits synthetic counts for two makers. Do not point these checks at an operational database.

R128: `python3 tools/register/verify.py connected` creates that API itself on fresh databases and runs hold, r100-, r104- and r101-connected (casting cell first). The walkthrough runs the same group at its end.

See [R101](../../../docs/register/R101_REVIEW.md) for the private staging boundary and separate connected checks. Keep PRIVATE_MAKER_MATRIX unset for synthetic tests. Run verify.py from the assembled output folder before sharing.

See [R102](../../../docs/register/R102_REVIEW.md) for the connected reload and offline Resume checks. Run r102-drafts.cjs and r101.cjs on the assembled practice folder before packaging.

## R103 private cell roster

Build from a fresh R140 template. Run the following from the repository root with
the synthetic practice folder, Python, Playwright and Chromium available.

    python tools/register/practice/private_sample_check.py "$OUT"

This includes the r103-cells.cjs test on a temporary invented roster. It checks
that changing a GDC cell clears the old machine and preserves the new cell
through Keep draft and Resume. For an authorised separate offline build, supply
the staged master and private destination outside Git.

    python tools/register/practice/private_sample.py "$OUT" "$STAGED_XLSX" "$PRIVATE_HTML"

Check the sibling counts JSON. Missing numbers remain excluded and a missing
cell on an eligible casting machine stops the build. Never distribute the staged
workbook or use private labels in tests. See [R103](../../../docs/register/R103_REVIEW.md).

## R104 review and daily lists

Use a fresh directory and the matching R140 assets. For connected review run
`node tools/register/practice/r104-connected.cjs http://127.0.0.1:5193`
against a disposable, seeded confirmed profile with the synthetic maker
matrix and no daily assignments. Run `python tools/register/practice/r104_masters_test.py`
for the independent staging and comparison fixtures. Run r93.cjs and r100.cjs
against the synthetic practice directory for both HOLD filters and the worksheet.

Keep the original matrix and every staging file outside Git. The following
commands illustrate the separate, private preparation steps. Supply paths for
the variables. Use new output names each time.

    python tools/register/practice/maker_flow.py "$MATRIX" "$BASE" --template "$BLANK"
    python tools/register/practice/maker_flow.py "$MATRIX" "$NEXT" --previous "$BASE" --daily "$DAILY" --day YYYY-MM-DD
    python tools/register/practice/master_review.py "$STAGED_MASTER" "$MR_LAYOUT" "$CHECKS"

Review the blank template first. For a new day use the most recent reviewed
matrix as BASE. Use register IDs and one complete day per input. Same-day
replacement, deletion and matrix revisions need a separate review. The
comparison produces row references and counts. Check differences before reuse.
No step deploys a configuration. See [R104](../../../docs/register/R104_REVIEW.md).

## R128 package check

Run stages.cjs with the generated kit directory to check the Coverage column.
Run verify.py in the distribution directory with the matching report.json,
Register-R140-Browser-Kit.zip and Register-R140-Screens.pdf. Keep the synthetic release
separate from any private handover. See [R107](../../../docs/register/R107_REVIEW.md).

The [R107 checks](../../../docs/register/R107_REVIEW.md#regression-checks)
cover daily controls and operator counts. To compare the private template,
use the Python function `mr_crosswalk.compare(staged_model_sheet, mr_sheet)`
and pass its result to `mr_crosswalk.add_sheet(feedback_workbook, rows)`.
Run outside Git on authorised local copies only. The result contains
private identifiers. Keep it out of the synthetic distribution.

## R128: the reviewers' part of the practice page

"Practice as" above the tablet screen changes between the maker, the Section Incharge, the HOD and a second HOD. It is no login and is
labelled as practice. The page then shows the register's own reviewer screens (`register.js`), and `practice_server.js` answers them in the
page's memory: verify, return with a reason, approve, amend, reverse, HOLD closing, close of shift, and the reports, which change on approval only.

- `src/Quality.Tests.Integration/RegisterR128PracticeTests.cs` sends a whole shift through the API and has `r128_compare.cjs` send the same
  requests to `practice_server.js`. Every status, code, rule and figure must be the same. Run it after any change of the register's rules:
  `verify.py focus R128Practice` (needs `node`). A changed API answer is a difference there until the page is brought into line.
- `r128-practice.cjs KIT [SHOTS] [all]` does it on the screens, from `file://`, in both languages; `all` also at 390, 800 and 1280 px.
- `hindi_practice.txt` holds the few Hindi words that only this page needs.

## Compare the lists of a page with a reference (R128)

    python tools/register/practice/private_package_check.py "$PRIVATE_HTML" "$REFERENCE_XLSX" "$RESULT_XLSX"

The page is opened offline and asked for the lists it finally offers (`runtime_lists.cjs`), so what a script adds, removes or renames is compared too.
The reference is a workbook with any of the sheets Models (Model, Cavity), Operations (Point, Operation, Cause), Defects (Stage, Category, Defect), Details
(Stage, Category, Defect, Remark, Sheet, Column) and Machines (Stage, Machine), one heading row, in the plant's order. There are 14 lists: models and
cavities, the rework of five booking points, six defect lists (GDC, PO, MC MR, MC CRAM, PT, FI) and the machines of GDC and MC. The tool reports entries
that are missing, extra, written differently, possibly renamed, in another order, listed twice or switched off. Exit code 0: every list was compared and
is the same. 1: something differs. 2: the inputs could not be compared. 3: nothing differs, but at least one list was not compared. The screen shows
counts only. The result file holds the names and is refused inside a source folder. The kit suite tests it with invented lists (`private_package_test.py`).

`private_sample.py` takes all six defect lists from the booking sheets. The text of the sheet stays with every name. A trailing CR, MR or CRAM, which only
marks the stage, is not shown to the maker; no other two names are ever taken for the same defect. A name without a register row has no export column yet.

## R128 review controls

Run the synthetic workbook tests in addition to the browser kit checks.

    python tools/register/practice/r104_masters_test.py
    python tools/register/practice/mr_crosswalk_check.py
    python tools/register/practice/review_forms_test.py
    node tools/register/practice/r108.cjs "$OUT/01-TRY-IN-BROWSER.html"

In an approved private folder only, the optional fourth argument to
private_sample.py is the MR layout. Omitting it leaves comparison disabled. An optional fifth argument is the plant's own booking sheet: the private page then shows its casting and post operations headings.

    python tools/register/practice/private_sample.py "$OUT" "$STAGED_XLSX" "$PRIVATE_HTML" "$MR_LAYOUT"

The private selector matches model and cavity by key and shows cell membership
independently. Nothing is allocated. A master-only pair is not a new MR row.
Keep all private inputs, comparisons and identifiers outside source control.
The optional review_forms.add_forms helper adds six response tabs to a private
workbook given the displayed catalogue tuples (stage, category, operation,
name), crosswalk rows and missing machine row numbers. Its output contains no
authorisations. Use the blank daily list only with reviewed register IDs.

R127 keeps the R108 selector and adds synthetic historical conflict checks.
Run these additional checks from the repository root.

    node tools/register/practice/r109.cjs
    node tools/register/practice/r110-report.cjs "$OUT"
    python tools/register/practice/r104_masters_test.py
    python tools/register/practice/mr_crosswalk_check.py
    python tools/register/practice/approval_example.py "$OUT/Approval-movements.xlsx"

Use a fresh destination for the separate synthetic example. Recalculate in
Excel or LibreOffice before sharing. See the [R127 guide](../../../docs/register/R127_REVIEW.md)
for the expanded daily template, reconciliation and remaining plant questions.

For R127 see the [review guide](../../../docs/register/R127_REVIEW.md) for zero-output exceptions, the supervised synthetic profile and the two-tab checks.

## R128 review-only mapping

Run `python tools/register/practice/downstream_review.py <private-workbook>` outside any live import. Use a Roster tab with Stage and Machine text columns and a Machine links tab with Stage, Downstream machine, Source stage and Production machine. Use plain text codes and remove unused blank rows. Include active GDC and MC references and the proposed PO, PT and FI rosters. The validator checks membership, stage pairing, missing links and repeated destinations. An ambiguous assignment needs review. This checks structure only. It never enables a rate or writes a catalogue.

### R128 private feedback controls

Use a fresh private folder outside the checkout. Keep all inputs, intermediate files and completed forms out of Git. The R126 forms require the reviewed master revision. Reconcile counts and change questions before using another revision. Place the staged workbook at stage.xlsx and the indexed PDF at for-review/02-Screens.pdf. The working MR workbook is used only to compare keys.

    node tools/register/practice/r117_catalogue.cjs "$PRIVATE/for-review/01-TRY-IN-BROWSER.html" "$PRIVATE/choices.json"
    python tools/register/practice/review_feedback.py "$PRIVATE" "$MR_WORKBOOK"
    python tools/register/practice/downstream_review.py "$PRIVATE/for-review/05-Machine-links.xlsx"

The last command reports three missing downstream rosters on the blank template. Run it again after a reviewer completes the roster and the proposed links. The workbook coverage tab checks counts through row 5000. Only the validator checks actual codes and rejects errors, formulas, duplicate destinations and missing coverage. No links, rates, permissions or device approvals change when the workbook is edited.

Run r116_links_test.py and r111-output.cjs as well as r100.cjs with the synthetic kit. Run r117-allocation.cjs with the loopback URL of the distributed build. A device acceptance row must remain untested until a separately authorised physical test takes place.

### R128 private daily review

The ID template still works on its own. For a private review copy call
`daily_labels.prepare(template_book, staged_book)` before saving. Use either
the existing ID sheet or Prepare by label. Codes must be exact text. The
four dropdowns are independent. They do not approve a combination.

For label conversion provide an independently approved JSON reference
outside Git with the keys `day` (ISO date) and `activeRows`. Each row is an
array of cell, machine code, model, cavity, machine ID, model ID and die ID.
The first four fields are text, including leading zeroes. IDs are positive
integers from the destination register. Never infer them from worksheet
positions. Only approved active combinations belong in the reference.

```
python tools/register/practice/daily_labels.py BOOK.xlsx APPROVED.json YYYY-MM-DD PREVIEW.csv
python tools/register/practice/r118_daily_test.py
python tools/register/practice/r116_links_test.py
node tools/register/practice/r118-hold.cjs SYNTHETIC_HTML
```

Validate the private reference before conversion. Keep the CSV private.
Review the register preview and both shifts before any authorised rehearsal.
The converter never connects or publishes. Two downstream machines sharing
one production source within a stage require an allocation decision.

### R124 checks

Keep only one input sheet populated and show all required columns and populated rows. Run r118_daily_test.py and r104_masters_test.py for both readers. Run r111-output.cjs for both languages and r119-history.cjs against the synthetic loopback server. Use r118-hold.cjs with the generated offline HTML for the shift warning. A clock-only test cannot establish this.

### R128 checks

`r125-analysis.cjs URL` opens the analysis screen on synthetic answers: Post Operations is a stage and a column of its own, and a rate that leaves rejects out shows the management figure beside it. It is in the browser list of `tools/register/verify.py`.
