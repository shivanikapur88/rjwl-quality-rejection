"""Cases for check_publish_plan.py (dashboard v30, Astra's review of v29). Usage: test_publish_plan.py <tools dir> <work dir>
Builds a small SYNTHETIC page with build_page.js (two scripts, a stylesheet, the load check), then checks the verifier against a store
read made from it (one <name>.json per document, {"text": ...}):
  plan_empty     an empty store: every part to write, index.html last                       (accepted)
  verify_ok      the whole build in the store                                               (accepted)
  omitted        a part left out of the MANIFEST while index.html still loads it            (refused, Astra)
  extra          the MANIFEST names a file index.html does not load                          (refused)
  checker        the inline load check in index.html emptied (MANIFEST unchanged)            (refused, Astra)
  noloadcheck    a build made with --no-load-check                                           (refused)
  clobber        the store holds another file under a part's name                            (refused in plan)
  missing        a part absent from the store                                                (refused in verify)
  stale_index    the store's index.html differs from the build's                             (refused in verify)
Prints one line per case and a JSON summary {"cases": {...}, "all": bool}."""
import json, os, shutil, subprocess, sys
tools, work = sys.argv[1:3]; shutil.rmtree(work, ignore_errors=True); os.makedirs(work)
chk, builder = os.path.join(tools, 'check_publish_plan.py'), os.path.join(tools, 'build_page.js')
src = os.path.join(work, 'page.src.html')
open(src, 'w').write('<style>\n.a { color: red; }\n</style>\n<div class="a">x</div>\n<script>\nwindow.A = 1;\n</script>\n<script>\nwindow.B = 2;\n</script>\n<div><script data-keep-inline></script></div>\n')
def build(out, extra=()):
    r = subprocess.run(['node', builder, src, out, *extra], capture_output=True, text=True)
    if r.returncode: raise SystemExit('build failed: ' + r.stdout + r.stderr)
    return out
def store_of(b, skip=()):
    d = b + '.store'; shutil.rmtree(d, ignore_errors=True); os.makedirs(d)
    for f in os.listdir(b):
        if f != 'MANIFEST.json' and f not in skip: json.dump({'text': open(os.path.join(b, f), encoding='utf-8').read()}, open(os.path.join(d, f + '.json'), 'w'))
    return d
run = lambda b, st, mode='plan': subprocess.run(['python3', '-I', chk, b, st, mode], capture_output=True, text=True)
good = build(os.path.join(work, 'good')); man = json.load(open(os.path.join(good, 'MANIFEST.json'))); part = next(x['name'] for x in man['files'] if x['name'].endswith('.js'))
empty = os.path.join(work, 'empty'); os.makedirs(empty)
def variant(name, edit):
    b = os.path.join(work, name); shutil.copytree(good, b); edit(b); return b
def drop_from_manifest(b):
    m = json.load(open(os.path.join(b, 'MANIFEST.json'))); m['files'] = [x for x in m['files'] if x['name'] != part]; json.dump(m, open(os.path.join(b, 'MANIFEST.json'), 'w'))
def add_to_manifest(b):
    m = json.load(open(os.path.join(b, 'MANIFEST.json'))); m['files'].append({'name': 'rj-9.00000000.js', 'sha256': '0' * 64}); json.dump(m, open(os.path.join(b, 'MANIFEST.json'), 'w'))
def empty_checker(b):
    p = os.path.join(b, 'index.html'); t = open(p, encoding='utf-8').read(); s = t.index('<script data-keep-inline>') + len('<script data-keep-inline>'); e = t.index('</script>', s)
    open(p, 'w', encoding='utf-8').write(t[:s] + '\n(() => {})();\n' + t[e:])
res, out = {}, []
r = run(good, empty); res['plan_empty'] = r.returncode == 0 and json.loads(r.stdout)['write'] == sorted(json.loads(r.stdout)['write'], key=lambda n: [x['name'] for x in man['files']].index(n)) and len(json.loads(r.stdout)['write']) == len(man['files']) - 1
r = run(good, store_of(good), 'verify'); res['verify_ok'] = r.returncode == 0 and 'verified' in r.stdout
r = run(variant('omitted', drop_from_manifest), store_of(good), 'verify'); res['omitted'] = r.returncode == 1 and 'but the MANIFEST lists' in r.stdout
r = run(variant('extra', add_to_manifest), store_of(good), 'verify'); res['extra'] = r.returncode == 1 and 'but the MANIFEST lists' in r.stdout
r = run(variant('checker', empty_checker), store_of(good), 'verify'); res['checker'] = r.returncode == 1 and 'not the one the build inserted' in r.stdout
nl = os.path.join(work, 'nolc'); open(src + '.nolc', 'w').write(open(src).read().replace('<div><script data-keep-inline></script></div>\n', ''))
rr = subprocess.run(['node', builder, src + '.nolc', nl, '--no-load-check'], capture_output=True, text=True)
r = run(nl, empty); res['noloadcheck'] = rr.returncode == 0 and r.returncode == 1 and 'no inline load check' in r.stdout
st = store_of(good); json.dump({'text': 'something else'}, open(os.path.join(st, part + '.json'), 'w')); r = run(good, st); res['clobber'] = r.returncode == 1 and 'never overwritten' in r.stdout
r = run(good, store_of(good, skip=(part,)), 'verify'); res['missing'] = r.returncode == 1 and 'missing from the store' in r.stdout
st = store_of(good); json.dump({'text': open(os.path.join(good, 'index.html')).read() + '\n'}, open(os.path.join(st, 'index.html.json'), 'w')); r = run(good, st, 'verify'); res['stale_index'] = r.returncode == 1 and 'index.html' in r.stdout
for k, v in res.items(): print(f'{"PASS" if v else "FAIL"}  {k}')
print(json.dumps({'cases': res, 'all': all(res.values())}))
