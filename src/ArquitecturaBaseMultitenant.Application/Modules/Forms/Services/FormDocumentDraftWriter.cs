using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentDraftWriter(IFormDocumentRepository documents, IFormAuthoringOutcomeRepository outcomes,
    FormDocumentAuthoringPolicy policy, FormProposalCreator creator, FormTemplateCopyCreator templates,
    FormTemplateFolderWriter folders, IRequestValidator validator, IDurableIdempotencyWriter idempotency)
{
    internal async Task<Result<Guid>> SaveAsync(Guid documentId, CreateFormDocumentDraft request, CancellationToken ct)
    {
        if (await documents.GetForUpdateAsync(documentId, ct) is not { } document) return FormDocumentErrors.NotFound;
        var authorized = await policy.AuthorizeAsync(document, ct);
        if (authorized.IsFailure) return authorized.Error;
        var owner = authorized.Value;
        if (FormAuthoringJson.Read<FormDocumentAuthoringProposal>(document.AuthoringProposal) is not { } sealedProposal
            || sealedProposal.Proposal.RequestedByUserId != owner || sealedProposal.Proposal.TurnId != documentId)
            return FormProposalErrors.NotFound;
        var proposal = sealedProposal.Proposal;
        if (proposal.Id != request.ProposalId) return FormProposalErrors.Replaced;

        await outcomes.LockAsync(proposal.Id, ct);
        if (await outcomes.FindAsync(proposal.Id, documentId, owner, ct) is { Kind: FormAuthoringKind.Form } previous)
            return previous.CreatedId == document.BuiltDefinitionId ? Bind(documentId, previous.CreatedId) : FormProposalErrors.NotFound;
        if (document.LastChangedAtUtc != sealedProposal.SourceChangedAtUtc || !await policy.CanStartAsync(document, ct))
            return FormDocumentErrors.AlreadyResolved;
        var created = request.TemplateId is null ? await creator.CreateAsync(proposal, ct)
            : await CopyAsync(request, sealedProposal, owner, ct);
        if (created.IsFailure) return created.Error;
        document.BindBuiltDefinition(created.Value);
        return Bind(documentId, created.Value);
    }

    private Guid Bind(Guid documentId, Guid created)
    {
        idempotency.Bind(FormDocumentDraftIdempotencyContributor.ReferenceKind, documentId);
        return created;
    }

    private async Task<Result<Guid>> CopyAsync(CreateFormDocumentDraft request, FormDocumentAuthoringProposal sealedProposal,
        Guid owner, CancellationToken ct)
    {
        if (sealedProposal.Preview.SimilarTemplate is not { } similar || similar.Id != request.TemplateId)
            return FormTemplateErrors.NotFound;
        var use = new UseFormTemplateRequest(similar.Id, request.Name, request.Prefix);
        if (await validator.ValidateAsync(use, ct) is { } invalid) return invalid;
        var copy = await templates.CopyAsync(use, owner, await policy.CanCopyCatalogsAsync(owner, ct), ct, expectedVersion: similar.VersionNumber);
        if (copy.IsFailure) return copy.Error;
        var formId = copy.Value.Definition.Id;
        var attached = await folders.AttachCopiedFormAsync(formId, copy.Value.SystemFolderKey, request.FolderId, owner, ct);
        if (attached.IsFailure) return attached.Error;
        var proposal = sealedProposal.Proposal;
        outcomes.Add(FormAuthoringOutcome.Record(proposal.Id, proposal.TurnId, owner, FormAuthoringKind.Form, formId,
            FormCatalogProposalChannel.Home, proposal.RequestedAtUtc));
        return formId;
    }
}
