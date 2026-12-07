using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma <see cref="FormDetailResponse"/> resolviendo en bloque nombres de autoría, permisos de quien consulta y disponibilidad de un
/// número conectado en el canal estructurado (E14, B3), y los nombres de los filtros por destinatario de las preguntas (E16).
/// </summary>
internal sealed class FormDetailBuilder(IStructuredFormChannel channel, IUserDisplayNameReader names,
    IPermissionService permissions, ICurrentUser user, FormRecipientFilterPolicy recipientFilters)
{
    public async Task<FormDetailResponse> BuildAsync(FormStoredDetailRow row, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(row);
        var draft = FormDraft.FromJson(row.DraftJson);

        var actorIds = new HashSet<Guid>();
        if (row.ModifiedBy is { } modifierId) actorIds.Add(modifierId);
        if (row.Publication?.RequestedByUserId is { } requesterId) actorIds.Add(requesterId);
        var resolvedNames = actorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await names.FindAsync([.. actorIds], ct);

        var granted = user.UserId is { } me ? await permissions.GetOrganizationPermissionsAsync(me, ct) : [];
        var canManage = granted.Contains(Permissions.Forms.Manage, StringComparer.Ordinal);
        var canPublish = granted.Contains(Permissions.Forms.Publish, StringComparer.Ordinal);
        var hasConnectedNumber = channel.IsAvailable && await channel.HasConnectedNumberAsync(ct);

        var activeVersion = row.ActiveVersion is null
            ? null
            : new FormActiveVersionResponse(row.ActiveVersion.Id, row.ActiveVersion.Number, row.ActiveVersion.PublishedAtUtc);

        var publication = row.Publication is null
            ? null
            : ToPublicationResponse(row.Publication, resolvedNames.GetValueOrDefault(row.Publication.RequestedByUserId));

        var modifiedBy = row.ModifiedBy is { } modId ? resolvedNames.GetValueOrDefault(modId) : null;
        var filters = await recipientFilters.DescribeAsync(draft.Questions, ct);

        return new FormDetailResponse(
            row.Id,
            row.Name,
            row.Prefix,
            row.PrefixLocked,
            row.Audience,
            draft.SubmitLabel,
            FormDraftEditor.ToQuestionResponses(draft.Questions, filters),
            FormDraftEditor.ToTitleResponses(draft.Titles),
            activeVersion,
            publication,
            canManage,
            canPublish,
            hasConnectedNumber,
            row.ModifiedAtUtc,
            modifiedBy,
            row.Version,
            // El ciclo de vida (E17, K1): B3 lee la baja y si tiene respuestas, y B12 el retiro.
            Deactivated: null,
            HasRecords: false,
            Retirement: null);
    }

    internal sealed record CreatedDetailContext(bool CanManage, bool CanPublish, bool HasConnectedNumber, string? CreatorDisplayName,
        IReadOnlyDictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>> RecipientFilters);

    /// <summary>Los filtros por destinatario de las preguntas guardadas, con sus nombres, leídos dentro de la transacción (E16).</summary>
    internal Task<IReadOnlyDictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>>> DescribeRecipientFiltersAsync(
        IReadOnlyList<FormDraftQuestion> questions, CancellationToken ct) => recipientFilters.DescribeAsync(questions, ct);

    internal async Task<CreatedDetailContext> PrepareCreatedContextAsync(FormDefinition definition, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var granted = user.UserId is { } me ? await permissions.GetOrganizationPermissionsAsync(me, ct) : [];
        var canManage = granted.Contains(Permissions.Forms.Manage, StringComparer.Ordinal);
        var canPublish = granted.Contains(Permissions.Forms.Publish, StringComparer.Ordinal);
        var hasConnectedNumber = channel.IsAvailable && await channel.HasConnectedNumberAsync(ct);
        string? creatorName = null;
        if (user.UserId is { } actorId)
        {
            var resolved = await names.FindAsync([actorId], ct);
            creatorName = resolved.GetValueOrDefault(actorId);
        }

        var filters = await recipientFilters.DescribeAsync(definition.ReadDraft().Questions, ct);
        return new CreatedDetailContext(canManage, canPublish, hasConnectedNumber, creatorName, filters);
    }

    internal static FormDetailResponse BuildCreated(FormDefinition definition, CreatedDetailContext context, DateTime fallbackUtc)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(context);
        var draft = FormDraft.FromJson(definition.Draft);
        var updatedAt = definition.ModifiedAtUtc ?? (definition.CreatedAtUtc == default ? fallbackUtc : definition.CreatedAtUtc);
        var modifiedBy = (definition.ModifiedBy ?? definition.CreatedBy) is not null ? context.CreatorDisplayName : null;

        return new FormDetailResponse(
            definition.Id,
            definition.Name,
            definition.Prefix,
            PrefixLocked: false,
            definition.Audience,
            draft.SubmitLabel,
            FormDraftEditor.ToQuestionResponses(draft.Questions, context.RecipientFilters),
            FormDraftEditor.ToTitleResponses(draft.Titles),
            ActiveVersion: null,
            Publication: null,
            context.CanManage,
            context.CanPublish,
            context.HasConnectedNumber,
            DateTime.SpecifyKind(updatedAt, DateTimeKind.Utc),
            modifiedBy,
            definition.Version,
            Deactivated: null,
            HasRecords: false,
            Retirement: null);
    }

    public async Task<FormPublicationResponse> BuildPublicationAsync(FormStoredPublicationRow row, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(row);
        var resolvedNames = await names.FindAsync([row.RequestedByUserId], ct);
        return ToPublicationResponse(row, resolvedNames.GetValueOrDefault(row.RequestedByUserId));
    }

    public static string? SerializeIssues(IReadOnlyList<StructuredFormIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(issues);
        if (issues.Count == 0) return null;
        var mapped = issues
            .Take(FormLimits.MaxPublicationIssues)
            .Select(FormStructuredVersionBuilder.ToIssueResponse)
            .ToArray();
        return JsonSerializer.Serialize(mapped, JsonOptions);
    }

    private static FormPublicationResponse ToPublicationResponse(FormStoredPublicationRow row, string? requestedBy) =>
        new(row.Id, row.State, row.VersionNumber, row.FlowName, row.ErrorCode, DeserializeIssues(row.IssuesJson), requestedBy);

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private static List<FormPublicationIssueResponse>? DeserializeIssues(string? issuesJson) =>
        string.IsNullOrWhiteSpace(issuesJson)
            ? null
            : JsonSerializer.Deserialize<List<FormPublicationIssueResponse>>(issuesJson, JsonOptions);
}
