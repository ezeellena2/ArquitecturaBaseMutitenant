using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormProposalService(FormAuthoringGuard guard, IAssistantProposalLookup lookup,
    IFormAuthoringOutcomeRepository outcomes, FormProposalCreator creator, IRequestValidator validator, IUnitOfWork unitOfWork,
    IFormDefinitionService forms, IFormCatalogService catalogs, TimeProvider clock, ILogger<FormProposalService> logger) : IFormProposalService
{
    public Task<Result<FormDetailResponse>> CreateFormAsync(CreateFormAuthoringRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<FormDetailResponse>(logger, clock, "CreateFormFromProposal", async () =>
        {
            var created = await CreateAsync(request, StructuredAuthoringKind.Form, ct);
            return created.IsSuccess ? await forms.GetAsync(created.Value, ct) : created.Error;
        });

    public Task<Result<FormCatalogResponse>> CreateCatalogAsync(CreateFormAuthoringRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<FormCatalogResponse>(logger, clock, "CreateCatalogFromProposal", async () =>
        {
            var created = await CreateAsync(request, StructuredAuthoringKind.Catalog, ct);
            return created.IsSuccess ? await catalogs.GetAsync(created.Value, ct) : created.Error;
        });

    private async Task<Result<Guid>> CreateAsync(CreateFormAuthoringRequest request, StructuredAuthoringKind kind, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        if (guard.BusinessActor is not { } actor || !await guard.IsEnabledAsync(ct)) return FormProposalErrors.NotFound;
        var permissions = await guard.ListPermissionsAsync(actor, ct);
        if (!FormAuthoringGuard.CanUseOwnProposal(permissions, kind)) return FormProposalErrors.NotFound;

        try
        {
            return await unitOfWork.ExecuteInTransactionAsync(token => SaveAsync(request, actor, kind, token), CommitPolicy.OnSuccess, ct);
        }
        catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormPrefix)
        {
            return FormDefinitionErrors.PrefixTaken;
        }
    }

    private async Task<Result<Guid>> SaveAsync(CreateFormAuthoringRequest request, Guid actor, StructuredAuthoringKind kind,
        CancellationToken ct)
    {
        await outcomes.LockAsync(request.ProposalId, ct);
        var prior = await outcomes.FindAsync(request.ProposalId, request.TurnId, actor, ct);
        if (prior is not null)
        {
            var expected = kind == StructuredAuthoringKind.Form ? FormAuthoringKind.Form : FormAuthoringKind.Catalog;
            return prior.Kind == expected ? prior.CreatedId : FormProposalErrors.NotFound;
        }

        var proposal = await lookup.LockAsync(request.TurnId, request.ProposalId, ct);
        if (proposal.IsFailure)
        {
            return proposal.Error.Code switch
            {
                StructuredAuthoringErrors.ProposalNotFoundCode => FormProposalErrors.NotFound,
                StructuredAuthoringErrors.ProposalUnavailableCode => FormProposalErrors.Replaced,
                _ => proposal.Error,
            };
        }

        if (proposal.Value.Kind != kind || proposal.Value.RequestedByUserId != actor
            || proposal.Value.Channel != StructuredAuthoringChannel.Home) return FormProposalErrors.NotFound;

        if (!FormAuthoringGuard.CanUseOwnProposal(await guard.ListPermissionsAsync(actor, ct), kind))
            return FormProposalErrors.NotFound;
        return await creator.CreateAsync(proposal.Value, ct);
    }
}
