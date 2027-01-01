using System.Text;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using backend.Models;
using backend.Data;
using backend.Data.Seed;
using backend.Features.Dev;
using backend.Features.Accounts;
using backend.Services.Timeline;
using backend.Features.HandoverReports;
using backend.Hubs;
using Microsoft.AspNetCore.Authorization;
using backend.Features.Alerts;
using backend.Services.MultiTenancy;
using backend.Features.Cases;
using backend.Features.Stats;
using backend.Services.Ingest;
using backend.Services.Json;
using backend.Features.Authentication;
using backend.Services.Authentication;
using backend.Services.Accounts;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// OpenAPI & Swagger
builder.Services.AddOpenApi();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    // "Authorize"-knop in Swagger om een token te plakken
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Plak hier het token. In Development: haal er een op via POST /api/dev/token."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", document)] = []
    });

    // US-05: tweede "Authorize"-veld voor de API-key van externe bronnen
    options.AddSecurityDefinition("ApiKey", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.ApiKey,
        In = ParameterLocation.Header,
        Name = IngestApiKeyHandler.HeaderName,
        Description = "Voor /api/ingest. In Development: dev-ingest-klant-a of dev-ingest-klant-b."
    });
    options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("ApiKey", document)] = []
    });
});

// US-02 (Kuray): validatie van de login-DTO's en nette foutmeldingen
builder.Services.AddValidation();
builder.Services.AddProblemDetails();

// Enums als tekst in JSON ("Containment" i.p.v. 1)
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    // Tijden altijd als UTC versturen, zodat de SLA-timer in de browser klopt (US-14)
    options.SerializerOptions.Converters.Add(new UtcDateTimeConverter());
});

// SignalR voor realtime updates (< 5 sec, NFR-03)
builder.Services.AddSignalR();

// Multitenancy services
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentTenant, CurrentTenant>();
builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, ClientNotFoundResultHandler>(); // US-01: 404 voor klanten

// Gedeelde tijdlijn voor cases
builder.Services.AddScoped<ITimelineService, TimelineService>();
builder.Services.AddScoped<IAccountService, AccountService>();

// US-05: ingest van alerts uit externe bronnen
builder.Services.AddScoped<IIngestService, IngestService>();

// US-05/06: alertsimulator, alleen in Development en alleen als "AlertSimulator:Enabled" true is
// (standaard uit; aanzetten per ontwikkelaar met user-secrets, zie appsettings.Development.json)
if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("AlertSimulator:Enabled"))
    builder.Services.AddHostedService<AlertSimulator>();

// US-06: CORS voor de frontend. SignalR vanuit de browser vereist een vaste origin + AllowCredentials
// (een wildcard * is niet toegestaan). Origin instelbaar via "Frontend:Origin" in appsettings.
var frontendOrigin = builder.Configuration["Frontend:Origin"] ?? "http://localhost:5173";
builder.Services.AddCors(options => options.AddPolicy("Frontend", policy => policy
    .WithOrigins(frontendOrigin)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

// Database verbinding
var connectionString = builder.Configuration.GetConnectionString("Default") ??
    throw new InvalidOperationException("Connectionstring SQL is niet aanwezig. Check appsettings.json.");

builder.Services.AddDbContext<SocDbContext>(options =>
    options.UseSqlServer(connectionString));

// Authenticatie: controleert JWT-tokens, zodat RequireAuthorization werkt.
// De echte login (wachtwoord + 2FA, tokens uitgeven) is US-02.
var jwtSigningKey = builder.Configuration["JwtSettings:SigningKey"] ?? "";

// US-02 (Kuray): login met wachtwoord + TOTP. Zelfde issuer, audience en sleutel als de
// tokenvalidatie hieronder, zodat tokens van /api/login en /api/dev/token allebei geldig zijn.
builder.Services.AddSingleton(new JwtSettings
{
    Issuer = builder.Configuration["JwtSettings:Issuer"] ?? "",
    Audience = builder.Configuration["JwtSettings:Audience"] ?? "",
    SigningKey = jwtSigningKey.PadRight(32)
});
builder.Services.AddSingleton<JwtTokenGenerator>();
builder.Services.AddScoped<TotpAuthenticator>();
builder.Services.AddSingleton(new LoginLockout(TimeProvider.System)); // US-02: blokkade na 5 mislukte pogingen
builder.Services.AddDataProtection();

// US-02: maximaal 10 login-/registratiepogingen per minuut per IP-adres
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("authentication", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
});
if (jwtSigningKey.Length < 32 && !EF.IsDesignTime)
    throw new InvalidOperationException("JwtSettings:SigningKey ontbreekt of is korter dan 32 tekens. Check appsettings.Development.json.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        // Claimnamen houden zoals ze in het token staan ("sub", "role", "tenant_id")
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = builder.Configuration["JwtSettings:Issuer"],
            ValidAudience = builder.Configuration["JwtSettings:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKey.PadRight(32))),
            NameClaimType = "name",
            RoleClaimType = "role"
        };

        // SignalR stuurt het token via de querystring mee (?access_token=...)
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                if (!int.TryParse(context.Principal?.FindFirst("sub")?.Value, out var userId))
                {
                    context.Fail("Token does not identify a user.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<SocDbContext>();
                var isActive = await db.Users
                    .AsNoTracking()
                    .AnyAsync(user => user.Id == userId && user.IsActive, context.HttpContext.RequestAborted);

                if (!isActive)
                    context.Fail("Account is inactive.");
            },
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(accessToken) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                    context.Token = accessToken;

                return Task.CompletedTask;
            }
        };
    })
    // US-05: tweede scheme voor externe bronnen (header X-Api-Key). JWT blijft de standaard.
    .AddScheme<AuthenticationSchemeOptions, IngestApiKeyHandler>(IngestApiKeyHandler.SchemeName, _ => { });

// RBAC Policies (US-03)
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();

    options.AddPolicy("EmployeeOnly", policy =>
        policy.RequireRole(
            nameof(User.UserRole.Analyst),
            nameof(User.UserRole.SecurityEngineer),
            nameof(User.UserRole.Manager),
            nameof(User.UserRole.AccountManager)));

    options.AddPolicy("RequireManager", policy =>
        policy.RequireRole(nameof(User.UserRole.Manager)));

    options.AddPolicy("ClientOnly", policy =>
        policy.RequireRole(nameof(User.UserRole.Client)));

    // US-05: alleen API-keys, en alleen op ingest-endpoints.
    // Een JWT werkt hier niet, en een API-key werkt nergens anders.
    options.AddPolicy("IngestOnly", policy => policy
        .AddAuthenticationSchemes(IngestApiKeyHandler.SchemeName)
        .RequireRole(IngestApiKeyHandler.Role));
});

var app = builder.Build();

// Alleen voor dev omgeving
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.UseSwagger();
    app.UseSwaggerUI();
    app.MapDevTokenEndpoint();
    app.MapMeEndpoint();

    // US-06: dev-testpagina voor SignalR op /dev/signalr-test.html
    app.UseStaticFiles();

    // Database bijwerken en (als die leeg is) testdata toevoegen
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<SocDbContext>();
    try
    {
        await db.Database.MigrateAsync();
        await DevDataSeeder.SeedAsync(db);
        await DevDataSeeder.SeedIngestKeysAsync(db);   // US-05
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Database bijwerken/seeden mislukt. Draait SQL Server en klopt de connectionstring?");
    }
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseCors("Frontend");   // US-06: vóór authenticatie
app.UseRateLimiter();      // US-02: na routing, zodat de policy per endpoint werkt
app.UseAuthentication();
app.UseAuthorization();

// Hubs
app.MapHub<SocHub>("/hubs/soc");

// Feature endpoints

app.MapCloseAlertEndpoint();
app.MapPromoteAlertEndpoint();
app.MapLinkAlertEndpoints();
app.MapCreateHandoverReport();
app.MapCreateHandoverItem();          // US-22
app.MapGetActiveHandoverReport();     // US-22/23
app.MapAssignCaseEndpoints();         // US-11
app.MapCreateNationalIncidentEndpoint(); // US-10
app.MapGetCasesEndpoint();             // US-12/14
app.MapGetCaseDetailEndpoints();
app.MapCasePlaybookEndpoints();
app.MapCaseFileEndpoints();
app.MapPortalCaseEndpoints();          // US-25/26: klantportaal case-detail en tijdlijn
app.MapGetCaseObservablesEndpoint();   // US-12
app.MapSendCaseMessageEndpoint();      // US-14/26/27
app.MapRegisterUserEndpoint();        // US-02
app.MapVerifyRegistrationEndpoint();  // US-02
app.MapLoginUserEndpoint();           // US-02
app.MapAccountEndpoints();            // US-03
app.MapIngestAlertEndpoint();         // US-05
app.MapGetAlertsEndpoint();           // US-06
app.MapUpdateCaseStatusEndpoint();    // US-17
app.MapUpdateCaseDetailsEndpoint();   // US-17
app.MapStatsEndpoints();              // US-30/31

app.Run();