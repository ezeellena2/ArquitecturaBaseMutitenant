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
    IAfterCommit afterCommit, WhatsAppLiveNoticeIssuer liveNotices, IMessageQueue queue, WhatsAppModulePolicy modules,
    WhatsAppTranscriptionIssuer transcriptions)
{
    public async Task<int> PurgeExpiredAsync(DateTime beforeUtc, int limit, CancellationToken ct)
    {
        var (count, fileIds) = await links.RemoveExpiredAsync(beforeUtc, limit, ct);
        await stored.ReleaseAsync(fileIds, ct);
        return count;
    }

    /// <summary>Deja el vínculo pendiente en su estado final; false si ya no estaba pendiente o cambió de archivo en Meta.</summary>
    public async Task<bool> RecordAsync(Guid linkId, Guid? tenantId, WhatsAppChatFileLinkState state, string? mediaId, VerifiedFile? file,
        CancellationToken ct)
    {
        var link = await links.FindForUpdateAsync(linkId, ct);
        if (link is null || !link.CanDownload || mediaId is not null && mediaId != link.MetaMediaId) return false;
        var organizationAudio = tenantId is { } audioTenantId &&
            WhatsAppChatMediaPolicy.Find(link.MediaType)?.Kind == WhatsAppMediaKind.Audio ? audioTenantId : (Guid?)null;

        switch (state)
        {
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
        if (organizationAudio is { } audioOrganization)
            await transcriptions.ScheduleAsync(audioOrganization, null, link.ChatId, link.MessageId, ct);
        if (tenantId is { } organizationId && state == WhatsAppChatFileLinkState.Stored &&
            file is { MediaType: FileMediaTypes.Jpeg or FileMediaTypes.Png or FileMediaTypes.Pdf or FileMediaTypes.WordOpenXml or FileMediaTypes.ExcelOpenXml } &&
            await modules.IsAssistantCurrentEnabledAsync(ct))
            await queue.SendAsync(new PrepareWhatsAppFormDocument(organizationId, link.ChatId, link.MessageId), ct);
        if (tenantId is null) liveNotices.Platform(link.ChatId);
        else await liveNotices.OrganizationAsync([link.ChatId], ct);
        return true;
    }

    /// <summary>Anota un intento fallido en la fila; la API sigue mostrando el archivo pendiente, sin un cambio para avisar.</summary>
    public async Task ScheduleRetryAsync(Guid linkId, DateTime nextAttemptAtUtc, CancellationToken ct)
    {
        var link = await links.FindForUpdateAsync(linkId, ct);
        link?.ScheduleRetry(nextAttemptAtUtc);
    }
}
