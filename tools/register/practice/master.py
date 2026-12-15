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
 c.fill=PatternFill('solid',fgColor='17566A');c.font=Font(name="Calibri",bold=True,color='FFFFFF');c.alignment=Alignment(vertical="center",wrap_text=True)
s.row_dimensions[1].height=38;s.freeze_panes='D2';s.auto_filter.ref='A1:H301'
for i in range(2,302):
 s[f'C{i}'].number_format='@'
 for c in 'EF':s[f'{c}{i}'].number_format='yyyy-mm-dd'
v=DataValidation(type='list',formula1='"GDC,Machining"',showErrorMessage=True);s.add_data_validation(v);v.add('A2:A301')
s.sheet_view.showGridLines=False
s.sheet_properties.tabColor="106762"
s.sheet_properties.pageSetUpPr.fitToPage=True
s.page_setup.orientation='landscape'
s.page_setup.paperSize=s.PAPERSIZE_A3
s.page_setup.fitToWidth=1
s.page_setup.fitToHeight=0
s.print_title_rows='1:1'
s.oddHeader.left.text="QUALITY    /    EQUIPMENT"
s.oddHeader.right.text="Machine master    /    Blank template"
s.oddFooter.right.text="&P / &N"
for row in s.iter_rows(min_row=2,max_row=301):
 s.row_dimensions[row[0].row].height=25
 for cell in row:
  cell.font=Font(name='Calibri',size=11,color='153954',bold=cell.column==3)
  cell.fill=PatternFill('solid',fgColor=('DDF2EF' if cell.row%2==0 else 'EAF9F6') if cell.column==3 else ('ECF3F8' if cell.row%2==0 else 'FFFFFF'))
  cell.alignment=Alignment(vertical='center',horizontal='left',indent=1)
w.save(d/'Machine-master-blank.xlsx')
