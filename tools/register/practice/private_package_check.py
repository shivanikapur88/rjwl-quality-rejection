"""R127, R128. Compares the lists a review page finally offers with an authorised reference workbook, entry by entry and in order.

  python tools/register/practice/private_package_check.py PAGE.html REFERENCE.xlsx RESULT.xlsx [LISTS.json]

The page is opened in Chromium and asked for its own lists (runtime_lists.cjs), so an option that a script adds, removes or renames is seen. LISTS.json is
a result of runtime_lists.cjs for the same page; without it the page is read here. The reference has any of these sheets, one heading row, in the plant's
own order:
  Models      Model | Cavity
  Operations  Point | Operation | Cause       (one row for each cause; an operation without a cause has an empty Cause)
  Defects     Stage | Category | Defect       (the plant's own headings; GDC and PO Casting, MC MR, MC CRAM, PT CRAM, FI CRAM), or Stage | Defect for GDC and PO only
  Details     Stage | Category | Defect | Remark | Sheet | Column     (Yes or No, and where the export writes the defect)
  Machines    Stage | Machine
  Cells       Machine | Cell                  (which casting cell a GDC machine belongs to; optional)

R128: a row or column that the plant's workbook hides, filters out, folds away or shows at no width is still compared, but its list is then "not confirmed":
whether a hidden entry still counts is for a person. A heading given twice, a cell with a workbook error (#REF!, #N/A), a formula without a stored result and
a list of numbers in place of names cannot be compared at all. A machine or defect that stands under another stage is reported as that.

It finds what is missing, what is extra, what is written differently, what is in another order and what is listed twice, and what the page's scripts
changed. It corrects nothing and decides nothing: whether two spellings are one entry is for the plant. The screen shows counts only. The names are in
RESULT.xlsx, which must be outside source control. Exit code: 0 every list was compared and is the same, 1 different, 2 the inputs could not be compared,
3 the lists that were compared are the same but at least one list was not compared, or not confirmed.
"""
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
import zipfile
from collections import Counter
from pathlib import Path
from openpyxl import Workbook, load_workbook
from openpyxl.utils import column_index_from_string
from openpyxl.utils.exceptions import InvalidFileException

COLUMNS = {'Models': ('Model', 'Cavity'), 'Operations': ('Point', 'Operation', 'Cause'), 'Defects': ('Stage', 'Category', 'Defect'),
           'Details': ('Stage', 'Category', 'Defect', 'Remark', 'Sheet', 'Column'), 'Machines': ('Stage', 'Machine'), 'Cells': ('Machine', 'Cell')}
# every list a complete comparison needs, by the first cells of its rows
LISTS = [('Models', (), 'Models and cavities')] + [('Operations', (p,), f'Rework at booking point {p}') for p in ('1', '2', '3A', '4', '5')] + [
    ('Defects', k, f'{k[0]} {k[1]}') for k in (('GDC', 'Casting'), ('PO', 'Casting'), ('MC', 'MR'), ('MC', 'CRAM'), ('PT', 'CRAM'), ('FI', 'CRAM'))] + [
    ('Machines', (s,), f'{s} machines') for s in ('GDC', 'MC')]

MOVED = {'Machines': ('Under another stage', lambda e: e[-1]), 'Defects': ('Under another stage', lambda e: e[-1]), 'Cells': ('In another cell', lambda e: e[0])}


def private(path):
    return not any((p/'.git').exists() for p in path.resolve().parents)


def hidden(sheet, last):
    """Rows, and columns up to the last filled one, that the reader of the workbook does not see: hidden, filtered out, folded away or without a size."""
    rows = {i for i, d in sheet.row_dimensions.items() if (d.hidden or d.height == 0) and any(c.value is not None for c in sheet[i])}
    cols = {n for d in sheet.column_dimensions.values() if d.hidden or d.width == 0 for n in range(d.min or column_index_from_string(d.index), (d.max or d.min or column_index_from_string(d.index)) + 1) if n <= last}
    return rows, {n for n in cols if any(sheet.cell(i, n).value is not None for i in range(1, sheet.max_row + 1))}


def reference(path):
    """The reference's lists, and what is hidden in them: {sheet: (entries that sit in a hidden row, columns or the sheet hidden)}."""
    try: book, plain = load_workbook(path, data_only=True, keep_links=False), load_workbook(path, keep_links=False)
    except (zipfile.BadZipFile, InvalidFileException, KeyError, OSError): raise ValueError('the reference is not a readable .xlsx workbook')
    out, unseen = {}, {}
    for name, heads in COLUMNS.items():
        if name not in book.sheetnames: continue
        sheet = book[name]; width = [str(c.value or '').strip() for c in sheet[1]]; named = [h.casefold() for h in width if h]
        if len(set(named)) != len(named): raise ValueError(f'{name}: a heading is given twice')
        for row in sheet.iter_rows():
            for c in row:
                if c.data_type == 'e': raise ValueError(f'{name}: a workbook error in {c.coordinate}')
                if c.value is None and plain[name][c.coordinate].data_type == 'f': raise ValueError(f'{name}: a formula without a stored result in {c.coordinate}. Open the workbook in Excel and save it')
        old = name == 'Defects' and width[:2] == ['Stage', 'Defect']   # the earlier form: casting defects of GDC and PO
        if not old and tuple(width[:len(heads)]) != heads: raise ValueError(f'{name}: the first row must be {" | ".join(heads)}')
        rows = [(i, tuple('' if v is None else str(v) for v in (r + (None,)*6)[:2 if old else len(heads)])) for i, r in enumerate(sheet.iter_rows(min_row=2, values_only=True), 2)]
        rows = [(i, (r[0], 'Casting', r[1]) if old else r) for i, r in rows if any(v.strip() for v in r)]
        blank = [i for i, r in rows if not all(v.strip() for v in (r[:2] if name == 'Operations' else r[:4] if name == 'Details' else r))]
        if blank: raise ValueError(f'{name}: {len(blank)} rows without a name, the first is row {blank[0]}')
        if not rows: raise ValueError(f'{name}: no entries')
        gone, cols = hidden(sheet, len(width)); out[name] = [r for _, r in rows]
        unseen[name] = ([r for i, r in rows if i in gone], len(cols) + (sheet.sheet_state != 'visible'))
    if not out: raise ValueError('No sheet to compare: ' + ', '.join(COLUMNS))
    return out, unseen


def runtime(path, given=None):
    """The page's final lists. A given file must be of this very page."""
    if given is None:
        with tempfile.TemporaryDirectory() as folder:
            target = Path(folder)/'lists.json'
            r = subprocess.run(['node', str(Path(__file__).with_name('runtime_lists.cjs')), str(path), str(target)], capture_output=True, text=True, env=os.environ)
            if r.returncode: raise ValueError('the page did not give its lists. ' + r.stderr.strip()[-200:])
            data = json.loads(target.read_text(encoding='utf-8'))
    else: data = json.loads(Path(given).read_text(encoding='utf-8'))
    if data.get('sha256') != hashlib.sha256(path.read_bytes()).hexdigest(): raise ValueError('the lists are of another page')
    return data


def page(path, given=None):
    """What the page offers, in its order. Options that are switched off are left out here and named in the result."""
    data = runtime(path, given); every = [(s['stage'], o) for s in data['stations'] for o in data['catalogue'].get(s['code'], [])]
    point = {p['stage']: p['code'] for p in data['points'] if p['code'] in ('1', '2', '3A', '4', '5')}
    operations = []
    for s in data['stations']:
        rows = [o for o in data['catalogue'].get(s['code'], []) if o['active'] and o['category'].startswith('Rework')]
        for op in (o for o in rows if o['category'] == 'ReworkOperation'):
            operations += [(point.get(s['stage'], s['stage']), op['name'], c) for c in [o['name'] for o in rows if o['category'] == 'ReworkCause' and o['operation'] == op['operation']] or ['']]
    stations = ('GDC', 'PO', 'MC', 'PT', 'FI')   # the order of the work, whatever the order of the station menu
    operations.sort(key=lambda r: ('1', '2', '3A', '4', '5').index(r[0]) if r[0] in ('1', '2', '3A', '4', '5') else 9)
    booked = [(s, o) for s, o in every if o['active'] and o['category'] in ('Casting', 'MR', 'CRAM')]; order = [k for n, k, _ in LISTS if n == 'Defects']
    booked.sort(key=lambda x: order.index((x[0], x[1]['category'])) if (x[0], x[1]['category']) in order else 99)
    embedded, _ = json.JSONDecoder().raw_decode(path.read_text(encoding='utf-8').split('const data=', 1)[1])
    was = Counter((s['stage'], o['category'], o['name']) for s in embedded['stations'] for o in embedded['catalogue'].get(s['code'], []) if o['category'] in ('Casting', 'MR', 'CRAM'))
    now = Counter((s, o['category'], o['name']) for s, o in booked)
    return {'Models': [(m['modelName'], d['cavityNo']) for m in data['models'] if m.get('isActive', True) for d in m['dies'] if d.get('isActive', True)],
            'Operations': operations, 'Defects': [(s, o['category'], o['heading']) for s, o in booked],
            'Shorter': [(s, o['category'], o['heading'], o['name']) for s, o in booked if o['heading'] != o['name']],
            'Details': [(s, o['category'], o['heading'], 'Yes' if o['remark'] else 'No', o['sheet'], o['column']) for s, o in booked],
            'Machines': [(s['stage'], m['code']) for s in sorted(data['stations'], key=lambda s: stations.index(s['stage'])) if s['stage'] in ('GDC', 'MC') for m in s['machines'] if m.get('isActive', True)],
            'Cells': [(m['code'], m['reviewCell']) for s in data['stations'] if s['stage'] == 'GDC' for m in s['machines'] if m.get('isActive', True) and m.get('reviewCell')],
            'Off': [(s, o['category'], o['name']) for s, o in every if not o['active']] + [('Models', m['modelName'], d['cavityNo']) for m in data['models'] for d in m['dies'] if not (m.get('isActive', True) and d.get('isActive', True))],
            'Changed': [('Added by a script', *k) for k in (now - was)] + [('Removed by a script', *k) for k in (was - now)]}


def loose(entry): return tuple(re.sub(r'[\W_]+', '', v.casefold()) for v in entry)


def compare(want, have, moved=None):
    """Rows of (finding, reference entry, page entry). Entries must be equal character for character; nothing is assumed to be a spelling."""
    out = [('Listed twice in the reference', e, None) for e, n in Counter(want).items() if n > 1] + [('Listed twice on the page', None, e) for e, n in Counter(have).items() if n > 1]
    want, have = list(dict.fromkeys(want)), list(dict.fromkeys(have)); inside = set(want) & set(have)
    missing, extra = [e for e in want if e not in inside], [e for e in have if e not in inside]
    for e in list(missing):
        like = [x for x in extra if loose(x) == loose(e)]
        if len(like) == 1: out.append(('Written differently', e, like[0])); missing.remove(e); extra.remove(like[0])
    if moved:   # R128: the same machine or defect under another stage, or a machine in another cell: missing there and only there extra
        words, key = moved
        for e in list(missing):
            like = [x for x in extra if key(x) == key(e)]
            if len(like) == 1: out.append((words, e, like[0])); missing.remove(e); extra.remove(like[0])
    # The same list, the same neighbours, another name: shown as a possible renaming, for a person to decide.
    def place(rows, e):
        i = rows.index(e); return tuple(rows[k] if 0 <= k < len(rows) and rows[k][:-1] == e[:-1] else None for k in (i-1, i+1))
    for e in list(missing):
        like = [x for x in extra if x[:-1] == e[:-1] and place(have, x) == place(want, e) != (None, None)]
        if len(like) == 1: out.append(('Possibly renamed', e, like[0])); missing.remove(e); extra.remove(like[0])
    out += [('Missing from the page', e, None) for e in missing] + [('Only on the page', None, e) for e in extra]
    a, b = [e for e in want if e in inside], [e for e in have if e in inside]
    if a != b:   # the order inside each list (a model's cavities, an operation's causes, a stage's defects), then the order of the lists
        for key in dict.fromkeys(e[:-1] for e in a):
            x, y = [e for e in a if e[:-1] == key], [e for e in b if e[:-1] == key]
            out += [('In another order', p, q) for p, q in zip(x, y) if p != q]
        x, y = list(dict.fromkeys(e[:-1] for e in a)), list(dict.fromkeys(e[:-1] for e in b))
        out += [('List in another order', p, q) for p, q in zip(x, y) if p != q]
    return out


def check(page_file, reference_file, result, given=None):
    """Returns (entries that differ, lists that were not compared or not confirmed)."""
    if result.suffix != '.xlsx' or not private(result) or result.exists(): raise ValueError('The result is a new .xlsx file outside source control')
    (want, unseen), have, book, different = reference(reference_file), page(page_file, given), Workbook(), 0
    for name, rows in want.items():
        at = {'Models': 0, 'Cells': 0}.get(name, 2 if name in ('Defects', 'Details') else 1); offered = {r[at] for r in have[name]}
        ids = [r for r in rows if re.fullmatch(r'\d+(\.0)?', r[at].strip()) and r[at] not in offered]
        if ids: raise ValueError(f'{name}: {len(ids)} of {len(rows)} entries are numbers that the page does not know as names. An id is not a name')
    summary = book.active; summary.title = 'Summary'; summary.append(['List', 'Reference', 'Page', 'Result'])
    skipped, open_ = [], []
    for name, first, label in LISTS:
        n = len(first); mine = [r for r in want.get(name, []) if r[:n] == first]; theirs = [r for r in have[name] if r[:n] == first]
        if not mine: skipped.append(label); state = 'NOT COMPARED: the reference does not have this list'
        elif not theirs: state = 'DIFFERENT: the page does not have this list'
        else: found = compare(mine, theirs); state = f'DIFFERENT: {len(found)}' if found else 'The same names in the same order'
        shut = len([r for r in unseen.get(name, ([], 0))[0] if r[:n] == first]), unseen.get(name, ([], 0))[1]
        if mine and any(shut): open_.append(label); state += f'. NOT CONFIRMED: the reference hides {shut[0]} of these rows and {shut[1]} columns'
        summary.append([label, len(mine) if mine else None, len(theirs), state]); print(f'{label}: {len(mine) if mine else "no"} in the reference, {len(theirs)} on the page. {state}')
    left_out = {(n, k) for n, k, label in LISTS if label in skipped}   # a list the reference does not have is said to be missing once, not entry by entry
    for name, rows in want.items():
        base = 'Defects' if name == 'Details' else name
        found = compare(rows, [r for r in have[name] if not any((base, r[:n]) in left_out for n in (1, 2))], MOVED.get(name)); different += len(found); heads = COLUMNS[name]
        sheet = book.create_sheet(name); sheet.append(['Finding', *('Reference: '+h for h in heads), *('Page: '+h for h in heads)])
        for what, a, b in found: sheet.append([what, *((a or ()) + ('',)*len(heads))[:len(heads)], *((b or ()) + ('',)*len(heads))[:len(heads)]])
        print(f'{name}: ', ', '.join(f'{k}: {n}' for k, n in Counter(f[0] for f in found).items()) or 'no difference')
    for title, heads, rows in (('Shorter on the screen', ['Stage', 'Category', 'Plant heading', 'Shown to the maker'], have['Shorter']), ('Changed by the page', ['Change', 'Stage', 'Category', 'Defect'], have['Changed']), ('Switched off', ['List', 'Group', 'Entry'], have['Off'])):
        sheet = book.create_sheet(title); sheet.append(heads)
        for r in rows: sheet.append(list(r))
        print(f'{title}: {len(rows)}')
    for sheet in book:
        for row in sheet.iter_rows():
            for c in row:
                if isinstance(c.value, str): c.data_type = 's'   # a name that starts with = stays a name
    if 'Cells' in want and any(unseen['Cells']) : open_.append('Cells')
    print('Not checked here: the machines of PO, PT and FI (there is no plant list), and Warm-up and Setting (counted as usage, not as a defect).')
    if skipped: print(f'INCOMPLETE: {len(skipped)} of {len(LISTS)} lists were not compared.')
    if open_: print(f'NOT CONFIRMED: {len(open_)} lists have hidden rows or columns in the reference. Ask whether they still count.')
    result.parent.mkdir(parents=True, exist_ok=True); book.save(result); result.chmod(0o600)
    return different, len(skipped) + len(open_)


if __name__ == '__main__':
    if len(sys.argv) not in (4, 5): print(__doc__); sys.exit(2)
    try:
        wrong, missed = check(*map(Path, sys.argv[1:])); sys.exit(1 if wrong else 3 if missed else 0)
    except (ValueError, KeyError, IndexError, OSError) as e: print('Not compared:', e if isinstance(e, ValueError) and not isinstance(e, json.JSONDecodeError) else type(e).__name__); sys.exit(2)
