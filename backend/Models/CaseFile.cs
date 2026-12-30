namespace backend.Models;

public sealed class CaseFile
{
    public int Id { get; set; }
    public int CaseId { get; set; }
    public Case Case { get; set; } = null!;
    public int TenantId { get; set; }
    public required string Name { get; set; }
    public int Size { get; set; }
    public required byte[] Data { get; set; }
    public DateTime UploadedAt { get; set; }
    public int UploadedByUserId { get; set; }
    public User UploadedByUser { get; set; } = null!;
}
