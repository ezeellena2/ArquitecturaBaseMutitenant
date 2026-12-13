using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantProposalLookup(IAssistantProposalRepository proposals, IAssistantTurnRepository turns,
    ICurrentUser user, AssistantConversationPolicy policy, AssistantAccessPolicy access,
    IAssistantAttachmentRepository attachments, IAssistantAttachmentContentReader content) : IAssistantProposalLookup
{
    public Task<Result<StructuredAuthoringProposal>> FindAsync(Guid turnId, Guid proposalId, CancellationToken ct) =>
        ResolveAsync(turnId, proposalId, forUpdate: false, ct);

    public Task<Result<StructuredAuthoringProposal>> LockAsync(Guid turnId, Guid proposalId, CancellationToken ct) =>
        ResolveAsync(turnId, proposalId, forUpdate: true, ct);

    public async Task<Result<StructuredAuthoringFile>> ReadSpreadsheetAsync(StructuredAuthoringSpreadsheet spreadsheet, CancellationToken ct)
    {
        if (user.UserId != spreadsheet.OwnerId || !await access.CanExecuteAsync(Access.Business, [], null, ct))
            return AssistantErrors.ProposalNotFound;
        var visible = await policy.InspectConversationAsync(spreadsheet.OwnerId, Access.Business, spreadsheet.ConversationId, ct);
        if (visible.IsFailure) return AssistantErrors.ProposalNotFound;

        var row = await attachments.GetAsync(spreadsheet.OwnerId, Access.Business, spreadsheet.ConversationId, spreadsheet.AttachmentId, ct);
        if (row is null || row.MessageId != spreadsheet.MessageId) return AssistantErrors.ProposalNotFound;
        var fileName = AssistantAuthoringSpreadsheetPolicy.SafeFileName(row.MediaType);
        if (fileName is null) return AssistantErrors.ProposalNotFound;

        var loaded = await content.ReadAsync(spreadsheet.OwnerId, Access.Business, spreadsheet.ConversationId, [row.Id], ct);
        if (loaded.IsFailure) return loaded.Error;
        return new StructuredAuthoringFile(fileName, new MemoryStream(loaded.Value.Single().Bytes, writable: false));
    }

    private async Task<Result<StructuredAuthoringProposal>> ResolveAsync(Guid turnId, Guid proposalId, bool forUpdate, CancellationToken ct)
    {
        if (user.Access != Access.Business || user.UserId is not { } owner) return AssistantErrors.ProposalNotFound;
        if (!await access.CanUseAsync(Access.Business, [], null, ct)) return AssistantErrors.ProposalNotFound;
        var allowed = await policy.AuthorizeAsync(ct);
        if (allowed.IsFailure) return allowed.Error;
        var turn = await turns.GetAsync(owner, Access.Business, turnId, forUpdate: false, ct);
        if (turn is not { Status: AssistantTurnStatus.Complete }) return AssistantErrors.ProposalNotFound;
        var proposal = forUpdate ? await proposals.LockAsync(owner, Access.Business, proposalId, ct)
            : await proposals.FindAsync(owner, Access.Business, proposalId, ct);
        if (proposal?.Content is not { } json || !AssistantProposal.IsAuthoringKind(proposal.Kind)
            || proposal.ConversationId != turn.ConversationId || proposal.MessageId != turn.AssistantMessageId)
            return AssistantErrors.ProposalNotFound;
        if (proposal.State == AssistantProposalStatus.Replaced) return AssistantErrors.ProposalUnavailable("replaced", null);
        var stored = AssistantTurnJson.Restore<StructuredAuthoringDraft>(json);
        var spreadsheet = stored.Kind is StructuredAuthoringKind.Catalog or StructuredAuthoringKind.CatalogImport
            && stored.SpreadsheetAttachmentId is { } attachmentId
            ? new StructuredAuthoringSpreadsheet(owner, turn.ConversationId, stored.SpreadsheetMessageId ?? turn.UserMessageId, attachmentId)
            : null;
        return new StructuredAuthoringProposal(proposal.Id, turnId, owner, proposal.CreatedAtUtc,
            StructuredAuthoringChannel.Home, stored.Kind, stored.Content, stored.Draft, stored.CatalogId)
        {
            Spreadsheet = spreadsheet,
            SpreadsheetColumns = stored.SpreadsheetColumns,
            SpreadsheetHasHeaderRow = stored.SpreadsheetHasHeaderRow,
        };
    }
}
