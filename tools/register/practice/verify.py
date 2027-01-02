"""From the synthetic output directory, check the ZIP, bookmarks, PDF bounds and workbooks."""
import subprocess,sys,tempfile
from zipfile import ZipFile
from pathlib import Path
import fitz,openpyxl,io,base64,re
subprocess.run(["node", str(Path(__file__).with_name("r111-hindi.cjs")), "report.json"], check=True)
for test in ['r118_daily_test.py','r104_masters_test.py']:
 subprocess.run([sys.executable,str(Path(__file__).with_name(test))],check=True)
subprocess.run(['node',str(Path(__file__).with_name('r111-output.cjs'))],check=True)
with ZipFile('Register-R140-Browser-Kit.zip') as z:
 assert len(z.namelist())==57 and z.testzip() is None
 h=z.read('01-TRY-IN-BROWSER.html').decode()
 assert 'Physical die' in z.read('04-Production-Review.html').decode()
 assert 'const assistedExample={' in z.read('03-Dashboard-Practice.html').decode()
 with tempfile.TemporaryDirectory() as folder:
  target=Path(folder)/'example.html'
  target.write_bytes(z.read('03-Dashboard-Practice.html'))
  subprocess.run(['node',str(Path(__file__).with_name('r134.cjs')),str(target)],check=True)
  subprocess.run(['node',str(Path(__file__).with_name('r135.cjs')),str(target)],check=True)
 with tempfile.TemporaryDirectory() as temp:
  html=Path(temp)/'review.html'
  html.write_text(h, encoding='utf-8')
  subprocess.run(['node',str(Path(__file__).with_name('r118-hold.cjs')),str(html)],check=True)
 # Practice isolates the language preference and uses offline wording.
 expected=(Path(__file__).resolve().parents[3]/'src/Quality.Api/wwwroot/register/b14/i18n.js').read_text()
 expected=expected.replace("'qr.","'s87.qr.").replace("Astra's","Previous").replace("Astra","Review")
 expected=expected.replace("सभी एंट्री सर्वर तक पहुँच गई हैं", "अभ्यास की कतार खाली है। कोई डेटा नहीं भेजा गया।")
 expected=expected.replace("Every entry has reached the server","Practice queue clear. No data sent.")
 expected=expected.replace('  const HI = {\n',Path(__file__).with_name('hindi_practice.txt').read_text(encoding='utf-8'),1)   # R128: what only the practice page says in Hindi
 assert expected in h, 'Rebuild the kit with the reviewed translation table'
 assert 'R140 · Practice' in h and 'Practice as' in h and 'R128' not in Path(__file__).with_name('top').read_text(encoding='utf-8')
 assert "connect-src 'none'" in h and '14 November 2026' in h
 for file in ['Machine-master-blank.xlsx','Worked-shift.xlsx','Management-review.xlsx']:
  assert base64.b64encode(z.read(file)).decode() in h
  book=openpyxl.load_workbook(io.BytesIO(z.read(file)))
  assert all(str(sh.page_setup.paperSize)=='9' for sh in book),file
  with ZipFile(io.BytesIO(z.read(file))) as x:
   assert not any('externalLinks' in n or 'vbaProject' in n for n in x.namelist())
 w=openpyxl.load_workbook(io.BytesIO(z.read('Machine-master-blank.xlsx')),data_only=True)
 assert all(c.value is None for row in list(w.active.rows)[1:] for c in row)
 w=openpyxl.load_workbook(io.BytesIO(z.read('Worked-shift.xlsx')),data_only=True)
 for tab in ['Read me','Shift reconciliation']:
  assert w[tab]['A1'].value.startswith('R140 '), tab
 assert w['Rej. Trends (day)']['G2'].value==196
 assert w['Machine shop MR']['B26'].value==190
 assert [c.value for c in w['Machining formula'][9]][2:]==[200,10,4,196,6,3.06,6,3.06,3]
 for row in list(w['Punches'].values)[1:]:
  assert all(row[5:8]) and row[10]=='OK'
 for row in list(w['Production'].values)[1:]:
  assert bool(row[6])==(row[1]=='GDC') and row[5]=='OK'
 d=fitz.open(stream=z.read('02-Screens.pdf'),filetype='pdf')
 # R128 (D3): a long screen runs over up to four pages at a readable size; it is never squeezed into a strip on one page
 names=[title for _,title,_ in d.get_toc()]; first=[page for _,_,page in d.get_toc()]
 assert len(names)==48 and 48<=len(d)<=75
 for page in d:
  for im in page.get_image_info(): assert im['bbox'][2]-im['bbox'][0]>=250 and im['bbox'][3]<=page.rect.height,('unreadable screen page',page.number+1,im['bbox'])
 assert all(abs(page.rect.width-595)<2 and abs(page.rect.height-842)<2 for page in d)
 toc=d.get_toc();assert first[0]==1 and first==sorted(set(first)) and all(title.startswith(f"{i:02d}  ") for i,(_,title,_) in enumerate(toc,1))
 for n,p in enumerate(d,1):
  i=sum(x<=n for x in first)
  assert len(p.get_images())==1 and f'SCREEN {i:02d} / 48' in p.get_text()
  assert len([n for n in z.namelist() if n.startswith(f'Screens/{i:02d}-')])==1
  for line in p.get_text('blocks'):
   assert line[0]>=0 and line[2]<=p.rect.width+0.1
 print(f'PASS 57 files, 48 numbered images on {len(d)} readable PDF pages, three matching embedded Excel files, blank master, no external workbook links, correct totals')
import json
data=json.load(open('report.json'))
with ZipFile('Register-R140-Browser-Kit.zip') as z:
 w=openpyxl.load_workbook(io.BytesIO(z.read('Management-review.xlsx')),data_only=True)
 main=len(data['tables']); assert main==20 and w.sheetnames[:main]==[t['name'] for t in data['tables']]
 assert w.sheetnames[-1]=='Report index'
 assert w.sheetnames[-2]=='Die-wise layout'   # the plant's cavity sheet, checked below by its own columns
 for sh in w.worksheets[:-1]:
  assert sh['A2'].hyperlink.location=="'Report index'!A1"
  if sh.title.startswith('D '): assert sh['A4'].hyperlink
 labels=[(row[0].value,row[1].value) for row in list(w.worksheets[-1].rows)[6:]]
 assert len(set(labels))==len(labels)
 for row in list(w.worksheets[-1].rows)[6:]:
  for c in row[:2]:
   tab,ref=c.hyperlink.location.rsplit('!',1)
   assert w[tab[1:-1].replace("''","'")][ref].value
 extras=iter(w.worksheets[main:-2])
 def check_table(sh,table):
  assert sh.column_dimensions['A'].width==32
  assert sh.print_title_rows in ('$1:$6','1:6'),sh.title
  assert not sh.row_breaks.brk
  assert 'Baseline provisional' not in str(sh['A4'].value)
  scope=str(sh['A4'].value).split('Scope: ',1)[1].split('    /    ')[0]
  if ' | ' in table['name']: assert table['name'].split(' | ')[0] in scope.split(' • '),(sh.title,scope)
  else: assert scope=={'Stage performance':'All stages','Calculation definitions':'All stages','All stages by station':'All stages',
   'Approved rework by casting':'All stages','Received after shift close':'All shops','Casting production':'GDC',
   'Downstream link review':'PO • PT • FI','Downstream source exceptions':'PO • PT • FI','Cavity source exceptions':'MC • PO • PT • FI',
   'Rate comparison':'All stages','Rejects outside the analysis rate':'All stages','Rejects on days without a count':'All stages','Output exceptions':'GDC • MC',
   'Later positive output in selection':'GDC • MC','GDC rejection by cell and machine':'GDC',**{n:'All stages' for n in ('Stage-wise calculation','Which percentage is which',
   'Casting and plant rejection by group','Machining and CRAM by group','Plant rejection by defect','Quantities by approval status','Die-wise rejection','Cavity and plant totals',
   'Cavity rejection by defect','Bookings behind cavity rejection')}}.get(table['name'],'Machine Shop'),(sh.title,scope)
  assert table['name'] in sh['A1'].value
  for i,row in enumerate([table['columns']]+table['rows'],6):
   assert [c.value for c in sh[i]][:len(row)]==row,(sh.title,i)
  if table['rows']:
   totals=[r[0]=='Total' or len(r)>1 and r[1]=='Subtotal' for r in table['rows']]
   n=totals.index(True) if True in totals else len(totals)
   if not n or not all(totals[n:]): assert not sh.auto_filter.ref
   else: assert sh.auto_filter.ref and sh.auto_filter.ref.endswith(str(6+n))
  else: assert sh['A7'].value=='No matching entries'
  return 9+len(table['rows'])
 for t in data['tables']:
  sh=w[t['name']]
  line=check_table(sh,t)
  for part in t['breakdown']:
   if line>sh.max_row:
    sh=next(extras)
    line=check_table(sh,part)
    continue
   assert sh.page_setup.fitToHeight==1 and sh.cell(line,1).value==part['name'],(sh.title,line)
   for i,row in enumerate([part['columns']]+part['rows'],line+1):
    assert [c.value for c in sh[i]][:len(row)]==row,(sh.title,i)
   if not part['rows']:assert sh.cell(line+2,1).value=='No matching entries'
   line+=3+max(1,len(part['rows']))
  assert line>sh.max_row
 assert next(extras,None) is None
 assert len(w['Machine defect heatmap'].conditional_formatting)>=3
 assert [c.value for c in w['DPR reconciliation'][7]][1:7]==[6,6,200,196,4,'Matched']
 assert [c.value for c in w['Executive summary'][7]][1:5]==[200,4,6,3.06]
 stage=w['Stage performance']
 assert {row[0]:row[1:5] for row in list(stage.values)[6:11]}=={
    'GDC':(4,220,None,1.82),'MC':(6,196,4,3.06),'PO':(0,220,None,0),   # R128: the worked shift itself, as in Worked-shift.xlsx
    # R112 (plant reply C6): PT and FI over MC actual production excluding setting, with the setting deducted shown
    'PT':(1,196,4,0.51),'FI':(1,196,4,0.51)}
 assert any(row[:7]==(200,10,4,196,6,190,3.06) for tab in w for row in tab.values)
 assert not any('Net input' in str(row) for sheet in w for row in sheet.values)
 # R127: the confirmed stage-wise figures of this shift, each worked out here from its two quantities
 figures={row[1]:row[2:5] for row in list(w['Stage-wise calculation'].values)[6:22]}
 for name,(q,made) in {'GDC rejection':(4,220),'Post Operations rejection':(0,220),'Consolidated CR':(4,220),'Actual MR':(6,196),'Machine Shop CRAM':(1,196),'PT rejection':(1,196),
                       'FI rejection':(1,196),'Overall CRAM':(3,196),'Plant rejection':(13,220)}.items(): assert figures[name]==(q,made,round(100*q/made,2)),(name,figures[name])
 # the cavity sheet: every sum recalculated from its cells, and its rejects are the casting-related rejects of the plant total (MR is not in it)
 die=w['Die-wise layout']; heads=[c.value for c in die[6]]; assert (heads[0],heads[2],heads[31],heads[66],heads[67],heads[68])==('Model','Casting production','Total casting rejection','Total after-machining rejection','Overall cavity rejection','Overall cavity rejection %')
 body=[r for r in die.iter_rows(min_row=7,values_only=True) if r[0]]; assert body[-1][0]=='Total'
 for r in body:
  casting,after=sum(v or 0 for v in r[3:31]),sum(v or 0 for v in r[32:66]); assert (r[31],r[66],r[67])==(casting,after,casting+after),r[:2]
  assert (r[68] is None)==(not r[2]) and (r[68] is None or abs(r[68]-(casting+after)/r[2])<1e-9),r[:2]
 assert body[-1][67]==figures['Consolidated CR'][0]+figures['Overall CRAM'][0]==sum(r[67] for r in body[:-1])
 # R128 (D3): the day line of Worked-shift.xlsx and the report are the same shift: production, CR, MR, CRAM and the total
 with ZipFile('Register-R140-Browser-Kit.zip') as z: line=openpyxl.load_workbook(io.BytesIO(z.read('Worked-shift.xlsx')),data_only=True)['Rej. Trends (day)']
 heads=[c.value for c in line[1]]; assert heads[5].startswith('CR = GDC rejection') and not any('+ setting' in x for x in heads)
 assert [c.value for c in line[2]][1:]==[220,2,2,0,4,196,6,1,1,1,3,4,13]
 assert (line['B2'].value,line['F2'].value,line['H2'].value,line['L2'].value,line['N2'].value)==(figures['Plant rejection'][1],*(figures[n][0] for n in ('Consolidated CR','Actual MR','Overall CRAM','Plant rejection')))
 assert not any('Missing production' in str(row) for row in list(w['Stage-wise calculation'].values)+list(stage.values))
print('PASS management workbook against all browser tables and breakdowns')
with ZipFile('Register-R140-Browser-Kit.zip') as z:
 pdf=fitz.open(stream=z.read('Management-review.pdf'),filetype='pdf')
 assert len(pdf)>=5
 s=' '.join(' '.join(p.get_text().split()) for p in pdf)
 assert '3.06%' in s and '3.00%' not in s and 'Operator Practice' not in s
 assert not re.search(r"NaN|Infinity|undefined",s)
 assert len(re.findall(r"\bYes\b",s))==4 and re.search(r"\bNo\b",s)
 for t in data['tables']:assert t['name'] in s,t['name']
 for stage in ['PT','FI','PO','GDC','MC']:
  assert stage+' |' in s,stage
  assert sum('/    '+stage+' | Approved counts' in str(r[0].value) or str(r[0].value)==stage+' | Approved counts' for sh in w.worksheets[:-1] for r in sh)==1,stage
 assert all(sh.freeze_panes=='A7' and sh['A1'].font.bold and not sh.sheet_view.showGridLines for sh in w)
 assert w.active['E7'].number_format=='0.00"%"'
 assert len(z.namelist())==len(set(z.namelist()))
 for p in pdf:
  for line in p.get_text('blocks'):
   assert line[0]>=0 and line[2]<=p.rect.width+0.1 and line[3]<=p.rect.height+0.1
 print('PASS management PDF, all twenty sections, page bounds, frozen headings and percentage point display')

# One current guided screen per page. Compare the JPEG bytes and the effective
# type size at A4 with the DOM record, including the warning on a repeated wheel.
import json
pages=json.loads(Path('steps139/pages.json').read_text())
with ZipFile('Register-R140-Browser-Kit.zip') as z:
 with fitz.open(stream=z.read('02-Screens.pdf'),filetype='pdf') as guide:
  assert len(guide)==len(pages)==48
  for page,row in zip(guide,pages):
   assert row['title'] in page.get_text() and (row.get('marker','Step ') in row['text'])
   spans=[s for b in page.get_text('dict')['blocks'] for l in b.get('lines',[]) for s in l['spans']]
   assert min(s['size'] for s in spans)>=9
   image,=page.get_image_info(xrefs=True)
   assert guide.extract_image(image['xref'])['image']==z.read('Screens/'+row['name'])
   assert (image['bbox'][2]-image['bbox'][0])*row['min']/row['width']>=9
  assert sum("Step " in r["text"] for r in pages)>=40
  assert any('matches a recent entry' in x['text'] for x in pages)
print('PASS R140 guided screen identity, warning and 9 pt minimum')
