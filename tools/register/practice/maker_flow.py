"""Stage a private maker matrix and optional reviewed daily assignments outside Git."""
import argparse
import json
from datetime import date, datetime
from pathlib import Path
from openpyxl import load_workbook, Workbook
from openpyxl.styles import Font, PatternFill

POINTS = ['1','2','3A','4','5']
HEADERS = ['Production day','Cell','Machine ID','Model ID','Cavity ID']

def clean(value):
    if not isinstance(value,str) or not value.strip() or value.startswith('='):
        raise ValueError('Expected a non-empty text label')
    return value.strip()

def checked_rows(sheet):
    for row in sheet.iter_rows():
        for cell in row:
            if cell.data_type == 'e':
                raise ValueError(f'Excel error at {sheet.title}!{cell.coordinate}')
        yield tuple(cell.value for cell in row)


def operations(path):
    book=load_workbook(path,read_only=True)
    try:
        first,second=book.worksheets
        summary=list(checked_rows(first))
        rows=list(checked_rows(second))
    finally:
        book.close()
    sections=[i for i,r in enumerate(rows) if str(r[0]).strip().lower()=='operations']
    if len(sections)!=5: raise ValueError('Expected five stage sections')
    result=[]
    for index,(point,start,end) in enumerate(zip(POINTS,sections,sections[1:]+[len(rows)])):
        expected=[clean(r[index*3+1]) for r in summary[1:] if r[index*3+1]]
        found=[]
        if str(summary[0][index*3]).replace(' ','').replace('-','').lower().find('stage'+point.lower())<0 or ('stage'+point.lower()) not in str(rows[start-1][0]).replace(' ','').replace('-','').lower():
            raise ValueError('Check stage order')
        for row in rows[start+1:end-1 if index<4 else end]:
            if not any(row): continue
            name=clean(row[0])
            causes=[clean(c) for c in row[1:] if c is not None]
            if not causes or len(set(c.casefold() for c in causes))!=len(causes):
                raise ValueError('Missing or repeated choice')
            result.append(dict(point=point,name=name,causes=causes))
            found.append(name)
        if expected!=found or len(set(found))!=len(found): raise ValueError('Operation lists disagree')
    return result

ID_TAB = 'Daily GDC mapping'
LABEL_TAB = 'Prepare by label'


def visible_assignments(book, sheet, other):
    """Use only one visible input. Never stage data hidden from the reviewer."""
    def norm(text):
        return str(text or '').strip().casefold()

    for tab in book.worksheets:
        if tab is sheet:
            continue
        # Copies and case-only renames must not conceal an alternative list.
        headers = [norm(cell.value) for cell in tab[1][:5]]
        if (norm(tab.title) not in (norm(ID_TAB), norm(LABEL_TAB))
                and headers[:2] != ['production day', 'cell']):
            continue
        for row in tab.iter_rows(min_row=2):
            for cell in row:
                if cell.value is None:
                    continue
                if not str(cell.value).strip():
                    raise ValueError(f'Clear whitespace at {tab.title}!{cell.coordinate}')
                if tab.title==other and not any(c.value is not None for r in sheet.iter_rows(min_row=2) for c in r):
                    raise ValueError(f'Use the reader for {other}!{cell.coordinate}. Keep the unused input empty.')
                raise ValueError(f'Use only one input (ID sheet or labels). Check {ID_TAB} and {LABEL_TAB} at {tab.title}!{cell.coordinate}')

    filters=[sheet.auto_filter, *(t.autoFilter for t in sheet.tables.values())]
    for filt in filters:
        if filt and filt.filterColumn:
            raise ValueError(f'Clear active filter at {sheet.title}!{filt.ref or "A1"} before review')
    for row in sheet.iter_rows(min_row=2):
        for cell in row:
            if cell.data_type == 'f':
                raise ValueError(f'Remove formula at {sheet.title}!{cell.coordinate} (row {cell.row})')
            if cell.value is not None and not str(cell.value).strip():
                raise ValueError(f'Clear whitespace at {sheet.title}!{cell.coordinate} (row {cell.row})')
    if sheet.sheet_state != 'visible':
        raise ValueError(f'Unhide {sheet.title}!A1 before review')
    from openpyxl.utils.cell import column_index_from_string, get_column_letter
    for key,dim in sheet.column_dimensions.items():
        # Grouped columns are represented by a single min/max range.
        first=dim.min or column_index_from_string(key)
        if (dim.hidden or dim.width==0) and first<=len(HEADERS):
            raise ValueError(f'Unhide required column at {sheet.title}!{get_column_letter(first)}1')
    for i,dim in sheet.row_dimensions.items():
        if (dim.hidden or dim.height==0) and (i==1 or any(c.value is not None for c in sheet[i])):
            raise ValueError(f'Unhide row or clear filter at {sheet.title}!A{i}')
    if sheet.sheet_format.zeroHeight:
        raise ValueError(f'Restore default row visibility at {sheet.title}!A1')


def daily(path):
    book=load_workbook(path,keep_links=False)
    try:
        sheet=book['Daily GDC mapping'] if 'Daily GDC mapping' in book else book.active
        visible_assignments(book,sheet,LABEL_TAB)
        from openpyxl.utils.cell import range_boundaries
        # Legacy unfiltered lists use all rows. A filter must cover the
        # header, all assignment columns and every populated data row.
        end=None
        if sheet.auto_filter.ref:
            left,top,right,end=range_boundaries(sheet.auto_filter.ref)
            if (left,top,right)!=(1,1,len(HEADERS)) or end is None or end<2:
                raise ValueError('Daily assignment filter must cover A1 through E and the last entry')
        def assignments():
            for number, row in enumerate(checked_rows(sheet),1):
                for column,value in enumerate(row[len(HEADERS):],len(HEADERS)+1):
                    if value is not None:
                        ref=sheet.cell(number,column).coordinate
                        raise ValueError(f'Unexpected value at {sheet.title}!{ref}. Use only columns A through E')
                yield row[:len(HEADERS)]
        rows=assignments()
        if list(next(rows, ()))!=HEADERS: raise ValueError('Check the assignment columns A1 through E1')
        gap=None
        result=[]
        seen={}
        declarations={}
        for number,r in enumerate(rows,2):
            if all(x is None for x in r):
                if number==2: raise ValueError('Start the assignment list at row 2')
                if gap is None: gap=number
                continue
            if gap is not None:
                raise ValueError(f'Blank assignment row {gap} before row {number}. Keep assignments together')
            if end and number>end:
                raise ValueError(f'Daily assignment row {number} exceeds the filter. Generate a larger template with --template-rows')
            d,cell,machine,model,die=r
            try:
                if isinstance(d,datetime):
                    if d.time()!=datetime.min.time(): raise ValueError('Use a production day without a time')
                    d=d.date()
                if not isinstance(d,date): d=date.fromisoformat(str(d))
                if d==date.min or (result and d.isoformat()!=result[0]['day']):
                    raise ValueError('Use one production day per workbook')
                idle = all(type(x) is int and x == 0 for x in (model,die))
                if machine in declarations and (idle or declarations[machine]):
                    raise ValueError('An idle machine needs exactly one row and no assignments')
                if not all(type(x) is int and 0<x<=2147483647 for x in ((machine,) if idle else (machine,model,die))):
                    raise ValueError('Use positive register IDs up to 2147483647')
                cell=clean(cell)
                if len(cell)>40 or not cell.isprintable() or cell.startswith('='):
                    raise ValueError('Check the casting cell')
                declarations[machine]=idle
                key=(cell,machine,model,die)
                if key in seen: raise ValueError(f'Duplicate of row {seen[key]}')
                seen[key]=number
                result.append(dict(day=d.isoformat(),cell=cell,machineId=machine,modelId=model,dieId=die))
            except ValueError as e:
                raise ValueError(f'Daily assignment row {number} – {e}') from e
        if not result:raise ValueError('Empty daily list')
        return result
    finally:
        book.close()

def append_day(previous, ops, incoming, day):
    # Retain days that may still have queued punches. Never decide a same-day
    # replacement, deletion or matrix revision on behalf of the reviewer.
    if previous.get('operations') != ops:
        raise ValueError('Matrix changed. Review the revision separately')
    prior=previous.get('assignments')
    if not isinstance(prior,list) or not incoming or any(x['day']!=day for x in incoming):
        raise ValueError('Supply a single complete production day')
    if any(x['day']==day for x in prior):
        raise ValueError('Day already staged. Review changes separately')
    return prior+incoming

def main():
    a=argparse.ArgumentParser()
    a.add_argument('workbook',type=Path)
    a.add_argument('output',type=Path)
    a.add_argument('--daily',type=Path)
    a.add_argument('--template',type=Path)
    a.add_argument('--previous',type=Path,help='Existing reviewed matrix to preserve')
    a.add_argument('--day',type=date.fromisoformat,help='Production date for the new assignment list')
    a.add_argument('--template-rows',type=int,default=1000,help='Number of rows covered by the review template')
    p=a.parse_args()
    if not 1<=p.template_rows<=1048575: a.error('Choose between 1 and 1048575 rows')
    last=p.template_rows+1
    if (p.previous or p.day) and not (p.previous and p.daily and p.day):
        a.error('Use --previous, --daily and --day together')
    for path in (p.output,p.template):
        if path and (path.resolve().is_relative_to(Path(__file__).resolve().parents[3]) or path.exists()):
            raise ValueError('Use a fresh private path outside the repository')
    ops=operations(p.workbook)
    body=dict(operations=ops,assignments=daily(p.daily) if p.daily else [])
    if p.previous:
        body['assignments']=append_day(json.loads(p.previous.read_text()),ops,body['assignments'],p.day.isoformat())
    if p.template:
        book=Workbook()
        s=book.active
        s.title='Daily GDC mapping'
        s.append(HEADERS)
        for c in s[1]:
            c.fill=PatternFill('solid',fgColor='113851')
            c.font=Font(color='FFFFFF',bold=True)
            s.column_dimensions[c.column_letter].width=24
        s.freeze_panes='A2'
        s.auto_filter.ref=f'A1:E{last}'
        s.sheet_view.showGridLines=True
        s.sheet_properties.pageSetUpPr.fitToPage=True
        s.page_setup.paperSize=s.PAPERSIZE_A4
        s.page_setup.fitToWidth=1
        from openpyxl.worksheet.datavalidation import DataValidation
        s.row_dimensions[1].height=28
        s.sheet_view.showGridLines=False
        s.print_title_rows='1:1'
        for col in "ABCDE":s.column_dimensions[col].width=24
        ids=DataValidation(type='whole',operator='between',formula1='1',formula2='2147483647',allow_blank=False)
        ids.showErrorMessage=True
        ids.error='Use a positive register ID'
        s.add_data_validation(ids)
        ids.add(f'C2:C{last}')
        ids2=DataValidation(type='whole',operator='between',formula1='0',formula2='2147483647',allow_blank=False)
        ids2.showErrorMessage=True
        ids2.error='Use positive IDs or enter zero in both model and die for an idle machine'
        s.add_data_validation(ids2)
        ids2.add(f'D2:E{last}')
        from openpyxl.formatting.rule import FormulaRule
        from openpyxl.styles import Alignment
        s.page_setup.orientation='landscape'
        s.sheet_format.defaultRowHeight=21
        s.column_dimensions['A'].number_format='yyyy-mm-dd'
        s.column_dimensions['B'].number_format='@'
        s.column_dimensions['B'].width=36
        for col in "ABCDE":
            s.column_dimensions[col].fill=PatternFill('solid',fgColor='EBF5FF')
        for c in s[1]:
            c.alignment=Alignment(horizontal='center',vertical='center')
        day=DataValidation(type='custom',formula1='AND(ISNUMBER(A2),A2>0,A2=INT(A2),A2=$A$2)',allow_blank=False)
        day.showErrorMessage=True
        day.error='Start at row 2 and use the same date on every row.'
        s.add_data_validation(day)
        day.add(f'A2:A{last}')
        cells=DataValidation(type='textLength',operator='between',formula1='1',formula2='40',allow_blank=False)
        cells.showErrorMessage=True
        cells.error='Enter a casting cell of up to 40 characters.'
        s.add_data_validation(cells)
        cells.add(f'B2:B{last}')
        for formula in ['AND(COUNTA($A2:$E2)>0,OR(COUNTA($A2:$E2)<5,$A2<>$A$2))',
                        f'AND(COUNTA($A2:$E2)=5,COUNTIFS($A$2:$A${last},$A2,$B$2:$B${last},$B2,$C$2:$C${last},$C2,$D$2:$D${last},$D2,$E$2:$E${last},$E2)>1)']:
            s.conditional_formatting.add(f'A2:E{last}',FormulaRule(formula=[formula],fill=PatternFill('solid',fgColor='FFDEAA')))
        tips=book.create_sheet('Guide')
        tips.column_dimensions['A'].width=110
        tips.sheet_view.showGridLines=False
        tips.page_setup.paperSize=tips.PAPERSIZE_A4
        tips.sheet_properties.pageSetUpPr.fitToPage=True
        tips.page_setup.fitToWidth=1
        for i,line in enumerate([
            'GDC   /   Daily assignment review',
            'Use a separate copy for one production day. Enter the date as YYYY-MM-DD.',
            'Use register IDs for machine, model and cavity. Do not substitute display numbers.',
            'One row represents one valid combination. Repeat a machine for each eligible model and cavity.',
            'Idle machine: one row for the machine with model and cavity both 0. This is not an approved output count.',
            'Review missing cells, idle machines and changes separately. Do not overwrite an earlier day.',
            f'Start at row 2. This template covers {p.template_rows} rows. Request a larger template for longer lists.',
            'Amber marks incomplete entries, different dates or repeated combinations.',
            'Use text for cell codes. The browser preview does not supply register IDs or allocate work.',
            'Use trial configuration checks to verify links to active machines, models and cavities.',
            'This blank template does not activate a roster or authorise installation.'],1):
            c=tips.cell(i,1,line)
            c.font=Font(name='Calibri',size=12,bold=i==1,color='FFFFFF' if i==1 else '13304B')
            c.fill=PatternFill('solid',fgColor='006E70' if i==1 else 'E8F3F6' if i%2==0 else 'FFFFFF')
            tips.row_dimensions[i].height=26
        book.save(p.template)
    with p.output.open('x') as f: json.dump(body,f,ensure_ascii=False,indent=2)
    print(len(ops),'operations',sum(len(x['causes']) for x in ops),'choices',len(body['assignments']),'daily rows')

if __name__=='__main__':main()
