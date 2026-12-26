using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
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
    /// Si la organización está en mantenimiento o sus datos no responden (E10-H, K1). Como el módulo, se pregunta antes de abrir la
    /// transacción. El número de Plataforma no depende de ninguna.
    /// </summary>
    internal async Task<bool> IsPausedAsync(WhatsAppInboundClaim claim, CancellationToken ct) =>
        claim.OrganizationId is { } organizationId && (await availability.GetAsync(organizationId, ct)).Rejection is not null;

    /// <summary>
    /// La organización está en pausa: su entrada espera sin gastar el intento y se retoma sola. Todo lo suyo espera a la misma hora, y la
    /// señal la deja quien fija esa hora: una por vuelta, aunque aplacen dos copias a la vez, que se ordenan con el mismo lock. Lo demás
    /// que ya estaba listo pasa a esa hora en este guardado, así una cola larga no se reclama de a una ni demora a otra organización.
    /// </summary>
    internal async Task PostponePausedAsync(WhatsAppInboundClaim claim, CancellationToken ct)
    {
        if (claim.OrganizationId is not { } organizationId) return;
        await features.LockAsync(organizationId, WhatsAppFeature.Key, ct);
        var message = await messages.GetForUpdateAsync(claim.MessageId, ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var agreedUtc = await messages.FindNextPostponedAsync(organizationId, nowUtc, nowUtc + settings.PauseDelay, ct);
        var resumeAtUtc = agreedUtc ?? nowUtc + settings.PauseDelay;
        if (message is null || !message.Postpone(claim.LeaseId, nowUtc, resumeAtUtc - nowUtc)) return;

        await messages.PostponeReadyAsync(organizationId, message.Id, nowUtc, resumeAtUtc, PauseBatchSize, ct);
        if (agreedUtc is null)
            await queue.SendAsync(new DrainWhatsAppInbound(null, organizationId, resumeAtUtc + settings.PauseClockMargin), settings.PauseDelay, ct);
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
