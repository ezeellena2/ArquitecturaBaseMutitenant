using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Qué organización recibe «Chats esperando» y qué chats cuentan. El estado de la organización se mira acá y no en
/// <see cref="WhatsAppModulePolicy"/>, que también deciden la entrada, la salida y las difusiones.
/// </summary>
internal sealed class WhatsAppWaitingNoticePolicy(WhatsAppModulePolicy module, ITenantReader tenants, ITenantContext tenant,
    ITenantFeatureReader features, IFeatureCatalog catalog, TimeProvider clock)
{
    /// <summary>Con el módulo prendido y la organización activa. Al reactivar una suspendida, la señal de reactivación retoma lo que quedó esperando.</summary>
    internal async Task<bool> CanNotifyOrganizationAsync(CancellationToken ct) =>
        await module.IsStoredEnabledAsync(tenant.RequiredTenantId, ct)
        && await tenants.FindByIdAsync(tenant.RequiredTenantId, ct) is { Status: TenantStatus.Active };

    /// <summary>
    /// Si el asistente contesta los chats que están en su modo. Con su módulo apagado no contesta nadie y esperan a una persona. Las
    /// consultas de Plataforma no tienen asistente.
    /// </summary>
    internal async Task<bool> AssistantAttendsAsync(bool platform, CancellationToken ct) =>
        !platform && (await AssistantAsync(ct)).Attends;

    /// <summary>La última habilitación que vence. Si hay una sin fecha, la baja de esa fila traerá su propia señal.</summary>
    internal async Task<(bool Attends, DateTime? ExpiresUtc)> AssistantAsync(CancellationToken ct)
    {
        const string key = "assistant";
        if (catalog.All.SingleOrDefault(row => row.Key == key) is not { } definition) return (false, null);
        var rows = await features.ListAsync(tenant.RequiredTenantId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (!TenantFeatureRow.IsModuleEnabled(rows, key, definition.DefaultEnabled, nowUtc)) return (false, null);
        var active = rows.Where(row => row.Key == key && row.IsEnabledAt(nowUtc)).ToArray();
        return (true, active.Any(row => row.ExpiresAtUtc is null) ? null : active.Max(row => row.ExpiresAtUtc));
    }
}
