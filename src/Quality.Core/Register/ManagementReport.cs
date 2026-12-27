namespace Quality.Core.Register;

public sealed record ManagementTable(string Name, string[] Columns, List<object?[]> Rows)
{
    public List<ManagementTable> Breakdown { get; } = [];
    /// <summary>R128: set when the rows were left out of this answer (see <see cref="ManagementReport.ForScreen"/>): how many there are.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public int? OmittedRows { get; init; }
    public ManagementTable Detail(string title, params string[] headings)
    {
        var part = new ManagementTable(title, headings, []);
        Breakdown.Add(part);
        return part;
    }
}
public sealed partial record ManagementReport(string Month, string Shift, bool Synthetic, string BaselineUtc,
    string GeneratedUtc, List<ManagementTable> Tables)
{
    /// <summary>R127: the one production day of a daily report (yyyy-MM-dd). Null: the whole month.</summary>
    public string? Day { get; private init; }
    public bool AssignedShops { get; internal set; }
    private string PeriodName => (Day ?? Month) + (AssignedShops ? " • Assigned shops only" : "");
    public void AddExceptions(IReadOnlyList<Submission> selected, (int Open, int Confirmed) issues, int unclosed)
    {
        var exceptions = Tables.Single(t => t.Name == "Open review").Detail("Exception summary", "Check", "Count");
        exceptions.Rows.Add(["Missing machine counts (MC)", Tables.Single(t => t.Name == "Daily reconciliation").Breakdown.Single(x => x.Name == "Production checks")
            .Rows.Count(x => x[^1] is string label && label.Contains("Missing production",StringComparison.Ordinal))]);
        var settled = RegisterService.Settled(selected);
        foreach (var status in new[] { SubmissionStatus.Submitted, SubmissionStatus.Verified, SubmissionStatus.Returned })
            exceptions.Rows.Add([status, selected.Count(x => x.Status == status && !settled.Contains(x.SubmissionId))]);
        exceptions.Rows.Add(["HOLD awaiting cavity confirmation", issues.Open]);
        exceptions.Rows.Add(["HOLD awaiting booking or closure", issues.Confirmed]);
        exceptions.Rows.Add(["Rework reconciliation", Tables.Single(t => t.Name == "Recorded rework decisions").Breakdown.Single(x => x.Name == "Rework checks").Rows.Sum(x => (int)x[2]!)]);
        exceptions.Rows.Add(["Unclosed shifts with entries", unclosed]);
        UpdateStatus(exceptions);
    }

    // Excel has one repeating title range per worksheet. Keep the original main tabs
    // first. Move whole tables to continuation tabs before the headings would change.
    private IEnumerable<(ManagementTable data,string tab,string parent)> PrintTables()
    {
        var more=new List<(ManagementTable,string,string)>();
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in Tables)
        {
            ManagementTable Copy(ManagementTable t) => new(t.Name,t.Columns,t.Rows);
            var main=Copy(source);
            var group=main;
            int Cost(ManagementTable t) => Math.Max(1,t.Rows.Sum(row=>row.OfType<string>().Select(s=>s.Length>18 || s.Contains((char)10) ? (Xlsx.TextHeight(s,30)+29)/30 : 1).DefaultIfEmpty(1).Max()))+
                2*t.Rows.Count(r=>r.Any(c=>c is string label &&
                    (label.Contains("production",StringComparison.OrdinalIgnoreCase) || label.Contains("Check") ||
                     label.Contains("Review") || label.Contains("zero") || label.Contains("Conflicting"))));
            var used=Cost(main);
            foreach(var part in source.Breakdown)
            {
                var size=Cost(part);
                // Reserve a readable name even for inline sections, so an unrelated
                // section growing onto its own sheet never renumbers this one.
                var stem="D "+string.Concat(part.Name.Select(ch=>"[]:*?/\\|".Contains(ch)?'-':ch));
                var title=stem[..Math.Min(stem.Length,31)].TrimEnd(' ',(char)39);
                for(int n=2;!names.Add(title);n++)
                {
                    var suffix=" "+n;
                    title=stem[..Math.Min(stem.Length,31-suffix.Length)].TrimEnd()+suffix;
                }
                if (used+size+5>23)
                {
                    group=Copy(part);
                    more.Add((group,title[..Math.Min(31,title.Length)].TrimEnd(),source.Name));
                    used=size;
                }
                else
                {
                    group.Breakdown.Add(part);
                    used+=size+5;
                }
            }
            yield return (main,source.Name,source.Name);
        }
        foreach(var item in more) yield return item;
    }

    // R123. State whose figures each table holds. Tables take the Machine Shop's
    // entries unless listed here. Stage tables carry their stage code in the name.
    internal static string ScopeOf(string name) => name switch
    {
        "Stage performance" or "Calculation definitions" or "All stages by station" or "Approved rework by casting" => "All stages",
        "Received after shift close" => "All shops",
        "Casting production" => Stages.Gdc,
        "Downstream link review" or "Downstream source exceptions" => "PO • PT • FI",
        "Cavity source exceptions" => "MC • PO • PT • FI",
        Calculation or "Which percentage is which" or "Casting and plant rejection by group" or "Machining and CRAM by group" or "Plant rejection by defect" or
            "Quantities by approval status" or "Official figures: reported and revised" or "Effect of each approval on the official rate" or "Official adjustment check" => "All stages",
        "GDC rejection by cell and machine" => Stages.Gdc,
        DieWise or "Cavity and plant totals" or "Cavity rejection by defect" or "Bookings behind cavity rejection" or "Rate comparison" or "Rejects outside the analysis rate" or "Rejects on days without a count" => "All stages",
        "Later positive output in selection" or "Output exceptions" => "GDC • MC",
        _ => name.Contains(" | ") ? name[..name.IndexOf(" | ",StringComparison.Ordinal)] : "Machine Shop"
    };

    private static string ScopeNote(ManagementTable table)
    {
        var parts=table.Breakdown.Prepend(table).ToArray();
        var stages=string.Join(" • ",parts.Where(t=>t.Name.Contains(" | ")).Select(t=>ScopeOf(t.Name)).Distinct());
        var own=table.Name.Contains(" | ") ? stages : ScopeOf(table.Name);
        // Name a table on the same sheet when its scope differs from the first one.
        var other=parts.Skip(1).Where(t=>!t.Name.Contains(" | ") && ScopeOf(t.Name)!=own)
            .Select(t=>$"{t.Name}: {ScopeOf(t.Name)}").Distinct().ToList();
        if(own!=stages && stages!="") other.Add("Stage tables: "+stages);
        return string.Join("    /    ",other.Prepend(own));
    }

    public byte[] Workbook()
    {
        const string indexName="Report index";
        var index=new Xlsx.SheetBuilder(indexName) {FrozenRows=6,MeasureRows=true,IndexPage=true,ColumnWidths=[52,38,38,12]};
        index.Merges.AddRange(["A1:D1","A2:D2","A3:D3","A4:D4","A5:D5"]);
        index.Set(0,0,$"REPORT INDEX   /   {PeriodName}   /   {Shift}")
             .Set(1,0,(Synthetic?"SYNTHETIC DATA   /   ":"")+"Select a section in column A to open it.")
             .Set(2,0,"Select a parent report in column B to return to its summary.")
             .Set(3,0,"D tabs contain overflow tables. Each report links back here from row 2.")
             .Set(4,0,"Row counts exclude headings. Do not add totals across reports.")
             .Set(5,0,"Open section").Set(5,1,"Parent report").Set(5,2,"Worksheet").Set(5,3,"Rows");
        index.HeaderRows.Add(5);
        index.NoteRows.UnionWith([1,2,3,4]);
        var links=new List<(ManagementTable Table,string Parent,string Tab,int Row)>();
        var sheets=PrintTables().Select(item =>
        {
        var (table,tab,parent)=item;
        links.Add((table,parent,tab,1));
        var widths=Enumerable.Range(0,Math.Max(7,table.Breakdown.Append(table).Max(t=>t.Columns.Length)))
            .Select(i=>table.Breakdown.Append(table).Any(t=>t.Columns.ElementAtOrDefault(i) is "Reason" or "Remarks" or "Note") ? 62 :
                i==0 ? 32 : i>=7 ? 24 : 30).ToArray();
        // Excel can filter only a contiguous range. Keep the original on-screen order,
        // and leave interleaved subtotal reports outside the sortable range.
        static bool IsTotal(object?[] row) => row[0] is "Total" || row.Length>1 && row[1] is "Subtotal";
        int sortable=table.Rows.TakeWhile(row=>!IsTotal(row)).Count();
        if(table.Rows.Skip(sortable).Any(row=>!IsTotal(row))) sortable=0;
        var sheet = new Xlsx.SheetBuilder(tab) { FrozenRows = 6, MeasureRows=true, CompactPage = table.Breakdown.Count>0,
            FilterRange = sortable == 0 ? null : $"A6:{Xlsx.ColName(table.Columns.Length-1)}{sortable+6}",
            ColumnWidths = widths };
        sheet.Links["A2"]=(indexName,1);
        if(tab!=parent) sheet.Links["A4"]=(parent,1);
        void Write(int row, int col, string heading, object? value)
        {
            sheet.Set(row,col,value);
            if (heading is "Coverage" or "Check" or "State" or "Comparison" or "Basis" or "Link" or "Status" or "Source" &&
                value is string label && label.Split(" · ").Any(s=>s is "Conflicting counts" or "Review" or "Review required"
                    or "Missing production" or "Rejects at zero" or "Check deductions" or "Mixed basis" or "Basis pending"
                    or "Mapping pending" or "Incomplete" or "Above target" or "Review age" or "Includes zero" or "Zero production" or DieWiseReport.Above or MissingDay))
                sheet.WarningCells.Add((row,col));
        }
        if (table.Rows.Count > 0)
        {
            int[] bars = table.Name switch {
                "Defect Pareto" => [1,3], "Machine defect heatmap" => [2,3],
                "Period trends" or "Daily reconciliation" => [3], "HOLD and ageing" => [4], _ => []
            };
            foreach (var col in bars)
                sheet.BarRanges.Add($"{Xlsx.ColName(col)}7:{Xlsx.ColName(col)}{6+table.Rows.Count}");
        }
        sheet.Merges.AddRange(["A1:G1", "A2:G2", "A3:G3", "A4:G4", "A5:G5"]);
        sheet.HeaderRows.Add(5);
        for (var i = 0; i < table.Columns.Length; i++)
            if (table.Rows.Any(row => row[i] is int or long or decimal)) sheet.RightHeaders.Add((5, i));
        sheet.NoteRows.UnionWith([1, 2, 3, 4]);
        sheet.Set(0, 0, $"QUALITY    /    {table.Name}     •     {PeriodName}    /    {Shift}")
            .Set(1, 0, (Synthetic ? "SYNTHETIC DATA     •     " : "") + "OPEN REPORT INDEX    /    Approved figures only. Open reviews and test decisions are separate.")
            .Set(2, 0, $"Baseline IST    {DateTimeOffset.Parse(BaselineUtc, System.Globalization.CultureInfo.InvariantCulture).ToOffset(TimeSpan.FromMinutes(330)):yyyy-MM-dd HH:mm}        •        Generated IST    {DateTimeOffset.Parse(GeneratedUtc, System.Globalization.CultureInfo.InvariantCulture).ToOffset(TimeSpan.FromMinutes(330)):yyyy-MM-dd HH:mm}        •        All times are plant time (IST)")
            .Set(3, 0, (tab==parent ? "Scope: " : "Back to "+parent+"    /    Scope: ")+
                ScopeNote(table)+
                (ConfirmedRules ? "    /    Production-day baseline. Check coverage. A dash means unavailable." :
                    "    /    Check the production basis and coverage."))
            .Set(4, 0, parent switch {
                "Open review" when ConfirmedRules => "Pending counts by station cover all stages. Late receipts cover every shop. Adjustments are a subset.",
                "HOLD and ageing" => "Machine Shop • Holds raised in this period. Hours stop at closure. Review changed booking links separately.",
                "Machine defect heatmap" => "MR intensity within each machine. Review flagged rates against shift counts.",
                "DPR reconciliation" => "Preview using approved entries for the selected shifts, including open days. Compare with the signed DPR separately.",
                "Stage performance" => "Traceable stages only. Never add throughput across stages. MC includes MR only, with setting shown separately.",
                DieWise => "Casting-related rejection by cavity, on the day it was found. MR is not included. Where PO, PT and FI belong is awaiting plant confirmation.",
                Calculation => "Official figures. CR and plant rejection use casting production. MR and CRAM use gross machining less setting. Never add percentages.",
                "Period trends" => "Rates use summed units on recorded days. April year start is provisional. Check day coverage before comparing.",
                "Machine and cavity" => "Do not add groups together. Each group shows the same wheels. Cavity rates require casting production.",
                "Recorded rework decisions" => "Pass % covers recorded decisions, including earlier versions. Closed rework totals stay fixed. Check opening quantities physically.",
                "Recurring MR defects" => "Two bookings do not establish that the same wheel failed twice.",
                "Plant Head review" => "Review production coverage before using this comparison. Changes include late approvals, amendments and reversals. Check the signed DPR.",
                "Top five MR defects" => "Includes ties at fifth place. Cumulative share includes every defect through that row.",
                _ => "Review the production basis with the shift owner. This report does not replace the signed DPR."
            });
        if (table.Rows.Count == 0) sheet.Set(6, 0, "No matching entries");
        for (var r = 0; r < table.Rows.Count; r++)
            if (IsTotal(table.Rows[r])) sheet.TotalRows.Add(r + 6);
        for (var i = 0; i < table.Columns.Length; i++) sheet.Set(5, i, table.Columns[i]);
        for (var r = 0; r < table.Rows.Count; r++)
            for (var c = 0; c < table.Columns.Length; c++) Write(r + 6, c, table.Columns[c], table.Rows[r][c]);
        var line = 8 + table.Rows.Count;
        if (table.Name=="MR wheels by machine" && table.Rows.Count>0)
            sheet.BarRanges.Add($"B7:{Xlsx.ColName(table.Columns.Length-1)}{6+table.Rows.Count}");
        foreach (var detail in table.Breakdown)
        {
            links.Add((detail,parent,tab,line+1));
            sheet.Merges.Add($"A{line+1}:G{line+1}");
            sheet.NoteRows.Add(line);
            sheet.Set(line++, 0, detail.Name);
            sheet.HeaderRows.Add(line);
            for (var i = 0; i < detail.Columns.Length; i++)
            {
                sheet.Set(line, i, detail.Columns[i]);
                if (detail.Rows.Any(row => row[i] is int or long or decimal))
                    sheet.RightHeaders.Add((line, i));
            }
            line++;
            if (detail.Rows.Count == 0) sheet.Set(line++, 0, "No matching entries");
            if (detail.Name == "MR wheels by machine" && detail.Rows.Count > 0)
                sheet.BarRanges.Add($"B{line+1}:{Xlsx.ColName(detail.Columns.Length-1)}{line+detail.Rows.Count}");
            foreach (var row in detail.Rows)
            {
                for (var i = 0; i < row.Length; i++) Write(line, i, detail.Columns[i], row[i]);
                line++;
            }
            line++;
        }
        return sheet;
        }).ToList();
        int row=6;
        // Wide tables continue in several parts. Number them so that each link is distinct.
        var repeated=links.GroupBy(x=>(x.Parent,x.Table.Name)).ToDictionary(g=>g.Key,g=>g.ToList());
        foreach(var link in links.OrderBy(x=>Tables.FindIndex(t=>t.Name==x.Parent)))
        {
            var same=repeated[(link.Parent,link.Table.Name)];
            index.Set(row,0,link.Table.Name+(same.Count>1 ? $"  •  Part {same.IndexOf(link)+1} of {same.Count}" : "")).Set(row,1,link.Parent).Set(row,2,link.Tab).Set(row,3,link.Table.Rows.Count);
            index.Links[$"A{row+1}"]=(link.Tab,link.Row);
            index.Links[$"B{row+1}"]=(link.Parent,1);
            row++;
        }
        if (CavitySheet is { } cavities)
        {
            var layout = cavities.Report.Sheet($"QUALITY    /    {DieWise}     •     {PeriodName}    /    {Shift}{(Synthetic ? "     •     SYNTHETIC DATA" : "")}", cavities.Models, cavities.Casting, cavities.After, cavities.Aliases);
            layout.Links["A2"] = (indexName, 1);
            sheets.Add(layout);
            index.Set(row, 0, "Die-wise rejection, plant column layout").Set(row, 1, DieWise).Set(row, 2, DieWiseReport.SheetName).Set(row, 3, Math.Max(0, layout.Rows.Count - DieWiseReport.FirstRow - 1));
            index.Links[$"A{row + 1}"] = (DieWiseReport.SheetName, 1);
            index.Links[$"B{row + 1}"] = (DieWise, 1);
        }
        sheets.Add(index);
        return Xlsx.Write(sheets);
    }

    public static ManagementReport Build(string month, string shift, bool synthetic, DateTime baseline, DateTime now,
        IReadOnlyList<PostedFact> current, IReadOnlyList<PostedFact> previous, IReadOnlyList<ModelInfo> models,
        IReadOnlyDictionary<int, string> machines, Func<int,string?> customer, IReadOnlyList<Submission> records,
        IReadOnlyList<PostedFact>? priorMonth = null, decimal? target = null,
        IReadOnlyList<PostedFact>? history = null, DateOnly? through = null, bool confirmedRules = false, DateOnly? only = null,
        DateTime? reworkFinalUtc = null, IReadOnlyList<Submission>? openingRework = null,
        DateTime? openingUtc = null, IReadOnlyList<Submission>? scopedRework = null)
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
        var idleMc = IdleLookup(current);
        var start = DateOnly.ParseExact(month+"-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        // R127: a daily report holds one day. The earlier days of its month are in the history, for the month to date.
        var from0 = only ?? start; var period0 = only?.ToString("yyyy-MM-dd") ?? month;
        var usedUp = ExhaustedLookup(current);
        var usedUpEarlier = ExhaustedLookup((history ?? priorMonth ?? []).Where(f => f.ProductionDate < from0));
        bool Exhausted(PostedFact f) => f.ProductionDate < from0 ? usedUpEarlier(f) : usedUp(f);
        object?[] Figures(IEnumerable<PostedFact> group) => Calculate(group, null);
        object?[] Calculate(IEnumerable<PostedFact> group, Func<PostedFact,bool>? idleAt, Func<PostedFact,bool>? conflicts = null)
        {
            var rows = group.ToList();
            var mr = Qty(rows, RejectCategory.MR);
            var setting = Qty(rows, RejectCategory.Setting);
            var counts = rows.Where(f=>f.Kind==RegisterKinds.Production).ToArray();
            if (confirmedRules || counts.Any(f=>f.Payload.GrossMachining==true))
            {
                var d = ProductionRules.Net(counts,rows);
                return [counts.Length==0 ? null : Made(rows),setting,mr,d is > 0 ? Math.Round(100m*mr/d.Value,2,MidpointRounding.AwayFromZero) : null, confirmedRules ? WithExhaustion(Coverage(rows,idleAt,conflicts),rows.Any(Exhausted)) : null];
            }
            var complete = true;
            var gross = true;
            var net = true;
            foreach (var cell in rows.GroupBy(f => (f.ProductionDate, f.ShiftCode, f.Payload.ModelId, f.Payload.MachineId)))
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
        string[] measures = confirmedRules ? ["Punched", "Setting", "MR", "MR %", "Coverage"] : ["Punched", "Setting", "MR", "MR ÷ (punched − setting) %", "MR ÷ punched %"];
        var totals = Add("Shift comparison", ["Shift", ..measures]);
        if (basis.Count > 0) totals.Rows.Add(["Total", ..Figures(basis)]);
        foreach (var g in basis.GroupBy(f => f.ShiftCode).OrderBy(g => g.Key)) totals.Rows.Add([g.Key, ..Figures(g)]);
        var day = Add("Daily reconciliation", ["Day", ..measures]);
        foreach (var g in basis.GroupBy(f => f.ProductionDate).OrderBy(g => g.Key)) day.Rows.Add([g.Key.ToString("yyyy-MM-dd"), ..Figures(g)]);
        var first = DateOnly.ParseExact(month+"-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var trend = day.Detail("Calendar trend", ["Day", ..measures]);
        var byDate = basis.ToLookup(f => f.ProductionDate);
        for (var i = 0; i < (only is null ? DateTime.DaysInMonth(first.Year, first.Month) : 1); i++)
        {
            var date = from0.AddDays(i);
            trend.Rows.Add([date.ToString("yyyy-MM-dd"), ..(byDate.Contains(date) ? Figures(byDate[date]) : new object?[5])]);
        }
        var machinesWithLoss = basis.Where(f => f.Kind == RegisterKinds.Rejection)
            .Select(f => (f.ProductionDate,f.ShiftCode,f.Payload.MachineId)).ToHashSet();
        var conflictAt = ConflictLookup(basis);
        object?[] CurrentFigures(IEnumerable<PostedFact> group) => Calculate(group, idleMc, conflictAt);
        var flagged = new Dictionary<(DateOnly, string, int?), string>();
        var gaps = day.Detail("Production checks", "Day", "Shift", "Machine", "Model", "Check");
        foreach (var g in basis.GroupBy(f => (f.ProductionDate, f.ShiftCode, f.Payload.ModelId, f.Payload.MachineId)).OrderBy(g => g.Key))
        {
            var numbers = CurrentFigures(g);
            var reason = confirmedRules ? (numbers[4] is "Recorded" ? null : numbers[4] as string) : numbers[0] is null ? "Missing production" :
                numbers[0] is 0L ? "Zero production" : numbers[4] is null && numbers[3] is null ? "Check production and MR" :
                numbers[3] is null ? "Check setting and gross production" : null;
            if (confirmedRules && g.All(IdleRow) && machinesWithLoss.Contains((g.Key.ProductionDate,g.Key.ShiftCode,g.Key.MachineId))) continue;
            if (reason != null) gaps.Rows.Add([g.Key.ProductionDate.ToString("yyyy-MM-dd"), g.Key.ShiftCode, Machine(g.First()),
                g.Key.ModelId is int id ? Model(id) : numbers[0] is 0L ? "Idle machine" : "Unassigned", reason]);
            if (reason != null) flagged[(g.Key.ProductionDate, g.Key.ShiftCode, g.Key.MachineId)] = reason;
        }
        if (confirmedRules)
        {
            // R124: every booking of each machine and shift with a check, once, so that a warning can be followed to its entries.
            var behind = day.Detail("Bookings behind production checks", "Day", "Shift", "Machine", "Model", "Entry", "Quantity", "Booking");
            foreach (var f in basis.Concat(current.Where(f => Reject(f) && f.Payload.Category == RejectCategory.CRAM && usedUp(f))).Where(f => flagged.ContainsKey((f.ProductionDate, f.ShiftCode, f.Payload.MachineId)))
                .OrderBy(f => f.ProductionDate).ThenBy(f => f.ShiftCode, StringComparer.Ordinal).ThenBy(f => f.Payload.MachineId).ThenBy(f => f.Kind, StringComparer.Ordinal).ThenBy(f => f.SubmissionId))
                behind.Rows.Add([f.ProductionDate.ToString("yyyy-MM-dd"), f.ShiftCode, Machine(f), f.Payload.ModelId is int id ? Model(id) : IdleRow(f) ? "Idle machine" : "Unassigned",
                    f.Kind == RegisterKinds.Production ? "Production" : f.Payload.Category, (long?)(f.Kind == RegisterKinds.Production ? f.Payload.Produced : f.Payload.Quantity), f.SubmissionId.ToString()]);
        }
        var compare = totals.Detail("Monthly comparison", "Period", measures[3], measures[4], "Target %");
        void MonthRow(string period, IEnumerable<PostedFact> facts, decimal? limit)
        {
            var row = Figures(facts.Where(f => f.Kind == RegisterKinds.Production ||
                (Reject(f) && f.Payload.Category is RejectCategory.MR or RejectCategory.Setting)));
            compare.Rows.Add([period, row[3], row[4], limit]);
        }
        MonthRow(period0, basis, target);
        if (first.Year > 1) MonthRow(first.AddMonths(-1).ToString("yyyy-MM"), priorMonth ?? [], null);
        var known = totals.Detail("Recorded production", "Shift", "Known count", "Coverage");
        foreach (var g in basis.GroupBy(x => x.ShiftCode).OrderBy(g => g.Key))
            known.Rows.Add([g.Key, g.Any(x=>x.Payload.Produced.HasValue) ? Made(g) : null,
                confirmedRules ? (string)Figures(g)[4]! : Figures(g)[0] is null ? "Incomplete" : "Recorded"]);
        var clients = Add("Customer and model", ["Customer", "Model", ..measures]);
        foreach (var g in basis.Where(f => !(f.Kind == RegisterKinds.Production && f.Payload.ModelId == null && f.Payload.Produced == 0)).GroupBy(f => Customer(f.Payload.ModelId ?? 0)).OrderBy(g => g.Key))
        {
            foreach (var m in g.GroupBy(f => f.Payload.ModelId ?? 0).OrderBy(m => m.Key)) clients.Rows.Add([g.Key, Model(m.Key), ..CurrentFigures(m)]);
            clients.Rows.Add([g.Key, "Subtotal", ..CurrentFigures(g)]);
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
        long? Punched(IReadOnlyList<PostedFact> facts) =>
            Figures(facts.Where(f => f.Kind == RegisterKinds.Production ||
                (Reject(f) && f.Payload.Category is RejectCategory.MR or RejectCategory.Setting)))[0] as long?;
        var baselineCount = Punched(previous);
        var currentCount = Punched(current);
        bridge.Rows.Add(["Punched", baselineCount, currentCount - baselineCount, currentCount]);
        foreach (var category in new[]{RejectCategory.MR, RejectCategory.Setting, RejectCategory.CRAM}) Compare(category, rows => Qty(rows, category));
        Compare("Rework operations", rows => rows.Where(f => f.Kind == RegisterKinds.Rework).Sum(f => (long)(f.Payload.Operations ?? 0)));
        if (confirmedRules)
        {
            // One period movement, regardless of how many decisions led to it.
            object?[] Mc(IEnumerable<PostedFact> facts) => Figures(facts.Where(f => f.Kind == RegisterKinds.Production ||
                (Reject(f) && f.Payload.Category is RejectCategory.MR or RejectCategory.Setting)));
            var from = Mc(previous);
            var to = Mc(current);
            var period = $"{period0} / {shift}";
            var rates = bridge.Detail("Machining MR • production-day baseline", "Period", "Previous %", "Change (pp)", "Revised %", "Coverage");
            rates.Rows.Add([period, from[3], from[3] is decimal x && to[3] is decimal y ? y-x : null, to[3], to[4]]);
            AddApprovalMovement(bridge, records, previous, current, baseline, now, period);
        }
        var queue = Add("Open review", "Shift", "Submitted", "Verified", "Returned", "Oldest (hours)");
        var settled = RegisterService.Settled(records);
        foreach (var g in records.Where(s => s.Status is SubmissionStatus.Submitted or SubmissionStatus.Verified or SubmissionStatus.Returned && !settled.Contains(s.SubmissionId)).GroupBy(s => s.ShiftCode).OrderBy(g => g.Key))
            queue.Rows.Add([g.Key, g.Count(s => s.Status == SubmissionStatus.Submitted), g.Count(s => s.Status == SubmissionStatus.Verified),
                g.Count(s => s.Status == SubmissionStatus.Returned), Math.Max(0, (int)(now - g.Min(s => s.CreatedAt)).TotalHours)]);
        // The confirmed profile closes at the start of production day three. Live callers
        // supply the calendar boundary. Library-only builds use the 06:00 IST default.
        var freeze = reworkFinalUtc ?? (confirmedRules ? first.AddMonths(1).AddDays(2)
            .ToDateTime(new TimeOnly(0,30), DateTimeKind.Utc) : DateTime.MaxValue);
        var outcomes = Add("Recorded rework decisions", "Shift", "Pass", "Fail", "Pass %", "Current pass", "Current fail");
        var checks = outcomes.Detail("Rework checks", "Shift", "Awaiting result", "Reconciliation required");
        var reworkRecords = scopedRework ?? records;
        var children = reworkRecords.Where(x => x.AmendsSubmissionId.HasValue).ToLookup(x => x.AmendsSubmissionId!.Value);
        foreach (var shiftRows in reworkRecords.Where(s => s.Kind == RegisterKinds.Rework && s.AmendsSubmissionId == null).GroupBy(s => s.ShiftCode).OrderBy(g => g.Key))
        {
            int pass = 0, fail = 0, currentPass = 0, currentFail = 0, unknown = 0, awaiting = 0;
            foreach (var root in shiftRows)
            {
                var chain = new List<Submission> { root };
                var seen = new HashSet<Guid> { root.SubmissionId };
                for (int i=0; i<chain.Count; ++i)
                    foreach (var child in children[chain[i].SubmissionId])
                        if (seen.Add(child.SubmissionId)) chain.Add(child);
                var effective = chain.Skip(1).Where(x=>x.Status==SubmissionStatus.Approved && x.ApprovedAt.HasValue)
                    .OrderBy(x=>x.ApprovedAt).ThenBy(x=>x.ApprovalSeq).LastOrDefault() ?? root;
                var active = !effective.IsReversal && root.Status is SubmissionStatus.Approved or SubmissionStatus.Verified or SubmissionStatus.Submitted;
                var results = root.Decisions.Where(d=>Decisions.IsOutcome(d.Decision) && d.DecidedAt < freeze && d.DecidedAt <= now).ToList();
                pass += results.Count(d=>d.Decision == Decisions.ReworkPass);
                fail += results.Count(d=>d.Decision == Decisions.ReworkFail);
                if (!active) continue;
                var candidates = results.Where(d=>d.VersionNo == root.CurrentVersion).ToList();
                if (candidates.Count == 0) { awaiting++; continue; }
                if (candidates.Count != 1) { unknown++; continue; }
                var result = candidates.Single();
                var binding = RegisterService.BindResult(root, result, chain);
                if (!binding.Known) { unknown++; continue; }
                if (binding.Id != effective.SubmissionId || binding.Version != (effective.ApprovedVersion ?? effective.CurrentVersion))
                { unknown++; continue; }
                if (result.Decision == Decisions.ReworkPass) currentPass++; else currentFail++;
            }
            outcomes.Rows.Add([shiftRows.Key, pass, fail, Rate(pass, pass+fail), currentPass, currentFail]);
            checks.Rows.Add([shiftRows.Key, awaiting, unknown]);
        }
        if (openingUtc is DateTime opened && opened <= now && openingRework is { Count: > 0 })
        {
            // This is an inspection list. A PASS/FAIL is never evidence of a physical stock count.
            ManagementTable? carried = null;
            var priorChildren = openingRework.ToLookup(x=>x.AmendsSubmissionId);
            foreach (var root in openingRework.Where(x=>x.AmendsSubmissionId==null && x.Kind==RegisterKinds.Rework &&
                x.Status==SubmissionStatus.Approved && x.ApprovedAt<opened).OrderBy(x=>x.SubmissionId))
            {
                var priorChain = new List<Submission>{root};
                var seen = new HashSet<Guid>{root.SubmissionId};
                for (int i=0; i<priorChain.Count; i++)
                    foreach (var child in priorChildren[priorChain[i].SubmissionId])
                        if (seen.Add(child.SubmissionId)) priorChain.Add(child);
                var effective = priorChain.Where(x=>x.Status==SubmissionStatus.Approved && x.ApprovedAt<opened)
                    .OrderBy(x=>x.ApprovedAt).ThenBy(x=>x.ApprovalSeq).Last();
                if (effective.IsReversal) continue;
                var results = root.Decisions.Where(d=>d.VersionNo==root.CurrentVersion && Decisions.IsOutcome(d.Decision)
                    && d.DecidedAt<freeze && d.DecidedAt<=now).ToList();
                bool Matches(SubmissionDecision d)
                {
                    var bound=RegisterService.BindResult(root,d,priorChain);
                    return bound.Known && bound.Id==effective.SubmissionId && bound.Version==(effective.ApprovedVersion??effective.CurrentVersion);
                }
                if (results.Any(d=>d.DecidedAt<opened && Matches(d))) continue;
                carried ??= outcomes.Detail("Opening rework for physical verification", "Day", "Shift", "Booking", "Quantity", "Pass", "Fail", "Awaiting result");
                var late = results.Where(d=>d.DecidedAt>=opened && Matches(d)).ToArray();
                carried.Rows.Add([root.ProductionDate.ToString("yyyy-MM-dd"),root.ShiftCode,root.SubmissionId.ToString(),
                    effective.Current.Operations ?? effective.Current.Quantity, late.Count(d=>d.Decision==Decisions.ReworkPass),late.Count(d=>d.Decision==Decisions.ReworkFail),late.Length==0?1:0]);
            }
        }
        var report = new ManagementReport(month, shift, synthetic, baseline.ToString("u"), now.ToString("u"), tables) { Day = only?.ToString("yyyy-MM-dd") };
        report.Analytics(first, through ?? current.Select(f => f.ProductionDate).DefaultIfEmpty(first).Max(),
            current, previous, history ?? priorMonth ?? [], records, Machine, Model, Defect, Figures, measures, target, confirmedRules, from0, scopedRework == null ? current : PostedView.Resolve(scopedRework));
        return report;
    }
}
