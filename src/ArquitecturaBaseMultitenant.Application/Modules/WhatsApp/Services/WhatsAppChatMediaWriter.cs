using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppChatMediaWriter(IWhatsAppChatFileRepository links, StoredFileWriter stored, IFileIntake intake,
    IAfterCommit afterCommit, WhatsAppLiveNoticeIssuer liveNotices, IMessageQueue queue, WhatsAppModulePolicy modules)
{
    public async Task<int> PurgeExpiredAsync(DateTime beforeUtc, int limit, CancellationToken ct)
    {
        var (count, fileIds) = await links.RemoveExpiredAsync(beforeUtc, limit, ct);
        await stored.ReleaseAsync(fileIds, ct);
        return count;
    }

    public async Task<bool> RecordAsync(DownloadChatMedia message, WhatsAppChatFileLinkState state, string? mediaId, VerifiedFile? file,
        CancellationToken ct)
    {
        var link = await links.FindForUpdateAsync(message.ChatId, message.MessageId, ct);
        if (link is null || !link.CanDownload || mediaId is not null && mediaId != link.MetaMediaId) return false;
        var isOrganizationAudio = message.TenantId is not null &&
            WhatsAppChatMediaPolicy.Find(link.MediaType)?.Kind == WhatsAppMediaKind.Audio;

        switch (state)
        {
            case WhatsAppChatFileLinkState.Retrying:
                link.ScheduleRetry();
                // La API sigue mostrando Pending. No hay un cambio visible para avisar.
                return true;
            case WhatsAppChatFileLinkState.Failed:
                link.Fail();
                break;
            case WhatsAppChatFileLinkState.Skipped:
                link.Skip();
                break;
            case WhatsAppChatFileLinkState.Stored when file is not null:
                link.Store(stored.Add(file).Id);
                afterCommit.Add(c => intake.ConfirmAsync(file, c));
                break;
            default:
                throw new InvalidOperationException("The requested chat file transition is invalid.");
        }

        links.PersistClearedFileName(link);
        if (isOrganizationAudio && await modules.IsAssistantCurrentEnabledAsync(ct))
            await queue.SendAsync(new TranscribeWhatsAppChatAudio(message.TenantId, message.ChatId, message.MessageId), ct);
        if (message.TenantId is { } organizationId && state == WhatsAppChatFileLinkState.Stored &&
            file is { MediaType: FileMediaTypes.Jpeg or FileMediaTypes.Png or FileMediaTypes.Pdf or FileMediaTypes.WordOpenXml or FileMediaTypes.ExcelOpenXml } &&
            await modules.IsAssistantCurrentEnabledAsync(ct))
            await queue.SendAsync(new PrepareWhatsAppFormDocument(organizationId, message.ChatId, message.MessageId), ct);
        if (message.TenantId is null) liveNotices.Platform(message.ChatId);
        else await liveNotices.OrganizationAsync([message.ChatId], ct);
        return true;
    }
}
