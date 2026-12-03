# Dashboard page v34: the owner's redesign of the header and charts

The owner reviewed the November dashboard chart by chart ("can we represent this chart better", "also improve this", "check all tables and graphs", "also upgrade the header design") and approved the result ("go ahead and publish it"). The release changes how figures are drawn, not the figures. Every number, rule and check is the same as in v33, and the die tables are unchanged. All development, tests and screenshots use synthetic data. No plant data is in this folder.

## One colour meaning on every chart

| Colour | Meaning |
|---|---|
| Red | The loss above an approved target, and only that |
| Dark grey, mid grey, blue | CR, MR, CRAM (departments) |
| Three blues | CRAM stages, machining → PT → final; the latest catch is strongest |
| Neutral grey | A count with no status (models, causes) |

Before this release, red stood for "rejects" on most charts as well as "above target", and stage shades of red read as severity.

## What changed, chart by chart

| Chart | Problem | Now |
|---|---|---|
| **Header** | Overall shown twice; six equal tiles; "CR without warm-up and setting" a tile of its own | One large Overall figure with a bar against the 5% target. CR, MR, CRAM and warm-up are compact tiles, each with its own target bar. The CR-without-parts figure sits inside the CR tile, and Upload sheets moves up beside the title. All figures, pills and last-day values are unchanged. |
| **Daily overall rejection** | Every day above target, so 25 red dots said nothing. A low-volume day's spike read as a quality event. The wheels-cast axis ran into the rate's "0%". | Neutral line, with the worst day emphasised and labelled with its wheels cast when it cast under half the median day ("only 546 cast"). The month's Overall is a dotted reference, named in the key. The lower panel shows rejected wheels per day split CR / MR / CRAM, on its own titled scale. No-casting (◇) and stopped (□) days are marked on the rate's baseline. |
| **Where the month's rejected wheels were booked** | CR's parts were bars on the departments' scale, so the bars seemed to add up to more than the month; the order differed from the headline's | One bar per department, largest first. CR's bar is divided into its parts (unreconciled CR striped), each named with its wheels and share. |
| **CRAM by model** | Every bar red, including models within target | CRAM blue; ▲ still marks a rate above target |
| **Where CRAM is found**, **CRAM defects by stage**, **Models: where its CRAM was found**, **Cost (sample)** | Stage reds read as severity | The CRAM stage blues; whole-percent shares |
| **Models: daily CRAM %** | The line ran straight across days without machining; no reference | Gaps where nothing was machined; the model's own month rate as a dotted line |
| **Models: top defects at each stage** | Twelve red bars | Each stage in its department's colour |
| **Defects: Pareto** | Red bars | The selected department's colour |
| **Defect by day** | GDC and "CRAM at machining" were near-identical reds | Department greys and stage blues, every part distinct |
| **Model × defect** | "Darker = more", yet every cell looked alike, because the shading started at 0 and the counts are close | Shading spans the smallest to the largest count shown, in blue |
| **Rework: daily %** | Two near-identical browns; lines across days without production; axis to 50% for data under 40% | Amber, dark and dashed grey, each named at its line end; gaps on days without machining production; the axis fits the data |
| **Die-wise rejection** | Full-width single-colour bars | Each bar split casting / CRAM, with a key; the label gives the count and its share of wheels cast; width capped on wide screens |

**Tables:** reviewed and left unchanged. **Sample cards** (machines, cost, recovery): kept until real data arrives.

## Tests

The redesign changed what three tests read; each still checks the same rule:
- **O2:** the breakdown's bars, CR's parts and their lengths.
- **O3:** neutral dots, one emphasised worst day, one CR, MR and CRAM part per day with that department's rejects, and the month in the key.
- **G40:** each die bar split into casting and CRAM, in the ratio of the die's own counts.

New test **O16** checks each header bar against its rate and target.

Four mutants were re-aimed at the new code (O-c, O-e, O-l, O-v), and seven were added: O-z1…O-z6 and G-bp. That makes 205 mutants.

**Found by the dashboard's own check of the live page.** After version 39 was opened, the dashboard flagged the new Models heading "Where its CRAM was found". It was a drawn element that started with text, and the dashboard requires drawn elements to start empty or with "—". It was fixed in version 40 ( only). New test **O17** checks every drawn element of the page, and fails on version 39's build; mutant O-z6 restores the text.

## Publication

Page only, as store version 39, then version 40 for the heading fix (`publication_record.json`). The die datasets are unchanged at version 7.

## Checks

| Suite | Result |
|---|---|
| Overview O1–O17, upload U1–U9, die card G1–G49, load L1–L17 | pass |
| Die importer (41), WIP importer (38), builder B1–B18, verifier (9) | pass; the build reproduces byte for byte |
| Contrast | 0 of 17,372 below the minimums, light and dark, 5 widths |
| Phone and tablet, 10 device profiles | pass |
| One-writer, design, labels, leak, reader, Replace | pass |
| Mutation | Interrupted by a worker restart after 54 of 205, all detected (`results/mutation_result.json`). v34 was superseded live by v35, whose build contains all of v34; the complete run is on v35 (`../dashboard-v35/results/mutation_result.json`). |
| Clean clone | `results/clean_clone.txt` |

Screenshots: `screenshots/` (synthetic September test data).
