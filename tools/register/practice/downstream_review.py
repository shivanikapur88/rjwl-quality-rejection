"""Validate a private, proposed station crosswalk without changing production figures."""
from collections import Counter
from pathlib import Path
from argparse import ArgumentParser
from openpyxl import load_workbook

HEADERS = ('Stage','Downstream machine','Source stage','Production machine')
SOURCE = {'PO':'GDC','PT':'MC','FI':'MC'}

def check(rows, rosters):
    issues = []
    seen = set()
    covered = set()
    used = {}
    for n, row in enumerate(rows, 2):
        if all(x in (None,'') for x in row):
            continue
        def issue(msg):
            issues.append(f'Row {n} — {msg}')
        if len(row)!=4 or any(not isinstance(x,str) or not x or x.strip()!=x or x.startswith('=') for x in row):
            issue('Use four complete text codes')
            continue
        stage, machine, source, upstream = row
        key=(stage,machine.casefold())
        if stage not in SOURCE or SOURCE[stage]!=source:
            issue('Wrong production stage')
        elif machine not in rosters.get(stage,()):
            issue('Check downstream machine')
        elif upstream not in rosters.get(source,()):
            issue('Check production machine')
        elif key in seen:
            issue('Repeated or ambiguous destination')
        else:
            # A production machine shared within a stage needs an explicit
            # apportionment decision. PT and FI may use the same MC source.
            first=used.setdefault((stage,upstream.casefold()),n)
            if first!=n:
                issue(f'Source shared with row {first}. Review allocation before using machine rates')
            seen.add(key)
            covered.add((stage,machine))
    for stage in SOURCE:
        if not rosters.get(stage):
            issues.append(f'{stage} — no downstream roster')
        else:
            missing=len(set(rosters[stage])-{m for st,m in covered if st==stage})
            if missing:
                issues.append(f'{stage} — {missing} unmapped machines')
    return issues

def inspect(path):
    book=load_workbook(path,read_only=True,data_only=False,keep_links=False)
    try:
        def values(name,head):
            it=book[name].iter_rows()
            if tuple(cell.value for cell in next(it,()))!=head:
                raise ValueError('Check headings in '+name)
            def clean():
                for n,row in enumerate(it,2):
                    if any(getattr(cell,'data_type',None) in ('e','f') for cell in row):
                        raise ValueError(f'{name} row {n} contains a formula or error')
                    yield tuple(cell.value for cell in row)
            return clean()
        roster={}
        for i,(stage,machine) in enumerate(values('Roster',('Stage','Machine')),2):
            if stage is None and machine is None:
                continue
            if stage not in (*SOURCE,'GDC','MC') or not isinstance(machine,str) or not machine.strip() or machine.strip()!=machine or machine.startswith('='):
                raise ValueError(f'Check roster codes on row {i}')
            roster.setdefault(stage,[]).append(machine)
        for stage,items in roster.items():
            if any(n>1 for n in Counter(x.casefold() for x in items).values()):
                raise ValueError('Duplicate roster code in '+stage)
        return check(values('Machine links',HEADERS),roster)
    finally:
        book.close()

if __name__=='__main__':
    p=ArgumentParser(description=__doc__)
    p.add_argument('workbook',type=Path)
    issues=inspect(p.parse_args().workbook)
    for message in issues: print(message)
    if issues: raise SystemExit(1)
    print('Structural checks passed. No links activated. Rates remain pending approval.')
