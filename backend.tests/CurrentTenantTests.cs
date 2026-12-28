using System.Security.Claims;
using backend.Services.MultiTenancy;
using Microsoft.AspNetCore.Http;

namespace backend.Tests;

public sealed class CurrentTenantTests
{
    [Theory]
    [InlineData(7, true)]
    [InlineData(8, false)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    public void ClientAccessRequiresMatchingPositiveTenant(int requestedTenant, bool expected)
    {
        Assert.Equal(expected, CreateTenant("Client", "7").HasTenantAccess(requestedTenant));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    [InlineData("0")]
    [InlineData("-1")]
    public void MissingOrInvalidTenantClaimIsRejected(string? tenantId)
    {
        var tenant = CreateTenant("Client", tenantId);

        Assert.Throws<UnauthorizedAccessException>(() => tenant.HasTenantAccess(7));
    }

    [Theory]
    [InlineData("Analyst", true)]
    [InlineData("Client", false)]
    [InlineData(null, false)]
    public void EmployeeRequiresAnAuthenticatedNonClient(string? role, bool expected)
    {
        Assert.Equal(expected, CreateTenant(role, "7").IsEmployee);
    }

    private static CurrentTenant CreateTenant(string? role, string? tenantId)
    {
        var claims = new List<Claim>();
        if (role is not null)
            claims.Add(new Claim(ClaimTypes.Role, role));
        if (tenantId is not null)
            claims.Add(new Claim("tenant_id", tenantId));

        return new CurrentTenant(new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, role is null ? null : "test"))
            }
        });
    }
}
