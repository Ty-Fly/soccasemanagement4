using System.Globalization;
using backend.Models;

namespace backend.Features.Stats;

/// <summary>Rekenregels voor de dashboards (US-30 en US-31), los van de database zodat ze te testen zijn.</summary>
public static class StatsCalculator
{
    public const int HandlingWeeks = 8;
    private const int MaxMissedCases = 6;

    public sealed record AlertCount(string AlertType, string Source, Alert.AlertStatus Status, int Count);

    public sealed record AlertTypeRow(
        string AlertType, string Source, int Total, int TruePositives, int FalsePositives, int Open, int FpPercentage);

    public sealed record CaseFacts(
        int Id, int TenantId, string Title, Case.CaseStatus Status, bool IsFalsePositive, DateTime CreatedAt,
        DateTime SlaDeadlineAt, DateTime? FirstResponseAt, DateTime? ClosedAt, int? AssignedToUserId);

    public sealed record WeekRow(string Week, double AvgHours, int Count);
    public sealed record MissedCase(int Id, string Title, DateTime? ClosedAt);
    public sealed record TenantSla(
        int TenantId, string TenantName, int Measured, int Met, int? Percentage, IReadOnlyList<MissedCase> MissedCases);

    // US-30: per alerttype aantal, true/false positives en percentage; hoogste percentage bovenaan.
    // Open alerts zijn nog niet beoordeeld en tellen daarom niet mee in het percentage.
    public static IReadOnlyList<AlertTypeRow> AlertTypes(IEnumerable<AlertCount> counts) =>
        counts
            .GroupBy(c => c.AlertType)
            .Select(g =>
            {
                var total = g.Sum(c => c.Count);
                var falsePositives = g.Where(c => c.Status == Alert.AlertStatus.FalsePositive).Sum(c => c.Count);
                var open = g.Where(c => c.Status == Alert.AlertStatus.Open).Sum(c => c.Count);
                var sources = g.Select(c => c.Source).Distinct().Order();
                return new AlertTypeRow(
                    g.Key, string.Join(", ", sources), total, total - falsePositives - open, falsePositives, open,
                    Percentage(falsePositives, total - open) ?? 0);
            })
            .OrderByDescending(r => r.FpPercentage)
            .ThenByDescending(r => r.Total)
            .ToList();

    // US-31 AC 1: gemiddelde tijd van openen tot sluiten, per ISO-week. False positives tellen niet mee.
    public static IReadOnlyList<WeekRow> HandlingPerWeek(IEnumerable<CaseFacts> cases, DateTime now) =>
        HandledCases(cases, now)
            .GroupBy(c => (Year: ISOWeek.GetYear(c.ClosedAt!.Value), Week: ISOWeek.GetWeekOfYear(c.ClosedAt.Value)))
            .OrderBy(g => g.Key.Year).ThenBy(g => g.Key.Week)
            .Select(g => new WeekRow($"Wk {g.Key.Week}", AverageHours(g), g.Count()))
            .ToList();

    public static double AverageHandlingHours(IEnumerable<CaseFacts> cases, DateTime now) =>
        AverageHours(HandledCases(cases, now));

    // US-31 AC 2: gehaald = eerste reactie op tijd. Een case zonder reactie telt als overschreden zodra de
    // deadline voorbij is, en telt nog niet mee zolang de timer loopt of als hij voor de deadline is gesloten.
    public static bool? SlaMet(CaseFacts c, DateTime now)
    {
        if (c.FirstResponseAt is { } response) return response <= c.SlaDeadlineAt;
        if (c.IsFalsePositive) return null;
        return (c.ClosedAt ?? now) > c.SlaDeadlineAt ? false : null;
    }

    public static TenantSla SlaForTenant(int tenantId, string tenantName, IEnumerable<CaseFacts> cases, DateTime now)
    {
        var measured = cases
            .Where(c => c.TenantId == tenantId)
            .Select(c => (Case: c, Met: SlaMet(c, now)))
            .Where(x => x.Met is not null)
            .ToList();
        var met = measured.Count(x => x.Met == true);
        var missed = measured
            .Where(x => x.Met == false)
            .OrderByDescending(x => x.Case.CreatedAt)
            .Take(MaxMissedCases)
            .Select(x => new MissedCase(x.Case.Id, x.Case.Title, x.Case.ClosedAt))
            .ToList();
        return new TenantSla(tenantId, tenantName, measured.Count, met, Percentage(met, measured.Count), missed);
    }

    // Null als er nog niets te meten valt
    public static int? Percentage(int part, int total) =>
        total == 0 ? null : (int)Math.Round(100.0 * part / total, MidpointRounding.AwayFromZero);

    private static IEnumerable<CaseFacts> HandledCases(IEnumerable<CaseFacts> cases, DateTime now) =>
        cases.Where(c => !c.IsFalsePositive && c.ClosedAt > now.AddDays(-7 * HandlingWeeks));

    private static double AverageHours(IEnumerable<CaseFacts> cases) =>
        Math.Round(cases.Select(c => (c.ClosedAt!.Value - c.CreatedAt).TotalHours).DefaultIfEmpty(0).Average(), 1);
}
