using backend.Models;

namespace backend.Dtos.Accounts;

/// <summary>Account details shown to managers.</summary>
public sealed record AccountResponse(
    int Id,
    string Name,
    string Email,
    User.UserRole Role,
    int TenantId,
    string? TenantName,
    bool Active,
    bool TwoFactorEnabled);

/// <summary>Tenant details available when creating a client account.</summary>
public sealed record TenantResponse(int Id, string Name);

/// <summary>New account details and its one-time onboarding token.</summary>
public sealed record CreatedAccountResponse(
    int Id,
    string Name,
    string Email,
    User.UserRole Role,
    int TenantId,
    string? TenantName,
    bool Active,
    bool TwoFactorEnabled,
    string SetupToken);

/// <summary>Number of open cases released when an account was deactivated.</summary>
public sealed record DeactivatedAccountResponse(int ReleasedCases);

/// <summary>Credentials and authenticator setup data for an invited account.</summary>
public sealed record InvitationSetupResponse(string Email, string Secret, string ProvisioningUri);
