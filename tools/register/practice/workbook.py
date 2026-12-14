from pathlib import Path
import openpyxl as x,sys,os,shutil
from openpyxl.utils import get_column_letter as L
from openpyxl.styles import Font,Alignment,PatternFill
from copy import copy
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'worked_shift'))
os.chdir(sys.argv[1])
import worked_shift as ws
fx=ws.load()
layout=ws.build(fx,'example.xlsx')
w=x.load_workbook('example.xlsx')
s=w['Machine shop MR']
s['I4']='DENT MR'
for i in range(5,9):
 for j in range(3,23):
  k=s.cell(i,j)
  k.value=k.value.replace('I$4','"DENT"').replace('"<>CRAM"','"Setting"' if j==8 else '"MR"')
s['A11']='Each punch counts one wheel. SETTING is included in Total. DENT MR is the display name for DENT at machining.'
def bar(r,title):
 s.merge_cells(start_row=r,end_row=r,start_column=1,end_column=23)
 c=s.cell(r,1,title);c.font=Font(name='Calibri',size=12,bold=True,color='FFFFFF')
 c.fill=PatternFill('solid',fgColor='155064');c.alignment=Alignment(vertical='center',indent=1);s.row_dimensions[r].height=26
bar(13,'Customer and model summary   /   Same punches, grouped across cavities')
s['A14']='Customer';s['B14']='Model'
for j in range(1,24):
 c=s.cell(14,j)
 if j>2:c.value=s.cell(4,j).value
 c._style=copy(s.cell(4,3)._style) if j>2 else copy(s['A3']._style)
s.row_dimensions[14].height=125
for r in (15,16):
 s[f'A{r}']=f"='Machining formula'!B{r-13}"
 s[f'B{r}']=f"='Machining formula'!A{r-13}"
 for j in range(3,24):
  l=L(j);s.cell(r,j,f'=SUMIF($A$5:$A$8,$B{r},{l}$5:{l}$8)')
s['A17']='Total'
for j in range(3,24):
 l=L(j);s.cell(17,j,f'=SUM({l}15:{l}16)')
s.column_dimensions['A'].width=23;s.column_dimensions['B'].width=21
for r in (9,17):
 for c in s[r]:
  c.fill=PatternFill('solid',fgColor='DCF2EA');c.font=Font(bold=True,color='0A594A')
bar(19,'S1 example   /   The percentage uses production after removing setting wheels')
for r,(label,ref,note) in enumerate([('A','C','Total machined, including setting'),('B','D','Rejection including setting'),('C','E','Setting wheels already counted in B'),('D = A − C','F','Production used for the percentage'),('E = B − C','G','Rejection excluding setting'),('E ÷ D × 100','H','Rejection percentage for the shift'),('D − E',None,'Balance after setting and MR only. Other loss types have not been deducted.')],20):
 s[f'A{r}']=label;s[f'B{r}']=f"='Machining formula'!{ref}9" if ref else '=B23-B24'
 s.merge_cells(start_row=r,end_row=r,start_column=3,end_column=23)
 s[f'C{r}']=note;s.row_dimensions[r].height=20
s['B25'].number_format='0.00"%"'
s.sheet_properties.pageSetUpPr.fitToPage=True;s.page_setup.orientation='landscape';s.page_setup.paperSize=s.PAPERSIZE_A3;s.page_setup.fitToWidth=1;s.page_setup.fitToHeight=1
s.freeze_panes='C5'
a=w['Read me'];a['A1']='Machine Shop review  |  Synthetic S1 example'
a['A8']='Machine shop MR shows counts by cavity, then by customer and model. Total includes setting. The register MR Total excludes setting.'
a['A19']='Which count do operators enter for 200 machined, including 4 setting and 6 other rejects? 200 gross, 196 excluding setting, or another count?'
a['A20']='The Machining formula sheet compares gross and net inputs. Deduct setting once only. An accepted-only count needs a separate calculation.'
a['A22']='S1 in the cavity column is a cavity code. This example covers one shift only. Monthly totals would combine S1 and S2.'
a['A23']='The MR totals and percentages are calculated. The example inputs are fixed to the existing rows. Change category and defect together.'
for r in (8,19,20,22,23):
 a.row_dimensions[r].height=34;a[f'A{r}'].alignment=Alignment(wrap_text=True,vertical='center')
for sheet in w:
 sheet.sheet_view.showGridLines=False if sheet==a else True
a['A1']='R85  |  Machine Shop review  |  Synthetic S1'
a['A8']='Machine shop MR includes setting in Total. The register shows both Total and MR excluding setting.'
a['A23']='Use the existing input rows only. Record one wheel per punch. Keep category and defect consistent.'
w.save('unrecalculated.xlsx')
assert ws.check(fx,layout,'unrecalculated.xlsx','worked_shift_register.json')
path=ws.recalc('unrecalculated.xlsx')
b=x.load_workbook(path,data_only=True);s=b['Machine shop MR']
assert not any(c.data_type=='e' for sheet in b for row in sheet for c in row)
for j in range(3,24):
 assert s.cell(9,j).value==s.cell(17,j).value
 for i in [15,16]:
  assert s.cell(i,j).value==sum(s.cell(z,j).value for z in range(5,9) if s.cell(z,1).value==s.cell(i,2).value)
assert [s[f'B{i}'].value for i in range(20,27)]==[200,10,4,196,6,3.06,190]
print('63 rollups and 7 S1 values matched')
shutil.copy(path,'Worked-shift.xlsx')
