using System.Text.Json;
using backend.Data;
using backend.Features.Alerts;
using backend.Hubs;
using backend.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace backend.Services.Ingest;

public sealed record IngestObservableRequest(
    string? Type,
    string? Value,
    string? Role);

public sealed record IngestAlertRequest(
    string? ExternalId,
    string? Title,
    Alert.AlertSeverity? Severity,
    DateTime? DetectedAt,
    JsonElement? Raw,
    List<IngestObservableRequest>? Observables = null);

public sealed record IngestResult(Alert Alert, bool IsDuplicate);

public interface IIngestService
{
    Task<IngestResult> IngestAsync(
        int tenantId,
        string source,
        IngestAlertRequest request,
        CancellationToken ct);
}

public sealed class IngestService(
    SocDbContext db,
    IHubContext<SocHub> hub,
    ILogger<IngestService> logger) : IIngestService
{
    public async Task<IngestResult> IngestAsync(
        int tenantId,
        string source,
        IngestAlertRequest request,
        CancellationToken ct)
    {
        var externalId = request.ExternalId!.Trim();

        var existing = await FindExistingAsync(
            tenantId, source, externalId, ct);

        if (existing is not null)
            return new IngestResult(existing, IsDuplicate: true);

        var alert = new Alert
        {
            TenantId = tenantId,
            Source = source,
            ExternalId = externalId,
            Message = request.Title!.Trim(),
            Severity = request.Severity ?? Alert.AlertSeverity.Medium,
            DetectedAt = ToUtc(request.DetectedAt),
            RawPayload = request.Raw?.GetRawText(),
            Status = Alert.AlertStatus.Open,
            CreatedAt = DateTime.UtcNow
        };

        // De tenant wordt altijd van de alert overgenomen.
        if (request.Observables is not null)
        {
            foreach (var item in request.Observables)
            {
                alert.Observables.Add(new Observable
                {
                    TenantId = tenantId,
                    Type = item.Type!.Trim(),
                    Value = item.Value!.Trim(),
                    Role = item.Role!.Trim(),
                    CreatedAt = DateTime.UtcNow,
                    Alert = alert
                });
            }
        }

        await using var transaction =
            await db.Database.BeginTransactionAsync(ct);

        db.Alerts.Add(alert);

        try
        {
            // Alert en observables worden samen opgeslagen.
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(ct);

            foreach (var observable in alert.Observables)
                db.Entry(observable).State = EntityState.Detached;

            db.Entry(alert).State = EntityState.Detached;

            // Een identiek verzoek kan door een andere aanvraag
            // net eerder zijn opgeslagen.
            existing = await FindExistingAsync(
                tenantId, source, externalId, ct);

            if (existing is null)
                throw;

            return new IngestResult(existing, IsDuplicate: true);
        }

        logger.LogInformation(
            "Alert {AlertId} ontvangen van {Source} voor tenant {TenantId}, met {ObservableCount} observables",
            alert.Id,
            source,
            tenantId,
            alert.Observables.Count);

        // Realtime melden nadat de database-transactie is afgerond.
        await hub.Clients
            .Group(SocHub.EmployeesGroup)
            .SendAsync(
                SocHubEvents.AlertReceived,
                AlertSummary.From(alert),
                ct);

        return new IngestResult(alert, IsDuplicate: false);
    }

    private Task<Alert?> FindExistingAsync(
        int tenantId,
        string source,
        string externalId,
        CancellationToken ct) =>
        db.Alerts
            .AsNoTracking()
            .FirstOrDefaultAsync(
                a => a.TenantId == tenantId
                     && a.Source == source
                     && a.ExternalId == externalId,
                ct);

    private static DateTime? ToUtc(DateTime? value) => value switch
    {
        null => null,
        { Kind: DateTimeKind.Unspecified } d =>
            DateTime.SpecifyKind(d, DateTimeKind.Utc),
        var d => d.Value.ToUniversalTime()
    };
}