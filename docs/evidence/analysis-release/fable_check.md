# Complete Fable check of the analysis release

**First check (commit `3773fed`)** — arithmetic verified correct (all 31 Model & Defect rows recomputed; period rate 3.78% =
(2,992 + 726 + 232) ÷ 104,622; CR rule day classes; leak per-die figures, lag, coverage classes, S3 suppression; rework and WIP).
Findings: 3 high, 9 medium, 12 low. All addressed in `409d9f8`:

| Finding | Fix |
|---|---|
| H1 column values not reachable by touch/keyboard | every column is a button; a readout under each chart shows the value on tap, focus or hover; daily rates also as a table |
| H2 no die → casting-date drill-down | die bars, rows and a Die select open `&die=…`: that die's casting dates (counts) and machines |
| H3 Daily Reconciliation unusable on phones | wide tables become one card per row on phones; selected day and active tab scrolled into view |
| M1 Casting loss figures did not add up | parts sum and the unresolved adjustment shown; CR in the rate and excluded days named; source and missing fields drawn |
| M2 table above graphs | the card's table is under "Show as table" |
| M3 leak headline diluted by untested wheels | headline uses wheels cast by date up to the last test; works for any cohort; die rates flagged provisional with the untested share |
| M4 dead-end errors | Back / Reset filters / Try again; Previous day disabled at period start; "Back to all measures" never leaves the app |
| M5 Back loses place | scroll and focus saved per address and restored |
| M6 rate chart flattened by a low-volume row | scale from rows with volume; low-volume bars capped and labelled |
| M7 false 0% under a stage filter | the other stage's rate shows "–" |
| M8 validation gaps | null tables, register after dataThrough, tracker dates, unknown shop codes are listed problems |
| M9 three overall figures in one row | each named in the explanation |
| Lows | no-casting wording, WIP model list and empty range, note precedence, warm-up totals note, audit log, touch sizes, button roles, light-mode amber, unknown model/die/shift errors, app note reset and browser failure, rework repeats label |

**Re-check (commit `409d9f8`)** — H1–H3 fixed; M1, M3, M4, M6–M9 fixed; M2, M5 partly. New: N1 scroll not restored after the
reconciliation rows drill, N2 Casting loss table forced open on a day tap, N3 very long phone pages, N4 small items; orange and
green chart segments under 3:1. All fixed in `d074cbf` (no scroll recording while a screen loads; table stays closed; 8 rows on
phones, compact reconciliation cards, drill heading focused; die readout labelled; narrow tables never scroll; darker light-mode
orange and green; Forward restores focus) and covered by the end-to-end run (`N1`, `M4`, `M5`, `H1`, `H2` checks).

**Not checked by Fable:** a physical device for the MAUI app; dry-run publication probes (permission-blocked; covered by unit and
integration tests).
