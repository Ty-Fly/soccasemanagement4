using backend.Models;

namespace backend.Features.Cases;

/// <summary>De vaste NIST-volgorde van een case en de voorwaarden per stap (US-17).</summary>
public static class CaseStatusFlow
{
    private static readonly Case.CaseStatus[] Order =
    [
        Case.CaseStatus.DetectieEnAnalyse,
        Case.CaseStatus.Containment,
        Case.CaseStatus.EradicatieEnHerstel,
        Case.CaseStatus.PostIncident,
        Case.CaseStatus.Gesloten
    ];

    // Volgende stap, of null als de case al gesloten is
    public static Case.CaseStatus? Next(Case.CaseStatus current)
    {
        var next = Array.IndexOf(Order, current) + 1;
        return next < Order.Length ? Order[next] : null;
    }

    public static string Label(Case.CaseStatus status) => status switch
    {
        Case.CaseStatus.DetectieEnAnalyse => "Detectie en analyse",
        Case.CaseStatus.EradicatieEnHerstel => "Eradicatie en herstel",
        Case.CaseStatus.PostIncident => "Post-incident",
        _ => status.ToString()
    };

    // US-17 AC 2: deze velden zijn verplicht voordat de case naar Containment gaat
    public static IReadOnlyList<string> MissingFields(string? classification, string? impact)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(classification)) missing.Add("classificatie");
        if (string.IsNullOrWhiteSpace(impact)) missing.Add("businessimpact");
        return missing;
    }
}
