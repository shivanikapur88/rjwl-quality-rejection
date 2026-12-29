"""Run python3 tools/register/r135_check.py. Non-zero means finding(s)."""
from bridge_check import fixture,NOW
from production_bridge import publish,Review
from datetime import timedelta
from pathlib import Path
from tempfile import TemporaryDirectory
import json
def trial(name):
 with TemporaryDirectory() as f:
  root=Path(f)
  d=fixture()
  def put(i,t=0):
   d['sequence']=i
   return publish(d,root,NOW+timedelta(seconds=t))[0]
  def offers():
   return any(s['machineId']==1 for s in json.loads((root/'preview.json').read_text()))
  def approved(n=200):d['approved']=[dict(d['allocations'][0],approved=True,produced=n,shift='S2')]
  c=d['inventory'][0];m=d['machines'][0];r=m['runs'][0]
  if name=='tool':
   c['pairs'][0]['tools']='T-10'
   return put(1)['status'],offers()
  if name=='tool-negative':
   c['pairs'][0]['tools']=['T-10']
   return put(1)['status'],offers()
  if name=='approval-outage':
   approved();m['status']='offline'
   assert put(1)['register']==200 and not offers()
   m['status']='online';d['approved']=[]
   return put(2)['status'],offers()
  if name=='stale-replay':
   approved()
   assert put(1)['status']=='Matched'
   x=put(1,301)
   return (x['status'],x.get('actual'),x.get('variance')),x['status']=='Matched' and 'actual' not in x
  if name=='zero':
   approved(0);d['approved'][0].update(modelId=99,dieId=99)
   m['shiftTotal']=0;r.update(total=0,events=[],zeroConfirmed=True)
   x=put(1)
   return x['status'],x['status']=='Matched'
  if name=='mapping':
   c['from']='2030-not-a-date'
   return put(1)['status'],offers()
  if name=='baseline':
   z=d['machines'][1];run=z['runs'][0];put(1)
   run['opening']+=20;run['total']+=20;z['shiftTotal']+=20
   run['end']=z['observed']=d['received']=(NOW+timedelta(seconds=1)).isoformat()
   x=publish(dict(d,sequence=2),root,NOW+timedelta(seconds=1))[1]
   return (x['status'],x['actual']),'signal' in x
  if name=='replay-variance':
   approved();put(1);c['revision']='Q2'
   first=put(2);x=put(2)
   return (first.get('variance'),x.get('variance'),x['status']),first!=x
  if name=='reset':
   put(1);m['anomalies']=['reset'];put(2);assert not offers()
   m['anomalies']=[]
   return put(3)['status'],offers()
  if name=='rejected-export':
   put(1);d['inventory'].append(c)
   try:put(2)
   except Review as ex:return str(ex),offers()
   raise AssertionError
  if name=='rollback':
   put(1);r['id']='B';put(2);r['id']='R1'
   return put(3)['status'],offers()
fail=0
for name in ['tool','tool-negative','approval-outage','stale-replay','zero','mapping','baseline','replay-variance','reset','rejected-export','rollback']:
 a=[trial(name) for i in range(3)]
 print(name,sum(x[1] for x in a),'of 3 flagged',a[0][0])
 fail+=sum(x[1] for x in a)
raise SystemExit(int(fail>0))
