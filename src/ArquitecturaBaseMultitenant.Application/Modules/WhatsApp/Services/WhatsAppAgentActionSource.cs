using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Acciones del asistente para administrar asistentes de WhatsApp, su configuración y asignación a equipos.</summary>
internal sealed partial class WhatsAppAgentActionSource(ITenantContext tenant, IConversationAgentActionReader? agent = null,
    IConversationAgentConfigurationPolicy? policy = null, IConversationAgentFormReader? forms = null, IWhatsAppTeamReader? teams = null) : IAssistantActionPreparationSource
{
    private const string ActionId = "assistant.agent.edit";
    /// <summary>Las rutas de asistentes piden WhatsApp y el asistente; la acción declara los dos.</summary>
    private const string AssistantModule = "assistant";
    internal const string ActionKey = ActionId + "@2";
    internal const string SaveRoute = "PUT api/organization/whatsapp/assistant/agents/{id}";

    private static readonly AssistantActionDefinition[] Actions =
    [
        new()
        {
            Id = ActionId, HasView = true, Version = 2, Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.WhatsApp.Manage), Module = WhatsAppFeature.Key,
            AlsoRequires = [AssistantModule], SaveRoute = SaveRoute, Confirmation = AssistantActionConfirmation.Page,
            ConfirmIn = AssistantActionConfirmIn.Screen, Exposure = CapabilityExposure.Organization, Screen = "business.whatsapp.assistants.detail",
            Target = AgentTarget, Fields = WhatsAppAgentActionFields.All,
        },
        .. DeclareManagementActions(),
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;
    public ResourceManager Texts => WhatsAppTexts.ResourceManager;
    private Guid? OrganizationId => tenant.TenantKind == TenantKind.Business ? tenant.TenantId : null;

    public async Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request.Action.Key == AssignKey && request.Field == AssistantField) return await ListAssignmentOptionsAsync(request, ct);
        if (request.Field == WhatsAppAgentActionFields.Cases + "." + WhatsAppAgentActionFields.Form)
            return await ListFormChoicesAsync(request, ct);

        var choices = request.Field switch
        {
            "locationKind" => WhatsAppConfigurationActionPolicy.Choices<ConversationBusinessLocationKind>(ActionKey),
            "limits.reofferDeclined" => WhatsAppConfigurationActionPolicy.Choices<WhatsAppAgentActionDraftPolicy.Reoffer>(ActionKey),
            WhatsAppAgentActionFields.CustomersAllowedActions or WhatsAppAgentActionFields.InternalAllowedActions or "cases.action" => WhatsAppConfigurationActionPolicy.Choices<ConversationActionKind>(ActionKey),
            "limits.inbox" => WhatsAppConfigurationActionPolicy.Choices<StructuredConversationInbox>(ActionKey),
            "cases.audience" => WhatsAppConfigurationActionPolicy.Choices<ConversationCaseAudience>(ActionKey),
            "cases.input" => WhatsAppConfigurationActionPolicy.Choices<ConversationInputKind>(ActionKey),
            _ => null,
        };
        return choices is null
            ? Result.Failure<PagedResult<AssistantActionChoiceRow>>(Invalid(request.Field))
            : Result.Success(AssistantActionInputs.PageOf(choices, request.Search, request.Page));
    }

    private async Task<Result<PagedResult<AssistantActionChoiceRow>>> ListFormChoicesAsync(AssistantActionChoiceRequest request, CancellationToken ct)
    {
        if (forms is null || OrganizationId is null) return ConversationAgentErrors.Unavailable;
        var page = new WhatsAppAgentActionRowsPolicy.FormPage
        {
            Page = request.Page,
            PageSize = AssistantActionLimits.ChoicesPerPage,
            Search = request.Search,
        };
        ConversationCaseAudience? audience = null;
        if (request.DependsOnValue is { } parent)
        {
            if (!Enum.TryParse<ConversationCaseAudience>(parent, out var parsed) || !Enum.IsDefined(parsed))
                return Invalid(request.Field);
            audience = parsed;
        }
        var rows = await forms.ListAsync(page, audience, ct);
        return rows.Map(row => new AssistantActionChoiceRow(row.Id.ToString(), row.Name));
    }

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (OrganizationId is null) return TenantErrors.NotFound;
        if (draft.Action.Key != ActionKey) return await ResolveManagementAsync(draft, ct);
        if (agent is null || policy is null) return ConversationAgentErrors.Unavailable;
        if (draft.Values.Count == 0 || draft.Values.DistinctBy(value => value.Field).Count() != draft.Values.Count) return Invalid("values");
        if (await FindAgentAsync(draft, ct) is not { } current) return Invalid("target");
        var values = new List<AssistantActionResolvedValue>(draft.Values.Count);
        foreach (var input in draft.Values)
        {
            var field = WhatsAppAgentActionFields.All.SingleOrDefault(item => item.Name == input.Field);
            if (field is null || !field.Accepts(input.Value)) return Invalid(input.Field);
            var resolved = await ResolveValueAsync(input, field, current, draft.RequireExactReferences, ct);
            if (resolved.IsFailure) return resolved.Error;
            values.Add(resolved.Value);
        }

        var requested = WhatsAppAgentActionDraftPolicy.Apply(current, values);
        if (requested.IsFailure) return requested.Error;
        if (await ValidateConfigAsync(policy, requested.Value, current, ct) is { } invalid) return invalid;
        return new AssistantActionResolution(draft.Action, current.Identity!.Id, Version(current), values);
    }

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target, CancellationToken ct) =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        if (OrganizationId is null) return TenantErrors.NotFound;
        if (resolution.Action.Key != ActionKey) return await ReviewManagementAsync(resolution, ct);
        if (await FindAgentAsync(resolution.TargetId, ct) is not { Identity: { } identity } current) return TenantErrors.NotFound;
        var formIds = resolution.Values.Where(value => value.Field == WhatsAppAgentActionFields.Cases)
            .SelectMany(WhatsAppAgentActionRowsPolicy.Read).Select(row => WhatsAppAgentActionRowsPolicy.ReadFormId(row.Row))
            .OfType<Guid>().Distinct().ToArray();
        var named = forms is null || formIds.Length == 0 ? [] : await forms.ListByIdsAsync(formIds, ct);
        if (named.Count != formIds.Length) return TenantErrors.NotFound;
        var names = named.ToDictionary(form => form.Id, form => form.Name);
        var fields = resolution.Values.SelectMany(value => ReviewValue(current, value, names)).ToArray();
        return new AssistantActionReview(new(identity.Id, identity.Name, Version(current)), fields);
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(
        AssistantActionResolution resolution, uint? expectedVersion, bool writing, CancellationToken ct)
    {
        if (OrganizationId is null) return TenantErrors.NotFound;
        if (resolution.Action.Key != ActionKey) return await PrepareManagementAsync(resolution, expectedVersion, writing, ct);
        if (policy is null) return ConversationAgentErrors.Unavailable;
        if (await FindAgentAsync(resolution.TargetId, ct) is not { Identity: { } identity } current) return TenantErrors.NotFound;
        if (writing && (expectedVersion ?? resolution.BaseVersion) != Version(current)) return RequestErrors.ConcurrencyConflict;
        var requested = WhatsAppAgentActionDraftPolicy.Apply(current, resolution.Values);
        if (requested.IsFailure) return requested.Error;
        return await ValidateConfigAsync(policy, requested.Value, current, ct) is { } invalid
            ? invalid : new AssistantActionSaveRequest(new SaveAgentActionRequest(identity.Id, requested.Value));
    }

    private async Task<Error?> ValidateConfigAsync(IConversationAgentConfigurationPolicy configuration,
        ConversationAgentConfig requested, ConversationAgentConfig current, CancellationToken ct)
    {
        if (configuration.Validate(requested) is { } invalid) return invalid;
        return await ConversationAgentFormAudiencePolicy.ChangedTargetsAreOfferedAsync(forms, requested.Cases, current.Cases, ct)
            ? null : Invalid(WhatsAppAgentActionFields.Cases);
    }

    private async Task<Result<AssistantActionResolvedValue>> ResolveValueAsync(AssistantActionInput input, AssistantActionField field,
        ConversationAgentConfig current, bool exact, CancellationToken ct)
    {
        if (input.Field == WhatsAppAgentActionFields.Limits) return WhatsAppAgentActionRowsPolicy.ResolveLimits(input, field, exact);
        if (field.Type == AssistantActionFieldType.Items)
            return await WhatsAppAgentActionRowsPolicy.ResolveAsync(input, field, current, exact, forms, ct);
        if (field.Type == AssistantActionFieldType.Choices)
            return WhatsAppAgentActionRowsPolicy.ReadActions(input.Value, exact) is { } operations
                ? new AssistantActionResolvedValue(input.Field, input.Value, operations, null) : Invalid(input.Field);

        var resolved = input.Field switch
        {
            "locationKind" => ChoiceValue<ConversationBusinessLocationKind>(input, exact),
            _ => new AssistantActionResolvedValue(input.Field, input.Value, null, null),
        };
        return resolved is null ? Invalid(input.Field) : resolved;
    }

    private static IEnumerable<AssistantActionValueView> ReviewValue(ConversationAgentConfig current, AssistantActionResolvedValue value,
        Dictionary<Guid, string> formNames)
    {
        if (value.Field is WhatsAppAgentActionFields.Cases or WhatsAppAgentActionFields.Faq)
        {
            foreach (var row in WhatsAppAgentActionRowsPolicy.Read(value))
            {
                var name = value.Field == WhatsAppAgentActionFields.Cases
                    ? current.Cases.SingleOrDefault(item => item.Id == row.Key)?.Name
                    : current.Knowledge?.Faq.SingleOrDefault(item => item.Id == row.Key)?.Question;
                var label = WhatsAppAgentActionRowsPolicy.ReadFormId(row.Row) is { } id ? formNames[id] : name;
                yield return new(value.Field, JsonSerializer.SerializeToElement(row, JsonSerializerOptions.Web), label, null)
                { RowLabels = RowLabelsOf(row.Row, formNames) };
            }
            yield break;
        }

        if (value.Field == WhatsAppAgentActionFields.Limits)
        {
            foreach (var row in value.Resolved?.Deserialize<WhatsAppAgentActionRowsPolicy.InboxChange[]>(WhatsAppAgentActionRowsPolicy.InboxJson) ?? [])
                yield return new(value.Field, JsonSerializer.SerializeToElement(row, WhatsAppAgentActionRowsPolicy.InboxJson), OptionLabel(row.Key.ToString()), null)
                { RowLabels = RowLabelsOf(row.Row, formNames) };
            yield break;
        }

        if (value.Field is WhatsAppAgentActionFields.CustomersAllowedActions or WhatsAppAgentActionFields.InternalAllowedActions)
        {
            foreach (var operation in AssistantActionInputs.OpsOf<string>(value.Resolved))
                yield return new(value.Field, JsonSerializer.SerializeToElement(operation, AssistantActionInputs.Json), OptionLabel(operation.Id), operation.Doubt);
            yield break;
        }

        yield return new(value.Field, value.Resolved ?? value.Written, value.Resolved is { } option ? OptionLabel(option.GetString()!) : null, value.Doubt);
    }

    // El nombre de cada opción y del formulario que propone una fila: la vista no muestra ni deduce un identificador.
    private static Dictionary<string, string>? RowLabelsOf(JsonElement? row, Dictionary<Guid, string> formNames)
    {
        if (row is not { ValueKind: JsonValueKind.Object } cells) return null;
        var labels = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var cell in cells.EnumerateObject())
            if (cell.Name is "audience" or "input" or "action" or "reofferDeclined" && cell.Value.GetString() is { } option)
                labels[cell.Name] = OptionLabel(option);
        if (WhatsAppAgentActionRowsPolicy.ReadFormId(row) is { } form && formNames.TryGetValue(form, out var name))
            labels[WhatsAppAgentActionFields.Form] = name;
        return labels.Count == 0 ? null : labels;
    }

    private static AssistantActionResolvedValue? ChoiceValue<T>(AssistantActionInput input, bool exact) where T : struct, Enum =>
        WhatsAppConfigurationActionPolicy.Match<T>(ActionKey, input.Value, exact) is { } match
            ? new(input.Field, input.Value, JsonSerializer.SerializeToElement(match.Item.ToString()), match.Doubt)
            : null;

    private static string OptionLabel(string id) => WhatsAppConfigurationActionPolicy.Label(ActionKey, "Option." + id);
    internal static ValidationError Invalid(string field) => AssistantActionInputs.Invalid(field, ValidationError.ErrorCode);

    private static uint Version(ConversationAgentConfig current) =>
        WhatsAppConfigurationActionPolicy.LaterVersion(current.Version, current.KnowledgeVersion ?? 0);
}
