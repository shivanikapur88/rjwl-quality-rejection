# R104 • Review controls and reporting

For isolated review with invented transactions only. Retain the R99–R103 safeguards.
No change to live permissions, database schema or approval authority. Keep the
existing sheets and DPR. Plant installation, parallel running, live capture and
retirement of existing records remain on hold.

## What the figures mean

- Count setting exactly once. For example, 200 gross less 4 setting gives
  196 actual. Of 10 total losses, 6 are MR after setting. MR is 3.06%.
  The 190 remaining after setting and MR is an MR balance. It does not deduct
  CRAM or establish accepted inventory.
- Confirmed management views flag missing Machine Shop production by production
  day, shift, machine and model. Recorded zero, rejects against zero, mixed
  basis and excessive deductions are separate states. Flags concern observed
  combinations. A missing machine with no punches requires a roster check.
- A period ratio based on recorded output can still appear with a warning.
  Retain every rejection. Review the production checks before interpreting the
  ratio. No negative balance, cap, inferred production or automatic transfer.
  The offline worksheet withholds results for incomplete inputs. An unassigned
  zero does not supply a missing model's denominator.
- Historical net counts are already net. Mixed positive gross and historical
  net counts suppress the combined rate. The comparison and current period have
  separate basis labels. Custom defect names must survive every breakdown.
- Machine Shop pending entries and exceptions have a narrower scope than
  the all-stage pending breakdown by station. Pending adjustments are a subset.
  Machine Shop HOLD, adjustment and signer detail should not be used as a
  plant-wide list. The DPR comparison checks internal arithmetic only.
- GDC shows defects and the total including Warm-Up separately. Cavity
  comparisons use casting production for the same model and cavity in the
  selected period. Unmapped downstream machine rates and PT/FI rates pending
  a denominator remain unavailable.

## Operational review

Management and plant Quality Manager can run **Check trial configuration** on
the connected management screen. The read-only GET /api/register/reports/trial-check
uses the current production day. It checks the confirmed profile, calendar,
station stages, active model/customer/cavity links, casting and machining rosters,
per-point operation and choice counts, and daily assignments. Review machines
without an assignment, including idle machines. The roster check uses a union
over shifts. Counts cannot establish spelling, revision, per-shift availability
or master approval. No activation or startup rule is implied by a pass.

The HOLD register separates open records older than 24 hours from confirmations
in an earlier shift. Refresh after a shift boundary. These are review indicators
based on the available clock and schedule. Check for a booking before escalation.
Reporting a problem, filtering or viewing a warning cannot close or release a
wheel, change its detection time, extend a deadline or authorise a second punch.
Practice uses its own selected shift and fixed dates.

Stage daily GDC combinations privately using the instructions in the
[practice guide](../../tools/register/practice/README.md). Never commit masters,
assignment files, workbooks, screenshots from private data or correspondence.

## Decisions still open

1. Confirm the one-day limit, missed confirmation shift, expired cases, who
   closes a HOLD, tag reuse, and changes to linked bookings. Keep the existing
   conservative checks and no-release rule.
2. Define next-producing-day attribution without counting a loss twice, idle
   completeness, cross-month moves, the downstream denominator and machine
   links, and period versus casting-cohort reporting.
3. Confirm approval cover, report access by role, the adjustment comparison
   time, the revised DPR headings and the route for legitimate offline entries
   after sealed shifts or handover. The eligible day-one queue rule remains.
4. Review effective master mappings, daily assignment ownership and idle
   exceptions, defect and operation labels, language, leak exceptions and
   downstream selection. A demonstration does not approve the catalogue.
5. Obtain signed physical-device, clock-control, overnight, offline, mixed-build
   and two-tablet evidence separately. No operational release is granted.
