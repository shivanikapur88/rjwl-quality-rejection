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

def operations(path):
    first,second=load_workbook(path,read_only=True).worksheets
    rows=list(second.values)
    sections=[i for i,r in enumerate(rows) if str(r[0]).strip().lower()=='operations']
    if len(sections)!=5: raise ValueError('Expected five stage sections')
    result=[]
    for index,(point,start,end) in enumerate(zip(POINTS,sections,sections[1:]+[len(rows)])):
        expected=[clean(r[index*3+1]) for r in list(first.values)[1:] if r[index*3+1]]
        found=[]
        if str(first.cell(1,1+index*3).value).replace(' ','').replace('-','').lower().find('stage'+point.lower())<0 or ('stage'+point.lower()) not in str(rows[start-1][0]).replace(' ','').replace('-','').lower():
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

def daily(path):
    sheet=load_workbook(path,read_only=True).active
    rows=iter(sheet.values)
    if list(next(rows))!=HEADERS: raise ValueError('Check the assignment columns')
    result=[]
    for r in rows:
        if all(x is None for x in r):continue
        d,cell,machine,model,die=r
        if isinstance(d,datetime): d=d.date()
        if not isinstance(d,date): d=date.fromisoformat(str(d))
        if not all(type(x) is int and x>0 for x in (machine,model,die)):raise ValueError('Use positive register IDs')
        item=dict(day=d.isoformat(),cell=clean(cell),machineId=machine,modelId=model,dieId=die)
        if item in result: raise ValueError('Duplicate assignment')
        result.append(item)
    if not result:raise ValueError('Empty daily list')
    return result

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
    p=a.parse_args()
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
        s.auto_filter.ref='A1:E1001'
        s.sheet_view.showGridLines=True
        s.sheet_properties.pageSetUpPr.fitToPage=True
        s.page_setup.paperSize=s.PAPERSIZE_A4
        s.page_setup.fitToWidth=1
        from openpyxl.worksheet.datavalidation import DataValidation
        s.row_dimensions[1].height=28
        s.sheet_view.showGridLines=False
        s.print_title_rows='1:1'
        for col in "ABCDE":s.column_dimensions[col].width=24
        ids=DataValidation(type='whole',operator='greaterThan',formula1='0',allow_blank=False)
        ids.showErrorMessage=True
        ids.error='Use a positive register ID'
        s.add_data_validation(ids)
        ids.add('C2:E1001')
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
            'Review missing cells, idle machines and changes separately. Do not overwrite an earlier day.',
            'This blank template does not activate a roster or authorise installation.'],1):
            c=tips.cell(i,1,line)
            c.font=Font(name='Calibri',size=12,bold=i==1,color='FFFFFF' if i==1 else '13304B')
            c.fill=PatternFill('solid',fgColor='006E70' if i==1 else 'E8F3F6' if i%2==0 else 'FFFFFF')
            tips.row_dimensions[i].height=26
        book.save(p.template)
    with p.output.open('x') as f: json.dump(body,f,ensure_ascii=False,indent=2)
    print(len(ops),'operations',sum(len(x['causes']) for x in ops),'choices',len(body['assignments']),'daily rows')

if __name__=='__main__':main()
