"""v39: edits to a SYNTHETIC workbook written by make_synthetic_workbook.py, for Astra's v38 reproductions. Invented numbers only.
Usage: patch_workbook.py <in.xlsx> <out.xlsx> [options]
  --cells "Sheet!A1=v;..."          set cells (empty value = blank), applied first
  --swap-register-days a,b          swap the whole Rej. Trends rows of day a and day b (every column)
  --fix-rework-totals               set each Detailed Rework Data month total (row 37, columns C..F) to the sum of its daily rows 6-36
  --formula-zero-days a-b[,c]       on those days' Rej. Trends rows, every counted cell becomes a FORMULA whose saved value is 0
                                    (as a pre-filled register row); the stage sheets and rework rows of those days are emptied
"""
import re, sys, zipfile, shutil, os, tempfile
from datetime import date
from openpyxl import load_workbook

src, out = sys.argv[1], sys.argv[2]
opt = {}
a = sys.argv[3:]
i = 0
while i < len(a):
    if a[i] == '--fix-rework-totals': opt[a[i]] = True; i += 1
    else: opt[a[i]] = a[i + 1]; i += 2
wb = load_workbook(src)
serial = lambda d: (d - date(1899, 12, 30)).days
COUNTED = [2, 3, 7, 8, 11, 18, 19]   # B C G H K R S: GDC production, CR, machining, MR, CRAM, warm-up, setting

def reg_row(day):
    ws = wb['Rej. Trends']
    for r in range(41, 600):
        v = ws.cell(r, 1).value
        if isinstance(v, (int, float)) and int(v) == serial(date(2026, 9, day)): return r
    raise SystemExit(f'no register row for day {day}')

for spec in [x for x in opt.get('--cells', '').split(';') if x]:
    ref, val = spec.split('=', 1); sheet, cell = ref.rsplit('!', 1)
    wb[sheet][cell] = None if val == '' else (int(val) if val.lstrip('-').isdigit() else val)

if '--swap-register-days' in opt:
    d1, d2 = map(int, opt['--swap-register-days'].split(','))
    ws = wb['Rej. Trends']; r1, r2 = reg_row(d1), reg_row(d2)
    for c in range(1, 21):
        v1, v2 = ws.cell(r1, c).value, ws.cell(r2, c).value
        ws.cell(r1, c).value, ws.cell(r2, c).value = v2, v1

fz_days = []
if '--formula-zero-days' in opt:
    for part in opt['--formula-zero-days'].split(','):
        x, _, y = part.partition('-'); fz_days += list(range(int(x), int(y or x) + 1))
    ws = wb['Rej. Trends']
    for d in fz_days:
        r = reg_row(d)
        for c in COUNTED: ws.cell(r, c).value = '=0*1'   # a formula; its saved value (0) is written below
        for name in ['GDC Stage', 'Machine shop MR', 'Machine shop CRAM', 'PT', 'FI']:
            sh = wb[name]
            for row_ in range(5 + 39 * (d - 1), 5 + 39 * d):
                for col in range(4, 61): sh.cell(row_, col).value = None   # quantities only; date, customer and model stay
        rw = wb['Detailed Rework Data']
        for row_ in range(6, 37):
            v = rw.cell(row_, 2).value
            if isinstance(v, (int, float)) and int(v) == serial(date(2026, 9, d)):
                for col in range(3, 7): rw.cell(row_, col).value = None

if opt.get('--fix-rework-totals') or fz_days:
    rw = wb['Detailed Rework Data']
    for col in range(3, 7):
        rw.cell(37, col).value = sum(int(rw.cell(r, col).value or 0) for r in range(6, 37))

tmp = out + '.tmp.xlsx'; wb.save(tmp)
# openpyxl writes a formula without a saved value; the page's reader (rightly) refuses those, so the value 0 is written in
if fz_days:
    zin = zipfile.ZipFile(tmp); names = zin.namelist()
    wbx = zin.read('xl/workbook.xml').decode(); rels = zin.read('xl/_rels/workbook.xml.rels').decode()
    rid = re.search(r'<sheet[^>]*name="Rej\. Trends"[^>]*r:id="([^"]+)"', wbx).group(1)
    target = re.search(r'<Relationship[^>]*Id="%s"[^>]*Target="([^"]+)"' % rid, rels) or re.search(r'<Relationship[^>]*Target="([^"]+)"[^>]*Id="%s"' % rid, rels)
    path = target.group(1); path = path.lstrip('/') if path.startswith('/') else 'xl/' + path
    xml = zin.read(path).decode()
    xml2, n = re.subn(r'(<c [^>]*>)<f>0\*1</f>(<v>\s*</v>|<v/>)?</c>', r'\1<f>0*1</f><v>0</v></c>', xml)
    assert n == len(fz_days) * len(COUNTED), (n, len(fz_days))
    zout = zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED)
    for nm in names: zout.writestr(nm, xml2 if nm == path else zin.read(nm))
    zout.close(); zin.close(); os.remove(tmp)
else:
    shutil.move(tmp, out)
print('wrote', out)
