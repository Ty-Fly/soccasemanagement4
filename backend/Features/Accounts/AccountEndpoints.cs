using System.Security.Claims;
using backend.Dtos.Accounts;
using backend.Services.Accounts;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace backend.Features.Accounts;

public static class AccountEndpoints
{
    public static void MapAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/accounts")
            .RequireAuthorization("RequireManager")
            .WithTags("Accounts");

        group.MapGet("/", async (IAccountService accounts, CancellationToken cancellationToken) =>
                TypedResults.Ok(await accounts.GetAccountsAsync(cancellationToken)))
            .WithName("GetAccounts")
            .WithSummary("List all user accounts")
            .Produces<IReadOnlyList<AccountResponse>>(StatusCodes.Status200OK);

        group.MapGet("/tenants", async (IAccountService accounts, CancellationToken cancellationToken) =>
                TypedResults.Ok(await accounts.GetTenantsAsync(cancellationToken)))
            .WithName("GetAccountTenants")
            .WithSummary("List tenants for client account creation")
            .Produces<IReadOnlyList<TenantResponse>>(StatusCodes.Status200OK);

        group.MapGet("/{id:int}", async Task<Results<Ok<AccountResponse>, NotFound>> (
                int id,
                IAccountService accounts,
                CancellationToken cancellationToken) =>
            {
                var account = await accounts.GetAccountAsync(id, cancellationToken);
                return account is null ? TypedResults.NotFound() : TypedResults.Ok(account);
            })
            .WithName("GetAccountById")
            .WithSummary("Get an account by ID")
            .Produces<AccountResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost("/", async Task<Results<Created<CreatedAccountResponse>, BadRequest<ProblemDetails>, Conflict<ProblemDetails>>> (
                CreateAccountRequest request,
                IAccountService accounts,
                CancellationToken cancellationToken) =>
            {
                var result = await accounts.CreateAsync(request, cancellationToken);
                return result.Status switch
                {
                    CreateAccountStatus.Created => TypedResults.Created(
                        $"/api/accounts/{result.Account!.Id}",
                        result.Account),
                    CreateAccountStatus.EmailConflict => TypedResults.Conflict(new ProblemDetails
                    {
                        Status = StatusCodes.Status409Conflict,
                        Title = "Er bestaat al een account met dit e-mailadres."
                    }),
                    CreateAccountStatus.TenantNotFound => TypedResults.BadRequest(new ProblemDetails
                    {
                        Status = StatusCodes.Status400BadRequest,
                        Title = "Kies een bestaande klant voor dit klantaccount."
                    }),
                    _ => TypedResults.BadRequest(new ProblemDetails
                    {
                        Status = StatusCodes.Status400BadRequest,
                        Title = "Naam of rol is ongeldig."
                    })
                };
            })
            .WithName("CreateAccount")
            .WithSummary("Create an account and issue a one-time setup token")
            .WithDescription("The returned setup token is shown only once. Share the generated setup link with the employee.")
            .Produces<CreatedAccountResponse>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPatch("/{id:int}/deactivate", async Task<Results<Ok<DeactivatedAccountResponse>, NotFound, Conflict<ProblemDetails>>> (
                int id,
                ClaimsPrincipal principal,
                IAccountService accounts,
                CancellationToken cancellationToken) =>
            {
                if (!int.TryParse(principal.FindFirstValue("sub"), out var managerId))
                    return TypedResults.Conflict(new ProblemDetails
                    {
                        Status = StatusCodes.Status409Conflict,
                        Title = "De manageridentiteit ontbreekt."
                    });

                var result = await accounts.DeactivateAsync(id, managerId, cancellationToken);
                return result.Status switch
                {
                    DeactivateAccountStatus.NotFound => TypedResults.NotFound(),
                    DeactivateAccountStatus.CannotDeactivateSelf => TypedResults.Conflict(new ProblemDetails
                    {
                        Status = StatusCodes.Status409Conflict,
                        Title = "Je kunt je eigen account niet deactiveren."
                    }),
                    _ => TypedResults.Ok(new DeactivatedAccountResponse(result.ReleasedCases))
                };
            })
            .WithName("DeactivateAccount")
            .WithSummary("Deactivate an account and release its open cases")
            .Produces<DeactivatedAccountResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);

        group.MapPatch("/{id:int}/reactivate", async Task<Results<NoContent, NotFound>> (
                int id,
                IAccountService accounts,
                CancellationToken cancellationToken) =>
            {
                return await accounts.ReactivateAsync(id, cancellationToken)
                    ? TypedResults.NoContent()
                    : TypedResults.NotFound();
            })
            .WithName("ReactivateAccount")
            .WithSummary("Reactivate a deactivated account")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        app.MapPost("/api/account-invitations/setup", async Task<Results<Ok<InvitationSetupResponse>, UnauthorizedHttpResult>> (
                SetupInvitationRequest request,
                IAccountService accounts,
                CancellationToken cancellationToken) =>
            {
                var setup = await accounts.SetupInvitationAsync(request, cancellationToken);
                return setup is null
                    ? TypedResults.Unauthorized()
                    : TypedResults.Ok(setup);
            })
            .AllowAnonymous()
            .WithTags("Accounts")
            .WithName("SetupInvitedAccount")
            .WithSummary("Set a password using a one-time account invitation")
            .WithDescription("Invitation tokens expire after seven days and can be used only once.")
            .Produces<InvitationSetupResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);
    }
}
