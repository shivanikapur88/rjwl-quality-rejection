"""Plant die-wise rejection summary (one month) -> two tidy tables for the dashboard, with every total in the sheet checked.
Usage: parse_die.py <die-wise workbook> <out dir> [--casting-from-columns]

Layout (the plant's "Die Wise Defect Wise Rejection" sheet): row 1 "Month" and the month (e.g. "Nov '26", or a date); rows 2-3 headings:
  A Model Name, B Cavity No. (the die), C Production; then the CASTING block (row 3: Warm-Up first, then casting defects) closed by a
  "Total" column; then the CRAM block (defects found after casting: machining, PT, final; plant, 1 Dec) closed by a second "Total"
  column; then "Overall Rejection" and "Overall Rejection %". One row per model and die; a final "Total" row.
Plant answers (1 Dec): CRAM = every defect after casting; HF and ABVA models are Hero, the rest Bajaj; air leakage is counted by casting date.

Checks (any failure REFUSES the import: exit 1, nothing becomes current):
  - exactly one populated sheet; the month is readable; every heading is present, every defect heading non-empty and unique in its block,
    and Warm-Up is the first casting column;
  - every quantity is a whole number >= 0 (production too); a model and die appear once; every data row has a model and a die;
  - in a row, a stage block is either filled or its defect cells are all blank with a blank or 0 Total (= that stage not reported, as on
    the plant's rows for dies that did not run); a partly blank block refuses;
  - the CRAM Total equals its defect columns; Overall Rejection equals casting Total + CRAM Total (the sheet's own arithmetic);
  - the final Total row equals the sum of every column above it;
  - the casting Total equals the casting columns (warm-up included). On the plant's November sheet it does not (its basis is asked of
    the plant), so this check is refused UNLESS --casting-from-columns is given: then casting rejects are taken from the defect columns,
    and each die's sheet Total is kept in the table (plant_casting_total) and listed in the report. The choice is recorded.
Output: out/runs/.partial-<id>/ (die_rejects.csv, die_defects.csv, then die_checks.json with both tables' SHA-256), renamed to
out/runs/<id>/, then out/CURRENT is replaced in one step; out/LAST_ATTEMPT.json records every attempt.
  die_rejects.csv: month, customer, model, die, production, warm_up, casting_defects, cram, casting_reported, cram_reported,
                   plant_casting_total, plant_overall   (blank production = none recorded; rates are the page's job)
  die_defects.csv: month, model, die, stage (Casting | CRAM), defect, qty   (non-zero quantities only)"""
import csv, datetime, hashlib, io, json, os, re, shutil, sys, tempfile
import openpyxl
from openpyxl.utils import get_column_letter as L
args = [a for a in sys.argv[1:] if not a.startswith('--')]; from_columns = '--casting-from-columns' in sys.argv
src, out = args[:2]; os.makedirs(os.path.join(out, 'runs'), exist_ok=True)
def write_atomic(path, data, mode=0o644):
    fd, tmp = tempfile.mkstemp(dir=os.path.dirname(path), prefix='.' + os.path.basename(path) + '.'); os.write(fd, data); os.close(fd); os.chmod(tmp, mode); os.replace(tmp, path)
now = lambda: datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ')
attempt = {'started': now(), 'status': 'started', 'input': os.path.basename(src), 'casting_from_columns': from_columns}
write_atomic(os.path.join(out, 'LAST_ATTEMPT.json'), json.dumps(attempt, indent=1).encode())
for stale in os.listdir(os.path.join(out, 'runs')):
    if stale.startswith('.partial-'): shutil.rmtree(os.path.join(out, 'runs', stale), ignore_errors=True)
problems, checks, casting_diffs, empty = [], [], [], []
isnum = lambda v: isinstance(v, (int, float)) and not isinstance(v, bool)
filled = lambda v: v is not None and not (isinstance(v, str) and not v.strip())
norm = lambda s: re.sub(r'\s+', ' ', str(s or '')).strip().upper()
def check(what, shown, detail): checks.append({'check': what, 'sheet_total': shown, 'detail_sum': detail, 'ok': shown == detail})
def qty(cell):
    v = cell.value
    if not filled(v): return None
    if isnum(v) and v >= 0 and float(v).is_integer(): return int(v)
    problems.append(f'{cell.coordinate}: not a whole number >= 0 ({v!r})'); return None
wb = openpyxl.load_workbook(src, data_only=True)
sheets = [ws for ws in wb if any(filled(c.value) for r in ws.iter_rows() for c in r)]
if len(sheets) != 1: problems.append(f'{len(sheets)} populated sheets; the die-wise summary has exactly one')
ws = sheets[0] if sheets else wb.active
MON = {m: i for i, m in enumerate(['JAN', 'FEB', 'MAR', 'APR', 'MAY', 'JUN', 'JUL', 'AUG', 'SEP', 'OCT', 'NOV', 'DEC'], 1)}
def month_of(v):
    if isinstance(v, datetime.datetime): v = v.date()
    if isinstance(v, datetime.date): return f'{v.year:04d}-{v.month:02d}'
    m = re.fullmatch(r"([A-Za-z]{3})[A-Za-z]*\.?\s*['’]?\s*(\d{2}|\d{4})", str(v or '').strip())
    if not m or m.group(1).upper() not in MON: return None
    y = int(m.group(2)); y = y + 2000 if y < 100 else y
    return f'{y:04d}-{MON[m.group(1).upper()]:02d}' if 2020 <= y <= datetime.date.today().year + 1 else None
month = month_of(ws['B1'].value) if norm(ws['A1'].value) == 'MONTH' else None
if not month: problems.append(f'{ws.title}!B1: no month next to "Month" in A1 ({ws["B1"].value!r})')
width = ws.max_column
h2 = {c: norm(ws.cell(2, c).value) for c in range(1, width + 1)}; h3 = {c: str(ws.cell(3, c).value or '').strip() for c in range(1, width + 1)}
for c, want in ((1, 'MODEL NAME'), (2, 'CAVITY NO.'), (3, 'PRODUCTION')):
    if h2[c] != want: problems.append(f'{ws.title}!{L(c)}2: heading "{ws.cell(2, c).value}", expected "{want.title()}"')
totals = [c for c in range(4, width + 1) if h2[c] == 'TOTAL']
ov = next((c for c in range(4, width + 1) if h2[c] == 'OVERALL REJECTION'), None)
if len(totals) != 2 or ov is None or ov != totals[1] + 1 or norm(ws.cell(2, ov + 1).value) != 'OVERALL REJECTION %':
    problems.append(f'{ws.title}: headings do not show casting defects, Total, CRAM defects, Total, Overall Rejection, Overall Rejection %'); totals = None
if totals:
    T1, T2 = totals; CAST = list(range(4, T1)); CRAM = list(range(T1 + 1, T2))
    for block, cols in (('casting', CAST), ('CRAM', CRAM)):
        names = [norm(h3[c]) for c in cols]
        for c in cols:
            if not h3[c]: problems.append(f'{ws.title}!{L(c)}3: a {block} column with no defect heading')
        dup = sorted({n for n in names if n and names.count(n) > 1})
        if dup: problems.append(f'{ws.title}: {block} defect headings repeated: {dup}')
    if norm(h3[4]) != 'WARM-UP': problems.append(f'{ws.title}!D3: the first casting column is "{h3[4]}", expected Warm-Up')
    rows_r, rows_d, seen, colsum = [], [], {}, {}
    last = next((r for r in range(4, ws.max_row + 1) if norm(ws.cell(r, 1).value) == 'TOTAL'), None)
    if last is None: problems.append(f'{ws.title}: no final "Total" row')
    for r in range(4, (last or ws.max_row + 1)):
        model, die = str(ws.cell(r, 1).value or '').strip(), str(ws.cell(r, 2).value or '').strip()
        vals = {c: qty(ws.cell(r, c)) for c in range(3, ov + 1)}
        if not model and not die and all(v is None for v in vals.values()): continue
        if not model or not die: problems.append(f'{ws.title}!A{r}: a row without a model or die'); continue
        if (model, die) in seen: problems.append(f'{ws.title}!A{r}: {model} {die} appears twice (first at row {seen[(model, die)]})')
        seen.setdefault((model, die), r)
        for c, v in vals.items():
            if v is not None: colsum[c] = colsum.get(c, 0) + v
        rep = {}
        for block, cols, tot in (('casting', CAST, T1), ('CRAM', CRAM, T2)):
            cells = [vals[c] for c in cols] + [vals[tot]]
            if all(v is None for v in [vals[c] for c in cols]) and not vals[tot]: rep[block] = False; continue   # defect cells blank, Total blank or 0: not reported
            if any(v is None for v in cells): problems.append(f'{ws.title}!{L(cols[0])}{r}: the {block} cells of {model} {die} are partly blank'); rep[block] = True; continue
            rep[block] = True
        prod = vals[3]
        if not rep['casting'] and not rep['CRAM'] and not prod: empty.append(f'{model} {die}'); continue
        castsum = sum(vals[c] or 0 for c in CAST); cramsum = sum(vals[c] or 0 for c in CRAM)
        if rep['CRAM']: check(f'{model} {die}: CRAM Total = its defect columns', vals[T2], cramsum)
        if vals[ov] is not None: check(f'{model} {die}: Overall Rejection = casting Total + CRAM Total', vals[ov], (vals[T1] or 0) + (vals[T2] or 0))
        if rep['casting'] and vals[T1] != castsum:
            casting_diffs.append({'model': model, 'die': die, 'sheet_total': vals[T1], 'columns': castsum, 'columns_without_warm_up': castsum - (vals[4] or 0)})
        cust = 'Hero' if re.match(r'(HF|ABVA)\b', model, re.I) else 'Bajaj'   # plant, 1 Dec
        rows_r.append({'month': month, 'customer': cust, 'model': model, 'die': die, 'production': '' if prod is None else prod,
                       'warm_up': (vals[4] or 0) if rep['casting'] else '', 'casting_defects': castsum - (vals[4] or 0) if rep['casting'] else '',
                       'cram': cramsum if rep['CRAM'] else '', 'casting_reported': int(rep['casting']), 'cram_reported': int(rep['CRAM']),
                       'plant_casting_total': '' if vals[T1] is None else vals[T1], 'plant_overall': '' if vals[ov] is None else vals[ov]})
        for stage, cols in (('Casting', CAST[1:]), ('CRAM', CRAM)):
            for c in cols:
                if vals[c]: rows_d.append({'month': month, 'model': model, 'die': die, 'stage': stage, 'defect': h3[c], 'qty': vals[c]})
    if last is not None:
        for c in range(3, ov + 1):
            shown = qty(ws.cell(last, c))
            if shown is None and not colsum.get(c): continue
            check(f'Total row, {L(c)} ({h3[c] or ws.cell(2, c).value})', shown, colsum.get(c, 0))
        for r in range(last + 1, ws.max_row + 1):
            for c in range(1, width + 1):
                if isnum(ws.cell(r, c).value): problems.append(f'{ws.title}!{L(c)}{r}: a figure below the Total row; it would not be read')
    for r in range(1, ws.max_row + 1):
        for c in range(ov + 2, width + 1):
            if filled(ws.cell(r, c).value): problems.append(f'{ws.title}!{L(c)}{r}: a filled cell right of Overall Rejection %; it would not be read')
    if casting_diffs and not from_columns:
        problems.append(f'the casting Total differs from its defect columns on {len(casting_diffs)} of {len(rows_r)} dies (first: {casting_diffs[0]}); '
                        'pass --casting-from-columns to take casting rejects from the columns and keep the sheet Total alongside')
bad = [c for c in checks if not c['ok']]
print(f'{len(rows_r) if totals else 0} dies, {len(checks)} checks, {len(bad)} disagree, {len(problems)} problems; casting Total differs on {len(casting_diffs)} dies; {len(empty)} listed dies with no entries')
for c in bad[:30]: print('  DISAGREES:', c)
for p in problems[:30]: print('  REFUSED:', p)
if bad or problems:
    attempt.update(status='refused', ended=now(), disagree=len(bad), problems=problems[:50]); write_atomic(os.path.join(out, 'LAST_ATTEMPT.json'), json.dumps(attempt, indent=1).encode())
    print('Nothing became current; the last accepted import stays current.'); sys.exit(1)
def csv_bytes(rows, cols):
    b = io.StringIO(); w = csv.DictWriter(b, cols, lineterminator='\n'); w.writeheader(); w.writerows(rows); return b.getvalue().encode('utf-8')
R = csv_bytes(rows_r, ['month', 'customer', 'model', 'die', 'production', 'warm_up', 'casting_defects', 'cram', 'casting_reported', 'cram_reported', 'plant_casting_total', 'plant_overall'])
D = csv_bytes(rows_d, ['month', 'model', 'die', 'stage', 'defect', 'qty'])
hr, hd = hashlib.sha256(R).hexdigest(), hashlib.sha256(D).hexdigest()
run = datetime.datetime.now(datetime.timezone.utc).strftime('%Y%m%dT%H%M%S%fZ') + '-' + hr[:12]
part = os.path.join(out, 'runs', '.partial-' + run); os.makedirs(part)
open(os.path.join(part, 'die_rejects.csv'), 'wb').write(R); open(os.path.join(part, 'die_defects.csv'), 'wb').write(D)
if os.environ.get('DIE_FAIL_AFTER_CSV') == '1': raise SystemExit('simulated failure after writing the tables (test only)')
json.dump({'run': run, 'month': month, 'die_rejects_sha256': hr, 'die_defects_sha256': hd, 'dies': len(rows_r), 'casting_from_columns': from_columns,
           'casting_total_differs': casting_diffs, 'listed_dies_without_entries': empty, 'checks': checks}, open(os.path.join(part, 'die_checks.json'), 'w'), indent=1)
os.rename(part, os.path.join(out, 'runs', run)); write_atomic(os.path.join(out, 'CURRENT'), (run + '\n').encode())
attempt.update(status='accepted', ended=now(), run=run); write_atomic(os.path.join(out, 'LAST_ATTEMPT.json'), json.dumps(attempt, indent=1).encode())
print(f'current import: {run} ({len(rows_r)} dies, {len(rows_d)} defect rows)')
