using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Le pregunta a Meta, antes de la transacción, cuántos contactos distintos admite por 24 horas el número que eligió la regla de envío
/// (<c>whatsapp_business_manager_messaging_limit</c>). Cuántos entran se cuenta después, bajo el lock de la organización. Si Meta no
/// responde, esa difusión queda en <see cref="Skipped"/> y las demás de la organización siguen (KAN-109); un token rechazado pide reconectar
/// el número.
/// </summary>
internal sealed class WhatsAppBroadcastBudgetResolver(IWhatsAppTemplateClient client, IWhatsAppTokenProtector protector)
{
    /// <summary>Las veces seguidas que Meta no dice el tope hasta que la difusión queda en pausa.</summary>
    internal const int FailuresBeforePause = 3;

    /// <summary>Lo que se espera para volver a preguntarlo.</summary>
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);

    private readonly HashSet<Guid> _skipped = [];

    /// <summary>Las difusiones que este aviso ya no vuelve a mirar: Meta no dijo su tope, o cambiaron mientras se le preguntaba.</summary>
    internal IReadOnlyCollection<Guid> Skipped => _skipped;

    internal void Skip(Guid broadcastId) => _skipped.Add(broadcastId);

    /// <param name="broadcastId">La difusión.</param>
    /// <param name="channel">El número por el que sale.</param>
    /// <param name="failures">Cuántas veces seguidas falló antes de esta.</param>
    /// <param name="ct">La cancelación.</param>
    internal async Task<WhatsAppBroadcastBudget> ResolveAsync(Guid broadcastId, WhatsAppBroadcastChannelRow channel, int failures,
        CancellationToken ct)
    {
        var limit = protector.TryUnprotect(channel.Id, channel.EncryptedToken) is { } token
            ? await client.GetMessagingLimitAsync(channel.PhoneNumberId, token, ct)
            : null;
        if (limit is { IsSuccess: true }) return new(WhatsAppBroadcastBudgetKind.Known, limit.Value);
        if (limit is not null && WhatsAppMetaErrors.IsTokenInvalid(limit.Error)) return new(WhatsAppBroadcastBudgetKind.ReconnectRequired);
        if (failures + 1 >= FailuresBeforePause) return new(WhatsAppBroadcastBudgetKind.Unavailable);
        Skip(broadcastId);
        return new(WhatsAppBroadcastBudgetKind.Waiting);
    }
}

/// <summary>Qué hacer con la difusión. <see cref="Limit"/> es el tope de Meta, o null si no tiene.</summary>
internal readonly record struct WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind Kind, int? Limit = null);

internal enum WhatsAppBroadcastBudgetKind
{
    /// <summary>Se sabe el tope, o que no hace falta: salen los que entren.</summary>
    Known,
    /// <summary>Meta no respondió: la difusión lo vuelve a preguntar más tarde.</summary>
    Waiting,
    /// <summary>Meta rechazó el token del número.</summary>
    ReconnectRequired,
    /// <summary>Meta no respondió varias veces seguidas: la difusión se pausa.</summary>
    Unavailable,
    /// <summary>A la difusión se le terminó el plazo: se cierra sin mirar el cupo.</summary>
    WindowEnded,
}
