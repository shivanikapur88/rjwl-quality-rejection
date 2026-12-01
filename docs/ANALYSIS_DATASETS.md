# Analysis release (pilot): datasets, screens and formulas

The analysis screens answer three supervisor questions from the app: **which model and defect to investigate, which die or casting
date to check, and whether a day's figures reconcile to the plant register.** They read a **workbook-derived analysis dataset**
that is kept apart from live rejection entries: nothing is pushed through the inspector entry endpoint, and the live reports
are unchanged except for the "In rate ÷ produced" column on the Overview's shop table.

Analysis readiness and live shared-handset capture readiness are **separate decisions**. These screens work while live capture
stays on hold.

## Screens and how to open them

| Location | Opens with | Source |
|---|---|---|
| **Overview → Casting loss breakdown** (card) | the Overview's own date range | dataset (register, GDC Stage) + live app GDC row |
| **Analysis → Model & Defect** | tab, or `/dashboard/#view=model` | dataset: stage sheets, model-wise production |
| **Analysis → Air Leakage** | tab, or `#view=leak&model=SPL+FR+LW` | dataset: leak tracker (die matrix, Consolidate, daily sheets) |
| **Analysis → Rework Workload** | tab, or `#view=rework` | dataset: rework sheet |
| **Analysis → Casting WIP & Late Detection** | tab, or `#view=wip` | dataset: casting WIP, PT and final stage sheets |
| **Supervisor → Daily Reconciliation** | tab, `#view=recon&date=YYYY-MM-DD&shift=B`, or the app's day summary → **Plant register** | dataset: register vs stage sheets; live app records for the same date and shift |

Every screen shows the **source, reporting period, data-through date, revision** and a list of **what the source does not
record**. Filters live in the address, so a drill-down and Back keep them. Graphs come first, tables below.

**Access:** supervisors assigned to **every** shop the dataset covers (`shopCodes`), and administrators. Inspectors get 403 from
the API (`/api/analysis/*`), and a supervisor outside a dataset shop gets 403 with the shops named.

## Publishing a dataset (administrators)

Overview → **Analysis data**: choose the JSON file, **Check file** (a dry run that lists rows per table and every problem),
then **Publish dataset**. API: `POST /api/admin/analysis-datasets` with `{ bundle, dryRun, basedOnRevision, confirmPeriodChange }`.

* The whole bundle is validated before anything becomes visible. Any problem → nothing changes; the last complete version stays.
* One bundle is one row in `qa.AnalysisDatasets` (db/18), made current in **one transaction under an app lock**. Readers see the
  old or the new bundle, never a mix of tables.
* `basedOnRevision` is the revision the editor checked against. If another bundle was published since, the publish is refused
  (409 `revision_changed`): a delayed publisher can never replace another editor's tables (for example a rework table with an
  empty one).
* The period is re-checked **at publication**: a different period needs `confirmPeriodChange` (409 `period_changed` otherwise).
* Revision, period, data-through date and **rows per table** are metadata of the version, so a table with zero rows still names
  its publication (`GET /api/analysis/dataset`).
* The shared claude.ai November dashboard's multi-table publication is not used by the app.

## Input contract (JSON, camelCase)

```
{
  "source": "Daily Production Rejection Report Nov-26 (workbook)",   // shown on every screen
  "periodFrom": "2026-11-01", "periodTo": "2026-11-30", "dataThrough": "2026-11-27",
  "shopCodes": ["GDC", "CNC", "PRE", "FINAL"],                      // a supervisor needs all of them
  "inventoryStatus": "provisional" | "corrected" | null,
  "register":     [ { date, gdcProduction?, warmUp?, castingDefects?, machineSetting?, crRegister?, machiningProduction?,
                      mrRegister?, cramMachining?, cramPt?, cramFinal?, overallRegister? (fraction), noCastingConfirmed, sheet } ],
  "stageDefects": [ { date, model?, stage: GDC|MACHINING|PT|FINAL, defect, defectClass: CastingDefect|WarmUp|MachineSetting|
                      MachiningDefect|Cram, quantity, sheet, confirmedCause?, lot? } ],
  "volumes":      [ { date, model?, basis: Cast|MachiningProcessed|PtTested|FinalInspected, quantity, sheet } ],
  "defectSummary":[ { heading, quantity, sheet } ],                 // the old summary sheet: reference only, never counted
  "rework":       [ { date, model?, cause, operations, sheet, wheelId?, recovered?, attempt?, minutes? } ],
  "wip":          [ { date, model, opening?, cast?, transferred?, adjustments?, closingReported?, status?, sheet } ],
  "leak": {
    "models": ["SPL FR LW", "SPL RR LW"],
    "consolidate": [ { model, die, castingDate, failures } ],
    "daily":       [ { testDate, model, die, castingDate, failures, sheet } ],
    "castByDie":   [ { model, die, cast, from, to } ],              // die matrix with its casting period
    "castByDate":  [ { model, castingDate, cast } ],
    "dieMachine":  [ { model, die, date, machine } ],               // as recorded by the plant, never inferred
    "testDays":    [ { testDate, model?, status: Run|NotRun } ],     // evidence of a test run
    "tested":      [ { model, castingFrom, castingTo, tested, testedThrough } ]   // unlocks the leak-test failure rate
  }
}
```

A **null** value means "not recorded", never 0. Validation refuses: dates outside the period (leak casting dates may be up to 62
days earlier), negative or huge quantities, unknown stages, classes or bases, casting defects outside GDC Stage, CRAM outside
machining, PT or final (or found at GDC), a confirmed no-casting day whose GDC production is not 0, duplicate keys (register date, volume date + model + basis,
WIP date + model, die matrix model + die + period, cast-by-date model + date, die machine model + die + date), and more than
50,000 rows in a table, a rework row with fewer than 1 operation, an unknown shop code, machining defects outside MACHINING,
warm-up outside GDC, and a test date recorded twice for the same scope. A screen asked for a die or model the tracker does not
have answers 400. `tools/analysis/make_synthetic_bundle.py` writes a complete synthetic example.

**Live app records versus workbook fields.** Live entries record shop, inspection stage, machine, phenomenon, quantity,
production date and shift. They do **not** record model, die, lot, casting date or tested quantity; warm-up is not a live
phenomenon. Those come only from the workbooks, and the screens say so where a field is missing.

## Formulas, source fields and open plant decisions

| Measure | Formula | Source fields | Open decision |
|---|---|---|---|
| Share of rejects | row rejects ÷ all rejects in view | stage sheets | — |
| Rejection rate (Model & Defect) | rejects ÷ quantity **at the stage's recorded level**: GDC → wheels cast; machining → machining pieces; PT → PT-tested if recorded, else "per machining piece (not a PT inspection rate)"; final likewise | `stageDefects`, `volumes` | PT-tested and final-inspected quantities by model (not in the workbook) |
| Casting defects | GDC Stage sheet only; the old "Bore B/H" summary heading reads warm-up and is shown as a check | `stageDefects` class CastingDefect | — (plant answer 30 Nov) |
| CR | warm-up + casting defects + machine setting; register days: setting added only when register = warm-up + defects, kept when = base + setting, otherwise **unresolved** (original shown) | `register`, `stageDefects` | — (plant rule 30 Nov) |
| Machine setting | casting rejection booked to CR **once**; machine rows keep the booking machine; class `MachineSetting` (db/17), never the display name | live entries, `register` | Machining production gross or net of setting (used as uploaded, no second deduction) |
| Overall (period) | Σ(CR + MR + CRAM) ÷ Σ GDC production over register days; CRAM = found at machining + PT + final; no-casting days in the numerator; days with a **missing** GDC count, or with CR, MR or CRAM unrecorded, left out of both sides and reported | `register`, stage sheets | Stage-sheet coverage: a covered date with no rows is a zero (A11) |
| Overall (day, no casting) | "No casting", plant display 0%, neutral; rejects counted in the month | `register.noCastingConfirmed` | — (plant answer 30 Nov) |
| Warm-up share | warm-up ÷ **that day's** GDC production; undefined on a no-casting day; target 60 shots/day; overall target 5% incl. warm-up | `register` | — |
| Difference | calculated − register; "Matched" only when both exist and agree | register vs stage sheets / model-wise production | — |
| Leak: test-period failures | failures with a test date in the period (any casting date) | `leak.daily` | — |
| Leak: cohort per 100 cast | failures from wheels **cast in the cohort**, tested by the last test date ÷ wheels cast in the same cohort (die matrix period must equal the cohort) × 100 | `leak.daily`, `leak.castByDie` | Wheels cast per die for the exact cohort |
| Leak-test failure rate | cohort failures ÷ wheels tested (each tested once) — only with `leak.tested` | `leak.tested` | Wheels leak-tested per cohort |
| Casting-date coverage | Tested / Provisional (within the 90th-percentile lag of the last test) / Awaiting tests / No casting | `leak.castByDate`, `leak.daily` | Full test log (`testDays`) for every day |
| Machine attribution | failure → machine recorded for (model, die, casting date); Unknown machine visible; **withheld** for a die whose Consolidate and daily sheets disagree on dates that ran on different (or unknown) machines | `leak.dieMachine`, `leak.consolidate`, `leak.daily` | Machine-level production (no machine rate) |
| Rework | operations (welding + runout on one wheel = 2); operations per 100 machining pieces; unique wheels, recovery yield, repeats, minutes only with their fields | `rework`, `volumes` | Wheel id, recovery result, attempt, minutes |
| Casting WIP | calculated closing = opening + cast − transferred + adjustments; unexplained = reported − calculated; status provisional/corrected | `wip` | Corrected inventory; casting-stage WIP |
| Late detection | PT and final rejects by detection date and model; linked to a batch only with lot/heat/wheel id | `stageDefects` (PT, FINAL) | Lot, heat or wheel identifier |
| Live machine-shift coverage | decision 13: production / confirmed zero (uploaded 0) / missing count shown separately | live entries, production counts | Decision 13 sign-off |

## Tests

* Unit: `AnalysisReleaseTests` (fixture checks against `expected.json`, which the generator computes by its own arithmetic, and
  hand-calculated rule cases), `MobileAnalysisReleaseTests` (app day summary → plant register, same date and shift).
* Integration (SQL Server): `AnalysisDatasetTests` (whole publication, concurrent publishers, refused file, zero-row metadata,
  inspector and out-of-scope supervisor 403), plus the existing `SettingRuleTests` (GDC drill-down keeps setting).
* End to end: `tools/analysis/e2e/run.sh` creates fresh synthetic databases, seeds through the API (GDC 100 / 5 rejects,
  CNC 200 / 3 setting + 2) and checks the brief's six outcomes in Chromium, with desktop and phone screenshots.

## Changes in the Astra review round (PR #13 follow-up)

* **CRAM** = found at machining ("Machine shop CRAM", `register.cramMachining`, stage MACHINING class Cram) + PT + final.
* **Rejection data completeness:** a day's CR, MR and CRAM each need a source: the register value, or a stage sheet that **covers**
  the date (its first to last dated row; a covered date with no rows is a recorded zero). A day missing any of them shows
  "Rejection data missing (…)", has no daily rate and is left out of both sides of the period, overall and CR rates, and named.
* **Rates on matching dates:** a rate's numerator uses only rejects on dates that have the denominator's quantity for that model and
  basis; the rest are shown as excluded beside the rate.
* **Leak test evidence:** a casting date has evidence when a test run, or a failure of that model, is recorded on a test date within
  [casting date, + p90 lag]. Only evidenced dates enter the headline; no evidence → no rate (model and dies). The die view never
  borrows the model's tested count. A reference bar shows the model on the dies' own (die-matrix) basis.
* **Rework:** zero-operation rows are refused; minutes per recovered wheel sum every attempt on wheels eventually recovered, across
  causes, and are withheld when any attempt lacks minutes; repeats are per wheel and cause.
* **WIP:** a null adjustment is an assumption (0 assumed, flagged), never a verified match.
* **Entries behind a GDC view** include the machine-setting entries counted in CR (each with its booking shop).

## Changes in the Astra review round of PR #14

* **One resolution per day.** Each part (warm-up, casting defects, setting, CR, MR, CRAM at machining, PT and final) is resolved
  once, with whether it is known, and Casting loss, Daily Reconciliation and the period rate all read it. A part is known from the
  register, or from **its own** stage sheet when that sheet covers the date. Casting defects: GDC Stage first, its covered zero
  included; the register figure stays as the comparison.
* **CRAM** is known only when machining, PT and final are each known ("Rejection data missing (CRAM machining, final)").
* **CR**: all three parts known → the exact-match rule; only a register CR total → that total ("CR total only"), warm-up share
  unknown; neither → missing. The calculated CR in the reconciliation needs all three sheet figures (an unknown part is never 0).
* **0 cast, not confirmed** as a no-casting day: its own status, no daily rate (never "÷ 0"), left out of both sides of the period
  and casting-loss rates, and named.
* **Leak test evidence**: a recorded failure of the model, or a recorded run that applies to it (the model's own record overrides an
  all-models record). "Not run" is never evidence; a date with "not run" and a run or failure is flagged as a log conflict. The
  follow-up window is the measured 90% lag itself (0 = same day); only without a measured lag is 3 days assumed, and stated.
* **Dies reference**: failures of dies with a die-matrix count ÷ their wheels cast; "All dies" only when every die with failures has
  a count, otherwise "Counted dies" naming the dies left out. The bar prints its own numerator.
* **Comparable dates**: a model rate uses dates with both the denominator's quantity and the stage sheet's coverage; none →
  "No comparable dates" and no rank.
* **Rework per 100**: one denominator for the range (model-wise if it covers every date with rework, else the register, else the
  one covering more operations, with the operations it lacks left out and shown). Repeats count operations per wheel and cause;
  minutes per recovered wheel include every recorded attempt on that wheel, on any date.

## Changes after the complete Fable check of round r3

* **Model & Defect**: a sheet is one stage **and** class (the Machining Stage sheet and the Machine shop CRAM sheet are two sheets);
  a rate uses dates inside the span of every sheet its rejects come from. Under a stage filter the Models table uses that stage's
  sheets only. A row or column whose rejects all fall on dates without a count has no rate ("all on dates without a count"); each
  Models cell says why it has no rate and how many rejects its rate leaves out.
* **Air Leakage**: the die matrix counts every wheel of the cohort, including wheels cast on dates without test evidence; that
  share is stated, and with half or more of the cohort untested die rates and the dies reference are withheld. Failures outside
  the headline (no cast count or no evidence for their casting date) are named on the headline tile. A die drill-down uses the
  model's lag, follow-up window and test days.
* **Rework per 100**: the denominator is chosen from all causes (a cause filter never switches it) over the rework sheet's own
  dates inside the range; the dates are printed with the rate. A rework sheet with a single dated row has a one-day span.
* **Test log**: a model's own record overrides an all-models record without being a conflict; "run" and "not run" in the same
  scope, or a failure on a "not run" date, is a conflict.
