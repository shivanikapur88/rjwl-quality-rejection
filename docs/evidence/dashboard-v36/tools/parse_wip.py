"""Plant WIP workbooks -> one tidy table for the dashboard (wip_snapshots.csv), with every total in the sheets checked.
Usage: parse_wip.py <HT WIP workbook> <machining WIP workbook> <out dir> [--allow-older]

HT WIP: one sheet per count; title "... AS ON dd.mm.yyyy (time)"; a heading row (MODEL in column B; row 3 on the plant's sheets) with
  BEFORE SHOT BLASTING / SHOT BLASTING OK / TOTAL in C/D/E; customer group in column A (merged); TOTAL: rows close blocks of models,
  SUB TOTAL: adds the TOTAL rows since the previous SUB TOTAL, G.total closes the sheet. The plant's sheets carry one row of figures
  directly below G.total; it is not read, and its cells are listed in the check report ("unread_cells").
Machining WIP: ONE populated sheet; each date block is four columns: row 1 holds the date (an Excel date, or text "dd.mm.yyyy ...")
  over the first column, row 2 holds M/C, R/W, R/O, R/CUT; models run down column A until the first TOTAL row; the row directly below
  TOTAL holds each date's total of the four columns.
Output rows: date, count_time, side, stage, customer_group, model, qty. Blank cells stay blank; zeros stay zeros.

The import is REFUSED (exit 1; nothing becomes current; the last accepted import stays current) when
  - v25: a stage heading is missing, duplicated or unfamiliar; a side is counted twice on a date; a TOTAL, SUB TOTAL, grand total,
    row total or machining total disagrees with its detail or is missing; model rows follow the last TOTAL; a quantity is not a whole,
    non-negative number of wheels;
  - v26 (Astra, review of v25): a date is not a real calendar date; a populated machining column is not inside a dated four-stage block;
    a second machining sheet holds anything; an HT heading is not exactly one of the accepted spellings; an HT sheet has no SUB TOTAL
    row, or a different number of them from the other sheets; a total cell is blank;
  - v26 (Fable check): a stated HT row total differs from its parts when a part is blank (wheels in no stage), or a TOTAL, SUB TOTAL or
    grand-total row's total differs from its own two stage cells; a model appears twice in one count; quantities sit in a row with no
    model, in a column right of TOTAL, more than one row below G.total, or below the machining totals; a date has extra digits
    ("111.09.2026") or a year outside 2020 to next year; the import's latest date is earlier than the current import's (pass --allow-older).
  Empty sheets (no cell filled) are skipped and named in the report.
Output (v26): each accepted import is built in out/runs/.partial-<run id>/ (wip_snapshots.csv, then wip_checks.json, which records the
CSV's SHA-256), renamed to out/runs/<run id>/ once both are written, and only then out/CURRENT (the run id, mode 0644) is replaced in
one step. out/LAST_ATTEMPT.json says when the latest attempt started and how it ended (accepted, refused, or still "started" if it
failed), so a reader can tell that a newer import was tried. Readers use read_wip_current.py, which follows CURRENT and checks the hash.
v28/v29: imports into one output folder are serialized by an OS lock (flock on out/.import.lock) held for the whole run."""
import csv, datetime, hashlib, io, json, os, re, shutil, sys, tempfile
import openpyxl
args = [a for a in sys.argv[1:] if not a.startswith('--')]; allow_older = '--allow-older' in sys.argv
ht_path, mc_path, out = args[:3]; os.makedirs(os.path.join(out, 'runs'), exist_ok=True)
import fcntl, time
# v29 (Astra, review of v28): an operating-system lock held on one open file for the whole run (no window between creating and claiming
# it; a crashed import releases it). The file's content is informative only.
lock_fd = os.open(os.path.join(out, '.import.lock'), os.O_CREAT | os.O_RDWR, 0o644)
try: fcntl.flock(lock_fd, fcntl.LOCK_EX | fcntl.LOCK_NB)
except BlockingIOError: print(f'REFUSED: another import into {out} is running; nothing was changed'); sys.exit(1)
os.ftruncate(lock_fd, 0); os.write(lock_fd, str(os.getpid()).encode())
if os.environ.get('IMPORT_PAUSE_AFTER_LOCK'):   # test only: hold the lock until the named file is removed
    flag = os.environ['IMPORT_PAUSE_AFTER_LOCK']; open(flag + '.ready', 'w').close(); t0 = time.time()
    while os.path.exists(flag) and time.time() - t0 < 120: time.sleep(0.05)
def write_atomic(path, data, mode=0o644):
    fd, tmp = tempfile.mkstemp(dir=os.path.dirname(path), prefix='.' + os.path.basename(path) + '.'); os.write(fd, data); os.close(fd); os.chmod(tmp, mode); os.replace(tmp, path)
now = lambda: datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ')
attempt = {'started': now(), 'status': 'started', 'inputs': [os.path.basename(ht_path), os.path.basename(mc_path)]}
write_atomic(os.path.join(out, 'LAST_ATTEMPT.json'), json.dumps(attempt, indent=1).encode())
for stale in os.listdir(os.path.join(out, 'runs')):   # an earlier import that failed part-way left only its own .partial- folder
    if stale.startswith('.partial-'): shutil.rmtree(os.path.join(out, 'runs', stale), ignore_errors=True)
rows, checks, problems, unread, empty = [], [], [], [], []
def num(v): return v if isinstance(v, (int, float)) and not isinstance(v, bool) else None
isnum = lambda v: num(v) is not None
filled = lambda v: v is not None and not (isinstance(v, str) and not v.strip())
def check(what, shown, detail): checks.append({'check': what, 'sheet_total': shown, 'detail_sum': detail, 'ok': shown == detail})
def count(cell, where):
    """A stock quantity: blank -> None; a whole, non-negative number -> int; anything else is a problem (refuses the import)."""
    v = cell.value
    if not filled(v): return None
    if isnum(v) and v >= 0 and float(v).is_integer(): return int(v)
    problems.append(f'{where}!{cell.coordinate}: not a whole, non-negative number of wheels ({v!r})'); return None
def total(cell, where):
    """A total cell must hold a value (v26): a blank total is not evidence of 0."""
    v = count(cell, where)
    if v is None and not filled(cell.value): problems.append(f'{where}!{cell.coordinate}: total cell is blank')
    return v
def a_date(v):
    """A real calendar date from an Excel date cell or from text holding dd.mm.yyyy (no extra digits either side, year 2020 to next year);
    None when there is none; 'invalid' when it is not a real date."""
    if isinstance(v, datetime.datetime): v = v.date()
    if isinstance(v, datetime.date): return v if 2020 <= v.year <= YMAX else 'invalid'
    m = re.search(r'(?<!\d)(\d{1,2})\.(\d{1,2})\.(\d{4})(?!\d)', str(v or ''))
    if not m:
        return 'invalid' if re.search(r'\d+\.\d+\.\d+', str(v or '')) else None
    try: d = datetime.date(int(m.group(3)), int(m.group(2)), int(m.group(1)))
    except ValueError: return 'invalid'
    return d if 2020 <= d.year <= YMAX else 'invalid'
YMAX = datetime.date.today().year + 1   # a count is never dated beyond next year
norm = lambda s: re.sub(r'\s+', ' ', str(s or '')).strip().upper()
seen = {}
def once(side, date, where):
    if (side, date) in seen: problems.append(f'{where}: a second count of "{side}" for {date} (first in {seen[(side, date)]}); one count per side and date')
    else: seen[(side, date)] = where
is_empty = lambda ws: not any(filled(c.value) for row in ws.iter_rows() for c in row)

# ---------------- HT WIP ----------------
HT_HEADS = [('C', {'BEFORE SHOT BLASTING', 'BEFORE SHOTBLASTING'}), ('D', {'SHOT BLASTING OK', 'SHOTBLASTING OK'}), ('E', {'TOTAL'})]   # complete headings only
LABS = ['before shot blasting', 'shot blasting OK', 'total']
subs = {}
wb = openpyxl.load_workbook(ht_path, data_only=True)
for ws in wb:
    if is_empty(ws): empty.append(f'HT {ws.title}'); continue
    title = str(ws['A1'].value or ''); d = a_date(title)
    if d is None: problems.append(f'{ws.title}!A1: no date in the title'); continue
    if d == 'invalid': problems.append(f'{ws.title}!A1: the date in the title is not a real calendar date ({title.strip()[:60]!r})'); continue
    date = d.isoformat(); t = re.search(r'\(([^)]*)\)', title); when = re.sub(r'\s*TO\s*', '–', t.group(1).strip(), flags=re.I) if t else ''
    hr = next((i for i in range(2, 8) if norm(ws.cell(i, 2).value) == 'MODEL'), None)
    if hr is None: problems.append(f'{ws.title}: no heading row with MODEL in column B'); continue
    bad_head = [f'{ws.title}!{col}{hr} ("{ws[col + str(hr)].value}")' for col, ok in HT_HEADS if norm(ws[col + str(hr)].value) not in ok]
    if bad_head: problems.append('unfamiliar or missing stage heading: ' + ', '.join(bad_head)); continue
    once('Before machining', date, ws.title)
    span = {}
    for mr in ws.merged_cells.ranges:
        if mr.min_col == 1 and mr.max_col == 1 and ws.cell(mr.min_row, 1).value not in (None, ''):
            for i in range(mr.min_row, mr.max_row + 1): span[i] = str(ws.cell(mr.min_row, 1).value).strip()
    group, open_label, alld, block, since_sub, grand, block_rows, nsub, names = None, None, [0, 0, 0], [0, 0, 0], [0, 0, 0], None, 0, 0, {}
    for cells in ws.iter_rows(min_row=hr + 1, max_row=ws.max_row, max_col=max(5, ws.max_column)):
        i = cells[0].row; a, b = cells[0].value, cells[1].value
        if grand is not None:   # below G.total: the plant's one row of figures is listed, anything further down refuses
            for c in cells:
                if isnum(c.value):
                    if i == grand + 1: unread.append(f'{ws.title}!{c.coordinate}')
                    else: problems.append(f'{ws.title}!{c.coordinate}: a figure more than one row below G.total (row {grand}); it would not be read')
            continue
        for c in cells[5:]:   # v26 (Fable): nothing is read right of TOTAL, so nothing may sit there
            if filled(c.value): problems.append(f'{ws.title}!{c.coordinate}: a filled cell right of the TOTAL column; it would not be read')
        if i in span: group = span[i]
        elif filled(a): group = open_label = str(a).strip()
        elif open_label is None: group = None
        name = '' if isnum(b) else str(b or '').strip(); up = norm(name)
        if open_label is not None and 'TOTAL' in up and i not in span: open_label = None
        if not name or up == 'MODEL':
            if isnum(b) or any(isnum(cells[k].value) for k in (2, 3, 4)): problems.append(f'{ws.title}!B{i}: quantities in a row with no model name')
            continue
        if up.startswith('G.TOTAL') or up.startswith('GRAND') or up.startswith('SUB TOTAL') or up.startswith('SUBTOTAL') or 'TOTAL' in up:
            vals = [total(cells[k], ws.title) for k in (2, 3, 4)]
            kind = 'grand total' if (up.startswith('G.TOTAL') or up.startswith('GRAND')) else 'SUB TOTAL' if (up.startswith('SUB TOTAL') or up.startswith('SUBTOTAL')) else 'TOTAL'
            if None not in vals: check(f'{date} {ws.title} row {i} {kind}: total = before + OK', vals[2], vals[0] + vals[1])   # v26 (Fable)
            if kind == 'grand total':
                for k in range(3): check(f'{date} grand total, {LABS[k]}', vals[k], alld[k])
                if block_rows: problems.append(f'{ws.title}: {block_rows} model row(s) after the last TOTAL row, before row {i}')
                grand = i; continue
            if kind == 'SUB TOTAL':
                for k in range(3): check(f'{date} {ws.title} row {i} SUB TOTAL, {LABS[k]}', vals[k], since_sub[k])
                since_sub = [0, 0, 0]; nsub += 1; continue
            for k in range(3): check(f'{date} {ws.title} row {i} TOTAL, {LABS[k]}', vals[k], block[k])
            since_sub = [since_sub[k] + block[k] for k in range(3)]; block, block_rows = [0, 0, 0], 0; continue
        key = (group or '', name)
        if key in names: problems.append(f'{ws.title}!B{i}: "{name}" appears twice in this count (first at row {names[key]})')   # v26 (Fable)
        names.setdefault(key, i)
        vals = [count(cells[k], ws.title) for k in (2, 3, 4)]
        if vals[2] is not None:
            parts = (vals[0] or 0) + (vals[1] or 0)
            if None not in vals: check(f'{date} {name}: total = before + OK', vals[2], parts)
            elif vals[2] != parts:   # v26: a stated total that its known parts do not make up (Astra: below; Fable: above = wheels in no stage)
                problems.append(f'{ws.title}!E{i}: row total {vals[2]} differs from its known parts ({parts}) and a stage cell is blank')
        for k in range(3): alld[k] += vals[k] or 0; block[k] += vals[k] or 0
        block_rows += 1
        for stage, v in (('Before shot blasting', vals[0]), ('Shot blasting OK', vals[1])):
            rows.append({'date': date, 'count_time': when, 'side': 'Before machining', 'stage': stage, 'customer_group': group or '', 'model': name, 'qty': '' if v is None else v})
    if grand is None: problems.append(f'{ws.title}: no grand total (G.total) row')
    if not nsub: problems.append(f'{ws.title}: no SUB TOTAL row; the recognized layout has one on every sheet')   # v26
    subs[ws.title] = nsub
if len(set(subs.values())) > 1:   # v26: every sheet carries the same number of SUB TOTAL rows (a new customer block is allowed)
    common = max(set(subs.values()), key=list(subs.values()).count)
    for name, n in subs.items():
        if n != common: problems.append(f'{name}: {n} SUB TOTAL row(s), the other sheets have {common}')

# ---------------- machining WIP ----------------
MC_CATS = ['M/C', 'R/W', 'R/O', 'R/CUT']
mwb = openpyxl.load_workbook(mc_path, data_only=True)
for extra in mwb.worksheets[1:]:   # v26: one populated sheet only
    if is_empty(extra): empty.append(f'machining {extra.title}')
    else: problems.append(f'{extra.title}: a second populated sheet in the machining workbook; only one sheet is read')
ws = mwb.worksheets[0]; grid = [list(r) for r in ws.iter_rows()]
width = max(len(r) for r in grid) if grid else 0
cell = lambda r, c: grid[r][c] if r < len(grid) and c < len(grid[r]) else None
val = lambda r, c: (cell(r, c).value if cell(r, c) is not None else None)
col = lambda c: openpyxl.utils.get_column_letter(c + 1)
total_row = next((r for r in range(2, len(grid)) if norm(val(r, 0)).startswith('TOTAL')), None)
if total_row is None: problems.append(f'{ws.title}: no TOTAL row')
starts = [c for c in range(1, width) if norm(val(1, c)) == 'M/C']   # every block starts with its M/C heading in row 2
covered = set(c + k for c in starts for k in range(4))
for c in range(1, width):   # v26: any populated column outside a block refuses (a block whose headings were lost cannot vanish)
    if c in covered: continue
    if any(filled(val(r, c)) for r in range(0, (total_row or len(grid)) + 2)): problems.append(f'{ws.title}!{col(c)}1: a populated column outside any dated M/C, R/W, R/O, R/CUT block')
if total_row is not None:   # v26 (Fable): figures below the totals, or beside a block's four-column total, would not be read
    for r in range(total_row + 1, len(grid)):
        for c in range(0, width):
            if isnum(val(r, c)) and not (r == total_row + 1 and c in starts): problems.append(f'{ws.title}!{col(c)}{r + 1}: a figure below the machining totals; it would not be read')
mc_names = {}
for r in range(2, total_row or 2):
    name = str(val(r, 0) or '').strip()
    if name and name in mc_names: problems.append(f'{ws.title}!A{r + 1}: "{name}" appears twice (first at row {mc_names[name] + 1})')   # v26 (Fable)
    mc_names.setdefault(name, r)
for c in starts:
    d = a_date(val(0, c)); where = f'{ws.title}!{col(c)}1'
    if d is None: problems.append(f'{where}: no date over the block ({val(0, c)!r})'); continue
    if d == 'invalid': problems.append(f'{where}: not a real calendar date ({val(0, c)!r})'); continue
    date = d.isoformat(); cats = [norm(val(1, c + k)) for k in range(4)]
    if cats != MC_CATS: problems.append(f'{ws.title}!{col(c)}2: stage headings for {date} are {cats}, expected {MC_CATS}'); continue
    once('After machining, before paint', date, where)
    if total_row is None: continue
    tot = [0, 0, 0, 0]
    for r in grid[2:total_row]:
        name = '' if isnum(r[0].value) else str(r[0].value or '').strip()
        if not name:
            if any(isnum(r[c + k].value) for k in range(4) if c + k < len(r)): problems.append(f'{ws.title}!{r[c].coordinate}: quantities in a row with no model')
            continue
        for k in range(4):
            v = count(r[c + k], ws.title); tot[k] += v or 0
            rows.append({'date': date, 'count_time': 'opening', 'side': 'After machining, before paint', 'stage': MC_CATS[k], 'customer_group': '', 'model': name, 'qty': '' if v is None else v})
    for k in range(4): check(f'{date} machining TOTAL, {MC_CATS[k]}', total(cell(total_row, c + k), ws.title), tot[k])
    below = cell(total_row + 1, c)
    shown = count(below, ws.title) if below is not None else None
    if shown is None: problems.append(f'{ws.title}: no total of the four columns for {date} in the row below TOTAL')
    else: check(f'{date} machining total of the four columns', shown, sum(tot))
if not starts: problems.append(f'{ws.title}: no M/C, R/W, R/O, R/CUT block')

# ---------------- an import older than the current one ----------------
cur_path = os.path.join(out, 'CURRENT')
if rows and os.path.exists(cur_path) and not allow_older:
    try:
        prev = list(csv.DictReader(open(os.path.join(out, 'runs', open(cur_path).read().strip(), 'wip_snapshots.csv'), encoding='utf-8')))
        latest_prev, latest_new = max(r['date'] for r in prev), max(r['date'] for r in rows)
        if latest_new < latest_prev: problems.append(f'the latest count in this import ({latest_new}) is earlier than the current import\'s ({latest_prev}); pass --allow-older to replace it')
    except (OSError, ValueError, KeyError) as e:   # v30 (Astra): fails closed; an unreadable current import is never replaced silently
        problems.append(f'the current import named in CURRENT cannot be read ({type(e).__name__}: {e}), so its dates cannot be compared; restore it, or pass --allow-older to replace it knowingly')

# ---------------- a count dated after today (v29, second Fable check) ----------------
if rows:
    today = __import__('datetime').date.today().isoformat(); latest_new = max(r['date'] for r in rows)
    if latest_new > today: problems.append(f'the latest count in this import ({latest_new}) is after today ({today}); a count cannot be dated in the future')

# ---------------- output: one run folder, then one pointer ----------------
bad = [c for c in checks if not c['ok']]
print(f'{len(rows)} rows, {len(checks)} total checks, {len(bad)} disagree, {len(problems)} problems' + (f'; {len(unread)} unread cells below G.total' if unread else '') + (f'; empty sheets skipped: {", ".join(empty)}' if empty else ''))
for c in bad: print('  DISAGREES:', c)
for p in problems: print('  REFUSED:', p)
if bad or problems:
    attempt.update(status='refused', ended=now(), disagree=len(bad), problems=problems[:50])
    write_atomic(os.path.join(out, 'LAST_ATTEMPT.json'), json.dumps(attempt, indent=1).encode())
    print('Nothing became current; the last accepted import stays current.'); sys.exit(1)
cols = ['date', 'count_time', 'side', 'stage', 'customer_group', 'model', 'qty']
buf = io.StringIO(); w = csv.DictWriter(buf, cols, lineterminator='\n'); w.writeheader(); w.writerows(sorted(rows, key=lambda r: (r['date'], r['side'], r['stage'], r['customer_group'], r['model'])))
data = buf.getvalue().encode('utf-8'); digest = hashlib.sha256(data).hexdigest()
run = datetime.datetime.now(datetime.timezone.utc).strftime('%Y%m%dT%H%M%S%fZ') + '-' + digest[:12]
part = os.path.join(out, 'runs', '.partial-' + run); os.makedirs(part)
open(os.path.join(part, 'wip_snapshots.csv'), 'wb').write(data)
if os.environ.get('WIP_FAIL_AFTER_CSV') == '1': raise SystemExit('simulated failure after writing the table (test only)')
json.dump({'run': run, 'csv_sha256': digest, 'rows': len(rows), 'checks': checks, 'unread_cells': unread, 'empty_sheets_skipped': empty}, open(os.path.join(part, 'wip_checks.json'), 'w'), indent=1)
os.rename(part, os.path.join(out, 'runs', run))
write_atomic(cur_path, (run + '\n').encode())
attempt.update(status='accepted', ended=now(), run=run); write_atomic(os.path.join(out, 'LAST_ATTEMPT.json'), json.dumps(attempt, indent=1).encode())
print(f'current import: {run} (table SHA-256 {digest})')
