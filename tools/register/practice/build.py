from pathlib import Path
from base64 import b64encode
import json,re
import sys,os
d=Path(__file__).resolve().parent
r=Path('src/Quality.Api/wwwroot/register')
out=Path(sys.argv[1])
# The catalogue regression uses the actual entry UI, without report downloads.
catalogue_only=sys.argv[2:]==['--catalogue-test']
fixture=json.loads((out/'demo.json').read_text())
if fixture['context']['synthetic'] is not True: raise ValueError('Synthetic fixture required')
# Only the explicit private build reads a locally staged matrix. No station,
# machine or model master is copied by this hook.
if not catalogue_only:
 flow=os.environ.get("PRIVATE_MAKER_MATRIX")
 if flow:
  if out.resolve().is_relative_to(Path.cwd().resolve()): raise ValueError('Private output must stay outside the repository')
  fixture['makerOperations']=json.loads(Path(flow).read_text())['operations']
 else:
  fixture['makerOperations']=[dict(point=point,name=f"SYN operation {i}",causes=[f"SYN cause {i}.{n+1}" for n in range(count)])
   for point,counts in zip(['1','2','3A','4','5'],[[7,2],[7,2,2],[3,1,2,3],[7,3,2,3],[7,4,1]])
   for i,count in enumerate(counts,1)]
# Label synthetic cavity examples separately from the shift codes.
if not catalogue_only and not flow:
 for model in fixture['models']:
  for die in model['dies']:
   if die['cavityNo'] in ('S1','S2'): die['cavityNo']='CAV-'+die['cavityNo'][1:]
h=(r/'index.html').read_text()
h=re.sub(r'<link .*?>|<script src=.*?</script>','',h)
h=h.replace('<head>',"""<head><meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; connect-src 'none'; form-action 'none'; base-uri 'none'">""")
h=h.replace('</head>', '<style>'+(r/'register.css').read_text()+(d/'practice.css').read_text()+'''</style></head>''').replace('<body>','<body>'+(d/'top').read_text())
# Review attributions belong in source comments only, never in a shipped example.
h = h.replace('Astra ', 'Review ')
for i,f in [('blank',out/'Machine-master-blank.xlsx'),('example',out/'Worked-shift.xlsx'),('overview',out/'Management-review.xlsx')]:
 if catalogue_only: continue
 mime='application/pdf' if i=='shots' else 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
 h=h.replace(f'<a id="{i}">',f'<a id="{i}" download="{f.name}" href="data:{mime};base64,{b64encode(f.read_bytes()).decode()}">')
a=(d/'practice_server.js').read_text()+(d/'adapter.js').read_text().replace('DATA_OBJECT',json.dumps(fixture).replace('<',r'\u003c')).replace('MR_COLUMNS',json.dumps(json.load(open('tools/register/worked_shift/shift.synthetic.json'))['mrColumns']))
scripts=[a]+[(r/'b14'/n).read_text() for n in ['i18n.js','outbox.js','register.js']]
scripts.insert(3,(d/'practice_drafts.js').read_text())
js=''
for script in scripts:
 script=script.replace("सभी एंट्री सर्वर तक पहुँच गई हैं", "अभ्यास की कतार खाली है। कोई डेटा नहीं भेजा गया।")
 script=script.replace("Astra's", "Previous").replace("Astra", "Review")
 script=script.replace("text: 'Hand over / close my shift', onclick: renderOperatorHandover","text: 'Preview handover', onclick: () => ask({ title: 'Confirm handover and close', body: [el('p',{text:placeText(station.code,k.date,k.shift)}), el('p',{text:'Check your entries. Closing confirms your handover and ends your shift at this station.'}), el('p',{class:'note warn',text:'Preview only. Your practice shift stays open.'})], okText:'Done', noCancel:true })").replace("'Sent for verification.'","'Saved in practice only.'").replace("'Correction sent for verification.'","'Corrected in practice only.'").replace('navigator.onLine','true').replace("'qr-register'", "'sam87-practice-'+practiceId").replace("'qr.","'s87.qr.").replace("'serviceWorker' in navigator",'false').replace('</script','<\\/script')
 script=script.replace('function priorConfirmation(r, now) {', 'function priorConfirmation(r, now) { if (typeof r.practiceEarlier==="boolean") return r.practiceEarlier;')
 # R128: the reviewers' screens. The maker's HOLD preview is the Section Incharge's own list there. The booking-point sheets and the monthly
 # management report are the fixed examples at the top of the page, so their tabs are not offered.
 if 'const tabItems =' in script:
  for was,now in [("visitPreview() ? 'QM preview'","visitPreview() && !isReviewer() ? 'QM preview'"),
    (""", ['rejsheets', 'Booking points'], ...(isPlantQm() ? [['sheets', 'Sheets'], ['management','Management']] : S.ctx.shopManagementReport === true ? [['management','Management']] : [])]""","]"),
    ("morning: addDays(S.cal.productionDate, -1)","morning: S.cal.productionDate")]:
   if script.count(was)!=1: raise ValueError('The tablet screen changed: '+was)
   script=script.replace(was,now)
 script=script.replace("  const HI = {\n",(d/'hindi_practice.txt').read_text(),1)
 script=script.replace("const visitPreview = () => false;", "const visitPreview = () => true;")
 if not catalogue_only and 'function managementPanel(' in script:
  report=json.loads((out/'report.json').read_text())
  if report['synthetic'] is not True: raise ValueError('Synthetic report required')
  script=script.replace('  S.session = loadSession();', "  document.querySelector('#reportDemo').append(managementPanel("+json.dumps(report).replace('<',r'\u003c')+"));\n  S.session = loadSession();",1)
 if 'const issuePrefix =' in script:
  # Only problem reports are page-local. Draft completion must remain visible across tabs.
  start,end=script.index('const issuePrefix ='),script.index('const deskPath =')
  script=script[:start]+script[start:end].replace('localStorage','practiceReports')+script[end:]
 script=script.replace("'Every entry has reached the server'", "'Practice queue clear. No data sent.'").replace("'This report stays on this tablet. Show it to the Quality Manager here.'", "'Practice only. Show this report here. Reset or reload clears it.'")
 script=script.replace("'This report goes to Quality. It does not change a booking.'", "'Practice only. No data leaves this device.'").replace("'Send report'", "'Save practice report'").replace("'Report recorded. Check Alerts for updates.'", "'Practice report recorded. Check Alerts.'")
 js+='<script>\n'+script+'\n</script>'
prefix="""<script>const practiceId=crypto.randomUUID();const practiceReports=Object.create({getItem(k){return this[k]},setItem(k,v){this[k]=v}});window.addEventListener('error',e=>document.getElementById('activity').textContent='Demo could not run. '+e.message);</script>"""
h=h.replace('</body>',prefix+js+'</body>')
(out/('catalogue-test.html' if catalogue_only else '01-TRY-IN-BROWSER.html')).write_text(h)
