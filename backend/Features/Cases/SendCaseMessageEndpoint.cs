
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
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger("SendCaseMessageEndpoint");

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
            // van hun eigen tenant.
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

            // Bericht toevoegen aan de timeline.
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
                    targetCase.FirstResponseAt = await db.Cases
                        .AsNoTracking()
                        .Where(c => c.Id == targetCase.Id)
                        .Select(c => c.FirstResponseAt)
                        .FirstOrDefaultAsync(ct);
                }
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            // Bericht pas na de databasecommit via SignalR versturen.
            var messagePayload = new
            {
                messageId = entry.Id,
                caseId = targetCase.Id,
                tenantId = targetCase.TenantId,
                fromClient = isClient,
                assignedToUserId = targetCase.AssignedToUserId,
                authorName = sender.Name,
                content = entry.Content,
                createdAt = entry.CreatedAt
            };

            // De klant krijgt alleen wat het portaal nodig heeft: geen naam of id van
            // de behandelaar (het portaal toont "SOC"). De inhoud volgt via de tijdlijn.
            var clientPayload = new
            {
                messageId = entry.Id,
                caseId = targetCase.Id,
                tenantId = targetCase.TenantId,
                fromClient = isClient,
                createdAt = entry.CreatedAt
            };

            try
            {
                await hub.Clients
                    .Group(SocHub.EmployeesGroup)
                    .SendAsync(
                        SocHubEvents.MessageReceived,
                        messagePayload,
                        ct);

                await hub.Clients
                    .Group(SocHub.TenantGroup(targetCase.TenantId))
                    .SendAsync(
                        SocHubEvents.MessageReceived,
                        clientPayload,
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
            }
            catch (Exception ex)
            {
                // Het bericht is al opgeslagen. Een SignalR-probleem
                // mag daarom geen fout op de opgeslagen verzending veroorzaken.
                logger.LogWarning(
                    ex,
                    "SignalR melding versturen mislukt voor case {CaseId}.",
                    targetCase.Id);
            }

            return Results.Ok(new
            {
                entry.Id,
                entry.CaseId,
                entry.Content,
                entry.CreatedAt,
                entry.IsInternal,
                slaStopped,
                firstResponseAt = targetCase.FirstResponseAt
            });
        })
        .RequireAuthorization()
        .WithName("SendCaseMessage")
        .WithTags("Cases")
        .WithSummary(
            "Verstuurt een bericht bij een case en stopt de SLA bij de eerste SOC-reactie");
    }
}
