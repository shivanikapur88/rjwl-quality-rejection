#!/usr/bin/env python3
"""Synthetic analysis dataset for development, tests and screenshots (NOT plant data).

Builds a November-style bundle with the characteristics the plant described:
  * 27 Nov: a normal production day (reference workflow), with a 2-part MR difference between register and stage sheet;
  * 10, 15 and 22 Nov: confirmed no-casting days with machining activity;
  * 5 Nov: a register day with the GDC production count missing;
  * 28-30 Nov: awaiting register;
  * register CR including setting on 1-13 Nov, excluding it on 14-27 Nov, and an unresolved value on 20 Nov;
  * a Defect Summary "Bore B/H" heading that reads the warm-up total (differs from GDC Stage);
  * SPL air leakage found at PT and machining bearing bore oversize;
  * an air-leakage tracker with October-cast failures tested in November, a die whose Consolidate total balances while two
    failures sit on another casting date (the die ran on different machines on those dates), unknown machines, a test day
    with a run and no failures, a "not run" day and a day with no record;
  * rework with a cause that has exactly one operation;
  * casting WIP with machining drawing opening stock on no-casting days and one unexplained difference.

Writes <out>/synthetic-bundle.json and <out>/expected.json. The expected values are computed HERE, by the fixture's own arithmetic,
independently of the application's calculations.
"""
import json, sys, datetime as dt, os

OUT = sys.argv[1] if len(sys.argv) > 1 else '.'
D = lambda d: dt.date(2026, 11, d)
iso = lambda x: x.isoformat()
P_FROM, P_TO, THROUGH = D(1), D(30), D(27)
NO_CAST = {10, 15, 22}
MISSING_GDC = {5}
MODELS = ['SPL FR LW', 'SPL RR LW', 'AX-14', 'BZ-22', 'CQ-7']
BASE_CAST = {'SPL FR LW': 900, 'SPL RR LW': 860, 'AX-14': 1500, 'BZ-22': 1200}
GDC_DEFECTS = ['Bore B/H', 'Rim Non Filling', 'Cold Shot', 'Gas Block']

def cast(m, d):
    if d in NO_CAST: return 0
    if m == 'CQ-7': return 2 if d == 3 else 0          # a low-volume model: two wheels in the month
    return BASE_CAST[m] + (d % 5) * 10

def mach(m, d):
    if m == 'CQ-7': return 2 if d == 4 else 0
    return BASE_CAST[m] - 40 + (d % 3) * 15            # machining also runs on no-casting days (opening stock)

def warm(d): return 0 if d in NO_CAST else 40 + (d % 7) * 5            # 65 and 70 on some days (over 60)
def gdc_def(m, d, k):
    if d in NO_CAST or m == 'CQ-7': return 1 if (m == 'CQ-7' and d == 3 and k == 0) else 0
    return (d + k + len(m)) % 6 + (3 if k == 0 else 1)
def setting(d): return 0 if d in NO_CAST else 10 + d % 4
def mr_def(m, d, k):   # k=0 bearing bore oversize, k=1 tool mark
    if m == 'CQ-7': return 0
    return (d * (k + 2) + len(m)) % 5 + (2 if k == 0 else 1)
def pt_leak(m, d): return (d + len(m)) % 4 + 1 if m.startswith('SPL') else 0
def fin(m, d): return (d + len(m)) % 3 if m != 'CQ-7' else 0
def mcram(m, d): return 1 + d % 2 if m == 'AX-14' and d % 5 == 0 else 0     # CRAM found at machining (the workbook's "Machine shop CRAM")

register, stage, vols = [], [], []
exp_days = {}
for d in range(1, 31):
    day = D(d)
    for m in MODELS:
        if cast(m, d) or d not in NO_CAST and m != 'CQ-7': vols.append({'date': iso(day), 'model': m, 'basis': 'Cast', 'quantity': cast(m, d), 'sheet': 'Model-wise production'})
        if mach(m, d) or m != 'CQ-7': vols.append({'date': iso(day), 'model': m, 'basis': 'MachiningProcessed', 'quantity': mach(m, d), 'sheet': 'Model-wise production'})
        for k, name in enumerate(GDC_DEFECTS):
            q = gdc_def(m, d, k)
            if q: stage.append({'date': iso(day), 'model': m, 'stage': 'GDC', 'defect': name, 'defectClass': 'CastingDefect', 'quantity': q, 'sheet': 'GDC Stage'})
        for k, name in enumerate(['Bearing bore oversize', 'Tool mark']):
            q = mr_def(m, d, k)
            if q: stage.append({'date': iso(day), 'model': m, 'stage': 'MACHINING', 'defect': name, 'defectClass': 'MachiningDefect', 'quantity': q, 'sheet': 'Machining Stage'})
        q = pt_leak(m, d)
        if q: stage.append({'date': iso(day), 'model': m, 'stage': 'PT', 'defect': 'Air leakage', 'defectClass': 'Cram', 'quantity': q, 'sheet': 'PT Stage'})
        q = fin(m, d)
        if q: stage.append({'date': iso(day), 'model': m, 'stage': 'FINAL', 'defect': 'Dent', 'defectClass': 'Cram', 'quantity': q, 'sheet': 'Final Stage'})
        q = mcram(m, d)
        if q: stage.append({'date': iso(day), 'model': m, 'stage': 'MACHINING', 'defect': 'Blow hole after machining', 'defectClass': 'Cram', 'quantity': q, 'sheet': 'Machine shop CRAM'})
    if warm(d): stage.append({'date': iso(day), 'model': None, 'stage': 'GDC', 'defect': 'Warm-up shots', 'defectClass': 'WarmUp', 'quantity': warm(d), 'sheet': 'GDC Stage'})
    if setting(d): stage.append({'date': iso(day), 'model': None, 'stage': 'MACHINING', 'defect': 'Machine setting', 'defectClass': 'MachineSetting', 'quantity': setting(d), 'sheet': 'Machining Stage'})

    gdc = sum(cast(m, d) for m in MODELS)
    cdef = sum(gdc_def(m, d, k) for m in MODELS for k in range(4))
    mr = sum(mr_def(m, d, k) for m in MODELS for k in range(2))
    pt = sum(pt_leak(m, d) for m in MODELS); fn = sum(fin(m, d) for m in MODELS); mc = sum(mcram(m, d) for m in MODELS)
    base = warm(d) + cdef
    if d > THROUGH.day: continue                      # 28-30 Nov: awaiting register
    if d <= 13: cr_reg, rule, cr_eff = base + setting(d), 'AlreadyIncluded' if setting(d) else 'Matches', base + setting(d)
    elif d == 20: cr_reg, rule, cr_eff = base + 3, 'Unresolved', base + 3
    else: cr_reg, rule, cr_eff = base, 'SettingAdded' if setting(d) else 'Matches', base + setting(d)
    if d in NO_CAST: cr_reg, rule, cr_eff = 0, 'Matches', 0
    mr_reg = mr - 2 if d == 27 else mr
    gdc_reg = None if d in MISSING_GDC else gdc
    overall_reg = None if not gdc_reg else round((cr_reg + mr_reg + mc + pt + fn) / gdc_reg, 4)
    register.append({'date': iso(day), 'gdcProduction': gdc_reg, 'warmUp': warm(d), 'castingDefects': cdef, 'machineSetting': setting(d), 'crRegister': cr_reg,
                     'machiningProduction': sum(mach(m, d) for m in MODELS), 'mrRegister': mr_reg, 'cramMachining': mc, 'cramPt': pt, 'cramFinal': fn,
                     'overallRegister': overall_reg, 'noCastingConfirmed': d in NO_CAST, 'sheet': 'Daily'})
    exp_days[d] = {'gdc': gdc_reg, 'gdc_calc': gdc, 'warm': warm(d), 'cdef': cdef, 'setting': setting(d), 'cr_reg': cr_reg, 'cr_eff': cr_eff, 'rule': rule,
                   'cr_calc': warm(d) + cdef + setting(d), 'mr_reg': mr_reg, 'mr_calc': mr, 'mcram': mc, 'pt': pt, 'fin': fn, 'rejects': cr_eff + mr_reg + mc + pt + fn}

warm_total = sum(warm(d) for d in range(1, 31))
bore_gdc = sum(gdc_def(m, d, 0) for m in MODELS for d in range(1, 31))

# ---------------- rework ----------------
rework = []
for d in range(1, 28):
    for m in ['SPL FR LW', 'AX-14', 'BZ-22']:
        rework.append({'date': iso(D(d)), 'model': m, 'cause': 'Welding', 'operations': (d + len(m)) % 4 + 1, 'sheet': 'Rework'})
        rework.append({'date': iso(D(d)), 'model': m, 'cause': 'Runout', 'operations': (d * 2 + len(m)) % 3 + 1, 'sheet': 'Rework'})
    rework.append({'date': iso(D(d)), 'model': None, 'cause': 'Buffing', 'operations': d % 2 + 1, 'sheet': 'Rework'})
rework.append({'date': iso(D(12)), 'model': 'BZ-22', 'cause': 'Polish', 'operations': 1, 'sheet': 'Rework'})   # exactly one operation

# ---------------- casting WIP ----------------
wip, exp_wip = [], {}
for m in ['AX-14', 'BZ-22']:
    opening = 6000 if m == 'AX-14' else 4500
    for d in range(9, 17):
        c, t = cast(m, d), mach(m, d)
        adj = -5 if (m == 'AX-14' and d == 11) else 0
        closing = opening + c - t + adj
        reported = closing + (7 if (m == 'BZ-22' and d == 12) else 0)        # one unexplained difference
        wip.append({'date': iso(D(d)), 'model': m, 'opening': opening, 'cast': c, 'transferred': t, 'adjustments': adj, 'closingReported': reported,
                    'status': 'provisional', 'sheet': 'Casting WIP'})
        exp_wip[f'{m}|{d}'] = {'calc': closing, 'unexplained': reported - closing, 'noCast': c == 0}
        opening = reported

# ---------------- air-leakage tracker ----------------
LEAK_MODELS = ['SPL FR LW', 'SPL RR LW']; DIES = ['S1', 'S2', 'S3', 'S4', 'S5', 'S6']; MACH = ['M-01', 'M-02', 'M-03', 'M-04']
LAST_TEST = 23
daily, die_machine, cast_by_date, cast_by_die, test_days = [], [], [], [], []
def die_cast(m, die, d):   # wheels cast per die per day: the model's cast split evenly over six dies (remainder to S1)
    c = cast(m, d); share = c // 6
    return share + (c - share * 6 if die == 'S1' else 0)
for m in LEAK_MODELS:
    for d in range(1, 31):
        cast_by_date.append({'model': m, 'castingDate': iso(D(d)), 'cast': cast(m, d)})
    for i, die in enumerate(DIES):
        total = sum(die_cast(m, die, d) for d in range(1, 31))
        cast_by_die.append({'model': m, 'die': die, 'cast': total + (40 if die == 'S2' else 0), 'from': iso(P_FROM), 'to': iso(P_TO)})   # die matrix +40 on S2
        for d in range(1, 31):
            if d in NO_CAST: continue
            if (m, die) == ('SPL RR LW', 'S6') and d in (18, 19): continue   # no machine recorded: unknown machine
            mach_name = 'M-01' if (m, die, d) == ('SPL FR LW', 'S3', 6) else 'M-02' if (m, die, d) == ('SPL FR LW', 'S3', 13) else MACH[(i + d // 7) % 4]
            die_machine.append({'model': m, 'die': die, 'date': iso(D(d)), 'machine': mach_name})
    # failures: wheels cast on day c tested on day c + lag (lag 1-4); October-cast wheels tested 1-3 Nov
    for i, die in enumerate(DIES):
        for c in range(1, 31):
            if c in NO_CAST: continue
            f = (c + i + len(m)) % 3           # 0-2 failures per die and casting day
            if f == 0: continue
            lag = 1 + (c + i) % 4
            t = c + lag
            while t in (8, 11, 16): t += 1      # 8 Nov not run, 11 Nov run with no failures, 16 Nov no record
            if t > LAST_TEST: continue          # not tested yet
            daily.append({'testDate': iso(D(t)), 'model': m, 'die': die, 'castingDate': iso(D(c)), 'failures': f, 'sheet': f'Daily {t}'})
        oct_f = 1 if i % 2 == 0 else 0
        if oct_f: daily.append({'testDate': iso(D(1 + i % 3)), 'model': m, 'die': die, 'castingDate': iso(dt.date(2026, 10, 29 + i % 3)), 'failures': oct_f, 'sheet': f'Daily {1 + i % 3}'})
for t in range(1, LAST_TEST + 1):
    if t == 8: test_days.append({'testDate': iso(D(t)), 'model': None, 'status': 'NotRun'})
    elif t == 16: continue                          # no record
    else: test_days.append({'testDate': iso(D(t)), 'model': None, 'status': 'Run'})
# Consolidate: the daily sheets summed by (model, die, casting date), with the balanced-but-wrong case: two failures of SPL FR LW die S3
# moved from casting date 6 Nov to 13 Nov (die total unchanged; the die ran on M-01 on 6 Nov and on M-02 on 13 Nov).
cons = {}
for r in daily:
    k = (r['model'], r['die'], r['castingDate']); cons[k] = cons.get(k, 0) + r['failures']
k5, k12 = ('SPL FR LW', 'S3', iso(D(6))), ('SPL FR LW', 'S3', iso(D(13)))
assert cons.get(k5, 0) >= 2, cons.get(k5)
cons[k5] -= 2; cons[k12] = cons.get(k12, 0) + 2
consolidate = [{'model': k[0], 'die': k[1], 'castingDate': k[2], 'failures': v} for k, v in sorted(cons.items()) if v]

bundle = {
    'source': 'SYNTHETIC November-style workbook (development fixture, not plant data)', 'periodFrom': iso(P_FROM), 'periodTo': iso(P_TO), 'dataThrough': iso(THROUGH),
    'shopCodes': ['GDC', 'CNC', 'PRE', 'FINAL'], 'inventoryStatus': 'provisional',
    'register': register, 'stageDefects': stage, 'volumes': vols,
    'defectSummary': [{'heading': 'Bore B/H', 'quantity': warm_total, 'sheet': 'Defect Sum'}],
    'rework': rework, 'wip': wip,
    'leak': {'models': LEAK_MODELS, 'consolidate': consolidate, 'daily': daily, 'castByDie': cast_by_die, 'castByDate': cast_by_date,
             'dieMachine': die_machine, 'testDays': test_days, 'tested': []},
}

# ---------------- expected values (fixture arithmetic) ----------------
reg_days = [d for d in exp_days]
counted = [d for d in reg_days if exp_days[d]['gdc'] is not None]
num = sum(exp_days[d]['rejects'] for d in counted); den = sum(exp_days[d]['gdc'] for d in counted)
fr = 'SPL FR LW'
fr_daily = [r for r in daily if r['model'] == fr]
nov = lambda s: s.startswith('2026-11')
cohort = [r for r in fr_daily if nov(r['castingDate'])]
die_exp = {}
for die in DIES:
    f = sum(r['failures'] for r in cohort if r['die'] == die)
    c = next(x['cast'] for x in cast_by_die if x['model'] == fr and x['die'] == die)
    die_exp[die] = {'failures': f, 'cast': c, 'per100': round(100 * f / c, 4)}
unknown_rr = sum(r['failures'] for r in daily if r['model'] == 'SPL RR LW' and r['die'] == 'S6' and r['castingDate'] in (iso(D(18)), iso(D(19))))
expected = {
    'day27': exp_days[27], 'day10': exp_days[10], 'day15': exp_days[15], 'day22': exp_days[22], 'day20': exp_days[20], 'day5': exp_days[5], 'day14': exp_days[14],
    'period': {'numerator': num, 'denominator': den, 'overall': num / den, 'noCastingRejects': sum(exp_days[d]['rejects'] for d in NO_CAST),
               'missingCountRejects': sum(exp_days[d]['rejects'] for d in MISSING_GDC), 'awaiting': [iso(D(d)) for d in (28, 29, 30)]},
    'castingLoss': {'warm': sum(exp_days[d]['warm'] for d in reg_days), 'cdef': sum(exp_days[d]['cdef'] for d in reg_days),
                    'setting': sum(exp_days[d]['setting'] for d in reg_days), 'cr': sum(exp_days[d]['cr_eff'] for d in reg_days),
                    'settingAdded': sum(exp_days[d]['setting'] for d in reg_days if exp_days[d]['rule'] == 'SettingAdded'), 'unresolvedDays': 1,
                    'daysOverWarmUp': sum(1 for d in reg_days if exp_days[d]['warm'] > 60),
                    'unresolvedAdjustment': sum(exp_days[d]['cr_eff'] - (exp_days[d]['warm'] + exp_days[d]['cdef'] + exp_days[d]['setting']) for d in reg_days if exp_days[d]['rule'] == 'Unresolved'),
                    'crInRate': sum(exp_days[d]['cr_eff'] for d in reg_days if exp_days[d]['gdc'] is not None)},
    'boreSummary': {'summary': warm_total, 'gdcStage': bore_gdc},
    'leakFR': {'cohortFailures': sum(r['failures'] for r in cohort), 'testPeriodFailures': sum(r['failures'] for r in fr_daily),
               'octoberCast': sum(r['failures'] for r in fr_daily if not nov(r['castingDate'])), 'lastTest': iso(D(LAST_TEST)), 'dies': die_exp,
               'castByDie': sum(x['cast'] for x in cast_by_die if x['model'] == fr), 'castByDate': sum(cast(fr, d) for d in range(1, 31)),
               'mismatches': [{'die': 'S3', 'castingDate': iso(D(6)), 'consolidate': cons[k5], 'daily': cons[k5] + 2}, {'die': 'S3', 'castingDate': iso(D(13)), 'consolidate': cons[k12], 'daily': cons[k12] - 2}],
               'suppressedDie': 'S3', 'suppressedMachines': ['M-01', 'M-02'],
               'castByDateToLastTest': sum(cast(fr, d) for d in range(1, LAST_TEST + 1)),
               'untestedShareOfDieCast': sum(cast(fr, d) for d in range(LAST_TEST + 1, 31)) / sum(cast(fr, d) for d in range(1, 31))},
    'leakRR': {'unknownMachineFailures': unknown_rr},
    'rework': {'total': sum(r['operations'] for r in rework if r['date'] <= iso(P_TO)), 'polish': 1,
               'welding': sum(r['operations'] for r in rework if r['cause'] == 'Welding'), 'noModel': sum(r['operations'] for r in rework if r['model'] is None)},
    'wip': exp_wip,
    'modelDefect': {'cq7': {'rejected': 1, 'cast': 2}, 'splAirLeakFR': sum(pt_leak(fr, d) for d in range(1, 31)), 'bearingBoreAX14': sum(mr_def('AX-14', d, 0) for d in range(1, 31)),
                    'machAX14': sum(mach('AX-14', d) for d in range(1, 31))},
}
os.makedirs(OUT, exist_ok=True)
json.dump(bundle, open(os.path.join(OUT, 'synthetic-bundle.json'), 'w'), indent=1)
json.dump(expected, open(os.path.join(OUT, 'expected.json'), 'w'), indent=1)
print('rows', {k: len(v) for k, v in bundle.items() if isinstance(v, list)}, 'leak.daily', len(daily), 'overall', round(num / den, 5))
