using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Qué organización recibe «Chats esperando» y qué chats cuentan. El estado de la organización se mira acá y no en
/// <see cref="WhatsAppModulePolicy"/>, que también deciden la entrada, la salida y las difusiones.
/// </summary>
internal sealed class WhatsAppWaitingNoticePolicy(WhatsAppModulePolicy module, ITenantReader tenants, ITenantContext tenant)
{
    /// <summary>Con el módulo prendido y la organización activa. Al reactivar una suspendida, el barrido retoma lo que quedó esperando.</summary>
    internal async Task<bool> CanNotifyOrganizationAsync(CancellationToken ct) =>
        await module.IsCurrentEnabledAsync(ct)
        && await tenants.FindByIdAsync(tenant.RequiredTenantId, ct) is { Status: TenantStatus.Active };

    /// <summary>
    /// Si el asistente contesta los chats que están en su modo. Con su módulo apagado no contesta nadie y esperan a una persona. Las
    /// consultas de Plataforma no tienen asistente.
    /// </summary>
    internal async Task<bool> AssistantAttendsAsync(bool platform, CancellationToken ct) =>
        !platform && await module.IsAssistantCurrentEnabledAsync(ct);
}
