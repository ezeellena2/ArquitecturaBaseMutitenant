using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAuthoringImportLookup(ICurrentUser user, IWhatsAppAssistantActionRepository actions,
    IWhatsAppConversationLinkRepository links, WhatsAppFormDocumentSource documents, IStoredFileReader files, IFileStore storage)
    : IStructuredChannelAuthoringImportLookup
{
    public async Task<Result<StructuredAuthoringProposal>> FindAsync(Guid turnId, Guid proposalId, bool forUpdate, CancellationToken ct)
    {
        if (user.Access != Access.Business || user.UserId is not { } actor
            || await actions.FindByProposalOriginAsync(turnId, proposalId, ct) is not { } located) return StructuredAuthoringErrors.ProposalNotFound;
        var action = forUpdate ? await actions.GetForUpdateAsync(located.ChatId, located.Id, ct) : located;
        if (action is null || WhatsAppAuthoringButtonPolicy.OpenImport(action) is not { } proposal
            || proposal.RequestedByUserId != actor || proposal.Spreadsheet is not { } source
            || source.OwnerId != actor || source.ConversationId != action.ChatId || source.MessageId != turnId
            || !await IsCurrentAsync(source, ct)) return StructuredAuthoringErrors.ProposalNotFound;
        if (await actions.FindLatestProposalActionIdAsync(action.ChatId, ct) != action.Id)
            return StructuredAuthoringErrors.ProposalUnavailable("replaced", null);
        return proposal;
    }

    public async Task<Result<StructuredAuthoringFile>> ReadSpreadsheetAsync(StructuredAuthoringSpreadsheet spreadsheet, CancellationToken ct)
    {
        if (user.Access != Access.Business || user.UserId != spreadsheet.OwnerId || !await IsCurrentAsync(spreadsheet, ct)
            || await files.FindActiveAsync(WhatsAppChatMediaPolicy.Use, spreadsheet.AttachmentId, ct) is not
                { MediaType: FileMediaTypes.ExcelOpenXml } file
            || await storage.OpenReadAsync(file.StorageKey, ct) is not { } stream) return StructuredAuthoringErrors.ProposalNotFound;
        return new StructuredAuthoringFile("whatsapp.xlsx", stream);
    }

    private async Task<bool> IsCurrentAsync(StructuredAuthoringSpreadsheet source, CancellationToken ct) =>
        await documents.FindAsync(source.ConversationId, source.MessageId, ct) is { } original
        && original.FileId == source.AttachmentId
        && await links.IsLinkedAsync(source.ConversationId, source.OwnerId, original.ReceivedAtUtc, ct);
}
