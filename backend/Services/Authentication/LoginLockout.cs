namespace backend.Services.Authentication;

/// <summary>
/// US-02 AC 3: blokkeert een account 15 minuten na 5 mislukte pogingen.
/// De stand staat in het geheugen: na een herstart van de API begint het tellen opnieuw.
/// Ook onbekende e-mailadressen tellen mee, zodat niet te zien is welke accounts bestaan.
/// </summary>
public sealed class LoginLockout(TimeProvider time)
{
    public const int MaxFailures = 5;
    public static readonly TimeSpan Duration = TimeSpan.FromMinutes(15);

    private readonly Lock gate = new();
    private readonly Dictionary<string, (int Failures, DateTimeOffset LastFailure)> attempts = [];

    public bool IsLocked(string email)
    {
        lock (gate)
        {
            RemoveExpired();
            return attempts.TryGetValue(email, out var attempt) && attempt.Failures >= MaxFailures;
        }
    }

    /// <summary>Telt een mislukte poging en geeft terug of het account nu geblokkeerd is.</summary>
    public bool RegisterFailure(string email)
    {
        lock (gate)
        {
            RemoveExpired();
            var failures = attempts.GetValueOrDefault(email).Failures;

            // Een poging tijdens de blokkade maakt de blokkade niet langer
            if (failures >= MaxFailures) return true;

            attempts[email] = (failures + 1, time.GetUtcNow());
            return failures + 1 >= MaxFailures;
        }
    }

    public void Reset(string email)
    {
        lock (gate) attempts.Remove(email);
    }

    private void RemoveExpired()
    {
        var limit = time.GetUtcNow() - Duration;
        foreach (var (email, attempt) in attempts)
            if (attempt.LastFailure <= limit)
                attempts.Remove(email);
    }
}
