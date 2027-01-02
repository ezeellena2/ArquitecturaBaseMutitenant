using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Prepara la confirmación de descarte con el catálogo pendiente y su versión vigente.</summary>
internal sealed class FormCatalogProposalActionSource(IFormCatalogProposalReader proposals) : IAssistantActionPreparationSource
{
    private const string TargetPath = "target";

    public static IReadOnlyList<AssistantActionDefinition> Actions { get; } =
    [
        new()
        {
            Id = "formcatalogs.discard",
            HasView = true,
            Version = 1,
            Kind = AssistantActionKind.Remove,
            Requirement = AssistantActionRequirement.Organization(Permissions.Forms.CatalogsManage),
            Module = "forms",
            SaveRoute = "DELETE api/organization/forms/catalogs/{id}",
            Confirmation = AssistantActionConfirmation.RemoveConfirmation,
            ConfirmIn = AssistantActionConfirmIn.Screen,
            Exposure = CapabilityExposure.Organization,
            Screen = "business.forms.catalogs.detail",
            Target = new("GET api/organization/forms/catalogs/{id}"),
        },
    ];

    public IReadOnlyList<AssistantActionDefinition> Definitions => Actions;

    public ResourceManager Texts => FormsTexts.ResourceManager;

    public Task<Result<PagedResult<AssistantActionChoiceRow>>> ListChoicesAsync(AssistantActionChoiceRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return Task.FromResult(Result.Failure<PagedResult<AssistantActionChoiceRow>>(
            AssistantActionInputs.Invalid(request.Field, ValidationError.ErrorCode)));
    }

    public Task<Result<IReadOnlyList<AssistantActionField>>> ReadTargetFieldsAsync(AssistantActionDefinition action, string target,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Failure<IReadOnlyList<AssistantActionField>>(ContractErrors.NotImplemented));

    public async Task<Result<AssistantActionResolution>> ResolveAsync(AssistantActionDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Values.Count > 0)
            return AssistantActionInputs.Invalid(draft.Values[0].Field, ValidationError.ErrorCode);
        var target = await ResolveTargetAsync(draft, cancellationToken);
        return target.IsFailure ? target.Error :
            new AssistantActionResolution(draft.Action, target.Value.Id, target.Value.Version, []);
    }

    public async Task<Result<AssistantActionReview>> ReviewAsync(AssistantActionResolution resolution, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (resolution.TargetId is not { } id || await proposals.FindAsync(id, cancellationToken) is not { } target)
            return FormCatalogErrors.NotFound;
        return new AssistantActionReview(new(target.Id, target.Name, target.Version), []);
    }

    async Task<Result<AssistantActionSaveRequest>> IAssistantActionPreparationSource.PrepareSaveAsync(
        AssistantActionResolution resolution, uint? expectedVersion, bool writing, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (resolution.TargetId is not { } id || await proposals.FindAsync(id, cancellationToken) is not { } target)
            return FormCatalogErrors.NotFound;
        if (writing && expectedVersion != target.Version) return RequestErrors.ConcurrencyConflict;
        return new AssistantActionSaveRequest(new DiscardFormCatalogProposalRequest(target.Id, expectedVersion ?? target.Version));
    }

    private async Task<Result<FormCatalogProposalRow>> ResolveTargetAsync(AssistantActionDraft draft, CancellationToken ct)
    {
        if (draft.TargetId is { } id)
            return await proposals.FindAsync(id, ct) is { } target ? target : FormCatalogErrors.NotFound;
        if (draft.RequireExactReferences || !AssistantActionInputs.IsWritten(draft.Target))
            return AssistantActionInputs.Invalid(TargetPath, FormCatalogErrors.NotFound.Code);
        var name = draft.Target.Trim();
        var matches = await proposals.MatchAsync(name, ct);
        return matches.Count switch
        {
            1 => matches[0],
            0 => AssistantActionInputs.Invalid(TargetPath, FormCatalogErrors.NotFound.Code),
            _ => AssistantActionInputs.Invalid(TargetPath, FormCatalogErrors.AmbiguousCode),
        };
    }
}
