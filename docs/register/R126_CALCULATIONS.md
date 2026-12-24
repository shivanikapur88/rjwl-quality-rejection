# R126 calculation reconciliation

Synthetic figures only. No formula changed. [R125_CALCULATIONS.md](R125_CALCULATIONS.md) and [R124_CALCULATIONS.md](R124_CALCULATIONS.md) still hold: 200 gross, 10 rejected, 4 of them setting, give 196 actual, 6 MR and 3.06%.

## A reject on a day without a count

200 wheels cast on day 1, one reject on day 1 and one on day 2, no count on day 2.

| | R125 | R126 |
|---|---|---|
| Management rate | 1.00% | 1.00% |
| Analysis rate | 0.50% | 0.50% |
| State of the stage | Recorded | No count on some days |
| Summary, Exceptions | Clear | Review required |
| Summary, Production on reject days | not shown | Incomplete |
| Summary, the booking | not shown | Day 2, shift, stage, model and cavity, category, 1, reason, booking number |

The count that matters is casting for GDC and Post Operations, and machining for Machining, Pre-Treatment and Final Inspection, of the same model on the same day.

| Case | What is said |
|---|---|
| No count that day | "No count that day" |
| A count is there, and all of it is used up by setting | "No usable count that day" |
| Warm-up rejects | Nothing. They are outside the rate by rule |
| The other model has a count that day | It does not hide the missing one |
| No count in the whole period | "Missing production", as before |
| More than 20 bookings | The first 20, and how many more are in "Rejects outside the analysis rate" |

The label is on stages, models, customers and machines. A cavity row keeps "Period comparison": its base is the period, not the day (decision 14).

Tests: `RegisterR126Tests`. One of them compares the bookings named with a separate count over drawn months.
