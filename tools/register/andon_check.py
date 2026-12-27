import unittest
from andon_snapshot import clock,reconcile,transform

class Check(unittest.TestCase):
    def setUp(self):
        self.doc=dict(source='LTM',at='2031-01-01T02:00:00+05:30',day='2030-12-31',shift='S2',synthetic=True,
            exclusiveCounter=True,basis='gross-shift-single-run',mappings=[dict(machineId=1,code='M1',modelId=2,part='A',run='TEST')])
        self.row=dict(MachineNo='M1',PartName='A',S1Actual='0',S2Actual='200',IsActive='true')
    def test_clock(self):
        for time,day,shift in [('05:59',31,'S2'),('06:00',1,'S1'),('17:59',1,'S1'),('18:00',1,'S2'),('00:00',31,'S2')]:
            self.assertEqual(clock('2031-01-01T'+time+':00+05:30'),('2030-12-31' if day==31 else '2031-01-01',shift))
    def test_refuse(self):
        for bad in [[self.row]*2,[self.row,dict(self.row,S2Actual='1')],[dict(self.row,PartName='B')],[dict(self.row,IsActive='false')],[dict(self.row,S2Actual='-1')]]:
            with self.assertRaises(ValueError):transform(self.doc,bad)
        for d in [dict(synthetic=False),dict(day='2031-01-01'),dict(exclusiveCounter=False),dict(basis='unknown')]:
            with self.assertRaises(ValueError):transform(self.doc|d,[self.row])
    def test_casting(self):
        m=dict(code='3',modelId=2,machineId=1,run='TEST',dieId=4,cell='C1')
        d=self.doc|dict(source='GDC',mappings=[m])
        row=dict(productionDate=d['day'],productionTime=d['at'],shift='S2',actual=100,machineId=3)
        self.assertEqual(transform(d,[row])[0]['dieId'],4)
        with self.assertRaises(ValueError):transform(d,[row,row])
        with self.assertRaises(ValueError):transform(d,[row|dict(productionDate='2031-01-01')])
    def test_reconcile(self):
        a=transform(self.doc,[self.row])
        b=[a[0]|dict(produced=200)]
        for left,right,want in [(a,b,'matched'),(a,[],'no register count'),([],b,'no dashboard count'),(a,b*2,'conflict'),
                                (a,[b[0]|dict(produced=199)],'difference'),([a[0]|dict(actual=0)],[b[0]|dict(produced=0)],'matched zero')]:
            self.assertEqual(next(reconcile(left,right))['status'],want)
        self.assertEqual(a[0]['actual'],200)
        changed=transform(self.doc,[self.row|dict(S2Actual='201')])
        self.assertEqual(changed[0]['actual'],201)
        self.assertEqual(next(reconcile(changed,b))['status'],'difference')
        self.assertEqual(round(6/(a[0]['actual']-4)*100,2),3.06)
if __name__=='__main__':unittest.main()
