namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record WhatsAppChatMediaSource(Guid ChannelId, string MediaId, string MediaType,
    string? Sha256, string? DeclaredFileName)
{
    public override string ToString() => nameof(WhatsAppChatMediaSource);
}
