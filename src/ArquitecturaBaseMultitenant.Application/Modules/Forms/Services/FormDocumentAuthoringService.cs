using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;
using FormsUniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormDocumentAuthoringService(IFormDocumentRepository documents, FormDocumentAuthoringPolicy policy,
    FormDocumentAuthoringBuilder builder, FormDocumentDraftWriter writer, IFormDefinitionService forms, IUnitOfWork unitOfWork,
    TimeProvider clock, ILogger<FormDocumentAuthoringService> logger) : IFormDocumentAuthoringService
{
    public Task<Result<FormDocumentBuildProposalResponse>> ProposeAsync(Guid documentId, CancellationToken ct) =>
        OperationLog.RunAsync<FormDocumentBuildProposalResponse>(logger, clock, "BuildFormDocumentProposal", async () =>
        {
            if (await documents.FindSnapshotAsync(documentId, ct) is not { } snapshot) return FormDocumentErrors.NotFound;
            var owner = await policy.AuthorizeAsync(snapshot, ct);
            if (owner.IsFailure) return owner.Error;
            if (!await policy.CanStartAsync(snapshot, ct)) return FormDocumentErrors.AlreadyResolved;
            var drafted = await builder.BuildAsync(snapshot, owner.Value, ct);
            if (drafted.IsFailure) return drafted.Error;
            return await unitOfWork.ExecuteInTransactionAsync(token => SealAsync(snapshot, drafted.Value, owner.Value, token),
                CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<IdempotentReplayResponse<FormDetailResponse>>> CreateAsync(Guid documentId, CreateFormDocumentDraft request, CancellationToken ct) =>
        OperationLog.RunAsync<IdempotentReplayResponse<FormDetailResponse>>(logger, clock, "CreateFormFromDocument", async () =>
        {
            if (request.ProposalId is not { } proposal || proposal == Guid.Empty) return FormProposalErrors.Invalid("proposalId");
            if (request.TemplateId == Guid.Empty || request.TemplateId is null
                && (request.Name is not null || request.Prefix is not null || request.FolderId is not null))
                return FormProposalErrors.Invalid("templateId");
            try
            {
                var made = await unitOfWork.ExecuteInTransactionAsync(token => writer.SaveAsync(documentId, request, token), CommitPolicy.OnSuccess, ct);
                if (made.IsFailure) return made.Error;
                var read = await forms.GetAsync(made.Value, ct);
                return read.IsSuccess ? FormDocumentDraftIdempotencyContributor.Response(documentId, read.Value) : read.Error;
            }
            catch (UniqueConstraintViolationException exception) when (exception.ConstraintName == FormsUniqueKeys.FormPrefix)
            {
                return FormDefinitionErrors.PrefixTaken;
            }
        });

    private async Task<Result<FormDocumentBuildProposalResponse>> SealAsync(FormDocument snapshot, FormDocumentAuthoringProposal proposal,
        Guid owner, CancellationToken ct)
    {
        if (await documents.GetForUpdateAsync(snapshot.Id, ct) is not { } current) return FormDocumentErrors.NotFound;
        var authorized = await policy.AuthorizeAsync(current, ct);
        if (authorized.IsFailure) return authorized.Error;
        if (authorized.Value != owner) return FormDocumentErrors.NotFound;
        if (!await policy.CanStartAsync(current, ct)) return FormDocumentErrors.AlreadyResolved;
        if (current.Version != snapshot.Version) return RequestErrors.ConcurrencyConflict;
        current.SealAuthoringProposal(FormAuthoringJson.Write(proposal).GetRawText());
        return proposal.Preview;
    }
}
