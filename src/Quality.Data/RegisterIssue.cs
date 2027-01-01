namespace Quality.Data;

[System.ComponentModel.DataAnnotations.Schema.Table("RegisterIssue", Schema = "qa")]
public sealed class RegisterIssue
{
    public Guid Id { get; set; }
    public int OwnerId { get; set; }
    public int ShopId { get; set; }
    public required string Station { get; set; }
    public DateOnly Date { get; set; }
    public required string Shift { get; set; }
    public string? Machine { get; set; }
    public string? Ref { get; set; }
    public int Issue { get; set; }
    public DateTime Created { get; set; }
    public DateTime? Resolved { get; set; }
    public int? ResolvedBy { get; set; }
    public int? ModelId { get; set; }
    public DateTime? FinishedAt { get; set; }
    public int? FinishedBy { get; set; }
    public Guid? EffectiveId { get; set; }
    public int? EffectiveVersion { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string? BookingState { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public bool ClosurePending { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public DateTime? HoldReviewAtUtc { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public DateTime? HoldCheckedAtUtc { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public bool RequiresReconciliation { get; set; }
    public Guid? BookingId { get; set; }
    public string? Cavity { get; set; }
}
