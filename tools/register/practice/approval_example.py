"""Generate the synthetic R110 example. No input data or macros."""
from pathlib import Path
import sys
from openpyxl import Workbook
from openpyxl.styles import Font, Alignment, PatternFill
from openpyxl.utils import get_column_letter


def build():
    book = Workbook()
    s = book.active
    s.title = 'Approval movements'
    s.sheet_view.showGridLines = False
    s.freeze_panes = 'C6'
    s.sheet_properties.pageSetUpPr.fitToPage = True
    s.sheet_properties.tabColor = '007568'
    s.page_setup.orientation = 'landscape'
    s.page_setup.paperSize = s.PAPERSIZE_A4
    s.page_setup.fitToHeight = s.page_setup.fitToWidth = 1
    s.print_area = 'A1:H21'
    s.oddFooter.left.text = 'R110    /    SYNTHETIC EXAMPLE'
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
    line(2,'Synthetic example only. The comparison starts at an illustrative baseline. No reporting cutoff has been selected.')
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
    return book


if __name__=='__main__':
    with Path(sys.argv[1]).open('xb') as stream:
        build().save(stream)
