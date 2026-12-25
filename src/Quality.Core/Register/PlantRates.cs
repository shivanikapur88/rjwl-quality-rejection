namespace Quality.Core.Register;

/// <summary>
/// R127. The plant's confirmed stage-wise rejection calculation, in one place. Every surface that states an official figure (management
/// report, period figures, DPR export, die-wise sheet, workbook, screen) takes its quantities and rates from here.
/// <list type="bullet">
/// <item>A. GDC rejection = casting defects + warm-up, over casting production.</item>
/// <item>B. Consolidated CR = GDC rejection + Post Operations rejection, over casting production.</item>
/// <item>C. Actual MR = machining rejection including setting − setting, over actual machining production (gross − setting).
///   A register MR booking never contains setting, so nothing is taken from it again. A historical net count is used as it stands.</item>
/// <item>D. Overall CRAM = CRAM found at machining + PT + FI, over actual machining production. MR is not deducted from it.</item>
/// <item>E. Plant rejection = consolidated CR + actual MR + overall CRAM, over casting production.</item>
/// </list>
/// Percentages are never added or averaged. A missing count stays missing: no rate, never 0%. Rounding is for presentation only.
/// </summary>
public static class PlantRates
{
    public const string GdcRejection = "GDC", PostOperations = "PO", ConsolidatedCr = "CR", ActualMr = "MR", MachiningCram = "MC CRAM",
        PreTreatment = "PT", Final = "FI", OverallCram = "CRAM", PlantRejection = "OVERALL";
    public const string OnCasting = "Casting production", OnMachining = "Actual machining production";

    /// <summary>One rate with everything it was made from. <see cref="Fraction"/> is exact; <see cref="Percent"/> is for display.</summary>
    public sealed record Rate(string Key, string Measure, long Rejects, long? Production, string Basis, string Calculation)
    {
        public decimal? Fraction => PlantRates.Fraction(Rejects, Production);
        public decimal? Percent => PlantRates.Percent(Rejects, Production);
    }

    public static decimal? Fraction(long rejects, long? production) => production > 0 ? (decimal)rejects / production.Value : null;
    public static decimal? Percent(long rejects, long? production) => production > 0 ? Math.Round(100m * rejects / production.Value, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>The quantities of any set of facts. Null production means that no usable count was recorded.</summary>
    public sealed record Quantities(long? Casting, long CastingDefects, long WarmUp, long PostOps, long? Gross, long Setting, long? Machining,
        long Mr, long McCram, long Pt, long Fi, ProductionRules.Basis CastingBasis, ProductionRules.Basis MachiningBasis)
    {
        public long Gdc => CastingDefects + WarmUp;
        public long Cr => Gdc + PostOps;
        public long MrWithSetting => Mr + Setting;
        public long Cram => McCram + Pt + Fi;
        public long Plant => Cr + Mr + Cram;

        public IReadOnlyList<Rate> Rates() => [Of(GdcRejection), Of(PostOperations), Of(ConsolidatedCr), Of(ActualMr), Of(MachiningCram), Of(PreTreatment), Of(Final), Of(OverallCram), Of(PlantRejection)];
        // R128: a replay of thousands of approvals asks for two rates of each; it no longer makes all nine
        public Rate Of(string key) => key switch
        {
            GdcRejection => new(key, "GDC rejection", Gdc, Casting, OnCasting, "Casting defects + warm-up"),
            PostOperations => new(key, "Post Operations rejection", PostOps, Casting, OnCasting, "Rejects found at Post Operations"),
            ConsolidatedCr => new(key, "Consolidated CR", Cr, Casting, OnCasting, "GDC rejection + Post Operations rejection"),
            ActualMr => new(key, "Actual MR", Mr, Machining, OnMachining, "MR including setting − setting"),
            MachiningCram => new(key, "Machine Shop CRAM", McCram, Machining, OnMachining, "CRAM found at machining"),
            PreTreatment => new(key, "PT rejection", Pt, Machining, OnMachining, "CRAM found at PT"),
            Final => new(key, "FI rejection", Fi, Machining, OnMachining, "CRAM found at FI"),
            OverallCram => new(key, "Overall CRAM", Cram, Machining, OnMachining, "Machine Shop CRAM + PT + FI"),
            PlantRejection => new(key, "Plant rejection", Plant, Casting, OnCasting, "Consolidated CR + actual MR + overall CRAM"),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown rate."),
        };
    }

    /// <summary>Adds facts one at a time and can take one back, so that a report can replay approvals without starting again.
    /// The result does not depend on the order.</summary>
    public sealed class Tally
    {
        private sealed class Count
        {
            private long _rows, _blank, _gross, _historical, _input;
            public void Add(RegisterPayload p, int sign)
            {
                _rows += sign;
                if (p.Produced is not int n) { _blank += sign; return; }
                _input += sign * (long)n;
                if (n == 0) return;
                if (p.GrossMachining == true) _gross += sign; else _historical += sign;
            }
            // As ProductionRules.Classify, from counters
            public ProductionRules.Basis Basis => _rows == 0 || _blank > 0 ? ProductionRules.Basis.Missing : _gross > 0 && _historical > 0 ? ProductionRules.Basis.Mixed :
                _gross > 0 ? ProductionRules.Basis.Gross : _historical > 0 ? ProductionRules.Basis.Historical : ProductionRules.Basis.Idle;
            public long Input => _input;
        }
        private readonly Count _casting = new(), _machining = new();
        private long _defects, _warm, _po, _setting, _mr, _mc, _pt, _fi;

        /// <param name="stage">the stage of a production count (its station's stage, or its shop's); a rejection states its own</param>
        public void Add(PostedFact f, string? stage, int sign = 1)
        {
            var p = f.Payload;
            if (f.Kind == RegisterKinds.Production)
            {
                if (p.ProductionStage != null) return;   // recorded throughput of a later stage is no denominator
                if (stage == Stages.Gdc) _casting.Add(p, sign); else if (stage == Stages.Machining) _machining.Add(p, sign);
                return;
            }
            if (f.Kind != RegisterKinds.Rejection) return;   // rework is counted in operations, never as rejected wheels
            var n = sign * (long)(p.Quantity ?? 0);
            switch (p.Category)
            {
                case RejectCategory.WarmUp: _warm += n; break;
                case RejectCategory.Casting: if (p.DetectionStage == Stages.PostOps) _po += n; else _defects += n; break;
                case RejectCategory.Setting: _setting += n; break;
                case RejectCategory.MR: _mr += n; break;
                case RejectCategory.CRAM: if (p.DetectionStage == Stages.PreTreatment) _pt += n; else if (p.DetectionStage == Stages.Final) _fi += n; else _mc += n; break;
            }
        }

        public Quantities Result()
        {
            var machined = _machining.Basis;
            return new(ProductionRules.Actual(_casting.Basis, _casting.Input, 0), _defects, _warm, _po,
                machined is ProductionRules.Basis.Gross or ProductionRules.Basis.Idle ? _machining.Input : null, _setting,
                ProductionRules.Actual(machined, _machining.Input, _setting), _mr, _mc, _pt, _fi, _casting.Basis, machined);
        }
    }

    public static Quantities Of(IEnumerable<PostedFact> facts, Func<PostedFact, string?> stage)
    {
        var tally = new Tally();
        foreach (var f in facts) tally.Add(f, stage(f));
        return tally.Result();
    }
}
