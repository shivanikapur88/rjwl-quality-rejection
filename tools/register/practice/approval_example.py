"""Generate the synthetic R125 example. No input data or macros."""
from pathlib import Path
import shutil
import sys
import tempfile
from openpyxl import Workbook
from openpyxl.styles import Font, Alignment, PatternFill
from openpyxl.utils import get_column_letter


def build():
    book = Workbook()
    s = book.active
    s.title = 'Approval movements'
    s.sheet_view.showGridLines = False
    s.freeze_panes = 'C6'
    s.print_title_rows = '1:5'
    s.sheet_properties.pageSetUpPr.fitToPage = True
    s.sheet_properties.tabColor = '007568'
    s.page_setup.orientation = 'landscape'
    s.page_setup.paperSize = s.PAPERSIZE_A4
    s.page_setup.fitToHeight = s.page_setup.fitToWidth = 1
    s.print_area = 'A1:H21'
    s.oddFooter.left.text = 'R125    /    SYNTHETIC EXAMPLE'
    s.oddFooter.right.text = '&P  /  &N'
    for j, width in enumerate([23, 36, 13, 12, 12, 14, 15, 15],1):
        s.column_dimensions[get_column_letter(j)].width = width

    def line(i, *cells, section=False, accent=False):
        dark = section or accent
        bg = '10354C' if section else '007568' if accent else 'E4F4F0' if i in [9,13] else 'F1F6FA' if i%2 else 'FFFFFF'
        s.row_dimensions[i].height = 34 if i in [1,5,15] else 24
        if len(cells)==1:
            s.merge_cells(start_row=i,end_row=i,start_column=1,end_column=8)
        for j, text in enumerate(cells,1):
            c=s.cell(i,j,text)
            c.font=Font(name='Calibri',size=16 if i==1 else 11,bold=dark or i in [9,13],color='FFFFFF' if dark else '14354C')
            c.fill=PatternFill('solid',fgColor=bg)
            c.alignment=Alignment(vertical='center',horizontal='left' if j<=2 else 'right',wrap_text=True,indent=1)
            if j==8 and i in [6,9,13]:
                c.number_format='0.00%'

    line(1,'Plant Head review   /   How approvals change the reported rate',section=True)
    line(2,'Synthetic example only. The comparison starts at the beginning of the production day.')
    line(3,'Rows with a plus or minus are changes. Green rows show the resulting totals. Rework is counted in operations.')
    line(4,'01   /   Original bookings approved after the baseline and an amendment',accent=True)
    line(5,'Step','Reason','Gross','Setting','MR','Rework','Actual','MR rate',section=True)
    def rate(i):
        return [f'=C{i}-D{i}',f'=IF(G{i}>0,ROUND(E{i}/G{i},4),"")']
    line(6,'Baseline','Previously reported',200,0,1,2,*rate(6))
    line(7,'Amendment','MR corrected from 1 to 2',0,0,1,0)
    line(8,'Originals','100 wheels and 3 MR approved',100,0,3,0)
    line(9,'First revision','After new approvals',*[f'=SUM({k}6:{k}8)' for k in 'CDEF'],*rate(9))
    line(10,'02   /   Reclassification, reversal and separate rework movement',accent=True)
    line(11,'Reclassification','Move 2 MR wheels to setting',0,2,-2,0)
    line(12,'Reversal + rework','Reverse 3 MR and add 1 operation',0,0,-3,1)
    line(13,'Second revision','After adjustments',*[f'=SUM({k}9,{k}11:{k}12)' for k in 'CDEF'],*rate(13))
    line(14,'03   /   Reconcile reported changes with approved decisions',accent=True)
    line(15,'Measure','Comparison','Gross','Setting','MR','Rework','Actual','Rate (pp)',section=True)
    for i, n, label in [(16,9,'First revision'),(17,13,'Second revision')]:
        line(i,label,'Change from baseline',*[f'={k}{n}-{k}6' for k in 'CDEFG'],f'=ROUND(100*(H{n}-H6),2)')
        s[f'H{i}'].number_format='+0.00;-0.00;0.00'
    line(18,'Actual production equals gross less setting. The MR rate divides MR by actual production.')
    line(19,'The first revision adds four MR wheels and 100 gross wheels. The rate moves from 0.50% to 1.67%, up 1.17 percentage points.')
    line(20,'The second revision leaves two setting wheels, zero MR and 298 actual wheels. Rework changes independently.')
    line(21,'This example is separate from the worked shift and the report examples. It does not change the register.',section=True)
    # Keep alternative links outside the posting path until the plant selects a rule.
    s = book.create_sheet('Candidate days')
    s.sheet_view.showGridLines = False
    s.freeze_panes = 'C6'
    s.print_title_rows = '1:5'
    s.sheet_properties.pageSetUpPr.fitToPage = True
    s.sheet_properties.tabColor = 'B77717'
    s.page_setup.orientation = 'landscape'
    s.page_setup.paperSize = s.PAPERSIZE_A4
    s.page_setup.fitToHeight = s.page_setup.fitToWidth = 1
    s.print_area = 'A1:H20'
    s.oddFooter.left.text = 'R125    /    REVIEW ONLY'
    for j,width in enumerate([18,22,15,15,13,13,17,17],1):
        s.column_dimensions[get_column_letter(j)].width=width
    line(1,'Output exceptions   /   Which next production day applies?',section=True)
    line(2,'Synthetic MC booking SYN-001. One MR on 28 June, shift S2. Production was zero. The monthly loss stays in June.')
    line(3,'Edit the gross or setting counts below. The two candidate dates use different matching rules. Neither posts a change.')
    line(4,'01   /   Daily production after detection, ordered by production day',accent=True)
    line(5,'Day','Machine','Model','Gross','Setting','Actual','Model only','Both keys')
    from datetime import date, timedelta
    for i,(machine,model,gross,setting) in enumerate([
            ('SYN-1','SYN-A',0,0),('SYN-1','SYN-A',4,4),('SYN-2','SYN-A',12,0),
            ('SYN-1','SYN-B',6,0),('SYN-1','SYN-A',20,2)],6):
        line(i,date(2036,6,28)+timedelta(days=i-6),machine,model,gross,setting,
             f'=D{i}-E{i}',f'=IF(AND(A{i}>A$6,F{i}>0,C{i}=C$6),A{i},"")',
             f'=IF(AND(ISNUMBER(G{i}),B{i}=B$6),A{i},"")')
        for j in (1,7,8): s.cell(i,j).number_format='dd mmm yyyy'
    line(11,'02   /   Candidate dates for SYN-001 within this example only',accent=True)
    for i,key,col in [(12,'Same model','G'),(13,'Same model and machine','H')]:
        line(i,'SYN-001',key,f'=IF(COUNT({col}7:{col}10)=0,"None",MIN({col}7:{col}10))')
        s.merge_cells(start_row=i,start_column=3,end_row=i,end_column=4)
        s.cell(i,3).number_format='dd mmm yyyy'
        s.row_dimensions[i].height=36
    line(14,'The model runs on a different machine before it runs on the original machine. The second option crosses month-end.')
    line(15,'03   /   Please decide before any allocation',accent=True)
    line(16,'Which matching rule applies? Should casting also match the cell and cavity?')
    line(17,'Does a day used entirely for setting count? Should a later shift on the detection day qualify?')
    line(18,'May the candidate cross month-end? What happens if the count changes or the rejection is reversed?')
    line(19,'The dates illustrate positive actual production only. There is no carry-forward or second rejection in the register.')
    line(20,'Use the Reply sheet to record the decision. These examples do not affect reports or the DPR.',section=True)
    return book


if __name__=='__main__':
    # R125: LibreOffice stores the results, so that a viewer that does not calculate (a phone, a mail preview) shows them too.
    target = Path(sys.argv[1])
    if target.exists():
        raise FileExistsError(target)
    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'worked_shift'))
    from worked_shift import recalc
    with tempfile.TemporaryDirectory() as folder:
        build().save(Path(folder) / target.name)
        shutil.copy(recalc(str(Path(folder) / target.name)), target)
