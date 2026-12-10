using System.Globalization;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Prepara el cambio del máximo de archivos de la organización activa sin guardar la configuración.</summary>
internal sealed class FormSettingsActionSource(IFormSettingsReader settings, ITenantContext tenant,
    IEnumerable<IValidator<UpdateFormSettingsRequest>> validators) : IAssistantActionPreparationSource
{
    private const string ActionId = "forms.settings.edit";
    private const string TargetField = "target";
    internal const string ActionKey = ActionId + "@1";
    internal const string SaveRoute = "PUT api/organization/forms/settings";
    internal const string MaxFileMiBField = "maxFileMiB";
    private const string TargetResource = "Action." + ActionKey + ".Target";
    internal static string TargetLabel => FormsTexts.Get(TargetResource);
    private Guid? ActiveOrganizationId => tenant.TenantKind == TenantKind.Business ? tenant.TenantId : null;

    private static readonly AssistantActionField Maximum = new()
    {
        Name = MaxFileMiBField,
        Type = AssistantActionFieldType.WholeNumber,
        Required = true,
        Minimum = FormFileLimits.MinFileMiB,
        Maximum = FormFileLimits.MaxFileMiB,
    };

    private static readonly AssistantActionDefinition[] Actions =
    [
        new()
        {
            Id = ActionId,
            Version = 1,
            Kind = AssistantActionKind.Edit,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.Manage),
            Module = "forms",
            SaveRoute = SaveRoute,
            Confirmation = AssistantActionConfirmation.Page,
            Screen = AssistantActionScreen.FormSettings,
            Target = new("GET api/organization/forms/settings"),
            Fields = [Maximum],
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    public ResourceManager Texts => FormsTexts.ResourceManager;

    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(
            AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode)));

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (ActiveOrganizationId is not { } id || !MatchesTarget(draft, id))
            return draft.RequireExactReferences ? TenantErrors.NotFound : AssistantActionInputs.Invalid(TargetField, TenantErrors.NotFoundCode);

        if (draft.Values.Count != 1 || draft.Values[0] is not { Field: MaxFileMiBField } input || !Maximum.Accepts(input.Value))
            return InvalidSize();

        var row = await settings.FindOrganizationAsync(cancellationToken);
        return new AssistantActionResolution(draft.Action, id, row?.Version ?? 0, [new(MaxFileMiBField, input.Value, null, null)]);
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (ActiveOrganizationId is not { } id || id != resolution.TargetId) return TenantErrors.NotFound;
        if (ReadSize(resolution) is not { } value) return InvalidSize();

        var row = await settings.FindOrganizationAsync(cancellationToken);
        return new AssistantActionReview(new(id, TargetLabel, row?.Version ?? 0),
            [new(MaxFileMiBField, JsonSerializer.SerializeToElement(value), null, null)]);
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (ActiveOrganizationId is not { } id || id != resolution.TargetId)
            return writing ? TenantErrors.NotFound : AssistantActionInputs.Invalid(TargetField, TenantErrors.NotFoundCode);
        if (ReadSize(resolution) is not { } value) return InvalidSize();
        var request = new UpdateFormSettingsRequest(value, expectedVersion ?? resolution.BaseVersion);
        var failure = await RequestValidator.ValidateAsync(request, validators, cancellationToken);
        if (failure is not null) return AssistantActionInputs.OnActionFields(failure, _ => MaxFileMiBField);
        return new AssistantActionSaveRequest(request);
    }

    private static bool MatchesTarget(AssistantActionDraft draft, Guid organizationId)
    {
        if (draft.CompanyId is not null) return false;
        if (draft.RequireExactReferences) return draft.TargetId == organizationId;
        return draft.TargetId is null && AssistantActionInputs.IsWritten(draft.Target)
            && (AssistantActionInputs.Same(FormsTexts.ResourceManager.GetString(TargetResource, CultureInfo.InvariantCulture)!, draft.Target)
                || AssistantActionInputs.Same(FormsTexts.ResourceManager.GetString(TargetResource, CultureInfo.GetCultureInfo("en"))!, draft.Target));
    }

    private static int? ReadSize(AssistantActionResolution resolution) =>
        resolution.Values.Count == 1 && resolution.Values[0] is { Field: MaxFileMiBField } value && Maximum.Accepts(value.Written)
            ? value.Written.GetInt32() : null;

    private static ValidationError InvalidSize() => AssistantActionInputs.Invalid(MaxFileMiBField, FormSettingsErrors.InvalidCode);
}
