using backend.Features.Cases;
using backend.Models;

namespace backend.Tests;

public sealed class CaseStatusFlowTests
{
    [Theory]
    [InlineData(Case.CaseStatus.DetectieEnAnalyse, Case.CaseStatus.Containment)]
    [InlineData(Case.CaseStatus.Containment, Case.CaseStatus.EradicatieEnHerstel)]
    [InlineData(Case.CaseStatus.EradicatieEnHerstel, Case.CaseStatus.PostIncident)]
    [InlineData(Case.CaseStatus.PostIncident, Case.CaseStatus.Gesloten)]
    public void NextFollowsNistOrder(Case.CaseStatus current, Case.CaseStatus expected)
    {
        Assert.Equal(expected, CaseStatusFlow.Next(current));
    }

    [Fact]
    public void ClosedCaseHasNoNextStatus()
    {
        Assert.Null(CaseStatusFlow.Next(Case.CaseStatus.Gesloten));
    }

    [Theory]
    [InlineData("", "", "classificatie,businessimpact")]
    [InlineData("Phishing", " ", "businessimpact")]
    [InlineData("", "Hoog", "classificatie")]
    [InlineData("Phishing", "Hoog", "")]
    public void MissingFieldsNamesEachEmptyField(string classification, string impact, string expected)
    {
        Assert.Equal(expected, string.Join(",", CaseStatusFlow.MissingFields(classification, impact)));
    }
}
