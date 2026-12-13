using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

public interface IWhatsAppChatFileReader
{
    Task<Guid?> FindChannelAsync(WhatsAppInbox? inbox, Guid chatId, CancellationToken ct);
    Task<WhatsAppInbox?> FindLinkedBusinessInboxAsync(StoredFileReadTarget target, CancellationToken ct);
    Task<bool> ExistsPlatformLinkAsync(StoredFileReadTarget target, CancellationToken ct);

    /// <summary>
    /// El descubrimiento del rescate, fuera de toda organización: con una sola consulta <c>SECURITY DEFINER</c>, las
    /// organizaciones con un archivo pendiente vencido antes de <paramref name="dueBeforeUtc"/>, y aparte Plataforma.
    /// </summary>
    Task<WhatsAppDueChatMediaTargetsRow> FindDueChatMediaTargetsAsync(DateTime dueBeforeUtc, CancellationToken ct);
}
