"""v22: optional variants for Astra's reproductions: --drop-register-day N (the Rej. Trends row of day N removed, stage sheets kept)
and --blank col:day[,col:day] (a register cell left blank, e.g. gdc_production:5,cram:8; col "all" blanks the whole row).
v23: --clear-stage-day N (that day's rows emptied on every stage sheet) and --cells "Sheet!A1=value;..." (set cells; empty value = blank).
GDC Stage's Rej. Qty is defects + warm-up, as on the plant's sheet.
A synthetic workbook in the layout the page's Upload sheets reader expects (Rej. Trends, the five stage sheets, Detailed Rework
Data), written from the synthetic tables of make_page_fixture.py. Invented numbers only. Usage: make_synthetic_workbook.py <tables dir> <out.xlsx>"""
import csv, os, sys
from datetime import date
from openpyxl import Workbook
src, out = sys.argv[1], sys.argv[2]
opt = dict(zip(sys.argv[3::2], sys.argv[4::2])); drop = int(opt.get('--drop-register-day', 0)); blanks = {tuple(x.split(':')) for x in opt['--blank'].split(',')} if '--blank' in opt else set()
rd = lambda n: list(csv.DictReader(open(os.path.join(src, n + '.csv'))))
daily, stage, mday, dday, rework = rd('daily'), rd('model_stage'), rd('model_daily'), rd('defect_daily'), rd('rework_daily')
serial = lambda iso: (date.fromisoformat(iso) - date(1899, 12, 30)).days
cust = {r['model']: r['customer'] for r in stage}
models = sorted({r['model'] for r in stage})
wb = Workbook(); ws = wb.active; ws.title = 'Rej. Trends'
ws.cell(1, 1, 'Rejection trends (synthetic)')
COL = {'gdc_production': 2, 'cr': 3, 'mshop_production': 7, 'mr': 8, 'cram': 11, 'dispatch': 16, 'warm_up': 18, 'machine_setting': 19}
row = 40
for r in daily:
    if int(r['date'][8:]) == drop: continue
    row += 1; ws.cell(row, 1, serial(r['date']))
    for k, c in COL.items():
        if (k, str(int(r['date'][8:]))) in blanks or (k != 'dispatch' and ('all', str(int(r['date'][8:]))) in blanks): continue   # left blank on purpose
        ws.cell(row, c, int(float(r[k])))
GDC_DEF = sorted({r['defect'] for r in dday if r['stage'] == 'GDC (CR)'})
def stage_sheet(name, label, defects, gdc=False, setting=False):
    s = wb.create_sheet(name); s.cell(2, 1, name + ' (synthetic)')
    hdr = ['Date', 'Customer', 'Model', 'Production' if gdc else 'Received']
    if gdc: hdr += ['Warm-up'] + defects + [''] * (25 - len(defects)) + ['Rej. Qty']
    else: hdr += defects + (['SETTING'] if setting else []) + ['Rej. Qty']
    for j, t in enumerate(hdr): s.cell(3, j + 1, t or None)
    rq = hdr.index('Rej. Qty')
    days = sorted({r['date'] for r in daily})
    for d in days:
        day = int(d[8:]); top = 5 + 39 * (day - 1)
        for k, m in enumerate(models):
            row = top + k; s.cell(row, 1, serial(d)); s.cell(row, 2, cust[m] if k == 0 or cust[m] != cust[models[k - 1]] else None); s.cell(row, 3, m)
            proc = sum(int(r['processed']) for r in mday if r['date'] == d and r['stage'] == label and r['model'] == m)
            if proc: s.cell(row, 4, proc)
            if gdc:
                wu = 0  # warm-up per model per day is not in the tables: put the day's warm-up on the first model with production
                s.cell(row, 5, None)
            tot = 0
            for j, f in enumerate(defects):
                q = sum(int(r['qty']) for r in dday if r['date'] == d and r['stage'] == label and r['model'] == m and r['defect'] == f)
                if q: s.cell(row, (6 if gdc else 5) + j, q); tot += q
            if setting:
                q = sum(int(r['rejected']) for r in mday if r['date'] == d and r['stage'] == 'Machine setting' and r['model'] == m)
                if q: s.cell(row, 5 + len(defects), q)
            if tot: s.cell(row, rq + 1, tot)
    return s
g = stage_sheet('GDC Stage', 'GDC (CR)', GDC_DEF, gdc=True)
# warm-up per model and day (the fixture's own split, so the month table per model matches)
for r in rd('_warm_up_by_model_day'):
    day = int(r['date'][8:]); row_ = 5 + 39 * (day - 1) + models.index(r['model']); g.cell(row_, 5, int(r['warm_up']))
    g.cell(row_, 31, (g.cell(row_, 31).value or 0) + int(r['warm_up']))   # Rej. Qty = defects + warm-up
stage_sheet('Machine shop MR', 'Machining (MR)', sorted({r['defect'] for r in dday if r['stage'] == 'Machining (MR)'}), setting=True)
for name, label in [('Machine shop CRAM', 'CRAM found at machining'), ('PT', 'CRAM found at PT'), ('FI', 'CRAM found at final')]:
    stage_sheet(name, label, sorted({r['defect'] for r in dday if r['stage'] == label}))
# Detailed Rework Data: category row 4, cause row 5, dates from row 6 in column B, month totals in row 37
rw = wb.create_sheet('Detailed Rework Data'); rw.cell(1, 1, 'Rework (synthetic)')
cols = [('Runout', 'Rework Qty'), ('Welding', 'Rework Qty'), ('Casting Rework', 'Other'), ('Casting Rework', 'Shrinkage')]
for j, (c, s) in enumerate(cols): rw.cell(4, 3 + j, c); rw.cell(5, 3 + j, s)
days = sorted({r['date'] for r in daily})
for i, d in enumerate(days):
    rw.cell(6 + i, 2, serial(d))
    for j, (c, s) in enumerate(cols):
        q = sum(int(r['qty']) for r in rework if r['date'] == d and r['category'] == c and r['subtype'] == (c if s == 'Rework Qty' else s))
        if q: rw.cell(6 + i, 3 + j, q)
for j, (c, s) in enumerate(cols):
    rw.cell(37, 3 + j, sum(int(r['qty']) for r in rework if r['category'] == c and r['subtype'] == (c if s == 'Rework Qty' else s)))
crd = int(opt.get('--cr-defects-only', 0))   # v23: that day's register CR = its GDC casting defects only (Astra's "exact on an assumed 0" case)
if crd:
    for row_ in range(41, 41 + len(daily)):
        v = ws.cell(row_, 1).value
        if v is not None and int(str(daily[0]['date'])[8:]) >= 0 and (date(1899, 12, 30).toordinal() + v) == date(2026, 9, crd).toordinal():
            ws.cell(row_, 3, sum(int(r['rejected']) for r in mday if r['date'] == '2026-09-%02d' % crd and r['stage'] == 'GDC (CR)'))
clear = int(opt.get('--clear-stage-day', 0))
if clear:
    for name in ['GDC Stage', 'Machine shop MR', 'Machine shop CRAM', 'PT', 'FI']:
        sh = wb[name]
        for row_ in range(5 + 39 * (clear - 1), 5 + 39 * clear):
            for col in range(1, 61): sh.cell(row_, col).value = None
for spec in [x for x in opt.get('--cells', '').split(';') if x]:
    ref, val = spec.split('=', 1); sheet, cell = ref.rsplit('!', 1)
    wb[sheet][cell] = None if val == '' else (int(val) if val.lstrip('-').isdigit() else val)
wb.save(out); print('wrote', out)
