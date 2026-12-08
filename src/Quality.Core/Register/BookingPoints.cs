namespace Quality.Core.Register;

/// <summary>
/// R59: the plant's six booking points (the revised rejection sheets, stages 1 to 5 with machining split into 3A and 3B). A booking
/// point is where a maker books: its stage (the station's), the reject categories booked there, the review group that verifies it
/// and the rework group whose matrix it uses. The table is configuration (<c>Register:BookingPoints</c>); the defaults below are
/// the plant's 8 Dec layout. Old bookings keep their stage and category: their booking point is derived, never stored after the fact.
/// </summary>
public sealed record BookingPoint(string Code, string Name, string Stage, IReadOnlyList<string> Categories, string ReviewGroup, string ReworkGroup);

/// <summary>R59: a group of booking points verified by one Section Incharge (the stages whose stations it covers).</summary>
public sealed record ReviewTeam(string Code, string Name, IReadOnlyList<string> Stages);

/// <summary>R59: a rework group of the rework matrix (its operations and phenomena are catalogue rows with this code as Stage).</summary>
public sealed record ReworkGroup(string Code, string Name);

public static class BookingPoints
{
    public const string G12 = "G12", G3A = "G3A", G3B4 = "G3B4", G5 = "G5";
    public static readonly IReadOnlyList<ReworkGroup> ReworkGroups = [new(G12, "Rework 1–2"), new(G3A, "Rework 3A"), new(G3B4, "Rework 3B–4"), new(G5, "Rework 5")];
    public static bool IsReworkGroup(string? s) => s is G12 or G3A or G3B4 or G5;

    public static readonly IReadOnlyList<BookingPoint> Default =
    [
        new("1", "GDC", Stages.Gdc, [RejectCategory.WarmUp, RejectCategory.Casting], "GDC+PO", G12),
        new("2", "Post Operations", Stages.PostOps, [RejectCategory.Casting], "GDC+PO", G12),
        new("3A", "Machining MR", Stages.Machining, [RejectCategory.MR, RejectCategory.Setting], "MR+CRAM", G3A),
        new("3B", "Machining CRAM", Stages.Machining, [RejectCategory.CRAM], "MR+CRAM", G3B4),
        new("4", "PT CRAM", Stages.PreTreatment, [RejectCategory.CRAM], "PT+FI", G3B4),
        new("5", "FI CRAM", Stages.Final, [RejectCategory.CRAM], "PT+FI", G5),
    ];
    public static readonly IReadOnlyList<ReviewTeam> DefaultReview =
    [
        new("GDC+PO", "GDC and Post Operations", [Stages.Gdc, Stages.PostOps]),
        new("MR+CRAM", "Machining MR and CRAM", [Stages.Machining]),
        new("PT+FI", "PT and FI CRAM", [Stages.PreTreatment, Stages.Final]),
    ];

    /// <summary>The booking point of a reject: its detection stage and category (null when none books it).</summary>
    public static BookingPoint? ForReject(IReadOnlyList<BookingPoint> points, string? stage, string? category) =>
        category is null ? null : points.FirstOrDefault(p => p.Stage == stage && p.Categories.Contains(category));
    /// <summary>The booking points at a station's stage, in table order.</summary>
    public static IReadOnlyList<BookingPoint> AtStage(IReadOnlyList<BookingPoint> points, string? stage) => points.Where(p => p.Stage == stage).ToList();
    /// <summary>The rework groups a station's stage books (through its booking points).</summary>
    public static IReadOnlySet<string> ReworkGroupsAt(IReadOnlyList<BookingPoint> points, string? stage) => points.Where(p => p.Stage == stage).Select(p => p.ReworkGroup).ToHashSet();
    /// <summary>The booking point of any booking, for reports: a reject by stage and category, a matrix rework by its booking point.</summary>
    public static BookingPoint? Of(IReadOnlyList<BookingPoint> points, string kind, RegisterPayload p) => kind switch
    {
        RegisterKinds.Rejection => ForReject(points, p.DetectionStage, p.Category),
        RegisterKinds.Rework when IsReworkGroup(p.ReworkStage) => points.FirstOrDefault(x => x.Code == p.BookingPoint),
        _ => null,
    };
}

public static class BookingPointRules
{
    /// <summary>R59: what is wrong with a configured booking-point table (the API refuses to start with a wrong one): every point
    /// has a unique code, a reject stage, known categories, a known review group and a known rework group; every review group's
    /// stages are reject stages; every reject category of every stage is booked at one point only.</summary>
    public static IReadOnlyList<string> Problems(IReadOnlyList<BookingPoint> points, IReadOnlyList<ReviewTeam> teams)
    {
        var e = new List<string>();
        foreach (var g in points.GroupBy(p => p.Code).Where(g => g.Count() > 1)) e.Add($"Booking point {g.Key} is listed {g.Count()} times.");
        foreach (var g in teams.GroupBy(t => t.Code).Where(g => g.Count() > 1)) e.Add($"Review group {g.Key} is listed {g.Count()} times.");
        foreach (var p in points)
        {
            if (string.IsNullOrWhiteSpace(p.Code) || p.Code.Length > 8) e.Add($"Booking point \"{p.Code}\": the code must be 1 to 8 characters.");
            if (!Stages.Detection.Contains(p.Stage)) e.Add($"Booking point {p.Code}: stage \"{p.Stage}\" is not a reject stage ({string.Join(", ", Stages.Detection)}).");
            foreach (var c in p.Categories.Where(c => !RejectCategory.All.Contains(c))) e.Add($"Booking point {p.Code}: \"{c}\" is not a reject category.");
            if (!teams.Any(t => t.Code == p.ReviewGroup)) e.Add($"Booking point {p.Code}: review group \"{p.ReviewGroup}\" is not listed.");
            else if (!teams.First(t => t.Code == p.ReviewGroup).Stages.Contains(p.Stage)) e.Add($"Booking point {p.Code}: review group {p.ReviewGroup} does not cover stage {p.Stage}.");
            if (!BookingPoints.IsReworkGroup(p.ReworkGroup)) e.Add($"Booking point {p.Code}: \"{p.ReworkGroup}\" is not a rework group.");
        }
        foreach (var t in teams) foreach (var s in t.Stages.Where(s => !Stages.Detection.Contains(s))) e.Add($"Review group {t.Code}: \"{s}\" is not a reject stage.");
        foreach (var g in points.SelectMany(p => p.Categories.Select(c => (p.Stage, c, p.Code))).GroupBy(x => (x.Stage, x.c)).Where(g => g.Count() > 1))
            e.Add($"{g.Key.c} at {g.Key.Stage} is booked at more than one point ({string.Join(", ", g.Select(x => x.Code))}).");
        return e;
    }
}
