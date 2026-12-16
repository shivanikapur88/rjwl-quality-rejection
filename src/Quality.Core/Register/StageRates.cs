namespace Quality.Core.Register;

/// <summary>Approved production and rejection by detection stage. Never spread throughput across cavities.</summary>
public static class StageRates
{
    public static void AddStageRates(this ManagementReport report, IEnumerable<PostedFact> facts,
        IReadOnlyDictionary<Guid,string> stages, IReadOnlyList<ModelInfo> models,
        IReadOnlyDictionary<int,string> machines, Func<int,string?> customer)
    {
        var target = report.Tables.Single(t => t.Name == "Machine and cavity");
        var names = models.ToDictionary(m => m.Id, m => m.ModelName);
        var cavities = models.SelectMany(m => m.Dies).ToDictionary(d => (d.ModelId,d.Id), d => d.CavityNo);
        var source = facts.Where(f => f.Kind is RegisterKinds.Production or RegisterKinds.Rejection)
            .Where(f => f.Kind != RegisterKinds.Production || f.Payload.Produced != 0)
            .Where(f => f.Kind != RegisterKinds.Rejection || f.Payload.DetectionStage != Stages.Machining ||
                f.Payload.Category is RejectCategory.MR or RejectCategory.Setting)
            .GroupBy(f => f.Kind == RegisterKinds.Rejection ? f.Payload.DetectionStage : stages.GetValueOrDefault(f.SubmissionId));
        foreach (var stage in source.OrderBy(g => g.Key switch { Stages.Gdc => 0, Stages.Machining => 1, Stages.PostOps => 2, Stages.PreTreatment => 3, _ => 4 }))
        {
            if (stage.Key is not (Stages.Gdc or Stages.Machining or Stages.PostOps or Stages.PreTreatment or Stages.Final)) continue;
            var mc = stage.Key == Stages.Machining;
            var casting = stage.Key == Stages.Gdc;
            var part = target.Detail(stage.Key + (mc ? " | MR only • gross and net input scenarios" : " | Detection stage • approved counts"),
                "Group","Name","Rejects","Production",mc ? "Setting" : "Coverage",mc ? "Gross %" : "Rate %",mc ? "Net %" : "Basis");
            string Model(int? id) => names.GetValueOrDefault(id ?? 0, "Unknown");
            foreach (var dimension in new[] { "Stage", "Model", "Customer", "Machine", "Cavity" })
            {
                (int?, int?, string) Key(PostedFact f)
                {
                    var p = f.Payload;
                    return dimension switch
                    {
                        "Stage" => (null, null, stage.Key),
                        "Model" => (p.ModelId, null, Model(p.ModelId)),
                        "Customer" => (null, null, p.ModelId is int m ? customer(m) ?? "Unassigned" : "Unassigned"),
                        "Machine" => (p.MachineId, null, machines.GetValueOrDefault(p.MachineId ?? 0,"Unknown")),
                        _ => (p.ModelId, p.DieId, Model(p.ModelId) + " / " + cavities.GetValueOrDefault((p.ModelId ?? 0,p.DieId ?? 0),"Unknown"))
                    };
                }
                var noDenominator = dimension == "Cavity" && !casting;
                var input = stage.Where(f => !noDenominator || f.Kind == RegisterKinds.Rejection);
                foreach (var group in input.GroupBy(Key).OrderBy(g => g.Key.Item3))
                {
                    long made = 0, rejected = 0, setting = 0;
                    bool complete = !noDenominator, grossOk = true;
                    foreach (var cell in group.GroupBy(f => (f.ProductionDate, f.ShiftCode, f.Payload.MachineId, f.Payload.ModelId,
                        Die: casting ? f.Payload.DieId : null)))
                    {
                        var units = cell.Where(f => f.Kind == RegisterKinds.Production).Sum(f => (long)(f.Payload.Produced ?? 0));
                        var rejects = cell.Where(f => f.Kind == RegisterKinds.Rejection);
                        var losses = rejects.Where(f => mc ? f.Payload.Category == RejectCategory.MR :
                            RejectCategory.CountsAsRejection(f.Payload.Category)).Sum(f => (long)(f.Payload.Quantity ?? 0));
                        var setup = !mc ? 0 : rejects.Where(f => f.Payload.Category == RejectCategory.Setting).Sum(f => (long)(f.Payload.Quantity ?? 0));
                        if (units <= 0 || losses > units || cell.Key.MachineId == null || cell.Key.ModelId == null ||
                            (casting && cell.Key.Die == null)) complete = false;
                        if (losses + setup > units) grossOk = false;
                        made += units;
                        rejected += losses;
                        setting += setup;
                    }
                    decimal? Rate(long n) => complete && n > 0 ? Math.Round(100m * rejected / n, 2, MidpointRounding.AwayFromZero) : null;
                    if (dimension == "Stage")
                    {
                        report.Tables.SingleOrDefault(t => t.Name == "Stage performance")?.Rows.Add([stage.Key, rejected,
                            complete ? made : null, mc ? setting : null, grossOk ? Rate(made-setting) : null, mc ? Rate(made) : null]);
                        continue;
                    }
                    part.Rows.Add([dimension, group.Key.Item3, rejected, complete ? made : null,
                        mc ? setting : noDenominator ? "No cavity count" : complete ? "Matched" : "Check counts",
                        grossOk ? Rate(made - setting) : null, mc ? Rate(made) : noDenominator ? "Quantity only" : "Stage count"]);
                }
            }
        }
    }
}
