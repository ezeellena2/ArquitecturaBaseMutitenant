using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

internal sealed class AssistantTurnRepository(ApplicationDbContext db, IEnumerable<AssistantTurnStore> stores,
    IAssistantAttachmentRepository attachments, ITenantContext tenant, AssistantReportTitleBuilder reportTitles) : IAssistantTurnRepository
{
    private AssistantTurnStore Store(Access access) => stores.Single(store => store.Handles(access));
    private async Task<T?> ReloadAsync<T>(T? row, CancellationToken ct) where T : class
    {
        if (row is not null && db.Entry(row).State == EntityState.Unchanged) await db.Entry(row).ReloadAsync(ct);
        return row;
    }
    public Task BindAttachmentsAsync(Guid owner, Access access, Guid conversationId, Guid messageId, IReadOnlyList<Guid> ids, CancellationToken ct) => attachments.BindAsync(owner, access, conversationId, messageId, ids, ct);
    public async Task<IReadOnlyList<AssistantTurnDiscovery>> ListReadyAsync(DateTime nowUtc, CancellationToken ct) =>
        await db.Set<AssistantTurnWork>().AsNoTracking()
            .Where(row => row.Status == AssistantTurnStatus.Pending || row.Status == AssistantTurnStatus.Running && row.LeaseExpiresAtUtc <= nowUtc)
            // 0064 §6: lo que selló un motor más nuevo espera a la copia que lo conoce; vencido, esta lo cierra y devuelve el cupo.
            .Where(row => row.EngineVersion <= AssistantTurnWork.CurrentEngineVersion || row.DeadlineAtUtc <= nowUtc)
            .OrderBy(row => row.CreatedAtUtc).ThenBy(row => row.Id).Take(AssistantTechnicalLimits.TurnsPerCopy)
            .Select(row => new AssistantTurnDiscovery(row.Id, new ExecutionActor(row.OwnerUserId, row.Access, row.ScopeTenantId, row.Culture, row.TimeZoneId)
            { TenantKind = row.TenantKind, SessionStartedAtUtc = row.SessionStartedAtUtc }, row.EngineVersion <= AssistantTurnWork.CurrentEngineVersion, row.TraceParent, null)).ToArrayAsync(ct);

    public async Task<IReadOnlyList<AssistantTurnDiscovery>> ReserveReadyAsync(DateTime nowUtc, TimeSpan leaseDuration, CancellationToken ct)
    {
        db.RequireTransaction();
        var rows = await db.Set<AssistantTurnWork>().FromSqlInterpolated($"""
            SELECT * FROM platform."AssistantTurnWorks"
            WHERE ("Status" = 'Pending' OR ("Status" = 'Running' AND "LeaseExpiresAtUtc" <= {nowUtc}))
              AND ("EngineVersion" <= {AssistantTurnWork.CurrentEngineVersion} OR "DeadlineAtUtc" <= {nowUtc})
            ORDER BY "CreatedAtUtc", "Id"
            LIMIT {AssistantTechnicalLimits.TurnsPerCopy}
            FOR UPDATE SKIP LOCKED
            """).ToArrayAsync(ct);
        if (rows.Length == 0) return [];
        // Sin ReloadAsync: el scope del descubrimiento es nuevo y su lectura previa (ListReadyAsync) va sin tracking, así que esta
        // lectura con lock es la primera que materializa las filas y ya trae la versión que quedó al tomarlo. La fila no tiene xmin.
        var reserved = new List<AssistantTurnDiscovery>(rows.Length);
        foreach (var row in rows)
        {
            var lease = Guid.NewGuid();
            if (row.Claim(lease, nowUtc, leaseDuration))
                reserved.Add(ToDiscovery(row, lease));
        }
        return reserved;
    }

    public Task<bool> IsReadyAsync(Guid turnId, DateTime nowUtc, CancellationToken ct) =>
        db.Set<AssistantTurnWork>().AsNoTracking()
            .Where(row => row.Id == turnId)
            .Where(row => row.Status == AssistantTurnStatus.Pending || row.Status == AssistantTurnStatus.Running && row.LeaseExpiresAtUtc <= nowUtc)
            .Where(row => row.EngineVersion <= AssistantTurnWork.CurrentEngineVersion || row.DeadlineAtUtc <= nowUtc)
            .AnyAsync(ct);

    public async Task<AssistantTurnDiscovery?> ReserveAsync(Guid turnId, DateTime nowUtc, TimeSpan leaseDuration, CancellationToken ct)
    {
        db.RequireTransaction();
        var row = await db.Set<AssistantTurnWork>().FromSqlInterpolated($"""
            SELECT * FROM platform."AssistantTurnWorks"
            WHERE "Id" = {turnId}
              AND ("Status" = 'Pending' OR ("Status" = 'Running' AND "LeaseExpiresAtUtc" <= {nowUtc}))
              AND ("EngineVersion" <= {AssistantTurnWork.CurrentEngineVersion} OR "DeadlineAtUtc" <= {nowUtc})
            FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(ct);
        if (row is null) return null;
        var lease = Guid.NewGuid();
        return row.Claim(lease, nowUtc, leaseDuration) ? ToDiscovery(row, lease) : null;
    }

    private static AssistantTurnDiscovery ToDiscovery(AssistantTurnWork row, Guid? leaseId = null) =>
        new(row.Id, new ExecutionActor(row.OwnerUserId, row.Access, row.ScopeTenantId, row.Culture, row.TimeZoneId)
        { TenantKind = row.TenantKind, SessionStartedAtUtc = row.SessionStartedAtUtc },
            row.EngineVersion <= AssistantTurnWork.CurrentEngineVersion, row.TraceParent, leaseId);

    public async Task<AssistantTurnWork?> GetWorkAsync(Guid id, bool forUpdate, CancellationToken ct)
    {
        if (!forUpdate) return await db.Set<AssistantTurnWork>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct);
        db.RequireTransaction();
        var row = await db.Set<AssistantTurnWork>().FromSqlInterpolated($"""
            SELECT * FROM platform."AssistantTurnWorks" WHERE "Id" = {id} FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        if (row is not null && db.Entry(row).State == EntityState.Unchanged) await db.Entry(row).ReloadAsync(ct);
        return row;
    }


    public async Task<IAssistantTurn?> GetAsync(Guid owner, Access access, Guid id, bool forUpdate, CancellationToken ct)
    {
        var row = await Store(access).GetAsync(owner, access, id, forUpdate, ct);
        if (forUpdate) return await ReloadAsync(row, ct);
        return row;
    }
    public Task<Guid?> FindActiveAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => Store(access).FindActiveAsync(owner, access, conversationId, ct);
    public async Task<IAssistantConversation?> GetConversationAsync(Guid owner, Access access, Guid id, uint? version, CancellationToken ct)
    {
        var row = await ReloadAsync(await Store(access).GetConversationAsync(owner, access, id, version, ct), ct);
        // El contexto puede haber seguido la navegación antes de tomar el lock.
        // Recargar main no refresca su fila técnica de actividad.
        if (row is AssistantConversation local) await ReloadAsync(local.Activity, ct);
        else if (row is PlatformAssistantConversation global) await ReloadAsync(global.Activity, ct);
        return row;
    }
    public async Task<IReadOnlyList<AssistantHistoryMessageRow>> ListHistoryPrivacyAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct) => await Store(access).ListHistoryPrivacyAsync(owner, access, conversationId, ct);
    public async Task<IReadOnlyList<AssistantMessageResponse>> ListMessagesAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct, IReadOnlyList<Guid>? messageIds = null,
        CultureInfo? culture = null)
    {
        var store = Store(access);
        var rows = await store.ListMessagesAsync(owner, access, conversationId, messageIds, ct);
        var files = await store.ListAttachmentsAsync(conversationId, ct);
        // ADR 0068 §8: el mensaje del SSE trae su propuesta, con su estado guardado.
        var proposals = access == Access.Platform ? new Dictionary<Guid, AssistantMessageProposalResponse>()
            : await AssistantMessageProposalQuery.ListAsync(db, tenant.RequiredTenantId, conversationId, [.. rows.Select(row => row.Id)], ct);
        var reports = access == Access.Platform ? new Dictionary<Guid, AssistantMessageReportResponse>()
            : await AssistantMessageReportQuery.ListAsync(db, reportTitles, culture ?? CultureInfo.CurrentUICulture, tenant.RequiredTenantId, conversationId, [.. rows.Select(row => row.Id)], ct);
        return rows.Select(row => new AssistantMessageResponse(row.Id, Enum.Parse<AssistantMessageRole>(row.Role), row.Text ?? string.Empty,
            Enum.Parse<AssistantMessageStatus>(row.Status.ToString()), row.CreatedAtUtc, row.Version, [], [], null) with
        {
            Attachments = files.Where(file => file.MessageId == row.Id).Select(file => new AssistantAttachmentSummaryResponse(file.Id, file.FileName, file.ContentType, file.Size, file.Version)).ToArray(),
            Proposal = proposals.GetValueOrDefault(row.Id),
            Report = reports.GetValueOrDefault(row.Id),
        }).ToArray();
    }
    public async Task<bool> ValidateAttachmentsAsync(Guid owner, Access access, Guid conversationId, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return true;
        if (await GetConversationAsync(owner, access, conversationId, null, ct) is null) return false;
        return await Store(access).CountUnboundAttachmentsAsync(conversationId, ids, ct) == ids.Count;
    }
    public IAssistantTurn Add(Guid conversationId, Access access, DateTime nowUtc)
    {
        db.RequireTransaction();
        var row = Store(access).CreateTurn(conversationId, nowUtc);
        db.Add(row);
        return row;
    }
    public Guid AddMessage(Guid conversationId, Access access, string role, string status, string? text, DateTime nowUtc, IReadOnlyCollection<Guid>? subjects = null, IReadOnlyCollection<AssistantSubjectLabel>? subjectLabels = null)
    {
        db.RequireTransaction();
        var row = Store(access).CreateMessage(conversationId, role, status, text, nowUtc);
        row.SetPrivacySubjects(subjects ?? []);
        if (subjectLabels is { Count: > 0 }) row.AddSubjectLabels(subjectLabels);
        db.Add(row);
        return row.Id;
    }
    public void Add(AssistantTurnWork work)
    {
        db.RequireTransaction();
        // 0064 §11: la traza de quien pide el turno (el request del Inicio), que continúa el worker; sin una, nada.
        if (AssistantTracing.Current() is { } trace) work.RecordTrace(trace);
        db.Add(work);
    }
    public void Touch(IAssistantConversation conversation, DateTime nowUtc)
    {
        conversation.Touch(nowUtc);
        db.Entry(conversation).State = EntityState.Modified;
    }
    public void TouchActivity(IAssistantConversation conversation, DateTime nowUtc) => conversation.Touch(nowUtc);
    public async Task CheckpointMessageAsync(Guid owner, Access access, IAssistantTurn turn, string? text, string? status, CancellationToken ct)
    {
        db.RequireTransaction();
        var row = await ReloadAsync(await Store(access).GetMessageAsync(owner, access, turn.ConversationId, turn.AssistantMessageId, ct), ct);
        if (row is null) return;
        if (text is not null) row.Checkpoint((row.Text ?? string.Empty) + text);
        if (status is not null) row.Finish(status);
    }
    public async Task FinishMessageStatusAsync(Guid owner, Access access, IAssistantTurn turn, string status, CancellationToken ct)
    {
        db.RequireTransaction();
        var row = await Store(access).GetMessageMetadataAsync(owner, access, turn, ct);
        if (row is null) return;
        row.Finish(status);
        db.Entry(row).Property(value => value.Status).IsModified = true;
    }
    public async Task AddSubjectsAsync(Guid owner, Access access, Guid bindingId, IReadOnlyList<Guid> subjects,
        IReadOnlyList<AssistantSubjectLabel> subjectLabels, CancellationToken ct)
    {
        db.RequireTransaction();
        await AssistantSnapshotRetentionWriter.LockIndicesAsync(db, [bindingId], ct);
        var store = Store(access);
        var row = await ReloadAsync(await store.GetBindingAsync(owner, access, bindingId, ct), ct);
        if (row?.SnapshotJson is null) return;
        row.AddSubjects(subjects);
        var turn = await store.GetBindingTurnAsync(bindingId, row.ConversationId, ct);
        if (turn is null) return;
        var message = await ReloadAsync(await store.GetMessageAsync(owner, access, row.ConversationId, turn.AssistantMessageId, ct), ct);
        message?.AddPrivacySubjects(subjects);
        message?.AddSubjectLabels(subjectLabels);
    }
    public async Task SetSnapshotAsync(Guid owner, Access access, Guid bindingId, string? snapshot, CancellationToken ct)
    {
        db.RequireTransaction();
        await AssistantSnapshotRetentionWriter.LockIndicesAsync(db, [bindingId], ct);
        var row = await ReloadAsync(await Store(access).GetBindingAsync(owner, access, bindingId, ct), ct);
        if (row?.SnapshotJson is not null) { if (snapshot is null) row.RemoveContent(); else row.SetTurnSnapshot(snapshot); }
        if (snapshot is null) await AssistantSnapshotRetentionWriter.RemoveIndicesAsync(db, [bindingId], ct);
    }
    public async Task CancelConversationAsync(Guid owner, Access access, Guid conversationId, CancellationToken ct)
    {
        db.RequireTransaction();
        foreach (var id in (await Store(access).ListTurnIdsAsync(owner, access, conversationId, ct)).OrderBy(id => id))
        {
            var work = await GetWorkAsync(id, true, ct);
            if (work is { IsTerminal: false }) work.RequestStop();
        }
    }
}
