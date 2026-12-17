using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.HandoverReports;

public static class GetActiveHandoverReportEndpoint
{
    private static readonly TimeZoneInfo ShiftTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Amsterdam");

    private static (string Shift, DateTime StartsAt, DateTime EndsAt) GetShiftWindow(DateTime timestamp)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(timestamp, DateTimeKind.Utc), ShiftTimeZone);
        var day = local.Date;
        var (shift, start, end) = local.Hour switch
        {
            < 7 => ("Nachtdienst", day.AddHours(-1), day.AddHours(7)),
            < 15 => ("Dagdienst", day.AddHours(7), day.AddHours(15)),
            < 23 => ("Avonddienst", day.AddHours(15), day.AddHours(23)),
            _ => ("Nachtdienst", day.AddHours(23), day.AddHours(31))
        };
        return (shift, TimeZoneInfo.ConvertTimeToUtc(start, ShiftTimeZone), TimeZoneInfo.ConvertTimeToUtc(end, ShiftTimeZone));
    }

    private static IQueryable<HandoverReport> WithItems(SocDbContext db) =>
        db.HandoverReports.AsNoTracking().Include(r => r.Items).ThenInclude(i => i.LinkedCases);

    private static Task<HandoverReport?> FindReport(SocDbContext db, DateTime start, DateTime end, CancellationToken ct) =>
        WithItems(db).Where(r => r.CreatedAt >= start && r.CreatedAt < end)
            .OrderByDescending(r => r.AutomaticShiftStartAt != null)
            .ThenByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).FirstOrDefaultAsync(ct);

    private static object MapReport(HandoverReport report)
    {
        var (shift, startsAt, endsAt) = GetShiftWindow(report.CreatedAt);
        return new
        {
            report.Id, report.Title, report.Content, Shift = shift, StartsAt = startsAt, EndsAt = endsAt,
            Items = report.Items.OrderByDescending(i => i.CreatedAt).Select(i => new
            {
                i.Id, i.Category, i.Text, i.Author, i.ClientId,
                CreatedAt = DateTime.SpecifyKind(i.CreatedAt, DateTimeKind.Utc),
                LinkedCaseIds = i.LinkedCases.Select(c => c.Id).ToList()
            }).ToList()
        };
    }

    public static void MapGetActiveHandoverReport(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/handover-reports").RequireAuthorization("EmployeeOnly").WithTags("Handover Reports");

        group.MapGet("", async (SocDbContext db, CancellationToken ct) =>
        {
            var (_, start, _) = GetShiftWindow(DateTime.UtcNow);
            var reports = await WithItems(db).Where(r => r.CreatedAt < start)
                .OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id).ToListAsync(ct);
            return Results.Ok(reports.Select(MapReport));
        });

        group.MapGet("/active-shift", async (SocDbContext db, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var (shift, start, end) = GetShiftWindow(now);
            var (_, previousStart, _) = GetShiftWindow(start.AddTicks(-1));
            var current = await FindReport(db, start, end, ct);
            if (current is null)
            {
                current = new HandoverReport
                {
                    TenantId = 0, Title = $"{shift} - {TimeZoneInfo.ConvertTimeFromUtc(now, ShiftTimeZone):yyyy-MM-dd}",
                    Content = string.Empty, CreatedAt = now, AutomaticShiftStartAt = start
                };
                db.HandoverReports.Add(current);
                try
                {
                    await db.SaveChangesAsync(ct);
                }
                catch (DbUpdateException)
                {
                    var existing = await FindReport(db, start, end, ct);
                    if (existing is null) throw;
                    current = existing;
                }
            }

            var previous = await FindReport(db, previousStart, start, ct);
            var tenants = await db.Tenants.OrderBy(t => t.Id).Select(t => new { t.Id, t.Name }).ToListAsync(ct);
            var openCases = await db.Cases.Where(c => c.Status != Case.CaseStatus.Gesloten)
                .OrderByDescending(c => c.CreatedAt)
                .Select(c => new
                {
                    c.Id, c.Title, c.TenantId,
                    TenantName = db.Tenants.Where(t => t.Id == c.TenantId).Select(t => t.Name).FirstOrDefault()
                }).ToListAsync(ct);
            return Results.Ok(new
            {
                Current = MapReport(current), Previous = previous is null ? null : MapReport(previous),
                SuggestedOpenCases = openCases, Tenants = tenants
            });
        });
    }
}
