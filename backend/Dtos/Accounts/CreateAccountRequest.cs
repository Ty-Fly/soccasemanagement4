using System.ComponentModel.DataAnnotations;
using backend.Models;

namespace backend.Dtos.Accounts;

/// <summary>Details for a manager-created account.</summary>
public sealed record CreateAccountRequest
{
    /// <summary>The new user's display name.</summary>
    [Required, StringLength(200, MinimumLength = 1)]
    public required string Name { get; init; }

    /// <summary>The new user's email address.</summary>
    [Required, EmailAddress, StringLength(254)]
    public required string Email { get; init; }

    /// <summary>The role assigned to the new account.</summary>
    [Required]
    public User.UserRole? Role { get; init; }

    /// <summary>Required only for a client account.</summary>
    public int? TenantId { get; init; }
}

/// <summary>Credentials and one-time token used to activate an invited account.</summary>
public sealed record SetupInvitationRequest
{
    /// <summary>The one-time token from the manager's setup link.</summary>
    [Required]
    public required string Token { get; init; }

    /// <summary>The password to use for this account.</summary>
    [Required, StringLength(128, MinimumLength = 1)]
    public required string Password { get; init; }
}
