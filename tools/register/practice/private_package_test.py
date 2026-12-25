"""The comparison of private_package_check.py, with invented lists only. Usage: private_package_test.py KIT_FOLDER"""
import json
import subprocess
import sys
import zipfile
from pathlib import Path
from tempfile import TemporaryDirectory
from openpyxl import Workbook, load_workbook
from private_package_check import COLUMNS, LISTS, page

TOOL = Path(__file__).with_name('private_package_check.py')


def every_sha(html): return __import__('hashlib').sha256(html.read_bytes()).hexdigest()


def run(html, lists, work, name, target=None, touch=None):
    book = Workbook(); book.remove(book.active)
    for sheet, rows in lists.items():
        s = book.create_sheet(sheet); s.append(COLUMNS[sheet])
        for r in rows:
            s.append(r)
            for c in s[s.max_row]:
                if c.data_type == 'f': c.data_type = 's'
    raw = touch(book) if touch else None; book.save(work/f'{name}.xlsx')
    if isinstance(raw, dict):   # what openpyxl does not write itself: {sheet: (text in its XML, new text)}
        with zipfile.ZipFile(work/f'{name}.xlsx') as z: parts = {n: z.read(n) for n in z.namelist()}
        for sheet, (old, new) in raw.items():
            part = f'xl/worksheets/sheet{book.sheetnames.index(sheet)+1}.xml'; assert old.encode() in parts[part]; parts[part] = parts[part].replace(old.encode(), new.encode(), 1)
        with zipfile.ZipFile(work/f'{name}.xlsx', 'w') as z: [z.writestr(n, b) for n, b in parts.items()]
    out = target or work/f'{name}-result.xlsx'
    r = subprocess.run([sys.executable, str(TOOL), str(html), str(work/f'{name}.xlsx'), str(out), *([str(work/'lists.json')] if (work/'lists.json').exists() else [])], capture_output=True, text=True)
    found = [[c.value for c in row] for s in load_workbook(out) if s.title in COLUMNS for row in list(s.rows)[1:]] if r.returncode != 2 else []
    return r.returncode, r.stdout, found


def test(kit, work):
    source = kit/'01-TRY-IN-BROWSER.html'; text = source.read_text(encoding='utf-8'); start = text.index('const data=') + 11
    data, end = json.JSONDecoder().raw_decode(text, start)
    data['models'] = [dict(modelName=m, customer='SYN', isActive=True, id=9000+i, dies=[dict(id=9000+10*i+j, cavityNo=c, isActive=True) for j, c in enumerate(cs)]) for i, (m, cs) in enumerate((('SYN-A', ['01', '02', '03']), ('SYN-B', ['1', '=1+1'])))]
    data['suppliedDefects'] = {k: [dict(name=n.removesuffix(' CR'), heading=n) for n in v] for k, v in {
        'GDC Casting': ['SYN crack CR', 'SYN run', 'SYN run (SYN flat)'], 'PO Casting': ['SYN crack', 'SYN run', 'SYN dent']}.items()}
    for s in data['stations']:
        if s['stage'] in ('GDC', 'MC'): s['machines'] = [dict(id=8000+i, code=f"SYN-{s['stage']}-{i}", name='SYN', reviewCell='SYN-CELL') for i in (1, 2, 3)]
    html = work/'page.html'; html.write_text(text[:start] + json.dumps(data) + text[end:], encoding='utf-8')
    subprocess.run(['node', str(TOOL.with_name('runtime_lists.cjs')), str(html), str(work/'lists.json')], check=True)
    every = page(html, work/'lists.json'); same = {k: every[k] for k in COLUMNS}; assert all(same.values()) and len({r[0] for r in same['Operations']}) >= 5
    code, said, found = run(html, same, work, 'same'); assert (code, found) == (0, []), said
    assert 'SYN' not in said and said.count('The same names in the same order') == len(LISTS) == 14 and 'INCOMPLETE' not in said   # counts only on the screen
    # the six defect lists are the page's final ones: MC, PT and FI are in no supplied sheet, and a script builds the PO and FI lists
    kinds = {k: [r for r in same['Defects'] if r[:2] == k] for k in (('GDC', 'Casting'), ('PO', 'Casting'), ('MC', 'MR'), ('MC', 'CRAM'), ('PT', 'CRAM'), ('FI', 'CRAM'))}
    assert all(kinds.values()) and [r[2] for r in kinds['PO', 'Casting']] == ['SYN crack', 'SYN run', 'SYN dent'] and any(c[0] == 'Added by a script' and c[1] == 'PO' for c in every['Changed'])
    assert {r[2] for r in kinds['FI', 'CRAM']} - {r[2] for r in kinds['PT', 'CRAM']} and not any('SYN crack' == r[2] for r in kinds['MC', 'MR'])

    def one(name, sheet, change, *expected):
        lists = {k: list(v) for k, v in same.items() if k != 'Details'}; change(lists[sheet]); code, said, found = run(html, lists, work, name)
        kinds = sorted(f[0] for f in found); assert (code, kinds) == (1, sorted(expected)), (name, said, found)
        assert not any(e in said for r in same[sheet] for e in r if len(e) > 6 and e != 'Casting'), name
        return found
    M, O, D = 'Models', 'Operations', 'Defects'
    f = one('missing', M, lambda r: r.insert(3, ('SYN-A', '04')), 'Missing from the page'); assert f[0][1:3] == ['SYN-A', '04']
    one('extra', M, lambda r: r.pop(2), 'Only on the page')
    f = one('spelling', M, lambda r: r.__setitem__(1, ('syn a', '02')), 'Written differently'); assert f[0][1:] == ['syn a', '02', 'SYN-A', '02']
    one('zeros are not a spelling', M, lambda r: r.__setitem__(3, ('SYN-B', '01')), 'Possibly renamed')
    one('order of cavities', M, lambda r: r.__setitem__(slice(0, 2), r[1::-1]), 'In another order', 'In another order')
    one('order of models', M, lambda r: r.__setitem__(slice(0, 5), r[3:5]+r[:3]), 'List in another order', 'List in another order')
    one('twice', M, lambda r: r.append(r[0]), 'Listed twice in the reference')
    f = one('renamed defect', D, lambda r: r.__setitem__(1, ('GDC', 'Casting', 'SYN out')), 'Possibly renamed'); assert f[0][1:] == ['GDC', 'Casting', 'SYN out', 'GDC', 'Casting', 'SYN run']
    # a name with a qualifier is another name: never taken as the shorter one
    one('qualifier', D, lambda r: r.pop(2), 'Only on the page')
    key = next(k for k in dict.fromkeys(r[:2] for r in same[O]) if sum(r[:2] == k for r in same[O]) > 2); at = next(i for i, r in enumerate(same[O]) if r[:2] == key)
    one('order of causes', O, lambda r: r.__setitem__(slice(at, at+2), r[at:at+2][::-1]), 'In another order', 'In another order')
    one('missing cause', O, lambda r: r.insert(at+1, (*key, 'SYN new cause')), 'Missing from the page')
    # several faults at once are all reported
    def many(r): r[0], r[1] = r[1], r[0]; r.insert(3, ('SYN-A', '04')); r.pop()
    one('several', M, many, 'In another order', 'In another order', 'Missing from the page', 'Only on the page')
    for stage, kind in (('PO', 'Casting'), ('MC', 'MR'), ('MC', 'CRAM'), ('PT', 'CRAM'), ('FI', 'CRAM')):
        where = next(i for i, r in enumerate(same[D]) if r[:2] == (stage, kind))
        one(f'missing {stage} {kind}', D, lambda r: r.insert(where+1, (stage, kind, 'SYN new fault')), 'Missing from the page')
        one(f'order {stage} {kind}', D, lambda r: r.__setitem__(slice(where, where+2), r[where:where+2][::-1]), 'In another order', 'In another order')
    one('machine', 'Machines', lambda r: r.append(('MC', 'SYN-MC-9')), 'Missing from the page')
    # where the export writes a defect, and whether it needs a remark
    detail = [list(r) for r in same['Details']]; detail[0][3] = 'Yes' if detail[0][3] == 'No' else 'No'; code, said, found = run(html, {**same, 'Details': detail}, work, 'details'); assert code == 1 and found, said
    # one stage left out is never a success, whatever the others say
    for stage in ('GDC', 'PO', 'MC', 'PT', 'FI'):
        code, said, found = run(html, {**same, D: [r for r in same[D] if r[0] != stage], 'Details': [r for r in same['Details'] if r[0] != stage]}, work, f'without {stage}')
        assert code != 0 and 'NOT COMPARED' in said and 'INCOMPLETE' in said, (stage, said)
    code, said, _ = run(html, {M: same[M]}, work, 'one sheet'); assert code == 3 and said.count('NOT COMPARED') == len(LISTS)-1
    # the earlier two-column reference covers GDC and PO only, so it is incomplete as well
    book = Workbook(); s = book.active; s.title = D; s.append(('Stage', 'Defect')); [s.append((r[0], r[2])) for r in same[D] if r[1] == 'Casting']; book.save(work/'old.xlsx')
    r = subprocess.run([sys.executable, str(TOOL), str(html), str(work/'old.xlsx'), str(work/'old-result.xlsx'), str(work/'lists.json')], capture_output=True, text=True); assert r.returncode == 3 and r.stdout.count('The same names') == 2, r.stdout
    # an option that is switched off is not offered, and is named
    lists = json.loads((work/'lists.json').read_text()); gone = next(o for o in lists['catalogue']['PT-INSP'] if o['category'] == 'CRAM'); gone['active'] = False; (work/'lists.json').unlink(); (work/'lists.json').write_text(json.dumps(lists))
    code, said, found = run(html, {k: v for k, v in same.items() if k != 'Details'}, work, 'switched off'); assert (code, [f[0] for f in found]) == (1, ['Missing from the page']) and 'Switched off: 1' in said, said
    lists['sha256'] = '0'*64; (work/'lists.json').write_text(json.dumps(lists)); assert run(html, same, work, 'another page')[0] == 2
    gone['active'] = True; lists['sha256'] = every_sha(html); (work/'lists.json').write_text(json.dumps(lists))
    # a comparison that could compare nothing is never a pass
    for name, lists in (('empty', {M: []}), ('blank name', {M: [('SYN-A', None)]})): assert run(html, lists, work, name)[0] == 2, name
    assert run(html, same, work, 'exists', work/'same-result.xlsx')[0] == 2                                  # nothing is overwritten
    # R128: leaving out any one of the 14 lists is never a success, and that list is named
    whole = {k: v for k, v in same.items() if k != 'Details'}
    for sheet, first, label in LISTS:
        less = {**whole, sheet: [r for r in whole[sheet] if r[:len(first)] != first]}; less = {k: v for k, v in less.items() if v}
        code, said, found = run(html, less, work, 'without ' + label); line = next(x for x in said.splitlines() if x.startswith(label + ':'))
        assert code == 3 and 'NOT COMPARED' in line and f'INCOMPLETE: 1 of {len(LISTS)}' in said and said.count('The same names in the same order') == len(LISTS)-1, (label, code, said)
    # what the plant's workbook does not show is compared, but not confirmed without a person
    hide = lambda **k: lambda b: [setattr(b['Defects'].row_dimensions[2], a, v) for a, v in k.items()]
    def wide(sheet, letter, **k): return lambda b: [setattr(b[sheet].column_dimensions[letter], a, v) for a, v in k.items()]
    def filtered(b): b['Defects'].auto_filter.ref = b['Defects'].dimensions; b['Defects'].auto_filter.add_filter_column(2, ['SYN run']); b['Defects'].row_dimensions[2].hidden = True
    def note(b): b['Machines']['C1'] = 'Note'; b['Machines']['C3'] = 'withdrawn'; b['Machines'].column_dimensions['C'].hidden = True
    for name, touch, lists in (('hidden row', hide(hidden=True), 1), ('row without height', lambda b: {'Defects': ('<row r="2"', '<row r="2" ht="0" customHeight="1"')}, 1), ('filtered row', filtered, 1), ('hidden column', wide('Models', 'B', hidden=True), 1), ('hidden note', note, 2),
                               ('folded columns', lambda b: b['Operations'].column_dimensions.group('B', 'C', hidden=True), 5), ('column without width', lambda b: {'Defects': ('<sheetData>', '<cols><col min="2" max="3" width="0" customWidth="1"/></cols><sheetData>')}, 6),
                               ('hidden sheet', lambda b: setattr(b['Models'], 'sheet_state', 'hidden'), 1)):
        code, said, found = run(html, whole, work, name, touch=touch); assert (code, found) == (3, []) and said.count('NOT CONFIRMED: the reference hides') == lists and f'NOT CONFIRMED: {lists} lists' in said, (name, code, said)
    def also(b): b['Defects'].row_dimensions[2].hidden = True; b['Defects']['C2'] = 'SYN other'
    code, said, found = run(html, whole, work, 'hidden and different', touch=also); assert code == 1 and [f[0] for f in found] == ['Possibly renamed'] and 'NOT CONFIRMED' in said
    code, said, found = run(html, whole, work, 'grouped and open', touch=lambda b: b['Operations'].column_dimensions.group('B', 'C', hidden=False)); assert (code, found) == (0, []), said
    # a workbook that cannot be read safely is refused; the message says where, without a name of the list
    def cell(sheet, at, value): return lambda b: b[sheet].__setitem__(at, value)
    for name, touch, words in (('a heading twice', cell('Models', 'C1', 'cavity'), 'a heading is given twice'), ('another heading', cell('Models', 'B1', 'Die'), 'the first row must be'), ('headings in another order', lambda b: (cell('Machines', 'A1', 'Machine')(b), cell('Machines', 'B1', 'Stage')(b)), 'the first row must be'),
                               ('workbook error', cell('Machines', 'B3', '#REF!'), 'a workbook error in B3'), ('no stored result', cell('Defects', 'C4', '=UPPER("syn")'), 'a formula without a stored result in C4'),
                               ('a row of formulas', lambda b: b['Models'].append(['=1&"x"', '=2&"y"']), 'a formula without a stored result'), ('ids among names', cell('Machines', 'B3', 8002), 'An id is not a name'),
                               ('ids among models', cell('Models', 'A3', 9000), 'An id is not a name'), ('merged names', lambda b: b['Models'].merge_cells('A2:A3'), 'rows without a name')):
        code, said, _ = run(html, whole, work, name, touch=touch); assert code == 2 and words in said and 'SYN' not in said, (name, code, said)
    broken = work/'broken.xlsx'; broken.write_text('not a workbook'); half = work/'half.xlsx'
    with zipfile.ZipFile(half, 'w') as z: z.writestr('[Content_Types].xml', '<Types/>')
    for file in (broken, half, work/'absent.xlsx'):
        r = subprocess.run([sys.executable, str(TOOL), str(html), str(file), str(work/f'{file.stem}-out.xlsx'), str(work/'lists.json')], capture_output=True, text=True); assert r.returncode == 2 and 'not a readable' in r.stdout and not r.stderr, (file.name, r)
    # equipment under the wrong stage, or in the wrong casting cell; a subtotal and a placeholder are never entries of the page
    turn = lambda rows, at, new: [new if i == at else r for i, r in enumerate(rows)]; m = whole['Machines']; last = max(i for i, r in enumerate(m) if r[0] == 'GDC')
    code, said, found = run(html, {**whole, 'Machines': m[:last] + m[last+1:] + [('MC', m[last][1])]}, work, 'wrong stage'); assert code == 1 and found[0][:5] == ['Under another stage', 'MC', m[last][1], 'GDC', m[last][1]], found
    cells = whole['Cells']; code, said, found = run(html, {**whole, 'Cells': turn(cells, 0, (cells[0][0], 'SYN-CELL-X'))}, work, 'wrong cell'); assert (code, [f[0] for f in found]) == (1, ['In another cell']), found
    for word in ('Total', 'NEW'): code, said, found = run(html, {**whole, M: whole[M] + [('SYN-B', word)]}, work, word); assert (code, [f[0] for f in found]) == (1, ['Missing from the page']), word
    inside = Path(__file__).with_name('never.xlsx'); assert run(html, same, work, 'in git', inside)[0] == 2 and not inside.exists()
    print('PASS missing, extra, renamed, reordered and repeated entries in models, operations, machines and all six defect lists; each of the 14 lists left out, hidden, filtered, folded or without width, errors, ids and wrong equipment; a list that was not compared is never a success; names stay out of the log')


if __name__ == '__main__':
    with TemporaryDirectory() as temp: test(Path(sys.argv[1]), Path(temp))
