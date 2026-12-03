# Dashboard page v32: Astra's review of v31, and the Overview redesigned

Astra reviewed PR #26 at `4f786bb`. Her verdict:
- **Use** v31 for the morning quality meeting and supervised November die reviews.
- **Hold** routine unattended imports.

She confirmed the original monthly-total fix (3,748 in the hero line and the breakdown, and the 84 excluded rejects named). She closed H3, M1, M2, M3, L1 and L2 of her v30 review, and found two High and three Medium findings, plus a conditional limit on the digest cache. All are fixed here, with tests on synthetic data. The owner also asked for a better design of the two Overview cards, which is in this release. No plant data is in this folder.

## Astra's findings

| Astra | Fix | Test |
|---|---|---|
| **High. An editor change stopped Replace but left the earlier preview on screen.** The editor id was taken after parsing, and an unavailable id was `null` on both sides of the comparison. | A selection belongs to one editor, identified by a **non-empty id taken before the workbook is read**. The workbook, its preview, the Replace job and the confirmations are all **discarded**, leaving only a message, in four cases: <ul><li>the id cannot be read;</li><li>it changes during the read;</li><li>it differs when Replace is pressed;</li><li>it differs when the dialog is opened again.</li></ul> | U3 (extended: nothing of the workbook stays visible after the refusal), U4 (change during the read), U5 (no id), U6 (dialog reopened after a change) |
| **High. A blank warm-up or setting count gave a misleading explanation of casting loss.** Blank warm-up on 1 Sep: the warm-up bar fell and "CR not split by the stage sheets" rose, blaming the stage sheet. | CR's split is **reconciled date by date**. A date counts toward the split only when its warm-up and setting are present and its stage-sheet casting defects + warm-up + setting equal that date's CR. Any other date's CR stays whole, in its own row, with the date and the reason ("warm-up blank", or "CR 60, its parts 160"). Overall and CR totals are unchanged. | O10 (Astra's blank warm-up case), O1 (the complete month on this rule) |
| **Medium. Opposite daily differences could cancel.** CR 5 and 5, stage casting 10 and 0: the month looked fully explained. | The same per-date rule: both dates stay whole and are named. | O11 (+5 on one date, −5 on another) |
| **Medium. No complete date read as "0 rejected wheels".** | With no complete register date, the hero line reads "—", the breakdown says "Overall unavailable · no complete register dates", and the recorded rejects are given apart. | O12 (MR blank on every date: 3,666 recorded rejects said apart) |
| **Medium. A valid import failed its digest in the browser.** `ＡLPHA` and `𠮷BETA` sort differently in Python and JavaScript. | The digest's canonical form is defined in **bytes**, identically in the importer and the page: <ul><li>each field is its UTF-8 bytes prefixed by their length and a colon;</li><li>rows are sorted by their bytes;</li><li>each row is prefixed by its length.</li></ul> No separator can be mistaken for content, and no language's string order is involved. | die case `unicode`; G48: the page verifies the importer's own tables for those names |
| **Conditional. The digest cache was keyed by array identity.** | The page rebuilds the canonical bytes on every check and rehashes whenever they differ from the bytes last hashed. A table changed in place is never passed on a stale digest. | G49: a defect quantity changed in place in a pinned array withholds "Top defects" after a redraw |

## The Overview redesign (owner)

The owner's screenshot of the November Overview showed:
- every day above target, so 25 red dots said nothing;
- an axis stretched to 25% by one day;
- floating no-casting markers;
- a half-empty breakdown card with a long caption.

The redesign:
- **Each card leads with its finding**, written from the data:
  - "23 of 26 casting days above the 5% target; the worst, 29 Sep, at 11.7%";
  - "3,839 rejected wheels in the month: CRAM 53% · CR 42% · MR 5%".
- **The loss above target is one shaded band** between the line and the target, following the line to each crossing. Red still marks only days above the approved target. The worst day is labelled, and the axis fits the data.
- **A no-casting day is a hollow diamond where its wheels-cast bar would be**, in the strip below.
- **The breakdown is grouped by department**: CR's total, then its parts beneath it (thinner bars, muted labels), then MR and CRAM. The caption keeps the definitions and the dates whose CR stays whole.
- The contrast audit treats the shaded band like the other background bands: the line and dots carry the values and are measured. Contrast: 0 of 17,152 below the minimums.

Screenshots: `screenshots/` (synthetic data) at 390 and 1366 px, light and dark.

## Also found

The older harnesses' stand-ins for the user capability had no `id()`, so the reader and Replace suites stopped at the new identity rule. The live capability provides `id()`, so the stand-ins now do too.

## Publication

Published as store version 36 on the owner's go-ahead. The page checks the new byte-form digests, so the die tables (datasets version 7, same figures), the five new parts and `index.html` went in **one atomic batch**, read back and verified (`publication_record.json`). The owner then opened the page: no failures, the Overview rendered with the November figures, and on every November date CR equals its parts.

## Checks

| Suite | Result |
|---|---|
| Upload U1–U6, Overview O1–O12, die card G1–G49, load L1–L17 | pass |
| Die importer (41), WIP importer (38), builder B1–B18, verifier (9) | pass |
| Contrast | 0 of 17,152 below the minimums |
| Mutation | **189 / 189** (187 on the full run; two test weaknesses fixed, see `results/mutation_result.json`) |


See `results/` and `../../TEST_EVIDENCE.md` §48.
