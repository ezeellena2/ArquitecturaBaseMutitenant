using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Guarda la fecha de reintento y su señal dentro de la misma transacción que libera la reserva.</summary>
internal sealed class WhatsAppInboundRetryWriter(IWhatsAppMessageRepository messages, IWhatsAppInboundSettings settings,
    ITenantFeatureRepository features, WhatsAppModulePolicy module, ITenantAvailability availability, IMessageQueue queue, TimeProvider clock)
{
    /// <summary>Lo que se aplaza junto de una organización en pausa: de a mil, 20.000 avisos de una difusión llevan menos de un segundo por vuelta.</summary>
    private const int PauseBatchSize = 1000;

    // Solo cuando la caché informó un apagado. El mismo lock de Plataforma ordena el aplazamiento y la reactivación.
    internal async Task<bool> PostponeIfDisabledAsync(WhatsAppInboundClaim claim, CancellationToken ct)
    {
        if (claim.OrganizationId is { } organizationId)
        {
            await features.LockAsync(organizationId, WhatsAppFeature.Key, ct);
            if (await module.IsStoredEnabledAsync(organizationId, ct)) return false;
        }

        var message = await messages.GetForUpdateAsync(claim.MessageId, ct);
        message?.Postpone(claim.LeaseId, clock.GetUtcNow().UtcDateTime, settings.PostponeDelay);
        return true;
    }

    /// <summary>
    /// Cada cuánto se vuelve a probar lo de una organización en pausa (E10-H, K1), o null si se la puede atender. Como el módulo, se pregunta
    /// antes de abrir la transacción. El número de Plataforma no depende de ninguna.
    /// </summary>
    internal async Task<(TimeSpan Wait, bool Technical)?> FindPauseAsync(WhatsAppInboundClaim claim, CancellationToken ct)
    {
        if (claim.OrganizationId is not { } organizationId) return null;
        // La configuración no emite la señal de una reactivación. Usar la vuelta de una caída, con una señal por organización.
        if (module.IsTemporarilyPaused) return (settings.DataUnavailableDelay, true);
        return (await availability.GetAsync(organizationId, ct)).State switch
        {
            TenantAvailabilityState.Available => null,
            TenantAvailabilityState.Maintenance => (settings.PostponeDelay, true),
            _ => (settings.DataUnavailableDelay, false),
        };
    }

    /// <summary>
    /// La organización está en pausa: su entrada espera sin gastar el intento y se retoma sola. La hora sale de una cuenta, el próximo
    /// múltiplo UTC de la espera, y no de lo que haya en la cola. Todas las copias dan la misma, así que lo que ya espera exactamente a esa
    /// hora es de otra pausa y su señal existe. Si no hay nada, la deja esta: una por vuelta, porque el lock ordena a dos copias. Lo demás que
    /// ya estaba listo pasa a esa hora en este guardado, así una cola larga no se reclama de a una ni demora a otra organización.
    /// </summary>
    internal async Task PostponePausedAsync(WhatsAppInboundClaim claim, (TimeSpan Wait, bool Technical) pause, CancellationToken ct)
    {
        if (claim.OrganizationId is not { } organizationId) return;
        await features.LockAsync(organizationId, WhatsAppFeature.Key, ct);
        var message = await messages.GetForUpdateAsync(claim.MessageId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var resumeAtUtc = nowUtc.AddTicks(pause.Wait.Ticks - nowUtc.Ticks % pause.Wait.Ticks);
        if (message is null || !message.Postpone(claim.LeaseId, nowUtc, resumeAtUtc - nowUtc, pause.Technical)) return;

        // Si otra copia se lleva lo que ya esperaba antes de este commit, su drenaje todavía ve reservada esta entrada y agenda su vencimiento.
        var signaled = await messages.HasPostponedToAsync(organizationId, resumeAtUtc, ct);
        await messages.PostponeReadyAsync(organizationId, message.Id, nowUtc, resumeAtUtc, PauseBatchSize, pause.Technical, ct);
        if (!signaled) await queue.SendAsync(new DrainWhatsAppInbound(null, organizationId, resumeAtUtc), resumeAtUtc - nowUtc, ct);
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

    /// <summary>La señal que retoma lo aplazado de una organización vuelve para lo que todavía no venció dentro de su plazo.</summary>
    internal async Task ContinueActivationAsync(DrainWhatsAppInbound signal, DateTime startedUtc, CancellationToken ct)
    {
        if (signal.ReactivatedOrganizationId is not { } organizationId || signal.ResumeUntilUtc is not { } untilUtc
            || startedUtc >= untilUtc || !await module.IsStoredEnabledAsync(organizationId, ct)) return;

        // Un solo vencimiento posterior al inicio del drenaje, aun si venció mientras se procesaba la tanda.
        var next = await messages.FindNextPostponedAsync(organizationId, startedUtc, untilUtc, ct);
        if (next is not { } nextUtc) return;
        var remaining = nextUtc - clock.GetUtcNow().UtcDateTime;
        await queue.SendAsync(signal, remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, ct);
    }
}
