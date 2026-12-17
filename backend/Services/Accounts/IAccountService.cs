using backend.Dtos.Accounts;

namespace backend.Services.Accounts;

public interface IAccountService
{
    Task<IReadOnlyList<AccountResponse>> GetAccountsAsync(CancellationToken cancellationToken);
    Task<AccountResponse?> GetAccountAsync(int id, CancellationToken cancellationToken);
    Task<IReadOnlyList<TenantResponse>> GetTenantsAsync(CancellationToken cancellationToken);
    Task<CreateAccountResult> CreateAsync(CreateAccountRequest request, CancellationToken cancellationToken);
    Task<DeactivateAccountResult> DeactivateAsync(int id, int managerId, CancellationToken cancellationToken);
    Task<bool> ReactivateAsync(int id, CancellationToken cancellationToken);
    Task<InvitationSetupResponse?> SetupInvitationAsync(SetupInvitationRequest request, CancellationToken cancellationToken);
}

public enum CreateAccountStatus
{
    Created,
    EmailConflict,
    TenantNotFound,
    InvalidInput
}

public sealed record CreateAccountResult(CreateAccountStatus Status, CreatedAccountResponse? Account = null);

public enum DeactivateAccountStatus
{
    Deactivated,
    NotFound,
    CannotDeactivateSelf
}

public sealed record DeactivateAccountResult(DeactivateAccountStatus Status, int ReleasedCases = 0);
