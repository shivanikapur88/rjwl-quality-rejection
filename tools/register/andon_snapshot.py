"""Offline synthetic rehearsal only. Convert a dated, signed-off mapping and two Andon export shapes.
No URL, database or PLC access. Reject ambiguity before writing the preview file.
"""
import argparse,csv,datetime as dt,json,os,tempfile
from pathlib import Path
IST=dt.timezone(dt.timedelta(hours=5,minutes=30))

def clock(stamp):
    t=dt.datetime.fromisoformat(stamp)
    if t.utcoffset() is None: raise ValueError('Observation needs a UTC offset')
    at=t.astimezone(IST)
    return (at-dt.timedelta(hours=6)).date().isoformat(), 'S1' if 6<=at.hour<18 else 'S2'

def integer(x):
    if type(x) not in (int,str) or not str(x).isascii() or not str(x).isdigit() or int(x)>99999:
        raise ValueError('Invalid production quantity')
    return int(x)

def transform(doc,rows):
    stamp=doc['at']
    day,shift=clock(stamp)
    source=doc['source']
    if doc['synthetic'] is not True or doc['day']!=day or doc['shift']!=shift or source not in ('LTM','VMC','GDC'):
        raise ValueError('Wrong profile or production period')
    if doc['basis']!='gross-shift-single-run' or doc['exclusiveCounter'] is not True:
        raise ValueError('Unconfirmed counting basis')
    seen=set()
    output=[]
    for r in rows:
        if source=='GDC':
            stamp=r['productionTime']
            if clock(stamp)!=(day,shift) or r['productionDate'][:10]!=day or r['shift']!=shift:
                raise ValueError('Wrong day or shift')
            machine=str(r['machineId'])
            part=None
            actual=integer(r['actual'])
        else:
            machine=r['MachineNo']
            part=r['PartName']
            if r['IsActive'].strip().lower() not in ('1','true') or not part.strip():
                raise ValueError('Inactive or unknown part')
            actual=integer(r[shift+'Actual'])
        matches=[m for m in doc['mappings'] if m['code']==machine and m.get('part')==part]
        if len(matches)!=1:raise ValueError('Missing or conflicting mapping')
        m=matches[0]
        if (machine in seen or m['machineId'] in seen or type(m['machineId'])!=int or m['machineId']<=0
            or type(m['modelId'])!=int or m['modelId']<=0 or not m['run'].strip()):
            raise ValueError('Duplicate, changed run or invalid master')
        seen.update([machine,m['machineId']])
        if source=='GDC' and (not m.get('cell') or not m.get('dieId')):
            raise ValueError('No verified cell and cavity')
        output.append(dict(machineId=m['machineId'],modelId=m['modelId'],source=source,at=stamp,
                           day=day,shift=shift,run=m['run'],actual=actual,customer=m.get('customer'),
                           cell=m.get('cell') if source=='GDC' else None,dieId=m.get('dieId') if source=='GDC' else None))
    return output

def reconcile(signals,counts):
    # Keys include every confirmed dimension. A machine total cannot be shared over cavities.
    def key(r):return tuple(r.get(k) for k in ('day','shift','machineId','modelId','cell','dieId'))
    groups={}
    for i,items in enumerate((signals,counts)):
        for r in items:groups.setdefault(key(r),[[],[]])[i].append(r)
    for k,(a,b) in groups.items():
        d=None
        if len(a)>1 or len(b)>1: status='conflict'
        elif not a: status='no dashboard count'
        elif not b: status='no register count'
        else:
            d=integer(b[0]['produced'])-integer(a[0]['actual'])
            status='difference' if d else 'matched' if integer(a[0]['actual']) else 'matched zero'
        yield dict(key=k,status=status,registerMinusDashboard=d)

if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__)
    for k in ('manifest','sample','output'):p.add_argument(k,type=Path)
    p.add_argument('--counts',type=Path)
    a=p.parse_args()
    doc=json.loads(a.manifest.read_text())
    if a.output.resolve() in [q.resolve() for q in (a.manifest,a.sample,a.counts) if q]:raise ValueError('Choose a separate output')
    with a.sample.open(encoding='utf-8-sig',newline='') as f:
        data=transform(doc,json.load(f) if doc['source']=='GDC' else csv.DictReader(f))
    if a.counts: data=list(reconcile(data,json.loads(a.counts.read_text())))
    with tempfile.NamedTemporaryFile(mode='w',dir=a.output.parent,delete=False) as tmp:
        json.dump(data,tmp)
    os.replace(tmp.name,a.output)
