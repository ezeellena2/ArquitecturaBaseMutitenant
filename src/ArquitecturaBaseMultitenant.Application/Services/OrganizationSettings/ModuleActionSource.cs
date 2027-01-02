using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Services.Features;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>Prepara el pedido o su cancelación con la misma lista y permisos de la pantalla. Arma el pedido de la ruta sin guardarlo.</summary>
internal sealed class ModuleActionSource(OrganizationModuleResolver modules) : IAssistantActionPreparationSource
{
    private const string Module = "module";
    private const string Request = "modules.request";
    private const string Withdraw = "modules.withdraw";

    private static readonly IReadOnlyList<AssistantActionDefinition> Actions =
    [
        new()
        {
            Id = Request,
            Version = 1,
            Kind = AssistantActionKind.Create,
            Requirement = AssistantActionRequirement.Organization(Permissions.Modules.Manage),
            SaveRoute = "POST api/organization/modules/{key}/requests",
            Confirmation = AssistantActionConfirmation.Dialog,
            ConfirmIn = AssistantActionConfirmIn.Chat,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp, "Solo una persona puede pedir un módulo para la organización."),
            Screen = "business.modules",
            Fields = [new()
            {
                Name = Module, Type = AssistantActionFieldType.Choice, Required = true, RouteParameter = "key",
                ChoiceReceipt = "/api/organization/modules?key={key}",
            }],
        },
        new()
        {
            Id = Withdraw,
            Version = 1,
            Kind = AssistantActionKind.Remove,
            Requirement = AssistantActionRequirement.Organization(Permissions.Modules.Manage),
            SaveRoute = "DELETE api/organization/modules/requests/{id}",
            Confirmation = AssistantActionConfirmation.RemoveConfirmation,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization.Without(CapabilityChannel.Mcp, "Cancelar un pedido exige confirmación en la pantalla."),
            Screen = "business.modules",
            Target = new("GET api/organization/modules"),
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    public async Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Action.Id != Request || request.Field != Module)
            return AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode);
        var rows = await modules.ListAsync(cancellationToken);
        return AssistantActionInputs.PageOf(rows.Where(row => row.Can.Contains("request"))
            .Select(row => new AssistantActionChoiceRow(row.Key, row.Name)), request.Search, request.Page);
    }

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        var rows = await modules.ListAsync(cancellationToken);
        if (draft.Action.Id == Withdraw)
        {
            var eligible = rows.Where(row => row.Request is not null && row.Can.Contains("cancelRequest")).ToArray();
            var target = draft.TargetId is { } id
                ? eligible.SingleOrDefault(row => row.Request!.Id == id)
                : AssistantActionInputs.Match(eligible, row => [row.Key, row.Name], draft.Target ?? string.Empty, requireExact: true)?.Item;
            if (target?.Request is not { } request) return AssistantActionInputs.Invalid("target", ModuleRequestErrors.NotFoundCode);
            return new AssistantActionResolution(draft.Action, request.Id, request.Version, []);
        }

        if (draft.Action.Id != Request || draft.Values is not [{ Field: Module, Value: { ValueKind: JsonValueKind.String } value }]
            || !AssistantActionInputs.IsWritten(value.GetString())
            || AssistantActionInputs.Match(rows.Where(row => row.Can.Contains("request")).ToArray(),
                row => [row.Key, row.Name], value.GetString()!, requireExact: true) is not { } chosen)
            return AssistantActionInputs.Invalid(Module, ModuleRequestErrors.NotAllowedCode);
        return new AssistantActionResolution(draft.Action, null, null,
            [new(Module, value, JsonSerializer.SerializeToElement(chosen.Item.Key), null)]);
    }

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken cancellationToken) => Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        var rows = await modules.ListAsync(cancellationToken);
        if (resolution.Action.Id == Withdraw)
        {
            var target = rows.SingleOrDefault(row => row.Request is { } request && request.Id == resolution.TargetId);
            if (target?.Request is not { } request || !target.Can.Contains("cancelRequest")) return ModuleRequestErrors.NotFound;
            return new AssistantActionReview(new(request.Id, target.Name, request.Version), []);
        }

        if (resolution.Action.Id != Request || AssistantActionInputs.ResolvedOf(resolution, Module) is not { ValueKind: JsonValueKind.String } key)
            return TenantFeatureErrors.NotFound;
        var selected = rows.SingleOrDefault(row => row.Key == key.GetString() && row.Can.Contains("request"));
        if (selected is null) return TenantFeatureErrors.NotFound;
        return new AssistantActionReview(null, [new(Module, key, selected.Name, null)]);
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        var review = await ReviewAsync(resolution, cancellationToken);
        if (review.IsFailure) return review.Error;
        if (review.Value.Target is not { } target)
            return new AssistantActionSaveRequest(new RequestModuleActionRequest(
                AssistantActionInputs.ResolvedOf(resolution, Module)!.Value.GetString()!));
        if ((expectedVersion ?? resolution.BaseVersion) != target.Version)
            return writing ? RequestErrors.ConcurrencyConflict : ModuleRequestErrors.NotPending;
        return new AssistantActionSaveRequest(new WithdrawModuleActionRequest(target.Id, target.Version));
    }
}
