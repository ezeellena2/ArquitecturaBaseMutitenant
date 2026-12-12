using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppAssistantTurnReader(ApplicationDbContext db, ITenantContext tenant) : IWhatsAppAssistantTurnReader
{
    public Task<WhatsAppChat?> FindChatAsync(Guid chatId, CancellationToken ct) =>
        db.Set<WhatsAppChat>().AsNoTracking().SingleOrDefaultAsync(chat => chat.TenantId == tenant.RequiredTenantId && chat.Id == chatId, ct);

    public async Task<WhatsAppAssistantDraftResponse?> FindDraftAsync(WhatsAppInbox inbox, Guid chatId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var draft = await (from chat in db.Set<WhatsAppChat>().AsNoTracking()
                           where chat.TenantId == tenantId && chat.Id == chatId && chat.Inbox == inbox && chat.AttentionMode == WhatsAppAttentionMode.Person
                           from action in db.Set<WhatsAppAssistantAction>().AsNoTracking()
                           where action.TenantId == tenantId && action.ChatId == chat.Id && action.Id == chat.AssistantDraftActionId &&
                               action.State == WhatsAppAssistantActionState.Suggested
                           select new { action.TurnId, action.Details }).SingleOrDefaultAsync(ct);
        return draft is not null && WhatsAppAssistantActionDetails.Read(draft.Details)?.Text is { } text ? new(draft.TurnId, text) : null;
    }

    public async Task<IReadOnlyList<ConversationTurnMessage>> ListHistoryAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return await db.Set<WhatsAppChatMessage>().AsNoTracking().Where(message => message.TenantId == tenantId && message.ChatId == chatId &&
                message.CreatedAtUtc > sinceUtc &&
                (message.Kind == WhatsAppChatMessageKind.Text && message.Text != null || message.Transcript != null) &&
                (message.Direction == WhatsAppMessageDirection.Inbound || message.SentFromPhone ||
                    db.OutboxMessages.Any(item => item.Id == message.OutboxMessageId && item.TenantId == tenantId && item.Status == OutboxStatus.Sent)))
            .OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).Take(10)
            .Select(message => new ConversationTurnMessage(message.Id, message.CreatedAtUtc,
                message.Direction == WhatsAppMessageDirection.Inbound,
                message.Transcript != null ? ConversationInputKind.Audio : ConversationInputKind.Text,
                message.Transcript ?? message.Text!)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ConversationPriorAction>> ListPriorActionsAsync(Guid chatId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var rows = await db.Set<WhatsAppAssistantAction>().AsNoTracking().Where(action => action.TenantId == tenantId && action.ChatId == chatId)
            .OrderByDescending(action => action.DecidedAtUtc).ThenByDescending(action => action.Id).Take(10)
            .Select(action => new { action.Kind, action.CaseId, action.DefinitionId, action.DecidedAtUtc }).ToListAsync(ct);
        var prior = new List<ConversationPriorAction>(rows.Count);
        foreach (var row in rows)
            if (Enum.TryParse<ConversationActionKind>(row.Kind, out var kind) && Enum.IsDefined(kind))
                prior.Add(new(kind, row.CaseId, row.DefinitionId, row.DecidedAtUtc));
        return prior;
    }

    public async Task<IReadOnlySet<Guid>> ListDeclinedFormsAsync(Guid chatId, Guid[] definitionIds, DateTime? cutoffUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var declined = await db.Set<WhatsAppAssistantAction>().AsNoTracking()
            .Where(action => action.TenantId == tenantId && action.ChatId == chatId && action.DeclinedAtUtc != null &&
                (cutoffUtc == null || action.DeclinedAtUtc > cutoffUtc) && action.DefinitionId != null && definitionIds.Contains(action.DefinitionId.Value))
            .Select(action => action.DefinitionId!.Value).Distinct().ToListAsync(ct);
        return declined.ToHashSet();
    }
}
