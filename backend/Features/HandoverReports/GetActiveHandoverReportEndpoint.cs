using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using backend.Data;
using backend.Models;

namespace backend.Features.HandoverReports;

public static class GetActiveHandoverReportEndpoint
{
    // Bepaalt op basis van het UTC-uur welke dienst actief is (Nacht, Dag of Avond) en wat de begin-/eindtijd is
    private static (string Shift, DateTime StartsAt, DateTime EndsAt) GetShiftWindow(DateTime utcNow)
    {
        var hour = utcNow.Hour;
        var dayStart = new DateTime(utcNow.Year, utcNow.Month, utcNow.Day, 0, 0, 0, DateTimeKind.Utc);

        if (hour < 8)
            return ("Nachtdienst", dayStart, dayStart.AddHours(8));
        if (hour < 16)
            return ("Dagdienst", dayStart.AddHours(8), dayStart.AddHours(16));

        return ("Avonddienst", dayStart.AddHours(16), dayStart.AddHours(24));
    }

    // Zet een HandoverReport-entiteit om naar het exacte JSON-formaat dat de frontend verwacht
    private static object MapReport(HandoverReport r)
    {
        var (shift, startsAt, endsAt) = GetShiftWindow(r.CreatedAt);
        return new
        {
            r.Id,
            r.TenantId,
            r.Title,
            r.Content,
            Shift = shift,
            StartsAt = startsAt,
            EndsAt = endsAt,
            r.CreatedAt,
            // Sorteer items van nieuw naar oud en stuur alleen de ID's van gekoppelde cases mee
            Items = r.Items
                .OrderByDescending(i => i.CreatedAt)
                .Select(i => new
                {
                    i.Id,
                    i.HandoverReportId,
                    i.Category,
                    i.Text,
                    i.Author,
                    i.CreatedAt,
                    i.ClientId,
                    LinkedCaseIds = i.LinkedCases.Select(c => c.Id).ToList()
                })
                .ToList()
        };
    }

    public static void MapGetActiveHandoverReport(this IEndpointRouteBuilder app)
    {
        // GET-endpoint voor het overdrachtsoverzicht (huidige dienst, vorige dienst en open cases)
        app.MapGet("/api/handover-reports/active-shift", async (SocDbContext db) =>
        {
            // 1. Haal alle rapporten op inclusief hun items en de gekoppelde cases per item
            var reports = await db.HandoverReports
                .Include(r => r.Items)
                    .ThenInclude(i => i.LinkedCases)
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            // 2. Als er nog geen rapport in de database staat, maak direct een rapport voor de huidige dienst aan
            var latestReport = reports.FirstOrDefault();
            if (latestReport is null)
            {
                var now = DateTime.UtcNow;
                var (shift, _, _) = GetShiftWindow(now);
                latestReport = new HandoverReport
                {
                    TenantId = 0,
                    Title = $"{shift} - {now:yyyy-MM-dd}",
                    Content = string.Empty,
                    CreatedAt = now
                };
                db.HandoverReports.Add(latestReport);
                await db.SaveChangesAsync();
                reports.Insert(0, latestReport);
            }

            // 3. Het op één na nieuwste rapport is de overdracht van de vorige ploeg (kan null zijn)
            var previousReport = reports.Skip(1).FirstOrDefault();

            // 4. Haal alle klanten (tenants) op zodat de frontend klantnamen kan tonen in dropdowns
            var tenants = await db.Tenants
                .OrderBy(t => t.Id)
                .Select(t => new { t.Id, t.Name })
                .ToListAsync();

            // 5. Haal alle nog niet gesloten cases op als suggesties om aan de overdracht te koppelen
            var openCases = await db.Cases
                .Where(c => c.Status != Case.CaseStatus.Gesloten)
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => new
                {
                    c.Id,
                    c.Title,
                    c.TenantId,
                    TenantName = tenants
                        .Where(t => t.Id == c.TenantId)
                        .Select(t => t.Name)
                        .FirstOrDefault() ?? $"Klant {c.TenantId}"
                })
                .ToListAsync();

            // 6. Stuur het complete overzicht terug naar de frontend
            return Results.Ok(new
            {
                Current = MapReport(latestReport),
                Previous = previousReport is null ? null : MapReport(previousReport),
                SuggestedOpenCases = openCases,
                Tenants = tenants
            });
        })
        // Alleen SOC-medewerkers mogen overdrachtsrapporten inzien
        .RequireAuthorization("EmployeeOnly")
        .WithTags("Handover Reports");
    }
}