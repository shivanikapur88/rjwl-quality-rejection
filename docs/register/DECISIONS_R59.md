# R59 decision log: what is built, what the plant has answered, what is still open

This log follows [PLANT_DECISIONS_R55.md](PLANT_DECISIONS_R55.md). It records:
- how R59 treats each decision that Section 10 of the R59 brief left open;
- the plant's answers that arrived after R59's code was written (replies to the 22 questions, received 7 Dec 2026, evening);
- what is still to be asked.

It summarises **business rules only**. The plant's replies, worksheets, staff details and screenshots stay outside Git, and every figure, model and name in the repository is synthetic. Sections A and B list answers that are **received but not yet built**: R59 keeps the treatment in its own column until the owner authorises the change (planned as R60). Plant answers never require rereading old bookings: historical records keep the meaning they were stored with.

## A. Section 10 decisions: R59 treatment and the plant's answer

| Decision | R59 treatment (built and tested) | Plant's answer (7 Dec, evening) | Next step |
|---|---|---|---|
| S1/S2 times, effective date, overnight production day, G-shift cover | Synthetic rehearsal settings, labelled as such. `21_shifts_s1_s2_TEMPLATE.sql` is still a template; old A/B/C shifts are kept | **S1 06:00–18:00, S2 18:00–06:00.** An S2 entry after midnight belongs to the day the shift **started**. If the GDC Section Incharge is absent, the Machine Shop Section Incharge verifies, and the other way round. S2 entries wait for the verifier and are booked on the detection date | Set the template's times to 06:00/18:00. Add GDC ↔ Machine Shop verifier cover. Still needed: the effective date |
| Old A/B/C records | Kept as A/B/C; reports show them as stored | **Report them as S1 and S2** | Ask: the mapping (A→S1, C→S2, and **B**, which spans both?). Then map in reports only; stored shift codes stay |
| Rework list by detection point, booking point or work location | The numbered groups (1–2, 3A, 3B–4, 5) follow the **booking point**. The work location is recorded separately. Routing is configuration (`BookingPoints`) | Not answered | Still open |
| Post Operations locations and DPR destination | Distinct booking point 2 with a synthetic list and a synthetic DPR mapping, marked pending | Not answered (the revised PO worksheet is still to come) | Still open |
| Unreadable cavity | Explicit "cavity cannot be read" state with no die. Never inferred from the shift | **Cavity is needed at MR and at CRAM** | Make the cavity (or the explicit unreadable state) required at 3A as well as at the CRAM points |
| Meaning of Filling, ID, OD, R2/R3/Dome, grooving; extending "Others" | Wording kept as supplied. Catalogue changes go through the private catalogue file ([CATALOGUE.md](CATALOGUE.md)) | Paint Peel Off, Over DFT and Air Leakage: "as in today's working", which matches R59 (Air Leakage at 3B, Paint Peel Off and Over DFT at 5) | Labels still open |
| When an operation is recorded; two observations from one operation | Each performed operation counts once (`operations` on the booking). Multi-phenomenon attribution is pending | **One punch per wheel** (Q7). The Section Incharge records the outcome after rework (Q12) | Ask whether quantity is then always 1, Warm-Up included. Add the verifier's rework outcome (passed / failed) |
| PT-origin wheel scrapped at FI; leak fail then retest pass | Both rehearsal outcomes shown (`A8_worked_example_…`). Reporting stage and date are pending | **A scrapped wheel is booked at the stage that scraps it, on that stage's date**: FI in the PT-weld-FI example. **A leak-test reject is never retested** | Book the scrap at FI on FI's date. Remove the retest path from the rehearsal |
| Warm-Up and Setting bridge; RCM in the morning headline; new rework DPR columns | Separate quantities with their mapping status. The GDC printed Total excludes Warm-Up. The MR Total includes SETTING. RCM is a separate line. Published reporting is unchanged | **Warm-Up is included in "Total rejected wheels".** **RCM welding counts in total rework.** **Setting wheels are not a rejection**: they were already booked as casting scrap. A daily count of setting wheels may be kept, outside the rejection figures | The biggest change. GDC Total includes Warm-Up. SETTING leaves the MR Total and the CR. RCM joins total rework. The bridge and the DPR export change with them. Confirm Q15 and Q17 together before building |
| Bulk verification, row approval, Hold, changes after month close | Per-entry authority and audit history kept. The alternatives are shown in the rehearsal | **"Correct Entry" may be ticked for several entries at once.** A wrong entry is returned on its own, with a reason. The HOD approves summary rows that open to show the entries. **After month close, only the HOD corrects** | Add bulk Correct and row approval (each entry still gets its own decision record). Add the HOD-only correction after close. Hold: not answered |

## B. The other answers in the same reply

| Question | Answer | Effect |
|---|---|---|
| Can one person verify and approve the same entry? | No. Cover comes from the other shop's Section Incharge | As built (signer trigger and index) |
| What clears after Save? | **Everything**, to avoid duplicates | Change: R55 kept the person, stage and shift. The person stays signed in; the form clears every field |
| Can the maker change the detection date or shift? | No. Only through a correction with a reason | As built |
| Return reasons | Confirmed as listed | As built |
| What the HOD sees first | Summary rows that open to show the entries | As built (`review/summary`) |
| Morning meeting figures | Both: total rejection, rework and the pending entries, clearly labelled | As built: approved figures, plus pending counts named |
| Are Post Operations, MC CRAM and FI handled by the same people as GDC, MC MR and PT? | Not answered | Assumption kept (yes) |
| Can a shift be closed while entries wait? | Not answered | Assumption kept (yes; entries wait for the verifier) |

## C. Still to ask

1. The A/B/C → S1/S2 mapping for reports, in particular shift B, and the effective date of S1/S2.
2. With one punch per wheel, is quantity always 1, Warm-Up included?
3. Confirm the two counting rules together: Warm-Up **in** the GDC total, while setting wheels are **outside** every rejection figure (MR, CR and the DPR).
4. Post Operations locations and the DPR destination; label meanings; the "Others" extension; Hold.
5. The traced shift (question 22). Rephrased: *"Please pick one finished shift and send, with names removed:*
   - *the punches (or sheet rows) for that shift;*
   - *the totals on each stage sheet;*
   - *the DPR line for that shift.*

   *We will check that the three agree."*
