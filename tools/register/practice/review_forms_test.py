"""Synthetic review-only forms. No input workbook is needed."""
from io import BytesIO
from openpyxl import Workbook,load_workbook
from review_forms import add_forms

book=Workbook()
add_forms(book,[('MC','ReworkOperation','3A-test','test'),('MC','ReworkCause','3A-test','SYN A'),
                ('MC','MR',None,'SYN B'),('PT','CRAM',None,'SYN C'),('GDC','Casting',None,'SYN D')],
          [('Matched','SYN-X','03','2','5'),('Master only','=SYN-Y','01','3','')],[6,8])
stream=BytesIO()
book.save(stream)
stream.seek(0)
w=load_workbook(stream)
assert w['MR decisions'].max_row==5 and w['MR decisions']['B5'].data_type=='s'
assert w['MR decisions']['C5'].value=='01'
assert w['Machine decisions'].max_row==6
assert w['Choice review'].max_row==10 and w['Choice review']['E8'].value=='SYN A'
assert w['Choice review']['E7'].value=='test' and w['Choice review']['B5'].value=='Warm-up'
assert w['Access review'].max_row==24 and w['Trial evidence'].max_row==16
for sheet in w.worksheets[1:]:
    assert sheet.data_validations.count==1
    for row in list(sheet.values)[4:]:
        assert row[-1] is None and row[-2] is None
assert w['Rate and DPR review'].max_row==12
print('PASS six review tabs, exact text keys, dropdowns and blank decisions')
