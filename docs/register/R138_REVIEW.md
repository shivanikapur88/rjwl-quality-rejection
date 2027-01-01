# R138 guided booking review

Engineering review on synthetic data only. Register and machine assistance stay disabled in the release with two approval levels. No schema change. Do not connect to the plant or replace existing records or reports.

## Operator checks

Start from Reject, Rework or New entry under confirmed maker rules with traceability. Repeat last entry is removed from the confirmed board. Keep Draft is separate from Save and book the next. A pre-upgrade draft resumes in the form in which it began. Start from machine is a separate assisted shortcut. Correction, prepared HOLD, transfer and production remain separate forms.

- M1 and M2. The touchscreen guard rejects repeat contact within 12 CSS pixels for 500 ms. This covers the 300 ms case with rendering time. A separate location or keyboard activation does not wait. Try a day twice and check the date. Use the shift buttons or one explicit date and shift shortcut. Only a started shift can be chosen.
- L1. On review, open a completed choice and return. Change the defect. If the machine changes, use its eligible list and read the suggestion again. A change of model requires a cavity choice. Changing the date requires the shift. Saving another wheel retains only station context, applicable machine, cell and type. No casting details are inferred.
- L2 to L6. Check the model filter, pinned choice and suggestion, QR selection, date focus, month name and rework label. Try the tablet matrix and the phone pages. Long labels, keyboard and phone layouts can still need scrolling.
- L7. Read the inline receipt after Save and immediately start another wheel. Check the queue separately if the connection fails.
- A1. Leave a running count confirmation open. Change the synthetic run, let the reading expire or interrupt the connection before accepting. Verify no outbox write and that typed values remain. An untouched count opens Correct directly. A manually entered count still needs the discard question.
- A2 and A3. Check a lower counter in every unavailable state. An invalid numeric observation must not suppress other mapped machines. Broken shared data must still invalidate the export.
- A4. Check Alerts after booking the tag. A waiting or returned booking is distinct from a tag awaiting first booking. No second preparation. The server still guards duplicates.
- T2. Q9 observes the delete waiting on the saving session through the disposable SQL instance. The test login must be able to see the two requests. No production permission changes.

## Regression map

Use tools/register/verify.py from a fresh checkout. Run unit, calc, package, release, browser and walk. Use separate SQL checkouts with both isolation settings, different seeds, the four measurement files and race output. Build the kit from that walkthrough and rehearse with R137 and R136. The kit includes r137.cjs with draft recovery and r138.cjs with Chromium touch emulation. The confirmed group adds r138-connected and r138-volume. Read receipts by ID through the API. Use the assisted group for the second read, GDC repeat, approval, HOLD and closure exercises. The connected fixture uses one synthetic operation per stage. The larger practice matrix tests all causes. These do not prove a live dashboard or physical tablet.

The old-form checks using previous-form.cjs now open a real saved draft in pre-guided format. They exercise long-form compatibility and do not count as guided coverage. The previous repeat checks require absence on the confirmed board and check another entry explicitly. r101-connected and r102-drafts use step choices and keep the original cell and remarks checks. duplicate-draft retains its real two-tab lock and receipt assertions. r131, r131-conflict, r132-assisted and r136-hold now select through the visible steps. r136-press uses Back on the first step.

## Decisions reserved for the plant

Keep casting model, cavity, date and shift for warm-up and setting until the shortened flows are clarified. Confirm which other forms need steps, whether unique choices may be skipped and whether machine and type survive leaving the form. Confirm production booking time, valid counter units and source per machine, allocation conflicts and edits, physical tool and changeover records, splitting totals and releasing a disputed machine. Keep the existing reading limit, offline expiry and verification controls. Clarify late proof handling, expired-entry recovery, escalation cutoffs, reviewer scope and HOD verification. Keep outstanding master rows inactive. Do not infer a physical source from synthetic mappings.
