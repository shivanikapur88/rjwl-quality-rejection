"""Plant WIP workbooks -> one tidy table for the dashboard (wip_snapshots.csv), with an arithmetic check of every total in the sheets.
Usage: parse_wip.py <HT WIP workbook> <machining WIP workbook> <out dir>
HT WIP: one sheet per count; title "... AS ON dd.mm.yyyy (time)"; columns B model, C before shot blasting, D shot blasting OK, E total;
  customer group in column A (merged); TOTAL / SUB TOTAL / G.total rows. Machining WIP: one sheet; row 1 "dd.mm.yyyy M/C WIP" over four
  columns (M/C, R/W, R/O, R/CUT) per date; models down column A, a TOTAL row, and a row of per-date totals under it.
Rows: date, count_time, side, stage, customer_group, model, qty. Blank cells stay blank (not counted); zeros stay zeros.
The script stops (exit 1) when any total in the sheets disagrees with its detail rows."""
import csv, json, os, re, sys
import openpyxl
ht_path, mc_path, out = sys.argv[1:4]; os.makedirs(out, exist_ok=True)
rows, checks = [], []
def num(v): return v if isinstance(v, (int, float)) and not isinstance(v, bool) else None
def check(what, shown, detail): checks.append({'check': what, 'sheet_total': shown, 'detail_sum': detail, 'ok': shown == detail})
wb = openpyxl.load_workbook(ht_path, data_only=True)
for ws in wb:
    title = str(ws['A1'].value or ''); m = re.search(r'(\d{1,2})\.(\d{1,2})\.(\d{4})', title)
    if not m: raise SystemExit(f'{ws.title}: no date in the title')
    date = f'{m.group(3)}-{int(m.group(2)):02d}-{int(m.group(1)):02d}'; t = re.search(r'\(([^)]*)\)', title); when = re.sub(r'\s*TO\s*', '–', t.group(1).strip(), flags=re.I) if t else ''
    # A customer label in column A covers its merged range; an unmerged label covers rows down to its group's TOTAL row. Rows outside
    # any label (samples, mixed castings) keep no customer group rather than inherit the one above.
    span = {}
    for mr in ws.merged_cells.ranges:
        if mr.min_col == 1 and mr.max_col == 1 and ws.cell(mr.min_row, 1).value not in (None, ''):
            for i in range(mr.min_row, mr.max_row + 1): span[i] = str(ws.cell(mr.min_row, 1).value).strip()
    group, open_label, alld = None, None, [0, 0, 0]
    for i, r in enumerate(ws.iter_rows(min_row=3, max_row=ws.max_row, max_col=5, values_only=True), start=3):
        if i in span: group = span[i]
        elif r[0] not in (None, ''): group = open_label = str(r[0]).strip()
        elif open_label is None: group = None
        name = str(r[1] or '').strip()
        if open_label is not None and 'TOTAL' in name.upper() and i not in span: open_label = None   # end of an unmerged group
        if not name or num(r[1]) is not None or name.upper() == 'MODEL': continue
        vals = [num(r[2]), num(r[3]), num(r[4])]; up = name.upper()
        if up.startswith('G.TOTAL') or up.startswith('GRAND'):
            for k, lab in enumerate(['before shot blasting', 'shot blasting OK', 'total']): check(f'{date} grand total, {lab}', vals[k], alld[k])
            break   # nothing below the grand total is stock (the sheet repeats headings and notes there)
        if 'TOTAL' in up: continue   # group and sub-totals overlap (SUB TOTAL spans two groups); the grand total checks every detail row
        if vals[0] is not None and vals[1] is not None and vals[2] is not None and vals[2] != vals[0] + vals[1]: check(f'{date} {name}: total = before + OK', vals[2], vals[0] + vals[1])
        for k in range(3): alld[k] += vals[k] or 0
        for stage, v in (('Before shot blasting', r[2]), ('Shot blasting OK', r[3])):
            rows.append({'date': date, 'count_time': when, 'side': 'Before machining', 'stage': stage, 'customer_group': group or '', 'model': name, 'qty': '' if num(v) is None else int(v)})
ws = openpyxl.load_workbook(mc_path, data_only=True).worksheets[0]; grid = [list(r) for r in ws.iter_rows(values_only=True)]
for c in range(1, len(grid[0])):
    m = re.search(r'(\d{1,2})\.(\d{1,2})\.(\d{4})', str(grid[0][c] or ''))
    if not m: continue
    date = f'{m.group(3)}-{int(m.group(2)):02d}-{int(m.group(1)):02d}'; cats = [str(grid[1][c + k] or '').strip() for k in range(4)]; tot = [0, 0, 0, 0]
    for r in grid[2:]:
        name = str(r[0] or '').strip()
        if name.upper().startswith('TOTAL') and any(c['check'].startswith(f'{date} machining TOTAL') for c in checks): break   # only the first TOTAL row
        if not name: continue
        if name.upper().startswith('TOTAL'):
            for k in range(4): check(f'{date} machining TOTAL, {cats[k]}', num(r[c + k]) or 0, tot[k])
            continue
        for k in range(4):
            v = num(r[c + k]); tot[k] += v or 0
            rows.append({'date': date, 'count_time': 'opening', 'side': 'After machining, before paint', 'stage': cats[k], 'customer_group': '', 'model': name, 'qty': '' if v is None else int(v)})
    under = [r for r in grid if not str(r[0] or '').strip() and num(r[c]) is not None]
    if under: check(f'{date} machining total of the four columns', num(under[-1][c]), sum(tot))
cols = ['date', 'count_time', 'side', 'stage', 'customer_group', 'model', 'qty']
with open(os.path.join(out, 'wip_snapshots.csv'), 'w', newline='') as f:
    w = csv.DictWriter(f, cols, lineterminator='\n'); w.writeheader(); w.writerows(sorted(rows, key=lambda r: (r['date'], r['side'], r['stage'], r['customer_group'], r['model'])))
json.dump(checks, open(os.path.join(out, 'wip_checks.json'), 'w'), indent=1)
bad = [c for c in checks if not c['ok']]
print(f'{len(rows)} rows, {len(checks)} total checks, {len(bad)} disagree'); [print('  DISAGREES:', c) for c in bad]
sys.exit(1 if bad else 0)
