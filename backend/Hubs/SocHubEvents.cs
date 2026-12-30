namespace backend.Hubs;

/// <summary>
/// Alle SignalR-eventnamen op één plek.
/// </summary>
public static class SocHubEvents
{
    public const string AlertReceived = "AlertReceived";  // US-05
    public const string AlertClosed = "AlertClosed";      // US-07
    public const string AlertPromoted = "AlertPromoted";  // US-08
    public const string AlertLinked = "AlertLinked";      // US-09
    public const string CaseCreated = "CaseCreated";      // US-08
    public const string CaseClosed = "CaseClosed";        // US-09
    public const string CaseUpdated = "CaseUpdated";      // US-17/25
    public const string SlaStopped = "SlaStopped";        // US-14
    public const string MessageReceived = "MessageReceived"; // US-27
}