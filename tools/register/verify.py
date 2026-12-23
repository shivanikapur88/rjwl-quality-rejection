#!/usr/bin/env python3
"""R124. One runner for the register's checks. Synthetic data and disposable databases only; never point it at the plant.

  verify.py fast                      build, unit tests, tablet bundle, wording and Hindi ids        (development, about 2 minutes)
  verify.py focus NAME [NAME ...]     the unit and SQL tests whose class or method contains a NAME   (while correcting something)
  verify.py calc                      the calculation tests, the independent calculator included
  verify.py unit | sql                one complete suite; sql: --workers 3 --seed 122
  verify.py browser                   the browser checks that need no database (one at a time: they measure waiting)
  verify.py walk [AXE.js]             the connected walkthrough on a real API and disposable databases (needs SQLCMD and QR_SQL, see e2e/run.sh)
  verify.py kit DEMO.json [AXE.js]    builds the practice page from a walkthrough's demo.json and runs every check on it; the kit stays in <out>/kit
  verify.py perf                      the 20,000-booking measurement, alone
  verify.py release PACKAGE           checks a built release folder: hashes, compressed copies, tablet bundle, nothing private
  verify.py report --require a,b,c    one table of the kept results; fails when a required suite has not run on this commit

Every suite writes <out>/<suite>[-label].json: commit, uncommitted files, tablet bundle, seed, machine, start, seconds, passed, failed, skipped, and the
failed names. Nothing is retried. A failed or missing part fails the suite.

SQL: QR_TEST_SQL names a test server. The suite is cut into parts of about 25 tests. Each part is a process of its own with its own
three databases and API login (random names), so parts share no machine, calendar or booking. Tests known to be heavy are parts of their
own. Browser checks and measurements never run beside anything else: the runner holds one lock per output folder.
"""
import argparse, concurrent.futures as cf, fcntl, hashlib, json, os, platform, random, re, shutil, subprocess, sys, tempfile, threading, time
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
UNIT, SQL = (ROOT / f'src/Quality.Tests.{n}/bin/Debug/net10.0/Quality.Tests.{n}.dll' for n in ('Unit', 'Integration'))
HEAVY = ('R79_M2_', 'R63_M7_', 'R67_M2_', 'R124_measure', 'R123_review_helpers', 'R123_listing_runs', 'R124_no_step', 'R77_', 'R78_M3', 'R76_H2')
CALC = ('R124', 'R123', 'R120Tests', 'R112', 'R111', 'R109', 'R107', 'R106', 'R105', 'R104', 'WorkedShift', 'AnalysisCalc')
BROWSER = [   # name, command; {url} is a loopback copy of wwwroot
    ('wording', 'node tools/register/i18n_check.js'), ('hindi ids', 'node tools/register/hindi_review.js'), ('bundle', 'node tools/register/bundle.js --check'),
    ('stage masters', 'python3 tools/register/stage_masters_check.py'), ('masters', 'python3 tools/register/practice/r104_masters_test.py'),
    ('crosswalk', 'python3 tools/register/practice/mr_crosswalk_check.py'), ('review forms', 'python3 tools/register/practice/review_forms_test.py'),
    ('machine links', 'python3 tools/register/practice/r116_links_test.py'), ('review controls', 'python3 tools/register/practice/review_controls.py'),
    ('screens after a fault', 'node tools/register/e2e/r123_workflow.js'), ('faults and tabs', 'node tools/register/e2e/r124_offline.js'),
    ('daily allocation', 'python3 tools/register/practice/r118_daily_test.py'), ('r109', 'node tools/register/practice/r109.cjs'), ('r111 output', 'node tools/register/practice/r111-output.cjs'), ('r114 expiry', 'node tools/register/practice/r114-expiry.cjs'),
    *((n, f'node tools/register/practice/{n}.cjs {{url}}') for n in ('r107', 'r107-resend', 'r109-peer', 'r111-peer', 'r115-allocation', 'r117-allocation', 'r119-history')),
]
KIT = [   # name, command; {k} is the kit folder, {h} its page
    *((n, f'node tools/register/practice/{n}.cjs {{k}}') for n in ('test', 'r102-drafts', 'stages', 'r101', 'r100', 'r96-independent', 'duplicate-draft', 'r93', 'r94', 'r90', 'hold-retry', 'practice-drafts',
        'draft-storage', 'buttons', 'hindi-grids', 'print', 'r110-report', 'r124-offline', 'r124-widths')),
    *((f'duplicate-draft {" ".join(x)}', f'node tools/register/practice/duplicate-draft.cjs {{k}} {" ".join(x)}') for x in (('--saved-owner',), ('--saved-owner', '--reset'), ('--exit',))),
    *((n, f'node tools/register/practice/{n}.cjs {{h}}') for n in ('r96', 'r108', 'r116_screens', 'r118-hold')),
    ('r117 catalogue', 'node tools/register/practice/r117_catalogue.cjs {h} {k}/choices.json'), ('r111 hindi', 'node tools/register/practice/r111-hindi.cjs {k}/report.json'),
    ('private sample', 'python3 tools/register/practice/private_sample_check.py {k}'),
]
PRINT = threading.Lock()


def sh(cmd, **kw): return subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, errors='replace', **kw)
def say(*a):
    with PRINT: print(*a, flush=True)
def clean(text): return re.sub(r'(?i)(password|pwd)\s*=\s*[^;"\'\s]*', r'\1=***', text)


def state():
    sw = (ROOT / 'src/Quality.Api/wwwroot/register/sw.js').read_text(encoding='utf-8')
    return {'commit': sh(['git', 'rev-parse', 'HEAD']).stdout.strip(), 'uncommitted': len(sh(['git', 'status', '--porcelain']).stdout.splitlines()),
            'bundle': (re.search(r"[0-9a-f]{16}", sw) or [''])[0], 'machine': f'{platform.system()} {platform.release()}, {os.cpu_count()} CPUs', 'python': platform.python_version()}


class Suite:
    def __init__(self, out, name, label='', **more):
        self.path, self.log = out / f'{name}{"-" + label if label else ""}.json', out / 'logs' / f'{name}{"-" + label if label else ""}'
        shutil.rmtree(self.log, ignore_errors=True); self.log.mkdir(parents=True); self.path.unlink(missing_ok=True)
        self.r = {'suite': name, 'label': label, **state(), **more, 'started': time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime()), 'passed': 0, 'failed': 0, 'skipped': 0, 'failures': [], 'parts': []}
        self.t = time.time()
    def add(self, part, passed, failed, skipped, seconds, failures=()):
        with PRINT:
            for k, v in zip(('passed', 'failed', 'skipped'), (passed, failed, skipped)): self.r[k] += v
            self.r['failures'] += list(failures); self.r['parts'].append({'part': part, 'passed': passed, 'failed': failed, 'skipped': skipped, 'seconds': round(seconds)})
            print(f'  {part}: {passed} passed, {failed} failed, {skipped} skipped, {seconds:.0f} s', *(f'\n    FAILED {f}' for f in failures), flush=True)
    def close(self, expected=None):
        r = self.r; r['seconds'] = round(time.time() - self.t)
        if expected is not None and r['passed'] + r['failed'] + r['skipped'] != expected: r['failures'].append(f"{expected} tests listed, {r['passed'] + r['failed'] + r['skipped']} reported"); r['failed'] += 1
        r['ok'] = r['failed'] == 0 and r['passed'] > 0
        self.path.write_text(json.dumps(r, indent=1))
        say(f"{'PASS' if r['ok'] else 'FAIL'} {r['suite']} {r['label']}: {r['passed']} passed, {r['failed']} failed, {r['skipped']} skipped, {r['seconds']} s"); return r['ok']


def build(*projects):
    for p in projects:
        r = sh(['dotnet', 'build', '-v', 'q', '-nologo', f'src/{p}'])
        if r.returncode: say(clean(r.stdout[-3000:])); sys.exit(f'{p} does not build')
    sh(['dotnet', 'build-server', 'shutdown'])


def listed(dll): return [m for m in sh(['dotnet', str(dll), '-list', 'methods']).stdout.split() if m.startswith('Quality.Tests.')]


def run_part(suite, dll, name, methods, seed, extra=(), env=None):
    t = time.time(); xml = suite.log / f'{name}.xml'
    cmd = ['dotnet', str(dll), f':{seed}', '-noColor', *(a for m in methods for a in ('-method', m)), *extra, '-xml', str(xml)]
    with open(suite.log / f'{name}.log', 'w') as f:
        p = subprocess.Popen(cmd, cwd=dll.parent, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors='replace', env={**os.environ, **(env or {})})
        for line in p.stdout: f.write(clean(line))
        p.wait()
    count = {'Pass': 0, 'Fail': 0, 'Skip': 0}; bad = []; times = {}
    try:
        text = clean(xml.read_text(encoding='utf-8')); xml.write_text(text, encoding='utf-8')
        for x in ET.fromstring(text).iter('test'):
            k = x.get('result') if x.get('result') in count else 'Fail'; count[k] += 1; key = f"{x.get('type')}.{x.get('method')}"
            times[key] = times.get(key, 0) + float(x.get('time') or 0)
            if k == 'Fail': bad.append(x.get('name'))
    except (OSError, ET.ParseError) as e: bad.append(f'{name}: no result ({type(e).__name__}, exit {p.returncode})'); count['Fail'] += 1
    if p.returncode and not bad: bad.append(f'{name}: exit {p.returncode}'); count['Fail'] += 1
    suite.add(name, count['Pass'], count['Fail'], count['Skip'], time.time() - t, bad); return times


def tests(a, name, dll, methods, size, workers, heavy=()):
    if not methods: sys.exit('no test has that name')
    order = sorted(methods); random.Random(a.seed).shuffle(order)
    alone = [m for m in order if any(h in m for h in heavy)]; rest = [m for m in order if m not in alone]
    chunks = [[m] for m in alone] + [rest[i:i + size] for i in range(0, len(rest), size)]
    s = Suite(a.out, name, a.label, seed=a.seed, workers=workers, methods=len(methods)); times = {}
    with cf.ThreadPoolExecutor(workers) as pool:
        for f in cf.as_completed([pool.submit(run_part, s, dll, f'part{i + 1:02}', c, a.seed + i) for i, c in enumerate(chunks)]): times.update(f.result())
    missing = [m for m in methods if m not in times]
    if missing: s.r['failures'] += [f'not run: {m}' for m in missing]; s.r['failed'] += len(missing)
    s.r['slowest'] = [[m.split('.')[-1], round(t)] for m, t in sorted(times.items(), key=lambda x: -x[1])[:12]]
    return s.close()


def unit(a, pick=None, name='unit'):
    m = [x for x in listed(UNIT) if pick is None or any(p.lower() in x.lower() for p in pick)]
    return not m or tests(a, name, UNIT, m, 200, a.workers)

def sql(a, pick=None, name='sql'):
    if not os.environ.get('QR_TEST_SQL'): sys.exit('sql: set QR_TEST_SQL to a test server. The suite has not run.')
    m = [x for x in listed(SQL) if pick is None or any(p.lower() in x.lower() for p in pick)]
    return not m or tests(a, name, SQL, m, a.part, a.workers, HEAVY)


def browser(a, only=None):
    s = Suite(a.out, 'static' if only else 'browser', a.label)   # a part is never reported as the whole
    files = sh(['git', 'status', '--porcelain']).stdout
    server = subprocess.Popen([sys.executable, '-I', '-m', 'http.server', str(a.port), '--bind', '127.0.0.1', '--directory', str(ROOT / 'src/Quality.Api/wwwroot')], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        time.sleep(1)
        for name, cmd in BROWSER:
            if only and name not in only: continue
            t = time.time(); r = sh(cmd.format(url=f'http://127.0.0.1:{a.port}').split()); (s.log / f"{name.replace(' ', '-')}.log").write_text(clean(r.stdout + r.stderr))
            s.add(name, int(r.returncode == 0), int(r.returncode != 0), 0, time.time() - t, [] if r.returncode == 0 else [f'{name}: ' + (r.stdout + r.stderr).strip()[-300:]])
    finally: server.terminate()
    if sh(['git', 'status', '--porcelain']).stdout != files: s.r['failures'].append('a check changed files of the repository'); s.r['failed'] += 1
    return s.close()


def walk(a):
    if not (os.environ.get('SQLCMD') and os.environ.get('QR_SQL')): sys.exit('walk: set SQLCMD and QR_SQL (tools/register/e2e/run.sh). The walkthrough has not run.')
    s = Suite(a.out, 'walk', a.label); d = s.log / 'files'; t = time.time()
    with open(s.log / 'run.log', 'w', buffering=1) as f:
        p = subprocess.Popen(['bash', 'tools/register/e2e/run.sh', str(d), *a.names[:1]], cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors='replace')
        for line in p.stdout: f.write(clean(line))
        p.wait()
    log = (s.log / 'run.log').read_text(); steps = re.findall(r'^(PASS|FAIL): (.+)$', log, re.M)
    s.add('recovery and mocked screens', sum(k == 'PASS' for k, _ in steps), sum(k == 'FAIL' for k, _ in steps), 0, 0, [x for k, x in steps if k == 'FAIL'])
    for name, path in (('walkthrough', 'results.json'), ('booking points and rework', 'r59_screens.json'), ('page 52 and migration', 'r77_rehearsal.json'), ('plant profile', 'r83_plant.json'),
                       ('strict profile, S1', 'trace/r90_trace.json'), ('strict profile, S2', 'trace_s2/r90_trace.json')):
        try: c = json.loads((d / path).read_text())
        except (OSError, ValueError): s.add(name, 0, 1, 0, 0, [f'{name}: no result']); continue
        c = c if isinstance(c, list) else c['checks']; bad = [x.get('name', '?') for x in c if not x.get('ok')]
        s.add(name, len(c) - len(bad), len(bad), 0, 0, bad)
    s.add('the whole run', int(p.returncode == 0), int(p.returncode != 0), 0, time.time() - t, [] if p.returncode == 0 else [f'run.sh stopped with {p.returncode}: ' + log.strip()[-300:]])
    return s.close()


def kit(a):
    if not a.names: sys.exit('kit: name the demo.json of a walkthrough (files/catalogue.*/demo.json). The kit has not been built.')
    if len(a.names) > 1: os.environ['PRACTICE_AXE'] = str(Path(a.names[1]).resolve())
    if not os.environ.get('PRACTICE_AXE'): sys.exit('kit: give axe.min.js, or set PRACTICE_AXE. The accessibility checks have not run.')
    s = Suite(a.out, 'kit', a.label); k = a.out / 'kit'; shutil.rmtree(k, ignore_errors=True); (k / 'screens').mkdir(parents=True); shutil.copy(a.names[0], k / 'demo.json')
    def step(name, cmd, cwd=ROOT, **env):
        t = time.time(); r = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, errors='replace', env={**os.environ, **env}); text = clean(r.stdout + r.stderr)
        (s.log / f"{name.replace(' ', '-')}.log").write_text(text); ok = r.returncode == 0
        s.add(name, int(ok), int(not ok), 0, time.time() - t, [] if ok else [f'{name}: ' + text.strip()[-300:]]); return ok
    py = sys.executable; here = 'tools/register/practice'
    made = step('synthetic report and workbooks', ['dotnet', str(UNIT), '-noColor'], R100_REVIEW='1', R87_REPORT_DIR=str(k), REGISTER_WORKED_SHIFT_DIR=str(k)) \
        and all([step(n, [py, f'{here}/{n}.py', str(k)]) for n in ('workbook', 'master', 'build')])
    if made:
        for name, cmd in KIT: step(name, cmd.format(k=k, h=k / '01-TRY-IN-BROWSER.html').split())
        if step('package', [py, f'{here}/package.py', str(k), str(k)]): step('package check', [py, str(ROOT / here / 'verify.py')], cwd=k)
        step('approval movements', [py, f'{here}/approval_example.py', str(k / 'Approval-movements.xlsx')])
        for f in ('Worked-shift', 'Machine-master-blank', 'Management-review', 'Approval-movements'): step(f'workbook audit {f}', [py, f'{here}/workbook_audit.py', str(k / f'{f}.xlsx')])
        month = a.out / 'month'; shutil.rmtree(month, ignore_errors=True); month.mkdir()
        if step('synthetic month', ['dotnet', str(UNIT), '-noColor', '-class', '*R124Month*'], R124_MONTH_DIR=str(month)): step('month in Excel and PDF', [py, f'{here}/r124_month.py', str(month), str(k)])
    return s.close()


def perf(a):
    if not os.environ.get('QR_TEST_SQL'): sys.exit('perf: set QR_TEST_SQL to a test server. The measurement has not run.')
    s = Suite(a.out, 'perf', a.label, load=os.getloadavg()[0])
    m = [x for x in listed(SQL) if 'R79_M2_a_deep_page_refresh' in x]
    for i in range(a.repeat): run_part(s, SQL, f'run{i + 1}', m, a.seed + i, env={'R79_MEASURE': str(s.log / f'measure{i + 1}.json')})
    s.r['measures'] = [json.loads(p.read_text()) for p in sorted(s.log.glob('measure*.json'))]
    return s.close()


def release(a):
    s = Suite(a.out, 'release', a.label); pkg = Path(a.names[0]).resolve(); t = time.time(); bad = []
    def need(ok, what): s.add(what, int(ok), int(not ok), 0, 0, [] if ok else [what])
    files = [p for p in pkg.rglob('*') if p.is_file()]; sums = pkg / 'SHA256SUMS.txt'
    lines = dict(reversed(l.split('  ', 1)) for l in sums.read_text().splitlines()) if sums.exists() else {}
    names = {'./' + p.relative_to(pkg).as_posix() for p in files if p != sums}
    s.r.update(files=len(files), checksums=len(lines))
    need(names == set(lines), f'the checksum list names every file once ({len(files)} files, {len(lines)} checksums, the list itself is not in it)')
    need(all(hashlib.sha256((pkg / n).read_bytes()).hexdigest() == h for n, h in lines.items() if (pkg / n).exists()), 'every checksum agrees')
    www = pkg / 'api/wwwroot'; import gzip
    need(all(gzip.decompress(p.read_bytes()) == p.with_suffix('').read_bytes() for p in www.rglob('*.gz')) and any(www.rglob('*.gz')), 'every gz copy opens to its own file')
    br = "const fs=require('fs'),z=require('zlib');for(const f of process.argv.slice(1))if(!z.brotliDecompressSync(fs.readFileSync(f)).equals(fs.readFileSync(f.slice(0,-3))))process.exit(1)"
    need(any(www.rglob('*.br')) and sh(['node', '-e', br, *map(str, www.rglob('*.br'))]).returncode == 0, 'every br copy opens to its own file')
    src = ROOT / 'src/Quality.Api/wwwroot'
    need({p.relative_to(www).as_posix() for p in www.rglob('*') if p.is_file() and p.suffix not in ('.gz', '.br')} == {p.relative_to(src).as_posix() for p in src.rglob('*') if p.is_file()}
         and all(p.read_bytes() == (www / p.relative_to(src)).read_bytes() for p in src.rglob('*') if p.is_file()), 'the web files are this commit\'s, none missing and none left over')
    need(all((pkg / 'db' / p.name).exists() and (pkg / 'db' / p.name).read_bytes() == p.read_bytes() for p in (ROOT / 'db').glob('*.sql')) and len(list((pkg / 'db').glob('*'))) == len(list((ROOT / 'db').glob('*.sql'))), 'the database scripts are this commit\'s')
    need(not [p for p in files if p.suffix.lower() in ('.pdb', '.xlsx', '.xls', '.xlsm', '.pptx', '.log', '.bak', '.mdf', '.pfx', '.key', '.env', '.csv')], 'no debug symbols, workbooks, logs, keys or data')
    conf = json.loads(re.sub(r'^\s*//.*$', '', (pkg / 'api/appsettings.json').read_text(encoding='utf-8-sig'), flags=re.M)); reg = conf.get('Register', {})
    need(not reg.get('Enabled') and reg.get('ApprovalLevels') == 2 and not reg.get('SyntheticData') and not reg.get('HistoricalFixture'), 'the register is off, with two approval levels and no synthetic data')
    text = json.dumps(conf); need(not re.search(r'(?i)(password|pwd)=(?!\*|<|CHANGE|\$|;|")[^;"]+', text) and not (conf.get('Jwt', {}).get('Key') or '').strip('<>* ').isalnum(), 'no password or signing key in the settings')
    install = (pkg / 'INSTALL.md').read_text(encoding='utf-8')
    need(all(w in install for w in ('26, 27, 28, 29, then 15', 'Data Protection', 'health/ready')), 'the installation guide gives the script order, the key storage and the readiness check')
    return s.close()


def report(a):
    now = state(); rows, bad = [], []; need = [x for x in (a.require or '').split(',') if x]
    for p in sorted(a.out.glob('*.json')):
        r = json.loads(p.read_text())
        if 'suite' in r: rows.append(r)
    say(f"commit {now['commit'][:12]}  bundle {now['bundle']}  uncommitted files {now['uncommitted']}\n{'suite':22}{'commit':10}{'seed':>6}{'passed':>8}{'failed':>8}{'skipped':>8}{'seconds':>9}")
    for r in rows: say(f"{(r['suite'] + ' ' + r['label']).strip():22}{r['commit'][:8]:10}{str(r.get('seed', '')):>6}{r['passed']:>8}{r['failed']:>8}{r['skipped']:>8}{r['seconds']:>9}{'' if r['ok'] else '   FAILED'}")
    for n in need:
        mine = [r for r in rows if (r['suite'] + ('-' + r['label'] if r['label'] else '')) == n or r['suite'] == n]
        good = [r for r in mine if r['ok'] and r['commit'] == now['commit'] and not r['uncommitted'] and r['bundle'] == now['bundle']]
        if not good: bad.append(f'{n}: ' + ('has not run' if not mine else 'did not pass on this commit with no uncommitted files'))
    if any(not r['ok'] for r in rows): bad.append('a kept result failed')
    for b in bad: say('NOT VERIFIED ' + b)
    say('all required suites passed on this commit' if not bad else ''); return not bad


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('what', choices=['fast', 'focus', 'calc', 'unit', 'sql', 'browser', 'walk', 'kit', 'perf', 'release', 'report']); p.add_argument('names', nargs='*')
    p.add_argument('--out', type=Path, default=Path(tempfile.gettempdir()) / 'register-verify'); p.add_argument('--label', default=''); p.add_argument('--seed', type=int, default=124)
    p.add_argument('--workers', type=int, default=max(1, min(3, (os.cpu_count() or 2) - 1))); p.add_argument('--part', type=int, default=25); p.add_argument('--repeat', type=int, default=2)
    p.add_argument('--port', type=int, default=5487); p.add_argument('--no-build', action='store_true'); p.add_argument('--require')
    a = p.parse_args(); a.out = a.out.resolve(); a.out.mkdir(parents=True, exist_ok=True)
    if a.what == 'report': sys.exit(0 if report(a) else 1)
    with open(a.out / '.lock', 'w') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)   # one suite at a time for this folder: nothing is measured or timed beside another suite
        if not a.no_build and a.what in ('fast', 'focus', 'calc', 'unit', 'sql', 'perf', 'walk', 'kit'):
            build(*(['Quality.Tests.Unit'] if a.what not in ('sql', 'walk') else []), *(['Quality.Tests.Integration'] if a.what in ('focus', 'sql', 'perf') else []), *(['Quality.Api', 'Quality.Tests.ClockHost'] if a.what == 'walk' else []))
        ok = {'fast': lambda: unit(a) & browser(a, ('wording', 'hindi ids', 'bundle')), 'unit': lambda: unit(a), 'calc': lambda: unit(a, CALC, 'calc'), 'sql': lambda: sql(a), 'browser': lambda: browser(a),
              'focus': lambda: unit(a, a.names, 'focus-unit') & sql(a, a.names, 'focus-sql'), 'walk': lambda: walk(a), 'kit': lambda: kit(a), 'perf': lambda: perf(a), 'release': lambda: release(a)}[a.what]()
    sys.exit(0 if ok else 1)


if __name__ == '__main__': main()
