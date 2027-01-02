using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Acción del asistente para editar la configuración de atención de las bandejas de WhatsApp.</summary>
internal sealed class WhatsAppAttentionActionSource(IWhatsAppAttentionReader settings, ITenantContext tenant) : IAssistantActionPreparationSource
{
    private const string ActionId = "whatsappattention.edit";
    internal const string ActionKey = ActionId + "@1";
    internal const string SaveRoute = "PUT api/organization/whatsapp/attention";
    private const string TargetResource = "Action." + ActionKey + ".Target";
    internal const string CustomersMode = "customersMode";
    internal const string CustomersReturnRule = "customersReturnRule";
    internal const string CustomersIdleMinutes = "customersIdleMinutes";
    internal const string InternalMode = "internalMode";
    internal const string InternalReturnRule = "internalReturnRule";
    internal const string InternalIdleMinutes = "internalIdleMinutes";
    internal static string TargetLabel => WhatsAppTexts.Get(TargetResource);

    private static readonly AssistantActionField[] Fields =
    [
        Choice(CustomersMode), Choice(CustomersReturnRule), Minutes(CustomersIdleMinutes),
        Choice(InternalMode), Choice(InternalReturnRule), Minutes(InternalIdleMinutes),
    ];

    private static readonly AssistantActionDefinition[] Actions =
    [
        new()
        {
            Id = ActionId, HasView = true, Version = 1, Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.WhatsApp.Manage), Module = WhatsAppFeature.Key,
            AlsoRequires = ["assistant"], SaveRoute = SaveRoute, Confirmation = AssistantActionConfirmation.Page,
            ConfirmIn = AssistantActionConfirmIn.Screen, Exposure = CapabilityExposure.Organization, Screen = "business.whatsapp.assistant",
            Target = new("GET api/organization/whatsapp/attention"), Fields = Fields,
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;
    public ResourceManager Texts => WhatsAppTexts.ResourceManager;
    private Guid? OrganizationId => tenant.TenantKind == TenantKind.Business ? tenant.TenantId : null;

    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var choices = request.Field switch
        {
            CustomersMode or InternalMode => WhatsAppConfigurationActionPolicy.Choices<WhatsAppAttentionMode>(ActionKey),
            CustomersReturnRule or InternalReturnRule => WhatsAppConfigurationActionPolicy.Choices<WhatsAppAttentionReturnRule>(ActionKey),
            _ => null,
        };
        return Task.FromResult(choices is null
            ? Result.Failure<PagedResult<AssistantActionChoiceRow>>(Invalid(request.Field))
            : Result.Success(AssistantActionInputs.PageOf(choices, request.Search, request.Page)));
    }

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (WhatsAppConfigurationActionPolicy.TargetError(draft, OrganizationId, TargetResource) is { } error) return error;
        if (draft.Values.Count == 0 || draft.Values.DistinctBy(value => value.Field).Count() != draft.Values.Count) return Invalid("values");
        var values = new List<AssistantActionResolvedValue>(draft.Values.Count);
        foreach (var input in draft.Values)
        {
            var field = Fields.SingleOrDefault(item => item.Name == input.Field);
            if (field is null || !field.Accepts(input.Value)) return Invalid(input.Field);
            var choice = ReadValue(input, draft.RequireExactReferences);
            if (choice is null) return Invalid(input.Field);
            values.Add(choice);
        }
        var row = await settings.ReadAsync(ct);
        var check = Merge(row, values);
        if (check.IsFailure) return check.Error;
        return new AssistantActionResolution(draft.Action, OrganizationId, Version(row), values);
    }

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target, CancellationToken ct) =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken ct)
    {
        if (OrganizationId is not { } id || resolution.TargetId != id) return TenantErrors.NotFound;
        var row = await settings.ReadAsync(ct);
        var current = Merge(row, resolution.Values);
        if (current.IsFailure) return current.Error;
        var values = resolution.Values.Select(value => value.Resolved is { } choice
            ? new AssistantActionValueView(value.Field, choice, WhatsAppConfigurationActionPolicy.Label(ActionKey, "Option." + choice.GetString()), value.Doubt)
            : new AssistantActionValueView(value.Field, value.Written, null, null)).ToArray();
        return new AssistantActionReview(new(id, TargetLabel, Version(row)), values)
        {
            Current =
            [
                .. CurrentOf(row.Customers, CustomersMode, CustomersReturnRule, CustomersIdleMinutes),
                .. CurrentOf(row.Internal, InternalMode, InternalReturnRule, InternalIdleMinutes),
            ],
        };
    }

    private static AssistantActionValueView[] CurrentOf(WhatsAppInboxAttentionSettings inbox, string modeField, string returnField,
        string minutesField)
    {
        return [Option(modeField, inbox.Mode.ToString()), Option(returnField, inbox.ReturnRule.ToString()),
            new(minutesField, JsonSerializer.SerializeToElement(inbox.IdleMinutes), null, null)];

        static AssistantActionValueView Option(string field, string value) =>
            new(field, JsonSerializer.SerializeToElement(value), WhatsAppConfigurationActionPolicy.Label(ActionKey, "Option." + value), null);
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(
        AssistantActionResolution resolution, uint? expectedVersion, bool writing, CancellationToken ct)
    {
        if (OrganizationId is not { } id || resolution.TargetId != id) return TenantErrors.NotFound;
        var row = await settings.ReadAsync(ct);
        if (writing && (expectedVersion ?? resolution.BaseVersion) != Version(row)) return RequestErrors.ConcurrencyConflict;
        var requested = Merge(row, resolution.Values);
        return requested.IsFailure ? requested.Error : new AssistantActionSaveRequest(requested.Value);
    }

    private static Result<WhatsAppAttentionSettings> Merge(WhatsAppAttentionSettingsRow row, IReadOnlyList<AssistantActionResolvedValue> values)
    {
        var inputs = values.ToDictionary(value => value.Field, StringComparer.Ordinal);
        var customers = BuildInbox(row.Customers, inputs, CustomersMode, CustomersReturnRule, CustomersIdleMinutes);
        if (customers.IsFailure) return customers.Error;
        var internalInbox = BuildInbox(row.Internal, inputs, InternalMode, InternalReturnRule, InternalIdleMinutes);
        return internalInbox.IsFailure ? internalInbox.Error : new WhatsAppAttentionSettings(customers.Value, internalInbox.Value);
    }

    private static Result<WhatsAppInboxAttentionSettings> BuildInbox(WhatsAppInboxAttentionSettings current,
        Dictionary<string, AssistantActionResolvedValue> inputs, string modeField, string returnField, string minutesField)
    {
        var mode = WhatsAppConfigurationActionPolicy.EnumOf<WhatsAppAttentionMode>(inputs.GetValueOrDefault(modeField)?.Resolved) ?? current.Mode;
        var rule = WhatsAppConfigurationActionPolicy.EnumOf<WhatsAppAttentionReturnRule>(inputs.GetValueOrDefault(returnField)?.Resolved) ?? current.ReturnRule;
        var minutes = inputs.TryGetValue(minutesField, out var input) ? input.Written.GetInt32()
            : rule == WhatsAppAttentionReturnRule.Idle ? current.IdleMinutes ?? WhatsAppInboxAttention.DefaultIdleMinutes : (int?)null;
        var valid = WhatsAppInboxAttention.Validate(mode, rule, minutes);
        return valid.IsSuccess ? new WhatsAppInboxAttentionSettings(mode, rule, minutes, current.Version) : Invalid(minutesField);
    }

    private static AssistantActionResolvedValue? ReadValue(AssistantActionInput input, bool exact) => input.Field switch
    {
        CustomersMode or InternalMode => ChoiceValue<WhatsAppAttentionMode>(input, exact),
        CustomersReturnRule or InternalReturnRule => ChoiceValue<WhatsAppAttentionReturnRule>(input, exact),
        _ => new(input.Field, input.Value, null, null),
    };

    private static AssistantActionResolvedValue? ChoiceValue<T>(AssistantActionInput input, bool exact) where T : struct, Enum =>
        WhatsAppConfigurationActionPolicy.Match<T>(ActionKey, input.Value, exact) is { } match
            ? new(input.Field, input.Value, JsonSerializer.SerializeToElement(match.Item.ToString()), match.Doubt)
            : null;

    private static uint Version(WhatsAppAttentionSettingsRow row) =>
        WhatsAppConfigurationActionPolicy.LaterVersion(row.Customers.Version, row.Internal.Version);

    private static AssistantActionField Choice(string name) => new() { Name = name, Type = AssistantActionFieldType.Choice };

    private static AssistantActionField Minutes(string name) => new()
    {
        Name = name,
        Type = AssistantActionFieldType.WholeNumber,
        Minimum = WhatsAppInboxAttention.MinimumIdleMinutes,
        Maximum = WhatsAppInboxAttention.MaximumIdleMinutes,
    };

    private static ValidationError Invalid(string field) => AssistantActionInputs.Invalid(field, WhatsAppAttentionErrors.Invalid.Code);
}
