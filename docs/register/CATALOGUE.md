# Register catalogue: Post Operations list and rework matrix (R59)

The register's pick lists for **Post Operations** (booking point 2) and the **rework matrix** (rework groups 1–2, 3A, 3B–4 and 5: operation, then phenomenon) are configuration, not code. They live in `qa.RegisterDefects` on the master database. They are loaded from one JSON file by `tools/register/catalogue/catalogue_sql.js`.

**The plant's approved catalogue stays outside Git.** The repository holds only:
- `tools/register/catalogue/catalogue.synthetic.json`: invented labels such as "Weld fault 1" and "Post-op fault 2", with real operation names;
- `db/seed/register_catalogue_synthetic.sql`: the SQL generated from it, which the test databases and the screens' synthetic runs use.

Keep the approved file and the SQL generated from it on the plant server, or in the plant's own document store. Never commit either, and never paste them into a test log, screenshot or pull request.

## File format

```json
{
  "version": 60,
  "postOperations": [
    { "key": "PO-01", "name": "<label as on the sheet>", "dpr": "<DPR heading, optional>", "remark": false }
  ],
  "rework": {
    "G12":  [ { "key": "G12-WELD", "code": "WELD", "name": "Welding", "column": "", "phenomena": ["<label>", "<label>"] } ],
    "G3A":  [ ... ],
    "G3B4": [ ... ],
    "G5":   [ ... ]
  }
}
```

| Field | Rule |
|---|---|
| `version` | A whole number, 1 or more. It is stamped on every added or changed row (`CatalogueVersion`) and kept with each booking. A later catalogue never rewrites a stored booking. |
| `key` | 1–60 letters, digits, dot, dash or underscore, unique in the file. This is the row's **stable identity**: change a label by keeping its key. A phenomenon given as a plain string gets `<operation key>.<n>`, so add new phenomena at the end of the list or give them keys. |
| `name` | 1–200 characters, exactly as the operator should read it. |
| `code` | The operation's code: 1–20 capital letters, digits or underscore, unique within its group. |
| `dpr`, `column` | Optional. The DPR heading or column letter the option reports to. |
| `remark` | Optional. When `true`, booking that option requires a remark. |
| `phenomena` | At least one per operation, no label twice. A phenomenon may be an object `{ "key", "name", "dpr", "column", "remark" }`. |

Numbers shown on the screen restart in each group (operations 1, 2, 3, …) and in each operation (phenomena 1, 2, 3, …). They follow the order in the file.

## Loading it

```bash
node tools/register/catalogue/catalogue_sql.js <private>/catalogue.json --check
node tools/register/catalogue/catalogue_sql.js <private>/catalogue.json --out <private>/catalogue.sql
sqlcmd -S <instance> -E -b -d QualityMasterDB -i <private>/catalogue.sql
```

1. `--check` validates the file and prints the count per group and operation, without writing SQL. Any problem is named and the tool exits 1.
2. Without `--check`, the tool writes idempotent SQL. It runs in one transaction, after `db/22_upgrade_master_register_r59.sql` (it stops with 50032 if `db/22` has not run). It:
   - finds each option by its `key`, or the first time by stage, category, operation and label, and updates or adds it;
   - **retires** (`IsActive = 0`) an option of a managed stage (PO, G12, G3A, G3B4, G5) that the file no longer lists. It never deletes one: stored bookings keep their label, and a correction that still uses a retired option is told so ("… was retired …");
   - leaves the GDC, machining, PT and FI reject lists alone. Those come from `db/22` and the phenomena seed.
3. Running the same SQL again changes nothing (`RegisterR59BookingPointTests.R59_B3`).

Tablets pick up the new lists the next time they read the context. A booking saved on a tablet before the change and sent afterwards is checked against the new catalogue. If its option was retired in between, it is refused with the option named as retired, and the maker chooses again (Section 9 test 9, `RegisterR59RuleTests.A9_…`).

## Changing the catalogue later

Edit the private file, raise `version`, run `--check`, then generate and run the SQL at a quiet time, between shifts. A rename keeps the key. A removal retires the option. A new option gets a new key. Record the version and date in the plant's change log.
