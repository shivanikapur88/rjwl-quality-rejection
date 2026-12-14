from pathlib import Path
from base64 import b64encode
import json,re
import sys
d=Path(__file__).resolve().parent
r=Path('src/Quality.Api/wwwroot/register')
out=Path(sys.argv[1])
fixture=json.loads((out/'demo.json').read_text())
if fixture['context']['synthetic'] is not True: raise ValueError('Synthetic fixture required')
h=(r/'index.html').read_text()
h=re.sub(r'<link .*?>|<script src=.*?</script>','',h)
h=h.replace('<head>',"""<head><meta http-equiv="Content-Security-Policy" content="default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; connect-src 'none'; form-action 'none'; base-uri 'none'">""")
h=h.replace('</head>', '<style>'+(r/'register.css').read_text()+"""
#try{max-width:1050px;margin:0 auto;background:#edf5f8;color:#162a3e;padding:14px 20px;border-top:5px solid #0d7864;font:16px/1.5 system-ui}#try summary{cursor:pointer;padding:6px 0;font-weight:650;color:#124362}#try .trybar{display:flex;gap:14px;align-items:center;flex-wrap:wrap}#try button{margin-left:auto;padding:5px 15px;background:white;border:1px solid #674d00;border-radius:6px;font-size:16px}#try table{white-space:nowrap;font-size:14px;margin:8px 0;background:white;border-collapse:collapse}#try td,#try th{padding:6px;border:1px solid #dedede}#try div{overflow-x:auto}#try input{max-width:10em}#activity{font-size:14px}#try a{text-decoration:underline;cursor:pointer;color:#064963}.proposal{padding:12px;background:#ffefc2;display:block}#about,#signout,#net,.brand-logo{display:none!important}
</style></head>""").replace('<body>','<body>'+(d/'top').read_text())
for i,f in [('blank',out/'Machine-master-blank.xlsx'),('example',out/'Worked-shift.xlsx')]:
 mime='application/pdf' if i=='shots' else 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
 h=h.replace(f'<a id="{i}">',f'<a id="{i}" download="{f.name}" href="data:{mime};base64,{b64encode(f.read_bytes()).decode()}">')
a=(d/'adapter.js').read_text().replace('DATA_OBJECT',json.dumps(fixture)).replace('MR_COLUMNS',json.dumps(json.load(open('tools/register/worked_shift/shift.synthetic.json'))['mrColumns']))
scripts=[a]+[(r/'b14'/n).read_text() for n in ['i18n.js','outbox.js','register.js']]
js=''
for script in scripts:
 script=script.replace("text: 'Hand over / close my shift', onclick: renderOperatorHandover","text: 'Hand over / close my shift', disabled: true, title: 'Not available in practice'").replace("'Sent for verification.'","'Saved in practice only.'").replace("'Correction sent for verification.'","'Corrected in practice only.'").replace('navigator.onLine','true').replace("'qr-register'", "'sam85-practice-'+practiceId").replace("'qr.","'s85.qr.").replace("'serviceWorker' in navigator",'false').replace('</script','<\\/script')
 js+='<script>\n'+script+'\n</script>'
prefix="""<script>const practiceId=crypto.randomUUID();window.addEventListener('error',e=>document.getElementById('activity').textContent='Demo could not run. '+e.message);</script>"""
h=h.replace('</body>',prefix+js+'</body>')
(out/'01-TRY-IN-BROWSER.html').write_text(h)
