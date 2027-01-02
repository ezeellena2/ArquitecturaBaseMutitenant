using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Readers;

/// <summary>
/// Lo que una persona ve de sus conversaciones: la lista, los mensajes y los adjuntos, en su organización o en Plataforma. También a qué
/// cuentas cita cada una, para protegerlas cuando alguna se borra.
/// </summary>
internal sealed class AssistantConversationReader(ApplicationDbContext context, ITenantContext tenant, AssistantReportTitleBuilder reportTitles,
    IStructuredAuthoring authoring, IAssistantRetentionRepository retention, TimeProvider clock) : IAssistantConversationReader
{
    // 0064 §6: una conversación con un mensaje que esta versión no sabe leer (AssistantKnownMessages) sale sin título ni
    // mensajes, su GET y su exportación son 409, no recibe un turno y se puede borrar.
    private static readonly string[] KnownRoles = AssistantKnownMessages.Roles;
    private static readonly AssistantPersistedMessageStatus[] KnownStatuses = AssistantKnownMessages.Statuses;

    // Una conversación del canal es de un día. Los dos días cubren el mensaje que la cola repite pasada la medianoche.
    private static readonly TimeSpan ChannelReplayWindow = TimeSpan.FromDays(2);
    private const int MaxChannelMessages = 40;

    public async Task<AssistantChannelConversationRow> FindChannelConversationAsync(Guid ownerUserId, LinkedPersonOrigin origin,
        DateTime sinceUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(origin);
        var organization = tenant.RequiredTenantId;
        var oldest = sinceUtc - ChannelReplayWindow;
        var role = nameof(AssistantMessageRole.User);
        var rows = await (from message in context.Set<AssistantMessage>().AsNoTracking()
                          join parent in context.Set<AssistantConversation>().AsNoTracking()
                              on new { message.TenantId, Id = message.ConversationId } equals new { parent.TenantId, parent.Id }
                          where parent.TenantId == organization && parent.OwnerUserId == ownerUserId && parent.Access == Access.Business
                              && parent.CreatedAtUtc >= oldest && message.Role == role
                          orderby message.CreatedAtUtc descending, message.Id descending
                          select new { message.Id, message.ConversationId, message.ContextJson, parent.CreatedAtUtc, parent.Version }).ToArrayAsync(ct);
        var questions = rows.Select(row => new { Row = row, Origin = AssistantMessageContextStorage.TryReadChannel(row.ContextJson) }).ToArray();
        var admitted = questions.FirstOrDefault(row => row.Origin?.MessageId == origin.MessageId && row.Origin.ChatId == origin.ChatId)?.Row;
        var turn = admitted is null ? null : await context.Set<AssistantTurn>().AsNoTracking()
            .Where(row => row.TenantId == organization && row.UserMessageId == admitted.Id).Select(row => (Guid?)row.Id).SingleOrDefaultAsync(ct);
        var latest = questions.FirstOrDefault(row => row.Origin?.ChatId == origin.ChatId && row.Row.CreatedAtUtc >= sinceUtc)?.Row;
        var open = latest is not null && questions.First(row => row.Row.ConversationId == latest.ConversationId).Row.Id == latest.Id
            && await context.Set<AssistantMessage>().CountAsync(row => row.TenantId == organization
                && row.ConversationId == latest.ConversationId, ct) < MaxChannelMessages;
        return new(open ? latest!.ConversationId : null, open ? latest!.Version : 0, turn, admitted?.ConversationId);
    }

    public async Task<AssistantConversationSummaryResponse?> FindByIdAsync(Guid ownerUserId, Access access, Guid conversationId, CancellationToken ct)
    {
        Validate(ownerUserId, access);
        // Vencida, se sigue abriendo por su enlace mientras no se borró: guardarla o escribirle desde una pestaña abierta la recupera.
        var row = await Conversations(ownerUserId, access, null, expiredUntilUtc: null).Where(value => value.Id == conversationId).SingleOrDefaultAsync(ct);
        return row is null ? null : Summary(row);
    }

    public async Task<CursorResult<AssistantConversationSummaryResponse>> ListAsync(Guid ownerUserId, Access access, AssistantConversationListRequest request, CancellationToken ct)
    {
        Validate(ownerUserId, access);
        var tenantId = access == Access.Platform ? Guid.Empty : tenant.RequiredTenantId;
        var page = await AssistantCursorPagination.ToCursorResultAsync(Conversations(ownerUserId, access, request.Saved, await ExpiredUntilUtcAsync(ct)), request.Limit ?? AssistantTechnicalLimits.QuickRows, request.Cursor,
            $"conversations:{tenantId:N}:{ownerUserId:N}:{access}:{request.Saved?.ToString() ?? "all"}", false,
            value => value.LastActivityAtUtc, value => value.Id, ct);
        return new CursorResult<AssistantConversationSummaryResponse>([.. page.Items.Select(Summary)], page.NextCursor, page.HasMore);
    }

    /// <summary>
    /// Sin guardar, una conversación deja de aparecer en la lista de su dueño a los N días sin actividad que le promete la pantalla, aunque
    /// la limpieza del día todavía no haya pasado.
    /// </summary>
    private async Task<DateTime> ExpiredUntilUtcAsync(CancellationToken ct) =>
        clock.GetUtcNow().UtcDateTime.AddDays(-await retention.RetentionDaysAsync(ct));

    private IQueryable<ConversationRow> Conversations(Guid ownerUserId, Access access, bool? saved, DateTime? expiredUntilUtc)
    {
        if (access == Access.Platform)
            return context.Set<PlatformAssistantConversation>().AsNoTracking().Where(value => value.OwnerUserId == ownerUserId
                    && (saved == null || value.IsSaved == saved)
                    && (expiredUntilUtc == null || value.IsSaved || value.Activity.LastActivityAtUtc > expiredUntilUtc))
                .Select(value => new ConversationRow
                {
                    Id = value.Id,
                    Title = value.ManualTitle ?? value.Activity.AutomaticTitle,
                    IsSaved = value.IsSaved,
                    Version = value.Version,
                    CreatedAtUtc = value.CreatedAtUtc,
                    LastActivityAtUtc = value.Activity.LastActivityAtUtc,
                    Available = !context.Set<PlatformAssistantMessage>().Any(message => message.ConversationId == value.Id
                        && (!KnownRoles.Contains(message.Role) || !KnownStatuses.Contains(message.Status))),
                });
        var tenantId = tenant.RequiredTenantId;
        return context.Set<AssistantConversation>().AsNoTracking().Where(value => value.TenantId == tenantId && value.OwnerUserId == ownerUserId && value.Access == access
                && (saved == null || value.IsSaved == saved)
                && (expiredUntilUtc == null || value.IsSaved || value.Activity.LastActivityAtUtc > expiredUntilUtc))
            .Select(value => new ConversationRow
            {
                Id = value.Id,
                Title = value.ManualTitle ?? value.Activity.AutomaticTitle,
                IsSaved = value.IsSaved,
                Version = value.Version,
                CreatedAtUtc = value.CreatedAtUtc,
                LastActivityAtUtc = value.Activity.LastActivityAtUtc,
                Available = !context.Set<AssistantMessage>().Any(message => message.TenantId == value.TenantId && message.ConversationId == value.Id
                    && (!KnownRoles.Contains(message.Role) || !KnownStatuses.Contains(message.Status))),
            });
    }

    private static AssistantConversationSummaryResponse Summary(ConversationRow row) =>
        new(row.Id, row.Available ? row.Title : null, row.IsSaved, row.Version, row.CreatedAtUtc, row.LastActivityAtUtc) { Available = row.Available };

    // Con inicializadores y no con constructor: el cursor ordena por sus propiedades después de proyectar.
    private sealed class ConversationRow
    {
        public Guid Id { get; init; }
        public string? Title { get; init; }
        public bool IsSaved { get; init; }
        public uint Version { get; init; }
        public DateTime CreatedAtUtc { get; init; }
        public DateTime LastActivityAtUtc { get; init; }
        public bool Available { get; init; }
    }

    public async Task<CursorResult<AssistantMessageResponse>> ListMessagesAsync(Guid ownerUserId, Access access, Guid conversationId, AssistantMessageListRequest request, CancellationToken ct)
    {
        Validate(ownerUserId, access);
        var tenantId = access == Access.Platform ? Guid.Empty : tenant.RequiredTenantId;
        var query = access == Access.Platform
            ? context.Set<PlatformAssistantMessage>().AsNoTracking()
                .Where(value => value.ConversationId == conversationId && context.Set<PlatformAssistantConversation>().Any(conversation => conversation.Id == value.ConversationId && conversation.OwnerUserId == ownerUserId))
                .Select(value => new { value.Id, value.Role, value.Status, value.Text, value.CreatedAtUtc, value.Version, value.PositiveFeedback, value.LinksJson, value.ContextJson, AudioRequestId = (Guid?)null })
            : context.Set<AssistantMessage>().AsNoTracking().Where(value => value.TenantId == tenantId && value.ConversationId == conversationId
                && context.Set<AssistantConversation>().Any(conversation => conversation.TenantId == value.TenantId && conversation.Id == value.ConversationId && conversation.OwnerUserId == ownerUserId && conversation.Access == access))
                .Select(value => new { value.Id, value.Role, value.Status, value.Text, value.CreatedAtUtc, value.Version, value.PositiveFeedback, value.LinksJson, value.ContextJson, value.AudioRequestId });
        var page = await AssistantCursorPagination.ToCursorResultAsync(query, request.Limit ?? 50, request.Cursor,
            $"messages:{tenantId:N}:{ownerUserId:N}:{access}:{conversationId:N}", true,
            value => value.CreatedAtUtc, value => value.Id, ct);
        var ids = page.Items.Select(row => row.Id).ToArray();
        var attachmentRows = access == Access.Platform
            ? await context.Set<PlatformAssistantAttachment>().AsNoTracking().Where(row => row.ConversationId == conversationId && row.MessageId != null && ids.Contains(row.MessageId.Value))
                .Select(row => new { MessageId = row.MessageId!.Value, row.Id, row.FileName, row.ContentType, row.Size, row.Version }).ToArrayAsync(ct)
            : await context.Set<AssistantAttachment>().AsNoTracking().Where(row => row.TenantId == tenantId && row.ConversationId == conversationId && row.MessageId != null && ids.Contains(row.MessageId.Value))
                .Select(row => new { MessageId = row.MessageId!.Value, row.Id, row.FileName, row.ContentType, row.Size, row.Version }).ToArrayAsync(ct);
        var attachments = attachmentRows.GroupBy(row => row.MessageId).ToDictionary(group => group.Key,
            group => group.Select(row => new AssistantAttachmentSummaryResponse(row.Id, row.FileName, row.ContentType, row.Size, row.Version)).ToArray());
        // ADR 0068 §8: la propuesta del turno, con su estado guardado; el GET de la propuesta calcula lo demás.
        var proposalOf = access == Access.Platform ? await AssistantMessageProposalQuery.ListPlatformAsync(context, conversationId, ids, ct)
            : await AssistantMessageProposalQuery.ListAsync(context, tenantId, conversationId, ids, authoring, ct);
        var reportOf = access == Access.Platform
            ? await AssistantMessageReportQuery.ListPlatformAsync(context, reportTitles, CultureInfo.CurrentUICulture, conversationId, ids, ct)
            : await AssistantMessageReportQuery.ListAsync(context, reportTitles, CultureInfo.CurrentUICulture, tenantId, conversationId, ids, ct);
        var audioOf = access == Access.Business
            ? await AssistantMessageAudioQuery.ListAsync(context, tenantId, ownerUserId, conversationId,
                [.. page.Items.Where(row => row.AudioRequestId.HasValue).Select(row => row.AudioRequestId!.Value).Distinct()], ct)
            : new Dictionary<Guid, AssistantMessageAudioResponse>();
        return new CursorResult<AssistantMessageResponse>([.. page.Items.Select(value =>
            MapMessage(value.Id, value.Role, value.Status.ToString(), value.Text, value.CreatedAtUtc, value.Version,
                value.PositiveFeedback, value.LinksJson, value.ContextJson, value.AudioRequestId,
                attachments, proposalOf, reportOf, audioOf))],
            page.NextCursor, page.HasMore);
    }

    private static AssistantMessageResponse MapMessage(Guid id, string roleText, string statusText, string? text,
        DateTime createdAtUtc, uint version, bool? positiveFeedback, string? linksJson, string? contextJson, Guid? audioRequestId,
        Dictionary<Guid, AssistantAttachmentSummaryResponse[]> attachments,
        IReadOnlyDictionary<Guid, AssistantMessageProposalResponse> proposalOf,
        IReadOnlyDictionary<Guid, AssistantMessageReportResponse> reportOf,
        IReadOnlyDictionary<Guid, AssistantMessageAudioResponse> audioOf)
    {
        var role = Enum.Parse<AssistantMessageRole>(roleText);
        var replyContext = role == AssistantMessageRole.Assistant ? AssistantMessageContextStorage.TryReadReply(contextJson) : null;
        return new AssistantMessageResponse(id, role, text ?? "", Enum.Parse<AssistantMessageStatus>(statusText), createdAtUtc, version,
            attachments.GetValueOrDefault(id) ?? [], linksJson is null ? [] : JsonSerializer.Deserialize<AssistantLinkResponse[]>(linksJson)!,
            positiveFeedback == null ? null : positiveFeedback.Value ? AssistantRating.Up : AssistantRating.Down,
            proposalOf.GetValueOrDefault(id), reportOf.GetValueOrDefault(id))
        {
            Audio = audioRequestId is { } audioId ? audioOf.GetValueOrDefault(audioId) : null,
            Context = role == AssistantMessageRole.User ? AssistantMessageContextStorage.TryReadUser(contextJson) : null,
            StoredSources = replyContext?.Sources,
            ChoiceQuery = replyContext?.ChoiceQuery,
            ChoiceOrigin = replyContext?.Origin,
            Selection = role == AssistantMessageRole.User ? AssistantMessageContextStorage.TryReadSelection(contextJson) : null,
            Choices = statusText == nameof(AssistantMessageStatus.Complete) ? replyContext?.SelectableChoices() : null,
        };
    }

    public Task<bool> ExistsAttachmentAsync(Guid ownerUserId, Access access, Guid conversationId, Guid attachmentId, CancellationToken ct)
    {
        Validate(ownerUserId, access);
        if (access == Access.Platform)
            return context.Set<PlatformAssistantAttachment>().AsNoTracking().AnyAsync(value => value.Id == attachmentId && value.ConversationId == conversationId
                && context.Set<PlatformAssistantConversation>().Any(conversation => conversation.Id == value.ConversationId && conversation.OwnerUserId == ownerUserId), ct);
        var tenantId = tenant.RequiredTenantId;
        return context.Set<AssistantAttachment>().AsNoTracking().AnyAsync(value => value.Id == attachmentId && value.TenantId == tenantId && value.ConversationId == conversationId
            && context.Set<AssistantConversation>().Any(conversation => conversation.TenantId == value.TenantId && conversation.Id == value.ConversationId && conversation.OwnerUserId == ownerUserId && conversation.Access == access), ct);
    }

    public async Task<Guid[]> ListConversationSubjectsAsync(Guid ownerUserId, Access access, Guid conversationId, CancellationToken ct)
    {
        Validate(ownerUserId, access);
        var rows = access == Access.Platform
            ? await context.Set<PlatformAssistantMessage>().AsNoTracking()
                .Where(m => m.ConversationId == conversationId && m.SubjectUserIds.Length > 0
                    && context.Set<PlatformAssistantConversation>().Any(c => c.Id == m.ConversationId && c.OwnerUserId == ownerUserId))
                .Select(m => m.SubjectUserIds)
                .ToArrayAsync(ct)
            : await context.Set<AssistantMessage>().AsNoTracking()
                .Where(m => m.TenantId == tenant.RequiredTenantId && m.ConversationId == conversationId && m.SubjectUserIds.Length > 0
                    && context.Set<AssistantConversation>().Any(c => c.TenantId == m.TenantId && c.Id == m.ConversationId && c.OwnerUserId == ownerUserId && c.Access == access))
                .Select(m => m.SubjectUserIds)
                .ToArrayAsync(ct);
        return rows.SelectMany(list => list).Where(id => id != Guid.Empty).Distinct().Order().ToArray();
    }

    public async Task<AssistantConversationSubjectsRow> ListConversationAllSubjectsAsync(Guid ownerUserId, Access access, Guid conversationId, CancellationToken ct)
    {
        Validate(ownerUserId, access);
        if (access == Access.Platform)
            return new(await ListConversationSubjectsAsync(ownerUserId, access, conversationId, ct), []);

        var rows = await context.Set<AssistantMessage>().AsNoTracking()
            .Where(m => m.TenantId == tenant.RequiredTenantId && m.ConversationId == conversationId
                && (m.SubjectUserIds.Length > 0 || (m.SubjectMemberIds != null && m.SubjectMemberIds.Length > 0))
                && context.Set<AssistantConversation>().Any(c => c.TenantId == m.TenantId && c.Id == m.ConversationId && c.OwnerUserId == ownerUserId && c.Access == access))
            .Select(m => new { m.SubjectUserIds, m.SubjectMemberIds })
            .ToArrayAsync(ct);
        return new(
            rows.SelectMany(row => row.SubjectUserIds).Where(id => id != Guid.Empty).Distinct().Order().ToArray(),
            rows.SelectMany(row => row.SubjectMemberIds ?? []).Where(id => id != Guid.Empty).Distinct().Order().ToArray());
    }

    public async Task<IReadOnlyDictionary<Guid, Guid[]>> ListPageSubjectsAsync(Guid ownerUserId, Access access, IReadOnlyList<Guid> conversationIds, CancellationToken ct)
    {
        var all = await ListPageAllSubjectsAsync(ownerUserId, access, conversationIds, ct);
        return all.Where(pair => pair.Value.UserIds.Length > 0).ToDictionary(pair => pair.Key, pair => pair.Value.UserIds);
    }

    public async Task<IReadOnlyDictionary<Guid, AssistantConversationSubjectsRow>> ListPageAllSubjectsAsync(Guid ownerUserId, Access access, IReadOnlyList<Guid> conversationIds, CancellationToken ct)
    {
        Validate(ownerUserId, access);
        if (conversationIds.Count == 0) return new Dictionary<Guid, AssistantConversationSubjectsRow>();
        var rows = access == Access.Platform
            ? await context.Set<PlatformAssistantMessage>().AsNoTracking()
                .Where(m => conversationIds.Contains(m.ConversationId) && m.SubjectUserIds.Length > 0
                    && context.Set<PlatformAssistantConversation>().Any(c => c.Id == m.ConversationId && c.OwnerUserId == ownerUserId))
                .Select(m => new { m.ConversationId, m.SubjectUserIds, SubjectMemberIds = (Guid[]?)null })
                .ToArrayAsync(ct)
            : await context.Set<AssistantMessage>().AsNoTracking()
                .Where(m => m.TenantId == tenant.RequiredTenantId && conversationIds.Contains(m.ConversationId)
                    && (m.SubjectUserIds.Length > 0 || (m.SubjectMemberIds != null && m.SubjectMemberIds.Length > 0))
                    && context.Set<AssistantConversation>().Any(c => c.TenantId == m.TenantId && c.Id == m.ConversationId && c.OwnerUserId == ownerUserId && c.Access == access))
                .Select(m => new { m.ConversationId, m.SubjectUserIds, m.SubjectMemberIds })
                .ToArrayAsync(ct);
        return rows.GroupBy(row => row.ConversationId).ToDictionary(
            group => group.Key,
            group => new AssistantConversationSubjectsRow(
                group.SelectMany(row => row.SubjectUserIds).Where(id => id != Guid.Empty).Distinct().Order().ToArray(),
                group.SelectMany(row => row.SubjectMemberIds ?? []).Where(id => id != Guid.Empty).Distinct().Order().ToArray()));
    }

    public async Task<IReadOnlyList<string>> ListSubjectLabelsAsync(Guid ownerUserId, Access access, Guid conversationId,
        IReadOnlyCollection<Guid> subjectIds, CancellationToken ct)
    {
        Validate(ownerUserId, access);
        if (subjectIds.Count == 0) return [];
        var wanted = subjectIds.ToHashSet();
        var payloads = access == Access.Platform
            ? await context.Set<PlatformAssistantMessage>().AsNoTracking()
                .Where(m => m.ConversationId == conversationId && m.SubjectLabelsJson != null
                    && context.Set<PlatformAssistantConversation>().Any(c => c.Id == m.ConversationId && c.OwnerUserId == ownerUserId))
                .Select(m => m.SubjectLabelsJson!)
                .ToArrayAsync(ct)
            : await context.Set<AssistantMessage>().AsNoTracking()
                .Where(m => m.TenantId == tenant.RequiredTenantId && m.ConversationId == conversationId && m.SubjectLabelsJson != null
                    && context.Set<AssistantConversation>().Any(c => c.TenantId == m.TenantId && c.Id == m.ConversationId && c.OwnerUserId == ownerUserId && c.Access == access))
                .Select(m => m.SubjectLabelsJson!)
                .ToArrayAsync(ct);
        var collected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var json in payloads)
        {
            foreach (var (subjectId, labels) in Domain.Assistant.AssistantMessageBase.ParseSubjectLabels(json))
            {
                if (!wanted.Contains(subjectId)) continue;
                foreach (var label in labels) collected.Add(label);
            }
        }
        return collected.OrderByDescending(label => label.Length).ThenBy(label => label, StringComparer.Ordinal).ToArray();
    }

    private static void Validate(Guid ownerUserId, Access access)
    {
        if (ownerUserId == Guid.Empty) throw new ArgumentException("An owner is required.", nameof(ownerUserId));
        if (!Enum.IsDefined(access)) throw new ArgumentOutOfRangeException(nameof(access));
    }
}
