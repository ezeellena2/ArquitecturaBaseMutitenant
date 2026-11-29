using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

// Each store owns its classified queries; lifecycle and privacy rules remain in the repository.
internal abstract class AssistantTurnStore
{
    public abstract bool Handles(Access access);
    public abstract Task<AssistantTurnBase?> GetAsync(Guid owner, Access access, Guid id, bool forUpdate, CancellationToken ct);
    public abstract Task<Guid?> FindActiveAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct);
    public abstract Task<AssistantConversationBase?> GetConversationAsync(Guid owner, Access access, Guid id, uint? version, CancellationToken ct);
    public abstract Task<AssistantMessageBase?> GetMessageAsync(Guid owner, Access access, Guid conversationId, Guid messageId, CancellationToken ct);
    public abstract Task<AssistantMessageBase?> GetMessageMetadataAsync(Guid owner, Access access, IAssistantTurn turn, CancellationToken ct);
    public abstract Task<AssistantMessageBase[]> ListMessagesAsync(Guid owner, Access access, Guid conversationId, IReadOnlyList<Guid>? ids, CancellationToken ct);
    public abstract Task<AssistantHistoryMessageRow[]> ListHistoryPrivacyAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct);
    public abstract Task<AssistantStoredAttachmentRow[]> ListAttachmentsAsync(Guid conversationId, CancellationToken ct);
    public abstract Task<int> CountUnboundAttachmentsAsync(Guid conversationId, IReadOnlyList<Guid> ids, CancellationToken ct);
    public abstract AssistantTurnBase CreateTurn(Guid conversationId, DateTime nowUtc);
    public abstract AssistantMessageBase CreateMessage(Guid conversationId, string role, string status, string? text, DateTime nowUtc);
    public abstract Task<AssistantDurableOperationBase?> GetBindingAsync(Guid owner, Access access, Guid id, CancellationToken ct);
    public abstract Task<AssistantTurnBase?> GetBindingTurnAsync(Guid bindingId, Guid conversationId, CancellationToken ct);
    public abstract Task<Guid[]> ListTurnIdsAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct);
}

/// <summary>
/// Las lecturas iguales en la organización y en Plataforma. Las arma sobre las consultas de cada lado: <c>Turns</c> y
/// <c>Messages</c> llevan el esquema, el dueño y, en la organización, el tenant y el acceso.
/// </summary>
internal abstract class AssistantTurnStore<TTurn, TMessage>(ApplicationDbContext db) : AssistantTurnStore
    where TTurn : AssistantTurnBase
    where TMessage : AssistantMessageBase
{
    protected ApplicationDbContext Db { get; } = db;
    protected abstract IQueryable<TTurn> Turns(Guid owner, Access access);
    protected abstract IQueryable<TMessage> Messages(Guid owner, Access access, Guid conversationId);
    public override async Task<AssistantTurnBase?> GetAsync(Guid owner, Access access, Guid id, bool forUpdate, CancellationToken ct) => await (forUpdate ? Turns(owner, access) : Turns(owner, access).AsNoTracking()).SingleOrDefaultAsync(row => row.Id == id, ct);
    public override Task<Guid?> FindActiveAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) =>
        Turns(owner, access).AsNoTracking().Where(row => row.ConversationId == conversationId && Db.Set<AssistantTurnWork>().Any(work => work.Id == row.Id && (work.Status == AssistantTurnStatus.Pending || work.Status == AssistantTurnStatus.Running))).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
    public override async Task<AssistantMessageBase[]> ListMessagesAsync(Guid owner, Access access, Guid conversationId, IReadOnlyList<Guid>? ids, CancellationToken ct)
    {
        var query = Messages(owner, access, conversationId).AsNoTracking().Where(row => ids == null || ids.Contains(row.Id)).OrderBy(row => row.CreatedAtUtc).ThenBy(row => row.Id);
        return await query.ToArrayAsync(ct);
    }
    public override async Task<AssistantHistoryMessageRow[]> ListHistoryPrivacyAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => await Messages(owner, access, conversationId).AsNoTracking().OrderBy(row => row.CreatedAtUtc).ThenBy(row => row.Id).Select(row => new AssistantHistoryMessageRow(row.Id, row.Role, row.PrivacySubjectsKnown, row.SubjectUserIds,
        AssistantKnownMessages.Roles.Contains(row.Role) && AssistantKnownMessages.Statuses.Contains(row.Status))).ToArrayAsync(ct);
    public override Task<Guid[]> ListTurnIdsAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => Turns(owner, access).Where(row => row.ConversationId == conversationId).Select(row => row.Id).ToArrayAsync(ct);
}

internal sealed record AssistantStoredAttachmentRow(Guid Id, Guid? MessageId, string FileName, string ContentType, long Size, uint Version);
