"""Synthetic source-to-preview and reconciliation regression suite."""
from copy import deepcopy
import datetime as dt
from pathlib import Path
import json
import sqlite3
import tempfile
import unittest

from production_bridge import Review, IST, clock, reconcile, publish, board, unique


NOW = dt.datetime(2031, 2, 1, 2, 10, tzinfo=IST)


def fixture(now=NOW):
    day,shift=clock(now.isoformat())
    start=dt.datetime.fromisoformat(day).replace(tzinfo=IST,hour=6 if shift=='S1' else 18).isoformat()
    end=now.isoformat()
    doc=dict(schema=1,synthetic=True,day=day,shift=shift,received=end,sequence=1,
             inventory=[],machines=[],approved=[],allocations=[])
    for i,source in enumerate(['Monitor','V15','LTM','VMC'],1):
        casting=i<=2
        pair=dict(part=f'SYN-{i}',modelId=20+i,active=True,customer='Synthetic')
        setup=dict(day=day,shift=shift,part=pair['part'])
        if casting:
            pair.update(cavity='C1',dieId=30+i,tools=['T-1'])
            setup.update(cavity='C1',tool='T-1')
            doc['allocations'].append(dict(machineId=i,cell='A',modelId=20+i,dieId=30+i,day=day))
        machine=dict(source=source,code=f'M-{i}',version='sample',cell='A' if casting else None)
        doc['inventory'].append(dict(machine,machineId=i,mode='shift',revision='Q1',pairs=[pair],basis='gross-wheels',
                                     exclusive=True,**{'from':'2030-01-01','until':'2032-12-31'}))
        run=dict(id=f'R{i}',verified=True,start=start,end=end,setup=setup)
        if casting:
            opening=40 if i==2 else 0
            event={'id':'e1','from':start,'at':end,('Actual' if i==2 else 'ProductionQuantity'):200-opening}
            run.update(total=200,eventsComplete=True,events=[event],opening=opening)
        else:
            run['CurrentCount']=200
        doc['machines'].append(dict(machine,day=day,shift=shift,observed=end,status='online',
                                    anomalies=[],runs=[run],shiftTotal=200))
    return doc


class Bridge(unittest.TestCase):
    def setUp(self):
        self.d=fixture()
        self.m=self.d['machines'][0]
        self.run=self.m['runs'][0]
        self.cfg=self.d['inventory'][0]
        t=tempfile.TemporaryDirectory()
        self.addCleanup(t.cleanup)
        self.root=Path(t.name)

    def result(self):
        return reconcile(self.d,NOW)

    def blocked(self):
        rows=self.result()
        self.assertNotIn('signal',rows[0])
        self.assertIn('signal',rows[1])

    def test_shapes_and_s2(self):
        self.assertEqual('2031-01-31',self.d['day'])
        rows=self.result()
        self.assertEqual([200]*4,[r['signal']['actual'] for r in rows])
        self.assertEqual('T-1',rows[0]['signal']['physicalTool'])
        self.assertIsNone(rows[2]['signal']['dieId'])
        for h,m in [(5,59),(6,0),(17,59),(18,0),(0,0)]:
            now=NOW.replace(hour=h,minute=m)
            self.assertTrue(all('signal' in x for x in reconcile(fixture(now),now)))

    def test_scope(self):
        for k,v in [('synthetic',False),('day','2031-02-01'),('shift','S1')]:
            with self.assertRaises(Review): reconcile(self.d|{k:v},NOW)
        self.d['inventory'][1]['machineId']=1
        with self.assertRaises(Review): self.result()
        with self.assertRaises(Review): json.loads('{"a":1,"a":1}',object_pairs_hook=unique)

    def test_missing_is_not_zero(self):
        self.d['machines'].pop(0)
        self.blocked()
        self.assertNotIn('actual',self.result()[0])

    def test_no_split_or_inferred_tool(self):
        self.run['setup'].pop('tool')
        self.assertIsNone(self.result()[0]['signal']['physicalTool'])
        self.d['allocations'].append(dict(self.d['allocations'][0],dieId=44))
        self.blocked()
        self.assertEqual(self.result()[0]['actual'],200)

    def test_mode(self):
        self.run['setup']['shift']='S1'
        self.blocked()
        self.run['setup']['shift']=None
        self.blocked()
        self.cfg['mode']='day'
        self.assertIn('signal',self.result()[0])

    def test_reject_untrusted(self):
        for obj,k,v in [(self.cfg,'exclusive',False),(self.cfg,'basis','good'),(self.cfg,'revision',''),
                        (self.cfg,'until','2030-12-31'),(self.m,'cell','B'),(self.m,'version','other'),
                        (self.m,'anomalies',['reset']),(self.m,'status','frozen'),(self.m,'shiftTotal',201),
                        (self.run,'verified',False),(self.run,'eventsComplete',False),(self.run,'total',True),
                        (self.run['setup'],'cavity','C2'),(self.run['setup'],'tool','T-2'),
                        (self.cfg['pairs'][0],'active',False),(self.d['allocations'][0],'modelId',99)]:
            with self.subTest(k=k):
                old=obj[k]
                obj[k]=v
                self.blocked()
                obj[k]=old

    def test_freshness(self):
        for seconds in [300,301]:
            rows=reconcile(self.d,NOW+dt.timedelta(seconds=seconds))
            self.assertEqual('signal' in rows[0],seconds==300)

    def test_duplicate_and_conflicting_delta(self):
        self.run['events'].append(deepcopy(self.run['events'][0]))
        self.assertEqual(200,self.result()[0]['actual'])
        self.run['events'][1]['ProductionQuantity']=11
        self.blocked()

    def test_two_runs(self):
        newer=deepcopy(self.run)
        mid=(NOW-dt.timedelta(hours=1)).isoformat()
        self.run.update(end=mid,total=75,openingCounter=0,closingCounter=75)
        self.run['events'][0].update(at=mid,ProductionQuantity=75)
        newer.update(id='R2',start=mid,total=125,openingCounter=75,closingCounter=200)
        newer['events'][0].update(id='e2',ProductionQuantity=125,**{'from':mid})
        self.m['runs'].append(newer)
        self.blocked()
        self.assertEqual([75,125],[h['count'] for h in self.result()[0]['history']])
        newer['openingCounter']=74
        self.assertNotIn('actual',self.result()[0])

    def test_approved_only(self):
        self.d['approved']=[dict(self.d['allocations'][0],approved=True,shift='S2',produced=196)]
        self.blocked()
        self.assertEqual(-4,self.result()[0]['variance'])
        self.d['approved']*=2
        self.assertEqual('Conflicting approved counts',self.result()[0]['status'])

    def test_confirmed_zero(self):
        self.m['shiftTotal']=self.run['total']=0
        self.run['events']=[]
        self.blocked()
        self.assertNotIn('actual',self.result()[0])
        self.run['zeroConfirmed']=True
        self.assertEqual(0,self.result()[0]['actual'])

    def test_restart_and_drift(self):
        publish(self.d,self.root,NOW)
        self.assertEqual(4,len(json.loads((self.root/'preview.json').read_text())))
        publish(self.d,self.root,NOW)
        self.cfg['revision']='Q2'
        with self.assertRaises(Review): publish(self.d,self.root,NOW)
        self.d['sequence']=2
        self.assertNotIn('signal',publish(self.d,self.root,NOW)[0])
        self.assertNotIn('signal',publish(self.d,self.root,NOW)[0])
        self.assertEqual(3,len(json.loads((self.root/'preview.json').read_text())))
        with sqlite3.connect(self.root/'observations.sqlite') as db:
            self.assertEqual(2,db.execute('SELECT COUNT(*) FROM revisions').fetchone()[0])

    def test_history_replacement(self):
        publish(self.d,self.root,NOW)
        self.d['sequence']=2
        self.run['events'][0]['id']='replaced'
        self.assertNotIn('signal',publish(self.d,self.root,NOW)[0])
        self.d['sequence']=3
        self.assertNotIn('signal',publish(self.d,self.root,NOW)[0])

    def test_approved_outage(self):
        self.d['approved']=[dict(self.d['allocations'][0],approved=True,produced=199,shift='S2')]
        self.assertEqual(-1,publish(self.d,self.root,NOW)[0]['variance'])
        self.m['status']='offline'
        item=self.result()[0]
        self.assertEqual(199,item['register'])
        self.assertNotIn('variance',item)
        self.m['status']='online'
        self.d.update(sequence=2,approved=[])
        self.assertNotIn('signal',publish(self.d,self.root,NOW)[0])

    def test_closed_comparison_is_never_an_offer(self):
        t=NOW.replace(hour=17,minute=59)
        d=fixture(t)
        d['approved']=[dict(d['allocations'][0],approved=True,produced=190,shift='S1')]
        with self.assertRaises(Review):
            reconcile(d,t,historical=True)
        result=reconcile(d,t+dt.timedelta(minutes=2),historical=True)
        self.assertEqual(-10,result[0]['variance'])
        self.assertFalse(any('signal' in item for item in result))

    def test_closed_comparison_does_not_certify_midshift_totals(self):
        t=NOW.replace(hour=10,minute=20)
        d=fixture(t)
        d['approved']=[dict(d['allocations'][0],approved=True,produced=200,shift='S1')]
        row=reconcile(d,t+dt.timedelta(hours=10),historical=True)[0]
        self.assertEqual('Stale',row['status'])
        self.assertEqual(200,row['register'])
        self.assertFalse({'signal','variance'} & row.keys())

    def test_duplicate_tool_identity_is_disputed(self):
        self.cfg['pairs'][0]['tools'] *= 2
        self.assertNotIn('signal',self.result()[0])

    def test_boolean_does_not_identify_an_approved_machine(self):
        self.d['approved']=[dict(self.d['allocations'][0],machineId=True,approved=True,produced=200,shift='S2')]
        with self.assertRaises(Review):
            self.result()

    def test_pending_is_not_approved(self):
        self.d['pending']=[dict(self.d['allocations'][0],produced=190,shift='S2')]
        row=self.result()[0]
        self.assertEqual(190,row['pending'])
        self.assertFalse({'signal','register','variance'} & row.keys())

    def test_newer_invalid_export_blocks_older_replay(self):
        publish(self.d,self.root,NOW)
        with self.assertRaises(Review):
            publish(dict(self.d,sequence=2,inventory=[]),self.root,NOW)
        with self.assertRaises(Review):
            publish(self.d,self.root,NOW)
        self.assertEqual([],json.loads((self.root/'preview.json').read_text()))

    def test_safe_board(self):
        self.m['code']=self.cfg['code']='<script>'
        page=board(self.d,self.result())
        self.assertNotIn('<script>',page)
        self.assertIn('&lt;script&gt;',page)


if __name__=='__main__':
    unittest.main()
