using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using FluentValidation;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Prepara la edición de la marca activa para abrir el editor o guardar por MCP con la versión del cliente.</summary>
internal sealed class OrganizationBrandActionSource(IOrganizationBrandReader brands, ITenantContext tenant,
    IEnumerable<IValidator<UpdateOrganizationBrandRequest>> validators) : IAssistantActionPreparationSource
{
    internal const string ActionKey = "brand.edit@1";
    private const string TargetResource = "Action." + ActionKey + ".Target";
    private Guid? ActiveId => tenant.TenantKind == TenantKind.Business ? tenant.TenantId : null;
    internal static string TargetLabel => Label(CultureInfo.CurrentUICulture);
    private static string Label(CultureInfo culture) => ActionTexts.ResourceManager.GetString(TargetResource, culture)!;

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    private static readonly AssistantActionDefinition Edit = new()
    {
        Id = "brand.edit",
        Version = 1,
        Kind = AssistantActionKind.Edit,
        Requirement = AssistantActionRequirement.Organization(Permissions.Settings.Manage),
        SaveRoute = "PUT api/organization/brand",
        Confirmation = AssistantActionConfirmation.Page,
        ConfirmIn = AssistantActionConfirmIn.Screen,
        Exposure = CapabilityExposure.Organization,
        Screen = OrganizationBrandScreenSource.Key,
        Target = new("GET api/organization/brand"),
        Fields = OrganizationBrandProposalResolver.Fields,
    };

    private static readonly AssistantActionDefinition[] Actions = [Edit];

    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Field != OrganizationBrandProposalResolver.Font)
            return Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(
                AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode)));
        var fonts = BrandFont.AllKeys.Select(key => new AssistantActionChoiceRow(key, OrganizationBrandProposalResolver.FontName(key)));
        return Task.FromResult(Result.Success(AssistantActionInputs.PageOf(fonts, request.Search, request.Page)));
    }

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action,
        string target, CancellationToken cancellationToken) => Task.FromResult(Result.Success<IReadOnlyList<AssistantActionField>>([]));

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (ActiveId is not { } id || draft.CompanyId is not null || !Matches(draft, id))
            return draft.RequireExactReferences ? TenantErrors.NotFound : AssistantActionInputs.Invalid("target", TenantErrors.NotFoundCode);

        var values = OrganizationBrandProposalResolver.Resolve(draft.Values);
        if (values.IsFailure) return values.Error;
        var current = await brands.FindDetailAsync(cancellationToken);
        return new AssistantActionResolution(draft.Action, id, current?.Version ?? 0, values.Value);
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (ActiveId is not { } id || resolution.TargetId != id || resolution.CompanyId is not null) return TenantErrors.NotFound;

        var values = ResolveAgain(resolution);
        if (values.IsFailure) return values.Error;
        var current = await brands.FindDetailAsync(cancellationToken);
        return new AssistantActionReview(new(id, TargetLabel, current?.Version ?? 0),
            [.. values.Value.Select(value => new AssistantActionValueView(value.Field, value.Resolved!.Value,
                value.Field == OrganizationBrandProposalResolver.Font
                    ? OrganizationBrandProposalResolver.FontName(value.Resolved.Value.GetString()!) : null, null))]);
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(
        AssistantActionResolution resolution, uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (ActiveId is not { } id || resolution.TargetId != id || resolution.CompanyId is not null)
            return writing ? TenantErrors.NotFound : AssistantActionInputs.Invalid("target", TenantErrors.NotFoundCode);

        var values = ResolveAgain(resolution);
        if (values.IsFailure) return values.Error;
        var current = await brands.FindDetailAsync(cancellationToken);
        var update = OrganizationBrandProposalResolver.Apply(values.Value, current?.Colors, current?.Font, expectedVersion ?? resolution.BaseVersion);
        var error = await RequestValidator.ValidateAsync(update, validators, cancellationToken);
        return error is null ? new AssistantActionSaveRequest(update) : error;
    }

    private static Result<IReadOnlyList<AssistantActionResolvedValue>> ResolveAgain(AssistantActionResolution resolution) =>
        OrganizationBrandProposalResolver.Resolve(resolution.Values.Select(value => new AssistantActionInput(value.Field, value.Written)));

    private static bool Matches(AssistantActionDraft draft, Guid id) => draft.RequireExactReferences
        ? draft.TargetId == id
        : draft.TargetId is null && AssistantActionInputs.IsWritten(draft.Target)
            && (AssistantActionInputs.Same(Label(CultureInfo.InvariantCulture), draft.Target)
                || AssistantActionInputs.Same(Label(CultureInfo.GetCultureInfo("en")), draft.Target));
}
