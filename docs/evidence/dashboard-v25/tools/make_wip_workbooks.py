"""Synthetic WIP workbooks in the plant's two layouts (HT WIP and machining WIP), invented numbers, September 2026.
Usage: make_wip_workbooks.py <out dir> [--tamper MODE]
Each MODE writes one defect the importer must REFUSE (v25, Astra's reproductions), except "partial" which is a valid workbook:
  ht       a wrong HT grand total            mc       a wrong machining TOTAL
  dupe     a second HT count of 15 Sep at a later time (a copied sheet)
  swap     HT stage columns C and D swapped, headings and totals included
  rename   a machining heading R/O renamed "Runout"
  subtotal a wrong customer TOTAL: row      subsum   a wrong SUB TOTAL: row
  nogrand  the HT grand total row removed   footer   a named footer with quantities after the machining totals
  half     two machining quantities of half a wheel
  partial  (valid) one HT model blank on all four dates, and one stage counted as 0 for every model on one date
Layout as on the plant's sheets: HT title in A1, row 2 blank, headings in row 3; customer label merged down column A; TOTAL: per block,
SUB TOTAL: over the TOTAL rows since the previous SUB TOTAL, G.total. Machining: dates in row 1, M/C R/W R/O R/CUT in row 2, models,
TOTAL, and the four-column total in the row below TOTAL."""
import os, random, sys
from openpyxl import Workbook
out = sys.argv[1]; tamper = sys.argv[3] if len(sys.argv) > 3 and sys.argv[2] == '--tamper' else None; os.makedirs(out, exist_ok=True); R = random.Random(24)
GROUPS = [('HERO', ['SPL FR LW', 'SPL RR LW', 'HF FRONT']), ('BAJAJ', ['ALPHA FR', 'ALPHA RR']), ('HONDA', ['BETA 17']), ('', ['SAMPLE X1', 'Mix casting'])]   # '' = no customer label
wb = Workbook(); wb.remove(wb.active)
counts = [(11, '13:30 TO 15:00'), (15, '13:00 TO 15:30'), (23, '9:30'), (27, '7:30')] + ([(15, '17:00')] if tamper == 'dupe' else [])
for n, (day, when) in enumerate(counts):
    ws = wb.create_sheet(f'{day}.09.26' + (' (2)' if n == 4 else '')); ws['A1'] = f'WIP STOCK STATUS AS ON {day}.09.2026  ({when})'
    heads = ['', 'MODEL', ' BEFORE Shot Blasting', 'SHOT BLASTING OK', ' TOTAL']
    if tamper == 'swap' and day == 15: heads[2], heads[3] = heads[3], heads[2]
    for j, h in enumerate(heads): ws.cell(3, j + 1, h or None)
    row, g, sub = 4, [0, 0, 0], [0, 0, 0]
    for grp, models in GROUPS:
        top = row; t = [0, 0, 0]
        if grp: ws.cell(row, 1, grp)
        for m in models:
            a, b = R.randint(0, 2500), R.randint(0, 1500)
            if tamper == 'partial' and m == 'HF FRONT': ws.cell(row, 2, m); row += 1; continue   # blank on every date
            if tamper == 'partial' and day == 23: b = 0   # "shot blasting OK" counted as 0 for every model on 23 Sep
            if tamper != 'partial' and m == 'HF FRONT' and day == 15: ws.cell(row, 2, m); row += 1; continue   # one blank row
            if tamper == 'swap' and day == 15: a, b = b, a
            ws.cell(row, 2, m); ws.cell(row, 3, a); ws.cell(row, 4, b); ws.cell(row, 5, a + b); t = [t[0] + a, t[1] + b, t[2] + a + b]; row += 1
        ws.cell(row, 2, 'TOTAL:'); [ws.cell(row, 3 + k, t[k] + (9 if tamper == 'subtotal' and grp == 'BAJAJ' and day == 23 and k == 0 else 0)) for k in range(3)]
        g = [g[k] + t[k] for k in range(3)]; sub = [sub[k] + t[k] for k in range(3)]
        if grp == 'HERO': ws.merge_cells(start_row=top, start_column=1, end_row=row, end_column=1)
        row += 1
        if grp == 'BAJAJ':   # SUB TOTAL over HERO and BAJAJ, as the plant's sheet adds its first blocks
            ws.cell(row, 2, 'SUB TOTAL:'); [ws.cell(row, 3 + k, sub[k] + (4 if tamper == 'subsum' and day == 11 and k == 2 else 0)) for k in range(3)]; sub = [0, 0, 0]; row += 1
    if tamper != 'nogrand' or day != 27:
        ws.cell(row, 2, 'G.total'); [ws.cell(row, 3 + k, g[k] + (7 if tamper == 'ht' and day == 15 and k == 1 else 0)) for k in range(3)]
        ws.cell(row + 2, 2, 'MODEL'); ws.cell(row + 3, 2, 'Note: counted by the HT store')   # headings and notes below, as on the plant's sheet
wb.save(os.path.join(out, 'HT_WIP_synthetic.xlsx'))
wb = Workbook(); ws = wb.active; ws.title = 'Sheet1'; ws['A1'] = 'MODELS'; MODELS = ['SPL FR LW', 'SPL RR LW', 'ALPHA FR', 'BETA 17', 'MIX REWORK']
for i, day in enumerate([10, 15, 23, 27]):
    c = 2 + 4 * i; ws.cell(1, c, f'{day:02d}.09.2026  M/C WIP'); cats = ['M/C', 'R/W', 'R/O', 'R/CUT']
    if tamper == 'rename' and day == 15: cats[2] = 'Runout'
    [ws.cell(2, c + k, x) for k, x in enumerate(cats)]; tot = [0, 0, 0, 0]
    for r, m in enumerate(MODELS):
        vals = [0, R.randint(50, 900), R.randint(50, 900), R.randint(0, 300)] if m == 'MIX REWORK' else [R.randint(0, 600), 0, 0, 0]
        if tamper == 'half' and day == 23 and m in ('SPL FR LW', 'SPL RR LW'): vals[0] += 0.5
        ws.cell(3 + r, 1, m); [ws.cell(3 + r, c + k, vals[k]) for k in range(4)]; tot = [tot[k] + vals[k] for k in range(4)]
    tr = 3 + len(MODELS); ws.cell(tr, 1, 'TOTAL'); [ws.cell(tr, c + k, tot[k] + (5 if tamper == 'mc' and day == 23 and k == 0 else 0)) for k in range(4)]; ws.cell(tr + 1, c, sum(tot))
    if tamper == 'footer': ws.cell(tr + 3, 1, 'ROUTE CARD PENDING'); ws.cell(tr + 3, c, 40); ws.cell(tr + 4, c, 40)
wb.save(os.path.join(out, 'MC_WIP_synthetic.xlsx')); print('wrote', out, 'tamper', tamper)
