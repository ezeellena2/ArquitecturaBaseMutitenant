using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Guarda la fecha de reintento y su señal dentro de la misma transacción que libera la reserva.</summary>
internal sealed class WhatsAppInboundRetryWriter(IWhatsAppMessageRepository messages, IWhatsAppInboundSettings settings,
    ITenantFeatureRepository features, ITenantFeatureReader reader, IFeatureCatalog catalog, IMessageQueue queue, TimeProvider clock)
{
    // Solo cuando la caché informó un apagado. El mismo lock de Plataforma ordena el aplazamiento y la reactivación.
    internal async Task<bool> PostponeIfDisabledAsync(WhatsAppInboundClaim claim, CancellationToken ct)
    {
        if (claim.OrganizationId is { } organizationId)
        {
            await features.LockAsync(organizationId, WhatsAppFeature.Key, ct);
            if (await IsEnabledAsync(organizationId, ct)) return false;
        }

        var message = await messages.GetForUpdateAsync(claim.MessageId, ct);
        message?.Postpone(claim.LeaseId, clock.GetUtcNow().UtcDateTime, settings.PostponeDelay);
        return true;
    }

    internal async Task FailAsync(WhatsAppInboundClaim claim, CancellationToken ct)
    {
        var message = await messages.GetForUpdateAsync(claim.MessageId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (message is not null && message.Fail(claim.LeaseId, nowUtc, settings.RetryDelay, settings.MaxAttempts)
            && message.NextAttemptAtUtc is { } nextUtc)
            await queue.SendAsync(new DrainWhatsAppInbound(), nextUtc - nowUtc, ct);
    }

    internal async Task<bool> RescheduleFlowAsync(WhatsAppMessage message, Guid leaseId, DateTime nowUtc, TimeSpan? next,
        WhatsAppMessageStatus status, CancellationToken ct)
    {
        if (!message.RescheduleFlowReply(leaseId, nowUtc, next, status)) return false;
        if (next is { } delay) await queue.SendAsync(new DrainWhatsAppInbound(), delay, ct);
        return true;
    }

    internal async Task ContinueActivationAsync(DrainWhatsAppInbound signal, DateTime startedUtc, CancellationToken ct)
    {
        if (signal.ReactivatedOrganizationId is not { } organizationId || signal.ResumeUntilUtc is not { } untilUtc
            || startedUtc >= untilUtc || !await IsEnabledAsync(organizationId, ct)) return;

        // Un solo vencimiento posterior al inicio del drenaje, aun si venció mientras se procesaba la tanda.
        var next = await messages.FindNextPostponedAsync(organizationId, startedUtc, untilUtc, ct);
        if (next is not { } nextUtc) return;
        var remaining = nextUtc - clock.GetUtcNow().UtcDateTime;
        await queue.SendAsync(signal, remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, ct);
    }

    private async Task<bool> IsEnabledAsync(Guid organizationId, CancellationToken ct)
    {
        var definition = catalog.All.SingleOrDefault(row => row.Key == WhatsAppFeature.Key);
        return definition is not null && TenantFeatureRow.IsModuleEnabled(await reader.ListAsync(organizationId, ct),
            definition.Key, definition.DefaultEnabled, clock.GetUtcNow().UtcDateTime);
    }
}
