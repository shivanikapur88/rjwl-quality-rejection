"""R124: structure and layout of any register workbook. python workbook_audit.py BOOK.xlsx [...]
No macros, external links, hidden sheets or rows, stored errors, broken links or overlapping merges; a figure is never wider than its column
(Excel would show ####); text that is not wrapped is not cut off by a filled neighbour; A4, one page wide, repeated headings on long sheets."""
import math, re, sys
from pathlib import Path
from zipfile import ZipFile
from openpyxl import load_workbook
from openpyxl.utils import get_column_letter as letter, range_boundaries as bounds

def shown(c):
    v = c.value
    if isinstance(v, bool): return str(v)
    if hasattr(v, 'strftime'): return 'dd-mmm-yyyy' if 'mmm' in c.number_format else 'yyyy-mm-dd hh:mm' if 'h' in c.number_format else 'yyyy-mm-dd'
    if isinstance(v, (int, float)):
        f = c.number_format; places = len(f.split('.')[1].split('"')[0].split('%')[0].rstrip('#_) ')) if '.' in f else 0 if isinstance(v, int) or f != 'General' else 2
        return f"{v * (100 if f.rstrip().endswith('%') else 1):,.{places}f}" + ('%' if '%' in f else '')
    return str(v)

def audit(path):
    bad = []
    with ZipFile(path) as z:
        names = z.namelist()
        bad += [n for n in names if 'externalLink' in n or 'vbaProject' in n or 'activeX' in n or 'embeddings' in n]
        if z.testzip(): bad.append('the file is damaged')
        # a stored empty text ("no rate") is a result; openpyxl reads it as None
        blank = {n: set(re.findall(r'<c r="([A-Z]+\d+)"[^>]*t="str"[^>]*><f[^>]*>[^<]*</f><v(?:></v>|/>)', z.read(n).decode('utf-8', 'replace'))) for n in names if n.startswith('xl/worksheets/sheet')}
    book, raw = load_workbook(path, data_only=True), load_workbook(path)
    for s in book:
        t = raw[s.title]; empty = blank.get(f'xl/worksheets/sheet{book.sheetnames.index(s.title) + 1}.xml', ()); where = lambda c: f'{s.title}!{c.coordinate}'
        if s.sheet_state != 'visible': bad.append(f'{s.title}: hidden sheet')
        if len(s.title) > 31: bad.append(f'{s.title}: name too long')
        bad += [f'{s.title}: hidden row {i}' for i, d in s.row_dimensions.items() if d.hidden] + [f'{s.title}: hidden column {i}' for i, d in s.column_dimensions.items() if d.hidden]
        merged, taken = {}, set()
        for m in s.merged_cells.ranges:
            for row in m.cells:
                if row in taken: bad.append(f'{s.title}: overlapping merge {m}')
                taken.add(row)
            merged[(m.min_row, m.min_col)] = m
        width = {}
        for key, d in s.column_dimensions.items():
            for i in range(d.min or 0, (d.max or 0) + 1): width[i] = d.width
        base = s.sheet_format.defaultColWidth or 8.43
        last = 0
        for row in s.iter_rows():
            for c in row:
                f = t[c.coordinate].value
                if c.value is None and isinstance(f, str) and f.startswith('=') and c.coordinate not in empty: bad.append(f'{where(c)}: formula without a stored result')
                if c.value is None: continue
                last = max(last, c.row); text = shown(c)
                if text.startswith('#') and text.rstrip('!?/0AN') in ('#REF', '#DIV', '#VALUE', '#NAME', '#N', '#NUM', '#NULL'): bad.append(f'{where(c)}: {text}')
                if isinstance(f, str) and f.startswith('=') and ('#REF!' in f or '[' in f): bad.append(f'{where(c)}: formula {f}')
                m = merged.get((c.row, c.column)); room = sum(width.get(i, base) for i in range(c.column, (m.max_col if m else c.column) + 1)); size = (c.font.sz or 11) / 11 * (1.07 if c.font.b else 1)
                need = len(text) * size
                if isinstance(c.value, (int, float)) and need > room + 1: bad.append(f'{where(c)}: {text} needs {need:.0f}, the column has {room:.0f}')
                elif isinstance(c.value, str) and not c.alignment.textRotation:
                    if c.alignment.wrap_text:
                        word = max((len(w) for w in text.replace('-', '- ').split()), default=0) * size * .92; lines = sum(max(1, math.ceil(len(p) * size * .92 / max(room, 1))) for p in text.split('\n'))
                        high = s.row_dimensions[c.row].height; rows = 1 if not m else m.max_row - m.min_row + 1
                        if high and high * rows + 3 < lines * (c.font.sz or 11) * 1.16 and lines > 1: bad.append(f'{where(c)}: {lines} lines in a row {high} high: {text[:50]}')
                        if word > room + 4 and ' ' not in text and len(text) < 36 and c.row > 6: bad.append(f'{where(c)}: broken inside a word: {text}')
                    elif need * .92 > room + 1:
                        right = s.cell(c.row, (m.max_col if m else c.column) + 1)
                        if right.value is not None: bad.append(f'{where(c)}: cut off by {right.coordinate}: {text[:50]}')
        for link in s._hyperlinks if hasattr(s, '_hyperlinks') else []:
            target = link.location
            if link.target and not str(link.target).startswith(('http://', 'https://', '#')): bad.append(f'{s.title}!{link.ref}: link to {link.target}')
            if target:
                name, _, ref = target.rpartition('!'); name = name.strip("'").replace("''", "'")
                if name not in book.sheetnames: bad.append(f'{s.title}!{link.ref}: link to a missing sheet {name}')
                else:
                    try: bounds(ref)
                    except ValueError: bad.append(f'{s.title}!{link.ref}: link to {ref}')
        if str(s.page_setup.paperSize) != '9': bad.append(f'{s.title}: not A4')
        if last > 60 and not s.print_title_rows: bad.append(f'{s.title}: {last} rows without a repeated heading')
        if last > 40 and not s.freeze_panes: bad.append(f'{s.title}: {last} rows without a frozen heading')
        if last and not (s.sheet_properties.pageSetUpPr and s.sheet_properties.pageSetUpPr.fitToPage) and sum(width.get(i, base) for i in range(1, s.max_column + 1)) > (130 if s.page_setup.orientation == 'landscape' else 92): bad.append(f'{s.title}: wider than one page')
    return len(book.sheetnames), bad

if __name__ == '__main__':
    failed = 0
    for path in sys.argv[1:]:
        n, bad = audit(path); failed += bool(bad)
        print(('FAIL ' if bad else 'PASS ') + f'{Path(path).name}: {n} sheets', *(['  ' + b for b in bad[:40]] + ([f'  and {len(bad) - 40} more'] if len(bad) > 40 else [])), sep='\n')
    sys.exit(1 if failed or len(sys.argv) < 2 else 0)
