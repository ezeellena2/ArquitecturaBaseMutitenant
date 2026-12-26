using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Le pregunta a Meta, antes de la transacción, cuántos contactos distintos admite por 24 horas el número que eligió la regla de envío
/// (<c>whatsapp_business_manager_messaging_limit</c>). Cuántos entran se cuenta después, bajo el lock de la organización. Vive lo que un aviso y
/// recuerda lo que ya se sabe: un número por el que Meta no contesta se pregunta una sola vez, y con el cupo lleno no se pregunta más. Las que
/// esperan se saltean y las demás de la organización siguen (KAN-109); un token rechazado pide reconectar el número.
/// </summary>
internal sealed class WhatsAppBroadcastBudgetResolver(IWhatsAppTemplateClient client, IWhatsAppTokenProtector protector)
{
    /// <summary>Las revisiones seguidas en que Meta no dice el tope hasta que la difusión queda en pausa.</summary>
    internal const int FailuresBeforePause = 3;

    /// <summary>Lo que se espera para volver a preguntarlo.</summary>
    internal static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(5);

    private readonly HashSet<Guid> _skipped = [];
    private readonly HashSet<Guid> _silent = [];
    private bool _full;

    /// <summary>Las difusiones que este aviso ya miró: esperan el tope o un lugar, o cambiaron mientras se preguntaba.</summary>
    internal IReadOnlyCollection<Guid> Skipped => _skipped;

    /// <summary>Si alguna espera que Meta diga el tope: hay que volver a preguntarlo.</summary>
    internal bool IsWaiting { get; private set; }

    internal void Skip(Guid broadcastId) => _skipped.Add(broadcastId);

    /// <summary>No queda lugar para nadie de la organización. De las que faltan solo importa si alguna se pausa o se cierra.</summary>
    internal void Fill() => _full = true;

    /// <param name="channel">El número por el que sale.</param>
    /// <param name="failures">Cuántas revisiones seguidas llevan sin que Meta diga un tope.</param>
    /// <param name="ct">La cancelación.</param>
    internal async Task<WhatsAppBroadcastBudget> ResolveAsync(WhatsAppBroadcastChannelRow channel, int failures, CancellationToken ct)
    {
        if (_full) return new(WhatsAppBroadcastBudgetKind.Full);
        if (!_silent.Contains(channel.Id))
        {
            var limit = protector.TryUnprotect(channel.Id, channel.EncryptedToken) is { } token
                ? await client.GetMessagingLimitAsync(channel.PhoneNumberId, token, ct)
                : null;
            if (limit is { IsSuccess: true }) return new(WhatsAppBroadcastBudgetKind.Known, limit.Value);
            if (limit is not null && WhatsAppMetaErrors.IsTokenInvalid(limit.Error)) return new(WhatsAppBroadcastBudgetKind.ReconnectRequired);
            _silent.Add(channel.Id);
        }
        if (failures + 1 >= FailuresBeforePause) return new(WhatsAppBroadcastBudgetKind.Unavailable);
        IsWaiting = true;
        return new(WhatsAppBroadcastBudgetKind.Waiting);
    }
}

/// <summary>Qué hacer con la difusión. <see cref="Limit"/> es el tope de Meta, o null si no tiene.</summary>
internal readonly record struct WhatsAppBroadcastBudget(WhatsAppBroadcastBudgetKind Kind, int? Limit = null);

internal enum WhatsAppBroadcastBudgetKind
{
    /// <summary>Se sabe el tope, o que no hace falta: salen los que entren.</summary>
    Known,
    /// <summary>Meta no respondió: se le vuelve a preguntar más tarde.</summary>
    Waiting,
    /// <summary>Otra de la organización encontró el cupo lleno: no sale ninguna.</summary>
    Full,
    /// <summary>Meta rechazó el token del número.</summary>
    ReconnectRequired,
    /// <summary>Meta no respondió en varias revisiones seguidas: la difusión se pausa.</summary>
    Unavailable,
    /// <summary>A la difusión se le terminó el plazo: se cierra sin mirar el cupo.</summary>
    WindowEnded,
}
