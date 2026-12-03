# Fifteenth-recheck fixture: the Machine shop CRAM sheet with every column from D onwards moved one place right (an empty D).
import sys, re, zipfile
src, out = sys.argv[1], sys.argv[2]
zin = zipfile.ZipFile(src)
wb = zin.read('xl/workbook.xml').decode(); rels = zin.read('xl/_rels/workbook.xml.rels').decode()
rid = re.search(r'<sheet[^>]*name="Machine shop CRAM"[^>]*r:id="([^"]+)"', wb).group(1)
target = re.search(r'Id="%s"[^>]*Target="([^"]+)"' % rid, rels) or re.search(r'Target="([^"]+)"[^>]*Id="%s"' % rid, rels)
path = 'xl/' + target.group(1).lstrip('/').replace('xl/', '')
def col2n(c):
    n = 0
    for ch in c: n = n * 26 + ord(ch) - 64
    return n
def n2col(n):
    s = ''
    while n: n, r = divmod(n - 1, 26); s = chr(65 + r) + s
    return s
def shift(ref):
    m = re.match(r'([A-Z]+)(\d+)$', ref)
    c, r = m.groups()
    return (n2col(col2n(c) + 1) if col2n(c) >= 4 else c) + r
x = zin.read(path).decode()
x = re.sub(r'(<c [^>]*\br=")([A-Z]+\d+)(")', lambda m: m.group(1) + shift(m.group(2)) + m.group(3), x)
x = re.sub(r'(<mergeCell ref=")([A-Z]+\d+):([A-Z]+\d+)(")', lambda m: m.group(1) + shift(m.group(2)) + ':' + shift(m.group(3)) + m.group(4), x)
x = re.sub(r'\sspans="[^"]*"', '', x)
zout = zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED)
for i in zin.infolist(): zout.writestr(i, x.encode() if i.filename == path else zin.read(i.filename))
zout.close(); print(path)
