"""R126. Compares the lists inside a review page with an authorised reference workbook, entry by entry and in order.

  python tools/register/practice/private_package_check.py PAGE.html REFERENCE.xlsx RESULT.xlsx

The reference has any of these sheets, one heading row, in the plant's own order:
  Models      Model | Cavity
  Operations  Point | Operation | Cause       (one row for each cause; an operation without a cause has an empty Cause)
  Defects     Stage | Defect                  (GDC and PO, the headings of the booking sheet)
  Machines    Stage | Machine

It finds what is missing, what is extra, what is written differently, what is in another order and what is listed twice. It corrects nothing and
decides nothing: whether two spellings are one entry is for the plant. The screen shows counts only. The names are in RESULT.xlsx, which must be
outside source control. Exit code: 0 the same, 1 different, 2 the inputs could not be compared.
"""
import json
import re
import sys
from collections import Counter
from pathlib import Path
from openpyxl import Workbook, load_workbook

COLUMNS = {'Models': ('Model', 'Cavity'), 'Operations': ('Point', 'Operation', 'Cause'), 'Defects': ('Stage', 'Defect'), 'Machines': ('Stage', 'Machine')}


def private(path):
    return not any((p/'.git').exists() for p in path.resolve().parents)


def reference(path):
    book, out = load_workbook(path, data_only=True, read_only=True, keep_links=False), {}
    for name, heads in COLUMNS.items():
        if name not in book.sheetnames: continue
        rows = [tuple('' if v is None else str(v) for v in (r + (None,)*3)[:len(heads)]) for r in book[name].iter_rows(values_only=True)]
        if not rows or tuple(h.strip() for h in rows[0]) != heads: raise ValueError(f'{name}: the first row must be {" | ".join(heads)}')
        out[name] = [r for r in rows[1:] if any(v.strip() for v in r)]
        blank = [i for i, r in enumerate(out[name], 2) if not all(v.strip() for v in (r[:2] if name == 'Operations' else r))]
        if blank: raise ValueError(f'{name}: {len(blank)} rows without a name, the first is row {blank[0]}')
        if not out[name]: raise ValueError(f'{name}: no entries')
    if not out: raise ValueError('No sheet to compare: ' + ', '.join(COLUMNS))
    return out


def page(path):
    data, _ = json.JSONDecoder().raw_decode(path.read_text(encoding='utf-8').split('const data=', 1)[1])
    return {'Models': [(m['modelName'], d['cavityNo']) for m in data['models'] for d in m['dies']],
            'Operations': [(o['point'], o['name'], c) for o in data['makerOperations'] for c in (o['causes'] or [''])],
            'Defects': [(s, n) for s, names in (data.get('suppliedDefects') or {}).items() for n in names],
            'Machines': [(s['stage'], m['code']) for s in data['stations'] if s['stage'] in ('GDC', 'MC') for m in s['machines']]}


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


def check(page_file, reference_file, result):
    if result.suffix != '.xlsx' or not private(result) or result.exists(): raise ValueError('The result is a new .xlsx file outside source control')
    want, have, book, different = reference(reference_file), page(page_file), Workbook(), 0
    book.remove(book.active)
    for name, rows in want.items():
        found = compare(rows, have[name]); different += len(found); heads = COLUMNS[name]
        sheet = book.create_sheet(name); sheet.append(['Finding', *('Reference: '+h for h in heads), *('Page: '+h for h in heads)])
        for what, a, b in found: sheet.append([what, *((a or ()) + ('',)*len(heads))[:len(heads)], *((b or ()) + ('',)*len(heads))[:len(heads)]])
        for row in sheet.iter_rows():
            for c in row: c.data_type = 's'   # a name that starts with = stays a name
        print(f'{name}: {len(rows)} in the reference, {len(have[name])} on the page.', ', '.join(f'{k}: {n}' for k, n in Counter(f[0] for f in found).items()) or 'The same names in the same order')
    for name in COLUMNS:
        if name not in want: print(f'{name}: not compared, the reference has no such sheet')
    result.parent.mkdir(parents=True, exist_ok=True); book.save(result); result.chmod(0o600)
    return different


if __name__ == '__main__':
    if len(sys.argv) != 4: print(__doc__); sys.exit(2)
    try: sys.exit(1 if check(*map(Path, sys.argv[1:])) else 0)
    except (ValueError, KeyError, IndexError, OSError) as e: print('Not compared:', e if isinstance(e, ValueError) and not isinstance(e, json.JSONDecodeError) else type(e).__name__); sys.exit(2)
