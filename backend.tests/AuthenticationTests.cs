using backend.Models;
using backend.Services.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.IdentityModel.JsonWebTokens;

namespace backend.Tests;

public sealed class AuthenticationTests
{
    [Fact]
    public void TokenContainsIdentityRoleAndTenantClaims()
    {
        var settings = new JwtSettings
        {
            Issuer = "test-issuer",
            Audience = "test-audience",
            SigningKey = new string('k', 32)
        };
        var user = new User
        {
            Id = 42,
            TenantId = 7,
            Name = "Test Analyst",
            Email = "analyst@example.test",
            PasswordHash = "unused",
            Role = User.UserRole.Analyst
        };

        var token = new JsonWebToken(new JwtTokenGenerator(settings).GenerateToken(user));

        Assert.Equal("42", token.GetClaim("sub").Value);
        Assert.Equal("Analyst", token.GetClaim("role").Value);
        Assert.Equal("7", token.GetClaim("tenant_id").Value);
        Assert.Equal(settings.Issuer, token.Issuer);
        Assert.Equal(settings.Audience, Assert.Single(token.Audiences));
        Assert.False(token.TryGetClaim("PasswordHash", out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("12a456")]
    [InlineData("1234567")]
    public void TotpRejectsInvalidCodeFormats(string code)
    {
        var authenticator = new TotpAuthenticator(new EphemeralDataProtectionProvider());

        Assert.Null(authenticator.FindMatchingCounter(authenticator.CreateSecret(), code));
    }

    [Fact]
    public void TotpSecretCanBeProtectedAndRecovered()
    {
        var authenticator = new TotpAuthenticator(new EphemeralDataProtectionProvider());
        var secret = authenticator.CreateSecret();

        var protectedSecret = authenticator.Protect(secret);

        Assert.NotEqual(secret, protectedSecret);
        Assert.Equal(secret, authenticator.Unprotect(protectedSecret));
    }
}
