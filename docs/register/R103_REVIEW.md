# R103 • Production totals and offline master review

Use this build only for isolated review. Keep existing sheets and the DPR in use.
Plant installation, parallel running, live capture and sheet retirement remain on hold.
[R102 workflow checks](R102_REVIEW.md) and [open operating decisions](R100_REVIEW.md) still apply.

## Production figures

A positive gross count includes setting. Deduct setting once for machining production.
A positive historical net count already excludes setting. A zero in either format
records an idle machine without changing the basis of positive counts. A period
with positive counts in both formats needs reconciliation. Its combined actual
production and rate stay unavailable. Missing counts are distinct from recorded zero.

For the synthetic example, 200 gross less four setting gives 196 actual. Six MR
leaves 190 accepted and a 3.06% rate. A historical 196 net with four setting and
the same six MR gives the same rate. Adding a gross zero to the historical case
must keep the heatmap at 3.06% and the DPR comparison matched. Adding an unmarked
zero to the gross case must preserve the gross input of 200. Both shift orders
are covered in RegisterR103Rules.

Production sums use 64-bit integers across period rates, the report, machine
and die summaries, and DPR export and reconciliation. Individual entries keep
the existing limits. The existing analysis destination uses 32-bit counts.
Publication stops when production exceeds its capacity. Keep the register report
and review the period. Never truncate or split totals to force publication.
The database schema and the connected tablet cache are unchanged.

## Private browser workflow

1. Run the synthetic [practice build](../../tools/register/practice/README.md).
2. Run private_sample_check.py with the generated synthetic kit. It builds a
   second invented roster and runs r103-cells.cjs to exercise changing cells,
   clearing incompatible machines, the 360 px layout and resuming drafts in
   production, rejection and rework. Missing casting cells must stop the build.
3. For an authorised offline sample use private_sample.py on a fresh R103 template
   with the staged workbook and a new HTML destination outside source control.
   The cells come from eligible GDC machines. Review the counts manifest and
   missing numbers. No additional script is required.
4. Retain the distinction between the static roster and the approved daily
   machine, model and cavity assignments. The private sample does not set up a
   connected master. Only invented entries may be used for review. Never commit
   private inputs, output, screenshots or the counts manifest.

The basic suite includes the unit and SQL integration projects, synthetic
walkthrough and recovery, confirmed-profile reload checks, Hindi and bundle
checks, and recalculation of the worked example. Use separate disposable
databases. Device clock enforcement, physical handover, two-tablet tests and
mixed builds still need supervised evidence.
