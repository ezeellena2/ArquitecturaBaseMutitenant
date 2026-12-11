using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class PlatformWhatsAppChatRepository(ApplicationDbContext context) : IPlatformWhatsAppChatRepository
{
    public Task LockAsync(Guid channelId, string waId, CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync(["module:whatsapp:platform-chat:" + channelId.ToString("N") + ":" + waId], ct);

    public Task LockOperatorsAsync(CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.PlatformOperators], ct);

    public Task<PlatformWhatsAppChat?> GetAsync(Guid channelId, string waId, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Set<PlatformWhatsAppChat>().SingleOrDefaultAsync(value => value.ChannelId == channelId && value.WaId == waId, ct);
    }

    public async Task<PlatformWhatsAppChat?> GetForUpdateAsync(Guid id, uint? expectedVersion, CancellationToken ct)
    {
        context.RequireTransaction();
        return await WhatsAppChatForUpdate.SingleAsync(context, context.Set<PlatformWhatsAppChat>().FromSqlInterpolated($"""
            SELECT *, xmin FROM platform."PlatformWhatsAppChats" WHERE "Id" = {id} FOR UPDATE
            """), expectedVersion, ct);
    }

    public Task<bool> HasInboundAsync(string wamid, CancellationToken ct) =>
        context.Set<PlatformWhatsAppChatMessage>().AnyAsync(value => value.Wamid == wamid, ct);

    public Task<bool> HasOperatorTemplateSinceAsync(Guid chatId, DateTime sinceUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Set<PlatformWhatsAppChatMessage>().AsNoTracking().AnyAsync(value => value.ChatId == chatId
            && value.Direction == WhatsAppMessageDirection.Outbound && value.Kind == WhatsAppChatMessageKind.Template
            && value.AuthorUserId != null && value.Status != WhatsAppChatMessageStatus.Failed && value.CreatedAtUtc > sinceUtc, ct);
    }

    public Task<PlatformWhatsAppChatMessage?> GetOutboundAsync(Guid outboxMessageId, CancellationToken ct)
    {
        context.RequireTransaction();
        return Outbound(outboxMessageId).SingleOrDefaultAsync(ct);
    }

    public Task<PlatformWhatsAppChatMessage?> GetAudioForCaptionAsync(Guid outboxMessageId, CancellationToken ct)
    {
        context.RequireTransaction();
        return WhatsAppChatForUpdate.MessageByAuthorAsync(Outbound(outboxMessageId),
            (author, token) => context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.Account(author)], token), ct);
    }

    private IQueryable<PlatformWhatsAppChatMessage> Outbound(Guid outboxMessageId) =>
        context.Set<PlatformWhatsAppChatMessage>().Where(message => message.OutboxMessageId == outboxMessageId);

    public async Task<IReadOnlyList<PlatformWhatsAppChatMessage>> ListOutboundByOutboxIdsAsync(IReadOnlyCollection<Guid> outboxMessageIds,
        CancellationToken ct)
    {
        if (outboxMessageIds.Count == 0) return [];
        var ids = outboxMessageIds.ToArray();
        return await context.Set<PlatformWhatsAppChatMessage>()
            .Where(value => value.OutboxMessageId != null && ids.Contains(value.OutboxMessageId.Value))
            .ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<PlatformWhatsAppChat>> ListTakenByAsync(Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        return await context.Set<PlatformWhatsAppChat>().Where(value => value.AssigneeUserId == userId).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<PlatformWhatsAppChatMessage>> ListAuthoredByAsync(Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        return await context.Set<PlatformWhatsAppChatMessage>()
            .Where(value => value.AuthorUserId == userId || value.ReviewedByUserId == userId).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<PlatformWhatsAppChat>> ListByTeamAsync(Guid teamId, CancellationToken ct)
    {
        context.RequireTransaction();
        return await context.Set<PlatformWhatsAppChat>().Where(value => value.TeamId == teamId).ToArrayAsync(ct);
    }

    public Task<PlatformWhatsAppChatMessage?> GetMessageAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Set<PlatformWhatsAppChatMessage>().SingleOrDefaultAsync(value => value.ChatId == chatId && value.Id == messageId, ct);
    }

    public void Add(PlatformWhatsAppChat chat) { context.RequireTransaction(); context.Set<PlatformWhatsAppChat>().Add(chat); }
    public void Add(PlatformWhatsAppChatMessage message) { context.RequireTransaction(); context.Set<PlatformWhatsAppChatMessage>().Add(message); }
}
