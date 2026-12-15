namespace Quality.Core.Register;

public sealed record ManagementTable(string Name, string[] Columns, List<object?[]> Rows);
public sealed record ManagementReport(string Month, string Shift, bool Synthetic, string BaselineUtc,
    string GeneratedUtc, List<ManagementTable> Tables)
{
    public byte[] Workbook() => Xlsx.Write(Tables.Select(table =>
    {
        var sheet = new Xlsx.SheetBuilder(table.Name) { FrozenRows = 6, ColumnWidths = [32, 30, 20, 20, 20, 20, 20] };
        sheet.Merges.AddRange(["A1:G1", "A2:G2", "A3:G3", "A4:G4", "A5:G5"]);
        sheet.HeaderRows.Add(5);
        sheet.NoteRows.UnionWith([1, 2, 3, 4]);
        sheet.Set(0, 0, $"MACHINING    /    {table.Name}     •     {Month}    /    {Shift}")
            .Set(1, 0, (Synthetic ? "SYNTHETIC DATA     •     " : "") + "REVIEW COPY     /     Approved figures only. Open reviews and test decisions are separate.")
            .Set(2, 0, $"Baseline UTC    {BaselineUtc}        •        Generated UTC    {GeneratedUtc}")
            .Set(3, 0, "Gross % = MR ÷ (punched − setting) × 100.     Net % = MR ÷ punched × 100.     Check blank rates against production.")
            .Set(4, 0, table.Name switch {
                "Machine and cavity" => "Counts only. Production is not recorded by cavity.",
                "Recorded rework decisions" => "Includes earlier versions. Pass % is the share of recorded decisions, not a wheel recovery rate.",
                "Recurring MR defects" => "Two bookings do not establish that the same wheel failed twice.",
                "Plant Head review" => "Blank production means no approved count. Changes include late approvals, amendments and reversals. Check the signed DPR.",
                "Top five MR defects" => "Ranked by MR count. Cumulative share includes every defect through that row.",
                _ => "Review the production basis with the shift owner. This report does not replace the signed DPR."
            });
        if (table.Rows.Count == 0) sheet.Set(6, 0, "No matching entries");
        for (var r = 0; r < table.Rows.Count; r++)
            if (table.Rows[r][0] is "Total" || table.Rows[r][1] is "Subtotal") sheet.TotalRows.Add(r + 6);
        for (var i = 0; i < table.Columns.Length; i++) sheet.Set(5, i, table.Columns[i]);
        for (var r = 0; r < table.Rows.Count; r++)
            for (var c = 0; c < table.Columns.Length; c++) sheet.Set(r + 6, c, table.Rows[r][c]);
        return sheet;
    }).ToList());

    public static ManagementReport Build(string month, string shift, bool synthetic, DateTime baseline, DateTime now,
        IReadOnlyList<PostedFact> current, IReadOnlyList<PostedFact> previous, IReadOnlyList<ModelInfo> models,
        IReadOnlyDictionary<int, string> machines, Func<int,string?> customer, IReadOnlyList<Submission> records)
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
            var gross = true;
            var net = true;
            foreach (var cell in rows.GroupBy(f => (f.ProductionDate, f.ShiftCode, f.Payload.ModelId)))
            {
                var made = Made(cell);
                var rejects = Qty(cell, RejectCategory.MR);
                if (cell.Key.ModelId == null || !cell.Any(f => f.Kind == RegisterKinds.Production)
                    || cell.Any(f => f.Kind == RegisterKinds.Production && f.Payload.Produced is null) || made < rejects)
                    net = gross = false;
                if (made < rejects + Qty(cell, RejectCategory.Setting)) gross = false;
            }
            var total = Made(rows);
            return [rows.Any(f => f.Kind == RegisterKinds.Production) ? total : null, setting, mr,
                gross ? Rate(mr, total - setting) : null, net ? Rate(mr, total) : null];
        }
        var basis = current.Where(f => f.Kind == RegisterKinds.Production ||
            (Reject(f) && f.Payload.Category is RejectCategory.MR or RejectCategory.Setting)).ToList();
        string[] measures = ["Punched", "Setting", "MR", "Gross %", "Net %"];
        var totals = Add("Shift comparison", ["Shift", ..measures]);
        if (basis.Count > 0) totals.Rows.Add(["Total", ..Figures(basis)]);
        foreach (var g in basis.GroupBy(f => f.ShiftCode).OrderBy(g => g.Key)) totals.Rows.Add([g.Key, ..Figures(g)]);
        var day = Add("Daily reconciliation", ["Day", ..measures]);
        foreach (var g in basis.GroupBy(f => f.ProductionDate).OrderBy(g => g.Key)) day.Rows.Add([g.Key.ToString("yyyy-MM-dd"), ..Figures(g)]);
        var clients = Add("Customer and model", ["Customer", "Model", ..measures]);
        foreach (var g in basis.GroupBy(f => Customer(f.Payload.ModelId ?? 0)).OrderBy(g => g.Key))
        {
            foreach (var m in g.GroupBy(f => f.Payload.ModelId ?? 0).OrderBy(m => m.Key)) clients.Rows.Add([g.Key, Model(m.Key), ..Figures(m)]);
            clients.Rows.Add([g.Key, "Subtotal", ..Figures(g)]);
        }
        var rejects = current.Where(Reject).ToList();
        var mrRows = rejects.Where(f => f.Payload.Category == RejectCategory.MR);
        var pareto = Add("Top five MR defects", "Defect", "MR", "Share %", "Cumulative %");
        var ranked = mrRows.GroupBy(f => f.Payload.Defect ?? "Unclassified")
            .Select(g => (g.Key, N: Qty(g, RejectCategory.MR))).OrderByDescending(t => t.N).ThenBy(t => t.Key, StringComparer.Ordinal).ToList();
        var count = ranked.Sum(t => t.N);
        long running = 0;
        foreach (var t in ranked.Take(5)) pareto.Rows.Add([t.Key, t.N, Rate(t.N, count), Rate(running += t.N, count)]);
        if (running < count) pareto.Rows.Add(["Remaining defects", count - running, Rate(count - running, count), 100]);
        var cells = Add("Machine and cavity", "Machine", "Model", "Cavity", "MR", "Setting", "CRAM");
        foreach (var g in rejects.GroupBy(f => (Machine(f), Model(f.Payload.ModelId ?? 0), Cavity(f))).OrderBy(g => g.Key))
            cells.Rows.Add([g.Key.Item1, g.Key.Item2, g.Key.Item3, Qty(g, RejectCategory.MR), Qty(g, RejectCategory.Setting), Qty(g, RejectCategory.CRAM)]);
        var repeats = Add("Recurring MR defects", "Machine", "Defect", "Bookings", "MR");
        foreach (var g in mrRows.Where(f => f.Payload.MachineId != null).GroupBy(f => (Machine(f), f.Payload.Defect))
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
            facts.Any(f => f.Kind == RegisterKinds.Production) ? Made(facts) : null;
        var baselineCount = Punched(previous);
        var currentCount = Punched(current);
        bridge.Rows.Add(["Punched", baselineCount, currentCount - baselineCount, currentCount]);
        foreach (var category in new[]{RejectCategory.MR, RejectCategory.Setting, RejectCategory.CRAM}) Compare(category, rows => Qty(rows, category));
        Compare("Rework operations", rows => rows.Where(f => f.Kind == RegisterKinds.Rework).Sum(f => (long)(f.Payload.Operations ?? 0)));
        var queue = Add("Open review", "Shift", "Submitted", "Verified");
        foreach (var g in records.Where(s => s.Status is SubmissionStatus.Submitted or SubmissionStatus.Verified).GroupBy(s => s.ShiftCode))
            queue.Rows.Add([g.Key, g.Count(s => s.Status == SubmissionStatus.Submitted), g.Count(s => s.Status == SubmissionStatus.Verified)]);
        var outcomes = Add("Recorded rework decisions", "Shift", "Pass", "Fail", "Pass %");
        foreach (var g in records.SelectMany(s => s.Decisions.Where(d => Decisions.IsOutcome(d.Decision))
            .Select(d => (s.ShiftCode, d.Decision))).GroupBy(d => d.ShiftCode))
        {
            var pass = g.Count(d => d.Decision == Decisions.ReworkPass);
            outcomes.Rows.Add([g.Key, pass, g.Count() - pass, Rate(pass, g.Count())]);
        }
        return new(month, shift, synthetic, baseline.ToString("u"), now.ToString("u"), tables);
    }
}
