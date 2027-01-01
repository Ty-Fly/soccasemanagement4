
using System.Security.Claims;
using backend.Data;
using backend.Models;
using backend.Services.Timeline;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class GetCaseDetailEndpoints
{
    public sealed record AddNoteRequest(string Content);

    internal static IQueryable<TimelineEntry> Timeline(SocDbContext db, int id) =>
        db.TimelineEntries.AsNoTracking()
            .Where(e => e.CaseId == id && e.Case != null && e.TenantId == e.Case.TenantId)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id);

    public static void MapGetCaseDetailEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases/{id:int}")
            .RequireAuthorization("EmployeeOnly")
            .WithTags("Cases");

        group.MapGet("", async (int id, SocDbContext db, CancellationToken ct) =>
        {
            var detail = await db.Cases.AsNoTracking().Where(c => c.Id == id)
                .Select(c => new
                {
                    c.Id,
                    c.TenantId,
                    c.Title,
                    c.Description,
                    Status = c.Status.ToString(),
                    c.Classification,
                    c.Impact,
                    c.Triage,
                    c.CreatedAt,
                    c.SlaStartAt,
                    c.SlaDeadlineAt,
                    c.FirstResponseAt,
                    c.ClosedAt,
                    c.IsFalsePositive,
                    c.AssignedToUserId,
                    AssignedToName = c.AssignedToUser == null ? null : c.AssignedToUser.Name,
                    Tenant = db.Tenants
                        .Where(t => t.Id == c.TenantId)
                        // US-13: klantcontext, alleen voor medewerkers
                        .Select(t => new { t.Id, t.Name, t.LogoUrl, t.EnvironmentUrls, t.KeystoreReference })
                        .FirstOrDefault(),
                    Alerts = c.Alerts
                        .Where(a => a.TenantId == c.TenantId)
                        .Select(a => new
                        {
                            a.Id,
                            AlertType = a.Message,
                            a.ClassName,
                            a.Source,
                            a.CreatedAt,
                            Severity = a.Severity.ToString(),
                            Status = a.Status.ToString()
                        })
                        .ToList()
                }).SingleOrDefaultAsync(ct);

            return detail is null ? Results.NotFound() : Results.Ok(detail);
        });

        group.MapGet("/timeline", async (int id, SocDbContext db, CancellationToken ct) =>
        {
            var entries = await Timeline(db, id)
                .Select(e => new
                {
                    e.Id,
                    Type = e.Type.ToString(),
                    e.Content,
                    e.IsInternal,
                    e.AuthorUserId,
                    CreatedAt = DateTime.SpecifyKind(e.CreatedAt, DateTimeKind.Utc),
                    AuthorName = e.AuthorUser == null ? "Systeem" : e.AuthorUser.Name,
                    Direction = e.Type == TimelineEntry.EntryType.Message
                        ? (e.AuthorUser != null && e.AuthorUser.Role == User.UserRole.Client
                            ? "fromClient"
                            : "toClient")
                        : null
                })
                .ToListAsync(ct);

            return Results.Ok(entries);
        });

        // US-18: interne notitie toevoegen aan de case-tijdlijn.
        group.MapPost("/notes", async (
            int id,
            AddNoteRequest request,
            ClaimsPrincipal user,
            SocDbContext db,
            ITimelineService timeline,
            CancellationToken ct) =>
        {
            var content = request.Content?.Trim();

            if (string.IsNullOrWhiteSpace(content))
                return Results.BadRequest("Schrijf eerst een notitie.");

            if (content.Length > 5000)
                return Results.BadRequest(
                    "Een notitie mag maximaal 5000 tekens bevatten.");

            var userIdValue =
                user.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? user.FindFirstValue("sub");

            if (!int.TryParse(userIdValue, out var userId))
                return Results.Unauthorized();

            var author = await db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == userId, ct);

            if (author is null || author.Role == User.UserRole.Client)
                return Results.Forbid();

            var targetCase = await db.Cases
                .FirstOrDefaultAsync(c => c.Id == id, ct);

            if (targetCase is null)
                return Results.NotFound();

            var entry = timeline.Add(
                targetCase,
                TimelineEntry.EntryType.Note,
                content,
                authorUserId: author.Id,
                isInternal: true);

            await db.SaveChangesAsync(ct);

            return Results.Created(
                $"/api/cases/{id}/timeline",
                new
                {
                    entry.Id,
                    entry.CaseId,
                    Type = entry.Type.ToString(),
                    entry.Content,
                    entry.IsInternal,
                    entry.AuthorUserId,
                    AuthorName = author.Name,
                    CreatedAt = DateTime.SpecifyKind(
                        entry.CreatedAt,
                        DateTimeKind.Utc),
                    Direction = (string?)null
                });
        });
    }
}
