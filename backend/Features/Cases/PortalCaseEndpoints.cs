using System.Security.Claims;
using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class PortalCaseEndpoints
{
    public static void MapPortalCaseEndpoints(this IEndpointRouteBuilder app)
    {
        // US-24 AC 3: alleen de naam van de eigen klant
        app.MapGet("/api/portal/tenant", async (ClaimsPrincipal user, SocDbContext db, CancellationToken ct) =>
        {
            if (!CaseFileEndpoints.TryGetTenantId(user, out var tenantId)) return Results.NotFound();
            var tenant = await db.Tenants.AsNoTracking().Where(t => t.Id == tenantId)
                .Select(t => new { t.Id, t.Name }).SingleOrDefaultAsync(ct);
            return tenant is null ? Results.NotFound() : Results.Ok(tenant);
        }).RequireAuthorization("ClientOnly").WithTags("Cases");

        var group = app.MapGroup("/api/portal/cases")
            .RequireAuthorization(policy => policy.RequireRole(nameof(User.UserRole.Client))).WithTags("Cases");

        group.MapGet("", async (ClaimsPrincipal user, SocDbContext db, CancellationToken ct) =>
        {
            if (!CaseFileEndpoints.TryGetTenantId(user, out var tenantId)) return Results.NotFound();
            var cases = await db.Cases.AsNoTracking().Where(c => c.TenantId == tenantId)
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => new
                {
                    c.Id, c.Title, Status = c.Status.ToString(), c.Classification, c.Impact,
                    CreatedAt = DateTime.SpecifyKind(c.CreatedAt, DateTimeKind.Utc),
                    ClosedAt = c.ClosedAt == null ? (DateTime?)null : DateTime.SpecifyKind(c.ClosedAt.Value, DateTimeKind.Utc),
                    HasFinalReport = c.FinalReportFileId != null
                }).ToListAsync(ct);
            return Results.Ok(cases);
        });

        group.MapGet("/{id:int}", async (int id, ClaimsPrincipal user, SocDbContext db, CancellationToken ct) =>
        {
            if (!CaseFileEndpoints.TryGetTenantId(user, out var tenantId)) return Results.NotFound();
            var detail = await db.Cases.AsNoTracking().Where(c => c.Id == id && c.TenantId == tenantId)
                .Select(c => new
                {
                    c.Id, c.Title, c.Description, Status = c.Status.ToString(),
                    c.Classification, c.Impact, c.Triage,
                    CreatedAt = DateTime.SpecifyKind(c.CreatedAt, DateTimeKind.Utc),
                    ClosedAt = c.ClosedAt == null ? (DateTime?)null : DateTime.SpecifyKind(c.ClosedAt.Value, DateTimeKind.Utc),
                    FinalReport = db.CaseFiles.Where(f => f.Id == c.FinalReportFileId && f.CaseId == c.Id && f.TenantId == tenantId)
                        .Select(f => new { f.Id, f.Name, f.Size }).FirstOrDefault()
                }).SingleOrDefaultAsync(ct);
            return detail is null ? Results.NotFound() : Results.Ok(detail);
        });

        group.MapGet("/{id:int}/timeline", async (int id, ClaimsPrincipal user, SocDbContext db, CancellationToken ct) =>
        {
            if (!CaseFileEndpoints.TryGetTenantId(user, out var tenantId) ||
                !await db.Cases.AnyAsync(c => c.Id == id && c.TenantId == tenantId, ct))
                return Results.NotFound();

            var entries = await GetCaseDetailEndpoints.Timeline(db, id)
                .Where(e => e.TenantId == tenantId && !e.IsInternal)
                .Select(e => new
                {
                    e.Id, Type = e.Type.ToString(), e.Content,
                    CreatedAt = DateTime.SpecifyKind(e.CreatedAt, DateTimeKind.Utc),
                    AuthorName = e.AuthorUser != null && e.AuthorUser.Role == User.UserRole.Client ? e.AuthorUser.Name : "SOC",
                    Direction = e.AuthorUser != null && e.AuthorUser.Role == User.UserRole.Client ? "fromClient" : "toClient"
                }).ToListAsync(ct);
            return Results.Ok(entries);
        });
    }
}
