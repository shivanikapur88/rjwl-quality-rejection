namespace Quality.Core.Register;

public sealed record ReportHold(DateOnly Day, string Shift, string Station, DateTime Created, DateTime? Resolved,
    DateTime? Closed, Guid? Booking, Guid? Effective, int? Version);

public sealed partial record ManagementReport
{
    internal static DateOnly YearStart(DateOnly day) => day.Year == 1 && day.Month < 4 ? DateOnly.MinValue :
        new(day.Month < 4 ? day.Year - 1 : day.Year, 4, 1);

    private ManagementTable Section(string name) => Tables.Single(t => t.Name == name);

    private void Analytics(DateOnly first, DateOnly through, IReadOnlyList<PostedFact> current,
        IReadOnlyList<PostedFact> previous, IReadOnlyList<PostedFact> history, IReadOnlyList<Submission> records,
        Func<PostedFact,string> machine, Func<int,string> model, Func<PostedFact,string> defect,
        Func<IEnumerable<PostedFact>,object?[]> figures, string[] measures, decimal? target, bool confirmedRules, DateOnly start, IReadOnlyList<PostedFact> reworkFacts)
    {
        ManagementTable Add(string title, params string[] columns)
        {
            var table = new ManagementTable(title, columns, []);
            Tables.Add(table);
            return table;
        }
        static bool Basis(PostedFact f) => f.Kind == RegisterKinds.Production ||
            (f.Kind == RegisterKinds.Rejection && f.Payload.DetectionStage == Stages.Machining &&
             f.Payload.Category is RejectCategory.MR or RejectCategory.Setting);
        static bool Mr(PostedFact f) => Basis(f) && f.Kind == RegisterKinds.Rejection && f.Payload.Category == RejectCategory.MR;
        static long Units(IEnumerable<PostedFact> facts) => facts.Sum(f => (long)(f.Payload.Quantity ?? 0));
        static decimal? Percent(long n, long d) => d > 0 ? Math.Round(100m*n/d, 2, MidpointRounding.AwayFromZero) : null;
        long? Actual(IEnumerable<PostedFact> rows)
        {
            var counts = rows.Where(f => f.Kind == RegisterKinds.Production).ToArray();
            return ProductionRules.Net(counts, rows);
        }
        var basis = current.Where(Basis).ToList();
        var mr = basis.Where(Mr).ToList();
        var all = history.Where(f => f.ProductionDate < start).Concat(basis).Where(Basis).ToList();
        var summary = Add("Executive summary", ["Period", ..measures]);
        var periods = Add("Period trends", ["Period", ..measures]);
        var coverage = periods.Detail("Recorded days", "Period", "From", "Through", "Days with entries", "Calendar days");
        void Period(string name, DateOnly from, DateOnly end, bool executive = false)
        {
            var set = all.Where(x => x.ProductionDate >= from && x.ProductionDate <= end).ToList();
            object?[] row = [name, ..(set.Count == 0 ? new object?[5] : figures(set))];
            periods.Rows.Add(row);
            if (executive) summary.Rows.Add(row);
            coverage.Rows.Add([name, from.ToString("yyyy-MM-dd"), end.ToString("yyyy-MM-dd"),
                set.Select(x => x.ProductionDate).Distinct().Count(), end.DayNumber-from.DayNumber+1]);
        }
        if (through >= first)
        {
            Period("Production day", through, through, true);
            if (through.DayNumber > 0) Period("Previous day", through.AddDays(-1), through.AddDays(-1));
            Period("Month to date", first, through, true);
            if (first.Year > 1)
            {
                var prior = first.AddMonths(-1);
                Period("Prior month to same day", prior, prior.AddDays(Math.Min(through.Day,first.DayNumber-prior.DayNumber)-1), true);
                Period("Last 7 days", through.AddDays(-6), through);
                Period("Last 30 days", through.AddDays(-29), through);
            }
            Period("April year to date", YearStart(first), through);
        }
        var signals = summary.Detail("Target review", "Basis", "Rate %", "Target %", "State");
        var month = figures(basis);
        foreach (var i in confirmedRules ? new[]{3} : new[]{3,4})
            signals.Rows.Add([confirmedRules ? InputBasis(basis) : i == 3 ? "Gross input" : "Net input", month[i], target,
                confirmedRules && month[4] is not "Recorded" ? "Review required" : target == null ? "No approved target" : month[i] is not decimal rate ? "Incomplete" :
                rate > target ? "Above target" : "Within target"]);
        var daily = periods.Detail("Daily movement", ["Day", "Shift", ..measures]);
        foreach (var g in basis.GroupBy(f => (f.ProductionDate, f.ShiftCode)).OrderBy(g => g.Key))
            daily.Rows.Add([g.Key.ProductionDate.ToString("yyyy-MM-dd"),g.Key.ShiftCode,..figures(g)]);

        // R128 (L14): one day is compared with the day before, never with a whole month
        var pareto = Add("Defect Pareto","Defect","MR","Share %","Cumulative %","Through 80%",Day == null ? "Prior MR" : "Previous day MR");
        var priorMr = history.Where(f => f.ProductionDate < start && (Day == null ? f.ProductionDate.AddMonths(1) >= first : f.ProductionDate.AddDays(1) == start) && Mr(f))
            .ToLookup(defect);
        var ranked = mr.GroupBy(defect).Select(g => (g.Key, Count:Units(g))).OrderByDescending(g => g.Count)
            .ThenBy(g => g.Key,StringComparer.Ordinal).ToArray();
        long cumulative = 0, total = Units(mr);
        foreach (var row in ranked)
        {
            var focus = cumulative < total * .8m;
            cumulative += row.Count;
            pareto.Rows.Add([row.Key,row.Count,Percent(row.Count,total),Percent(cumulative,total),focus ? "Yes" : "No",
                priorMr.Contains(row.Key) ? Units(priorMr[row.Key]) : null]);
        }
        var heat = Add("Machine defect heatmap","Machine","Defect","MR","Machine MR share %",confirmedRules ? "MR %" : "Gross %",confirmedRules ? "Coverage" : "Net %");
        var machines = basis.GroupBy(f => f.Payload.MachineId).OrderBy(g => g.Key).ToList();
        foreach (var g in machines)
        {
            var counts = figures(g);
            var denominator = confirmedRules || g.Any(f => f.Payload.GrossMachining == true)
                ? Actual(g) : (long?)counts[0] - (long)counts[1]!;
            var rejected = g.Where(Mr).ToList();
            var sum = Units(rejected);
            foreach (var cell in rejected.GroupBy(defect).OrderByDescending(Units).ThenBy(c => c.Key))
            {
                var n = Units(cell);
                heat.Rows.Add([machine(cell.First()),cell.Key,n,Percent(n,sum),
                    counts[3] != null && denominator is long d ? Percent(n, d) : null,
                    confirmedRules ? counts[4] : counts[4] != null ? Percent(n,(long)counts[0]!) : null]);
            }
        }
        var matrix = mr.ToLookup(f => (f.Payload.MachineId, Defect:defect(f)));
        foreach (var block in ranked.Chunk(5))
        {
            var grid = heat.Detail("MR wheels by machine", ["Machine", ..block.Select(d => d.Key)]);
            foreach (var g in machines)
                grid.Rows.Add([machine(g.First()), ..block.Select(d => (object)Units(matrix[(g.Key,d.Key)]))]);
        }
        var detail = heat.Detail("MR detail","Day","Shift","Machine","Model","Defect","MR","Casting date");
        foreach (var g in mr.GroupBy(f => (f.ProductionDate,f.ShiftCode,f.Payload.MachineId,f.Payload.ModelId,
            Defect:defect(f),f.Payload.CastingDate)).OrderBy(g => g.Key))
            detail.Rows.Add([g.Key.ProductionDate.ToString("yyyy-MM-dd"),g.Key.ShiftCode,machine(g.First()),
                model(g.Key.ModelId ?? 0),g.Key.Defect,Units(g),g.Key.CastingDate?.ToString("yyyy-MM-dd")]);
        Add("Stage performance","Stage","Rejects","Production","Setting","Gross or stage %","Net MR %");
        Add("HOLD and ageing","Day","Shift","Station","State","Hours","To confirm (h)","Link");
        var audit = Add("Month-end adjustments","Day","Shift","Kind","Action","Reason","Requested by","Approved by","Booking");
        var byId = records.ToDictionary(s => s.SubmissionId);
        // R128 (W7): the original booking, however often it was corrected
        Guid Original(Submission s) { for (var i = 0; i < records.Count && s.AmendsSubmissionId is Guid up && byId.TryGetValue(up, out var parent); i++) s = parent; return s.AmendsSubmissionId ?? s.SubmissionId; }
        foreach (var a in records.Where(s => s.AmendsSubmissionId != null && s.Status == SubmissionStatus.Approved)
            .OrderBy(s => s.ApprovedAt).ThenBy(s => s.ApprovalSeq))
            audit.Rows.Add([a.ProductionDate.ToString("yyyy-MM-dd"),a.ShiftCode,a.Kind,a.IsReversal ? "Reversal" : "Amendment",
                a.Reason,a.CreatedBy,a.ApprovedBy,Original(a).ToString("D")]);
        var changes = audit.Detail("Rate movement","Basis","Baseline %","Revised %","Change (pp)");
        var old = figures(previous.Where(Basis));
        foreach (var i in confirmedRules ? new[]{3} : new[]{3,4})
            changes.Rows.Add([confirmedRules ? InputBasis(basis) : i == 3 ? "Gross input" : "Net input",old[i],month[i],
                old[i] is decimal a && month[i] is decimal b ? (b-a).ToString("+0.00;-0.00;0.00",System.Globalization.CultureInfo.InvariantCulture) : null]);
        if (confirmedRules)
        {
            var bases = audit.Detail("Comparison inputs","Period","Basis","Coverage");
            bases.Rows.Add(["Baseline",InputBasis(previous.Where(Basis)),WithExhaustion(Coverage(previous.Where(Basis)),previous.Where(Basis).Any(ExhaustedLookup(previous)))]);
            bases.Rows.Add(["Revised",InputBasis(basis),month[4]]);
        }
        var dpr = Add("DPR reconciliation","Day","MR","DPR MR","Punched","DPR production","DPR setting","Check");
        var groups = basis.ToLookup(f => f.ProductionDate);
        var preview = RegisterDpr.Build(Month,current,groups.Select(g => g.Key).ToHashSet(),new HashSet<int>(),
            current.Select(f => f.ShopId).ToHashSet(),id => id.HasValue ? model(id.Value) : RegisterDpr.NoModel);
        foreach (var day in preview.Days)
        {
            var row = figures(groups[day.Date]);
            dpr.Rows.Add([day.Date.ToString("yyyy-MM-dd"),row[2],day.Mr,row[0],day.MachiningProduction,day.SettingUsage,
                confirmedRules && row[4] is not ("Recorded" or "Includes zero") ? row[4] :
                Actual(groups[day.Date]) is long actual && day.MachiningProduction == actual && day.Mr == (long)row[2]! &&
                day.SettingUsage == (long)row[1]! ? "Matched" : "Review required"]);
        }
        var definitions = Add("Calculation definitions","Measure","Numerator","Denominator","Scope");
        definitions.Rows.AddRange([
            ["Gross input","MR","Punched − setting","Machining"],
            ["Net input","MR","Punched","Machining"],
            ["Cavity rate","Rejects","Cavity production","Casting only"],
            ["Customer","Internal rejects","Mapped production","Internal only"],
            ["Pass %","Pass decisions","All test decisions","Includes history"],
            ["Wheel recovery","Distinct wheels","Tracked wheels","Unavailable"],
            ["Cost","Approved losses","Unit cost pending","Unavailable"],
            ["Year to date","Recorded MR","Recorded units","April provisional"]]);
        var ops = Section("Recorded rework decisions").Detail("Approved operations","Shift","Operations","Bookings");
        foreach (var g in reworkFacts.Where(f => f.Kind == RegisterKinds.Rework).GroupBy(f => f.ShiftCode).OrderBy(g => g.Key))
            ops.Rows.Add([g.Key,g.Sum(f => (long)(f.Payload.Operations ?? 0)),g.Count()]);
    }

    public void AddHolds(IEnumerable<ReportHold> holds, DateTime now, IReadOnlyDictionary<Guid,IReadOnlyList<Submission>> chains,
        bool confirmedRules = false)
    {
        ManagementTable? escalations = null;
        foreach (var h in holds.OrderBy(h => h.Closed.HasValue).ThenBy(h => h.Created))
        {
            var link = "Unlinked";
            if (h.Booking is Guid id)
            {
                var latest = chains.GetValueOrDefault(id)?.Where(x => x.Status == SubmissionStatus.Approved)
                    .OrderBy(x => x.ApprovedAt).ThenBy(x => x.ApprovalSeq).LastOrDefault();
                link = latest is { IsReversal:false } && latest.SubmissionId == h.Effective && latest.ApprovedVersion == h.Version
                    ? "Matched" : "Review required";
            }
            int Hours(DateTime until) => Math.Max(0,(int)(until-h.Created).TotalHours);
            // Read-only routing, recomputed from the durable HOLD. No extension to the booking window.
            if (confirmedRules && h.Closed == null && now - h.Created > TimeSpan.FromDays(1))
            {
                var review = h.Created.AddDays(1).AddMinutes(330);
                var next = now.AddMinutes(330).Date > review.Date;
                escalations ??= Section("HOLD and ageing").Detail("Provisional escalation", "Day", "Station", "Hours", "Follow-up", "Booking");
                escalations.Rows.Add([h.Day.ToString("yyyy-MM-dd"), h.Station, Hours(now),
                    next ? "Plant Head" : "HOD", h.Booking?.ToString()]);
            }
            Section("HOLD and ageing").Rows.Add([h.Day.ToString("yyyy-MM-dd"),h.Shift,h.Station,
                h.Closed != null ? "Closed" : confirmedRules && now-h.Created > TimeSpan.FromDays(1) ? "Review age" : h.Resolved != null ? "Confirmed" : "Open",Hours(h.Closed ?? now),
                h.Resolved is DateTime resolved ? Hours(resolved) : null,link]);
        }
    }

    private void UpdateStatus(ManagementTable exceptions)
    {
        var state = Section("Executive summary").Detail("Data completeness","Check","State");
        var gaps = Section("Daily reconciliation").Breakdown.Single(t => t.Name == "Production checks");
        state.Rows.Add(["Production", Section("Shift comparison").Rows.Count == 0 || gaps.Rows.Any(r => !Equals(r[^1],"Zero production")) ? "Incomplete" : "Recorded"]);
        // A register month with the confirmed rules adds its GDC and later-stage exceptions afterwards (see ApplyConfirmed).
        state.Rows.Add(["Exceptions", exceptions.Rows.Any(r => (int)r[1]! > 0) ||
            Section("HOLD and ageing").Rows.Any(r => Equals(r[^1],"Review required")) ? "Review required" : "Clear"]);
        state.Rows.Add(["Production basis","Provisional"]);
        state.Rows.Add(["Signed DPR","Review required"]);
    }
}
