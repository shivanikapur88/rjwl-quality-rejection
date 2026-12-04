# Release of 3 Dec 2026

The owner authorized two steps on 3 Dec 2026 ("merge and publish"):
- merge the whole review stack into `main`;
- publish dashboard v39 as store version 47.

Nothing was deployed to a server, and nothing was connected to the plant.

## Merge into main

- **PRs:** #1 to #37, in order:
  - #1–#33 were the earlier rounds;
  - #34 was dashboard v39;
  - #35–#37 were the shop-floor register B1–B3.
- **Before merging:** every PR's head contained its base, so no merge could conflict.
- **Method:** each PR was retargeted to `main` and merged with a merge commit. Its head SHA was pinned, so a moved branch would have stopped the merge. No branch was deleted.
- **Log:** `merge_log.txt` lists each PR's merge commit, its head, and GitHub's mergeable state, which was "clean" for all 37.
- **Result:** `main` is at `1de42b3`, and no PR is left open.
- **Content check:** `main` differs from `claude/shopfloor-register-b3` (`777daad`) by exactly the v38→v39 diff. That diff touches 50 files, all evidence plus `docs/TEST_EVIDENCE.md`.
- **Checks on `main`:**
  - Core, Api and the unit tests build with 0 warnings;
  - unit tests: 483 of 483 pass.

  The integration suite (98 pass) and the register walkthrough (119 of 119) ran on `777daad`. Its source code is identical to `main`'s.
- **Deployment:** none. The repository has no CI or deploy workflows, so merging started nothing.

## Dashboard v39 published as store version 47

Only the page was published; the die datasets are unchanged at version 7, and no plant figures were written. The full record is in `docs/evidence/dashboard-v39/publication_record.json`.

1. The stored `index.html` was read back at version 46, and was equal to the v38 build.
2. The plan was three new parts, while `rj.db1d39fa.css`, `rj-1.320c309a.js` and `rj-4.b16328df.js` were already stored.
3. The three parts and `index.html`, pinned to version 46, were written in one atomic batch. `index.html` is now at version 47.
4. The read-back found all 7 files of `build/` in the store with their SHA-256.

## Still open

- **Astra's reviews:** dashboard v39 and register B3 are not yet reviewed. Her findings will be fixed on new branches from `main`.
- **The plant side**, as in `docs/register/README.md`:
  - the device tests on a release-signed tablet. Live capture stays on hold until they pass.
  - the Hindi review;
  - the first reconciliation with a real DPR workbook, which happens outside Git.

  The plant's sheets stay in use.
