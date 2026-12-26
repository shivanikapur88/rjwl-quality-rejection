"""Private GDC allocation preparation. No upload, API access or inferred IDs."""
from datetime import date, datetime
from pathlib import Path
from openpyxl import load_workbook
from openpyxl.styles import Font, PatternFill
from openpyxl.worksheet.datavalidation import DataValidation
from openpyxl.workbook.defined_name import DefinedName
from openpyxl.utils import get_column_letter
from maker_flow import HEADERS, ID_TAB, LABEL_TAB, visible_assignments
import argparse
import json

LABELS = ['Production day','Cell','Machine code','Model','Cavity']
SHEET = LABEL_TAB


def label(v, address):
    if not isinstance(v,str) or not v or v.strip()!=v or v.startswith(('=','+','-','@')) or not v.isprintable():
        raise ValueError(f'{address} – use an exact text code')
    return v


def prepare(book, staged):
    """Populate review choices only. These choices do not assert an allocation."""
    s=book.create_sheet(SHEET)
    s.append(LABELS)
    choices=book.create_sheet('Review choices')
    machines=[r for r in list(staged['Machines'].values)[2:] if r[0]=='GDC']
    models=list(staged['Model cavities'].values)[2:]
    choices.append(['Cells','Machines','Models','Cavities'])
    sources=[[r[2] for r in machines],[r[3] for r in machines],
             [r[1] for r in models],[r[2] for r in models]]
    for i,values in enumerate(sources,1):
        col=get_column_letter(i)
        if not values or None in values:
            raise ValueError('Incomplete review catalogue')
        items=sorted(set(label(str(v),'Reference') for v in values))
        if i >= 3 and '0' not in items: items.append('0')
        for n,item in enumerate(items,2):
            choices.cell(n,i,item).number_format='@'
        name='ReviewList'+col
        book.defined_names.add(DefinedName(name,attr_text=f"'Review choices'!${col}$2:${col}${len(items)+1}"))
        rule=DataValidation(type='list',formula1=name,allow_blank=False,showErrorMessage=True)
        rule.error='Select a listed code. Request a master review for a missing choice.'
        s.add_data_validation(rule)
        target=get_column_letter(i+1)
        rule.add(f'{target}2:{target}1001')
        s.column_dimensions[target].number_format='@'
    s.column_dimensions['A'].number_format='yyyy-mm-dd'
    s.auto_filter.ref='A1:E1001'
    for tab in (s,choices):
        tab.sheet_view.showGridLines=True
        tab.freeze_panes='A2'
        tab.print_title_rows='1:1'
        tab.page_setup.paperSize=tab.PAPERSIZE_A4
        tab.page_setup.orientation='landscape'
        tab.sheet_properties.pageSetUpPr.fitToPage=True
        tab.page_setup.fitToWidth=1
        tab.page_setup.fitToHeight=0
        tab.row_dimensions[1].height=29
        for c in tab[1]:
            c.fill=PatternFill('solid',fgColor='114562')
            c.font=Font(color='FFFFFF',bold=True)
            tab.column_dimensions[c.column_letter].width=35 if 'Model' in c.value else 22
    guide=book['Guide']
    for text in ['Alternatively, use Prepare by label. Select the four codes for one production date. Keep the ID sheet blank.',
                 'For an idle machine select 0 for both model and cavity. Do not mix with active rows for that machine.',
                 'The dropdowns are separate lists. An approved active register reference must validate each complete combination.',
                 'Review choices are independent columns. The same row number does not link items across columns.',
                 'Send proposed rows for private validation. No sheet publishes assignments or supplies register IDs.']:
        guide.append([text])
        cell=guide.cell(guide.max_row,1)
        cell.font=Font(color='14354A',size=11)
        cell.fill=PatternFill('solid',fgColor='E1F4F1')
        guide.row_dimensions[guide.max_row].height=34
        from openpyxl.styles import Alignment
        cell.alignment=Alignment(wrap_text=True,vertical='center')
    book.active=book.index(guide)


def convert(book, catalog, day):
    visible_assignments(book,book[SHEET],ID_TAB)
    lookup={}
    forward=[{}, {}, {}]
    reverse=[{}, {}, {}]
    for i,r in enumerate(catalog,1):
        if len(r)!=7:
            raise ValueError(f'Reference row {i} – expected four labels and three IDs')
        cell,machine,model,cavity=[label(v,f'Reference row {i}') for v in r[:4]]
        ids=tuple(r[4:])
        if any(type(n)!=int or not 0<n<=2147483647 for n in ids):
            raise ValueError(f'Reference row {i} – invalid ID')
        key=(cell,machine,model,cavity)
        if key in lookup:
            raise ValueError(f'Reference row {i} – repeated combination')
        for j,k in enumerate([machine,model,(model,cavity)]):
            if forward[j].setdefault(k,ids[j])!=ids[j] or reverse[j].setdefault(ids[j],k)!=k:
                raise ValueError(f'Reference row {i} – ambiguous ID')
        lookup[key]=ids
    s=book[SHEET]
    if [c.value for c in s[1]]!=LABELS or s.auto_filter.ref!='A1:E1001':
        raise ValueError('Restore original label columns and filter')
    output=[','.join(HEADERS)]
    used=set()
    declarations={}
    for i,row in enumerate(s.iter_rows(min_row=2),2):
        if all(c.value is None for c in row):
            continue
        if i>1001 or i!=len(output)+1 or s.row_dimensions[i].hidden:
            raise ValueError(f'Check gap, hidden row or filter at A{i}')
        for c in row:
            if c.data_type in ('e','f'):
                raise ValueError(f'{c.coordinate} – remove formula or error')
        d=row[0].value
        if isinstance(d,datetime) and d.time()==datetime.min.time():
            d=d.date()
        if d not in (day,day.isoformat()):
            raise ValueError(f'A{i} – check production day')
        idle = all(type(c.value) in (int,str) and str(c.value)=='0' for c in row[3:5])
        key=tuple(label(c.value,c.coordinate) for c in row[1:3])+( (0,0) if idle else tuple(label(c.value,c.coordinate) for c in row[3:5]) )
        if idle and (key[0],key[1],'0','0') in lookup:
            raise ValueError(f'D{i}:E{i} – ambiguous zero in the reference list')
        ids=lookup.get(key)
        if idle:
            match=next((v for k,v in lookup.items() if k[:2]==key[:2]),None)
            ids=(match[0],0,0) if match else None
        if ids is None or ',' in key[0] or len(key[0])>40:
            raise ValueError(f'B{i}:E{i} – combination absent or invalid')
        if key in used:
            raise ValueError(f'B{i}:E{i} – duplicate assignment')
        if ids[0] in declarations and (idle or declarations[ids[0]]):
            raise ValueError(f'C{i} – do not mix a zero with another row for this machine')
        declarations[ids[0]]=idle
        used.add(key)
        output.append(','.join([day.isoformat(),key[0],*map(str,ids)]))
    if not used:
        raise ValueError('No assignment rows')
    return '\n'.join(output)+'\n'


if __name__=='__main__':
    cli=argparse.ArgumentParser(description=__doc__)
    cli.add_argument('book',type=Path)
    cli.add_argument('reference',type=Path)
    cli.add_argument('day',type=date.fromisoformat)
    cli.add_argument('preview',type=Path)
    p=cli.parse_args()
    if any(f.resolve().is_relative_to(Path(__file__).resolve().parents[3]) for f in [p.book,p.reference,p.preview]):
        cli.error('Use private paths outside Git')
    ref=json.loads(p.reference.read_text(encoding='utf-8'))
    if ref['day']!=p.day.isoformat():
        cli.error('Reference date mismatch')
    result=convert(load_workbook(p.book,keep_links=False),ref['activeRows'],p.day)
    with p.preview.open('x',encoding='utf-8') as f:
        f.write(result)
