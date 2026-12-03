# Register stage B2: verification evidence (synthetic data only)

Code under test: commit `5763881` on `claude/shopfloor-register-b2`. Every account, machine, model, die and figure here is synthetic (`tools/register/e2e/seed.js`, `Register:SyntheticData=true`). No plant workbook or plant figure was used.

| Check | Result | File |
|---|---|---|
| Synthetic walkthrough through the real screens (Chromium, fresh test databases) | 90 of 90 checks pass | `summary.txt`, `results.json` |
| Screenshots: phone 390×844, Android tablet portrait 800×1280 and landscape 1280×800, desktop 1440×900; English and Hindi | 33 | `screenshots.md` (each with what it shows) |
| Accessibility (axe-core 4.10.2, WCAG 2.1 A and AA rules) on 12 screens, Hindi included | no serious or critical violation | `results.json` (`axe`) |
| No sideways scrolling at phone and tablet-portrait widths | pass on every phone and tablet screenshot | `summary.txt` |
| Integration suite on SQL Server (real API, low-privilege login) | 88 pass | `integration_tests.txt` |
| Unit suite | 474 pass | (run output not kept; rerun with `dotnet test src/Quality.Tests.Unit`) |
| Die master tool (`tools/tests`) | 2 pass | — |
| Mutation | not run (owner, 3 Dec: basic tests only) | — |

## What the walkthrough proves

Two production days, through the screens, by six synthetic people (two operators, two Quality Managers, the plant QM, management):
- **Day 1, GDC:**
  - The operator starts the shift on two casting machines (only GDC-CAST's machines are offered).
  - They punch production 100 and a confirmed 0, warm-up 2, cold shot 2, a transfer of 50 and a return of 2, and HT WIP 40 at the HT station.
  - The Quality Manager returns the cold shot with a note. The operator corrects it to 1 (the change "2 → 1" is shown), and the Quality Manager approves version 2.
  - Hand over, then close: Closed, with who worked which station and machines.
- **Day 1, machining:**
  - Two machining machines (only MC-LINE's are offered): 80 and a confirmed 0, setting 1, MR 1, CRAM 2.
  - Two leak testers: wheel 001 passes; wheel 002 fails, then passes on the second tester.
  - Rework: PT welding, PT runout, and final paint with its cause. Machining WIP 25.
  - Twelve entries are approved, and the shift is closed.
- **Day 2:** no casting (two confirmed zeros), 20 machined, one CRAM.
- **Morning (day 1):**
  - Overall 7 ÷ 100 = 7.00 %.
  - CR 4 ÷ 100, MR 1 ÷ 80, CRAM 2 ÷ 80.
  - Leakage by casting date, and rework in operations.
- **Period (days 1–2):** 8 ÷ 100 = 8.00 %. Die SYN-MODEL-A S1: 100 cast, 6 casting-origin rejects, 6.00 %, provisional.

Failure cases:
- A second production count for a machine-shift is refused, shown as "Not accepted" with the reason, and discarded.
- A late entry into a closed shift is refused.
- **Lost answer:** the server stores the entry, but its answer is dropped. The tablet keeps the entry as not yet confirmed, resends the same id, and the server keeps one copy.
- **Offline save:** the entry is "Saved on this tablet", and the shift cannot be closed while it waits.
- **The app is closed:** on reopening, the sign-in screen says one entry waits. After sign-in it reaches the server (three leak runs, one copy each).
- **Amendment by a Quality Manager:** its author is not offered approval, another Quality Manager is told the plant QM approves it, and the plant QM approves it.
- **The installed app opens with no network:** the service worker keeps only the register's own files.

## Not run here

- Device checks on a release-signed shared Android tablet (save, recovery, handover on the plant network).
- A screen-reader pass on Android.
- The plant's review of the Hindi wording.
- A supervised review of November on the register.

## How to rerun

```
SQLCMD="sqlcmd -S localhost,14333 -U sa -P '…' -C" QR_SQL="Server=localhost,14333;User Id=sa;Password=…;TrustServerCertificate=True" \
  tools/register/e2e/run.sh <out-dir> <path-to>/axe.min.js
```

The script creates fresh `QRREG_*` test databases, starts the API with synthetic data, seeds, and runs the walkthrough. Never point it at a plant server.
