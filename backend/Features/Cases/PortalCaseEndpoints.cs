using System.Security.Claims;
using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Portal;

public static class PortalCaseEndpoints
{
    // DTO voor de klantviewer (US-25): bevat bewust GEEN observables, interne notities of keystore-verwijzingen
    public sealed record PortalCaseDetailDto(
        int Id,
        string Title,
        string Description,
        string Status,
        string? Triage,
        string? Classification,
        string? Impact,
        DateTime CreatedAt,
        DateTime? ClosedAt,
        PortalFileDto? FinalReport
    );

    public sealed record PortalFileDto(
        int Id,
        string Name,
        long Size
    );

    // DTO voor publieke tijdlijnupdates en berichten (US-25 & US-26)
    public sealed record PortalTimelineEntryDto(
        int Id,
        string Type,
        string Content,
        string AuthorName,
        string? Direction,
        DateTime CreatedAt
    );

    public static IEndpointRouteBuilder MapPortalCaseEndpoints(this IEndpointRouteBuilder app)
    {
        // Alle portal-endpoints vereisen een ingelogde gebruiker
        var group = app.MapGroup("/api/portal/cases")
            .RequireAuthorization()
            .WithTags("Portal");

        // US-25: Haalt het detailoverzicht van één case op voor de klantviewer.
        // Alleen cases van de eigen tenant worden teruggegeven; andere cases geven 404 (US-01).
        group.MapGet("/{id:int}", async (
            int id,
            ClaimsPrincipal user,
            SocDbContext db,
            CancellationToken ct) =>
        {
            // Haal het tenantId uit de JWT-claims van de ingelogde klant
            var tenantIdClaim = user.FindFirstValue("tenantId") ?? user.FindFirstValue("TenantId");
            if (!int.TryParse(tenantIdClaim, out var tenantId))
                return Results.Forbid();

            var c = await db.Cases
                .AsNoTracking()
                .Where(x => x.Id == id && x.TenantId == tenantId)
                .Select(x => new PortalCaseDetailDto(
                    x.Id,
                    x.Title,
                    x.Description,
                    x.Status.ToString(),
                    x.Triage,
                    x.Classification,
                    x.Impact,
                    x.CreatedAt,
                    x.ClosedAt,
                    // Eindrapport wordt pas gekoppeld zodra de definitieve vlag op CaseFile is bepaald
                    null
                ))
                .FirstOrDefaultAsync(ct);

            // US-01 AC 1: Case van een andere klant geeft 404, zonder te bevestigen dat die bestaat
            return c is null ? Results.NotFound() : Results.Ok(c);
        })
        .WithName("GetPortalCaseDetail")
        .WithSummary("Haalt NIST-status, triage, classificatie en businessimpact op voor de klantviewer");

        // US-25 & US-26: Haalt de publieke tijdlijn (statuswijzigingen en berichten) op voor de klantviewer.
        // Interne notities en technische details (IsInternal == true) worden hier expliciet weggefilterd.
        group.MapGet("/{id:int}/timeline", async (
            int id,
            ClaimsPrincipal user,
            SocDbContext db,
            CancellationToken ct) =>
        {
            var tenantIdClaim = user.FindFirstValue("tenantId") ?? user.FindFirstValue("TenantId");
            if (!int.TryParse(tenantIdClaim, out var tenantId))
                return Results.Forbid();

            // Controleer eerst of de case bij de tenant van de klant hoort
            var exists = await db.Cases
                .AsNoTracking()
                .AnyAsync(x => x.Id == id && x.TenantId == tenantId, ct);

            if (!exists)
                return Results.NotFound();

            var entries = await db.TimelineEntries
                .AsNoTracking()
                .Where(e => e.CaseId == id && !e.IsInternal) // US-25 AC 3: verberg interne notities
                .OrderBy(e => e.CreatedAt)
                .Select(e => new PortalTimelineEntryDto(
                    e.Id,
                    e.Type.ToString(),
                    e.Content,
                    e.AuthorUser != null ? e.AuthorUser.Name : "Systeem",
                    // Direction wordt bepaald o.b.v. de rol van de auteur als dat nodig is in de chatweergave
                    null,
                    e.CreatedAt
                ))
                .ToListAsync(ct);

            return Results.Ok(entries);
        })
        .WithName("GetPortalCaseTimeline")
        .WithSummary("Haalt de publieke tijdlijn en berichten van een case op voor de klantviewer");

        return app;
    }
}