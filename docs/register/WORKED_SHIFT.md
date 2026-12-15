# Worked shift: one S1 shift, from punches to the machining %

Every model, customer, machine, count and date below is **synthetic**. No plant figure is used. The shift follows the plant profile:

- shifts S1 and S2 (S1 is 06:00–18:00);
- one wheel per punch;
- the cavity is required;
- the casting date is required at the Machine Shop;
- setting counts as usage that adds 0 to rejection.

The same figures are in three places:

- the fixture [`tools/register/worked_shift/shift.synthetic.json`](../../tools/register/worked_shift/shift.synthetic.json);
- the workbook that [`worked_shift.py`](../../tools/register/worked_shift/worked_shift.py) writes from that fixture;
- the unit test `RegisterWorkedShiftTests`, which runs the fixture through the register's own sheet and DPR code.

A cavity labelled S1 is the die's cavity, not shift S1.

## 1. What was punched (S1, 3 June 2031)

| Station | Production punched at the end of the shift | Reject punches (one wheel each) |
|---|---|---|
| GDC | SYN-MODEL-A 130 (two machines), SYN-MODEL-B 90 | 2 Warm-Up; casting defects Pin Deep (A, S2) and Cold Shot (B, S4) |
| Machine Shop | SYN-MODEL-A 120 (two machines), SYN-MODEL-B 80 | 4 SETTING; 6 MR (below); 1 CRAM: Bore Shift (A, S2) |
| PT | — | 1 CRAM: Pin Deep (B, S3), casting date and shift recorded |
| FI | — | 1 CRAM: Hub Bend (A, S1), casting date and shift recorded |

Machine Shop MR and SETTING punches, each with the casting date 2 June 2031:

| Model | Cavity | Punches |
|---|---|---|
| SYN-MODEL-A | S1 | SETTING; CHATTERING; CHATTERING; DIMENSION NG |
| SYN-MODEL-A | S2 | SETTING; OVALITY |
| SYN-MODEL-B | S3 | SETTING; SETTING; RUN OUT NG |
| SYN-MODEL-B | S4 | VALVE HOLE OUT |

## 2. Machine Shop MR sheet (the plant's layout)

The sheet has the plant's layout:

- a Month and a Shift line;
- Model Name and Cavity No.;
- one column per defect, with SETTING among them, in the catalogue's order;
- a Total that adds every column, **SETTING included**.

Only the columns with a punch are shown here. The workbook has all twenty.

| Model Name | Cavity No. | CHATTERING | DIMENSION NG | SETTING | VALVE HOLE OUT | OVALITY | RUN OUT NG | Total (B) |
|---|---|---|---|---|---|---|---|---|
| SYN-MODEL-A | S1 | 2 | 1 | 1 | | | | 4 |
| SYN-MODEL-A | S2 | | | 1 | | 1 | | 2 |
| SYN-MODEL-B | S3 | | | 2 | | | 1 | 3 |
| SYN-MODEL-B | S4 | | | | 1 | | | 1 |
| **Total** | | 2 | 1 | 4 | 1 | 1 | 1 | **10** |

The register prints the same cells. Its MR Total leaves SETTING out, because setting adds 0. That Total is E below, cavity by cavity: 3, 1, 1 and 1.

## 3. The machining formula

The plant's rule (14 Dec 2026):

- A is total production;
- B is total rejection, the sheet's Total with SETTING included;
- C is setting;
- D = A − C;
- E = B − C;
- final rejection % = E ÷ D × 100.

| | A | B | C | D = A − C | E = B − C | E ÷ D × 100 | Register: E ÷ punched count, if net | Register: E ÷ punched count, if gross |
|---|---|---|---|---|---|---|---|---|
| SYN-MODEL-A (SYN-CUSTOMER-1) | 120 | 6 | 2 | 118 | 4 | **3.39 %** | 3.39 % | 3.33 % |
| SYN-MODEL-B (SYN-CUSTOMER-2) | 80 | 4 | 2 | 78 | 2 | **2.56 %** | 2.56 % | 2.50 % |
| **Shift** | 200 | 10 | 4 | 196 | 6 | **3.06 %** | 3.06 % | 3.00 % |

The workbook also has the model summary grouped by customer. Each customer here has one model, so its figures repeat the model's line.

**What the register does.** The register's MR count is E, because setting adds 0 and SETTING stays in its own column. The register divides E by the Machine Shop production **as punched**.

**Question for the plant: is the Machine Shop production punched gross or net?**

- **If it is net** (the setting wheels are not counted), the punched count is D. The register shows exactly the plant's %.
- **If it is gross** (the setting wheels are counted, like A), the register would show E ÷ A: 3.00 % instead of 3.06 % for this shift. Before dividing, it would then have to subtract the setting usage from production.

Nothing in the register's calculation changes until the plant answers.

## 4. The day line the register exports (Rej. Trends)

| GDC production | Warm-Up | Casting defects | Machine setting | CR | Machining production | MR | CRAM at machining / PT / FI | CRAM | Setting usage (apart) | Total rejection |
|---|---|---|---|---|---|---|---|---|---|---|
| 220 | 2 | 2 | 0 | 4 | 200 | 6 | 1 / 1 / 1 | 3 | 4 | 13 |

Notes on the day line:

- The Machine setting column is 0, because setting adds 0. The usage, 4, is reported apart.
- Total rejection is CR 4 + MR 6 + CRAM 3 = 13.
- The register's bridge agrees with every printed figure. The bridge links each sheet's printed figure to the register's headline and the DPR measure.

## 5. Open the workbook and repeat the check

The workbook is `RJWL_worked_shift_synthetic.xlsx`. Every figure in it is a formula over its Punches and Production sheets. Change a punch there and the MR sheet, the formula sheet and the day line follow.

To rebuild and check it:

1. With .NET 10, run the unit test `RegisterWorkedShiftTests` with `REGISTER_WORKED_SHIFT_DIR` set to an empty directory. It writes the register's own figures to `worked_shift_register.json`.
2. With Python, openpyxl and LibreOffice, run `python3 -I tools/register/worked_shift/worked_shift.py <dir>/RJWL_worked_shift_synthetic.xlsx --check --register <dir>/worked_shift_register.json`.

The check recalculates the workbook with LibreOffice. It compares every computed cell with the fixture's expected figures and with the register's figures. It ends with "59 of 59 figures agree". A changed register figure is reported as `DIFFERS` and the check fails.

Rework is not part of this shift. The PT → FI rework trace stays in [WORKED_WHEEL.md](WORKED_WHEEL.md).
