from pathlib import Path
import openpyxl as x,sys,os,shutil
from openpyxl.utils import get_column_letter as L
from openpyxl.styles import Font,Alignment,PatternFill
from openpyxl.formatting.rule import FormulaRule
from copy import copy
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'worked_shift'))
os.chdir(sys.argv[1])
import worked_shift as ws
fx=ws.load()
layout=ws.build(fx,'example.xlsx')
w=x.load_workbook('example.xlsx')
advice=" ".join(str(c.value) for row in w["Read me"] for c in row)
assert "New machining counts are gross" in advice and "until the plant answers" not in advice.lower()
s=w['Machine shop MR']
s['I4']='DENT MR'
for i in range(5,9):
 for j in range(3,23):
  k=s.cell(i,j)
  k.value=k.value.replace('I$4','"DENT"').replace('"<>CRAM"','"Setting"' if j==8 else '"MR"')
# Accept both the register code and the printed defect label, once each.
for i in range(5,9):
 c=s[f'I{i}']
 c.value += '+' + c.value[1:].replace('"DENT"', 'I$4')
s['A11']='One wheel per punch. Total includes SETTING. Both DENT and DENT MR count in the DENT MR column.'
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
s.sheet_properties.pageSetUpPr.fitToPage=True;s.page_setup.orientation='landscape';s.page_setup.paperSize=s.PAPERSIZE_A4;s.page_setup.fitToWidth=1;s.page_setup.fitToHeight=1
s.freeze_panes='C5'
a=w['Read me']
a['A1']='R124  |  Machine Shop Review  |  Synthetic S1'
a['A2']='All names, dates and figures in this example are fictional.'
a['A6']='Punches lists one row per wheel with its machine, model, cavity and casting date.'
a['A7']='Production shows the end-of-shift count for each machine.'
a['A8']='Machine shop MR shows totals by cavity and model. The total includes setting.'
a['A9']='Machining formula shows the rejection rate by model, customer and shift.'
a['A10']='Rej. Trends (day) shows the daily line exported to the DPR.'
a['A12']='Machining Formula'
a['A13']='A = gross production. B = all MR sheet rejects including setting. C = setting wheels.'
a['A14']='D = A − C. E = B − C. Final rejection % = E ÷ D × 100. Balance = D − E.'
a['A19']='Enter 200 machined wheels. Four setting punches and six MR punches give 10 in total.'
a['A20']='The system deducts setting once. MR balance = 196 − 6 = 190.'
a['A22']='S1 in the cavity column is a cavity code. The example covers a single shift.'
a['A23']='Edit existing rows only. Keep the category and defect consistent.'
f=w['Machining formula']
f['D1']='B · Rejections\nincluding setting'
f['E1']='C · Setting'
f['C1']='A · Gross\nproduction'
f['F1']='D · Net\nproduction\nA − C'
f['G1']='E · MR rejects\nB − C'
f['H1']='Rejection %\nE ÷ D × 100'
f['A11']='Use column H for the final rate. J independently checks the same denominator.'
f['A12']='Column K is an unadjusted comparison for checking only. Do not use it for reporting.'
f['A13']='The operator records the gross count. Enter each rejection and each setting wheel separately.'
f['A14']='The worked example gives 6 ÷ 196 = 3.06%.'
# Give the exported workbook the same reading order and contrast as the kit.
a['A16']='How the register calculates MR'
a['A17']='Setting wheels count towards the MR sheet total. They add zero to the MR count in the DPR.'
a['A18']='The DPR uses actual production after deducting setting once.'
s['C1']='Rejections by model and cavity'
s['A3']='Model'
s.merge_cells('C1:W1')
s.merge_cells('C3:W3')
s.merge_cells('A11:W11')
for row in range(11,15):
 f.merge_cells(start_row=row,start_column=1,end_row=row,end_column=11)
w['Rej. Trends (day)']['A4']='The DPR records zero under machine setting and reports the number of setting wheels separately.'
w['Rej. Trends (day)'].merge_cells('A4:N4')
# A fixed-size synthetic exercise. Check every punch, including CRAM,
# independently of the formula that totals Machine Shop rejects.
punches=w['Punches']
punches['K1']='Row check'
for i in range(2,19):
 pair=f"""COUNTIFS('Machine shop MR'!$A$5:$A$8,E{i},'Machine shop MR'!$B$5:$B$8,F{i})=1"""
 valid=f"""OR(AND(I{i}="MR",C{i}="Machine Shop",J{i}<>"SETTING",OR(J{i}="DENT",COUNTIF('Machine shop MR'!$C$4:$V$4,J{i})=1)),AND(I{i}="Setting",C{i}="Machine Shop",J{i}="SETTING"),AND(I{i}="CRAM",OR(C{i}="Machine Shop",C{i}="PT",C{i}="FI"),OR(J{i}="BORE SHIFT",J{i}="PIN DEEP",J{i}="HUB BEND")),AND(C{i}="GDC",OR(AND(I{i}="Warm-Up",J{i}="Warm-Up"),AND(I{i}="Casting",OR(J{i}="Pin Deep",J{i}="Cold Shot")))))"""
 # Keep physical stations and machines tied to this synthetic fixture, even
 # if someone inadvertently edits both the punches and the production list.
 literal=f'AND(ISERROR(FIND("*",E{i}&F{i}&J{i})),ISERROR(FIND("?",E{i}&F{i}&J{i})),ISERROR(FIND("~",E{i}&F{i}&J{i})))'
 machine=f'OR(AND(C{i}="Machine Shop",OR(D{i}="SYN-CNC-01",D{i}="SYN-CNC-02",D{i}="SYN-CNC-03")),AND(C{i}="GDC",OR(D{i}="SYN-GDC-01",D{i}="SYN-GDC-02",D{i}="SYN-GDC-03")),AND(C{i}="PT",D{i}="SYN-PT-LINE"),AND(C{i}="FI",D{i}="SYN-FI-LINE"))'
 day=f'IF(ISNUMBER(G{i}),G{i},DATE(VALUE(LEFT(G{i},4)),VALUE(MID(G{i},6,2)),VALUE(RIGHT(G{i},2))))'
 cast=f'AND(OR(H{i}="S1",H{i}="S2"),IF(ISNUMBER(G{i}),INT(G{i})=G{i},TEXT({day},"yyyy-mm-dd")=G{i}),{day}<=DATE(2031,6,3),{day}>=DATE(2031,6,3)-366,OR({day}<DATE(2031,6,3),H{i}="S1"))'
 clock=f'IF(ISNUMBER(B{i}),B{i},TIMEVALUE(B{i}))'
 machine=f'AND({machine},{clock}>=TIME(6,0,0),{clock}<TIME(18,0,0),OR(C{i}<>"GDC",COUNTIFS(Production!$C$2:$C$4,D{i},Production!$G$2:$G$4,F{i})=1))'
 machine=f'AND({machine},IF(OR(C{i}="GDC",C{i}="Machine Shop"),COUNTIFS(Production!$C$2:$C$7,D{i},Production!$D$2:$D$7,E{i})=1,TRUE()))'
 punches[f'K{i}']=f'=IFERROR(IF(OR(NOT(ISNUMBER(A{i})),A{i}<1,A{i}<>INT(A{i}),COUNTIF($A$2:$A$18,A{i})<>1),"Punch no.",IF(NOT({machine}),"Machine",IF(NOT({cast}),"Cast date",IF(AND({literal},{pair},{valid}),"OK","CHECK")))),"CHECK")'
punches.conditional_formatting.add("A2:K18",FormulaRule(formula=['$K2<>"OK"'],fill=PatternFill('solid',fgColor='FFE6C8'),font=Font(color='792B0F',bold=True)))
production=w['Production']
production['F1']='Row check'
for i in range(2,8):
 station=production[f'B{i}'].value
 number=production[f'C{i}'].value
 minimum=f'COUNTIFS(Punches!$D$2:$D$18,C{i},Punches!$I$2:$I$18,"MR")+COUNTIFS(Punches!$D$2:$D$18,C{i},Punches!$I$2:$I$18,"Setting")'
 production[f'F{i}']=f'=IFERROR(IF(AND(B{i}="{station}",IF(B{i}="GDC",COUNTIFS(\'Machine shop MR\'!$A$5:$A$8,D{i},\'Machine shop MR\'!$B$5:$B$8,G{i})=1,G{i}=""),C{i}="{number}",OR(D{i}="SYN-MODEL-A",D{i}="SYN-MODEL-B"),ISNUMBER(E{i}),E{i}>={minimum},E{i}<=99999,INT(E{i})=E{i}),"OK","CHECK"),"CHECK")'
production.conditional_formatting.add("A2:G7",FormulaRule(formula=['$F2<>"OK"'],fill=PatternFill('solid',fgColor='FFE6C8'),font=Font(color='792B0F',bold=True)))
a['A24']='Fixed example. Edit rows 2–18 only. CRAM examples are BORE SHIFT, PIN DEEP and HUB BEND. Check column K.'
for sheet,widths,freeze,headers in [
 (a,[110],None,[1,5,12,16]),
 (w['Punches'],[8,12,14,17,21,12,18,15,15,30,14],'C2',[1]),
 (w['Production'],[12,16,18,22,16,16,14],'B2',[1]),
 (s,[25,24]+[8]*20+[11],'C5',[3,4,13,14,19]),
 (f,[21,23,15,15,14,17,17,18,18,21,21],'C2',[1]),
 (w['Rej. Trends (day)'],[18]*14,'B2',[1])]:
 sheet.sheet_view.showGridLines=False
 sheet.freeze_panes=freeze
 sheet.column_dimensions.clear()
 for i,width in enumerate(widths,1):
  sheet.column_dimensions[L(i)].width=width
 sheet.sheet_properties.pageSetUpPr.fitToPage=True
 sheet.page_setup.orientation='landscape'
 sheet.page_setup.paperSize=sheet.PAPERSIZE_A4
 sheet.page_setup.fitToWidth=1
 sheet.page_setup.fitToHeight=1
 if sheet==a: sheet.page_setup.orientation='portrait'
 for row in sheet.rows:
  r=row[0].row
  header=r in headers
  vertical=sheet==s and r in (4,14)
  note=sheet==a or sheet==f and r>=11 or sheet==s and r in (1,11,13,19) or sheet.title.startswith('Rej.') and r==4
  sheet.row_dimensions[r].height=(148 if vertical else 78 if header and sheet in (f,w['Rej. Trends (day)']) else 34 if header or note else 23)
  for c in row:
   if c.value is None: continue
   total=(sheet==s and r in (9,17,25,26)) or (sheet==f and r in (6,7,9))
   c.font=Font(name='Calibri',size=14 if sheet==a and header else 11,bold=header or total,color='FFFFFF' if header else '142F43')
   c.fill=PatternFill('solid',fgColor='134B60' if header else 'D5EFEA' if total else 'F0F6FA' if r%2==0 else 'FFFFFF')
   c.alignment=Alignment(horizontal='left' if note or sheet==s and (c.column==1 or r>=20 and c.column==3) else 'center',vertical='center',wrap_text=True,text_rotation=90 if vertical and 3<=c.column<=22 else 0)
 sheet.sheet_properties.tabColor='106762' if sheet in [f,s] else '173954'
 sheet.oddHeader.left.text='QUALITY    /    SYNTHETIC SHIFT'
 sheet.oddHeader.right.text='S1    /    03 JUN 2031'
 sheet.oddFooter.left.text='REVIEW COPY     /     &A'
 sheet.oddFooter.right.text='&P / &N'
 sheet.page_margins.left=sheet.page_margins.right=.35
 if sheet.title in ('Punches','Production'):
  sheet.auto_filter.ref=sheet.dimensions
  for cell in sheet[1]:cell.fill=PatternFill('solid',fgColor='12324A')
 if sheet==a:
  sheet.row_dimensions[1].height=46
  sheet['A1'].fill=PatternFill('solid',fgColor='12324A')
 if sheet==f:
  for r in (2,3,6,7,9):
   for col in 'HJK':sheet[f'{col}{r}'].number_format='0.00"%"'
  for c in sheet[9]:
   c.fill=PatternFill('solid',fgColor='106762')
   c.font=Font(name='Calibri',size=12,bold=True,color='FFFFFF')
  sheet.row_dimensions[9].height=32
# A typed value outside the example layout must never silently reduce MR.
ok = ('AND(COUNTIF(Production!F2:F7,"OK")=6,COUNTA(Punches!A:J)=COUNTA(Punches!A1:J18),COUNTIF(Punches!K2:K18,"OK")=17,'
      'COUNTA(Production!A:G)=COUNTA(Production!A1:G7),W9-H9=COUNTIF(Punches!I2:I18,"MR"),H9=COUNTIF(Punches!I2:I18,"Setting"),'
      'COUNT(Production!E5:E7)=3,MIN(Production!E5:E7)>=0,'
      'SUMPRODUCT(--(MOD(Production!E5:E7,1)<>0))=0,'
      + "'Machining formula'!C9=SUM(Production!E5:E7),"
      + "'Machining formula'!C2>='Machining formula'!D2,'Machining formula'!C3>='Machining formula'!D3)")
s['A10']='=IF(IFERROR('+ok+',FALSE),"Checks passed","Check inputs")'
s.merge_cells('B10:W10')
s['B10']='=IF(A10="Checks passed","MR and setting totals match the punches. Use the four model and cavity pairs on Machine shop MR.","Rates withheld. Check Punches K and Production F. Remove any extra rows before using totals.")'
f.merge_cells('A10:K10')
f['A10']="""='Machine shop MR'!A10&"    /    "&'Machine shop MR'!B10"""
for sheet,cells,span in [(s,['A10','B10'],'A10:W10'),(f,['A10'],'A10:K10')]:
 sheet.row_dimensions[10].height=35
 for address in cells:
  c=sheet[address]; c.font=Font(name='Calibri',size=11,bold=True,color='12473C')
  c.fill=PatternFill('solid',fgColor='E0F2EC')
  c.alignment=Alignment(wrap_text=True,vertical='center',indent=1)
 sheet.conditional_formatting.add(span, FormulaRule(formula=['LEFT($A$10,12)="Check inputs"'],
    fill=PatternFill('solid',fgColor='FFE6C8'),font=Font(color='792B0F',bold=True)))
for r in (2,3,6,7,9):
 for col in 'HJK':
  c=f[f'{col}{r}']
  c.value=f"""=IF('Machine shop MR'!$A$10="Checks passed",{c.value[1:]},"CHECK")"""
# The DPR is also an output. Do not publish partial figures after an invalid edit.
for cell in w['Rej. Trends (day)'][2]:
 if cell.data_type == 'f':
  cell.value=f"""=IF('Machine shop MR'!$A$10="Checks passed",{cell.value[1:]},"CHECK")"""
trend=w['Rej. Trends (day)']
# A misclassified non-machining punch is excluded. Keep the valid MR subtotal
# visible only if the machining population and all production rows are complete.
trend['H2']='=IF(AND(COUNTIF(Production!F2:F7,"OK")=6,COUNTA(Production!A:G)=COUNTA(Production!A1:G7),COUNTA(Punches!A:J)=COUNTA(Punches!A1:J18),COUNTIFS(Punches!C2:C18,"Machine Shop",Punches!K2:K18,"<>OK")=0,COUNTIF(Punches!K2:K18,"OK")+COUNTIFS(Punches!C2:C18,"GDC",Punches!I2:I18,"MR",Punches!K2:K18,"CHECK")=17),COUNTIFS(Punches!I2:I18,"MR",Punches!C2:C18,"Machine Shop",Punches!K2:K18,"OK"),"CHECK")'
trend['A4'] = '''=IF('Machine shop MR'!A10="Checks passed","The DPR records zero under machine setting and reports the number of setting wheels separately.","Check inputs before using the DPR. The MR subtotal excludes invalid punches.")'''
s['B26']='=IF(A10="Checks passed",B23-B24,"CHECK")'
a['A23']='Edit existing rows only. Use the listed model and cavity pairs. Check row 10 of the MR sheet before relying on totals.'
f['A14']='Original example only. 200 machined less 4 setting wheels and 6 MR leaves a balance of 190.'
# Compare the changing register example with independently entered figures.
# Never derive the reference column from the same punches being checked.
rc=w.create_sheet("Shift reconciliation")
rc.freeze_panes="B6"
rc.sheet_view.showGridLines=False
rc.sheet_properties.pageSetUpPr.fitToPage=True
rc.page_setup.orientation='landscape'
rc.page_setup.paperSize=rc.PAPERSIZE_A4
rc.page_setup.fitToWidth=rc.page_setup.fitToHeight=1
rc.print_area='A1:E18'
for j,width in enumerate([38,20,22,21,24],1):
 rc.column_dimensions[L(j)].width=width
def caption(row,text):
 rc.merge_cells(start_row=row,end_row=row,start_column=1,end_column=5)
 rc.cell(row,1,text)
caption(1,'R124    /    Machine Shop    •    Shift reconciliation')
caption(2,'Synthetic S1 example    /    03 June 2031    /    Gross production basis for review')
caption(3,'Enter comparison counts in the three yellow cells. Use the same day, shift and scope as the register.')
for j,t in enumerate(['Quantity','Register','Reference','Difference','Check'],1):
 rc.cell(5,j,t)
for row,(name,source,reference) in enumerate([
 ('A    Total wheels machined','C',200),('C    Setting rejects','E',4),
 ('E    Other machining rejects','G',6),('B    Total rejects','D','=C7+C8'),
 ('D    Excluding setting','F','=C6-C7'),('Balance after setting and MR',None,'=C10-C8'),
 ('Rejection rate','H','=IFERROR(ROUND(C8/C10*100,2),"CHECK")')],6):
 rc.cell(row,1,name)
 expr=f"'Machining formula'!{source}9" if source else 'B10-B8'
 rc.cell(row,2,f'''=IF('Machine shop MR'!A10="Checks passed",{expr},"CHECK")''')
 rc.cell(row,3,reference)
 rc.cell(row,4,f'=IFERROR(IF(AND($E$14="Valid",ISNUMBER(B{row})),ROUND(B{row}-C{row},2),"CHECK"),"CHECK")')
 rc.cell(row,5,f'=IF(ISNUMBER(D{row}),IF(D{row}=0,"Matched","Review"),"Check inputs")')
for row in (9,10,11):
 rc[f'C{row}']=f'=IFERROR(IF($E$14="Valid",{rc[f"C{row}"].value[1:]},"CHECK"),"CHECK")'
rc['A14']='Reference counts'
rc['E14']='=IFERROR(IF(AND(COUNT(C6:C8)=3,MIN(C6:C8)>=0,C6=INT(C6),C7=INT(C7),C8=INT(C8),C6>C7,C6>=C7+C8),"Valid","Check inputs"),"Check inputs")'
rc['A15']='Overall comparison'
rc['E15']='=IF(COUNT(D6:D12)<>7,"Check inputs",IF(COUNTIF(E6:E12,"Matched")=7,"Matched","Review"))'
caption(16,'Difference = register minus reference. The rate difference is in percentage points (pp).')
caption(17,'Use a separate source for setting. The DPR setting column adds zero and cannot supply this count.')
caption(18,'The day line is comparable here only because the example has one shift. This check does not approve a shift.')
for row in range(1,19):
 rc.row_dimensions[row].height=32 if row==1 else 24
 for col in range(1,6):
  cell=rc.cell(row,col)
  dark=row in (1,5,15)
  colour='143752' if row==1 else '00685F' if dark else 'FFF0B9' if col==3 and 6<=row<=8 else 'E6F1F6' if row%2==0 else 'F6FAFC'
  cell.fill=PatternFill('solid',fgColor=colour)
  cell.font=Font(name='Calibri',size=16 if row==1 else 11,bold=dark or col==5,color='FFFFFF' if dark else '143752')
  cell.alignment=Alignment(vertical='center',horizontal='right' if 2<=col<=4 else 'left',indent=1,wrap_text=True)
for col in 'BCD':
 rc[f'{col}12'].number_format='0.00" pp"' if col=='D' else '0.00"%"'
for target,first in [('E6:E12',6),('E15',15)]:
 rc.conditional_formatting.add(target,FormulaRule(formula=[f'E{first}<>"Matched"'],fill=PatternFill('solid',fgColor='FFE2CC'),font=Font(color='762500',bold=True)))
for page in w:
    page.print_title_rows = '1:' + str(page[page.freeze_panes].row - 1 if page.freeze_panes else 1)
w.save('unrecalculated.xlsx')
path=ws.recalc('unrecalculated.xlsx')
assert ws.check(fx,layout,path,'worked_shift_register.json', recalculated=True)
b=x.load_workbook(path,data_only=True);s=b['Machine shop MR']
assert s['A10'].value=='Checks passed'
assert not any(c.data_type=='e' for sheet in b for row in sheet for c in row)
for j in range(3,24):
 assert s.cell(9,j).value==s.cell(17,j).value
 for i in [15,16]:
  assert s.cell(i,j).value==sum(s.cell(z,j).value for z in range(5,9) if s.cell(z,1).value==s.cell(i,2).value)
assert [s[f'B{i}'].value for i in range(20,27)]==[200,10,4,196,6,3.06,190]
assert b['Shift reconciliation']['E15'].value=='Matched'
print('63 rollups and 7 S1 values matched')
shutil.copy(path,'Worked-shift.xlsx')
