using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>El alta técnica sigue en la versión 1. La propuesta de una persona se confirma en la app o con el botón de su WhatsApp.</summary>
internal sealed partial class HelpdeskActionSource(IEnumerable<IValidator<CreateHelpdeskRequest>> validators,
    ICurrentUser user, ITenantContext tenant, IMemberReader members, IHelpdeskSimilarReader similar, IExecutionActorContext actors)
    : IAssistantActionPreparationSource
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

    private static readonly AssistantActionDefinition Chat = Create with
    {
        Version = 2,
        ConfirmIn = AssistantActionConfirmIn.Chat,
        Exposure = CapabilityExposure.Organization
            .Without(CapabilityChannel.Mcp, "La integración solo puede crear pedidos compartidos con la versión 1."),
        Fields =
        [
            .. Create.Fields,
            new() { Name = "visibility", Type = AssistantActionFieldType.Text, Required = true, MaxLength = TextLimits.ShortName },
            new() { Name = "attachments", Type = AssistantActionFieldType.Boolean, Required = true },
        ],
    };

    public IReadOnlyList<AssistantActionDefinition> Definitions => [Create, Chat];
    public ResourceManager Texts => HelpdeskTexts.ResourceManager;

    public Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        var action = draft.RequireExactReferences ? Create : Chat;
        if (draft.Action.Key != action.Key || draft.TargetId is not null
            || draft.CompanyId is not null || draft.Target is not null || draft.Values.Count != action.Fields.Count)
            return Task.FromResult(Result.Failure<AssistantActionResolution>(RequestErrors.InvalidRequest));
        var values = new List<AssistantActionResolvedValue>();
        foreach (var field in action.Fields)
        {
            var input = draft.Values.FirstOrDefault(value => value.Field == field.Name);
            if (input is null || !field.Accepts(input.Value))
                return Task.FromResult(Result.Failure<AssistantActionResolution>(AssistantActionInputs.Invalid(field.Name, ValidationError.ErrorCode)));
            values.Add(new(field.Name, input.Value, input.Value, null));
        }
        var resolution = new AssistantActionResolution(action, null, null, values);
        return action == Chat ? ResolveChatAsync(resolution, cancellationToken) : Task.FromResult(Result.Success(resolution));
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(
        AssistantActionResolution resolution, uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        // La versión 1 la guarda una integración. La 2 se valida al proponer y se guarda cuando la persona la confirma en su canal.
        var integration = resolution.Action.Key == Create.Key;
        if (expectedVersion is not null || integration && !writing || !integration && resolution.Action.Key != Chat.Key) return RequestErrors.InvalidRequest;
        return await PrepareAsync(resolution, integration, cancellationToken);
    }

    private async Task<Result<AssistantActionSaveRequest>> PrepareAsync(AssistantActionResolution resolution,
        bool integration, CancellationToken cancellationToken)
    {
        string? Text(string field) => AssistantActionInputs.ResolvedOf(resolution, field) is { ValueKind: JsonValueKind.String } value
            ? value.GetString() : null;
        HelpdeskRequestType? type = Text("type") switch
        {
            nameof(HelpdeskRequestType.Problem) => HelpdeskRequestType.Problem,
            nameof(HelpdeskRequestType.Improvement) => HelpdeskRequestType.Improvement,
            _ => null,
        };
        HelpdeskVisibility? visibility = integration ? HelpdeskVisibility.Shared : Text("visibility") switch
        {
            nameof(HelpdeskVisibility.Shared) => HelpdeskVisibility.Shared,
            nameof(HelpdeskVisibility.Private) => HelpdeskVisibility.Private,
            _ => null,
        };
        var request = new CreateHelpdeskRequest(type, Text("title"), Text("description"), visibility, null);
        var failure = await RequestValidator.ValidateAsync(request, validators, cancellationToken);
        return failure is null ? new AssistantActionSaveRequest(request)
            : AssistantActionInputs.OnActionFields(failure, JsonNamingPolicy.CamelCase.ConvertName);
    }

    public Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken) =>
        ReviewChatAsync(resolution, cancellationToken);

    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(RequestErrors.InvalidRequest));

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action,
        string target, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(RequestErrors.InvalidRequest));
}
