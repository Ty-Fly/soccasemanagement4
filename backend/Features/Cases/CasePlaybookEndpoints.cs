using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using backend.Data;
using backend.Models;
using backend.Services.Timeline;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class CasePlaybookEndpoints
{
    private sealed record Step(string Id, string Title, string Hint);
    private sealed record Playbook(string Key, string Name, Step[] Steps);
    private sealed record StepUpdate(bool Skip, string? Reason);

    private static readonly Dictionary<string, Playbook> Playbooks = LoadPlaybooks();

    private static Dictionary<string, Playbook> LoadPlaybooks()
    {
        using var resource = typeof(CasePlaybookEndpoints).Assembly.GetManifestResourceStream("playbooks.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, Playbook>>(resource,
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    private static string? MatchType(string text)
    {
        if (Regex.IsMatch(text, @"\bphishing", RegexOptions.IgnoreCase)) return "phishing";
        if (Regex.IsMatch(text, @"\bbrute[ -]?force\b", RegexOptions.IgnoreCase)) return "brute-force";
        if (Regex.IsMatch(text, @"\bmalware\b", RegexOptions.IgnoreCase)) return "malware";
        return null;
    }

    private static Playbook ForCase(Case target)
    {
        var key = MatchType(target.Classification) ?? MatchType(target.Title)
            ?? target.Alerts.Where(a => a.TenantId == target.TenantId).OrderBy(a => a.Id)
                .Select(a => MatchType(a.Message)).FirstOrDefault(type => type is not null);
        return Playbooks[key ?? "overig"];
    }

    public static void MapCasePlaybookEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases/{id:int}/playbook")
            .RequireAuthorization("EmployeeOnly").WithTags("Cases");

        group.MapGet("", async (int id, SocDbContext db, CancellationToken ct) =>
        {
            var target = await db.Cases.AsNoTracking().Include(c => c.Alerts).SingleOrDefaultAsync(c => c.Id == id, ct);
            if (target is null) return Results.NotFound();

            var definition = ForCase(target);
            var progress = await db.CasePlaybookSteps.AsNoTracking().Where(s => s.CaseId == id)
                .Select(s => new
                {
                    s.StepId, s.SkipReason, At = DateTime.SpecifyKind(s.TimelineEntry.CreatedAt, DateTimeKind.Utc),
                    By = s.TimelineEntry.AuthorUser == null ? null : s.TimelineEntry.AuthorUser.Name
                }).ToDictionaryAsync(s => s.StepId, ct);
            var steps = definition.Steps.Select(step =>
            {
                var state = progress.GetValueOrDefault(step.Id);
                return new
                {
                    step.Id, Status = state is null ? "open" : state.SkipReason is null ? "done" : "skipped",
                    By = state?.By, At = state?.At, Reason = state?.SkipReason
                };
            });
            return Results.Ok(new { PlaybookDef = definition, Playbook = new { definition.Key, Steps = steps } });
        });

        group.MapPost("/{stepId}", async (int id, string stepId, StepUpdate update, ClaimsPrincipal user,
            SocDbContext db, ITimelineService timeline, CancellationToken ct) =>
        {
            if (user.IsInRole(nameof(User.UserRole.AccountManager))) return Results.Forbid();
            if (!int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out var analystId))
                return Results.Forbid();

            var reason = update.Skip ? update.Reason?.Trim() : null;
            if (update.Skip && (reason is null || reason.Length is < 10 or > 2000))
                return Results.BadRequest("Geef een reden van 10 tot 2000 tekens om deze stap over te slaan.");

            var target = await db.Cases.Include(c => c.Alerts).SingleOrDefaultAsync(c => c.Id == id, ct);
            if (target is null) return Results.NotFound();
            if (target.Status == Case.CaseStatus.Gesloten) return Results.Conflict("Deze case is gesloten.");

            var step = ForCase(target).Steps.FirstOrDefault(s => s.Id == stepId);
            if (step is null) return Results.NotFound();
            if (await db.CasePlaybookSteps.AnyAsync(s => s.CaseId == id && s.StepId == stepId, ct))
                return Results.Conflict("Deze stap is al verwerkt.");

            var message = update.Skip
                ? $"Playbookstap overgeslagen: {step.Title}. Reden: {reason}"
                : $"Playbookstap afgerond: {step.Title}.";
            var entry = timeline.Add(target, TimelineEntry.EntryType.PlaybookStep, message, analystId);
            db.CasePlaybookSteps.Add(new CasePlaybookStep
            {
                CaseId = id, StepId = step.Id, SkipReason = reason, TimelineEntry = entry
            });
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                if (await db.CasePlaybookSteps.AnyAsync(s => s.CaseId == id && s.StepId == stepId, ct))
                    return Results.Conflict("Deze stap is al verwerkt.");
                throw;
            }
            return Results.NoContent();
        });
    }
}
