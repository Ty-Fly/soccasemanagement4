using System.Security.Claims;
using backend.Data;
using backend.Hubs;
using backend.Models;
using backend.Services.Timeline;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class UpdateCaseStatusEndpoint
{
    // Verwachte body vanuit de frontend voor de nieuwe NIST-status (US-17)
    public sealed record UpdateCaseStatusRequest(string Status);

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
            IHubContext<SocHub> hub,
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

            if (!Enum.GetNames<Case.CaseStatus>().Contains(targetStatus, StringComparer.OrdinalIgnoreCase))
            {
                return Results.BadRequest(new { message = $"Onbekende NIST-status '{targetStatus}'." });
            }

            var newStatus = Enum.Parse<Case.CaseStatus>(targetStatus, ignoreCase: true);
            var next = CaseStatusFlow.Next(targetCase.Status);

            if (next is null)
            {
                return Results.Conflict(new { message = "Deze case is gesloten." });
            }

            // AC 1: vaste volgorde, alleen één stap vooruit is toegestaan
            if (newStatus != next)
            {
                return Results.BadRequest(new
                {
                    message = $"Vanaf '{CaseStatusFlow.Label(targetCase.Status)}' kan de case alleen naar '{CaseStatusFlow.Label(next.Value)}'."
                });
            }

            // AC 2: zonder classificatie en impact mag de case niet verder
            var missing = CaseStatusFlow.MissingFields(targetCase.Classification, targetCase.Impact);
            if (missing.Count > 0)
            {
                return Results.BadRequest(new
                {
                    message = $"Vul eerst {string.Join(" en ", missing)} in voordat de case naar {CaseStatusFlow.Label(newStatus)} gaat."
                });
            }

            targetCase.Status = newStatus;

            // Zet ClosedAt wanneer de case wordt gesloten
            if (newStatus == Case.CaseStatus.Gesloten)
            {
                targetCase.ClosedAt = DateTime.UtcNow;
            }

            // Haal het id van de ingelogde medewerker op voor de tijdlijn
            var currentUserId = int.TryParse(
                user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"),
                out var uid)
                ? uid
                : (int?)null;

            // AC 3: vastleggen in de tijdlijn, ook zichtbaar voor de klant
            timeline.Add(
                targetCase,
                TimelineEntry.EntryType.StatusChange,
                $"Status gewijzigd naar {CaseStatusFlow.Label(newStatus)}.",
                authorUserId: currentUserId,
                isInternal: false);

            // Sla op in SQL Server
            await db.SaveChangesAsync(ct);

            // AC 3 / US-25: binnen 5 seconden zichtbaar bij het SOC en bij de eigen klant
            await hub.Clients
                .Groups(SocHub.EmployeesGroup, SocHub.TenantGroup(targetCase.TenantId))
                .SendAsync(SocHubEvents.CaseUpdated, new { caseId = targetCase.Id, status = newStatus.ToString() });

            return Results.Ok(new
            {
                targetCase.Id,
                Status = targetCase.Status.ToString(),
                targetCase.ClosedAt
            });
        }).WithSummary("Wijzigt de NIST-status van een case (US-17)");
    }
}