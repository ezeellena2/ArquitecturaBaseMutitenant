using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

internal sealed class TenantAssistantTurnStore(ApplicationDbContext db, ITenantContext tenant, IAssistantConversationRepository conversations, TimeProvider clock)
    : AssistantTurnStore<AssistantTurn, AssistantMessage, AssistantDurableOperation, AssistantConversation>(db, clock)
{
    public override bool Handles(Access access) => access is Access.Consumer or Access.Business;
    protected override IQueryable<AssistantTurn> Turns(Guid owner, Access access) => Db.Set<AssistantTurn>().Where(row => row.TenantId == tenant.RequiredTenantId && Db.Set<AssistantConversation>().Any(parent => parent.Id == row.ConversationId && parent.OwnerUserId == owner && parent.TenantId == row.TenantId && parent.Access == access));
    protected override IQueryable<AssistantMessage> Messages(Guid owner, Access access, Guid conversationId) => Db.Set<AssistantMessage>().Where(row => row.TenantId == tenant.RequiredTenantId && row.ConversationId == conversationId && Db.Set<AssistantConversation>().Any(parent => parent.Id == row.ConversationId && parent.OwnerUserId == owner && parent.TenantId == row.TenantId && parent.Access == access));
    public override async Task<AssistantConversationBase?> GetConversationAsync(Guid owner, Access access, Guid id, uint? version, CancellationToken ct) => await conversations.GetByIdAsync(owner, access, id, version, ct);
    public override async Task<AssistantMessageBase?> GetMessageAsync(Guid owner, Access access, Guid conversationId, Guid messageId, CancellationToken ct) => await conversations.GetMessageAsync(owner, access, conversationId, messageId, null, ct);
    public override async Task<AssistantMessageBase?> GetMessageMetadataAsync(Guid owner, Access access, IAssistantTurn turn, CancellationToken ct)
    {
        var tracked = Db.Set<AssistantMessage>().Local.SingleOrDefault(value => value.Id == turn.AssistantMessageId && value.TenantId == tenant.RequiredTenantId);
        if (tracked is not null && Db.Entry(tracked).State == EntityState.Unchanged) Db.Entry(tracked).State = EntityState.Detached;
        var accessValue = access.ToString();
        // El estado se actualiza en el mensaje del asistente. Sólo un mensaje del usuario puede tener audio.
        var row = await Db.Set<AssistantMessage>().FromSqlInterpolated($"""
            SELECT m."TenantId", m."Id", m."ConversationId", m."Role", m."Status", m."CreatedAtUtc", m."SubjectUserIds", m."PrivacySubjectsKnown", m.xmin,
              NULL::uuid AS "AudioRequestId", NULL::text AS "Text", NULL::boolean AS "PositiveFeedback", NULL::text AS "ToolKey",
              NULL::bigint AS "ToolDurationMilliseconds", NULL::text AS "ToolState", NULL::text AS "LinksJson", NULL::jsonb AS "ContextJson",
              NULL::uuid[] AS "SubjectMemberIds", NULL::jsonb AS "SubjectLabelsJson"
            FROM tenant."AssistantMessages" m
            JOIN tenant."AssistantConversations" c ON c."TenantId" = m."TenantId" AND c."Id" = m."ConversationId"
            WHERE m."Id" = {turn.AssistantMessageId} AND m."ConversationId" = {turn.ConversationId}
              AND m."TenantId" = {tenant.RequiredTenantId} AND c."OwnerUserId" = {owner} AND c."Access" = {accessValue}
            """).SingleOrDefaultAsync(ct);
        return row;
    }
    public override async Task<AssistantStoredAttachmentRow[]> ListAttachmentsAsync(Guid conversationId, CancellationToken ct) => await Db.Set<AssistantAttachment>().AsNoTracking().Where(row => row.TenantId == tenant.RequiredTenantId && row.ConversationId == conversationId && row.MessageId != null).Select(row => new AssistantStoredAttachmentRow(row.Id, row.MessageId, row.FileName, row.ContentType, row.Size, row.Version)).ToArrayAsync(ct);
    public override Task<int> CountUnboundAttachmentsAsync(Guid conversationId, IReadOnlyList<Guid> ids, CancellationToken ct) => Db.Set<AssistantAttachment>().CountAsync(row => row.TenantId == tenant.RequiredTenantId && row.ConversationId == conversationId && row.MessageId == null && ids.Contains(row.Id), ct);
    public override AssistantTurnBase CreateTurn(Guid conversationId, DateTime nowUtc) => AssistantTurn.Create(conversationId, nowUtc);
    public override AssistantMessageBase CreateMessage(Guid conversationId, string role, string status, string? text, DateTime nowUtc) => AssistantMessage.Create(conversationId, role, status, text, nowUtc);
    protected override IQueryable<AssistantDurableOperation> Bindings(Guid owner, Access access) =>
        Db.Set<AssistantDurableOperation>().Where(row => row.OwnerUserId == owner && row.Access == access && row.TenantId == tenant.RequiredTenantId);
    protected override IQueryable<AssistantConversation> Conversations(Guid owner, Access access) =>
        Db.Set<AssistantConversation>().Where(row => row.OwnerUserId == owner && row.Access == access && row.TenantId == tenant.RequiredTenantId);
    public override async Task<AssistantTurnBase?> GetBindingTurnAsync(Guid bindingId, Guid conversationId, CancellationToken ct) => await Db.Set<AssistantTurn>().SingleOrDefaultAsync(row => row.BindingId == bindingId && row.ConversationId == conversationId && row.TenantId == tenant.RequiredTenantId, ct);
}
