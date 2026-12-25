"""R128 (W12). What must never be inside a release folder, looked for in every file of it: text, settings, compiled files and the opened .gz and
.br copies. A finding names the file, the line and the kind. It never repeats the value. verify.py release runs it; verify_test.py has a
package that fails for each kind."""
import gzip, json, re, subprocess
from pathlib import Path

TEXT = {'.md', '.txt', '.json', '.js', '.cjs', '.css', '.html', '.svg', '.webmanifest', '.config', '.xml', '.sql', '.ps1', '.sh', '.cmd', '.yml', '.yaml', '.ini', '.map', ''}
UNWANTED = {'.pdb', '.map', '.xlsx', '.xls', '.xlsm', '.docx', '.pptx', '.csv', '.log', '.trx', '.bak', '.mdf', '.ldf', '.bacpac', '.dacpac', '.pfx', '.p12', '.pem', '.cer', '.key', '.keystore', '.env',
            '.zip', '.7z', '.tar', '.tgz', '.eml', '.msg', '.tmp', '.swp', '.orig', '.rej', '.user', '.suo', '.cs', '.csproj', '.sln', '.py', '.pyc', '.cjs', '.sh', '.har', '.webm', '.jpg', '.jpeg', '.pdf'}
UNWANTED_NAME = re.compile(r'(?i)^(~\$.*|\.ds_store|thumbs\.db|desktop\.ini|\.env.*|\.git.*|appsettings\.(?!json$).*|.*\.dbg\.json|testresults|app_offline\.htm|web\.debug\.config)$')
# a user's folder on Windows, macOS or Linux, however the separators are written; an example such as <user> or %USERPROFILE% is allowed
PROFILE = re.compile(r'''(?i:[a-z]:|\\\\[\w.$-]+)?[\\/]+(?:Users|Documents and Settings)[\\/]+(?!<|%|\$|\{|(?i:public|default|all users)\b)[^\s\\/"'<>|`:*?]+|(?<![\w.])/(?:home|Users)/(?!<|\$|\{)[A-Za-z0-9._-]+|(?<![\w.])/root/|(?<![\w.])/(?:tmp|var/tmp|private/var)/[\w.-]+|(?i:\bsandbox:/)''')
SECRET_NAME = re.compile(r'(?i)(password|passwd|pwd|secret|token|api_?key|signing_?key|private_?key|access_?key|account_?key|connection_?string)')
PLACE = re.compile(r'^(<.*>|\$\{?\w+\}?|%\w+%|\*+|\.{3}|…)$')
CONNECTION = re.compile(r'''(?i)\b(?:password|pwd|accountkey|sharedaccesskey)\s*=\s*(?!["']?(?:<|\*|\$|%|\.\.\.|…|;|["']|$))[^;"'\s]+''')
KEYED = re.compile(r'''(?i)(?:key|secret|token|password|pwd)["']?\s*[:=]\s*["']?(?=[A-Za-z0-9+/_=-]*\d)[A-Za-z0-9+/_-]{32,}={0,2}''')
QUOTED = re.compile(r'''(?i)["']?\b(?:\w*(?:password|passwd|pwd))["']?\s*[:=]\s*["'](?=[^"'\s]*[A-Za-z])(?=[^"'\s]*[\d!@#$%^&*])(?!<)[^"'\s<>]{6,}["']''')
TOKENS = re.compile(r'-----BEGIN [A-Z ]*PRIVATE KEY-----|\beyJ[\w-]{10,}\.[\w-]{10,}\.[\w-]{10,}|\bAKIA[0-9A-Z]{16}\b|\bgh[pousr]_[A-Za-z0-9]{30,}\b|\bgithub_pat_\w{30,}|\bxox[abpr]-[\w-]{20,}|\bsk-[A-Za-z0-9_-]{24,}')
OTHER = re.compile(r'(?i)\bFDY ?-?[12]\b|foundry[- ]loss|equipment[- ]breakdown')
DEV_SQL = re.compile(r'DEVELOPMENT PLACEHOLDERS|(?i:DO NOT RUN IN PRODUCTION|synthetic catalogue)')
WORDS = [('a user folder or temporary path of a workstation', PROFILE), ('a password in a connection string', CONNECTION), ('a key or secret', KEYED), ('a password', QUOTED), ('a key or token', TOKENS), ('content of another project', OTHER)]


def opened(files):
    """The text of the .br copies, all in one Node process (Python has no brotli reader of its own)."""
    if not files: return {}
    js = "const fs=require('fs'),z=require('zlib');const o=[];for(const f of JSON.parse(fs.readFileSync(0,'utf8'))){try{o.push(z.brotliDecompressSync(fs.readFileSync(f)).toString('utf8'))}catch{o.push(null)}}process.stdout.write(JSON.stringify(o))"
    r = subprocess.run(['node', '-e', js], input=json.dumps([str(f) for f in files]), capture_output=True, text=True, encoding='utf-8')
    return dict(zip(files, json.loads(r.stdout))) if r.returncode == 0 else {f: None for f in files}


def settings(value, name=''):
    """Every setting of a JSON file whose name is a secret's and that has a value; connection strings are allowed only when empty."""
    if isinstance(value, dict):
        for k, v in value.items(): yield from settings(v, f'{name}:{k}' if name else k)
    elif isinstance(value, list):
        for i, v in enumerate(value): yield from settings(v, f'{name}:{i}')
    elif isinstance(value, str) and value.strip() and not PLACE.match(value.strip()):
        last = name.split(':')[-1]
        if SECRET_NAME.search(last) or last.lower() == 'key' or name.lower().startswith('connectionstrings:'): yield name


def lines(where, text):
    for i, line in enumerate(text.splitlines(), 1):
        for kind, rule in WORDS:
            if rule.search(line): yield f'{where} line {i}: {kind}'


def wide(raw):
    """The two-byte texts of a compiled file. A text of the program can begin at an odd byte, so the file is read from both."""
    return raw.decode('utf-16-le', 'ignore'), raw[1:].decode('utf-16-le', 'ignore')


def audit(pkg):
    pkg = Path(pkg); found = []; files = sorted(p for p in pkg.rglob('*') if p.is_file()); names = {p: p.relative_to(pkg).as_posix() for p in files}
    br = opened([p for p in files if p.suffix == '.br'])
    for p in files:
        n = names[p]; ext = p.suffix.lower()
        if ext in UNWANTED or any(UNWANTED_NAME.match(x) for x in Path(n).parts): found.append(f'{n}: a file of a kind that is not part of a release')
        if PROFILE.search('/' + n): found.append(f'{n}: a user folder in its name')
        if ext in ('.gz', '.br'):
            if ext == '.gz':
                try: text = gzip.decompress(p.read_bytes()).decode('utf-8', 'replace')
                except (OSError, EOFError): text = None
            else: text = br.get(p)
            if text is None: found.append(f'{n}: a compressed copy that does not open')
            elif Path(p.stem).suffix.lower() in TEXT: found += lines(n + ' (opened)', text)
            continue
        raw = p.read_bytes()
        if ext in TEXT:
            text = raw.decode('utf-8-sig', 'replace'); found += lines(n, text)
            if ext == '.sql' and DEV_SQL.search(text): found.append(f'{n}: a development-only database script')
            if ext == '.json' and not n.endswith(('.deps.json', '.endpoints.json', '.runtimeconfig.json')):
                try: found += [f'{n}: {k} has a value' for k in settings(json.loads(re.sub(r'^\s*//.*$', '', text, flags=re.M)))]
                except ValueError: found.append(f'{n}: a settings file that cannot be read')
            if ext == '.config':
                for m in re.finditer(r'<environmentVariable\b[^>]*>', text, re.I):
                    k, v = (re.search(rf'\b{a}\s*=\s*"([^"]*)"', m.group(0), re.I) for a in ('name', 'value'))
                    if k and v and v.group(1).strip() and (SECRET_NAME.search(k.group(1)) or re.search(r'(?i)__key$|^ConnectionStrings', k.group(1))): found.append(f'{n}: {k.group(1)} has a value')
        elif ext in ('.dll', '.exe', '.so', '.dylib') and Path(n).name.startswith('Quality.'):   # our own compiled files: no path of the machine that built them
            for text in (raw.decode('latin-1'), *wide(raw)):
                if any(PROFILE.search(s) for s in re.findall(r'[\x20-\x7e]{6,}', text)): found.append(f'{n}: a user folder or temporary path of a workstation'); break
            if re.search(rb'[\x20-\x7e]*[\\/][\x20-\x7e]*\.pdb', raw): found.append(f'{n}: the path of a debug symbol file')
    return sorted(set(found))


def private(pkg, values):
    """The files that hold one of the values of a private list (one on each line, kept outside Git), with how many. The values are not repeated."""
    words = [w.casefold() for w in (l.strip() for l in Path(values).read_text(encoding='utf-8').splitlines()) if len(w) > 2]; found = []
    if not words: return ['the private list is empty']
    any_of = re.compile(r'(?<!\w)(?:' + '|'.join(re.escape(w) for w in sorted(words, key=len, reverse=True)) + r')(?!\w)')
    for p in sorted(p for p in Path(pkg).rglob('*') if p.is_file()):
        raw = p.read_bytes(); text = raw.decode('utf-8', 'ignore') + ('\n'.join(('', *wide(raw))) if p.suffix in ('.dll', '.exe') else '') + '\n' + p.name
        n = len(any_of.findall(text.casefold()))
        if n: found.append(f'{p.relative_to(pkg).as_posix()}: {n}')
    return found


LINK = re.compile(r'\[[^\]]*\]\(([^)\s]+)\)')
def dead_links(pkg):
    """Links of the shipped guides that lead to nothing inside the release: files, and headings inside them."""
    pkg = Path(pkg).resolve(); bad = []
    slug = lambda h: re.sub(r'[^\w\- ]', '', re.sub(r'[`*]', '', h).strip().lower()).replace(' ', '-')
    for p in sorted(pkg.rglob('*.md')):
        text = p.read_text(encoding='utf-8'); text = re.sub(r'```.*?```', '', text, flags=re.S)
        for url in LINK.findall(text):
            if re.match(r'(?i)[a-z][a-z0-9+.-]*:', url): continue
            path, _, part = url.partition('#'); to = (p.parent / path).resolve() if path else p
            ok = to.is_file() and to.is_relative_to(pkg)
            if ok and part and to.suffix == '.md': ok = part in {slug(h) for h in re.findall(r'^#+\s+(.+?)\s*$', to.read_text(encoding='utf-8'), re.M)}
            if not ok: bad.append(f'{p.relative_to(pkg).as_posix()} -> {url}')
    return bad
