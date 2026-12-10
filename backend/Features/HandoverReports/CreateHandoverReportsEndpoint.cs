using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using backend.Data;
using backend.Models;

namespace backend.Features.HandoverReports;

// Optionele gegevens voor het handmatig starten van een nieuw overdrachtsrapport
public record CreateHandoverReportRequest(
    string? Title = null,
    string? Content = null,
    int TenantId = 0
);

public static class CreateHandoverReportEndpoint
{
    public static void MapCreateHandoverReport(this IEndpointRouteBuilder app)
    {
        // POST-endpoint om een nieuw overdrachtsrapport (nieuwe dienst/shift) aan te maken
        app.MapPost("/api/handover-reports", async (
            CreateHandoverReportRequest? request,
            SocDbContext db) =>
        {
            // Gebruik altijd UTC voor consistente tijdregistratie over diensten heen
            var now = DateTime.UtcNow;

            // Vul standaardwaarden in als titel of inhoud niet zijn meegegeven
            var report = new HandoverReport
            {
                TenantId = request?.TenantId ?? 0,
                Title = string.IsNullOrWhiteSpace(request?.Title)
                    ? $"Overdracht {now:yyyy-MM-dd HH:mm} UTC"
                    : request.Title.Trim(),
                Content = request?.Content?.Trim() ?? string.Empty,
                CreatedAt = now
            };

            // Voeg het rapport toe aan de context en schrijf weg naar de database
            db.HandoverReports.Add(report);
            await db.SaveChangesAsync();

            // Geef HTTP 201 Created terug met de locatie en het aangemaakte rapport
            return Results.Created($"/api/handover-reports/{report.Id}", report);
        })
        // Alleen toegankelijk voor SOC-medewerkers
        .RequireAuthorization("EmployeeOnly")
        .WithTags("Handover Reports");
    }
}