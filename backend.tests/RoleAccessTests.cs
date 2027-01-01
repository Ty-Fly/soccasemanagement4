using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.RegularExpressions;
using backend.Data;
using backend.Models;
using backend.Services.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Role = backend.Models.User.UserRole;

namespace backend.Tests;

/// <summary>
/// US-03 AC 4: controleert per rol welke endpoints zijn toegestaan.
/// De endpoints komen uit de API zelf. Een nieuw endpoint is standaard alleen voor medewerkers;
/// wijkt het daarvan af, dan moet de regel hieronder bewust worden aangepast.
/// </summary>
public sealed class RoleAccessTests : IClassFixture<ApiFactory>
{
    private static readonly Role[] Everyone = Enum.GetValues<Role>();
    private static readonly Role[] Employees = [Role.Analyst, Role.SecurityEngineer, Role.Manager, Role.AccountManager];

    private readonly ApiFactory factory;

    public RoleAccessTests(ApiFactory factory)
    {
        this.factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SocDbContext>();
        if (db.Users.Any()) return;

        db.Tenants.Add(new Tenant { Id = 1, Name = "Klant A" });
        foreach (var role in Everyone) db.Users.Add(UserWith(role));
        db.SaveChanges();
    }

    private static Role[] AllowedRoles(string method, string route) => route switch
    {
        _ when route.StartsWith("/api/portal/") => [Role.Client],
        _ when route.StartsWith("/api/accounts") => [Role.Manager],
        "/api/stats/management" => [Role.Manager],
        "/api/stats/engineering" => [Role.SecurityEngineer, Role.Manager],
        // Berichten sturen en een bestand openen mag de klant ook, maar alleen bij eigen cases (US-01)
        "/api/cases/{id:int}/messages" => Everyone,
        "/api/cases/{id:int}/files/{fileId:int}" when method == "GET" => Everyone,
        _ => Employees
    };

    [Theory]
    [InlineData(Role.Analyst)]
    [InlineData(Role.SecurityEngineer)]
    [InlineData(Role.Manager)]
    [InlineData(Role.AccountManager)]
    [InlineData(Role.Client)]
    public async Task RoleHasOnlyTheAgreedAccess(Role role)
    {
        using var scope = factory.Services.CreateScope();
        var policies = scope.ServiceProvider.GetRequiredService<IAuthorizationPolicyProvider>();
        var authorization = scope.ServiceProvider.GetRequiredService<IAuthorizationService>();
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim("role", role.ToString())], "Test", "name", "role"));
        using var client = CreateClient(role);
        // Een klant krijgt 404 in plaats van 403, zie US-01
        var denied = role == Role.Client ? HttpStatusCode.NotFound : HttpStatusCode.Forbidden;
        var failures = new List<string>();

        foreach (var (method, route, endpoint) in ProtectedEndpoints())
        {
            var expected = AllowedRoles(method, route).Contains(role);
            var policy = await AuthorizationPolicy.CombineAsync(
                policies,
                endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(),
                endpoint.Metadata.GetOrderedMetadata<AuthorizationPolicy>())
                ?? await policies.GetFallbackPolicyAsync();
            var actual = policy is null || (await authorization.AuthorizeAsync(principal, null, policy)).Succeeded;

            if (actual != expected)
                failures.Add($"{role} {method} {route}: toegang is {actual}, verwacht {expected}");

            // Geen recht: roep het endpoint ook echt aan (AC 2)
            if (expected) continue;
            using var response = await client.SendAsync(Request(method, route));
            if (response.StatusCode != denied)
                failures.Add($"{role} {method} {route}: kreeg {(int)response.StatusCode}, verwacht {(int)denied}");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public async Task EveryEndpointRefusesRequestsWithoutToken()
    {
        using var client = CreateClient(null);
        var tested = 0;

        foreach (var (method, route, _) in ProtectedEndpoints())
        {
            using var response = await client.SendAsync(Request(method, route));
            Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{method} {route}: {(int)response.StatusCode}");
            tested++;
        }

        Assert.True(tested >= 25, $"Slechts {tested} endpoints gevonden, de test klopt niet.");
    }

    private IEnumerable<(string Method, string Route, RouteEndpoint Endpoint)> ProtectedEndpoints() =>
        from endpoint in factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        let route = "/" + endpoint.RoutePattern.RawText!.Trim('/')
        where route.StartsWith("/api/")
            && route != "/api/alerts/ingest" // werkt alleen met een API-key van een bron
            && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
        from method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []
        select (method, route, endpoint);

    private static HttpRequestMessage Request(string method, string route)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), Regex.Replace(route, "{[^}]+}", "1"));
        if (method is "POST" or "PUT" or "PATCH") request.Content = JsonContent.Create(new { });
        return request;
    }

    private HttpClient CreateClient(Role? role)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        if (role is { } value)
        {
            var token = factory.Services.GetRequiredService<JwtTokenGenerator>().GenerateToken(UserWith(value));
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }
        return client;
    }

    private static User UserWith(Role role) => new()
    {
        Id = (int)role + 1,
        TenantId = 1,
        Name = role.ToString(),
        Email = $"{role}@example.test".ToUpperInvariant(),
        PasswordHash = "unused",
        Role = role
    };
}
