
namespace backend.Models;

public sealed class Case
{
    public enum CaseStatus
    {
        DetectieEnAnalyse,
        Containment,
        EradicatieEnHerstel,
        PostIncident,
        Gesloten
    }

    public int Id { get; set; }
    public int TenantId { get; set; }

    public required string Title { get; set; }
    public required string Description { get; set; }

    public CaseStatus Status { get; set; } = CaseStatus.DetectieEnAnalyse;
    public bool IsFalsePositive { get; set; }

    public DateTime CreatedAt { get; set; }

    // SLA begint bij ontvangst van de oorspronkelijke alert.
    public DateTime SlaStartAt { get; set; }
    public DateTime SlaDeadlineAt { get; set; }

    // Wordt door de backend gevuld bij de eerste openbare
    // SOC-reactie aan de klant. De frontend kan dit niet instellen.
    public DateTime? FirstResponseAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public int? AssignedToUserId { get; set; }
    public User? AssignedToUser { get; set; }

    public ICollection<Alert> Alerts { get; set; } = new List<Alert>();

    // Gedeelde tijdlijn.
    public ICollection<TimelineEntry> TimelineEntries { get; set; } = new List<TimelineEntry>();
}
