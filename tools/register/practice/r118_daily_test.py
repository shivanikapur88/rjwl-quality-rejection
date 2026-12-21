from datetime import date
import unittest
from openpyxl import Workbook,load_workbook
from tempfile import TemporaryDirectory
from pathlib import Path
from daily_labels import convert,prepare,SHEET
from maker_flow import HEADERS


class Daily(unittest.TestCase):
    def setUp(self):
        self.w=Workbook()
        self.w.active.title='Daily GDC mapping'
        self.w.active.append(HEADERS)
        self.w.create_sheet('Guide')
        catalog=Workbook()
        for name, record in [('Machines',['GDC','','SYN-A','001']),
                             ('Model cavities',['SYN-C','SYN-M','01'])]:
            s=catalog.create_sheet(name)
            s.append(['Title'])
            s.append(['Headers'])
            s.append(record)
        prepare(self.w,catalog)
        self.s=self.w[SHEET]
        self.day=date(2036,9,1)
        self.row=['SYN-A','001','SYN-M','01']
        self.s.append([self.day,*self.row])
        self.refs=[[*self.row,4,5,6]]

    def test_reopen(self):
        with TemporaryDirectory() as d:
            path=Path(d)/'template.xlsx'
            self.w.save(path)
            w=load_workbook(path)
            self.assertEqual(len(w[SHEET].data_validations.dataValidation),4)
            self.assertEqual(w.defined_names['ReviewListB'].attr_text,"'Review choices'!$B$2:$B$2")
            self.assertEqual(convert(w,self.refs,self.day),','.join(HEADERS)+'\n2036-09-01,SYN-A,4,5,6\n')

    def test_invalid_rows(self):
        for addr,value in [('A2','2036-09-02'),('B2','Wrong'),('C2',1),('D2','=1'),('E2','1'),('E2','#REF!')]:
            old=self.s[addr].value
            self.s[addr]=value
            with self.assertRaises(ValueError):
                convert(self.w,self.refs,self.day)
            self.s[addr]=old
        self.s.append([self.day,*self.row])
        with self.assertRaisesRegex(ValueError,'duplicate'):
            convert(self.w,self.refs,self.day)

    def test_references(self):
        for extra in [self.refs[0],['B','001','SYN-M','01',9,5,6],['B','002','SYN-M','01',4,5,6]]:
            with self.assertRaises(ValueError):
                convert(self.w,self.refs+[extra],self.day)
        self.w.active=self.w.index(self.w['Daily GDC mapping'])
        self.w.active.append([self.day])
        with self.assertRaisesRegex(ValueError,'ID sheet'):
            convert(self.w,self.refs,self.day)


if __name__=='__main__':
    unittest.main()
