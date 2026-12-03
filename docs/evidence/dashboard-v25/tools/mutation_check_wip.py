"""Dashboard v25 mutation check for the WIP card and importer: each mutant undoes one fix; the matching suite must then FAIL.
Usage: mutation_check_wip.py <page source> <tables dir> <harness dir> <work dir> <wip workbook dir> <blob dir> <tools dir>"""
import json, os, shutil, subprocess, sys
src_page, tables, harness, work, wbdir, blobs, tools = sys.argv[1:8]
page = open(src_page).read(); parser = open(os.path.join(tools, 'parse_wip.py')).read()
CARD = [
  ('C1 partial total shown without its blank models', "if (!blank) return { t: RJ.int(sum) };", "return { t: RJ.int(sum) };"),
  ('C2 two counts on one date added together', "if (times.length > 1) return { t: `${times.length} counts`,", "if (false) return { t: `${times.length} counts`,"),
  ('C3 blank and zero models dropped from the detail', "const models = [...new Map(mine.map((x) => [x.customer_group + '|' + x.model, x])).values()];", "const models = [...new Map(mine.filter((x) => +x.qty > 0).map((x) => [x.customer_group + '|' + x.model, x])).values()];"),
  ('C4 "not counted" left as an empty cell', "if (!own.length) return { t: 'Not counted', c: 'rj-nocount',", "if (!own.length) return { t: '', c: 'rj-nocount',"),
  ('C5 the separate-counts line not shown', "el.textContent = wipData() ? 'Separate stock counts", "el.textContent = false ? 'Separate stock counts"),
  ('C6 a load error read as "none published"', "s.status === 'error' ? 'Stock counts could not be loaded.' : ", ""),
]
IMP = [
  ('I1 stage headings not checked', "    if bad_head: problems.append('unfamiliar or missing stage heading: ' + ', '.join(bad_head)); continue\n", "", 'swap'),
  ('I2 machining headings not checked', "    if cats != MC_CATS:", "    if False:", 'rename'),
  ('I3 a second count of a side and date accepted', "    if (side, date) in seen: problems.append(", "    if False: problems.append(", 'dupe'),
  ('I4 customer TOTAL rows not checked', "            for k, lab in enumerate(['before shot blasting', 'shot blasting OK', 'total']): check(f'{date} {ws.title} row {i} TOTAL, {lab}', vals[k], block[k])\n", "", 'subtotal'),
  ('I5 SUB TOTAL rows not checked', "            for k, lab in enumerate(['before shot blasting', 'shot blasting OK', 'total']): check(f'{date} {ws.title} row {i} SUB TOTAL, {lab}', vals[k], since_sub[k])\n", "", 'subsum'),
  ('I6 a missing grand total accepted', "    if not grand: problems.append(f'{ws.title}: no grand total (G.total) row')\n", "", 'nogrand'),
  ('I7 half wheels accepted', "    if num(v) is not None and v >= 0 and float(v).is_integer(): return int(v)", "    if num(v) is not None and v >= 0: return int(v)", 'half_silent'),
  ('I8 output written before the checks', "if bad or problems:\n    print('Nothing written; the last accepted wip_snapshots.csv is kept.'); sys.exit(1)", "if False: pass", 'ht'),
]
res = []
def card_ok(text):
    d = os.path.join(work, 'tables'); shutil.rmtree(d, ignore_errors=True); shutil.copytree(tables, d); open(os.path.join(d, 'index.html'), 'w').write(text)
    r = subprocess.run(['node', os.path.join(harness, 'v25wip.js'), d, os.path.join(wbdir, 'good/out/wip_snapshots.csv'), os.path.join(wbdir, 'partial/out/wip_snapshots.csv'), os.path.join(work, 'w'), harness, blobs], capture_output=True, text=True)
    try: return json.loads(r.stdout)['all']
    except Exception: return False
def imp_ok(text, case):
    """The importer must refuse the defect and keep the previous output; for 'half_silent' it must refuse half wheels even when
    the sheet totals are written as the rounded-down sums (so only the whole-number rule can catch them)."""
    p = os.path.join(work, 'parse_wip_mut.py'); open(p, 'w').write(text); wbd = os.path.join(wbdir, 'half' if case == 'half_silent' else case)
    outd = os.path.join(work, 'imp_' + case); shutil.rmtree(outd, ignore_errors=True); os.makedirs(outd); open(os.path.join(outd, 'wip_snapshots.csv'), 'w').write('keep')
    if case == 'half_silent':
        import openpyxl
        wb = openpyxl.load_workbook(os.path.join(wbd, 'MC_WIP_synthetic.xlsx')); ws = wb.active
        for row in ws.iter_rows():
            for c in row:
                if isinstance(c.value, float) and not c.value.is_integer(): c.value = c.value   # half wheels stay
        # rewrite the 23 Sep M/C TOTAL and four-column total as the sums of the whole parts (what int() would give)
        col = [c.column for c in ws[1] if c.value and str(c.value).startswith('23.09')][0]
        tr = [c.row for c in ws['A'] if str(c.value or '').startswith('TOTAL')][0]
        ws.cell(tr, col).value = sum(int(ws.cell(r, col).value or 0) for r in range(3, tr)); ws.cell(tr + 1, col).value = sum(ws.cell(tr, col + k).value for k in range(4))
        wbd = os.path.join(work, 'half_silent'); os.makedirs(wbd, exist_ok=True); shutil.copy(os.path.join(wbdir, 'half', 'HT_WIP_synthetic.xlsx'), wbd); wb.save(os.path.join(wbd, 'MC_WIP_synthetic.xlsx'))
    r = subprocess.run(['python3', '-I', p, os.path.join(wbd, 'HT_WIP_synthetic.xlsx'), os.path.join(wbd, 'MC_WIP_synthetic.xlsx'), outd], capture_output=True, text=True)
    return r.returncode == 1 and open(os.path.join(outd, 'wip_snapshots.csv')).read() == 'keep'
res.append({'mutant': 'none', 'card': card_ok(page), 'importer': {c: imp_ok(parser, c) for c in ['swap', 'rename', 'dupe', 'subtotal', 'subsum', 'nogrand', 'half_silent', 'ht']}})
for n, a, b in CARD: assert page.count(a) == 1, n; ok = card_ok(page.replace(a, b)); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok})
for n, a, b, case in IMP: assert parser.count(a) == 1, n; ok = imp_ok(parser.replace(a, b), case); res.append({'mutant': n, 'suite_passes': ok, 'detected': not ok})
print(json.dumps(res, indent=1))
