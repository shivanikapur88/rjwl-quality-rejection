"""Exercise the packaged synthetic workbook. Supply the generated Worked-shift.xlsx."""
from pathlib import Path
from tempfile import TemporaryDirectory
import subprocess
import sys
import openpyxl

cases = {
    'ref-empty': [('Shift reconciliation','C6',None)],
    'ref-zero': [('Shift reconciliation','C6',4)],
    'ref-rate': [('Shift reconciliation','C6',201)],
    'ref-offset': [('Shift reconciliation','C6',201),('Shift reconciliation','C7',5)],
    'ref-fraction': [('Shift reconciliation','C7',4.5)],
    'trend-blank': [('Production','E5',None)],
    'trend-added': [('Punches','A19',18)],
    'trend-stage': [('Punches','I9','MR'),('Punches','J9','CHATTERING')],
    'missing-shift': [('Punches','H8',None)],
    'casting-date': [('Punches','G2',None)],
    'later-shift': [('Punches','H2','S2')],
    'wrong-cavity': [('Production','G2','S2')],
    'missing-cavity': [('Production','G2',None)],
    'downstream-cavity': [('Production','G5','S1')],
    'valid': [],
    'dent': [('Punches','J8','DENT')],
    'label': [('Punches','J8','DENT MR')],
    'case': [('Punches','J8','dent mr')],
    'wrong-pair': [('Punches','F8','S3')],
    'duplicate': [('Punches','A8',1)],
    'machine': [('Punches','D8',None)],
    'orphan': [('Punches','D8','SYN-CNC-03')],
    'blank-date': [('Punches','G8',None)],
    'future-date': [('Punches','G8','2031-06-04')],
    'wildcard': [('Punches','J8','?*')],
    'machine-shortfall': [('Production','E5',1)],
    'appended': [('Production','C8','SYN-CNC-04')],
}
with TemporaryDirectory() as temp:
    root = Path(temp)
    dest = root/'results'
    dest.mkdir()
    for name, edits in cases.items():
        wb = openpyxl.load_workbook(sys.argv[1])
        for sheet, cell, new_value in edits:
            wb[sheet][cell] = new_value
        wb.save(root/(name+'.xlsx'))
    subprocess.run(['soffice','-env:UserInstallation='+(root/'profile').as_uri(),
                    '--headless','--convert-to','xlsx','--outdir',str(dest),
                    *map(str,sorted(root.glob('*.xlsx')))], check=True)
    for name in cases:
        wb = openpyxl.load_workbook(dest/(name+'.xlsx'),data_only=True)
        assert not any(c.data_type=='e' for s in wb for row in s for c in row),name
        comparison = wb['Shift reconciliation']
        if name.startswith('ref-'):
            assert comparison['E15'].value == ('Review' if name in ('ref-rate','ref-offset') else 'Check inputs'),name
            if name == 'ref-offset':
                assert comparison['D12'].value==0 and comparison['D6'].value==-1
            print('PASS',name)
            continue
        valid = name in ('valid','dent','label','case')
        assert comparison['E15'].value == ('Matched' if valid else 'Check inputs'),name
        mr = wb['Machine shop MR']
        assert mr['A10'].value == ('Checks passed' if valid else 'Check inputs'), name
        assert wb['Machining formula']['H9'].value == (3.06 if valid else 'CHECK'),name
        trend = wb['Rej. Trends (day)']
        if not valid:
            assert trend['G2'].value == 'CHECK',name
            if name.startswith('trend-'):
                assert trend['H2'].value == (6 if name=='trend-stage' else 'CHECK'),name
        if valid:
            assert mr['I9'].value == (0 if name=='valid' else 1),name
        print('PASS',name)
