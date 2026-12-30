using System.Text.Json;
using System.Text.Json.Serialization;

namespace backend.Services.Json;

/// <summary>
/// Alle tijden staan als UTC in de database, maar SQL Server onthoudt dat niet.
/// Zonder "Z" leest de browser ze als lokale tijd en loopt de SLA-timer (US-14) een uur of meer scheef.
/// </summary>
public sealed class UtcDateTimeConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTime();

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime());
}
