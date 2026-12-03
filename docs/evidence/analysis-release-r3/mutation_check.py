import subprocess, sys, os, re
R='<scratch>/mutAN3'
C=R+'/src/Quality.Core/Analysis/AnalysisCalculator.cs'; V=R+'/src/Quality.Core/Analysis/AnalysisService.cs'; M=R+'/src/Quality.Mobile.Core/ViewModels/RoundTwoViewModels.cs'
G=[
 ('G3 tracker keys include casting date', C, 'var cons = t.Consolidate.GroupBy(r => (M: K(r.Model), Die: K(r.Die), r.CastingDate))', 'var cons = t.Daily.GroupBy(r => (M: K(r.Model), Die: K(r.Die), r.CastingDate))'),
 ('G4 cohort numerator excludes earlier-cast wheels', C, 'var cohortRows = daily.Where(r => In(r.CastingDate, cf, ct)).ToList();', 'var cohortRows = daily.ToList();'),
 ('G5 missing denominator is no rate (not 0%)', C, 'double? rate = den is > 0 ? (double)covered / den.Value : null;', 'double? rate = den is > 0 ? (double)covered / den.Value : 0;'),
 ('G6 supervisor needs every dataset shop', V, 'if (outside.Count > 0) return', 'if (outside.Count > 99) return'),
 ('G7 suppression when dates ran on different machines', C, 'if (named.Count > 1 || machines.Any(m => m is null))', 'if (named.Count > 99)'),
 ('G8 no-casting day is neutral 0% display', C, 'days.Add(new ReconDayDto(d, "NoCasting", "No casting", 0, rej, 0, "neutral"))', 'days.Add(new ReconDayDto(d, "Normal", "Production day", 0, rej, null, "good"))'),
 ('G9 app: another day clears the register comparison', M, 'if (_day != day) ResetRegister();', ''),
 ('G10 validation before publication', V, 'if (problems.Count > 0 || req!.DryRun)', 'if (req!.DryRun)'),
 ('G13 null tables are listed problems', V, 'if (nulls.Count > 0) { foreach', 'if (nulls.Count > 99) { foreach'),
 ('G14 stage filter gives no false 0% for another stage', C, 'var gdcIn = stage is null || stage == AnalysisStages.Gdc;', 'var gdcIn = true;'),
 ('G15 unknown shop codes refused at publication', V, "foreach (var c in codes.Where(c => !string.IsNullOrWhiteSpace(c) && !known.Contains(c.Trim())))", "foreach (var c in codes.Where(c => false))"),
 ('G18 a die without test evidence has no rate', C, 'dieRates && match is { Cast: > 0 } ? 100.0', 'match is { Cast: > 0 } ? 100.0'),
 ('G19 zero-operation rework rows refused', V, 'if (r.Operations == 0) Bad(', 'if (r.Operations == -1) Bad('),
 ('G20 WIP null adjustment is an assumption', C, 'var assumed = calc is not null && w.Adjustments is null;', 'var assumed = false;'),
 ('G1 exact-match CR rule (setting added only when register = warm-up + defects)', C, 'else if (reg == b0) { cr = reg + st; rule = "SettingAdded"; }', 'else if (reg == b0) { cr = reg; rule = "SettingAdded"; }'),
 ('G2 a day with a missing GDC count stays out of the period rate', C, '                missingRej += f.KnownRejects; missingDays.Add(d);\n', '                missingRej += f.KnownRejects; missingDays.Add(d); if (f.Complete) { cr += f.Cr!.Value; mr += f.Mr!.Value; cram += f.Cram!.Value; }\n'),
 ('G11b leak headline uses evidenced casting dates only', C, 'var rateDates = castByDate.Where(kv => evidenced.Contains(kv.Key)).ToList();', 'var rateDates = castByDate.Where(kv => kv.Key <= ct).ToList();'),
 ('G12 casting loss states the unresolved adjustment', C, 'var adjustment = days.Where(d => d.Rule == "Unresolved")', 'var adjustment = days.Where(d => false)'),
 ('G16 CRAM found at machining is counted', C, 'var cm = r.CramMachining ?? SheetFigure(b, d, CramRows(AnalysisStages.Machining));', 'int? cm = 0;'),
 ('G17 a day without MR data is never complete', C, 'if (mr is null) missing.Add("MR");', ''),
 ('G21 rework minutes include every attempt, any date', C, 'var attempts = b.Rework.Where(r => r.WheelId is not null && recoveredWheels.Contains(r.WheelId)).ToList();', 'var attempts = rows.Where(r => r.WheelId is not null && recoveredWheels.Contains(r.WheelId)).ToList();'),
 ('G22 CR rate leaves out days without CR data', C, 'var crDays = reg.Where(r => RateDay(r) && res[r.Date].Cr is not null)', 'var crDays = reg.Where(r => RateDay(r))'),
 ('G23 rate numerator uses matching dates only', C, 'var covered = den is null ? 0 : g.Where(r => dates.Contains(r.Date)).Sum(r => r.Quantity);', 'var covered = den is null ? 0 : g.Sum(r => r.Quantity);'),
 ('G24 stage sheet coverage: a covered date with no rows is zero', C, 'return d >= rows.Min(x => x.Date) && d <= rows.Max(x => x.Date) ? 0 : null;', 'return null;'),
 ('G25 each CRAM stage needs its own source (one stage never completes CRAM)', C, 'if (cramGap.Count == 3) missing.Add("CRAM"); else if (cramGap.Count > 0)', 'if (cramGap.Count == 3) missing.Add("CRAM"); else if (cramGap.Count > 2)'),
 ('G26 GDC Stage covered zero wins over the register casting defects', C, 'var defects = SheetFigure(b, d, CastingDefectRows) ?? r.CastingDefects;', 'var defects = r.CastingDefects ?? SheetFigure(b, d, CastingDefectRows);'),
 ('G27 register-only CR parts give a known CR', C, 'if (warm is int w && defects is int df && setting is int st)', 'if (warm is int w && defects is int df && setting is int st && SheetFigure(b, d, CastingDefectRows) is not null)'),
 ('G28 warm-up share needs a recorded warm-up count', C, 'double? share = r.GdcProduction is > 0 && f.WarmUp is int w ? (double)w / r.GdcProduction.Value : null;', 'double? share = r.GdcProduction is > 0 ? (double)(f.WarmUp ?? 0) / r.GdcProduction.Value : null;'),
 ('G29 a zero-failure row is not test evidence', C, 'var failDates = modelDaily.Where(r => r.Failures > 0).Select(r => r.TestDate).ToHashSet();', 'var failDates = modelDaily.Select(r => r.TestDate).ToHashSet();'),
 ('G30 follow-up window is the measured p90 lag', C, 'var provisionalDays = p90 ?? 3;', 'var provisionalDays = Math.Max(1, p90 ?? 3);'),
 ('G31 dies reference uses the counted dies only', C, 'int? allDiesFailures = allDiesCast is null ? null : cohortFound.Where(r => matrixDies.Contains(r.Die.Trim())).Sum(r => r.Failures);', 'int? allDiesFailures = allDiesCast is null ? null : cohortFound.Sum(r => r.Failures);'),
 ('G32 no comparable dates means no rate', C, 'long? den = total0 is null ? null : dates.Count == 0 ? null : VolOn(g.Key.Model!, basis, dates);', 'long? den = total0 is null ? null : vols.Where(v => v.Basis == basis && Same(v.Model, g.Key.Model)).Sum(v => (long)v.Quantity);'),
 ('G33 rework uses one complete denominator', C, 'if (machVols.Count > 0 && Uncovered(machVols, allOpsByDate) == 0 && regMach.Keys.All(machVols.ContainsKey))', 'if (machVols.Count > 0)'),
 ('G34 repeats count operations per wheel and cause', C, '.Where(g => g.Sum(r => r.Operations) > 1)', '.Where(g => g.Count() > 1)'),
 ('G35 an unconfirmed zero stays out of the period', C, 'if (UnconfirmedZero(r)) { zeroDays.Add(d);', 'if (false) { zeroDays.Add(d);'),
 ('G36 a sheet is one stage and class in Model & Defect', C, 'var keys = g.Select(r => (r.Stage, r.DefectClass)).Distinct().ToList();', 'var keys = spans.Keys.Where(k => k.Stage == g.Key.Stage).ToList();'),
 ('G37 no rate when every reject is on a date without a count', C, 'if (den is > 0 && covered == 0 && qty > 0) {', 'if (false) {'),
 ('G38 die rates withheld when half the cohort is untested', C, 'var dieRates = anyEvidence && untestedShare < 0.5;', 'var dieRates = anyEvidence;'),
 ('G39 a die view uses the model lag', C, 'var lags = modelDaily.Where(r => In(r.CastingDate, cf, ct)).Select(', 'var lags = cohortRows.Select('),
 ('G40 the app clears the old day register comparison on rollover', M, 'if (_day != _today) ResetRegister();', ''),
]
env=dict(os.environ, PATH='/root/.dotnet:'+os.environ['PATH'], DOTNET_ROOT='/root/.dotnet')
def run():
    b=subprocess.run(['dotnet','build',R+'/src/Quality.Tests.Unit','-nologo','-v','q'],capture_output=True,text=True,env=env)
    if b.returncode: return 'BUILD FAIL '+b.stdout[-300:]
    t=subprocess.run(['dotnet','test','--project',R+'/src/Quality.Tests.Unit','--no-build','--','--filter-class','*AnalysisReleaseTests','--filter-class','*MobileViewModelTests','--filter-class','*MobileAnalysisReleaseTests'],capture_output=True,text=True,env=env)
    fails=re.findall(r'^failed (\S+)',t.stdout,re.M); tot=re.search(r'total: (\d+)',t.stdout)
    return f'{len(fails)} failed of {tot.group(1) if tot else "?"}: '+', '.join(f.split('.')[-1] for f in fails[:4])
out=['control (unmutated): '+run()]
for name,f,a,b in G:
    s=open(f).read(); assert s.count(a)==1,(name,s.count(a))
    open(f,'w').write(s.replace(a,b)); r=run(); open(f,'w').write(s)
    out.append(f'{name}: '+('DETECTED ' if not r.startswith('0 failed') else 'NOT DETECTED ')+r)
    print(out[-1], flush=True)
open('<scratch>/mutation_analysis_r3.txt','w').write('\n'.join(out)+'\n')
print(out[0])
