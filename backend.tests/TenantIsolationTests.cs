using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using backend.Data;
using backend.Models;
using backend.Services.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace backend.Tests;

/// <summary>Start de echte API met een database in het geheugen. SQL Server is niet nodig.</summary>
public sealed class ApiFactory : WebApplicationFactory<JwtTokenGenerator>
{
    public ApiFactory()
    {
        // Program.cs leest dit al bij het opstarten, daarom via de omgeving
        Environment.SetEnvironmentVariable("JwtSettings__SigningKey", new string('t', 32));
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var databaseName = Guid.NewGuid().ToString();

        builder.UseEnvironment("Testing");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<SocDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<SocDbContext>>();
            services.AddDbContext<SocDbContext>(options => options
                .UseInMemoryDatabase(databaseName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        });
    }
}

/// <summary>
/// US-01 AC 4: een klant van tenant A probeert op ieder endpoint gegevens van tenant B op te vragen.
/// De endpoints komen uit de API zelf, dus een nieuw endpoint wordt vanzelf meegetest.
/// </summary>
public sealed class TenantIsolationTests : IClassFixture<ApiFactory>
{
    private const int TenantA = 1;
    private const int TenantB = 2;
    private const int CaseA = 101;
    private const int CaseB = 202;
    private const int FileB = 902;
    private const string SecretB = "GEHEIM-KLANT-B";

    // Eigen lijsten zonder id in de route: die mogen, maar tonen alleen eigen gegevens (aparte test)
    private static readonly string[] OwnDataRoutes = ["/api/portal/cases", "/api/portal/tenant"];

    private readonly ApiFactory factory;

    public TenantIsolationTests(ApiFactory factory)
    {
        this.factory = factory;
        using var scope = factory.Services.CreateScope();
        Seed(scope.ServiceProvider.GetRequiredService<SocDbContext>());
    }

    [Fact]
    public async Task EveryEndpointHidesDataOfOtherTenant()
    {
        using var client = ClientFor(ClientUser(11, TenantA));
        var tested = 0;
        var failures = new List<string>();

        foreach (var (method, path) in ProtectedEndpoints())
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (method is "POST" or "PUT" or "PATCH")
                request.Content = JsonContent.Create(new { content = "test", tenantId = TenantB });

            using var response = await client.SendAsync(request);
            var body = await response.Content.ReadAsStringAsync();
            tested++;

            if (response.StatusCode != HttpStatusCode.NotFound || body.Length > 0)
                failures.Add($"{method} {path}: {(int)response.StatusCode} {body}");
        }

        Assert.True(tested >= 25, $"Slechts {tested} endpoints gevonden, de test klopt niet.");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    // Tegenproef: de gegevens bestaan echt, want klant B kan er wel bij
    [Theory]
    [InlineData("/api/portal/cases/202")]
    [InlineData("/api/portal/cases/202/timeline")]
    [InlineData("/api/cases/202/files/902")]
    public async Task OwnerCanOpenTheSameData(string path)
    {
        using var client = ClientFor(ClientUser(22, TenantB));

        using var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/api/portal/cases")]
    [InlineData("/api/portal/tenant")]
    public async Task OwnListsIgnoreRequestedTenant(string path)
    {
        using var client = ClientFor(ClientUser(11, TenantA));

        // AC 2: een meegestuurde klant-id wordt genegeerd
        var body = await client.GetStringAsync($"{path}?tenantId={TenantB}");

        Assert.Contains("Klant A", body);
        Assert.DoesNotContain(SecretB, body);
    }

    [Fact]
    public async Task MessageGetsTenantFromTokenNotFromBody()
    {
        using var client = ClientFor(ClientUser(11, TenantA));

        using var response = await client.PostAsJsonAsync(
            $"/api/cases/{CaseA}/messages", new { content = "Vraag van klant A", tenantId = TenantB });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SocDbContext>();
        Assert.Equal(TenantA, db.TimelineEntries.Single(e => e.Content == "Vraag van klant A").TenantId);
    }

    private IEnumerable<(string Method, string Path)> ProtectedEndpoints() =>
        from endpoint in factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        let route = "/" + endpoint.RoutePattern.RawText!.Trim('/')
        where route.StartsWith("/api/")
            && !OwnDataRoutes.Contains(route)
            && route != "/api/alerts/ingest" // werkt alleen met een API-key van een bron
            && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
        from method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []
        select (method, FillRoute(endpoint));

    // Vult de id's van klant B in op de plek van de routeparameters
    private static string FillRoute(RouteEndpoint endpoint) =>
        "/" + string.Join('/', endpoint.RoutePattern.PathSegments.Select(segment =>
            string.Concat(segment.Parts.Select(part => part switch
            {
                Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart { Name: "fileId" } => FileB.ToString(),
                Microsoft.AspNetCore.Routing.Patterns.RoutePatternParameterPart => CaseB.ToString(),
                Microsoft.AspNetCore.Routing.Patterns.RoutePatternLiteralPart literal => literal.Content,
                _ => string.Empty
            }))));

    private HttpClient ClientFor(User user)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
        var token = factory.Services.GetRequiredService<JwtTokenGenerator>().GenerateToken(user);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static User ClientUser(int id, int tenantId) => new()
    {
        Id = id,
        TenantId = tenantId,
        Name = $"Viewer {id}",
        Email = $"viewer{id}@example.test",
        PasswordHash = "unused",
        Role = User.UserRole.Client
    };

    private static void Seed(SocDbContext db)
    {
        if (db.Tenants.Any()) return;

        db.Tenants.Add(new Tenant { Id = TenantA, Name = "Klant A" });
        db.Tenants.Add(new Tenant { Id = TenantB, Name = SecretB });
        var userB = ClientUser(22, TenantB);
        db.Users.Add(ClientUser(11, TenantA));
        db.Users.Add(userB);

        db.Cases.Add(new Case { Id = CaseA, TenantId = TenantA, Title = "Case van Klant A", Description = "A" });
        var caseB = new Case
        {
            Id = CaseB,
            TenantId = TenantB,
            Title = SecretB,
            Description = SecretB,
            FinalReportFileId = FileB
        };
        db.Cases.Add(caseB);
        db.Alerts.Add(new Alert { Id = CaseB, TenantId = TenantB, Message = SecretB, CaseId = CaseB });
        db.CaseFiles.Add(new CaseFile
        {
            Id = FileB,
            Case = caseB,
            CaseId = CaseB,
            TenantId = TenantB,
            Name = "eindrapport.pdf",
            Size = 5,
            Data = "%PDF-"u8.ToArray(),
            UploadedByUser = userB,
            UploadedByUserId = userB.Id
        });
        db.SaveChanges();
    }
}
