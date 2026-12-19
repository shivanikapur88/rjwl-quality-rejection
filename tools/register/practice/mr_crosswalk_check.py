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
