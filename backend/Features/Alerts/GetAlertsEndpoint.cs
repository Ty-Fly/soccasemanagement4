using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Alerts;

public static class GetAlertsEndpoint
{
    public static IEndpointRouteBuilder MapGetAlertsEndpoint(this IEndpointRouteBuilder app)
    {
        // Startlijst voor het dashboard. Daarna houdt SignalR de lijst bij.
        app.MapGet("/api/alerts", async (Alert.AlertStatus? status, SocDbContext db, CancellationToken ct) =>
        {
            var query = db.Alerts.AsNoTracking();

            if (status is not null)
                query = query.Where(a => a.Status == status);

            var alerts = await (
                    from a in query
                    join t in db.Tenants on a.TenantId equals t.Id
                    // US-06: Severity staat als tekst in de database, dus zelf de rangorde bepalen
                    // (wordt CASE WHEN in SQL). Anders sorteert SQL op het alfabet.
                    orderby (a.Severity == Alert.AlertSeverity.Critical ? 0
                           : a.Severity == Alert.AlertSeverity.High     ? 1
                           : a.Severity == Alert.AlertSeverity.Medium   ? 2 : 3),
                            a.CreatedAt descending                      // binnen dezelfde ernst: nieuwste eerst
                    select new AlertSummary(                            // alleen wat het scherm nodig heeft (geen RawPayload)
                        a.Id, a.TenantId, t.Name, a.Source, a.Message,
                        a.Severity.ToString(), a.Status.ToString(),
                        a.CreatedAt, a.DetectedAt, a.CaseId))
                .Take(500)                                              // na het sorteren: de 500 belangrijkste
                .ToListAsync(ct);

            return TypedResults.Ok(alerts);
        })
        .RequireAuthorization("EmployeeOnly")
        .WithName("GetAlerts")
        .WithTags("Alerts")
        .WithSummary("Lijst met alerts gesorteerd op ernst, filter optioneel op status (bijv. ?status=Open)");

        return app;
    }
}