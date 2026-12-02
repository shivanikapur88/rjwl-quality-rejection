"""Check a publication of the split dashboard page against what the store already holds (v29, second Fable check).
Usage: check_publish_plan.py <build dir with MANIFEST.json> <store read dir> [plan|verify]

<store read dir> is a read of the dashboard store's files/ collection saved as JSON, one <name>.json per document holding {"text": ...}
(what ArtifactData "list" with out_dir writes under files/).

plan (default): for each part the MANIFEST names (index.html excepted, which is written last and pinned to the version read):
  - absent from the store                  -> WRITE
  - present with the same SHA-256          -> SKIP (already there)
  - present with a different SHA-256       -> REFUSED: a part name is never overwritten (names carry their hash, so this means a
                                              corrupted or foreign file; investigate, do not publish)
  Exit 0 with the list to write, or 1 if anything is refused.
verify: every file the MANIFEST names, index.html included, must be in the store with exactly its SHA-256. Exit 0 or 1.
Both modes first check the build itself (v30, Astra): the files index.html loads (<script src>, stylesheet <link href>) and the parts its
#rj-parts lists must be exactly the files the MANIFEST names (none missing from it, none extra), and its inline load check must be the one
the build inserted (SHA-256 recorded in the MANIFEST as load_check_sha256), so a release with a file left out of the MANIFEST, or with an
emptied or edited checker, is never certified.

Clean-up policy (not done by this script): keep every part of the current and the previous build for at least 30 days after a
publication, since a page left open (a wall display) keeps using the parts it loaded; then delete only files named by neither MANIFEST."""
import hashlib, json, os, re, sys
build, store = sys.argv[1], sys.argv[2]; mode = sys.argv[3] if len(sys.argv) > 3 else 'plan'
man = json.load(open(os.path.join(build, 'MANIFEST.json')))
if man.get('load_check') is not True: print('REFUSED: this build has no inline load check (built with --no-load-check); it must not be published'); sys.exit(1)
idx = open(os.path.join(build, 'index.html'), encoding='utf-8').read()
refs = set(re.findall(r'<script[^>]*\ssrc="([^"]+)"', idx)) | set(m for tag in re.findall(r'<link[^>]*>', idx) if re.search(r'rel="?stylesheet', tag) for m in re.findall(r'href="([^"]+)"', tag))
mark = re.search(r'<div hidden id="rj-parts" data-parts="([^"]*)" data-code="([^"]*)"', idx)
listed = {x['name'] for x in man['files']} - {'index.html'}
prob = []
if refs != listed: prob.append(f'index.html loads {sorted(refs)} but the MANIFEST lists {sorted(listed)}')
if not mark: prob.append('index.html has no #rj-parts marker with data-parts and data-code')
else:
    ids = mark.group(1).split(); codes = mark.group(2).split()
    if len(ids) != len(refs): prob.append(f'#rj-parts lists {len(ids)} parts but index.html loads {len(refs)} files')
    if len(codes) != sum(1 for i in ids if not i.startswith('css')): prob.append('#rj-parts data-code does not give one code hash per script part')
ki = re.search(r'<script data-keep-inline>(.*?)</script>', idx, re.S)
if not ki or not man.get('load_check_sha256') or hashlib.sha256(ki.group(1).encode()).hexdigest() != man['load_check_sha256']:
    prob.append('the inline load check in index.html is not the one the build inserted (load_check_sha256)')
for p_ in prob: print('REFUSED (build):', p_)
if prob: sys.exit(1)
held = {}
for f in os.listdir(store):
    if f.endswith('.json') and not f.startswith('.'):
        held[f[:-5]] = hashlib.sha256(json.load(open(os.path.join(store, f)))['text'].encode()).hexdigest()
bad, todo = [], []
for x in man['files']:
    n, h = x['name'], x['sha256']
    if mode == 'verify':
        if held.get(n) != h: bad.append(f'{n}: ' + ('missing from the store' if n not in held else f'stored SHA-256 {held[n][:12]}… is not {h[:12]}…'))
        continue
    if n == 'index.html': continue
    if n not in held: todo.append(n)
    elif held[n] != h: bad.append(f'{n}: the store holds another file under this name (SHA-256 {held[n][:12]}…, build {h[:12]}…); a part name is never overwritten')
for b in bad: print('REFUSED:', b)
if bad: sys.exit(1)
if mode == 'verify': print(f'verified: all {len(man["files"])} files of the build are in the store with their SHA-256')
else: print(json.dumps({'write': todo, 'already_there': [x['name'] for x in man['files'] if x['name'] != 'index.html' and x['name'] not in todo], 'then': 'index.html, pinned to the version read'}, indent=1))
