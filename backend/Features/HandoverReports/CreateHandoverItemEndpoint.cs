using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using backend.Data;
using backend.Models;

namespace backend.Features.HandoverReports;

// DTO (Data Transfer Object) met de gegevens die de frontend meestuurt bij het aanmaken van een overdrachtsitem
public record CreateHandoverItemRequest(
    HandoverItemCategory Category,
    string Text,
    int? ClientId,
    List<int>? LinkedCaseIds = null
);

public static class CreateHandoverItemEndpoint
{
    public static void MapCreateHandoverItem(this IEndpointRouteBuilder app)
    {
        // POST-endpoint om een nieuw aandachtspunt toe te voegen aan een bestaand overdrachtsrapport
        app.MapPost("/api/handover-reports/{reportId}/items", async (
            int reportId,
            CreateHandoverItemRequest request,
            SocDbContext db,
            HttpContext httpContext) =>
        {
            // 1. Validatie: een overdrachtsitem mag niet leeg zijn
            if (string.IsNullOrWhiteSpace(request.Text))
            {
                return Results.BadRequest(new { message = "Tekst voor het overdrachtsitem is verplicht." });
            }

            // 2. Controleer of het opgegeven overdrachtsrapport bestaat in de database
            var report = await db.HandoverReports.FindAsync(reportId);
            if (report is null)
            {
                return Results.NotFound(new { message = "Overdrachtsrapport niet gevonden." });
            }

            // 3. Haal de naam van de ingelogde medewerker op uit de JWT-token claims
            var authorName = httpContext.User.FindFirstValue("name")
                             ?? httpContext.User.FindFirstValue(ClaimTypes.Name)
                             ?? "SOC Analist";

            // 4. Bouw het nieuwe HandoverItem-object op met het huidige UTC-tijdstip
            var item = new HandoverItem
            {
                HandoverReportId = reportId,
                Category = request.Category,
                Text = request.Text.Trim(),
                Author = authorName,
                CreatedAt = DateTime.UtcNow,
                ClientId = request.ClientId
            };

            // 5. Als er case-ID's zijn meegestuurd, zoek die cases op en koppel ze aan dit item
            if (request.LinkedCaseIds is { Count: > 0 })
            {
                // Voorkom dubbele koppelingen door eerst op unieke ID's te filteren
                var distinctIds = request.LinkedCaseIds.Distinct().ToList();
                var cases = await db.Cases
                    .Where(c => distinctIds.Contains(c.Id))
                    .ToListAsync();

                foreach (var c in cases)
                {
                    item.LinkedCases.Add(c);
                }
            }

            // 6. Sla het item (en de gekoppelde cases) op in SQL Server
            db.HandoverItems.Add(item);
            await db.SaveChangesAsync();

            // 7. Geef HTTP 201 Created terug met een plat object (voorkomt circulaire JSON-referenties)
            return Results.Created($"/api/handover-reports/{reportId}/items/{item.Id}", new
            {
                item.Id,
                item.HandoverReportId,
                item.Category,
                item.Text,
                item.Author,
                item.CreatedAt,
                item.ClientId,
                LinkedCaseIds = item.LinkedCases.Select(c => c.Id).ToList()
            });
        })
        // Alleen SOC-medewerkers mogen overdrachtsitems toevoegen (klanten niet)
        .RequireAuthorization("EmployeeOnly")
        .WithTags("Handover Reports");
    }
}