# Paperless shop-floor register (Stage B1: server, rules and API)

This branch adds the server side of the shop-floor register: schema `db/19`, Core rules, the API and tests. Screens, the phone outbox and screenshots follow in a later stage. All tests use synthetic data. Nothing is deployed, and nothing connects to the live plant.

## Roles and logins

Every person has their own account. Nobody picks a name from a list. The API checks scope on every call; hiding a button on the screen is never the control.

| Existing role (kept, same id) | Register role | Can do |
|---|---|---|
| QualityInspector (2) | **Operator** | Start their shift at an assigned station with their machines. Punch the actions that station offers, from its own defect list. Correct their own entry until it is decided. Close their shift. |
| Supervisor (3) | **Quality Manager** | Ratify & approve, return or void entries in their shops (or in a shift they cover). Record amendments and reversals with a reason. Close a shift. Hand a shift to an alternate. |
| PlantQualityManager (4, new) | **Plant QM** | All Quality Manager rights in every shop. Approves amendments and reversals. Reopens a closed shift, with a reason. |
| Management (5, new) | **Management** | Read-only: posted (approved) facts, the morning screen and period reports. |
| Administrator (1) | none | Users, stations and masters only. No register rights. |

No self-approval: nobody decides on an entry they created or changed. The API refuses it, and so does a database CHECK.

## Shift attendance

At the start of a shift, each operator signs in with their own ID and PIN and starts the shift at a station, choosing the machines they run. A Quality Manager starts their shift too. Handover, or "Close my shift", ends the stint. Entries are refused until the shift is started (`shift_not_started`). This gives a shift-wise record of who ran which machines. An operator-efficiency report can be built on it once the plant agrees the definition, since die, machine and material drive reject rates.

## Defect options

The operator only chooses. Free text is never a defect. Each station offers exactly its own stage's list (table `qa.RegisterDefects`, 169 options), and each option keeps the sheet and column it replaces:
- GDC-CAST: Warm-up, and the 25 casting defects of *GDC Stage* (F:AD).
- MC-LINE:
  - the 19 MR defects of *Machine shop MR* (E:X);
  - SETTING, booked once under CR;
  - the 34 casting defects of *Machine shop CRAM* (E:AL).
- PT-INSP and FI-INSP: the 34 casting defects of the *PT* and *FI* sheets.
- REWORK: the operations of *Detailed Rework Data*, by stage:
  - RCM: welding;
  - M/C: bearing bore U/S;
  - PT: welding and runout;
  - Final: casting rework with 5 causes, and paint rework with 11 causes.

"Others" needs a remark. Every option is linked to the existing app's phenomenon of the same stage and name. An administrator retires an option with `IsActive = 0`, and a used option is never deleted.

## Models and dies

Die = model + cavity no., as in the die-wise rejection workbook. The rules:
- Casting production that ran, warm-up, casting and CRAM rejects name the model and the die that cast the wheel.
- Machining production, MR and setting name the model.
- A confirmed 0 (an idle machine) names neither.
- The die must be one of the model's and still active.
- A machine that changes die within a shift has one count per die, and the machine's output is their sum.

The administrator loads the master from the workbook:
```
python3 -I tools/die_master_from_workbook.py <die-wise.xlsx> <outside-the-repo>/dies.json
```
Then post the JSON to `POST /api/register/admin/dies`. The load is safe to repeat: it adds only what is missing. A die is retired with `PUT /api/register/admin/dies/{id}/active`. The master is plant data and is never committed. The tool refuses to write inside the repository and prints only counts.

## Workflow

Punch → **Submitted** (durable id from the phone; a retry with the same id and content gets the same answer, `200 alreadySubmitted`) → review:
- **Approve:** signed with SHA-256 over id, version, payload, approver and time.
- **Return:** a note is required. The owner corrects it, which makes a new version with a field-by-field diff.
- **Void as duplicate:** a link to the entry it repeats is required.

The first valid decision wins. A concurrent decision gets `decided_meanwhile` and the state that won.

Posted entries never change. A Quality Manager records an amendment or a reversal with a reason, linked to the original, and the plant QM approves it. Reports show the amended view, or the view as it stood at a given time (for example the shift close) with `asOf`.

One production count per machine-shift (`production_already_recorded`). A blank count is refused, and 0 is a confirmed zero.

## Shift close

The handover lists what is pending, returned, missing (machines without a count) and unconfirmed (a machine ran with no rejects punched and none confirmed), what is still on the phone, and the last sync. Each machine-shift has one of four states:
- ran with rejects;
- ran with confirmed zero rejects;
- confirmed zero production;
- count missing.

With anything open, the shift is **"Shift ended — exceptions open"**; otherwise **Closed**. A late entry into a closed shift is refused until the plant QM reopens the shift with a reason, or records an amendment.

## Reports

The morning screen answers five questions:
1. Rates, with the working shown.
2. Open shifts.
3. Top 3 defects.
4. What awaits approval or was returned.
5. Leakage and rework.

Figures from open shifts are marked provisional. Every report states its source:
- live approved register entries from the cutover date (`Register:Cutover`);
- the historical workbook period, where the register gives no figures;
- synthetic data (`Register:SyntheticData`).

Rejects on a machine-shift whose production count is missing are left out of CR and MR and named, never counted against other machines' production.

## Migration

1. Run `db/19_upgrade_master_shopfloor_register.sql` on the master database after db/18, then apply the grants in `db/15_api_permissions.sql`. Both are idempotent.
2. Assign the new roles to the plant QM and management accounts. Existing accounts keep their ids and history.
3. Assign operators to stations: `PUT /api/register/admin/users/{id}/stations`.
4. Set `Register:Cutover` only when a sheet family's replacement has been reconciled and signed off. Before cutover the register gives no figures.

## API (`/api/register`)

| Method | Endpoint |
|---|---|
| GET | `me`, `models` |
| GET | `catalogue` |
| POST | `shift/start`, `shift/end` |
| POST | `submissions` |
| GET | `submissions`, `submissions/{id}` |
| POST | `submissions/{id}/versions`, `submissions/{id}/decision` |
| GET | `shifts/handover` |
| POST | `shifts/close`, `shifts/reopen`, `shifts/cover` |
| GET | `reports/morning`, `reports/period` |
| POST | `admin/dies` |
| PUT | `admin/users/{id}/stations`, `admin/dies/{id}/active` |

## Tests

| Suite | Result |
|---|---|
| Unit: register rules (walkthrough 7.00 % and 8.00 %, machine-shift states, ledger, leakage, rework, die, WIP, catalogue, validation) | 67 register tests, part of 464 unit tests, all pass |
| Integration on SQL Server through the real API and the low-privilege login (`RegisterTests`, 13) | pass |
| Existing integration suite | 74 pass (87 in total with the register) |
| Die master tool (`tools/tests`, synthetic workbooks) | 2 pass |
| Mutation | not run (owner, 3 Dec: basic tests only) |

The integration tests cover:
- the two-day walkthrough (return, correct and approve; leak clean and failed; two rework operations; transfer and return; HT and machining counts);
- lost acknowledgement and server restart;
- concurrent approvals;
- self-approval (API and database);
- void with a duplicate link;
- a retired machine;
- a late entry, a close and a reopen;
- handover and an alternate supervisor;
- scope refusals;
- amendment and reversal views;
- blank vs zero production;
- the catalogue.

Device checks (a release-signed shared handset: save, recovery, handover) are **not run** here; they belong to Stage B2.
