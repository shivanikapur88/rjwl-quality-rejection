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
    ('GDC casting rejection', 'Check the 25 defect choices, machine, model, cavity and one-wheel rule. Confirm the casting shift and the time the defect was found.'),
    ('Pre-treatment · PT', 'Check the original casting date and shift. This demo assumes S1 and S2 before and after the change on 14 November 2026. Please confirm the earlier schedule.'),
    ('Practice calculations', 'One MR and one setting wheel out of 50 gross gives one rejection out of 49 actual wheels, or 2.04%.'),
    ('Zero output with a rejection', 'The idle machine has a zero count. The rejected model has no matching output. Keep the rejection on its detection day and review the missing count. No rate is shown.'),
    ('Report a problem', 'Use Report Entry for a specific booking. Pick the problem type and check the reference. No message is sent. Show the report to the Quality Manager on this device.'),
    ('Quality review preview', 'Mark Resolved changes only the report. Open Alerts again and check the status. Reset clears the practice reports.'),
    ('Handover preview', 'Check the station, production day and shift. The browser preview keeps the practice shift open. In the register, closing requires confirmation and checks the queue again.'),
    ('Similar entry warning', 'A similar punch within two minutes prompts a check. If this is the same wheel, go back. For a different wheel with the same details, you can save it.'),
    ('Leave a changed form', 'Cancel keeps editing. Discard leaves the form. Review the queue before leaving a shift.'),
    ('Unsent drafts', 'Keep Draft saves the form in this tab. Resume it or discard it before handover. A draft never counts as a punch.'),
    ('Record a HOLD', 'Use a unique physical tag. Separate the wheel and alert the Section Incharge. Leave the rejection form without booking the wheel.'),
    ('HOLD Register', 'Confirm a readable cavity before the maker records the rejection. No release without a rejection is allowed.'),
    ('Management report', 'Six MR rejects divided by actual production of 196 gives 3.06%. Review the defect ranking and count.'),
    ('Management breakdown', 'Compare model, customer, machine and cavity details. The comparison starts at the beginning of the production day.'),
    ('Wheel on HOLD', 'Check the tag in View HOLD. Start New Entry opens a blank form for a different wheel. Back to Shift returns to the shift list. No rejection was saved.'),
    ('Quality review of a HOLD', 'The maker books one rejection against this tag, with the confirmed cavity. Detection uses the confirmation time.'),
    ('Casting production', 'Choose cell, machine, model and cavity for casting production. A zero records an idle machine.'),
    ('Final inspection', 'Check the synthetic FI options and the two shifts. Save captures the detection time separately from the casting date and shift.'),
    ('Post operations', 'Post Operations uses casting production. Enter the machine and model, casting date, shift and cavity on the rejection.'),
    ('Casting rejection rates', 'One rejection out of 50 wheels gives 2.00%. Each row is another view of the same wheels. Do not add the rows together.')
]
for stage in ['GDC', 'Post Operations', 'Machine Shop', 'PT', 'FI']:
    screens.append((stage+' · Rework', 'Check the stage-specific operations and causes. Save one operation for the selected model and cavity.'))
images = sorted((kit/'screens').glob('*.jpg'))
assert len(images) == len(screens)
pdf = dest/'Register-R128-Screens.pdf'
c = Canvas(str(pdf))
c.setTitle('R128 | Shop-floor operator review')
for font, suffix in [('regular',''), ('bold','-Bold')]:
    pdfmetrics.registerFont(TTFont(font, '/usr/share/fonts/truetype/dejavu/DejaVuSans'+suffix+'.ttf'))
from reportlab.lib.pagesizes import A4
from PIL import Image
scale = A4[0] / 680
h = A4[1] / scale
def parts(im, room):
    """R128 (D3): a long screen is cut into pages at a readable size, between two lines of the screen, instead of a strip on one page."""
    pic = Image.open(im).convert('RGB')
    width, height = pic.size
    if height * 616 / width <= room * 1.35: return [pic], False   # a little narrower than the page still reads well
    step, top, found = int(room * width / 616), 0, []
    pages = min(-(-height // (step * 88 // 100)), 4); step = min(step, height // pages + step // 8)   # even pages, never a last one with two lines
    grey = pic.convert('L')
    while top < height and len(found) < 4:
        end = min(height, top + step)
        if end < height:   # the calmest row in the last eighth of the page
            rows = [(max(line) - min(line), -y) for y in range(end - step // 8, end) for line in [grey.crop((0, y, width, y + 1)).tobytes()]]
            end = -min(rows)[1]
        found.append(pic.crop((0, top, width, end)))
        top = end
    return found, top < height
for i, (im, (title, note)) in enumerate(zip(images, screens), 1):
    assert im.name.startswith(f'{i:02d}-')
    lines = simpleSplit(note,'regular',13,610)
    room = h - 130 - len(lines)*20
    found, more = parts(im, room)
    for part, piece in enumerate(found, 1):
        c.setPageSize(A4)
        c.scale(scale, scale)
        c.setFillColorRGB(.03,.35,.36)
        c.setFont('bold',11)
        c.drawString(32,h-32,'R128    /    SYNTHETIC REVIEW')
        c.drawRightString(648,h-32,f'SCREEN {i:02d} / {len(images)}' + (f'    PART {part} / {len(found)}' if len(found) > 1 else ''))
        c.setFillColorRGB(.07,.18,.26)
        c.setFont('bold',20)
        if part == 1:
            c.bookmarkPage(im.stem)
            c.addOutlineEntry(f'{i:02d}  {title}', im.stem)
        c.drawString(32,h-64,title + ('  (continued)' if part > 1 else ''))
        c.setFont('regular',13)
        for n, line in enumerate(lines):
            c.drawString(32,h-91-20*n,line)
        if more and part == len(found):
            c.setFont('regular',10); c.drawString(32,14,'The screen goes on below this point. Open the practice page or Management-review.pdf for all of it.')
        width, height = piece.size
        size = min(height * 616 / width, room)
        display = size * width / height
        c.drawImage(ImageReader(piece),(680-display)/2,h-110-len(lines)*20-size,display,size)
        c.showPage()
c.save()
with ZipFile(dest/'Register-R128-Browser-Kit.zip','w',ZIP_DEFLATED) as z:
    z.write(guide,'00-READ-ME.txt')
    z.write(kit/'01-TRY-IN-BROWSER.html','01-TRY-IN-BROWSER.html')
    z.write(pdf,'02-Screens.pdf')
    for f in ['Worked-shift.xlsx','Machine-master-blank.xlsx','Management-review.xlsx','Management-review.pdf']:
        z.write(kit/f,f)
    for f in images:
        z.write(f,'Screens/'+f.name)
