"""Run directly. Temporary invented master inputs only."""
from datetime import date
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from openpyxl import Workbook
from maker_flow import HEADERS, daily, append_day
from master_review import compare

class Review(unittest.TestCase):
    def test_staging_rejects_excel_errors_and_partial_filters(self):
        with TemporaryDirectory() as folder:
            path=Path(folder)/'daily.xlsx'
            book=Workbook()
            s=book.active
            s.title='Daily GDC mapping'
            s.append(HEADERS)
            s.append([date(2036,1,2),'SYN-1',9,3,2])
            for ref in ['B1:E2','A1:D2','A3:E20','A1:E1','A1:F2']:
                s.auto_filter.ref=ref
                book.save(path)
                with self.assertRaisesRegex(ValueError,'filter'): daily(path)
            s.auto_filter.ref='A1:E2'
            for value in ['#REF!','#N/A','#DIV/0!']:
                s['B2']=value
                book.save(path)
                with self.assertRaisesRegex(ValueError,'Daily GDC mapping!B2'): daily(path)
            s['B2']='SYN-1'
            book.save(path)
            self.assertEqual(daily(path)[0]['cell'],'SYN-1')

    def test_stray_cells_and_interior_gap(self):
        with TemporaryDirectory() as folder:
            path=Path(folder)/'daily.xlsx'
            book=Workbook()
            s=book.active
            s.append(HEADERS)
            s.append([date(2036,1,2),'SYN-1',9,3,2])
            for ref in ['F1','G2']:
                s[ref]='SYN'
                book.save(path)
                with self.assertRaisesRegex(ValueError,'!'+ref): daily(path)
                s[ref]=None
            s['G5'].number_format='0'
            book.save(path)
            self.assertEqual(len(daily(path)),1)
            s['A4']=date(2036,1,2)
            book.save(path)
            with self.assertRaisesRegex(ValueError,'Blank assignment row 3'): daily(path)

    def test_daily(self):
        with TemporaryDirectory() as folder:
            path=Path(folder)/'day.xlsx'
            book=Workbook()
            book.active.append(HEADERS)
            row=[date(2036,1,2),'SYN-1',9,3,2]
            book.active.append(row)
            book.active.append(row)
            book.save(path)
            with self.assertRaises(ValueError):daily(path)
            book.active['D3']=4
            book.active['E3']=5
            book.save(path)
            batch=daily(path)
            old=dict(operations=['SYN'],assignments=[dict(batch[0],day='2036-01-01')])
            joined=append_day(old,['SYN'],batch,'2036-01-02')
            self.assertEqual(len(joined),3)
            self.assertEqual(len(old['assignments']),1)
            for ops,day in [(['SYN'],'2036-01-01'),(['SYN-2'],'2036-01-02')]:
                with self.assertRaises(ValueError):append_day(old,ops,batch,day)
            with self.assertRaises(ValueError):append_day(dict(old,assignments=joined),['SYN'],batch,'2036-01-02')

    def test_daily_file_rejects_invalid_rows_before_staging(self):
        with TemporaryDirectory() as folder:
            path=Path(folder)/'daily.xlsx'
            for column,value in [(1,date(2036,1,3)),(2,' '*3),(2,'X'*41),(3,2147483648),(4,0),(5,1.5)]:
                book=Workbook()
                sheet=book.active
                sheet.title='Daily GDC mapping'
                sheet.append(HEADERS)
                sheet.append([date(2036,1,2),'SYN-1',9,3,2])
                sheet.append([date(2036,1,2),'SYN-1',9,4,5])
                sheet.cell(3,column,value)
                book.active=book.create_sheet('Guide')
                book.save(path)
                with self.assertRaisesRegex(ValueError,'row 3'): daily(path)

    def test_daily_ranges(self):
        with TemporaryDirectory() as folder:
            path=Path(folder)/'test.xlsx'
            book=Workbook()
            s=book.active
            s.append(HEADERS)
            s.auto_filter.ref='A1:E1001'
            s.append([])
            s.append([date(2036,1,2),'SYN-1',9,4,3])
            book.save(path)
            with self.assertRaisesRegex(ValueError,'row 2'): daily(path)
            s.delete_rows(2)
            for i in range(5,1005):s.append([date(2036,1,2),'SYN-1',9,i,3])
            book.save(path)
            with self.assertRaisesRegex(ValueError,'filter'): daily(path)
            s.auto_filter.ref='A1:E1002'
            book.save(path)
            self.assertEqual(len(daily(path)),1001)

    def test_reconciliation(self):
        with TemporaryDirectory() as folder:
            path=Path(folder)
            book=Workbook()
            sheet=book.active
            sheet.title='Model cavities'
            sheet.append(['Title'])
            sheet.append(['Columns'])
            sheet.append(['SYN-C','SYN-A','X',5])
            sheet.append(['SYN-C','SYN-B','Y',6])
            machine=book.create_sheet('Machines')
            machine['A3']='MC'
            machine['E3']=11
            book.save(path/'stage.xlsx')
            book=Workbook()
            sheet=book.active
            sheet.title='Machine shop MR (Stage 3A)'
            sheet['W4']='Total'
            for i in range(5,208):
                sheet[f'A{i}']='SYN-A'
                sheet[f'B{i}']='X'
                sheet[f'W{i}']=f'=SUM(C{i}:V{i})'
            sheet['B95']=None
            sheet['W11']=0
            for i in (229,230):
                sheet[f'B{i}']='SYN-A'
                sheet[f'C{i}']=f'=SUMIFS(C5:C207,A5:A207,B{i})'
            sheet['A268']='Total'
            book.save(path/'layout.xlsx')
            result=compare(path/'stage.xlsx',path/'layout.xlsx')
            self.assertEqual(result['missingFromMR'],[6])
            self.assertEqual(result['unmatchedMR'],[95])
            self.assertEqual(result['missingMachines'],[11])
            self.assertEqual(result['changedTotals'],[11])
            self.assertEqual(result['repeatedSubtotals'],[229,230])
if __name__=='__main__':unittest.main()
