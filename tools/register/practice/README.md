# Building the synthetic operator review

Use a new temporary output directory outside the repository. From the repository root with Python 3, openpyxl, LibreOffice, reportlab, DejaVu Sans, Node and Playwright available, set OUT to that directory. The reviewer needs only a browser.

Generate the synthetic management example first with
`R87_REPORT_DIR="$OUT" dotnet test --project src/Quality.Tests.Unit` in a prepared test environment.
The output directory must already exist. The practice builder reads report.json and Management-review.xlsx.

1. Run the R83 profile on its disposable synthetic databases. Before stopping its local API run `node tools/register/practice/fixture.cjs http://127.0.0.1:5091 "$OUT"`. The fixture reads synthetic operators, the shift schedule, model choices and the available operations. The practice date stays 2026-12-14. Use the ordinary synthetic seed. Never use a production connection.
2. Run the worked shift unit test with REGISTER_WORKED_SHIFT_DIR set to OUT. Run `python tools/register/practice/workbook.py "$OUT"` and `python tools/register/practice/master.py "$OUT"`. The files are generated outside Git.
3. Run `python tools/register/practice/build.py "$OUT"`. The simulator uses the register sources plus a local adapter. It isolates its practice outbox, disables service worker installation and uses synthetic replies. It is a review aid only.
4. Run `node tools/register/practice/test.cjs "$OUT"` with the same Chromium and Playwright environment as the register browser tests. This exercises the page with intercepted navigation and network disabled after loading. Save an 800-pixel-wide screenshot through the machining download panel of the synthetic management Sheets view as screens/12-monthly.jpg inside OUT. See the [review guide](../../../docs/register/R87_REVIEW.md).
5. Run `node tools/register/practice/stages.cjs "$OUT"` for the stage checks and images 25–28. Run `node tools/register/practice/print.cjs "$OUT"` to prepare Management-review.pdf. Run `python tools/register/practice/package.py "$OUT" "$OUT"`. Only send the resulting browser kit after reviewing it. The packaging script includes the readme, interactive HTML, PDF, worked shift, blank master and 28 screenshots and Management-review.xlsx. Keep generated JSON, workbook inputs and any returned equipment master outside Git.

## Review before sharing

Extract the ZIP into a clean directory and rerun the browser test on that directory. The script writes disposable screenshots in its lowercase screens directory. Keep the original ZIP intact. Test the start screen, expanded guide, MR form and problem dialog at 360, 390, 800 and 1280 CSS pixels. Check that only the wide tables scroll horizontally and verify keyboard focus on each table. Check the calculator with a blank field, with three rejects out of 4,000, and with S2 rejects lacking S2 production. Confirm that all 24 PDF bookmarks match the numbered images and that all three embedded Excel downloads match the files in the ZIP.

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
