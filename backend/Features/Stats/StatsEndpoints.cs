using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Stats;

public static class StatsEndpoints
{
    public static void MapStatsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/stats").WithTags("Stats");

        // US-30: hoe vaak komt een alerttype voor en hoeveel daarvan is ruis
        group.MapGet("/engineering", async (SocDbContext db, CancellationToken ct, int days = 30, int? tenantId = null) =>
        {
            if (days is not (7 or 30 or 90))
                return Results.BadRequest(new { message = "Kies een periode van 7, 30 of 90 dagen." });

            var since = DateTime.UtcNow.AddDays(-days);
            var counts = await db.Alerts
                .AsNoTracking()
                .Where(a => a.CreatedAt >= since && (tenantId == null || a.TenantId == tenantId))
                .GroupBy(a => new { a.Message, a.Source, a.Status })
                .Select(g => new { g.Key.Message, g.Key.Source, g.Key.Status, Count = g.Count() })
                .ToListAsync(ct);

            var rows = StatsCalculator.AlertTypes(
                counts.Select(c => new StatsCalculator.AlertCount(c.Message, c.Source, c.Status, c.Count)));

            return Results.Ok(new
            {
                rows,
                totals = new
                {
                    total = rows.Sum(r => r.Total),
                    tp = rows.Sum(r => r.TruePositives),
                    fp = rows.Sum(r => r.FalsePositives)
                },
                tenants = await db.Tenants.AsNoTracking().OrderBy(t => t.Name).Select(t => new { t.Id, t.Name }).ToListAsync(ct)
            });
        })
        .RequireAuthorization(policy => policy.RequireRole(
            nameof(User.UserRole.SecurityEngineer), nameof(User.UserRole.Manager)))
        .WithSummary("Aantallen en percentage false positives per alerttype (US-30)");

        // US-31: behandeltijd, SLA per klant en open cases per analist
        group.MapGet("/management", async (SocDbContext db, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var cases = await db.Cases
                .AsNoTracking()
                .Select(c => new StatsCalculator.CaseFacts(
                    c.Id, c.TenantId, c.Title, c.Status, c.IsFalsePositive, c.CreatedAt,
                    c.SlaDeadlineAt, c.FirstResponseAt, c.ClosedAt, c.AssignedToUserId))
                .ToListAsync(ct);
            var tenants = await db.Tenants.AsNoTracking().OrderBy(t => t.Name).Select(t => new { t.Id, t.Name }).ToListAsync(ct);
            var users = await db.Users
                .AsNoTracking()
                .Where(u => u.Role != User.UserRole.Client)
                .OrderBy(u => u.Name)
                .Select(u => new { u.Id, u.Name, u.Role, u.IsActive })
                .ToListAsync(ct);

            var open = cases.Where(c => c.Status != Case.CaseStatus.Gesloten).ToList();
            var unassigned = open.Count(c => c.AssignedToUserId is null);
            var openPerUser = open.Where(c => c.AssignedToUserId is not null).ToLookup(c => c.AssignedToUserId!.Value);
            var slaPerTenant = tenants.Select(t => StatsCalculator.SlaForTenant(t.Id, t.Name, cases, now)).ToList();

            // AC 3: alle actieve analisten en engineers, plus ieder ander die nog een open case heeft
            var openPerAnalyst = users
                .Where(u => openPerUser.Contains(u.Id)
                    || (u.IsActive && u.Role is (User.UserRole.Analyst or User.UserRole.SecurityEngineer)))
                .Select(u => new { userId = (int?)u.Id, name = u.Name, open = openPerUser[u.Id].Count() })
                .Append(new { userId = (int?)null, name = "Onverdeeld", open = unassigned })
                .ToList();

            return Results.Ok(new
            {
                kpis = new
                {
                    avgHandlingHours = StatsCalculator.AverageHandlingHours(cases, now),
                    slaPercentage = StatsCalculator.Percentage(slaPerTenant.Sum(t => t.Met), slaPerTenant.Sum(t => t.Measured)),
                    openCases = open.Count,
                    unassigned
                },
                handlingPerWeek = StatsCalculator.HandlingPerWeek(cases, now),
                slaPerTenant,
                openPerAnalyst,
                incidentsPerTenant = tenants.Select(t => new
                {
                    tenantName = t.Name,
                    last30 = cases.Count(c => c.TenantId == t.Id && !c.IsFalsePositive && c.CreatedAt >= now.AddDays(-30))
                })
            });
        })
        .RequireAuthorization("RequireManager")
        .WithSummary("KPI's voor managers: behandeltijd, SLA en open cases (US-31)");
    }
}
