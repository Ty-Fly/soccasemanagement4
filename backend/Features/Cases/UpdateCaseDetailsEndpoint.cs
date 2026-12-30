using System.Security.Claims;
using backend.Data;
using backend.Models;
using backend.Services.Timeline;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class UpdateCaseDetailsEndpoint
{
    // Gegevens die de frontend meestuurt om triage, classificatie en impact bij te werken (US-22)
    public sealed record UpdateCaseDetailsRequest(
        string? Triage,
        string? Classification,
        string? Impact);

    public static void MapUpdateCaseDetailsEndpoint(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases").RequireAuthorization("EmployeeOnly").WithTags("Cases");

        // Slaat triage, classificatie en impact op een bestaande case op
        group.MapPatch("/{id:int}/details", async (
            int id,
            UpdateCaseDetailsRequest req,
            ClaimsPrincipal user,
            SocDbContext db,
            ITimelineService timeline) =>
        {
            // Zoek de case op in de database
            var targetCase = await db.Cases.FirstOrDefaultAsync(c => c.Id == id);
            if (targetCase is null) return Results.NotFound();

            // Pas alleen de velden aan die in het verzoek zijn meegestuurd
            if (req.Triage is not null)
                targetCase.Triage = req.Triage.Trim();

            if (req.Classification is not null)
                targetCase.Classification = req.Classification.Trim();

            if (req.Impact is not null)
                targetCase.Impact = req.Impact.Trim();

            // Haal de ingelogde gebruiker op (indien beschikbaar) voor de tijdlijn
            var currentUserId = int.TryParse(
                user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"),
                out var uid)
                ? uid
                : (int?)null;

            // Leg de wijziging vast in de tijdlijn van de case
            timeline.Add(
                targetCase,
                TimelineEntry.EntryType.Note,
                $"Details bijgewerkt (Triage: {targetCase.Triage}, Classificatie: {targetCase.Classification}, Impact: {targetCase.Impact}).",
                authorUserId: currentUserId);

            // Sla alle wijzigingen definitief op in SQL Server
            await db.SaveChangesAsync();

            return Results.Ok(new
            {
                targetCase.Id,
                targetCase.Triage,
                targetCase.Classification,
                targetCase.Impact
            });
        }).WithSummary("Werkt triage, classificatie en impact van een case bij (US-22)");
    }

    
}