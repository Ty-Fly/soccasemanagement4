using backend.Models;

namespace backend.Features.Alerts;

/// <summary>
/// Wat de frontend van een alert te zien krijgt, in de lijst én via SignalR.
/// Bewust zonder RawPayload: die kan groot en gevoelig zijn.
/// </summary>
public sealed record AlertSummary(
    int Id,
    int TenantId,
    string TenantName,      // US-06 AC2/AC3: klantnaam uit de database
    string Source,
    string Message,
    string Severity,
    string Status,
    DateTime CreatedAt,
    DateTime? DetectedAt,
    int? CaseId)
{
    public static AlertSummary From(Alert a, string tenantName) => new(
        a.Id, a.TenantId, tenantName, a.Source, a.Message,
        a.Severity.ToString(), a.Status.ToString(),
        a.CreatedAt, a.DetectedAt, a.CaseId);
}