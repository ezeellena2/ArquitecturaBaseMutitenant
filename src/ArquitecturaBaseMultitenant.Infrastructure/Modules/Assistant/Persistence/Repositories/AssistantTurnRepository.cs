using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using System.Globalization;
using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

/// <summary>Lee y guarda el turno y sus mensajes en el almacén del acceso que inició la conversación.</summary>
internal sealed class AssistantTurnRepository(ApplicationDbContext db, IEnumerable<AssistantTurnStore> stores,
    IAssistantAttachmentRepository attachments, ITenantContext tenant, AssistantReportTitleBuilder reportTitles, IStructuredAuthoring authoring) : IAssistantTurnRepository
{
    private AssistantTurnStore Store(Access access) => stores.Single(store => store.Handles(access));
    private async Task<T?> ReloadAsync<T>(T? row, CancellationToken ct) where T : class
    {
        if (row is not null && db.Entry(row).State == EntityState.Unchanged) await db.Entry(row).ReloadAsync(ct);
        return row;
    }
    public async Task<AssistantChannelQuestionRow?> FindChannelQuestionAsync(Guid owner, Guid turnId, CancellationToken ct)
    {
        if (tenant.TenantId is not { } organization) return null;
        var row = await (from turn in db.Set<AssistantTurn>().AsNoTracking()
                         join message in db.Set<AssistantMessage>().AsNoTracking()
                             on new { turn.TenantId, Id = turn.UserMessageId } equals new { message.TenantId, message.Id }
                         where turn.TenantId == organization && turn.Id == turnId && db.Set<AssistantConversation>().Any(parent =>
                             parent.TenantId == organization && parent.Id == turn.ConversationId && parent.OwnerUserId == owner)
                         select new { turn.ConversationId, message.ContextJson }).SingleOrDefaultAsync(ct);
        return AssistantMessageContextStorage.TryReadChannel(row?.ContextJson) is { } origin ? new(row!.ConversationId, origin) : null;
    }

    public Task BindAttachmentsAsync(Guid owner, Access access, Guid conversationId, Guid messageId, IReadOnlyList<Guid> ids, CancellationToken ct) => attachments.BindAsync(owner, access, conversationId, messageId, ids, ct);
    /// <summary>
    /// Un turno listo para tomar: pendiente, o en curso con el lease vencido. 0064 §6: lo que selló un motor más nuevo espera a la
    /// copia que lo conoce; vencido, esta lo cierra y devuelve el cupo. <see cref="LockReadyAsync"/> repite este criterio en SQL,
    /// porque bloquea la fila con <c>FOR UPDATE SKIP LOCKED</c>.
    /// </summary>
    private static Expression<Func<AssistantTurnWork, bool>> Ready(DateTime nowUtc) => row =>
        row.ChannelId == null
            ? (row.Status == AssistantTurnStatus.Pending || row.Status == AssistantTurnStatus.Running && row.LeaseExpiresAtUtc <= nowUtc)
                && (row.EngineVersion <= AssistantTurnWork.CurrentEngineVersion || row.DeadlineAtUtc <= nowUtc)
            : (row.EngineVersion == AssistantTurnWork.ChannelEngineVersion || row.EngineVersion == AssistantTurnWork.ChannelAuthoringEngineVersion)
                && row.DeadlineAtUtc <= nowUtc
                && (row.Status == AssistantTurnStatus.Pending || row.Status == AssistantTurnStatus.Running);

    public async Task<IReadOnlyList<RecoveryPosition>> ListRescuableAsync(DateTime nowUtc, DateTime createdBeforeUtc, RecoveryPosition? after, int take, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        var ready = db.Set<AssistantTurnWork>().AsNoTracking()
            .Where(row => row.CreatedAtUtc <= createdBeforeUtc)
            .Where(Ready(nowUtc))
            .Where(row => !DispatchFunctions.HasWorkSignal(AssistantModule.TurnQueue, row.Id));
        if (after is not null)
        {
            // Primero los turnos sin aviso, luego los estacionados a la espera de cupo.
            ready = ready.Where(row => (!after.WaitingForCapacity && row.QueuedAtUtc != null)
                || ((row.QueuedAtUtc != null) == after.WaitingForCapacity
                    && (row.CreatedAtUtc > after.ReadyAtUtc
                        || (row.CreatedAtUtc == after.ReadyAtUtc && row.Id.CompareTo(after.Id) > 0))));
        }

        return await ready.OrderBy(row => row.QueuedAtUtc != null)
            .ThenBy(row => row.CreatedAtUtc).ThenBy(row => row.Id).Take(take)
            .Select(row => new RecoveryPosition(row.Id, row.CreatedAtUtc, row.QueuedAtUtc != null))
            .ToArrayAsync(ct);
    }

    public Task<bool> IsReadyAsync(Guid turnId, DateTime nowUtc, CancellationToken ct) =>
        db.Set<AssistantTurnWork>().AsNoTracking()
            .Where(row => row.Id == turnId)
            .Where(Ready(nowUtc))
            .AnyAsync(ct);

    public Task<DateTime?> FindLiveLeaseExpiryAsync(Guid turnId, DateTime nowUtc, CancellationToken ct) =>
        db.Set<AssistantTurnWork>().AsNoTracking()
            .Where(row => row.Id == turnId && row.ChannelId == null && row.Status == AssistantTurnStatus.Running
                && row.LeaseExpiresAtUtc > nowUtc)
            .Select(row => row.LeaseExpiresAtUtc)
            .FirstOrDefaultAsync(ct);

    public async Task<AssistantTurnWork?> LockReadyAsync(Guid turnId, DateTime nowUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        // El mismo criterio que Ready, en SQL para bloquear la fila.
        return await db.Set<AssistantTurnWork>().FromSqlInterpolated($"""
            SELECT * FROM platform."AssistantTurnWorks"
            WHERE "Id" = {turnId}
              AND "ChannelId" IS NULL
              AND ("Status" = 'Pending' OR ("Status" = 'Running' AND "LeaseExpiresAtUtc" <= {nowUtc}))
              AND ("EngineVersion" <= {AssistantTurnWork.CurrentEngineVersion} OR "DeadlineAtUtc" <= {nowUtc})
            FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(ct);
    }

    /// <summary>
    /// KAN-708: corren las que están <c>Running</c> con el lease vivo (una copia caída deja de contar al vencer); esperan antes
    /// las pendientes más viejas, por llegada. Los locks (el de la organización y, con la clave de Plataforma, el global) se
    /// toman ordenados, así dos reservas nunca se cruzan. Las consultas salen del índice parcial de las abiertas.
    /// </summary>
    public async Task<AssistantTurnLoad> CountPlacesAsync(AssistantTurnWork turn, DateTime nowUtc, bool lockPlaces, CancellationToken ct)
    {
        var platformKey = turn.Funding == AssistantKeyFunding.PlatformKey;
        if (lockPlaces) await LockPlacesAsync(turn.ScopeTenantId, platformKey, ct);
        // Sin organización (Plataforma) se compara con IS NULL: un uuid nulo sin tipo no se puede comparar y no usa el índice.
        var scope = turn.ScopeTenantId ?? Guid.Empty;
        var platformScope = turn.ScopeTenantId is null;
        var organization = await db.Database.SqlQuery<PlaceCount>($"""
            SELECT count(*) FILTER (WHERE "Status" = 'Running' AND "LeaseExpiresAtUtc" > {nowUtc})::int AS "Running",
                   count(*) FILTER (WHERE "Status" = 'Pending' AND ("CreatedAtUtc", "Id") < ({turn.CreatedAtUtc}, {turn.Id}))::int AS "Ahead"
            FROM platform."AssistantTurnWorks"
            WHERE ("ScopeTenantId" = {scope} OR ({platformScope} AND "ScopeTenantId" IS NULL)) AND "ChannelId" IS NULL AND "Id" <> {turn.Id}
              AND ("Status" = 'Pending' OR "Status" = 'Running')
            """).SingleAsync(ct);
        if (!platformKey) return new(organization.Running, organization.Ahead, 0, 0);
        var funding = nameof(AssistantKeyFunding.PlatformKey);
        var key = await db.Database.SqlQuery<PlaceCount>($"""
            SELECT count(*) FILTER (WHERE "Status" = 'Running' AND "LeaseExpiresAtUtc" > {nowUtc})::int AS "Running",
                   count(*) FILTER (WHERE "Status" = 'Pending' AND "QueuedAtUtc" IS NOT NULL
                       AND ("CreatedAtUtc", "Id") < ({turn.CreatedAtUtc}, {turn.Id}))::int AS "Ahead"
            FROM platform."AssistantTurnWorks"
            WHERE "Funding" = {funding} AND "ChannelId" IS NULL AND "Id" <> {turn.Id}
              AND ("Status" = 'Pending' OR "Status" = 'Running')
            """).SingleAsync(ct);
        return new(organization.Running, organization.Ahead, key.Running, key.Ahead);
    }

    internal sealed record PlaceCount(int Running, int Ahead);

    public Task LockPlacesAsync(Guid? scopeTenantId, bool platformKey, CancellationToken ct) =>
        db.AcquireAdvisoryLocksAsync(platformKey
            ? [AssistantLockKeys.TurnPlaces(scopeTenantId), AssistantLockKeys.PlatformKeyTurnPlaces]
            : [AssistantLockKeys.TurnPlaces(scopeTenantId)], ct);

    public async Task<AssistantTurnWork?> LockNextQueuedAsync(Guid? scopeTenantId, IReadOnlyCollection<Guid> except, CancellationToken ct)
    {
        db.RequireTransaction();
        var skipped = except.ToArray();
        var scope = scopeTenantId ?? Guid.Empty;
        var platformScope = scopeTenantId is null;
        return await db.Set<AssistantTurnWork>().FromSqlInterpolated($"""
            SELECT * FROM platform."AssistantTurnWorks"
            WHERE "ChannelId" IS NULL AND "Status" = 'Pending' AND "QueuedAtUtc" IS NOT NULL
              AND ("ScopeTenantId" = {scope} OR ({platformScope} AND "ScopeTenantId" IS NULL)) AND NOT ("Id" = ANY({skipped}))
            ORDER BY "CreatedAtUtc", "Id" LIMIT 1
            FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(ct);
    }

    public async Task<AssistantTurnWork?> LockNextPlatformKeyQueuedAsync(IReadOnlyCollection<Guid> except, int organizationPlaces,
        DateTime nowUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        var skipped = except.ToArray();
        var funding = nameof(AssistantKeyFunding.PlatformKey);
        // El mismo criterio que CountPlacesAsync para su organización, más las recién despertadas, que ya van a tomar su lugar.
        return await db.Set<AssistantTurnWork>().FromSqlInterpolated($"""
            SELECT * FROM platform."AssistantTurnWorks" AS w
            WHERE w."ChannelId" IS NULL AND w."Status" = 'Pending' AND w."QueuedAtUtc" IS NOT NULL
              AND w."Funding" = {funding} AND NOT (w."Id" = ANY({skipped}))
              AND (SELECT count(*) FROM platform."AssistantTurnWorks" AS o
                   WHERE o."ScopeTenantId" IS NOT DISTINCT FROM w."ScopeTenantId" AND o."ChannelId" IS NULL AND o."Id" <> w."Id"
                     AND ((o."Status" = 'Running' AND o."LeaseExpiresAtUtc" > {nowUtc})
                       OR (o."Status" = 'Pending' AND ((o."CreatedAtUtc", o."Id") < (w."CreatedAtUtc", w."Id") OR o."Id" = ANY({skipped}))))
                  ) < {organizationPlaces}
            ORDER BY w."CreatedAtUtc", w."Id" LIMIT 1
            FOR UPDATE OF w SKIP LOCKED
            """).SingleOrDefaultAsync(ct);
    }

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


    public Task<AssistantTurnStreamRow?> ReadStreamAsync(Guid owner, Access access, Guid id, CancellationToken ct) =>
        Store(access).ReadStreamAsync(owner, access, id, ct);
    public Task<AssistantTurnTitleRow?> ReadTitleAsync(Guid owner, Access access, Guid id, CancellationToken ct) =>
        Store(access).ReadTitleAsync(owner, access, id, ct);
    public Task<bool> TurnExistsAsync(Guid owner, Access access, Guid id, CancellationToken ct) =>
        Store(access).TurnExistsAsync(owner, access, id, ct);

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
        var proposals = access == Access.Platform
            ? await AssistantMessageProposalQuery.ListPlatformAsync(db, conversationId, [.. rows.Select(row => row.Id)], ct)
            : await AssistantMessageProposalQuery.ListAsync(db, tenant.RequiredTenantId, conversationId, [.. rows.Select(row => row.Id)], authoring, ct);
        var reports = access == Access.Platform
            ? await AssistantMessageReportQuery.ListPlatformAsync(db, reportTitles, culture ?? CultureInfo.CurrentUICulture, conversationId, [.. rows.Select(row => row.Id)], ct)
            : await AssistantMessageReportQuery.ListAsync(db, reportTitles, culture ?? CultureInfo.CurrentUICulture, tenant.RequiredTenantId, conversationId, [.. rows.Select(row => row.Id)], ct);
        var audio = access == Access.Business
            ? await AssistantMessageAudioQuery.ListAsync(db, tenant.RequiredTenantId, owner, conversationId,
                [.. rows.OfType<AssistantMessage>().Where(row => row.AudioRequestId.HasValue).Select(row => row.AudioRequestId!.Value).Distinct()], ct)
            : new Dictionary<Guid, AssistantMessageAudioResponse>();
        return rows.Select(row =>
        {
            var role = Enum.Parse<AssistantMessageRole>(row.Role);
            var replyContext = role == AssistantMessageRole.Assistant ? AssistantMessageContextStorage.TryReadReply(row.ContextJson) : null;
            return new AssistantMessageResponse(row.Id, role, row.Text ?? string.Empty,
                Enum.Parse<AssistantMessageStatus>(row.Status.ToString()), row.CreatedAtUtc, row.Version, [], [], null) with
            {
                Attachments = files.Where(file => file.MessageId == row.Id).Select(file => new AssistantAttachmentSummaryResponse(file.Id, file.FileName, file.ContentType, file.Size, file.Version)).ToArray(),
                Proposal = proposals.GetValueOrDefault(row.Id),
                Report = reports.GetValueOrDefault(row.Id),
                Audio = row is AssistantMessage { AudioRequestId: { } audioId } ? audio.GetValueOrDefault(audioId) : null,
                Context = role == AssistantMessageRole.User ? AssistantMessageContextStorage.TryReadUser(row.ContextJson) : null,
                StoredSources = replyContext?.Sources,
                ChoiceQuery = replyContext?.ChoiceQuery,
                ChoiceOrigin = replyContext?.Origin,
                Selection = role == AssistantMessageRole.User ? AssistantMessageContextStorage.TryReadSelection(row.ContextJson) : null,
                Choices = replyContext?.SelectableChoices(),
            };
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
    public Guid AddMessage(Guid conversationId, Access access, string role, string status, string? text, DateTime nowUtc, IReadOnlyCollection<Guid>? subjects = null, IReadOnlyCollection<AssistantSubjectLabel>? subjectLabels = null, string? contextJson = null)
    {
        db.RequireTransaction();
        var row = Store(access).CreateMessage(conversationId, role, status, text, nowUtc);
        row.SetPrivacySubjects(subjects ?? []);
        if (subjectLabels is { Count: > 0 }) row.AddSubjectLabels(subjectLabels);
        if (!string.IsNullOrWhiteSpace(contextJson)) row.SetContext(contextJson);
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
        IReadOnlyList<AssistantSubjectLabel> subjectLabels, CancellationToken ct,
        IReadOnlyList<Guid>? memberSubjects = null, AssistantStoredSource? source = null, string? queryKey = null,
        IReadOnlyList<AssistantMessageChoiceResponse>? choices = null, System.Text.Json.JsonElement? choiceArguments = null)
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
        if (message is null) return;
        message.AddPrivacySubjects(subjects);
        if (memberSubjects is { Count: > 0 }) message.AddSubjectMembers(memberSubjects);
        message.AddSubjectLabels(subjectLabels);
        if (AssistantMessageContextStorage.MergeReply(message.ContextJson, source, queryKey, choices,
            choices is { Count: > 0 } && choiceArguments is { } args ? new AssistantChoiceOrigin(turn.UserMessageId, args) : null) is { } merged
            && !string.Equals(merged, message.ContextJson, StringComparison.Ordinal))
        {
            message.SetContext(merged);
        }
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
