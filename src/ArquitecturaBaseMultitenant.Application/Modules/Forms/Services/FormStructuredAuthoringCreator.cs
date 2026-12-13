using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormStructuredAuthoringCreator(FormAuthoringGuard guard, IFormAuthoringOutcomeRepository outcomes,
    FormProposalCreator creator, ITenantContext tenant, TimeProvider clock, ILogger<FormStructuredAuthoringCreator> logger) : IStructuredAuthoringCreator
{
    public Task<Result<StructuredAuthoringCreated>> CreateAsync(StructuredAuthoringCreate request, CancellationToken ct) =>
        OperationLog.RunAsync<StructuredAuthoringCreated>(logger, clock, "CreateWhatsAppAuthoringDraft", async () =>
        {
            var proposal = request.Proposal;
            if (request.LinkedUserId == Guid.Empty || proposal.RequestedByUserId != request.LinkedUserId ||
                proposal.Channel != StructuredAuthoringChannel.WhatsApp || proposal.Kind is not (StructuredAuthoringKind.Form or StructuredAuthoringKind.Catalog) ||
                !await guard.IsEnabledAsync(ct))
                return FormProposalErrors.ChatUnavailable;

            await outcomes.LockAsync(proposal.Id, ct);
            var permissions = await guard.ListPermissionsAsync(request.LinkedUserId, ct);
            if (!FormAuthoringGuard.CanUseOwnProposal(permissions, proposal.Kind))
                return FormProposalErrors.ChatUnavailable;

            var expected = proposal.Kind == StructuredAuthoringKind.Form ? FormAuthoringKind.Form : FormAuthoringKind.Catalog;
            if (await outcomes.FindAsync(proposal.Id, proposal.TurnId, request.LinkedUserId, ct) is { } previous)
                return previous.Kind == expected
                    ? Created(previous.CreatedId, proposal.Kind) : FormProposalErrors.ChatUnavailable;

            var created = await creator.CreateAsync(proposal, ct);
            return created.IsSuccess ? Created(created.Value, proposal.Kind) : created.Error;
        });

    private StructuredAuthoringCreated Created(Guid id, StructuredAuthoringKind kind) =>
        new(id, kind, ReturnUrls.AuthoringReview(kind, id, tenant.RequiredTenantId));
}
