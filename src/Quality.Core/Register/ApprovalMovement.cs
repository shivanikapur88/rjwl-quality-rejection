namespace Quality.Core.Register;

public sealed partial record ManagementReport
{
    // The baseline is a snapshot. Replay only later approvals, and replace the
    // previous value of each chain instead of summing successive versions.
    private static void AddApprovalMovement(ManagementTable bridge, IReadOnlyList<Submission> records,
        IReadOnlyList<PostedFact> previous, IReadOnlyList<PostedFact> current,
        DateTime baseline, DateTime now, string period)
    {
        var links = bridge.Detail("All approved decisions since baseline", "Period", "Day / shift", "Action",
            "Booking → decision", "Reason", "Authorised by", "Approved UTC");
        var changes = bridge.Detail("Machining movements by decision", "Decision", "Measure", "Before", "After", "Change");
        var other = bridge.Detail("Other activity since baseline", "Decision", "Activity", "Before", "After", "Change");
        var check = bridge.Detail("Movement reconciliation", "Measure", "Expected change", "Listed change", "Difference", "Check");
        var byId = records.ToDictionary(s=>s.SubmissionId);
        var state = previous.ToDictionary(f=>f.SubmissionId);
        string[] names = ["Punched",RejectCategory.MR,RejectCategory.Setting,RejectCategory.CRAM,"Rework operations"];
        static long Value(PostedFact? f,string name) => f == null ? 0 : name switch
        {
            "Punched" => f.Kind == RegisterKinds.Production ? f.Payload.Produced ?? 0 : 0,
            "Rework operations" => f.Kind == RegisterKinds.Rework ? f.Payload.Operations ?? 0 : 0,
            _ => f.Kind == RegisterKinds.Rejection && f.Payload.DetectionStage == Stages.Machining &&
                 f.Payload.Category == name ? f.Payload.Quantity ?? 0 : 0
        };
        var listed = names.ToDictionary(n=>n,_=>0L);
        var incomplete = false;
        foreach (var a in records.Where(s => s.Status == SubmissionStatus.Approved &&
                     s.ApprovedAt > baseline && s.ApprovedAt <= now)
                 .OrderBy(s => s.ApprovedAt).ThenBy(s => s.ApprovalSeq))
        {
            var id = a.SubmissionId.ToString("D");
            links.Rows.Add([period, $"{a.ProductionDate:yyyy-MM-dd} / {a.ShiftCode}",
                a.Kind + (a.IsReversal ? " reversal" : a.AmendsSubmissionId.HasValue ? " amendment" : " original"),
                a.AmendsSubmissionId is Guid parent ? $"{parent:D} → {id}" : id, a.Reason, a.ApprovedBy,
                a.ApprovedAt!.Value.ToString("yyyy-MM-dd HH:mm:ss",System.Globalization.CultureInfo.InvariantCulture)]);
            var root = a;
            int depth=0;
            while (root.AmendsSubmissionId is Guid up && byId.TryGetValue(up,out var ancestor) && depth++ < records.Count)
                root = ancestor;
            if (root.AmendsSubmissionId != null || (!a.IsReversal && a.ApprovedVersion == null))
            { incomplete = true; continue; }
            state.TryGetValue(root.SubmissionId,out var before);
            PostedFact? after = null;
            if (!a.IsReversal && a.ApprovedPayload is { } p &&
                (root.Kind != RegisterKinds.Production || p.ProductionStage == null))
                after = new(root.SubmissionId,root.Kind,root.ShopId,root.ProductionDate,root.ShiftCode,p,a.ApprovedAt.Value);
            if (after == null) state.Remove(root.SubmissionId);
            else state[root.SubmissionId]=after;
            foreach (var name in names)
            {
                var x=Value(before,name);
                var y=Value(after,name);
                if (x==y) continue;
                listed[name]+=y-x;
                var detail = name == "Rework operations" ? other : changes;
                detail.Rows.Add([id,name,x,y,y-x]);
            }
        }
        foreach (var name in names)
        {
            var expected=current.Sum(f=>Value(f,name))-previous.Sum(f=>Value(f,name));
            var gap=expected-listed[name];
            check.Rows.Add([name,expected,listed[name],gap,incomplete || gap!=0 ? "Review" : "Matched"]);
        }
    }
}
