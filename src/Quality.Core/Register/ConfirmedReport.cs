namespace Quality.Core.Register;

public sealed partial record ManagementReport
{
    public bool ConfirmedRules { get; private set; }
    // Apply only to a complete scoped report, after adding exceptions. Preserve historical
    // inputs and decision history. Never invent a denominator by allocating machine counts.
    public void ApplyConfirmed(IEnumerable<PostedFact> source, IReadOnlyDictionary<Guid,string> stages,
        IReadOnlyList<ModelInfo> models, IReadOnlyDictionary<int,string> machines, Func<int,string?> customer,
        IReadOnlyCollection<PostedFact>? baseline = null, IReadOnlyList<Submission>? records = null, DateTime? baselineAt = null, IReadOnlyList<DefectOption>? catalogue = null)
    {
        if (ConfirmedRules) return;
        ConfirmedRules = true;
        var facts = source.ToArray();
        var production = facts.Where(f=>f.Kind==RegisterKinds.Production && f.Payload.ProductionStage==null).ToArray();
        var casting = production.Where(f=>stages.GetValueOrDefault(f.SubmissionId)==Stages.Gdc).ToArray();
        var machining = production.Where(f=>stages.GetValueOrDefault(f.SubmissionId)==Stages.Machining).ToArray();
        var idleGdc = IdleLookup(casting, true);
        var idleMc = IdleLookup(machining);
        // Index before splitting machine shifts across customers, models and cavities.
        var castingConflicts = ConflictLookup(casting);
        var machiningConflicts = ConflictLookup(machining);
        var names = models.ToDictionary(m=>m.Id,m=>m.ModelName);
        var dies = models.SelectMany(m=>m.Dies).ToDictionary(d=>(d.ModelId,d.Id),d=>d.CavityNo);
        string Model(RegisterPayload p) => names.GetValueOrDefault(p.ModelId??0,"Unknown");
        string Machine(RegisterPayload p) => machines.GetValueOrDefault(p.MachineId??0,"Unknown");
        string Cavity(RegisterPayload p) => Model(p)+" / "+dies.GetValueOrDefault((p.ModelId??0,p.DieId??0),"Unknown");
        static decimal? Rate(long n,long? d) => PlantRates.Percent(n,d);
        static long Qty(IEnumerable<PostedFact> rows) => rows.Sum(f=>(long)(f.Payload.Quantity??0));
        var mr = facts.Where(f=>f.Kind==RegisterKinds.Rejection && f.Payload.Category==RejectCategory.MR).ToArray();
        var setup = facts.Where(f=>f.Kind==RegisterKinds.Rejection && f.Payload.Category==RejectCategory.Setting).ToArray();
        // Only remove legacy scenario rows in the definitions table. Catalogue
        // labels are data, even if they happen to match a report heading.
        var definitions = Section("Calculation definitions");
        definitions.Rows.RemoveAll(r => r[0] is "Net input" or "Cavity rate" or "Gross input");
        definitions.Rows.Add(["MC MR","MR excluding setting","Gross less setting or historical net","Check coverage"]);
        definitions.Rows.Add(["Coverage","Recorded combinations only","Missing is different from zero","Flagged rates are provisional"]);
        definitions.Rows.Add(["DPR comparison","Internal arithmetic","Selected entries","Not signed DPR acceptance"]);
        foreach(var item in Section("Executive summary").Breakdown.Where(t=>t.Name=="Data completeness"))
            foreach(var row in item.Rows.Where(r=>r[0] is "Production basis")) row[1]=InputBasis(machining);
        var stage=new ManagementTable("Stage performance", ["Stage","Rejects","Production","Setting","Rate %","Coverage"], []);
        Tables[Tables.FindIndex(t=>t.Name==stage.Name)] = stage;

        var detail=Section("Machine and cavity");
        detail.Breakdown.RemoveAll(t=>t.Name.Contains(" | "));
        var summary=Section("Executive summary").Detail("Machining balance","A gross","B incl. setting","C setting","D actual","E actual MR","MR balance","MR %");
        // A setting deduction exhausting positive gross needs traceable context for CRAM.
        // Never add CRAM to the MR numerator or compare CRAM quantity with gross.
        var exhausted=ExhaustedLookup(machining.Concat(facts.Where(f=>f.Kind==RegisterKinds.Rejection && f.Payload.DetectionStage==Stages.Machining)));
        string McCoverage(IEnumerable<PostedFact> group) => WithExhaustion(Coverage(group,idleMc),group.Any(exhausted));
        var net=ProductionRules.Net(machining,setup);
        long e=Qty(mr), c=Qty(setup);
        summary.Rows.Add([ProductionRules.Classify(machining.Select(f => f.Payload)) is ProductionRules.Basis.Gross or ProductionRules.Basis.Idle ?
            machining.Sum(f=>(long)(f.Payload.Produced??0)) : null,e+c,c,net,e,net>=e ? net-e : null,Rate(e,net)]);
        var status=Section("Executive summary").Detail("Machining coverage","Basis","Coverage","Balance");
        status.Rows.Add([InputBasis(machining),McCoverage(machining.Concat(mr).Concat(setup)),"After setting and MR only"]);
        var cells=detail.Detail("Casting production","Cell","Machine","Model / cavity","Wheels");
        foreach(var g in casting.GroupBy(f=>(f.Payload.CastingCell,f.Payload.MachineId,f.Payload.ModelId,f.Payload.DieId)))
            cells.Rows.Add([g.Key.CastingCell??"Historical",Machine(g.First().Payload),IdleRow(g.First()) ? "Idle machine" : Cavity(g.First().Payload),g.Sum(f => (long?)f.Payload.Produced)]);
        // R124: the state of the production a later stage is rated on: casting for PO and every cavity rate, machining for PT and FI.
        var castingRejects=facts.Where(f=>f.Kind==RegisterKinds.Rejection && f.Payload.DetectionStage==Stages.Gdc &&
            RejectCategory.CountsAsRejection(f.Payload.Category)).ToArray();
        var castingRows=casting.Concat(castingRejects).ToArray();
        var machiningRows=machining.Concat(mr).Concat(setup).ToArray();
        string SourceState(IEnumerable<PostedFact> group, bool cast, string dimension)
        {
            var rows=(cast ? castingRows : machiningRows).AsEnumerable();
            var first=group.First().Payload;
            if (dimension=="Model") rows=rows.Where(f=>f.Payload.ModelId==first.ModelId);
            else if (dimension=="Machine") rows=rows.Where(f=>f.Payload.MachineId==first.MachineId);
            else if (dimension=="Cavity") rows=rows.Where(f=>f.Payload.ModelId==first.ModelId && f.Payload.DieId==first.DieId);
            else if (dimension=="Customer")
            {
                var name=first.ModelId is int id ? customer(id) : null;
                rows=rows.Where(f=>f.Payload.ModelId is int m && customer(m)==name);
            }
            var set=rows.ToArray();
            return set.Length==0 ? "" : cast ? CastingCoverage(set,false,idleGdc) : Coverage(set,idleMc,machiningConflicts);
        }
        // R126: a reject of a model on a day without a usable count of that model, by the same rule at all five stages.
        var castDays=DailyProduction(casting,[]); var machinedDays=DailyProduction(machining,setup);
        bool MissesDay(PostedFact f, bool cast) => f.Kind==RegisterKinds.Rejection && f.Payload.Category!=RejectCategory.Setting &&
            f.Payload.ModelId is int id && (cast ? castDays : machinedDays).GetValueOrDefault(id)?.ContainsKey(f.ProductionDate)!=true;
        // R125: what the cavity rates of every stage are known to lack, for the summary
        var cavityStates=new List<string>(); bool unresolved=false;
        // R127: the CRAM found at machining is rated and checked like PT and FI. It has its own table, and it is no part of the MC row.
        var stageStates=new Dictionary<string,string>();
        foreach(var code in new[]{Stages.Gdc,Stages.Machining,PlantRates.MachiningCram,Stages.PostOps,Stages.PreTreatment,Stages.Final})
        {
            bool cramAtMc=code==PlantRates.MachiningCram;
            bool mc=code==Stages.Machining, downstream=cramAtMc || code is Stages.Final or Stages.PreTreatment;
            var counts=code is Stages.Gdc or Stages.PostOps ? casting : machining;
            var rejects=facts.Where(f=>f.Kind==RegisterKinds.Rejection && f.Payload.DetectionStage==(cramAtMc ? Stages.Machining : code) &&
                (mc ? f.Payload.Category==RejectCategory.MR : cramAtMc ? f.Payload.Category==RejectCategory.CRAM : RejectCategory.CountsAsRejection(f.Payload.Category))).ToArray();
            // without a rejection there is nothing to rate: MC already shows this production
            if (cramAtMc && rejects.Length==0) continue;
            // R112 (plant reply C6): PT and FI use machining actual production, excluding setting.
            string basis=downstream?"MC actual excluding setting":"Casting";
            var part=detail.Detail(code+" | Approved counts","Group","Name","Rejects","Production","Rate %","Source","Coverage");
            foreach(var dimension in new[]{"Stage","Model","Customer","Machine","Cavity"})
            {
                bool cavity=dimension=="Cavity";
                string Key(PostedFact f)
                {
                    var p=f.Payload;
                    return dimension switch {
                        "Stage"=>code, "Model"=>Model(p), "Machine"=>Machine(p), "Cavity"=>Cavity(p),
                        _=>p.ModelId is int id ? customer(id)??"Unassigned" : "Unassigned" };
                }
                var prod=cavity?casting:counts;
                bool unmapped=dimension=="Machine" && code is Stages.PostOps or Stages.PreTreatment or Stages.Final;
                var dimensionalCounts = dimension is "Machine" or "Stage" ? prod : prod.Where(f => !IdleRow(f));
                bool actual=(mc || downstream) && !cavity;
                var entries=rejects.Where(f => !unmapped || f.Payload.MachineId != null).Concat(unmapped ? [] : dimensionalCounts).Concat(actual && !unmapped ? setup : []);
                // Names need not be unique. A display label must never join two cavity or machine ids.
                var grouped=entries.GroupBy(f=>(Label:Key(f), Id:dimension switch {
                    "Machine"=>f.Payload.MachineId, "Model" or "Cavity"=>f.Payload.ModelId, _=>null },
                    Die: cavity?f.Payload.DieId:null));
                foreach(var g in grouped.OrderBy(g=>g.Key.Label))
                {
                    var made=g.Where(f=>f.Kind==RegisterKinds.Production).ToList();
                    var lost=Qty(g.Where(f=>f.Kind==RegisterKinds.Rejection && f.Payload.Category!=RejectCategory.Setting));
                    var picked=g.Where(f=>f.Payload.Category==RejectCategory.Setting);
                    var d=ProductionRules.Net(made,actual ? picked : []);
                    // Resolve by identifier. A real catalogue name can include a placeholder word.
                    bool known = g.All(f => dimension switch {
                        "Model" => f.Payload.ModelId is int id && names.ContainsKey(id),
                        "Cavity" => f.Payload.ModelId is int id && names.ContainsKey(id) &&
                            f.Payload.DieId is int die && dies.ContainsKey((id,die)),
                        "Machine" => f.Payload.MachineId is int id && machines.ContainsKey(id),
                        "Customer" => f.Payload.ModelId is int id && !string.IsNullOrWhiteSpace(customer(id)),
                        _ => true
                    });
                    bool mixed=downstream && !cavity && ProductionRules.Classify(made.Select(f=>f.Payload))==ProductionRules.Basis.Mixed;
                    var rate=unmapped || mixed || !known ? null : Rate(lost,d);
                    var check = unmapped ? "Mapping pending" : mixed ? "Mixed basis" :
                        !known ? "Mapping pending" : code == Stages.Gdc ? CastingCoverage(g,cavity,idleGdc) :
                        mc && !cavity ? McCoverage(g) :
                        // R112 (review L4): setting above the machining count leaves no actual production; the kit says the same.
                        d == null ? actual && ProductionRules.Classify(made.Select(f=>f.Payload)) is ProductionRules.Basis.Gross ? "Check deductions" : "Missing production" :
                        d == 0 ? lost > 0 ? "Rejects at zero" : "Zero production" :
                        lost > d ? "Check deductions" : cavity || downstream ? "Period comparison" : "Recorded";
                    // R124: a stage without its own count is rated on an earlier stage's production. Say what is known to be wrong with
                    // that production, and never let one model's count hide another's.
                    if (!unmapped && known && !mixed && code != Stages.Gdc && (!mc || cavity))
                        check = WithSourceGaps(check, g, actual, SourceState(g, cavity || code == Stages.PostOps, dimension));
                    var conflicts = cavity || code is Stages.Gdc or Stages.PostOps ? castingConflicts : machiningConflicts;
                    if ((code == Stages.Gdc || (mc && !cavity)) ? g.Any(conflicts) : made.Any(conflicts))
                        check = WithConflict(check);
                    // A cavity is compared with its casting over the whole period, not by the day.
                    if (cavity) cavityStates.Add(check);
                    else if (!unmapped && g.Any(f=>MissesDay(f,code is Stages.Gdc or Stages.PostOps))) check=WithMissingDay(check);
                    if (!known && !unmapped && lost>0 && dimension is "Model" or "Cavity" or "Machine") unresolved=true;   // R128 (W7): a machine that is not in the master too
                    // R112 (Sonnet review L7): PT and FI show the setting deducted from their machining denominator (gross counts only).
                    if(dimension=="Stage") stageStates[code]=check;
                    if(dimension=="Stage" && cramAtMc) part.Rows.Add([dimension,code,lost,d,rate,basis,check]);
                    else if(dimension=="Stage") stage.Rows.Add([code,lost,d,mc?c:downstream && ProductionRules.Classify(made.Select(f=>f.Payload)) is ProductionRules.Basis.Gross ? Qty(picked) : null,rate,check]);
                    else part.Rows.Add([dimension,g.Key.Label,lost,d,rate,cavity?"Casting by model and cavity":unmapped?"Mapping pending":mc?InputBasis(made):basis,check]);
                }
            }
        }
        // A read-only queue of exceptions from the selected approved facts.
        // Never infer a downstream machine link, move a posting or allocate it twice.
        var reconciliation=Tables.SingleOrDefault(t=>t.Name=="Daily reconciliation") ?? detail;
        var mapping=reconciliation.Detail("Downstream link review","Stage","Machine","Production source","Quantity","Bookings","Check");
        foreach (var g in facts.Where(f=>f.Kind==RegisterKinds.Rejection &&
            f.Payload.MachineId != null && f.Payload.DetectionStage is Stages.PostOps or Stages.PreTreatment or Stages.Final &&
            RejectCategory.CountsAsRejection(f.Payload.Category))
            .GroupBy(f=>(f.Payload.DetectionStage,f.Payload.MachineId)).OrderBy(g=>g.Key.DetectionStage).ThenBy(g=>g.Key.MachineId))
            mapping.Rows.Add([g.Key.DetectionStage, Machine(g.First().Payload),g.Key.DetectionStage==Stages.PostOps?"GDC":"MC",
                Qty(g),g.Count(),g.Key.MachineId is int id && machines.ContainsKey(id) ? "Mapping pending" : "Review required"]);
        var follow=reconciliation.Detail("Later positive output in selection","Day","Shift","Stage","Machine","Model / cavity","Next day observed","Booking","Follow-up");
        var pending = reconciliation.Detail("Output exceptions",
            "Day","Shift","Stage","Cell","Machine","Model / cavity","Category","Quantity","Gross input","Setting in group","Check","Booking");
        // One denominator per production day for the combined downstream loss.
        var countsByDay = machining.ToLookup(x => x.ProductionDate);
        var setupByDay = setup.ToLookup(x => x.ProductionDate);
        ManagementTable? alert = null;
        foreach (var day in facts.Where(f => f.Kind == RegisterKinds.Rejection &&
            (f.Payload.DetectionStage == Stages.Machining && f.Payload.Category == RejectCategory.CRAM ||
             f.Payload.DetectionStage is Stages.PreTreatment or Stages.Final && RejectCategory.CountsAsRejection(f.Payload.Category)))
            .GroupBy(f => f.ProductionDate).OrderBy(g => g.Key))
        {
            var baseUnits = ProductionRules.Net(countsByDay[day.Key], setupByDay[day.Key]);
            var dayLoss = Qty(day);
            if (baseUnits is null || dayLoss <= baseUnits) continue;
            alert ??= reconciliation.Detail("Daily CRAM excess", "Day", "Stage", "Quantity", "Actual production", "Excess", "Coverage", "Booking");
            var incomplete = reconciliation.Breakdown.Where(t=>t.Name=="Production checks").SelectMany(t=>t.Rows).Any(r=>
                Equals(r[0],day.Key.ToString("yyyy-MM-dd")) && r[^1] is string label &&
                label.Contains("Missing production",StringComparison.Ordinal));
            foreach (var f in day.OrderBy(x => x.SubmissionId))
                alert.Rows.Add([day.Key.ToString("yyyy-MM-dd"), f.Payload.DetectionStage, f.Payload.Quantity, baseUnits, dayLoss-baseUnits, incomplete?"Missing production":"Recorded", f.SubmissionId.ToString()]);
        }
        foreach (var code in new[]{Stages.Gdc,Stages.Machining})
        {
            bool gdc = code == Stages.Gdc;
            var output = gdc ? casting : machining;
            var idle = gdc ? idleGdc : idleMc;
            var counts = output.ToLookup(Bucket);
            var setting = setup.GroupBy(Bucket).ToDictionary(g=>g.Key,g=>Qty(g));
            // Keep local overruns visible even when other machines mask them.
            var rejected = facts.Where(f=>f.Kind==RegisterKinds.Rejection && f.Payload.DetectionStage==code &&
                (gdc ? RejectCategory.CountsAsRejection(f.Payload.Category) : f.Payload.Category==RejectCategory.MR))
                .GroupBy(Bucket).ToDictionary(g=>g.Key,g=>Qty(g));
            var totals = output.GroupBy(Bucket).ToDictionary(g=>g.Key,g=>(
                Gross:ProductionRules.Classify(g.Select(x=>x.Payload))==ProductionRules.Basis.Gross,
                Input:g.Sum(x=>(long)(x.Payload.Produced??0))));
            (DateOnly,int?,int?,string?,int?) Bucket(PostedFact f) =>
                (f.ProductionDate,f.Payload.MachineId,f.Payload.ModelId,
                    gdc ? f.Payload.CastingCell : null,gdc ? f.Payload.DieId : null);
            // Positive counts are observations only. Never allocate a loss across dates.
            var later = output.Where(f=>f.Payload.Produced>0 && f.Payload.ModelId!=null && f.Payload.MachineId!=null &&
                    (!gdc || f.Payload.DieId!=null && f.Payload.CastingCell!=null))
                .GroupBy(f=>Link(f)).ToDictionary(g=>g.Key,g=>g.Select(x=>x.ProductionDate).Distinct().Order().ToArray());
            (int?,int?,string?,int?) Link(PostedFact f) =>
                (f.Payload.MachineId,f.Payload.ModelId,gdc ? f.Payload.CastingCell : null,gdc ? f.Payload.DieId : null);
            foreach (var f in facts.Where(f=>f.Kind==RegisterKinds.Rejection && f.Payload.DetectionStage==code &&
                (gdc ? RejectCategory.CountsAsRejection(f.Payload.Category) : f.Payload.Category is RejectCategory.MR or RejectCategory.Setting or RejectCategory.CRAM))
                .OrderBy(f=>f.ProductionDate).ThenBy(f=>f.ShiftCode).ThenBy(f=>f.SubmissionId))
            {
                var k = Bucket(f);
                var made = counts[k].Where(x => x.ShiftCode == f.ShiftCode).ToArray();
                var positive = made.Any(x=>x.Payload.Produced>0);
                var total=totals.GetValueOrDefault(k);
                var used=setting.GetValueOrDefault(k);
                // A negative actual count is invalid. Keep the contributing punches visible.
                var actual = total.Input - (total.Gross ? used : 0);
                var overrun = positive && actual>=0 && rejected.GetValueOrDefault(k)>actual &&
                    (gdc || f.Payload.Category==RejectCategory.MR || total.Gross && f.Payload.Category==RejectCategory.Setting);
                var invalid=overrun || !gdc && exhausted(f) || total.Gross && used>total.Input;
                if (positive && !invalid && (!total.Gross || f.Payload.Category==RejectCategory.Setting || total.Input!=used)) continue;
                var reason = invalid ? "Check deductions" : positive || idle(f) || made.Any(x=>x.Payload.Produced==0) ? "Rejects at zero" : "Missing production";
                var next=later.GetValueOrDefault(Link(f))?.FirstOrDefault(d=>d>f.ProductionDate);
                follow.Rows.Add([f.ProductionDate.ToString("yyyy-MM-dd"),f.ShiftCode,code,Machine(f.Payload),Cavity(f.Payload),
                    next.HasValue && next.Value!=default ? next.Value.ToString("yyyy-MM-dd") : null,f.SubmissionId.ToString(),
                    invalid ? "Check deductions" : next.HasValue && next.Value!=default ? "Observation only" : "No later count in selection"]);
                pending.Rows.Add([f.ProductionDate.ToString("yyyy-MM-dd"),f.ShiftCode,code,gdc ? f.Payload.CastingCell : null,Machine(f.Payload),
                    Cavity(f.Payload),f.Payload.Category,f.Payload.Quantity,total.Gross ? total.Input : null,gdc ? null : used,reason,f.SubmissionId.ToString()]);
            }
        }
        // R124: the PO, PT and FI bookings whose model has no usable production in the selection. Listed, never moved or allocated.
        var unsupported = reconciliation.Detail("Downstream source exceptions",
            "Day","Shift","Stage","Model / cavity","Category","Quantity","Production source","Production","Check","Booking");
        foreach (var code in new[]{Stages.PostOps,Stages.PreTreatment,Stages.Final})
        {
            bool cast = code == Stages.PostOps;
            var made = (cast ? casting : machining).ToLookup(f=>f.Payload.ModelId);
            var used = setup.ToLookup(f=>f.Payload.ModelId);
            foreach (var g in facts.Where(f=>f.Kind==RegisterKinds.Rejection && f.Payload.DetectionStage==code &&
                RejectCategory.CountsAsRejection(f.Payload.Category)).GroupBy(f=>f.Payload.ModelId).OrderBy(g=>g.Key))
            {
                var counts = made[g.Key].ToArray();
                var total = ProductionRules.Net(counts, cast ? [] : used[g.Key]);
                var reason = ModelGap(counts, total, Qty(g), !cast);
                if (reason == null) continue;
                foreach (var f in g.OrderBy(f=>f.ProductionDate).ThenBy(f=>f.ShiftCode).ThenBy(f=>f.SubmissionId))
                    unsupported.Rows.Add([f.ProductionDate.ToString("yyyy-MM-dd"),f.ShiftCode,code,Cavity(f.Payload),f.Payload.Category,
                        f.Payload.Quantity,cast ? "GDC" : "MC",total,reason,f.SubmissionId.ToString()]);
            }
        }
        // R125: the bookings behind each cavity rate that has no usable casting count of its own cavity. Listed, never moved or allocated.
        var cavityGaps = reconciliation.Detail("Cavity source exceptions",
            "Day","Shift","Stage","Model / cavity","Category","Quantity","Production","Check","Booking");
        var castByCavity = casting.ToLookup(f=>(f.Payload.ModelId,f.Payload.DieId));
        foreach (var code in new[]{Stages.Machining,PlantRates.MachiningCram,Stages.PostOps,Stages.PreTreatment,Stages.Final})
            foreach (var g in facts.Where(f=>IsAt(f,code))
                .GroupBy(f=>(f.Payload.ModelId,f.Payload.DieId)).OrderBy(g=>g.Key))
            {
                var counts = castByCavity[g.Key].ToArray();
                var total = ProductionRules.Net(counts, []);
                if (ModelGap(counts, total, Qty(g), false) is not { } reason) continue;
                foreach (var f in g.OrderBy(f=>f.ProductionDate).ThenBy(f=>f.ShiftCode).ThenBy(f=>f.SubmissionId))
                    cavityGaps.Rows.Add([f.ProductionDate.ToString("yyyy-MM-dd"),f.ShiftCode,code,Cavity(f.Payload),f.Payload.Category,
                        f.Payload.Quantity,total,reason,f.SubmissionId.ToString()]);
            }
        var plant = new PlantContext(facts, f=>f.Kind==RegisterKinds.Production ? stages.GetValueOrDefault(f.SubmissionId) : f.Payload.DetectionStage, stageStates,
            f=>f.Payload.ModelId is not int id || !names.ContainsKey(id), f=>MissesDay(f,OnCasting(f)), f=>stages.GetValueOrDefault(f.SubmissionId)==Stages.Gdc && castingConflicts(f),
            f=>stages.GetValueOrDefault(f.SubmissionId)==Stages.Machining && machiningConflicts(f), idleGdc, Model, Machine, customer);
        AddPlantSummary(plant, baseline, records ?? [], baselineAt);
        AddDieWise(plant, models, catalogue);
        var left=CompareRates(reconciliation, facts, casting, machining, setup, castDays, machinedDays, Model, Cavity);
        foreach (var completeness in Section("Executive summary").Breakdown.Where(t=>t.Name=="Data completeness"))
        {
            // R128 (W7): one word for one state. Only a missing count is incomplete; a counted zero with rejects, or counts in conflict, need a review.
            foreach (var row in completeness.Rows.Where(r=>r[0] is "Production" && r[1] is "Incomplete"))
                if (Section("Daily reconciliation").Breakdown.Single(t=>t.Name=="Production checks").Rows.Select(r=>r[^1] as string ?? "").Where(s=>s!="Zero production").ToArray() is { Length: >0 } checks) row[1]=Completeness(checks);
            completeness.Rows.Insert(1,["Casting production", castingRows.Length==0 ? "No entries" : Completeness([CastingCoverage(castingRows,false,idleGdc)])]);
            completeness.Rows.Insert(2,["Cavity production", cavityStates.Count==0 ? "No entries" : Completeness(cavityStates)]);
        }
        NameMissingDays(left, facts.Any(f=>f.Kind==RegisterKinds.Rejection && f.Payload.Category!=RejectCategory.Setting));
        // R125: the summary says Clear only when no table of this report shows a gap, whichever stage, model or cavity it is in.
        if (unresolved || left.Rows.Any(r=>r[6] is not "Warm-up shown apart") || pending.Rows.Count + unsupported.Rows.Count + cavityGaps.Rows.Count > 0 || ShowsGap(records is { Count: > 0 }))
            foreach (var row in Section("Executive summary").Breakdown.Where(t=>t.Name=="Data completeness").SelectMany(t=>t.Rows).Where(r=>r[0] is "Exceptions"))
                row[1]="Review required";
        definitions.Rows.Add(["Downstream source","PO, PT and FI rejects","Model production in the selection","Review only. No allocation."]);
        definitions.Rows.Add(["Cavity source","MC MR, PO, PT and FI rejects","Casting of the same cavity in the selection","Review only. No allocation."]);
        definitions.Rows.Add(["Management rate","Every approved reject","All recorded production in the selection","Loss stays on detection day"]);
        definitions.Rows.Add(["Analysis rate","Rejects on days with a count","Production of those days, by model","Closed days only. Warm-up shown apart."]);
        definitions.Rows.Add(["Output exceptions","GDC and MC only","Selected shifts","Review only. No allocation."]);
        definitions.Rows.Add(["Cavity comparison","Casting by model and cavity","Selected period","Casting date basis pending"]);
        definitions.Rows.Add(["Later output","Selected shifts","Observation only","Loss stays on detection day"]);
        definitions.Rows.Add(["Downstream machines","PO uses casting","PT and FI use machining","Machine link pending"]);
        var trace = facts.Where(f => f.Kind == RegisterKinds.Rework && f.Payload.CastingDate != null).ToList();
        if (trace.Count > 0)
        {
            var table = Section("Recorded rework decisions").Detail("Approved rework by casting",
                "Point","Operation","Phenomenon","Cell","Machine","Model / cavity","Cast on","Shift","Operations");
            foreach (var g in trace.GroupBy(f => (f.Payload.BookingPoint, f.Payload.ReworkOperation, f.Payload.Defect,
                f.Payload.CastingCell, f.Payload.MachineId, f.Payload.ModelId, f.Payload.DieId, f.Payload.CastingDate, f.Payload.CastingShift)))
            {
                var p = g.First().Payload;
                table.Rows.Add([p.BookingPoint,p.ReworkOperation,p.Defect,p.CastingCell,p.MachineId == null ? null : Machine(p),
                    Cavity(p),p.CastingDate?.ToString("yyyy-MM-dd"),p.CastingShift,g.Sum(f => (long)(f.Payload.Operations ?? 0))]);
            }
        }

        definitions.Rows.Add(["PT and FI","Stage rejects","MC actual production excluding setting","Selected period, no cohort matching"]);
        definitions.Rows.Add(["Cavity rate","Stage rejects","Casting for same model and cavity","Selected period, no cohort matching"]);
        definitions.Rows.Add(["No production","Count on detection day","No daily rate","No automatic carry-forward"]);
        var bridge=Section("Plant Head review");
        // R112 (plant reply D10): the Plant Head compares from the start of the production day.
        bridge.Detail("Reporting baseline","Status","Comparison").Rows.Add(["Confirmed","Start of the production day"]);
    }
}
