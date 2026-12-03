using System.Security.Claims;
using backend.Data;
using backend.Models;
using backend.Services.Timeline;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class UpdateCaseStatusEndpoint
{
    // Verwachte body vanuit de frontend voor de nieuwe NIST-status (US-17)
    public sealed record UpdateCaseStatusRequest(string Status);

    // Vaste NIST-volgorde voor de statusovergang van een case
    private static readonly string[] NistOrder =
    [
        "Nieuw",
        "Analyse",
        "Containment",
        "Eradication",
        "Recovery",
        "Gesloten"
    ];

    public static void MapUpdateCaseStatusEndpoint(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases").RequireAuthorization("EmployeeOnly").WithTags("Cases");

        // Wijzigt de NIST-status van een case volgens de vaste volgorde en voorwaarden (US-17)
        group.MapPatch("/{id:int}/status", async (
            int id,
            UpdateCaseStatusRequest req,
            ClaimsPrincipal user,
            SocDbContext db,
            ITimelineService timeline,
            CancellationToken ct) =>
        {
            // Controleer of er een status is meegegeven
            if (string.IsNullOrWhiteSpace(req.Status))
            {
                return Results.BadRequest(new { message = "Status is verplicht." });
            }

            var targetStatus = req.Status.Trim();

            // Zoek de case op in de database
            var targetCase = await db.Cases.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (targetCase is null)
            {
                return Results.NotFound(new { message = $"Case {id} niet gevonden." });
            }

            // Bepaal huidige en gewenste positie in de NIST-volgorde
            var currentStatus = targetCase.Status.ToString();
            var fromIndex = Array.FindIndex(NistOrder, s => string.Equals(s, currentStatus, StringComparison.OrdinalIgnoreCase));
            var toIndex = Array.FindIndex(NistOrder, s => string.Equals(s, targetStatus, StringComparison.OrdinalIgnoreCase));

            if (toIndex < 0)
            {
                return Results.BadRequest(new { message = $"Onbekende NIST-status '{targetStatus}'." });
            }

            // Vaste volgorde: alleen één stap vooruit is toegestaan
            if (fromIndex >= 0 && toIndex != fromIndex + 1)
            {
                var nextExpected = fromIndex + 1 < NistOrder.Length ? NistOrder[fromIndex + 1] : "geen verdere stap";
                return Results.BadRequest(new
                {
                    message = $"Vanaf '{currentStatus}' kan de case alleen naar '{nextExpected}'."
                });
            }

            // Vanaf stap 1 (na 'Nieuw') zijn classificatie en impact verplicht
            if (toIndex >= 1)
            {
                var missing = new List<string>();
                if (string.IsNullOrWhiteSpace(targetCase.Classification)) missing.Add("classificatie");
                if (string.IsNullOrWhiteSpace(targetCase.Impact)) missing.Add("businessimpact");

                if (missing.Count > 0)
                {
                    return Results.BadRequest(new
                    {
                        message = $"Vul eerst {string.Join(" en ", missing)} in voordat de case naar {targetStatus} gaat."
                    });
                }
            }

            // Werk de status bij op de case (pas aan als Status een enum is: Enum.Parse<Case.CaseStatus>(targetStatus, true))
            targetCase.Status = Enum.Parse<Case.CaseStatus>(NistOrder[toIndex], ignoreCase: true);

            // Zet ClosedAt wanneer de case wordt gesloten
            if (string.Equals(NistOrder[toIndex], "Gesloten", StringComparison.OrdinalIgnoreCase))
            {
                targetCase.ClosedAt = DateTime.UtcNow;
            }

            // Haal het id van de ingelogde medewerker op voor de tijdlijn
            var currentUserId = int.TryParse(
                user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"),
                out var uid)
                ? uid
                : (int?)null;

            // Leg de statuswijziging vast in de tijdlijn
            timeline.Add(
                targetCase,
                TimelineEntry.EntryType.StatusChange,
                $"Status gewijzigd naar {NistOrder[toIndex]}.",
                authorUserId: currentUserId);

            // Sla op in SQL Server
            await db.SaveChangesAsync(ct);

            return Results.Ok(new
            {
                targetCase.Id,
                Status = targetCase.Status.ToString(),
                targetCase.ClosedAt
            });
        }).WithSummary("Wijzigt de NIST-status van een case (US-17)");
    }
}