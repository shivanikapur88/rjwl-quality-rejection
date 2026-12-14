from pathlib import Path
import sys
from openpyxl import Workbook
from openpyxl.styles import Font,PatternFill,Alignment
from openpyxl.worksheet.datavalidation import DataValidation
d=Path(sys.argv[1])
w=Workbook();s=w.active;s.title='Machine master'
s.append(['Shop','Station / line','Machine number as displayed','Machine name','In service from','In service through (optional)','Shift restriction if any','Notes'])
for c,width in zip(s[1],[22,25,38,28,24,34,31,42]):
 s.column_dimensions[c.column_letter].width=width
 c.fill=PatternFill('solid',fgColor='17566A');c.font=Font(bold=True,color='FFFFFF');c.alignment=Alignment(vertical="center",wrap_text=True)
s.row_dimensions[1].height=38;s.freeze_panes='D2';s.auto_filter.ref='A1:H301'
for i in range(2,302):
 s[f'C{i}'].number_format='@'
 for c in 'EF':s[f'{c}{i}'].number_format='yyyy-mm-dd'
v=DataValidation(type='list',formula1='"GDC,Machining"',showErrorMessage=True);s.add_data_validation(v);v.add('A2:A301')
w.save(d/'Machine-master-blank.xlsx')
