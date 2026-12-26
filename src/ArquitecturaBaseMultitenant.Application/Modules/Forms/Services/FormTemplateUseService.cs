using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormTemplateUseService(FormTemplateCopyCreator creator, FormTemplateFolderWriter folderBinder,
    IRequestValidator validator, ICurrentUser actor, IPermissionService permissions, FormDetailBuilder details,
    IDurableIdempotencyWriter idempotency, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<FormTemplateUseService> logger) : IFormTemplateUseService
{
    public Task<Result<FormTemplateUseProposalResponse>> GetProposalAsync(Guid templateId, CancellationToken ct) =>
        OperationLog.RunAsync<FormTemplateUseProposalResponse>(logger, clock, "GetFormTemplateUseProposal", async () =>
        {
            var proposal = await creator.GetProposalAsync(templateId, ct);
            if (proposal.IsFailure) return proposal.Error;
            return await folderBinder.EnrichProposalAsync(proposal.Value.Proposal, proposal.Value.SystemFolderKey, ct);
        });

    public Task<Result<IdempotentReplayResponse<FormDetailResponse>>> UseAsync(UseFormTemplateRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<IdempotentReplayResponse<FormDetailResponse>>(logger, clock, "UseFormTemplate", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (actor.UserId is not { } actorId) return AccessErrors.Wrong;
            var canCopyCatalogs = await permissions.HasPermissionAsync(actorId, Permissions.Forms.CatalogsManage, ct);
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<(FormDefinition Definition, FormDetailBuilder.CreatedDetailContext Context)>>(async transactionCt =>
            {
                var copy = await creator.CopyAsync(request, actorId, canCopyCatalogs, transactionCt);
                if (copy.IsFailure) return copy.Error;
                var attached = await folderBinder.AttachCopiedFormAsync(
                    copy.Value.Definition.Id, copy.Value.SystemFolderKey, request.FolderId, actorId, transactionCt);
                if (attached.IsFailure) return attached.Error;
                var context = await details.PrepareCreatedContextAsync(copy.Value.Definition, transactionCt, copy.Value.Catalogs);
                idempotency.Bind(FormTemplateUseIdempotencyContributor.ReferenceKind, copy.Value.Definition.Id);
                return (copy.Value.Definition, context);
            }, CommitPolicy.OnSuccess, ct);
            if (saved.IsFailure) return saved.Error;
            return FormTemplateUseIdempotencyContributor.Response(
                FormDetailBuilder.BuildCreated(saved.Value.Definition, saved.Value.Context, clock.GetUtcNow().UtcDateTime));
        });
}
