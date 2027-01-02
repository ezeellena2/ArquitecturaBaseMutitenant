using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppAssistantTurnReader(ApplicationDbContext db, ITenantContext tenant, IStructuredFormSource forms,
    IWhatsAppChatRetentionPolicy retention, TimeProvider clock) : IWhatsAppAssistantTurnReader
{
    public async Task<string?> FindLatestInboundWamidAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var latest = await db.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(message => message.TenantId == tenantId && message.ChatId == chatId && message.Direction == WhatsAppMessageDirection.Inbound)
            .OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id)
            .Select(message => new { message.Id, message.Wamid }).FirstOrDefaultAsync(ct);
        return latest?.Id == messageId ? latest.Wamid : null;
    }

    public async Task<WhatsAppAssistantDraftResponse?> FindDraftAsync(WhatsAppInbox inbox, Guid chatId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var cutoffUtc = await retention.CutoffUtcAsync(false, clock.GetUtcNow().UtcDateTime, ct);
        var draft = await (from chat in db.Set<WhatsAppChat>().AsNoTracking()
                           where chat.TenantId == tenantId && chat.Id == chatId && chat.Inbox == inbox && chat.AttentionMode == WhatsAppAttentionMode.Person
                           from action in db.Set<WhatsAppAssistantAction>().AsNoTracking()
                           where action.TenantId == tenantId && action.ChatId == chat.Id && action.Id == chat.AssistantDraftActionId &&
                               action.DecidedAtUtc > cutoffUtc && action.State == WhatsAppAssistantActionState.Suggested
                           select new { action.TurnId, action.Details }).SingleOrDefaultAsync(ct);
        return draft is not null && WhatsAppAssistantActionDetails.Read(draft.Details)?.Text is { } text ? new(draft.TurnId, text) : null;
    }

    public Task<IReadOnlyList<ConversationTurnMessage>> ListHistoryAsync(Guid chatId, Guid triggerMessageId, DateTime sinceUtc, CancellationToken ct) =>
        ListHistoryAsync(chatId, triggerMessageId, sinceUtc, null, ct);

    public async Task<IReadOnlyList<ConversationTurnMessage>> ListHistoryUntilAsync(Guid chatId, Guid triggerMessageId, DateTime sinceUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var untilUtc = await db.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(message => message.TenantId == tenantId && message.ChatId == chatId && message.Id == triggerMessageId)
            .Select(message => (DateTime?)message.CreatedAtUtc).SingleOrDefaultAsync(ct);
        return untilUtc is null ? [] : await ListHistoryAsync(chatId, triggerMessageId, sinceUtc, untilUtc, ct);
    }

    private async Task<IReadOnlyList<ConversationTurnMessage>> ListHistoryAsync(Guid chatId, Guid triggerMessageId, DateTime sinceUtc, DateTime? untilUtc,
        CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return await db.Set<WhatsAppChatMessage>().AsNoTracking().Where(message => message.TenantId == tenantId && message.ChatId == chatId &&
                message.CreatedAtUtc > sinceUtc && (untilUtc == null || message.CreatedAtUtc <= untilUtc) &&
                (message.Kind == WhatsAppChatMessageKind.Text && message.Text != null || message.Transcript != null) &&
                (message.Direction == WhatsAppMessageDirection.Inbound || message.SentFromPhone ||
                    db.OutboxMessages.Any(item => item.Id == message.OutboxMessageId && item.TenantId == tenantId && item.Status == OutboxStatus.Sent)))
            .OrderByDescending(message => message.CreatedAtUtc)
            .ThenByDescending(message => message.Id == triggerMessageId).ThenByDescending(message => message.Id).Take(10)
            .Select(message => new ConversationTurnMessage(message.Id, message.CreatedAtUtc,
                message.Direction == WhatsAppMessageDirection.Inbound,
                message.Transcript != null ? ConversationInputKind.Audio : ConversationInputKind.Text,
                message.Transcript ?? message.Text!)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppInboundRow>> ListInboundAsync(Guid chatId, DateTime sinceUtc, int take, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return await db.Set<WhatsAppChatMessage>().AsNoTracking().Where(message => message.TenantId == tenantId && message.ChatId == chatId
                && message.CreatedAtUtc >= sinceUtc && message.Direction == WhatsAppMessageDirection.Inbound)
            .OrderBy(message => message.CreatedAtUtc).ThenBy(message => message.Id).Take(take)
            .Select(message => new WhatsAppInboundRow(message.Id, message.CreatedAtUtc, message.Transcript != null,
                message.Transcript ?? (message.Kind == WhatsAppChatMessageKind.Text ? message.Text : null))).ToListAsync(ct);
    }

    public Task<bool> HasPersonReplySinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<WhatsAppChatMessage>().AsNoTracking().AnyAsync(message => message.TenantId == tenantId && message.ChatId == chatId
            && message.CreatedAtUtc >= sinceUtc && message.Direction == WhatsAppMessageDirection.Outbound
            && message.Status != WhatsAppChatMessageStatus.Failed && (message.AuthorUserId != null || message.SentFromPhone), ct);
    }

    public Task<bool> HasHandoffSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<WhatsAppChatModeChange>().AsNoTracking().AnyAsync(change => change.TenantId == tenantId && change.ChatId == chatId
            && change.ChangedAtUtc >= sinceUtc && change.Reason == WhatsAppChatModeChangeReason.Handoff, ct);
    }

    public async Task<IReadOnlyList<ConversationPriorAction>> ListPriorActionsAsync(Guid chatId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var rows = await db.Set<WhatsAppAssistantAction>().AsNoTracking().Where(action => action.TenantId == tenantId && action.ChatId == chatId
                && action.State == WhatsAppAssistantActionState.Applied && !WhatsAppPersonActionKind.All.Contains(action.Kind))
            .OrderByDescending(action => action.DecidedAtUtc).ThenByDescending(action => action.Id).Take(10)
            .Select(action => new { action.Kind, action.CaseId, action.DefinitionId, action.DecidedAtUtc }).ToListAsync(ct);
        var prior = new List<ConversationPriorAction>(rows.Count);
        foreach (var row in rows)
            if (Enum.TryParse<ConversationActionKind>(row.Kind, out var kind) && Enum.IsDefined(kind))
                prior.Add(new(kind, row.CaseId, row.DefinitionId, row.DecidedAtUtc));
        return prior;
    }

    public async Task<IReadOnlyList<WhatsAppFormSuggestionResponse>> ListFormSuggestionsAsync(WhatsAppInbox inbox, Guid chatId, string kind,
        DateTime sinceUtc, CancellationToken ct, bool includeAssistant = false, bool includeDocuments = false)
    {
        var tenantId = tenant.RequiredTenantId;
        var current = db.Set<WhatsAppAssistantAction>().AsNoTracking().Where(action => action.TenantId == tenantId && action.ChatId == chatId);
        // Lo que hizo el Asistente de la persona no es una decisión del bot sobre este chat.
        var decisions = current.Where(action => action.State == WhatsAppAssistantActionState.Applied && !WhatsAppPersonActionKind.All.Contains(action.Kind));
        var scoped = from chat in db.Set<WhatsAppChat>().AsNoTracking()
                     where chat.TenantId == tenantId && chat.Inbox == inbox && chat.Id == chatId
                     join action in current on chat.Id equals action.ChatId
                     where (action.Kind == kind || includeAssistant && action.Kind == WhatsAppFormSuggestionKind.Assistant
                         || includeDocuments && action.Kind == WhatsAppFormSuggestionKind.DocumentOperator)
                         && action.State == WhatsAppAssistantActionState.Suggested && action.ConsolidatedAtUtc == null
                         && action.DefinitionId != null && action.DecidedAtUtc > sinceUtc && action.Details != null
                         && (kind != WhatsAppFormSuggestionKind.Operator || chat.TakenAtUtc == null || action.DecidedAtUtc >= chat.TakenAtUtc)
                         && (action.Kind != WhatsAppFormSuggestionKind.Assistant || !decisions.Any(decision => decision.DecidedAtUtc > action.DecidedAtUtc))
                     orderby action.DecidedAtUtc descending, action.Id descending
                     select new { action.Id, action.DefinitionId, action.Details, chat.ChannelId };
        var rows = await scoped.Take(StructuredRecordSuggestionLimits.PerRecord).ToArrayAsync(ct);
        var visible = new List<(Guid Id, Guid DefinitionId, WhatsAppFormSuggestionPayload Payload)>(rows.Length);
        foreach (var row in rows)
            if (WhatsAppAssistantActionDetails.Read(row.Details)?.FormSuggestion is { } payload
                && (includeDocuments || payload.SourceDocument is null))
                visible.Add((row.Id, row.DefinitionId!.Value, payload));
        if (visible.Count == 0) return [];
        var available = (await forms.ListAvailableSuggestionVersionsAsync([.. visible.Select(row => row.Payload.VersionId).Distinct()], ct)).ToArray();
        if (available.Length == 0) return [];
        var operatorPreview = kind == WhatsAppFormSuggestionKind.Operator;
        var prefillable = operatorPreview && visible.Any(row => row.Payload is { Prefill.Count: > 0, PrefillLabels: not null })
            ? await ListPrefillProfilesAsync(rows[0].ChannelId, available, ct) : [];
        return [.. visible.Where(row => available.Contains(row.Payload.VersionId)).Select(row =>
            new WhatsAppFormSuggestionResponse(row.Id, row.DefinitionId, row.Payload.VersionId, row.Payload.Name)
            {
                VersionNumber = operatorPreview ? row.Payload.VersionNumber : null,
                Prefill = prefillable.TryGetValue(row.Payload.VersionId, out var profile)
                    && (row.Payload.SourceDocument is null || profile == WhatsAppFlowLimits.DocumentProfile) ? ToPreview(row.Payload) : null,
            })];
    }

    private Task<Dictionary<Guid, string>> ListPrefillProfilesAsync(Guid channelId, Guid[] versions, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return (from channel in db.Set<WhatsAppChannel>().AsNoTracking()
                where channel.OrganizationId == tenantId && channel.Id == channelId
                join binding in db.Set<WhatsAppFlowBinding>().AsNoTracking().Where(binding => binding.TenantId == tenantId)
                    on channel.WabaId equals binding.WabaId
                where versions.Contains(binding.VersionId) && binding.State == WhatsAppFlowBindingState.Published
                    && binding.DeprecationState == null
                    && (binding.Profile == WhatsAppFlowLimits.PrefillProfile || binding.Profile == WhatsAppFlowLimits.DocumentProfile)
                select new { binding.VersionId, binding.Profile }).ToDictionaryAsync(row => row.VersionId, row => row.Profile, ct);
    }

    private static List<WhatsAppFormSuggestionPrefillResponse>? ToPreview(WhatsAppFormSuggestionPayload payload)
    {
        if (payload.PrefillLabels is not { } labels) return null;
        var preview = new List<WhatsAppFormSuggestionPrefillResponse>();
        foreach (var value in payload.Prefill)
        {
            if (!labels.TryGetValue(value.FieldId, out var label)) continue;
            var presented = new WhatsAppFormSuggestionValueResponse(value.Text,
                value.Number is { } number ? VersionWireFormatter.FormatCanonicalDecimal(number) : null,
                value.Date, value.Bool, value.Choices is { Count: > 0 } choices ? choices[0].Label : null);
            if (presented is { Text: null, Number: null, Date: null, Bool: null, ChoiceLabel: null }) continue;
            preview.Add(new WhatsAppFormSuggestionPrefillResponse(value.FieldId, label, presented));
        }
        return preview.Count == 0 ? null : preview;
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
