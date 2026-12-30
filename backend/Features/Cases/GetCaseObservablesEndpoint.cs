using backend.Data;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Cases;

public static class GetCaseObservablesEndpoint
{
    public sealed record CaseObservableResponse(
        string Type,
        string Value,
        string Role,
        IReadOnlyList<int> AlertIds);

    public static IEndpointRouteBuilder MapGetCaseObservablesEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/cases/{caseId:int}/observables", HandleAsync)
            .RequireAuthorization("EmployeeOnly")
            .WithName("GetCaseObservables")
            .WithTags("Cases")
            .WithSummary("Haalt unieke observables van alle alerts bij een case op")
            .Produces<List<CaseObservableResponse>>()
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }

    private static async Task<Results<
        Ok<List<CaseObservableResponse>>,
        NotFound>> HandleAsync(
        int caseId,
        SocDbContext db,
        CancellationToken ct)
    {
        // Haal de tenant van de case uit de database.
        var caseTenantId = await db.Cases
            .AsNoTracking()
            .Where(c => c.Id == caseId)
            .Select(c => (int?)c.TenantId)
            .SingleOrDefaultAsync(ct);

        if (caseTenantId is null)
            return TypedResults.NotFound();

        // Alleen observables van alerts die bij deze case én
        // bij dezelfde tenant horen.
        var rows = await db.Observables
            .AsNoTracking()
            .Where(o =>
                o.AlertId.HasValue
                && o.TenantId == caseTenantId.Value
                && o.Alert != null
                && o.Alert.CaseId == caseId
                && o.Alert.TenantId == caseTenantId.Value)
            .Select(o => new
            {
                o.Type,
                o.Value,
                o.Role,
                AlertId = o.AlertId!.Value
            })
            .ToListAsync(ct);

        // De frontend toont iedere combinatie van type + waarde
        // maar één keer. We verzamelen wel alle bijbehorende alert-ID's.
        var result = rows
            .GroupBy(o => new { o.Type, o.Value })
            .Select(group => new CaseObservableResponse(
                group.Key.Type,
                group.Key.Value,
                group.First().Role,
                group.Select(o => o.AlertId)
                    .Distinct()
                    .OrderBy(id => id)
                    .ToList()))
            .OrderBy(o => o.Type)
            .ThenBy(o => o.Value)
            .ToList();

        return TypedResults.Ok(result);
    }
}