namespace Quality.Core.Register;

public sealed record ManagementTable(string Name, string[] Columns, List<object?[]> Rows)
{
    public List<ManagementTable> Breakdown { get; } = [];
    public ManagementTable Detail(string title, params string[] headings)
    {
        var part = new ManagementTable(title, headings, []);
        Breakdown.Add(part);
        return part;
    }
}
public sealed record ManagementReport(string Month, string Shift, bool Synthetic, string BaselineUtc,
    string GeneratedUtc, List<ManagementTable> Tables)
{
    public byte[] Workbook() => Xlsx.Write(Tables.Select(table =>
    {
        var sheet = new Xlsx.SheetBuilder(table.Name) { FrozenRows = 6, ColumnWidths = [32, 30, 20, 20, 32, 32, 32] };
        sheet.Merges.AddRange(["A1:G1", "A2:G2", "A3:G3", "A4:G4", "A5:G5"]);
        sheet.HeaderRows.Add(5);
        for (var i = 0; i < table.Columns.Length; i++)
            if (table.Rows.Any(row => row[i] is int or long or decimal)) sheet.RightHeaders.Add(i);
        sheet.NoteRows.UnionWith([1, 2, 3, 4]);
        sheet.Set(0, 0, $"MACHINING    /    {table.Name}     •     {Month}    /    {Shift}")
            .Set(1, 0, (Synthetic ? "SYNTHETIC DATA     •     " : "") + "REVIEW COPY     /     Approved figures only. Open reviews and test decisions are separate.")
            .Set(2, 0, $"Baseline IST    {DateTimeOffset.Parse(BaselineUtc, System.Globalization.CultureInfo.InvariantCulture).ToOffset(TimeSpan.FromMinutes(330)):yyyy-MM-dd HH:mm}        •        Generated UTC    {GeneratedUtc}")
            .Set(3, 0, "Choose the rate for the production basis. Missing production leaves the count and rates blank.")
            .Set(4, 0, table.Name switch {
                "Machine and cavity" => "Counts only. Production is not recorded by cavity.",
                "Recorded rework decisions" => "Includes earlier versions. Pass % is the share of recorded decisions, not a wheel recovery rate.",
                "Recurring MR defects" => "Two bookings do not establish that the same wheel failed twice.",
                "Plant Head review" => "Blank production means missing or incomplete counts. Changes include late approvals, amendments and reversals. Check the signed DPR.",
                "Top five MR defects" => "Includes ties at fifth place. Cumulative share includes every defect through that row.",
                _ => "Review the production basis with the shift owner. This report does not replace the signed DPR."
            });
        if (table.Rows.Count == 0) sheet.Set(6, 0, "No matching entries");
        for (var r = 0; r < table.Rows.Count; r++)
            if (table.Rows[r][0] is "Total" || table.Rows[r][1] is "Subtotal") sheet.TotalRows.Add(r + 6);
        for (var i = 0; i < table.Columns.Length; i++) sheet.Set(5, i, table.Columns[i]);
        for (var r = 0; r < table.Rows.Count; r++)
            for (var c = 0; c < table.Columns.Length; c++) sheet.Set(r + 6, c, table.Rows[r][c]);
        var line = 8 + table.Rows.Count;
        foreach (var detail in table.Breakdown)
        {
            sheet.Merges.Add($"A{line+1}:G{line+1}");
            sheet.NoteRows.Add(line);
            sheet.Set(line++, 0, detail.Name);
            sheet.HeaderRows.Add(line);
            for (var i = 0; i < detail.Columns.Length; i++) sheet.Set(line, i, detail.Columns[i]);
            line++;
            if (detail.Rows.Count == 0) sheet.Set(line++, 0, "No matching entries");
            foreach (var row in detail.Rows)
            {
                for (var i = 0; i < row.Length; i++) sheet.Set(line, i, row[i]);
                line++;
            }
            line++;
        }
        return sheet;
    }).ToList());

    public static ManagementReport Build(string month, string shift, bool synthetic, DateTime baseline, DateTime now,
        IReadOnlyList<PostedFact> current, IReadOnlyList<PostedFact> previous, IReadOnlyList<ModelInfo> models,
        IReadOnlyDictionary<int, string> machines, Func<int,string?> customer, IReadOnlyList<Submission> records,
        IReadOnlyList<PostedFact>? priorMonth = null, decimal? target = null)
    {
        var tables = new List<ManagementTable>();
        ManagementTable Add(string title, params string[] columns)
        {
            var table = new ManagementTable(title, columns, []);
            tables.Add(table);
            return table;
        }
        var names = models.ToDictionary(m => m.Id, m => m.ModelName);
        var dies = models.SelectMany(m => m.Dies).ToDictionary(d => (d.ModelId, d.Id), d => d.CavityNo);
        string Machine(PostedFact f) => f.Payload.MachineId is int id ? machines.GetValueOrDefault(id, $"#{id}") : "Unassigned";
        string Model(int id) => names.GetValueOrDefault(id, $"#{id}");
        string Customer(int id) => customer(id) is { Length: > 0 } s ? s : "Unassigned";
        string Cavity(PostedFact f) => f.Payload.CavityUnreadable == true ? "Unreadable" :
            dies.GetValueOrDefault((f.Payload.ModelId ?? 0, f.Payload.DieId ?? 0), "Not recorded");
        static bool Reject(PostedFact f) => f.Kind == RegisterKinds.Rejection && f.Payload.DetectionStage == Stages.Machining;
        static long Qty(IEnumerable<PostedFact> rows, string category) =>
            rows.Where(f => Reject(f) && f.Payload.Category == category).Sum(f => (long)(f.Payload.Quantity ?? 0));
        static long Made(IEnumerable<PostedFact> rows) => rows.Where(f => f.Kind == RegisterKinds.Production).Sum(f => (long)(f.Payload.Produced ?? 0));
        static decimal? Rate(long n, long d) => d > 0 && n <= d ? Math.Round(100m * n / d, 2, MidpointRounding.AwayFromZero) : null;
        static object?[] Figures(IEnumerable<PostedFact> group)
        {
            var rows = group.ToList();
            var mr = Qty(rows, RejectCategory.MR);
            var setting = Qty(rows, RejectCategory.Setting);
            var complete = true;
            var gross = true;
            var net = true;
            foreach (var cell in rows.GroupBy(f => (f.ProductionDate, f.ShiftCode, f.Payload.ModelId)))
            {
                var made = Made(cell);
                var rejects = Qty(cell, RejectCategory.MR);
                if (cell.Key.ModelId == null && cell.All(f => f.Kind == RegisterKinds.Production && f.Payload.Produced == 0)) continue;
                if (cell.Key.ModelId == null || !cell.Any(f => f.Kind == RegisterKinds.Production)
                    || cell.Any(f => f.Kind == RegisterKinds.Production && f.Payload.Produced is null))
                    complete = false;
                if (!complete || made < rejects)
                    net = gross = false;
                if (made < rejects + Qty(cell, RejectCategory.Setting)) gross = false;
            }
            var total = Made(rows);
            return [complete && rows.Any(f => f.Kind == RegisterKinds.Production) ? total : null, setting, mr,
                gross ? Rate(mr, total - setting) : null, net ? Rate(mr, total) : null];
        }
        var basis = current.Where(f => f.Kind == RegisterKinds.Production ||
            (Reject(f) && f.Payload.Category is RejectCategory.MR or RejectCategory.Setting)).ToList();
        string[] measures = ["Punched", "Setting", "MR", "MR ÷ (punched − setting) %", "MR ÷ punched %"];
        var totals = Add("Shift comparison", ["Shift", ..measures]);
        if (basis.Count > 0) totals.Rows.Add(["Total", ..Figures(basis)]);
        foreach (var g in basis.GroupBy(f => f.ShiftCode).OrderBy(g => g.Key)) totals.Rows.Add([g.Key, ..Figures(g)]);
        var day = Add("Daily reconciliation", ["Day", ..measures]);
        foreach (var g in basis.GroupBy(f => f.ProductionDate).OrderBy(g => g.Key)) day.Rows.Add([g.Key.ToString("yyyy-MM-dd"), ..Figures(g)]);
        var first = DateOnly.ParseExact(month+"-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var trend = day.Detail("Calendar trend", ["Day", ..measures]);
        var byDate = basis.ToLookup(f => f.ProductionDate);
        for (var i = 0; i < DateTime.DaysInMonth(first.Year, first.Month); i++)
        {
            var date = first.AddDays(i);
            trend.Rows.Add([date.ToString("yyyy-MM-dd"), ..(byDate.Contains(date) ? Figures(byDate[date]) : new object?[5])]);
        }
        var gaps = day.Detail("Production checks", "Day", "Shift", "Model", "Check");
        foreach (var g in basis.GroupBy(f => (f.ProductionDate, f.ShiftCode, f.Payload.ModelId)).OrderBy(g => g.Key))
        {
            var numbers = Figures(g);
            var reason = numbers[0] is null ? "Missing production" :
                numbers[0] is 0L ? "Zero production" : numbers[4] is null ? "Check production and MR" :
                numbers[3] is null ? "Check setting and gross production" : null;
            if (reason != null) gaps.Rows.Add([g.Key.ProductionDate.ToString("yyyy-MM-dd"), g.Key.ShiftCode,
                g.Key.ModelId is int id ? Model(id) : "Unassigned", reason]);
        }
        var compare = totals.Detail("Monthly comparison", "Period", measures[3], measures[4], "Target %");
        void MonthRow(string period, IEnumerable<PostedFact> facts, decimal? limit)
        {
            var row = Figures(facts.Where(f => f.Kind == RegisterKinds.Production ||
                (Reject(f) && f.Payload.Category is RejectCategory.MR or RejectCategory.Setting)));
            compare.Rows.Add([period, row[3], row[4], limit]);
        }
        MonthRow(month, basis, target);
        if (first.Year > 1) MonthRow(first.AddMonths(-1).ToString("yyyy-MM"), priorMonth ?? [], null);
        var clients = Add("Customer and model", ["Customer", "Model", ..measures]);
        foreach (var g in basis.Where(f => !(f.Kind == RegisterKinds.Production && f.Payload.ModelId == null && f.Payload.Produced == 0)).GroupBy(f => Customer(f.Payload.ModelId ?? 0)).OrderBy(g => g.Key))
        {
            foreach (var m in g.GroupBy(f => f.Payload.ModelId ?? 0).OrderBy(m => m.Key)) clients.Rows.Add([g.Key, Model(m.Key), ..Figures(m)]);
            clients.Rows.Add([g.Key, "Subtotal", ..Figures(g)]);
        }
        var rejects = current.Where(Reject).ToList();
        var mrRows = rejects.Where(f => f.Payload.Category == RejectCategory.MR);
        var pareto = Add("Top five MR defects", "Defect", "MR", "Share %", "Cumulative %");
        static string Defect(PostedFact f) => f.Payload.Defect?.Trim().ToUpperInvariant() switch {
            "DENT" or "DENT MR" => "DENT MR", _ => f.Payload.Defect ?? "Unclassified"
        };
        var ranked = mrRows.GroupBy(Defect)
            .Select(g => (g.Key, N: Qty(g, RejectCategory.MR))).OrderByDescending(t => t.N).ThenBy(t => t.Key, StringComparer.Ordinal).ToList();
        var count = ranked.Sum(t => t.N);
        long running = 0;
        foreach (var t in ranked.TakeWhile((t, i) => i < 5 || t.N == ranked[4].N)) pareto.Rows.Add([t.Key, t.N, Rate(t.N, count), Rate(running += t.N, count)]);
        if (running < count) pareto.Rows.Add(["Remaining defects", count - running, Rate(count - running, count), 100m]);
        var cells = Add("Machine and cavity", "Machine", "Model", "Cavity", "MR", "Setting", "CRAM");
        foreach (var g in rejects.GroupBy(f => (Machine(f), Model(f.Payload.ModelId ?? 0), Cavity(f))).OrderBy(g => g.Key))
            cells.Rows.Add([g.Key.Item1, g.Key.Item2, g.Key.Item3, Qty(g, RejectCategory.MR), Qty(g, RejectCategory.Setting), Qty(g, RejectCategory.CRAM)]);
        var byMachine = cells.Detail("Rates by machine", ["Machine", ..measures]);
        foreach (var g in basis.GroupBy(f => f.Payload.MachineId).OrderBy(g => g.Key))
            byMachine.Rows.Add([Machine(g.First()), ..Figures(g)]);
        var feedback = cells.Detail("Casting feedback", "Model", "Cavity", "Casting date", "Defect", "CRAM");
        foreach (var g in rejects.Where(f=>f.Payload.Category == RejectCategory.CRAM)
            .GroupBy(f => (Model(f.Payload.ModelId ?? 0), Cavity(f), f.Payload.CastingDate, f.Payload.Defect)).OrderBy(g => g.Key))
            feedback.Rows.Add([g.Key.Item1, g.Key.Item2, g.Key.CastingDate?.ToString("yyyy-MM-dd"), g.Key.Defect, Qty(g,RejectCategory.CRAM)]);
        // Limit each printed part to five model columns, even with a large catalogue.
        var matrix = mrRows.ToLookup(f => (Defect(f), f.Payload.ModelId));
        foreach (var ids in mrRows.Select(f=>f.Payload.ModelId).Distinct().Order().Chunk(5))
        {
            var grid = pareto.Detail("MR by defect and model", ["Defect", ..ids.Select(id=>Model(id ?? 0))]);
            foreach (var t in ranked)
                grid.Rows.Add([t.Key, ..ids.Select(id => (object)Qty(matrix[(t.Key,id)], RejectCategory.MR))]);
        }
        var repeats = Add("Recurring MR defects", "Machine", "Defect", "Bookings", "MR");
        foreach (var g in mrRows.Where(f => f.Payload.MachineId != null).GroupBy(f => (Machine(f), Defect: Defect(f)))
            .Where(g => g.Count() > 1).OrderByDescending(g => g.Count()))
            repeats.Rows.Add([g.Key.Item1, g.Key.Defect, g.Count(), Qty(g, RejectCategory.MR)]);
        var bridge = Add("Plant Head review", "Measure", "Baseline", "Change", "Revised");
        void Compare(string label, Func<IEnumerable<PostedFact>,long> sum)
        {
            var prior = sum(previous);
            var revised = sum(current);
            bridge.Rows.Add([label, prior, revised - prior, revised]);
        }
        // Absence of a production booking is different from a confirmed zero.
        static long? Punched(IReadOnlyList<PostedFact> facts) =>
            Figures(facts.Where(f => f.Kind == RegisterKinds.Production ||
                (Reject(f) && f.Payload.Category is RejectCategory.MR or RejectCategory.Setting)))[0] as long?;
        var baselineCount = Punched(previous);
        var currentCount = Punched(current);
        bridge.Rows.Add(["Punched", baselineCount, currentCount - baselineCount, currentCount]);
        foreach (var category in new[]{RejectCategory.MR, RejectCategory.Setting, RejectCategory.CRAM}) Compare(category, rows => Qty(rows, category));
        Compare("Rework operations", rows => rows.Where(f => f.Kind == RegisterKinds.Rework).Sum(f => (long)(f.Payload.Operations ?? 0)));
        var queue = Add("Open review", "Shift", "Submitted", "Verified", "Returned", "Oldest (hours)");
        foreach (var g in records.Where(s => s.Status is SubmissionStatus.Submitted or SubmissionStatus.Verified or SubmissionStatus.Returned).GroupBy(s => s.ShiftCode).OrderBy(g => g.Key))
            queue.Rows.Add([g.Key, g.Count(s => s.Status == SubmissionStatus.Submitted), g.Count(s => s.Status == SubmissionStatus.Verified),
                g.Count(s => s.Status == SubmissionStatus.Returned), Math.Max(0, (int)(now - g.Min(s => s.CreatedAt)).TotalHours)]);
        var outcomes = Add("Recorded rework decisions", "Shift", "Pass", "Fail", "Pass %", "Current pass", "Current fail");
        var active = current.Select(f => f.SubmissionId).ToHashSet();
        foreach (var g in records.SelectMany(s => s.Decisions.Where(d => Decisions.IsOutcome(d.Decision))
            .Select(d => (s.ShiftCode, d.Decision, Current: d.VersionNo == s.CurrentVersion &&
                (active.Contains(s.SubmissionId) || s.Status is SubmissionStatus.Submitted or SubmissionStatus.Verified)))).GroupBy(d => d.ShiftCode).OrderBy(g => g.Key))
        {
            var pass = g.Count(d => d.Decision == Decisions.ReworkPass);
            outcomes.Rows.Add([g.Key, pass, g.Count() - pass, Rate(pass, g.Count()), g.Count(d => d.Current && d.Decision == Decisions.ReworkPass), g.Count(d => d.Current && d.Decision != Decisions.ReworkPass)]);
        }
        return new(month, shift, synthetic, baseline.ToString("u"), now.ToString("u"), tables);
    }
}
