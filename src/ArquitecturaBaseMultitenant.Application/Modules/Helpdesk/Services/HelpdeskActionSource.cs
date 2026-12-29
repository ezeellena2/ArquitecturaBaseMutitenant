using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Prepara el pedido compartido de una integración. No interpreta el texto ni admite contexto, autor o capturas.</summary>
internal sealed class HelpdeskActionSource(IEnumerable<IValidator<CreateHelpdeskRequest>> validators) : IAssistantActionPreparationSource
{
    private static readonly AssistantActionDefinition Create = new()
    {
        Id = "helpdesk.create",
        Version = 1,
        Kind = AssistantActionKind.Create,
        Requirement = AssistantActionRequirement.Organization(Permissions.Helpdesk.Request),
        Module = HelpdeskFeature.Key,
        SaveRoute = "POST api/organization/helpdesk/requests",
        Screen = HelpdeskScreenSource.CreateKey,
        Confirmation = AssistantActionConfirmation.Page,
        ConfirmIn = AssistantActionConfirmIn.Screen,
        Exposure = CapabilityExposure.Organization
            .Without(CapabilityChannel.Assistant, "El pedido desde el chat requiere la confirmación de la persona.")
            .Without(CapabilityChannel.WhatsApp, "El pedido desde WhatsApp requiere la confirmación de la persona vinculada."),
        Fields =
        [
            new() { Name = "type", Type = AssistantActionFieldType.Text, Required = true, MaxLength = TextLimits.ShortName },
            new() { Name = "title", Type = AssistantActionFieldType.Text, Required = true, MaxLength = HelpdeskRequest.TitleMaxLength },
            new() { Name = "description", Type = AssistantActionFieldType.LongText, Required = true, MaxLength = TextLimits.LongText },
        ],
    };

    public IReadOnlyList<AssistantActionDefinition> Definitions => [Create];
    public ResourceManager Texts => HelpdeskTexts.ResourceManager;

    public Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        if (draft.Action.Key != Create.Key || !draft.RequireExactReferences || draft.TargetId is not null
            || draft.CompanyId is not null || draft.Target is not null || draft.Values.Count != Create.Fields.Count)
            return Task.FromResult(Result.Failure<AssistantActionResolution>(RequestErrors.InvalidRequest));
        var values = new List<AssistantActionResolvedValue>();
        foreach (var field in Create.Fields)
        {
            var input = draft.Values.FirstOrDefault(value => value.Field == field.Name);
            if (input is null || !field.Accepts(input.Value))
                return Task.FromResult(Result.Failure<AssistantActionResolution>(AssistantActionInputs.Invalid(field.Name, ValidationError.ErrorCode)));
            values.Add(new(field.Name, input.Value, input.Value, null));
        }
        return Task.FromResult(Result.Success(new AssistantActionResolution(Create, null, null, values)));
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(
        AssistantActionResolution resolution, uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        if (!writing || expectedVersion is not null || resolution.Action.Key != Create.Key) return RequestErrors.InvalidRequest;
        string? Text(string field) => AssistantActionInputs.ResolvedOf(resolution, field) is { ValueKind: JsonValueKind.String } value
            ? value.GetString() : null;
        HelpdeskRequestType? type = Text("type") switch
        {
            nameof(HelpdeskRequestType.Problem) => HelpdeskRequestType.Problem,
            nameof(HelpdeskRequestType.Improvement) => HelpdeskRequestType.Improvement,
            _ => null,
        };
        var request = new CreateHelpdeskRequest(type, Text("title"), Text("description"), HelpdeskVisibility.Shared, null);
        var failure = await RequestValidator.ValidateAsync(request, validators, cancellationToken);
        return failure is null ? new AssistantActionSaveRequest(request)
            : AssistantActionInputs.OnActionFields(failure, JsonNamingPolicy.CamelCase.ConvertName);
    }

    public Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<AssistantActionReview>(RequestErrors.InvalidRequest));

    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(RequestErrors.InvalidRequest));

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action,
        string target, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(RequestErrors.InvalidRequest));
}
