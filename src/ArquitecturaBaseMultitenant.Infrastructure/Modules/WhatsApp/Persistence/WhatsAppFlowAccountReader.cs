using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>El editor y el consumidor resuelven el mismo canal, incluso sin una sesión HTTP.</summary>
internal sealed class WhatsAppFlowAccountReader(ApplicationDbContext db, ITenantContext tenant,
    IPlatformTenantFeatureAvailability features, TimeProvider clock) : IWhatsAppAccountReader
{
    public async Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListTemplateAccountsAsync(bool platform, CancellationToken ct)
    {
        if (platform || tenant.TenantId is not { } organizationId ||
            !await features.IsBusinessModuleEnabledAsync(organizationId, WhatsAppFeature.Key, ct)) return [];

        // Filtrar antes de agrupar: un número restringido no debe ocultar otro apto de la misma cuenta.
        var accounts = await db.Set<WhatsAppChannel>().AsNoTracking()
            .Where(number => number.OrganizationId == organizationId)
            .Where(WhatsAppChannelReader.Shows(WhatsAppNumberStatus.Connected, clock.GetUtcNow().UtcDateTime))
            .OrderBy(number => number.ConnectedAtUtc).ThenBy(number => number.Id)
            .Select(number => new WhatsAppTemplateAccountRow(number.Id, number.WabaId, number.EncryptedToken))
            .ToArrayAsync(ct);
        return [.. accounts.DistinctBy(row => row.WabaId, StringComparer.Ordinal)];
    }
}
