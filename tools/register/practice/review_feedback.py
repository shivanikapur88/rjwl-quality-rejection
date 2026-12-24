"""R127 private review workbook generator. See README for required inputs."""
from pathlib import Path
from openpyxl import Workbook,load_workbook
from openpyxl.styles import Font,Alignment,PatternFill
from openpyxl.utils import get_column_letter
from openpyxl.worksheet.datavalidation import DataValidation
from openpyxl.worksheet.pagebreak import Break
from mr_crosswalk import compare,add_sheet
import os,fitz,json
os.umask(0o077)
import sys
d=Path(sys.argv[1]).resolve()
if any((a/'.git'/'HEAD').exists() or (a/'.git').is_file() for a in (d,*d.parents)):
 raise ValueError('Choose a private directory outside the repository')

out=d/'for-review'
src=load_workbook(d/'stage.xlsx')
m=load_workbook(sys.argv[2],keep_links=False)
cross=compare(src['Model cavities'],m.active)
# R125: every count below comes from the staged master itself, so a different reference set cannot be described by old figures.
only=sum(x[0]=='Master only' for x in cross); pairs=list(src['Model cavities'].values)[2:]; machines=list(src['Machines'].values)[2:]
models=len({' '.join(str(r[1]).upper().split()) for r in pairs}); casting=sum(r[0]=='GDC' and bool(r[3]) for r in machines); machining=sum(r[0]=='MC' and bool(r[3]) for r in machines)
if any((out/f).exists() for f in ['03-Feedback.xlsx','05-Machine-links.xlsx']):
 raise FileExistsError('Create a fresh output directory to preserve existing feedback')
choices=json.loads((d/'choices.json').read_text())
w=Workbook()
w.remove(w.active)
def table(name,title,note,headers,widths,rows,write=(),h=49):
 s=w.create_sheet(name)
 for i,width in enumerate(widths,1):s.column_dimensions[get_column_letter(i)].width=width
 s.sheet_view.showGridLines=False
 s.freeze_panes='B5'
 s.sheet_properties.tabColor='006963'
 s.sheet_properties.pageSetUpPr.fitToPage=True
 s.page_setup.orientation='landscape'
 s.page_setup.paperSize=s.PAPERSIZE_A4
 s.page_setup.fitToWidth=1
 s.page_setup.fitToHeight=0
 s.print_title_rows='1:4'
 s.oddFooter.left.text='R127   /   PRIVATE REVIEW'
 s.oddFooter.right.text='&P   /   &N'
 for i,line in enumerate([[title],[note],['R127     /     INTERNAL REVIEW ONLY      •      Return feedback through the approved channel.'],headers]+rows,1):
  if i<4:s.merge_cells(start_row=i,end_row=i,start_column=1,end_column=len(headers))
  s.row_dimensions[i].height=[0,35,36,25,30][i] if i<5 else h
  for j,v in enumerate(line,1):
   c=s.cell(i,j,v)
   if isinstance(v,str):c.data_type='s'
   dark=i in (1,4)
   editable=j in write and i>4
   c.font=Font(name='Calibri',size=16 if i==1 else 11,bold=dark or j==1,color='FFFFFF' if dark else '16548E' if editable else '16324B')
   c.fill=PatternFill('solid',fgColor='16324B' if i==1 else '006963' if i==4 else 'DCEEFF' if editable else 'EAF4F6' if i%2==0 else 'FFFFFF')
   c.alignment=Alignment(vertical='center',wrap_text=True,indent=1)
 s.auto_filter.ref='A4:'+get_column_letter(len(headers))+str(s.max_row)
 return s
q=[
('A2','MR layout',(f'Which of the {only} master-only pairs should appear in the MR layout? ' if only else 'Which model and cavity pairs of your master are missing from the MR layout? The practice page lists only the pairs on that layout. ')+'May the four detail and two subtotal placeholders be removed?'),
('A3a','Morning shift','What may be booked before the 09:00–10:00 update? If an earlier allocation applies, specify start and cut-off times and the rule after a holiday.'),
('A3b','Publication','Who may publish, replace or restore a list? May they publish a previous or future day? Does a partial update replace one cell or the whole list?'),
('A3c','Offline changes','If a tablet saves before a replacement list is published, should the original valid assignment apply when it reconnects?'),
('A3d','Roster coverage','Must idle machines have an assignment? How should a non-working station, shift or day affect publication?'),
('B4','HOLD deadline','Is the deadline 24 hours from placement or the end of the next production day? Does confirmation, maker Save or server receipt stop the clock?'),
('B7','Overdue HOLD','Who should handle an overdue HOLD? How should Quality record the decision if confirmation or delivery is late?'),
('C7a','Idle reporting','Does a confirmed zero complete reporting for an idle machine? What should happen if a rejection exists without a count?'),
('C7b','Later production','Which later count applies to a loss on an idle day? Include matching keys, setting-only days, later shifts, month-end and corrections.'),
('C8','Cavity rates','Should casting production follow the report period or the original casting date and shift? Please share the stage calculation workbook.'),
('C9','Machine links','For PO, PT and FI, does the maker select the inspection machine, source machine or neither? Explain any shared links in 05-Machine-links.xlsx.'),
('C10','Warnings','Should CRAM contribute to the production warning? Which day should GDC rework be checked against?'),
('D9','Report access','Which shop and plant reports may each Shop QM, Plant QM, HOD and Plant Head view or download?'),
('D11','Offline exceptions','How should an offline entry be handled after final month lock or without valid shift attendance evidence?'),
('E11','Shift calendar','Confirm the historical casting schedule and whether S1 can begin before 06:00.'),
('E12','Operator screens','Review defect sequence, descriptions, rework options, Hindi labels, readability and touch controls at all five stages. Use Screen feedback for details.'),
('D12','Late rework','May late PASS or FAIL results update a final month’s rework tables? If frozen, where should later results appear?'),
('D13','Approval levels','Two levels remain required under confirmed rules. Is a fallback ever authorised? If so, by whom and under what conditions?'),
('B8','Overnight example','Would you like to practise an S2 HOLD after midnight, with the same production date?'),
('C10','CRAM comparison','If gross machining is one and two CRAM wheels are found, should the register flag this? Which period applies?'),
('D14','Queued entries','The tablet currently allows queued saves up to 30 days old, subject to other locks. What limit should apply?'),
('C7c','Shift comparison','Should a local overrun also be compared with another shift? Specify which shift and how to handle a month boundary.'),
('E13','DPR and reports','Please supply the revised blank DPR headings. Which changes are needed in the daily and monthly Excel and PDF reports?')]
table('Reply','01   /   Open decisions','Enter answers in blue. Record exceptions explicitly. Blank answers leave the question open.',['Ref','Topic','Question','Your reply'],[12,25,73,48],[[*r,''] for r in q],[4],64)
table('Confirmed','02   /   Rules in this review','These are the current instructions. Flag any discrepancy in the last column.',['Area','Applied rule','Example or boundary','Comment'],[24,56,51,34],[
 ['Machining','Enter gross. Deduct setting once from production and total rejection.','200 gross, 4 setting, 6 MR, 196 actual, 190 balance and 3.06% MR.',''],
 ['Other stages','PO uses casting. PT and FI use machining actual excluding setting.','2 PT rejects against 196 actual give 1.02%.',''],
 ['Casting','Cell, machine, model and cavity. Section Incharge updates the list daily from 09:00 to 10:00.','Morning carry remains undecided.',''],
 ['Traceability','One wheel per rejection. Record casting date, shift and cavity at all five stages.','S2 uses the production date. Maximum casting age is 366 days. Historical exceptions are retained.',''],
 ['HOLD','Section Incharge confirms the cavity. Maker records the rejection. Detection time is confirmation time.','Shop-specific tag, reusable after closure. Matching approval closes the HOLD. No release without rejection.',''],
 ['Approval','HOD approval only during the two days after month-end. The third day is final.','Valid queued entries retain the original detection day after shift closure.',''],
 ['Comparison','Use the start of the production day as the Plant Head baseline.','Review the approval movements example.',''],
 ['Coverage',f'{casting} casting and {machining} machining numbers, {models} models and {len(pairs)} model–cavity pairs.',f'{len({(c[0],c[1]) for c in choices if c[4]=="Rework"})} operations and {sum(c[4]=="Rework" for c in choices)} causes. The PO, PT and FI machines are examples.','']],[4],51)
toc=fitz.open(out/'02-Screens.pdf').get_toc()
assert len(toc)==33
s=table('Screen feedback','03   /   Screen review','Use the bookmark number in 02-Screens.pdf. Choose a result and explain any requested change.',['Page','Screen','Review result','Comment'],[12,52,23,65],[[i,t[1][2:].strip(),'',''] for i,t in enumerate(toc,1)],[3,4],43)
dv=DataValidation(type='list',formula1='"OK,Change,Question,Not tested"',allow_blank=True)
s.add_data_validation(dv);dv.add('C5:C37')
add_sheet(w,cross)
table('Machine coverage','05   /   Updated machine references','All revised numbers are included. Check the source rows and highlight any changes. These are private catalogue references only.',['Stage','Master row','Cell or section','Machine number','Comment'],[16,18,42,31,51],[[a,e,c,str(n),''] for a,b,c,n,e,*_ in list(src['Machines'].values)[2:]],[5],29)
from review_controls import add_controls,link_coverage
add_controls(table,choices)
w.save(out/'03-Feedback.xlsx')
w=Workbook();w.remove(w.active)
table('Instructions','Machine links   /   Proposed only','Review structure only. No figures are transferred and no mapping is activated.',['Tab','Action','Checks'],[23,70,56],[
 ['Roster','The GDC and MC references are supplied. Add the PO, PT and FI machine codes below the last row.','Use plain text. Keep leading zeroes and exact spelling.'],
 ['Machine links','Enter one proposed source for each downstream machine. Use PO to GDC and PT or FI to MC.','If multiple sources apply, explain the rule in Reply C9. Do not guess a single source.'],
 ['Return','Send only through the approved internal channel.','Keep personal details and production figures out of this workbook.']],h=65)
for title,head,rows in [('Roster',['Stage','Machine'],[[r[0],str(r[3])] for r in list(src['Machines'].values)[2:]]),('Machine links',['Stage','Downstream machine','Source stage','Production machine'],[])]:
 t=w.create_sheet(title);t.freeze_panes='A2';t.sheet_view.showGridLines=False;t.sheet_properties.pageSetUpPr.fitToPage=True
 t.page_setup.paperSize=t.PAPERSIZE_A4;t.page_setup.fitToWidth=1;t.page_setup.fitToHeight=0;t.print_title_rows='1:1'
 for i,k in enumerate(head,1):t.column_dimensions[get_column_letter(i)].width=27
 for i,r in enumerate([head]+rows+[[None]*len(head)]*120,1):
  t.row_dimensions[i].height=25
  for j,v in enumerate(r,1):
   c=t.cell(i,j,v);c.data_type='s';c.number_format='@'
   c.font=Font(name='Calibri',bold=i==1,color='FFFFFF' if i==1 else '16324B')
   c.fill=PatternFill('solid',fgColor='006963' if i==1 else 'DCEEFF' if not v else 'EAF4F6' if i%2==0 else 'FFFFFF')
   c.alignment=Alignment(vertical='center',indent=1)
link_coverage(table)
# LibreOffice stores the results of the Coverage formulas, for viewers that do not calculate.
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'worked_shift'))
from worked_shift import recalc
import shutil,tempfile
with tempfile.TemporaryDirectory() as tmp:
 w.save(Path(tmp)/'05-Machine-links.xlsx')
 shutil.copy(recalc(str(Path(tmp)/'05-Machine-links.xlsx')),out/'05-Machine-links.xlsx')
