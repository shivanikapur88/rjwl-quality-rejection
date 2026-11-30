# Fifteenth-recheck fixture: Machine shop CRAM's first defect heading (E3) replaced by "RECEIVED", as if the received column had
# moved onto the defect area.
import sys, re, zipfile
src, out, path = sys.argv[1], sys.argv[2], sys.argv[3]
zin = zipfile.ZipFile(src); x = zin.read(path).decode()
x, n = re.subn(r'<c r="E3"([^>]*?)t="s"([^>]*)>\s*<v>\d+</v>\s*</c>', r'<c r="E3"\1t="inlineStr"\2><is><t>RECEIVED</t></is></c>', x)
assert n == 1, n
zout = zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED)
for i in zin.infolist(): zout.writestr(i, x.encode() if i.filename == path else zin.read(i.filename))
zout.close()
