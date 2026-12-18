"""Create an internal-only copy of the offline practice page outside Git."""
import json
from datetime import date
from collections import Counter
import os
import sys
from pathlib import Path
from openpyxl import load_workbook


def bind_cells(page):
    # Apply to the embedded practice script only. Refuse a changed template
    # before publishing a page with a partial roster or missing Save check.
    def replace(old, new, expected=1):
        nonlocal page
        if page.count(old) != expected:
            raise ValueError("Recheck private cell controls against the practice template")
        page = page.replace(old, new)

    replace("const machinePick = (legend)", """const cellMachines = () =>
      !isGdc || !v.castingCell ? machines : machines.filter(m => m.reviewCell === v.castingCell);
    function changeCell(event) {
      v.castingCell = event.target.value;
      if (!cellMachines().some(m => m.id === v.machineId)) v.machineId = null;
      draw();
    }
    const machinePick = (legend)""")
    replace("shortcuts('machineId',machines,", "shortcuts('machineId',cellMachines(),")
    replace("'machineId', machines.map(m => ({ value: m.id", "'machineId', cellMachines().map(m => ({ value: m.id")
    replace("onchange:e=>{v.castingCell=e.target.value;}", "onchange:changeCell", 2)
    replace("if (!kept && S.ctx.dailyCells?.length", """if (p.machineId && !machines.some(m => m.id === p.machineId && m.reviewCell === p.castingCell))
        return 'Check the daily cell, machine, model and cavity combination.';
      if (!kept && S.ctx.dailyCells?.length""")
    return page


def build(kit, staged, output):
    if output.suffix != '.html' or any((p/'.git'/'HEAD').exists() or (p/'.git').is_file() for p in output.resolve().parents):
        raise ValueError("Use a new private HTML file outside source control")
    if kit.resolve() in output.resolve().parents:
        raise ValueError("Keep the private copy separate from the synthetic kit")
    book = load_workbook(staged, read_only=True, keep_links=False)
    models = {}
    for number, (customer, name, cavity, _) in enumerate(list(book['Model cavities'].values)[2:], 1):
        key = ' '.join(str(name).upper().split())
        model = models.setdefault(key, dict(id=1000+len(models), modelName=name, customer=customer,
                                             isActive=True, dies=[]))
        model['dies'].append(dict(id=number+1000, modelId=model['id'], cavityNo=str(cavity), isActive=True))
    page = (kit/'01-TRY-IN-BROWSER.html').read_text()
    if "practiceReports.getItem('practice.used." in page or 'sam87-practice-draft-claims' not in page:
        raise ValueError('Rebuild the practice template before creating a private review')
    page = page.replace('practice.used.', 'private104.practice.used.')
    start = page.index('const data=') + len('const data=')
    fixture, end = json.JSONDecoder().raw_decode(page, start)
    if not fixture['context']['synthetic']:
        raise ValueError('Only local practice is supported')
    fixture['models'] = list(models.values())
    day = date.fromisoformat(fixture['context']['date'])
    counts = Counter()
    cells = {}
    rows = list(book['Machines'].values)[2:]
    def text(v):
        return str(v or '').strip().upper()
    for st in fixture['stations']:
        if st['stage'] not in ('GDC','MC'):
            continue
        st['machines'] = []
        for i, row in enumerate(rows, 1):
            if row[0] != st['stage']:
                continue
            start_on, end_on = [date.fromisoformat(str(v)[:10]) if v else None for v in row[9:11]]
            if start_on and end_on and start_on > end_on:
                raise ValueError(f'Invalid service interval on staged row {i+2}')
            if not text(row[3]):
                counts['missing number'] += 1
            elif text(row[8]) not in ('', 'TRUE','ACTIVE','YES','1'):
                counts['inactive or unknown status'] += 1
            elif start_on and start_on > day or end_on and end_on < day:
                counts['outside service dates'] += 1
            elif text(row[6]) and text(row[6]) != text(st['code']):
                counts['other station'] += 1
            else:
                machine = dict(id=10000+i, code=str(row[3]), name=str(row[11] or row[2] or row[0]))
                if st['stage'] == 'GDC':
                    if row[2] is None or not str(row[2]).strip():
                        raise ValueError(f"Missing casting cell at equipment row {row[4]}")
                    cell = str(row[2]).strip()
                    if cells.setdefault(cell.casefold(), cell) != cell:
                        raise ValueError(f"Ambiguous casting cell at equipment row {row[4]}")
                    machine['reviewCell'] = cell
                st['machines'].append(machine)
                counts[st['stage']] += 1
    if not models or not counts['GDC'] or not counts['MC']:
        raise ValueError('Review the staged master before building the private sample')
    fixture['reviewCells'] = list(cells.values())
    # Only transform the template. Never replace text inside a machine or model.
    page = page[:start] + 'PRIVATE_DATA_PLACEHOLDER' + page[end:]
    # A separate browser storage namespace avoids mixing private and sample drafts.
    if 'castingCells:data.reviewCells' not in page or 'm.reviewCell===v.castingCell' not in page:
        raise ValueError('Rebuild the R106 practice template with cell validation')
    page = bind_cells(page)
    page = page.replace('s87.qr.', 'private104.qr.').replace('sam87-practice-', 'private104-practice-')
    root = Path(__file__).parent
    anchor = '// Practice-only rosters.'
    if page.count(anchor) != 1:
        raise ValueError('Unexpected practice template')
    page = page.replace('<body>', '<body>' + (root/'private_review.html').read_text(),1)
    page = page.replace(anchor,(root/'private_review.js').read_text() + '\n' + anchor,1)
    if 'R106 ·' not in page: raise ValueError('Use the R106 practice template')
    page = page.replace('Synthetic data – not plant figures', 'Private lists · Practice entries')
    page = page.replace('नमूना (सिंथेटिक) डेटा – प्लांट के आँकड़े नहीं', 'निजी सूचियाँ · अभ्यास की एंट्रियाँ')
    page = page.replace('Practice data only', 'Practice only').replace('केवल अभ्यास के आँकड़े','केवल अभ्यास')
    page = page.replace('SYN-MODEL-P83, cavity 1','a listed model and one of its cavities')
    page = page.replace('SYN-MODEL-P83, कैविटी 1','सूची का मॉडल, उसकी कैविटी')
    page = page.replace('SYN-M1 और','सूची की मशीन और').replace('में SYN-G1','में सूची की मशीन')
    page = page.replace('SYN-M1 and Machining defect','a listed machine and Machining defect').replace('with SYN-G1','with a listed casting machine')
    page = page.replace('PRIVATE_DATA_PLACEHOLDER',json.dumps(fixture).replace('<',r'\u003c'),1)
    summary = json.dumps(dict(day=str(day), models=len(models),
                              cavities=len(list(book['Model cavities'].values))-2, cells=len(cells), machines=counts))
    manifest = output.with_suffix('.counts.json')
    if manifest.exists():
        raise FileExistsError(manifest)
    with os.fdopen(os.open(output,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600),'w') as f:
        f.write(page)
    with os.fdopen(os.open(manifest,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600),'w') as f:
        f.write(summary + '\n')
    print(summary)


if __name__ == '__main__':
    build(*map(Path,sys.argv[1:]))
