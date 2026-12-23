#!/usr/bin/env python3
"""R125. The runner must never report success for something it did not test. Runs in a few seconds, with stand-ins for the suites."""
import contextlib, gzip, hashlib, io, json, shutil, subprocess, sys, tempfile, types
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parent)); sys.dont_write_bytecode = True
import verify as v

done = []
def ok(cond, what):
    done.append(what); print(('PASS: ' if cond else 'FAIL: ') + what)
    if not cond: sys.exit(1)
def quiet(f):
    """The result, or the message it stopped with."""
    out = io.StringIO()
    with contextlib.redirect_stdout(out):
        try: r = f()
        except SystemExit as e: r = e
    return r, out.getvalue()
def refused(r): return isinstance(r, SystemExit) and r.code not in (0, None)

with tempfile.TemporaryDirectory() as tmp:
    out = Path(tmp) / 'out'; out.mkdir()
    def args(*names, **k): return types.SimpleNamespace(**{'out': out, 'names': list(names), 'label': '', 'seed': 7, 'workers': 2, 'part': 25, 'require': None, 'repeat': 2, **k})
    names = {v.UNIT: ['Quality.Tests.Unit.Alpha.one', 'Quality.Tests.Unit.Alpha.two'], v.SQL: ['Quality.Tests.Integration.Beta.three']}
    real = v.listed, v.run_part; ran = []
    v.listed = lambda dll: names[dll]
    def part(suite, dll, name, methods, seed, extra=(), env=None):
        ran.extend(methods); suite.add(name, len(methods), 0, 0, 0); return {m: 1 for m in methods}
    v.run_part = part; v.os.environ['QR_TEST_SQL'] = v.os.environ.get('QR_TEST_SQL', 'none')

    # a name that matches nothing
    r, _ = quiet(lambda: v.focus(args('NoSuchTest'))); ok(refused(r) and 'Nothing has run' in str(r) and not ran, 'a name that matches no test is an error')
    r, _ = quiet(lambda: v.focus(args('Alpha', 'NoSuchTest'))); ok(refused(r) and 'NoSuchTest' in str(r) and not ran, 'one wrong name among good ones is an error, before anything runs')
    r, _ = quiet(lambda: v.focus(args())); ok(refused(r), 'no name at all is an error')
    r, t = quiet(lambda: v.focus(args('alpha'))); ok(r is True and sorted(ran) == names[v.UNIT] and 'sql: no test of these names' in t, 'a name in one suite runs that suite and says the other did not run')
    ran.clear(); r, _ = quiet(lambda: v.focus(args('Alpha', 'Beta'))); ok(r and len(ran) == 3, 'names of both suites run both')
    # a listing that is empty (a project that did not build, a renamed namespace)
    names[v.UNIT] = []; names[v.SQL] = []
    ok(refused(quiet(lambda: v.unit(args()))[0]) and refused(quiet(lambda: v.sql(args()))[0]) and refused(quiet(lambda: v.unit(args(), v.CALC, 'calc'))[0]), 'an empty test listing is an error in unit, sql and calc')
    ok(refused(quiet(lambda: v.perf(args()))[0]), 'a measurement whose test is gone is an error')
    # a listed test that never reported
    names[v.UNIT] = ['Quality.Tests.Unit.Alpha.one', 'Quality.Tests.Unit.Alpha.two']
    v.run_part = lambda s, d, n, m, seed, extra=(), env=None: (s.add(n, 1, 0, 0, 0), {m[0]: 1})[1]
    ok(quiet(lambda: v.unit(args()))[0] is False, 'a listed test without a result fails the suite')
    v.listed, v.run_part = real
    # a process that writes no result
    stub = Path(tmp) / 'bin'; stub.mkdir(); (stub / 'dotnet').write_text('#!/bin/sh\nexit 0\n'); (stub / 'dotnet').chmod(0o755); v.os.environ['PATH'] = f"{stub}:{v.os.environ['PATH']}"
    s = v.Suite(out, 'x'); quiet(lambda: v.run_part(s, Path(tmp) / 'no-such.dll', 'p', ['Quality.Tests.Unit.Alpha.one'], 1)); ok(quiet(s.close)[0] is False and s.r['failed'] == 1, 'a test process that ends well but writes no result fails')
    # skipped and empty parts
    def closed(*parts):
        s = v.Suite(out, 'x')
        for p in parts: quiet(lambda: s.add(*p))
        return quiet(s.close)[0]
    ok(closed(('a', 3, 0, 0, 0)) and not closed() and not closed(('a', 0, 0, 5, 0)) and not closed(('a', 3, 0, 0, 0), ('b', 0, 0, 2, 0)) and not closed(('a', 3, 0, 0, 0), ('b', 0, 0, 0, 0)), 'a suite or a part in which nothing ran is a failure')

    # the table of kept results
    kept = Path(tmp) / 'kept'; kept.mkdir(); now = v.state(); now['uncommitted'] = 0; v.state = lambda: now
    def keep(suite, label='', **k): (kept / f'{suite}-{label}.json').write_text(json.dumps({'suite': suite, 'label': label, **now, 'seed': 1, 'passed': 4, 'failed': 0, 'skipped': 0, 'seconds': 1, 'ok': True, **k}))
    def table(require=None): return quiet(lambda: v.report(args(out=kept, require=require)))
    r, t = table(); ok(r is False and 'all required suites passed' not in t, 'an empty folder is not a pass')
    keep('unit'); r, t = table('unit'); ok(r and 'all required suites passed' in t, 'a passed required suite is a pass')
    r, t = table(); ok(r and 'no list of required suites' in t, 'without a list of required suites it does not claim they all passed')
    ok(table('unit,sql')[0] is False, 'a required suite that has not run is not a pass')
    keep('unit', skipped=1); ok(table('unit')[0] is False, 'a required suite with a skipped test is not a pass')
    keep('unit', commit='0' * 40); ok(table('unit')[0] is False and table()[0] is False, 'a result of another commit is not a pass')
    keep('unit'); keep('sql', 'run1', seed=1, folder='/a'); keep('sql', 'run2', seed=1, folder='/b'); ok(table('unit,sql-run1,sql-run2')[0] is False, 'two SQL runs with one seed are not independent')
    keep('sql', 'run2', seed=2, folder='/a'); ok(table('unit,sql-run1,sql-run2')[0] is False, 'two SQL runs from one folder are not independent')
    keep('sql', 'run2', seed=2, folder='/b'); ok(table('unit,sql-run1,sql-run2')[0], 'two SQL runs with their own seed and folder are')

    # the release folder
    guide = (v.ROOT / 'docs/register/INSTALL.md').read_text(encoding='utf-8'); order = v.ordered(guide)
    ok({'01', '02a', '02b', '02c', '13', '16', '20', '28', '29', '15'} <= set(order) and '05' not in order, f'the guide names {len(order)} scripts and never the development-only one')
    pkg = Path(tmp) / 'pkg'; www = pkg / 'api/wwwroot'; shutil.copytree(v.ROOT / 'src/Quality.Api/wwwroot', www); (pkg / 'db').mkdir()
    page = next(www.rglob('*.css')); Path(f'{page}.gz').write_bytes(gzip.compress(page.read_bytes()))
    subprocess.run(['node', '-e', "const fs=require('fs');fs.writeFileSync(process.argv[1]+'.br',require('zlib').brotliCompressSync(fs.readFileSync(process.argv[1])))", str(page)], check=True)
    for p in v.plant_scripts(): shutil.copy2(p, pkg / 'db')
    shutil.copy2(v.ROOT / 'src/Quality.Api/appsettings.json', pkg / 'api'); shutil.copy2(v.ROOT / 'docs/register/INSTALL.md', pkg)
    def check():
        files = [p for p in pkg.rglob('*') if p.is_file() and p.name != 'SHA256SUMS.txt']
        (pkg / 'SHA256SUMS.txt').write_text(''.join(f'{hashlib.sha256(p.read_bytes()).hexdigest()}  ./{p.relative_to(pkg).as_posix()}\n' for p in files))
        r, _ = quiet(lambda: v.release(args(str(pkg)))); return r, json.loads((out / 'release.json').read_text())['failures']
    r, bad = check(); ok(r is True, f'a package without the development-only script passes {bad or ""}')
    dev = [p for p in (v.ROOT / 'db').glob('*.sql') if v.DEV.search(p.name)]; ok(len(dev) == 1 and dev[0].name not in {p.name for p in v.plant_scripts()}, 'the repository keeps its development-only script')
    shutil.copy2(dev[0], pkg / 'db'); r, bad = check(); ok(r is False and any('development-only' in b for b in bad), 'a package with it is refused'); (pkg / 'db' / dev[0].name).unlink()
    gone = next((pkg / 'db').glob('29_*')); body = gone.read_bytes(); gone.unlink(); r, bad = check(); ok(r is False and any('missing 29' in b for b in bad), 'a script the guide needs and the package lacks is named')
    gone.write_bytes(body + b'--'); ok(check()[0] is False, 'a changed script is refused'); gone.write_bytes(body); ok(check()[0] is True, 'the restored package passes')
    ok(refused(quiet(lambda: v.release(args(str(Path(tmp) / 'none'))))[0]) and refused(quiet(lambda: v.package(args(str(pkg))))[0]), 'a missing package, or one that would be overwritten, is an error')
print(f'{len(done)} checks passed')
