"""Plant WIP workbooks -> one tidy table for the dashboard (wip_snapshots.csv), with every total in the sheets checked.
Usage: parse_wip.py <HT WIP workbook> <machining WIP workbook> <out dir>

HT WIP: one sheet per count; title "... AS ON dd.mm.yyyy (time)"; a heading row (MODEL in column B; row 3 on the plant's sheets): B model, C before shot blasting, D shot blasting OK,
  E total; customer group in column A (merged); TOTAL: rows close blocks of models, SUB TOTAL: adds the TOTAL rows since the previous
  SUB TOTAL, G.total closes the sheet. Machining WIP: one sheet; row 1 "dd.mm.yyyy M/C WIP" over four columns per date whose row-2
  headings are M/C, R/W, R/O, R/CUT; models down column A until the first TOTAL row; the row directly below it holds each date's
  total of the four columns.
Output rows: date, count_time, side, stage, customer_group, model, qty. Blank cells stay blank (not counted); zeros stay zeros.

v25 (Astra, review of v24): the import is REFUSED (exit 1, nothing written, the last accepted file kept) when
  - a stage heading is missing, duplicated or unfamiliar (sheet and cell named);
  - a side is counted twice on one date (two sheets, or two columns, for the same date);
  - any TOTAL, SUB TOTAL, grand total, row total or machining total disagrees with its detail, or an expected total row is missing,
    or model rows follow the last TOTAL;
  - a quantity is not a whole, non-negative number of wheels.
The output files are written to temporary names and moved into place only after every check has passed."""
import csv, json, os, re, sys, tempfile
import openpyxl
ht_path, mc_path, out = sys.argv[1:4]; os.makedirs(out, exist_ok=True)
rows, checks, problems = [], [], []
def num(v): return v if isinstance(v, (int, float)) and not isinstance(v, bool) else None
def check(what, shown, detail): checks.append({'check': what, 'sheet_total': shown, 'detail_sum': detail, 'ok': shown == detail})
def count(cell, where):
    """A stock quantity: blank -> None; a whole, non-negative number -> int; anything else is a problem (refuses the import)."""
    v = cell.value
    if v is None or (isinstance(v, str) and not v.strip()): return None
    if num(v) is not None and v >= 0 and float(v).is_integer(): return int(v)
    problems.append(f'{where}!{cell.coordinate}: not a whole, non-negative number of wheels ({v!r})'); return None
norm = lambda s: re.sub(r'\s+', ' ', str(s or '')).strip().upper()
seen = {}   # (side, date) -> where it was counted
def once(side, date, where):
    if (side, date) in seen: problems.append(f'{where}: a second count of "{side}" for {date} (first in {seen[(side, date)]}); one count per side and date')
    else: seen[(side, date)] = where

# ---------------- HT WIP ----------------
HT_HEADS = [('C', re.compile(r'^BEFORE SHOT ?BLAST')), ('D', re.compile(r'^SHOT ?BLAST(ING)? OK$')), ('E', re.compile(r'^TOTAL$'))]
wb = openpyxl.load_workbook(ht_path, data_only=True)
for ws in wb:
    title = str(ws['A1'].value or ''); m = re.search(r'(\d{1,2})\.(\d{1,2})\.(\d{4})', title)
    if not m: problems.append(f'{ws.title}!A1: no date in the title'); continue
    date = f'{m.group(3)}-{int(m.group(2)):02d}-{int(m.group(1)):02d}'; t = re.search(r'\(([^)]*)\)', title); when = re.sub(r'\s*TO\s*', '–', t.group(1).strip(), flags=re.I) if t else ''
    hr = next((i for i in range(2, 8) if norm(ws.cell(i, 2).value) == 'MODEL'), None)   # the heading row (row 3 on the plant's sheets)
    if hr is None: problems.append(f'{ws.title}: no heading row with MODEL in column B'); continue
    bad_head = [f'{ws.title}!{col}{hr} ("{ws[col + str(hr)].value}")' for col, rx in HT_HEADS if not rx.search(norm(ws[col + str(hr)].value))]
    if bad_head: problems.append('unfamiliar or missing stage heading: ' + ', '.join(bad_head)); continue
    once('Before machining', date, ws.title)
    span = {}
    for mr in ws.merged_cells.ranges:
        if mr.min_col == 1 and mr.max_col == 1 and ws.cell(mr.min_row, 1).value not in (None, ''):
            for i in range(mr.min_row, mr.max_row + 1): span[i] = str(ws.cell(mr.min_row, 1).value).strip()
    group, open_label, alld, block, since_sub, grand = None, None, [0, 0, 0], [0, 0, 0], [0, 0, 0], False
    block_rows = 0
    for cells in ws.iter_rows(min_row=hr + 1, max_row=ws.max_row, max_col=5):
        i = cells[0].row; a, b = cells[0].value, cells[1].value
        if i in span: group = span[i]
        elif a not in (None, ''): group = open_label = str(a).strip()
        elif open_label is None: group = None
        name = str(b or '').strip(); up = norm(name)
        if open_label is not None and 'TOTAL' in up and i not in span: open_label = None
        if not name or num(b) is not None or up == 'MODEL': continue
        vals = [count(cells[k], ws.title) for k in (2, 3, 4)]
        if up.startswith('G.TOTAL') or up.startswith('GRAND'):
            for k, lab in enumerate(['before shot blasting', 'shot blasting OK', 'total']): check(f'{date} grand total, {lab}', vals[k], alld[k])
            if block_rows: problems.append(f'{ws.title}: {block_rows} model row(s) after the last TOTAL row, before row {i}')
            grand = True; break   # nothing below the grand total is stock (the sheet repeats headings and notes there)
        if up.startswith('SUB TOTAL') or up.startswith('SUBTOTAL'):
            for k, lab in enumerate(['before shot blasting', 'shot blasting OK', 'total']): check(f'{date} {ws.title} row {i} SUB TOTAL, {lab}', vals[k], since_sub[k])
            since_sub = [0, 0, 0]; continue
        if 'TOTAL' in up:
            for k, lab in enumerate(['before shot blasting', 'shot blasting OK', 'total']): check(f'{date} {ws.title} row {i} TOTAL, {lab}', vals[k], block[k])
            since_sub = [since_sub[k] + block[k] for k in range(3)]; block, block_rows = [0, 0, 0], 0; continue
        if None not in vals and vals[2] != vals[0] + vals[1]: check(f'{date} {name}: total = before + OK', vals[2], vals[0] + vals[1])
        for k in range(3): alld[k] += vals[k] or 0; block[k] += vals[k] or 0
        block_rows += 1
        for stage, v in (('Before shot blasting', vals[0]), ('Shot blasting OK', vals[1])):
            rows.append({'date': date, 'count_time': when, 'side': 'Before machining', 'stage': stage, 'customer_group': group or '', 'model': name, 'qty': '' if v is None else v})
    if not grand: problems.append(f'{ws.title}: no grand total (G.total) row')

# ---------------- machining WIP ----------------
MC_CATS = ['M/C', 'R/W', 'R/O', 'R/CUT']
ws = openpyxl.load_workbook(mc_path, data_only=True).worksheets[0]; grid = [list(r) for r in ws.iter_rows()]
heads = [c for c in range(1, len(grid[0])) if re.search(r'(\d{1,2})\.(\d{1,2})\.(\d{4})', str(grid[0][c].value or ''))]
if not heads: problems.append(f'{ws.title}: no dated columns in row 1')
total_row = next((r for r in range(2, len(grid)) if norm(grid[r][0].value).startswith('TOTAL')), None)
if total_row is None: problems.append(f'{ws.title}: no TOTAL row')
for c in heads:
    m = re.search(r'(\d{1,2})\.(\d{1,2})\.(\d{4})', str(grid[0][c].value)); date = f'{m.group(3)}-{int(m.group(2)):02d}-{int(m.group(1)):02d}'
    cats = [norm(grid[1][c + k].value) if c + k < len(grid[1]) else '' for k in range(4)]
    if cats != MC_CATS:
        problems.append(f'{ws.title}!{grid[1][c].coordinate}: stage headings for {date} are {cats}, expected {MC_CATS}'); continue
    once('After machining, before paint', date, f'{ws.title} column {grid[0][c].column_letter}')
    if total_row is None: continue
    tot = [0, 0, 0, 0]
    for r in grid[2:total_row]:   # detail ends at the FIRST TOTAL row; nothing below it is stock
        name = str(r[0].value or '').strip()
        if not name:
            if any(num(r[c + k].value) for k in range(4)): problems.append(f'{ws.title}!{r[c].coordinate}: quantities in a row with no model')
            continue
        for k in range(4):
            v = count(r[c + k], ws.title); tot[k] += v or 0
            rows.append({'date': date, 'count_time': 'opening', 'side': 'After machining, before paint', 'stage': MC_CATS[k], 'customer_group': '', 'model': name, 'qty': '' if v is None else v})
    for k in range(4): check(f'{date} machining TOTAL, {MC_CATS[k]}', count(grid[total_row][c + k], ws.title) or 0, tot[k])
    below = grid[total_row + 1][c] if total_row + 1 < len(grid) else None   # the designated row: each date's four-column total
    shown = count(below, ws.title) if below is not None else None
    if shown is None: problems.append(f'{ws.title}: no total of the four columns for {date} in the row below TOTAL')
    else: check(f'{date} machining total of the four columns', shown, sum(tot))

# ---------------- output: only when everything passed ----------------
bad = [c for c in checks if not c['ok']]
print(f'{len(rows)} rows, {len(checks)} total checks, {len(bad)} disagree, {len(problems)} problems')
for c in bad: print('  DISAGREES:', c)
for p in problems: print('  REFUSED:', p)
if bad or problems:
    print('Nothing written; the last accepted wip_snapshots.csv is kept.'); sys.exit(1)
cols = ['date', 'count_time', 'side', 'stage', 'customer_group', 'model', 'qty']
def write_atomic(name, fill):
    fd, tmp = tempfile.mkstemp(dir=out, prefix='.' + name + '.');
    with os.fdopen(fd, 'w', newline='') as f: fill(f)
    os.replace(tmp, os.path.join(out, name))
write_atomic('wip_snapshots.csv', lambda f: (lambda w: (w.writeheader(), w.writerows(sorted(rows, key=lambda r: (r['date'], r['side'], r['stage'], r['customer_group'], r['model'])))))(csv.DictWriter(f, cols, lineterminator='\n')))
write_atomic('wip_checks.json', lambda f: json.dump(checks, f, indent=1))
