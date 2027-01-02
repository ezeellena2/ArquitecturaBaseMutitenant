using System.Globalization;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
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
internal sealed class FormSettingsActionSource(IFormSettingsActionReader settings, ITenantContext tenant,
    IEnumerable<IValidator<UpdateFormSettingsRequest>> validators) : IAssistantActionPreparationSource
{
    private const string ActionId = "forms.settings.edit";
    private const string TargetField = "target";
    internal const string ActionKey = ActionId + "@1";
    internal const string DocumentSettingsActionKey = ActionId + "@2";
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

    private static readonly AssistantActionDefinition FileSettings = new()
    {
        Id = ActionId,
        HasView = true,
        Version = 1,
        Kind = AssistantActionKind.Edit,
        Requirement = AssistantActionRequirement.Organization(Permissions.Forms.Manage),
        Module = "forms",
        SaveRoute = SaveRoute,
        Confirmation = AssistantActionConfirmation.Page,
        ConfirmIn = AssistantActionConfirmIn.Chat,
        Exposure = CapabilityExposure.Organization,
        Screen = "business.forms.settings",
        Target = new("GET api/organization/forms/settings"),
        Fields = [Maximum],
    };

    private static readonly AssistantActionDefinition DocumentSettings = FileSettings with
    {
        Version = 2,
        Fields =
        [
            Maximum,
            DocumentLimit("loadsPerSpreadsheet", FormDocumentLimits.Minimums.LoadsPerSpreadsheet, FormDocumentLimits.Maximums.LoadsPerSpreadsheet),
            DocumentLimit("pdfPages", FormDocumentLimits.Minimums.PdfPages, FormDocumentLimits.Maximums.PdfPages),
            DocumentLimit("rereadsPerPersonPerDay", FormDocumentLimits.Minimums.RereadsPerPersonPerDay, FormDocumentLimits.Maximums.RereadsPerPersonPerDay),
            DocumentLimit("similarDocumentsToSuggest", FormDocumentLimits.Minimums.SimilarDocumentsToSuggest, FormDocumentLimits.Maximums.SimilarDocumentsToSuggest),
            DocumentLimit("proposedExpiryDays", FormDocumentLimits.Minimums.ProposedExpiryDays, FormDocumentLimits.Maximums.ProposedExpiryDays),
            DocumentLimit("discardedRetentionDays", FormDocumentLimits.Minimums.DiscardedRetentionDays, FormDocumentLimits.Maximums.DiscardedRetentionDays),
        ],
    };

    private static readonly AssistantActionDefinition[] Actions = [FileSettings, DocumentSettings];

    private static AssistantActionField DocumentLimit(string field, int minimum, int maximum) =>
        new() { Name = field, Type = AssistantActionFieldType.WholeNumber, Minimum = minimum, Maximum = maximum };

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

        if (ValidateFields(draft.Action, draft.Values) is { } invalid) return invalid;

        var row = await settings.ReadOrganizationAsync(cancellationToken);
        return new AssistantActionResolution(draft.Action, id, row.Version,
            [.. draft.Values.Select(value => new AssistantActionResolvedValue(value.Field, value.Value, null, null))])
        {
            NeedsScreen = draft.Values.Any(value => Compare(row, value).NeedsScreen),
            PreviousNumbers = draft.Values.Select(value => (value.Field, Compare(row, value).Before))
                .Where(value => value.Before.HasValue).DistinctBy(value => value.Field)
                .ToDictionary(value => value.Field, value => value.Before!.Value, StringComparer.Ordinal),
        };
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (ActiveOrganizationId is not { } id || id != resolution.TargetId) return TenantErrors.NotFound;
        var values = Inputs(resolution);
        if (ValidateFields(resolution.Action, values) is { } invalid) return invalid;

        var row = await settings.ReadOrganizationAsync(cancellationToken);
        var views = new List<AssistantActionValueView>();
        var needsScreen = false;
        foreach (var value in values)
        {
            var change = Compare(row, value);
            needsScreen |= change.NeedsScreen;
            views.Add(new(value.Field, value.Value, null, null)
            {
                Before = change.Before is { } previous ? DisplayFormatter.FormatResource("{0}", CultureInfo.CurrentCulture, previous) : null,
            });
        }
        return new AssistantActionReview(new(id, TargetLabel, row.Version), views)
        {
            NeedsScreen = needsScreen,
            Current = [.. resolution.Action.Fields.Select(field => new AssistantActionValueView(field.Name,
                JsonSerializer.SerializeToElement(Compare(row, field.Name, 0).Before), null, null))],
        };
    }

    private static (int? Before, bool NeedsScreen) Compare(FormOrganizationSettingsRow row, AssistantActionInput input) =>
        Compare(row, input.Field, input.Value.GetInt32());

    private static (int? Before, bool NeedsScreen) Compare(FormOrganizationSettingsRow row, string field, int proposed)
    {
        var limits = row.DocumentLimits;
        return field switch
        {
            MaxFileMiBField => (row.MaxFileMiB, false),
            "loadsPerSpreadsheet" => (limits.LoadsPerSpreadsheet, proposed > limits.LoadsPerSpreadsheet),
            "pdfPages" => (limits.PdfPages, proposed > limits.PdfPages),
            "rereadsPerPersonPerDay" => (limits.RereadsPerPersonPerDay, proposed > limits.RereadsPerPersonPerDay),
            "similarDocumentsToSuggest" => (limits.SimilarDocumentsToSuggest, false),
            "proposedExpiryDays" => (limits.ProposedExpiryDays, proposed < limits.ProposedExpiryDays),
            "discardedRetentionDays" => (limits.DiscardedRetentionDays, proposed < limits.DiscardedRetentionDays),
            _ => (null, true),
        };
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(AssistantActionResolution resolution,
        uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (ActiveOrganizationId is not { } id || id != resolution.TargetId)
            return writing ? TenantErrors.NotFound : AssistantActionInputs.Invalid(TargetField, TenantErrors.NotFoundCode);
        var inputs = Inputs(resolution);
        if (ValidateFields(resolution.Action, inputs) is { } invalid) return invalid;
        var numbers = inputs.ToDictionary(input => input.Field, input => (int?)input.Value.GetInt32(), StringComparer.Ordinal);
        var request = new UpdateFormSettingsRequest(numbers[MaxFileMiBField], expectedVersion ?? resolution.BaseVersion)
        {
            LoadsPerSpreadsheet = numbers.GetValueOrDefault("loadsPerSpreadsheet"),
            PdfPages = numbers.GetValueOrDefault("pdfPages"),
            RereadsPerPersonPerDay = numbers.GetValueOrDefault("rereadsPerPersonPerDay"),
            SimilarDocumentsToSuggest = numbers.GetValueOrDefault("similarDocumentsToSuggest"),
            ProposedExpiryDays = numbers.GetValueOrDefault("proposedExpiryDays"),
            DiscardedRetentionDays = numbers.GetValueOrDefault("discardedRetentionDays"),
        };
        var failure = await RequestValidator.ValidateAsync(request, validators, cancellationToken);
        if (failure is not null) return AssistantActionInputs.OnActionFields(failure, JsonNamingPolicy.CamelCase.ConvertName);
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

    private static AssistantActionInput[] Inputs(AssistantActionResolution resolution) =>
        [.. resolution.Values.Select(value => new AssistantActionInput(value.Field, value.Written))];

    private static ValidationError? ValidateFields(AssistantActionDefinition action, IReadOnlyList<AssistantActionInput> inputs)
    {
        var allowed = action.Key == DocumentSettingsActionKey ? DocumentSettings.Fields : FileSettings.Fields;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var input in inputs)
        {
            var field = allowed.SingleOrDefault(candidate => candidate.Name == input.Field);
            if (field is null || !seen.Add(field.Name) || !field.Accepts(input.Value))
                return AssistantActionInputs.Invalid(field?.Name ?? MaxFileMiBField, FormSettingsErrors.InvalidCode);
        }

        return seen.Contains(MaxFileMiBField) ? null : AssistantActionInputs.Invalid(MaxFileMiBField, FormSettingsErrors.InvalidCode);
    }
}
