using System.Security.Cryptography;
using System.Text.Json;
using backend.Data;
using backend.Models;
using Microsoft.EntityFrameworkCore;
using static backend.Models.Alert.AlertSeverity;

namespace backend.Services.Ingest;

/// <summary>
/// US-05/US-06 (alleen Development): bootst de SIEM/EDR van de klanten na.
/// Maakt om de paar seconden een alert aan via dezelfde IngestService als POST /api/alerts/ingest.
/// De alert wordt dus echt opgeslagen en gaat via SignalR (AlertReceived) naar het dashboard.
/// Aan/uit, tempo en maximum: "AlertSimulator" in appsettings.Development.json.
/// Aanzetten voor jezelf (niet voor het hele team):
///   (in de map backend) dotnet user-secrets set "AlertSimulator:Enabled" "true"
/// </summary>
public sealed class AlertSimulator(
    IServiceScopeFactory scopeFactory,
    IConfiguration config,
    ILogger<AlertSimulator> logger) : BackgroundService
{
    // Type alert, OCSF-klasse en welke ernst erbij past (vaker genoemd = vaker gekozen)
    private sealed record Template(string Type, int ClassUid, string ClassName, string Product, Alert.AlertSeverity[] Severities,
        Func<IngestObservableRequest[]> Observables);

    private static readonly Template[] Templates =
    [
        new("Verdachte login vanuit het buitenland", 3002, "Authentication",     "Entra ID Protection",     [Medium, High, High, Critical],
            () => [UserName(), Ip("src_endpoint.ip")]),
        new("Mogelijke brute-force op VPN-gateway",  3002, "Authentication",     "FortiGate",               [Low, Medium, Medium, High],
            () => [Ip("src_endpoint.ip"), UserName()]),
        new("Malware gedetecteerd op werkplek",      2004, "Detection Finding",  "Defender for Endpoint",   [Medium, High, High, Critical],
            () => [Hostname(), FileName("factuur.pdf.exe"), Sha256()]),
        new("Ransomware-gedrag gedetecteerd",        2004, "Detection Finding",  "Defender for Endpoint",   [High, Critical, Critical],
            () => [Hostname(), Sha256(), UserName()]),
        new("Phishingmail met verdachte link",       2004, "Detection Finding",  "Defender for Office 365", [Low, Medium, Medium, High],
            () => [Email(), Url()]),
        new("Verbinding met bekend C2-domein",       4001, "Network Activity",   "Elastic Security",        [High, High, Critical],
            () => [Hostname(), Domain(), Ip("dst_endpoint.ip")]),
        new("PowerShell met versleuteld commando",   1007, "Process Activity",   "Sysmon",                  [Medium, High],
            () => [Hostname(), Process("powershell.exe"), UserName()]),
        new("Grote upload naar extern adres",        4001, "Network Activity",   "FortiGate",               [Low, Medium, High],
            () => [Hostname(), Ip("dst_endpoint.ip")]),
        new("Nieuw account in Domain Admins",        3001, "Account Change",     "Active Directory",        [High, Critical],
            () => [UserName(), Hostname()]),
        new("Poortscan vanaf intern adres",          4001, "Network Activity",   "Elastic Security",        [Low, Low, Medium],
            () => [new("IP Address", $"10.0.{Random.Shared.Next(1, 20)}.{Random.Shared.Next(2, 250)}", "src_endpoint.ip")]),
    ];

    // US-12: verzonnen indicatoren. IP-adressen en domeinen zijn gereserveerd voor voorbeelden en bestaan niet echt.
    private static T Pick<T>(params T[] options) => options[Random.Shared.Next(options.Length)];

    private static IngestObservableRequest Ip(string role) =>
        new("IP Address", $"{Pick("203.0.113", "198.51.100")}.{Random.Shared.Next(1, 255)}", role);

    private static IngestObservableRequest Domain() =>
        new("Domain", Pick("update-check.example", "cdn-sync.example", "login-portaal.example"), "dst_endpoint.domain");

    private static IngestObservableRequest Url() =>
        new("URL String", $"https://{Pick("pakket-volgen.example", "factuur-inzien.example")}/login", "url.url_string");

    private static IngestObservableRequest Hostname() =>
        new("Hostname", $"WS-{Random.Shared.Next(100, 999)}", "device.hostname");

    private static IngestObservableRequest UserName() =>
        new("User Name", Pick("j.jansen", "p.devries", "m.bakker", "svc-backup"), "user.name");

    private static IngestObservableRequest Email() =>
        new("Email Address", Pick("administratie@factuur-inzien.example", "info@pakket-volgen.example"), "email.from");

    private static IngestObservableRequest FileName(string name) => new("File Name", name, "file.name");

    private static IngestObservableRequest Process(string name) => new("Process Name", name, "process.name");

    private static IngestObservableRequest Sha256() =>
        new("Hash", Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(), "file.hashes.sha256");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = Math.Max(2, config.GetValue("AlertSimulator:IntervalSeconds", 15));
        logger.LogInformation("AlertSimulator staat aan: elke {Seconds} sec een alert", seconds);

        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(seconds));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await CreateAlertAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Bijv. database even niet bereikbaar: loggen en bij de volgende tik opnieuw
                logger.LogWarning(ex, "AlertSimulator: alert aanmaken mislukt");
            }
        }
    }

    private async Task CreateAlertAsync(CancellationToken ct)
    {
        // Eigen scope per alert: DbContext en IngestService zijn scoped
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SocDbContext>();
        var ingest = scope.ServiceProvider.GetRequiredService<IIngestService>();

        // Niet eindeloos doorgroeien: pauzeren zolang er al genoeg open alerts zijn
        var maxOpen = config.GetValue("AlertSimulator:MaxOpenAlerts", 200);
        if (await db.Alerts.CountAsync(a => a.Status == Alert.AlertStatus.Open, ct) >= maxOpen)
            return;

        // De actieve API-keys zijn de "bronnen": klant en bronnaam komen daaruit, net als bij de echte API
        var sources = await db.IngestApiKeys
            .AsNoTracking()
            .Where(k => k.IsActive)
            .Select(k => new { k.TenantId, k.Name })
            .ToListAsync(ct);

        if (sources.Count == 0)
            return;

        var source = sources[Random.Shared.Next(sources.Count)];
        var template = Templates[Random.Shared.Next(Templates.Length)];
        var severity = template.Severities[Random.Shared.Next(template.Severities.Length)];
        var externalId = $"SIM-{Guid.NewGuid()}";
        var detectedAt = DateTime.UtcNow.AddSeconds(-Random.Shared.Next(5, 90));
        var observables = template.Observables();

        // Originele payload zoals een bron die stuurt (OCSF-structuur), wordt bewaard in Alert.RawPayload
        var raw = JsonSerializer.SerializeToElement(new
        {
            class_uid = template.ClassUid,
            class_name = template.ClassName,
            severity_id = (int)severity + 2,          // OCSF: 2 = Low ... 5 = Critical
            severity = severity.ToString(),
            time = new DateTimeOffset(detectedAt).ToUnixTimeMilliseconds(),
            metadata = new { uid = externalId, product = new { name = template.Product } },
            finding_info = new { title = template.Type, uid = externalId },
            observables = observables.Select(o => new { name = o.Role, type = o.Type, value = o.Value })
        });

        var request = new IngestAlertRequest(externalId, template.Type, severity, detectedAt, raw,
            Observables: [.. observables], ClassUid: template.ClassUid, ClassName: template.ClassName);
        var result = await ingest.IngestAsync(source.TenantId, source.Name, request, ct);

        logger.LogInformation("AlertSimulator: alert {AlertId} ({Severity}) voor tenant {TenantId}: {Type}",
            result.Alert.Id, severity, source.TenantId, template.Type);
    }
}