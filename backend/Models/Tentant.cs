namespace backend.Models;

public sealed class Tenant
{
    public int Id { get; set; }
    public string Name { get; set; } = null!;
    public string? LogoUrl { get; set; }
    public List<string> EnvironmentUrls { get; set; } = [];
    public string? KeystoreReference { get; set; }
}