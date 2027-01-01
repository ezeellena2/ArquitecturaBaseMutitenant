using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>
/// Lectura central sin cambiar de ámbito. Solo cuentas activas con el método actual del chat verificado,
/// ruta vigente y períodos habilitados con helpdesk.request. Las fotos se resuelven por canal, chat y borrador.
/// </summary>
internal interface IHelpdeskChatChannel
{
    bool IsAvailable { get; }
    Task<HelpdeskChatRoute?> ReadAsync(Guid channelId, Guid chatId, CancellationToken ct);
    Task<HelpdeskChatAttachment?> FindPhotoAsync(Guid channelId, Guid chatId, Guid draftId, string mediaId, CancellationToken ct);
}

// La titularidad se resuelve en el servidor, nunca desde el mensaje ni desde la organización elegida.
internal sealed record HelpdeskChatRoute(Guid ChannelId, Guid ChatId, bool IsPlatform, HelpdeskChatAccount Account)
{
    public HelpdeskChatAccount? PlatformAccountFor(Guid channelId, Guid chatId) =>
        IsPlatform && ChannelId == channelId && ChatId == chatId ? Account : null;

    public override string ToString() => nameof(HelpdeskChatRoute);
}

internal sealed record HelpdeskChatAttachment(Guid ChannelId, Guid ChatId, Guid DraftId, string MediaId,
    string Sha256, HelpdeskCapture Capture)
{
    public override string ToString() => nameof(HelpdeskChatAttachment);
}
