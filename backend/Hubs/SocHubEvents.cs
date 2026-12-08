
namespace backend.Hubs;

public static class SocHubEvents
{
    public const string AlertReceived = "AlertReceived";
    public const string AlertClosed = "AlertClosed";
    public const string AlertPromoted = "AlertPromoted";
    public const string AlertLinked = "AlertLinked";
    public const string CaseCreated = "CaseCreated";
    public const string CaseClosed = "CaseClosed";

    // US: SLA-timer stopt na de eerste openbare SOC-reactie.
    public const string SlaStopped = "SlaStopped";
}
