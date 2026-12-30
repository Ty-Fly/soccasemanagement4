using System.Security.Claims;
using backend.Data;
using backend.Models;
using backend.Services.Timeline;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class CaseFileEndpoints
{
    private const int MaxFileSize = 25 * 1024 * 1024;
    private const int MaxRequestSize = MaxFileSize + 64 * 1024;

    public static void MapCaseFileEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cases/{id:int}/files").WithTags("Cases");
        var employee = group.MapGroup("").RequireAuthorization("EmployeeOnly");

        employee.MapGet("", async (int id, SocDbContext db, CancellationToken ct) =>
        {
            var files = await db.CaseFiles.AsNoTracking().Where(f => f.CaseId == id && f.TenantId == f.Case.TenantId)
                .OrderBy(f => f.Id)
                .Select(f => new
                {
                    f.Id, f.Name, f.Size, f.TenantId, UploadedAt = DateTime.SpecifyKind(f.UploadedAt, DateTimeKind.Utc),
                    UploadedBy = f.UploadedByUser.Name, IsFinalReport = f.Case.FinalReportFileId == f.Id
                }).ToListAsync(ct);
            return Results.Ok(files);
        });

        employee.MapPost("", async (int id, HttpRequest request, ClaimsPrincipal user, SocDbContext db,
            ITimelineService timeline, CancellationToken ct) =>
        {
            if (user.IsInRole(nameof(User.UserRole.AccountManager)) ||
                !int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub"), out var analystId))
                return Results.Forbid();

            if (request.ContentLength > MaxRequestSize)
                return Results.BadRequest("Een PDF mag maximaal 25 MB zijn.");
            if (!request.HasFormContentType)
                return Results.BadRequest("Selecteer één PDF-bestand.");

            var target = await db.Cases.SingleOrDefaultAsync(c => c.Id == id, ct);
            if (target is null) return Results.NotFound();
            if (target.Status == Case.CaseStatus.Gesloten) return Results.Conflict("Deze case is gesloten.");

            IFormCollection form;
            try
            {
                form = await request.ReadFormAsync(ct);
            }
            catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
            {
                return Results.BadRequest("Selecteer één geldig PDF-bestand van maximaal 25 MB.");
            }

            var file = form.Files.GetFile("file");
            if (form.Files.Count != 1 || file is null)
                return Results.BadRequest("Selecteer één PDF-bestand.");
            if (file.Length > MaxFileSize)
                return Results.BadRequest("Een PDF mag maximaal 25 MB zijn.");

            var name = Path.GetFileName(file.FileName.Replace('\\', '/')).Trim();
            if (name.Length > 255 || name.Any(char.IsControl) ||
                !name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) || file.Length < 5)
                return Results.BadRequest("Selecteer een geldig PDF-bestand met een geldige bestandsnaam.");

            await using var stream = file.OpenReadStream();
            var data = new byte[(int)file.Length];
            await stream.ReadExactlyAsync(data.AsMemory(0, 5), ct);
            if (!data.AsSpan(0, 5).SequenceEqual("%PDF-"u8))
                return Results.BadRequest("Alleen PDF-bestanden worden geaccepteerd.");
            await stream.ReadExactlyAsync(data.AsMemory(5), ct);

            var entry = timeline.Add(target, TimelineEntry.EntryType.Other, $"Bestand toegevoegd: {name}.", analystId);
            db.CaseFiles.Add(new CaseFile
            {
                CaseId = id, TenantId = target.TenantId, Name = name, Size = data.Length, Data = data,
                UploadedAt = entry.CreatedAt, UploadedByUserId = analystId
            });
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).WithMetadata(new RequestSizeLimitAttribute(MaxRequestSize), new RequestFormLimitsAttribute
        {
            MultipartBodyLengthLimit = MaxFileSize
        });

        employee.MapPut("/{fileId:int}/final-report", async (int id, int fileId, ClaimsPrincipal user,
            SocDbContext db, CancellationToken ct) =>
        {
            if (user.IsInRole(nameof(User.UserRole.AccountManager))) return Results.Forbid();

            var changed = await db.Cases
                .Where(c => c.Id == id && c.Status != Case.CaseStatus.Gesloten &&
                    db.CaseFiles.Any(f => f.Id == fileId && f.CaseId == id && f.TenantId == c.TenantId))
                .ExecuteUpdateAsync(setters => setters.SetProperty(c => c.FinalReportFileId, fileId), ct);

            if (changed > 0) return Results.NoContent();
            if (await db.Cases.AnyAsync(c => c.Id == id && c.Status == Case.CaseStatus.Gesloten, ct))
                return Results.Conflict("Deze case is gesloten.");
            return Results.NotFound();
        });

        group.MapGet("/{fileId:int}", async (int id, int fileId, ClaimsPrincipal user, HttpResponse response,
            SocDbContext db, CancellationToken ct) =>
        {
            var query = db.CaseFiles.AsNoTracking().Where(f => f.Id == fileId && f.CaseId == id && f.TenantId == f.Case.TenantId);
            if (user.IsInRole(nameof(User.UserRole.Client)))
            {
                if (!TryGetTenantId(user, out var tenantId)) return Results.NotFound();
                query = query.Where(f => f.TenantId == tenantId && f.Case.FinalReportFileId == f.Id);
            }
            var file = await query.Select(f => new { f.Name, f.Data }).SingleOrDefaultAsync(ct);
            if (file is null) return Results.NotFound();
            response.Headers.CacheControl = "private, no-store";
            response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(file.Data, "application/pdf", file.Name);
        }).RequireAuthorization();
    }

    internal static bool TryGetTenantId(ClaimsPrincipal user, out int tenantId) =>
        int.TryParse(user.FindFirstValue("tenant_id"), out tenantId) && tenantId > 0;
}
