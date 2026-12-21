import unittest
from downstream_review import check
class Review(unittest.TestCase):
    def test_crosswalk(self):
        roster={stage:['001'] for stage in ['PO','PT','FI','MC','GDC']}
        ok=[(s,'001',p,'001') for s,p in [('PO','GDC'),('PT','MC'),('FI','MC')]]
        self.assertEqual(check(ok,roster),[])
        for bad in [ok[:2],ok+ok,ok+[('PT','001','GDC','001')],ok+[('FI','001','MC','1')],
                    ok+[('PO','002','GDC','001')],ok+[('PO',1,'GDC','001')],ok+[('PT','=1','MC','001')]]:
            self.assertTrue(check(bad,roster))
        self.assertTrue(check([],{}))
if __name__=='__main__': unittest.main()
