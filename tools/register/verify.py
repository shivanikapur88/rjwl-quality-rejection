#!/usr/bin/env python3
"""R124 to R129. One runner for the register's checks. Synthetic data and disposable databases only; never point it at the plant.

  verify.py fast                      build, unit tests, tablet bundle, wording and Hindi ids        (development, about 2 minutes)
  verify.py focus NAME [NAME ...]     the unit and SQL tests whose class or method contains a NAME   (while correcting something)
  verify.py calc                      the calculation tests, the independent calculator included
  verify.py unit | sql                one complete suite; sql: --workers 3 --seed 122
  verify.py browser                   the browser checks that need no database (one at a time: they measure waiting)
  verify.py walk [AXE.js]             the connected walkthrough on a real API and disposable databases (needs SQLCMD and QR_SQL, see e2e/run.sh)
  verify.py connected                 only the walkthrough's last group: the confirmed profile, casting cell first (needs SQLCMD and QR_SQL)
  verify.py rehearsal NEW R139 R138   installs, upgrades, interrupts and rolls back the three unpacked releases (tools/register/e2e/install_rehearsal.sh)
  verify.py kit DEMO.json [AXE.js]    builds the practice page from a walkthrough's demo.json and runs every check on it; the kit stays in <out>/kit
  verify.py perf                      the 20,000-booking measurement, alone
  verify.py package FOLDER            builds a release folder from the committed source: the API, the plant's database scripts and the guides
  verify.py release PACKAGE           checks a built release folder: hashes, compressed copies, tablet bundle, scripts, nothing private
  verify.py report --require a,b,c    one table of the kept results; fails when a required suite has not run on this commit
  verify.py setup SUITE               looks at what a suite needs (history, browser, LibreOffice, server) and runs nothing

Every suite writes <out>/<suite>[-label].json: commit, uncommitted files, tablet bundle, seed, machine, start, seconds, passed, failed, skipped, and the
failed names. Nothing is retried. A failed or missing part fails the suite. A run that has tested nothing is a failure: a name that matches no
test, a listing that is empty, a part in which every test was skipped and a table with no results all end with an error (R125).

R128. Exit 1: a check failed. Exit 3: SETUP, the environment lacks something and nothing was tested; that is never a pass and never a
failure of the register. A source archive (no .git) runs the checks that need no history and says so. The result file is written after every
part, so an interrupted suite keeps what it had, marked "not finished". unit, sql, calc, browser and kit take --resume: the parts that
passed on the same commit, seed and folder are kept and the others run. The result then says how many runs it came from, and "report"
accepts it for a required suite only with --allow-resumed.

SQL: QR_TEST_SQL names a test server. The suite is cut into parts of about 25 tests. Each part is a process of its own with its own
three databases and API login (random names), so parts share no machine, calendar or booking. Tests known to be heavy are parts of their
own. Browser checks and measurements never run beside anything else: the runner holds one lock per output folder.
"""
import argparse, concurrent.futures as cf, contextlib, fcntl, hashlib, json, os, platform, random, re, shutil, socket, subprocess, sys, tempfile, threading, time
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
UNIT, SQL = (ROOT / f'src/Quality.Tests.{n}/bin/Debug/net10.0/Quality.Tests.{n}.dll' for n in ('Unit', 'Integration'))
HEAVY = ('R79_M2_', 'R63_M7_', 'R67_M2_', 'R123_review_helpers', 'R123_listing_runs', 'R124_no_step', 'R77_', 'R78_M3', 'R76_H2')
CALC = ('R127', 'R126', 'R125', 'R124', 'R123', 'R120Tests', 'R112', 'R111', 'R109', 'R107', 'R106', 'R105', 'R104', 'WorkedShift', 'AnalysisCalc')
BROWSER = [   # name, command; {url} is a loopback copy of wwwroot
    ('assisted receipt','node tools/register/e2e/r132-receipt.cjs'),
    ('production adapter','python3 tools/register/andon_check.py'),
    ('connected diagnostics','python3 tools/register/assisted_result_test.py'),
    ('wording', 'node tools/register/i18n_check.js'), ('hindi ids', 'node tools/register/hindi_review.js'), ('bundle', 'node tools/register/bundle.js --check'), ('this runner', 'python3 tools/register/verify_test.py'),
    ('stage masters', 'python3 tools/register/stage_masters_check.py'), ('masters', 'python3 tools/register/practice/r104_masters_test.py'),
    ('crosswalk', 'python3 tools/register/practice/mr_crosswalk_check.py'), ('review forms', 'python3 tools/register/practice/review_forms_test.py'),
    ('machine links', 'python3 tools/register/practice/r116_links_test.py'), ('review controls', 'python3 tools/register/practice/review_controls.py'),
    ('screens after a fault', 'node tools/register/e2e/r123_workflow.js'), ('faults and tabs', 'node tools/register/e2e/r124_offline.js'), ('reconciliation outcome', 'node tools/register/e2e/r128_recon.js'), ('dashboard stock and casting loss', 'node tools/analysis/e2e/period_display.js'), ('r128 tablet', 'node tools/register/e2e/r128_tablet.js'),
    ('daily allocation', 'python3 tools/register/practice/r118_daily_test.py'), ('r109', 'node tools/register/practice/r109.cjs'), ('r111 output', 'node tools/register/practice/r111-output.cjs'), ('r114 expiry', 'node tools/register/practice/r114-expiry.cjs'),
    *((n, f'node tools/register/practice/{n}.cjs {{url}}') for n in ('r107', 'r107-resend', 'r109-peer', 'r111-peer', 'r115-allocation', 'r117-allocation', 'r119-history', 'r125-analysis')),
]
KIT = [
    ('counter continuity and replay','python3 tools/register/r135_check.py'),
    ('production bridge', 'python3 tools/register/bridge_check.py'),   # name, command; {k} is the kit folder, {h} its page
    *((n, f'node tools/register/practice/{n}.cjs {{k}}') for n in ('r131','r131-conflict','test', 'r102-drafts', 'stages', 'r101', 'r100', 'r96-independent', 'duplicate-draft', 'r93', 'r94', 'r90', 'hold-retry', 'practice-drafts',
        'draft-storage', 'buttons', 'hindi-grids', 'print', 'r110-report', 'r124-offline', 'r124-widths', 'r128-practice')),
    *((f'duplicate-draft {" ".join(x)}', f'node tools/register/practice/duplicate-draft.cjs {{k}} {" ".join(x)}') for x in (('--saved-owner',), ('--saved-owner', '--reset'), ('--exit',))),
    *((n, f'node tools/register/practice/{n}.cjs {{h}}') for n in ('r96', 'r108', 'r116_screens', 'r118-hold')),
    ('r117 catalogue', 'node tools/register/practice/r117_catalogue.cjs {h} {k}/choices.json'), ('r111 hindi', 'node tools/register/practice/r111-hindi.cjs {k}/report.json'),
    ('private sample', 'python3 tools/register/practice/private_sample_check.py {k}'),
    ('private lists', 'python3 tools/register/practice/private_package_test.py {k}'),
]
PRINT = threading.RLock()
SETUP = 3   # the environment, not the register
MEASURE = 'A measurement, not a check'   # the reason a skipped measurement gives (Measuring.cs): the only skip a required suite may have


def sh(cmd, **kw): return subprocess.run(cmd, cwd=ROOT, capture_output=True, text=True, errors='replace', **kw)
def say(*a, **k):
    with PRINT: print(*a, flush=True, **k)
def clean(text): return re.sub(r'(?i)(password|pwd)\s*=\s*[^;"\'\s]*', r'\1=***', text)


def checkout():
    """A Git checkout of its own. A source archive has no history, even when it was unpacked inside somebody else's repository."""
    top = sh(['git', 'rev-parse', '--show-toplevel']); return top.returncode == 0 and Path(top.stdout.strip()).resolve() == ROOT


def changes():
    """What differs from the commit; in an archive, every source file with its content. Two equal answers: nothing was changed in between."""
    if checkout(): return sh(['git', 'status', '--porcelain']).stdout
    built = {'bin', 'obj', '__pycache__', 'node_modules', '.vs'}; h = hashlib.sha256()
    for p in sorted(p for d in ('src', 'tools', 'db', 'docs') for p in (ROOT / d).rglob('*') if p.is_file() and not built & set(p.relative_to(ROOT).parts)):
        h.update(p.relative_to(ROOT).as_posix().encode() + b'\0' + hashlib.sha256(p.read_bytes()).digest())
    return 'archive ' + h.hexdigest()


def state():
    sw = (ROOT / 'src/Quality.Api/wwwroot/register/sw.js').read_text(encoding='utf-8'); git = checkout(); diff = changes()
    return {'commit': sh(['git', 'rev-parse', 'HEAD']).stdout.strip() if git else diff, 'source': 'checkout' if git else 'archive', 'uncommitted': len(diff.splitlines()) if git else 0,
            'folder': str(ROOT), 'bundle': (re.search(r"[0-9a-f]{16}", sw) or [''])[0], 'machine': f'{platform.system()} {platform.release()}, {os.cpu_count()} CPUs', 'python': platform.python_version()}


# ---- R128 (W11): what a suite needs, looked at before it starts
def revisions():
    """The earlier builds the walkthrough runs against, as its scripts name them."""
    names = set()
    for p in (ROOT / 'tools/register/e2e').glob('*.js'): names |= {m for m in re.findall(r"""['"`]([0-9a-f]{7})(?=['"`:])""", p.read_text(encoding='utf-8')) if re.search('[a-f]', m) and re.search('[0-9]', m)}
    return sorted(names)

def history():
    if not checkout(): return ['this folder is a source archive, not a Git checkout: the checks against earlier tablet builds need the history. Use a clone']
    lost = [c for c in revisions() if sh(['git', 'cat-file', '-e', c + '^{commit}']).returncode]
    return [f"{len(lost)} of {len(revisions())} earlier builds are not in the Git history ({', '.join(lost)}). Run: git fetch --unshallow"] if lost else []

def taken(port):
    """run.sh uses a fixed port. An API that somebody else runs there would answer in place of ours."""
    with socket.socket() as x:
        x.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
        try: x.bind(('127.0.0.1', port)); return []
        except OSError: return [f'port {port} is in use: another walkthrough or API is running on this machine']

def program(*names): return [f'{n} is not on PATH' for n in names if not shutil.which(n)]

def chromium():
    if program('node'): return program('node')
    r = sh(['node', '-e', "const {chromium}=require('playwright');chromium.launch({executablePath:process.env.CHROMIUM_PATH||undefined}).then(b=>b.close()).catch(e=>{console.error(String(e.message).split('\\n')[0]);process.exit(1)})"])
    return [] if r.returncode == 0 else ['the browser does not start: set NODE_PATH to a folder with playwright and CHROMIUM_PATH to a Chromium. ' + clean(r.stderr.strip().splitlines()[-1] if 'Cannot find module' not in r.stderr and r.stderr.strip() else "playwright was not found")[:200]]

def modules(*names):
    lost = [n for n in names if sh([sys.executable, '-c', f'import {n}']).returncode]; return [f"Python packages missing: {', '.join(lost)}"] if lost else []

def axe(path):
    return [] if path and Path(path).is_file() else ['axe.min.js was not found: give its path or set PRACTICE_AXE']

def needs(what, names=()):
    """Every missing thing at once, in plain words. Empty: the suite can start."""
    found = program('dotnet') if what not in ('browser', 'setup') else []
    if what in ('browser', 'walk', 'connected', 'kit'): found += chromium()
    if what in ('browser', 'kit', 'walk'): found += modules('openpyxl')
    if what in ('walk', 'connected', 'rehearsal'): found += program('bash', 'curl') + [f'{k} is not set (tools/register/e2e/run.sh)' for k in ('SQLCMD', 'QR_SQL') if not os.environ.get(k)]
    if what == 'walk': found += history() + taken(5091)
    if what in ('sql', 'perf') and not os.environ.get('QR_TEST_SQL'): found += ['QR_TEST_SQL does not name a test server']
    if what == 'kit': found += modules('fitz', 'reportlab') + axe(names[1] if len(names) > 1 else os.environ.get('PRACTICE_AXE')) + ([] if shutil.which('soffice') or shutil.which('libreoffice') else ['LibreOffice (soffice) is not on PATH'])
    if what == 'package' and not checkout(): found += ['a release is built from a commit, and this folder is a source archive']
    return found


class Suite:
    SAME = ('commit', 'uncommitted', 'bundle', 'folder', 'seed', 'part_size', 'methods', 'rcsi')
    def __init__(self, out, name, label='', resume=False, **more):
        self.path, self.log = out / f'{name}{"-" + label if label else ""}.json', out / 'logs' / f'{name}{"-" + label if label else ""}'
        now = {'suite': name, 'label': label, **state(), **more}; self.kept = set(); self.total = None; self.before = 0
        self.r = {**now, 'started': stamp(), 'finished': False, 'ok': False, 'runs': 1, 'passed': 0, 'failed': 0, 'skipped': 0, 'failures': [], 'skips': {}, 'parts': []}
        if resume: self.resume(now)
        else: shutil.rmtree(self.log, ignore_errors=True)
        self.log.mkdir(parents=True, exist_ok=True); self.t = time.time(); self.save()
    def resume(self, now):
        """The parts that passed completely, of an earlier run of exactly this. Anything else is a new run, and says so by stopping."""
        try: old = json.loads(self.path.read_text())
        except (OSError, ValueError): sys.exit(f"--resume: {self.path.name} has no earlier run to go on with. Nothing has run.")
        differs = [k for k in self.SAME if old.get(k) != now.get(k)]
        if differs or now['uncommitted']: sys.exit(f"--resume: the earlier run differs in {', '.join(differs) or 'uncommitted files, so its source is not known'}. Nothing has run.")
        if old.get('finished') and old.get('ok'): sys.exit(f"--resume: {self.path.name} is finished and passed. Nothing has run.")
        keep = [p for p in old['parts'] if p['passed'] and not p['failed'] and not p.get('missing')]; self.kept = {p['part'] for p in keep}; self.before = old.get('seconds', 0)
        self.r.update(started=old['started'], runs=old.get('runs', 1) + 1, resumed=[*old.get('resumed', []), {'at': stamp(), 'kept': len(keep), 'run_again': sorted(p['part'] for p in old['parts'] if p['part'] not in self.kept)}],
                      parts=keep, passed=sum(p['passed'] for p in keep), skipped=sum(p['skipped'] for p in keep), skips={k: v for k, v in old.get('skips', {}).items() if any(k in p.get('skips', []) for p in keep)})
        say(f"  resumed: {len(keep)} parts kept from an earlier run, the others run now")
    def forget(self, names):
        """Kept parts whose files are made again: they run again too."""
        for p in [p for p in self.r['parts'] if p['part'] in names and p['part'] in self.kept]:
            self.r['parts'].remove(p); self.kept.discard(p['part'])
            for k in ('passed', 'failed', 'skipped'): self.r[k] -= p[k]
    def save(self):
        """After every part, whole or not at all, so an interrupted session keeps its results."""
        with PRINT:
            self.r['seconds'] = round(self.before + time.time() - self.t); tmp = self.path.with_suffix('.tmp'); tmp.write_text(json.dumps(self.r, indent=1)); tmp.replace(self.path)
    def add(self, part, passed, failed, skipped, seconds, failures=(), skips=None):
        with PRINT:
            for k, v in zip(('passed', 'failed', 'skipped'), (passed, failed, skipped)): self.r[k] += v
            self.r['failures'] += list(failures); self.r['skips'].update(skips or {})
            self.r['parts'].append({'part': part, 'passed': passed, 'failed': failed, 'skipped': skipped, 'seconds': round(seconds), **({'skips': sorted(skips)} if skips else {})})
            print(f'  {part}: {passed} passed, {failed} failed, {skipped} skipped, {seconds:.0f} s{self.left()}', *(f'\n    FAILED {f}' for f in failures), flush=True); self.save()
    def left(self):
        """The time still needed, from the parts that ended in this run."""
        done = len(self.r['parts']); here = done - len(self.kept)
        return f' ({done} of {self.total}, about {max(1, round((time.time() - self.t) / here * (self.total - done) / 60))} min left)' if self.total and here > 0 and done < self.total else ''
    def close(self, expected=None):
        r = self.r; r['seconds'] = round(self.before + time.time() - self.t)
        if expected is not None and r['passed'] + r['failed'] + r['skipped'] != expected: r['failures'].append(f"{expected} tests listed, {r['passed'] + r['failed'] + r['skipped']} reported"); r['failed'] += 1
        for p in r['parts']:
            if not p['passed'] and not p['failed']: r['failures'].append(f"{p['part']}: nothing ran ({p['skipped']} skipped)"); r['failed'] += 1
        if not r['parts']: r['failures'].append('nothing ran')
        r['ok'] = r['failed'] == 0 and r['passed'] > 0; r['finished'] = True; self.save()
        for k, v in r['skips'].items(): say(f'  SKIPPED {k}: {v}')
        say(f"{'PASS' if r['ok'] else 'FAIL'} {r['suite']} {r['label']}: {r['passed']} passed, {r['failed']} failed, {r['skipped']} skipped, {r['seconds']} s" + (f" (in {r['runs']} runs, not one uninterrupted run)" if r['runs'] > 1 else '')); return r['ok']


def stamp(): return time.strftime('%Y-%m-%dT%H:%M:%SZ', time.gmtime())

def not_set_up(a, name, found):
    """Written down like a result, so a table shows that the suite did not run and why."""
    for f in found: say(f'SETUP {name}: {f}')
    say(f'SETUP {name}: nothing has been tested'); path = a.out / f'{name}{"-" + a.label if a.label else ""}.json'
    # a result that is there stays: a later attempt in a poorer environment does not take it away
    if not path.exists(): path.write_text(json.dumps({'suite': name, 'label': a.label, **state(), 'started': stamp(), 'finished': False, 'ok': False, 'setup': found, 'runs': 1, 'passed': 0, 'failed': 0, 'skipped': 0, 'seconds': 0, 'failures': [], 'parts': []}, indent=1))
    return SETUP


def build(*projects):
    for p in projects:
        r = sh(['dotnet', 'build', '-v', 'q', '-nologo', f'src/{p}'])
        if r.returncode: say(clean(r.stdout[-3000:])); sys.exit(f'{p} does not build')
    sh(['dotnet', 'build-server', 'shutdown'])


def stale(*folders):
    """R129: our program files in a build folder that are older than their own source files, or are not there. A result of such a build says nothing about this commit."""
    found = []
    for folder in folders:
        files = sorted(folder.glob('Quality.*.dll')); found += [] if files else [f'{folder.relative_to(ROOT).as_posix()}: nothing built']
        for dll in files:
            own = [f.stat().st_mtime for f in (ROOT / 'src' / dll.stem).rglob('*') if f.suffix in ('.cs', '.csproj') and not {'bin', 'obj'} & set(f.relative_to(ROOT / 'src' / dll.stem).parts)]
            if own and max(own) > dll.stat().st_mtime: found.append(f'{dll.relative_to(ROOT).as_posix()}: older than its source')
    return found


def listed(dll): return [m for m in sh(['dotnet', str(dll), '-list', 'methods']).stdout.split() if m.startswith('Quality.Tests.')]


def run_part(suite, dll, name, methods, seed, extra=(), env=None):
    t = time.time(); xml = suite.log / f'{name}.xml'
    cmd = ['dotnet', str(dll), f':{seed}', '-noColor', *(a for m in methods for a in ('-method', m)), *extra, '-xml', str(xml)]
    with open(suite.log / f'{name}.log', 'w') as f:
        p = subprocess.Popen(cmd, cwd=dll.parent, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors='replace', env={**os.environ, **(env or {})})
        for line in p.stdout: f.write(clean(line))
        p.wait()
    count = {'Pass': 0, 'Fail': 0, 'Skip': 0}; bad = []; times = {}; skips = {}
    try:
        text = clean(xml.read_text(encoding='utf-8')); xml.write_text(text, encoding='utf-8')
        for x in ET.fromstring(text).iter('test'):
            k = x.get('result') if x.get('result') in count else 'Fail'; count[k] += 1; key = f"{x.get('type')}.{x.get('method')}"
            times[key] = times.get(key, 0) + float(x.get('time') or 0)
            if k == 'Fail': bad.append(x.get('name'))
            if k == 'Skip': skips[x.get('name')] = (x.findtext('reason') or 'no reason given').strip()
    except (OSError, ET.ParseError) as e: bad.append(f'{name}: no result ({type(e).__name__}, exit {p.returncode})'); count['Fail'] += 1
    if p.returncode and not bad: bad.append(f'{name}: exit {p.returncode}'); count['Fail'] += 1
    suite.add(name, count['Pass'], count['Fail'], count['Skip'], time.time() - t, bad, skips); return times


def tests(a, name, dll, methods, size, workers, heavy=()):
    if not methods: sys.exit(f'{name}: no test matches. Nothing has run.')
    order = sorted(methods); random.Random(a.seed).shuffle(order)
    alone = [m for m in order if any(h in m for h in heavy)]; rest = [m for m in order if m not in alone]
    chunks = [[m] for m in alone] + [rest[i:i + size] for i in range(0, len(rest), size)]
    s = Suite(a.out, name, a.label, resume=a.resume, seed=a.seed, workers=workers, methods=len(methods), part_size=size, rcsi=os.environ.get('QR_TEST_RCSI', 'ON') if dll == SQL else None); times = {}; missing = []
    parts = {f'part{i + 1:02}': (c, a.seed + i) for i, c in enumerate(chunks)}; s.total = len(parts)
    def one(name):
        got = run_part(s, dll, name, *parts[name]); lost = [m for m in parts[name][0] if m not in got]
        if lost:   # kept with the part, so that it runs again when the suite is resumed
            with PRINT: missing.extend(lost); next(p for p in s.r['parts'] if p['part'] == name)['missing'] = lost; s.save()
        return got
    with cf.ThreadPoolExecutor(workers) as pool:
        for f in cf.as_completed([pool.submit(one, n) for n in parts if n not in s.kept]): times.update(f.result())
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
    s = Suite(a.out, 'static' if only else 'browser', a.label, resume=a.resume and not only); port = a.port or free_port(); s.total = len(only or BROWSER)   # a part is never reported as the whole
    files = changes()
    server = subprocess.Popen([sys.executable, '-I', '-m', 'http.server', str(port), '--bind', '127.0.0.1', '--directory', str(ROOT / 'src/Quality.Api/wwwroot')], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:
        for _ in range(100):
            with contextlib.suppress(OSError), socket.create_connection(('127.0.0.1', port), 1): break
            time.sleep(0.1)
        if server.poll() is not None: say(f'SETUP browser: port {port} is taken'); sys.exit(SETUP)
        for name, cmd in BROWSER:
            if only and name not in only or name in s.kept: continue
            t = time.time(); r = sh([x.format(url=f'http://127.0.0.1:{port}') for x in cmd.split()]); (s.log / f"{name.replace(' ', '-')}.log").write_text(clean(r.stdout + r.stderr))
            s.add(name, int(r.returncode == 0), int(r.returncode != 0), 0, time.time() - t, [] if r.returncode == 0 else [f'{name}: ' + (r.stdout + r.stderr).strip()[-300:]])
    finally: server.terminate()
    if changes() != files: s.r['failures'].append('a check changed files of the repository'); s.r['failed'] += 1
    return s.close()

def free_port():
    with socket.socket() as x: x.bind(('127.0.0.1', 0)); return x.getsockname()[1]


def script(s, cmd, filename='run.log'):
    """One of the connected shell scripts, its output kept line by line. Exit 3 is its own word for a setup failure."""
    with open(s.log / filename, 'w', buffering=1) as f:
        p = subprocess.Popen(cmd, cwd=ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, errors='replace')
        for line in p.stdout: f.write(clean(line))
        p.wait()
    log = (s.log / filename).read_text()
    if p.returncode == SETUP: s.r['setup'] = re.findall(r'^SETUP:? ?(.+)$', log, re.M) or ['the script stopped with a setup failure']
    return p.returncode, log

def rehearsal(a):
    """W12: fresh installation, both upgrades, both rollbacks and the interrupted cases, with the released files."""
    if len(a.names) != 3: sys.exit('rehearsal: give the unpacked new release, R139 and R138. Nothing has run.')
    s = Suite(a.out, 'rehearsal', a.label); t = time.time(); code, log = script(s, ['bash', 'tools/register/e2e/install_rehearsal.sh', *a.names, str(s.log / 'files')])
    steps = re.findall(r'^(PASS|FAIL): (.+)$', log, re.M); points = {n for k, x in steps for n in re.findall(r'\b(\d+)\b', x.split(':')[0])}; lost = [str(n) for n in range(1, 11) if str(n) not in points]
    s.add('installation', sum(k == 'PASS' for k, _ in steps), sum(k == 'FAIL' for k, _ in steps) + len(lost), 0, time.time() - t, [x for k, x in steps if k == 'FAIL'] + [f'point {n} of the rehearsal said nothing' for n in lost])
    s.add('the whole run', int(code == 0), int(code != 0), 0, 0, [] if code == 0 else [f'install_rehearsal.sh stopped with {code}: ' + log.strip()[-300:]]); return s.close()

CONNECTED = ('hold', 'r100-connected', 'r104-connected', 'r128-identity', 'r101-connected', 'r138-connected', 'r138-volume', 'r139-layout', 'r140-sizes', 'r139', 'r140')   # each must say that it passed (confirmed.sh)
def confirmed(s, log):
    steps = re.findall(r'^(PASS|FAIL):? (.+)$', log, re.M); lost = [n for n in CONNECTED if ('PASS', n) not in steps]
    s.add('confirmed profile, casting cell first', sum(k == 'PASS' for k, _ in steps), sum(k == 'FAIL' for k, _ in steps) + len(lost), 0, 0, [x for k, x in steps if k == 'FAIL'] + [f'{n}: did not pass' for n in lost])

def connected(a):
    s = Suite(a.out, 'connected', a.label); t = time.time(); code, log = script(s, ['bash', 'tools/register/e2e/confirmed.sh', str(s.log / 'files')]); confirmed(s, log)
    s.add('the whole run', int(code == 0), int(code != 0), 0, time.time() - t, [] if code == 0 else [f'confirmed.sh stopped with {code}: ' + log.strip()[-300:]]); return s.close()


ASSISTED = ['R138 confirmation '+fault for fault in ('expired','otherRun','offline')] + ['R134 tool and mapping evidence', 'M11 scan and use', 'M12 both cavities', 'H1 H3 M7 assisted rejection then repeat', 'H1 H3 moving count and Close', 'M7 M9 M10 verification queue', 'N1 approve and reverse assisted booking', 'N2 correct scanned cavity without a reading', 'N9 receipt during a press opens the form once', 'N4 real expiry kept at handover'] + [
    'R136 HOLD cancel, prepare, store, read and duplicate refusal '+lang for lang in ('en','hi')
] + ['F1 '+client+' lost reply after approval, original receipt settled without resubmission'
     for client in ('current tablet','R134 tablet storage to current tablet')]

def assisted_result(rc, log):
    observed = re.findall(r'^PASS (.+)$', log, re.M)
    missing = sorted(set(ASSISTED)-set(observed))
    failures = re.findall(r'^FAIL.*$', log, re.M)
    ok = rc == 0 and sorted(observed) == sorted(ASSISTED) and not failures
    reasons = ['Missing: '+', '.join(missing)] if missing else []
    if not ok:
        reasons += failures[:8] + [line for line in log.splitlines() if 'Error' in line][:8] + [log[-400:]]
    if sorted(observed)!=sorted(ASSISTED):
        reasons.extend('Extra or repeated: '+name for name in sorted(set(observed))
                       if name not in ASSISTED or observed.count(name)>1)
    return len(set(ASSISTED).intersection(observed)), ok, reasons

def walk(a):
    s = Suite(a.out, 'walk', a.label); d = s.log / 'files'; t = time.time()
    code, log = script(s, ['bash', 'tools/register/e2e/run.sh', str(d), *a.names[:1]]); whole = log; log, _, last = log.partition('GROUP confirmed profile')
    steps = re.findall(r'^(PASS|FAIL): (.+)$', log, re.M)
    s.add('recovery and mocked screens', sum(k == 'PASS' for k, _ in steps), sum(k == 'FAIL' for k, _ in steps), 0, 0, [x for k, x in steps if k == 'FAIL'])
    for name, path in (('walkthrough', 'results.json'), ('booking points and rework', 'r59_screens.json'), ('page 52 and migration', 'r77_rehearsal.json'), ('plant profile', 'r83_plant.json'),
                       ('strict profile, S1', 'trace/r90_trace.json'), ('strict profile, S2', 'trace_s2/r90_trace.json')):
        try: c = json.loads((d / path).read_text())
        except (OSError, ValueError): s.add(name, 0, 1, 0, 0, [f'{name}: no result']); continue
        c = c if isinstance(c, list) else c['checks']; bad = [x.get('name', '?') for x in c if not x.get('ok')]
        s.add(name, len(c) - len(bad), len(bad), 0, 0, bad)
    confirmed(s, last)
    start = time.time()
    rc, assisted = script(s, ['bash','tools/register/e2e/r132-assisted.sh'], 'assisted.log')
    count, ok, reasons = assisted_result(rc, assisted)
    s.add('assisted entries', count, int(not ok), 0, time.time()-start, reasons)
    s.add('the whole run', int(code == 0), int(code != 0), 0, time.time() - t, [] if code == 0 else [f'run.sh stopped with {code}: ' + whole.strip()[-300:]])
    return s.close()


DPR_STEPS = ('DPR in both layouts', 'DPR calculated again, cell by cell',
             'layout before a dashboard, dpr', 'layout before a dashboard, recalculated',
             'DPR read back after the calculation')


def fresh_outputs(s, path, *steps):
    # A generation and every check of its files form a single resume unit.
    if not path.is_dir() or not set(steps) <= s.kept:
        s.forget(steps)
        shutil.rmtree(path, ignore_errors=True)
        path.mkdir()


def kit(a):
    if not a.names: sys.exit('kit: name the demo.json of a walkthrough (files/catalogue.*/demo.json). The kit has not been built.')
    if len(a.names) > 1: os.environ['PRACTICE_AXE'] = str(Path(a.names[1]).resolve())
    if not os.environ.get('PRACTICE_AXE'): sys.exit('kit: give axe.min.js, or set PRACTICE_AXE. The accessibility checks have not run.')
    demo = hashlib.sha256(Path(a.names[0]).read_bytes()).hexdigest()
    s = Suite(a.out, 'kit', a.label, resume=a.resume, methods=demo); k = a.out / 'kit'
    if a.resume and not (k / 'demo.json').is_file(): sys.exit('--resume: the folder of the kit is gone. Nothing has run.')
    if not a.resume: shutil.rmtree(k, ignore_errors=True); (k / 'screens').mkdir(parents=True); shutil.copy(a.names[0], k / 'demo.json')
    def fresh(path, *steps):
        fresh_outputs(s, path, *steps)
    def step(name, cmd, cwd=ROOT, **env):
        if name in s.kept: return True
        t = time.time(); r = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, errors='replace', env={**os.environ, **env}); text = clean(r.stdout + r.stderr)
        (s.log / f"{name.replace(' ', '-')}.log").write_text(text); ok = r.returncode == 0
        s.add(name, int(ok), int(not ok), 0, time.time() - t, [] if ok else [f'{name}: ' + text.strip()[-300:]])
        if r.returncode == SETUP: s.r.setdefault('setup', []).append(f'{name}: ' + text.strip()[-600:])
        return ok
    py = sys.executable; here = 'tools/register/practice'
    made = step('synthetic report and workbooks', ['dotnet', str(UNIT), '-noColor', '-class', '*RegisterWorkedShiftTests'], R100_REVIEW='1', R87_REPORT_DIR=str(k), REGISTER_WORKED_SHIFT_DIR=str(k)) \
        and all([step(n, [py, f'{here}/{n}.py', str(k)]) for n in ('workbook', 'master', 'build')])
    if made:
        # each check opens its own browser on the finished page, so three run at a time; the longest start first
        slow = lambda n: not n.startswith(('duplicate-draft', 'r116', 'r124-widths', 'private lists', 'r101'))
        with cf.ThreadPoolExecutor(3) as pool: list(pool.map(lambda x: step(x[0], [w.format(k=k, h=k / '01-TRY-IN-BROWSER.html') for w in x[1].split()]), sorted(KIT, key=lambda x: slow(x[0]))))
        if step('package', [py, f'{here}/package.py', str(k), str(k)]): step('package check', [py, str(ROOT / here / 'verify.py')], cwd=k)
        step("R137 guided bookings", ["node", f"{here}/r137.cjs",str(k/"01-TRY-IN-BROWSER.html")], R137_RECOVERY="1")
        for name in ('r139-layout','r139','r140'):
            step(name,['node', f'{here}/{name}.cjs',str(k/'01-TRY-IN-BROWSER.html')])
        step("R138 board touch and corrections", ["node", f"{here}/r138.cjs",str(k/"01-TRY-IN-BROWSER.html")])
        step('R136 press controls', ['node', f'{here}/r136-press.cjs',str(k/'01-TRY-IN-BROWSER.html')])
        step('R140 stable model targets',['node', f'{here}/r140-reading.cjs',str(k/'03-Dashboard-Practice.html')])
        step('R137 guided dashboard and mismatch', ['node', f'{here}/r137.cjs',str(k/'03-Dashboard-Practice.html'),'2'])
        for n in ('read','count'):
            step('R136 '+n, ['node', f'{here}/r136-{n}.cjs',str(k/'03-Dashboard-Practice.html')])
        step('approval movements', [py, f'{here}/approval_example.py', str(k / 'Approval-movements.xlsx')])
        for f in ('Worked-shift', 'Machine-master-blank', 'Management-review', 'Approval-movements'): step(f'workbook audit {f}', [py, f'{here}/workbook_audit.py', str(k / f'{f}.xlsx')])
        month = a.out / 'month'; fresh(month, 'synthetic month', 'month in Excel and PDF')
        if step('synthetic month', ['dotnet', str(UNIT), '-noColor', '-class', '*R124Month*'], R124_MONTH_DIR=str(month)): step('month in Excel and PDF', [py, f'{here}/r124_month.py', str(month), str(k)])
        examples = a.out / 'examples'; fresh(examples, 'daily, monthly and DPR examples', 'every output against a second calculation', 'a long table in the short print', 'Morning, Period, Management and dashboard cards')   # R127: one month through every output, worked out a second time
        if step('daily, monthly and DPR examples', ['dotnet', str(UNIT), '-noColor', '-class', '*R127Examples*'], R127_EXAMPLES_DIR=str(examples)):
            step('every output against a second calculation', [py, f'{here}/r127_reconcile.py', str(examples), str(k), str(examples / 'result.json')])
            step('a long table in the short print', ['node', f'{here}/r127-long.cjs', str(examples / 'monthly.json')])
            step('Morning, Period, Management and dashboard cards', ['node', f'{here}/r128-reports.cjs', str(examples / 'monthly.json')])
        dpr = a.out / 'dpr'; fresh(dpr, *DPR_STEPS)   # R128: both DPR layouts written, calculated again by LibreOffice, compared cell by cell and read back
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

def numbers(text):
    """Script numbers in a piece of text, ranges written out."""
    names = []
    for x, y in re.findall(r'\b(\d{2}[a-c]?)(?:[–-](\d{2}))?\b', re.sub(r'\bR\d+|\bB\d+|sections? \d+( and \d+)?', '', text)): names += [f'{n:02}' for n in range(int(x[:2]), int(y) + 1)] if y else [x]
    return names

def ordered(install):
    """The script numbers of the guide's 'Database sequence'."""
    part = re.search(r'## Database sequence\n(.*?)\n## ', install, re.S); return sorted(set(numbers(part.group(1) if part else '')))

ENTRIES, WHEN_NEEDED, SEPARATE, LAST = ['02a', '02b'], ['06', '07'], ['10', '14', '21'], ['15']   # the rest is the fresh installation of the master, in ascending order
def order_faults(install, runbook, scripts):
    """R128 (D18): every production script has its place in the guide and in the runbook. A script that is only mentioned somewhere is not
    in the order: the R127 guide stopped at 28 and named 29 in another sentence, and the release check took that for the order."""
    have = sorted(re.match(r'\d{2}[a-c]?', n).group(0) for n in scripts); last = [n for n in have if n not in SEPARATE + LAST][-1]; bad = []
    master = [n for n in have if n not in ENTRIES + WHEN_NEEDED + SEPARATE + LAST]
    fresh = re.search(r'\* Fresh master\s*[—–-]\s*(.*?)(?:\.|;) ?GDC', install, re.S); said = numbers(fresh.group(1)) if fresh else []
    if said != master: bad.append('INSTALL.md, fresh master: ' + (', '.join(f'{n} is missing' for n in master if n not in said) or ', '.join(f'{n} does not belong there' for n in said if n not in master) or 'not in ascending order'))
    sequence = ordered(install)
    bad += [f'INSTALL.md: {n} has no place in the sequence' for n in have if n not in sequence]
    if not re.search(r'Apply 15 last in \W*all three databases', install): bad.append('INSTALL.md: script 15 is not named as the last one, for all three databases')
    runs = re.findall(r'-d (\w+)\s+-i db/(\d{2}[a-c]?)_', runbook); mine = [n for d, n in runs if d == 'QualityMasterDB']
    if mine != master + LAST: bad.append('DATABASE_RUNBOOK.md, fresh installation: ' + (', '.join(f'{n} is missing' for n in master + LAST if n not in mine) or 'the master scripts are not in this order, or one is there that does not belong'))
    for db, own in (('GDC_AndonDB', '02a'), ('MachineShopDB', '02b')):
        if [n for d, n in runs if d == db] != [own, '09', '12', '15']: bad.append(f'DATABASE_RUNBOOK.md, fresh installation: {db} does not get {own}, 09, 12 and last 15')
    upgrade = re.search(r'\n## 2\. Upgrade.*?(?=\n## 3\.)', runbook, re.S); upgrade = upgrade.group(0) if upgrade else ''
    bad += [f'DATABASE_RUNBOOK.md, upgrade: {n} is missing' for n in have if n >= '08' and n not in ENTRIES + SEPARATE and n not in numbers(upgrade.replace('_', ' '))]
    for name, text in (('INSTALL.md', install), ('DATABASE_RUNBOOK.md', runbook)):
        bad += [f'{name}: "through {n}" stops before {last}' for n in re.findall(r'(?:through|including after) (\d{2})\b', text) if n != last]
    return bad

def publish(tmp, to):
    """The API of the committed source, built from an archive of it. Gives the source folder and, when it does not build, what the compiler said."""
    src = tmp / 'src'; tar = tmp / 'src.tar'
    if checkout(): src.mkdir(); subprocess.run(['git', 'archive', '-o', str(tar), 'HEAD'], cwd=ROOT, check=True); shutil.unpack_archive(str(tar), str(src), 'tar', filter='data')
    else: shutil.copytree(ROOT, src, ignore=shutil.ignore_patterns('bin', 'obj', '.vs'))   # a reviewer's source archive
    r = subprocess.run(['dotnet', 'publish', 'src/Quality.Api', '-c', 'Release', '-o', str(to), '-nologo', '-v', 'q', '-nodeReuse:false', '-p:UseSharedCompilation=false', '-p:DebugType=none', f'-p:PathMap={src}=/src'], cwd=src, capture_output=True, text=True)
    return src, clean(r.stdout[-3000:]) or 'dotnet publish failed' if r.returncode else ''

WRITTEN = re.compile(rb'(\{"Name":"Last-Modified","Value":")\w{3}, \d{2} \w{3} \d{4} \d{2}:\d{2}:\d{2} GMT("\})')
def shipped(api):
    """Every file beside the web files, with its hash. The list of the web files also holds the time at which each was written, which is
    another one in every build: that time alone is left out of the comparison."""
    def body(p): return WRITTEN.sub(rb'\1\2', p.read_bytes()) if p.name.endswith('.staticwebassets.endpoints.json') else p.read_bytes()
    return {p.relative_to(api).as_posix(): hashlib.sha256(body(p)).hexdigest() for p in Path(api).rglob('*') if p.is_file() and p.relative_to(api).parts[0] != 'wwwroot'}

def fresh_program():
    """R128: the program as this commit builds it. The same source and SDK give the same bytes, so a foreign, old or missing file shows."""
    with tempfile.TemporaryDirectory() as tmp:
        _, said = publish(Path(tmp), Path(tmp) / 'api'); return (None, said) if said else (shipped(Path(tmp) / 'api'), '')

RELEASE = 'R140'
GUIDES = ('BUILD_AND_DEPLOY.md', 'WINDOWS_IIS_GUIDE.md', 'DATABASE_RUNBOOK.md', 'RECOVERY.md', 'USER_GUIDE.md')
ROUND = ('INSTALL.md', 'R140_REVIEW.md', 'R139_REVIEW.md', 'R138_REVIEW.md', 'R137_REVIEW.md', 'R136_REVIEW.md', 'R135_REVIEW.md', 'R134_REVIEW.md', 'R133_REVIEW.md', 'R132_REVIEW.md', 'R131_REVIEW.md', 'R130_REVIEW.md', 'R129_REVIEW.md', *(f'{n}_{w}.md' for n in ('R128', 'R127', 'R126', 'R125', 'R124') for w in ('REVIEW', 'TRACEABILITY', 'CALCULATIONS') if (n, w) != ('R124', 'TRACEABILITY')), 'TABLET_RECOVERY.md')
def package(a):
    """R125 (M5): the release folder is built here, from the committed source only, so the build and its check share one list of scripts."""
    if len(a.names) != 1: sys.exit('package: give the folder to create')
    out = Path(a.names[0]).resolve()
    if out.exists(): sys.exit(f'package: {out} exists. Give a new folder.')
    if sh(['git', 'status', '--porcelain']).stdout.strip(): sys.exit('package: the working copy has uncommitted files. A release is built from a commit.')
    lost = [n for d, l in (('docs', GUIDES), ('docs/register', ROUND)) for n in l if not (ROOT / d / n).is_file()]
    if lost: sys.exit('package: guides of this release are not written yet: ' + ', '.join(lost))
    with tempfile.TemporaryDirectory(dir=out.parent) as tmp:
        src, said = publish(Path(tmp), out / 'api')
        if said: say(said); sys.exit('package: the API does not publish')
        (out / 'db').mkdir(); (out / 'docs/register').mkdir(parents=True)
        for p in plant_scripts(): shutil.copy2(src / 'db' / p.name, out / 'db')
        for n in GUIDES: shutil.copy2(src / 'docs' / n, out / 'docs')
        for n in ROUND: shutil.copy2(src / 'docs/register' / n, out / 'docs/register')
        shutil.copy2(src / 'docs/register/INSTALL.md', out / 'INSTALL.md')
    now = state(); (out / 'BUILD.txt').write_text(f"Quality Rejection {RELEASE}\ncommit {now['commit']}\ntablet bundle {now['bundle']}\nbuilt {stamp()} with .NET SDK {sh(['dotnet', '--version']).stdout.strip()}\n", encoding='utf-8')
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
    www = pkg / 'api/wwwroot'; import gzip; import release_audit
    def same(p):
        try: return p.with_suffix('').is_file() and gzip.decompress(p.read_bytes()) == p.with_suffix('').read_bytes()
        except (OSError, EOFError): return False
    need(any(www.rglob('*.gz')) and all(same(p) for p in www.rglob('*.gz')), 'every gz copy opens to its own file')
    br = "const fs=require('fs'),z=require('zlib');for(const f of process.argv.slice(1))if(!z.brotliDecompressSync(fs.readFileSync(f)).equals(fs.readFileSync(f.slice(0,-3))))process.exit(1)"
    need(any(www.rglob('*.br')) and sh(['node', '-e', br, *map(str, www.rglob('*.br'))]).returncode == 0, 'every br copy opens to its own file')
    src = ROOT / 'src/Quality.Api/wwwroot'
    need({p.relative_to(www).as_posix() for p in www.rglob('*') if p.is_file() and p.suffix not in ('.gz', '.br')} == {p.relative_to(src).as_posix() for p in src.rglob('*') if p.is_file()}
         and all(p.read_bytes() == (www / p.relative_to(src)).read_bytes() for p in src.rglob('*') if p.is_file()), 'the web files are this commit\'s, none missing and none left over')
    want = {p.name: p.read_bytes() for p in plant_scripts()}; have = {p.name: p.read_bytes() for p in (pkg / 'db').glob('*')}
    need(want == have, 'the database scripts are this commit\'s, none missing and none left over' + ('' if want == have else ': ' + ', '.join(sorted(n for n in want.keys() | have.keys() if want.get(n) != have.get(n)))))
    need(not [n for n in have if DEV.search(n)], 'no development-only database script')
    worker = sh(['node', 'tools/register/bundle.js', '--check', '--wwwroot', str(www)]); need(worker.returncode == 0, 'the service worker holds the hashes of the packaged files' + ('' if worker.returncode == 0 else ': ' + ' '.join((worker.stderr or worker.stdout).split())[-300:]))
    found = release_audit.audit(pkg); s.r['audit'] = found
    need(not found, f'no secret, password, user folder, debug symbol, private or temporary file in {len(files)} files and their opened copies' + (': ' + '; '.join(found[:12]) + (f'; and {len(found) - 12} more' if len(found) > 12 else '') if found else ''))
    if a.private:   # names of staff, models or machines, from a list outside Git
        hits = release_audit.private(pkg, a.private); need(not hits, 'no value of the private list is in the package' + (': ' + '; '.join(hits[:12]) if hits else ''))
    else: say('  private names and values: NOT CHECKED (--private FILE names the list)'); s.r['private'] = 'not checked'
    try: conf = json.loads(re.sub(r'^\s*//.*$', '', (pkg / 'api/appsettings.json').read_text(encoding='utf-8-sig'), flags=re.M))
    except (OSError, ValueError): conf = {}
    reg = conf.get('Register', {}); off = lambda k: reg.get(k, False) is False
    need(conf and reg.get('Enabled') is False, 'the register is off')
    need(type(reg.get('ApprovalLevels')) is int and reg.get('ApprovalLevels') == 2, 'two approval levels')
    need(all(off(k) for k in ('SyntheticData', 'HistoricalFixture', 'ConfirmedRules', 'SupervisedTrial', 'EnableAllocationPublishing')) and not reg.get('Participants') and not (conf.get('Swagger') or {}).get('Enabled'), 'no synthetic data, trial or test page in the settings')
    mine = shipped(pkg / 'api') if (pkg / 'api').is_dir() else {}; gone = [n for n in ('Quality.Api.dll', 'Quality.Core.dll', 'Quality.Api.deps.json', 'Quality.Api.runtimeconfig.json') if n not in mine]
    need(not gone, 'the program is in the package' + (': missing ' + ', '.join(gone) if gone else ''))
    built, said = fresh_program(); wrong = ['this commit does not build here: ' + ' '.join(said.split())[-200:]] if built is None else [f'{n} is {w}' for n in sorted(built.keys() | mine.keys()) if (w := 'missing' if n not in mine else 'not of this commit' if n not in built else 'different' if mine[n] != built[n] else '')]
    need(not wrong, 'every program file is the one this commit builds, none missing and none left over' + (': ' + '; '.join(wrong[:12]) + (f'; and {len(wrong) - 12} more' if len(wrong) > 12 else '') if wrong else ''))
    config = (pkg / 'api/web.config').read_text(encoding='utf-8-sig') if (pkg / 'api/web.config').is_file() else ''
    need('AspNetCoreModuleV2' in config and 'Quality.Api.dll' in config and not re.search(r'(?i)<environmentVariable\b|Development', config), 'web.config starts the application and holds no settings of a site')
    doc = lambda n: (pkg / n).read_text(encoding='utf-8') if (pkg / n).is_file() else ''
    lost = [n for n in ('INSTALL.md', 'BUILD.txt', *(f'docs/{g}' for g in GUIDES), *(f'docs/register/{g}' for g in ROUND)) if not doc(n).strip()]
    need(not lost, 'every guide of the release is there' + (': missing ' + ', '.join(lost) if lost else ''))
    install, now = doc('INSTALL.md'), state(); need(all(w in install for w in ('26, 27, 28, 29, then 15', 'Data Protection', 'health/ready', RELEASE)), 'the installation guide gives the script order, the key storage and the readiness check')
    need(f"commit {now['commit']}\n" in doc('BUILD.txt') and f"tablet bundle {now['bundle']}\n" in doc('BUILD.txt') and RELEASE in doc('BUILD.txt'), 'BUILD.txt names this commit and this tablet bundle')
    gone = [n for n in ordered(install) if not any(h.startswith(n) for h in have)]; need(not gone, 'every script the guide tells the installer to run is in the package' + (': missing ' + ', '.join(gone) if gone else ''))
    faults = order_faults(install, doc('docs/DATABASE_RUNBOOK.md'), have) if have else ['no scripts']; need(not faults, 'every production script has its place in the installation order' + (': ' + '; '.join(faults) if faults else ''))
    dead = release_audit.dead_links(pkg); need(not dead, 'every link of the shipped guides leads to something in the package' + (': ' + '; '.join(dead[:12]) if dead else ''))
    return s.close()


def report(a):
    now = state(); rows, bad = [], []; need = [x for x in (a.require or '').split(',') if x]
    for p in sorted(a.out.glob('*.json')):
        r = json.loads(p.read_text())
        if 'suite' in r: rows.append(r)
    note = lambda r: '   SETUP, not run' if r.get('setup') else '   NOT FINISHED' if r.get('finished') is False else '' if r['ok'] else '   FAILED'
    say(f"{now['source']} {now['commit'][:20]}  bundle {now['bundle']}  uncommitted files {now['uncommitted']}\n{'suite':22}{'commit':10}{'seed':>6}{'passed':>8}{'failed':>8}{'skipped':>8}{'seconds':>9}")
    for r in rows: say(f"{(r['suite'] + ' ' + r['label']).strip():22}{r['commit'][:8]:10}{str(r.get('seed', '')):>6}{r['passed']:>8}{r['failed']:>8}{r['skipped']:>8}{r['seconds']:>9}{note(r)}" + (f"   in {r['runs']} runs, resumed" if r.get('runs', 1) > 1 else ''))
    if any(r['suite'] == 'release' and r.get('private') == 'not checked' for r in rows): say('release: private names and values were NOT CHECKED (no --private list was given)')
    for n in need:
        mine = [r for r in rows if (r['suite'] + ('-' + r['label'] if r['label'] else '')) == n or r['suite'] == n]
        good = [r for r in mine if r['ok'] and r['commit'] == now['commit'] and not r['uncommitted'] and r['bundle'] == now['bundle']]
        # R128 (L24): a measurement that is switched off is a skip by design, and named; every other skip stays open
        for r in good:
            known = {k for k, v in r.get('skips', {}).items() if v.startswith(MEASURE)}
            if known: say(f"{n}: {len(known)} measurements skipped, not run: {', '.join(sorted(k.split('.')[-1] for k in known))}")
            if r['skipped'] > len(known): bad.append(f"{n}: {r['skipped'] - len(known)} skipped")
            if r.get('runs', 1) > 1 and not a.allow_resumed: bad.append(f"{n}: put together from {r['runs']} runs, not one uninterrupted run (--allow-resumed accepts it)")
        if not good: bad.append(f'{n}: ' + ('has not run' if not mine else 'was not set up, so it has not run' if all(r.get('setup') for r in mine) else 'did not finish' if all(r.get('finished') is False for r in mine) else 'did not pass on this commit with no uncommitted files'))
    if any(not r['ok'] for r in rows): bad.append('a kept result failed, did not finish or was not set up')
    if not rows: bad.append('no suite has a result in this folder')
    # R125: two runs of one suite count as independent only from different folders and with different seeds
    for suite in sorted({r['suite'] for r in rows}):
        same = [r for r in rows if r['suite'] == suite]
        if len(same) > 1 and suite == 'sql' and (len({r.get('seed') for r in same}) < len(same) or len({r.get('folder') for r in same}) < len(same)):
            bad.append(f'{suite}: the repeated runs share a seed or a folder')
    stale = [r for r in rows if r['commit'] != now['commit']]
    if stale and not need: bad.append('kept results are of another commit: ' + ', '.join(sorted({r['suite'] for r in stale})))
    for b in bad: say('NOT VERIFIED ' + b)
    if not bad and any(r.get('runs', 1) > 1 for r in rows): say('some results were resumed: they are not one uninterrupted run')
    if not bad: say('all required suites passed on this commit' if need else f'{len(rows)} kept results passed on this commit (no list of required suites was given)')
    return not bad


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument('what', choices=['fast', 'focus', 'calc', 'unit', 'sql', 'browser', 'walk', 'connected', 'rehearsal', 'kit', 'perf', 'package', 'release', 'report', 'setup']); p.add_argument('names', nargs='*')
    p.add_argument('--out', type=Path, default=Path(tempfile.gettempdir()) / 'register-verify'); p.add_argument('--label', default=''); p.add_argument('--seed', type=int, default=125)
    p.add_argument('--workers', type=int, default=max(1, min(3, (os.cpu_count() or 2) - 1))); p.add_argument('--part', type=int, default=25); p.add_argument('--repeat', type=int, default=2)
    p.add_argument('--port', type=int, default=0, help='0: a free one'); p.add_argument('--no-build', action='store_true'); p.add_argument('--require')
    p.add_argument('--resume', action='store_true'); p.add_argument('--allow-resumed', action='store_true')
    p.add_argument('--private', type=Path, help='release: a list of private values, one on each line, kept outside Git')
    a = p.parse_args()
    if a.what == 'setup':   # before the lock: the walkthrough asks this while its own suite holds it
        if len(a.names) != 1: sys.exit('setup: name one suite')
        found = needs(a.names[0]); say(*[f'SETUP {a.names[0]}: {f}' for f in found] or [f'{a.names[0]}: everything it needs is there'], sep='\n'); sys.exit(SETUP if found else 0)
    if a.resume and a.what not in ('unit', 'sql', 'calc', 'browser', 'kit'): sys.exit(f'--resume: {a.what} runs as one piece and cannot be resumed. Nothing has run.')
    a.out = a.out.resolve(); a.out.mkdir(parents=True, exist_ok=True)
    if a.what == 'report': sys.exit(0 if report(a) else 1)
    with open(a.out / '.lock', 'w') as lock:
        fcntl.flock(lock, fcntl.LOCK_EX)   # one suite at a time for this folder: nothing is measured or timed beside another suite
        if found := needs(a.what, a.names): sys.exit(not_set_up(a, a.what, found))
        if not a.no_build and a.what in ('fast', 'focus', 'calc', 'unit', 'sql', 'perf', 'walk', 'connected', 'kit'):
            build(*(['Quality.Tests.Unit'] if a.what not in ('sql', 'walk', 'connected') else []), *(['Quality.Tests.Integration'] if a.what in ('focus', 'sql', 'perf') else []), *(['Quality.Api'] if a.what in ('walk', 'connected') else []), *(['Quality.Tests.ClockHost'] if a.what == 'walk' else []))
        if a.no_build and a.what in ('fast', 'focus', 'calc', 'unit', 'sql', 'perf', 'walk', 'connected', 'kit'):
            used = [ROOT / f'src/{n}/bin/Debug/net10.0' for n in ('Quality.Api', 'Quality.Tests.ClockHost')[:2 if a.what == 'walk' else 1]] if a.what in ('walk', 'connected') else [d.parent for d, on in ((UNIT, a.what not in ('sql', 'perf')), (SQL, a.what in ('focus', 'sql', 'perf'))) if on]
            if old := stale(*used): sys.exit('\n'.join(old) + '\n--no-build: this build does not belong to the files here. Nothing has run. Run it again without --no-build.')
        ok = {'fast': lambda: unit(a) & browser(a, ('wording', 'hindi ids', 'bundle')), 'unit': lambda: unit(a), 'calc': lambda: unit(a, CALC, 'calc'), 'sql': lambda: sql(a), 'browser': lambda: browser(a),
              'focus': lambda: focus(a), 'walk': lambda: walk(a), 'connected': lambda: connected(a), 'rehearsal': lambda: rehearsal(a), 'kit': lambda: kit(a), 'perf': lambda: perf(a), 'package': lambda: package(a), 'release': lambda: release(a)}[a.what]()
    kept = a.out / f"{a.what}{'-' + a.label if a.label else ''}.json"
    if not ok and kept.is_file() and (found := json.loads(kept.read_text()).get('setup')): say(*[f'SETUP {a.what}: {f}' for f in found], sep='\n'); sys.exit(SETUP)
    sys.exit(0 if ok else 1)


if __name__ == '__main__': main()
