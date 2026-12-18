"""Private, read-only source reconciliation. Export references rather than values."""
from collections import defaultdict
from pathlib import Path
from openpyxl import load_workbook
import argparse, json

def norm(value):
    return ' '.join(str(value if value is not None else '').upper().split())

def rows(items):
    return sorted(n for values in items for n in values)

def compare(staged, mr):
    master=load_workbook(staged,read_only=True,keep_links=False)
    layout=load_workbook(mr,read_only=True,keep_links=False)
    try:
        sheet=layout['Machine shop MR (Stage 3A)']
        pairs=defaultdict(list)
        old=defaultdict(list)
        customers=defaultdict(set)
        for customer,model,die,source in list(master['Model cavities'].values)[2:]:
            if not norm(model) or not norm(die) or type(source)!=int:
                raise ValueError('Review staged model and cavity columns')
            pairs[norm(model),norm(die)].append(source)
            customers[norm(model)].add(norm(customer))
        machines=list(master['Machines'].values)[2:]
        detail=list(sheet.values)
        if len(detail)<268 or norm(detail[3][22])!='TOTAL':
            raise ValueError('Unexpected MR template. Review the row and column layout.')
        bad_totals=[]
        for i,row in enumerate(detail[4:207],5):
            # Missing model or cavity is itself an unmatched row. Never fill it by inference.
            old[norm(row[0]),norm(row[1])].append(i)
            if norm(row[22])!=f'=SUM(C{i}:V{i})':bad_totals.append(i)
        extra=[i for i,row in enumerate(detail[208:224],209) if any(v is not None for v in row[:22])]
        criteria=defaultdict(list)
        for i,row in enumerate(detail[228:267],229):
            if norm(row[1]) and norm(row[2]).startswith('=SUMIFS'):
                criteria[norm(row[1])].append(i)
        return dict(masterPairs=len(pairs), matchedPairs=len(pairs.keys()&old.keys()),
            unmatchedMR=rows(old[k] for k in old.keys()-pairs.keys()),
            missingFromMR=rows(pairs[k] for k in pairs.keys()-old.keys()),
            repeatedSubtotals=rows(v for v in criteria.values() if len(v)>1),
            unexpectedDetails=extra, changedTotals=bad_totals,
            duplicatePairs=rows(v for v in pairs.values() if len(v)>1),
            customerExceptions=rows(v for (model,_),v in pairs.items() if len(customers[model])!=1 or '' in customers[model]),
            missingMachines=sorted(r[4] for r in machines if not norm(r[3])))
    finally:
        master.close()
        layout.close()

if __name__=='__main__':
    args=argparse.ArgumentParser(description=__doc__)
    args.add_argument('staged',type=Path)
    args.add_argument('mr',type=Path)
    args.add_argument('output',type=Path)
    p=args.parse_args()
    if any((d/'.git'/'HEAD').is_file() or (d/'.git').is_file() for d in p.output.resolve().parents):
        raise ValueError('Keep private checks outside Git')
    result=compare(p.staged,p.mr)
    with p.output.open('x') as f:json.dump(result,f,indent=2)
    print({k:len(v) if isinstance(v,list) else v for k,v in result.items()})
