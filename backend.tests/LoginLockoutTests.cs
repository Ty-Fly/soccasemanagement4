using System.Net;
using System.Net.Http.Json;
using backend.Services.Authentication;
using Microsoft.AspNetCore.Mvc.Testing;

namespace backend.Tests;

/// <summary>US-02 AC 3: na 5 mislukte pogingen is het account 15 minuten geblokkeerd.</summary>
public sealed class LoginLockoutTests
{
    private const string Email = "ANALIST@EXAMPLE.TEST";

    private readonly ManualTime time = new();
    private readonly LoginLockout lockout;

    public LoginLockoutTests() => lockout = new LoginLockout(time);

    [Fact]
    public void LocksAtFifthFailure()
    {
        Fail(4);
        Assert.False(lockout.IsLocked(Email));

        Assert.True(lockout.RegisterFailure(Email));
        Assert.True(lockout.IsLocked(Email));
        Assert.False(lockout.IsLocked("ANDER@EXAMPLE.TEST"));
    }

    [Fact]
    public void UnlocksAfterFifteenMinutes()
    {
        Fail(5);

        time.Now += TimeSpan.FromMinutes(14);
        lockout.RegisterFailure(Email); // verlengt de blokkade niet
        Assert.True(lockout.IsLocked(Email));

        time.Now += TimeSpan.FromMinutes(1);
        Assert.False(lockout.IsLocked(Email));
    }

    [Fact]
    public void SuccessfulLoginStartsCountingAgain()
    {
        Fail(4);
        lockout.Reset(Email);
        Fail(4);

        Assert.False(lockout.IsLocked(Email));
    }

    // De blokkade geldt ook voor het instellen van 2FA, anders kan daar verder worden geraden
    [Fact]
    public async Task ApiBlocksLoginAndRegistrationAfterFiveFailures()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost")
        });
        var body = new { email = "analist@example.test", password = "fout", code = "000000" };

        for (var attempt = 1; attempt <= 5; attempt++)
        {
            using var failed = await client.PostAsJsonAsync("/api/login", body);
            Assert.Equal(attempt < 5 ? HttpStatusCode.Unauthorized : HttpStatusCode.Locked, failed.StatusCode);
        }

        foreach (var path in new[] { "/api/login", "/api/register", "/api/register/verify" })
        {
            using var blocked = await client.PostAsJsonAsync(path, body);
            Assert.Equal(HttpStatusCode.Locked, blocked.StatusCode);
        }
    }

    private void Fail(int times)
    {
        for (var i = 0; i < times; i++) lockout.RegisterFailure(Email);
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
