using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace backend.Services.MultiTenancy;

/// <summary>
/// US-01 AC 1: een klant krijgt op alles wat niet voor hem is een 404 zonder inhoud.
/// Een 403 zou bevestigen dat het onderdeel bestaat. Medewerkers krijgen gewoon een 403.
/// </summary>
public sealed class ClientNotFoundResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler defaultHandler = new();

    public Task HandleAsync(
        RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult result)
    {
        if (result.Forbidden && context.User.IsInRole(nameof(Models.User.UserRole.Client)))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        }

        return defaultHandler.HandleAsync(next, context, policy, result);
    }
}
