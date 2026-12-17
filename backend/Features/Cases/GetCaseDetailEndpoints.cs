using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class GetCaseDetailEndpoints
{
    internal static IQueryable<TimelineEntry> Timeline(SocDbContext db, int id) =>
        db.TimelineEntries.AsNoTracking()
            .Where(e => e.CaseId == id && e.Case != null && e.TenantId == e.Case.TenantId)
            .OrderBy(e => e.CreatedAt).ThenBy(e => e.Id);

    public static void MapGetCaseDetailEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases/{id:int}").RequireAuthorization("EmployeeOnly").WithTags("Cases");

        group.MapGet("", async (int id, SocDbContext db, CancellationToken ct) =>
        {
            var detail = await db.Cases.AsNoTracking().Where(c => c.Id == id)
                .Select(c => new
                {
                    c.Id, c.TenantId, c.Title, c.Description, Status = c.Status.ToString(),
                    c.Classification, c.Impact, c.Triage, c.CreatedAt, c.SlaStartAt, c.SlaDeadlineAt,
                    c.FirstResponseAt, c.ClosedAt, c.IsFalsePositive, c.AssignedToUserId,
                    AssignedToName = c.AssignedToUser == null ? null : c.AssignedToUser.Name,
                    Tenant = db.Tenants.Where(t => t.Id == c.TenantId).Select(t => new { t.Id, t.Name }).FirstOrDefault(),
                    Alerts = c.Alerts.Where(a => a.TenantId == c.TenantId)
                        .Select(a => new { a.Id, AlertType = a.Message, a.ClassName, a.Source, a.CreatedAt,
                            Severity = a.Severity.ToString(), Status = a.Status.ToString() })
                        .ToList()
                }).SingleOrDefaultAsync(ct);

            return detail is null ? Results.NotFound() : Results.Ok(detail);
        });

        group.MapGet("/timeline", async (int id, SocDbContext db, CancellationToken ct) =>
        {
            var entries = await Timeline(db, id)
                .Select(e => new
                {
                    e.Id, Type = e.Type.ToString(), e.Content, e.IsInternal, e.AuthorUserId,
                    CreatedAt = DateTime.SpecifyKind(e.CreatedAt, DateTimeKind.Utc),
                    AuthorName = e.AuthorUser == null ? "Systeem" : e.AuthorUser.Name,
                    Direction = e.Type == TimelineEntry.EntryType.Message
                        ? (e.AuthorUser != null && e.AuthorUser.Role == User.UserRole.Client ? "fromClient" : "toClient")
                        : null
                }).ToListAsync(ct);
            return Results.Ok(entries);
        });
    }
}
