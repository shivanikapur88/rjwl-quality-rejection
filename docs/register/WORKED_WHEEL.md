# PT → FI · one wheel, two welds

Open the [offline rehearsal](../../tools/register/booking-preview/index.html) in a browser and select **Plant decisions → Worked example PT → FI** (also shown on the Management screen). All figures are synthetic. In the downloadable pack, open **Booking rehearsal.html**. All five example workbooks use the register's DPR export format.

## Trace the wheel

On 1 May 2031, PT observes a casting-origin defect on one wheel of model SYN-MODEL-A. Rework performs two PT welding operations on that wheel. On 2 May FI examines it. Both days have 100 wheels cast and 100 machined. There are no other rejects. R55 (plant, 7 Dec): there is no wheel reference on the booking screens. PT and FI record the casting date and shift instead, and the register links the two bookings only through those and the model; whether a shop-floor mark is ever needed stays an open question in [PLANT_DECISIONS_R55.md](PLANT_DECISIONS_R55.md).

| Booking point | What to inspect |
|---|---|
| GDC | Casting production is 100 on each day. No GDC rejection for this wheel. |
| Post Operations | No event in this example. Quality still needs to confirm the Stage 2 warm-up rule. |
| Machine Shop MR | No machining-origin defect or setting loss. |
| Machine Shop CRAM | No discovery during machining. |
| PT CRAM | First observation on 1 May. Keep its reference even if the official loss is later attributed to FI. |
| FI CRAM | Final disposition on 2 May. Link it to the PT observation and the two welds. |
| Detailed Rework Data | J6 = 2 for 1 May. J37 = 2 for the month. These cells describe the same two operations. |

The rehearsal starts with the official decision pending. Try **Accepted after rework** and **Scrap approved**. For scrap, try each stage and each booking date independently. The DPR cell addresses below apply to this synthetic workbook layout, with one model and the synthetic defect in column E.

| Example workbook | Defect / stage total | Daily CRAM | Monthly Overall |
|---|---|---|---|
| accepted0.xlsx | No positive defect row | 0 on both days | 0 / 200 = 0.00% |
| PT1.xlsx | PT!E5 = 1, PT!G5 = 1 | Rej. Trends!K41 = 1 | 1 / 200 = 0.50% |
| PT2.xlsx | PT!E44 = 1, PT!G44 = 1 | Rej. Trends!K42 = 1 | 1 / 200 = 0.50% |
| FI1.xlsx | FI!E5 = 1, FI!G5 = 1 | Rej. Trends!K41 = 1 | 1 / 200 = 0.50% |
| FI2.xlsx | FI!E44 = 1, FI!G44 = 1 | Rej. Trends!K42 = 1 | 1 / 200 = 0.50% |

The defect, stage total and daily CRAM describe one rejected wheel. In every scrap example the other day's CRAM is zero. The unit cases begin with approved facts and use the real register aggregation and workbook writer. The browser check opens each workbook in v39 Upload sheets, reads its displayed Overall, checks the defect, rework and daily rows, and writes all six datasets to a mock store. It then reads the published defect-by-day CSV and checks the posting date, stage, model, defect and quantity. The accepted example must have no positive defect row. Maker, Verifier and Approver in the rehearsal are simulated roles. Running an example never punches a wheel or approves a plant policy.

## Record Quality’s decision

| Decision | Plant's answer | Designation signing off |
|---|---|---|
| Shop-floor identifier available at PT, rework and FI | | |
| Who verifies each weld and the FI disposition | | |
| When the rejection becomes official | | |
| Which stage and which production date get the one reject | | |
| Where a pending wheel appears at handover and the morning meeting | | |

## Repeat on synthetic data

With .NET 10, set `REGISTER_WORKED_EXPORT_DIR` to an empty local output directory. Build the unit project and run its xUnit executable with `-method Quality.Tests.Unit.RegisterSheetsTests.Worked_wheel_trace_reaches_only_the_selected_DPR_cells`. Run `node tools/register/e2e/worked_wheel.js <synthetic-v39-preview.html> <export-directory>` with Playwright Chromium installed. Each workbook gets an expected-figures JSON and an observed-result JSON beside it.

For the SQL tests, use a dedicated test host with Docker, .NET 10, Python with openpyxl, Node with Playwright Chromium and axe-core, and a Git checkout including earlier B-stage commits. Run `tools/register/trial/run_sql.sh --check`. After the host owner accepts the SQL Server Developer licence, run `ACCEPT_EULA=Y tools/register/trial/run_sql.sh <empty-results-directory>`. It starts a disposable SQL Server on loopback, runs the integration suite and both database-backed walkthroughs, and stops its container. Set `DASHBOARD_PAGE` to a local synthetic v39 preview to include the walkthrough export-to-dashboard check.

For the physical trial, follow [the signed-tablet trial](TABLET_TRIAL.md). Keep the original entry and Close numbers and compare them to the server rows. A browser simulation is recorded separately from a physical-device pass.
