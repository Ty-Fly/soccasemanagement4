namespace backend.Models;

public sealed class Observable
{
    public int Id { get; set; }
    public int TenantId { get; set; }

    // US-12: een observable hoort bij de alert waarmee hij binnenkwam
    public int? AlertId { get; set; }
    public Alert? Alert { get; set; }

    public required string Type { get; set; }
    public required string Value { get; set; }
    public string Role { get; set; } = "Onbekend";

    public DateTime CreatedAt { get; set; }
}
