using System.Text;
using backend.Data;
using backend.Dtos.Authentication.Login;
using backend.Services.Authentication;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace backend.Features.Authentication;

public static class LoginUserEndpoint
{
    public static void MapLoginUserEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/login", async Task<IResult> (
            LoginRequest request,
            SocDbContext db,
            TotpAuthenticator totp,
            JwtTokenGenerator tokenGenerator,
            LoginLockout lockout,
            CancellationToken cancellationToken) =>
        {
            if (Encoding.UTF8.GetByteCount(request.Password) > 72)
            {
                return TypedResults.Unauthorized();
            }

            // Cleans up email (NFR-01) and looks up the user in the database
            var email = AuthenticationEndpointHelpers.NormalizeEmail(request.Email);
            if (lockout.IsLocked(email))
            {
                return AuthenticationEndpointHelpers.AccountLocked();
            }

            var user = await db.Users.SingleOrDefaultAsync(
                candidate => candidate.Email == email,
                cancellationToken);

            // if anything goes wrong, the user should not be able to log in, so we return "Unauthorized"
            if (user is null
                || !user.IsActive
                || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash)
                || !user.TwoFactorEnabled
                || user.TwoFactorSecretProtected is null)
            {
                return AuthenticationEndpointHelpers.Fail(lockout, email);
            }

            // Verify the TOTP code and update the last used counter if successful
            var secret = totp.Unprotect(user.TwoFactorSecretProtected);
            var counter = totp.FindMatchingCounter(secret, request.Code);
            if (counter is null)
            {
                return AuthenticationEndpointHelpers.Fail(lockout, email);
            }

            // Update the last used TOTP counter in the database, but only if it is greater than the previous one
            var updated = await db.Users
                .Where(candidate => candidate.Id == user.Id
                    && candidate.TwoFactorEnabled
                    && candidate.LastTwoFactorCounter < counter.Value)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(candidate => candidate.LastTwoFactorCounter, counter.Value),
                    cancellationToken);

            // If the update did not affect exactly one row, it means the counter was not greater than the previous one
            if (updated != 1)
            {
                return AuthenticationEndpointHelpers.Fail(lockout, email);
            }

            lockout.Reset(email);
            return TypedResults.Ok(new LoginResponse(tokenGenerator.GenerateToken(user)));
        })
        .WithName("LoginUser")
        .WithSummary("Log in with a password and authenticator code")
        .WithDescription("Issues an access token only after both the password and a fresh TOTP code are verified.")
        .Produces<LoginResponse>(StatusCodes.Status200OK)
        .ProducesProblem(StatusCodes.Status401Unauthorized)
        .ProducesProblem(StatusCodes.Status423Locked)
        .RequireRateLimiting("authentication")
        .AllowAnonymous();
    }
}
