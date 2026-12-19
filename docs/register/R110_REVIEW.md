# R110 review guide

R110 continues the [R109 review](R109_REVIEW.md). The calculation basis, approved quantities, database layout and release holds are unchanged.

## Production warnings

For historical data, compare the same machine, production day and shift. If two gross wheels and three MR punches are recorded and a machine-only idle zero also exists, investigate both **Conflicting counts** and **Check deductions**. The 150% result is a signal to investigate. Do not cap the percentage or remove entries. A positive count for that combination takes precedence over an idle marker when assessing losses. A loss with zero output remains a separate warning when the affected combination has no positive count. Check missing output independently. Review both the management workbook and practice breakdowns.

## Two-tab delivery

Use two tabs in the same browser profile with synthetic entries only. While a pending list is visible, a peer refusal must replace the waiting message. Removing the refused record must clear it. With two pending records on the handover screen, complete one in the other tab. The remaining count must be one and Close must stay disabled. The observer checks approximately every four seconds while a waiting card is present. It defers refresh during a dialog or active send, and until online. Reading the queue cannot send a booking or close the shift. The offline practice ZIP is a separate simulation.

From the repository root, run the following in separate terminals with the project browser dependencies available.

    python3 -m http.server 5491 --bind 127.0.0.1 --directory src/Quality.Api/wwwroot
    node tools/register/practice/r109-peer.cjs http://127.0.0.1:5491

## Daily GDC assignments and rework references

Keep the five columns in order. Start the first assignment on row 2. The filter must start at A1, end in column E and include the last populated row. Use a larger template when needed. Legacy sheets without a filter still undergo full row validation. Staging stops at an Excel error cell and identifies its sheet and coordinate. Correct the source and repeat staging. Do not substitute a guessed identifier.

    python3 tools/register/practice/r104_masters_test.py
    node tools/register/practice/r109.cjs

## Questions for the plant

1. For GDC rework of an earlier casting, should the cell, machine, model and cavity be validated against the booking day, original casting day or master alone? Booking day remains provisional.
2. Should the gross machining warning include CRAM with setting and MR? The current warning uses setting and MR. CRAM remains outside the machining MR percentage.

Other outstanding items from earlier reviews remain open. Keep private master lists outside Git. Continue the existing sheets and DPR. Plant installation, parallel running, live capture and retirement of current records remain on hold.

## Hindi and visual checks

Review the four approval movement tables and the provisional machining comparison in both languages. Combined coverage labels translate each warning. Conflict and Review statuses use an amber background, including on total rows. The original booking reference and free-text reason must stay unchanged. Test these cases against a rebuilt synthetic kit with the following command.

    node tools/register/practice/r110-report.cjs "$OUT"
