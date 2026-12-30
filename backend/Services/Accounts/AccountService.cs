using System.Security.Cryptography;
using System.Text;
using backend.Data;
using backend.Dtos.Accounts;
using backend.Features.Authentication;
using backend.Hubs;
using backend.Models;
using backend.Services.Authentication;
using backend.Services.Timeline;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace backend.Services.Accounts;

public sealed class AccountService(
    SocDbContext db,
    ITimelineService timeline,
    IHubContext<SocHub> hub,
    TotpAuthenticator totp) : IAccountService
{
    private static readonly TimeSpan InvitationLifetime = TimeSpan.FromDays(7);
    private const string TotpIssuer = "SOC Case Management";

    public async Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken)
    {
        return await db.Users
            .AsNoTracking()
            .OrderBy(user => user.Name)
            .Select(user => new AccountResponse(
                user.Id,
                user.Name,
                user.Email,
                user.Role,
                user.TenantId,
                db.Tenants.Where(tenant => tenant.Id == user.TenantId)
                    .Select(tenant => tenant.Name)
                    .FirstOrDefault(),
                user.IsActive,
                user.TwoFactorEnabled))
            .ToListAsync(cancellationToken);
    }

    public async Task<AccountResponse?> GetAccountAsync(int id, CancellationToken cancellationToken)
    {
        return await db.Users
            .AsNoTracking()
            .Where(user => user.Id == id)
            .Select(user => new AccountResponse(
                user.Id,
                user.Name,
                user.Email,
                user.Role,
                user.TenantId,
                db.Tenants.Where(tenant => tenant.Id == user.TenantId)
                    .Select(tenant => tenant.Name)
                    .FirstOrDefault(),
                user.IsActive,
                user.TwoFactorEnabled))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TenantResponse>> GetTenantsAsync(CancellationToken cancellationToken)
    {
        return await db.Tenants
            .AsNoTracking()
            .OrderBy(tenant => tenant.Name)
            .Select(tenant => new TenantResponse(tenant.Id, tenant.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<CreateAccountResult> CreateAsync(
        CreateAccountRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var email = AuthenticationEndpointHelpers.NormalizeEmail(request.Email);
        if (string.IsNullOrWhiteSpace(name)
            || request.Role is not User.UserRole role
            || !Enum.IsDefined(role))
            return new CreateAccountResult(CreateAccountStatus.InvalidInput);

        if (await db.Users.AnyAsync(user => user.Email == email, cancellationToken))
            return new CreateAccountResult(CreateAccountStatus.EmailConflict);

        int? tenantId = role == User.UserRole.Client ? request.TenantId : null;
        if (role == User.UserRole.Client
            && (tenantId is null || !await db.Tenants.AnyAsync(tenant => tenant.Id == tenantId, cancellationToken)))
        {
            return new CreateAccountResult(CreateAccountStatus.TenantNotFound);
        }

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var user = new User
        {
            Name = name,
            Email = email,
            Role = role,
            TenantId = tenantId ?? 0,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(
                Convert.ToBase64String(RandomNumberGenerator.GetBytes(48))),
            InvitationTokenHash = HashToken(token),
            InvitationExpiresAt = DateTimeOffset.UtcNow.Add(InvitationLifetime)
        };

        db.Users.Add(user);
        await db.SaveChangesAsync(cancellationToken);

        var tenantName = tenantId is null
            ? null
            : await db.Tenants.Where(tenant => tenant.Id == tenantId)
                .Select(tenant => tenant.Name)
                .FirstAsync(cancellationToken);

        return new CreateAccountResult(
            CreateAccountStatus.Created,
            new CreatedAccountResponse(
                user.Id,
                user.Name,
                user.Email,
                user.Role,
                user.TenantId,
                tenantName,
                user.IsActive,
                user.TwoFactorEnabled,
                token));
    }

    public async Task<DeactivateAccountResult> DeactivateAsync(
        int id,
        int managerId,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (user is null)
            return new DeactivateAccountResult(DeactivateAccountStatus.NotFound);
        if (id == managerId)
            return new DeactivateAccountResult(DeactivateAccountStatus.CannotDeactivateSelf);

        if (!user.IsActive)
            return new DeactivateAccountResult(DeactivateAccountStatus.Deactivated);

        user.IsActive = false;
        var cases = await db.Cases
            .Where(targetCase => targetCase.AssignedToUserId == id
                && targetCase.Status != Case.CaseStatus.Gesloten)
            .ToListAsync(cancellationToken);

        foreach (var targetCase in cases)
        {
            targetCase.AssignedToUserId = null;
            timeline.Add(
                targetCase,
                TimelineEntry.EntryType.AssigneeChange,
                $"{user.Name} is gedeactiveerd. Case staat weer bij onverdeeld.");
        }

        await db.SaveChangesAsync(cancellationToken);

        if (cases.Count > 0)
        {
            foreach (var targetCase in cases)
            {
                await hub.Clients.Group(SocHub.EmployeesGroup).SendAsync(
                    "CaseAssigned",
                    new
                    {
                        caseId = targetCase.Id,
                        assignedToUserId = (int?)null,
                        assignedToName = (string?)null
                    },
                    cancellationToken);
            }
        }

        return new DeactivateAccountResult(DeactivateAccountStatus.Deactivated, cases.Count);
    }

    public async Task<bool> ReactivateAsync(int id, CancellationToken cancellationToken)
    {
        var user = await db.Users.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (user is null)
            return false;

        user.IsActive = true;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<InvitationSetupResponse?> SetupInvitationAsync(
        SetupInvitationRequest request,
        CancellationToken cancellationToken)
    {
        if (Encoding.UTF8.GetByteCount(request.Password) > 72)
            return null;

        var tokenHash = HashToken(request.Token);
        var user = await db.Users
            .AsNoTracking()
            .SingleOrDefaultAsync(candidate => candidate.InvitationTokenHash == tokenHash
                && candidate.IsActive
                && candidate.InvitationExpiresAt > DateTimeOffset.UtcNow
                && !candidate.TwoFactorEnabled,
                cancellationToken);
        if (user is null)
            return null;

        var secret = totp.CreateSecret();
        var label = Uri.EscapeDataString($"{TotpIssuer}:{user.Email}");
        var issuer = Uri.EscapeDataString(TotpIssuer);
        var provisioningUri = $"otpauth://totp/{label}?secret={secret}&issuer={issuer}&algorithm=SHA1&digits=6&period=30";
        var passwordHash = BCrypt.Net.BCrypt.HashPassword(request.Password);
        var updated = await db.Users
            .Where(candidate => candidate.Id == user.Id
                && candidate.InvitationTokenHash == tokenHash
                && candidate.IsActive
                && candidate.InvitationExpiresAt > DateTimeOffset.UtcNow
                && !candidate.TwoFactorEnabled)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(candidate => candidate.PasswordHash, passwordHash)
                .SetProperty(candidate => candidate.TwoFactorSecretProtected, totp.Protect(secret))
                .SetProperty(candidate => candidate.InvitationTokenHash, (string?)null)
                .SetProperty(candidate => candidate.InvitationExpiresAt, (DateTimeOffset?)null),
                cancellationToken);

        return updated == 1
            ? new InvitationSetupResponse(user.Email, secret, provisioningUri)
            : null;
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
