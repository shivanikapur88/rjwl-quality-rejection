"""The comparison of private_package_check.py, with invented lists only. Usage: private_package_test.py KIT_FOLDER"""
import json
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory
from openpyxl import Workbook, load_workbook
from private_package_check import COLUMNS, page

TOOL = Path(__file__).with_name('private_package_check.py')


def run(html, lists, work, name, target=None):
    book = Workbook(); book.remove(book.active)
    for sheet, rows in lists.items():
        s = book.create_sheet(sheet); s.append(COLUMNS[sheet])
        for r in rows:
            s.append(r)
            for c in s[s.max_row]:
                if c.data_type == 'f': c.data_type = 's'
    book.save(work/f'{name}.xlsx'); out = target or work/f'{name}-result.xlsx'
    r = subprocess.run([sys.executable, str(TOOL), str(html), str(work/f'{name}.xlsx'), str(out)], capture_output=True, text=True)
    found = [[c.value for c in row] for s in load_workbook(out) for row in list(s.rows)[1:]] if r.returncode < 2 else []
    return r.returncode, r.stdout, found


def test(kit, work):
    source = kit/'01-TRY-IN-BROWSER.html'; text = source.read_text(encoding='utf-8'); start = text.index('const data=') + 11
    data, end = json.JSONDecoder().raw_decode(text, start)
    data['models'] = [dict(modelName=m, dies=[dict(cavityNo=c) for c in cs]) for m, cs in (('SYN-A', ['01', '02', '03']), ('SYN-B', ['1', '=1+1']))]
    data['suppliedDefects'] = {'GDC': ['SYN crack', 'SYN run', 'SYN run (SYN flat)'], 'PO': ['SYN crack']}
    html = work/'page.html'; html.write_text(text[:start] + json.dumps(data) + text[end:], encoding='utf-8')
    same = page(html); assert all(same.values()) and len({r[0] for r in same['Operations']}) >= 5
    code, said, found = run(html, same, work, 'same'); assert (code, found) == (0, []), said
    assert 'SYN' not in said and said.count('The same names in the same order') == 4   # counts only on the screen

    def one(name, sheet, change, *expected):
        lists = {k: list(v) for k, v in same.items()}; change(lists[sheet]); code, said, found = run(html, lists, work, name)
        kinds = sorted(f[0] for f in found); assert (code, kinds) == (1, sorted(expected)), (name, said, found)
        assert not any(e in said for r in same[sheet] for e in r if len(e) > 6), name
        return found
    M, O, D = 'Models', 'Operations', 'Defects'
    f = one('missing', M, lambda r: r.insert(3, ('SYN-A', '04')), 'Missing from the page'); assert f[0][1:3] == ['SYN-A', '04']
    one('extra', M, lambda r: r.pop(2), 'Only on the page')
    f = one('spelling', M, lambda r: r.__setitem__(1, ('syn a', '02')), 'Written differently'); assert f[0][1:] == ['syn a', '02', 'SYN-A', '02']
    one('zeros are not a spelling', M, lambda r: r.__setitem__(3, ('SYN-B', '01')), 'Possibly renamed')
    one('order of cavities', M, lambda r: r.__setitem__(slice(0, 2), r[1::-1]), 'In another order', 'In another order')
    one('order of models', M, lambda r: r.__setitem__(slice(0, 5), r[3:5]+r[:3]), 'List in another order', 'List in another order')
    one('twice', M, lambda r: r.append(r[0]), 'Listed twice in the reference')
    f = one('renamed defect', D, lambda r: r.__setitem__(1, ('GDC', 'SYN out')), 'Possibly renamed'); assert f[0][1:] == ['GDC', 'SYN out', 'GDC', 'SYN run']
    # a name with a qualifier is another name: never taken as the shorter one
    one('qualifier', D, lambda r: r.pop(2), 'Only on the page')
    key = next(k for k in dict.fromkeys(r[:2] for r in same[O]) if sum(r[:2] == k for r in same[O]) > 2); at = next(i for i, r in enumerate(same[O]) if r[:2] == key)
    one('order of causes', O, lambda r: r.__setitem__(slice(at, at+2), r[at:at+2][::-1]), 'In another order', 'In another order')
    one('missing cause', O, lambda r: r.insert(at+1, (*key, 'SYN new cause')), 'Missing from the page')
    # several faults at once are all reported
    def many(r): r[0], r[1] = r[1], r[0]; r.insert(3, ('SYN-A', '04')); r.pop()
    one('several', M, many, 'In another order', 'In another order', 'Missing from the page', 'Only on the page')
    code, said, _ = run(html, {M: same[M]}, work, 'one sheet'); assert code == 0 and said.count('not compared') == 3
    # a comparison that could compare nothing is never a pass
    for name, lists in (('empty', {M: []}), ('blank name', {M: [('SYN-A', None)]})): assert run(html, lists, work, name)[0] == 2, name
    assert run(html, same, work, 'exists', work/'same-result.xlsx')[0] == 2                                  # nothing is overwritten
    inside = Path(__file__).with_name('never.xlsx'); assert run(html, same, work, 'in git', inside)[0] == 2 and not inside.exists()
    print('PASS missing, extra, renamed, reordered and repeated entries in models, operations and defects; names stay out of the log')


if __name__ == '__main__':
    with TemporaryDirectory() as temp: test(Path(sys.argv[1]), Path(temp))
