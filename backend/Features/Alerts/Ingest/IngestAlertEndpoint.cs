using System.Security.Claims;
using backend.Services.Ingest;
using backend.Services.MultiTenancy;
using Microsoft.AspNetCore.Http.HttpResults;

namespace backend.Features.Alerts;

public static class IngestAlertEndpoint
{
    public sealed record IngestAlertResponse(
        int AlertId,
        int TenantId,
        string Status,
        bool Duplicate);

    public static IEndpointRouteBuilder MapIngestAlertEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ingest/alerts", HandleAsync)
            .RequireAuthorization("IngestOnly")
            .WithName("IngestAlert")
            .WithTags("Ingest")
            .WithSummary("Ontvangt een alert met optionele observables")
            .WithDescription(
                "Authenticatie met X-Api-Key. De tenant wordt bepaald door de API-key.")
            .Produces<IngestAlertResponse>(StatusCodes.Status201Created)
            .Produces<IngestAlertResponse>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }

    private static async Task<Results<
        Created<IngestAlertResponse>,
        Ok<IngestAlertResponse>,
        ValidationProblem>> HandleAsync(
        IngestAlertRequest request,
        ICurrentTenant currentTenant,
        ClaimsPrincipal user,
        IIngestService ingest,
        CancellationToken ct)
    {
        var errors = Validate(request);

        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        // Tenant en bron komen uit de API-key, nooit uit de body.
        var tenantId = currentTenant.TenantId;
        var source = user.FindFirstValue("name")!;

        var result = await ingest.IngestAsync(
            tenantId, source, request, ct);

        var response = new IngestAlertResponse(
            result.Alert.Id,
            result.Alert.TenantId,
            result.Alert.Status.ToString(),
            result.IsDuplicate);

        return result.IsDuplicate
            ? TypedResults.Ok(response)
            : TypedResults.Created(
                $"/api/alerts/{response.AlertId}",
                response);
    }

    private static Dictionary<string, string[]> Validate(
        IngestAlertRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.ExternalId))
            errors["externalId"] =
                ["Verplicht: het ID van de alert in het bronsysteem."];
        else if (request.ExternalId.Length > 200)
            errors["externalId"] = ["Maximaal 200 tekens."];

        if (string.IsNullOrWhiteSpace(request.Title))
            errors["title"] = ["Verplicht."];
        else if (request.Title.Length > 500)
            errors["title"] = ["Maximaal 500 tekens."];

        if (request.DetectedAt is { } detectedAt
            && detectedAt.ToUniversalTime() > DateTime.UtcNow.AddMinutes(5))
        {
            errors["detectedAt"] =
                ["Mag niet in de toekomst liggen."];
        }

        if (request.Observables is { Count: > 100 })
        {
            errors["observables"] =
                ["Maximaal 100 observables per alert."];
        }

        if (request.Observables is not null)
        {
            for (var i = 0; i < request.Observables.Count; i++)
            {
                var item = request.Observables[i];

                if (item is null)
                {
                    errors[$"observables[{i}]"] =
                        ["Observable mag niet leeg zijn."];
                    continue;
                }

                if (string.IsNullOrWhiteSpace(item.Type))
                    errors[$"observables[{i}].type"] = ["Type is verplicht."];
                else if (item.Type.Length > 100)
                    errors[$"observables[{i}].type"] =
                        ["Type mag maximaal 100 tekens bevatten."];

                if (string.IsNullOrWhiteSpace(item.Value))
                    errors[$"observables[{i}].value"] = ["Waarde is verplicht."];
                else if (item.Value.Length > 2048)
                    errors[$"observables[{i}].value"] =
                        ["Waarde mag maximaal 2048 tekens bevatten."];

                if (string.IsNullOrWhiteSpace(item.Role))
                    errors[$"observables[{i}].role"] = ["Rol is verplicht."];
                else if (item.Role.Length > 100)
                    errors[$"observables[{i}].role"] =
                        ["Rol mag maximaal 100 tekens bevatten."];
            }
        }

        return errors;
    }
}