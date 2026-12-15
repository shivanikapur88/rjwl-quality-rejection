"""Create an internal-only copy of the offline practice page outside Git."""
import json
import os
import sys
from pathlib import Path
from openpyxl import load_workbook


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
    stations = {'GDC': [], 'MC': []}
    for i, row in enumerate(list(book['Machines'].values)[2:], 1):
        if not row[3] or str(row[8]).strip().lower() in ('inactive','false','no','0'):
            continue
        stations[row[0]].append(dict(id=10000+i, code=str(row[3]), name=str(row[11] or row[2] or row[0])))
    if not models or not all(stations.values()):
        raise ValueError('Review the staged master before building the private sample')
    page = (kit/'01-TRY-IN-BROWSER.html').read_text()
    start = page.index('const data=') + len('const data=')
    fixture, end = json.JSONDecoder().raw_decode(page, start)
    if not fixture['context']['synthetic']:
        raise ValueError('Only local practice is supported')
    fixture['models'] = list(models.values())
    for st in fixture['stations']:
        if st['stage'] in stations:
            st['machines'] = stations[st['stage']]
    page = page[:start]+json.dumps(fixture).replace('<',r'\u003c')+page[end:]
    # A separate browser storage namespace avoids mixing private and sample drafts.
    page = page.replace('s87.qr.', 'private91.qr.').replace('sam87-practice-', 'private91-practice-')
    page = page.replace('<body>', '''<body><section style="padding:1rem;background:#173753;color:white">
    <strong>PRIVATE · Master review only</strong> | निजी समीक्षा<br>
    Machine and model lists are for selection review. Station and model assignments are provisional.
    Use invented entries only. PT, FI, PO, examples and downloads remain synthetic.
    Do not forward this file or capture the screen.</section>''',1)
    page = page.replace('SYN-MODEL-P83','a listed model').replace('SYN-M1','a listed machine').replace('SYN-G1','a listed casting machine')
    with os.fdopen(os.open(output,os.O_WRONLY|os.O_CREAT|os.O_EXCL,0o600),'w') as f:
        f.write(page)


if __name__ == '__main__':
    build(*map(Path,sys.argv[1:]))
