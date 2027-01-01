# R137 guided booking review

Engineering review with synthetic examples only. No change to calculations, schema, roles, approval authority or live connections. Register and assistance remain off, with two approval levels. Keep the existing sheets and DPR.

| Work | Review check |
|---|---|
| 1 | New entry on the shift board opens a choice of supported entries. |
| 2 | Guided saves do not offer a copy of the last wheel. Existing direct paths remain for comparison. |
| 3–4 | One step at a time. Required choices gate review and submission. |
| 5 | GDC uses cell, machine and rejection type or rework operation. |
| 6 | Machining uses machine and rejection type or rework operation. |
| 7–9 | Post Operations, PT and FI use the existing stage-specific lists without a machine step. |
| 10–11 | Save and book the next keeps only the current station context, cell, applicable machine and category or operation. Backtracking invalidates later choices. |
| 12–14 | New wheel details and capture time, one booking action at review and a separate Keep Draft action. Resume in the same shift. |
| 15–17 | Calendar with the existing 366-day boundary, explicit shift, searchable model matrix, cavity and defect or cause buttons. |
| 18–21 | Machine suggestions remain advisory. Check discrepancies, changed readings and confirmation of running counts using the existing production path. No distribution of machine totals. |
| 22–24 | Exercise HOLD, offline recovery, duplicate checks and one-wheel quantities with the existing service and outbox. |
| 25–26 | Hindi wording, focus, narrow screens and tablet checks. Hardware still requires a separate trial. |
| 27 | Run practice/r137.cjs on 01 for one plus ten entries of each kind per station. Count from New entry through Save, excluding sign-in and shift selection. Use R137_RECOVERY=1 with one entry for a separate draft check. |
| 28 | Keep the 16-operation and 56-cause check. A synthetic catalogue cannot certify a private list. |
| 29 | Recheck count correction after dialog creation, reversal and save races, workbook conversions and both SQL settings. |
| 30–32 | Run verify.py suites, independent probes and review the synthetic browser kit separately. See accompanying evidence for actual outcomes. |

## Decisions for the plant

Confirm whether the direct shortcuts and older Repeat action should be removed, whether the sole booking action should apply outside guided entry, and whether context may persist after leaving the form. No implicit model or cavity choice. Keep current setting and warm-up validation and mandatory casting date and shift. Check the station sequence, terminology and tap counts on real tablets before any rollout.

Outstanding decisions from prior rounds remain open, including counter meaning, mapping and tool source, allocation conflicts or changes, multi-cavity totals, timing and correction of shift counts, stale or late readings, reset authority, expired entries, HOLD deadlines, HOD verification, station and machine choice and outstanding catalogue rows. Simulated dashboard readings cannot establish live capture.
