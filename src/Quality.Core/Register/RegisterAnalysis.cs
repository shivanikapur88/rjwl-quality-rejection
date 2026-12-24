using Quality.Core.Analysis;

namespace Quality.Core.Register;

/// <summary>
/// Stage B3: the register month as the app's analysis dataset (the Analysis screens and the Overview card), so the in-app
/// analysis can be fed from approved register entries instead of an uploaded workbook. The same month and days as the DPR
/// export (<see cref="RegisterDpr.Build"/>): only days whose shifts are all closed or confirmed as not worked. Published through
/// the existing administrator publish (dry run first), which validates the bundle completely before it becomes visible.
/// </summary>
public static class RegisterAnalysis
{
    public const string RegisterSheet = "Register", Stage = "Register stage entries", Rework = "Register rework";

    // The existing analysis store uses 32-bit quantities. Check totals before conversion.
    public static bool FitsAnalysis(DprMonth m) =>
        m.Days.Sum(d => d.GdcProduction ?? 0) <= int.MaxValue &&
        m.Days.Sum(d => d.MachiningProduction ?? 0) <= int.MaxValue &&
        m.Rows.Where(r => r.Sheet is DprSheets.Gdc or DprSheets.Mr).GroupBy(r => r.Sheet)
            .All(g => g.Sum(r => r.Processed ?? 0) <= int.MaxValue);

    public static AnalysisBundle Bundle(DprMonth m, IReadOnlyList<string> shopCodes, string source)
    {
        var register = m.Days.Select(d => new RegisterDay
        {
            Date = d.Date, GdcProduction = checked((int?)d.GdcProduction), WarmUp = d.WarmUp, CastingDefects = d.CastingDefects, MachineSetting = d.MachineSetting,
            CrRegister = d.Cr, MachiningProduction = checked((int?)d.MachiningProduction), MrRegister = d.Mr, CramMachining = d.CramMachining, CramPt = d.CramPt, CramFinal = d.CramFinal,
            NoCastingConfirmed = d.GdcProduction == 0, CastingCountWithoutNumber = m.CastingWithoutNumber.Contains(d.Date), Sheet = RegisterSheet,
        }).ToList();
        var defects = new List<StageDefectRow>(); var volumes = new List<VolumeRow>();
        foreach (var r in m.Rows)
        {
            var (stage, cls) = r.Sheet switch
            {
                DprSheets.Gdc => (AnalysisStages.Gdc, DefectClasses.CastingDefect),
                DprSheets.Mr => (AnalysisStages.Machining, DefectClasses.MachiningDefect),
                DprSheets.CramMc => (AnalysisStages.Machining, DefectClasses.Cram),
                DprSheets.Pt => (AnalysisStages.Pt, DefectClasses.Cram),
                _ => (AnalysisStages.Final, DefectClasses.Cram),
            };
            var model = r.Model == RegisterDpr.NoModel ? null : r.Model;
            foreach (var (defect, q) in r.Defects.Where(x => x.Value > 0).OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                // R125: a casting defect found at Post Operations is on the GDC Stage sheet, but it was not found at GDC
                var later = r.PostOps.GetValueOrDefault(defect);
                if (q > later) defects.Add(new StageDefectRow { Date = r.Date, Model = model, Stage = stage, Defect = defect, DefectClass = cls, Quantity = q - later, Sheet = Stage });
                if (later > 0) defects.Add(new StageDefectRow { Date = r.Date, Model = model, Stage = AnalysisStages.PostOps, Defect = defect, DefectClass = cls, Quantity = later, Sheet = Stage });
            }
            if (r.WarmUp > 0) defects.Add(new StageDefectRow { Date = r.Date, Model = model, Stage = AnalysisStages.Gdc, Defect = "Warm-up shots", DefectClass = DefectClasses.WarmUp, Quantity = r.WarmUp, Sheet = Stage });
            if (r.Setting > 0) defects.Add(new StageDefectRow { Date = r.Date, Model = model, Stage = AnalysisStages.Machining, Defect = "Machine setting", DefectClass = DefectClasses.MachineSetting, Quantity = r.Setting, Sheet = Stage });
            // volumes: wheels cast (GDC), and machining pieces NET of setting (as the register and "Rej. Trends" count them)
            if (r.Sheet == DprSheets.Gdc && r.Processed is long cast)
                volumes.Add(new VolumeRow { Date = r.Date, Model = model, Basis = VolumeBases.Cast, Quantity = checked((int)cast), Sheet = Stage });
            if (r.Sheet == DprSheets.Mr && r.Processed is long received)
                volumes.Add(new VolumeRow { Date = r.Date, Model = model, Basis = VolumeBases.MachiningProcessed, Quantity = checked((int)Math.Max(0, received - r.Setting)), Sheet = Stage });
        }
        var rework = m.Rework.Where(x => x.Operations > 0).Select(x => new ReworkRow { Date = x.Date, Model = null, Cause = x.Key, Operations = x.Operations, Sheet = Rework }).ToList();
        return new AnalysisBundle
        {
            Source = source, Calculation = AnalysisBundle.Confirmed, PeriodFrom = m.First, PeriodTo = m.Last, DataThrough = m.Days.Count == 0 ? m.First : m.Days.Max(d => d.Date),
            ShopCodes = shopCodes, Register = register, StageDefects = defects, Volumes = volumes, Rework = rework,
        };
    }
}
