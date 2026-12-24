"""R124: prints a full synthetic month (R124_MONTH_DIR of RegisterR124MonthTests) and reconciles the PDF and the workbook with the report, row by row.
python r124_month.py MONTH_DIR KIT_DIR    (KIT_DIR: a built practice kit, for its page and its other files)"""
import json, re, shutil, subprocess, sys
from collections import Counter
from pathlib import Path
import fitz, openpyxl
from workbook_audit import audit

here, month, kit = Path(__file__).parent, Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve()
work = month / 'page'; shutil.rmtree(work, ignore_errors=True); work.mkdir()
for f in ('demo.json', 'Machine-master-blank.xlsx', 'Worked-shift.xlsx'): shutil.copy(kit / f, work)
for f in ('report.json', 'Management-review.xlsx'): shutil.copy(month / f, work)
subprocess.run([sys.executable, str(here / 'build.py'), str(work)], check=True, stdout=subprocess.DEVNULL)
subprocess.run(['node', str(here / 'print.cjs'), str(work)], check=True, stdout=subprocess.DEVNULL)
report = json.loads((month / 'report.json').read_text()); tables = [x for t in report['tables'] for x in [t, *t['breakdown']]]
bad = []

# every table row is in the workbook once, in order
book = openpyxl.load_workbook(month / 'Management-review.xlsx', data_only=True); sheets = [[tuple(r) for r in s.iter_rows(values_only=True)] for s in book.worksheets]
for t in tables:
    want = [tuple(r) for r in t['rows']]; n = len(t['columns'])
    if want and not any(rows[i][:n] == tuple(t['columns']) and [r[:n] for r in rows[i + 1:i + 1 + len(want)]] == want and (i + 1 + len(want) == len(rows) or rows[i + 1 + len(want)][0] is None or rows[i + 1 + len(want)][:n] != want[-1]) for rows in sheets for i in range(len(rows))): bad.append(f"workbook: {t['name']} differs")
for f in ('Management-review.xlsx', 'Machining-MR.xlsx'): bad += [f'{f}: {x}' for x in audit(month / f)[1]]

# the same rows are on the printed pages: the words of every cell, counted
pdf = fitz.open(work / 'Management-review.pdf'); squeeze = lambda x: re.sub(r'\s+', '', x)
printed = squeeze(''.join(p.get_text() for p in pdf))
detail = next(t for t in tables if t['name'] == 'MR detail')
for t in tables:
    if t['name'] not in ('MR detail', 'Bookings behind production checks', 'Output exceptions', 'Daily movement', 'Rejects outside the analysis rate', 'Rejects on days without a count'): continue
    for value, count in Counter(str(r[0]) + str(r[1]) + str(r[2]) for r in t['rows']).items():
        if printed.count(squeeze(value)) < count: bad.append(f"PDF: {t['name']}: {value} printed {printed.count(squeeze(value))} times, {count} rows")
# R126: the bookings the summary names are printed in full, and the month has some
named = next(t for t in tables if t['name'] == 'Rejects on days without a count')['rows']
if not {'MC', 'PT', 'FI'} <= {r[2] for r in named}: bad.append('No reject on a day without a count: this month no longer tests it')
bad += [f'PDF: booking {r[7]} is not printed' for r in named if r[7] and squeeze(r[7]) not in printed]
rows = Counter(squeeze(''.join('' if v is None else str(v) for v in r)) for r in detail['rows'])
for row, count in rows.items():
    if printed.count(row) != count: bad.append(f'PDF: rejection {row} printed {printed.count(row)} times, {count} rows')
thin, small = [], Counter()
for i, p in enumerate(pdf, 1):
    if abs(p.rect.width - 595) > 2 and abs(p.rect.width - 842) > 2: bad.append(f'PDF page {i}: not A4')
    words = p.get_text('words'); body = [w for w in words if 40 < w[3] < p.rect.height - 45]
    if any(w[0] < 0 or w[2] > p.rect.width + .5 for w in words): bad.append(f'PDF page {i}: text outside the page')
    if len(body) < 25 and i < len(pdf): thin.append(i)
    for b in p.get_text('dict')['blocks']:
        for l in b.get('lines', []):
            for x in l['spans']: small[round(x['size'], 1)] += len(x['text'].strip())
if thin: bad.append(f'PDF: nearly empty pages {thin}')
if min(k for k, v in small.items() if v) < 6: bad.append(f'PDF: text of {min(small)} points')
if re.search(r'NaN|undefined|Infinity|\[object', printed): bad.append('PDF: a broken value')
print(*('FAIL ' + b for b in bad[:40]), f"{len(detail['rows'])} machining rejections and {sum(len(t['rows']) for t in tables)} rows in {len(tables)} tables; {len(pdf)} pages, smallest text {min(small)} pt", sep='\n')
sys.exit(1 if bad else 0)
