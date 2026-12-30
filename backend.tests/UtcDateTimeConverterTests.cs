using System.Text.Json;
using backend.Services.Json;

namespace backend.Tests;

public sealed class UtcDateTimeConverterTests
{
    private static readonly JsonSerializerOptions Options = new() { Converters = { new UtcDateTimeConverter() } };

    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Utc)]
    public void DatabaseTimeIsSentAsUtc(DateTimeKind kind)
    {
        var value = new DateTime(2026, 12, 28, 19, 0, 0, kind);

        Assert.Equal("\"2026-12-28T19:00:00Z\"", JsonSerializer.Serialize(value, Options));
    }

    [Fact]
    public void EmptyTimeStaysNull()
    {
        Assert.Equal("null", JsonSerializer.Serialize<DateTime?>(null, Options));
    }
}
