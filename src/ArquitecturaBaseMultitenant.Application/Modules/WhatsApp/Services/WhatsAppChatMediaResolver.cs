using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppChatMediaResolver(IWhatsAppChannelReader channels, IWhatsAppTokenProtector tokens)
{
    public async Task<(string PhoneNumberId, string Token)?> FindAsync(Guid? tenantId, Guid channelId, CancellationToken ct)
    {
        var number = await channels.FindSendingAsync(channelId, string.Empty, ct);
        if (number is null || number.Id != channelId || number.OrganizationId != tenantId
            || number.Status == WhatsAppNumberStatus.Disconnected)
            return null;

        var token = tokens.TryUnprotect(number.Id, number.EncryptedToken);
        return string.IsNullOrWhiteSpace(token) ? null : (number.PhoneNumberId, token);
    }
}
