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
        roster['PT'].append('002')
        self.assertIn('shared with row',check(ok+[('PT','002','MC','001')],roster)[0])
    def test_workbook_codes(self):
        from downstream_review import inspect,HEADERS
        from openpyxl import Workbook
        from tempfile import TemporaryDirectory
        from pathlib import Path
        with TemporaryDirectory() as d:
            f=Path(d)/'fixture.xlsx'
            b=Workbook()
            r=b.active
            r.title='Roster'
            r.append(['Stage','Machine'])
            for stage in ['GDC','MC','PT','PO','FI']:
                r.append([stage,'001'])
            t=b.create_sheet('Machine links')
            t.append(HEADERS)
            for stage in ['PT','FI','PO']:
                t.append([stage,'001','GDC' if stage=='PO' else 'MC','001'])
            b.save(f)
            self.assertFalse(inspect(f))
            t['D3']='=1'
            b.save(f)
            with self.assertRaisesRegex(ValueError,'row 3'):
                inspect(f)
            t['D3']='001'
            r['B3']='#REF!'
            b.save(f)
            with self.assertRaisesRegex(ValueError,'row 3'):
                inspect(f)
if __name__=='__main__': unittest.main()
