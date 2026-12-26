using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Despierta en el outbox transaccional los envíos y entradas retenidos, difusiones listas, avisos de espera y Flows por retirar de una
/// organización cuando Plataforma le habilita el módulo <c>whatsapp</c> en <c>TenantFeatures</c> (KAN-427, KAN-472 y trabajo 13).
/// </summary>
internal sealed class WhatsAppModuleActivationObserver(
    IWhatsAppBroadcastReader broadcasts,
    IWhatsAppChannelReader channels,
    IWhatsAppInboundSettings inbound,
    IMessageQueue messageQueue,
    TimeProvider clock) : IModuleActivationObserver
{
    public Task OnModuleChangedAsync(Guid tenantId, string featureKey, bool enabled, DateTime? expiresAtUtc, CancellationToken cancellationToken) =>
        string.Equals(featureKey, "assistant", StringComparison.Ordinal)
            ? messageQueue.SendAsync(new CheckWhatsAppWaitingNotices(tenantId, Rearm: true), cancellationToken)
            : Task.CompletedTask;

    public async Task OnModuleActivatedAsync(Guid tenantId, string featureKey, CancellationToken cancellationToken)
    {
        if (!string.Equals(featureKey, WhatsAppFeature.Key, StringComparison.Ordinal))
        {
            return;
        }

        await messageQueue.SendAsync(new DrainOutbox(null), cancellationToken);
        await messageQueue.SendAsync(new CheckWhatsAppWaitingNotices(tenantId, Rearm: true), cancellationToken);
        await messageQueue.SendAsync(new CheckWhatsAppFlowDeprecation(tenantId), cancellationToken);

        var accounts = await channels.ListTemplateAccountsAsync(false, cancellationToken);
        if (accounts.Count > 0)
            await messageQueue.SendAsync(new SyncWhatsAppTemplates(tenantId, [.. accounts.Select(row => row.ChannelId)]), cancellationToken);

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        await messageQueue.SendAsync(new DrainWhatsAppInbound(null, tenantId, nowUtc + inbound.PostponeDelay), cancellationToken);
        if (await broadcasts.FindNextDueAsync(nowUtc, [], cancellationToken) is { } dueBroadcast)
        {
            await messageQueue.SendAsync(new TriggerWhatsAppBroadcast(tenantId, dueBroadcast.Id), cancellationToken);
        }
    }
}
