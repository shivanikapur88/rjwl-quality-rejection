#!/usr/bin/env python3
"""R124 to R127. One runner for the register's checks. Synthetic data and disposable databases only; never point it at the plant.

  verify.py fast                      build, unit tests, tablet bundle, wording and Hindi ids        (development, about 2 minutes)
  verify.py focus NAME [NAME ...]     the unit and SQL tests whose class or method contains a NAME   (while correcting something)
  verify.py calc                      the calculation tests, the independent calculator included
  verify.py unit | sql                one complete suite; sql: --workers 3 --seed 122
  verify.py browser                   the browser checks that need no database (one at a time: they measure waiting)
  verify.py walk [AXE.js]             the connected walkthrough on a real API and disposable databases (needs SQLCMD and QR_SQL, see e2e/run.sh)
  verify.py kit DEMO.json [AXE.js]    builds the practice page from a walkthrough's demo.json and runs every check on it; the kit stays in <out>/kit
  verify.py perf                      the 20,000-booking measurement, alone
  verify.py package FOLDER            builds a release folder from the committed source: the API, the plant's database scripts and the guides
  verify.py release PACKAGE           checks a built release folder: hashes, compressed copies, tablet bundle, scripts, nothing private
  verify.py report --require a,b,c    one table of the kept results; fails when a required suite has not run on this commit

Every suite writes <out>/<suite>[-label].json: commit, uncommitted files, tablet bundle, seed, machine, start, seconds, passed, failed, skipped, and the
failed names. Nothing is retried. A failed or missing part fails the suite. A run that has tested nothing is a failure: a name that matches no
test, a listing that is empty, a part in which every test was skipped and a table with no results all end with an error (R125).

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
CALC = ('R127', 'R126', 'R125', 'R124', 'R123', 'R120Tests', 'R112', 'R111', 'R109', 'R107', 'R106', 'R105', 'R104', 'WorkedShift', 'AnalysisCalc')
BROWSER = [   # name, command; {url} is a loopback copy of wwwroot
    ('wording', 'node tools/register/i18n_check.js'), ('hindi ids', 'node tools/register/hindi_review.js'), ('bundle', 'node tools/register/bundle.js --check'), ('this runner', 'python3 tools/register/verify_test.py'),
    ('stage masters', 'python3 tools/register/stage_masters_check.py'), ('masters', 'python3 tools/register/practice/r104_masters_test.py'),
    ('crosswalk', 'python3 tools/register/practice/mr_crosswalk_check.py'), ('review forms', 'python3 tools/register/practice/review_forms_test.py'),
    ('machine links', 'python3 tools/register/practice/r116_links_test.py'), ('review controls', 'python3 tools/register/practice/review_controls.py'),
    ('screens after a fault', 'node tools/register/e2e/r123_workflow.js'), ('faults and tabs', 'node tools/register/e2e/r124_offline.js'), ('reconciliation outcome', 'node tools/register/e2e/r128_recon.js'),
    ('daily allocation', 'python3 tools/register/practice/r118_daily_test.py'), ('r109', 'node tools/register/practice/r109.cjs'), ('r111 output', 'node tools/register/practice/r111-output.cjs'), ('r114 expiry', 'node tools/register/practice/r114-expiry.cjs'),
    *((n, f'node tools/register/practice/{n}.cjs {{url}}') for n in ('r107', 'r107-resend', 'r109-peer', 'r111-peer', 'r115-allocation', 'r117-allocation', 'r119-history', 'r125-analysis')),
]
KIT = [   # name, command; {k} is the kit folder, {h} its page
    *((n, f'node tools/register/practice/{n}.cjs {{k}}') for n in ('test', 'r102-drafts', 'stages', 'r101', 'r100', 'r96-independent', 'duplicate-draft', 'r93', 'r94', 'r90', 'hold-retry', 'practice-drafts',
        'draft-storage', 'buttons', 'hindi-grids', 'print', 'r110-report', 'r124-offline', 'r124-widths')),
    *((f'duplicate-draft {" ".join(x)}', f'node tools/register/practice/duplicate-draft.cjs {{k}} {" ".join(x)}') for x in (('--saved-owner',), ('--saved-owner', '--reset'), ('--exit',))),
    *((n, f'node tools/register/practice/{n}.cjs {{h}}') for n in ('r96', 'r108', 'r116_screens', 'r118-hold')),
    ('r117 catalogue', 'node tools/register/practice/r117_catalogue.cjs {h} {k}/choices.json'), ('r111 hindi', 'node tools/register/practice/r111-hindi.cjs {k}/report.json'),
    ('private sample', 'python3 tools/register/practice/private_sample_check.py {k}'),
    ('private lists', 'python3 tools/register/practice/private_package_test.py {k}'),
]
PRINT = threading.Lock()


def sh(cmd, **kw): return subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, errors='replace', **kw)
def say(*a):
    with PRINT: print(*a, flush=True)
def clean(text): return re.sub(r'(?i)(password|pwd)\s*=\s*[^;"\'\s]*', r'\1=***', text)


def state():
    sw = (ROOT / 'src/Quality.Api/wwwroot/register/sw.js').read_text(encoding='utf-8')
    return {'commit': sh(['git', 'rev-parse', 'HEAD']).stdout.strip(), 'uncommitted': len(sh(['git', 'status', '--porcelain']).stdout.splitlines()),
            'folder': str(ROOT), 'bundle': (re.search(r"[0-9a-f]{16}", sw) or [''])[0], 'machine': f'{platform.system()} {platform.release()}, {os.cpu_count()} CPUs', 'python': platform.python_version()}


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
        for p in r['parts']:
            if not p['passed'] and not p['failed']: r['failures'].append(f"{p['part']}: nothing ran ({p['skipped']} skipped)"); r['failed'] += 1
        if not r['parts']: r['failures'].append('nothing ran')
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
    if not methods: sys.exit(f'{name}: no test matches. Nothing has run.')
    order = sorted(methods); random.Random(a.seed).shuffle(order)
    alone = [m for m in order if any(h in m for h in heavy)]; rest = [m for m in order if m not in alone]
    chunks = [[m] for m in alone] + [rest[i:i + size] for i in range(0, len(rest), size)]
    s = Suite(a.out, name, a.label, seed=a.seed, workers=workers, methods=len(methods)); times = {}
    with cf.ThreadPoolExecutor(workers) as pool:
        for f in cf.as_completed([pool.submit(run_part, s, dll, f'part{i + 1:02}', c, a.seed + i) for i, c in enumerate(chunks)]): times.update(f.result())
    missing = [m for m in methods if m not in times]
    s.r['listed'] = len(methods)
    if missing: s.r['failures'] += [f'not run: {m}' for m in missing]; s.r['failed'] += len(missing)
    s.r['slowest'] = [[m.split('.')[-1], round(t)] for m, t in sorted(times.items(), key=lambda x: -x[1])[:12]]
    return s.close()


def chosen(dll, pick):
    return [x for x in listed(dll) if pick is None or any(p.lower() in x.lower() for p in pick)]

def unit(a, pick=None, name='unit'):
    return tests(a, name, UNIT, chosen(UNIT, pick), 200, a.workers)

def sql(a, pick=None, name='sql'):
    if not os.environ.get('QR_TEST_SQL'): sys.exit('sql: set QR_TEST_SQL to a test server. The suite has not run.')
    return tests(a, name, SQL, chosen(SQL, pick), a.part, a.workers, HEAVY)

def focus(a):
    if not a.names: sys.exit('focus: give at least one name. Nothing has run.')
    found = {k: [n for n in a.names if any(n.lower() in m.lower() for m in chosen(d, [n]))] for k, d in (('unit', UNIT), ('sql', SQL))}
    lost = [n for n in a.names if n not in found['unit'] and n not in found['sql']]
    if lost: sys.exit('focus: no unit or SQL test matches ' + ', '.join(lost) + '. Nothing has run.')
    ok = True
    for k, run in (('unit', unit), ('sql', sql)):
        if found[k]: ok &= bool(run(a, found[k], 'focus-' + k))
        else: say(f'  {k}: no test of these names (not run)')
    return ok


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
    made = step('synthetic report and workbooks', ['dotnet', str(UNIT), '-noColor', '-class', '*RegisterWorkedShiftTests'], R100_REVIEW='1', R87_REPORT_DIR=str(k), REGISTER_WORKED_SHIFT_DIR=str(k)) \
        and all([step(n, [py, f'{here}/{n}.py', str(k)]) for n in ('workbook', 'master', 'build')])
    if made:
        # each check opens its own browser on the finished page, so three run at a time; the longest start first
        slow = lambda n: not n.startswith(('duplicate-draft', 'r116', 'r124-widths', 'private lists', 'r101'))
        with cf.ThreadPoolExecutor(3) as pool: list(pool.map(lambda x: step(x[0], x[1].format(k=k, h=k / '01-TRY-IN-BROWSER.html').split()), sorted(KIT, key=lambda x: slow(x[0]))))
        if step('package', [py, f'{here}/package.py', str(k), str(k)]): step('package check', [py, str(ROOT / here / 'verify.py')], cwd=k)
        step('approval movements', [py, f'{here}/approval_example.py', str(k / 'Approval-movements.xlsx')])
        for f in ('Worked-shift', 'Machine-master-blank', 'Management-review', 'Approval-movements'): step(f'workbook audit {f}', [py, f'{here}/workbook_audit.py', str(k / f'{f}.xlsx')])
        month = a.out / 'month'; shutil.rmtree(month, ignore_errors=True); month.mkdir()
        if step('synthetic month', ['dotnet', str(UNIT), '-noColor', '-class', '*R124Month*'], R124_MONTH_DIR=str(month)): step('month in Excel and PDF', [py, f'{here}/r124_month.py', str(month), str(k)])
        examples = a.out / 'examples'; shutil.rmtree(examples, ignore_errors=True); examples.mkdir()   # R127: one month through every output, worked out a second time
        if step('daily, monthly and DPR examples', ['dotnet', str(UNIT), '-noColor', '-class', '*R127Examples*'], R127_EXAMPLES_DIR=str(examples)):
            step('every output against a second calculation', [py, f'{here}/r127_reconcile.py', str(examples), str(k), str(examples / 'result.json')])
            step('a long table in the short print', ['node', f'{here}/r127-long.cjs', str(examples / 'monthly.json')])
            step('Morning, Period, Management and dashboard cards', ['node', f'{here}/r128-reports.cjs', str(examples / 'monthly.json')])
        dpr = a.out / 'dpr'; shutil.rmtree(dpr, ignore_errors=True); dpr.mkdir()   # R128: both DPR layouts written, calculated again by LibreOffice, compared cell by cell and read back
        if step('DPR in both layouts', ['dotnet', str(UNIT), '-noColor', '-class', '*R128DprLayoutTests'], R128_DPR_DIR=str(dpr)) and step('DPR calculated again, cell by cell', [py, f'{here}/r128_dpr_roundtrip.py', str(dpr)]):
            for d in (dpr, dpr / 'recalculated'): step(f'layout before a dashboard, {d.name}', ['node', 'tools/register/e2e/dpr_layout.js', '--check', str(d)])
            step('DPR read back after the calculation', ['dotnet', str(UNIT), '-noColor', '-class', '*R128DprLayoutTests'], R128_DPR_READ=str(dpr / 'recalculated'))
    return s.close()


def perf(a):
    if not os.environ.get('QR_TEST_SQL'): sys.exit('perf: set QR_TEST_SQL to a test server. The measurement has not run.')
    s = Suite(a.out, 'perf', a.label, load=os.getloadavg()[0])
    m = [x for x in listed(SQL) if 'R79_M2_a_deep_page_refresh' in x]
    if len(m) != 1: sys.exit(f'perf: {len(m)} tests match the measurement, 1 expected. Nothing has run.')
    for i in range(a.repeat): run_part(s, SQL, f'run{i + 1}', m, a.seed + i, env={'R79_MEASURE': str(s.log / f'measure{i + 1}.json')})
    s.r['measures'] = [json.loads(p.read_text()) for p in sorted(s.log.glob('measure*.json'))]
    if len(s.r['measures']) != a.repeat: s.add('measurements kept', 0, 1, 0, 0, [f"{len(s.r['measures'])} of {a.repeat} measurements were written"])
    return s.close()


DEV = re.compile(r'DEV_ONLY', re.I)
def plant_scripts():
    """R125 (M5): what the plant gets. The development-only scripts stay in the repository; the runbook says never to run them at the plant."""
    return sorted(p for p in (ROOT / 'db').glob('*.sql') if not DEV.search(p.name))

def ordered(install):
    """The script numbers of the guide's 'Database sequence', ranges written out."""
    part = re.search(r'## Database sequence\n(.*?)\n## ', install, re.S); names = set()
    text = re.sub(r'\bR\d+|\bB\d+|sections? \d+( and \d+)?', '', part.group(1) if part else '')
    for x, y in re.findall(r'\b(\d{2}[a-c]?)(?:[–-](\d{2}))?\b', text): names |= {f'{n:02}' for n in range(int(x[:2]), int(y) + 1)} if y else {x}
    return sorted(names)

GUIDES = ('BUILD_AND_DEPLOY.md', 'DATABASE_RUNBOOK.md', 'RECOVERY.md', 'USER_GUIDE.md')
ROUND = ('INSTALL.md', 'R127_REVIEW.md', 'R127_TRACEABILITY.md', 'R127_CALCULATIONS.md', 'R126_REVIEW.md', 'R126_TRACEABILITY.md', 'R126_CALCULATIONS.md', 'R125_REVIEW.md', 'R125_TRACEABILITY.md', 'R125_CALCULATIONS.md', 'R124_REVIEW.md', 'R124_CALCULATIONS.md', 'TABLET_RECOVERY.md')
def package(a):
    """R125 (M5): the release folder is built here, from the committed source only, so the build and its check share one list of scripts."""
    if len(a.names) != 1: sys.exit('package: give the folder to create')
    out = Path(a.names[0]).resolve()
    if out.exists(): sys.exit(f'package: {out} exists. Give a new folder.')
    if sh(['git', 'status', '--porcelain']).stdout.strip(): sys.exit('package: the working copy has uncommitted files. A release is built from a commit.')
    with tempfile.TemporaryDirectory(dir=out.parent) as tmp:
        src = Path(tmp) / 'src'; src.mkdir(); tar = Path(tmp) / 'src.tar'
        subprocess.run(['git', 'archive', '-o', str(tar), 'HEAD'], cwd=ROOT, check=True); shutil.unpack_archive(str(tar), str(src), 'tar', filter='data')
        r = subprocess.run(['dotnet', 'publish', 'src/Quality.Api', '-c', 'Release', '-o', str(out / 'api'), '-nologo', '-v', 'q'], cwd=src, capture_output=True, text=True)
        if r.returncode: say(clean(r.stdout[-3000:])); sys.exit('package: the API does not publish')
        sh(['dotnet', 'build-server', 'shutdown'])
        (out / 'db').mkdir(); (out / 'docs/register').mkdir(parents=True)
        for p in plant_scripts(): shutil.copy2(src / 'db' / p.name, out / 'db')
        for n in GUIDES: shutil.copy2(src / 'docs' / n, out / 'docs')
        for n in ROUND: shutil.copy2(src / 'docs/register' / n, out / 'docs/register')
        shutil.copy2(src / 'docs/register/INSTALL.md', out / 'INSTALL.md')
    files = sorted(p for p in out.rglob('*') if p.is_file())
    (out / 'SHA256SUMS.txt').write_text(''.join(f'{hashlib.sha256(p.read_bytes()).hexdigest()}  ./{p.relative_to(out).as_posix()}\n' for p in files))
    say(f'{out}: {len(files)} files, {len(plant_scripts())} database scripts, SHA256SUMS.txt'); return True


def release(a):
    if len(a.names) != 1 or not (Path(a.names[0]) / 'SHA256SUMS.txt').is_file(): sys.exit('release: give the package folder (with its SHA256SUMS.txt)')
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
    want = {p.name: p.read_bytes() for p in plant_scripts()}; have = {p.name: p.read_bytes() for p in (pkg / 'db').glob('*')}
    need(want == have, 'the database scripts are this commit\'s, none missing and none left over' + ('' if want == have else ': ' + ', '.join(sorted(n for n in want.keys() | have.keys() if want.get(n) != have.get(n)))))
    need(not [n for n in have if DEV.search(n)], 'no development-only database script')
    need(not [p for p in files if p.suffix.lower() in ('.pdb', '.xlsx', '.xls', '.xlsm', '.pptx', '.log', '.bak', '.mdf', '.pfx', '.key', '.env', '.csv')], 'no debug symbols, workbooks, logs, keys or data')
    conf = json.loads(re.sub(r'^\s*//.*$', '', (pkg / 'api/appsettings.json').read_text(encoding='utf-8-sig'), flags=re.M)); reg = conf.get('Register', {})
    need(not reg.get('Enabled') and reg.get('ApprovalLevels') == 2 and not reg.get('SyntheticData') and not reg.get('HistoricalFixture'), 'the register is off, with two approval levels and no synthetic data')
    text = json.dumps(conf); need(not re.search(r'(?i)(password|pwd)=(?!\*|<|CHANGE|\$|;|")[^;"]+', text) and not (conf.get('Jwt', {}).get('Key') or '').strip('<>* ').isalnum(), 'no password or signing key in the settings')
    install = (pkg / 'INSTALL.md').read_text(encoding='utf-8')
    need(all(w in install for w in ('26, 27, 28, 29, then 15', 'Data Protection', 'health/ready')), 'the installation guide gives the script order, the key storage and the readiness check')
    need(not (gone := [n for n in ordered(install) if not any(h.startswith(n) for h in have)]), 'every script the guide tells the installer to run is in the package' + (': missing ' + ', '.join(gone) if gone else ''))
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
        if good and any(r['skipped'] for r in good): bad.append(f"{n}: {sum(r['skipped'] for r in good)} skipped")
        if not good: bad.append(f'{n}: ' + ('has not run' if not mine else 'did not pass on this commit with no uncommitted files'))
    if any(not r['ok'] for r in rows): bad.append('a kept result failed')
    if not rows: bad.append('no suite has a result in this folder')
    # R125: two runs of one suite count as independent only from different folders and with different seeds
    for suite in sorted({r['suite'] for r in rows}):
        same = [r for r in rows if r['suite'] == suite]
        if len(same) > 1 and suite == 'sql' and (len({r.get('seed') for r in same}) < len(same) or len({r.get('folder') for r in same}) < len(same)):
            bad.append(f'{suite}: the repeated runs share a seed or a folder')
    stale = [r for r in rows if r['commit'] != now['commit']]
    if stale and not need: bad.append('kept results are of another commit: ' + ', '.join(sorted({r['suite'] for r in stale})))
    for b in bad: say('NOT VERIFIED ' + b)
    if not bad: say('all required suites passed on this commit' if need else f'{len(rows)} kept results passed on this commit (no list of required suites was given)')
    return not bad


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('what', choices=['fast', 'focus', 'calc', 'unit', 'sql', 'browser', 'walk', 'kit', 'perf', 'package', 'release', 'report']); p.add_argument('names', nargs='*')
    p.add_argument('--out', type=Path, default=Path(tempfile.gettempdir()) / 'register-verify'); p.add_argument('--label', default=''); p.add_argument('--seed', type=int, default=125)
    p.add_argument('--workers', type=int, default=max(1, min(3, (os.cpu_count() or 2) - 1))); p.add_argument('--part', type=int, default=25); p.add_argument('--repeat', type=int, default=2)
    p.add_argument('--port', type=int, default=5487); p.add_argument('--no-build', action='store_true'); p.add_argument('--require')
    a = p.parse_args(); a.out = a.out.resolve(); a.out.mkdir(parents=True, exist_ok=True)
    if a.what == 'report': sys.exit(0 if report(a) else 1)
    with open(a.out / '.lock', 'w') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)   # one suite at a time for this folder: nothing is measured or timed beside another suite
        if not a.no_build and a.what in ('fast', 'focus', 'calc', 'unit', 'sql', 'perf', 'walk', 'kit'):
            build(*(['Quality.Tests.Unit'] if a.what not in ('sql', 'walk') else []), *(['Quality.Tests.Integration'] if a.what in ('focus', 'sql', 'perf') else []), *(['Quality.Api', 'Quality.Tests.ClockHost'] if a.what == 'walk' else []))
        ok = {'fast': lambda: unit(a) & browser(a, ('wording', 'hindi ids', 'bundle')), 'unit': lambda: unit(a), 'calc': lambda: unit(a, CALC, 'calc'), 'sql': lambda: sql(a), 'browser': lambda: browser(a),
              'focus': lambda: focus(a), 'walk': lambda: walk(a), 'kit': lambda: kit(a), 'perf': lambda: perf(a), 'package': lambda: package(a), 'release': lambda: release(a)}[a.what]()
    sys.exit(0 if ok else 1)


if __name__ == '__main__': main()
