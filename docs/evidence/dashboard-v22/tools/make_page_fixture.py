"""Synthetic tables for the shared Rejection Analysis page (dashboard v21 checks). Invented numbers only: September 2026, five
made-up model names plus the two light-weight models the leak views follow. Seeded, so every run writes the same files.
Edge cases built in: a rest day, two days without casting (the last day is one), a day with rejects but no production count,
setting booked in CR on 1-13 Sep and left out from 14 Sep, one day whose CR matches neither booking (unresolved), one MR day that
differs, and leak tests on record 1-6 and 10-23 Sep only (7-9 Sep has no test record)."""
import csv, os, random, sys
from datetime import date, timedelta
out = sys.argv[1]; os.makedirs(out, exist_ok=True); R = random.Random(21)
def w(name, cols, rows):
    with open(os.path.join(out, name + '.csv'), 'w', newline='') as f:
        x = csv.writer(f, lineterminator='\n'); x.writerow(cols); [x.writerow([r.get(c, '') for c in cols]) for r in rows]
D = [date(2026, 9, d) for d in range(1, 31)]; iso = lambda d: d.isoformat()
MODELS = [('SPL FR LW', 'Hero'), ('SPL RR LW', 'Hero'), ('ALPHA FR', 'Bajaj'), ('ALPHA RR', 'Bajaj'), ('BETA 17', 'Honda')]
GDC_DEF = ['BLOW HOLE', 'SHRINKAGE', 'C.I. RING UNCLEAN', 'COLD LAP']; MR_DEF = ['BEARING BORE O/S', 'CHATTERING']; CRAM_DEF = ['AIR LEAKAGE', 'BLOW HOLE', 'C.I. RING UNCLEAN', 'SHRINKAGE']
REST = {date(2026, 9, 20)}; NOCAST = {date(2026, 9, 13), date(2026, 9, 30)}; NOCOUNT = {date(2026, 9, 27)}
daily, stage, defect, mday, dday, rework, wud = [], {}, {}, [], [], [], []
def add(dic, k, v): dic[k] = dic.get(k, 0) + v
for d in D:
    g = {'p': 0, 'rej': 0, 'wu': 0}; m = {'rec': 0, 'mr': 0, 'set': 0, 'cram': 0}
    for mi, (mod, cust) in enumerate(MODELS):
        cast = 0 if d in REST | NOCAST | NOCOUNT else R.randint(300, 900) // (1 + mi % 3)
        recd = 0 if d in REST | NOCOUNT else R.randint(250, 800) // (1 + mi % 3)
        wu = R.randint(2, 6) if cast else 0; g['wu'] += wu
        if wu: wud.append({'date': iso(d), 'model': mod, 'warm_up': wu})
        if cast:
            gd = {k: R.choice([0, 0, 1, 2, 3, 5]) for k in GDC_DEF}; rej = sum(gd.values()); g['p'] += cast; g['rej'] += rej
            add(stage, ('GDC (CR)', cust, mod), (cast, rej, wu)) if False else None
            stage.setdefault(('GDC (CR)', mod), [cust, 0, 0, 0]); s = stage[('GDC (CR)', mod)]; s[1] += cast; s[2] += rej; s[3] += wu
            mday.append({'date': iso(d), 'stage': 'GDC (CR)', 'model': mod, 'processed': cast, 'rejected': rej})
            for k, q in gd.items():
                if q: add(defect, ('GDC (CR)', mod, k), q); dday.append({'date': iso(d), 'stage': 'GDC (CR)', 'model': mod, 'defect': k, 'qty': q})
        if recd or d in NOCOUNT:
            md = {k: R.choice([0, 0, 0, 1, 2]) for k in MR_DEF}; mr = sum(md.values()); st = R.choice([0, 1, 2, 3]) if recd else 0
            cd = {(sg, k): (R.choice([0, 0, 1, 2, 4]) if k != 'AIR LEAKAGE' or mod.startswith('SPL') else 0) for sg in ['CRAM found at machining', 'CRAM found at PT', 'CRAM found at final'] for k in CRAM_DEF}
            if d in NOCOUNT: md = {k: 0 for k in MR_DEF}; mr = 0; cd = {kk: (2 if kk[1] == 'BLOW HOLE' and kk[0] == 'CRAM found at PT' else 0) for kk in cd}
            m['rec'] += recd; m['mr'] += mr; m['set'] += st
            stage.setdefault(('Machining (MR)', mod), [cust, 0, 0, 0]); s = stage[('Machining (MR)', mod)]; s[1] += recd; s[2] += mr
            if st: stage.setdefault(('Machine setting', mod), [cust, 0, 0, 0]); stage[('Machine setting', mod)][2] += st; mday.append({'date': iso(d), 'stage': 'Machine setting', 'model': mod, 'processed': 0, 'rejected': st})
            if recd or mr: mday.append({'date': iso(d), 'stage': 'Machining (MR)', 'model': mod, 'processed': recd, 'rejected': mr})
            for k, q in md.items():
                if q: add(defect, ('Machining (MR)', mod, k), q); dday.append({'date': iso(d), 'stage': 'Machining (MR)', 'model': mod, 'defect': k, 'qty': q})
            for sg in ['CRAM found at machining', 'CRAM found at PT', 'CRAM found at final']:
                tot = sum(q for (s2, k), q in cd.items() if s2 == sg); m['cram'] += tot
                if tot: stage.setdefault((sg, mod), [cust, 0, 0, 0]); stage[(sg, mod)][2] += tot; mday.append({'date': iso(d), 'stage': sg, 'model': mod, 'processed': 0, 'rejected': tot})
                for (s2, k), q in cd.items():
                    if s2 == sg and q: add(defect, (sg, mod, k), q); dday.append({'date': iso(d), 'stage': sg, 'model': mod, 'defect': k, 'qty': q})
    base = g['wu'] + g['rej']; cr = base + m['set'] if d.day <= 13 else base
    if d.day == 17: cr = base + max(1, m['set']) + 2   # matches neither booking: unresolved
    mrreg = m['mr'] + (2 if d.day == 22 else 0)        # one MR day differs from the stage sheets
    daily.append({'date': iso(d), 'gdc_production': g['p'], 'cr': cr, 'mshop_production': m['rec'] - m['set'], 'mr': mrreg, 'cram': m['cram'], 'warm_up': g['wu'], 'machine_setting': m['set'], 'dispatch': max(0, m['rec'] - 20)})
    if m['rec']:
        for cat, sub, st, q in [('Runout', 'Runout', 'PT', R.randint(5, 30)), ('Welding', 'Welding', 'PT', R.randint(0, 8)), ('Casting Rework', 'Other', 'Final', R.randint(0, 12)), ('Casting Rework', 'Shrinkage', 'Final', R.randint(0, 6))]:
            if q: rework.append({'date': iso(d), 'stage': st, 'category': cat, 'subtype': sub, 'qty': q})
w('daily', ['date', 'gdc_production', 'cr', 'mshop_production', 'mr', 'cram', 'warm_up', 'machine_setting', 'dispatch'], daily)
w('model_stage', ['stage', 'customer', 'model', 'processed', 'rejected', 'warm_up'], [{'stage': k[0], 'customer': v[0], 'model': k[1], 'processed': v[1], 'rejected': v[2], 'warm_up': v[3]} for k, v in sorted(stage.items())])
w('model_defect', ['stage', 'model', 'defect', 'qty'], [{'stage': k[0], 'model': k[1], 'defect': k[2], 'qty': v} for k, v in sorted(defect.items())])
w('model_daily', ['date', 'stage', 'model', 'processed', 'rejected'], sorted(mday, key=lambda r: (r['date'], r['stage'], r['model'])))
w('defect_daily', ['date', 'stage', 'model', 'defect', 'qty'], sorted(dday, key=lambda r: (r['date'], r['stage'], r['model'], r['defect'])))
w('rework_daily', ['date', 'stage', 'category', 'subtype', 'qty'], rework)
# warm-up per model and day: only for the synthetic workbook generator (not a dashboard table)
w('_warm_up_by_model_day', ['date', 'model', 'warm_up'], wud)
# leak tests: casting 29 Aug - 30 Sep, lag 0-3 days; tests on record 1-6 and 10-23 Sep only
TESTED = {date(2026, 9, x) for x in list(range(1, 7)) + list(range(10, 24))}; DIES = ['S1', 'S2', 'S3', 'S4', 'S5', 'S6']
tests, mfg, dies, mach = [], [], [], []
for mod in ['SPL FR LW', 'SPL RR LW']:
    cby = {}; fail = {}
    for k in range(33):
        c = date(2026, 8, 29) + timedelta(days=k); cast = 0 if c in NOCAST | REST | NOCOUNT else R.randint(300, 700); cby[c] = cast
        for die in DIES + ['']:
            n = R.choice([0, 0, 1, 1, 2, 3]) if cast and die else (R.choice([0, 0, 0, 1]) if cast else 0)
            for _ in range(n):
                t = c + timedelta(days=R.choice([0, 0, 1, 1, 1, 2, 3]))
                if t in TESTED: add(fail, (iso(t), iso(c), die), 1)
    for (t, c, die), q in sorted(fail.items()): tests.append({'model': mod, 'test_date': t, 'mfg_date': c, 'die': die, 'qty': q})
    for c, cast in sorted(cby.items()):
        q = sum(v for (t, cc, die), v in fail.items() if cc == iso(c)); mfg.append({'model': mod, 'mfg_date': iso(c), 'rejects': q, 'cast': cast if c.month == 9 else ''})
    for i, die in enumerate(DIES):
        allq = sum(v for (t, c, dd), v in fail.items() if dd == die); sep = sum(v for (t, c, dd), v in fail.items() if dd == die and c >= '2026-09-01')
        dies.append({'model': mod, 'die': die, 'rejects': allq, 'rejects_nov_cast': sep, 'cast': R.randint(3000, 5000), 'machine': 10 + i, 'machines': f'{10 + i} {20 + i}'})
    for i in range(4): mach.append({'model': mod, 'machine': 10 + i, 'rejects': R.randint(3, 20)})
    mach.append({'model': mod, 'machine': 'not attributed', 'rejects': sum(v for (t, c, dd), v in fail.items() if dd == '')})
w('leak_tests', ['model', 'test_date', 'mfg_date', 'die', 'qty'], tests); w('leak_mfg', ['model', 'mfg_date', 'rejects', 'cast'], mfg)
w('leak_die', ['model', 'die', 'rejects', 'rejects_nov_cast', 'cast', 'machine', 'machines'], dies); w('leak_machine', ['model', 'machine', 'rejects'], mach)
w('kpi_register', ['kpi', 'numerator', 'denominator', 'source', 'exclusions', 'owner', 'status'], [{'kpi': 'CR %', 'numerator': 'CR incl. setting', 'denominator': 'GDC production', 'source': 'Rej. Trends', 'exclusions': '-', 'owner': 'Quality', 'status': 'Agreed'}])
w('workbook_issues', ['issue', 'where', 'effect', 'ask'], [{'issue': 'Synthetic issue', 'where': 'Sheet', 'effect': 'None', 'ask': 'None'}])
w('sample_actions', ['action_id', 'issue', 'model', 'area', 'owner_role', 'opened', 'due', 'status', 'rate_before', 'rate_after', 'verification'], [{'action_id': 'A1', 'issue': 'Synthetic', 'model': 'ALPHA FR', 'area': 'GDC', 'owner_role': 'Engineer', 'opened': '2026-09-02', 'due': '2026-09-30', 'status': 'Open', 'rate_before': '0.02', 'rate_after': '', 'verification': '-'}])
w('sample_cells', ['study', 'model', 'machine', 'die_tool', 'shift', 'test', 'processed', 'rejected'], [{'study': 'Leak test', 'model': 'SPL RR LW', 'machine': 'M1', 'die_tool': 'S1', 'shift': 'A', 'test': 'First', 'processed': 1200, 'rejected': 12}])
w('sample_cost', ['model', 'customer', 'cast_cost', 'machining_add', 'pt_add', 'final_add', 'scrap_credit'], [{'model': 'ALPHA FR', 'customer': 'Bajaj', 'cast_cost': 500, 'machining_add': 100, 'pt_add': 50, 'final_add': 20, 'scrap_credit': 100}])
w('sample_rework_recovery', ['stage', 'category', 'reported_qty', 'unique_wheels', 'recovered', 'scrapped', 'minutes_per_attempt'], [{'stage': 'PT', 'category': 'Runout', 'reported_qty': 100, 'unique_wheels': 80, 'recovered': 70, 'scrapped': 5, 'minutes_per_attempt': 4}])
print('wrote', out)
