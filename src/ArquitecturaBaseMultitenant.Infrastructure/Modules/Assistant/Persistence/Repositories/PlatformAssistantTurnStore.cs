using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

internal sealed class PlatformAssistantTurnStore(ApplicationDbContext db, IPlatformAssistantConversationRepository conversations, TimeProvider clock)
    : AssistantTurnStore<PlatformAssistantTurn, PlatformAssistantMessage, PlatformAssistantDurableOperation, PlatformAssistantConversation>(db, clock)
{
    public override bool Handles(Access access) => access == Access.Platform;
    protected override IQueryable<PlatformAssistantTurn> Turns(Guid owner, Access access) => Db.Set<PlatformAssistantTurn>().Where(row => Db.Set<PlatformAssistantConversation>().Any(parent => parent.Id == row.ConversationId && parent.OwnerUserId == owner));
    protected override IQueryable<PlatformAssistantMessage> Messages(Guid owner, Access access, Guid conversationId) => Db.Set<PlatformAssistantMessage>().Where(row => row.ConversationId == conversationId && Db.Set<PlatformAssistantConversation>().Any(parent => parent.Id == row.ConversationId && parent.OwnerUserId == owner));
    public override async Task<AssistantConversationBase?> GetConversationAsync(Guid owner, Access access, Guid id, uint? version, CancellationToken ct) => await conversations.GetByIdAsync(owner, id, version, ct);
    public override async Task<AssistantMessageBase?> GetMessageAsync(Guid owner, Access access, Guid conversationId, Guid messageId, CancellationToken ct) => await conversations.GetMessageAsync(owner, conversationId, messageId, null, ct);
    public override async Task<AssistantMessageBase?> GetMessageMetadataAsync(Guid owner, Access access, IAssistantTurn turn, CancellationToken ct)
    {
        var tracked = Db.Set<PlatformAssistantMessage>().Local.SingleOrDefault(value => value.Id == turn.AssistantMessageId);
        if (tracked is not null && Db.Entry(tracked).State == EntityState.Unchanged) Db.Entry(tracked).State = EntityState.Detached;
        var row = await Db.Set<PlatformAssistantMessage>().FromSqlInterpolated($"""
            SELECT m."Id", m."ConversationId", m."Role", m."Status", m."CreatedAtUtc", m."SubjectUserIds", m."PrivacySubjectsKnown", m.xmin,
              NULL::text AS "Text", NULL::boolean AS "PositiveFeedback", NULL::text AS "ToolKey",
              NULL::bigint AS "ToolDurationMilliseconds", NULL::text AS "ToolState", NULL::text AS "LinksJson", NULL::jsonb AS "ContextJson",
              NULL::uuid[] AS "SubjectMemberIds", NULL::jsonb AS "SubjectLabelsJson"
            FROM platform."PlatformAssistantMessages" m
            JOIN platform."PlatformAssistantConversations" c ON c."Id" = m."ConversationId"
            WHERE m."Id" = {turn.AssistantMessageId} AND m."ConversationId" = {turn.ConversationId} AND c."OwnerUserId" = {owner}
            """).SingleOrDefaultAsync(ct);
        return row;
    }
    public override async Task<AssistantStoredAttachmentRow[]> ListAttachmentsAsync(Guid conversationId, CancellationToken ct) => await Db.Set<PlatformAssistantAttachment>().AsNoTracking().Where(row => row.ConversationId == conversationId && row.MessageId != null).Select(row => new AssistantStoredAttachmentRow(row.Id, row.MessageId, row.FileName, row.ContentType, row.Size, row.Version)).ToArrayAsync(ct);
    public override Task<int> CountUnboundAttachmentsAsync(Guid conversationId, IReadOnlyList<Guid> ids, CancellationToken ct) => Db.Set<PlatformAssistantAttachment>().CountAsync(row => row.ConversationId == conversationId && row.MessageId == null && ids.Contains(row.Id), ct);
    public override AssistantTurnBase CreateTurn(Guid conversationId, DateTime nowUtc) => PlatformAssistantTurn.Create(conversationId, nowUtc);
    public override AssistantMessageBase CreateMessage(Guid conversationId, string role, string status, string? text, DateTime nowUtc) => PlatformAssistantMessage.Create(conversationId, role, status, text, nowUtc);
    protected override IQueryable<PlatformAssistantDurableOperation> Bindings(Guid owner, Access access) =>
        Db.Set<PlatformAssistantDurableOperation>().Where(row => row.OwnerUserId == owner);
    protected override IQueryable<PlatformAssistantConversation> Conversations(Guid owner, Access access) =>
        Db.Set<PlatformAssistantConversation>().Where(row => row.OwnerUserId == owner);
    public override async Task<AssistantTurnBase?> GetBindingTurnAsync(Guid bindingId, Guid conversationId, CancellationToken ct) => await Db.Set<PlatformAssistantTurn>().SingleOrDefaultAsync(row => row.BindingId == bindingId && row.ConversationId == conversationId, ct);
}
