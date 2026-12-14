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
    ('Machining rejection · MR', 'Check 19 defects, machine, model, cavity and casting date. One punch records one rejected wheel. The yellow field is proposed for recording when the defect was found.'),
    ('Operator summary', 'Check the defect and quantity under Rejected wheels. The entry below includes the machine and die. The verification status is simulated.'),
    ('Correct an entry', 'Change the defect to CHATTERING and save. The correction replaces the earlier selection without adding another rejected wheel.'),
    ('Casting defect found at machining · CRAM', 'CRAM is counted separately from MR. Keep a wheel on HOLD if its cavity cannot be read. The Section Incharge must confirm the cavity before booking.'),
    ('Machine setting usage', 'Four setting wheels are recorded separately. Check whether usage should allow a count above one.'),
    ('Rework · point 3B', 'Review the operation, reason and work location. Each weld is a separate punch. Please check the other choices, including point 3A.'),
    ('Production count', 'The example uses 50 wheels. Does the punched quantity include setting wheels? The answer changes the denominator.'),
    ('GDC casting rejection', 'Check the 25 defect choices, machine, model, cavity and one-wheel rule. GDC has different cavity requirements from MR and CRAM.'),
    ('Pre-treatment · PT', 'Check the original casting date and shift. A change of casting date can require choosing the shift again.'),
    ('Practice calculations', 'This local illustration counts one MR and four setting wheels. With 50 gross, the rate is 1 ÷ 46. With 50 net, it is 1 ÷ 50. The separate workbook uses 200 gross.'),
    ('Monthly Excel export · management', 'This screen is from the isolated API test. Management can choose S1, S2 or both. It is outside operator practice. The export compares both production bases and excludes pending entries.'),
]
images = sorted((kit/'screens').glob('*.jpg'))
assert len(images) == len(screens)
pdf = dest/'Sam-R85-Screens.pdf'
c = Canvas(str(pdf))
c.setTitle('R85 | Shop-floor operator review')
for font, suffix in [('regular',''), ('bold','-Bold')]:
    pdfmetrics.registerFont(TTFont(font, '/usr/share/fonts/truetype/dejavu/DejaVuSans'+suffix+'.ttf'))
for i, (im, (title, note)) in enumerate(zip(images, screens), 1):
    assert im.name.startswith(f'{i:02d}-')
    pic = ImageReader(str(im))
    width, height = pic.getSize()
    size = height * 608 / width
    lines = simpleSplit(note,'regular',12,610)
    h = size + 130 + len(lines)*18
    c.setPageSize((680,h))
    c.setFillColorRGB(.03,.35,.36)
    c.setFont('bold',11)
    c.drawString(32,h-32,'R85    /    SYNTHETIC REVIEW')
    c.drawRightString(648,h-32,f'SCREEN {i:02d} / {len(images)}')
    c.setFillColorRGB(.07,.18,.26)
    c.setFont('bold',20)
    c.drawString(32,h-64,title)
    c.setFont('regular',12)
    for n, line in enumerate(lines):
        c.drawString(32,h-91-18*n,line)
    c.drawImage(pic,36,24,608,size)
    c.showPage()
c.save()
with ZipFile(dest/'Sam-R85-Browser-Kit.zip','w',ZIP_DEFLATED) as z:
    z.write(guide,'00-READ-ME.txt')
    z.write(kit/'01-TRY-IN-BROWSER.html','01-TRY-IN-BROWSER.html')
    z.write(pdf,'02-Screens.pdf')
    for f in ['Worked-shift.xlsx','Machine-master-blank.xlsx']:
        z.write(kit/f,f)
    for f in images:
        z.write(f,'Screens/'+f.name)
