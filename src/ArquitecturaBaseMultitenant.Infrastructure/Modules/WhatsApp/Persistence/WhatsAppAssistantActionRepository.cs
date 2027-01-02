using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppAssistantActionRepository(ApplicationDbContext db, ITenantContext tenant) : IWhatsAppAssistantActionRepository
{
    public void Add(WhatsAppAssistantAction action)
    {
        db.RequireTransaction();
        db.Add(action);
    }

    public Task<WhatsAppAssistantAction?> FindAsync(WhatsAppInbox inbox, Guid chatId, Guid actionId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleOrDefaultAsync(action =>
            action.TenantId == tenantId && action.ChatId == chatId && action.Id == actionId &&
            db.Set<WhatsAppChat>().Any(chat => chat.TenantId == tenantId && chat.Id == action.ChatId && chat.Inbox == inbox), ct);
    }

    public async Task<WhatsAppAssistantAction?> GetDeliveryForUpdateAsync(Guid outboxMessageId, CancellationToken ct)
    {
        db.RequireTransaction();
        var rows = await db.Set<WhatsAppAssistantAction>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppAssistantActions"
            WHERE "TenantId" = {tenant.RequiredTenantId} AND "OutboxMessageId" = {outboxMessageId}
            FOR UPDATE
            """).ToListAsync(ct);
        return rows.SingleOrDefault();
    }

    public Task<Guid?> FindLatestProposalActionIdAsync(Guid chatId, CancellationToken ct) =>
        db.Set<WhatsAppAssistantAction>().AsNoTracking()
            .Where(action => action.TenantId == tenant.RequiredTenantId && action.ChatId == chatId && action.ProposalId != null)
            .OrderByDescending(action => action.DecidedAtUtc).ThenByDescending(action => action.Id)
            .Select(action => (Guid?)action.Id).FirstOrDefaultAsync(ct);

    public Task<WhatsAppAssistantAction?> FindByProposalOriginAsync(Guid turnId, Guid proposalId, CancellationToken ct)
    {
        var organization = tenant.RequiredTenantId;
        return (from message in db.Set<WhatsAppChatMessage>().AsNoTracking()
                where message.TenantId == organization && message.Id == turnId
                join action in db.Set<WhatsAppAssistantAction>().AsNoTracking()
                    on new { message.TenantId, message.ChatId, TurnId = message.Id }
                    equals new { action.TenantId, action.ChatId, action.TurnId }
                where action.ProposalId == proposalId
                select action).SingleOrDefaultAsync(ct);
    }

    public Task<WhatsAppAssistantAction?> FindByMessageAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
        db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleOrDefaultAsync(action => action.TenantId == tenant.RequiredTenantId
            && action.ChatId == chatId && action.MessageId == messageId, ct);

    public Task<WhatsAppAssistantAction?> FindLatestAsync(Guid chatId, string kind, CancellationToken ct) =>
        db.Set<WhatsAppAssistantAction>().AsNoTracking()
            .Where(action => action.TenantId == tenant.RequiredTenantId && action.ChatId == chatId && action.Kind == kind)
            .OrderByDescending(action => action.DecidedAtUtc).ThenByDescending(action => action.Id).FirstOrDefaultAsync(ct);

    public Task<WhatsAppAssistantAction?> FindPersonQuestionAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
        FindPersonRowAsync(chatId, WhatsAppPersonActionKind.Question, messageId, ct);

    public Task<WhatsAppAssistantAction?> FindPersonRowAsync(Guid chatId, string kind, Guid messageId, CancellationToken ct) =>
        db.Set<WhatsAppAssistantAction>().AsNoTracking().SingleOrDefaultAsync(action => action.TenantId == tenant.RequiredTenantId
            && action.ChatId == chatId && action.TurnId == messageId && action.Kind == kind, ct);

    public Task<WhatsAppAssistantAction?> GetPersonQuestionForUpdateAsync(Guid chatId, Guid messageId, CancellationToken ct) =>
        GetPersonRowForUpdateAsync(chatId, WhatsAppPersonActionKind.Question, messageId, ct);

    public async Task<WhatsAppAssistantAction?> GetPersonRowForUpdateAsync(Guid chatId, string kind, Guid messageId, CancellationToken ct)
    {
        db.RequireTransaction();
        return await db.Set<WhatsAppAssistantAction>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppAssistantActions"
            WHERE "TenantId" = {tenant.RequiredTenantId} AND "ChatId" = {chatId} AND "TurnId" = {messageId}
              AND "Kind" = {kind} FOR UPDATE
            """).SingleOrDefaultAsync(ct);
    }

    public Task<Guid?> FindWaitingPersonQuestionAsync(Guid chatId, DateTime sinceUtc, Guid? exceptMessageId, CancellationToken ct) =>
        db.Set<WhatsAppAssistantAction>().AsNoTracking()
            .Where(action => action.TenantId == tenant.RequiredTenantId && action.ChatId == chatId && action.DecidedAtUtc > sinceUtc
                && action.Kind == WhatsAppPersonActionKind.Question && action.ConsolidatedAtUtc == null && action.Details != null
                && (exceptMessageId == null || action.TurnId != exceptMessageId))
            .OrderBy(action => action.DecidedAtUtc).ThenBy(action => action.Id).Select(action => (Guid?)action.TurnId).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<WhatsAppAssistantAction>> ListPersonRowsAsync(Guid chatId, string kind, DateTime sinceUtc, int take,
        CancellationToken ct) =>
        await db.Set<WhatsAppAssistantAction>().AsNoTracking()
            .Where(action => action.TenantId == tenant.RequiredTenantId && action.ChatId == chatId && action.DecidedAtUtc >= sinceUtc
                && action.Kind == kind)
            .OrderByDescending(action => action.DecidedAtUtc).ThenByDescending(action => action.Id).Take(take).ToListAsync(ct);

    public Task<bool> IsSentAsync(Guid outboxMessageId, CancellationToken ct) =>
        db.OutboxMessages.AsNoTracking().AnyAsync(message => message.TenantId == tenant.RequiredTenantId && message.Id == outboxMessageId
            && message.Status == OutboxStatus.Sent, ct);

    public Task<bool> IsTerminalFailureAsync(Guid outboxMessageId, CancellationToken ct) =>
        db.OutboxMessages.AsNoTracking().AnyAsync(message => message.TenantId == tenant.RequiredTenantId && message.Id == outboxMessageId &&
            (message.Status == OutboxStatus.Uncertain || message.Status == OutboxStatus.Cancelled ||
                message.Status == OutboxStatus.Failed && message.NextAttemptAtUtc == null), ct);

    public Task<bool> HasAppliedTurnAsync(Guid chatId, Guid turnId, CancellationToken ct) =>
        db.Set<WhatsAppAssistantAction>().AsNoTracking().AnyAsync(action => action.TenantId == tenant.RequiredTenantId &&
            action.ChatId == chatId && action.TurnId == turnId && action.State == WhatsAppAssistantActionState.Applied, ct);

    public Task<bool> HasDocumentOfferAsync(Guid chatId, Guid documentId, CancellationToken ct) =>
        db.Set<WhatsAppAssistantAction>().AsNoTracking().AnyAsync(action => action.TenantId == tenant.RequiredTenantId
            && action.ChatId == chatId && action.TurnId == documentId
            && (action.Kind == WhatsAppFormSuggestionKind.DocumentOperator || action.Kind == WhatsAppFormSuggestionKind.Operator
                || action.Kind == nameof(WhatsAppDocumentActionReasonKind.DocumentProposed)), ct);

    public async Task<WhatsAppAssistantAction?> GetForUpdateAsync(Guid chatId, Guid actionId, CancellationToken ct)
    {
        db.RequireTransaction();
        var rows = await db.Set<WhatsAppAssistantAction>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppAssistantActions"
            WHERE "TenantId" = {tenant.RequiredTenantId} AND "ChatId" = {chatId} AND "Id" = {actionId}
            FOR UPDATE
            """).ToListAsync(ct);
        return rows.SingleOrDefault();
    }
}
