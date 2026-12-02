"""A SYNTHETIC die-wise rejection workbook in the plant's layout (invented models and numbers, September 2026).
Usage: make_die_workbook.py <out dir> [--tamper MODE]
Layout as the plant's sheet: A1 "Month", B1 the month; row 2 Model Name / Cavity No. / Production, a "Total" after the casting block and
after the CRAM block, then Overall Rejection and Overall Rejection %; row 3 the defect names (Warm-Up first); one row per model and die;
a final Total row. Models: ALPHA FR (dies S1-S6), BETA 17 (S7-S9, S9 listed with no entries), HF FRONT (Hero; S24 with rejects and no
production), ABVA RR (Hero; S1 with casting only, CRAM blank). Formulas are written as values.
MODE (valid unless marked "refused"):
  plantaa    the casting Total typed differently from its columns on two dies (as on the plant's sheet): refused without
             --casting-from-columns, accepted with it
  crambad    a CRAM Total that is not its columns (refused)       overall    an Overall Rejection that is not casting + CRAM (refused)
  totalrow   a wrong figure in the final Total row (refused)      dupdie     a model and die listed twice (refused)
  half       half a wheel (refused)                               partial    a CRAM block partly blank (refused)
  nowarmup   the first casting column is not Warm-Up (refused)    duphead    a casting defect heading repeated (refused)
  nototal    the CRAM block's Total column missing (refused)      secondsheet a second populated sheet (refused)
  nomonth    no month in B1 (refused)                             belowtotal a figure below the Total row (refused)
  rightcol   a filled cell right of Overall Rejection % (refused)
  v28 (Astra, review of v27):
  lostcol    as plantaa, and a populated casting column (Crack) deleted with the typed totals left as they were: refused even with
             --casting-from-columns (the heading list no longer matches the layout)
  renamedcol a CRAM heading renamed (refused: layout)          pctbad     a die's Overall Rejection % wrong (refused)
  pcttotal   the Total row's Overall Rejection % wrong (refused)
  emptyctrl  a listed die with no defect cells given an Overall Rejection of 5, carried into the Total row and its % (refused)
  v29 (Astra, review of v28):
  pcttext    a die's Overall Rejection % typed as text "99%" (refused)      pctref     a die's % an Excel #REF! error (refused)
  pctblanktotal the Total row's % left blank (refused)                       older      the same sheet dated Aug '26 (refused while Sep is current)
  v29 (Fable check):
  future     the sheet dated a month that has not begun (refused)           dupcase    die "S2" listed again as "s2 " (refused)
  modelcase  one row's model spelled "beta 17" beside "BETA 17" (refused)
  v30 (Astra, review of v29):
  noverall   a die with rejects has its Overall Rejection blank and its % 0, the Total row summing the rest (refused)
  zeroref    every die's production 0 and the Total row's % an Excel #REF! error (refused)
  zerodiv    every die's production 0 and the Total row's % #DIV/0!, Excel's own result (valid)
  v30 (owner, the corrected November sheet of 2 Dec):
  sparse     HF FRONT S25's zero CRAM cells left blank, as the plant typed two rows (refused unless --blank-as-zero names that row)
  sparsebad  as sparse, and one of S25's NON-zero CRAM cells blank too, its Total unchanged (refused even with --blank-as-zero)
  v31 (Astra, review of v30):
  castmiss   ALPHA FR S1's first non-zero casting defect cell blanked, the Total row recomputed, the die's own casting Total kept: refused
             even with --blank-as-zero and --casting-from-columns together (a figure is missing)
  zeroverall ALPHA FR S3 with production, both stages reported with every figure 0, its % 0 and its Overall Rejection blank (refused)
  v32 (Astra, review of v31):
  unicode    the models ALPHA FR and BETA 17 named "\uff21LPHA FR" (a full-width A) and "\U00020bb7ETA 17" (a character outside the Basic
             Multilingual Plane), both 10 bytes in UTF-8 so their order is decided by those characters: valid; Python and JavaScript order
             such strings differently (UTF-16 puts the second first, the bytes the first), the byte-defined digest must not"""
import os, random, sys
from openpyxl import Workbook
out = sys.argv[1]; tamper = sys.argv[3] if len(sys.argv) > 3 and sys.argv[2] == '--tamper' else None; os.makedirs(out, exist_ok=True); R = random.Random(27)
CAST = ['Warm-Up', 'Bore B/H', 'Rim Non Filling', 'Crack', 'Cold Shot', 'Gas Block', 'CI Ring Shift', 'Shrinkage', 'Others']
CRAM = ['C.I. RING UNCLEAN', 'B.H ON RIM', 'PIN DEEP', 'NON FILLING', 'BORE SHIFT', 'AIR LEAKAGE', 'POROSITY', 'RUN OUT', 'PAINT PEEL OFF', 'OTHERS']
if tamper == 'nowarmup': CAST[0] = 'Warmup shots'
if tamper == 'duphead': CAST[3] = 'Bore B/H'
wb = Workbook(); ws = wb.active; ws.title = 'Sheet1'
import datetime as _dt
_fut = _dt.date.today().replace(day=1) + _dt.timedelta(days=62)
ws['A1'] = 'Month'; ws['B1'] = None if tamper == 'nomonth' else ("Aug '26" if tamper == 'older' else (_fut.strftime("%b '%y") if tamper == 'future' else "Sep '26")); ws['D1'] = 'Die Wise Defect Wise Rejection'
T1 = 4 + len(CAST); T2 = T1 + 1 + len(CRAM); OV = T2 + 1
for c, h in ((1, 'Model Name'), (2, 'Cavity No.'), (3, 'Production'), (T1, 'Total'), (T2, 'Total' if tamper != 'nototal' else None), (OV, 'Overall Rejection'), (OV + 1, 'Overall Rejection %')): ws.cell(2, c, h)
for i, h in enumerate(CAST): ws.cell(3, 4 + i, h)
for i, h in enumerate(CRAM): ws.cell(3, T1 + 1 + i, h)
DIES = [('ALPHA FR', f'S{i}') for i in range(1, 7)] + [('BETA 17', 'S7'), ('BETA 17', 'S8'), ('BETA 17', 'S9'), ('HF FRONT', 'S24'), ('HF FRONT', 'S25'), ('ABVA RR', 'S1')]
if tamper == 'dupdie': DIES.insert(3, ('ALPHA FR', 'S2'))
if tamper == 'dupcase': DIES.insert(3, ('ALPHA FR', 's2 '))
if tamper == 'modelcase': DIES[7] = ('beta 17', 'S8')   # v29 (second Fable check): one model spelled two ways
row, tot = 4, {}
for n, (m, d) in enumerate(DIES):
    ws.cell(row, 1, {'ALPHA FR': '\uff21LPHA FR', 'BETA 17': '\U00020bb7ETA 17'}.get(m, m) if tamper == 'unicode' else m); ws.cell(row, 2, d)   # v32: names as written only
    if (m, d) == ('BETA 17', 'S9'): ws.cell(row, T1, 0); ws.cell(row, T2, 0); ws.cell(row, OV, 0); row += 1; continue   # listed, no entries (formula totals 0)
    prod = None if (m, d) == ('HF FRONT', 'S24') else R.randint(800, 6000)
    cast = [R.randint(10, 80)] + [R.choice([0, 0, R.randint(1, 30)]) for _ in CAST[1:]]
    cram = None if (m, d) == ('ABVA RR', 'S1') else [R.choice([0, R.randint(1, 60)]) for _ in CRAM]
    if tamper == 'zeroverall' and (m, d) == ('ALPHA FR', 'S3'): cast = [0] * len(cast); cram = [0] * len(cram)   # v31: reported, all zero
    if tamper == 'half' and n == 1: cast[2] += 0.5
    if prod is not None: ws.cell(row, 3, prod)
    for i, q in enumerate(cast): ws.cell(row, 4 + i, q)
    ct = sum(cast) - (13 if tamper in ('plantaa', 'lostcol') and n in (0, 4) else 0)   # plantaa: the sheet's Total typed differently
    ws.cell(row, T1, ct)
    if tamper == 'castmiss' and (m, d) == ('ALPHA FR', 'S1'): ws.cell(row, 4 + next(i for i, q in enumerate(cast) if i and q)).value = None   # v31: a real figure missing, the Total kept
    if cram is not None:
        for i, q in enumerate(cram): ws.cell(row, T1 + 1 + i, q)
        if tamper == 'partial' and n == 2: ws.cell(row, T1 + 3).value = None
        if tamper in ('sparse', 'sparsebad') and (m, d) == ('HF FRONT', 'S25'):   # v30 (owner): zeros typed as blanks
            for i, q in enumerate(cram):
                if q == 0: ws.cell(row, T1 + 1 + i).value = None
            if tamper == 'sparsebad': ws.cell(row, T1 + 1 + next(i for i, q in enumerate(cram) if q)).value = None   # a real figure missing
        ws.cell(row, T2, sum(cram) + (5 if tamper == 'crambad' and n == 1 else 0))
    ws.cell(row, OV, ct + (sum(cram) if cram else 0) + (4 if tamper == 'overall' and n == 3 else 0))
    if prod: ws.cell(row, OV + 1, ws.cell(row, OV).value / prod)
    if tamper == 'zeroverall' and (m, d) == ('ALPHA FR', 'S3'): ws.cell(row, OV).value = None; ws.cell(row, OV + 1).value = 0
    for c in range(3, OV + 1):
        v = ws.cell(row, c).value
        if isinstance(v, (int, float)): tot[c] = tot.get(c, 0) + v
    row += 1
ws.cell(row, 1, 'Total')
for c, v in tot.items(): ws.cell(row, c, v + (9 if tamper == 'totalrow' and c == 5 else 0))
ws.cell(row, OV + 1, tot[OV] / tot[3])
if tamper == 'belowtotal': ws.cell(row + 2, 3, 120)
if tamper == 'rightcol': ws.cell(5, OV + 3, 'check')
if tamper == 'pctbad': ws.cell(5, OV + 1).value = ws.cell(5, OV + 1).value + 0.01   # one die's % only
if tamper == 'pcttotal': ws.cell(row, OV + 1).value = ws.cell(row, OV + 1).value + 0.001   # the Total row's % only
if tamper == 'pcttext': ws.cell(5, OV + 1).value = '99%'
if tamper == 'pctref': ws.cell(5, OV + 1).value = '#REF!'
if tamper == 'pctblanktotal': ws.cell(row, OV + 1).value = None
if tamper == 'emptyctrl':
    er = next(r for r in range(4, row) if ws.cell(r, 2).value == 'S9'); ws.cell(er, OV, 5); ws.cell(row, OV).value += 5; ws.cell(row, OV + 1).value = ws.cell(row, OV).value / ws.cell(row, 3).value
if tamper == 'renamedcol': ws.cell(3, T1 + 3, 'PIN DEEP / SHIFT')
if tamper == 'lostcol':   # as plantaa, then the Crack column removed; every typed total stays as it was
    ws.delete_cols(4 + CAST.index('Crack'))
if tamper == 'noverall':   # v30 (Astra): the control blanked, its % 0, the Total row made to agree with the rest
    v = ws.cell(5, OV).value; ws.cell(5, OV).value = None; ws.cell(5, OV + 1).value = 0; ws.cell(row, OV).value -= v; ws.cell(row, OV + 1).value = ws.cell(row, OV).value / ws.cell(row, 3).value
if tamper in ('zeroref', 'zerodiv'):   # v30 (Astra): no production anywhere
    for r in range(4, row):
        if ws.cell(r, 3).value is not None: ws.cell(r, 3).value = 0
        ws.cell(r, OV + 1).value = None
    ws.cell(row, 3).value = 0; ws.cell(row, OV + 1).value = '#REF!' if tamper == 'zeroref' else '#DIV/0!'
if tamper == 'secondsheet': w2 = wb.create_sheet('Sheet2'); w2['A1'] = 'Month'; w2['B1'] = "Sep '26"; w2['A4'] = 'ALPHA FR'; w2['C4'] = 100
wb.save(os.path.join(out, 'DIE_synthetic.xlsx')); print('wrote', out, 'tamper', tamper)
