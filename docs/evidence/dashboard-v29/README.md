# Dashboard page v29: room to grow (trimming and a split page), Astra's review of v28, and a complete Fable check

Three things are in this round:
- the two space options the owner chose (1: trim; 3: split the page into several store documents; the sample studies are kept);
- Astra's eight findings on v28;
- a complete, independent Fable check before publishing, with every finding fixed.

Every reproduction is a test on synthetic data. No plant data is in this folder: the approved layout is listed by its SHA-256 only, and a scan of this folder for the plant's 13 model names finds none.

## Space: why and how

v28 was stored as one document of 245,623 of 262,144 bytes, with almost no room for anything new. The v29 source with comments is 283,480 bytes, too big for one document.

| Option | What it does | How it is proved harmless |
|---|---|---|
| **1. Trim** (`tools/build_page.js`) | Removes script comments and indentation (kept inside template literals), CSS comments and indentation, and HTML comments (kept inside `<pre>` and `<listing>`). | Each script's syntax tree (acorn 8.14.0) must equal the source's. The stylesheet css-tree 2.3.1 generates must equal the source's. The HTML element tree (parse5 7.1.2) must equal the source's. The build refuses otherwise. |
| **3. Split** | `index.html` plus one stylesheet and one file per script, each named by its SHA-256 (`rj.<hash8>.css`, `rj-<n>.<hash8>.js`). The dashboard type loads a `<script src>` or stylesheet `<link>` that names a stored file, and runs scripts in order. | Each script registers on its **last** line with the hash of its code. Each stylesheet sets its own `--rj-css-<n>` with its hash, in a rule that must be top level. A small inline check compares them with the list in `#rj-parts`. It re-checks every 1.5 s, up to 7 times, and otherwise names the missing, cut-short or stale part in a warning at the top. The warning is removed once every part has arrived. |

Result (as finally published): the largest document is now 86,105 bytes, and the total is 244,313 bytes (`results/build_size.txt`, `MANIFEST.json`). Each document has more than 170 KB of headroom.

## Astra's findings on v28

| Astra | Fix | Test |
|---|---|---|
| **High 1.** An empty or cut-short defect table read as "no defects" | `die_rejects` carries `defect_rows`, the defect table's row count. The page withholds "Top defects" (with a flag line saying why) in these cases: <ul><li>the defect table is missing ("Withheld") or did not load ("Not loaded");</li><li>its row count differs;</li><li>the totals disagree on the count;</li><li>a quantity is not a whole number;</li><li>it belongs to another import or month;</li><li>a die's detail does not add up to its casting defects and CRAM.</li></ul> | G11–G14, G17, G19, G20 |
| **High 2.** Two imports at once could race | Both importers hold an OS lock (`flock` on `out/.import.lock`) for the whole run. A crash releases it. | `lock` cases in both importers. Fable: 12 simultaneous runs gave 1 accepted and 11 refused; kill -9 while holding the lock left CURRENT intact. |
| **Medium 3.** "All dies" showed 0 or unqualified partial counts | A column with no recorded value reads "Not reported". A partly blank column reads "N counted", with "M dies blank" on a second line. A sheet Total with no value reads "—". The foot line names the rejects each rate leaves out. Total counts dies without production that report either stage. The foot line is never clamped on phones. | G13, G16, G18 |
| **Medium 4.** Invalid % controls passed | With production, a die's % must be numeric and agree. Without production, only blank or `#DIV/0!` is accepted. The Total row's % must be numeric. | `pcttext`, `pctref`, `pctblanktotal`, `pctbad`, `pcttotal` |
| **Medium 5.** An approved layout could be overwritten or edited | `--write-layout` writes a *candidate*, only to a new file. `tools/approve_layout.py` writes the approved file, only to a new file, with a SHA-256 over the whole document (lists, version, who, when). `parse_die.py --layout` also requires the file's SHA-256 to be listed in `tools/approved_layouts.json`, which changes only through a reviewed commit. | Layout cases: <ul><li>overwrite;</li><li>candidate;</li><li>edited after approval;</li><li>forged and re-hashed;</li><li>not listed;</li><li>approval overwrite.</li></ul> |
| **Medium 6.** Reference line at 2.98:1; contrast-audit false passes | The line is drawn in the muted text colour at 1.5 px and labelled "Model average x.x%" (5.78:1 light, 6.83:1 dark). The audit now: <ul><li>counts chart marks toward its result;</li><li>measures strokes, vertical lines included;</li><li>measures phone cell labels;</li><li>samples gradients at 10 steps;</li><li>measures text hidden only from screen readers.</li></ul> | G15; audit self-test X0–X3 |
| **Medium 7.** An older month silently became current | A month earlier than the current import refuses unless `--allow-older` is given. A month after the current calendar month refuses. | `older`, `future` |
| **Low 8.** The builder duplicated scripts the browser moves | Script order and overlap are checked against the parsed tree. A script the browser would move is refused. | B9, B14 |

## Fable check (before publishing)

Fable found nothing High and eight Medium. Every Medium and every actionable Low is fixed:

| Fable | Fix | Test |
|---|---|---|
| M-1 A part cut short, or a stale part with the right name, passed the load check | Registration on the last line, carrying the code's hash; the syntax tree of the file minus that line must equal the code's | L7, L8; B11, B16 |
| M-2 The load check ran once | Re-checks every 1.5 s, up to 7 times; the note is removed when the parts arrive; **proved on the live dashboard type** (below) | L9; live test |
| M-3 A missing defect table read "—" | "Withheld" with a flag; a table that failed to load reads "Not loaded" | G17 |
| M-4 The foot line was incomplete and clamped on phones | Total counts one-stage dies without production; the foot is not clamped | G18 |
| M-5 The die table overflowed at 1366 | "M dies blank" on a second, muted line | G16 (every model, partly blank state included) |
| M-6 The audit skipped `aria-hidden` text; calendar numerals were 4.1:1 | Measured. The "above" calendar cell is darker (70% of the bad colour mixed with black) | Contrast audit, 0 failures |
| M-7 Sources the builder's checks did not cover | The builder refuses: <ul><li>`defer`, `async`, `integrity` or `nomodule` on a split script;</li><li>a script inside `<template>`;</li><li>a keep-inline script outside flow content;</li><li>a stylesheet marker that is not top level.</li></ul> Each stylesheet has its own property. `"use strict"` keeps its meaning. | B15, B16 |
| M-8 A non-empty folder was replaced; an unclosed `url(` hung | A non-empty folder without `MANIFEST.json` is refused. An unclosed `url(` fails with a message. `@charset` is refused. | B15 |
| Low: future month, forged layout, case-duplicate dies | Refused (see Astra M5 and M7); "S1" and "s1 " are one die | `future`, layout cases, `dupcase` |
| Low: design | <ul><li>Chart text is ≥ 12 px at 1024 (D2 now checks 390, 1024 and 1366).</li><li>Calendar buttons are 44 px on touch.</li><li>The selected tab clears the rail's fade, and the fade ends at the rail's end.</li><li>The load-error state says it once.</li><li>The warning says figures may be incomplete.</li><li>`defect_rows` must agree on every row.</li><li>Negative defect quantities are refused.</li><li>The MANIFEST records file and stored bytes.</li><li>`--write-layout` exits 0.</li></ul> | D1–D4, G-suite |

Left as they are, by choice:
- **`fn.toString()`, `document.currentScript` and comment nodes change in trimmed scripts** (Fable a3, a4, a13). The page uses none of them. The dashboard type shows each calc's function text to readers, and that text now has no comments.
- **The importers' test hooks** (`IMPORT_PAUSE_AFTER_LOCK`, `DIE_FAIL_AFTER_CSV`) act only when those environment variables are set.

## Found on the live type, fixed before publishing

The live test (below) ran the page in the real dashboard type. Its check reported two things the local preview cannot see:
- **A write outside a drawing.** v29's tab rail marked itself with a `data-` attribute. The dashboard type's "one writer" rule allows only class, style, hidden, aria-* and a few others there. The rail is now remembered in memory. `harness/v29stray.js` records every DOM write outside a drawing; v28 and v29 now both write none.
- **Three drawn headings stored with words in them** ("not_empty"). This was already present on the published v28 page. They are now stored with "—", as the rule asks.

After both fixes, the live check reports no faults in the page. Its only failures are the calcs whose tables the test deliberately leaves out.

On the real dashboard, after publishing, the dashboard type's own check of the page reads **passed**, with nothing in `runs`. This means no code stopped, every dataset loaded, and no mark disagreed with its data. The v28 page's check had read *failed* because of the three headings.

## Second Fable check (on the published page, before the files were sent)

The owner asked for another complete Fable check before the files and the review prompt went out. It ran on v29 as published (`fable_check_2.md`; the first check is `fable_check_1.md`). Nothing was High. The first check's fixes held, except the die table's width and future dates in the WIP importer. Four Medium findings remained; none showed a wrong figure. All four, and the Lows, are fixed:

| Fable (2nd) | Fix | Test |
|---|---|---|
| M-1 The die table still overflowed: at 1366 in partly blank states, and at 768/1024 with no sign that it scrolls | The table fits at 1366 in the harshest state: "No production" replaces "No production recorded", and the cells are narrower on screens wider than a phone. Where it cannot fit (768, 1024), the box is focusable and labelled ("scroll sideways when it does not fit"), and a shadow at its edge shows more columns. | G30 (1366 harsh state with a long model name; 768/1024 box) |
| M-2 The layout pin could be bypassed with `--approved-list` | The option is gone, and any unknown option is refused. Only the repository's `tools/approved_layouts.json` counts. The test suite alone points elsewhere, through an environment variable that prints "TEST LIST IN USE". Every import records the list's path and SHA-256 in `die_checks.json`. | die case `list` |
| M-3 The WIP importer accepted future dates | A count dated after today is refused, as for die months | WIP case `future` |
| M-4 The suites missed 12 kinds of wrong die-card figure | New tests check each against this suite's own computation: <ul><li>G21: the weighted model average, its label, and the bar colours;</li><li>G22: the note's counts;</li><li>G23: the month heading;</li><li>G24: a defect table from another month;</li><li>G25: totals holding two months;</li><li>G26: a defect table that failed to load;</li><li>G27: the ◆ tooltip;</li><li>G28: the foot line at 360;</li><li>L10: a stale stylesheet.</li></ul> `v29stray.js` now gives a verdict and clicks through the page: every tab, every select option and every button, at 1366 and 390. | G21–G30, L10–L13; mutants G-w … G-aj |
| Low · load check | The warning is now the drawing `rjLoad`, stored empty, so it no longer writes outside a drawing. If that drawing cannot run because a part is missing, a fallback takes the element itself. It re-checks every 10 s for as long as a part is missing, so a late part clears it. It reports parts that ran in the wrong order. It names the first missing part as the cause and the parts that stopped with it separately ("did not load or did not run completely"). | L9, L11–L13 |
| Low · builder | Refused: <ul><li>a `<style>` inside `<template>` or `<svg>`;</li><li>`<style media="print">`;</li><li>a `<script>` inside `<svg>`;</li><li>a split page without its load check (test fixtures use `--no-load-check`, which MANIFEST.json records as `load_check: false`).</li></ul> Removing an HTML comment no longer removes its line. Rebuilding into a folder replaces or removes only the files the earlier MANIFEST names, and never overwrites a file no earlier build made. The tree check joins adjacent text before collapsing whitespace. | B17 |
| Low · data | Defect rows under a stage marked not reported withhold that die. A model spelled two ways ("beta 17" / "BETA 17") is refused. The note counts Bajaj models as Bajaj and any other customer as "other". A defect list from another month names both months. | G29, die case `modelcase`, G22, G24 |
| Low · contrast | The "within target" calendar swatch has a 1 px outline (its fill alone is 1.3:1 against the card) | contrast audit |

Decisions:
- **Calendar weekday buttons.** These are 34–38 × 44 px on phones. Seven columns cannot each be 44 px wide in the 302 px table at 360 px without scrolling sideways. They meet the WCAG 2.2 AA target size (24 px), with 2 px between them.
- **Clamped notes on phones.** These still open on tap only. There is no keyboard route, because on a phone there is rarely a keyboard.
- **Removing `.import.lock` by hand during a run.** This still lets a second import in. That is a deliberate act; the importers never remove the file.

`tools/check_publish_plan.py` now does what was done by hand. Given a read of the store and the build's MANIFEST, it lists the parts to write. It refuses if a stored file has the same name but other content, or if the build has no load check (`load_check: false`). After publishing, it verifies every file by SHA-256. Clean-up policy, following Fable: keep the parts of the current and the previous build for at least 30 days, since a page left open keeps the parts it loaded.

The fixed page was published as store version 32. The plan wrote only the two parts that changed (the stylesheet and rj-5), then `index.html`, pinned to version 31. `verify` then found all seven files with their SHA-256.

## Publishing order

The parts are separate documents, so the order matters (Fable):
1. the tables;
2. the new parts, never overwriting a name, each read back and compared by full SHA-256;
3. `index.html` last, pinned to the version read.

The previous build's parts are kept for at least one cycle. Only files named by neither the current nor the previous MANIFEST are ever deleted. The v28 single-file page is kept as the rollback. See `publication_record.json`.

## Checks

**Mutation check** (`tools/mutation_check_v29.py`, 75 mutants, run in three parallel shards): 69 detected on the first run. The six survivors were gaps in the tests, not the page. G-p4, G-p5 and G-t3 in the die card are now covered by G19, G20 and a G18 fixture die that keeps a value in an unreported stage. A-a, A-b and A-d in the contrast audit are now covered by self-test X2 (a grey that passes at both ends of a gradient and fails only mid-way), X4 (a page whose only fault is a chart mark) and X5 (visible aria-hidden text). All six are detected after the change, so **75 / 75** are detected. Every unmutated baseline passes first.

After the second Fable check the mutation check grew to **105 mutants**: the 75 above, with anchors updated, plus 30 for its fixes. 104 were detected on the first run. The one survivor, G-aa (Hero and Bajaj counts swapped), passed only because the synthetic tables hold two of each; G22 now uses an uneven mix (2 Hero, 1 Bajaj, 1 other) and detects it. **105 / 105.**

See `results/` and `../../TEST_EVIDENCE.md` §45. Build: `npm install acorn@8.14.0 parse5@7.1.2 css-tree@2.3.1`, then `node tools/build_page.js analysis-dashboard-page-v29.source.html <empty folder>`.

## Still open

- The plant's recheck of the casting Total. The layout approval is interim, pending plant confirmation.
- A minimum volume for die rankings. Astra proposes 2,000 eligible wheels per die, for RJWL to approve.
- The reviewer's AA recheck; the WIP answers; the November Replace; the leak-test reply.
