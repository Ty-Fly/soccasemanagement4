using System.Data;
using System.Security.Claims;
using backend.Data;
using backend.Hubs;
using backend.Models;
using backend.Services.MultiTenancy;
using backend.Services.Timeline;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class SendCaseMessageEndpoint
{
    public sealed record SendMessageRequest(string Content);

    public static void MapSendCaseMessageEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/cases/{id:int}/messages", async (
            int id,
            SendMessageRequest request,
            ClaimsPrincipal user,
            SocDbContext db,
            ICurrentTenant currentTenant,
            ITimelineService timeline,
            IHubContext<SocHub> hub,
            CancellationToken ct) =>
        {
            var content = request.Content?.Trim();

            if (string.IsNullOrWhiteSpace(content))
                return Results.BadRequest("Bericht mag niet leeg zijn.");

            if (content.Length > 5000)
                return Results.BadRequest(
                    "Bericht mag maximaal 5000 tekens bevatten.");

            var userIdValue =
                user.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? user.FindFirstValue("sub");

            if (!int.TryParse(userIdValue, out var userId))
                return Results.Unauthorized();

            var sender = await db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId, ct);

            if (sender is null)
                return Results.Unauthorized();

            var targetCase = await db.Cases
                .FirstOrDefaultAsync(c => c.Id == id, ct);

            if (targetCase is null)
                return Results.NotFound();

            // Klanten mogen alleen berichten sturen bij cases
            // van hun eigen tenant (multi-tenant isolatie).
            if (sender.Role == User.UserRole.Client)
            {
                if (!currentTenant.HasTenantAccess(targetCase.TenantId))
                    return Results.NotFound();
            }
            else if (!currentTenant.IsEmployee)
            {
                return Results.Forbid();
            }

            if (targetCase.Status == Case.CaseStatus.Gesloten)
            {
                return Results.Conflict("Deze case is gesloten.");
            }

            var isClient = sender.Role == User.UserRole.Client;
            var slaStopped = false;
            var now = DateTime.UtcNow;

            await using var transaction =
                await db.Database.BeginTransactionAsync(
                    IsolationLevel.ReadCommitted,
                    ct);

            // Bericht toevoegen aan de tijdlijn (publiek voor klant en SOC).
            var entry = timeline.Add(
                targetCase,
                TimelineEntry.EntryType.Message,
                content,
                authorUserId: sender.Id,
                isInternal: false);

            // Alleen de eerste SOC-reactie stopt de SLA.
            // De databasevoorwaarde voorkomt dat een latere
            // of gelijktijdige reactie de oorspronkelijke tijd overschrijft.
            if (!isClient && targetCase.FirstResponseAt is null)
            {
                var affectedRows = await db.Cases
                    .Where(c =>
                        c.Id == targetCase.Id &&
                        c.FirstResponseAt == null)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(
                            c => c.FirstResponseAt,
                            now),
                        ct);

                slaStopped = affectedRows == 1;

                if (slaStopped)
                {
                    targetCase.FirstResponseAt = now;
                }
                else
                {
                    // Een andere SOC-reactie heeft de SLA al gestopt.
                    targetCase.FirstResponseAt = await db.Cases
                        .AsNoTracking()
                        .Where(c => c.Id == targetCase.Id)
                        .Select(c => c.FirstResponseAt)
                        .FirstOrDefaultAsync(ct);
                }
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            // US-26: Stuur een realtime SignalR-melding bij een nieuw bericht.
            // Wanneer het bericht van de klant komt, bevat de payload het ID van de behandelaar
            // (assignedToUserId) zodat de UI de behandelaar gericht kan notificeren.
            await hub.Clients
                .Group(SocHub.EmployeesGroup)
                .SendAsync(
                    "MessageReceived",
                    new
                    {
                        caseId = targetCase.Id,
                        entryId = entry.Id,
                        fromClient = isClient,
                        authorName = sender.Name,
                        content = entry.Content,
                        assignedToUserId = targetCase.AssignedToUserId,
                        createdAt = entry.CreatedAt,
                        serverTimeUtc = DateTime.UtcNow
                    },
                    ct);

            // Alleen een nieuwe eerste SOC-reactie veroorzaakt dit event.
            if (slaStopped)
            {
                await hub.Clients
                    .Group(SocHub.EmployeesGroup)
                    .SendAsync(
                        SocHubEvents.SlaStopped,
                        new
                        {
                            caseId = targetCase.Id,
                            firstResponseAt = targetCase.FirstResponseAt,
                            serverTimeUtc = DateTime.UtcNow
                        },
                        ct);
            }

            return Results.Ok(new
            {
                entry.Id,
                entry.CaseId,
                entry.Content,
                entry.CreatedAt,
                entry.IsInternal,
                slaStopped,
                firstResponseAt = targetCase.FirstResponseAt,
                // Geeft terug welke behandelaar is genotificeerd (US-26)
                notifiedAssigneeUserId = isClient ? targetCase.AssignedToUserId : null
            });
        })
        .RequireAuthorization()
        .WithName("SendCaseMessage")
        .WithTags("Cases")
        .WithSummary(
            "Verstuurt een bericht bij een case, stopt de SLA bij de eerste SOC-reactie en meldt nieuwe klantberichten");
    }
}