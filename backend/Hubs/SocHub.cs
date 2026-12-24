using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace backend.Hubs;

[Authorize]
public sealed class SocHub : Hub
{
    public const string EmployeesGroup = "employees";

    public static string TenantGroup(int tenantId)
        => $"tenant-{tenantId}";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;

        if (user is not null && !user.IsInRole("Client"))
        {
            await Groups.AddToGroupAsync(
                Context.ConnectionId,
                EmployeesGroup);
        }
        else if (user is not null)
        {
            // De tenant komt uitsluitend uit de geauthenticeerde JWT.
            // De client kan zelf geen tenantgroep kiezen.
            var tenantValue = user.FindFirst("tenant_id")?.Value;

            if (int.TryParse(tenantValue, out var tenantId) && tenantId > 0)
            {
                await Groups.AddToGroupAsync(
                    Context.ConnectionId,
                    TenantGroup(tenantId));
            }
        }

        await base.OnConnectedAsync();
    }
}