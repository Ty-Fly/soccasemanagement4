namespace backend.Models;

public sealed class Alert
{
    public enum AlertStatus
    {
        Open,
        FalsePositive,
        Promoted,
        Linked
    }

    public enum AlertSeverity
    {
        Low,
        Medium,
        High,
        Critical
    }

    public int Id { get; set; }
    public int TenantId { get; set; }

    public string Message { get; set; } = null!;
    public AlertStatus Status { get; set; } = AlertStatus.Open;

    public DateTime CreatedAt { get; set; }

    public string Source { get; set; } = "manual";
    public string? ExternalId { get; set; }

    public AlertSeverity Severity { get; set; } = AlertSeverity.Medium;
    public DateTime? DetectedAt { get; set; }
    public string? RawPayload { get; set; }

    public DateTime? ClosedAt { get; set; }
    public int? ClosedByUserId { get; set; }
    public User? ClosedByUser { get; set; }

    public int? CaseId { get; set; }
    public Case? Case { get; set; }

    public ICollection<Observable> Observables { get; set; }
        = new List<Observable>();
}