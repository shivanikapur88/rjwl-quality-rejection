from datetime import date
import unittest
from openpyxl import Workbook,load_workbook
from tempfile import TemporaryDirectory
from pathlib import Path
from daily_labels import convert,prepare,SHEET
from maker_flow import HEADERS,daily,ID_TAB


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

    def test_r130_idle_declaration(self):
        for n in (0, '0'):
            self.s['D2']=n
            self.s['E2']=n
            self.assertIn('SYN-A,4,0,0',convert(self.w,self.refs,self.day))
        self.s.append([self.day,*self.row])
        with self.assertRaisesRegex(ValueError,'mix'):
            convert(self.w,self.refs,self.day)

    def test_r130_zero_is_atomic(self):
        with TemporaryDirectory() as d:
            path=Path(d)/'assignments.xlsx'
            b=Workbook()
            b.active.title=ID_TAB
            b.active.append(HEADERS)
            b.active.append([self.day,'SYN-A',4,0,0])
            b.save(path)
            self.assertEqual(0,daily(path)[0]['dieId'])
            b.active['E2']=6
            b.save(path)
            with self.assertRaises(ValueError):
                daily(path)
            b.active['E2']=0
            b.active.append([self.day,'SYN-A',4,5,6])
            b.save(path)
            with self.assertRaises(ValueError):
                daily(path)

    def test_r119_symmetric_guards(self):
        with TemporaryDirectory() as d:
            path=Path(d)/'assignments.xlsx'
            def read(ids):
                self.w.save(path)
                if ids: return daily(path)
                return convert(load_workbook(path),self.refs,self.day)
            for ids in [True,False]:
                for case in ['mixed','hidden','group','column','tab','normal']:
                    with self.subTest(ids=ids,case=case):
                        self.setUp()
                        sheet=self.w[ID_TAB] if ids else self.s
                        if ids or case=='mixed':
                            self.w[ID_TAB].append([self.day,'SYN-B',11,12,13])
                        if ids and case!='mixed': self.s.delete_rows(2)
                        if case=='normal':
                            if ids:
                                del self.w[SHEET]
                                self.assertEqual(read(True)[0]['machineId'],11)
                            else: self.assertIn('SYN-A,4,5,6',read(False))
                            continue
                        if case=='hidden': sheet.row_dimensions[2].hidden=True
                        if case=='group': sheet.column_dimensions.group('B','D',hidden=True)
                        if case=='column': sheet.column_dimensions['C'].hidden=True
                        if case=='tab': sheet.sheet_state='hidden'
                        with self.assertRaisesRegex(ValueError,{'mixed':'Daily GDC mapping and Prepare by label','hidden':'A2',
                                'group':'B1','column':'C1','tab':'A1'}[case]):
                            read(ids)

    def test_r120_ambiguous_or_filtered_inputs(self):
        for ids in (False,True):
            for case in ('case','copy','criteria','formula','spaces','width'):
                with self.subTest(ids=ids,case=case), TemporaryDirectory() as d:
                    self.setUp()
                    sheet=self.w[ID_TAB] if ids else self.s
                    if ids:
                        self.s.delete_rows(2)
                        sheet.append([self.day,'SYN-B',11,12,13])
                    if case=='case':
                        other=self.w[SHEET if ids else ID_TAB]
                        name=other.title.upper()
                        other.title='tmp'
                        other.title=name
                        other.append([self.day,*self.row] if ids else [self.day,'SYN-B',11,12,13])
                    if case=='copy': self.w.copy_worksheet(sheet)['B2']='SYN-Z'
                    if case=='criteria':
                        if ids: sheet.auto_filter.ref='A1:E2'
                        sheet.auto_filter.add_filter_column(1,['SYN-Z'])
                    if case=='formula': sheet['C2']='=1+3'
                    if case=='spaces': sheet['B2']='  '
                    if case=='width': sheet.column_dimensions['C'].width=0
                    path=Path(d)/'inputs.xlsx'
                    self.w.save(path)
                    # openpyxl omits width=0 on save. Model the explicit Excel XML instead.
                    if case=="width":
                        from zipfile import ZipFile
                        from xml.etree import ElementTree as xml
                        with ZipFile(path) as archive:
                            content={n:archive.read(n) for n in archive.namelist()}
                        target=f"xl/worksheets/sheet{self.w.index(sheet)+1}.xml"
                        root=xml.fromstring(content[target])
                        tag='{http://schemas.openxmlformats.org/spreadsheetml/2006/main}'
                        cols=root.find(tag+'cols')
                        if cols is None:
                            cols=xml.Element(tag+'cols')
                            root.insert(list(root).index(root.find(tag+'sheetData')),cols)
                        col=cols.find(tag+'col[@min="3"]')
                        if col is None: col=xml.SubElement(cols,tag+'col',min='3',max='3')
                        col.set('width','0')
                        content[target]=xml.tostring(root)
                        with ZipFile(path,"w") as archive:
                            for name,data in content.items(): archive.writestr(name,data)
                    with self.assertRaises(ValueError):
                        if ids: daily(path)
                        else: convert(load_workbook(path),self.refs,self.day)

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
