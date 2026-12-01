"""Build the published dashboard page from its commented source, and check the size of the STORED document.
Usage: build_page.py <source.html> <out.html> [--margin BYTES]

The dashboard store keeps the page as one document {"text": page} of at most 262,144 bytes (JSON-serialized UTF-8). The source keeps
its review history as comments; the published page drops whole-line comments only:
  - lines inside <script> whose first non-blank characters are //
  - lines inside <style> that are a complete /* ... */ comment
  - lines that are a complete <!-- ... --> comment
No code is rewritten (no minifying, no renaming), so the published page behaves as the source. A line that is part of a multi-line
template literal is never removed: the script's backtick count before it must be even. The build refuses (exit 1) when the stored
document would leave less than --margin bytes (default 16,384) below the limit, and prints the sizes either way."""
import json, re, sys
src, out = sys.argv[1], sys.argv[2]; margin = int(sys.argv[sys.argv.index('--margin') + 1]) if '--margin' in sys.argv else 16384
LIMIT = 262144
lines = open(src, encoding='utf-8').read().split('\n'); keep = []; mode = None; ticks = 0; dropped = 0
for line in lines:
    s = line.strip()
    if mode is None and re.match(r'^<script\b', s): mode, ticks = 'js', 0
    elif mode is None and re.match(r'^<style\b', s): mode = 'css'
    drop = False
    if mode == 'js' and s.startswith('//') and ticks % 2 == 0: drop = True
    elif mode == 'css' and s.startswith('/*') and s.endswith('*/') and '*/' not in s[2:-2]: drop = True
    elif s.startswith('<!--') and s.endswith('-->') and '-->' not in s[4:-3]: drop = True
    if mode == 'js' and not drop: ticks += line.count('`') - line.count('\\`')
    if drop: dropped += 1
    else: keep.append(line)
    if mode == 'js' and s.endswith('</script>'): mode = None
    elif mode == 'css' and s.endswith('</style>'): mode = None
page = '\n'.join(keep)
open(out, 'w', encoding='utf-8').write(page)
size = len(json.dumps({'text': page}).encode('utf-8')); src_size = len(json.dumps({'text': '\n'.join(lines)}).encode('utf-8'))
print(f'source document {src_size:,} bytes; published document {size:,} bytes ({dropped} comment lines dropped); limit {LIMIT:,}; headroom {LIMIT - size:,}')
if LIMIT - size < margin: print(f'REFUSED: less than {margin:,} bytes of headroom'); sys.exit(1)
