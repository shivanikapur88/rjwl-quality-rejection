"""Synthetic WIP workbooks in the plant's two layouts (HT WIP and machining WIP), invented numbers, September 2026.
Usage: make_wip_workbooks.py <out dir> [--tamper MODE]
Each MODE writes one defect the importer must REFUSE, except the valid workbooks "partial", "xldate", "newgroup" and "emptysheet"
(and "older", refused only when a later import is current):
  v25 (Astra, review of v24):
  ht       a wrong HT grand total            mc       a wrong machining TOTAL
  (footer, accepted with the footer ignored in v25, is REFUSED from v26 on: figures below the totals are never ignored silently)
  dupe     a second HT count of 15 Sep at a later time (a copied sheet)
  swap     HT stage columns C and D swapped, headings and totals included
  rename   a machining heading R/O renamed "Runout"
  subtotal a wrong customer TOTAL: row      subsum   a wrong SUB TOTAL: row   (ht, subtotal, subsum: the tampered row still reads
           before + OK = total, so only the check against the detail can catch it)
  nogrand  the HT grand total row removed   footer   a named footer with quantities after the machining totals
  half     two machining quantities of half a wheel
  partial  (valid) one HT model blank on all four dates, and one stage counted as 0 for every model on one date
  v26 (Astra, review of v25):
  xldate      (valid) the 15 Sep machining date is a real Excel date cell, not text: all 144 rows must be read
  baddate     the 23 Sep machining date reads "31.09.2026", which is not a calendar date
  secondsheet a second, populated machining sheet
  onhold      the HT heading "Before Shot Blasting – on hold only" (a different stage that starts with an accepted spelling)
  nosub       the SUB TOTAL row removed from the 23 Sep HT sheet (its TOTAL rows still agree)
  blanktotal  the 27 Sep machining R/CUT TOTAL cell left blank where its detail adds to 0
  rowtotal    an HT row whose "before" cell is blank and whose stated total (200) is below its one known part (300)
  losthead    the 27 Sep block's date and its M/C heading both blank: four populated columns belong to no dated block
  v26 (Fable check):
  onlytotal   an HT row with both stage cells blank and a stated total (wheels in no stage); column totals adjusted to match
  bigtotal    an HT row with "before" blank, OK 447 and a stated total 1,194 (747 wheels in no stage); column totals adjusted
  htdupmodel  an HT model listed twice in one count        mcdupmodel  a machining model listed twice
  blankname   an HT row with quantities and no model name  extracol    a filled HT cell right of the TOTAL column
  afterG      a figure three rows below G.total            secondtable a figure below the machining totals
  longdate    a machining date "111.09.2026"                year2062    a machining date in 2062
  totalrow    a TOTAL row whose total cell is not before + OK (its two stage cells agree with the block)
  older       (valid alone) every date moved to August: refused only when a September import is current
  future      every date moved to the next year (September 2027): refused while that is after today (v29, second Fable check)
  newgroup    (valid) a new customer block on 27 Sep        emptysheet  (valid) an extra, empty HT sheet
Layout as on the plant's sheets: HT title in A1, row 2 blank, headings in row 3; customer label merged down column A; TOTAL: per block,
SUB TOTAL: over the TOTAL rows since the previous SUB TOTAL, G.total. Machining: dates in row 1, M/C R/W R/O R/CUT in row 2, models,
TOTAL, and the four-column total in the row below TOTAL."""
import datetime, os, random, sys
from openpyxl import Workbook
out = sys.argv[1]; tamper = sys.argv[3] if len(sys.argv) > 3 and sys.argv[2] == '--tamper' else None; os.makedirs(out, exist_ok=True); R = random.Random(24)
GROUPS = [('HERO', ['SPL FR LW', 'SPL RR LW', 'HF FRONT']), ('BAJAJ', ['ALPHA FR', 'ALPHA RR']), ('HONDA', ['BETA 17']), ('', ['SAMPLE X1', 'Mix casting'])]   # '' = no customer label
wb = Workbook(); wb.remove(wb.active)
counts = [(11, '13:30 TO 15:00'), (15, '13:00 TO 15:30'), (23, '9:30'), (27, '7:30')] + ([(15, '17:00')] if tamper == 'dupe' else [])
MON = 8 if tamper == 'older' else 9; YR = '2027' if tamper == 'future' else '2026'
for n, (day, when) in enumerate(counts):
    ws = wb.create_sheet(f'{day}.{MON:02d}.{YR[2:]}' + (' (2)' if n == 4 else '')); ws['A1'] = f'WIP STOCK STATUS AS ON {day}.{MON:02d}.{YR}  ({when})'
    groups = GROUPS + ([('TVS', ['GAMMA 15'])] if tamper == 'newgroup' and day == 27 else [])
    heads = ['', 'MODEL', ' BEFORE Shot Blasting', 'SHOT BLASTING OK', ' TOTAL']
    if tamper == 'swap' and day == 15: heads[2], heads[3] = heads[3], heads[2]
    if tamper == 'onhold' and day == 11: heads[2] = 'Before Shot Blasting – on hold only'
    for j, h in enumerate(heads): ws.cell(3, j + 1, h or None)
    row, g, sub = 4, [0, 0, 0], [0, 0, 0]
    for grp, models in groups:
        top = row; t = [0, 0, 0]
        if grp: ws.cell(row, 1, grp)
        for m in models:
            a, b = R.randint(0, 2500), R.randint(0, 1500)
            if tamper == 'partial' and m == 'HF FRONT': ws.cell(row, 2, m); row += 1; continue   # blank on every date
            if tamper == 'partial' and day == 23: b = 0   # "shot blasting OK" counted as 0 for every model on 23 Sep
            if tamper != 'partial' and m == 'HF FRONT' and day == 15: ws.cell(row, 2, m); row += 1; continue   # one blank row
            if tamper == 'swap' and day == 15: a, b = b, a
            if tamper == 'rowtotal' and m == 'BETA 17' and day == 27:   # before blank, OK 300, total 200
                ws.cell(row, 2, m); ws.cell(row, 4, 300); ws.cell(row, 5, 200); t = [t[0], t[1] + 300, t[2] + 200]; row += 1; continue
            if tamper == 'onlytotal' and m == 'ALPHA FR' and day == 11:   # both stages blank, total stated: the stage totals leave it out
                ws.cell(row, 2, m); ws.cell(row, 5, a + b); t = [t[0], t[1], t[2] + a + b]; row += 1; continue
            if tamper == 'bigtotal' and m == 'ALPHA FR' and day == 11:   # before blank, OK 447, total 1,194
                ws.cell(row, 2, m); ws.cell(row, 4, 447); ws.cell(row, 5, 1194); t = [t[0], t[1] + 447, t[2] + 1194]; row += 1; continue
            ws.cell(row, 2, m); ws.cell(row, 3, a); ws.cell(row, 4, b); ws.cell(row, 5, a + b); t = [t[0] + a, t[1] + b, t[2] + a + b]; row += 1
            if tamper == 'htdupmodel' and m == 'ALPHA FR' and day == 15:
                ws.cell(row, 2, m); ws.cell(row, 3, 10); ws.cell(row, 4, 5); ws.cell(row, 5, 15); t = [t[0] + 10, t[1] + 5, t[2] + 15]; row += 1
            if tamper == 'blankname' and m == 'ALPHA FR' and day == 15:
                ws.cell(row, 3, 10); ws.cell(row, 4, 5); ws.cell(row, 5, 15); t = [t[0] + 10, t[1] + 5, t[2] + 15]; row += 1
            if tamper == 'extracol' and m == 'ALPHA FR' and day == 15: ws.cell(row - 1, 6, 25)
        ws.cell(row, 2, 'TOTAL:'); [ws.cell(row, 3 + k, t[k] + (9 if tamper == 'subtotal' and grp == 'BAJAJ' and day == 23 and k in (0, 2) else 0)) for k in range(3)]   # the row stays before + OK = total
        if tamper == 'totalrow' and grp == 'HONDA' and day == 23: ws.cell(row, 5, t[2] + 6); t = [t[0], t[1], t[2] + 6]   # total cell ≠ before + OK; the grand total follows it
        g = [g[k] + t[k] for k in range(3)]; sub = [sub[k] + t[k] for k in range(3)]
        if grp == 'HERO': ws.merge_cells(start_row=top, start_column=1, end_row=row, end_column=1)
        row += 1
        if grp == 'BAJAJ' and not (tamper == 'nosub' and day == 23):   # SUB TOTAL over HERO and BAJAJ, as the plant's sheet adds its first blocks
            ws.cell(row, 2, 'SUB TOTAL:'); [ws.cell(row, 3 + k, sub[k] + (4 if tamper == 'subsum' and day == 11 and k in (1, 2) else 0)) for k in range(3)]; sub = [0, 0, 0]; row += 1
    if tamper != 'nogrand' or day != 27:
        ws.cell(row, 2, 'G.total'); [ws.cell(row, 3 + k, g[k] + (7 if tamper == 'ht' and day == 15 and k in (1, 2) else 0)) for k in range(3)]
        ws.cell(row + 1, 2, 7); ws.cell(row + 1, 4, 120)   # one row of figures directly below G.total, as on the plant's sheets (not read)
        ws.cell(row + 2, 2, 'MODEL'); ws.cell(row + 3, 2, 'Note: counted by the HT store')   # headings and notes below, as on the plant's sheet
        if tamper == 'afterG' and day == 23: ws.cell(row + 3, 4, 60)
if tamper == 'emptysheet': wb.create_sheet('Sheet9')
wb.save(os.path.join(out, 'HT_WIP_synthetic.xlsx'))
wb = Workbook(); ws = wb.active; ws.title = 'Sheet1'; ws['A1'] = 'MODELS'; MODELS = ['SPL FR LW', 'SPL RR LW', 'ALPHA FR', 'BETA 17', 'MIX REWORK'] + (['SPL FR LW'] if tamper == 'mcdupmodel' else [])
for i, day in enumerate([10, 15, 23, 27]):
    c = 2 + 4 * i; ws.cell(1, c, f'{day:02d}.{MON:02d}.{YR}  M/C WIP'); cats = ['M/C', 'R/W', 'R/O', 'R/CUT']
    if tamper == 'longdate' and day == 23: ws.cell(1, c).value = '1' + ws.cell(1, c).value
    if tamper == 'year2062' and day == 23: ws.cell(1, c).value = '23.09.2062  M/C WIP'
    if tamper == 'xldate' and day == 15: ws.cell(1, c).value = datetime.datetime(2026, 9, 15); ws.cell(1, c).number_format = 'dd.mm.yyyy'
    if tamper == 'baddate' and day == 23: ws.cell(1, c).value = '31.09.2026  M/C WIP'
    if tamper == 'rename' and day == 15: cats[2] = 'Runout'
    if tamper == 'losthead' and day == 27: ws.cell(1, c).value = None; cats[0] = None
    [ws.cell(2, c + k, x) for k, x in enumerate(cats)]; tot = [0, 0, 0, 0]
    for r, m in enumerate(MODELS):
        vals = [0, R.randint(50, 900), R.randint(50, 900), R.randint(0, 300)] if m == 'MIX REWORK' else [R.randint(0, 600), 0, 0, 0]
        if tamper == 'half' and day == 23 and m in ('SPL FR LW', 'SPL RR LW'): vals[0] += 0.5
        if tamper == 'blanktotal' and day == 27: vals[3] = 0   # R/CUT is 0 for every model on 27 Sep
        ws.cell(3 + r, 1, m); [ws.cell(3 + r, c + k, vals[k]) for k in range(4)]; tot = [tot[k] + vals[k] for k in range(4)]
    tr = 3 + len(MODELS); ws.cell(tr, 1, 'TOTAL'); [ws.cell(tr, c + k, tot[k] + (5 if tamper == 'mc' and day == 23 and k == 0 else 0)) for k in range(4)]; ws.cell(tr + 1, c, sum(tot))
    if tamper == 'blanktotal' and day == 27: ws.cell(tr, c + 3).value = None
    if tamper == 'secondtable' and day == 15: ws.cell(tr + 4, c + 1, 33)
    if tamper == 'footer': ws.cell(tr + 3, 1, 'ROUTE CARD PENDING'); ws.cell(tr + 3, c, 40); ws.cell(tr + 4, c, 40)
if tamper == 'secondsheet':
    w2 = wb.create_sheet('Sheet2'); w2['A1'] = 'MODELS'; w2['B1'] = '30.09.2026  M/C WIP'; w2['B2'] = 'M/C'; w2['A3'] = 'SPL FR LW'; w2['B3'] = 120
wb.save(os.path.join(out, 'MC_WIP_synthetic.xlsx')); print('wrote', out, 'tamper', tamper)
