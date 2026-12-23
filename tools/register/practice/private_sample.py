"""Create an internal-only copy of the offline practice page outside Git."""
import json
from datetime import date
from collections import Counter
import os
import sys
from pathlib import Path
from openpyxl import load_workbook


def supplied_defects(path, known):
    """The casting and post operations headings of the plant's booking sheet, in its order. A trailing CR only marks the sheet's stage:
    a heading the register already has keeps the register's name. Headings with CR and without a register row keep their text without CR."""
    book = load_workbook(path, data_only=True, read_only=True, keep_links=False)
    names = {' '.join(n.upper().split()): n for n in known}
    def read(title):
        sheet = next(s for s in book if s.title.upper().startswith(title))
        row = next(r for r in sheet.iter_rows(min_row=1, max_row=12, values_only=True) if any(str(v or '').strip().upper().startswith('OTHERS') for v in r))
        out = []
        for v in row[2:]:
            name = ' '.join(str(v or '').split())
            if not name or name.upper() in ('TOTAL', 'WARM-UP'): continue
            if name.upper().endswith(' CR'): name = name[:-3].strip()
            name = names.get(name.upper(), name)
            if name.upper() in (x.upper() for x in out): raise ValueError('A defect heading is repeated in ' + title)
            out.append(name)
        return out
    return {'GDC': read('GDC'), 'PO': read('POST')}


def build(kit, staged, output, template=None, sequence=None):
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
    if template is not None:
        # Compare source keys only. No uploaded quantities, formulas or paths
        # are copied to the practice page.
        from mr_crosswalk import compare, key
        pairs = compare(book['Model cavities'], load_workbook(template, keep_links=False).active)
        status = {(m,c): label for label,m,c,_,_ in pairs if m and c}
        for model in fixture['models']:
            for die in model['dies']:
                die['mrMatch'] = status[key(model['modelName']), key(die['cavityNo'])]
        fixture['mrCompared'] = True
    if sequence is not None:
        known = [d['name'] for d in fixture['catalogue']['GDC-CAST'] if d['category'] == 'Casting']
        fixture['suppliedDefects'] = supplied_defects(sequence, known)
        lost = [n for n in known if n not in fixture['suppliedDefects']['GDC']]
        if lost: raise ValueError(f'{len(lost)} casting defects of the register are not on the supplied sheet')
        new = [n for n in fixture['suppliedDefects']['GDC'] if n not in known]
        print(f"Supplied casting list: {len(known)} known, {len(new)} without a register row; post operations: {len(fixture['suppliedDefects']['PO'])}")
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
        raise ValueError('Rebuild the R125 practice template with cell validation')
    if 'const cellMachines = ()' not in page or 'm.reviewCell===p.castingCell' not in page:
        raise ValueError('Rebuild the practice template with roster filtering')
    page = page.replace('s87.qr.', 'private104.qr.').replace('sam87-practice-', 'private104-practice-')
    root = Path(__file__).parent
    anchor = '// Practice-only rosters.'
    if page.count(anchor) != 1:
        raise ValueError('Unexpected practice template')
    page = page.replace('<body>', '<body>' + (root/'private_review.html').read_text(),1)
    page = page.replace(anchor,(root/'private_review.js').read_text() + '\n' + anchor,1)
    if 'R125 ·' not in page: raise ValueError('Use the R125 practice template')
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
