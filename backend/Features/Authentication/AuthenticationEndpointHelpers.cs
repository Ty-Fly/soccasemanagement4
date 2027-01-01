using backend.Services.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;

namespace backend.Features.Authentication;

internal static class AuthenticationEndpointHelpers
{
    // Cleans up email (NFR-01) and looks up the user in the database
    public static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    // US-02 AC 3: 423 als het account (nu) geblokkeerd is
    public static ProblemHttpResult AccountLocked() => TypedResults.Problem(
        statusCode: StatusCodes.Status423Locked,
        title: "Account is temporarily locked.");

    // Telt een mislukte poging: 401, of 423 bij de vijfde keer
    public static IResult Fail(LoginLockout lockout, string email) =>
        lockout.RegisterFailure(email) ? AccountLocked() : TypedResults.Unauthorized();
}
