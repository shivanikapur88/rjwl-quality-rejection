"""Approve a candidate die-wise layout (dashboard v29, Astra's review of v28).
Usage: approve_layout.py <candidate.json> <approved.json> --version N --by NAME

parse_die.py --write-layout writes a CANDIDATE (status "candidate") only to a new file. After a person has compared its heading lists
with the plant's sheet, this writes the APPROVED layout: a new file (never an existing one) with status "approved", the version, who
approved it and when, and the SHA-256 of its heading lists. parse_die.py --layout accepts only an approved layout whose lists still match
that hash, so neither a candidate nor an approved layout edited afterwards can pass.
v29 (Fable): the recorded hash covers the whole document (lists, version, who, when), and parse_die.py also requires the FILE's SHA-256
to be listed in tools/approved_layouts.json, which changes only through a reviewed commit."""
import datetime, hashlib, json, sys
argv = sys.argv[1:]; opt = lambda k: argv[argv.index(k) + 1] if k in argv and argv.index(k) + 1 < len(argv) else None
pos = [a for i, a in enumerate(argv) if not a.startswith('--') and (i == 0 or argv[i - 1] not in ('--version', '--by'))]
if len(pos) != 2 or not opt('--by') or not (opt('--version') or '').isdigit(): print('usage: approve_layout.py <candidate.json> <approved.json> --version N --by NAME'); sys.exit(1)
cand_path, out_path = pos; cand = json.load(open(cand_path))
if cand.get('status') != 'candidate' or not isinstance(cand.get('casting'), list) or not isinstance(cand.get('cram'), list):
    print(f'REFUSED: {cand_path} is not a candidate layout'); sys.exit(1)
lists = {'casting': cand['casting'], 'cram': cand['cram']}
doc = {'layout': cand.get('layout', 'die-wise rejection summary'), 'status': 'approved', 'version': int(opt('--version')), 'approved_by': opt('--by'),
       'approved_at': datetime.datetime.now(datetime.timezone.utc).strftime('%Y-%m-%dT%H:%M:%SZ'), **lists}
doc['sha256'] = hashlib.sha256(json.dumps(doc, ensure_ascii=False, sort_keys=True).encode()).hexdigest()   # v29 (Fable): covers lists, version, who and when
try: fh = open(out_path, 'x')
except FileExistsError: print(f'REFUSED: {out_path} exists; an approved layout is never overwritten (approve a new version to a new file)'); sys.exit(1)
json.dump(doc, fh, indent=1); fh.close()
file_sha = hashlib.sha256(open(out_path, 'rb').read()).hexdigest()
print(f'approved layout v{doc["version"]} written to {out_path} ({len(lists["casting"])} casting, {len(lists["cram"])} CRAM columns)')
print(f'file SHA-256 {file_sha}: add it to tools/approved_layouts.json through a reviewed change before importing with it')
