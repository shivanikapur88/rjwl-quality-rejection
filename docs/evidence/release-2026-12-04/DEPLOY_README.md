# RJWL Quality: release package of 4 Dec 2026 (main `810937f`)

This package is the Quality API built from `main` at `810937f` (register stage B6). It contains the web dashboard and the shop-floor register. It was built with `dotnet publish src/Quality.Api -c Release`, and nothing from the plant is in it:
- `appsettings.json` is the template: empty connection strings, empty `Jwt:Key`, empty `Bootstrap:*`;
- `Register:SyntheticData` is off;
- `Register:Cutover` is not set, so the register gives no figures until it is.

It has **not** been installed anywhere. The plant's IT person installs it on the plant server. The full steps are in `docs/BUILD_AND_DEPLOY.md` §3–4 and `docs/DATABASE_RUNBOOK.md` §2, both included here.

## Contents
- `api/`: the published API (`dotnet Quality.Api.dll`, or IIS with the ASP.NET Core Hosting Bundle 10.0). It serves `/api/`, `/dashboard/` (cache `qr-dashboard-v33`) and `/register/` (cache `qr-register-v7`) from the site root.
- `db/`: every SQL script on `main`.
- `docs/`: `BUILD_AND_DEPLOY.md`, `DATABASE_RUNBOOK.md`, `register/README.md`, `register/TABLET_TRIAL.md`.

## Install (summary; follow the runbooks)
1. **Back up** QualityMasterDB, GDC_AndonDB and MachineShopDB (runbook §5).
   - Never restore GDC_AndonDB or MachineShopDB whole as a rollback: other systems write to them.
2. Stop the running API.
3. In QualityMasterDB, run the upgrade scripts not yet applied on this server, in order.
   - This release needs 17, 18 and **19** (`19_upgrade_master_shopfloor_register.sql`, the register).
   - Then run `15_api_permissions.sql` in each of the three databases. All of these scripts are idempotent.
4. Copy `api/` to the server and set the production settings as environment variables (`ConnectionStrings__Master`, `…__GdcEntries`, `…__CncEntries`, `…__PreEntries`, `…__FinalEntries`, `Jwt__Key`). Keep the existing `Jwt:Key` unless everyone should be signed out. Set `ASPNETCORE_ENVIRONMENT=Production`.
5. Start the API, then check each of these:
   - `GET /api/health` → 200;
   - `GET /api/health/ready` → 200 with every component `ok`;
   - `https://<server>/dashboard/` shows the sign-in page;
   - `https://<server>/register/` shows the register sign-in.
6. Serve `/dashboard/`, `/register/` and `/api/` from the same origin at the site root (no path base). Use HTTPS, which installing the apps and keeping tablets offline both need.
7. Run one instance only.

## What stays on hold
- **Live capture on the register.** It waits until the release-signed tablet passes the save, recovery and handover tests (`TABLET_TRIAL.md` T1–T15).
  - Until then, give register roles only to the people in the supervised trial.
  - Leave `Register:Cutover` unset.
- **The plant's DPR sheets stay in use.** They are reconciled with the register; none is retired.

## Rollback
Stop the new API and redeploy the previous build on the upgraded schema; the schema changes are additive (`BUILD_AND_DEPLOY.md` §4, Rollback).
