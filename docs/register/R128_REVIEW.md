# R128 review guide

Use synthetic data only. The register stays disabled in the release, with two approval levels. Plant installation, parallel running, live capture and retirement of the sheets and DPR remain on hold. No open plant decision is settled by the software in this round.

R128 corrects the five findings of the independent review of R127, and what our own check of every screen and rule found beside them.

**Which tests are whose.** The reviewer's report and test files had not reached us when this was written. The tests of this round follow the written description of the five findings and are our own. Each was run on R127 first, and fails there where the table says "Reproduced".

## The five findings

| No. | On R127 | In R128 | Confirmed by |
|---|---|---|---|
| 1 High | One submission number could stand for two actions. A cancellation sent with the number of a stored change got the receipt of that change, so nobody would send the cancellation again | One number is one complete action. Anything else with it is refused, and the tablet keeps it as NOT saved | Reproduced: `RegisterR128IdentityTests` (with either request first, and sent again), `r128_tablet.js` |
| 2 Medium | A percentage in a DPR a hundred times too large or too small could pass | The reader looks at the value and at what the cell shows. A value that does not fit is refused or named with its cell. Nothing is multiplied or divided by 100 to make it fit | Reproduced: `RegisterR128DprFaultTests` |
| 3 Medium | Four headings that say "without setting" were read as gross production, and setting was taken off twice | A heading must say what it is. "Without" is refused where gross is needed, and an unknown heading is not guessed | Reproduced: `RegisterR128DprFaultTests` |
| 4 Medium | A percentage typed as text, or a formula that no longer works, passed when its saved result looked right | Every formula behind a figure is worked out again. Text, errors, broken references and saved results that differ are named | Reproduced: `RegisterR128Cells`, `RegisterR128DprFaultTests` |
| 5 Low | `docs/RECOVERY.md` had a folder path of a workstation | Removed. The release check now refuses such a path, a dead link and a missing script | `verify_test.py` |

## One number, one action

Every save carries a number made on the tablet. The number lets a tablet ask again after a lost answer without booking twice. In R127 the server compared the entry's fields but not what the action was, so a cancellation could be answered with the receipt of a change, and nobody would send the cancellation again.

Now the number stands for one complete action. The server compares, in one place (`RegisterService.SameAction`):

| Compared | |
|---|---|
| Who sent it | The signed-in person, and the shift they started when the tablet names it |
| Where and when | Station, production day, shift |
| What it is | The kind of entry, a new entry or a change or a cancellation, and the booking it changes |
| What it says | Every field of the entry, and the reason |

The same action again gets the first receipt. Anything else with that number is refused with `submission_id_reused`, and nothing is stored. Two requests that arrive together follow the same rule: one is stored and the other is compared with it.

Not compared: the app version, whether it waited in the tablet's queue, and the time of saving. They describe the sending, not the action. One case can't be told apart without a new column: the same person starting the same shift twice at the same station. No column was added for it.

The tablet keeps an action the server refused in this way. It never shows it as saved and never sends a replacement by itself.

## What a reconciliation says now

It says "Calculation reconciled" only when every figure agrees and every formula behind them gives its saved result.

| Outcome | Meaning |
|---|---|
| Calculation reconciled | The figures agree and every formula was worked out again |
| Saved values reconciled | The figures agree. The sheets have typed values, so there was no formula to check |
| Formula verification incomplete | The figures agree, but the register can't work out every formula. It names them |
| Workbook requires review | The figures agree, but something needs a look, for example a rate shown without production |
| Workbook contains errors | A check failed, or a cell has an Excel error |

Only the formulas behind compared figures are worked out, not the charts and rankings of a sheet. A function the register does not know gives "incomplete", never an all-clear. The register does not run macros or follow links to other workbooks.

## More that was wrong

Found by our own check of R127 and corrected here. "Reproduced" means that a test or a script showed it on R127. "Covered" means it was read in the code and has a test now.

| No. | On R127 | In R128 | Confirmed by |
|---|---|---|---|
| 6 High | A change approved after a later cancellation brought the cancelled wheel back into the figures | Refused, with the reason. The older change can be returned to its maker | Reproduced |
| 7 High | The morning and period screens showed a Section Incharge the plant's verdict for figures of their own shops only | A part of the plant names its shops and has no plant verdict | Reproduced |
| 8 Medium | Two people cancelling two copies of one entry as copies of each other lost both | One is cancelled, the other is refused | Reproduced |
| 9 Medium | An entry was accepted for a shift that had not started | Refused, by the server's clock | Reproduced |
| 10 Medium | The rejection sheets showed a Section Incharge every shop | Their own shops, and a line that says so | Covered |
| 11 Medium | A cavity without a casting count showed production 0 in the period report | A blank and "Count missing" | Reproduced |
| 12 Medium | Rejects that are in the rates were listed as left out of them | The heading says that the counts are missing and the rejects are in the rates | Covered |
| 13 Medium | Reports named people by number and gave some times in UTC | Names, and plant time everywhere | Reproduced |
| 14 Medium | A refusal while the register is switched off made waiting entries "Not accepted" for good | They keep waiting | Reproduced: `r128_tablet.js` |
| 15 Medium | A tablet with a fast clock saved entries that the server then refused, and refused the correction too | The tablet says that its clock is wrong before Save. No detection time is invented | Reproduced: `r128_tablet.js` |
| 16 Medium | The one-day report compared the day with the whole month before | With the day before | Reproduced |
| 17 Medium | The installation order stopped before script 29, and 17 links in the released guides led nowhere | Corrected, and checked by `verify.py release` | Reproduced |
| 18 Low | Dates such as year 1 or 9999, an empty row and very long texts gave an internal error | A named refusal | Covered |
| 19 Low | Totals above one billion could overflow | Refused with the table's name | Reproduced |
| 20 Low | The shipped settings wrote every database command to the log | Warnings only | Reproduced |
| 21 Low | Private answers could be stored by a browser or proxy | `no-store` on every API answer | Covered |
| 22 Low | No record of who changed a maker's stations or added and retired a cavity | Recorded | Covered |
| 23 Low | "Save and book the next" showed a program error over a filled form | The next form opens | Reproduced: `r128_tablet.js` |
| 24 Low | A second press on "Print or save PDF" while the lists were read printed twice | Printed once | Reproduced: `r128-reports.cjs` |
| 25 Medium | Two people who decided selections at the same moment, or a selection beside a decision on one of its entries, could get "Please try again" from the database. Nothing was half stored | A selection no longer keeps everything it reads locked. It holds its number and its entries, checks all of them, and then writes | Reproduced: `RegisterR128SelectionTests` |
| 26 Low | A selection that waited for an entry past the month's last correction day was still recorded | Judged by the time after the wait | Reproduced: `RegisterR128SelectionTests` |

One slowdown was made in this round and removed again before the final commit. The new line under a cut table laid out the management report once for each of its tables, closed ones too, which cost about a quarter of a second. Tables are now measured together, and one in a closed section waits until the section opens.

The screens were corrected as well: buttons cut off at 800 pixels, small touch areas on the dashboard, a handover that called an entered count missing, messages that named the wrong field, English left on Hindi screens, and wide tables without a sign that they continue.

## The separate review of the server, workbooks and release

An automated reviewer that had not written the code tried to prove it wrong. No wrong plant rate and no wrong receipt was found. Seven points were, and all are corrected with tests (`RegisterR128ReviewTests`, `verify_test.py`).

| No. | Found | New in R128 | In R128 now |
|---|---|---|---|
| 1 Medium | A small workbook could keep the server busy for minutes, with long joined texts or sums over very large ranges | Yes | A fixed amount of work for one workbook. Above it the formulas count as not verified |
| 2 Medium | A wrong percentage on a total or summary row passed | No | Every such row is compared with its own sums |
| 3 Medium | The release check never looked at the program itself | No | The program files must be there and be the ones this commit builds |
| 4 Low | A formula that starts with `=+` and gives a blank was called faulty | Yes | Read as Excel reads it |
| 5 Low | Numbers equal in Excel were called different, by their last binary digits | Yes | Compared with Excel's 15 digits. A number typed as text is not guessed |
| 6 Low | The check for private names could be left out without a word in the final report | No | The report says NOT CHECKED |
| 7 Low | The Windows guide did not find files that do not belong to the release | No | A second command names them. Not run on Windows |

## The separate review of the tablet and the screens

A second automated reviewer that had not written the code worked through the screens as maker, Section Incharge, HOD and Management, on a real server, in English and Hindi. No entry was lost, none was wrongly called saved and none was booked twice by a maker. Eight points were found.

| No. | Found | New in R128 | In R128 now |
|---|---|---|---|
| 1 Medium | An amendment or a reversal whose first send was lost and which the register then refused for good stayed on the tablet, and stopped every other change of that booking from it | Yes | The person reads the refusal and may remove it. Until then its reason and values stay |
| 2 Low | With no room left on the tablet, a request was called "kept" when it was not | Yes | Nothing is sent, and the screen says so |
| 3 Low | Two tabs with the form open could each send a reversal of one booking | No | A request that is still waiting stops the second tab. After the first is recorded, a second one is still accepted, as in R127. It changes no figure: the test approved both, and the rate stayed the same |
| 4 Low | Five Hindi sentences named a button by other words than the button has | Four of them | The button's words. `i18n_check.js` now compares them |
| 5 Low | An HOD was told that another Section Incharge decides on the HOD's own amendment | No | "Another HOD". A Section Incharge who wrote one is told that the HOD approves it |
| 6 Low | The handover question said that a waiting entry "is refused" once the shift is closed | No | "May be refused": an entry saved before the handover is taken |
| 7 Low | Some report words stayed English on Hindi screens | No | Translated. "Machine shop CRAM" stays: it is the name of a sheet in the DPR |
| 8 Low | The line about a wrong clock could make long remarks longer than the register takes | Yes | Said before Save, with the text still in the form |

Tests: `refused_change_can_go`, `clock_refused_can_be_saved` and `words` in `tools/register/e2e/r128_tablet.js`.

Two smaller points came from the work on the practice page: one booking was counted as "1 bookings" in three messages, and the dates in the earlier DPR layout showed as ### because the export set no column width. Both are corrected.

The complete walkthrough found one more: with one approval level (the earlier test profile, not the plant's), the first screen after signing in used the two-level role names. Corrected.

One point is left as it is: the short message "Shift started" covers a line of the maker's screen for five seconds.

## Figures

No formula and no approved figure changed. [R128_CALCULATIONS.md](R128_CALCULATIONS.md) has the formulas, the control figures and what each output shows. One permanent test compares ten outputs of the same bookings.

## The report on a large month

R127 sent every list of the management report at once. The largest new one, the effect of each approval, had 14,002 rows for 20,000 bookings. Now the screen opens with the figures and the length of each list, and fetches the lists when the first one is opened or printed. The workbook, the complete print and the drill-down keep every row. If bookings changed in between, the screen says so and shows the newer report.

## People working at the same moment

The eighteen cases of R127 stay, with snapshot reading on and off. `r128-identity.cjs` shows the refusal of a used number between a real tablet screen and a real server. The identity cases are new and run beside them. The test that a decision never holds up another person's save (`R126_M1`) no longer depends on how busy the computer is: it holds the decision open and reads from SQL Server what each save waits for. The time limit of 1,200 ms stays, measured against the same save alone.

Number 25 was found late. In an otherwise clean run, one of the eighteen cases failed once, in the second of its two passes. SQL Server's report showed why: a selection ran at the strictest isolation level and kept the end of the decisions table locked. R126 had removed this for single decisions, but not for selections. A second cause appeared while testing the correction: with snapshot reading off, a selection wrote one entry and then read the next, and could meet another selection that did the same. The first of the new tests holds the other decision open between its two writes, so with snapshot reading on it fails every time on R127. Two selections decided together, and two lost answers asked about together, failed in both modes on R127.

A separate automated reader then went through this correction and found two more gaps, both older than R128. They are corrected and have tests: a selection that waited for an entry past the end of the HOD's correction days was judged by the time before the wait, and a selection could still meet the rebooking of an entry it named. The largest selection, 200 entries, is tested beside makers who save in the same shift.

## Check it yourself

    python tools/register/verify.py fast
    python tools/register/verify.py focus RegisterR128
    python tools/register/verify.py calc
    python tools/register/verify.py connected
    python tools/register/verify.py release PACKAGE

A run that could not start ends with code 3 and is never counted as a pass. Tests that only measure are reported as skipped, with the reason.

## Older tests that changed

No limit was raised and no test was removed. What changed, and why:

* **The time of day.** An entry for a shift that has not begun is refused now. About 25 server tests set their clock so that the shift they book in has begun. `run.sh` gives the walkthrough's test database three shifts that have all begun by the time it starts, and runs `r59_screens.js` one production day later behind the test clock. Without this, the new rule would let the walkthrough pass only late in the evening.
* **The count of deadlocks** in the eighteen cases waits for SQL Server's report when the server's own counter has moved. The report can come up to two minutes late, so the count could still say 0. The failed answer itself was always counted.
* **One refusal code** is more precise: `approval_reversed_since` instead of `approval_rules`.
* **The wording.** Some scripts look for the new texts: Section Incharge and HOD, "1 booking", who approves an amendment, and the time a wheel was found with the day as on the other screens.

## Install

No database script and no table changes. One shipped setting changes: the log level for database commands. See [INSTALL.md](INSTALL.md), and [the Windows guide](../WINDOWS_IIS_GUIDE.md) for IIS. Windows and IIS were not exercised here.

## Still open

* The decisions in [R128_TRACEABILITY.md](R128_TRACEABILITY.md): 34 of 35 are open. Number 26 is answered.
* One question that is new and has no number yet: may the HOD verify an entry? The register allows it, and then that HOD cannot approve the same entry.
* A plant heading outside the known wording is refused in the stage-wise layout, and only named in the earlier one.
* The same person starting the same shift twice at one station can't be told apart by the submission number without a new column.
* Physical tablets, printers and barcodes, and Windows with IIS.
