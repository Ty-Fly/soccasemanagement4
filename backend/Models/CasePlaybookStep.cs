using Microsoft.EntityFrameworkCore;

namespace backend.Models;

[PrimaryKey(nameof(CaseId), nameof(StepId))]
public sealed class CasePlaybookStep
{
    public int CaseId { get; set; }
    public Case Case { get; set; } = null!;

    public required string StepId { get; set; }
    public string? SkipReason { get; set; }

    public int TimelineEntryId { get; set; }
    public TimelineEntry TimelineEntry { get; set; } = null!;
}
