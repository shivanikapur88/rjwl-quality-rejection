namespace Quality.Core.Register;

/// <summary>Approved facts only. No change to the official DPR or to posted quantities.
/// Confirmed entries use gross output. Legacy comparisons preserve historical input.</summary>
public static class MachiningReview
{
    private static readonly string[] Columns = ["BEARING BORE O/S", "CHATTERING", "DIMENSION NG", "POWER CUT", "WALL THICKNESS NG", "SETTING", "DENT MR", "VALVE HOLE OUT", "M/C STEP", "INSERT BROKEN", "OVALITY", "CI RING CHIP OFF", "M/C SHIFT", "WHEEL SLIP", "CI RING DIA O/S", "RIM UNCLEAN", "OPERATION MISS", "RUN OUT NG", "VMC OUT", "OTHERS"];

    public static byte[] Write(string month, string shift, IReadOnlyList<PostedFact> facts, IReadOnlyList<ModelInfo> models,
        IReadOnlySet<int> machining, Func<int, string?> customer, bool synthetic, bool confirmed = false)
    {
        var names = models.ToDictionary(m => m.Id, m => m.ModelName);
        var dies = models.SelectMany(m => m.Dies).ToDictionary(d => (d.ModelId, d.Id), d => d.CavityNo);
        var selected = facts.Where(f => f.ProductionDate.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) == month
            && (shift == "S1+S2" ? f.ShiftCode is "S1" or "S2" : f.ShiftCode == shift)
            && machining.Contains(f.ShopId)).ToList();
        var rejectFacts = selected.Where(f => f.Kind == RegisterKinds.Rejection && f.Payload.DetectionStage == Stages.Machining
            && f.Payload.Category is RejectCategory.MR or RejectCategory.Setting).ToList();
        // A count from another day or shift cannot cover missing production.
        var made = selected.Where(f => f.Kind == RegisterKinds.Production)
            .ToLookup(f => (f.ProductionDate, f.ShiftCode, f.Payload.ModelId));
        var idleAt = ManagementReport.IdleLookup(selected);
        var conflictAt = ManagementReport.ConflictLookup(selected);
        var usedUp = ManagementReport.ExhaustedLookup(selected);
        var missing = new HashSet<int>();
        var invalidGross = new HashSet<int>();
        var invalidNet = new HashSet<int>();
        foreach (var bucket in rejectFacts.GroupBy(f => (f.ProductionDate, f.ShiftCode, f.Payload.ModelId)))
        {
            int id = bucket.Key.ModelId ?? 0;
            var n = Punched(made[bucket.Key].Select(f => f.Payload).ToList());
            if (n is null) { missing.Add(id); continue; }
            if (n < bucket.Sum(f => (long)(f.Payload.Quantity ?? 0))) invalidGross.Add(id);
            if (n < bucket.Where(f => f.Payload.Category == RejectCategory.MR)
                    .Sum(f => (long)(f.Payload.Quantity ?? 0))) invalidNet.Add(id);
        }
        var rejects = rejectFacts.Select(f => f.Payload).ToList();
        var production = selected.Where(f => f.Kind == RegisterKinds.Production).Select(f => f.Payload).ToList();
        string Model(int id) => names.GetValueOrDefault(id, $"Unknown model ({id})");
        string Customer(int id) => customer(id) is { Length: > 0 } name ? name : "Unassigned";
        string Cavity(RegisterPayload p) => p.CavityUnreadable == true ? "Unreadable" :
            dies.GetValueOrDefault((p.ModelId ?? 0, p.DieId ?? 0), "Not recorded");
        string Column(RegisterPayload p) => p.Category == RejectCategory.Setting ? "SETTING" :
            p.Defect is "DENT" or "DENT MR" ? "DENT MR" : p.Defect is null or "" ? "Unclassified" :
            p.Defect == "SETTING" ? "SETTING (MR)" : p.Defect;
        var columns = Columns.Concat(rejects.Select(Column).Except(Columns).Order(StringComparer.Ordinal)).ToArray();
        var sheet = new Xlsx.SheetBuilder("Machine shop MR (Stage 3A)") {
            FrozenRows = 4, ColumnWidths = [28, 24, ..Enumerable.Repeat(8, columns.Length), 14, 18] };
        sheet.Merges.AddRange([$"C1:{Xlsx.ColName(columns.Length+3)}1", $"C2:{Xlsx.ColName(columns.Length+3)}2"]);
        sheet.NoteRows.Add(1);
        sheet.Set(0, 0, "Month").Set(0, 1, month).Set(0, 2, "Consolidated sheet by cavity")
            .Set(1, 0, "Shift").Set(1, 1, shift).Set(1, 2, (synthetic ? "SYNTHETIC • " : "") + "Approved only • pending entries excluded • review copy");
        var r = 2;
        void Header(string a, string b)
        {
            sheet.HeaderRows.Add(r);
            sheet.VerticalRows.Add(r+1);
            sheet.Merges.Add($"C{r+1}:{Xlsx.ColName(columns.Length+3)}{r+1}");
            sheet.Set(r, 0, a).Set(r, 1, b).Set(r++, 2, "Machining rejection");
            for (int j = 0; j < columns.Length; ++j) sheet.Set(r, j + 2, columns[j]);
            sheet.Set(r, columns.Length + 2, "Total").Set(r++, columns.Length + 3, "MR excluding setting");
        }
        void Counts(string a, string b, IEnumerable<RegisterPayload> entries)
        {
            var values = entries.GroupBy(Column).ToDictionary(g => g.Key, g => g.Sum(p => (long)(p.Quantity ?? 0)));
            if (a == "Total" || b == "Subtotal") sheet.TotalRows.Add(r);
            sheet.Set(r, 0, a).Set(r, 1, b);
            for (int j = 0; j < columns.Length; ++j) sheet.Set(r, j + 2, values.GetValueOrDefault(columns[j]));
            var total = values.Values.Sum();
            sheet.Set(r, columns.Length + 2, total).Set(r++, columns.Length + 3, total - values.GetValueOrDefault("SETTING"));
        }
        Header("Model Name", "Cavity No.");
        foreach (var g in rejects.GroupBy(p => (ModelId: p.ModelId ?? 0, Die: Cavity(p))).OrderBy(g => Model(g.Key.ModelId)).ThenBy(g => g.Key.Die))
            Counts(Model(g.Key.ModelId), g.Key.Die, g);
        Counts("Total", "", rejects);
        r++;
        Header("Customer", "Model");
        var summary = new Xlsx.SheetBuilder("Machining formula") {
            FrozenRows = 2, ColumnWidths = [28, 26, 16, 16, 16, 16, 16, 18, 18, 28] };
        summary.Merges.Add("C1:J1");
        summary.HeaderRows.Add(1);
        summary.Set(0, 0, month).Set(0, 1, shift).Set(0, 2, confirmed ? "Approved only • Actual production excludes setting" : "Approved only • comparison, not a final rate");
        string[] headings = ["Customer", "Model", "Punched", "B incl. setting", "C setting", "E = B - C", "D if gross", "% if gross", "D if net", "% if net"];
        if (confirmed) headings = ["Customer","Model","Punched","B incl. setting","C setting","E actual MR","D actual","MR %","MR balance","Coverage"];
        for (int j = 0; j < headings.Length; j++) summary.Set(1, j, headings[j]);
        int line = 2;
        // A machine-only idle count belongs to the shift, not to an invented model.
        var dimensional = selected.Where(f => f.Kind == RegisterKinds.Production &&
            !ManagementReport.IdleRow(f)).Select(f => f.Payload);
        var totals = rejects.Concat(dimensional).Select(p => p.ModelId ?? 0).Distinct().OrderBy(Customer).ThenBy(Model)
            .Select(id => new { Id = id, Customer = Customer(id), Made = dimensional.Where(p => (p.ModelId ?? 0) == id).ToList(),
                Rejected = rejects.Where(p => (p.ModelId ?? 0) == id).ToList() }).ToList();
        void Rate(string cust, string model, IEnumerable<RegisterPayload> entries, long? n, IEnumerable<int> modelIds)
        {
            var ids = entries.Select(p => p.ModelId ?? 0).ToHashSet();
            if (!confirmed && missing.Overlaps(ids)) n = null;
            var b = entries.Sum(p => (long)(p.Quantity ?? 0));
            var c = entries.Where(p => p.Category == RejectCategory.Setting).Sum(p => (long)(p.Quantity ?? 0));
            var e = b - c;
            if (cust == "Overall" || model == "Subtotal") summary.TotalRows.Add(line);
            summary.Set(line, 0, cust).Set(line, 1, model).Set(line, 2, n).Set(line, 3, b).Set(line, 4, c).Set(line, 5, e);
            void Scenario(int column, long? d)
            {
                if (d is > 0 && d >= e)
                    summary.Set(line, column, d).Set(line, column + 1, Math.Round(100m * e / d.Value, 2, MidpointRounding.AwayFromZero));
            }
            if (confirmed)
            {
                var included = modelIds.ToHashSet();
                var basis = ProductionRules.Classify(production.Where(p => included.Contains(p.ModelId??0)));
                var checkedFacts = rejectFacts.Concat(selected.Where(f=>f.Kind==RegisterKinds.Production))
                    .Where(f=>included.Contains(f.Payload.ModelId??0)).ToArray();
                summary.Set(line,9,ManagementReport.WithExhaustion(ManagementReport.Coverage(checkedFacts, idleAt, conflictAt), checkedFacts.Any(usedUp)));
                long? actual = ProductionRules.Actual(basis, n, c);
                if (actual >= 0) summary.Set(line,6,actual);
                if (actual >= e) summary.Set(line,8,actual-e);
                if (actual > 0) summary.Set(line,7,Math.Round(100m*e/actual.Value,2,MidpointRounding.AwayFromZero));
                line++; return;
            }
            if (!invalidGross.Overlaps(ids)) Scenario(6, n - c);
            if (!invalidNet.Overlaps(ids)) Scenario(8, n);
            line++;
        }
        long? Punched(IReadOnlyList<RegisterPayload> rows) => rows.Count == 0 || rows.Any(p => p.Produced is null) ? null : rows.Sum(p => (long)p.Produced!.Value);
        foreach (var group in totals.GroupBy(t => t.Customer))
        {
            foreach (var t in group)
            {
                Counts(t.Customer, Model(t.Id), t.Rejected);
                Rate(t.Customer, Model(t.Id), t.Rejected, Punched(t.Made),[t.Id]);
            }
            var entries = group.SelectMany(t => t.Rejected).ToList();
            Rate(group.Key, "Subtotal", entries, !confirmed && group.Any(t => Punched(t.Made) == null) ? null : Punched(group.SelectMany(t => t.Made).ToList()),group.Select(t=>t.Id));
        }
        Counts("Total", "", rejects);
        Rate("Overall", "", rejects, !confirmed && totals.Any(t => Punched(t.Made) == null) ? null : Punched(production),totals.Select(t=>t.Id).Append(0));
        summary.Set(++line, 0, confirmed ? "New counts include setting. Historical net counts are retained. Mixed bases need reconciliation." : "Gross uses punched minus setting. Net uses punched as entered. For blank rates check production by day, shift and model.");
        summary.Set(++line, 0, "MC cavity rates use casting output in the management report. Combined shifts include only S1 and S2. Customer totals are weighted.");
        summary.Merges.AddRange([$"A{line}:J{line}", $"A{line+1}:J{line+1}"]);
        summary.NoteRows.UnionWith([line-1,line]);
        return Xlsx.Write([sheet, summary]);
    }
}
