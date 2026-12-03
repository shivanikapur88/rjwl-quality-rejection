# Sixteenth-recheck fixture: Machine shop MR's "CHATTERING" heading (F3) emptied; its counts stay in place (a populated column with no heading).
import sys, re, zipfile
src, out = sys.argv[1], sys.argv[2]
zin = zipfile.ZipFile(src)
wb = zin.read('xl/workbook.xml').decode(); rels = zin.read('xl/_rels/workbook.xml.rels').decode()
rid = re.search(r'<sheet[^>]*name="Machine shop MR"[^>]*r:id="([^"]+)"', wb).group(1)
target = re.search(r'Id="%s"[^>]*Target="([^"]+)"' % rid, rels) or re.search(r'Target="([^"]+)"[^>]*Id="%s"' % rid, rels)
path = 'xl/' + target.group(1).lstrip('/').replace('xl/', '')
x = zin.read(path).decode()
x, n = re.subn(r'<c r="F3"([^>]*?)(?:t="s")([^>]*)>\s*<v>\d+</v>\s*</c>', r'<c r="F3"\1\2/>', x)
assert n == 1, n
zout = zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED)
for i in zin.infolist(): zout.writestr(i, x.encode() if i.filename == path else zin.read(i.filename))
zout.close(); print(path)
