#!/usr/bin/env python3
"""R125, R128. The runner must never report success for something it did not test. Runs in a few seconds, with stand-ins for the suites."""
import inspect, contextlib, gzip, hashlib, io, json, shutil, subprocess, sys, tempfile, types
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
    def args(*names, **k): return types.SimpleNamespace(**{'out': out, 'names': list(names), 'label': '', 'seed': 7, 'workers': 2, 'part': 25, 'require': None, 'repeat': 2, 'resume': False, 'allow_resumed': False, 'port': 0, 'private': None, **k})
    dpr_dir = out / 'dpr'
    dpr_dir.mkdir()
    marker = dpr_dir / 'first.xlsx'
    marker.touch()
    class Resumed:
        kept = set(v.DPR_STEPS)
        def forget(self, names): self.kept.difference_update(names)
    saved = Resumed()
    v.fresh_outputs(saved, dpr_dir, *v.DPR_STEPS)
    ok(marker.exists() and len(saved.kept) == 5, 'a complete DPR group retains the workbooks and all results')
    saved.kept.remove('DPR calculated again, cell by cell')
    v.fresh_outputs(saved, dpr_dir, *v.DPR_STEPS)
    ok(not marker.exists() and not saved.kept, 'a failed DPR conversion reruns the producer and all four checks')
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

    # R128 (L24): a measurement that is switched off is a skip with its reason, never a pass
    xml = '<assemblies><assembly><collection><test name="A.R124_measure_x" type="A" method="R124_measure_x" result="Skip" time="0"><reason><![CDATA[A measurement, not a check: off]]></reason></test><test name="A.two" type="A" method="two" result="Pass" time="0"/></collection></assembly></assemblies>'
    (stub / 'dotnet').write_text(f"#!/bin/sh\nwhile [ $# -gt 1 ]; do shift; done\nprintf '%s' '{xml}' > \"$1\"\n"); s = v.Suite(out, 'x'); r, _ = quiet(lambda: v.run_part(s, Path(tmp) / 'no-such.dll', 'p', ['A.R124_measure_x', 'A.two'], 1))
    ok(set(r) == {'A.R124_measure_x', 'A.two'} and (s.r['passed'], s.r['skipped'], s.r['skips']) == (1, 1, {'A.R124_measure_x': 'A measurement, not a check: off'}), 'a skipped test is counted as skipped, with its reason')
    source = ''.join(p.read_text(encoding='utf-8') for p in (v.ROOT / 'src/Quality.Tests.Integration').glob('RegisterR124*.cs')); import re
    ok(len(re.findall(r'\[Fact\(Skip = Measuring\.Off[^\]]*\]\s+public async Task R124_measure', source)) == len(re.findall(r'public async Task R124_measure', source)) == 4 and '{ Length: > 0 } path) return;' not in source, 'the four measurements skip themselves instead of returning at once')

    # R128 (W11): an interrupted suite keeps its results and is no pass; it can be resumed, and says so
    now = v.state(); now['uncommitted'] = 0; whole = v.state; v.state = lambda: dict(now); v.listed = lambda dll: [f'Quality.Tests.Unit.Alpha.t{i}' for i in range(500)]; ran = []; stop = [True]
    def slow(suite, dll, name, methods, seed, extra=(), env=None):
        if stop[0] and name == 'part02': raise KeyboardInterrupt
        ran.append(name); suite.add(name, len(methods), 0, 0, 0); return {m: 1 for m in methods}
    v.run_part = slow
    def unit(**k):
        try: return quiet(lambda: v.unit(args(workers=1, **k)))
        except KeyboardInterrupt: return 'interrupted', ''
    r, _ = unit(); left = json.loads((out / 'unit.json').read_text()); ok(r == 'interrupted' and left['finished'] is False and left['ok'] is False and 'part01' in [p['part'] for p in left['parts']] and 'part02' not in [p['part'] for p in left['parts']], 'an interrupted suite keeps the parts it had and is marked as not finished')
    def table_of(*suites, **k):
        folder = Path(tmp) / 'one'; shutil.rmtree(folder, ignore_errors=True); folder.mkdir()
        for x in suites: shutil.copy2(out / f'{x}.json', folder)
        return quiet(lambda: v.report(args(out=folder, require=','.join(suites), **k)))
    r, t = table_of('unit'); ok(r is False and 'NOT FINISHED' in t and 'did not finish' in t, 'the table shows it as not finished and does not accept it')
    ok(refused(unit(resume=True, seed=8)[0]), 'a run with another seed is not a continuation'); kept_parts = {p['part'] for p in left['parts']}
    stop[0] = False; ran.clear(); r, t = unit(resume=True); done_now = json.loads((out / 'unit.json').read_text()); ok(r is True and not kept_parts & set(ran) and 'part02' in ran and done_now['passed'] == 500 and done_now['runs'] == 2 and 'not one uninterrupted run' in t, 'resuming runs the missing parts only and says that it is two runs')
    r, t = table_of('unit'); ok(r is False and 'not one uninterrupted run' in t and table_of('unit', allow_resumed=True)[0] is True, 'a resumed result is accepted only when that is allowed by name')
    ok(refused(unit(resume=True)[0]), 'a finished suite is not resumed'); now['commit'] = 'f' * 40; ok(refused(unit(resume=True)[0]), 'nor is one of another commit'); now['commit'] = left['commit']; now['uncommitted'] = 1; ok(refused(unit(resume=True)[0]), 'nor one with uncommitted files')
    v.listed, v.run_part = real; v.state = whole
    # large data sets run in a process and databases of their own
    v.listed = lambda dll: [f'Quality.Tests.Integration.Beta.{n}' for n in ('one', 'two', 'three', 'R79_M2_a_deep_page_refresh', 'R67_M2_x')]; chunks = []
    v.run_part = lambda s, d, n, m, seed, extra=(), env=None: (chunks.append(m), s.add(n, len(m), 0, 0, 0), {x: 1 for x in m})[2]; quiet(lambda: v.sql(args()))
    ok(all(len(c) == 1 for c in chunks if any(h in m for m in c for h in v.HEAVY)) and [3] == [len(c) for c in chunks if len(c) > 1], 'a test with a large data set shares its databases with no other test'); v.listed, v.run_part = real

    # R129: with --no-build an older build was run and its result written down for the newer commit
    root = v.ROOT; v.ROOT = Path(tmp) / 'built'; own = v.ROOT / 'src/Quality.Core/Rules.cs'; to = v.ROOT / 'src/Quality.Tests.Integration/bin/Debug/net10.0'
    own.parent.mkdir(parents=True); own.write_text('//'); ok(v.stale(to) == ['src/Quality.Tests.Integration/bin/Debug/net10.0: nothing built'], 'a folder without a build is named'); to.mkdir(parents=True)
    for n in ('Quality.Core.dll', 'Other.dll'): (to / n).write_bytes(b'MZ')
    v.os.utime(to / 'Other.dll', (1, 1)); ok(not v.stale(to), 'a build that is newer than its sources is used'); v.os.utime(to / 'Quality.Core.dll', (1, 1)); f = v.stale(to); ok(len(f) == 1 and f[0].endswith('Quality.Core.dll: older than its source'), 'a program file older than its source is named')
    (own.parent / 'obj').mkdir(); v.os.utime(own, (0, 0)); (own.parent / 'obj/Generated.cs').write_text('//'); ok(not v.stale(to), 'a generated file is no source'); v.ROOT = root; shutil.rmtree(Path(tmp) / 'built')

    # R128 (W11): what is missing is said before anything runs, and is neither a pass nor a failure of the register
    def clone(name, *more):
        subprocess.run(['git', 'init', '-q', str(Path(tmp) / name)], check=True); d = Path(tmp) / name
        for f in ('src/Quality.Api/wwwroot/register/sw.js', 'tools/register/e2e/walkthrough.js'): (d / f).parent.mkdir(parents=True, exist_ok=True); shutil.copy2(v.ROOT / f, d / f)
        subprocess.run(['git', '-C', str(d), 'add', '-A'], check=True); subprocess.run(['git', '-C', str(d), '-c', 'user.name=x', '-c', 'user.email=x@example.invalid', 'commit', '-qm', 'x'], check=True); return d
    root = v.ROOT; v.ROOT = clone('a folder with spaces').resolve(); f = v.history(); ok(len(f) == 1 and 'git fetch --unshallow' in f[0] and '3b72ba3' in f[0], 'earlier builds missing from the history are named, with the command that brings them'); ok(v.state()['source'] == 'checkout', 'a checkout is known as one, in a folder with spaces too')
    shutil.rmtree(v.ROOT / '.git'); f = v.history(); one = v.state(); ok('source archive' in f[0] and one['source'] == 'archive' and v.needs('package'), 'a source archive is told apart from a checkout, and builds no release')
    inside = v.ROOT / 'tools/register/e2e/walkthrough.js'; inside.write_text(inside.read_text() + '\n'); ok(v.state()['commit'] != one['commit'] and v.state()['commit'].startswith('archive '), 'an archive is identified by its content')
    subprocess.run(['git', 'init', '-q', tmp], check=True); ok(v.state()['source'] == 'archive', "an archive inside somebody else's repository is still an archive"); shutil.rmtree(Path(tmp) / '.git'); v.ROOT = root
    ok(not v.history() if v.checkout() and v.sh(['git', 'rev-parse', '--is-shallow-repository']).stdout.strip() == 'false' else v.history(), f'the history of this folder is judged right ({len(v.revisions())} earlier builds)')
    keepenv = dict(v.os.environ); v.os.environ['CHROMIUM_PATH'] = str(Path(tmp) / 'no-browser'); ok(any('browser does not start' in x for x in v.needs('browser')), 'a missing browser is found before the browser checks')
    v.os.environ['NODE_PATH'] = str(Path(tmp)); ok(any('playwright was not found' in x for x in v.needs('browser')), 'so is a missing playwright'); v.os.environ.clear(); v.os.environ.update(keepenv)
    for k in ('SQLCMD', 'QR_SQL', 'QR_TEST_SQL', 'PRACTICE_AXE'): v.os.environ.pop(k, None)
    ok(sum('is not set' in x for x in v.needs('connected')) == 2 and any('QR_TEST_SQL' in x for x in v.needs('sql')) and any('axe' in x for x in v.needs('kit')), 'so are the server settings and axe'); v.os.environ.clear(); v.os.environ.update(keepenv)
    path = v.os.environ['PATH']; only = Path(tmp) / 'only'; only.mkdir(); [(only / n).symlink_to(shutil.which(n)) for n in ('git', 'node')]; v.os.environ['PATH'] = str(only); ok(any('LibreOffice' in x for x in v.needs('kit')) and any('dotnet' in x for x in v.needs('unit')), 'so are LibreOffice and the .NET SDK'); v.os.environ['PATH'] = path
    (out / 'browser.json').unlink(missing_ok=True); r, t = quiet(lambda: v.not_set_up(args(), 'browser', ['no browser'])); x = json.loads((out / 'browser.json').read_text()); ok(r == 3 and x['ok'] is False and not x['passed'] and not x['failed'] and 'nothing has been tested' in t, 'a suite that could not start is recorded as not tested, with exit 3')
    r, t = table_of('browser'); ok(r is False and 'SETUP, not run' in t and 'was not set up' in t, 'and the table does not take it for a pass or a failure')
    r = v.sh([sys.executable, str(v.ROOT / 'tools/register/verify.py'), 'browser', '--out', str(Path(tmp) / 'cli')], env={**v.os.environ, 'CHROMIUM_PATH': '/no-browser'}); ok(r.returncode == 3 and 'nothing has been tested' in r.stdout, 'the command itself ends with 3 for a setup failure')
    ok(v.sh([sys.executable, str(v.ROOT / 'tools/register/verify.py'), 'walk', '--resume', '--out', str(Path(tmp) / 'cli')]).returncode == 1, 'the walkthrough runs as one piece and refuses to be resumed')
    ok('build-server' not in inspect.getsource(v.package), 'building a release stops no compiler of another checkout')

    with v.socket.socket() as x: x.bind(('127.0.0.1', 0)); x.listen(); busy = v.taken(x.getsockname()[1]); port = x.getsockname()[1]
    ok('is in use' in busy[0] and not v.taken(port), "somebody else's API on the walkthrough's port is found before the start")

    # R128 (W11): the connected scripts wait for the database and for the first account; the casting-cell script is part of the group
    e2e = v.ROOT / 'tools/register/e2e'; bash = lambda text, **env: v.sh(['bash', '-c', f'sleep() {{ :; }}; . "{e2e}/setup.sh"; ' + text], env={**v.os.environ, **env})
    r = bash('wait_database', SQLCMD='false'); ok(r.returncode == 3 and 'did not answer' in r.stderr, 'a database server that does not answer is a setup failure')
    log = Path(tmp) / 'api.log'; log.write_text('stopped'); r = bash(f'true & p=$!; wait $p; wait_api http://127.0.0.1:1 $p "{log}"'); ok(r.returncode == 3 and 'stopped before it was ready' in r.stderr, 'an API that stopped is a setup failure at once')
    r = bash(f'curl() {{ case "$*" in *auth/login*) printf 401;; *) printf 200;; esac; }}; wait_api http://127.0.0.1:1 $$ "{log}"', Bootstrap__AdminUsername='a', Bootstrap__AdminPassword='b'); ok(r.returncode == 3 and 'bootstrap administrator' in r.stderr and '401' in r.stderr, 'an API without its first account is a setup failure, before any sign-in check')
    runner = (e2e / 'run.sh').read_text(encoding='utf-8'); group = (e2e / 'confirmed.sh').read_text(encoding='utf-8'); ok('e2e/confirmed.sh' in runner and 'verify.py" setup walk' in runner and runner.count('wait_api http') == 4 and 'auth/login' not in runner and all(f'run {n}' in group for n in v.CONNECTED), 'the walkthrough runs the confirmed profile, casting cell first, and waits after every start')
    s = v.Suite(out, 'x'); quiet(lambda: v.confirmed(s, 'PASS: hold\nPASS: r100-connected\nPASS: r104-connected\n')); ok(quiet(s.close)[0] is False and any('r101-connected: did not pass' in x for x in s.r['failures']), 'a connected group without its casting-cell script fails')
    s = v.Suite(out, 'x'); r = v.script(s, ['bash', '-c', 'echo "SETUP: no server"; exit 3']); ok(r[0] == 3 and s.r['setup'] == ['no server'], 'a setup failure inside the script reaches the result')

    ten = 'PASS: 1 and 6: x\nPASS: 2: x\nPASS: 3: x\nPASS: 4: x\nPASS: 5: x\nPASS: 7: x\nPASS: 8: x\nPASS: 9: x\n'; keep_script = v.script; quiet_run = lambda log: quiet(lambda: v.rehearsal(args('n', 'a', 'b')))[0]
    v.script = lambda s, cmd: (0, ten); r = quiet_run(ten); ok(r is False and 'point 10 of the rehearsal said nothing' in json.loads((out / 'rehearsal.json').read_text())['failures'], 'an installation rehearsal that leaves out one of its ten points fails')
    v.script = lambda s, cmd: (0, ten + 'PASS: 10: x\n'); ok(quiet_run(ten) is True, 'with all ten it passes'); v.script = keep_script; ok(refused(quiet(lambda: v.rehearsal(args('n')))[0]), 'it needs three releases')
    r = v.sh(['bash', str(e2e / 'install_rehearsal.sh'), tmp, tmp, tmp, str(Path(tmp) / 'r')], env={**v.os.environ, 'SQLCMD': 'false', 'QR_SQL': 'x'}); ok(r.returncode == 3 and 'not an unpacked release' in r.stderr, 'a folder that is no release is a setup failure')
    three = Path(tmp) / 'three'; [((three / f).parent.mkdir(parents=True, exist_ok=True), (three / f).write_text('x')) for f in ('api/Quality.Api.dll', 'db/01_master_schema.sql', 'SHA256SUMS.txt')]
    r = v.sh(['bash', str(e2e / 'install_rehearsal.sh'), *[str(three)] * 3, str(Path(tmp) / 'r')], env={**v.os.environ, 'SQLCMD': 'sqlcmd -S plant-server', 'QR_SQL': 'Server=plant-server;User Id=x'}); ok(r.returncode == 3 and 'only a test server on this machine' in r.stderr, 'the rehearsal refuses a server on another machine')

    # R128 (W11): LibreOffice does not finish: the machine or the workbook
    office = v.ROOT / 'tools/register/practice/office.py'; book = Path(tmp) / 'Large.xlsx'; book.write_bytes(b'x' * 4096); fake = Path(tmp) / 'office'; fake.mkdir(); so = fake / 'soffice'
    def recalc(body):
        so.write_text('#!/bin/bash\nfor a in "$@"; do [ "$p" = --outdir ] && out=$a; p=$a; last=$a; done\n' + body); so.chmod(0o755)
        return v.sh([sys.executable, str(office), str(Path(tmp) / 'recalc'), str(book)], env={**v.os.environ, 'PATH': f'{fake}:{path}', 'QR_OFFICE_SECONDS': '1'})
    r = recalc('sleep 20'); ok(r.returncode == 3 and 'one cell did not finish either' in r.stderr and 'Nothing has been checked' in r.stderr, 'a machine on which LibreOffice finishes nothing is a setup failure')
    r = recalc('case "$last" in *one-cell*) cp "$last" "$out";; *) sleep 20;; esac'); ok(r.returncode == 1 and 'Large.xlsx (4 kB)' in r.stderr and 'time limit' in r.stderr and 'processors, load' in r.stderr, 'a workbook that LibreOffice cannot finish is named, with its size, the limit and the load')
    r = recalc('case "$last" in *one-cell*) cp "$last" "$out";; *) echo "cannot read"; exit 0;; esac'); ok(r.returncode == 1 and 'exit 0' in r.stderr and 'cannot read' in r.stderr, 'an end without a workbook is a failure even with exit 0'); ok(recalc('cp "$last" "$out"').returncode == 0, 'a workbook that is written passes')

    # the table of kept results
    kept = Path(tmp) / 'kept'; kept.mkdir(); now = v.state(); now['uncommitted'] = 0; v.state = lambda: now
    def keep(suite, label='', **k): (kept / f'{suite}-{label}.json').write_text(json.dumps({'suite': suite, 'label': label, **now, 'seed': 1, 'passed': 4, 'failed': 0, 'skipped': 0, 'seconds': 1, 'ok': True, **k}))
    def table(require=None): return quiet(lambda: v.report(args(out=kept, require=require)))
    r, t = table(); ok(r is False and 'all required suites passed' not in t, 'an empty folder is not a pass')
    keep('unit'); r, t = table('unit'); ok(r and 'all required suites passed' in t, 'a passed required suite is a pass')
    r, t = table(); ok(r and 'no list of required suites' in t, 'without a list of required suites it does not claim they all passed')
    ok(table('unit,sql')[0] is False, 'a required suite that has not run is not a pass')
    keep('unit', skipped=1); ok(table('unit')[0] is False, 'a required suite with a skipped test is not a pass')
    keep('unit', skipped=1, skips={'A.R124_measure_x': 'A measurement, not a check: off'}); r, t = table('unit'); ok(r and '1 measurements skipped, not run: R124_measure_x' in t, 'a measurement that is switched off is named as skipped, and allowed')
    keep('unit', skipped=2, skips={'A.R124_measure_x': 'A measurement, not a check: off', 'A.y': 'later'}); ok(table('unit')[0] is False, 'another skip beside it is not')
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
    shutil.copy2(v.ROOT / 'src/Quality.Api/appsettings.json', pkg / 'api'); now = v.state(); (pkg / 'BUILD.txt').write_text(f"Quality Rejection {v.RELEASE}\ncommit {now['commit']}\ntablet bundle {now['bundle']}\n")
    (pkg / 'api/web.config').write_text('<configuration><aspNetCore processPath="dotnet" arguments=".\\Quality.Api.dll" modules="AspNetCoreModuleV2" hostingModel="inprocess" /></configuration>')
    for d, l in (('docs', v.GUIDES), ('docs/register', v.ROUND)):
        (pkg / d).mkdir(parents=True, exist_ok=True)
        for n in l: shutil.copy2(v.ROOT / d / n, pkg / d) if (v.ROOT / d / n).is_file() else (pkg / d / n).write_text('# Written at the end of the round\n')
    shutil.copy2(v.ROOT / 'docs/register/INSTALL.md', pkg)
    for n in ('Quality.Api.dll', 'Quality.Core.dll', 'Quality.Api.deps.json', 'Quality.Api.runtimeconfig.json'): (pkg / 'api' / n).write_text('{}' if n.endswith('json') else f'MZ synthetic {n}')
    web = lambda when, tag='A': json.dumps({'Endpoints': [{'ResponseHeaders': [{'Name': 'ETag', 'Value': tag}, {'Name': 'Last-Modified', 'Value': when}]}]}, separators=(',', ':'))
    webs = pkg / 'api/Quality.Api.staticwebassets.endpoints.json'; webs.write_text(web('Fri, 25 Dec 2026 10:30:28 GMT'))
    built = v.shipped(pkg / 'api'); v.fresh_program = lambda: (built, '')   # the build itself is proved by package and release, not here
    def check():
        files = [p for p in pkg.rglob('*') if p.is_file() and p.name != 'SHA256SUMS.txt']
        (pkg / 'SHA256SUMS.txt').write_text(''.join(f'{hashlib.sha256(p.read_bytes()).hexdigest()}  ./{p.relative_to(pkg).as_posix()}\n' for p in files))
        r, _ = quiet(lambda: v.release(args(str(pkg)))); return r, json.loads((out / 'release.json').read_text())['failures']
    r, bad = check(); ok(r is True, f'a package without the development-only script passes {bad or ""}')
    dev = [p for p in (v.ROOT / 'db').glob('*.sql') if v.DEV.search(p.name)]; ok(len(dev) == 1 and dev[0].name not in {p.name for p in v.plant_scripts()}, 'the repository keeps its development-only script')
    shutil.copy2(dev[0], pkg / 'db'); r, bad = check(); ok(r is False and any('development-only' in b for b in bad), 'a package with it is refused'); (pkg / 'db' / dev[0].name).unlink()
    gone = next((pkg / 'db').glob('29_*')); body = gone.read_bytes(); gone.unlink(); r, bad = check(); ok(r is False and any('missing 29' in b for b in bad), 'a script the guide needs and the package lacks is named')
    gone.write_bytes(body + b'--'); ok(check()[0] is False, 'a changed script is refused'); gone.write_bytes(body); ok(check()[0] is True, 'the restored package passes')

    # R128 (W12): one package for each thing that must not be shipped. Each is refused with its reason, and the value itself is never repeated
    def spoiled(what, file, text, reason, value=None, also=()):
        """The file with this text (added to it, or made from it by a function), checked, and put back."""
        p = pkg / file; old = p.read_bytes() if p.is_file() else None; p.parent.mkdir(parents=True, exist_ok=True)
        new = text(old.decode('utf-8-sig')) if callable(text) else (old or b'').decode('utf-8-sig') + text if isinstance(text, str) else text; assert callable(text) is False or new != old.decode('utf-8-sig'), what
        p.write_bytes(new if isinstance(new, bytes) else new.encode()); r, bad = check()
        ok(r is False and any(reason in b for b in bad) and not (value and value in ' '.join(bad)), f'refused: {what}')
        p.write_bytes(old) if old is not None else p.unlink()
    app = 'api/appsettings.json'; put = lambda name, value: lambda t: re.sub(rf'"{name}": [^,\n}}]*', f'"{name}": {json.dumps(value)}', t, count=1)
    for key in ('b64+with/signs=and-dash_0123456789==', 'PlainLettersAndDigits0123456789012345'): spoiled('a signing key ' + ('with + / = -' if '+' in key else 'of letters and digits'), app, put('Key', key), 'Jwt:Key has a value', key)
    spoiled('a password in the JSON settings, however short', app, put('AdminPassword', 'x1'), 'Bootstrap:AdminPassword has a value'); spoiled('a filled connection string', app, put('Master', 'Server=plant;Trusted_Connection=True'), 'ConnectionStrings:Master has a value')
    spoiled('a password in a guide', 'docs/USER_GUIDE.md', '\nServer=x;User Id=sa;Password=Synthetic1;\n', 'a password in a connection string', 'Synthetic1'); spoiled('a password in a script', 'api/wwwroot/dashboard/labels.js', "\nconst adminPassword = 'Synthetic-1!';\n", 'a password', 'Synthetic-1!')
    spoiled('a private key', 'docs/USER_GUIDE.md', '\n-----BEGIN RSA PRIVATE KEY-----\n', 'a key or token'); spoiled('a sign-in token', 'docs/USER_GUIDE.md', '\neyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ4eHh4eHgifQ.c2lnbmF0dXJlLXN5bnRo\n', 'a key or token')
    import release_audit
    small = Path(tmp) / 'small'; small.mkdir(); paths = {'a Windows user folder': r'C:\Users\SYN_PERSON\source', 'one with doubled separators': r'"D:\\Users\\SYN_PERSON\\x"', 'a Linux user folder': '/home/synperson/app', 'a Mac user folder': '/Users/synperson/app', 'a temporary folder': '/tmp/synperson/build', 'one on a file server': r'\\syn-server\Users\SYN_PERSON'}
    for name, text in paths.items():
        for file in ('x.md', 'x.js', 'x.json'): (small / file).write_text(f'{{"from": {text if text[0] == chr(34) else json.dumps(text)}}}' if file.endswith('json') else f'see {text} here\n')
        f = release_audit.audit(small); ok(len(f) == 3 and all('user folder or temporary path' in x for x in f) and 'synperson' not in str(f).lower(), f'{name} is found in a guide, a script and a settings file, and is not repeated')
    [p.unlink() for p in small.iterdir()]; (small / 'x.md').write_text('C:\\Users\\<user>\\x, C:\\Users\\Public, %USERPROFILE%, /api/users/5, /home/<name>, GET /register/\n'); ok(not release_audit.audit(small), 'an example without a person is allowed'); (small / 'x.md').unlink()
    # R129: a text of a compiled file can begin at an odd byte; it was found at an even one only
    (small / 'own').mkdir(); names = Path(tmp) / 'names.txt'; names.write_text('Synthetic Privatename\n', encoding='utf-8')
    for at in (10, 11):
        (small / 'own/Quality.Core.dll').write_bytes(b'\0' * at + ('Synthetic Privatename ' + paths['a Windows user folder']).encode('utf-16-le') + b'\0' * 8)
        ok(len(release_audit.audit(small)) == 1 and release_audit.private(small, names) == ['own/Quality.Core.dll: 1'], f'a user folder and a private name inside a compiled file are found at byte {at}')
    shutil.rmtree(small / 'own')
    spoiled('a user folder in a guide', 'docs/RECOVERY.md', '\n' + paths['a Windows user folder'] + '\n', 'docs/RECOVERY.md line', 'SYN_PERSON'); spoiled('a user folder in a script', 'api/wwwroot/register/b14/register.js', '\n// ' + paths['a Linux user folder'], 'register.js line', 'synperson')
    hidden = b'const from="C:\\\\Users\\\\SYN_PERSON\\\\x"'; (small / 'x.js.gz').write_bytes(gzip.compress(hidden)); subprocess.run(['node', '-e', "require('fs').writeFileSync(process.argv[1],require('zlib').brotliCompressSync(Buffer.from(process.argv[2])))", str(small / 'x.js.br'), hidden.decode()], check=True)
    f = release_audit.audit(small); ok(len(f) == 2 and all('(opened)' in x and 'user folder' in x for x in f) and 'SYN_PERSON' not in str(f), 'the compressed copies are opened and read too'); (small / 'x.js.gz').write_bytes(b'cut'); ok(any('does not open' in x for x in release_audit.audit(small)), 'and a copy that does not open is named')
    spoiled('debug symbols', 'api/Quality.Api.pdb', b'BSJB', 'not part of a release'); spoiled('the path of the debug symbols in our own file', 'api/Quality.Api.dll', b'MZ\0\0/build/src/obj/Release/Quality.Api.pdb\0', 'debug symbol file'); spoiled('a workbook', 'docs/plant.xlsx', b'PK', 'not part of a release'); spoiled('a second settings file', 'api/appsettings.Development.json', '{}', 'not part of a release'); spoiled('a test log', 'docs/run.log', 'x', 'not part of a release'); spoiled('a temporary file of Office', 'docs/~$plan.md', 'x', 'not part of a release')
    spoiled('a development script under another name', 'db/30_machines.sql', dev[0].read_text(encoding='utf-8'), 'a development-only database script'); spoiled('the synthetic catalogue', 'db/30_catalogue.sql', '-- synthetic catalogue\n', 'a development-only database script'); spoiled('content of another project', 'docs/USER_GUIDE.md', '\nEquipment breakdown of FDY1\n', 'content of another project')
    spoiled('a link that leads nowhere', 'docs/USER_GUIDE.md', '\n[x](SPECIFICATION.md)\n', 'docs/USER_GUIDE.md -> SPECIFICATION.md'); spoiled('a link to a heading that is not there', 'docs/USER_GUIDE.md', '\n[x](RECOVERY.md#no-such-heading)\n', '#no-such-heading'); spoiled('a link out of the package', 'docs/USER_GUIDE.md', '\n[x](../../tools/x.md)\n', '../../tools/x.md')
    spoiled('a register that is on', app, lambda t: t.replace('"Register": { "Enabled": false', '"Register": { "Enabled": true'), 'the register is off'); spoiled('one approval level', app, put('ApprovalLevels', 1), 'two approval levels'); spoiled('no approval level', app, lambda t: re.sub(r',\s*"ApprovalLevels": 2', '', t), 'two approval levels'); spoiled('synthetic data on', app, put('SyntheticData', True), 'no synthetic data')
    spoiled('a service worker with old hashes', 'api/wwwroot/register/register.css', '/* later */', 'the service worker holds the hashes'); spoiled('settings of a site in web.config', 'api/web.config', lambda t: t.replace('</configuration>', '<environmentVariable name="Jwt__Key" value="synthetic" /></configuration>'), 'Jwt__Key has a value')
    # the separate review of R128: a package without a program, or with somebody else's, passed
    held = {p: p.read_bytes() for p in (pkg / 'api').iterdir() if p.name.startswith('Quality.')}; [p.unlink() for p in held]; r, bad = check(); ok(r is False and any('the program is in the package: missing Quality.Api.dll' in b for b in bad), 'refused: a package without its program'); [p.write_bytes(b) for p, b in held.items()]
    # every build writes the web files at another time: that is no difference, everything else in the list is
    old = webs.read_bytes(); webs.write_text(web('Sat, 26 Dec 2026 11:00:00 GMT')); ok(check()[0] is True, 'the time at which the web files were written is no difference'); webs.write_bytes(old)
    for what, text in (('another web file in the list', web('Fri, 25 Dec 2026 10:30:28 GMT', 'B')), ('a write time that is no time', web('yesterday'))): spoiled(what, 'api/' + webs.name, text.encode(), webs.name + ' is different')
    spoiled('a program file of another commit', 'api/Quality.Core.dll', b'MZ older', 'Quality.Core.dll is different'); spoiled('a foreign program file', 'api/Foreign.Tool.dll', b'MZ foreign', 'Foreign.Tool.dll is not of this commit')
    (kept / 'release-.json').write_text(json.dumps({'suite': 'release', 'label': '', **now, 'seed': 1, 'passed': 4, 'failed': 0, 'skipped': 0, 'seconds': 1, 'ok': True, 'private': 'not checked'})); ok('private names and values were NOT CHECKED' in table()[1], 'the report repeats that private names were not looked for')
    spoiled('a package of another commit', 'BUILD.txt', lambda t: re.sub(r'commit \w+', 'commit ' + '0' * 40, t), 'BUILD.txt names this commit'); spoiled('an empty guide', 'docs/WINDOWS_IIS_GUIDE.md', lambda t: ' ', 'missing docs/WINDOWS_IIS_GUIDE.md')
    values = Path(tmp) / 'values.txt'; values.write_text('SYN PERSON NINE\nSYN-MACHINE-77\n'); ok(not release_audit.private(pkg, values), 'a private list without a hit passes')
    note = pkg / 'docs/USER_GUIDE.md'; old = note.read_text(encoding='utf-8'); note.write_text(old + '\nAsk Syn Person Nine.\n', encoding='utf-8'); f = release_audit.private(pkg, values); ok(f == ['docs/USER_GUIDE.md: 1'], 'a private name is found, with its file and not its text'); note.write_text(old, encoding='utf-8')
    # the order of the scripts, judged script by script (the R127 guide stopped at 28 and mentioned 29 elsewhere)
    spoiled('a fresh installation that stops at 28', 'INSTALL.md', lambda t: t.replace('16–20, 22–29 in ascending', '16–20, 22–28 in ascending'), 'fresh master: 29 is missing'); spoiled('an upgrade that stops at 28', 'INSTALL.md', lambda t: t.replace('sequence through 29', 'sequence through 28'), 'stops before 29')
    spoiled('a runbook that stops at 28', 'docs/DATABASE_RUNBOOK.md', lambda t: re.sub(r'sqlcmd [^\n]*db/29_[^\n]*\n', '', t), 'fresh installation: 29 is missing'); spoiled('a runbook whose upgrade lacks 29', 'docs/DATABASE_RUNBOOK.md', lambda t: t.replace(', then `29_upgrade_master_register_r124.sql`, on the master', ', on the master'), 'upgrade: 29 is missing'); spoiled('a runbook that checks through 28', 'docs/DATABASE_RUNBOOK.md', lambda t: t.replace('script map through 29', 'script map through 28'), 'stops before 29')
    ok(any('30 has no place' in x for x in v.order_faults(guide, (v.ROOT / 'docs/DATABASE_RUNBOOK.md').read_text(encoding='utf-8'), [*{p.name for p in v.plant_scripts()}, '30_new.sql'])), 'a new production script without a place in the guide is named'); ok(check()[0] is True, 'the package put back in order passes')
    ok(refused(quiet(lambda: v.release(args(str(Path(tmp) / 'none'))))[0]) and refused(quiet(lambda: v.package(args(str(pkg))))[0]), 'a missing package, or one that would be overwritten, is an error')
print(f'{len(done)} checks passed')
