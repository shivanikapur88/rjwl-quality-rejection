"""R127: works every figure of the synthetic month out again from its plain bookings and compares each output with it.
The bookings and files come from RegisterR127ExamplesTests (R127_EXAMPLES_DIR). LibreOffice recalculates every workbook first, so a stored
result is never compared with itself. The PDFs are printed by the practice page.
python r127_reconcile.py EXAMPLES_DIR KIT_DIR [RESULT.json]    (KIT_DIR: a built practice kit, for its page)"""
import csv, json, re, shutil, subprocess, sys
from collections import defaultdict
from decimal import Decimal, ROUND_HALF_UP
from pathlib import Path
import fitz, openpyxl

here, src, kit = Path(__file__).parent, Path(sys.argv[1]).resolve(), Path(sys.argv[2]).resolve()
checks, bad = defaultdict(int), []
def same(where, got, want):
    checks[where.split(':')[0]] += 1
    if isinstance(got, float) and isinstance(want, (int, float, Decimal)): ok = abs(got - float(want)) < 1e-9
    else: ok = got == want
    if not ok: bad.append(f'{where}: shows {got!r}, expected {want!r}')

# ---- the second calculation: bookings in force, corrections applied in the order of their approval
rows = list(csv.DictReader(open(src / 'bookings.csv', encoding='utf-8')))
def in_force(until=None):
    approved = sorted((r for r in rows if r['status'] == 'Approved' and (until is None or r['approved_utc'] <= until)), key=lambda r: r['approved_utc'])
    live = {r['booking']: r for r in approved if not r['corrects']}
    for r in approved:
        if r['corrects']:
            if r['removes']: live.pop(r['corrects'], None)
            elif r['corrects'] in live: live[r['corrects']] = {**r, 'day': live[r['corrects']]['day'], 'shift': live[r['corrects']]['shift']}
    return list(live.values())
def figures(facts):
    n = lambda **k: sum(int(r['quantity']) for r in facts if r['kind'] == 'Rejection' and all(r[a] == b for a, b in k.items()))
    made = lambda stage: (lambda c: sum(int(r['produced']) for r in c) if c and all(r['produced'] for r in c) else None)([r for r in facts if r['kind'] == 'Production' and r['stage'] == stage])
    cast, gross = made('GDC'), made('MC'); warm, defects, po = n(category='WarmUp'), n(category='Casting', stage='GDC'), n(category='Casting', stage='PO')
    setting, mr = n(category='Setting'), n(category='MR'); mc, pt, fi = (n(category='CRAM', stage=s) for s in ('MC', 'PT', 'FI'))
    actual = None if gross is None or setting > gross or (setting == gross and gross > 0) else gross - setting
    return dict(cast=cast, gross=gross, warm=warm, defects=defects, po=po, setting=setting, actual=actual, mr=mr, mc=mc, pt=pt, fi=fi,
                gdc=warm + defects, cr=warm + defects + po, cram=mc + pt + fi, plant=warm + defects + po + mr + mc + pt + fi)
def fraction(q, made): return Decimal(q) / Decimal(made) if made else None
def percent(q, made): f = fraction(q, made); return None if f is None else float((f * 100).quantize(Decimal('0.01'), ROUND_HALF_UP))
MEASURES = {'GDC rejection': ('gdc', 'cast'), 'Post Operations rejection': ('po', 'cast'), 'Consolidated CR': ('cr', 'cast'), 'Actual MR': ('mr', 'actual'), 'Machine Shop CRAM': ('mc', 'actual'),
            'PT rejection': ('pt', 'actual'), 'FI rejection': ('fi', 'actual'), 'Overall CRAM': ('cram', 'actual'), 'Plant rejection': ('plant', 'cast')}
CASTING = ['Bore B/H', 'Spoke B.H', 'Rim Non Filling', 'Hub Non Filling', 'Pin Deep', 'CI Ring Crack', 'Hub Crack', 'Spoke Crack', 'Spk Non-Filling', 'Spoke Bend', 'Cold Shot', 'Gate Broken', 'Hub Bend', 'Riser Cut', 'Gas Block', 'Casting Jam', 'Hub B/H',
           'CI Ring Shift', 'CI Ring Flash', 'Rim Bend/Casting bend', 'Dent', 'Shrinkage', 'Side Mould M/M', 'Riser Non Filling', 'Sand Drop', 'Engraving Not Visible', 'Others']   # the plant's columns F to AF
now, day = in_force(), '2036-09-29'; days = sorted({r['day'] for r in now}); before = in_force('2036-09-30T00:30:00')

# ---- LibreOffice works every formula out again
work = src / 'recalculated'; shutil.rmtree(work, ignore_errors=True); work.mkdir()
names = ['Monthly-Management-Report', 'Daily-Management-Report', 'DPR-new-layout', 'DPR-earlier-layout']
from office import recalculate; recalculate([src / f'{n}.xlsx' for n in names], work)
books = {n: openpyxl.load_workbook(work / f'{n}.xlsx', data_only=True) for n in names}

def tables(report): return {x['name']: x for t in report['tables'] for x in [t, *t['breakdown']]}
def sheet_rows(book, table):
    """The rows of a report table in the workbook, found by its heading row (a part may stand below another table)."""
    n = len(table['columns'])
    for s in book.worksheets:
        grid = [tuple(r) for r in s.iter_rows(values_only=True)]
        for i, r in enumerate(grid):
            if r[:n] == tuple(table['columns']) and grid[i + 1:i + 2] and list(grid[i + 1][:n]) == [None if v == '' else v for v in table['rows'][0]]: return [list(x[:n]) for x in grid[i + 1:i + 1 + len(table['rows'])]]
    return None
def printed(name, report):
    """The page prints this report, complete and as the summary. The text of both, without spaces."""
    page = work / name; page.mkdir()
    for f in ('demo.json', 'Machine-master-blank.xlsx', 'Worked-shift.xlsx'): shutil.copy(kit / f, page)
    shutil.copy(src / f'{name}.xlsx', page / 'Management-review.xlsx'); (page / 'report.json').write_text(json.dumps(report), encoding='utf-8')
    subprocess.run([sys.executable, str(here / 'build.py'), str(page)], check=True, stdout=subprocess.DEVNULL)
    text = []
    for kind, made, kept in ((None, 'Management-review', f'{name}-complete'), ('summary', 'Summary', name)):
        subprocess.run(['node', str(here / 'print.cjs'), str(page), report.get('day') or report['month'], *([kind] if kind else [])], check=True, stdout=subprocess.DEVNULL)
        shutil.copy(page / f'{made}.pdf', src / f'{kept}.pdf'); pdf = fitz.open(src / f'{kept}.pdf'); text.append(re.sub(r'\s+', '', ''.join(p.get_text() for p in pdf)))
        # a page is used: nothing but the last page of a section list may be mostly blank
        empty = [i + 1 for i, p in enumerate(pdf) if i + 1 < len(pdf) and max((w[3] for w in p.get_text('words') if w[3] < p.rect.height - 45), default=0) < p.rect.height * .4]
        # figures stay whole, and nothing leaves the page
        cut = [i + 1 for i, p in enumerate(pdf) if any(re.fullmatch(r'\d+%|\.\d+%?|\d+\.', w[4]) and w[4] != '80%' for w in p.get_text('words')) or any(w[2] > p.rect.width - 20 for w in p.get_text('words'))]
        same(f'{name}, pages: {kept} with a broken figure or text past the edge', cut, [])
        # R128 (D3): a date and a booking number stand on one line, every page is numbered, no section heading ends a page, and the last page is used
        one = re.compile(r'\d{4}-\d\d-\d\d|[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}'); part = re.compile(r'\d{4}-\d\d-|\d{4}-\d\d-\d|[0-9a-f]{8}-[0-9a-f-]*|([0-9a-f]{4}-){2,}[0-9a-f]*')
        words = [(i + 1, w[4]) for i, p in enumerate(pdf) for w in p.get_text('words')]
        same(f'{name}, pages: {kept} with a date or booking number on two lines', [x for x in words if part.fullmatch(x[1]) and not one.fullmatch(x[1])][:5], [])
        same(f'{name}, pages: {kept}, bookings in it whole', kind is not None or any(len(w) == 36 and one.fullmatch(w) for _, w in words), True)
        foot = [re.sub(r'\s', '', p.get_text(clip=(p.rect.width - 120, p.rect.height - 36, p.rect.width, p.rect.height))) for p in pdf]; same(f'{name}, pages: {kept} numbered', foot, [f'{i + 1}/{len(pdf)}' for i in range(len(pdf))])
        # R132. The baseline and row-count notes are regular 9.5 pt body text.
        # Preserve the 10 pt ceiling and catch smaller bold headings too.
        lines = [[(l['bbox'][3], max(s['size'] for s in l['spans']), any(s['flags'] & 16 for s in l['spans'])) for b in p.get_text('dict')['blocks'] for l in b.get('lines', []) if l['bbox'][3] < p.rect.height - 32] for p in pdf]
        same(f'{name}, pages: {kept} that end with a heading', [i + 1 for i, l in enumerate(lines[:-1]) if l and (max(l)[1] > 10 or (max(l)[1] > 9.3 and max(l)[2]))], []); same(f'{name}, pages: {kept}, rows on the last page', len({round(y) for y, _, bold in lines[-1]}) >= 8, True)
        print(f'  {kept}: {len(pdf)} pages, less than 40% used: {empty}'); same(f'{name}, pages: {kept} mostly blank', len(empty) <= max(1, len(pdf) // 25), True)
    return text

for name, file, facts, was in (('Monthly-Management-Report', 'monthly', now, before), ('Daily-Management-Report', 'daily', [r for r in now if r['day'] == day], [r for r in before if r['day'] == day])):
    report = json.loads((src / f'{file}.json').read_text(encoding='utf-8')); t = tables(report); pdf, brief = printed(name, report); q, b = figures(facts), figures(was)
    line = {r[1]: r for r in t['Stage-wise calculation']['rows']}; stored = {r[1]: r for r in sheet_rows(books[name], t['Stage-wise calculation']) or []}
    for key, value in (('Casting production', q['cast']), ('Warm-up', q['warm']), ('Casting defects', q['defects']), ('Gross production', q['gross']), ('Setting', q['setting']), ('Actual production', q['actual']), ('MR including setting', q['mr'] + q['setting'])):
        same(f'{file} report, server: {key}', line[key][2], value); same(f'{file} report, Excel after recalculation: {key}', stored[key][2], value)
    show = lambda v: '—' if v is None else str(v)
    for key, (top, base) in MEASURES.items():
        want = [q[top], q[base], percent(q[top], q[base])]
        same(f'{file} report, server: {key}', line[key][2:5], want); same(f'{file} report, Excel after recalculation: {key}', stored[key][2:5], want)
        text = re.sub(r'\s+', '', f"{key}{show(want[0])}{show(want[1])}{'—' if want[2] is None else format(want[2], '.2f') + '%'}")
        same(f'{file} report, printed page: {key}', text in pdf, True); same(f'{file} report, printed summary: {key}', text in brief, True)
    moved = {r[0]: r for r in t['Official figures: reported and revised']['rows']}
    for key, (top, base) in MEASURES.items(): same(f'{file} report, adjustments: {key}', moved[key][1:8], [b[top], q[top] - b[top], q[top], b[base], q[base], percent(b[top], b[base]), percent(q[top], q[base])])
    # every group of both group tables, and what each group adds up to
    # who made it: the model of the booking, its customer, the stage it was found at and so on
    of = {'Day': lambda r: r['day'], 'Shift': lambda r: r['shift'], 'Day and shift': lambda r: r['day'] + ' ' + r['shift'], 'Model': lambda r: r['model'],
          'Customer': lambda r: 'DEMO CUSTOMER ' + ('NORTH' if r['model'][-1:] in 'BD' else 'SOUTH') if r['model'] else ''}
    for table, cells in (('Casting and plant rejection by group', lambda g: [g['cast'], g['warm'], g['defects'], g['po'], g['cr'], percent(g['cr'], g['cast']), g['mr'], g['cram'], g['plant'], percent(g['plant'], g['cast'])]),
                         ('Machining and CRAM by group', lambda g: [g['gross'], g['setting'], g['actual'], g['mr'], percent(g['mr'], g['actual']), g['mc'], g['pt'], g['fi'], g['cram'], percent(g['cram'], g['actual'])])):
        body = t[table]['rows']; excel = sheet_rows(books[name], t[table]) or []
        same(f'{file} report, Excel after recalculation: {table}, rows', len(excel), len(body))
        seen = defaultdict(set)
        for r, x in zip(body, excel):
            same(f'{file} report, Excel after recalculation: {table}, {r[1]}', [None if v == '' else v for v in x[:-1]], r[:-1])
            if r[0] not in of: bad.append(f'{table}: no second calculation for the group {r[0]}'); continue
            seen[r[0]].add(r[1]); same(f'{file} report, groups: {table}, {r[0]} {r[1]}', r[2:-1], cells(figures([f for f in facts if of[r[0]](f) == r[1]])))
        for g, f in of.items(): same(f'{file} report, groups: {table}, every {g}', seen[g] >= {f(r) for r in facts if f(r) and r['kind'] == 'Rejection'}, True)
    # the cavity sheet: live sums of its own cells
    die = books[name]['Die-wise layout']; body = [r for r in die.iter_rows(min_row=7, values_only=True) if r[0]]
    for r in body[:-1]:
        mine = figures([f for f in facts if f['model'] == r[0] and f['cavity'] == r[1]])
        if mine['cast'] is None and r[2] in (None, ''): same(f'{file} report, cavity sheet: {r[0]} {r[1]} without a count', r[68] in (None, ''), True)
        else: same(f'{file} report, cavity sheet: {r[0]} {r[1]} production', r[2], mine['cast'])
        same(f'{file} report, cavity sheet: {r[0]} {r[1]}', (r[31], r[66], r[67]), (mine['cr'], mine['cram'], mine['cr'] + mine['cram']))
        if mine['cast']: same(f'{file} report, cavity sheet: {r[0]} {r[1]} rate', float(r[68]), float(fraction(mine['cr'] + mine['cram'], mine['cast'])))
    same(f'{file} report, cavity sheet: total', body[-1][67], q['cr'] + q['cram'])
    # every defect in the plant's own column of its block, found by name; the plant's order stands whatever was recorded
    heads = [str(c.value or '') for c in die[6]]; same(f'{file} report, cavity sheet: columns', heads[3:31], ['Warm-up shots', *CASTING]); same(f'{file} report, cavity sheet: columns after machining', len([h for h in heads[32:66] if h]), 34)
    for lo, hi, category in ((3, 31, 'Casting'), (32, 66, 'CRAM')):
        for defect in sorted({f['defect'] for f in facts if f['category'] == category}):
            same(f'{file} report, cavity sheet: {category}, {defect}', body[-1][lo + [h.upper() for h in heads[lo:hi]].index(defect.upper())], sum(int(f['quantity']) for f in facts if f['category'] == category and f['defect'] == defect))
    same(f'{file} report, printed page: broken values', bool(re.search(r'NaN|undefined|Infinity|\[object', pdf + brief)), False)

# ---- the DPR in both layouts: every day, every figure, every total
for name, first in (('DPR-new-layout', 46), ('DPR-earlier-layout', 41)):
    book, s = books[name], books[name]['Rej. Trends']; new = first == 46; number = lambda v: None if v in (None, '') else v
    trend = {r[0].strftime('%Y-%m-%d'): r for r in s.iter_rows(min_row=first, max_row=first + 30, values_only=True) if hasattr(r[0], 'strftime')}
    same(f'{name}: the days of the month found on the sheet', sorted(trend), [f'2036-09-{d:02}' for d in range(1, 31)])
    for d in sorted(trend):
        g, r = figures([f for f in now if f['day'] == d]), trend[d]
        if d not in days: same(f'{name}: {d} has no entries', [number(r[c]) for c in (1, 2, 6, 7, 10)], [None] * 5); continue
        same(f'{name}: {d}', [number(r[c]) for c in (1, 6)], [g['cast'], g['actual']])
        same(f'{name}: {d} rejects', [number(r[c]) or 0 for c in (2, 7, 10, 17)], [g['cr'], g['mr'], g['cram'], g['warm']])
        if new:
            same(f'{name}: {d} setting and total', [number(r[18]) or 0, number(r[19]) or 0], [g['setting'], g['plant']])
            for c, top, base in ((3, 'cr', 'cast'), (8, 'mr', 'actual'), (11, 'cram', 'actual'), (13, 'plant', 'cast')):
                want = fraction(g[top], g[base]); got = number(r[c]); same(f'{name}: {d} rate in column {c + 1}', got if got is None else float(got), want if want is None else float(want))
    if new:
        r = [c.value for c in next(s.iter_rows(min_row=76, max_row=76))]; g = figures(now); same(f'{name}: total row', [r[c] for c in (0, 1, 2, 6, 7, 10, 17, 18, 19)], ['Total', g['cast'], g['cr'], g['actual'], g['mr'], g['cram'], g['warm'], g['setting'], g['plant']])
        for c, top, base in ((3, 'cr', 'cast'), (8, 'mr', 'actual'), (11, 'cram', 'actual'), (13, 'plant', 'cast')): same(f'{name}: total rate in column {c + 1}', float(r[c]), float(fraction(g[top], g[base])))
    # the stage sheets, defect by defect
    for sheet, stages, category in (('GDC Stage', ('GDC',) if new else ('GDC', 'PO'), 'Casting'), *([('Post Operation', ('PO',), 'Casting'), ('CRAM+PT+FI', ('MC', 'PT', 'FI'), 'CRAM')] if new else []), ('Machine shop MR', ('MC',), 'MR'), ('Machine shop CRAM', ('MC',), 'CRAM'), ('PT', ('PT',), 'CRAM'), ('FI', ('FI',), 'CRAM')):
        w = book[sheet]; heads = [c.value for c in w[3]]
        for defect in sorted({r['defect'] for r in now if r['category'] == category and r['stage'] in stages}):
            c = [str(h or '').upper() for h in heads].index(defect.upper()) + 1; got = sum(v for (v,) in w.iter_rows(min_row=5, min_col=c, max_col=c, values_only=True) if isinstance(v, (int, float)))
            same(f'{name}: {sheet}, {defect}', got, sum(int(r['quantity']) for r in now if r['category'] == category and r['stage'] in stages and r['defect'] == defect))
        if not new: continue
        # the plant's column order, and the rates and totals of the sheet: machining with the setting wheels in column D, taken out for the rate
        if category == 'Casting': same(f'{name}: {sheet}, columns', heads[5:32], CASTING)
        qty = heads.index('Rej. Qty'); kinds = (category, 'WarmUp') if sheet == 'GDC Stage' else (category,)
        for r in w.iter_rows(min_row=5, max_row=1213, values_only=True):
            if not r[2]: continue
            mine = [f for f in now if f['day'] == r[0].strftime('%Y-%m-%d') and (f['model'] or '(no model)') == r[2]]; g = figures(mine)
            lost = sum(int(f['quantity']) for f in mine if f['category'] in kinds and f['stage'] in stages); known = g['gross'] is not None and (g['setting'] <= g['gross'] or g['gross'] == 0)   # nothing left after setting, or a stopped day: a count of 0, and no rate
            base = g['cast'] if category == 'Casting' else max(0, g['gross'] - g['setting']) if known else None
            same(f'{name}: {sheet}, {r[2]} {r[0]:%d %b}', (r[qty], number(r[3])), (lost, g['gross'] if sheet == 'Machine shop MR' else base)); rate = number(r[qty + 1]); want = fraction(lost, base)
            same(f'{name}: {sheet}, {r[2]} {r[0]:%d %b} rate', rate if rate is None else float(rate), want if want is None else float(want))
        same(f'{name}: {sheet}, total', w.cell(4, qty + 1).value or 0, sum(int(f['quantity']) for f in now if f['category'] in kinds and f['stage'] in stages))
# an output that was read only in part must not pass on the strength of the others
LEAST = {'monthly report, server': 14, 'monthly report, Excel after recalculation': 100, 'monthly report, groups': 60, 'monthly report, cavity sheet': 20, 'monthly report, printed page': 9, 'monthly report, printed summary': 9,
         'daily report, server': 14, 'daily report, Excel after recalculation': 20, 'daily report, groups': 15, 'daily report, cavity sheet': 15, 'daily report, printed page': 9, 'daily report, printed summary': 9, 'DPR-new-layout': 1100, 'DPR-earlier-layout': 70}
for k, n in LEAST.items():
    if checks[k] < n: bad.append(f'{k}: only {checks[k]} figures were compared, expected at least {n}')
result = {'comparisons': sum(checks.values()), 'differences': len(bad), 'by output': dict(checks), 'first differences': bad[:40]}
if len(sys.argv) > 3: Path(sys.argv[3]).write_text(json.dumps(result, indent=1), encoding='utf-8')
for k, v in checks.items(): print(f'  {k}: {v} compared')
print(*('FAIL ' + b for b in bad[:40]), f"{result['comparisons']} figures worked out again from {len(rows)} bookings and compared: {len(bad)} differences", sep='\n')
sys.exit(1 if bad or result['comparisons'] < 600 else 0)
