using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormProposalCreator(IFormAuthoringOutcomeRepository outcomes, IFormDefinitionRepository forms,
    FormDraftEditor drafts, FormCatalogCreator catalogs, IRequestValidator validator)
{
    public async Task<Result<Guid>> CreateAsync(StructuredAuthoringProposal proposal, CancellationToken ct)
    {
        var created = proposal.Kind switch
        {
            StructuredAuthoringKind.Form => await CreateFormAsync(proposal, ct),
            StructuredAuthoringKind.Catalog => await CreateCatalogAsync(proposal, ct),
            _ => Result.Failure<Guid>(FormProposalErrors.NotFound),
        };
        if (created.IsFailure) return created.Error;

        var kind = proposal.Kind == StructuredAuthoringKind.Form ? FormAuthoringKind.Form : FormAuthoringKind.Catalog;
        outcomes.Add(FormAuthoringOutcome.Record(proposal.Id, proposal.TurnId, proposal.RequestedByUserId, kind,
            created.Value, ChannelOf(proposal), proposal.RequestedAtUtc));
        return created.Value;
    }

    private async Task<Result<Guid>> CreateFormAsync(StructuredAuthoringProposal proposal, CancellationToken ct)
    {
        if (FormAuthoringJson.Read<CreateFormRequest>(proposal.Draft) is not { } request) return FormProposalErrors.NotFound;
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        if (FormDraftEditor.CheckBeforeCreate(request) is { } invalidDraft) return invalidDraft;
        await drafts.LockReferencesAsync(request.Questions, ct);
        await forms.LockPrefixAsync(ct);
        if (await outcomes.NameExistsAsync(FormAuthoringKind.Form, request.Name!, ct)) return FormProposalErrors.NameInUse;
        var created = await drafts.CreateValidatedAsync(request, ct, requireActiveCatalogs: true, authoringOwner: proposal.RequestedByUserId);
        return created.IsSuccess ? created.Value.Id : created.Error;
    }

    private async Task<Result<Guid>> CreateCatalogAsync(StructuredAuthoringProposal proposal, CancellationToken ct)
    {
        if (FormAuthoringJson.Read<CreateFormCatalogRequest>(proposal.Draft) is not { } request) return FormProposalErrors.NotFound;
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        await outcomes.LockCatalogNamesAsync(ct);
        if (await outcomes.NameExistsAsync(FormAuthoringKind.Catalog, request.Name!, ct)) return FormProposalErrors.NameInUse;
        var origin = new FormCatalogProposal(proposal.RequestedByUserId, ChannelOf(proposal), proposal.RequestedAtUtc);
        var created = await catalogs.CreateAsync(request, origin, ct);
        return created.IsSuccess ? created.Value.Catalog.Id : created.Error;
    }

    private static FormCatalogProposalChannel ChannelOf(StructuredAuthoringProposal proposal) =>
        proposal.Channel == StructuredAuthoringChannel.WhatsApp ? FormCatalogProposalChannel.WhatsApp : FormCatalogProposalChannel.Home;
}
