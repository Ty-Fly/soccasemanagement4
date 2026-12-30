using backend.Features.Stats;
using backend.Models;

namespace backend.Tests;

public sealed class StatsCalculatorTests
{
    private static readonly DateTime Now = new(2027, 1, 6, 12, 0, 0, DateTimeKind.Utc);

    private static StatsCalculator.CaseFacts CaseWith(
        DateTime createdAt, DateTime? firstResponseAt = null, DateTime? closedAt = null, bool falsePositive = false) =>
        new(1, 1, "Case", closedAt is null ? Case.CaseStatus.Containment : Case.CaseStatus.Gesloten, falsePositive,
            createdAt, createdAt.AddMinutes(60), firstResponseAt, closedAt, null);

    [Fact]
    public void WorstAlertTypeComesFirstAndOpenAlertsDoNotCount()
    {
        var rows = StatsCalculator.AlertTypes(
        [
            new("Phishing", "mail", Alert.AlertStatus.Promoted, 3),
            new("Phishing", "mail", Alert.AlertStatus.FalsePositive, 1),
            new("Port scan", "ids", Alert.AlertStatus.FalsePositive, 2),
            new("Port scan", "ids", Alert.AlertStatus.Linked, 1),
            new("Port scan", "ids", Alert.AlertStatus.Open, 7)
        ]);

        Assert.Equal(["Port scan", "Phishing"], rows.Select(r => r.AlertType));
        Assert.Equal(67, rows[0].FpPercentage);
        Assert.Equal(1, rows[0].TruePositives);
        Assert.Equal(10, rows[0].Total);
        Assert.Equal(25, rows[1].FpPercentage);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(61, false)]
    public void ResponseWithinSixtyMinutesMeetsSla(int minutes, bool expected)
    {
        var created = Now.AddHours(-5);

        Assert.Equal(expected, StatsCalculator.SlaMet(CaseWith(created, created.AddMinutes(minutes)), Now));
    }

    [Fact]
    public void CaseWithoutResponseIsMissedOnlyAfterDeadline()
    {
        Assert.Null(StatsCalculator.SlaMet(CaseWith(Now.AddMinutes(-30)), Now));
        Assert.False(StatsCalculator.SlaMet(CaseWith(Now.AddMinutes(-90)), Now));
        Assert.Null(StatsCalculator.SlaMet(CaseWith(Now.AddMinutes(-90), closedAt: Now, falsePositive: true), Now));
    }

    [Fact]
    public void HandlingTimeIsAveragedPerWeekAcrossNewYear()
    {
        var weeks = StatsCalculator.HandlingPerWeek(
        [
            CaseWith(new(2027, 1, 5, 8, 0, 0), closedAt: new(2027, 1, 5, 10, 0, 0)),
            CaseWith(new(2026, 12, 29, 8, 0, 0), closedAt: new(2026, 12, 29, 12, 0, 0)),
            CaseWith(new(2026, 12, 30, 8, 0, 0), closedAt: new(2026, 12, 30, 10, 0, 0)),
            CaseWith(new(2026, 12, 30, 8, 0, 0), closedAt: new(2026, 12, 30, 9, 0, 0), falsePositive: true)
        ], Now);

        Assert.Equal(["Wk 53", "Wk 1"], weeks.Select(w => w.Week));
        Assert.Equal(3, weeks[0].AvgHours);
        Assert.Equal(2, weeks[0].Count);
        Assert.Equal(2, weeks[1].AvgHours);
    }

    [Fact]
    public void PercentageIsEmptyWithoutMeasurements()
    {
        Assert.Null(StatsCalculator.Percentage(0, 0));
    }
}
