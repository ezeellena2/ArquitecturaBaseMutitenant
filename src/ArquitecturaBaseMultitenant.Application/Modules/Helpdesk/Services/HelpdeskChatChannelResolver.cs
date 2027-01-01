using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>La referencia de la foto solo tiene valor dentro del último borrador confirmado del titular.</summary>
internal sealed class HelpdeskChatChannelResolver(HelpdeskChatRouteResolver routes, IEnumerable<IServiceRequestPhotoSource> photos,
    IHelpdeskChatRepository drafts, IPayloadProtector protector, TimeProvider clock, HelpdeskAvailability availability)
    : IHelpdeskChatChannel
{
    private readonly IServiceRequestPhotoSource? _photos = photos.SingleOrDefault();
    public bool IsAvailable => availability.IsEnabled && _photos is not null;

    public Task<HelpdeskChatRoute?> ReadAsync(Guid channelId, Guid chatId, CancellationToken ct) =>
        routes.ReadAsync(channelId, chatId, ct);

    public async Task<HelpdeskChatAttachment?> FindPhotoAsync(Guid channelId, Guid chatId, Guid draftId, string mediaId,
        CancellationToken ct)
    {
        if (!IsAvailable || _photos is null || draftId == Guid.Empty || string.IsNullOrWhiteSpace(mediaId)
            || await drafts.ReadAsync(chatId, ct) is not { } saved) return null;
        var draft = HelpdeskChatPolicy.Open(protector, chatId, saved.MessageId, saved.ProtectedDraft);
        if (draft is not { Step: HelpdeskChatStep.Confirmed, Organization: not null } || draft.Id != draftId
            || draft.ChannelId != channelId || draft.Photos.FirstOrDefault(p => p.MediaId == mediaId) is not { } photo
            || !HelpdeskCapture.Types.Contains(photo.MimeType, StringComparer.OrdinalIgnoreCase)
            || !await AllowedAsync(draft, ct)) return null;

        var bytes = await _photos.DownloadAsync(channelId, photo.MediaId, photo.MimeType, photo.Sha256, ct);
        ct.ThrowIfCancellationRequested();
        if (bytes is null || bytes.Content.Length == 0 || await drafts.ReadAsync(chatId, ct) != saved
            || !await AllowedAsync(draft, ct)) return null;
        var name = string.Equals(bytes.MediaType, FileMediaTypes.Png, StringComparison.OrdinalIgnoreCase)
            ? "image.png" : "image.jpg";
        var capture = new HelpdeskCapture("files[]", name, bytes.MediaType, bytes.Content.Length,
            () => new MemoryStream(bytes.Content, writable: false));
        return new(channelId, chatId, draftId, mediaId, bytes.Sha256, capture);
    }

    private async Task<bool> AllowedAsync(HelpdeskChatDraft draft, CancellationToken ct)
    {
        if (draft.ExpiresAtUtc <= clock.GetUtcNow().UtcDateTime) return false;
        var route = await routes.ReadAsync(draft.ChannelId, draft.ChatId, ct);
        var account = route?.PlatformAccountFor(draft.ChannelId, draft.ChatId);
        return HelpdeskChatPolicy.Owns(draft, account) && draft.Photos.Length <= HelpdeskChatPolicy.Limit(account!)
            && draft.ExpiresAtUtc > clock.GetUtcNow().UtcDateTime;
    }
}
