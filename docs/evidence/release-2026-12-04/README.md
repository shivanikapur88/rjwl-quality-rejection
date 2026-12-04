# Release of 4 Dec 2026

On 4 Dec 2026 the owner authorized three steps ("merge deploy and republish"):
- merge the review stack into `main`;
- deploy;
- republish the morning dashboard.

Nothing was connected to the plant.

## Merge into main

- **PRs:** #38–#41, in order:
  - #38: the 3 Dec release record;
  - #39: register B4;
  - #40: register B5;
  - #41: register B6.
- **Before merging:** every PR's head contained its base, by GitHub's compare (behind 0), so no merge could conflict.
- **Method:** each PR was retargeted to `main` and merged with a merge commit. Its head SHA was pinned, so a moved branch would have stopped the merge. No branch was deleted.
- **Log:** `merge_log.txt` lists each PR's merge commit, its head, and GitHub's mergeable state, which was "clean" for all four.
- **Result:** `main` is at `810937f`, and no PR of the stack is left open.
- **Content check:** `main`'s tree is identical to `49e5131`, the B6 head that was tested (tree `82e95bf`).
  - That source passed every check: unit 504, integration 101, die tool 2, and the walkthrough 172 of 172 (`docs/evidence/register-b6/`).
- **CI:** the repository has no CI or deploy workflows, so merging started nothing.

## Morning dashboard republished as store version 48

- **Content:** the store held exactly the v39 build at version 47. The merge changed no file of the morning dashboard page.
- **Write:** `index.html` was written again with the same text, pinned to version 47. It is now version 48.
- **Read-back:** identical to what was written; SHA-256 `29303800…` matches the v39 build.
- **Unchanged:** the other six parts and the die datasets.
- **Full record:** `publication_record.json`.

## Deployment

**Not installed on a server.** The plant's API server, its SQL Server and the production settings (connection strings, `Jwt:Key`) cannot be reached from the build environment, and no server address was given.

A release package was built from `main` (`810937f`) with `dotnet publish -c Release`. It contains:
- the API with the dashboard and register;
- every `db/` script, without the seed workbook;
- the deployment and database runbooks;
- an install note (`DEPLOY_README.md`, also kept in this folder).

Its settings are the template only: no connection strings, no secrets, synthetic mode off, and no register cutover. A scan found no password, no plant name and no workbook in it.
- Package: `RJWL_Quality_release_2026-12-04_810937f.zip`, delivered to the owner and kept outside Git.
- SHA-256: `9a5b7f609146144e9681dde0ae60d17a24584766179b295ae71330febbd55163`.

The install follows `docs/BUILD_AND_DEPLOY.md` §4 and `docs/DATABASE_RUNBOOK.md` §2: backups first, then db/17–19 and db/15 where not yet applied.

## Still on hold

- **Live capture on the register.** It waits until the release-signed tablet passes `TABLET_TRIAL.md` T1–T15. Leave `Register:Cutover` unset.
- **Astra's review of B6** (PR #41 and `docs/register/README.md`, Stage B6) is requested with prompt v43.
- **The plant's DPR sheets stay in use.**
- **Open plant questions:** 11 (machines at each station) and 13 (RCM welding in the dashboard's rework total).
