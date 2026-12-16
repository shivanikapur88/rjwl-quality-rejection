# R93 shop-floor reliability review

R93 builds on the local R92 changes based on commit `39a8392`. The R92 handover remains unchanged. This is an internal synthetic review build. No schema migration or new production configuration is required.

## Operator and handover

The last rejection confirmation shows the defect, quantity, machine, model, cavity and original plant minute and shift where available. Save and book the next keeps the clear-form confirmation separate. The correction check covers a stale label and Repeat shortcut that survived a change in the first R93 build. A known later version, return, refusal, void, unreadable entry or successful local discard removes the old shortcut. Repeat still requires a deliberate press. A repeated defect is not evidence that two entries represent the same physical wheel.

For each machine, compare total production with counted rejects. Machine setting usage stays excluded. A machine with rejects above production, or with rejects alongside any running count marked as having no rejects, is flagged for review. Multiple runs are combined. Equal positive production and rejection counts are allowed. Missing counts remain pending. The maker board shows the maker's own entries, while the server evaluates the shift's posted facts. A conflict leaves an exception at Close. This is a production consistency check, not a new rejection-rate formula.

## Detection

The register displays the absolute clock difference sampled when an online context arrived, including request latency. A saved context cannot establish a fresh measurement. Start still checks a fresh response and the two-minute tolerance. The entry displays elapsed whole minutes from the recorded detection to the booking's server receipt. A negative interval is a clock warning. The elapsed time can include offline queuing, human review or rebooking and should not be used as a network latency measurement. The offline demonstration uses a simulated clock.

## HOLD register

Open records are shown before closed records, oldest first. Waiting time continues after the cavity has been confirmed until the HOLD is closed. Search is combined with one of four states covering cavity confirmation, closure, changed linked bookings and closed records. Search never enlarges the signed-in user's scope. Counts are based on the returned list, which includes open items and recent history. Reopen the register for a fresh reading. No deadline, colour escalation, new role or release authority has been assumed.

## Shift reconciliation

Open the last sheet of Worked-shift.xlsx. Compare the same period and scope. Yellow cells are independent synthetic reference counts, separate from the register totals. Setting needs its own reference because the DPR day line adds zero for setting. The comparison uses the gross basis for the example only. Change the reference production from 200 to 201 and setting from 4 to 5. The same 3.06% now accompanies two different counts and the overall result must be Review. A blank, fractional or impossible reference must instead give Check inputs. This sheet does not connect to a plant DPR.

## Repeating the checks

Use the setup in the [practice guide](../../tools/register/practice/README.md) with synthetic data only. Run `node tools/register/practice/r93.cjs "$OUT"` against the rebuilt kit. Use `node tools/register/practice/clock-check.cjs http://127.0.0.1:5093` only against a fresh local synthetic API seeded for S1/S2. The probe simulates a five-minute clock discrepancy and asserts no start request was sent. Run `python tools/register/practice/workbook-check.py "$OUT/Worked-shift.xlsx"` to recalculate the edit cases. The R63 reload check now allows 15 seconds for session restoration and still asserts the damaged record, zero sends and unchanged storage.

## Remaining decisions

Wait for the answers to the R92 questions before changing the production basis, HOLD event time, time limits, tag reuse, overrides, master assignments, roles and month-end policy. A browser cannot prove device clock authenticity. Unique wheel identity across physical tablets, clock drift under real use, offline restart, master data and two-tablet cutover still require supervised checks. No live use, replacement of sheets or DPR, installation, merge or deployment is authorised by this review.

## Astra check results

Final tablet bundle `120ebe815ced22f2` passed the 14-file check. Hindi coverage found translations for 1,219 screen sentences and 198 server refusals.

| Synthetic check | Result |
|---|---:|
| Unit | 682/682 |
| SQL Server integration | 287/287 |
| Recovery and earlier browser workflows | 227 PASS lines, no failures |
| Connected walkthrough | 286/286, 91 screenshots, axe on 15 screens |
| Two-level review screens | 123/123 |
| R77 rehearsal | 33/33 |
| S1/S2 legacy and strict profiles | 68/68 and 29/29 |
| Practice scripts | 10/10 scripts, including 88 layout combinations |
| Independent walkthrough, English and Hindi | 53/53 each |
| Keyboard focus, English and Hindi | 9/9 each |
| Independent layout and edge cases | 80/80 and 10/10 |
| Independent workbook checks | 63/63 |
| LibreOffice recalculation edits | 27/27 |
| Register to worked shift | 59/59 figures, 63 rollups and seven headline figures |

The first browser run stopped at the changed Save and Next text. The original sentence now remains intact. One R63 reload timed out before the bounded wait adjustment. The first independent walkthrough in each language caught the stale defect after correction. A later connected run passed 285/286 because its synthetic recovery sequence posted 39 rejections against 30 produced. The server correctly left Close open. That conflict was incorrectly coloured green. Handover now shows the conflict count and warning state. The 39-against-30 case is in the browser fixture and the final clean-Close scenario records 100 produced. The final connected run used fresh disposable database prefixes, with the static recovery suite executed separately. No mutation tests ran.

The connected clock discrepancy, picker and management download probes passed before the final handover display change. The private sample check used invented masters. The synthetic kit was exercised from intercepted loopback navigation, including an offline browser context. Direct opening on the recipient's computer and physical tablet acceptance are outstanding. The internal kit contains 28 screen images and matching PDF pages. The monthly reference screenshot was reused from R92.
