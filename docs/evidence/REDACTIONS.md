# Redactions in committed evidence

## 8 Dec 2026: a staff member's name removed from old dashboard pages

At the owner's request, a plant staff member's name was removed from 26 dashboard pages (v14 to v39 sources and built pages) and one README (`dashboard-v24/README.md`). Only words changed:

| Before | After |
|---|---|
| `// Plant rule (<name>, 30 Nov): …` (a code comment) | `// Plant rule (confirmed by the plant, 30 Nov): …` |
| `The plant (<name>, 1 Dec 2026) sent two WIP workbooks …` | `The plant (1 Dec 2026) sent two WIP workbooks …` |

No code, figure or rule changed.

**Consequences:**
- The `source_sha256` values in the older `publication_record.json` files, and the page hashes in `results/clean_clone.txt`, describe the pages as they were published, before this edit. Those hashes now match the file at the commit where each was recorded, not the current file.
- The built pages that were published (`build/` folders, the shared dashboard) strip comments and never contained the name. The live dashboard is unchanged and was not republished.
- The name is still in the Git history of earlier commits. Removing it from history would rewrite merged branches and needs separate authorisation.
