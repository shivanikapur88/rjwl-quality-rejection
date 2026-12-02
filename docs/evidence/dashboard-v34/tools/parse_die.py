"""Plant die-wise rejection summary (one month) -> two tidy tables for the dashboard, with every total in the sheet checked.
Usage: parse_die.py <die-wise workbook> <out dir> --layout <layout.json> [--casting-from-columns]
       parse_die.py <die-wise workbook> <out dir> --write-layout <layout.json>   (writes the sheet's heading layout for review; imports nothing)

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
v28 (Astra, review of v27):
  - the complete casting and CRAM heading lists must equal a reviewed, versioned layout file (--layout), checked BEFORE the casting
    override, so a lost or renamed defect column can never pass as the known casting-Total difference; a changed layout needs its own
    review (--write-layout, then a new layout version);
  - each die's Overall Rejection % must equal its Overall Rejection ÷ Production (and the Total row's likewise); a % without production
    refuses; non-zero control totals on a die without any defect detail refuse (that die can no longer vanish as "no entries");
  - both tables carry the same import_id (and month), so the page can prove they belong to one import;
  - imports to one output folder are serialized (out/.import.lock); a running import's working folder is never removed by another.
v29 (Astra, review of v28): the lock is an OS lock (flock) held for the whole run; --write-layout writes a CANDIDATE only to a new file,
  and --layout must name a layout approved with approve_layout.py whose heading lists still match their recorded hash; with production
  a die's Overall Rejection % must be a number (and agree), without production only blank or #DIV/0!; the Total row's % must be a
  number; an earlier month than the current import refuses unless --allow-older; die_rejects carries defect_rows (the defect table's
  row count) so the page can tell an empty or cut-short defect table.
v30 (owner, 2 Dec, the corrected November sheet): --blank-as-zero "MODEL|DIE" (repeatable) names a row whose partly blank stage block
  the owner has confirmed as zeros (the plant left the zero cells empty). Only those rows, and only a block whose own Total cell is
  filled: its blank defect cells are read as 0, and the Total must still equal them. A name that matches no partly blank row refuses
  (so a stale option never passes silently); every other partly blank row still refuses; each use is recorded in die_checks.json.
v31 (Astra, review of v30):
  - both tables' CONTENT is digested (table_digest, defect_digest on every totals row: SHA-256 over the values as written; v32: each field
    length-prefixed UTF-8, rows sorted by their bytes, each row length-prefixed), so the page can tell figures swapped between dies or a
    renamed defect, which sums cannot;
  - a block whose blanks --blank-as-zero read as 0 must equal its own Total even with --casting-from-columns (a missing figure refuses);
  - a reported stage needs its Overall Rejection even when its figures are all 0;
  - the positional arguments are parsed once, so the test-list check uses the output folder the import really writes to.
Output: out/runs/.partial-<id>/ (die_rejects.csv, die_defects.csv, then die_checks.json with both tables' SHA-256), renamed to
out/runs/<id>/, then out/CURRENT is replaced in one step; out/LAST_ATTEMPT.json records every attempt.
  die_rejects.csv: month, import_id, customer, model, die, production, warm_up, casting_defects, cram, casting_reported, cram_reported,
                   plant_casting_total, plant_overall   (blank production = none recorded; rates are the page's job)
  die_defects.csv: month, import_id, model, die, stage (Casting | CRAM), defect, qty   (non-zero quantities only)"""
import csv, datetime, hashlib, io, json, os, re, shutil, sys, tempfile
import openpyxl
from openpyxl.utils import get_column_letter as L
argv = sys.argv[1:]; opt = lambda k: argv[argv.index(k) + 1] if k in argv and argv.index(k) + 1 < len(argv) else None
layout_path, write_layout = opt('--layout'), opt('--write-layout'); from_columns = '--casting-from-columns' in argv; allow_older = '--allow-older' in argv
# v29 (second Fable check): only the repository's list counts; there is no option to name another. The test suite alone points at its
# own list through PARSE_DIE_TEST_APPROVED_LIST, and every import records which list (path and SHA-256) approved its layout.
KNOWN = {'--layout', '--write-layout', '--casting-from-columns', '--allow-older', '--blank-as-zero'}
# v30 (owner): rows whose blank cells in a partly blank block are confirmed zeros, each given as "MODEL|DIE"
blank_zero_args = [argv[i + 1] if i + 1 < len(argv) else None for i, a in enumerate(argv) if a == '--blank-as-zero']
for x in blank_zero_args:
    if x is None or x.startswith('--') or x.count('|') != 1 or not all(p.strip() for p in x.split('|')):
        print(f'REFUSED: --blank-as-zero needs one "MODEL|DIE" value each time (got {x!r})'); sys.exit(1)
blank_zero_used = []
for a in argv:
    if a.startswith('--') and a not in KNOWN: print(f'REFUSED: unknown option {a}'); sys.exit(1)
repo_list = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'approved_layouts.json')
approved_list = os.environ.get('PARSE_DIE_TEST_APPROVED_LIST') or repo_list
# v31 (Astra, review of v30): the positional arguments are parsed ONCE, here, and every check below uses the output folder the import
# actually writes to (an option value between the workbook and the output folder can no longer be taken for the output folder)
args = [a for i, a in enumerate(argv) if not a.startswith('--') and (i == 0 or argv[i - 1] not in ('--layout', '--write-layout', '--blank-as-zero'))]
if approved_list != repo_list:
    # v30 (Astra): a test list never advances a routine output folder, even when the variable is inherited by an ordinary run: it is
    # honoured only for an output folder inside PARSE_DIE_TEST_OUTPUT_ROOT (which only the test suite sets)
    root = os.environ.get('PARSE_DIE_TEST_OUTPUT_ROOT'); outp = args[1:2]
    if not root or not outp or not os.path.realpath(outp[0]).startswith(os.path.realpath(root) + os.sep):
        print(f'REFUSED: PARSE_DIE_TEST_APPROVED_LIST is set, but the output folder is not a test folder (inside PARSE_DIE_TEST_OUTPUT_ROOT); unset it for a routine import'); sys.exit(1)
    print(f'TEST LIST IN USE: layouts approved by {approved_list}, not the repository list; recorded in die_checks.json')   # v29 (Fable): pinned in the repository
src, out = args[:2]; os.makedirs(os.path.join(out, 'runs'), exist_ok=True)
import fcntl, time
# v29 (Astra, review of v28): the lock is an operating-system lock held on one open file for the whole run, so there is no moment
# between creating a lock file and claiming it, and a crashed import releases it automatically. The file's content is informative only.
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
attempt = {'started': now(), 'status': 'started', 'input': os.path.basename(src), 'casting_from_columns': from_columns, 'blank_as_zero': blank_zero_args}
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
    sheet_layout = {'casting': [h3[c] for c in CAST], 'cram': [h3[c] for c in CRAM]}
    if write_layout:   # v29 (Astra): a CANDIDATE, written only to a new file; an existing (approved) layout is never overwritten
        try: fh = open(write_layout, 'x')
        except FileExistsError: print(f'REFUSED: {write_layout} exists; a candidate layout is written only to a new file'); sys.exit(1)
        json.dump({'layout': 'die-wise rejection summary', 'status': 'candidate', **sheet_layout}, fh, indent=1); fh.close()
        print(f'candidate layout written to {write_layout} ({len(CAST)} casting, {len(CRAM)} CRAM columns); approve it with approve_layout.py; nothing imported'); sys.exit(0)
    if not layout_path: problems.append('no --layout given: the heading lists must be checked against an approved layout')
    else:
        lay = json.load(open(layout_path)); layout_sha = hashlib.sha256(open(layout_path, 'rb').read()).hexdigest()
        # v29 (Fable): the approval covers the whole file (lists, version, who and when), and the file's SHA-256 must be listed in the
        # repository's approved_layouts.json: a hand-written or re-hashed "approved" file is not enough
        body = {k: v for k, v in lay.items() if k != 'sha256'}; doc_sha = hashlib.sha256(json.dumps(body, ensure_ascii=False, sort_keys=True).encode()).hexdigest()
        try: pinned = {x['sha256'] for x in json.load(open(approved_list)).get('approved', [])}
        except (OSError, ValueError, KeyError, TypeError): pinned = set()
        if not isinstance(lay.get('casting'), list) or not isinstance(lay.get('cram'), list): problems.append(f'{layout_path} has no casting and CRAM heading lists')
        elif lay.get('status') != 'approved': problems.append(f'{layout_path} is not an approved layout (status {lay.get("status")!r}); approve it with approve_layout.py')
        elif lay.get('sha256') != doc_sha: problems.append(f'{layout_path}: it was changed after approval')
        elif layout_sha not in pinned: problems.append(f'{layout_path} (SHA-256 {layout_sha[:12]}…) is not listed in {os.path.basename(approved_list)}; an approved layout is added there by review')
        for block in ('casting', 'cram'):
            if not isinstance(lay.get(block), list): continue
            want, got = [norm(x) for x in lay[block]], [norm(x) for x in sheet_layout[block]]
            if want != got:
                missing, added = [x for x in want if x not in got], [x for x in got if x not in want]
                problems.append(f'{block} headings differ from layout v{lay.get("version")}: missing {missing}, added {added}' + ('' if missing or added else ', order changed') + '; a changed layout needs its own review')
    rows_r, rows_d, seen, colsum, spell = [], [], {}, {}, {}
    blank_zero = {(norm(x.split('|')[0]), norm(x.split('|')[1])): x for x in blank_zero_args}; blank_zero_used = []
    last = next((r for r in range(4, ws.max_row + 1) if norm(ws.cell(r, 1).value) == 'TOTAL'), None)
    if last is None: problems.append(f'{ws.title}: no final "Total" row')
    for r in range(4, (last or ws.max_row + 1)):
        model, die = str(ws.cell(r, 1).value or '').strip(), str(ws.cell(r, 2).value or '').strip()
        vals = {c: qty(ws.cell(r, c)) for c in range(3, ov + 1)}
        if not model and not die and all(v is None for v in vals.values()): continue
        if not model or not die: problems.append(f'{ws.title}!A{r}: a row without a model or die'); continue
        key = (norm(model), norm(die))   # v29 (Fable): "S1" and "s1 " are the same die
        if key in seen: problems.append(f'{ws.title}!A{r}: {model} {die} appears twice (first at row {seen[key]})')
        seen.setdefault(key, r); spell.setdefault(norm(model), {}).setdefault(model, r)
        for c, v in vals.items():
            if v is not None: colsum[c] = colsum.get(c, 0) + v
        rep, filled_blocks = {}, set()
        for block, cols, tot in (('casting', CAST, T1), ('CRAM', CRAM, T2)):
            cells = [vals[c] for c in cols] + [vals[tot]]
            if all(v is None for v in [vals[c] for c in cols]) and not vals[tot]: rep[block] = False; continue   # defect cells blank, Total blank or 0: not reported
            if any(v is None for v in cells):
                if key in blank_zero and vals[tot] is not None:   # v30 (owner): confirmed zeros, for this named row only; its Total is still checked
                    blanks = [L(c) for c in cols if vals[c] is None]
                    for c in cols:
                        if vals[c] is None: vals[c] = 0
                    blank_zero_used.append({'row': r, 'model': model, 'die': die, 'stage': block, 'blank_cells_read_as_0': len(blanks)}); rep[block] = True; filled_blocks.add(block); continue
                problems.append(f'{ws.title}!{L(cols[0])}{r}: the {block} cells of {model} {die} are partly blank'); rep[block] = True; continue
            rep[block] = True
        prod = vals[3]; pctv = ws.cell(r, ov + 1).value
        # v30 (Astra): a die whose stages report rejects must carry its Overall Rejection; a blank one is never read as 0 (checked before its %)
        # v31 (Astra): also when the reported stages hold only zeros: the control is required, not inferred
        if (rep['casting'] or rep['CRAM']) and vals[ov] is None:
            problems.append(f'{ws.title}!{L(ov)}{r}: {model} {die} reports a stage but its Overall Rejection is blank'); continue
        if not rep['casting'] and not rep['CRAM'] and any(vals[x] for x in (T1, T2, ov)):   # v28: controls without detail never vanish
            problems.append(f'{ws.title}!A{r}: {model} {die} has non-zero totals but no defect cells'); continue
        if prod:   # v29 (Astra): with production the sheet's own % must be a number, and agree
            if isnum(pctv): check(f'{model} {die}: Overall Rejection % = Overall Rejection ÷ Production', round(pctv, 9), round((vals[ov] or 0) / prod, 9))
            else: problems.append(f'{ws.title}!{L(ov + 1)}{r}: {model} {die} has production but its Overall Rejection % is {pctv!r}, not a number')
        elif filled(pctv) and pctv != '#DIV/0!':   # without production only a blank or #DIV/0! (Excel's own result) is accepted
            problems.append(f'{ws.title}!{L(ov + 1)}{r}: {model} {die} has no production but its Overall Rejection % is {pctv!r}')
        if not rep['casting'] and not rep['CRAM'] and not prod: empty.append(f'{model} {die}'); continue
        castsum = sum(vals[c] or 0 for c in CAST); cramsum = sum(vals[c] or 0 for c in CRAM)
        if rep['CRAM']: check(f'{model} {die}: CRAM Total = its defect columns', vals[T2], cramsum)
        if vals[ov] is not None: check(f'{model} {die}: Overall Rejection = casting Total + CRAM Total', vals[ov], (vals[T1] or 0) + (vals[T2] or 0))
        # v31 (Astra): blanks read as 0 must never hide a missing figure: a 0-filled block must equal ITS OWN Total, whatever override is
        # given (--casting-from-columns waives the casting Total check only for blocks typed in full)
        for block, total, s_ in (('casting', vals[T1], castsum), ('CRAM', vals[T2], cramsum)):
            if block in filled_blocks and total != s_:
                problems.append(f'{ws.title}!A{r}: the {block} cells of {model} {die} read as 0 under --blank-as-zero add up to {s_}, not its {block} Total {total}; a figure is missing')
        if rep['casting'] and vals[T1] != castsum:
            casting_diffs.append({'model': model, 'die': die, 'sheet_total': vals[T1], 'columns': castsum, 'columns_without_warm_up': castsum - (vals[4] or 0)})
        cust = 'Hero' if re.match(r'(HF|ABVA)\b', model, re.I) else 'Bajaj'   # plant, 1 Dec
        rows_r.append({'month': month, 'import_id': None, 'customer': cust, 'model': model, 'die': die, 'production': '' if prod is None else prod,
                       'warm_up': (vals[4] or 0) if rep['casting'] else '', 'casting_defects': castsum - (vals[4] or 0) if rep['casting'] else '',
                       'cram': cramsum if rep['CRAM'] else '', 'casting_reported': int(rep['casting']), 'cram_reported': int(rep['CRAM']),
                       'plant_casting_total': '' if vals[T1] is None else vals[T1], 'plant_overall': '' if vals[ov] is None else vals[ov]})
        for stage, cols in (('Casting', CAST[1:]), ('CRAM', CRAM)):
            for c in cols:
                if vals[c]: rows_d.append({'month': month, 'import_id': None, 'model': model, 'die': die, 'stage': stage, 'defect': h3[c], 'qty': vals[c]})
    # v29 (second Fable check): "alpha fr" and "ALPHA FR" are one model; spelled two ways the sheet would show it as two
    for k, sp in spell.items():
        if len(sp) > 1: problems.append(f'{ws.title}: model {k!r} is spelled {len(sp)} ways ({", ".join(f"{m!r} at row {r}" for m, r in sp.items())}); one model must have one name')
    if last is not None:
        for c in range(3, ov + 1):
            shown = qty(ws.cell(last, c))
            if shown is None and not colsum.get(c): continue
            check(f'Total row, {L(c)} ({h3[c] or ws.cell(2, c).value})', shown, colsum.get(c, 0))
        tp = ws.cell(last, ov + 1).value
        if colsum.get(3) and not isnum(tp): problems.append(f'{ws.title}!{L(ov + 1)}{last}: the Total row\'s Overall Rejection % is {tp!r}, not a number')
        elif not colsum.get(3) and filled(tp) and tp != '#DIV/0!':   # v30 (Astra): without production only a blank or Excel's #DIV/0! is accepted
            problems.append(f'{ws.title}!{L(ov + 1)}{last}: the Total row has no production but its Overall Rejection % is {tp!r}')
        if isnum(tp): check('Total row, Overall Rejection % = Overall Rejection ÷ Production', round(tp, 9), round(colsum.get(ov, 0) / colsum[3], 9) if colsum.get(3) else None)
        for r in range(last + 1, ws.max_row + 1):
            for c in range(1, width + 1):
                if isnum(ws.cell(r, c).value): problems.append(f'{ws.title}!{L(c)}{r}: a figure below the Total row; it would not be read')
    for r in range(1, ws.max_row + 1):
        for c in range(ov + 2, width + 1):
            if filled(ws.cell(r, c).value): problems.append(f'{ws.title}!{L(c)}{r}: a filled cell right of Overall Rejection %; it would not be read')
    for k, x in blank_zero.items():   # v30 (owner): a named row must be a partly blank row of this sheet
        if not any((norm(u['model']), norm(u['die'])) == k for u in blank_zero_used):
            problems.append(f'--blank-as-zero names {x!r}, which is not a row of this sheet with a partly blank block and its Total filled')
    if casting_diffs and not from_columns:
        problems.append(f'the casting Total differs from its defect columns on {len(casting_diffs)} of {len(rows_r)} dies (first: {casting_diffs[0]}); '
                        'pass --casting-from-columns to take casting rejects from the columns and keep the sheet Total alongside')
# v29 (Astra): an older month never silently replaces the current import
cur_path = os.path.join(out, 'CURRENT')
if month and month > datetime.date.today().strftime('%Y-%m'): problems.append(f'this sheet is for {month}, after the current month')   # v29 (Fable)
if month and os.path.exists(cur_path) and not allow_older:
    try:
        prev = next(csv.DictReader(open(os.path.join(out, 'runs', open(cur_path).read().strip(), 'die_rejects.csv'), encoding='utf-8')))['month']
        if month < prev: problems.append(f'this sheet is for {month}, earlier than the current import ({prev}); pass --allow-older to replace it')
    except (OSError, StopIteration, KeyError, ValueError) as e:   # v30 (Astra): fails closed; an unreadable current import is never replaced silently
        problems.append(f'the current import named in CURRENT cannot be read ({type(e).__name__}: {e}), so its month cannot be compared; restore it, or pass --allow-older to replace it knowingly')
bad = [c for c in checks if not c['ok']]
print(f'{len(rows_r) if totals else 0} dies, {len(checks)} checks, {len(bad)} disagree, {len(problems)} problems; casting Total differs on {len(casting_diffs)} dies; {len(empty)} listed dies with no entries')
for c in bad[:30]: print('  DISAGREES:', c)
for p in problems[:30]: print('  REFUSED:', p)
if bad or problems:
    attempt.update(status='refused', ended=now(), disagree=len(bad), problems=problems[:50]); write_atomic(os.path.join(out, 'LAST_ATTEMPT.json'), json.dumps(attempt, indent=1).encode())
    print('Nothing became current; the last accepted import stays current.'); sys.exit(1)
def csv_bytes(rows, cols):
    b = io.StringIO(); w = csv.DictWriter(b, cols, lineterminator='\n'); w.writeheader(); w.writerows(rows); return b.getvalue().encode('utf-8')
run = datetime.datetime.now(datetime.timezone.utc).strftime('%Y%m%dT%H%M%S%fZ') + '-' + hashlib.sha256(open(src, 'rb').read()).hexdigest()[:12]
for row in rows_r + rows_d: row['import_id'] = run   # v28 (Astra): one id shared by both tables
for row in rows_r: row['defect_rows'] = len(rows_d)   # v29 (Astra): the page checks the defect table it loaded has this many rows
# v30 (Astra): controls for the totals table itself, on every row, so the page can tell a lost, duplicated or altered totals row (and
# a defect table whose quantities were changed): its row count, wheels cast and rejects recorded, and the defect quantity in total
tbl = {'table_rows': len(rows_r), 'table_production': sum(int(r['production'] or 0) for r in rows_r),
       'table_rejects': sum(int(r['warm_up'] or 0) + int(r['casting_defects'] or 0) + int(r['cram'] or 0) for r in rows_r), 'defect_qty': sum(int(r['qty']) for r in rows_d)}
for row in rows_r: row.update(tbl)
REJ_COLS = ['month', 'import_id', 'customer', 'model', 'die', 'production', 'warm_up', 'casting_defects', 'cram', 'casting_reported', 'cram_reported', 'plant_casting_total', 'plant_overall', 'defect_rows', 'table_rows', 'table_production', 'table_rejects', 'defect_qty']
DEF_COLS = ['month', 'import_id', 'model', 'die', 'stage', 'defect', 'qty']
# v31 (Astra, review of v30): sums cannot see two figures swapped between dies, or a defect renamed. Each table's CONTENT is digested
# (SHA-256 over its values as written, in the byte form defined below), and both digests
# travel on every totals row; the page recomputes them from the rows it loaded and withholds what does not match.
# v32 (Astra, review of v31): the canonical form is defined in BYTES, identically in the page: each field is its UTF-8 bytes prefixed by
# their length in decimal and a colon; a row is its fields in order; the rows are sorted by their bytes and each is prefixed by its byte
# length and a colon. (v31 joined fields with U+001F and sorted strings, which Python and JavaScript order differently outside the BMP.)
def table_digest(raw, cols):
    lp = lambda b: str(len(b)).encode('ascii') + b':' + b
    rows = sorted(b''.join(lp((r[k] if r[k] is not None else '').encode('utf-8')) for k in cols) for r in csv.DictReader(io.StringIO(raw.decode('utf-8'))))
    return hashlib.sha256(b''.join(lp(x) for x in rows)).hexdigest()
D = csv_bytes(rows_d, DEF_COLS)
digests = {'table_digest': table_digest(csv_bytes(rows_r, REJ_COLS), REJ_COLS), 'defect_digest': table_digest(D, DEF_COLS)}
for row in rows_r: row.update(digests)
R = csv_bytes(rows_r, REJ_COLS + ['table_digest', 'defect_digest'])
hr, hd = hashlib.sha256(R).hexdigest(), hashlib.sha256(D).hexdigest()
part = os.path.join(out, 'runs', '.partial-' + run); os.makedirs(part)
open(os.path.join(part, 'die_rejects.csv'), 'wb').write(R); open(os.path.join(part, 'die_defects.csv'), 'wb').write(D)
if os.environ.get('DIE_FAIL_AFTER_CSV') == '1': raise SystemExit('simulated failure after writing the tables (test only)')
json.dump({'run': run, 'month': month, 'die_rejects_sha256': hr, 'die_defects_sha256': hd, 'dies': len(rows_r), 'casting_from_columns': from_columns, 'layout': {'file': os.path.basename(layout_path), 'sha256': layout_sha, 'version': lay.get('version'), 'approved_by': lay.get('approved_by'),
           'approved_list': {'path': approved_list, 'sha256': hashlib.sha256(open(approved_list, 'rb').read()).hexdigest() if os.path.exists(approved_list) else None, 'repository_list': approved_list == repo_list}},
           'casting_total_differs': casting_diffs, 'listed_dies_without_entries': empty, 'blank_as_zero': blank_zero_used, 'checks': checks}, open(os.path.join(part, 'die_checks.json'), 'w'), indent=1)
os.rename(part, os.path.join(out, 'runs', run)); write_atomic(os.path.join(out, 'CURRENT'), (run + '\n').encode())
attempt.update(status='accepted', ended=now(), run=run); write_atomic(os.path.join(out, 'LAST_ATTEMPT.json'), json.dumps(attempt, indent=1).encode())
print(f'current import: {run} ({len(rows_r)} dies, {len(rows_d)} defect rows)')
