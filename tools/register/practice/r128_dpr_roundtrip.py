"""R128 (WS5): both DPR layouts through LibreOffice. The workbooks come from RegisterR128DprLayoutTests (R128_DPR_DIR). LibreOffice throws the saved
results away and calculates every formula again; then each filled cell is compared with what the register wrote: value, kind and formula, on every
sheet, in both directions. Nothing of the register's own reader is used. altered.xlsx is one export with a wrong formula, calculated again.
python r128_dpr_roundtrip.py DIR        (reads DIR/*.xlsx, writes DIR/recalculated/*.xlsx; the environment variable SOFFICE names the program)"""
import datetime, os, re, shutil, subprocess, sys
from pathlib import Path
import openpyxl

src = Path(sys.argv[1]).resolve(); out = src / 'recalculated'; stale = src / 'stale'
for d in (out, stale): shutil.rmtree(d, ignore_errors=True); d.mkdir()
names = sorted(p.name for p in src.glob('*.xlsx'))
if len(names) != 8: sys.exit(f'{src}: {len(names)} workbooks, 8 expected (4 months in 2 layouts). Nothing was compared.')
wrong = 0
for n in names:
    book = openpyxl.load_workbook(src / n); book.save(stale / n)          # openpyxl keeps the formulas and drops every saved result
    left = openpyxl.load_workbook(stale / n, data_only=True)
    wrong += sum(1 for s in book for r in s.iter_rows() for c in r if isinstance(c.value, str) and c.value.startswith('=') and left[s.title][c.coordinate].value is not None)
if wrong: sys.exit(f'{wrong} saved results were still there before the calculation. Nothing was compared.')
book = openpyxl.load_workbook(src / 'empty-first-day_stage-wise-1.xlsx'); s = book['Rej. Trends']; s['I48'] = '=IF(N(B48)>0,K48/B48,"")'; s['H48'] = 4; s['I46'] = '=0.5'; book.save(stale / 'altered.xlsx')
subprocess.run([os.environ.get('SOFFICE', 'soffice'), '--headless', '--norestore', f'-env:UserInstallation={(out / "profile").as_uri()}', '--convert-to', 'xlsx:Calc MS Excel 2007 XML', '--outdir', str(out),
                *[str(stale / n) for n in [*names, 'altered.xlsx']]], check=True, capture_output=True, timeout=int(os.environ.get('QR_OFFICE_SECONDS','170')))
shutil.rmtree(out / 'profile', ignore_errors=True); shutil.rmtree(stale)

def plain(v): return None if v in (None, '') else v
def same(a, b):
    if isinstance(a, bool) or isinstance(b, bool): return a is b
    if isinstance(a, (int, float)) and isinstance(b, (int, float)): return abs(a - b) <= 1e-9 * max(1, abs(a), abs(b))
    if isinstance(a, (datetime.date, datetime.datetime)): return str(a)[:10] == str(b)[:10]
    return a == b
def formula(v): return re.sub(r'\s', '', v).upper() if isinstance(v, str) and v.startswith('=') else None
bad, cells, formulas = [], 0, 0
for n in names:
    was, now = (openpyxl.load_workbook(d / n, data_only=True) for d in (src, out)); wf, nf = (openpyxl.load_workbook(d / n) for d in (src, out))
    if was.sheetnames != now.sheetnames: bad.append(f'{n}: sheets {now.sheetnames}'); continue
    mine = 0
    for sheet in was.sheetnames:
        a, b, fa, fb = was[sheet], now[sheet], wf[sheet], nf[sheet]
        for r in range(1, max(a.max_row, b.max_row) + 1):
            for c in range(1, max(a.max_column, b.max_column) + 1):
                x, y = plain(a.cell(r, c).value), plain(b.cell(r, c).value); f, g = formula(fa.cell(r, c).value), formula(fb.cell(r, c).value); at = f'{n} {sheet}!{a.cell(r, c).coordinate}'
                if x is None and y is None and f is None and g is None: continue
                mine += 1; formulas += f is not None
                if not same(x, y): bad.append(f'{at}: written {x!r}, calculated {y!r}')
                def equivalent_sum(text):
                    if not isinstance(text, str): return text
                    return re.sub(r'(?i)\bSUM\((\$?[A-Z]+\$?[0-9]+):\1\)', r'SUM(\1)', text)
                if equivalent_sum(f) != equivalent_sum(g): bad.append(f'{at}: formula written {f}, saved {g}')
                if f and '%' in fa.cell(r, c).number_format and '%' not in fb.cell(r, c).number_format: bad.append(f'{at}: the percent format is gone')
    print(f'  {n}: {mine} filled cells'); cells += mine
    # the month with two working days has the fewest; every other one has nine or more
    if mine < (150 if n.startswith('empty-first-day') else 700): bad.append(f'{n}: only {mine} cells were compared')
print(*('FAIL ' + b for b in bad[:40]), f'{cells} filled cells of {len(names)} workbooks, {formulas} of them formulas, calculated again by LibreOffice and compared: {len(bad)} differences', sep='\n')
sys.exit(1 if bad or formulas < 200 else 0)
