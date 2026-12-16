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
guide = Path(__file__).with_name('guide')
screens = [
    ('Start a shift', 'Choose the station and S1 or S2. Quality does not need to predict which machines will run.'),
    ('Machining rejection · MR', 'Review the 19 defect choices. Check the machine, model, cavity and casting date. One punch records one rejected wheel. Select the casting shift. Save captures the detection date and time.'),
    ('Operator summary', 'Check the defect and quantity under Rejected wheels. The entry below includes the machine and die. The verification status is simulated.'),
    ('Correct an entry', 'Change the defect to CHATTERING and save. The correction replaces the earlier selection without adding another rejected wheel.'),
    ('Casting defect found at machining · CRAM', 'CRAM is counted separately from MR. Keep a wheel on HOLD if its cavity cannot be read. The Section Incharge must confirm the cavity before booking.'),
    ('Machine setting usage', 'Four setting wheels are recorded separately. Can operators enter more than one setting wheel at a time?'),
    ('Rework · point 3B', 'Review the operation, reason and work location. Each weld is a separate punch. Please check the other choices, including point 3A.'),
    ('Production count', 'The example uses 50 wheels. Does the punched quantity include setting wheels? The answer changes the denominator.'),
    ('GDC casting rejection', 'Check the 25 defect choices, machine, model, cavity and one-wheel rule. Confirm the casting shift and the time the defect was found.'),
    ('Pre-treatment · PT', 'Check the original casting date and shift. This demo assumes S1 and S2 before and after the change on 14 November 2026. Please confirm the earlier schedule.'),
    ('Practice calculations', 'This local illustration counts one MR and four setting wheels. With 50 gross, the rate is 1 ÷ 46. With 50 net, it is 1 ÷ 50. The separate workbook shows 200 gross or 196 net. Both give 3.06% after setting is deducted once.'),
    ('Monthly Excel export · management', 'This management screen is shown for reference. Managers can choose S1, S2 or both. The export compares both production bases and excludes pending entries.'),
    ('Report a problem', 'Use Report Entry for a specific booking. Pick the problem type and check the reference. No message is sent. Show the report to the Quality Manager on this device.'),
    ('Quality review preview', 'Mark Resolved changes only the report. Open Alerts again and check the status. Reset clears the practice reports.'),
    ('Handover preview', 'Check the station, production day and shift. The browser preview keeps the practice shift open. In the register, closing requires confirmation and checks the queue again.'),
    ('Similar entry warning', 'A similar punch within two minutes prompts a check. If this is the same wheel, go back. For a different wheel with the same details, you can save it.'),
    ('Leave a changed form', 'Cancel keeps editing. Discard changes leaves the form. Neither choice deletes a saved booking. An ordinary Save already pressed can still finish.'),
    ('Unsent drafts', 'Keep Draft saves the form in this tab. Resume it or discard it before handover. A draft never counts as a punch.'),
    ('Record a HOLD', 'Use a unique physical tag. Separate the wheel and alert the Section Incharge. Leave the rejection form without booking the wheel.'),
    ('HOLD Register', 'The Section Incharge confirms the cavity and resolves the HOLD. Close HOLD separately. Practice release creates no punch.'),
    ('Management report', 'Open the worked shift at the top of the browser page. Compare 6 MR rejects against 196 after setting or the unadjusted count of 200. The Pareto chart ranks defects by count.'),
    ('Management breakdown', 'Check customers, models, machines and cavities. Review changes since the production-day baseline in IST. The comparison does not replace the signed DPR.'),
    ('Wheel on HOLD', 'Check the tag in View HOLD. Start New Entry opens a blank form for a different wheel. Back to Shift returns to the shift list. No rejection was saved.'),
    ('Quality review of a HOLD', 'Connected workflow with a synthetic example. Search by short reference, choose the approved booking and verify the physical tag. The browser demo only simulates release.'),
    ('Casting production', 'Select machine, model and cavity for production at casting. A zero count records an idle machine.'),
    ('Final inspection', 'Check the synthetic FI options and the two shifts. Save captures the detection time separately from the casting date and shift.'),
    ('Post operations', 'Use the machine and model to record production. On rejections, also record the casting date, shift and cavity.'),
    ('Casting rejection rates', 'One rejection out of 50 wheels gives 2.00%. Each row is another view of the same wheels. Do not add the rows together.')
]
images = sorted((kit/'screens').glob('*.jpg'))
assert len(images) == len(screens)
pdf = dest/'Sam-R94-Screens.pdf'
c = Canvas(str(pdf))
c.setTitle('R94 | Shop-floor operator review')
for font, suffix in [('regular',''), ('bold','-Bold')]:
    pdfmetrics.registerFont(TTFont(font, '/usr/share/fonts/truetype/dejavu/DejaVuSans'+suffix+'.ttf'))
for i, (im, (title, note)) in enumerate(zip(images, screens), 1):
    assert im.name.startswith(f'{i:02d}-')
    pic = ImageReader(str(im))
    width, height = pic.getSize()
    size = height * 616 / width
    lines = simpleSplit(note,'regular',13,610)
    from reportlab.lib.pagesizes import A4
    c.setPageSize(A4)
    scale = A4[0] / 680
    c.scale(scale, scale)
    h = A4[1] / scale
    size = min(size, h - 130 - len(lines)*20)
    c.setFillColorRGB(.03,.35,.36)
    c.setFont('bold',11)
    c.drawString(32,h-32,'R94    /    SYNTHETIC REVIEW')
    c.drawRightString(648,h-32,f'SCREEN {i:02d} / {len(images)}')
    c.setFillColorRGB(.07,.18,.26)
    c.setFont('bold',20)
    c.bookmarkPage(im.stem)
    c.addOutlineEntry(f'{i:02d}  {title}', im.stem)
    c.drawString(32,h-64,title)
    c.setFont('regular',13)
    for n, line in enumerate(lines):
        c.drawString(32,h-91-20*n,line)
    display = size * width / height
    c.drawImage(pic,(680-display)/2,h-110-len(lines)*20-size,display,size)
    c.showPage()
c.save()
with ZipFile(dest/'Sam-R94-Browser-Kit.zip','w',ZIP_DEFLATED) as z:
    z.write(guide,'00-READ-ME.txt')
    z.write(kit/'01-TRY-IN-BROWSER.html','01-TRY-IN-BROWSER.html')
    z.write(pdf,'02-Screens.pdf')
    for f in ['Worked-shift.xlsx','Machine-master-blank.xlsx','Management-review.xlsx','Management-review.pdf']:
        z.write(kit/f,f)
    for f in images:
        z.write(f,'Screens/'+f.name)
