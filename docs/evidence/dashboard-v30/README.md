# Dashboard page v30: Astra's review of v29, and the morning-meeting redesign

v30 does two things:
- it fixes every finding in Astra's review of v29;
- it ships the first release of the owner's redesign for the morning quality meeting: card-level source labels, the two Overview charts, and the die chart's count/rate switch with a defect drill-down.

## Part 1: Astra's review of v29

Astra reviewed PR #24 at `ea71782`. Her verdict was to use v29 for supervised November die reviews, and to hold routine imports and official die rankings. On intact synthetic tables her independent figures matched the page. She found one High finding, six Medium and one Low, and pointed out gaps in the tests. Every one is fixed here, with tests. Every reproduction is a test on synthetic data; no plant data is in this folder.

## Astra's findings

| Astra | Fix | Test |
|---|---|---|
| **High.** A totals row lost or duplicated gave a credible but wrong rate (Total 5.12% became 4.92% or 5.26%). A defect renamed to another defect of the same die and stage passed. | The importer writes the totals table's own controls on every row: `table_rows`, `table_production`, `table_rejects` and `defect_qty` (`tools/parse_die.py`). The page then checks the totals and the defect list. If the totals fail, the card is not shown and the note says why. If the defect list fails, "Top defects" is withheld and the flag says why. <ul><li>**Totals:** every row carries the same controls; each die appears once; the row count equals `table_rows`; wheels cast and rejects add up to the controls.</li><li>**Defect list:** each model, die, stage and defect appears once; every detail belongs to a die in the totals; the quantities add up to `defect_qty`.</li></ul> | G31 lost row, G32 duplicated row, G33 altered figure, G34 a table without controls, G35 renamed defect, G36 detail for an unknown die, G37 a changed quantity; die cases check the controls on every accepted import |
| **Medium.** A part whose code was changed while its registration line was kept cleared the load warning | Each part's code is a function kept on the page's own `#rj-parts` element (`rjFn`), called at once with `this = window`, then registered there (`rjParts`). The load check computes the SHA-256 of that function's source text (`Function.prototype.toString`, the code that actually ran) with a small in-page SHA-256. It compares the result with the full hash in `#rj-parts data-code`. | L14 (Astra's case: "Model average" changed, registration kept → rj-5 named); B18 (the hash is the function text's; the file runs the code with `this = window`) |
| **Medium.** The builder certified an emptied checker; the verifier certified a release with a file left out of the MANIFEST | The checker is one known implementation, `tools/load_check.js`. The builder inserts it and refuses a `data-keep-inline` script that is neither empty nor exactly that file; it also refuses a second one. MANIFEST.json records the inserted checker's SHA-256. `tools/check_publish_plan.py` derives the required files from `index.html` itself (`<script src>`, stylesheet `<link>`, `#rj-parts`) and requires exact agreement with the MANIFEST and the recorded checker hash. | B18; `tools/test_publish_plan.py` (9 cases: omitted file, extra file, emptied checker, no load check, clobber, missing, stale index, plan, verify) |
| **Medium.** The older-period guard failed open in both importers | When `CURRENT` names a run that cannot be read, both importers now refuse; they no longer skip the check. `--allow-older` replaces it knowingly. | die and WIP case `unreadable` |
| **Medium.** A blank Overall Rejection passed as 0; `#REF!` passed in a zero-production Total row | A die whose stages report rejects must carry its Overall Rejection, checked before its %. Without production the Total row's % may only be blank or `#DIV/0!`. | die cases `noverall`, `zeroref`; `zerodiv` accepted |
| **Medium.** An inherited test layout list could advance a routine output folder | `PARSE_DIE_TEST_APPROVED_LIST` is honoured only for an output folder inside `PARSE_DIE_TEST_OUTPUT_ROOT`, which only the test suite sets. Otherwise the importer refuses before anything is written. | die case `testlist` |
| **Medium.** The tab holding the plant die card said "Sample data" | Each card now says where its figures come from: <ul><li>the die card's title carries a green **Plant workbook** label;</li><li>a separate amber **Casting total under review** label appears only while some die's sheet Total differs;</li><li>each sample study carries a yellow **Sample breakdown** label;</li><li>the tab is renamed "Dies, machines & shifts" and has no dot (see Part 2); its tooltip and screen-reader text say it holds the plant's die-wise workbook and sample studies, each card labelled.</li></ul> | G38 |
| **Low.** The die note was clamped on phones with no keyboard route | The note is never clamped | G39 (at 360 px its whole text is visible) |

**Astra's notes on the tests:**
- The one-writer check (`harness/v29stray.js`) no longer caps selections at eight.
- It counts an action only when the action took effect.
- It adds a keyboard pass and a run with data arriving late (the local preview's `_delay_ms.txt`).
- It has a self-test that must fail: a twelfth select option making a forbidden write.
- Result on the final build: 246 mouse actions and 254 keyboard actions, at 1366 and 390 px, with data immediate and late; no write outside a drawing. The self-test fails as it must.

Astra accepted the calendar sizing (34–38 × 44 px).

**Found in the live test, not in the review.** The dashboard re-mounts the page in the same window whenever its files change. Any registration kept on `window` therefore survives into the next mount. On the published v29 page this can raise a false "loaded in the wrong order" warning after an update. v30 keeps every registration on the mount's own `#rj-parts` element, and an earlier mount's checker stops once its element is gone. Page-level listeners are replaced on each mount (`RJ.on`), never added again. Tests: L15 (two re-mounts, no warning), L16 (a re-mount missing rj-3 still names rj-3), L17 (after two re-mounts, one tap opens a clamped note). The registration fix was also checked live on a private test dashboard with synthetic data: three re-mounts gave no warning and no page error, and a deliberately wrong part hash did raise the warning. The listener replacement came after that live check and is proved locally (L17); the final build's load check and part wrappers are byte for byte the ones checked live.

## Part 2: the morning-meeting redesign (first release)

The owner asked for a page that answers the morning meeting's questions. This release covers three of the five proposals; the investigation drill-downs and the action loop come later.

| Proposal | What the page now does | Test |
|---|---|---|
| **Source and approval on the card** | <ul><li>The tab reads "Dies, machines & shifts", with no dot.</li><li>The die card says "Plant workbook" and, only while a sheet Total differs, "Casting total under review".</li><li>A visible line states the rate basis: "Rates use wheels cast on each die. Casting rejection includes warm-up."</li><li>Sample studies say "Sample breakdown".</li></ul> | G38 |
| **One loss trend** | "Daily overall rejection" draws the overall rate line, with the 5% target above the GDC production bars, on one date axis. <ul><li>Red marks only the days above the approved target.</li><li>A day without casting is a hollow diamond; its tooltip reads "No casting · N rejects included in the month".</li><li>A day with no data is a gap.</li></ul> | O3, O4 |
| **One loss breakdown** | "Where the month's rejected wheels were booked" shows count bars, each with its share: <ul><li>casting defects, warm-up and machine setting (all within CR);</li><li>any CR the stage sheets do not split;</li><li>MR and CRAM.</li></ul> Machine setting is counted once, under CR. The bars add up to the month's Overall rejected wheels, which the hero line now states ("N rejected of M cast"). | O1, O2, O5 |
| **Two die questions** | The die chart has a "Rejected wheels \| Rejection rate" switch, defaulting to rejected wheels. <ul><li>Dies under 2,000 wheels cast carry "Low volume".</li><li>The rate view marks dies above the model average with ▲ and a neutral dashed average line, not red.</li><li>A defect Pareto for the chosen die (default: the most rejected wheels) sits beside the model's defect mix.</li><li>A die whose defect detail does not add up shows "Withheld".</li></ul> | G40–G43 |
| **Colour rule** | <ul><li>Red only for a missed approved target.</li><li>Model averages are neutral dashed lines.</li><li>Provisional figures are amber, with text.</li></ul> This applies to the die card and the two new charts. The older charts keep their palette for now. | G21 (as changed), G40, O2, O3 |
| **Layout** | The two Overview charts sit side by side at 1366 px and stack at 390 px, with no sideways scroll at 360 px. | O6 |

## What did not change

- **The figures, at first publication.** The plant's first November sheet, imported with the v30 importer, gave the same tables as v29 (249 checks agree), plus the four control columns. The corrected sheet of 2 Dec then replaced them (see above).
- **The parts.** The page is still `index.html`, one stylesheet and five scripts. Each script is now wrapped in its own function. The build is 268,853 bytes in seven documents, the largest (rj-5) 101,635 bytes against the 262,144-byte limit per document.

## The plant's corrected die-wise sheet (2 Dec)

The plant sent a corrected November sheet. Production is unchanged, and the casting Total now equals warm-up plus the defect columns on every die (before, it differed on 58 of 64). The plant also revised:
- warm-up on 24 dies;
- three casting defect columns;
- many CRAM figures.

Overall moves from 12,825 to 16,146 rejected wheels, of 236,381 cast.

The v30 importer refused the sheet as sent, for two reasons:
- **A casting heading re-typed with a line break.** Only the whitespace changed, checked column by column. It is approved as layout v2, and its file hash is added to `tools/approved_layouts.json` (interim, pending plant confirmation).
- **Two partly blank CRAM rows.** Two dies of one Hero model cast nothing in November but carry CRAM rejects (4 and 11). The plant typed only the non-zero cell and left the other CRAM cells blank. The sheet's own Totals read those blanks as 0.

  On the owner's instruction, the importer gains `--blank-as-zero "MODEL|DIE"`. It reads those blanks as 0 for the named rows only, and only where the block's Total cell is filled; that Total must still equal the 0-filled cells. A name that matches no partly blank row is refused, every other partly blank row is still refused, and each use is recorded in `die_checks.json`. Test: die case `blankzero` (generator modes `sparse` and `sparsebad`), plus mutants J-bz1 to J-bz4.

The sheet was then imported strictly, without the casting override:
- 66 dies;
- 253 checks, all agreeing;
- the casting Total differs on 0 dies.

The new tables were published (datasets at version 5). With no differing Total, the page no longer shows "Casting total under review" or the ◆ marks. The page itself did not change.

## Publication

Published to the shared dashboard as store version 33 (`publication_record.json`):
1. The two die tables were uploaded as new assets; the figures are unchanged, with the controls added.
2. One atomic batch updated `die_rejects` and `die_defects` (each pinned to version 3) and wrote the six new parts.
3. The parts were read back equal by SHA-256.
4. `index.html` was written last, pinned to version 32, and read back equal.

`tools/check_publish_plan.py` planned the writes and verified all seven files. Nothing was deleted, and the v29 page remains the rollback.

## Screenshots

`screenshots/` (synthetic tables) at 390 and 1366 px, light and dark:
- the Overview's two charts (`overview_loss_*`);
- the tab rail (`tabs_*`);
- the die card in each view (`die_wheels_*`, `die_rate_*`);
- the defect drill-down (`die_defects_*`).

## Checks

See `results/` and `../../TEST_EVIDENCE.md` §46.
