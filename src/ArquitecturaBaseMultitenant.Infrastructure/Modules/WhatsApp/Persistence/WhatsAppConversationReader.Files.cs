using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Files;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed partial class WhatsAppConversationReader
{
    private async Task<IReadOnlyList<WhatsAppChatMessageResponse>> AttachMessageDetailsAsync(WhatsAppInbox? inbox, Guid chatId,
        IReadOnlyList<WhatsAppChatMessageResponse> items, DateTime cutoffUtc, CancellationToken ct)
    {
        var withForms = inbox is null ? items : await AttachMessageFormsAsync(chatId, items, cutoffUtc, ct);
        Guid[] ids = [.. withForms.Where(message => FileKind(message.MediaKind) is not null).Select(message => message.Id)];
        if (ids.Length == 0) return withForms;

        var files = await FileRows(inbox, chatId, ids, cutoffUtc).ToDictionaryAsync(row => row.MessageId, ct);
        return
        [
            .. withForms.Select(message => files.TryGetValue(message.Id, out var row) && FileKind(message.MediaKind) is { } kind
                ? message with { File = ToFile(row, kind) }
                : message),
        ];
    }

    private IQueryable<ChatFileRow> FileRows(WhatsAppInbox? inbox, Guid chatId, Guid[] messageIds, DateTime cutoffUtc)
    {
        if (inbox is null)
            return ProjectFiles(context.Set<PlatformWhatsAppChatFile>().AsNoTracking(),
                context.Set<PlatformStoredFile>().AsNoTracking(), chatId, messageIds, cutoffUtc);

        var tenantId = tenant.RequiredTenantId;
        return ProjectFiles(context.Set<WhatsAppChatFile>().AsNoTracking().Where(link => link.TenantId == tenantId),
            context.Set<StoredFile>().AsNoTracking().Where(file => file.TenantId == tenantId), chatId, messageIds, cutoffUtc);
    }

    private static IQueryable<ChatFileRow> ProjectFiles<TLink, TFile>(IQueryable<TLink> links, IQueryable<TFile> files,
        Guid chatId, Guid[] messageIds, DateTime cutoffUtc) where TLink : WhatsAppChatFileBase where TFile : StoredFileBase =>
        from link in links
        where link.CreatedAtUtc > cutoffUtc && link.ChatId == chatId && messageIds.Contains(link.MessageId)
        from file in files.Where(file => file.Id == link.FileId && link.State == WhatsAppChatFileLinkState.Stored
            && file.ReleasedAtUtc == null && file.Use == WhatsAppChatMediaPolicy.Use).DefaultIfEmpty()
        select new ChatFileRow(link.MessageId, link.Id, link.State,
            file == null ? null : file.Id, file == null ? null : file.FileName, file == null ? null : file.MediaType,
            file == null ? null : file.ByteLength, file != null && file.ThumbnailKey != null);

    private async Task<IReadOnlyDictionary<Guid, string>> ListFilePreviewChatsAsync(WhatsAppInbox? inbox, IReadOnlyList<ConversationProjection> page,
        DateTime cutoffUtc, CancellationToken ct)
    {
        Guid[] chatIds = [.. page.Where(row => row.LastFormMessageId is null).Select(row => row.Id)];
        if (chatIds.Length == 0) return new Dictionary<Guid, string>();

        var rows = await FilePreviewRows(inbox, chatIds, cutoffUtc).ToListAsync(ct);
        return rows.Where(row => FileKind(row.Kind) is not null)
            .ToDictionary(row => row.ChatId, row => WhatsAppTexts.Get($"Chat.AttachmentPreview.{row.Direction}.{row.Kind}"));
    }

    private IQueryable<FilePreviewRow> FilePreviewRows(WhatsAppInbox? inbox, Guid[] chatIds, DateTime cutoffUtc)
    {
        if (inbox is null)
            return FilePreviewChats(context.Set<PlatformWhatsAppChat>().AsNoTracking(),
                context.Set<PlatformWhatsAppChatMessage>().AsNoTracking(), chatIds, cutoffUtc);

        var tenantId = tenant.RequiredTenantId;
        return FilePreviewChats(context.Set<WhatsAppChat>().AsNoTracking().Where(chat => chat.TenantId == tenantId),
            context.Set<WhatsAppChatMessage>().AsNoTracking().Where(message => message.TenantId == tenantId), chatIds, cutoffUtc);
    }

    private static IQueryable<FilePreviewRow> FilePreviewChats<TChat, TMessage>(IQueryable<TChat> chats, IQueryable<TMessage> messages,
        Guid[] chatIds, DateTime cutoffUtc) where TChat : WhatsAppChatBase where TMessage : WhatsAppChatMessageBase =>
        from chat in chats
        where chatIds.Contains(chat.Id)
        from latest in messages.Where(message => message.ChatId == chat.Id && message.Kind != WhatsAppChatMessageKind.Note
                && message.CreatedAtUtc > cutoffUtc && message.CreatedAtUtc <= chat.LastMessageAtUtc)
            .OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).Take(1)
        where latest.Kind == WhatsAppChatMessageKind.Media
        select new FilePreviewRow(chat.Id, latest.Direction, latest.MediaKind);

    private sealed record FilePreviewRow(Guid ChatId, WhatsAppMessageDirection Direction, WhatsAppMediaKind? Kind);

    private static WhatsAppChatFileKind? FileKind(WhatsAppMediaKind? kind) => kind switch
    {
        WhatsAppMediaKind.Image => WhatsAppChatFileKind.Image,
        WhatsAppMediaKind.Audio => WhatsAppChatFileKind.Audio,
        WhatsAppMediaKind.Video => WhatsAppChatFileKind.Video,
        WhatsAppMediaKind.Document => WhatsAppChatFileKind.Document,
        _ => null,
    };

    private static WhatsAppChatFileResponse ToFile(ChatFileRow row, WhatsAppChatFileKind kind)
    {
        if (row.FileId is { } fileId && row.MediaType is { } mediaType)
            return new WhatsAppChatFileResponse(fileId,
                FileNamePolicy.ForDownload(row.Name, mediaType, FormattingTexts.DownloadFileName), kind, mediaType,
                row.Size, WhatsAppChatFileState.Stored, row.HasThumbnail);

        var state = row.State switch
        {
            WhatsAppChatFileLinkState.Pending or WhatsAppChatFileLinkState.Retrying => WhatsAppChatFileState.Pending,
            WhatsAppChatFileLinkState.Skipped => WhatsAppChatFileState.Skipped,
            _ => WhatsAppChatFileState.Failed,
        };
        return new WhatsAppChatFileResponse(row.LinkId, null, kind, null, null, state, HasThumbnail: false);
    }

    private sealed record ChatFileRow(Guid MessageId, Guid LinkId, WhatsAppChatFileLinkState State,
        Guid? FileId, string? Name, string? MediaType, long? Size, bool HasThumbnail)
    {
        public override string ToString() => nameof(ChatFileRow);
    }
}
