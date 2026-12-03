using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Cuántos destinatarios de una difusión pueden salir ahora por el número que eligió la regla de envío: el tope de Meta por
/// 24 horas (<c>whatsapp_business_manager_messaging_limit</c>) menos los contactos a los que ya les salió una, hasta una
/// tanda. Le pregunta a Meta antes de la transacción. Si Meta no responde, esa difusión queda en <see cref="Waiting"/> hasta la
/// vuelta siguiente y las demás de la organización siguen (KAN-109); si no responde varias vueltas seguidas, hay que pausarla
/// (<see cref="WhatsAppBroadcastLimitGuard"/>). Un token rechazado pide reconectar el número.
/// </summary>
internal sealed class WhatsAppBroadcastBudgetResolver(IWhatsAppTemplateClient client, IWhatsAppTokenProtector protector,
    IWhatsAppBroadcastReader reader, WhatsAppBroadcastLimitGuard failures)
{
    private readonly HashSet<Guid> _waiting = [];

    /// <summary>Las difusiones que esperan a la vuelta siguiente porque Meta no dijo su tope en esta.</summary>
    internal IReadOnlyCollection<Guid> Waiting => _waiting;

    internal async Task<WhatsAppBroadcastBudget> ResolveAsync(Guid broadcastId, WhatsAppBroadcastChannelRow channel, int batchSize,
        DateTime nowUtc, CancellationToken ct)
    {
        var limit = protector.TryUnprotect(channel.Id, channel.EncryptedToken) is { } token
            ? await client.GetMessagingLimitAsync(channel.PhoneNumberId, token, ct)
            : null;
        if (limit is null || limit.IsFailure) return Failed(broadcastId, limit?.Error);
        failures.Forget(broadcastId);
        if (limit.Value is not { } max) return new(WhatsAppBroadcastBudgetKind.Ready, batchSize);
        var size = Math.Min(batchSize, max - await reader.CountContactsSentSinceAsync(nowUtc.AddHours(-24), ct));
        return size > 0 ? new(WhatsAppBroadcastBudgetKind.Ready, size, max) : new(WhatsAppBroadcastBudgetKind.Exhausted, 0);
    }

    private WhatsAppBroadcastBudget Failed(Guid broadcastId, Error? error)
    {
        if (error is not null && WhatsAppMetaErrors.IsTokenInvalid(error))
        {
            failures.Forget(broadcastId);
            return new(WhatsAppBroadcastBudgetKind.ReconnectRequired, 0);
        }
        if (failures.FailedTooOften(broadcastId)) return new(WhatsAppBroadcastBudgetKind.Unavailable, 0);
        _waiting.Add(broadcastId);
        return new(WhatsAppBroadcastBudgetKind.Waiting, 0);
    }
}

/// <summary>
/// Qué hacer con la difusión: mandar <see cref="Size"/> destinatarios, esperar, pausarla o pedir reconectar. <see cref="Limit"/> es el
/// tope de Meta, para volver a contar el cupo dentro de la transacción.
/// </summary>
internal readonly record struct WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind Kind, int Size, int? Limit = null);

internal enum WhatsAppBroadcastBudgetKind
{
    /// <summary>Salen <see cref="WhatsAppBroadcastBudget.Size"/> destinatarios.</summary>
    Ready,
    /// <summary>Se llegó al tope de las 24 horas: ninguna difusión de la organización sale en esta vuelta.</summary>
    Exhausted,
    /// <summary>Meta no respondió: la difusión espera a la vuelta siguiente.</summary>
    Waiting,
    /// <summary>Meta rechazó el token del número.</summary>
    ReconnectRequired,
    /// <summary>Meta no respondió varias vueltas seguidas: la difusión se pausa.</summary>
    Unavailable,
}
