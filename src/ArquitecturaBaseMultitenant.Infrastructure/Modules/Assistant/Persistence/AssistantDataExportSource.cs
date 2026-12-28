using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static ArquitecturaBaseMultitenant.Infrastructure.Identity.PersonalDataExportSource;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence;

/// <summary>
/// Historial Personal aún visible. No carga contexto de herramientas, enlaces ni contenido de archivos.
/// El cursor continúa incluso dentro de la misma conversación sin hacer una consulta por conversación.
/// </summary>
internal sealed class AssistantDataExportSource(ApplicationDbContext context, ITenantScope scope,
    IAssistantRetentionRepository retention, TimeProvider clock) : IAccountDataExportSource
{
    private readonly PersonalDataExportSource _personal = new(context, scope);

    public Task WriteAsync(Guid userId, Utf8JsonWriter writer, CancellationToken ct) =>
        _personal.WriteAsync(userId, writer, WriteSectionsAsync, ct);

    private async Task WriteSectionsAsync(Guid userId, Guid? personalId, Utf8JsonWriter writer, CancellationToken ct)
    {
        writer.WriteStartArray("assistant");
        if (personalId is { } space)
            await WriteConversationsAsync(userId, space, writer, ct);
        writer.WriteEndArray();
    }

    private async Task WriteConversationsAsync(Guid userId, Guid space, Utf8JsonWriter writer, CancellationToken ct)
    {
        var expiredUntilUtc = clock.GetUtcNow().UtcDateTime.AddDays(-await retention.RetentionDaysAsync(ct));
        var messages = _personal.Db.Set<AssistantMessage>().AsNoTracking().Where(row => row.TenantId == space);
        var conversations = ExportableConversations(userId, space, expiredUntilUtc, messages);
        var query = from conversation in conversations
                    join message in messages on conversation.Id equals message.ConversationId into history
                    from message in history.DefaultIfEmpty()
                    select new
                    {
                        conversation.Id,
                        Title = conversation.ManualTitle ?? conversation.Activity.AutomaticTitle,
                        conversation.CreatedAtUtc,
                        conversation.IsSaved,
                        MessageId = (Guid?)message.Id,
                        SentAtUtc = (DateTime?)message.CreatedAtUtc,
                        message.Role,
                        message.Text,
                    };
        Guid? current = null;
        Guid? lastMessage = null;
        DateTime? lastSentAtUtc = null;
        while (true)
        {
            var next = query;
            if (current is { } conversationId)
                next = lastMessage is { } messageId
                    ? query.Where(row => row.Id.CompareTo(conversationId) > 0 || (row.Id == conversationId
                        && (row.SentAtUtc > lastSentAtUtc
                            || (row.SentAtUtc == lastSentAtUtc && row.MessageId!.Value.CompareTo(messageId) > 0))))
                    : query.Where(row => row.Id.CompareTo(conversationId) > 0);
            var page = await next.OrderBy(row => row.Id).ThenBy(row => row.SentAtUtc).ThenBy(row => row.MessageId)
                .Take(BatchSize).ToArrayAsync(ct);
            var ids = page.Where(row => row.MessageId.HasValue).Select(row => row.MessageId!.Value).ToArray();
            var attachments = await AttachmentNamesAsync(space, ids, ct);
            foreach (var row in page)
            {
                if (row.Id != current)
                {
                    if (current.HasValue) CloseConversation(writer);
                    writer.WriteStartObject();
                    writer.WriteString("title", row.Title);
                    writer.WriteString("createdAtUtc", row.CreatedAtUtc);
                    writer.WriteBoolean("isSaved", row.IsSaved);
                    writer.WriteStartArray("messages");
                    current = row.Id;
                }
                lastMessage = row.MessageId;
                lastSentAtUtc = row.SentAtUtc;
                if (row.MessageId is null) continue;
                WriteMessage(writer, row.Role, row.Text, row.SentAtUtc!.Value, attachments[(row.Id, row.MessageId)]);
            }
            await writer.FlushAsync(ct);
            if (page.Length < BatchSize) break;
        }
        if (current.HasValue) CloseConversation(writer);
    }

    private IQueryable<AssistantConversation> ExportableConversations(Guid userId, Guid space,
        DateTime expiredUntilUtc, IQueryable<AssistantMessage> messages) =>
        // Una cita de terceros puede quedar también en el título o en una respuesta posterior.
        _personal.Db.Set<AssistantConversation>().AsNoTracking()
            .Where(row => row.TenantId == space && row.OwnerUserId == userId && row.Access == Access.Consumer
                && (row.IsSaved || row.Activity.LastActivityAtUtc > expiredUntilUtc)
                && !messages.Any(message => message.ConversationId == row.Id
                    && (!AssistantKnownMessages.Roles.Contains(message.Role) || !AssistantKnownMessages.Statuses.Contains(message.Status)
                        || (message.Role != nameof(AssistantMessageRole.User) && !message.PrivacySubjectsKnown)
                        || message.SubjectUserIds.Length > 1
                        || (message.SubjectUserIds.Length == 1 && !message.SubjectUserIds.Contains(userId))
                        || (message.SubjectMemberIds != null && message.SubjectMemberIds.Length > 0))));

    private async Task<ILookup<(Guid ConversationId, Guid? MessageId), string>> AttachmentNamesAsync(
        Guid space, Guid[] ids, CancellationToken ct) =>
        (await _personal.Db.Set<AssistantAttachment>().AsNoTracking()
            .Where(file => file.TenantId == space && file.MessageId != null && ids.Contains(file.MessageId.Value))
            .OrderBy(file => file.Id).Select(file => new { file.ConversationId, file.MessageId, file.FileName }).ToArrayAsync(ct))
            .ToLookup(file => (file.ConversationId, file.MessageId), file => file.FileName);

    private static void WriteMessage(Utf8JsonWriter writer, string role, string? text, DateTime sentAtUtc,
        IEnumerable<string> attachments)
    {
        writer.WriteStartObject();
        writer.WriteString("role", role);
        writer.WriteString("text", text);
        writer.WriteString("createdAtUtc", sentAtUtc);
        writer.WriteStartArray("attachments");
        foreach (var name in attachments) writer.WriteStringValue(name);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void CloseConversation(Utf8JsonWriter writer)
    {
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
