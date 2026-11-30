# Shared analysis dashboard (claude.ai), page version 13 (store version 14)

`analysis-dashboard-page-v13.html` is the page as published (version 13): code and wording only (a few plant figures appear in its notes). The plant data itself is CSV files in the dashboard's store and is not copied here.

## Changes since version 12 (Astra fifteenth recheck)

| Finding | Change |
|---|---|
| **High.** Replace could publish workbook A's CSV under workbook B's name: B was chosen while Replace waited for the edit-permission answer. | **One frozen job per Replace.** When Replace is pressed, the job captures the tables, file name, checks, the editor's confirmation, uploaded files and rollback state. Choosing a workbook is disabled while the job runs: the picker is disabled and the reader refuses. A retry of the same selection reuses its files. A source counts as published only when its file **and** its metadata (`updated.by`, period) are this job's. Each published CSV is fetched back and compared where the page can fetch it, and any mismatch puts every source back. |
| Medium. An accepted day-level difference disappeared after publication: Data & KPIs recalculated monthly checks only, and the description only counted the differences. | **One set of twelve checks** (eight monthly, four day by day) is used by both the upload preview and Data & KPIs (`window.RJRECON`). Data & KPIs recomputes them from the published tables and names the days that differ. The descriptions name every accepted check with its difference, e.g. "Published with 1 differing check, reviewed by the editor: Day by day: CR (2 days differ: 1 Nov, 2 Nov)." |
| Medium. A shifted column turned production into a defect ("RECEIVED") and raised only a numerical difference the editor could accept. | **Header rows are validated before anything is counted**, in all five stage sheets: the model and production (received) columns; in GDC, the warm-up and rejected-quantity columns; and no production, rejected-total, model, customer, date, total or % heading in the defect area. Header problems are **structural**: the workbook is refused and the differences confirmation is never offered. |

## Acceptance runs

`upload_acceptance15.js` (result `upload_acceptance15_result.json`). The store fake serves uploaded files at `/_blob/<id>`.

| Case | Result |
|---|---|
| Z. Replace on A with the edit-permission answer held; B is chosen meanwhile (picker and a programmatic read) | Picker and Replace disabled; the read is refused. When released: done, every source named A, and the published daily CSV is A's. |
| Z2. Then B is chosen and replaced | done; files and metadata are B's (B's "Cessing" rework operation is published) |
| AA. Two days swapped; published with the confirmation; the dashboard is then rebuilt on the **published** tables | Preview: "Day by day: CR: 2 days differ: 1 Nov, 2 Nov". Description names that check. After reopening, Data & KPIs shows "Day by day: CR … Differs 2 days differ: 1 Nov, 2 Nov". |
| AB. Machine shop CRAM columns moved one place right (`make_shifted_cram_columns.py`) | refused: `Machine shop CRAM!D3: expected the production (received quantity) column`; no confirmation offered |
| AD. "RECEIVED" heading in the defect area (`make_received_as_defect.py`) | refused: `Machine shop CRAM!E3: "RECEIVED" is not a defect`; no confirmation offered |
| AC. The store serves a published file that is not this workbook's table | failed: "the published model_daily.csv is not this workbook's"; all five sources put back |

`upload_acceptance.js` (result `upload_acceptance_result.json`): all earlier cases A–Y behave as before on version 13 (Y's description now names the accepted checks).

`november_rebuild_result.json`: the November workbook still rebuilds all five published tables with **0 differences**. All twelve checks agree, in the upload preview and in Data & KPIs.

## Not verified

* The final 1–30 November workbook (not received yet).
* Whether the live store lets the page fetch `/_blob/<id>`. Where it cannot, the content read-back is skipped, and the size reported by the store plus the read-back pointers and metadata still apply.
* A real screen reader.
