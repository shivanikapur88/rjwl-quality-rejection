"""Synthetic WIP workbooks in the plant's two layouts (HT WIP and machining WIP), invented numbers, September 2026.
Usage: make_wip_workbooks.py <out dir> [--tamper ht|mc]   (--tamper writes one wrong total, which the parser must refuse)"""
import os, random, sys
from openpyxl import Workbook
out = sys.argv[1]; tamper = sys.argv[3] if len(sys.argv) > 3 and sys.argv[2] == '--tamper' else None; os.makedirs(out, exist_ok=True); R = random.Random(24)
GROUPS = [('HERO', ['SPL FR LW', 'SPL RR LW', 'HF FRONT']), ('BAJAJ', ['ALPHA FR', 'ALPHA RR']), ('HONDA', ['BETA 17']), ('', ['SAMPLE X1', 'Mix casting'])]   # '' = no customer label, as in the plant's sheet
wb = Workbook(); wb.remove(wb.active)
for day, when in [(11, '13:30 TO 15:00'), (15, '13:00 TO 15:30'), (23, '9:30'), (27, '7:30')]:
    ws = wb.create_sheet(f'{day}.09.26'); ws['A1'] = f'WIP STOCK STATUS AS ON {day}.09.2026  ({when})'
    for j, h in enumerate(['', 'MODEL', ' BEFORE Shot Blasting', 'SHOT BLASTING OK', ' TOTAL']): ws.cell(2, j + 1, h or None)
    row, g = 3, [0, 0, 0]
    for grp, models in GROUPS:
        top = row; t = [0, 0, 0]
        if grp: ws.cell(row, 1, grp)
        for m in models:
            a, b = R.randint(0, 2500), R.randint(0, 1500)
            if m == 'HF FRONT' and day == 15: ws.cell(row, 2, m); row += 1; continue   # a blank row, as in the plant's sheet
            ws.cell(row, 2, m); ws.cell(row, 3, a); ws.cell(row, 4, b); ws.cell(row, 5, a + b); t = [t[0] + a, t[1] + b, t[2] + a + b]; row += 1
        ws.cell(row, 2, 'TOTAL:'); [ws.cell(row, 3 + k, t[k]) for k in range(3)]; g = [g[k] + t[k] for k in range(3)]
        if grp == 'HERO': ws.merge_cells(start_row=top, start_column=1, end_row=row, end_column=1)   # a merged label, as in the plant's sheet
        row += 1
    ws.cell(row, 2, 'G.total'); [ws.cell(row, 3 + k, g[k] + (7 if tamper == 'ht' and day == 15 and k == 1 else 0)) for k in range(3)]
wb.save(os.path.join(out, 'HT_WIP_synthetic.xlsx'))
wb = Workbook(); ws = wb.active; ws.title = 'Sheet1'; ws['A1'] = 'MODELS'; MODELS = ['SPL FR LW', 'SPL RR LW', 'ALPHA FR', 'BETA 17', 'MIX REWORK']
for i, day in enumerate([10, 15, 23, 27]):
    c = 2 + 4 * i; ws.cell(1, c, f'{day:02d}.09.2026  M/C WIP'); [ws.cell(2, c + k, x) for k, x in enumerate(['M/C', 'R/W', 'R/O', 'R/CUT'])]; tot = [0, 0, 0, 0]
    for r, m in enumerate(MODELS):
        vals = [0, R.randint(50, 900), R.randint(50, 900), R.randint(0, 300)] if m == 'MIX REWORK' else [R.randint(0, 600), 0, 0, 0]
        ws.cell(3 + r, 1, m); [ws.cell(3 + r, c + k, vals[k]) for k in range(4)]; tot = [tot[k] + vals[k] for k in range(4)]
    tr = 3 + len(MODELS); ws.cell(tr, 1, 'TOTAL'); [ws.cell(tr, c + k, tot[k] + (5 if tamper == 'mc' and day == 23 and k == 0 else 0)) for k in range(4)]; ws.cell(tr + 1, c, sum(tot))
wb.save(os.path.join(out, 'MC_WIP_synthetic.xlsx')); print('wrote', out, 'tamper', tamper)
