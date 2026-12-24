"""R127. Compares the lists a review page finally offers with an authorised reference workbook, entry by entry and in order.

  python tools/register/practice/private_package_check.py PAGE.html REFERENCE.xlsx RESULT.xlsx [LISTS.json]

The page is opened in Chromium and asked for its own lists (runtime_lists.cjs), so an option that a script adds, removes or renames is seen. LISTS.json is
a result of runtime_lists.cjs for the same page; without it the page is read here. The reference has any of these sheets, one heading row, in the plant's
own order:
  Models      Model | Cavity
  Operations  Point | Operation | Cause       (one row for each cause; an operation without a cause has an empty Cause)
  Defects     Stage | Category | Defect       (the plant's own headings; GDC and PO Casting, MC MR, MC CRAM, PT CRAM, FI CRAM), or Stage | Defect for GDC and PO only
  Details     Stage | Category | Defect | Remark | Sheet | Column     (Yes or No, and where the export writes the defect)
  Machines    Stage | Machine

It finds what is missing, what is extra, what is written differently, what is in another order and what is listed twice, and what the page's scripts
changed. It corrects nothing and decides nothing: whether two spellings are one entry is for the plant. The screen shows counts only. The names are in
RESULT.xlsx, which must be outside source control. Exit code: 0 every list was compared and is the same, 1 different, 2 the inputs could not be compared,
3 the lists that were compared are the same but at least one list was not compared.
"""
import hashlib
import json
import os
import re
import subprocess
import sys
import tempfile
from collections import Counter
from pathlib import Path
from openpyxl import Workbook, load_workbook

COLUMNS = {'Models': ('Model', 'Cavity'), 'Operations': ('Point', 'Operation', 'Cause'), 'Defects': ('Stage', 'Category', 'Defect'),
           'Details': ('Stage', 'Category', 'Defect', 'Remark', 'Sheet', 'Column'), 'Machines': ('Stage', 'Machine')}
# every list a complete comparison needs, by the first cells of its rows
LISTS = [('Models', (), 'Models and cavities')] + [('Operations', (p,), f'Rework at booking point {p}') for p in ('1', '2', '3A', '4', '5')] + [
    ('Defects', k, f'{k[0]} {k[1]}') for k in (('GDC', 'Casting'), ('PO', 'Casting'), ('MC', 'MR'), ('MC', 'CRAM'), ('PT', 'CRAM'), ('FI', 'CRAM'))] + [
    ('Machines', (s,), f'{s} machines') for s in ('GDC', 'MC')]


def private(path):
    return not any((p/'.git').exists() for p in path.resolve().parents)


def reference(path):
    book, out = load_workbook(path, data_only=True, read_only=True, keep_links=False), {}
    for name, heads in COLUMNS.items():
        if name not in book.sheetnames: continue
        width = [str(c.value or '').strip() for c in next(book[name].iter_rows(max_row=1))]
        if name == 'Defects' and width[:2] == ['Stage', 'Defect']:   # the earlier form: casting defects of GDC and PO
            out[name] = [(str(a), 'Casting', str(b)) for a, b in book[name].iter_rows(min_row=2, max_col=2, values_only=True) if a or b]
            if not out[name] or any('None' in r for r in out[name]): raise ValueError('Defects: a row without a name, or no entries')
            continue
        rows = [tuple('' if v is None else str(v) for v in (r + (None,)*6)[:len(heads)]) for r in book[name].iter_rows(values_only=True)]
        if not rows or tuple(h.strip() for h in rows[0]) != heads: raise ValueError(f'{name}: the first row must be {" | ".join(heads)}')
        out[name] = [r for r in rows[1:] if any(v.strip() for v in r)]
        blank = [i for i, r in enumerate(out[name], 2) if not all(v.strip() for v in (r[:2] if name == 'Operations' else r[:4] if name == 'Details' else r))]
        if blank: raise ValueError(f'{name}: {len(blank)} rows without a name, the first is row {blank[0]}')
        if not out[name]: raise ValueError(f'{name}: no entries')
    if not out: raise ValueError('No sheet to compare: ' + ', '.join(COLUMNS))
    return out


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
            'Off': [(s, o['category'], o['name']) for s, o in every if not o['active']] + [('Models', m['modelName'], d['cavityNo']) for m in data['models'] for d in m['dies'] if not (m.get('isActive', True) and d.get('isActive', True))],
            'Changed': [('Added by a script', *k) for k in (now - was)] + [('Removed by a script', *k) for k in (was - now)]}


def loose(entry): return tuple(re.sub(r'[\W_]+', '', v.casefold()) for v in entry)


def compare(want, have):
    """Rows of (finding, reference entry, page entry). Entries must be equal character for character; nothing is assumed to be a spelling."""
    out = [('Listed twice in the reference', e, None) for e, n in Counter(want).items() if n > 1] + [('Listed twice on the page', None, e) for e, n in Counter(have).items() if n > 1]
    want, have = list(dict.fromkeys(want)), list(dict.fromkeys(have)); inside = set(want) & set(have)
    missing, extra = [e for e in want if e not in inside], [e for e in have if e not in inside]
    for e in list(missing):
        like = [x for x in extra if loose(x) == loose(e)]
        if len(like) == 1: out.append(('Written differently', e, like[0])); missing.remove(e); extra.remove(like[0])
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
    """Returns (entries that differ, lists that were not compared)."""
    if result.suffix != '.xlsx' or not private(result) or result.exists(): raise ValueError('The result is a new .xlsx file outside source control')
    want, have, book, different = reference(reference_file), page(page_file, given), Workbook(), 0
    summary = book.active; summary.title = 'Summary'; summary.append(['List', 'Reference', 'Page', 'Result'])
    skipped = []
    for name, first, label in LISTS:
        n = len(first); mine = [r for r in want.get(name, []) if r[:n] == first]; theirs = [r for r in have[name] if r[:n] == first]
        if not mine: skipped.append(label); state = 'NOT COMPARED: the reference does not have this list'
        elif not theirs: state = 'DIFFERENT: the page does not have this list'
        else: found = compare(mine, theirs); state = f'DIFFERENT: {len(found)}' if found else 'The same names in the same order'
        summary.append([label, len(mine) if mine else None, len(theirs), state]); print(f'{label}: {len(mine) if mine else "no"} in the reference, {len(theirs)} on the page. {state}')
    left_out = {(n, k) for n, k, label in LISTS if label in skipped}   # a list the reference does not have is said to be missing once, not entry by entry
    for name, rows in want.items():
        base = 'Defects' if name == 'Details' else name
        found = compare(rows, [r for r in have[name] if not any((base, r[:n]) in left_out for n in (1, 2))]); different += len(found); heads = COLUMNS[name]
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
    print('Not checked here: the machines of PO, PT and FI (there is no plant list), and Warm-up and Setting (counted as usage, not as a defect).')
    if skipped: print(f'INCOMPLETE: {len(skipped)} of {len(LISTS)} lists were not compared.')
    result.parent.mkdir(parents=True, exist_ok=True); book.save(result); result.chmod(0o600)
    return different, len(skipped)


if __name__ == '__main__':
    if len(sys.argv) not in (4, 5): print(__doc__); sys.exit(2)
    try:
        wrong, missed = check(*map(Path, sys.argv[1:])); sys.exit(1 if wrong else 3 if missed else 0)
    except (ValueError, KeyError, IndexError, OSError) as e: print('Not compared:', e if isinstance(e, ValueError) and not isinstance(e, json.JSONDecodeError) else type(e).__name__); sys.exit(2)
