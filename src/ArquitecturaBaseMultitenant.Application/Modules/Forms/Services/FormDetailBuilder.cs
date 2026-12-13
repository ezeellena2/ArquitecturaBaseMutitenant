using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma <see cref="FormDetailResponse"/> resolviendo en bloque nombres de autoría, permisos de quien consulta y disponibilidad de un
/// número conectado en el canal estructurado (E14, B3), y los nombres de los filtros por destinatario de las preguntas (E16). El ciclo
/// de vida (E17, B12): el retiro de WhatsApp de uno dado de baja y lo que muestran los diálogos de dar de baja y de borrar.
/// </summary>
internal sealed class FormDetailBuilder(IStructuredFormChannel channel, IUserDisplayNameReader names,
    IPermissionService permissions, ICurrentUser user, FormRecipientFilterPolicy recipientFilters, FormRetirementBuilder retirement,
    FormSettingsResolver fileSettings, IFormRecordReader records)
{
    public async Task<FormDetailResponse> BuildAsync(FormStoredDetailRow row, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(row);
        var draft = FormDraft.FromJson(row.DraftJson);

        var actorIds = new HashSet<Guid>();
        if (row.ModifiedBy is { } modifierId) actorIds.Add(modifierId);
        if (row.Publication?.RequestedByUserId is { } requesterId) actorIds.Add(requesterId);
        if (row.DeactivatedByUserId is { } deactivatorId) actorIds.Add(deactivatorId);
        var resolvedNames = actorIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await names.FindAsync([.. actorIds], ct);

        var granted = user.UserId is { } me ? await permissions.GetOrganizationPermissionsAsync(me, ct) : [];
        var canManage = granted.Contains(Permissions.Forms.Manage, StringComparer.Ordinal);
        var canPublish = granted.Contains(Permissions.Forms.Publish, StringComparer.Ordinal);
        var hasConnectedNumber = channel.IsAvailable && await channel.HasConnectedNumberAsync(ct);

        var activeVersion = row.ActiveVersion is null
            ? null
            : new FormActiveVersionResponse(row.ActiveVersion.Id, row.ActiveVersion.Number, row.ActiveVersion.PublishedAtUtc, row.ActiveVersion.AppOnly);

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
            // El ciclo de vida (E17): la baja y si tiene respuestas salen de la fila de estado, y el retiro, del canal.
            DeactivatedOf(row, resolvedNames),
            row.HasRecords,
            row.DeactivatedAtUtc is null ? null : (await retirement.DescribeAsync([row.Id], ct)).GetValueOrDefault(row.Id)?.Retirement)
        {
            MaxFileMiB = await fileSettings.EffectiveMaxFileMiBAsync(ct),
            AppOnly = draft.AppOnly,
            OfferWhen = row.OfferWhen,
            Reading = FormReadingResponse.Of(draft.Reading),
            AutoLoad = row.AutoLoad ?? false,
        };
    }

    /// <summary>
    /// Lo que muestran los diálogos de dar de baja y de borrar (E17, B12): los envíos abiertos de todas las versiones, que también
    /// frenan borrar, el vencimiento más lejano, las respuestas solo con <c>formrecords.read</c> y el retiro de uno dado de baja.
    /// </summary>
    public async Task<FormLifecycleResponse> BuildLifecycleAsync(FormStoredDetailRow row, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(row);
        var state = (await retirement.DescribeAsync([row.Id], ct)).GetValueOrDefault(row.Id);
        var canReadRecords = user.UserId is { } me && await permissions.HasPermissionAsync(me, Permissions.Forms.RecordsRead, ct);
        var workflow = canReadRecords ? await records.ReadLifecycleWorkflowAsync(row.Id, ct) : null;
        var suggestionEffects = await retirement.DescribeSuggestionsAsync(row, ct);
        return new FormLifecycleResponse(
            state?.OpenSends ?? 0,
            state?.LastExpiresAtUtc,
            canReadRecords ? row.LastRecordNumber : null,
            row.DeactivatedAtUtc is null ? null : state?.Retirement)
        {
            HasFiles = canReadRecords ? await records.HasFilesAsync(row.Id, ct) : null,
            PendingApprovals = workflow?.PendingApprovals,
            HasWorkflow = workflow?.HasWorkflow,
            AppOnly = row.ActiveVersion?.AppOnly == true,
            LoadsInApp = row.ActiveVersion is { Audience: FormAudience.Employees or FormAudience.Both },
            AssistantOffers = suggestionEffects.AssistantOffers,
            IncomingSuggestions = suggestionEffects.IncomingSuggestions,
        };
    }

    // Quién lo dio de baja va en una frase (175): sin el nombre de la persona, «Persona sin información», como la planilla.
    private static FormDeactivatedResponse? DeactivatedOf(FormStoredDetailRow row, IReadOnlyDictionary<Guid, string> resolvedNames) =>
        row.DeactivatedAtUtc is not { } atUtc
            ? null
            : new FormDeactivatedResponse(
                row.DeactivatedByUserId is { } byId && resolvedNames.GetValueOrDefault(byId) is { Length: > 0 } name
                    ? name
                    : FormsTexts.Get("RecordExport.Respondent.Unknown"),
                atUtc);

    internal sealed record CreatedDetailContext(bool CanManage, bool CanPublish, bool HasConnectedNumber, string? CreatorDisplayName,
        IReadOnlyDictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>> RecipientFilters, int MaxFileMiB);

    /// <summary>Los filtros por destinatario de las preguntas guardadas, con sus nombres, leídos dentro de la transacción (E16).</summary>
    internal Task<IReadOnlyDictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>>> DescribeRecipientFiltersAsync(
        IReadOnlyList<FormDraftQuestion> questions, CancellationToken ct) => recipientFilters.DescribeAsync(questions, ct);

    internal async Task<CreatedDetailContext> PrepareCreatedContextAsync(FormDefinition definition, CancellationToken ct,
        IReadOnlyDictionary<Guid, FormCatalog>? newCatalogs = null)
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

        var filters = await recipientFilters.DescribeAsync(definition.ReadDraft().Questions, ct, newCatalogs);
        return new CreatedDetailContext(canManage, canPublish, hasConnectedNumber, creatorName, filters,
            await fileSettings.EffectiveMaxFileMiBAsync(ct));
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
            Retirement: null)
        {
            MaxFileMiB = context.MaxFileMiB,
            AppOnly = draft.AppOnly,
            OfferWhen = definition.OfferWhen,
            Reading = FormReadingResponse.Of(draft.Reading),
            AutoLoad = definition.AutoLoad ?? false,
        };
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
