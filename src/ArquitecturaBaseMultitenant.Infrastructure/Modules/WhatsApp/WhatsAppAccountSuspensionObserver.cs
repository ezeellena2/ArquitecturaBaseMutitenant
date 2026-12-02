using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Después del commit de una suspensión de Plataforma (KAN-82), suelta los chats tomados por esa cuenta en cada organización
/// donde es miembro activo: entra a cada una con <see cref="TenantJobRunner"/>, en un scope y una transacción propios, ya
/// autorizada la acción y guardado su SecurityEvent. Una organización que falla queda en el log y no frena a las demás.
/// </summary>
internal sealed class WhatsAppAccountSuspensionObserver(IUserTenantAccessReader accesses, TenantJobRunner tenants)
    : IAccountSuspensionObserver
{
    public async Task AccountSuspendedAsync(Guid userId, CancellationToken ct)
    {
        Guid[] organizations = [.. (await accesses.ListForUserAsync(userId, ct))
            .Where(access => access is { Kind: TenantKind.Business, MemberStatus: MemberStatus.Active }
                && access.TenantStatus != TenantStatus.Closed)
            .Select(access => access.TenantId).Distinct()];
        if (organizations.Length == 0) return;
        await tenants.RunAsync(organizations, (provider, token) =>
            provider.GetRequiredService<IWhatsAppAccountSuspensionService>().ReleaseTakenChatsAsync(userId, token), ct);
    }
}
