# Parses the plant's air-leakage tracker (Die Vs Mfg. date matrix) into three tables and checks Consolidate against the day sheets.
import sys, json, csv, datetime, collections, re, openpyxl
src, outdir = sys.argv[1], sys.argv[2]
wb = openpyxl.load_workbook(src, data_only=True)
MODELS = {'SPL LT. WT. FR': ('SPL FR LW', 'SF LW', 'SFLW'), 'SPL LT. WT. RR': ('SPL RR LW', 'SR LW', 'SRLW')}
def dates_of(row):
    # header row: 27..31 (October) then 1..31 (November), then 'Total'
    out = []; month = 10
    for v in row[1:]:
        if v == 'Total' or v is None: break
        if out and int(v) < out[-1][1] and month == 10: month = 11
        out.append((month, int(v)))
    return [datetime.date(2026, m, d) if not (m == 11 and d == 31) else None for m, d in out]
block_problems = []
def blocks(ws):
    rows = list(ws.iter_rows(values_only=True)); i = 0; res = {}
    while i < len(rows):
        r = rows[i]
        if r and isinstance(r[0], str) and r[0].strip() in MODELS:
            title = r[0].strip(); hdr = rows[i + 2]; ds = dates_of(hdr); ncol = len(ds)
            dies = {}; j = i + 3
            # Only rows labelled with a die ("S1".."S14", optionally "SF LW|S1") are dies. Sheet 12's RR total row is labelled 0, not
            # "Total": it ends the block like the label "Total" (Astra seventeenth recheck: it was read as a die named "0").
            while j < len(rows) and rows[j] and re.fullmatch(r'S\d+', str(rows[j][0]).split('|')[-1].strip() if rows[j][0] is not None else ''):
                name = str(rows[j][0]).split('|')[-1].strip(); vals = rows[j][1:1 + ncol]
                extra = rows[j][1 + ncol:1 + ncol + 3]
                dies[name] = ([int(v or 0) for v in vals], extra); j += 1
            # The block's total row should equal its column sums. The parser does not use it; a difference is the sheet's own arithmetic
            # and is reported to the plant as a warning.
            if j < len(rows) and rows[j] and rows[j][0] is not None:
                for k in range(ncol):
                    tv = rows[j][1 + k]
                    if isinstance(tv, (int, float)) and int(tv) != sum(v[0][k] for v in dies.values()):
                        block_problems.append(f'{ws.title}: {title} total row {j + 1}, column {k + 2}: {int(tv)} != sum of dies {sum(v[0][k] for v in dies.values())}')
            prod = rows[j + 1][1:1 + ncol] if j + 1 < len(rows) else None
            res[title] = (ds, dies, rows[j][1:1 + ncol + 1] if j < len(rows) else None, prod); i = j
        i += 1
    return res
cons = blocks(wb['Consolidate'])
# day sheets: test date = sheet number (November)
lag = []; day_sum = collections.defaultdict(lambda: collections.defaultdict(int)); tested_days = set(); sheets_present = set()
day_cells = collections.Counter()   # Astra seventeenth recheck: (model, die, casting date) -> failures in the daily test sheets
for ws in wb.worksheets:
    if not re.fullmatch(r'\d+', ws.title): continue
    t = int(ws.title)
    if t > 30: continue
    sheets_present.add(t)
    for title, (ds, dies, tot, _) in blocks(ws).items():
        for die, (vals, _) in dies.items():
            for k, q in enumerate(vals):
                if q and ds[k]:
                    lag.append((MODELS[title][0], datetime.date(2026, 11, t), ds[k], die, q)); day_sum[(title, die)][k] += q; tested_days.add(t)
                    day_cells[(MODELS[title][0], die, ds[k])] += q
problems = []
die_rows = []; mfg_rows = []
# machine per die per date: the FIRST block of sheet 1 only ("Date Vs GDC Machine No. Matrix"), up to the cell-number block.
ms = wb.worksheets[0]; mrows = list(ms.iter_rows(values_only=True)); mach = collections.defaultdict(collections.Counter); machine_on = {}
for r in mrows[2:]:
    if r and isinstance(r[0], str) and r[0].strip() == 'Model': break      # the next block (cell numbers) starts here
    if not r or not isinstance(r[0], str): continue
    key = r[0].strip()
    for prefix_title, (name, cons_prefix, short) in MODELS.items():
        if key.startswith(short + ' '):
            die = key.split()[-1]
            for k, v in enumerate(r[1:31]):        # columns are 1..30 November
                if isinstance(v, (int, float)) and v:
                    mach[(name, die)][int(v)] += 1; machine_on[(name, die, datetime.date(2026, 11, k + 1))] = int(v)
# Astra seventeenth recheck: reconcile EVERY (model, die, casting date) cell, over the union of keys of both sources. Equal die totals
# can hide failures moved between casting dates, which would attribute them to the wrong machine.
cons_cells = collections.Counter()
for title, (ds, dies, tot, prod) in cons.items():
    for die, (vals, extra) in dies.items():
        for k, q in enumerate(vals):
            if q and ds[k]: cons_cells[(MODELS[title][0], die, ds[k])] += q
cell_problems = [f'{m} {die} cast {d.isoformat()}: Consolidate {cons_cells.get((m, die, d), 0)} != daily sheets {day_cells.get((m, die, d), 0)}'
                 for (m, die, d) in sorted(set(cons_cells) | set(day_cells)) if cons_cells.get((m, die, d), 0) != day_cells.get((m, die, d), 0)]
problems.extend(cell_problems)
for title, (ds, dies, tot, prod) in cons.items():
    model = MODELS[title][0]
    for die, (vals, extra) in dies.items():
        s = sum(vals); total, cast, rate = extra
        if total is not None and int(total) != s: problems.append(f'{model} {die}: Consolidate row total {total} != sum {s}')
        dsum = sum(day_sum[(title, die)].values())
        if dsum != s: problems.append(f'{model} {die}: Consolidate {s} != day sheets {dsum}')
        top = mach[(model, die)].most_common(2)
        die_rows.append({'model': model, 'die': die, 'rejects': s, 'rejects_nov_cast': sum(v for v, d in zip(vals, ds) if d and d.month == 11),
                         'cast': int(cast or 0), 'machine': top[0][0] if top else '', 'machines': ' '.join(str(m) for m, _ in mach[(model, die)].most_common())})
    for k, d in enumerate(ds):
        if d is None: continue
        rej = sum(v[0][k] for v in dies.values()); p = prod[k] if prod and k < len(prod) else None
        mfg_rows.append({'model': model, 'mfg_date': d.isoformat(), 'rejects': rej, 'cast': int(p) if isinstance(p, (int, float)) else ''})
def write(name, rows, cols):
    with open(f'{outdir}/{name}.csv', 'w', newline='') as f:
        w = csv.DictWriter(f, cols, lineterminator='\n'); w.writeheader(); w.writerows(rows)
# Leak rejects attributed to the GDC machine the die ran on, on the wheel's casting date (November casting only).
by_machine = collections.Counter(); unattributed = collections.Counter()
for title, (ds, dies, tot, prod) in cons.items():
    model = MODELS[title][0]
    for die, (vals, extra) in dies.items():
        for k, q in enumerate(vals):
            d = ds[k]
            if not q or d is None or d.month != 11: continue
            m = machine_on.get((model, die, d))
            if m is None: unattributed[model] += q
            else: by_machine[(model, m)] += q
# The machine attribution is written only when every casting-date cell reconciles; otherwise it would rank machines on misplaced failures.
machine_rows = [] if cell_problems else [{'model': mo, 'machine': m, 'rejects': q} for (mo, m), q in sorted(by_machine.items())] + \
    [{'model': mo, 'machine': 'not attributed', 'rejects': q} for mo, q in sorted(unattributed.items())]
write('leak_machine', machine_rows, ['model', 'machine', 'rejects'])
write('leak_die', die_rows, ['model', 'die', 'rejects', 'rejects_nov_cast', 'cast', 'machine', 'machines'])
write('leak_mfg', mfg_rows, ['model', 'mfg_date', 'rejects', 'cast'])
lagagg = collections.Counter()
for m, t, d, die, q in lag: lagagg[(m, t.isoformat(), d.isoformat(), die)] += q
write('leak_tests', [{'model': m, 'test_date': t, 'mfg_date': d, 'die': die, 'qty': q} for (m, t, d, die), q in sorted(lagagg.items())], ['model', 'test_date', 'mfg_date', 'die', 'qty'])
print(json.dumps({'problems': problems, 'sheet_total_warnings': block_problems, 'cells_compared': len(set(cons_cells) | set(day_cells)), 'machine_attribution_written': not cell_problems,
  'daily_sheets_present': sorted(sheets_present), 'daily_sheets_with_failures': sorted(tested_days),
  'note': 'Sheets with failures are not the days tested: a day tested with no failure looks like a day not tested. Test coverage must come from the plant.', 'dies': len(die_rows), 'mfg_rows': len(mfg_rows), 'test_rows': len(lagagg),
  'totals': {m: sum(r['rejects'] for r in die_rows if r['model'] == m) for m in ('SPL FR LW', 'SPL RR LW')},
  'nov_cast': {m: sum(r['rejects_nov_cast'] for r in die_rows if r['model'] == m) for m in ('SPL FR LW', 'SPL RR LW')},
  'cast_die_sum': {m: sum(r['cast'] for r in die_rows if r['model'] == m) for m in ('SPL FR LW', 'SPL RR LW')},
  'cast_date_sum': {m: sum(r['cast'] or 0 for r in mfg_rows if r['model'] == m) for m in ('SPL FR LW', 'SPL RR LW')},
  'no_machine': [r['die'] + ' ' + r['model'] for r in die_rows if not r['machine']], 'unattributed_nov_cast': dict(unattributed),
  'attributed': {mo: sum(q for (m2, _), q in by_machine.items() if m2 == mo) for mo in ('SPL FR LW', 'SPL RR LW')}}, indent=1))
