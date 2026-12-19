# R106 consolidated review

Use invented bookings on isolated test systems. Keep both the plant sheets
and the DPR in use. This review does not authorise plant installation,
parallel running, live capture or retirement of either record.

## Acceptance checks

1. Pair a machining count of zero with setting loss. Investigate “Rejects
   at zero” even if the period totals reconcile. A real count of one with
   one setting wheel is different from an idle machine. Do not subtract
   setting twice or transfer a loss to another shift.
2. Save a zero without a model or cavity, as the tablet does. Match the day,
   shift and machine, plus casting cell at GDC. A different machine, cell
   or shift must still show a missing count. Read coverage alongside any
   rate based on positive period totals.
3. Correct only remarks on an earlier PO, PT or FI rejection with no
   machine. Keep the submitted fields exactly. Check the original at
   amendment approval. A new entry, a move or a change to other fields
   requires the applicable current checks. A historical row can be
   corrected without assigning its loss to a machine on the tablet.
4. Compare active rework names, booking points, sequence and ordered
   causes to a separate approved reference. A missing reference or
   mismatch prevents a clean trial diagnostic, even with matching counts.
5. Inspect model, customer and cavity groups after recording an idle
   machine. The idle count creates no placeholder group. Keep actual
   mapping problems visible.
6. Recalculate both worked examples. New machining input is gross.
   With 200 machined and four setting wheels, production is 196. Six MR
   wheels give 3.06% and a balance of 190 before other losses. Keep
   historical net counts as entered.
7. Run the B3 setup test with and without existing station history. The dry
   run and rejected setup must leave history unchanged. Verify the new
   machine mapping separately after a successful save.

## Trial configuration

Keep the active file at `Register:MakerFlowPath`. Configure
`Register:ApprovedMakerFlowPath` with a separate, independently reviewed
read-only snapshot in the same MakerFlow JSON format. Store both outside
Git. Only the operations are compared. Daily assignments are checked
against the current roster and master. A comparison cannot establish who
approved a file. Protect the reference independently and never point both
settings at the active file. This diagnostic does not change booking rights.

## Regression checks

Run the unit and SQL integration projects and the register basic suite.
The loopback walkthrough runs `tools/register/practice/r106-history.cjs`
against synthetic returned bookings. The practice stage tests exercise
model-free zero counts. The workbook builder checks the original guidance
before preparing the browser example. Use the [practice guide](../../tools/register/practice/README.md)
for synthetic packaging. Keep the private review copy out of Git.

The [open decisions and physical checks](R104_REVIEW.md#decisions-still-open)
remain open. This round changes neither the production basis nor the
business rules for attributing a loss to the next producing day.

The browser walkthrough treats a cancelled approval click, failed dialog
or late queue read as an unproven queue. The final Close still requires
a successful in-time read showing no pending approvals. Keep the strict
deadline and disabled-button regression cases enabled.
