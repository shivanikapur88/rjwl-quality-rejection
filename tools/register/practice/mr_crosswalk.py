"""Private review only. Read identifiers and source rows, never punched figures."""
from collections import defaultdict, Counter
from openpyxl.styles import Alignment, Font, PatternFill
from openpyxl.utils import get_column_letter


def key(value):
    return ' '.join(str(value if value is not None else '').upper().split())


def compare(master, template):
    staged, detail = defaultdict(list), defaultdict(list)
    notes = []
    for customer, model, cavity, row in list(master.values)[2:]:
        if not key(model) or not key(cavity):
            raise ValueError("Incomplete staged pair")
        staged[key(model), key(cavity)].append(row)
    # The detail block ends before the monthly total and subtotal formulas.
    # Stop on layout drift rather than silently missing a newly added line.
    for i in range(5, 208):
        if template.cell(i, 23).value != f'=SUM(C{i}:V{i})':
            raise ValueError(f'Check the MR layout at row {i}')
        model, cavity = (key(template.cell(i, c).value) for c in (1, 2))
        if model == '---' and not cavity:
            notes.append(('Detail placeholder', '', '', '', i))
        elif not model or not cavity:
            notes.append(('Incomplete MR row', model, cavity, '', i))
        else:
            detail[model, cavity].append(i)
    for i in range(208, template.max_row+1):
        if key(template.cell(i, 2).value) == '---' and str(template.cell(i,3).value).startswith('=SUMIFS'):
            notes.append(('Subtotal placeholder', '', '', '', i))
        if str(template.cell(i,23).value)==f'=SUM(C{i}:V{i})' and not str(template.cell(i,3).value).startswith('=SUMIFS') and key(template.cell(i,1).value) in {m for m,c in staged}:
            raise ValueError(f'Check the MR detail boundary at row {i}')
    def refs(rows):
        return ', '.join(map(str,rows))
    for model, cavity in sorted(staged.keys() | detail.keys()):
        a,b = staged[model,cavity], detail[model,cavity]
        status = ('Duplicate key' if max(len(a),len(b))>1 else
                  'Master only' if not b else 'MR only' if not a else 'Matched')
        notes.append((status, model, cavity, refs(a), refs(b)))
    return sorted(notes, key=lambda r:r[0]=='Matched')


def add_sheet(book, rows):
    s=book.create_sheet('MR crosswalk')
    s.sheet_view.showGridLines=False
    s.sheet_properties.tabColor='006963'
    s.sheet_properties.pageSetUpPr.fitToPage=True
    s.page_setup.orientation='landscape'
    s.page_setup.paperSize=s.PAPERSIZE_A4
    s.page_setup.fitToWidth=1
    s.page_setup.fitToHeight=0
    s.print_title_rows='1:4'
    s.freeze_panes='B5'
    counts=Counter(r[0] for r in rows)
    for j,width in enumerate([30,54,24,21,21],1):
        s.column_dimensions[get_column_letter(j)].width=width
    lines=[['PRIVATE    /    MR TEMPLATE AND CAVITY MASTER'],
           ['   •   '.join(f'{k}  {v}' for k,v in counts.items())],
           ['Keys ignore case and extra spaces. Review master-only pairs before changing the template. Placeholders are excluded from matches.'],
           ['Review','Model key','Cavity key','Master row','MR row']]
    for i,row in enumerate(lines+rows,1):
        if i<4:
            s.merge_cells(start_row=i,end_row=i,start_column=1,end_column=5)
        s.row_dimensions[i].height=33 if i<=4 else max(25,18*(1+len(row[1])//38))
        for j,value in enumerate(row,1):
            c=s.cell(i,j,value)
            if isinstance(value,str):
                c.data_type='s'
            dark=i in (1,4)
            c.fill=PatternFill('solid',fgColor='16324B' if i==1 else '006963' if i==4 else
                'FFEDCE' if i>4 and j==1 and value!='Matched' else 'EAF4F6' if i%2==0 else 'FFFFFF')
            c.font=Font(name='Calibri',size=15 if i==1 else 11,bold=dark or j==1,color='FFFFFF' if dark else '15344E')
            c.alignment=Alignment(vertical='center',indent=1,wrap_text=True)
    s.auto_filter.ref=f'A4:E{s.max_row}'
    s.oddFooter.left.text='PRIVATE    /    INTERNAL REVIEW ONLY'
    s.oddFooter.right.text='&P  /  &N'
