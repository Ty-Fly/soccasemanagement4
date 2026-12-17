using System.Text.Json;
using backend.Models;
using backend.Services.Ingest;

namespace backend.Features.Alerts;

/// <summary>
/// US-05: zet een alert in OCSF-formaat (https://schema.ocsf.io) om naar ons interne formaat.
/// We controleren de OCSF-velden die we nodig hebben. Iedere fout krijgt de naam van het
/// OCSF-veld, zodat de bron precies ziet wat er mis is (AC 2).
///
/// Verplicht:  class_uid, severity_id, time, metadata, en een uid en titel (zie hieronder)
/// Optioneel:  class_name, metadata.product.name, message, observables
/// </summary>
public static class OcsfAlertMapper
{
    public const int MaxObservables = 100;

    // Bekende OCSF-klassen, voor als de bron geen class_name meestuurt
    private static readonly Dictionary<int, string> KnownClasses = new()
    {
        [1001] = "File System Activity",
        [1007] = "Process Activity",
        [2001] = "Security Finding",
        [2004] = "Detection Finding",
        [3001] = "Account Change",
        [3002] = "Authentication",
        [4001] = "Network Activity",
        [4002] = "HTTP Activity",
        [4003] = "DNS Activity",
        [4009] = "Email Activity",
    };

    // OCSF observable.type_id, voor als de bron geen type als tekst meestuurt
    private static readonly Dictionary<int, string> ObservableTypes = new()
    {
        [1] = "Hostname",
        [2] = "IP Address",
        [3] = "MAC Address",
        [4] = "User Name",
        [5] = "Email Address",
        [6] = "URL String",
        [7] = "File Name",
        [8] = "Hash",
        [9] = "Process Name",
        [99] = "Other",
    };

    public sealed record Result(IngestAlertRequest? Request, Dictionary<string, string[]> Errors)
    {
        public bool IsValid => Errors.Count == 0;
    }

    public static Result Map(JsonElement payload, DateTime utcNow)
    {
        var errors = new Dictionary<string, string[]>();

        if (payload.ValueKind != JsonValueKind.Object)
        {
            errors["$"] = ["De payload moet een OCSF-object zijn."];
            return new Result(null, errors);
        }

        // class_uid: welke soort gebeurtenis (bijv. 2004 = Detection Finding)
        var classUid = ReadInt(payload, "class_uid");
        if (classUid is null)
            errors["class_uid"] = ["Verplicht: een geheel getal (OCSF-klasse, bijv. 2004)."];
        else if (classUid <= 0)
            errors["class_uid"] = ["Moet groter dan 0 zijn."];

        var className = ReadString(payload, "class_name");
        if (className is { Length: > 100 })
            errors["class_name"] = ["Maximaal 100 tekens."];

        // severity_id: 0 Unknown, 1 Informational, 2 Low, 3 Medium, 4 High, 5 Critical, 6 Fatal, 99 Other
        var severityId = ReadInt(payload, "severity_id");
        Alert.AlertSeverity? severity = null;
        if (severityId is null)
            errors["severity_id"] = ["Verplicht: een geheel getal van 0 tot en met 6, of 99."];
        else
        {
            severity = ToSeverity(severityId.Value);
            if (severity is null)
                errors["severity_id"] = ["Ongeldige waarde. Toegestaan: 0 t/m 6 of 99."];
        }

        // time: tijdstip volgens de bron, in milliseconden sinds 1970 (UTC)
        DateTime? detectedAt = null;
        if (!payload.TryGetProperty("time", out var timeEl) || timeEl.ValueKind != JsonValueKind.Number
            || !timeEl.TryGetInt64(out var epochMs))
        {
            errors["time"] = ["Verplicht: tijdstip in milliseconden sinds 1970 (UTC)."];
        }
        else if (epochMs <= 0 || epochMs > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds())
        {
            errors["time"] = ["Ongeldig tijdstip."];
        }
        else
        {
            detectedAt = DateTimeOffset.FromUnixTimeMilliseconds(epochMs).UtcDateTime;
            if (detectedAt > utcNow.AddMinutes(5))
                errors["time"] = ["Mag niet in de toekomst liggen."];
        }

        // metadata is verplicht in OCSF. metadata.uid is het ID in het bronsysteem (voor dubbele alerts)
        JsonElement metadata = default;
        var hasMetadata = payload.TryGetProperty("metadata", out metadata) && metadata.ValueKind == JsonValueKind.Object;
        if (!hasMetadata)
            errors["metadata"] = ["Verplicht: een object met minimaal metadata.uid."];

        payload.TryGetProperty("finding_info", out var findingInfo);
        var hasFindingInfo = findingInfo.ValueKind == JsonValueKind.Object;

        var externalId = (hasMetadata ? ReadString(metadata, "uid") : null)
                         ?? (hasFindingInfo ? ReadString(findingInfo, "uid") : null);
        if (hasMetadata && string.IsNullOrWhiteSpace(externalId))
            errors["metadata.uid"] = ["Verplicht: het ID van de alert in het bronsysteem (of finding_info.uid)."];
        else if (externalId is { Length: > 200 })
            errors["metadata.uid"] = ["Maximaal 200 tekens."];

        // Titel: finding_info.title, anders message
        var title = (hasFindingInfo ? ReadString(findingInfo, "title") : null) ?? ReadString(payload, "message");
        if (string.IsNullOrWhiteSpace(title))
            errors["finding_info.title"] = ["Verplicht: finding_info.title of message."];
        else if (title.Length > 500)
            errors["finding_info.title"] = ["Maximaal 500 tekens."];

        var observables = ReadObservables(payload, errors);

        if (errors.Count > 0)
            return new Result(null, errors);

        var request = new IngestAlertRequest(
            ExternalId: externalId!.Trim(),
            Title: title!.Trim(),
            Severity: severity,
            DetectedAt: detectedAt,
            Raw: payload.Clone(),                           // AC 4: de hele originele payload
            Observables: observables,
            ClassUid: classUid,
            ClassName: string.IsNullOrWhiteSpace(className)
                ? KnownClasses.GetValueOrDefault(classUid!.Value, "Onbekend")
                : className.Trim());

        return new Result(request, errors);
    }

    // US-05: OCSF heeft meer niveaus dan wij. Unknown en Other worden Medium, zodat ze niet wegzakken.
    private static Alert.AlertSeverity? ToSeverity(int severityId) => severityId switch
    {
        0 or 99 => Alert.AlertSeverity.Medium,
        1 or 2 => Alert.AlertSeverity.Low,
        3 => Alert.AlertSeverity.Medium,
        4 => Alert.AlertSeverity.High,
        5 or 6 => Alert.AlertSeverity.Critical,
        _ => null
    };

    // US-12: OCSF observables { name, type, type_id, value } -> onze observables { type, value, role }
    private static List<IngestObservableRequest>? ReadObservables(JsonElement payload, Dictionary<string, string[]> errors)
    {
        if (!payload.TryGetProperty("observables", out var list) || list.ValueKind == JsonValueKind.Null)
            return null;

        if (list.ValueKind != JsonValueKind.Array)
        {
            errors["observables"] = ["Moet een lijst zijn."];
            return null;
        }

        if (list.GetArrayLength() > MaxObservables)
        {
            errors["observables"] = [$"Maximaal {MaxObservables} observables per alert."];
            return null;
        }

        var result = new List<IngestObservableRequest>();
        var i = 0;
        foreach (var item in list.EnumerateArray())
        {
            var key = $"observables[{i++}]";
            if (item.ValueKind != JsonValueKind.Object)
            {
                errors[key] = ["Observable moet een object zijn."];
                continue;
            }

            var value = ReadString(item, "value");
            var typeId = ReadInt(item, "type_id");
            var type = ReadString(item, "type")
                       ?? (typeId is { } id ? ObservableTypes.GetValueOrDefault(id) : null);
            var role = ReadString(item, "name");               // OCSF: het veld waar de waarde vandaan komt

            if (string.IsNullOrWhiteSpace(value))
                errors[$"{key}.value"] = ["Verplicht."];
            else if (value.Length > 2048)
                errors[$"{key}.value"] = ["Maximaal 2048 tekens."];

            if (string.IsNullOrWhiteSpace(type))
                errors[$"{key}.type"] = ["Verplicht: type of een bekende type_id."];
            else if (type.Length > 100)
                errors[$"{key}.type"] = ["Maximaal 100 tekens."];

            if (role is { Length: > 100 })
                errors[$"{key}.name"] = ["Maximaal 100 tekens."];

            result.Add(new IngestObservableRequest(type, value, string.IsNullOrWhiteSpace(role) ? "Onbekend" : role));
        }

        return result;
    }

    private static string? ReadString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static int? ReadInt(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var v) ? v : null;
}
