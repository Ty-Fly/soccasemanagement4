using System.Text.Json;
using backend.Models;

namespace backend.Services.Ingest;

/// <summary>
/// Intern alertformaat waar IngestService mee werkt. Het endpoint zet een OCSF-payload
/// hierin om (zie OcsfAlertMapper, US-05). De simulator maakt hem direct aan.
/// Een tenantId uit de body wordt bewust NIET gelezen: de klant komt uit de API-key.
/// </summary>
public sealed record IngestAlertRequest(
    string? ExternalId,
    string? Title,
    Alert.AlertSeverity? Severity,
    DateTime? DetectedAt,
    JsonElement? Raw,                                      // US-05 AC 4: de volledige originele payload
    List<IngestObservableRequest>? Observables = null,     // US-12: optioneel
    int? ClassUid = null,                                  // US-05 AC 4: OCSF-klasse, bijv. 2004
    string? ClassName = null);                             // bijv. "Detection Finding"

// US-12: een observable zoals de bron hem meestuurt (bijv. IP, domein, hash)
public sealed record IngestObservableRequest(string? Type, string? Value, string? Role);
