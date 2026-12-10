using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class GetCasesEndpoint
{
    public sealed record CaseSummary(
        int Id,
        int TenantId,
        string Title,
        string Description,
        string Status,
        bool IsFalsePositive,
        DateTime CreatedAt,
        DateTime SlaStartAt,
        DateTime SlaDeadlineAt,
        DateTime? FirstResponseAt,
        DateTime? ClosedAt,
        int? AssignedToUserId,
        string? AssignedToName,
        string TenantName,
        int AlertCount,
        DateTime ServerTimeUtc
    );

    public static IEndpointRouteBuilder MapGetCasesEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/cases", async (
            SocDbContext db,
            CancellationToken ct,
            bool includeClosed = false) =>
        {
            // Eén server-tijdstip voor alle cases in deze response.
            var serverTimeUtc = DateTime.UtcNow;

            var query = db.Cases
                .AsNoTracking()
                .AsQueryable();

            if (!includeClosed)
            {
                query = query.Where(c =>
                    c.Status != Case.CaseStatus.Gesloten);
            }

            var cases = await query
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => new CaseSummary(
                    c.Id,
                    c.TenantId,
                    c.Title,
                    c.Description,
                    c.Status.ToString(),
                    c.IsFalsePositive,
                    c.CreatedAt,
                    c.SlaStartAt,
                    c.SlaDeadlineAt,
                    c.FirstResponseAt,
                    c.ClosedAt,
                    c.AssignedToUserId,
                    c.AssignedToUser != null
                        ? c.AssignedToUser.Name
                        : null,
                    db.Tenants
                        .Where(t => t.Id == c.TenantId)
                        .Select(t => t.Name)
                        .FirstOrDefault() ?? "Onbekende klant",
                    c.Alerts.Count(),
                    serverTimeUtc
                ))
                .ToListAsync(ct);

            return Results.Ok(cases);
        })
        .RequireAuthorization("EmployeeOnly")
        .WithName("GetCases")
        .WithTags("Cases")
        .WithSummary("Haalt cases inclusief SLA-informatie op voor SOC-medewerkers");

        return app;
    }
}
