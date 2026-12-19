"""Synthetic master and MR boundary regression."""
from collections import Counter
from openpyxl import Workbook
from mr_crosswalk import compare, add_sheet

master = Workbook().active
master.append(['Synthetic'])
master.append(['customer','model','cavity','row'])
master.append(['SYN-C',' SYN-a ','01',3])
master.append(['SYN-C','SYN-B','1',4])
book=Workbook()
s=book.active
for i in range(5,208):
    s.cell(i,1,'---')
    s.cell(i,23,f'=SUM(C{i}:V{i})')
s['A5']='SYN-A'
s['B5']='01'
s['A6']='SYN-A'
s['B6']='1'
for i in [249,250]:
    s.cell(i,2,'---')
    s.cell(i,3,'=SUMIFS()')
rows=compare(master,s)
assert Counter(r[0] for r in rows)=={'Matched':1,'Detail placeholder':201,'Master only':1,'MR only':1,'Subtotal placeholder':2}
add_sheet(book,rows)
assert ('Matched','SYN-A','01','3','5') in rows
s['B6']='01'
assert ('Duplicate key','SYN-A','01','3','5, 6') in compare(master,s)
s['W120']=None
try:
    compare(master,s)
except ValueError:
    print('PASS layout drift, exact matches, distinct keys, duplicates and placeholders')
else:
    raise AssertionError('Changed detail layout accepted')

s['W120']='=SUM(C120:V120)'
s['A208']='SYN-NEW'
s['B208']='001'
s['W208']='=SUM($C208:$V208)'
assert ('MR only','SYN-NEW','001','','208') in compare(master,s)
s['A209']='Total'
s['C209']='=SUM(C5:C208)'
s['W209']='=SUM(W5:W208)'
assert len(compare(master,s))>0
s['A210']='SYN-other'
s['B210']='01'
for val in (None,'=SUM(C210:V210)'):
    s['W210']=val
    try: compare(master,s)
    except ValueError as e: assert '210' in str(e)
    else: raise AssertionError('Skipped displaced row')
print('PASS expanded detail with absolute references and displaced rows')
