using System.Security.Claims;
using System.Text.Json;
using backend.Services.Ingest;
using backend.Services.MultiTenancy;
using Microsoft.AspNetCore.Http.HttpResults;

namespace backend.Features.Alerts;

public static class IngestAlertEndpoint
{
    public sealed record IngestAlertResponse(int AlertId, int TenantId, string Status, bool Duplicate);

    public static IEndpointRouteBuilder MapIngestAlertEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/alerts/ingest", HandleAsync)
            .RequireAuthorization("IngestOnly")
            .WithName("IngestAlert")
            .WithTags("Ingest")
            .WithSummary("Ontvangt een alert in OCSF-formaat van een externe bron (US-05)")
            .WithDescription("Authenticatie met header X-Api-Key. De klant wordt bepaald door de key. " +
                             "De body is een OCSF-event met minimaal class_uid, severity_id, time, metadata.uid " +
                             "en finding_info.title (of message). Een alert met een bekende metadata.uid wordt " +
                             "niet opnieuw aangemaakt (200, duplicate = true).")
            .Accepts<JsonElement>("application/json")
            .Produces<IngestAlertResponse>(StatusCodes.Status201Created)
            .Produces<IngestAlertResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }

    private static async Task<Results<Created<IngestAlertResponse>, Ok<IngestAlertResponse>, ValidationProblem>> HandleAsync(
        JsonElement payload,
        ICurrentTenant currentTenant,
        ClaimsPrincipal user,
        IIngestService ingest,
        CancellationToken ct)
    {
        // Alles van buiten is onbetrouwbaar: eerst controleren tegen OCSF (AC 2). Bij een fout wordt niets opgeslagen.
        var mapped = OcsfAlertMapper.Map(payload, DateTime.UtcNow);
        if (!mapped.IsValid)
            return TypedResults.ValidationProblem(mapped.Errors);

        // Tenant en bron komen uit de API-key (IngestApiKeyHandler), niet uit de body (AC 1)
        var tenantId = currentTenant.TenantId;
        var source = user.FindFirstValue("name")!;

        var result = await ingest.IngestAsync(tenantId, source, mapped.Request!, ct);

        var response = new IngestAlertResponse(
            result.Alert.Id,
            result.Alert.TenantId,
            result.Alert.Status.ToString(),
            result.IsDuplicate);

        return result.IsDuplicate
            ? TypedResults.Ok(response)
            : TypedResults.Created($"/api/alerts/{response.AlertId}", response);
    }
}
