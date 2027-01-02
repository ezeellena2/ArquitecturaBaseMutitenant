using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Propone cambiar o quitar una marca en la aplicación. El destino aporta el valor previo y la versión.</summary>
internal sealed class FormIconActionSource(IFormReader forms, IFormCatalogReader catalogs,
    IEnumerable<IValidator<ChangeFormIconRequest>> validators) : IAssistantActionSource
{
    internal const string FormId = "forms.icon.edit";
    internal const string CatalogId = "formcatalogs.icon.edit";

    private static readonly CapabilityExposure InApp = CapabilityExposure.Organization
        .Without(CapabilityChannel.Mcp, "La edición del emoji se confirma en la aplicación.")
        .Without(CapabilityChannel.WhatsApp, "WhatsApp solo muestra el emoji si entra junto al nombre.");

    private static readonly AssistantActionDefinition[] Actions =
    [
        Define(FormId, Permissions.Forms.Manage, "business.forms", "api/organization/forms/{id}"),
        Define(CatalogId, Permissions.Forms.CatalogsManage, "business.forms.catalogs", "api/organization/forms/catalogs/{id}"),
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;
    public ResourceManager Texts => FormsTexts.ResourceManager;

    private static AssistantActionDefinition Define(string id, string permission, string screen, string path) => new()
    {
        Id = id,
        Version = 1,
        Kind = AssistantActionKind.Edit,
        Requirement = AssistantActionRequirement.Organization(permission),
        Module = "forms",
        SaveRoute = $"PUT {path}/icon",
        Confirmation = AssistantActionConfirmation.Dialog,
        ConfirmIn = AssistantActionConfirmIn.Screen,
        Exposure = InApp,
        Screen = screen,
        Target = new($"GET {path}"),
        Fields =
        [
            new() { Name = "icon", Type = AssistantActionFieldType.Text, MaxLength = FormIcon.MaxLength },
            new() { Name = "remove", Type = AssistantActionFieldType.Boolean },
        ],
    };

    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(FormActionTargetResolver.UnknownChoice(request));

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken cancellationToken) =>
        FormActionTargetResolver.NoTargetFieldsAsync();

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Values is not [var input] || !Valid(input.Field, input.Value))
            return AssistantActionInputs.Invalid("icon", FormIconErrors.InvalidCode);

        var target = await FindAsync(draft, cancellationToken);
        if (target.IsFailure) return AssistantActionInputs.Invalid("target", target.Error.Code);
        var row = target.Value;
        if (row.Icon == Desired(input.Field, input.Value)) return AssistantActionInputs.Invalid("target", FormIconErrors.UnchangedCode);
        return new AssistantActionResolution(draft.Action, row.Id, row.Version, [new(input.Field, input.Value, null, null)]);
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (resolution.TargetId is not { } id || resolution.Values is not [var input] || !Valid(input.Field, input.Written))
            return AssistantActionInputs.Invalid("icon", FormIconErrors.InvalidCode);
        var target = await FindAsync(new(resolution.Action, null, []) { TargetId = id }, cancellationToken);
        if (target.IsFailure) return target.Error;
        var row = target.Value;
        var label = input.Field == "remove" ? FormsTexts.Get("Forms.Icon.None") : null;
        return new AssistantActionReview(new(row.Id, row.Name, row.Version),
            [new AssistantActionValueView(input.Field, input.Written, label, null) { Before = row.Icon }])
        {
            RequiresWriteGuard = true,
        };
    }

    public async Task<Result> ValidateAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (resolution.TargetId is not { } id || resolution.Values is not [var input] || !Valid(input.Field, input.Written))
            return AssistantActionInputs.Invalid("icon", FormIconErrors.InvalidCode);
        var target = await FindAsync(new(resolution.Action, null, []) { TargetId = id }, cancellationToken);
        if (target.IsFailure) return AssistantActionInputs.Invalid("target", target.Error.Code);
        var row = target.Value;
        if (resolution.BaseVersion != row.Version) return AssistantActionInputs.Invalid("target", ValidationError.ErrorCode);
        var desired = Desired(input.Field, input.Written);
        if (desired == row.Icon) return AssistantActionInputs.Invalid("target", FormIconErrors.UnchangedCode);
        var request = new ChangeFormIconRequest(id, desired, row.Icon, row.Version);
        if (await RequestValidator.ValidateAsync(request, validators, cancellationToken) is { } invalid)
            return AssistantActionInputs.OnActionFields(invalid, JsonNamingPolicy.CamelCase.ConvertName);
        return Result.Success();
    }

    private static bool Valid(string field, JsonElement value) => field switch
    {
        "remove" => value.ValueKind == JsonValueKind.True,
        "icon" => value.ValueKind == JsonValueKind.String && FormIcon.IsValid(value.GetString()),
        _ => false,
    };

    private static string? Desired(string field, JsonElement value) => field == "remove" ? null : value.GetString();

    private async Task<Result<Target>> FindAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (draft.Action.Id == FormId)
        {
            var found = await FormActionTargetResolver.FindFormTargetAsync(forms, draft, ct);
            if (found.IsFailure) return found.Error;
            var form = found.Value;
            if (form.DeactivatedAtUtc is not null) return FormDefinitionErrors.NotFound;
            return new Target(form.Id, form.Name, form.Icon, form.Version);
        }
        if (draft.Action.Id != CatalogId) return FormCatalogErrors.NotFound;
        var result = await FormActionTargetResolver.FindCatalogTargetAsync(catalogs, draft, ct);
        if (result.IsFailure) return result.Error;
        var catalog = result.Value;
        if (!catalog.IsActive || catalog.IsPendingProposal) return FormCatalogErrors.NotFound;
        return new Target(catalog.Id, catalog.Name, catalog.Icon, catalog.Version);
    }

    private sealed record Target(Guid Id, string Name, string? Icon, uint Version);
}
