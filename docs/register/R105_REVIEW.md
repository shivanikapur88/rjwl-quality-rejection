# R105 consolidated review

Review on isolated synthetic data only. Keep the existing sheets and DPR in
use. Plant installation, parallel running, live capture and retirement of the
sheets or DPR remain on hold. The [R104 decisions](R104_REVIEW.md#decisions-still-open)
remain open. No change to the operational configuration is authorised.

## What to check

1. Give one casting combination 100 wheels of output, then book a loss for a
   different machine, cavity, casting cell or shift with no count. The stage,
   model and customer rows must flag missing production. A recorded zero with
   losses is distinct from a missing count. The period ratio still uses
   approved period totals. A warning means the ratio needs investigation.
   Never move losses or infer idle machines to fill gaps.
2. Check the effective roster for every active rejection station separately
   for S1 and S2, including PO, PT and FI. Missing roster evidence or an empty
   roster prevents a clean trial diagnostic. Review each affected station and
   shift. A clean diagnostic alone cannot authorise a trial.
3. Historical net machining output stays net. New gross machining output
   includes setting wheels. With 200 gross, 4 setting and 6 MR, production
   for the rate is 196 and the rate is 3.06%. Do not subtract setting again
   from a net input. Mixed positive bases still require review.
4. Catalogue identity determines whether a model is known. A valid model
   with the word “Unknown” in its name keeps its rate.
5. Check the booking-point guidance for the selected profile in both
   languages. Total includes setting wheels and MR excludes them.
6. Build from a fresh directory. Check the R105 worked example, management
   workbook, browser and downloadable examples together. Use synthetic
   transactions and keep private review files outside Git.

## Regression entry points

Run the basic unit and disposable SQL integration suites. The report cases
are in RegisterR105Rules and the roster checks extend RegisterR104Rules and
RegisterR104Tests. Run the connected r104-connected.cjs against the confirmed
synthetic fixture, then stages.cjs against the practice kit. Follow the
[practice build guide](../../tools/register/practice/README.md) for the
distributed files. No mutation run.
