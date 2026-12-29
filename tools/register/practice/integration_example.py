"""Generate an offline lab with the actual preview converter and synthetic assignments."""
import datetime as dt
import json
from pathlib import Path
import sys

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from production_bridge import board, reconcile, IST
from bridge_check import fixture


def examples(folder):
    demo=json.loads((folder/'demo.json').read_text())
    day=demo['calendar']['productionDate']
    now=dt.datetime.fromisoformat(day).replace(hour=10,tzinfo=IST)
    doc=fixture(now)
    model=next(m for m in demo['models'] if m['modelName']=='SYN-MODEL-P83')
    die=next(x for x in model['dies'] if x['isActive'])
    for i,code in enumerate(['SYN-G1','SYN-G2','SYN-M1','SYN-M2']):
        machine=next(m for st in demo['stations'] for m in st['machines'] if m['code']==code)
        cfg=doc['inventory'][i]
        cfg['from']=cfg['until']=day
        row=doc['machines'][i]
        setup=row['runs'][0]['setup']
        pair=cfg['pairs'][0]
        row['code']=cfg['code']=code
        cfg['machineId']=machine['id']
        setup['part']=pair['part']=model['modelName']
        pair.update(modelId=model['id'])
        if i<2:
            row['cell']=cfg['cell']='SYN-CELL-'+str(i+1)
            pair['dieId']=die['id']
            setup['cavity']=pair['cavity']=die['cavityNo']
            doc['allocations'][i].update(cell=cfg['cell'],modelId=model['id'],dieId=die['id'],machineId=machine['id'])
    # Illustrate a missing assignment and a confirmed count difference.
    doc['machines'][1]['runs'][0]['setup']['shift']='S2'
    doc['approved']=[dict(machineId=doc['inventory'][3]['machineId'],modelId=model['id'],day=day,shift='S1',
                          approved=True,produced=198)]
    rows=reconcile(doc,now)
    signals=[r['signal'] for r in rows if 'signal' in r]
    assert len(signals)==2
    html=(folder/'01-TRY-IN-BROWSER.html').read_text()
    assert 'const assistedExample=null;' in html
    data=dict(assignments=doc['allocations'],signals=signals)
    return html.replace('const assistedExample=null;','const assistedExample='+json.dumps(data).replace('<',r'\u003c')+';',1),board(doc,rows)
