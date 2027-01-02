"""Create the operator review package from the verified synthetic browser run."""
from pathlib import Path
from zipfile import ZipFile, ZIP_DEFLATED
import sys
from reportlab.pdfgen.canvas import Canvas
from reportlab.lib.utils import ImageReader, simpleSplit
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfbase import pdfmetrics

kit = Path(sys.argv[1])
dest = Path(sys.argv[2])
dest.mkdir(parents=True, exist_ok=True)
guide = Path(__file__).with_name('guide')
screens = [
    ('Start a shift', 'Choose the station and S1 or S2. Quality does not need to predict which machines will run.'),
    ('Machining rejection · MR', 'Review the 19 defect choices. Check the machine, model, cavity and casting date. One punch records one rejected wheel. Select the casting shift. Save captures the detection date and time.'),
    ('Operator summary', 'Check the defect and quantity under Rejected wheels. The entry below includes the machine and die. The verification status is simulated.'),
    ('Correct an entry', 'Change the defect to CHATTERING and save. The correction replaces the earlier selection without adding another rejected wheel.'),
    ('Casting defect found at machining · CRAM', 'CRAM is counted separately from MR. Keep a wheel on HOLD if its cavity cannot be read. The Section Incharge must confirm the cavity before booking.'),
    ('Machine setting usage', 'One setting wheel per entry. The machining sheet includes setting in B. Deduct setting once from B and once from A.'),
    ('Machining rework · 3A', 'Check the machine, casting details, operation, phenomenon, model and cavity.'),
    ('Production count', 'Enter all 50 machined wheels including setting. The register calculates actual production.'),
    ('GDC casting rejection', 'Check the 25 defect choices, machine, model, cavity and one-wheel rule. Confirm the casting date and shift. Save captures detection time.'),
    ('Pre-treatment · PT', 'Check the original casting date and shift. This demo assumes S1 and S2 before and after the change on 14 November 2026. Please confirm the earlier schedule.'),
    ('Practice calculations', 'One MR and one setting wheel out of 50 gross gives one rejection out of 49 actual wheels, or 2.04%.'),
    ('Zero output with a rejection', 'The idle machine has a zero count. The rejected model has no matching output. Keep the rejection on its detection day and review the missing count. No rate is shown.'),
    ('Report a problem', 'Use Report Entry for a specific booking. Pick the problem type and check the reference. No message is sent. Show the report to the Quality Manager on this device.'),
    ('Quality review preview', 'Mark Resolved changes only the report. Open Alerts again and check the status. Reset clears the practice reports.'),
    ('Handover preview', 'Check the station, production day and shift. The browser preview keeps the practice shift open. In the register, closing requires confirmation and checks the queue again.'),
    ('Similar entry warning', 'A similar punch within two minutes prompts a check. If this is the same wheel, go back. For a different wheel with the same details, you can save it.'),
    ('Leave a changed form', 'Cancel keeps editing. Discard leaves the form. Review the queue before leaving a shift.'),
    ('Unsent drafts', 'Keep Draft saves the form in this tab. Resume it or discard it before handover. A draft never counts as a punch.'),
    ('Record a HOLD', 'Use an available tag unique within the shop. Separate the wheel and alert the Section Incharge. Leave the rejection form without booking the wheel.'),
    ('HOLD Register', 'Confirm a readable cavity before the maker records the rejection. No release without a rejection is allowed.'),
    ('Management report', 'Six MR rejects divided by actual production of 196 gives 3.06%. Review the defect ranking and count.'),
    ('Management breakdown', 'Compare model, customer, machine and cavity details. The comparison starts at the beginning of the production day.'),
    ('Wheel on HOLD', 'Check the tag in View HOLD. Start New Entry opens a blank form for a different wheel. Back to Shift returns to the shift list. No rejection was saved.'),
    ('Quality review of a HOLD', 'The maker books one rejection against this tag, with the confirmed cavity. Detection uses the confirmation time.'),
    ('Casting production', 'Choose cell, machine, model and cavity for casting production. A zero records an idle machine.'),
    ('Final inspection', 'Check the synthetic FI options and the two shifts. Save captures the detection time separately from the casting date and shift.'),
    ('Post operations', 'Post Operations uses casting production. Select the model, casting date, shift and cavity. PO, PT and FI do not ask for a machine.'),
    ('Casting rejection rates', 'One rejection out of 50 wheels gives 2.00%. Each row is another view of the same wheels. Do not add the rows together.')
]
for stage in ['GDC', 'Post Operations', 'Machine Shop', 'PT', 'FI']:
    screens.append((stage+' · Rework', 'Check the stage-specific operations and causes. Save one operation for the selected model and cavity.'))
images = sorted((kit/'screens').glob('*.jpg'))
assert len(images) == len(screens)
# Keep the original 33 scenario captures as regression controls. Do not publish
# them as examples of the current maker form.
import json, subprocess
from PIL import Image
for i, image in enumerate(images,1):
    assert image.name.startswith(f'{i:02d}-')
    with Image.open(image) as original:
        original.verify()
from integration_example import examples
assisted,board=examples(kit)
(kit/'03-Dashboard-Practice.html').write_text(assisted,encoding='utf-8')
subprocess.run(['node',str(Path(__file__).with_name('r139-guide.cjs')),str(kit)],check=True)
folder=kit/'steps139'
pages=json.loads((folder/'pages.json').read_text())
images=[folder/r['name'] for r in pages]
assert len(images)==48 and len(screens)==33
pdf=dest/'Register-R140-Screens.pdf'
from reportlab.lib.pagesizes import A4
w,h=A4
c=Canvas(str(pdf),pagesize=A4)
c.setTitle('R140 | Booking steps · synthetic review')
for font,suffix in [('regular',''), ('bold','-Bold')]:
    pdfmetrics.registerFont(TTFont(font,'/usr/share/fonts/truetype/dejavu/DejaVuSans'+suffix+'.ttf'))
for i,(row,im) in enumerate(zip(pages,images),1):
    c.bookmarkPage(im.stem)
    c.addOutlineEntry(f"{i:02d}  "+row['title'],im.stem)
    c.setFillColorRGB(.045,.16,.24)
    c.rect(0,h-67,w,67,stroke=0,fill=1)
    c.setFillColorRGB(.65,.92,.86)
    c.setFont('bold',10)
    c.drawString(24,h-23,'R140    /    SYNTHETIC PRACTICE')
    c.drawRightString(w-24,h-23,f'SCREEN {i:02d} / 48')
    c.setFillColorRGB(1,1,1)
    c.setFont('bold',18)
    c.drawString(24,h-50,row['title'])
    c.setFillColorRGB(.06,.21,.30)
    c.setFont('regular',11)
    lines=simpleSplit(row['note'],'regular',11,w-48)
    assert len(lines)<=2
    for j,line in enumerate(lines):
        c.drawString(24,h-85-j*15,line)
    scale=min((w-42)/row['width'],(h-129)/row['height'])
    assert row['min']*scale>=9,(im.name,row['min']*scale)
    width,height=row['width']*scale,row['height']*scale
    c.drawImage(ImageReader(str(im)),(w-width)/2,h-109-height,width,height)
    c.setFont('regular',9)
    c.drawString(24,10,'Review draft     /     Practice data only     /     Open 01-TRY-IN-BROWSER.html to try this step.')
    c.showPage()
c.save()
with ZipFile(dest/'Register-R140-Browser-Kit.zip','w',ZIP_DEFLATED) as z:
    (dest/'03-Dashboard-Practice.html').write_text(assisted,encoding='utf-8')
    z.writestr('03-Dashboard-Practice.html',assisted)
    z.writestr('04-Production-Review.html',board)
    z.write(guide,'00-READ-ME.txt')
    z.write(kit/'01-TRY-IN-BROWSER.html','01-TRY-IN-BROWSER.html')
    z.write(pdf,'02-Screens.pdf')
    for f in ['Worked-shift.xlsx','Machine-master-blank.xlsx','Management-review.xlsx','Management-review.pdf']:
        z.write(kit/f,f)
    for f in images:
        z.write(f,'Screens/'+f.name)
