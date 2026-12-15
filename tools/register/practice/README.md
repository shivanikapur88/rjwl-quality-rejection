# Building the synthetic operator review

Use a new temporary output directory outside the repository. From the repository root with Python 3, openpyxl, LibreOffice, reportlab, DejaVu Sans, Node and Playwright available, set OUT to that directory. The reviewer needs only a browser.

Generate the synthetic management example first with
`R87_REPORT_DIR="$OUT" dotnet test --project src/Quality.Tests.Unit` in a prepared test environment.
The output directory must already exist. The practice builder reads report.json and Management-review.xlsx.

1. Run the R83 profile on its disposable synthetic databases. Before stopping its local API run `node tools/register/practice/fixture.cjs http://127.0.0.1:5091 "$OUT"`. The fixture reads synthetic operators, the shift schedule, model choices and the available operations. The practice date stays 2026-12-14. Use the ordinary synthetic seed. Never use a production connection.
2. Run the worked shift unit test with REGISTER_WORKED_SHIFT_DIR set to OUT. Run `python tools/register/practice/workbook.py "$OUT"` and `python tools/register/practice/master.py "$OUT"`. The files are generated outside Git.
3. Run `python tools/register/practice/build.py "$OUT"`. The simulator uses the register sources plus a local adapter. It isolates its practice outbox, disables service worker installation and uses synthetic replies. It is a review aid only.
4. Run `node tools/register/practice/test.cjs "$OUT"` with the same Chromium and Playwright environment as the register browser tests. This exercises the page with intercepted navigation and network disabled after loading. Save an 800-pixel-wide screenshot through the machining download panel of the synthetic management Sheets view as screens/12-monthly.jpg inside OUT. See the [review guide](../../../docs/register/R87_REVIEW.md).
5. Run `node tools/register/practice/print.cjs "$OUT"` to prepare Management-review.pdf. Run `python tools/register/practice/package.py "$OUT" "$OUT"`. Only send the resulting browser kit after reviewing it. The packaging script includes the readme, interactive HTML, PDF, worked shift, blank master and 22 screenshots and Management-review.xlsx. Keep generated JSON, workbook inputs and any returned equipment master outside Git.

## Review before sharing

Extract the ZIP into a clean directory and rerun the browser test on that directory. The script writes disposable screenshots in its lowercase screens directory. Keep the original ZIP intact. Test the start screen, expanded guide, MR form and problem dialog at 360, 390, 800 and 1280 CSS pixels. Check that only the wide tables scroll horizontally and verify keyboard focus on each table. Check the calculator with a blank field, with three rejects out of 4,000, and with S2 rejects lacking S2 production. Confirm that all 22 PDF bookmarks match the numbered images and that all three embedded Excel downloads match the files in the ZIP.

For the register report flow run `node tools/register/practice/support.cjs http://127.0.0.1:5091` against a disposable loopback API with the synthetic walkthrough accounts. This checks separate operator views and Quality Manager resolution on the same browser profile. The preview button is available only in the generated simulator.
Run `node tools/register/practice/buttons.cjs "$OUT"` on the extracted kit to check the downloads, English and Hindi buttons, keyboard focus, contrast and touch targets.

Run `node tools/register/practice/hindi-grids.cjs "$OUT"` on the extracted kit. It selects the last option in each synthetic defect and welding group, then measures label boundaries, contrast, spacing and alignment. The English walkthrough checks the same layout when PRACTICE_AXE points to the local axe script. Verify the connected HOLD workflow with `hold.cjs` and management access with `management.cjs` using the same synthetic API argument as support.cjs. The machine master must remain blank. Only generated synthetic screenshots belong in the evidence folder.

Run `node tools/register/practice/duplicate-draft.cjs "$OUT"` against the extracted HTML. It copies a draft between two simulated stints and checks that resuming the draft in each tab produces distinct submission numbers. The Hindi grid check also verifies the HOLD instruction and keyboard focus. The English test rejects an unknown cavity and exercises confirmation and simulated release separately.

For the database checks use the updated master script 28 and repeat 15 for the restricted API identity on all three databases. Use only disposable synthetic databases. The walkthrough recovery suite needs the complete Git history.
