# Dashboard page v38: Astra's review of v37

Astra reviewed PR #32 at `f087351` (store version 45). Her verdict:
- **Use** v37 for supervised November die reviews.
- **Use** it in the morning quality meeting with a check on the last register date.
- **Hold** routine use of the shared Upload sheets workflow.

She found three High, four Medium and one Low point, plus one remaining difference in the preview harness. All are fixed here, each with a test on synthetic data. Every new test (U17–U22, O35–O38) fails on the v37 build, run with v37's own tables folder and harness (`results/new_tests_on_v37_build_*.json`), and passes on v38. As the owner asked on 3 Dec, this round ran the basic test suite only, with no mutation run. No plant data is in this folder.

## High

| Astra | Fix | Test |
|---|---|---|
| **1. A successful Replace could still be reported as "Nothing was published."** The Replace finished while the dialog was closed, and the dialog was then reopened while the permission service was unavailable. The finished Replace still held its workbook preview, so the reopened visit took the preview's discard path. | A Replace that ends (done or superseded) drops its workbook preview and keeps a **receipt** of its own: publication id, period, time and file. A failed visit check masks the receipt, keeps it, and points to Data & KPIs (Publication read-back); it never discards it. Only a workbook preview can be discarded. | U17: Replace paused at its first table write; the dialog closed; the publication finishes (six tables, record complete); the dialog is reopened with the permission service failing, then reopened by a healthy visit |
| **2. An old receipt could name the wrong month as current.** | The receipt is historical: "Published 1–30 September 2026 from … at … (publication …)." Before it says what readers see now, the page reads the six tables' publication ids again. If they are this publication's: "The dashboard shows this publication for everyone now." If another publication replaced it: "A later publication has replaced it: the dashboard now shows 1–31 October 2026 (published …). Check Data & KPIs (Publication read-back) before publishing again." If the tables are mixed or cannot be read, the receipt says so. | U18: September finishes while closed; a second session then publishes October to the store; the first editor returns and passes the visit check |
| **3. A missing count on the final register date could escape the completeness check.** The reader dropped trailing register rows without a positive count, so a dated row with blanks and explicit zeros disappeared, while rework on that date was kept. | Every dated register row of the month is read. A row is kept when anything is entered in it (an explicit 0 too), and the kept range reaches every date with rework. Only rows with nothing entered before the first, or after the last, such date are left out. A kept row with a blank count is named as incomplete, as any other day. The preview shows how far the register is dated ("Rej. Trends is dated through 30 Sep; its rows after 29 Sep have nothing entered and are not included.") and the last day with activity, apart from the period read. | U21: Astra's case at the **end** (30 Sep: casting and CR blank, machining, MR and CRAM 0, stage sheets empty, rework that day) and at the **start** (1 Sep) of the month; and an interim register whose last dated row is empty |

## Medium

| Astra | Fix | Test |
|---|---|---|
| **4. Opening and closing an empty upload dialog disabled the picker.** | An empty visit refreshes the controls when it opens. | U19: open → Escape → reopen → Escape → reopen; the picker is enabled each time, and a workbook can then be chosen and read |
| **5. The header's "Last day" could miss the latest casting loss.** It used the last day on which both shops ran. | Each header figure has its own last day. Overall and CR use the latest casting day on which their rate can be assessed (a casting-only day counts). MR and CRAM use the latest machining day. A later day of that kind with a blank count is named with it ("· 30 Sep incomplete"). | O35: the final day casts 100 with 9 rejected and machining blank, and again with an explicit 0. Overall and CR read "30 Sep: 9.00%", as the daily chart does; MR and CRAM give their own last machining day |
| **6. A stopped day with a blank reject count could read as both "rest" and "Agrees".** | A day with production confirmed 0 and a blank reject count is unknown ("no casting; CR rejects blank"), never a rest day. A blank register cell with nothing in the stage sheets is **Unconfirmed (register blank)**, never "Agrees". It agrees only once the register has an explicit 0. The day-by-day rows in Data & KPIs and the upload preview name the unconfirmed days too. A blank against stage-sheet quantities still differs. | O36: 30 Sep with both production counts 0, CR blank, MR and CRAM 0, nothing in the stage sheets |
| **7. The upload preview printed 0.00% for an undefined rate.** | One wording on every surface (`RJ.rateText`, `RJ.matched`): the header pills, the month bars and the upload preview. A matched-days rate is given only when the matched days had production; otherwise "no production on the complete days". A fully reported period without production reads "No production · target not assessed". | U22 (preview) and O37 (header and month bars): zero casting all month with machining recorded and one blank CRAM count |

## Low

| Astra | Fix | Test |
|---|---|---|
| **8. Upload differences still appeared red, and O26 could not see it.** O26 visited the tabs with the dialog closed, and it accepted a `data-miss` value from an ancestor. | In the dialog, a differing check reads "Differs: …" in amber, and the summary and the other-month confirmation are amber notes. Red is kept for a workbook that cannot be read or applied (Not read, Not saved, Stopped). O26 now needs each red mark's **own** `data-miss`; an ancestor's counts only for text whose red is inherited from it. The target must be an approved one (the department targets, the overall 5% and the 60-shot warm-up). A header pill or bar, or a calendar cell, must carry the very figure the page computes for it. | U20: a populated preview with differing checks has no red paint in the dialog, and every difference reads "Differs: …" in amber. O26 (stricter), on every tab. The stricter O26 passes on the v37 build too: on the tabs, no v37 red mark relied on an ancestor's value or an unapproved target. The red that Astra saw was in the dialog, which U20 covers and which fails on v37 |

## The preview harness

Astra found that a required table could be **absent** while its calculations reported success. In `harness/build.py`, every input a calculation declares is now required. An absent table makes those calculations an error, never "ok" on an empty array. The page declares no optional calculation input; optional tables (such as `defect_daily` and plant confirmations) are read by drawings, which handle "missing" themselves. Test O38 removes `model_daily`: the table is "missing" and `days`, `mtd` and `calendar` are errors, while `models` (which does not read it) is ok. On the v37 harness (`BUILD_PY=build.v37.py`), O38 fails.

Still different, and stated here: the preview inserts local files in a fixed order, and refresh and parameter calls do nothing. The dashboard's own check of the live page remains the final step after publishing.

**Still manual:** the populated dialog on a real iPhone and a real Android phone (only Chromium is available here).

## Older tests whose expected text changed

- **Reader W3 (`harness/v23reader.js`):** the upload preview now uses the dashboard's own wording for an incomplete month ("CR Incomplete: 5 Sep blank · matched days 3.10%", was "CR — (incomplete; matched days 3.10%)"). The assertion follows the new wording. The figures are unchanged.
- **Replace R1, R4, R5 and R9 (`harness/v23replace.js`, compared with the v25 record):** only the `message` field differs. It is now the historical receipt ("Published 1–30 September 2026 from base.xlsx at … (publication …). … At publication: …"), where it used to be "Updated. The dashboard now shows … for everyone". Every other field (phase, verification, tables switched, record) is unchanged.
- **U15 (`harness/v37upload.js`):** a later confirmed visit sees the receipt; the assertion accepts "The dashboard shows this publication for everyone now".

## Synthetic workbooks for this round

Made with `docs/evidence/dashboard-v23/tools/make_synthetic_workbook.py` from the synthetic page tables (no plant data):

| Workbook | Options |
|---|---|
| `end30.xlsx` | `--blank gdc_production:30,cr:30,warm_up:30,machine_setting:30 --clear-stage-day 30 --cells "Rej. Trends!G70=0;Rej. Trends!H70=0;Rej. Trends!K70=0;Detailed Rework Data!C35=4"` |
| `start01.xlsx` | `--blank gdc_production:1,cr:1,warm_up:1,machine_setting:1 --clear-stage-day 1 --cells "Rej. Trends!G41=0;Rej. Trends!H41=0;Rej. Trends!K41=0"` |
| `interim30.xlsx` | `--blank all:30 --clear-stage-day 30 --cells "Detailed Rework Data!C35=;Detailed Rework Data!D35=;Detailed Rework Data!E35=;Detailed Rework Data!F35="` |
| `nogdc.xlsx` | `--blank cram:5` and, for every register row 41–70, B, C, R and S set to 0 |

## Checks (basic suite)

| Suite | Result |
|---|---|
| Overview O1–O38, upload U1–U13, U14–U16 and U17–U22, die card G1–G49, load L1–L17 | pass |
| The new tests on the v37 build (its own tables folder and harness) | O35, O36, O37, O38, U17, U18, U19, U20, U21, U22 fail |
| Die importer (41), WIP importer (38), builder B1–B18, verifier (9) | pass; the build reproduces byte for byte |
| Contrast | 0 of 17,382 below the minimums |
| Phone and tablet, 10 profiles | pass |
| One-writer, design, labels, leak, reader, Replace | pass (reader W3 and Replace R1, R4, R5, R9 with the changed text above) |
| Mutation | not run (owner, 3 Dec: basic tests only) |

## Publication

Page only, as store version 46 (`publication_record.json`): four new parts and `index.html` pinned to version 45, in one atomic batch, then read back equal to `build/`. The die datasets are unchanged at version 7.
