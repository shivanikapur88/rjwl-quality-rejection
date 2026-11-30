import subprocess, sys, os, re
R='<scratch>/mutAN'
C=R+'/src/Quality.Core/Analysis/AnalysisCalculator.cs'; V=R+'/src/Quality.Core/Analysis/AnalysisService.cs'; M=R+'/src/Quality.Mobile.Core/ViewModels/RoundTwoViewModels.cs'
G=[
 ('G1 exact-match CR rule (setting always added)', C, 'if (reg == b0 + setting) return new CrParts(warm, defects, setting, reg, reg, setting == 0 ? "Matches" : "AlreadyIncluded");', ''),
 ('G2 missing GDC count left out of the period rate', C, '                missingRej += rej; missingDays.Add(d);\n', '                missingRej += rej; missingDays.Add(d); cr += p.Cr; mr += m; cram += c;\n'),
 ('G3 tracker keys include casting date', C, 'var cons = t.Consolidate.GroupBy(r => (M: K(r.Model), Die: K(r.Die), r.CastingDate))', 'var cons = t.Daily.GroupBy(r => (M: K(r.Model), Die: K(r.Die), r.CastingDate))'),
 ('G4 cohort numerator excludes earlier-cast wheels', C, 'var cohortRows = daily.Where(r => In(r.CastingDate, cf, ct)).ToList();', 'var cohortRows = daily.ToList();'),
 ('G5 missing denominator is no rate (not 0%)', C, 'double? rate = den is > 0 ? (double)covered / den.Value : null;', 'double? rate = den is > 0 ? (double)covered / den.Value : 0;'),
 ('G6 supervisor needs every dataset shop', V, 'if (outside.Count > 0) return', 'if (outside.Count > 99) return'),
 ('G7 suppression when dates ran on different machines', C, 'if (named.Count > 1 || machines.Any(m => m is null))', 'if (named.Count > 99)'),
 ('G8 no-casting day is neutral 0% display', C, 'days.Add(new ReconDayDto(d, "NoCasting", "No casting", 0, rej, 0, "neutral"))', 'days.Add(new ReconDayDto(d, "Normal", "Production day", 0, rej, null, "good"))'),
 ('G9 app: another day clears the register comparison', M, 'if (_day != day) ResetRegister();', ''),
 ('G10 validation before publication', V, 'if (problems.Count > 0 || req!.DryRun)', 'if (req!.DryRun)'),
('G11 leak headline leaves out wheels cast after the last test', C, 'var rateTo = lastTest is null || lastTest > ct ? ct : lastTest.Value;', 'var rateTo = ct;'),
 ('G12 casting loss states the unresolved adjustment', C, '            cr - parts, crCounted,', '            0, crCounted,'),
 ('G13 null tables are listed problems', V, 'if (nulls.Count > 0) { foreach', 'if (nulls.Count > 99) { foreach'),
 ('G14 stage filter gives no false 0% for another stage', C, 'var gdcIn = stage is null || stage == AnalysisStages.Gdc;', 'var gdcIn = true;'),
 ('G15 unknown shop codes refused at publication', V, "foreach (var c in codes.Where(c => !string.IsNullOrWhiteSpace(c) && !known.Contains(c.Trim())))", "foreach (var c in codes.Where(c => false))"),
 ('G16 CRAM found at machining is counted', C, 'private static int Cram(AnalysisBundle b, RegisterDay r) => (r.CramMachining ?? CramAt(b, r.Date, AnalysisStages.Machining))', 'private static int Cram(AnalysisBundle b, RegisterDay r) => (0)'),
 ('G17 a day without MR data is never a 0% day', C, 'if (r.MrRegister is null && !Covers(b, r.Date, x => x.DefectClass == DefectClasses.MachiningDefect)) missing.Add("MR");', ''),
 ('G18 a die without test evidence has no rate', C, 'anyEvidence && match is { Cast: > 0 } ? 100.0', 'match is { Cast: > 0 } ? 100.0'),
 ('G19 zero-operation rework rows refused', V, 'if (r.Operations == 0) Bad(', 'if (r.Operations == -1) Bad('),
 ('G20 WIP null adjustment is an assumption', C, 'var assumed = calc is not null && w.Adjustments is null;', 'var assumed = false;'),
 ('G21 rework minutes sum every attempt on recovered wheels', C, 'var attempts = all.Where(r => r.WheelId is not null && recoveredWheels.Contains(r.WheelId)).ToList();', 'var attempts = rows.Where(r => r.Recovered == true).ToList();'),
 ('G22 CR rate leaves out days without CR data', C, 'var crDays = reg.Where(r => r.GdcProduction is not null && !MissingRejectionData(b, r).Contains("CR"))', 'var crDays = reg.Where(r => r.GdcProduction is not null)'),
 ('G23 rate numerator uses matching dates only', C, 'var covered = den is null ? 0 : g.Where(r => Dates(g.Key.Model, basis).Contains(r.Date)).Sum(r => r.Quantity);', 'var covered = den is null ? 0 : qty;'),
 ('G24 stage sheet coverage: a covered date with no rows is zero', C, 'return rows.Count > 0 && d >= rows.Min(x => x.Date) && d <= rows.Max(x => x.Date);', 'return rows.Any(x => x.Date == d);'),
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
open('<scratch>/mutation_analysis_r2.txt','w').write('\n'.join(out)+'\n')
print(out[0])
