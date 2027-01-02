"""Synthetic source-to-preview and reconciliation regression suite."""
from copy import deepcopy
import datetime as dt
from pathlib import Path
import json
import sqlite3
import subprocess
import sys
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

    def test_closed_shift_time_boundaries(self):
        for hour in (18,6):
            stop=NOW.replace(hour=hour,minute=0)
            for offset in (-301,-300,-299,-60,-1,0,1):
                for minutes in (3,5,120,900):
                    with self.subTest(hour=hour,offset=offset,minutes=minutes):
                        d=fixture(stop-dt.timedelta(seconds=1))
                        seen=(stop+dt.timedelta(seconds=offset)).isoformat()
                        now=stop+dt.timedelta(minutes=minutes)
                        d['received']=now.isoformat()
                        m=d['machines'][0]
                        m['observed']=m['runs'][0]['end']=m['runs'][0]['events'][0]['at']=seen
                        d['approved']=[dict(d['allocations'][0],approved=True,
                                            produced=200 if offset < -300 else 190,shift=d['shift'])]
                        rows=reconcile(d,now,historical=True)
                        self.assertFalse(any('signal' in row for row in rows))
                        r=rows[0]
                        if offset>0:
                            self.assertFalse({'variance','actual'} & r.keys())
                        elif offset < -300:
                            self.assertEqual((200,seen),(r.get('actual'),r.get('observed')))
                            self.assertNotIn('variance',r)
                            self.assertNotEqual('Matched',r['status'])
                            self.assertIn('total may be incomplete',board(d,rows))
                        else:
                            self.assertEqual(('Difference',-10),(r['status'],r.get('variance')))
                        with self.assertRaises(Review):
                            reconcile(d,now-dt.timedelta(seconds=1),historical=True)

    def test_board_approved_only(self):
        self.assertIn('only approved quantities',board(self.d,self.result()).lower())

    def test_closed_rejects_next_run(self):
        stop=NOW.replace(hour=6,minute=0)
        d=fixture(stop-dt.timedelta(seconds=1))
        d['received']=stop.isoformat()
        m=d['machines'][2]
        m['observed']=m['runs'][0]['end']=stop.isoformat()
        m['runs'][0].update(openingCounter=0,closingCounter=200)
        m['runs'].append(dict(m['runs'][0],id='next',start=stop.isoformat(),
                              openingCounter=200,closingCounter=201,CurrentCount=1))
        m['shiftTotal']=201
        self.assertNotIn('actual',reconcile(d,stop,historical=True)[2])

    def test_one_bad_machine(self):
        for case in ('missing source','missing code','null','overflow','duplicate'):
            with self.subTest(case=case):
                d=fixture()
                if case=='missing source': del d['machines'][0]['source']
                if case=='missing code': del d['machines'][0]['code']
                if case=='null': d['machines'][0]=None
                if case=='overflow': d['machines'][0]['observed']='0001-01-01T00:00:00+05:30'
                if case=='duplicate': d['machines'].append(deepcopy(d['machines'][0]))
                folder=self.root/case
                rows=publish(d,folder,NOW)
                self.assertTrue(rows[0]['status'])
                self.assertEqual([2,3,4],[r['machineId'] for r in json.loads((folder/'preview.json').read_text())])
                if case in ('missing source','missing code','null'):
                    self.assertIn('unreadable record', (folder/'review.html').read_text().lower())

    def test_invalid_json_clears_offers(self):
        src=self.root/'input.json'
        for i,body in enumerate(('{','null','{}')):
            with self.subTest(body=body):
                src.write_text(body)
                folder=self.root/str(i)
                publish(fixture(),folder,NOW)
                run=subprocess.run([sys.executable,str(Path(__file__).with_name('production_bridge.py')),
                                    str(src),str(folder)],capture_output=True)
                self.assertNotEqual(0,run.returncode)
                self.assertEqual([],json.loads((folder/'preview.json').read_text()))

    def test_invalid_scope_clears_offers(self):
        for case in ('day','shift','unmapped','mapping','duplicate mapping','document'):
            with self.subTest(case=case):
                folder=self.root/case
                d=fixture()
                publish(d,folder,NOW)
                d['sequence']=2
                if case=='day': d['day']='2031-02-01'
                if case=='shift': d['shift']='S1'
                if case=='unmapped': d['machines'][0]['code']='OTHER'
                if case=='mapping': del d['inventory'][0]['code']
                if case=='duplicate mapping': d['inventory'].append(d['inventory'][0])
                if case=='document': d['machines']=None
                with self.assertRaises((KeyError,Review,TypeError)):
                    publish(d,folder,NOW)
                self.assertEqual([],json.loads((folder/'preview.json').read_text()))

    def test_invalid_document_arrays_clear_all_offers(self):
        for field in ('approved','pending','allocations','inventory','machines'):
            with self.subTest(field=field):
                folder=self.root/field
                publish(fixture(),folder,NOW)
                with self.assertRaises(Review):
                    publish(fixture() | {field:{},'sequence':2},folder,NOW)
                self.assertEqual([],json.loads((folder/'preview.json').read_text()))

    def test_highest_paused_total_survives_restart(self):
        for state in ('offline','frozen','maintenance','OFFLINE','','unknown'):
            for middle,resumed,blocked in ((210,240,True),(230,215,True),(230,230,False)):
                with self.subTest(state=state,middle=middle,resumed=resumed):
                    folder=self.root/f'{state}-{middle}-{resumed}'
                    for i,n in enumerate((200,230,middle,resumed,250),1):
                        now=NOW+dt.timedelta(seconds=i)
                        d=fixture()
                        d['sequence']=i
                        m=d['machines'][2]
                        d['received']=m['observed']=m['runs'][0]['end']=now.isoformat()
                        m['shiftTotal']=m['runs'][0]['CurrentCount']=n
                        if i in (2,3):
                            m['status']=state
                        rows=publish(d,folder,now)
                        self.assertTrue(all('signal' in rows[j] for j in (0,1,3)))
                        if i>=4:
                            self.assertEqual(not blocked,'signal' in rows[2])
                            if blocked:
                                self.assertEqual('Counter under review',rows[2]['status'])

    def test_r140_previous_invalid_marker(self):
        import sqlite3
        folder=self.root/'legacy'
        for seq in (1,2):
            doc=fixture(NOW)
            doc['sequence']=seq
            if seq==2:doc['machines'][0]['shiftTotal']=float('nan')
            publish(doc,folder,NOW)
        with sqlite3.connect(folder/'observations.sqlite') as db:
            db.execute("UPDATE revisions SET body=? WHERE seq=2", ('["invalid reading","legacy"]',))
        later=NOW+dt.timedelta(minutes=1)
        older=fixture(NOW-dt.timedelta(seconds=1))
        older['sequence']=3
        with self.assertRaisesRegex(ValueError,'clock reversed'):
            publish(older,folder,later)
        doc=fixture(NOW)
        doc["received"]=later.isoformat()
        doc['sequence']=3
        self.assertIn('signal',publish(doc,folder,later)[0])

    def test_r140_resume_after_nonfinite(self):
        for mi in (0,2):
            for guard in ('clean','reset','paused','approved'):
                for j,bad in enumerate((float('nan'),float('inf'),float('-inf'))):
                    folder=self.root/f'recover-{mi}-{guard}-{j}'
                    for seq in range(1,6):
                        now=NOW+dt.timedelta(minutes=seq)
                        doc=fixture(NOW)
                        doc["received"]=now.isoformat()
                        doc['sequence']=seq
                        m=doc['machines'][mi]
                        if guard=='approved' and seq<3:doc['approved']=[dict(machineId=mi+1,day=doc['day'],shift=doc['shift'],approved=True,produced=199)]
                        if seq==2 and guard=='reset':m['anomalies']=['reset']
                        if seq==2 and guard=='paused':m['status']='offline'
                        if seq==3:m['shiftTotal']=bad
                        rows=publish(doc,folder,now)
                        if seq==3:
                            self.assertNotIn('signal',rows[mi])
                            older=fixture(NOW)
                            older['sequence']=seq+1
                            with self.assertRaisesRegex(ValueError,'clock reversed'):
                                publish(older,folder,now)
                        if seq>=4:
                            self.assertIn('signal',rows[3])
                            self.assertEqual('signal' in rows[mi],guard not in ('reset','approved'),(mi,guard,seq,rows[mi]['status']))

    def test_r140_unknown_paused_counter(self):
        for mi in (0,2):
            for j,bad in enumerate(('0',-1,0.0,100000,False,None,float('nan'))):
                for state in ('frozen','offline'):
                    folder=self.root/f'unknown-{mi}-{j}-{state}'
                    for i in range(3):
                        now=NOW+dt.timedelta(minutes=i)
                        doc=fixture(NOW)
                        doc["received"]=now.isoformat()
                        doc['sequence']=i+1
                        if i==1:
                            doc['machines'][mi].update(status=state,shiftTotal=bad)
                        rows=publish(doc,folder,now)
                        if i==2:
                            self.assertNotIn('signal',rows[mi])
                            self.assertIn('signal',rows[3])

    def test_paused_drop_stays_blocked(self):
        for state in ('offline','frozen','maintenance','OFFLINE','','unknown'):
            for n in (0,180,200):
                with self.subTest(state=state,count=n):
                    folder=self.root/(state+str(n))
                    for i,qty in enumerate([200,n,230,240],1):
                        now=NOW+dt.timedelta(minutes=i)
                        d=fixture()
                        d['sequence']=i
                        m=d['machines'][2]
                        d['received']=m['observed']=m['runs'][0]['end']=now.isoformat()
                        m['shiftTotal']=m['runs'][0]['CurrentCount']=qty
                        if i==2: m['status']=state
                        rows=publish(d,folder,now)
                        self.assertTrue(all('signal' in rows[j] for j in (0,1,3)))
                        if i==2 or i>2 and n<200:
                            self.assertNotIn('signal',rows[2])
                            if i>2: self.assertIn('counter',rows[2]['status'].lower())
                        else:
                            self.assertIn('signal',rows[2])

    def test_unusable_machine_number(self):
        for i,number in enumerate((float('nan'),float('inf'),float('-inf'))):
            for field in ('shiftTotal','total'):
                with self.subTest(number=number,field=field):
                    d=fixture()
                    m=d['machines'][0]
                    (m if field=='shiftTotal' else m['runs'][0])[field]=number
                    out=self.root/(field+str(i))
                    rows=publish(d,out,NOW)
                    self.assertNotIn('signal',rows[0])
                    self.assertTrue(rows[0]['status'])
                    self.assertEqual([2,3,4],[r['machineId'] for r in json.loads((out/'preview.json').read_text())])
                    self.assertEqual(rows,publish(d,out,NOW))

    def test_safe_board(self):
        self.m['code']=self.cfg['code']='<script>'
        page=board(self.d,self.result())
        self.assertNotIn('<script>',page)
        self.assertIn('&lt;script&gt;',page)


if __name__=='__main__':
    unittest.main()
